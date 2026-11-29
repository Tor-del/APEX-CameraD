using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ApexCamera;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;

static class ObsWireChecks
{
    public static async Task Run()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        app.UseWebSockets();
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        app.Map(
            "/",
            async context =>
            {
                try
                {
                    using var socket = await context.WebSockets.AcceptWebSocketAsync();
                    using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                    async Task Send(object value, bool fragmented = false)
                    {
                        var bytes = Encoding.UTF8.GetBytes(JsonData.Serialize(value));
                        if (fragmented)
                        {
                            int middle = bytes.Length / 2;
                            await socket.SendAsync(bytes.AsMemory(0, middle), WebSocketMessageType.Text, false, limit.Token);
                            await socket.SendAsync(bytes.AsMemory(middle), WebSocketMessageType.Text, true, limit.Token);
                        }
                        else
                            await socket.SendAsync(bytes, WebSocketMessageType.Text, true, limit.Token);
                    }

                    async Task<JsonElement> Receive()
                    {
                        var bytes = new byte[8192];
                        var part = await socket.ReceiveAsync(bytes, limit.Token);
                        using var json = JsonDocument.Parse(bytes.AsMemory(0, part.Count));
                        return json.RootElement.Clone();
                    }

                    await Send(new
                    {
                        op = 0,
                        d = new
                        {
                            rpcVersion = 1,
                            authentication = new
                            {
                                salt = "fixture-salt",
                                challenge = "fixture-challenge"
                            }
                        }
                    });
                    var identify = await Receive();
                    string Hash(string s) => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
                    if (identify.GetProperty("d").GetProperty("authentication").GetString() != Hash(Hash("fixture-passwordfixture-salt") + "fixture-challenge"))
                        throw new Exception("OBS authentication challenge was not computed correctly");
                    await Send(new
                    {
                        op = 2,
                        d = new
                        {
                            negotiatedRpcVersion = 1
                        }
                    });
                    for (int i = 0; i < 2; i++)
                    {
                        var request = await Receive();
                        var data = request.GetProperty("d");
                        if (data.GetProperty("requestType").GetString() != "GetSceneList")
                            throw new Exception("Wrong OBS request type");
                        await Send(new
                        {
                            op = 5,
                            d = new
                            {
                                eventType = "ignored"
                            }
                        });
                        await Send(
                                new
                                {
                                    op = 7,
                                    d = new
                                    {
                                        requestId = data.GetProperty("requestId").GetString(),
                                        requestStatus = new
                                        {
                                            result = true,
                                            code = 100
                                        },
                                        responseData = new
                                        {
                                            scenes = new[] { new { sceneName = "First" }, new { sceneName = "Second" } }
                                        }
                                    }
                                },
                                true
                            );
                    }

                    completed.SetResult();
                }
                catch (Exception e)
                {
                    completed.TrySetException(e);
                }
            }
        );
        await app.StartAsync();
        try
        {
            int port = new Uri(app.Urls.Single()).Port;
            using var client = new ObsConnection();
            await client.Connect(port, "fixture-password");
            var first = await client.Request("GetSceneList", new
            {
            });
            if (first.GetProperty("scenes").GetArrayLength() != 2)
                throw new Exception("OBS scene list was not decoded");
            // A user may spend longer than the request timeout choosing a scene.
            await Task.Delay(TimeSpan.FromSeconds(13));
            await client.Request("GetSceneList", new
            {
            });
            await completed.Task;
            Console.WriteLine("PASS OBS wire authentication, fragmented responses, event filtering and idle scene selection");
        }
        finally
        {
            await app.StopAsync();
        }
    }
}
