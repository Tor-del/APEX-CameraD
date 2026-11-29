using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace ApexCamera;

// Windows camera service calls may never return. Only this disposable child
// process owns the native controller; the desktop never holds its lock in COM.
public sealed class VirtualCameraHost : IAsyncDisposable
{
    readonly Process process;
    readonly TimeSpan stopTimeout;

    VirtualCameraHost(Process process, TimeSpan stopTimeout)
    {
        this.process = process;
        this.stopTimeout = stopTimeout;
    }

    public static ProcessStartInfo StartInfo()
    {
        var executable = Environment.ProcessPath ?? throw new IOException("Executable unavailable");
        var info = new ProcessStartInfo(executable);
        if (Path.GetFileNameWithoutExtension(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            info.ArgumentList.Add(typeof(VirtualCameraHost).Assembly.Location);
        info.ArgumentList.Add("--vcam-host");
        info.ArgumentList.Add(Environment.ProcessId.ToString());
        return info;
    }

    public static async Task<VirtualCameraHost> Start(
        string file,
        string mutex,
        ProcessStartInfo? info = null,
        TimeSpan? startupTimeout = null,
        TimeSpan? stopTimeout = null,
        VirtualVideoFormat? format = null
    )
    {
        format ??= new();
        format.Validate();
        info ??= StartInfo();
        info.UseShellExecute = false;
        info.CreateNoWindow = true;
        info.WindowStyle = ProcessWindowStyle.Hidden;
        info.RedirectStandardInput = true;
        info.RedirectStandardOutput = true;
        var process = Process.Start(info) ?? throw new IOException("Virtual camera host failed to start");
        var host = new VirtualCameraHost(process, stopTimeout ?? TimeSpan.FromSeconds(5));
        try
        {
            await process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new string[] { file, mutex, format.Width.ToString(), format.Height.ToString(), format.Fps.ToString() }));
            await process.StandardInput.FlushAsync();
            var response = await process.StandardOutput.ReadLineAsync().WaitAsync(startupTimeout ?? TimeSpan.FromSeconds(20));
            if (response != "OK")
                throw new IOException(response == null ? "Virtual camera host exited during startup" : JsonSerializer.Deserialize<string>(response));
            return host;
        }
        catch
        {
            await host.Terminate();
            process.Dispose();
            throw;
        }
    }

    async Task Terminate()
    {
        if (!process.HasExited)
            process.Kill();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(3));
    }

    public async Task<bool> Stop()
    {
        bool forced = false;
        try
        {
            if (!process.HasExited)
            {
                await process.StandardInput.WriteLineAsync("stop");
                await process.StandardInput.FlushAsync();
                await process.WaitForExitAsync().WaitAsync(stopTimeout);
            }
        }
        catch (TimeoutException)
        {
            forced = true;
            await Terminate();
        }
        catch (IOException)
        {
            await Terminate();
        }
        finally
        {
            process.Dispose();
        }

        return forced;
    }

    public async ValueTask DisposeAsync() => await Stop();

    public static int Run(int parentId, Action<string, string> start, Action stop, Action<VirtualVideoFormat>? configure = null)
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
        try
        {
            var request = JsonSerializer.Deserialize<string[]>(input.ReadLine() ?? "");
            if (request?.Length != 5 || !int.TryParse(request[2], out var width) || !int.TryParse(request[3], out var height) || !int.TryParse(request[4], out var fps))
                throw new InvalidDataException("Invalid camera host request");
            var format = new VirtualVideoFormat(width, height, fps);
            format.Validate();
            configure?.Invoke(format);
            start(request[0], request[1]);
            output.WriteLine("OK");
            input.ReadLine();
            stop();
            return 0;
        }
        catch (Exception e)
        {
            output.WriteLine(JsonSerializer.Serialize(e.Message));
            return 1;
        }
        finally
        {
            ended.Cancel();
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
    delegate int StartNative(string file, string mutex, int width, int height, int fps, out nint handle);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate void StopNative(nint handle);

    public static int RunNative(int parentId)
    {
        nint library = 0, handle = 0;
        StopNative? stop = null;
        var format = new VirtualVideoFormat();
        try
        {
            return Run(
                parentId,
                (file, mutex) =>
                {
                    library = NativeLibrary.Load(VirtualCameraDevice.BundledDll);
                    stop = Marshal.GetDelegateForFunctionPointer<StopNative>(NativeLibrary.GetExport(library, "ApexVcamStop"));
                    var start = Marshal.GetDelegateForFunctionPointer<StartNative>(NativeLibrary.GetExport(library, "ApexVcamStart"));
                    Marshal.ThrowExceptionForHR(start(file, mutex, format.Width, format.Height, format.Fps, out handle));
                },
                () =>
                {
                    if (handle != 0)
                        stop!(handle);
                    handle = 0;
                },
                value => format = value
            );
        }
        finally
        {
            if (library != 0)
                NativeLibrary.Free(library);
        }
    }
}
