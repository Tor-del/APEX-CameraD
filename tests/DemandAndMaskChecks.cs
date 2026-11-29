using System.Diagnostics;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ApexCamera;

static class DemandAndMaskChecks
{
    static void Check(bool ok, string text)
    {
        if (!ok)
            throw new Exception(text);
        Console.WriteLine("PASS " + text);
    }

    static async Task Until(Func<bool> condition)
    {
        for (int i = 0; i < 150 && !condition(); i++)
            await Task.Delay(40);
        if (!condition())
            throw new Exception("Demand condition did not complete");
    }

    static ProcessStartInfo Child()
    {
        var executable = Environment.ProcessPath!;
        var info = new ProcessStartInfo(executable);
        if (Path.GetFileNameWithoutExtension(executable) == "dotnet")
            info.ArgumentList.Add(typeof(DemandAndMaskChecks).Assembly.Location);
        foreach (var arg in new[] {
            "--test-capture-host",
            Environment.ProcessId.ToString(),
            "normal"
        }

        )
            info.ArgumentList.Add(arg);
        return info;
    }

    public static async Task Run(string root, bool ci, GpuRenderer renderer)
    {
        Check(
            !CaptureDemand.Needed(false, false, false) && CaptureDemand.Needed(false, true, false) && CaptureDemand.Needed(false, false, true) && CaptureDemand.Needed(true, false, false),
            "capture needs a real output or visible preview, not enabled virtual registration"
        );
        Check(
            !CaptureDemand.Tracking(new HashSet<string> { "status" }, new()
            {
                Models = new(Face: true)
            }) && !CaptureDemand.Tracking(new HashSet<string> { "face" }, new()
            {
                Models = new(Hands: true)
            }) && CaptureDemand.Tracking(new HashSet<string> { "face" }, new()
            {
                Models = new(Face: true)
            }),
            "status and disabled recognition subscriptions do not wake capture"
        );
        int launches = 0;
        bool visible = false, browser = false, native = false;
        var camera = new CameraCapture(() =>
        {
            launches++;
            return Child();
        });
        await using (var pipeline = new VideoPipeline(new(), ci, camera))
        {
            pipeline.NeedsPreview = () => visible;
            pipeline.NeedsPng = () => browser;
            pipeline.NativeOutputRate = () => native ? 30 : 0;
            await pipeline.Start();
            await pipeline.Modes("synthetic");
            await Task.Delay(350);
            Check(
                pipeline.Wanted && pipeline.CameraState == "standby" && launches == 0,
                "hidden startup and profile queries do not open an unused physical camera"
            );
            native = true;
            await Until(() => pipeline.CameraState == "running");
            Check(launches == 1, "a native reader wakes an armed source");
            native = false;
            await Until(() => pipeline.CameraState == "standby");
            Check(pipeline.Wanted && pipeline.Actual == null, "last reader disconnect pauses capture while keeping its intent");
            browser = true;
            await Until(() => pipeline.CameraState == "running");
            Check(launches == 2, "an OBS reader wakes capture again");
            browser = false;
            await Until(() => pipeline.CameraState == "standby");
            visible = true;
            await Until(() => pipeline.CameraState == "running");
            Check(launches == 3, "restoring a visible preview resumes capture");
            await pipeline.Stop();
            await Task.Delay(300);
            Check(!pipeline.Wanted && launches == 3, "explicit source stop is respected even with a visible consumer");
        }

        Check(!new Settings().BrowserOutputEnabled, "OBS browser output is disabled by default");
        await using (var browserPipeline = new VideoPipeline(new(), ci, new CameraCapture(Child)))
        await using (var server = new LocalServer(browserPipeline, new SettingsStore(Path.Combine(root, "browser-demand")), 17488))
        {
            browserPipeline.NeedsPreview = () => false;
            await server.Start();
            using var socket = new System.Net.WebSockets.ClientWebSocket();
            await socket.ConnectAsync(new($"ws://127.0.0.1:17488/video?token={server.Tokens.Obs}"), default);
            await Until(() => server.ObsClients == 1);
            await browserPipeline.Start();
            await Task.Delay(350);
            Check(
                browserPipeline.CameraState == "standby" && !browserPipeline.HasCaptureDemand && browserPipeline.LatestPng == null,
                "connected browser cannot wake capture or encode PNG while OBS output is disabled"
            );
            browserPipeline.Update(browserPipeline.Settings with
            {
                BrowserOutputEnabled = true
            });
            await Until(() => browserPipeline.CameraState == "running" && browserPipeline.LatestPng != null);
            Check(browserPipeline.HasCaptureDemand, "enabling OBS output wakes an armed camera for an existing browser client");
            browserPipeline.Update(browserPipeline.Settings with
            {
                BrowserOutputEnabled = false
            });
            await Until(() => browserPipeline.CameraState == "standby");
            using (var state = System.Text.Json.JsonDocument.Parse(JsonData.Serialize(browserPipeline.ObsState())))
                Check(!state.RootElement.GetProperty("running").GetBoolean(), "disabled browser output is hidden even when a client remains connected");
            long Rendered()
            {
                using var status = System.Text.Json.JsonDocument.Parse(JsonData.Serialize(browserPipeline.Status()));
                return status.RootElement.GetProperty("renderer").GetProperty("framesRendered").GetInt64();
            }

            long rendered = Rendered();
            await Task.Delay(300);
            Check(Rendered() == rendered && browserPipeline.LatestPng == null, "disabling the only video consumer stops rendering and clears the cached PNG");
            socket.Abort();
            await Until(() => server.ObsClients == 0);
            browserPipeline.Update(browserPipeline.Settings with
            {
                BrowserOutputEnabled = true
            });
            await Task.Delay(350);
            Check(
                !browserPipeline.HasCaptureDemand && browserPipeline.CameraState == "standby" && browserPipeline.LatestPng == null,
                "enabled OBS output without browser clients neither renders nor encodes video"
            );
        }

        var slate = new SourceSlate().Get(640, 360, "ru");
        Check(
            slate.Frame.Width == 640 && slate.Png.Length > 1000 && Enumerable.Range(0, 640 * 360).All(i => slate.Frame.Bgra[i * 4 + 3] == 255),
            "disconnected camera slate is an opaque text-free camera icon frame"
        );
        const int w = 32, h = 32;
        var frame = new RawFrame(800, Clock.Ms, DateTimeOffset.UtcNow, w, h, Enumerable.Range(0, w * h).SelectMany(_ => new byte[] { 40, 90, 180, 255 }).ToArray());
        int At(int x, int y) => (y * w + x) * 4;
        foreach (var shape in new[] {
            "circle",
            "square",
            "rounded",
            "star",
            "triangle",
            "diamond",
            "hexagon"
        }

        )
        {
            var effect = EffectOptions.Create("mask") with
            {
                MaskShape = shape,
                MaskScale = .75f,
                MaskFeather = 0
            };
            var result = renderer.Render(frame, null, new()
            {
                Effects = [effect]
            });
            Check(result.Bgra[At(0, 0) + 3] == 0 && result.Bgra[At(16, 16) + 3] == 255, shape + " clipping hides corners and keeps the center");
            var inverse = renderer.Render(frame, null, new()
            {
                Effects = [effect with { MaskInvert = true }]
            });
            Check(inverse.Bgra[At(0, 0) + 3] == 255 && inverse.Bgra[At(16, 16) + 3] == 0, shape + " clipping can be inverted");
        }

        var roundMask = EffectOptions.Create("mask") with
        {
            MaskShape = "rounded",
            MaskScale = .75f,
            MaskFeather = 0
        };
        var sharp = renderer.Render(frame, null, new()
        {
            Effects = [roundMask with { MaskCornerRadius = 0 }]
        });
        var round = renderer.Render(frame, null, new()
        {
            Effects = [roundMask with { MaskCornerRadius = 1 }]
        });
        Check(
            sharp.Bgra[At(5, 5) + 3] == 255 && round.Bgra[At(5, 5) + 3] == 0 && round.Bgra[At(16, 16) + 3] == 255,
            "rounded-square radius spans sharp corners through fully rounded edges"
        );
        Check(
            (roundMask with
            {
                MaskCornerRadius = 9
            }).Normalize().MaskCornerRadius == 1 && (roundMask with
            {
                MaskCornerRadius = -1
            }).Normalize().MaskCornerRadius == 0,
            "mask radius is bounded on imported settings"
        );
        var empty = renderer.Render(frame, null, new()
        {
            Effects = [EffectOptions.Create("mask") with { Intensity = 0 }]
        });
        Check(empty.Bgra.SequenceEqual(frame.Bgra), "disabled mask intensity is a bypass");
        var file = Path.Combine(root, "custom-mask.png");
        var image = BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgra32, null, new byte[] { 255, 255, 255, 0, 255, 255, 255, 255, 255, 255, 255, 0, 255, 255, 255, 255 }, 8);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using (var output = File.Create(file))
            encoder.Save(output);
        var custom = renderer.Render(
            frame,
            null,
            new()
            {
                Effects = [EffectOptions.Create("mask") with { MaskShape = "image", MaskImage = file, MaskScale = 1, MaskFeather = 0 }]
            }
        );
        Check(custom.Bgra[At(1, 16) + 3] == 0 && custom.Bgra[At(30, 16) + 3] == 255, "image mask automatically uses its alpha channel");
        var mark = new RawFrame(1, Clock.Ms, DateTimeOffset.UtcNow, 2, 2, [0, 255, 0, 255, 0, 255, 0, 255, 0, 255, 0, 255, 0, 255, 0, 255]);
        var layer = new OverlayLayer("clip", mark, new(2, 2), new(8, 0), new(0, 8));
        var clipped = renderer.Render(frame, null, new()
        {
            Effects = [EffectOptions.Create("mask") with { MaskScale = .5f, MaskFeather = 0 }]
        }, [layer]);
        Check(clipped.Bgra[At(2, 2) + 3] == 0, "output mask clips media attachments as well as camera pixels");
    }
}
