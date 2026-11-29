using System.Collections.Concurrent;
using System.IO;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ApexCamera;

public sealed record Tokens(string Obs);

public sealed partial class LocalServer : IAsyncDisposable
{
    readonly VideoPipeline pipeline;
    readonly SettingsStore store;
    readonly ConcurrentDictionary<Guid, LatestChannel<byte[]>> videoClients = new();
    readonly ConcurrentDictionary<Guid, Subscription> eventClients = new();
    WebApplication? server;

    sealed record Subscription(EventMailbox Channel, HashSet<string> Types, int Hz, string? ClientId, HashSet<string> Names, HashSet<string> RuleIds, string Side)
    {
        public readonly Dictionary<string, double> Last = [];
    }

    readonly CancellationTokenSource stop = new();
    Task? heartbeat;

    public Tokens Tokens
    {
        get; private set;
    }
    public ApiAccess Access
    {
        get;
    }
    public int Port
    {
        get;
    }

    public string Origin => $"http://127.0.0.1:{Port}";

    public string ObsUrl => $"{Origin}/obs#{Tokens.Obs}";

    public int ObsClients => videoClients.Count;

    public int ApiClients => eventClients.Count;

    public event Action<Settings>? SettingsChanged;

    public Func<Func<Settings, Settings>, Task>? EditSettings
    {
        get; set;
    }
    public Func<string, Task>? ActivatePreset
    {
        get; set;
    }

    public LocalServer(VideoPipeline pipeline, SettingsStore store, int port = 17381)
    {
        this.pipeline = pipeline;
        this.store = store;
        Port = port;
        Access = new(store);
        Access.InstallGestures = InstallIntegrationGestures;
        Access.RemoveGestures = RemoveIntegrationGestures;
        Access.Revoked += id =>
        {
            _ = RemoveIntegrationGestures(id);
            foreach (var sub in eventClients.Values.Where(s => s.ClientId == id))
                sub.Channel.Complete();
        };
        var path = Path.Combine(store.DirectoryPath, "credentials.json");
        try
        {
            Tokens = JsonSerializer.Deserialize<Tokens>(File.ReadAllText(path), JsonData.Options) ?? throw new InvalidDataException();
        }
        catch
        {
            Tokens = NewTokens();
            SettingsStore.Write(path, Tokens);
        }

        pipeline.NeedsPng = () => pipeline.Settings.BrowserOutputEnabled && !videoClients.IsEmpty;
        pipeline.NeedsTracking = () => eventClients.Values.Any(s => CaptureDemand.Tracking(s.Types, pipeline.Settings));
        pipeline.Png += OnPng;
        pipeline.Tracking.Message += OnEvent;
    }

