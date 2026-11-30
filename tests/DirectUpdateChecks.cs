using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using ApexCamera;

static class DirectUpdateChecks
{
    static void Check(bool value, string message)
    {
        if (!value) throw new Exception(message);
        Console.WriteLine("PASS " + message);
    }

    static async Task Reject<T>(Func<Task> action, string message) where T : Exception
    {
        try { await action(); }
        catch (T) { Check(true, message); return; }
        throw new Exception("Expected " + typeof(T).Name + ": " + message);
    }

    sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => send(request, cancellationToken);
    }

    sealed class UnknownLengthStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }

    static readonly string Base = AppInfo.Repository + "/releases/download/v9.9.9/";
    static readonly string Name = "APEX-CameraD-Setup-9.9.9-x64.exe";
    static readonly ReleaseUpdate Update = new("v9.9.9", "9.9.9", Base + Name, AppInfo.Repository + "/releases/tag/v9.9.9", Base + "APEX-CameraD-9.9.9-SHA256SUMS.txt");

    public static async Task Run(string root)
    {
        root = Path.Combine(root, "direct-updates");
        Directory.CreateDirectory(root);
        Check(DirectUpdates.IsAllowedDownload(new("https://release-assets.githubusercontent.com/test?signature=x")), "GitHub HTTPS asset redirect allowed");
        foreach (var url in new[] { "http://github.com/file", "https://github.com.evil.test/file", "https://evil.test/file", "https://github.com:444/file", "https://user@github.com/file", "https://github.com/file#x" })
            Check(!DirectUpdates.IsAllowedDownload(new(url)), "untrusted URL rejected: " + url);
        var bytes = Encoding.UTF8.GetBytes("installer fixture");
        string hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        Check(DirectUpdates.ReadChecksum(hash + "  " + Name + "\r\n", Name) == hash, "exact installer SHA-256 parsed");
        await Reject<InvalidDataException>(() => Task.Run(() => DirectUpdates.ReadChecksum(hash + "  " + Name + "\n" + hash + "  " + Name, Name)), "duplicate checksum rejected");
        int requests = 0;
        string mode = "ok";
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var client = new HttpClient(new Handler(async (request, token) =>
        {
            requests++;
            if (mode == "network") throw new HttpRequestException("synthetic offline");
            bool sums = request.RequestUri!.AbsolutePath.EndsWith(".txt");
            if (!sums && mode == "wait") { waiting.TrySetResult(); await Task.Delay(Timeout.Infinite, token); }
            if (!sums && mode is "redirect" or "loop" or "goodredirect" && request.RequestUri.Host == "github.com")
            {
                var redirect = new HttpResponseMessage(HttpStatusCode.Found);
                redirect.Headers.Location = new(mode == "loop" ? Update.InstallerUrl : mode == "goodredirect" ? "https://release-assets.githubusercontent.com/test" : "https://evil.test/setup.exe");
                return redirect;
            }
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(sums ? Encoding.UTF8.GetBytes(hash + "  " + Name + "\n") : mode == "corrupt" ? [0, 1, 2] : bytes)
            };
            if (mode == "oversize") response.Content.Headers.ContentLength = 1_500_000_001;
            if (!sums && mode == "truncated") response.Content.Headers.ContentLength = bytes.Length + 1;
            if (sums && mode == "missing") response.Content = new StringContent(hash + "  other.exe\n");
            if (sums && mode == "streamlimit")
            {
                response.Content = new StreamContent(new UnknownLengthStream(new byte[64_001]));
                response.Content.Headers.ContentLength = null;
            }
            return response;
        }));
        using var updater = new DirectUpdates(client);
        if (!BuildFeatures.EnableDirectUpdates)
        {
            await Reject<NotSupportedException>(() => updater.Prepare(Update, root, null, default), "disabled build blocks download service");
            Check(requests == 0 && Directory.GetFileSystemEntries(root).Length == 0, "disabled flag causes no network or disk side effects");
            return;
        }
        using (var result = await updater.Prepare(Update, root, null, default))
        {
            Check(File.ReadAllBytes(result.InstallerPath).SequenceEqual(bytes) && result.Hash == hash, "download verified and staged");
            await Reject<InvalidOperationException>(() => updater.Prepare(Update, root, null, default), "repeat operation blocked through handoff");
        }
        foreach (var scenario in new[] { "corrupt", "redirect", "loop", "oversize", "missing", "truncated", "streamlimit" })
        {
            mode = scenario;
            await Reject<InvalidDataException>(() => updater.Prepare(Update, root, null, default), scenario + " fails closed");
            Check(!Directory.EnumerateDirectories(Path.Combine(root, "Updates")).Any(), scenario + " cleans staging");
        }
        mode = "network";
        await Reject<HttpRequestException>(() => updater.Prepare(Update, root, null, default), "offline failure returns to caller");
        mode = "wait";
        using var stop = new CancellationTokenSource();
        var pending = updater.Prepare(Update, root, null, stop.Token);
        await waiting.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await Reject<InvalidOperationException>(() => updater.Prepare(Update, root, null, default), "double click during download blocked");
        stop.Cancel();
        await Reject<OperationCanceledException>(() => pending, "in-flight download canceled");
        Check(!Directory.EnumerateDirectories(Path.Combine(root, "Updates")).Any(), "cancel removes partial installer");
        mode = "goodredirect";
        using (var retry = await updater.Prepare(Update, root, null, default))
            Check(File.Exists(retry.InstallerPath), "retry after failures and cancellation follows trusted redirect");
        await Reject<InvalidDataException>(() => updater.Prepare(Update with { ChecksumUrl = null }, root, null, default), "missing release checksum blocks automatic install");
    }

    // The installer for this test is compiled with IsolatedUpdateTest: no registry,
    // shortcuts, component setup, or existing-install discovery. Restart uses smoke profile.
    public static async Task Cycle(string installer, string executable, string root)
    {
        Directory.CreateDirectory(root);
        var bytes = await File.ReadAllBytesAsync(installer);
        var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        using var client = new HttpClient(new Handler((request, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(request.RequestUri!.AbsolutePath.EndsWith(".txt") ? Encoding.UTF8.GetBytes(hash + "  " + Name) : bytes)
        })));
        using var updater = new DirectUpdates(client);
        using (var tampered = await updater.Prepare(Update, root, null, default))
        {
            await File.WriteAllBytesAsync(tampered.InstallerPath, [0, 1, 2]);
            await Reject<IOException>(() => tampered.StartHelper(executable, "en", default), "helper rehash blocks modification between download and handoff");
            Check(File.ReadAllText(Path.Combine(tampered.DirectoryPath, "helper.log")).Contains("SHA-256 mismatch"), "handoff failure retains a diagnostic log while parent keeps running");
        }
        string canceledDirectory;
        using (var canceled = await updater.Prepare(Update, root, null, default))
        {
            canceledDirectory = canceled.DirectoryPath;
            await canceled.StartHelper(executable, "en", default);
        }
        Check(!Directory.Exists(canceledDirectory), "cancel after helper readiness stops helper and cleans staging without installation");
        using var prepared = await updater.Prepare(Update, root, null, default);
        var info = new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe")) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var arg in new[] { "-NoProfile", "-Command", "Start-Sleep -Seconds 300" }) info.ArgumentList.Add(arg);
        using var parent = System.Diagnostics.Process.Start(info)!;
        var output = Path.Combine(root, "restarted.png");
        var profile = new SettingsStore(Path.Combine(root, "ui-smoke-data"));
        profile.Save(new Settings { Ui = new() { Language = "en", SkippedRelease = "v1.0.0", StartWithWindows = true } });
        var marker = Path.Combine(profile.DirectoryPath, "user-data.txt");
        File.WriteAllText(marker, "preserve me");
        try
        {
            await prepared.StartHelper(executable, "en", default, parent.Id, ["--update-restart-smoke", "\"" + output + "\""]);
            prepared.Commit();
            await Task.Delay(300);
            Check(!File.Exists(Path.Combine(prepared.DirectoryPath, "installer.log")), "helper waits for parent exit before Setup");
        }
        finally { parent.Kill(); await parent.WaitForExitAsync(); }
        var deadline = DateTime.UtcNow.AddMinutes(4);
        while (!File.Exists(output + ".closing.txt") && DateTime.UtcNow < deadline)
        {
            if (File.Exists(output + ".error.txt")) throw new Exception(File.ReadAllText(output + ".error.txt"));
            await Task.Delay(250);
        }
        Check(File.Exists(output + ".closing.txt"), "real isolated installer completes and restarts published app with test profile");
        var log = File.ReadAllText(Path.Combine(prepared.DirectoryPath, "helper.log"));
        Check(log.Contains("Installer exit code: 0") && log.Contains("Restarted PID:"), "helper logs successful Setup and restart");
        Check(!File.Exists(prepared.InstallerPath), "helper removes installer after completion");
        Check(profile.Load().Ui is { Language: "en", StartWithWindows: true, SkippedRelease: "v1.0.0" } && File.ReadAllText(marker) == "preserve me", "update preserves test-profile language, startup preference and user data");
    }

    public static async Task Live(string root)
    {
        var update = await new ReleaseUpdates().Check("1.0.0") ?? throw new Exception("No stable update found.");
        using var updater = new DirectUpdates();
        using var prepared = await updater.Prepare(update, root, null, default);
        Check(File.Exists(prepared.InstallerPath), "live GitHub release " + update.Tag + " downloaded through validated HTTPS redirects and verified against SHA256SUMS; installation not started");
    }
}
