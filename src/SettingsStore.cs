using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;

namespace ApexCamera;

public sealed partial class SettingsStore
{
    static readonly object writeLock = new();

    public string DirectoryPath
    {
        get;
    }

    public SettingsStore(string? directory = null)
    {
        DirectoryPath = directory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "APEX CameraD");
        Directory.CreateDirectory(DirectoryPath);
        if (directory == null)
        {
            var acl = new DirectorySecurity();
            acl.SetAccessRuleProtection(true, false);
            var user = WindowsIdentity.GetCurrent().User!;
            acl.AddAccessRule(new FileSystemAccessRule(
                    user,
                    FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                    PropagationFlags.None,
                    AccessControlType.Allow
                ));
            acl.AddAccessRule(new FileSystemAccessRule(
                    new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
                    FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                    PropagationFlags.None,
                    AccessControlType.Allow
                ));
            new DirectoryInfo(DirectoryPath).SetAccessControl(acl);
        }
    }

    public Settings Load()
    {
        try
        {
            return (JsonSerializer.Deserialize<Settings>(File.ReadAllText(Path.Combine(DirectoryPath, "settings.json")), JsonData.Options) ?? new()).Normalize();
        }
        catch
        {
            return new();
        }
    }

    public Settings ResetCurrent()
    {
        var defaults = new Settings().Normalize();
        if (ActivePresetId != null)
        {
            var id = CreatePreset(defaults.Ui.Language == "ru" ? "Основной" : "Default", defaults);
            SelectPreset(id);
        }

        Save(defaults);
        return defaults;
    }

    public void Save(Settings settings)
    {
        lock (writeLock)
        {
            var normalized = settings.Normalize();
            Write(Path.Combine(DirectoryPath, "settings.json"), normalized);
            var active = ActivePresetId;
            if (active != null)
                SavePreset(active, normalized);
        }
    }

    public static void Write<T>(string path, T value)
    {
        lock (writeLock)
        {
            var tmp = path + ".tmp";
            using (var s = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(s, value, JsonData.Options);
                s.Flush(true);
            }

            File.Move(tmp, path, true);
        }
    }

    public string[] Presets() => System.IO.Directory.GetFiles(DirectoryPath, "preset-*.json").Select(Path.GetFileNameWithoutExtension).Select(x => x![7..]).ToArray();
    static string SafeId(string id) => System.Text.RegularExpressions.Regex.IsMatch(id, "^[a-zA-Z0-9_-]{1,64}$") ? id : throw new ArgumentException("Invalid preset ID");
    public void SavePreset(string id, Settings value) => Write(Path.Combine(DirectoryPath, "preset-" + SafeId(id) + ".json"), value.Normalize() with { Ui = new() });
    public Settings ReadPreset(string id) => (JsonSerializer.Deserialize<Settings>(File.ReadAllText(Path.Combine(DirectoryPath, "preset-" + SafeId(id) + ".json")), JsonData.Options) ?? throw new InvalidDataException()).Normalize();
}
