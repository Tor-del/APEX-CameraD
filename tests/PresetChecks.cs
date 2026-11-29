using System.IO;
using ApexCamera;

static class PresetChecks
{
    static void Check(bool value, string message)
    {
        if (!value)
            throw new Exception(message);
        Console.WriteLine("PASS " + message);
    }

    public static async Task Run(string root)
    {
        var path = Path.Combine(root, "auto-presets");
        var store = new SettingsStore(path);
        var original = new Settings
        {
            Ui = new(StartMinimized: true)
        };
        store.Save(original);
        var first = store.EnsureActivePreset(original);
        store.Save(original with
        {
            Effects = [EffectOptions.Create("sepia")]
        });
        Check(
            store.ReadPreset(first!).Effects.Single().Id == "sepia" && !store.ReadPreset(first).Ui.StartMinimized,
            "autosave updates the active preset without copying startup preferences"
        );
        var second = store.CreatePreset("Второй пресет", new()
        {
            Effects = [EffectOptions.Create("vignette")]
        });
        store.SelectPreset(second);
        store.Save(store.ReadPreset(second));
        Check(
            store.ReadPreset(first).Effects.Single().Id == "sepia" && store.Load().Effects.Single().Id == "vignette",
            "switching presets preserves the previous configuration"
        );
        var restored = new SettingsStore(path);
        Check(
            restored.EnsureActivePreset(restored.Load()) == second && restored.ListPresets().Length == 2,
            "active preset and names survive restart without creating another preset"
        );
        var copy = store.CreatePreset("Копия", store.ReadPreset(second));
        store.RenamePreset(copy, "Мой эфир");
        Check(
            store.ListPresets().Single(p => p.Id == copy).Name == "Мой эфир" && store.ReadPreset(copy).Effects.Single().Id == "vignette",
            "duplication and Unicode preset names persist"
        );
        store.DeletePreset(copy);
        Check(!store.Presets().Contains(copy) && store.ActivePresetId == second, "deleting an inactive preset preserves the active one");
        bool protectedActive = false;
        try
        {
            store.DeletePreset(second);
        }
        catch (InvalidOperationException)
        {
            protectedActive = true;
        }

        Check(protectedActive && store.Presets().Contains(second), "the active preset cannot be deleted before selecting its replacement");
        var saved = File.ReadAllBytes(Path.Combine(path, "preset-" + second + ".json"));
        store.ResetCurrent();
        Check(
            store.ActivePresetId != second && store.Load().Effects.Length == 0 && saved.SequenceEqual(File.ReadAllBytes(Path.Combine(path, "preset-" + second + ".json"))),
            "reset creates a clean active preset without overwriting saved presets"
        );
        store.ClearActivePreset();
        var detached = new SettingsStore(path);
        Check(detached.EnsureActivePreset(detached.Load()) == null, "unchecked preset remains inactive after restart");
        var preserved = File.ReadAllBytes(Path.Combine(path, "preset-" + second + ".json"));
        detached.Save(new()
        {
            Effects = [EffectOptions.Create("aura")]
        });
        Check(
            detached.Load().Effects.Single().Id == "aura" && preserved.SequenceEqual(File.ReadAllBytes(Path.Combine(path, "preset-" + second + ".json"))),
            "no active preset saves working settings without overwriting presets"
        );
        var steps = new List<string>();
        Task Step(string label)
        {
            steps.Add(label);
            return Task.CompletedTask;
        }

        await CaptureReconfiguration.Run(true, () => Step("stop"), () => Step("change"), () => Step("start"));
        Check(steps.SequenceEqual(new[] { "stop", "change", "start" }), "running capture is stopped before changes and restarted afterwards");
        steps.Clear();
        await CaptureReconfiguration.Run(false, () => Step("stop"), () => Step("change"), () => Step("start"));
        Check(steps.SequenceEqual(new[] { "change" }), "changing a stopped camera never starts capture");
        steps.Clear();
        try
        {
            await CaptureReconfiguration.Run(true, () => Step("stop"), () => throw new IOException("failed change"), () => Step("start"));
        }
        catch (IOException)
        {
        }

        Check(steps.SequenceEqual(new[] { "stop" }), "a failed camera change does not start capture with partial settings");
    }
}
