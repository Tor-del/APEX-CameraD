using System.Diagnostics;
using System.IO;
using ApexCamera;

static class VirtualCameraHostChecks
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
            info.ArgumentList.Add(typeof(VirtualCameraHostChecks).Assembly.Location);
        foreach (var arg in new[] {
            "--test-vcam-host",
            Environment.ProcessId.ToString(),
            mode
        }

        )
            info.ArgumentList.Add(arg);
        return info;
    }

    public static async Task Run()
    {
        var normal = await VirtualCameraHost.Start("synthetic", "mutex", Child("normal"));
        Check(!await normal.Stop(), "virtual camera helper exits gracefully without system registration");
        var hung = await VirtualCameraHost.Start("synthetic", "mutex", Child("hang-stop"), stopTimeout: TimeSpan.FromMilliseconds(200));
        var stopped = hung.Stop();
        await stopped.WaitAsync(TimeSpan.FromSeconds(5));
        Check(stopped.Result, "blocked native stop is bounded by terminating only its helper process");
        bool failed = false;
        try
        {
            await VirtualCameraHost.Start("synthetic", "mutex", Child("fail"));
        }
        catch (IOException e)
        {
            failed = e.Message == "Synthetic startup failure";
        }

        Check(failed, "virtual camera startup errors reach the desktop");
        bool timedOut = false;
        try
        {
            await VirtualCameraHost.Start("synthetic", "mutex", Child("hang-start"), startupTimeout: TimeSpan.FromSeconds(1));
        }
        catch (TimeoutException)
        {
            timedOut = true;
        }

        Check(timedOut, "blocked native startup is bounded and its helper is reaped");
        var restarted = await VirtualCameraHost.Start("synthetic", "mutex", Child("normal"));
        Check(!await restarted.Stop(), "virtual camera can start again after a forced helper stop");
    }
}
