using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace ApexCamera;

public static class ObsControlSetup
{
    public static bool SharedConfig(IEnumerable<ObsTarget> targets, ObsTarget selected) => targets.Any(t => t.Running && t.ProcessId != selected.ProcessId && Path.GetFullPath(t.ConfigRoot).Equals(Path.GetFullPath(selected.ConfigRoot), StringComparison.OrdinalIgnoreCase));

    static int FreePort(int preferred)
    {
        try
        {
            using var listener = new TcpListener(IPAddress.Loopback, preferred);
            listener.ExclusiveAddressUse = true;
            listener.Start();
            return preferred;
        }
        catch (SocketException)
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }
    }

    public static ObsCredentials Configure(string root, int? preferredPort = null)
    {
        string path = Path.Combine(root, "plugin_config", "obs-websocket", "config.json");
        var existing = ObsDiscovery.ReadCredentials(root);
        if (existing?.Enabled == true)
            return existing;
        JsonObject config = File.Exists(path) ? JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? throw new IOException("OBS config is not a JSON object") : new();
        int port = FreePort(preferredPort is >= 1 and <= 65535 ? preferredPort.Value : existing?.Port ?? 4455);
        string password = existing?.Password ?? "";
        if (string.IsNullOrWhiteSpace(password))
            password = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        config["server_enabled"] = true;
        config["server_port"] = port;
        config["auth_required"] = true;
        config["server_password"] = password;
        config["first_load"] = false;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (File.Exists(path) && !File.Exists(path + ".apex-backup"))
            File.Copy(path, path + ".apex-backup");
        string temporary = path + ".apex-" + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(temporary, config.ToJsonString(JsonData.Options));
            File.Move(temporary, path, true);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }

        return ObsDiscovery.ReadCredentials(root) ?? throw new IOException("OBS control settings could not be read");
    }

    public static async Task<int?> Start(ObsTarget selected, bool restart, CancellationToken token)
    {
        if (SharedConfig(ObsDiscovery.Find(), selected))
            throw new IOException("Other OBS windows use the same config. Close those windows before enabling control, or choose an already connected OBS window.");
        if (restart && selected.ProcessId is { } pid)
        {
            Process? process = null;
            try
            {
                process = Process.GetProcessById(pid);
            }
            catch (ArgumentException)
            {
            }

            using (process)
            {
                if (process != null && !process.HasExited)
                {
                    if (selected.StartTimeUtcTicks != 0 && process.StartTime.ToUniversalTime().Ticks != selected.StartTimeUtcTicks)
                        throw new IOException("The selected OBS process changed. Refresh the window list.");
                    if (!process.CloseMainWindow())
                        throw new IOException("OBS could not be closed normally. Close its window and retry.");
                    try
                    {
                        await process.WaitForExitAsync(token).WaitAsync(TimeSpan.FromSeconds(25), token);
                    }
                    catch (TimeoutException)
                    {
                        throw new IOException("OBS is waiting to close. Confirm closing in OBS, then retry. The process was not forced to stop.");
                    }
                }
            }
        }

        token.ThrowIfCancellationRequested();
        if (ObsDiscovery.Find()
            .Any(t => t.Running && Path.GetFullPath(t.ConfigRoot).Equals(Path.GetFullPath(selected.ConfigRoot), StringComparison.OrdinalIgnoreCase)))
            throw new IOException("OBS is still using this config. Wait for it to close and retry.");
        var config = Configure(selected.ConfigRoot, selected.PortOverride);
        token.ThrowIfCancellationRequested();
        return ObsDiscovery.Launch(selected, config.Port, restart);
    }
}
