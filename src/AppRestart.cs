using System.Diagnostics;

namespace ApexCamera;

public static class AppRestart
{
    public static ProcessStartInfo StartInfo(string executable, int parentPid, string? assembly = null)
    {
        var info = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = AppContext.BaseDirectory
        };
        if (assembly != null)
            info.ArgumentList.Add(assembly);
        info.ArgumentList.Add("--restart-after");
        info.ArgumentList.Add(parentPid.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return info;
    }

    public static string[] WaitForPreviousInstance(string[] args)
    {
        if (args.Length < 2 || args[0] != "--restart-after")
            return args;
        if (!int.TryParse(args[1], out var pid) || pid <= 0 || pid == Environment.ProcessId)
            throw new ArgumentException("Invalid restart process ID");
        try
        {
            using var parent = Process.GetProcessById(pid);
            if (!parent.WaitForExit(30000))
                throw new TimeoutException("Previous application instance did not exit");
        }
        catch (ArgumentException)
        { /* Parent has already exited. */
        }
        catch (InvalidOperationException)
        { /* Process exited before its handle was opened. */
        }

        return args[2..];
    }
}
