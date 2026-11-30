using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace ApexCamera;

public static class BuildFeatures
{
    public static bool EnableDirectUpdates =>
#if DIRECT_UPDATES
        true;
#else
        false;
#endif

    public static void RequireDirectUpdates()
    {
        if (!EnableDirectUpdates)
            throw new NotSupportedException("Direct updates are disabled in this build.");
    }
}

public sealed record UpdateProgress(long Received, long? Total);

/// <summary>One operation per application, including the handoff to Setup.</summary>
public sealed class DirectUpdates : IDisposable
{
    const long MaxInstallerBytes = 1_500_000_000;
    const int MaxChecksumBytes = 64_000;
    static int active;
    readonly HttpClient http;
    readonly bool ownsHttp;

    public DirectUpdates(HttpClient? transport = null)
    {
        ownsHttp = transport == null;
        http = transport ?? new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
        if (ownsHttp)
        {
            http.Timeout = Timeout.InfiniteTimeSpan;
            http.DefaultRequestHeaders.UserAgent.ParseAdd("APEX-CameraD/" + AppInfo.Version);
        }
    }

    public static bool IsAllowedDownload(Uri uri) => uri.IsAbsoluteUri && uri.Scheme == "https" &&
        uri.IsDefaultPort && uri.UserInfo.Length == 0 && uri.Fragment.Length == 0 &&
        (uri.Host == "github.com" || uri.Host == "release-assets.githubusercontent.com" || uri.Host == "objects.githubusercontent.com");

    static Uri Asset(ReleaseUpdate update, bool checksum)
    {
        if (!Version.TryParse(update.Version, out var version) || version.ToString(3) != update.Version ||
            update.Tag is not { Length: > 0 } || update.Tag.TrimStart('v', 'V') != update.Version)
            throw new InvalidDataException("Invalid release version.");
        var name = checksum ? $"APEX-CameraD-{update.Version}-SHA256SUMS.txt" : $"APEX-CameraD-Setup-{update.Version}-x64.exe";
        var expected = AppInfo.Repository + "/releases/download/" + Uri.EscapeDataString(update.Tag) + "/" + name;
        var link = checksum ? update.ChecksumUrl : update.InstallerUrl;
        if (link != expected)
            throw new InvalidDataException("Missing or invalid release asset: " + name);
        return new Uri(expected);
    }

    async Task Download(Uri address, Stream output, long limit, IProgress<UpdateProgress>? progress, CancellationToken cancellation)
    {
        for (int redirects = 0; redirects <= 5; redirects++)
        {
            if (!IsAllowedDownload(address))
                throw new InvalidDataException("Untrusted download address.");
            using var idle = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            idle.CancelAfter(TimeSpan.FromSeconds(30));
            using var response = await http.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, idle.Token);
            // Also reject a transport which silently followed a redirect.
            if (response.RequestMessage?.RequestUri is { } final && final != address)
                throw new InvalidDataException("Unexpected automatic redirect.");
            if ((int)response.StatusCode is 301 or 302 or 303 or 307 or 308)
            {
                var location = response.Headers.Location ?? throw new InvalidDataException("Missing redirect address.");
                address = location.IsAbsoluteUri ? location : new Uri(address, location);
                continue;
            }
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength;
            if (total > limit)
                throw new InvalidDataException("Download exceeds the size limit.");
            await using var input = await response.Content.ReadAsStreamAsync(idle.Token);
            byte[] buffer = new byte[81920];
            long received = 0;
            while (true)
            {
                idle.CancelAfter(TimeSpan.FromSeconds(30));
                int count = await input.ReadAsync(buffer, idle.Token);
                if (count == 0) break;
                received += count;
                if (received > limit) throw new InvalidDataException("Download exceeds the size limit.");
                await output.WriteAsync(buffer.AsMemory(0, count), idle.Token);
                progress?.Report(new(received, total));
            }
            if (received == 0 || (total.HasValue && received != total.Value))
                throw new InvalidDataException("Incomplete download.");
            return;
        }
        throw new InvalidDataException("Too many redirects.");
    }

    public static string ReadChecksum(string text, string installerName)
    {
        var hashes = text.TrimStart('\uFEFF').Split('\n')
            .Select(line => Regex.Match(line.TrimEnd('\r'), @"^([a-fA-F0-9]{64}) [ *](.+)$"))
            .Where(m => m.Success && m.Groups[2].Value == installerName)
            .Select(m => m.Groups[1].Value.ToLowerInvariant()).ToArray();
        return hashes.Length == 1 ? hashes[0] : throw new InvalidDataException("Missing or ambiguous installer SHA-256.");
    }

    public async Task<PreparedUpdate> Prepare(ReleaseUpdate update, string profileDirectory, IProgress<UpdateProgress>? progress, CancellationToken cancellation)
    {
        BuildFeatures.RequireDirectUpdates();
        if (Interlocked.CompareExchange(ref active, 1, 0) != 0)
            throw new InvalidOperationException("An update is already running.");
        string? directory = null;
        try
        {
            var installer = Asset(update, false);
            var checksum = Asset(update, true);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            deadline.CancelAfter(TimeSpan.FromMinutes(30));
            var token = deadline.Token;
            directory = Path.Combine(profileDirectory, "Updates", "pending-" + Guid.NewGuid().ToString("N"));
            var updates = Path.GetDirectoryName(directory)!;
            if (Directory.Exists(updates))
                foreach (var old in Directory.EnumerateDirectories(updates, "pending-*"))
                    if (Directory.GetLastWriteTimeUtc(old) < DateTime.UtcNow.AddDays(-30) &&
                        !File.Exists(Path.Combine(old, "request.json")))
                        PreparedUpdate.Clean(old);
            Directory.CreateDirectory(directory);
            using var sums = new MemoryStream();
            await Download(checksum, sums, MaxChecksumBytes, null, token);
            var name = Path.GetFileName(installer.LocalPath);
            var hash = ReadChecksum(Encoding.UTF8.GetString(sums.ToArray()), name);
            var path = Path.Combine(directory, name);
            await using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, true))
            {
                await Download(installer, output, MaxInstallerBytes, progress, token);
                output.Position = 0;
                var actual = Convert.ToHexString(await SHA256.HashDataAsync(output, token));
                if (!actual.Equals(hash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("SHA-256 mismatch. Installation blocked.");
                output.Flush(true);
            }
            token.ThrowIfCancellationRequested();
            return new PreparedUpdate(directory, path, hash, () => Interlocked.Exchange(ref active, 0));
        }
        catch
        {
            if (directory != null) PreparedUpdate.Clean(directory);
            Interlocked.Exchange(ref active, 0);
            throw;
        }
    }

    public void Dispose() { if (ownsHttp) http.Dispose(); }
}

