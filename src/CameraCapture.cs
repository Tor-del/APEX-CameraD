using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace ApexCamera;

public sealed record CameraDevice(string Id, string Name)
{
    public override string ToString() => Name;
}

public sealed record CameraMode(int Width, int Height, int Fps, string Subtype)
{
    public override string ToString() => $"{Width} × {Height} · {Fps} FPS ({Subtype})";
}

public sealed class CameraCapture : IAsyncDisposable
{
    readonly Func<ProcessStartInfo> launch;
    readonly TimeSpan operationTimeout, stopTimeout;
    Process? process;
    CaptureFrameChannel? frames;
    CancellationTokenSource? readStop;
    Task? reading;
    long number;

    public event Action<RawFrame>? Frame;
    public event Action<string>? Failed;

    public CameraMode? Actual
    {
        get; private set;
    }
    public bool Shared
    {
        get; private set;
    }
    public bool LastStopForced
    {
        get; private set;
    }
    public CameraMode[] AvailableModes { get; private set; } = [];
    public string DeviceId { get; private set; } = "";

    public CameraCapture(Func<ProcessStartInfo>? launch = null, TimeSpan? operationTimeout = null, TimeSpan? stopTimeout = null)
    {
        this.launch = launch ?? StartInfo;
        this.operationTimeout = operationTimeout ?? TimeSpan.FromSeconds(15);
        this.stopTimeout = stopTimeout ?? TimeSpan.FromSeconds(5);
    }

    static ProcessStartInfo StartInfo()
    {
        var executable = Environment.ProcessPath ?? throw new IOException("Executable unavailable");
        var info = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        };
        if (Path.GetFileNameWithoutExtension(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            info.ArgumentList.Add(typeof(CameraCapture).Assembly.Location);
        info.ArgumentList.Add("--capture-host");
        info.ArgumentList.Add(Environment.ProcessId.ToString());
        return info;
    }

    public static Task<CameraDevice[]> Devices() => WindowsCameraCapture.Devices().WaitAsync(TimeSpan.FromSeconds(10));

    async Task<CaptureReply> Send(CaptureCommand command, TimeSpan timeout)
    {
        var p = process ?? throw new IOException("Capture host is not running");
        async Task<CaptureReply> Exchange()
        {
            await p.StandardInput.WriteLineAsync(JsonSerializer.Serialize(command));
            await p.StandardInput.FlushAsync();
            var line = await p.StandardOutput.ReadLineAsync();
            var reply = line == null ? throw new IOException("Camera process exited") : JsonSerializer.Deserialize<CaptureReply>(line) ?? throw new InvalidDataException();
            if (reply.Error != null)
                throw new IOException(reply.Error);
            return reply;
        }

        return await Exchange().WaitAsync(timeout);
    }

    public async Task<CameraMode[]> Open(string deviceId)
    {
        await Stop();
        DeviceId = deviceId;
        AvailableModes = [];
        var token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        frames = new(token, true);
        try
        {
            var info = launch();
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.WindowStyle = ProcessWindowStyle.Hidden;
            info.RedirectStandardInput = true;
            info.RedirectStandardOutput = true;
            process = Process.Start(info) ?? throw new IOException("Capture host failed to start");
            var reply = await Send(new("open", Device: deviceId, Token: token), operationTimeout);
            Shared = reply.Shared;
            return AvailableModes = reply.Modes ?? [];
        }
        catch
        {
            await Abort();
            throw;
        }
    }

    public async Task Start(CameraOptions options)
    {
        if (process == null)
            await Open(options.DeviceId);
        try
        {
            var reply = await Send(new("start", Options: options), operationTimeout);
            Actual = reply.Actual;
            Shared = reply.Shared;
            readStop = new();
            var token = readStop.Token;
            var channel = frames!;
            var source = process!;
            reading = Task.Run(() =>
            {
                try
                {
                    while (!token.IsCancellationRequested)
                    {
                        channel.Wait();
                        if (token.IsCancellationRequested)
                            break;
                        var item = channel.Read();
                        if (item.Error != null)
                        {
                            Failed?.Invoke(item.Error);
                            break;
                        }

                        if (item.Frame is { } frame)
                        {
                            if (Actual is { } actual)
                                Actual = actual with
                                {
                                    Width = frame.Width,
                                    Height = frame.Height
                                };
                            Frame?.Invoke(frame with
                            {
                                Number = Interlocked.Increment(ref number)
                            });
                        }

                        if (source.HasExited)
                        {
                            Failed?.Invoke("Camera process exited unexpectedly");
                            break;
                        }
                    }
                }
                catch (Exception e)
                {
                    if (!token.IsCancellationRequested)
                        Failed?.Invoke(e.Message);
                }
            });
        }
        catch
        {
            await Abort();
            throw;
        }
    }

    async Task Cleanup(bool kill)
    {
        var p = process;
        process = null;
        readStop?.Cancel();
        try
        {
            if (p != null)
            {
                try
                {
                    if (kill && !p.HasExited)
                        try
                        {
                            p.Kill();
                        }
                        catch (InvalidOperationException) when (p.HasExited)
                        {
                        }

                    await p.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(3));
                }
                finally
                {
                    p.Dispose();
                }
            }
        }
        finally
        {
            if (reading != null)
                await reading;
            reading = null;
            readStop?.Dispose();
            readStop = null;
            frames?.Dispose();
            frames = null;
            Actual = null;
            Shared = false;
        }
    }

    async Task Abort()
    {
        LastStopForced = true;
        await Cleanup(true);
    }

    public async Task Stop()
    {
        LastStopForced = false;
        if (process == null)
        {
            await Cleanup(false);
            return;
        }

        readStop?.Cancel();
        try
        {
            await Send(new("stop"), stopTimeout);
            await process.WaitForExitAsync().WaitAsync(stopTimeout);
        }
        catch
        {
            LastStopForced = true;
        }

        await Cleanup(LastStopForced);
    }

    public async ValueTask DisposeAsync() => await Stop();
}
