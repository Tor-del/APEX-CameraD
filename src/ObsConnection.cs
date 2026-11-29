using System.IO;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ApexCamera;

public sealed record ObsSetupResult(string SourceName, bool AddedToScene);

public sealed class ObsConnection : IDisposable
{
    readonly ClientWebSocket socket = new();
    readonly CancellationTokenSource deadline = new();

    public async Task Connect(int port, string password)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token);
        limit.CancelAfter(TimeSpan.FromSeconds(8));
        await socket.ConnectAsync(new Uri($"ws://127.0.0.1:{port}"), limit.Token);
        var hello = await Receive(limit.Token);
        if (hello.GetProperty("op").GetInt32() != 0)
            throw new IOException("OBS: expected Hello");
        var identify = new Dictionary<string, object>
        {
            {
                "rpcVersion",
                1
            },
            {
                "eventSubscriptions",
                0
            }
        };
        if (hello.GetProperty("d").TryGetProperty("authentication", out var auth))
        {
            string Hash(string value) => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
            identify["authentication"] = Hash(Hash(password + auth.GetProperty("salt").GetString()) + auth.GetProperty("challenge").GetString());
        }

        await Send(new
        {
            op = 1,
            d = identify
        }, limit.Token);
        if ((await Receive(limit.Token)).GetProperty("op").GetInt32() != 2)
            throw new IOException("OBS: authentication failed");
    }

    async Task Send(object value, CancellationToken token) => await socket.SendAsync(Encoding.UTF8.GetBytes(JsonData.Serialize(value)), WebSocketMessageType.Text, true, token);

    async Task<JsonElement> Receive(CancellationToken token)
    {
        using var data = new MemoryStream();
        var buffer = new byte[8192];
        WebSocketReceiveResult part;
        do
        {
            part = await socket.ReceiveAsync(buffer, token);
            if (part.MessageType == WebSocketMessageType.Close)
                throw new IOException("OBS closed the connection. Check the WebSocket password.");
            data.Write(buffer, 0, part.Count);
            if (data.Length > 4 * 1024 * 1024)
                throw new IOException("OBS response too large");
        }
        while (!part.EndOfMessage);
        using var json = JsonDocument.Parse(data.ToArray());
        return json.RootElement.Clone();
    }

    public async Task<JsonElement> Request(string type, object data)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token);
        limit.CancelAfter(TimeSpan.FromSeconds(12));
        string id = Guid.NewGuid().ToString("N");
        await Send(new
        {
            op = 6,
            d = new
            {
                requestType = type,
                requestId = id,
                requestData = data
            }
        }, limit.Token);
        while (true)
        {
            var response = await Receive(limit.Token);
            if (response.GetProperty("op").GetInt32() != 7)
                continue;
            var d = response.GetProperty("d");
            if (d.GetProperty("requestId").GetString() != id)
                continue;
            var status = d.GetProperty("requestStatus");
            if (!status.GetProperty("result").GetBoolean())
                throw new IOException("OBS · " + type + ": " + (status.TryGetProperty("comment", out var comment) ? comment.GetString() : status.GetProperty("code").ToString()));
            return d.TryGetProperty("responseData", out var result) ? result.Clone() : JsonSerializer.SerializeToElement(new
            {
            });
        }
    }

    public void Cancel() => deadline.Cancel();

    public void Dispose()
    {
        socket.Dispose();
        deadline.Dispose();
    }
}

public static class ObsSourceSetup
{
    public static bool IsCamera(string? name) => name == "APEX CameraD" || name?.StartsWith("APEX CameraD ", StringComparison.OrdinalIgnoreCase) == true;
    static bool CameraDevice(string? id) => IsCamera(id?.Split(':')[0]);
    public static bool SameBrowser(string? candidate, string expected) => Uri.TryCreate(candidate, UriKind.Absolute, out var a) && Uri.TryCreate(expected, UriKind.Absolute, out var b) && a.Scheme == b.Scheme && a.Host == b.Host && a.Port == b.Port && a.AbsolutePath == b.AbsolutePath;

    public static uint ChromaColor(string color)
    {
        var value = new VirtualOutputOptions(ChromaKeyColor: color).Normalize().ChromaKeyColor;
        uint r = Convert.ToUInt32(value.Substring(1, 2), 16), g = Convert.ToUInt32(value.Substring(3, 2), 16), b = Convert.ToUInt32(value.Substring(5, 2), 16);
        return 0xff000000u | (b << 16) | (g << 8) | r;
    }

    public static async Task EnsureChromaFilter(Func<string, object, Task<JsonElement>> request, string sourceName, string color)
    {
        const string preferred = "APEX CameraD · Chroma Key";
        var filters = (await request("GetSourceFilterList", new
        {
            sourceName
        })).GetProperty("filters").EnumerateArray().ToArray();
        bool Chroma(JsonElement f) => f.GetProperty("filterKind").GetString() is { } kind && (kind == "chroma_key_filter" || kind.StartsWith("chroma_key_filter_v", StringComparison.Ordinal));
        var existing = filters.FirstOrDefault(f => Chroma(f) && f.GetProperty("filterName").GetString() == preferred);
        if (existing.ValueKind == JsonValueKind.Undefined)
            existing = filters.FirstOrDefault(Chroma);
        var filterSettings = new
        {
            key_color_type = "custom",
            key_color = ChromaColor(color)
        };
        if (existing.ValueKind == JsonValueKind.Undefined)
        {
            if (filters.Any(f => f.GetProperty("filterName").GetString() == preferred))
                throw new IOException("OBS: filter name is already in use: " + preferred);
            await request("CreateSourceFilter", new
            {
                sourceName,
                filterName = preferred,
                filterKind = "chroma_key_filter_v2",
                filterSettings
            });
        }
        else
        {
            string filterName = existing.GetProperty("filterName").GetString()!;
            await request("SetSourceFilterSettings", new
            {
                sourceName,
                filterName,
                filterSettings,
                overlay = true
            });
            await request("SetSourceFilterEnabled", new
            {
                sourceName,
                filterName,
                filterEnabled = true
            });
        }
    }

