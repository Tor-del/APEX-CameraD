using System.Globalization;
using System.IO;

namespace ApexCamera;

public static class InitialLanguage
{
    public static string Select(string? installedLanguage, CultureInfo systemLanguage) => installedLanguage?.Trim() switch
    {
        "ru" => "ru",
        "en" => "en",
        _ => systemLanguage.TwoLetterISOLanguageName == "ru" ? "ru" : "en"
    };

    public static string ReadInstallation(string directory)
    {
        try
        {
            return File.ReadAllText(Path.Combine(directory, "install-language.txt")).Trim();
        }
        catch (IOException)
        {
            return "";
        }
        catch (UnauthorizedAccessException)
        {
            return "";
        }
    }
}

public sealed partial class SettingsStore
{
    public bool InitializeFirstRun(string? installedLanguage = null, CultureInfo? systemLanguage = null)
    {
        lock (writeLock)
        {
            if (File.Exists(Path.Combine(DirectoryPath, "settings.json")))
                return false;
            Save(new()
            {
                Ui = new(Language: InitialLanguage.Select(installedLanguage, systemLanguage ?? CultureInfo.CurrentUICulture))
            });
            return true;
        }
    }

    public bool WelcomeSeen => File.Exists(Path.Combine(DirectoryPath, "welcome-seen.json"));

    public void CompleteWelcome() => Write(Path.Combine(DirectoryPath, "welcome-seen.json"), new { completed = true });
}
