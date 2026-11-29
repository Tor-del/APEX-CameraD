using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace ApexCamera;

public interface ICameraBackend : IAsyncDisposable
{
    event Action<RawFrame>? Frame;
    event Action<string>? Failed;

    CameraMode? Actual
    {
        get;
    }

    bool Shared
    {
        get;
    }

    Task<CameraMode[]> Open(string device);
    Task Start(CameraOptions options);
    Task Stop();
}

public static class CameraConflict
{
    public const int SharingHResult = unchecked((int)0xC00D3704);

    public static bool IsSharingError(int value) => value == SharingHResult || value == unchecked((int)0x80070020);
    public static string Message(string error, bool en) => error == "camera_conflict" ? (en ? "Another application took control of the camera. Close its physical-camera preview or select APEX CameraD there, then start capture again." : "Камера недоступна. Вероятно, её использует другое приложение. Закройте в нём предпросмотр физической камеры или выберите APEX CameraD, затем запустите захват снова.") : error == "camera_stalled" ? (en ? "The camera stopped delivering frames. It may be in use by another application. Start capture again when it is available." : "Камера перестала отдавать кадры. Возможно, она занята другим приложением. Запустите захват снова, когда камера освободится.") : error;
}

public sealed record CaptureCommand(string Action, string? Device = null, CameraOptions? Options = null, string? Token = null);

public sealed record CaptureReply(CameraMode[]? Modes = null, CameraMode? Actual = null, bool Shared = false, string? Error = null);

public static class CameraCaptureHost
{
    public static int RunSta(int parentId, Func<ICameraBackend>? create = null)
    {
        int result = 1;
        void Pump()
        {
            var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(dispatcher));
            dispatcher.BeginInvoke(async () =>
            {
                try
                {
                    result = await Run(parentId, create);
                }
                catch
                {
                    result = 1;
                }
                finally
                {
                    dispatcher.BeginInvokeShutdown(System.Windows.Threading.DispatcherPriority.Send);
                }
            });
            System.Windows.Threading.Dispatcher.Run();
        }

        if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
            Pump();
        else
        {
            var thread = new Thread(Pump)
            {
                Name = "Capture STA"
            };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
        }

        return result;
    }

    public static async Task<int> Run(int parentId, Func<ICameraBackend>? create = null)
    {
        using var ended = new CancellationTokenSource();
        var token = ended.Token;
        _ = Task.Run(async () =>
        {
            try
            {
                using var parent = Process.GetProcessById(parentId);
                await parent.WaitForExitAsync(token);
                Environment.Exit(0);
            }
            catch (OperationCanceledException)
            {
            }
            catch
            {
                Environment.Exit(0);
            }
        });
        using var input = new StreamReader(Console.OpenStandardInput());
        using var output = new StreamWriter(Console.OpenStandardOutput())
        {
            AutoFlush = true
        };
        CaptureFrameChannel? frames = null;
        var camera = (create ?? (() => new WindowsCameraCapture()))();
        camera.Frame += frame => frames?.Write(frame);
        camera.Failed += error => frames?.Fail(error);
        try
        {
            while (await input.ReadLineAsync() is { } line)
            {
                var request = JsonSerializer.Deserialize<CaptureCommand>(line) ?? throw new InvalidDataException();
                try
                {
                    CaptureReply reply;
                    switch (request.Action)
                    {
                        case "open":
                            frames = new(request.Token ?? throw new InvalidDataException(), false);
                            reply = new(Modes: await camera.Open(request.Device ?? ""), Shared: camera.Shared);
                            break;
                        case "start":
                            frames?.ClearFailure();
                            await camera.Start(request.Options ?? throw new InvalidDataException());
                            reply = new(Actual: camera.Actual, Shared: camera.Shared);
                            break;
                        case "stop":
                            await camera.Stop();
                            await output.WriteLineAsync(JsonSerializer.Serialize(new CaptureReply()));
                            return 0;
                        default:
                            throw new InvalidDataException("Unknown capture command");
                    }

                    await output.WriteLineAsync(JsonSerializer.Serialize(reply));
                }
                catch (Exception e)
                {
                    await output.WriteLineAsync(JsonSerializer.Serialize(new CaptureReply(Error: e.Message)));
                }
            }

            return 0;
        }
        finally
        {
            try
            {
                await camera.DisposeAsync();
            }
            finally
            {
                frames?.Dispose();
                ended.Cancel();
            }
        }
    }
}