    public static async Task<ObsSetupResult> Ensure(
        Func<string, object, Task<JsonElement>> request,
        bool browser,
        string url,
        int width,
        int height,
        string? sceneName = null,
        string chromaColor = "#00FF00"
    )
    {
        string kind = browser ? "browser_source" : "dshow_input", preferred = browser ? "APEX CameraD · Browser" : "APEX CameraD · Camera";
        var scene = sceneName ?? (await request("GetCurrentProgramScene", new
        {
        })).GetProperty("currentProgramSceneName").GetString()!;
        var inputs = (await request("GetInputList", new
        {
        })).GetProperty("inputs").EnumerateArray().ToArray();
        string? name = null;
        var matches = new List<string>();
        foreach (var input in inputs)
        {
            if (input.GetProperty("inputKind").GetString() != kind)
                continue;
            string candidate = input.GetProperty("inputName").GetString()!;
            var settings = (await request("GetInputSettings", new
            {
                inputName = candidate
            })).GetProperty("inputSettings");
            bool owned = browser ? settings.TryGetProperty("url", out var address) && SameBrowser(address.GetString(), url) : settings.TryGetProperty("video_device_id", out var device) && CameraDevice(device.GetString());
            if (owned)
                matches.Add(candidate);
        }

        var present = new HashSet<string>();
        var visited = new HashSet<string>();
        async Task Visit(string sceneName, bool group = false)
        {
            if (!visited.Add(sceneName))
                return;
            var items = (await request(group ? "GetGroupSceneItemList" : "GetSceneItemList", new
            {
                sceneName
            })).GetProperty("sceneItems");
            foreach (var item in items.EnumerateArray())
            {
                string sourceName = item.GetProperty("sourceName").GetString()!;
                present.Add(sourceName);
                if (item.TryGetProperty("isGroup", out var isGroup) && isGroup.ValueKind == JsonValueKind.True)
                    await Visit(sourceName, true);
                else if (item.TryGetProperty("sourceType", out var sourceType) && sourceType.GetString() == "OBS_SOURCE_TYPE_SCENE")
                    await Visit(sourceName);
            }
        }

        await Visit(scene);
        if (matches.Count > 0)
            name = matches.FirstOrDefault(present.Contains) ?? (matches.Contains(preferred) ? preferred : matches[0]);
        // Never overwrite an unrelated source that happens to have our preferred name.
        bool created = name == null;
        if (created)
        {
            name = preferred;
            if (inputs.Any(i => i.GetProperty("inputName").GetString() == name))
                throw new IOException("OBS: source name is already in use: " + name);
        }

        object settingsToApply = browser ? new
        {
            url,
            width,
            height
        } : new
        {
        };
        if (browser && created)
        {
            await request("CreateInput", new
            {
                sceneName = scene,
                inputName = name,
                inputKind = kind,
                inputSettings = settingsToApply,
                sceneItemEnabled = true
            });
            return new(name!, true);
        }

        if (!browser)
        {
            // OBS exposes the actual symbolic link, which must not be guessed from a display name.
            // Query on an existing capture source where possible; otherwise use a disabled temporary input.
            bool temporary = false;
            try
            {
                if (created)
                {
                    await request("CreateInput", new
                    {
                        sceneName = scene,
                        inputName = name,
                        inputKind = kind,
                        inputSettings = new
                        {
                        },
                        sceneItemEnabled = false
                    });
                    temporary = true;
                }

                var devices = (await request("GetInputPropertiesListPropertyItems", new
                {
                    inputName = name,
                    propertyName = "video_device_id"
                })).GetProperty("propertyItems");
                var device = devices.EnumerateArray().FirstOrDefault(d => IsCamera(d.GetProperty("itemName").GetString()) && d.GetProperty("itemEnabled").GetBoolean());
                if (device.ValueKind == JsonValueKind.Undefined)
                    throw new IOException("OBS: APEX CameraD virtual camera not found. Enable the virtual camera first.");
                settingsToApply = new
                {
                    video_device_id = device.GetProperty("itemValue").GetString(),
                    res_type = 0
                };
                await request("SetInputSettings", new
                {
                    inputName = name,
                    inputSettings = settingsToApply,
                    overlay = true
                });
                await EnsureChromaFilter(request, name!, chromaColor);
                temporary = false;
            }
            finally
            {
                if (temporary)
                    await request("RemoveInput", new
                    {
                        inputName = name
                    });
            }
        }
        else
            await request("SetInputSettings", new
            {
                inputName = name,
                inputSettings = settingsToApply,
                overlay = true
            });
        if (!created && present.Contains(name!))
            return new(name!, false);
        var items = (await request("GetSceneItemList", new
        {
            sceneName = scene
        })).GetProperty("sceneItems").EnumerateArray()
            .Where(i => i.GetProperty("sourceName").GetString() == name)
            .ToArray();
        if (items.Length == 0)
            await request("CreateSceneItem", new
            {
                sceneName = scene,
                sourceName = name,
                sceneItemEnabled = true
            });
        else if (created)
            await request("SetSceneItemEnabled", new
            {
                sceneName = scene,
                sceneItemId = items[0].GetProperty("sceneItemId").GetInt32(),
                sceneItemEnabled = true
            });
        return new(name!, created || items.Length == 0);
    }
}
