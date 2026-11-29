using System.Globalization;
using System.IO;
using ApexCamera;

static class FirstRunChecks
{
    static void Check(bool value, string text)
    {
        if (!value)
            throw new Exception(text);
        Console.WriteLine("PASS " + text);
    }

    public static void Run(string root)
    {
        Check(
            InitialLanguage.Select("en", new("ru-RU")) == "en" && InitialLanguage.Select("ru", new("en-US")) == "ru",
            "installer language takes precedence over Windows only for initial preferences"
        );
        Check(
            InitialLanguage.Select(null, new("ru-RU")) == "ru" && InitialLanguage.Select(null, new("en-GB")) == "en" && InitialLanguage.Select("invalid", new("de-DE")) == "en",
            "portable defaults to the supported Windows UI language or English"
        );
        var path = Path.Combine(root, "first-run");
        var store = new SettingsStore(path);
        Check(
            store.InitializeFirstRun("en", new("ru-RU")) && store.Load().Ui.Language == "en" && !store.WelcomeSeen,
            "fresh preferences are initialized before the welcome guide"
        );
        store.Save(store.Load() with
        {
            Ui = store.Load().Ui with
            {
                Language = "ru"
            }
        });
        Check(
            !store.InitializeFirstRun("en", new("en-US")) && store.Load().Ui.Language == "ru",
            "reinstalling or upgrading never overwrites an existing language choice"
        );
        store.CompleteWelcome();
        store.ResetCurrent();
        Check(new SettingsStore(path).WelcomeSeen, "welcome completion survives restart and configuration reset");
        File.WriteAllText(Path.Combine(path, "install-language.txt"), "en\n");
        Check(
            InitialLanguage.ReadInstallation(path) == "en" && InitialLanguage.ReadInstallation(Path.Combine(path, "missing")) == "",
            "installation hint is optional and whitespace-safe"
        );
    }
}
