using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using ApexCamera;

static class NativeStreamProbe
{
    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
    delegate int Probe(string file, string mutex, bool nv12, int width, int height, int fps, [Out] byte[] pixels, uint bytes);

    public static void Child(bool nv12, int width = 1280, int height = 720, int fps = 30)
    {
        var library = NativeLibrary.Load(VirtualCameraDevice.BundledDll);
        try
        {
            var probe = Marshal.GetDelegateForFunctionPointer<Probe>(NativeLibrary.GetExport(library, "ApexVcamTestStream"));
            var data = new byte[width * height * (nv12 ? 3 : 8) / 2];
            Marshal.ThrowExceptionForHR(probe("", "", nv12, width, height, fps, data, (uint)data.Length));
            if (nv12 ? data[0] != 16 || data[^1] != 128 : data.Any(b => b != 0))
                throw new Exception("Unexpected native fallback frame");
        }
        finally
        {
            NativeLibrary.Free(library);
        }
    }

    public static async Task Run()
    {
        foreach (var shape in new[] {
            new VirtualVideoFormat(),
            new(1920, 1080, 60),
            new(720, 1280, 30),
            new(1600, 900, 30),
            new(900, 1600, 30)
        }

        )
            foreach (var format in new[] {
                "NV12",
                "RGB32"
            }

            )
            {
                var executable = Environment.ProcessPath!;
                var info = new ProcessStartInfo(executable)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    RedirectStandardError = true
                };
                if (Path.GetFileNameWithoutExtension(executable) == "dotnet")
                    info.ArgumentList.Add(typeof(NativeStreamProbe).Assembly.Location);
                info.ArgumentList.Add("--test-native-stream");
                info.ArgumentList.Add(format);
                info.ArgumentList.Add(shape.Width.ToString());
                info.ArgumentList.Add(shape.Height.ToString());
                info.ArgumentList.Add(shape.Fps.ToString());
                using var child = Process.Start(info)!;
                try
                {
                    await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
                    if (child.ExitCode != 0)
                        throw new Exception(await child.StandardError.ReadToEndAsync());
                    Console.WriteLine("PASS native " + shape.Label + " " + format + " source starts, delivers a sample and stops without registration or source-lock recursion");
                }
                catch
                {
                    if (!child.HasExited)
                        child.Kill();
                    await child.WaitForExitAsync();
                    throw;
                }
            }
    }
}
