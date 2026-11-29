using ApexCamera;
using System.IO;

static class TapeAndResumeChecks
{
    static void Check(bool value, string text)
    {
        if (!value)
            throw new Exception(text);
        Console.WriteLine("PASS " + text);
    }

    public static async Task Run(string root, GpuRenderer renderer)
    {
        var calls = new List<string>();
        Task Call(string name)
        {
            calls.Add(name);
            return Task.CompletedTask;
        }

        var enabled = new UiOptions(VirtualCameraEnabled: true, CaptureWasRunning: true);
        await VirtualCameraResume.Restore(enabled, () => Call("capture"), () => Call("virtual"), () => Call("update"));
        Check(
            calls.SequenceEqual(new[] { "update", "capture", "virtual" }),
            "outdated installed virtual component updates before restoring capture and publication"
        );
        calls.Clear();
        await VirtualCameraResume.Restore(enabled with
        {
            VirtualCameraEnabled = false
        }, () => Call("capture"), () => Call("virtual"), () => Call("update"));
        Check(calls.SequenceEqual(new[] { "capture" }), "startup never installs an unused virtual component");
        calls.Clear();
        bool canceled = false;
        try
        {
            await VirtualCameraResume.Restore(enabled, () => Call("capture"), () => Call("virtual"), () => throw new System.ComponentModel.Win32Exception(1223));
        }
        catch (System.ComponentModel.Win32Exception)
        {
            canceled = true;
        }

        Check(canceled && calls.Count == 0, "canceled component update does not start an incompatible virtual camera");
        var state = VirtualCameraResume.Remember(new(), true, true);
        await VirtualCameraResume.Restore(state, () => Call("capture"), () => Call("virtual"));
        Check(calls.SequenceEqual(new[] { "capture", "virtual" }), "resume starts the previously running source before the virtual camera");
        calls.Clear();
        await VirtualCameraResume.Restore(state with
        {
            CaptureWasRunning = false
        }, () => Call("capture"), () => Call("virtual"));
        Check(calls.SequenceEqual(new[] { "virtual" }), "resume keeps a previously stopped source off");
        calls.Clear();
        await VirtualCameraResume.Restore(state with
        {
            VirtualCameraEnabled = false
        }, () => Call("capture"), () => Call("virtual"));
        Check(calls.SequenceEqual(new[] { "capture" }), "a remembered OBS source is armed even when virtual output is disabled");
        var store = new SettingsStore(Path.Combine(root, "resume"));
        store.Save(new()
        {
            Ui = state
        });
        Check(store.Load().Ui.VirtualCameraEnabled && store.Load().Ui.CaptureWasRunning, "camera resume state persists with global UI settings");
        var shape = VirtualVideoFormat.From(new()
        {
            Camera = new(Width: 1920, Height: 1080, Fps: 60),
            Image = new(Rotation: 90)
        }, null);
        Check(
            shape == new VirtualVideoFormat(1080, 1920, 60) && VirtualVideoFormat.From(new(), new(640, 480, 25, "NV12")) == new VirtualVideoFormat(640, 480, 25),
            "virtual output follows the actual source and output rotation without a resolution selector"
        );
        const int w = 32, h = 16;
        var now = Clock.Ms;
        var frame = new RawFrame(
            100,
            now,
            DateTimeOffset.UtcNow,
            w,
            h,
            Enumerable.Range(0, w * h).SelectMany(i => new byte[] { 128, (byte)((i / w) * 12), (byte)((i % w) * 7), 255 }).ToArray()
        );
        var tape = EffectOptions.Create("vhs") with
        {
            VhsShift = 6,
            VhsSpeed = 0,
            VhsBandHeight = 2
        };
        var moved = renderer.Render(frame, null, new()
        {
            Effects = [tape]
        });
        Check(
            !moved.Bgra.SequenceEqual(frame.Bgra) && Enumerable.Range(0, w * h).All(i => Math.Abs(moved.Bgra[i * 4 + 1] - frame.Bgra[i * 4 + 1]) <= 1 && moved.Bgra[i * 4 + 3] == 255),
            "VHS shifts individual bands horizontally while preserving rows and alpha"
        );
        Check(
            renderer.Render(frame, null, new()
            {
                Effects = [tape with { VhsShift = 0 }]
            }).Bgra.SequenceEqual(frame.Bgra),
            "zero VHS displacement is a bypass"
        );
        var mask = new MaskFrame(frame.Number, frame.CapturedMs, w, h, Enumerable.Range(0, w * h).Select(i => i % w < w / 2 ? 1f : 0f).ToArray());
        var scoped = renderer.Render(frame, mask, new()
        {
            Effects = [tape with { Target = "person" }]
        });
        Check(
            Enumerable.Range(0, w * h).Where(i => i % w >= w / 2)
                .All(i => Enumerable.Range(0, 4).All(c => scoped.Bgra[i * 4 + c] == frame.Bgra[i * 4 + c])),
            "VHS person scope leaves the background unchanged"
        );
        var flat = frame with
        {
            Bgra = Enumerable.Range(0, w * h).SelectMany(_ => new byte[] { 128, 128, 128, 255 }).ToArray()
        };
        var grain = EffectOptions.Create("film_grain") with
        {
            Intensity = 50,
            GrainSpeed = 0,
            GrainEvolution = 0
        };
        var still = renderer.Render(flat, null, new()
        {
            Effects = [grain]
        });
        var later = flat with
        {
            CapturedMs = flat.CapturedMs + 1000,
            Number = 101
        };
        Check(
            still.Bgra.SequenceEqual(renderer.Render(later, null, new()
            {
                Effects = [grain]
            }).Bgra),
            "zero grain speed and refresh keep a fixed pattern"
        );
        // A separate renderer gives animation time zero a known frame origin.
        // This renderer has already seen frame, so compare relative translations.
        var right0 = renderer.Render(flat, null, new()
        {
            Effects = [grain with { GrainSpeed = 2, GrainDirection = 0 }]
        });
        var right1 = renderer.Render(later, null, new()
        {
            Effects = [grain with { GrainSpeed = 2, GrainDirection = 0 }]
        });
        int Pixel(int x, int y) => (y * w + x) * 4;
        Check(
            Enumerable.Range(4, w - 4).All(x => right1.Bgra[Pixel(x, 5)] == right0.Bgra[Pixel(x - 2, 5)]),
            "grain direction zero moves its pattern right at the configured pixel speed"
        );
        var down0 = renderer.Render(flat, null, new()
        {
            Effects = [grain with { GrainSpeed = 2, GrainDirection = 90 }]
        });
        var down1 = renderer.Render(later, null, new()
        {
            Effects = [grain with { GrainSpeed = 2, GrainDirection = 90 }]
        });
        Check(
            Enumerable.Range(4, h - 4).All(y => down1.Bgra[Pixel(8, y)] == down0.Bgra[Pixel(8, y - 2)]),
            "grain direction ninety moves its pattern down"
        );
        Check(
            !still.Bgra.SequenceEqual(renderer.Render(later, null, new()
            {
                Effects = [grain with { GrainEvolution = 3 }]
            }).Bgra),
            "grain pattern refresh is independent of drift speed"
        );
    }
}