public sealed class PreparedUpdate : IDisposable
{
    public string DirectoryPath { get; }
    public string InstallerPath { get; }
    public string Hash { get; }
    readonly Action release;
    Process? helper;
    bool committed;

    internal PreparedUpdate(string directory, string installer, string hash, Action release)
        => (DirectoryPath, InstallerPath, Hash, this.release) = (directory, installer, hash, release);

    public async Task StartHelper(string executable, string language, CancellationToken cancellation, int? parentPid = null, string[]? restartArguments = null)
    {
        BuildFeatures.RequireDirectUpdates();
        if (helper != null) throw new InvalidOperationException("Helper already started.");
        executable = Path.GetFullPath(executable);
        if (!File.Exists(executable) || Path.GetFileName(executable) != "APEX CameraD.exe")
            throw new InvalidOperationException("Run the installed or published application to update.");
        await using (var resource = typeof(PreparedUpdate).Assembly.GetManifestResourceStream("ApexCamera.installer.UpdateHelper.ps1")
            ?? throw new IOException("Update helper resource missing."))
        await using (var output = File.Create(Path.Combine(DirectoryPath, "helper.ps1")))
            await resource.CopyToAsync(output, cancellation);
        SettingsStore.Write(Path.Combine(DirectoryPath, "request.json"), new
        {
            ParentPid = parentPid ?? Environment.ProcessId,
            Installer = InstallerPath, Hash, Executable = executable,
            Language = language, RestartArguments = restartArguments ?? []
        });
        var info = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = DirectoryPath,
            WindowStyle = ProcessWindowStyle.Hidden
        };
        foreach (var argument in new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", Path.Combine(DirectoryPath, "helper.ps1") })
            info.ArgumentList.Add(argument);
        helper = Process.Start(info) ?? throw new IOException("Could not start update helper.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        while (!File.Exists(Path.Combine(DirectoryPath, "ready")))
        {
            if (helper.HasExited) throw new IOException("Update helper failed to prepare. See " + DirectoryPath);
            await Task.Delay(50, timeout.Token);
        }
    }

    public void Commit()
    {
        BuildFeatures.RequireDirectUpdates();
        if (helper == null || helper.HasExited || committed) throw new IOException("Update helper is unavailable.");
        File.WriteAllText(Path.Combine(DirectoryPath, "commit"), "install after parent exits");
        committed = true;
    }

    internal static void Clean(string directory)
    {
        try { System.IO.Directory.Delete(directory, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public void Dispose()
    {
        if (!committed)
        {
            try { if (helper is { HasExited: false }) { helper.Kill(); helper.WaitForExit(5000); } }
            catch (InvalidOperationException) { }
            if (!File.Exists(Path.Combine(DirectoryPath, "helper.log"))) Clean(DirectoryPath);
        }
        helper?.Dispose();
        release();
    }
}
