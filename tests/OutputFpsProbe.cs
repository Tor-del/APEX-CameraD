using ApexCamera;
using System.Diagnostics;
using System.IO;
using System.Net.WebSockets;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;

sealed class TimedCaptureBackend(string mode) : ICameraBackend
{
    readonly int[] shape = mode.Split('-').Skip(1).Select(int.Parse).ToArray();
    readonly CancellationTokenSource stop = new();
    Task? delivery;

    public CameraMode? Actual => new(shape[1], shape[2], shape[0], "BGRA8");

    public bool Shared => false;

    public event Action<RawFrame>? Frame;

    public event Action<string>? Failed
    {
        add
        {
        }

        remove
        {
        }
    }

    public Task<CameraMode[]> Open(string id) => Task.FromResult(new[] { Actual! });

    public Task Start(CameraOptions options)
    {
        var photo = new BitmapImage(new Uri(Path.Combine(AppContext.BaseDirectory, "Fixtures/astronaut.png")));
        var scaled = new TransformedBitmap(photo, new ScaleTransform(shape[1] / (double)photo.PixelWidth, shape[2] / (double)photo.PixelHeight));
        var converted = new FormatConvertedBitmap(scaled, PixelFormats.Bgra32, null, 0);
        var pixels = new byte[shape[1] * shape[2] * 4];
        converted.CopyPixels(pixels, shape[1] * 4, 0);
        var random = new Random(273);
        for (int i = 0; i < pixels.Length; i += 4)
        {
            for (int c = 0; c < 3; c++)
                pixels[i + c] = (byte)Math.Clamp(pixels[i + c] + random.Next(-4, 5), 0, 255);
            pixels[i + 3] = 255;
        }

        delivery = Task.Run(async () =>
        {
            double due = Clock.Ms, period = 1000d / shape[0];
            long number = 0;
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    double wait = due - Clock.Ms;
                    if (wait > 0)
                        await Task.Delay(TimeSpan.FromMilliseconds(wait), stop.Token);
                    Frame?.Invoke(new(++number, Clock.Ms, DateTimeOffset.UtcNow, shape[1], shape[2], pixels));
                    due += period;
                    if (Clock.Ms - due > period)
                        due = Clock.Ms;
                }
            }
            catch (OperationCanceledException)
            {
            }
        });
        return Task.CompletedTask;
    }

    public async Task Stop()
    {
        stop.Cancel();
        if (delivery != null)
            await delivery;
    }

    public async ValueTask DisposeAsync()
    {
        await Stop();
        stop.Dispose();
    }
}

static class OutputFpsProbe
{
    public static async Task Run()
    {
        Settings saved = new();
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "APEX CameraD/settings.json");
        if (File.Exists(path))
            saved = (JsonSerializer.Deserialize<Settings>(File.ReadAllText(path), JsonData.Options) ?? new()).Normalize();
        foreach (var (fps, limit, w, h, profile) in new[] {
            (30, 30, 320, 180, false),
            (60, 30, 320, 180, false),
            (60, 60, 320, 180, false),
            (30, 30, 1920, 1080, false),
            (60, 30, 1920, 1080, false),
            (30, 30, 1920, 1080, true),
            (60, 30, 1920, 1080, true)
        }

        )
        {
            var root = Path.Combine(Path.GetTempPath(), "APEX-FPS-" + Guid.NewGuid().ToString("N"));
            var capture = new CameraCapture(() =>
            {
                var info = new ProcessStartInfo(Environment.ProcessPath!);
                if (Path.GetFileNameWithoutExtension(info.FileName) == "dotnet")
                    info.ArgumentList.Add(typeof(OutputFpsProbe).Assembly.Location);
                foreach (var value in new[] {
                    "--test-capture-host",
                    Environment.ProcessId.ToString(),
                    $"timed-{fps}-{w}-{h}"
                }

                )
                    info.ArgumentList.Add(value);
                return info;
            });
            var config = (profile ? saved : new Settings()) with
            {
                Camera = new(Width: w, Height: h, Fps: fps),
                OutputFps = limit,
                BrowserOutputEnabled = true,
                Ui = new()
            };
            await using var pipeline = new VideoPipeline(config, cameraCapture: capture);
            await using var server = new LocalServer(pipeline, new SettingsStore(root), 17489);
            await server.Start();
            pipeline.NeedsPreview = () => true;
            using var ws = new ClientWebSocket();
            await ws.ConnectAsync(new($"ws://127.0.0.1:17489/video?token={server.Tokens.Obs}"), default);
            long encoded = 0, received = 0, bytes = 0;
            pipeline.Png += data =>
            {
                Interlocked.Increment(ref encoded);
                Interlocked.Add(ref bytes, data.Length);
            };
            using var stop = new CancellationTokenSource();
            var receiver = Task.Run(async () =>
            {
                try
                {
                    var buffer = new byte[65536];
                    while (!stop.IsCancellationRequested)
                    {
                        var message = await ws.ReceiveAsync(buffer, stop.Token);
                        if (message.MessageType == WebSocketMessageType.Close)
                            break;
                        if (message.EndOfMessage)
                            Interlocked.Increment(ref received);
                    }
                }
                catch (OperationCanceledException)
                {
                }
                catch (WebSocketException)
                {
                }
            });
            await pipeline.Start();
            await Task.Delay(2000);
            (long C, long R) Snapshot()
            {
                using var status = JsonDocument.Parse(JsonData.Serialize(pipeline.Status()));
                var r = status.RootElement.GetProperty("renderer");
                return (r.GetProperty("framesReceived").GetInt64(), r.GetProperty("framesRendered").GetInt64());
            }

            var before = Snapshot();
            long e0 = encoded, n0 = received, b0 = bytes;
            var clock = Stopwatch.StartNew();
            await Task.Delay(4000);
            double seconds = clock.Elapsed.TotalSeconds;
            var after = Snapshot();
            using var metrics = JsonDocument.Parse(JsonData.Serialize(pipeline.Status()));
            var diagnostics = metrics.RootElement.GetProperty("diagnostics");
            Console.WriteLine(JsonData.Serialize(new
            {
                profile = profile ? "saved" : "baseline",
                gpu = pipeline.Gpu,
                renderMs = diagnostics.GetProperty("renderMs").GetDouble(),
                encodeMs = diagnostics.GetProperty("pngEncodeMs").GetDouble(),
                compression = diagnostics.GetProperty("pngCompression").GetString(),
                outputWidth = pipeline.LatestFrame?.Width,
                outputHeight = pipeline.LatestFrame?.Height,
                cadenceSkips = metrics.RootElement.GetProperty("renderer").GetProperty("cadenceSkips").GetInt64(),
                sourceFps = fps,
                limit,
                width = w,
                height = h,
                captureFps = (after.C - before.C) / seconds,
                renderFps = (after.R - before.R) / seconds,
                encodedFps = (encoded - e0) / seconds,
                websocketFps = (received - n0) / seconds,
                megabytesPerSecond = (bytes - b0) / seconds / 1e6
            })
                    .ReplaceLineEndings(" "));
            stop.Cancel();
            ws.Abort();
            await receiver;
        }
    }
}
