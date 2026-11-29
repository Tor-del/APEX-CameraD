using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ApexCamera;

public sealed record AccessRequest(string Id, string AppName, string Scope, string UserCode, DateTimeOffset ExpiresAt, RequestedGesture[]? Gestures = null);

public sealed record AccessChallenge(string RequestId, string RequestSecret, string UserCode, int ExpiresIn = 120, int Interval = 1);

public sealed record AuthorizedApp(string Id, string AppName, string Scope, string TokenHash, DateTimeOffset ApprovedAt, RegisteredGesture[]? Gestures = null);

public sealed record AccessPoll(string State, string? AccessToken = null, string? Scope = null, string? ClientId = null, RegisteredGesture[]? Gestures = null);

public sealed class AccessLimitException : Exception;

public sealed class ApiAccess : IDisposable
{
    sealed class Pending(AccessRequest request, string secretHash)
    {
        public AccessRequest Request = request;
        public string SecretHash = secretHash;
        public string State = "pending";
        public string? Token;
        public string? ClientId;
        public double LastPoll;
    }

    readonly object gate = new();
    readonly Dictionary<string, Pending> pending = [];
    readonly Queue<DateTimeOffset> attempts = [];
    readonly List<AuthorizedApp> apps;
    readonly string path;
    readonly CancellationTokenSource stop = new();
    readonly SemaphoreSlim prompts = new(1);

    public Func<AccessRequest, CancellationToken, Task<bool>>? RequestConsent
    {
        get; set;
    }
    public Func<AuthorizedApp, RequestedGesture[], Task<RegisteredGesture[]>>? InstallGestures
    {
        get; set;
    }
    public Func<string, Task>? RemoveGestures
    {
        get; set;
    }

    public event Action<string>? Revoked;
    public event Action? Changed;

    public ApiAccess(SettingsStore store)
    {
        path = Path.Combine(store.DirectoryPath, "authorized-apps.json");
        try
        {
            apps = JsonSerializer.Deserialize<List<AuthorizedApp>>(File.ReadAllText(path), JsonData.Options) ?? [];
        }
        catch
        {
            apps = [];
        }
    }

    static string Secret() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
    static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    public AuthorizedApp[] Apps
    {
        get
        {
            lock (gate)
                return apps.ToArray();
        }
    }

    public AccessChallenge Request(string name, string scope, RequestedGesture[]? gestures = null)
    {
        var definitions = RequestedGesture.Validate(gestures);
        if (string.IsNullOrWhiteSpace(name) || name.Length > 80 || name.Any(char.IsControl) || scope is not ("read" or "control"))
            throw new ArgumentException("Invalid appName or scope");
        Pending value;
        string secret;
        lock (gate)
        {
            var now = DateTimeOffset.UtcNow;
            foreach (var key in pending.Where(p => p.Value.Request.ExpiresAt <= now).Select(p => p.Key).ToArray())
                pending.Remove(key);
            while (attempts.TryPeek(out var attempt) && now - attempt > TimeSpan.FromMinutes(1))
                attempts.Dequeue();
            if (attempts.Count >= 6 || pending.Count >= 3 || apps.Count >= 64)
                throw new AccessLimitException();
            attempts.Enqueue(now);
            var id = Guid.NewGuid().ToString("N");
            secret = Secret();
            var bytes = RandomNumberGenerator.GetBytes(4);
            var code = Convert.ToHexString(bytes);
            code = code[..4] + "-" + code[4..];
            value = new(new(id, name.Trim(), scope, code, now.AddSeconds(120), definitions), Hash(secret));
            pending.Add(id, value);
        }

        _ = Decide(value);
        return new(value.Request.Id, secret, value.Request.UserCode);
    }

