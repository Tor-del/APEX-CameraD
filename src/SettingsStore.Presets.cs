using System.IO;
using System.Text.Json;

namespace ApexCamera;

public sealed record PresetEntry(string Id, string Name)
{
    public override string ToString() => Name;
}

public sealed partial class SettingsStore
{
    sealed record PresetState(string? ActiveId = null, Dictionary<string, string>? Names = null);

    string PresetStatePath => Path.Combine(DirectoryPath, "presets.json");

    PresetState ReadPresetState()
    {
        try
        {
            return JsonSerializer.Deserialize<PresetState>(File.ReadAllText(PresetStatePath), JsonData.Options) ?? new();
        }
        catch
        {
            return new();
        }
    }

    public string? ActivePresetId
    {
        get
        {
            var id = ReadPresetState().ActiveId;
            return id != null && Presets().Contains(id) ? id : null;
        }
    }

    public PresetEntry[] ListPresets()
    {
        var state = ReadPresetState();
        return Presets()
            .Select(id => new PresetEntry(id, state.Names?.TryGetValue(id, out var name) == true && RecognitionRule.ValidLabel(name) ? name : id))
            .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }

    public string? EnsureActivePreset(Settings initial)
    {
        lock (writeLock)
        {
            if (ActivePresetId is { } active)
                return active;
            if (Presets().Length > 0)
                return null;
            var id = CreatePreset(initial.Ui.Language == "ru" ? "Основной" : "Default", initial);
            SelectPreset(id);
            return id;
        }
    }

    public string CreatePreset(string name, Settings settings)
    {
        if (!RecognitionRule.ValidLabel(name))
            throw new ArgumentException("Invalid preset name");
        lock (writeLock)
        {
            var id = "p" + Guid.NewGuid().ToString("N");
            SavePreset(id, settings);
            var state = ReadPresetState();
            var names = state.Names ?? [];
            names[id] = name.Trim();
            Write(PresetStatePath, state with
            {
                Names = names
            });
            return id;
        }
    }

    public void RenamePreset(string id, string name)
    {
        if (!RecognitionRule.ValidLabel(name) || !Presets().Contains(id))
            throw new ArgumentException("Invalid preset");
        lock (writeLock)
        {
            var state = ReadPresetState();
            var names = state.Names ?? [];
            names[id] = name.Trim();
            Write(PresetStatePath, state with
            {
                Names = names
            });
        }
    }

    public void SelectPreset(string id)
    {
        lock (writeLock)
        {
            _ = ReadPreset(id);
            Write(PresetStatePath, ReadPresetState() with
            {
                ActiveId = id
            });
        }
    }

    public void ClearActivePreset()
    {
        lock (writeLock)
            Write(PresetStatePath, ReadPresetState() with
            {
                ActiveId = null
            });
    }

    public void DeletePreset(string id)
    {
        lock (writeLock)
        {
            if (id == ActivePresetId)
                throw new InvalidOperationException("Select another preset before deletion");
            File.Delete(Path.Combine(DirectoryPath, "preset-" + SafeId(id) + ".json"));
            var state = ReadPresetState();
            state.Names?.Remove(id);
            Write(PresetStatePath, state);
        }
    }
}
