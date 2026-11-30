using ApexCamera;
using System.Diagnostics;
using System.IO;

static class AwayPipelineChecks
{
    static void Check(bool ok, string text)
    {
        if (!ok)
            throw new Exception(text);
        Console.WriteLine("PASS " + text);
    }

    static async Task Until(Func<bool> condition)
    {
        for (int i = 0; i < 240 && !condition(); i++)
            await Task.Delay(50);
        if (!condition())
            throw new Exception("Cropped/away pipeline did not reach its expected output");
    }

    public static async Task Run(bool software)
    {
        int launches = 0;
        var capture = new CameraCapture(() =>
        {
            launches++;
            var executable = Environment.ProcessPath!;
            var info = new ProcessStartInfo(executable);
            if (Path.GetFileNameWithoutExtension(executable) == "dotnet")
                info.ArgumentList.Add(typeof(AwayPipelineChecks).Assembly.Location);
            foreach (var arg in new[] {
                "--test-capture-host",
                Environment.ProcessId.ToString(),
                "continuous"
            }

            )
                info.ArgumentList.Add(arg);
            return info;
        });
        await using var pipeline = new VideoPipeline(new()
        {
            SourceCrop = new(2, 0, 2, 4)
        }, software, capture);
        pipeline.NeedsPreview = () => false;
        pipeline.NeedsPng = () => false;
        pipeline.NativeOutputRate = () => 30;
        await pipeline.Start();
        await Until(() => pipeline.LatestFrame is { Width: 12, Height: 12 });
        Check(
            pipeline.Actual?.Width == 16 && launches == 1,
            "live source crop changes delivered dimensions before effects without restarting physical capture"
        );
        pipeline.Update(pipeline.Settings with
        {
            SourceCrop = pipeline.Settings.SourceCrop with
            {
                KeepOutputSize = true
            }
        });
        await Until(() => pipeline.LatestFrame is { Width: 16, Height: 16 });
        int resizeClears = 0;
        pipeline.Png += data =>
        {
            if (data.Length > 24 && System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(16, 4)) != 16)
                Interlocked.Increment(ref resizeClears);
        };
        pipeline.Update(pipeline.Settings with
        {
            SourceCrop = pipeline.Settings.SourceCrop with
            {
                Left = 6,
                Right = 2,
                Top = 2,
                Bottom = 0
            }
        });
        await Until(() => pipeline.LatestFrame is { Width: 16, Height: 16 });
        Check(
            launches == 1 && resizeClears == 0 && VirtualVideoFormat.From(pipeline.Settings, pipeline.Actual) == new VirtualVideoFormat(16, 16, 30),
            "live fixed-size crop changes neither native format nor published clear-frame dimensions"
        );
        pipeline.Update(pipeline.Settings with
        {
            SourceCrop = pipeline.Settings.SourceCrop with
            {
                OutputResolution = "640x480"
            }
        });
        await Until(() => pipeline.LatestFrame is { Width: 640, Height: 480 });
        Check(
            launches == 1 && VirtualVideoFormat.From(pipeline.Settings, pipeline.Actual) == new VirtualVideoFormat(640, 480, 30),
            "selecting a standard source canvas changes delivered size without reopening physical capture"
        );
        pipeline.Update(pipeline.Settings with
        {
            SourceCrop = new()
        });
        await Until(() => pipeline.LatestFrame is { Width: 16, Height: 16 });
        Check(launches == 1 && pipeline.LatestPng == null, "resetting live crop restores source dimensions without OBS or a capture restart");
        pipeline.Update(pipeline.Settings with
        {
            SourceCrop = new(4, 2, 2, 0, Enabled: false)
        });
        Check(pipeline.LatestFrame != null, "preparing margins in a disabled crop does not clear the live output");
        await Until(() => pipeline.LatestFrame is { Width: 16, Height: 16 });
        pipeline.Update(pipeline.Settings with
        {
            Obs = new(
                AwayEnabled: true,
                AbsenceDelay: 0,
                AwayMode: "camera",
                AwayEffects: [EffectOptions.Create("monochrome")],
                AwayDuration: 0,
                ReturnDuration: 0
            )
        });
        await Until(() => pipeline.AwayActive && pipeline.LatestFrame is { } f && f.Bgra[0] == f.Bgra[1] && f.Bgra[1] == f.Bgra[2]);
        Check(
            pipeline.CameraState == "running" && pipeline.LatestPng == null,
            "independent away group overlays the live stream for a native-only consumer"
        );
        pipeline.Update(pipeline.Settings with { Obs = pipeline.Settings.Obs with { AwayMode = "last_empty_frame" } });
        await Until(() => pipeline.HasCleanCameraFrame && pipeline.LatestFrame is { } held && held.Bgra[3] == 255);
        Check(pipeline.AwayActive && pipeline.LatestFrame is { } clean && clean.Bgra[0] == clean.Bgra[1] && clean.Bgra[1] == clean.Bgra[2],
            "real capture/inference/render pipeline acquires an opaque clean snapshot when hold is enabled during absence");
        pipeline.Update(pipeline.Settings with
        {
            Obs = pipeline.Settings.Obs with
            {
                AwayEnabled = false
            }
        });
        await Until(() => !pipeline.AwayActive && pipeline.LatestFrame is { } f && f.Bgra[0] != f.Bgra[2]);
        Check(pipeline.Settings.Effects.Length == 0 && launches == 1, "disabling away mode removes its group and restores the ordinary live stream");
    }
}
