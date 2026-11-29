using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace ApexCamera;

// Credentials stay in memory and are never included in diagnostics or ToString().
public sealed class ObsTarget
{
    public int? ProcessId
    {
        get; init;
    }
    public string Executable { get; init; } = "";
    public string ConfigRoot { get; init; } = "";
    public string WindowTitle { get; init; } = "";
    public int? PortOverride
    {
        get; init;
    }
    public string? PasswordOverride
    {
        get; init;
    }
    public string[] StartArguments { get; init; } = [];
    public long StartTimeUtcTicks
    {
        get; init;
    }

    public bool Running => ProcessId != null;

    public string Label => Running ? $"{(WindowTitle.Length > 0 ? WindowTitle : "OBS Studio")} · PID {ProcessId}" : "OBS Studio";

    public override string ToString() => Label;
}

public sealed class ObsCredentials
{
    public int Port { get; init; } = 4455;
    public string Password { get; init; } = "";
    public bool Enabled
    {
        get; init;
    }

    public override string ToString() => "OBS connection settings";
}

public static class ObsDiscovery
{
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CommandLineToArgvW(string commandLine, out int count);
    [DllImport("kernel32.dll")]
    static extern IntPtr LocalFree(IntPtr memory);
    [DllImport("iphlpapi.dll")]
    static extern uint GetExtendedTcpTable(IntPtr table, ref int length, bool order, int family, int tableClass, uint reserved);

    public static string[] SplitArguments(string commandLine)
    {
        var ptr = CommandLineToArgvW(commandLine, out int count);
        if (ptr == IntPtr.Zero)
            return [];
        try
        {
            return Enumerable.Range(0, count).Select(i => Marshal.PtrToStringUni(Marshal.ReadIntPtr(ptr, i * IntPtr.Size)) ?? "").ToArray();
        }
        finally
        {
            LocalFree(ptr);
        }
    }

    static string[] Arguments(int pid)
    {
        object? locator = null, service = null, results = null;
        try
        {
            var type = Type.GetTypeFromProgID("WbemScripting.SWbemLocator");
            if (type == null)
                return [];
            locator = Activator.CreateInstance(type);
            service = ((dynamic)locator!).ConnectServer(".", @"root\cimv2");
            results = ((dynamic)service).ExecQuery("SELECT CommandLine FROM Win32_Process WHERE ProcessId = " + pid);
            foreach (var item in (System.Collections.IEnumerable)results)
            {
                try
                {
                    string? line = ((dynamic)item).CommandLine;
                    return line == null ? [] : SplitArguments(line);
                }
                finally
                {
                    if (Marshal.IsComObject(item))
                        Marshal.ReleaseComObject(item);
                }
            }

            return [];
        }
        catch
        {
            return [];
        }
        finally
        {
            foreach (var item in new[] {
                results,
                service,
                locator
            }

            )
                if (item != null && Marshal.IsComObject(item))
                    Marshal.ReleaseComObject(item);
        }
    }

