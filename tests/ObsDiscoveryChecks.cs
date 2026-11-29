using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using ApexCamera;

static class ObsDiscoveryChecks
{
    static void Check(bool ok, string text)
    {
        if (!ok)
            throw new Exception(text);
        Console.WriteLine("PASS " + text);
    }

    public static void Run(string root)
    {
        string folder = Path.Combine(root, "obs-config");
        Directory.CreateDirectory(Path.Combine(folder, "plugin_config", "obs-websocket"));
        string file = Path.Combine(folder, "plugin_config", "obs-websocket", "config.json");
        File.WriteAllText(file, "{\"server_port\":4466,\"server_enabled\":true,\"server_password\":\"fixture-only\"}");
        var credentials = ObsDiscovery.ReadCredentials(folder);
        Check(
            credentials is { Port: 4466, Enabled: true, Password: "fixture-only" } && !credentials.ToString().Contains("fixture-only"),
            "OBS settings are read from the selected config without putting the password into display text"
        );
        File.WriteAllText(file, "{\"server_port\":99999}");
        Check(ObsDiscovery.ReadCredentials(folder) == null, "invalid OBS ports are rejected");
        File.WriteAllText(file, "{\"server_enabled\":false,\"server_port\":4455,\"server_password\":\"\",\"custom\":\"preserved\"}");
        var enabled = ObsControlSetup.Configure(folder);
        using (var configured = JsonDocument.Parse(File.ReadAllText(file)))
        {
            Check(
                enabled.Enabled && enabled.Password.Length >= 32 && configured.RootElement.GetProperty("auth_required").GetBoolean() && configured.RootElement.GetProperty("custom").GetString() == "preserved",
                "automatic OBS control setup enables authenticated access and preserves unrelated settings"
            );
        }

        Check(
            File.Exists(file + ".apex-backup") && ObsControlSetup.Configure(folder).Password == enabled.Password,
            "automatic OBS setup creates an original backup and leaves an enabled server unchanged"
        );
        var selected = new ObsTarget
        {
            ProcessId = 1,
            ConfigRoot = folder
        };
        Check(
            ObsControlSetup.SharedConfig([selected, new() { ProcessId = 2, ConfigRoot = folder }], selected) && !ObsControlSetup.SharedConfig([selected, new() { ProcessId = 2, ConfigRoot = Path.Combine(root, "other") }], selected),
            "automatic OBS setup detects other running copies sharing the same config"
        );
        var args = ObsDiscovery.SplitArguments("\"C:\\OBS Studio\\bin\\64bit\\obs64.exe\" --portable --websocket_port 4466 --websocket_password \"fixture password\"");
        Check(
            args[0].Contains("OBS Studio") && args[^1] == "fixture password" && args.Contains("--portable"),
            "OBS command-line overrides preserve quoted paths and passwords"
        );
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        Check(
            ObsDiscovery.OwnsPort(Environment.ProcessId, port) == true && ObsDiscovery.OwnsPort(Environment.ProcessId + 100000, port) == false,
            "OBS port ownership checks distinguish the selected process from another instance"
        );
        using var export = JsonDocument.Parse(ObsSceneExport.Browser("http://127.0.0.1:17381/obs#token=fixture", 1280, 720));
        var sources = export.RootElement.GetProperty("sources");
        var browser = sources[0];
        var scene = sources[1];
        Check(
            browser.GetProperty("settings").GetProperty("width").GetInt32() == 1280 && scene.GetProperty("settings").GetProperty("items")[0].GetProperty("source_uuid").GetString() == browser.GetProperty("uuid").GetString(),
            "OBS export contains a correctly sized browser and a scene reference to the same source"
        );
    }
}
