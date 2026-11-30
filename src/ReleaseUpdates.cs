using System.Net;
using System.Net.Http;
using System.Text.Json;

namespace ApexCamera;

public sealed record ReleaseUpdate(string Tag, string Version, string InstallerUrl, string ReleaseUrl, string? ChecksumUrl = null);

public sealed class ReleaseUpdates
{
    public const string Endpoint = "https://api.github.com/repos/Tor-del/APEX-CameraD/releases/latest";

    public static ReleaseUpdate? Parse(string json, string current)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.GetProperty("draft").GetBoolean() || root.GetProperty("prerelease").GetBoolean())
            return null;
        var tag = root.GetProperty("tag_name").GetString() ?? "";
        if (!Version.TryParse(tag.TrimStart('v', 'V'), out var version) || !Version.TryParse(current, out var installed) || version <= installed)
            return null;
        string expected = $"APEX-CameraD-Setup-{version.ToString(3)}-x64.exe";
        foreach (var asset in root.GetProperty("assets").EnumerateArray())
        {
            if (asset.GetProperty("name").GetString() != expected)
                continue;
            var link = asset.GetProperty("browser_download_url").GetString() ?? "";
            if (link != AppInfo.Repository + "/releases/download/" + Uri.EscapeDataString(tag) + "/" + expected)
                continue;
            string checksumName = $"APEX-CameraD-{version.ToString(3)}-SHA256SUMS.txt";
            string? checksum = null;
            foreach (var candidate in root.GetProperty("assets").EnumerateArray())
                if (candidate.GetProperty("name").GetString() == checksumName)
                {
                    var url = candidate.GetProperty("browser_download_url").GetString();
                    if (url == AppInfo.Repository + "/releases/download/" + Uri.EscapeDataString(tag) + "/" + checksumName)
                        checksum = url;
                }
            return new(tag, version.ToString(3), link, AppInfo.Repository + "/releases/tag/" + Uri.EscapeDataString(tag), checksum);
        }

        return null;
    }

    public async Task<ReleaseUpdate?> Check(string current, CancellationToken cancellation = default)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deadline.CancelAfter(TimeSpan.FromSeconds(12));
        cancellation = deadline.Token;
        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            Timeout = TimeSpan.FromSeconds(12)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("APEX-CameraD/" + current);
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        using var response = await client.GetAsync(Endpoint, HttpCompletionOption.ResponseHeadersRead, cancellation);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > 2_000_000)
            throw new InvalidOperationException("Release response too large");
        await using var stream = await response.Content.ReadAsStreamAsync(cancellation);
        using var buffer = new System.IO.MemoryStream();
        var bytes = new byte[8192];
        int count;
        while ((count = await stream.ReadAsync(bytes, cancellation)) > 0)
        {
            if (buffer.Length + count > 2_000_000)
                throw new InvalidOperationException("Release response too large");
            buffer.Write(bytes, 0, count);
        }

        return Parse(System.Text.Encoding.UTF8.GetString(buffer.ToArray()), current);
    }
}
