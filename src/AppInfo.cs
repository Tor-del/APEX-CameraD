using System.Diagnostics;
using Microsoft.Win32;

namespace ApexCamera;

public static class AppInfo
{
    public const string Repository = "https://github.com/Tor-del/APEX-CameraD";

    public static string Version => typeof(AppInfo).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";

    public static void OpenLink(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != "https" || uri.Host != "github.com")
            throw new ArgumentException("Invalid GitHub URL");
        Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
    }
}

public static class StartupRegistration
{
    public static void EnableForInstallation(SettingsStore store, Action<bool>? updateRegistration = null)
    {
        var settings = store.Load();
        (updateRegistration ?? Set)(true);
        store.Save(settings with
        {
            Ui = settings.Ui with
            {
                StartWithWindows = true
            }
        });
    }

    public static string Command(string executable, string? assembly = null) => "\"" + executable + "\"" + (assembly == null ? "" : " \"" + assembly + "\"") + " --startup";

    public static void Set(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        if (enabled)
        {
            var executable = Environment.ProcessPath ?? throw new InvalidOperationException("Executable path unavailable");
            key.SetValue(
                "APEX CameraD",
                Command(
                    executable,
                    System.IO.Path.GetFileNameWithoutExtension(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase) ? typeof(AppInfo).Assembly.Location : null
                ),
                RegistryValueKind.String
            );
        }
        else
            key.DeleteValue("APEX CameraD", false);
    }
}
