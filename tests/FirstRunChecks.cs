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

        var startupPath = Path.Combine(root, "installer-startup");
        var startupStore = new SettingsStore(startupPath);
        startupStore.InitializeFirstRun("en", new("ru-RU"));
        var existing = startupStore.Load() with
        {
            Background = new(Mode: "blur", Blur: 24)
        };
        var preset = startupStore.CreatePreset("Existing preset", existing);
        startupStore.SelectPreset(preset);
        startupStore.Save(existing);
        bool? registered = null;
        StartupRegistration.EnableForInstallation(startupStore, enabled => registered = enabled);
        var persisted = new SettingsStore(startupPath).Load();
        Check(
            registered == true && persisted.Ui.StartWithWindows && persisted.Ui.Language == "en" && persisted.Background == existing.Background,
            "installer startup selection persists for the next launch without replacing other settings"
        );
        Check(
            startupStore.ActivePresetId == preset && !startupStore.ReadPreset(preset).Ui.StartWithWindows,
            "installer startup selection remains global and preserves the active preset"
        );

        startupStore.Save(persisted with
        {
            Ui = persisted.Ui with
            {
                StartWithWindows = false
            }
        });
        bool registrationFailed = false;
        try
        {
            StartupRegistration.EnableForInstallation(startupStore, _ => throw new IOException("Synthetic registry failure"));
        }
        catch (IOException)
        {
            registrationFailed = true;
        }
        Check(
            registrationFailed && !startupStore.Load().Ui.StartWithWindows,
            "failed installer startup registration does not persist an enabled preference"
        );
    }
}