    public static bool? OwnsPort(int pid, int port)
    {
        int length = 0;
        if (GetExtendedTcpTable(IntPtr.Zero, ref length, false, 2, 3, 0) != 122 || length < 4)
            return null;
        var ptr = Marshal.AllocHGlobal(length);
        try
        {
            if (GetExtendedTcpTable(ptr, ref length, false, 2, 3, 0) != 0)
                return null;
            int count = Marshal.ReadInt32(ptr);
            for (int i = 0; i < count; i++)
            {
                int offset = 4 + i * 24;
                int raw = Marshal.ReadInt32(ptr, offset + 8);
                int localPort = ((raw & 255) << 8) | ((raw >> 8) & 255);
                if (localPort == port)
                    return Marshal.ReadInt32(ptr, offset + 20) == pid;
            }

            return false;
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    public static string UserConfig => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "obs-studio");

    public static ObsCredentials? ReadCredentials(string root)
    {
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "plugin_config", "obs-websocket", "config.json")));
            var d = json.RootElement;
            if (d.ValueKind != JsonValueKind.Object)
                return null;
            int port = d.TryGetProperty("server_port", out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out int n) ? n : 4455;
            if (port is < 1 or > 65535)
                return null;
            return new()
            {
                Port = port,
                Enabled = d.TryGetProperty("server_enabled", out var e) && e.ValueKind == JsonValueKind.True,
                Password = d.TryGetProperty("server_password", out var password) && password.ValueKind == JsonValueKind.String ? password.GetString() ?? "" : ""
            };
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static string RootFor(string executable, bool portable = false)
    {
        var bin = Path.GetDirectoryName(executable)!;
        var root = Path.GetFullPath(Path.Combine(bin, "../.."));
        return portable || new[] {
            root,
            bin
        }.Any(p => File.Exists(Path.Combine(p, "portable_mode.txt")) || File.Exists(Path.Combine(p, "obs_portable_mode"))) ? Path.Combine(root, "config", "obs-studio") : UserConfig;
    }

    public static ObsTarget[] Find()
    {
        var targets = new List<ObsTarget>();
        foreach (string name in new[] {
            "obs64",
            "obs32"
        }

        )
            foreach (var process in Process.GetProcessesByName(name))
            {
                using (process)
                {
                    try
                    {
                        string? executable = process.MainModule?.FileName;
                        if (executable != null)
                        {
                            var args = Arguments(process.Id);
                            string? Option(string key)
                            {
                                int index = Array.IndexOf(args, key);
                                return index >= 0 && index + 1 < args.Length ? args[index + 1] : args.FirstOrDefault(a => a.StartsWith(key + "=", StringComparison.Ordinal))?[(key.Length + 1)..];
                            }

                            targets.Add(new()
                            {
                                ProcessId = process.Id,
                                Executable = executable,
                                WindowTitle = process.MainWindowTitle,
                                StartArguments = args.Skip(1).ToArray(),
                                StartTimeUtcTicks = process.StartTime.ToUniversalTime().Ticks,
                                ConfigRoot = RootFor(executable, args.Contains("--portable") || args.Contains("-p")),
                                PortOverride = int.TryParse(Option("--websocket_port"), out int port) ? port : null,
                                PasswordOverride = Option("--websocket_password")
                            });
                        }
                    }
                    catch (System.ComponentModel.Win32Exception)
                    {
                    }
                    catch (InvalidOperationException)
                    {
                    }
                }
            }

        if (targets.Count > 0)
            return targets.OrderBy(t => t.ProcessId).ToArray();
        var candidates = new List<string>();
        foreach (var hive in new[] {
            Registry.CurrentUser,
            Registry.LocalMachine
        }

        )
        {
            try
            {
                using var key = hive.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\obs64.exe");
                if (key?.GetValue(null) is string path)
                    candidates.Add(path);
            }
            catch (System.Security.SecurityException)
            {
            }
        }

        candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "obs-studio", "bin", "64bit", "obs64.exe"));
        var found = candidates.FirstOrDefault(File.Exists);
        return found == null ? [] : [new()
        {
            Executable = found,
            ConfigRoot = RootFor(found)
        }

        ];
    }

    public static int? Launch(ObsTarget target, int? port = null, bool restarting = false)
    {
        var start = new ProcessStartInfo(target.Executable)
        {
            UseShellExecute = true,
            WorkingDirectory = Path.GetDirectoryName(target.Executable)!
        };
        for (int i = 0; i < target.StartArguments.Length; i++)
        {
            string arg = target.StartArguments[i];
            if (port != null && arg == "--websocket_port")
            {
                i++;
                continue;
            }

            if (port != null && arg.StartsWith("--websocket_port=", StringComparison.Ordinal))
                continue;
            if (restarting && arg is "--startstreaming" or "--startrecording" or "--startreplaybuffer" or "--startvirtualcam")
                continue;
            start.ArgumentList.Add(arg);
        }

        if (port != null)
        {
            start.ArgumentList.Add("--websocket_port");
            start.ArgumentList.Add(port.Value.ToString());
        }

        using var process = Process.Start(start);
        return process?.Id;
    }
}