    async Task Decide(Pending value)
    {
        bool entered = false, committed = false;
        AuthorizedApp? installed = null;
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            var remaining = value.Request.ExpiresAt - DateTimeOffset.UtcNow;
            if (remaining <= TimeSpan.Zero)
                return;
            deadline.CancelAfter(remaining);
            await prompts.WaitAsync(deadline.Token);
            entered = true;
            bool allowed = RequestConsent != null && await RequestConsent(value.Request, deadline.Token);
            if (!allowed)
            {
                lock (gate)
                    value.State = "denied";
                return;
            }

            var token = Secret();
            installed = new AuthorizedApp(Guid.NewGuid().ToString("N"), value.Request.AppName, value.Request.Scope, Hash(token), DateTimeOffset.UtcNow);
            var definitions = value.Request.Gestures ?? [];
            if (definitions.Length > 0)
            {
                if (InstallGestures == null)
                    throw new InvalidOperationException("Gesture registration unavailable");
                installed = installed with
                {
                    Gestures = await InstallGestures(installed, definitions)
                };
            }

            lock (gate)
            {
                if (!pending.ContainsKey(value.Request.Id) || value.State != "pending" || value.Request.ExpiresAt <= DateTimeOffset.UtcNow)
                    return;
                if (!allowed)
                {
                    value.State = "denied";
                    return;
                }

                apps.Add(installed);
                try
                {
                    SettingsStore.Write(path, apps);
                }
                catch
                {
                    apps.Remove(installed);
                    value.State = "denied";
                    return;
                }

                value.State = "approved";
                value.Token = token;
                value.ClientId = installed.Id;
                committed = true;
            }

            Changed?.Invoke();
        }
        catch (OperationCanceledException)
        {
            lock (gate)
                value.State = "expired";
        }
        catch
        {
            lock (gate)
                value.State = "denied";
        }
        finally
        {
            if (!committed && installed != null && RemoveGestures != null)
                try
                {
                    await RemoveGestures(installed.Id);
                }
                catch
                {
                }

            if (entered)
                prompts.Release();
        }
    }

    public AccessPoll Poll(string id, string secret)
    {
        lock (gate)
        {
            if (secret.Length != 64 || !pending.TryGetValue(id, out var p) || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(Hash(secret)), Encoding.UTF8.GetBytes(p.SecretHash)))
                return new("not_found");
            if (p.Request.ExpiresAt <= DateTimeOffset.UtcNow)
            {
                pending.Remove(id);
                return new("expired");
            }

            if (Clock.Ms - p.LastPoll < 1000)
                return new("slow_down");
            p.LastPoll = Clock.Ms;
            if (p.State == "approved")
            {
                var result = new AccessPoll("approved", p.Token, p.Request.Scope, p.ClientId, apps.FirstOrDefault(a => a.Id == p.ClientId)?.Gestures);
                p.Token = null;
                pending.Remove(id);
                return result;
            }

            if (p.State is "denied" or "expired")
            {
                pending.Remove(id);
                return new(p.State);
            }

            return new("pending");
        }
    }

    public string? Authenticate(string token, bool control)
    {
        if (token.Length != 64)
            return null;
        var hash = Hash(token);
        lock (gate)
            return apps.FirstOrDefault(a => (!control || a.Scope == "control") && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(hash), Encoding.UTF8.GetBytes(a.TokenHash)))?.Id;
    }

    public void Revoke(string id)
    {
        lock (gate)
        {
            if (apps.RemoveAll(a => a.Id == id) == 0)
                return;
            SettingsStore.Write(path, apps);
            foreach (var p in pending.Values.Where(p => p.ClientId == id))
            {
                p.Token = null;
                p.State = "denied";
            }
        }

        Revoked?.Invoke(id);
        Changed?.Invoke();
    }

    public void RevokeAll()
    {
        foreach (var app in Apps)
            Revoke(app.Id);
        lock (gate)
        {
            foreach (var p in pending.Values)
            {
                p.Token = null;
                p.State = "denied";
            }
        }
    }

    public void Dispose()
    {
        stop.Cancel();
        stop.Dispose();
    }
}
