using System.Diagnostics;
using System.IO;
using ApexCamera;

sealed class SyntheticCaptureBackend(string mode) : ICameraBackend
{
    public event Action<RawFrame>? Frame;
    public event Action<string>? Failed;

    public CameraMode? Actual => new(16, 16, 30, "BGRA8");

    public bool Shared => mode == "shared";

    CancellationTokenSource stopping = new();
    Task? delivery;

    static Task Never() => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously).Task;

    public async Task<CameraMode[]> Open(string device)
    {
        if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
            throw new Exception("Capture initialization must run on STA");
        if (mode == "hang-open")
            await Never();
        return [Actual!];
    }

    public async Task Start(CameraOptions options)
    {
        if (mode == "hang-start")
            await Never();
        var token = stopping.Token;
        delivery = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(50, token);
                long number = 0;
                do
                {
                    Frame?.Invoke(new(++number, Clock.Ms, DateTimeOffset.UtcNow, 16, 16, Enumerable.Range(0, 256).SelectMany(_ => new byte[] { 20, 40, 60, 255 }).ToArray()));
                    if (mode == "continuous")
                        await Task.Delay(50, token);
                }
                while (mode == "continuous");
                if (mode == "lost")
                {
                    await Task.Delay(100, token);
                    Failed?.Invoke("camera_conflict");
                }
            }
            catch (OperationCanceledException)
            {
            }
        });
    }

    public async Task Stop()
    {
        if (mode == "hang-stop")
            await Never();
        stopping.Cancel();
        if (delivery != null)
            await delivery;
    }

    public async ValueTask DisposeAsync()
    {
        await Stop();
        stopping.Dispose();
    }
}

static class CaptureHostChecks
{
    static void Check(bool ok, string text)
    {
        if (!ok)
            throw new Exception(text);
        Console.WriteLine("PASS " + text);
    }

    static ProcessStartInfo Child(string mode)
    {
        var executable = Environment.ProcessPath!;
        var info = new ProcessStartInfo(executable);
        if (Path.GetFileNameWithoutExtension(executable) == "dotnet")
            info.ArgumentList.Add(typeof(CaptureHostChecks).Assembly.Location);
        foreach (var arg in new[] {
            "--test-capture-host",
            Environment.ProcessId.ToString(),
            mode
        }

        )
            info.ArgumentList.Add(arg);
        return info;
    }

    static CameraCapture Camera(string mode) => new(() => Child(mode), TimeSpan.FromSeconds(3), TimeSpan.FromMilliseconds(300));

    static async Task Until(Func<bool> condition)
    {
        for (int i = 0; i < 100 && !condition(); i++)
            await Task.Delay(50);
        if (!condition())
            throw new Exception("Capture condition did not complete");
    }

    public static async Task Run(string root, bool ci)
    {
        var token = Convert.ToHexStringLower(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        using (var consumer = new CaptureFrameChannel(token, true))
        using (var producer = new CaptureFrameChannel(token, false))
        {
            var raw = new RawFrame(1, Clock.Ms, DateTimeOffset.UtcNow, 2, 1, [1, 2, 3, 255, 4, 5, 6, 255]);
            producer.Write(raw);
            var read = consumer.Read();
            Check(
                read.Frame?.Bgra.SequenceEqual(raw.Bgra) == true && consumer.Read().Frame == null,
                "capture IPC keeps only the latest bounded frame without disk storage"
            );
            producer.Fail("camera_conflict");
            Check(consumer.Read().Error == "camera_conflict", "capture IPC forwards camera ownership loss");
        }

        await using (var camera = Camera("shared"))
        {
            RawFrame? received = null;
            camera.Frame += f => received = f;
            await camera.Open("synthetic");
            await camera.Start(new());
            await Until(() => received != null);
            Check(
                camera.Shared && received!.Width == 16 && received.Bgra[2] == 60,
                "shared capture metadata and synthetic frames cross the process boundary"
            );
            await camera.Stop();
            Check(!camera.LastStopForced, "normal physical capture helper stops gracefully");
        }

        foreach (var stage in new[] {
            "hang-open",
            "hang-start"
        }

        )
        {
            await using var camera = Camera(stage);
            bool timeout = false;
            try
            {
                await camera.Open("synthetic");
                if (stage == "hang-start")
                    await camera.Start(new());
            }
            catch (TimeoutException)
            {
                timeout = true;
            }

            Check(timeout, "physical capture " + stage + " is bounded and the blocked helper is removed");
        }

        await using (var camera = Camera("hang-stop"))
        {
            await camera.Open("synthetic");
            await camera.Start(new());
            await camera.Stop().WaitAsync(TimeSpan.FromSeconds(5));
            Check(camera.LastStopForced, "blocked physical-camera shutdown cannot keep the desktop waiting");
        }

        int launches = 0;
        var source = new CameraCapture(() =>
        {
            launches++;
            return Child("lost");
        });
        await using (var pipeline = new VideoPipeline(new(), ci, source))
        {
            await pipeline.Start();
            await Until(() => pipeline.Wanted && pipeline.CameraState == "error");
            Check(
                pipeline.Error!.Contains("камер", StringComparison.OrdinalIgnoreCase) && pipeline.LatestFrame == null,
                "ownership conflict clears video and exposes an actionable error"
            );
            for (int i = 0; i < 10; i++)
                pipeline.CheckCaptureHealth();
            Check(launches == 1 && pipeline.RetryPending, "ownership conflict schedules a delayed retry without an immediate reconnect loop");
        }

        var retry = new CaptureRetryPolicy(50, 100, 200);
        retry.Failed(0);
        Check(
            !retry.Take(49, true, true) && !retry.Take(50, true, false) && !retry.Take(50, false, true) && retry.Take(50, true, true),
            "reconnect waits for its deadline, source intent and a consumer"
        );
        retry.Failed(60);
        Check(!retry.Take(159, true, true) && retry.Take(160, true, true), "second failure uses the next backoff");
        retry.Failed(170);
        Check(retry.Take(370, true, true), "third reconnect attempt is allowed");
        retry.Failed(380);
        Check(!retry.Pending && !retry.Take(10000, true, true), "repeated failures exhaust the automatic retry budget");
        retry.Reset();
        retry.Failed(0);
        Check(retry.Take(50, true, true), "manual retry or recovered frames reset the retry budget");
        int recoveryLaunches = 0;
        bool demand = true;
        var recovering = new CameraCapture(() => Child(++recoveryLaunches == 1 ? "lost" : "shared"));
        await using (var pipeline = new VideoPipeline(new(), ci, recovering, new CaptureRetryPolicy(100)))
        {
            pipeline.NeedsPreview = () => demand;
            await pipeline.Start();
            await Until(() => pipeline.CameraState == "error");
            demand = false;
            await Task.Delay(500);
            Check(recoveryLaunches == 1 && pipeline.Wanted, "pending retry does not open a camera without a consumer");
            demand = true;
            await Until(() => recoveryLaunches == 2 && pipeline.CameraState == "running" && pipeline.LatestFrame != null);
            Check(!pipeline.RetryPending, "capture recovers when access and demand return");
            await pipeline.Stop();
            await pipeline.Start(true);
            await Task.Delay(300);
            Check(!pipeline.Wanted && !pipeline.RetryPending && recoveryLaunches == 2, "explicit stop cancels reconnect intent");
        }
    }
}
