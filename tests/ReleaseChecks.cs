using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using ApexCamera;

static class ReleaseChecks
{
    static void Check(bool value, string message)
    {
        if (!value)
            throw new Exception(message);
        Console.WriteLine("PASS " + message);
    }

    public static async Task Run(string root, bool ci)
    {
        var defaults = new Settings();
        Check(
            !defaults.Ui.StartMinimized && !defaults.Ui.StartWithWindows && defaults.Ui.ConfirmExit && !defaults.Ui.CloseToTray,
            "startup defaults are off and closing is confirmed"
        );
        var deleted = (defaults with
        {
            RecognitionRules = []
        }

        ).Normalize();
        Check(deleted.RecognitionRules.Length == 0, "deleted built-in rules stay deleted after normalization and JSON roundtrip");
        Check(
            JsonSerializer.Deserialize<Settings>(JsonData.Serialize(deleted), JsonData.Options)!.Normalize().RecognitionRules.Length == 0,
            "empty gesture list persists without repopulating"
        );
        Check(
            StartupRegistration.Command("C:/Program Files/APEX CameraD.exe") == "\"C:/Program Files/APEX CameraD.exe\" --startup",
            "Windows startup quotes the executable path"
        );
        string Release(string link, bool preview = false) => JsonData.Serialize(new
        {
            tag_name = "v9.9.9",
            draft = false,
            prerelease = preview,
            assets = new[]
            {
                new { name = "APEX-CameraD-Setup-9.9.9-x64.exe", browser_download_url = link },
                new { name = "APEX-CameraD-9.9.9-SHA256SUMS.txt", browser_download_url = AppInfo.Repository + "/releases/download/v9.9.9/APEX-CameraD-9.9.9-SHA256SUMS.txt" }
            }
        });
        var installer = "https://github.com/Tor-del/APEX-CameraD/releases/download/v9.9.9/APEX-CameraD-Setup-9.9.9-x64.exe";
        Check(ReleaseUpdates.Parse(Release(installer), "1.0.0")?.InstallerUrl == installer, "update parser selects the newer stable x64 installer");
        Check(ReleaseUpdates.Parse(Release(installer), "1.0.0")?.ChecksumUrl == AppInfo.Repository + "/releases/download/v9.9.9/APEX-CameraD-9.9.9-SHA256SUMS.txt", "release parser pairs checksum with installer from the same release");
        Check(
            ReleaseUpdates.Parse(Release(installer), "9.9.9") == null && ReleaseUpdates.Parse(Release(installer, true), "1.0.0") == null && ReleaseUpdates.Parse(Release("https://evil.example/setup.exe"), "1.0.0") == null,
            "update parser excludes installed versions, prereleases and external assets"
        );
        await using var pipeline = new VideoPipeline(new(), ci);
        var store = new SettingsStore(System.IO.Path.Combine(root, "integration-release"));
        await using var server = new LocalServer(pipeline, store, 17483);
        await server.Start();
        using var http = new HttpClient
        {
            BaseAddress = new(server.Origin)
        };
        var decision = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        AccessRequest? consent = null;
        server.Access.RequestConsent = (request, _) =>
        {
            consent = request;
            return decision.Task;
        };
        var proposed = new RequestedGesture("chatd.like", "Like for ChatD", "hands", "thumbs_up", "right", .8f, 350, 2000);
        var response = await http.PostAsJsonAsync("/api/v1/access/requests", new
        {
            appName = "ChatD",
            scope = "read",
            gestures = new[] { proposed }
        });
        Check(response.StatusCode == HttpStatusCode.Accepted, "public pairing accepts a proposed named gesture");
        var challenge = (await response.Content.ReadFromJsonAsync<AccessChallenge>())!;
        for (int i = 0; i < 100 && consent == null; i++)
            await Task.Delay(10);
        Check(
            consent?.Gestures?.Single().Name == proposed.Name && pipeline.Settings.RecognitionRules.All(r => r.OwnerAppId == null),
            "proposed gestures reach consent without changing configuration"
        );
        decision.SetResult(true);
        for (int i = 0; i < 100 && server.Access.Apps.Length == 0; i++)
            await Task.Delay(20);
        var poll = await http.PostAsJsonAsync("/api/v1/access/token", new
        {
            requestId = challenge.RequestId,
            requestSecret = challenge.RequestSecret
        });
        var approved = (await poll.Content.ReadFromJsonAsync<AccessPoll>())!;
        var mapping = approved.Gestures?.Single();
        Check(
            approved.State == "approved" && mapping != null && pipeline.Settings.RecognitionRules.Single(r => r.Id == mapping.RuleId) is { Name: "Like for ChatD", OwnerAppName: "ChatD", Side: "right", MinDuration: 350 },
            "approval installs owned gesture rules and returns stable IDs"
        );
        Check(!pipeline.Settings.Models.Hands && !pipeline.Wanted, "integration approval does not activate camera or recognition");
        server.Access.RequestConsent = (_, _) => Task.FromResult(true);
        var another = server.Access.Request("Another app", "read", [proposed]);
        for (int i = 0; i < 100 && server.Access.Apps.Length < 2; i++)
            await Task.Delay(20);
        var second = server.Access.Poll(another.RequestId, another.RequestSecret);
        Check(
            second.Gestures?.Single().RuleId != mapping!.RuleId && pipeline.Settings.RecognitionRules.Count(r => r.EventName == proposed.Key) == 2,
            "different apps can use the same event key without sharing rule IDs"
        );
        server.Access.Revoke(approved.ClientId!);
        Check(
            pipeline.Settings.RecognitionRules.All(r => r.OwnerAppId != approved.ClientId) && pipeline.Settings.RecognitionRules.Any(r => r.OwnerAppId == second.ClientId) && server.Access.Authenticate(approved.AccessToken!, false) == null,
            "revocation removes only that integration's rules and credentials"
        );
        int count = pipeline.Settings.RecognitionRules.Length;
        server.Access.RequestConsent = (_, _) => Task.FromResult(false);
        var deny = server.Access.Request("Denied app", "read", [proposed]);
        await Task.Delay(50);
        Check(
            server.Access.Poll(deny.RequestId, deny.RequestSecret).State == "denied" && pipeline.Settings.RecognitionRules.Length == count,
            "declining access never installs proposed rules"
        );
        var invalid = await http.PostAsJsonAsync("/api/v1/access/requests", new
        {
            appName = "Bad request",
            scope = "read",
            gestures = new[] { proposed, proposed }
        });
        Check(invalid.StatusCode == HttpStatusCode.BadRequest, "duplicate gesture keys are rejected before consent");
        server.Access.RequestConsent = (_, _) => Task.FromResult(true);
        server.Access.InstallGestures = (_, _) => throw new System.IO.IOException("simulated registration failure");
        var failed = server.Access.Request("Failed app", "read", [proposed]);
        await Task.Delay(50);
        Check(
            server.Access.Poll(failed.RequestId, failed.RequestSecret).State == "denied" && server.Access.Apps.Length == 1 && pipeline.Settings.RecognitionRules.Length == count,
            "failed registration cannot issue a token or leave a partial integration"
        );
    }
}
