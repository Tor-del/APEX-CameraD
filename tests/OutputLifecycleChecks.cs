using System.IO;
using System.Runtime.InteropServices;
using ApexCamera;

static class OutputLifecycleChecks
{
    static void Check(bool ok, string text)
    {
        if (!ok)
            throw new Exception(text);
        Console.WriteLine("PASS " + text);
    }

    public static void Run(string root)
    {
        var render = new FrameCadence();
        var native = new FrameCadence();
        int delivered = 0;
        for (int i = 0; i < 300; i++)
        {
            double now = 1000 + i * 1000d / 30 + (i % 2 == 0 ? .7 : -.7);
            if (render.Take(now, 30) && native.Take(now, 30))
                delivered++;
        }

        Check(delivered == 300, "two output rate gates preserve a jittered 30-FPS source instead of halving it");
        var browser = new FrameCadence();
        var completionClock = new FrameCadence();
        int browserFrames = 0, completionFrames = 0;
        for (int i = 0; i < 300; i++)
        {
            double captured = 1000 + i * 1000d / 30;
            double renderMs = i % 2 == 0 ? 15 : 3;
            if (browser.Take(captured, 30))
                browserFrames++;
            if (completionClock.Take(captured + renderMs, 30))
                completionFrames++;
        }

        Check(
            browserFrames == 300 && completionFrames < browserFrames,
            "browser cadence follows capture timestamps so variable render cost cannot discard frames"
        );
        var limited = new FrameCadence();
        int count = Enumerable.Range(0, 600).Count(i => limited.Take(1000 + i * 1000d / 60, 30));
        Check(count is >= 299 and <= 301, "deadline cadence still caps a 60-FPS source to 30 FPS");
        Check(limited.Take(50000, 30) && !limited.Take(50000, 30), "idle output resumes once without a catch-up burst");
        var folder = Path.Combine(root, "component-files");
        Directory.CreateDirectory(folder);
        var dll = Path.Combine(folder, "APEXCameraD.VirtualCamera.dll");
        File.WriteAllText(dll, "test");
        int scheduled = 0;
        Check(
            !VirtualCameraComponentFiles.Retire(folder, dll, _ => scheduled++) && !File.Exists(dll) && scheduled == 0,
            "unloaded component files are deleted immediately"
        );
        File.WriteAllText(dll, "test");
        using (var held = new FileStream(dll, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Check(
                VirtualCameraComponentFiles.Retire(
                    folder,
                    dll,
                    path =>
                    {
                        if (path != dll)
                            throw new Exception("Wrong deferred path");
                        scheduled++;
                    }
                ) && scheduled == 1 && File.Exists(dll),
                "locked component deletion is deferred without an English file-lock exception"
            );
        }

        Check(
            !VirtualCameraComponentFiles.Retire(folder, dll, _ => scheduled++) && !VirtualCameraComponentFiles.Retire(folder, dll, _ => scheduled++),
            "component cleanup is safe to repeat after the receiver closes"
        );
        File.Copy(VirtualCameraDevice.BundledDll, dll);
        var library = NativeLibrary.Load(dll);
        try
        {
            Check(
                VirtualCameraComponentFiles.Retire(folder, dll, _ => scheduled++),
                "loaded native component images use deferred cleanup for Windows access-denied locks"
            );
        }
        finally
        {
            NativeLibrary.Free(library);
        }

        VirtualCameraComponentFiles.Retire(folder, dll, _ => scheduled++);
        bool escaped = false;
        try
        {
            VirtualCameraComponentFiles.Retire(folder, Path.Combine(root, "APEXCameraD.VirtualCamera.dll"), _ =>
            {
            });
        }
        catch (IOException)
        {
            escaped = true;
        }

        Check(escaped, "component cleanup refuses paths outside its installation directory");
    }
}