    static Tokens NewTokens() => new(Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32)));

    public void RotateTokens()
    {
        Tokens = NewTokens();
        SettingsStore.Write(Path.Combine(store.DirectoryPath, "credentials.json"), Tokens);
        Access.RevokeAll();
        foreach (var c in videoClients.Values)
            c.Complete();
        foreach (var c in eventClients.Values)
            c.Channel.Complete();
    }

    static bool Match(string a, string b) => a.Length == b.Length && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));

    bool Authorized(HttpContext c, bool control = false, bool obs = false)
    {
        var bearer = c.Request.Headers.Authorization.ToString();
        var token = bearer.StartsWith("Bearer ") ? bearer[7..] : c.WebSockets.IsWebSocketRequest || obs ? c.Request.Query["token"].ToString() : "";
        if (obs)
            return Match(token, Tokens.Obs);
        var id = Access.Authenticate(token, control);
        if (id == null)
            return false;
        c.Items["clientId"] = id;
        return true;
    }

    public async Task Start()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls(Origin);
        builder.WebHost.ConfigureKestrel(o =>
        {
            o.Limits.MaxRequestBodySize = 16384;
            o.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(10);
        });
        builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase);
        server = builder.Build();
        server.UseWebSockets();
        server.Use(async (c, next) =>
        {
            var origin = c.Request.Headers.Origin.ToString();
            var host = c.Request.Host.Value;
            if (host != $"127.0.0.1:{Port}" || (origin != "" && origin != Origin))
            {
                c.Response.StatusCode = 403;
                return;
            }

            c.Response.Headers["Cache-Control"] = "no-store";
            c.Response.Headers["X-Content-Type-Options"] = "nosniff";
            c.Response.Headers["Referrer-Policy"] = "no-referrer";
            var publicAccess = c.Request.Method == "POST" && (c.Request.Path == "/api/v1/access/requests" || c.Request.Path == "/api/v1/access/token");
            if (c.Request.Path.StartsWithSegments("/api") && !publicAccess && !Authorized(c, c.Request.Method != "GET"))
            {
                c.Response.StatusCode = 401;
                return;
            }

            try
            {
                await next(c);
            }
            catch (AccessLimitException)
            {
                c.Response.StatusCode = 429;
                c.Response.Headers.RetryAfter = "60";
            }
            catch (JsonException)
            {
                c.Response.StatusCode = 400;
            }
            catch (ArgumentException)
            {
                c.Response.StatusCode = 400;
            }
            catch (InvalidOperationException)
            {
                c.Response.StatusCode = 409;
            }
            catch (FileNotFoundException)
            {
                c.Response.StatusCode = 404;
            }
            catch (BadHttpRequestException)
            {
                c.Response.StatusCode = 400;
            }
        });
        server.MapPost(
            "/api/v1/access/requests",
            async (HttpContext c) =>
            {
                var value = await c.Request.ReadFromJsonAsync<AccessRequestBody>(c.RequestAborted) ?? throw new ArgumentException();
                return Results.Json(Access.Request(value.AppName ?? "", value.Scope ?? "", value.Gestures), statusCode: 202);
            }
        );
        server.MapPost(
            "/api/v1/access/token",
            async (HttpContext c) =>
            {
                var value = await c.Request.ReadFromJsonAsync<AccessTokenBody>(c.RequestAborted) ?? throw new ArgumentException();
                var result = Access.Poll(value.RequestId ?? "", value.RequestSecret ?? "");
                return Results.Json(
                        result,
                        statusCode: result.State switch
                        {
                            "not_found" => 404,
                            "denied" => 403,
                            "expired" => 410,
                            "slow_down" => 429,
                            "pending" => 202,
                            _ => 200
                        }
                    );
            }
        );
        server.MapGet(
            "/obs",
            async c =>
            {
                c.Response.ContentType = "text/html; charset=utf-8";
                c.Response.Headers["Content-Security-Policy"] = "default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; connect-src 'self'; img-src 'self' blob:; media-src 'self';";
                await c.Response.SendFileAsync(Path.Combine(AppContext.BaseDirectory, "Web/obs.html"));
            }
        );
        server.MapGet("/obs/state", (HttpContext c) => Authorized(c, obs: true) ? Results.Json(pipeline.ObsState()) : Results.Unauthorized());
        server.MapGet(
            "/obs/media",
            (HttpContext c) =>
            {
                if (!Authorized(c, obs: true))
                    return Results.Unauthorized();
                var options = pipeline.Settings.Obs;
                var path = options.Media;
                if (c.Request.Query["key"].ToString() is { Length: > 0 } key && key != VideoPipeline.ObsMediaKey(options))
                    return Results.NotFound();
                if (!options.AwayEnabled || options.AwayMode is not ("image" or "video") || !File.Exists(path))
                    return Results.NotFound();
                var extension = Path.GetExtension(path).ToLowerInvariant();
                var contentType = extension switch
                {
                    ".png" => "image/png",
                    ".jpg" or ".jpeg" => "image/jpeg",
                    ".bmp" => "image/bmp",
                    ".mp4" or ".m4v" => "video/mp4",
                    ".webm" => "video/webm",
                    ".wmv" => "video/x-ms-wmv",
                    ".avi" => "video/x-msvideo",
                    ".mov" => "video/quicktime",
                    _ => null
                };
                return contentType == null ? Results.BadRequest() : Results.File(path, contentType, enableRangeProcessing: true);
            }
        );
        server.MapGet(
            "/video",
            async c =>
            {
                if (!Authorized(c, obs: true))
                {
                    c.Response.StatusCode = 401;
                    return;
                }

                await Video(c);
            }
        );
        server.MapGet("/api/v1/status", () => new { application = pipeline.Status(), connections = new { obs = ObsClients, api = ApiClients } });
        server.MapGet("/api/v1/tracking/latest", () => pipeline.LatestTracking());
        server.MapGet("/api/v1/tracking/face/latest", () => pipeline.LatestFaceTracking());
        server.MapGet("/api/v1/tracking/hands/latest", () => pipeline.LatestHandTracking());
        server.MapGet("/api/v1/recognition/rules", () => pipeline.Settings.RecognitionRules);
        server.MapGet(
            "/api/v1/capabilities",
            () => new { schemaVersions = new[] { 1 }, effects = EffectCatalog.Ids, models = new { segmentation = "Selfie Segmenter ONNX", pose = "RTMPose-m Body7 ONNX · webcam upper-body landmarks", hands = "MediaPipe Hands ONNX · 21 landmarks per hand, up to 2 hands", face = "MediaPipe Face Landmarker ONNX · 478 landmarks", faceBlendshapes = false }, recognition = new { eventType = "recognition", gestures = new { face = RecognitionCatalog.Gestures("face"), hands = RecognitionCatalog.Gestures("hands"), pose = RecognitionCatalog.Gestures("pose") } }, renderer = "Direct3D11", transports = new[] { "png-websocket" }, presets = store.Presets(), presetDetails = store.ListPresets(), activePresetId = store.ActivePresetId }
        );
        server.MapGet("/api/v1/events", Events);
        server.MapPost(
            "/api/v1/effects/{id}/trigger",
            (string id) =>
            {
                if (id != "glitch" || !pipeline.Settings.Effects.Any(e => e.Id == id && e.Enabled))
                    return Results.NotFound();
                pipeline.Trigger();
                return Results.Ok(new
                {
                    triggered = true
                });
            }
        );
        server.MapPatch(
            "/api/v1/effects/{id}",
            async (string id, HttpContext c) =>
            {
                var current = pipeline.Settings.Effects.FirstOrDefault(e => e.Id == id);
                if (current == null)
                    return Results.NotFound();
                using var patch = await JsonDocument.ParseAsync(c.Request.Body, cancellationToken: c.RequestAborted);
                if (patch.RootElement.ValueKind != JsonValueKind.Object)
                    return Results.BadRequest();
                var node = System.Text.Json.Nodes.JsonNode.Parse(JsonData.Serialize(current))!.AsObject();
                foreach (var prop in patch.RootElement.EnumerateObject())
                {
                    if (prop.Name == "id" || !node.ContainsKey(prop.Name))
                        return Results.BadRequest();
                    node[prop.Name] = System.Text.Json.Nodes.JsonNode.Parse(prop.Value.GetRawText());
                }

                var value = node.Deserialize<EffectOptions>(JsonData.Options)!.Normalize();
                var next = pipeline.Settings with
                {
                    Effects = pipeline.Settings.Effects.Select(e => e.Id == id ? value : e).ToArray()
                };
                Apply(next);
                return Results.Ok(value);
            }
        );
        server.MapPost(
            "/api/v1/presets/{id}/activate",
            async (string id) =>
            {
                if (ActivatePreset != null)
                    await ActivatePreset(id);
                else
                {
                    var next = store.ReadPreset(id) with
                    {
                        Ui = pipeline.Settings.Ui
                    };
                    store.Save(pipeline.Settings);
                    store.SelectPreset(id);
                    Apply(next);
                }

                return Results.Ok(new
                {
                    activated = id
                });
            }
        );
        await server.StartAsync();
        heartbeat = Task.Run(async () =>
        {
            try
            {
                using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(250));
                while (await timer.WaitForNextTickAsync(stop.Token))
                {
                    if (eventClients.IsEmpty)
                        continue;
                    OnEvent(new
                    {
                        type = "status",
                        data = pipeline.LatestTracking(),
                        face = pipeline.LatestFaceTracking(),
                        hands = pipeline.LatestHandTracking(),
                        modules = new
                        {
                            segmentation = pipeline.Tracking.Segmentation,
                            pose = pipeline.Tracking.Pose,
                            face = pipeline.Tracking.Face,
                            hands = pipeline.Tracking.Hands
                        },
                        camera = pipeline.CameraState
                    });
                }
            }
            catch (OperationCanceledException)
            {
            }
        });
    }

    void Apply(Settings next)
    {
        store.Save(next);
        pipeline.Update(next);
        SettingsChanged?.Invoke(next);
    }

    async Task Video(HttpContext c)
    {
        if (!c.WebSockets.IsWebSocketRequest)
        {
            c.Response.StatusCode = 400;
            return;
        }

        if (videoClients.Count >= 8)
        {
            c.Response.StatusCode = 429;
            return;
        }

        using var ws = await c.WebSockets.AcceptWebSocketAsync();
        var id = Guid.NewGuid();
        var channel = new LatestChannel<byte[]>();
        videoClients[id] = channel;
        pipeline.OutputsChanged();
        if (pipeline.Settings.BrowserOutputEnabled)
            channel.Put(pipeline.LatestPng ?? pipeline.StandbyPng());
        try
        {
            await Pump(ws, channel, c.RequestAborted);
        }
        finally
        {
            videoClients.TryRemove(id, out _);
            pipeline.OutputsChanged();
        }
    }

    async Task Events(HttpContext c)
    {
        if (!c.WebSockets.IsWebSocketRequest)
        {
            c.Response.StatusCode = 400;
            return;
        }

        if (eventClients.Count >= 16)
        {
            c.Response.StatusCode = 429;
            return;
        }

        var hz = int.TryParse(c.Request.Query["hz"], out var parsed) ? Math.Clamp(parsed, 1, 30) : 15;
        var requested = c.Request.Query["types"].ToString();
        var types = (requested == "" ? "tracking,face,hands,presence,recognition,status" : requested).Split(',').ToHashSet();
        if (types.Any(t => t is not ("tracking" or "face" or "hands" or "presence" or "recognition" or "status")))
        {
            c.Response.StatusCode = 400;
            return;
        }

        var names = c.Request.Query["names"].ToString().Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        if (names.Count > 64 || names.Any(n => !RecognitionRule.ValidName(n)))
        {
            c.Response.StatusCode = 400;
            return;
        }

        var ruleIds = c.Request.Query["ruleIds"].ToString().Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        if (ruleIds.Count > 256 || ruleIds.Any(id => !System.Text.RegularExpressions.Regex.IsMatch(id, "^[A-Za-z0-9_-]{1,64}$")))
        {
            c.Response.StatusCode = 400;
            return;
        }

        var side = c.Request.Query["side"].ToString();
        if (side is not ("" or "any" or "left" or "right"))
        {
            c.Response.StatusCode = 400;
            return;
        }

        using var ws = await c.WebSockets.AcceptWebSocketAsync();
        var id = Guid.NewGuid();
        var sub = new Subscription(new(), types, hz, c.Items["clientId"] as string, names, ruleIds, side);
        eventClients[id] = sub;
        if (sub.ClientId != null && !Access.Apps.Any(a => a.Id == sub.ClientId))
        {
            eventClients.TryRemove(id, out _);
            ws.Abort();
            return;
        }

        if (types.Contains("status"))
            sub.Channel.Put(Encoding.UTF8.GetBytes(JsonData.Serialize(new
            {
                type = "status",
                data = pipeline.LatestTracking()
            })));
        else if (types.Contains("tracking") && pipeline.Tracking.Latest is { } latest)
            sub.Channel.Put(Encoding.UTF8.GetBytes(JsonData.Serialize(new
            {
                type = "tracking",
                data = latest
            })));
        await Pump(ws, sub.Channel, c.RequestAborted, true);
        eventClients.TryRemove(id, out _);
    }

    static async Task Pump(WebSocket ws, IMessageChannel<byte[]> channel, CancellationToken aborted, bool text = false)
    {
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(aborted);
        var receive = Task.Run(async () =>
        {
            try
            {
                var buffer = new byte[1024];
                while (ws.State == WebSocketState.Open)
                {
                    var r = await ws.ReceiveAsync(buffer, lifetime.Token);
                    if (r.MessageType == WebSocketMessageType.Close || r.Count > 0)
                        break;
                }
            }
            catch
            {
            }
            finally
            {
                lifetime.Cancel();
                channel.Complete();
            }
        });
        try
        {
            await foreach (var bytes in channel.Read(lifetime.Token))
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                timeout.CancelAfter(2000);
                await ws.SendAsync(bytes, text ? WebSocketMessageType.Text : WebSocketMessageType.Binary, true, timeout.Token);
            }
        }
        catch
        {
        }
        finally
        {
            lifetime.Cancel();
            ws.Abort();
            channel.Complete();
            await receive;
        }
    }

    void OnPng(byte[] bytes)
    {
        if (!pipeline.Settings.BrowserOutputEnabled)
            return;
        foreach (var channel in videoClients.Values)
            channel.Put(bytes);
    }

    void OnEvent(object value)
    {
        if (eventClients.IsEmpty)
            return;
        var data = Encoding.UTF8.GetBytes(JsonData.Serialize(value));
        using var doc = JsonDocument.Parse(data);
        var type = doc.RootElement.GetProperty("type").GetString()!;
        var now = Clock.Ms;
        foreach (var sub in eventClients.Values)
        {
            if (!sub.Types.Contains(type))
                continue;
            if (type == "recognition" && sub.RuleIds.Count > 0 && !sub.RuleIds.Contains(doc.RootElement.GetProperty("ruleId").GetString()!))
                continue;
            if (type == "recognition" && sub.Names.Count > 0 && !sub.Names.Contains(doc.RootElement.GetProperty("name").GetString()!))
                continue;
            if (type == "recognition" && sub.Side is "left" or "right" && !doc.RootElement.GetProperty("matchedSides").EnumerateArray().Any(s => s.GetString() == sub.Side))
                continue;
            lock (sub.Last)
            {
                if (type is "tracking" or "face" or "hands" or "status" && sub.Last.TryGetValue(type, out var last) && now - last < 1000.0 / sub.Hz)
                    continue;
                sub.Last[type] = now;
            }

            sub.Channel.Put(data, type);
        }
    }

    public async ValueTask DisposeAsync()
    {
        stop.Cancel();
        Access.Dispose();
        if (heartbeat != null)
            await heartbeat;
        pipeline.Png -= OnPng;
        pipeline.Tracking.Message -= OnEvent;
        foreach (var c in videoClients.Values)
            c.Complete();
        foreach (var c in eventClients.Values)
            c.Channel.Complete();
        if (server != null)
            await server.DisposeAsync();
        stop.Dispose();
    }

    sealed record AccessRequestBody(string? AppName, string? Scope, RequestedGesture[]? Gestures);

    sealed record AccessTokenBody(string? RequestId, string? RequestSecret);
}
