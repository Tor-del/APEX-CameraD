using System.Reflection;
using System.Text.Json;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ApexCamera;

static class CleanFrameHoldChecks
{
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        Console.WriteLine("PASS " + message);
    }

    public static async Task Run()
    {
        var options = new ObsOptions(AwayEnabled: true, AwayMode: "last_empty_frame",
            AwayEffects: [EffectOptions.Create("monochrome")], AwayDuration: 0, ReturnDuration: 1000, ReturnAssembly: new(true, 1000)).Normalize();
        var restored = JsonSerializer.Deserialize<ObsOptions>(JsonData.Serialize(options), JsonData.Options)!.Normalize();
        Check(restored.AwayMode == "last_empty_frame" && restored.UsesEmptyCameraFrame && !new ObsOptions().UsesEmptyCameraFrame &&
            !JsonSerializer.Deserialize<ObsOptions>("{}", JsonData.Options)!.UsesEmptyCameraFrame,
            "last-empty-frame mode persists and old profiles retain live camera by default");
        var migrated = JsonSerializer.Deserialize<ObsOptions>("{\"awayMode\":\"camera\",\"holdCleanFrameUntilReturn\":true}", JsonData.Options)!.Normalize();
        Check(migrated.AwayMode == "last_empty_frame" && !migrated.HoldCleanFrameUntilReturn && !JsonData.Serialize(migrated).Contains("holdCleanFrameUntilReturn"),
            "previous enabled checkbox migrates once to the dedicated menu mode");
        Check((migrated with { AwayMode = "camera" }).Normalize().AwayMode == "camera", "switching back to live camera is not overridden by the migrated checkbox");
        var transition = new PresenceTransition();
        transition.Update(true, 1000, options);
        var start = transition.Update(false, 1100, options);
        var fading = transition.Update(false, 1600, options);
        var finished = transition.Update(false, 2100, options);
        var assembly = transition.Update(false, 2600, options);
        Check(start == new PresenceMix(1, 0) && fading == new PresenceMix(.5f, 0) && finished == new PresenceMix(0, 0) && assembly == new PresenceMix(0, .5f),
            "clean hold delays particle assembly until effect removal finishes");
        transition.Reset();
        transition.Update(true, 1000, options with { AwayMode = "color" });
        transition.Update(false, 1100, options with { AwayMode = "color" });
        Check(transition.Update(false, 1600, options with { AwayMode = "color" }) == new PresenceMix(.5f, .5f), "other replacement modes retain parallel assembly timing");
        transition.Reset();
        transition.Update(true, 1000, options);
        transition.Update(false, 1100, options);
        Check(transition.Update(true, 1500, options).AssemblyProgress == 1, "leaving again cancels queued return assembly");

        var config = new Settings { Obs = options with { ReturnAssembly = new(false) } }.Normalize();
        await using var pipeline = new VideoPipeline(config, true);
        using var gpu = new GpuRenderer(true);
        // Exercise the production compositor without opening a camera or racing its
        // worker: inject synthetic detection state and processed frames only.
        const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        var compositor = typeof(VideoPipeline).GetMethod("ApplyPresence", hidden)!;
        var person = typeof(VideoPipeline).GetProperty(nameof(VideoPipeline.PersonPresent))!;
        var absence = (AbsenceGate)typeof(VideoPipeline).GetField("absence", hidden)!.GetValue(pipeline)!;
        const int w = 64, h = 48;
        double now = Clock.Ms;
        RawFrame Raw(long number, byte b, byte g, byte r, int width = w) => new(number, now + number, DateTimeOffset.UtcNow, width, h,
            Enumerable.Range(0, width * h).SelectMany(_ => new byte[] { b, g, r, 255 }).ToArray());
        var emptySource = Raw(1, 0, 200, 0);
        var live = Raw(2, 0, 0, 255);
        OutputFrame Output(RawFrame raw) => new(raw.Number, raw.CapturedMs, raw.Width, raw.Height, raw.Bgra);
        MaskFrame EmptyMask(RawFrame raw) => new(raw.Number, raw.CapturedMs, 1, 1, [0]) { SourceFrame = raw };
        double lastInputTime = 0, testTime = Clock.Ms + 10000;
        long lastInputNumber = 0;
        OutputFrame Apply(RawFrame raw, bool? detected, bool active, PresenceMix mix, Settings settings, MaskFrame? mask)
        {
            testTime += 10;
            raw = raw with { CapturedMs = testTime };
            lastInputTime = raw.CapturedMs;
            lastInputNumber = raw.Number;
            if (mask != null)
                mask = mask with { CapturedMs = raw.CapturedMs - 1, SourceFrame = mask.SourceFrame is { } original ? original with { CapturedMs = raw.CapturedMs - 1 } : null };
            person.SetValue(pipeline, detected);
            absence.Reset();
            if (active) absence.Update(false, raw.CapturedMs, true, 0);
            return (OutputFrame)compositor.Invoke(pipeline, [Output(raw), raw, settings, mix, mask])!;
        }
        OutputFrame Prime(RawFrame raw, bool active, Settings settings, MaskFrame mask)
        {
            Apply(raw, false, active, new(active ? 1 : 0, 1), settings, mask);
            testTime += EmptyFrameCapture.ConfirmationMs / 2 - 10;
            var middle = mask with { Number = mask.Number + 1, SourceFrame = mask.SourceFrame! with { Number = mask.Number + 1 } };
            Apply(raw with { Number = mask.Number + 2 }, false, active, new(active ? 1 : 0, 1), settings, middle);
            testTime += EmptyFrameCapture.ConfirmationMs / 2 - 10;
            var confirmation = mask with { Number = mask.Number + 2, SourceFrame = mask.SourceFrame! with { Number = mask.Number + 2 } };
            return Apply(raw with { Number = mask.Number + 3 }, false, active, new(active ? 1 : 0, 1), settings, confirmation);
        }
        var clean = gpu.Render(emptySource, EmptyMask(emptySource), config);
        var styledClean = gpu.RenderProcessed(clean, config.Obs.AwayEffects!);
        var held = Prime(live, true, config, EmptyMask(emptySource));
        Check(held.Bgra.SequenceEqual(styledClean.Bgra), "hold captures the exact mask input, never a newer frame carrying a stale absence result");
        Check(held.Number == lastInputNumber && held.CapturedMs == lastInputTime, "frozen image keeps live output sequence and timestamps");
        var personMask = new MaskFrame(live.Number, live.CapturedMs, 1, 1, [1]) { SourceFrame = live };
        Check(Apply(live, true, true, new(1, 1), config, personMask).Bgra.SequenceEqual(styledClean.Bgra), "return detection delay never replaces the saved empty frame with a person");
        Check(Apply(live, null, true, new(1, 1), config, null).Bgra.SequenceEqual(styledClean.Bgra), "unknown detection retains the previously verified empty image");
        var backgroundEffects = config with { Obs = config.Obs with { AwayEffects = [EffectOptions.Create("monochrome") with { Target = "background" }] } };
        Check(Apply(live, true, true, new(1, 1), backgroundEffects, personMask).Bgra.SequenceEqual(styledClean.Bgra), "held background effects use an empty mask instead of the live person's silhouette");
        var expected = gpu.BlendFrames(clean, styledClean, .5f);
        Check(Apply(live, true, false, new(.5f, 1), config, personMask).Bgra.SequenceEqual(expected.Bgra), "both layers of effect-removal fade use the empty image, preventing crossfade leakage");
        Check(Apply(live, true, false, new(0, 1), config, personMask).Bgra.SequenceEqual(live.Bgra), "live person becomes visible exactly when effect removal completes");

        var noisyValues = new float[32 * 32];
        noisyValues[10] = .8f;
        var noisyEmpty = new MaskFrame(emptySource.Number, emptySource.CapturedMs, 32, 32, noisyValues) { SourceFrame = emptySource };
        Check(VideoPipeline.DetectPresence(emptySource, config, noisyEmpty, null, null, null) == false, "isolated segmentation noise is classified as absence by the existing detector");
        Check(Prime(live, true, config, noisyEmpty).Bgra.SequenceEqual(styledClean.Bgra), "isolated mask noise must not replace a confirmed empty scene with transparency");
        Apply(live, true, false, new(0, 1), config, personMask);
        Apply(live, false, false, new(0, 1), config, noisyEmpty);
        Check(!pipeline.HasCleanCameraFrame, "a pending snapshot is not visible before the confirmation window");
        Prime(live, false, config, noisyEmpty);
        Check(pipeline.HasCleanCameraFrame, "empty image is saved during absence confirmation before away mode starts");
        Check(Apply(live, true, true, new(1, 1), config, personMask).Bgra.SequenceEqual(styledClean.Bgra), "entering away mode preserves the image collected during the absence delay");
        Apply(live, true, false, new(0, 1), config, personMask);
        Prime(live, true, config, EmptyMask(emptySource));
        var laterEmpty = Raw(10, 200, 0, 0);
        var laterLive = Raw(11, 0, 0, 255);
        var laterStyled = gpu.RenderProcessed(Output(laterEmpty), config.Obs.AwayEffects!);
        testTime += config.Obs.EmptyFrameCaptureInterval;
        Check(Prime(laterLive, true, config, EmptyMask(laterEmpty)).Bgra.SequenceEqual(laterStyled.Bgra),
            "newer verified empty frames replace older snapshots during absence");
        Check(Apply(laterLive, false, true, new(1, 1), config, EmptyMask(emptySource)).Bgra.SequenceEqual(laterStyled.Bgra),
            "an older mask cannot roll back the last saved empty frame");
        Check(Apply(laterLive, true, true, new(1, 1), config, new(laterLive.Number, laterLive.CapturedMs, 1, 1, [1]) { SourceFrame = laterLive }).Bgra.SequenceEqual(laterStyled.Bgra),
            "return freezes the most recent verified empty frame");
        Apply(live, true, false, new(0, 1), config, personMask);

        Check(Apply(live, null, true, new(1, 1), config, null).Bgra.All(v => v == 0), "new absence without a verified empty image uses transparent output");
        Check(Apply(live, true, false, new(.001f, 1), config, personMask).Bgra.All(v => v == 0), "missing clean frame does not leak a person even at the last fade fraction");
        Apply(live, true, false, new(0, 1), config, personMask);
        var uncertain = EmptyMask(emptySource) with { Values = [float.NaN] };
        Check(Apply(live, false, true, new(1, 1), config, uncertain).Bgra.All(v => v == 0), "invalid segmentation cannot seed a verified empty frame");
        Apply(live, true, false, new(0, 1), config, personMask);
        var foregroundValues = new float[32 * 32];
        Array.Fill(foregroundValues, 1f, 0, 100);
        var foreground = noisyEmpty with { Values = foregroundValues };
        Check(Apply(live, false, true, new(1, 1), config, foreground).Bgra.All(v => v == 0), "a mask showing a person cannot seed an empty frame even with a stale absent status");
        Apply(live, true, false, new(0, 1), config, personMask);
        var mismatch = EmptyMask(emptySource) with { Number = 99 };
        Check(Apply(live, false, true, new(1, 1), config, mismatch).Bgra.All(v => v == 0), "mask/source mismatch cannot seed a clean frame");
        Apply(live, true, false, new(0, 1), config, personMask);
        Prime(live, true, config, EmptyMask(emptySource));
        Check(Apply(Raw(3, 0, 0, 255, 32), true, true, new(.5f, 1), config, null).Bgra.All(v => v == 0), "output resize invalidates the saved image and fails closed");
        Check(Apply(live, true, true, new(.5f, 1), config, null).Bgra.All(v => v == 0), "returning to an old resolution cannot resurrect its invalidated image");

        Apply(live, true, false, new(0, 1), config, personMask);
        Prime(live, true, config, EmptyMask(emptySource));
        var assemblyConfig = config with { Obs = options };
        Check(Apply(live, true, false, new(.5f, 0), assemblyConfig, personMask).Bgra.SequenceEqual(expected.Bgra), "queued assembly cannot reveal any person during clean-frame removal");
        Check(Apply(live, true, false, new(0, 0), assemblyConfig, personMask).Bgra.SequenceEqual(clean.Bgra), "assembly begins against the clean background after the hold");
        var partial = Apply(live, true, false, new(0, .5f), assemblyConfig, personMask);
        Check(!partial.Bgra.SequenceEqual(clean.Bgra), "person assembly progresses after effect removal");
        var legacyConfig = config with { Obs = config.Obs with { AwayMode = "camera", HoldCleanFrameUntilReturn = false } };
        var legacyExpected = gpu.BlendFrames(Output(live), gpu.RenderProcessed(Output(live), options.AwayEffects!), .5f);
        Check(Apply(live, true, false, new(.5f, 1), legacyConfig, personMask).Bgra.SequenceEqual(legacyExpected.Bgra), "unchecked option preserves the original live-camera crossfade");
        var color = config with { Obs = options with { AwayMode = "color", HoldCleanFrameUntilReturn = true, ReturnAssembly = new(false) } };
        var withHold = Apply(live, true, false, new(.5f, 1), color, personMask);
        var withoutHold = Apply(live, true, false, new(.5f, 1), color with { Obs = color.Obs with { HoldCleanFrameUntilReturn = false } }, personMask);
        Check(withHold.Bgra.SequenceEqual(withoutHold.Bgra), "clean-camera flag does not change color replacement mode");
        Check(!JsonData.Serialize(EmptyMask(emptySource)).Contains("sourceFrame") && !JsonData.Serialize(EmptyMask(emptySource)).Contains("bgra") && !JsonData.Serialize(EmptyMask(emptySource)).Contains("sourceHasForeground"), "mask JSON never exposes retained inference camera pixels or snapshot metadata");

        var trackingSettings = config;
        using var tracking = new TrackingEngine(() => trackingSettings);
        var input = Raw(100, 40, 80, 120) with { CapturedMs = Clock.Ms };
        tracking.Submit(input);
        for (int i = 0; i < 200 && tracking.Mask?.Number != input.Number; i++) await Task.Delay(25);
        Check(tracking.Mask?.SourceFrame == input, "segmentation snapshot atomically retains its exact input only for clean hold");
        trackingSettings = config with { Background = config.Background with { Smoothing = .95f, MaxMaskAge = 1000 } };
        var photo = new FormatConvertedBitmap(new BitmapImage(new Uri(Path.Combine(AppContext.BaseDirectory, "Fixtures/astronaut.png"))), PixelFormats.Bgra32, null, 0);
        photo.Freeze();
        var pixels = new byte[photo.PixelWidth * photo.PixelHeight * 4];
        photo.CopyPixels(pixels, photo.PixelWidth * 4, 0);
        await Task.Delay(100);
        var warmEmpty = new RawFrame(101, Clock.Ms, DateTimeOffset.UtcNow, photo.PixelWidth, photo.PixelHeight,
            Enumerable.Range(0, photo.PixelWidth * photo.PixelHeight).SelectMany(_ => new byte[] { 40, 80, 120, 255 }).ToArray());
        tracking.Submit(warmEmpty);
        for (int i = 0; i < 200 && tracking.Mask?.Number != warmEmpty.Number; i++) await Task.Delay(25);
        Check(tracking.Mask?.Number == warmEmpty.Number, "empty-scene smoothing baseline is ready");
        await Task.Delay(100);
        var entering = new RawFrame(102, Clock.Ms, DateTimeOffset.UtcNow, photo.PixelWidth, photo.PixelHeight, pixels);
        tracking.Submit(entering);
        for (int i = 0; i < 200 && tracking.Mask?.Number != entering.Number; i++) await Task.Delay(25);
        Check(tracking.Mask?.Number == entering.Number && tracking.Mask.SourceHasForeground == true &&
            VideoPipeline.DetectPresence(entering, trackingSettings, tracking.Mask, null, null, null) == false,
            "real unsmoothed inference blocks entry while strong temporal smoothing still reports absence");
        trackingSettings = config with { Obs = config.Obs with { AwayMode = "camera", HoldCleanFrameUntilReturn = false } };
        await Task.Delay(100);
        input = input with { Number = 103, CapturedMs = Clock.Ms };
        tracking.Submit(input);
        for (int i = 0; i < 200 && tracking.Mask?.Number != input.Number; i++) await Task.Delay(25);
        Check(tracking.Mask?.Number == input.Number && tracking.Mask.SourceFrame == null && tracking.Mask.SourceHasForeground == null, "normal segmentation does not retain clean-hold source pixels or foreground hints");
    }
}
