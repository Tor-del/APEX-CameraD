using System.Net;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Text.Json;
using ApexCamera;
using Microsoft.ML.OnnxRuntime;
using System.Net.Http.Json;
using System.Numerics;

static void Check(bool ok, string message)
{
    if (!ok)
        throw new Exception(message);
    Console.WriteLine("PASS " + message);
}

if (args.Contains("--test-direct-updates"))
{
    await DirectUpdateChecks.Run(Path.Combine(Path.GetTempPath(), "APEX-UpdateTests-" + Guid.NewGuid().ToString("N")));
    return;
}
if (args.Length == 4 && args[0] == "--test-update-cycle")
{
    await DirectUpdateChecks.Cycle(args[1], args[2], args[3]);
    return;
}
if (args.Length == 2 && args[0] == "--test-live-update")
{
    await DirectUpdateChecks.Live(args[1]);
    return;
}

if (args.Length == 3 && args[0] == "--test-vcam-host")
{
    Environment.ExitCode = VirtualCameraHost.Run(
        int.Parse(args[1]),
        (file, mutex) =>
        {
            if (args[2] == "hang-start")
                Thread.Sleep(Timeout.Infinite);
            if (args[2] == "fail")
                throw new IOException("Synthetic startup failure");
        },
        () =>
        {
            if (args[2] == "hang-stop")
                Thread.Sleep(Timeout.Infinite);
        }
    );
    return;
}

if (args.Length == 3 && args[0] == "--test-capture-host")
{
    Environment.ExitCode = CameraCaptureHost.RunSta(
        int.Parse(args[1]),
        () => args[2].StartsWith("timed-") ? (ICameraBackend)new TimedCaptureBackend(args[2]) : new SyntheticCaptureBackend(args[2])
    );
    return;
}

if (args.Length == 5 && args[0] == "--test-native-stream")
{
    NativeStreamProbe.Child(args[1] == "NV12", int.Parse(args[2]), int.Parse(args[3]), int.Parse(args[4]));
    return;
}

if (args.Contains("--probe-output-fps"))
{
    await OutputFpsProbe.Run();
    return;
}

if (args.Length > 0 && args[0] is "--test-frame-optimizations" or "--benchmark-frame-optimizations")
{
    FrameOptimizationChecks.Run(args[0] == "--benchmark-frame-optimizations", args.Length > 1 ? args[1] : null);
    return;
}

if (args.Contains("--benchmark-png"))
{
    StreamingPngChecks.Run();
    StreamingPngChecks.Benchmark();
    return;
}

if (args.Length == 2 && args[0] == "--preview-particles")
{
    PresenceChecks.Preview(args[1]);
    return;
}

if (args.Contains("--test-geometry"))
{
    using var gpu = new GpuRenderer(true);
    OutputGeometryChecks.Run(gpu);
    return;
}

if (args.Length > 0 && args[0] == "--test-art-effects")
{
    using var gpu = new GpuRenderer(true);
    StylizationChecks.Run(gpu);
    OutputGeometryChecks.Run(gpu);
    PencilAndSpatialChecks.Run(gpu, args.Length > 1 ? args[1] : null);
    return;
}
if (args.Length > 0 && args[0] == "--test-glass-ascii-return")
{
    GlassAsciiReturnChecks.Timers();
    using var gpu = new GpuRenderer(true);
    StylizationChecks.Run(gpu);
    GlassAsciiReturnChecks.Render(gpu, args.Length > 1 ? args[1] : null);
    return;
}
if (args.Contains("--test-clean-frame-hold"))
{
    EmptyFrameCaptureChecks.Run();
    await CleanFrameHoldChecks.Run();
    return;
}

if (args.Contains("--test-presence"))
{
    PresenceChecks.Run();
    GlassAsciiReturnChecks.Timers();
    SourceCropChecks.Run();
    FrameOptimizationChecks.Run(false, null);
    using var gpu = new GpuRenderer(true);
    PresenceChecks.Render(gpu);
    await AwayPipelineChecks.Run(true);
    return;
}

if (args.Contains("--test-obs-wire"))
{
    await ObsWireChecks.Run();
    return;
}

if (args.Contains("--test-obs-setup"))
{
    await ObsSetupChecks.Run();
    return;
}

var root = Path.Combine(Path.GetTempPath(), "APEX-CameraD-tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    await CropEditorPreviewChecks.Run();
    await ObsLaunchChecks.Run();
    await ObsWireChecks.Run();
    ObsDiscoveryChecks.Run(root);
    await ObsSetupChecks.Run();
    await CleanFrameHoldChecks.Run();
    EmptyFrameCaptureChecks.Run();
    PresenceChecks.Run();
    GlassAsciiReturnChecks.Timers();
    SourceCropChecks.Run();
    FrameOptimizationChecks.Run(false, null);
    FirstRunChecks.Run(root);
    StreamingPngChecks.Run();
    var absence = new AbsenceGate();
    Check(
        !absence.Update(false, 1000, true, 2000) && !absence.Update(false, 2500, true, 2000) && absence.Update(false, 3000, true, 2000),
        "OBS placeholder waits for continuous absence"
    );
    Check(!absence.Update(true, 3100, true, 2000), "person return immediately clears placeholder");
    absence.Update(false, 3200, true, 2000);
    absence.Update(null, 4000, true, 2000);
    Check(!absence.Update(false, 5000, true, 2000), "unknown inference does not count toward absence delay");
    Check(!absence.Update(false, 8000, true, 2000), "capture gaps reset the absence countdown");
    absence.Update(false, 8200, true, 0);
    Check(absence.Update(null, 8300, true, 3000), "unknown inference retains an already active placeholder");
    Check(!absence.Update(false, 8400, false, 0) && !absence.Active, "OBS absence mode is disabled by default and can be reset");
    Check(
        !new Settings().Obs.AwayEnabled && new Settings().Obs.Opacity == 1 && new Settings { Obs = new(AwayEnabled: true) }.Normalize().NeedsSegmentation,
        "absence detection automatically requests segmentation only when enabled"
    );
    var presenceFrame = new RawFrame(1, 1000, DateTimeOffset.UtcNow, 2, 2, new byte[16]);
    Check(
        VideoPipeline.DetectPresence(presenceFrame, new(), new(1, 1000, 2, 2, [0, 0, 0, 0]), null, null, null) == false && VideoPipeline.DetectPresence(presenceFrame, new(), new(1, 1000, 2, 2, [0, 1, 1, 0]), null, null, null) == true && VideoPipeline.DetectPresence(presenceFrame, new(), null, null, null, null) == null,
        "presence differentiates empty foreground, a person, and unknown inference"
    );
    var placedMedia = new RawFrame(1, 1000, DateTimeOffset.UtcNow, 2, 1, [0, 0, 255, 255, 0, 255, 0, 255]);
    var attachment = new MediaAttachment
    {
        Module = "pose",
        Anchor = "nose",
        Scale = 1
    };
    var sourceGeometry = new RawFrame(1, 1000, DateTimeOffset.UtcNow, 200, 100, new byte[200 * 100 * 4]);
    var mirrored = AttachmentGeometry.Place(attachment, new(new(50, 50), 20, 0), placedMedia, sourceGeometry, new(Mirror: true));
    Check(Vector2.Distance(mirrored.Center, new(150, 50)) < .001 && mirrored.AxisX.X < 0, "attachment geometry follows the camera mirror");
    var rotated = AttachmentGeometry.Place(attachment, new(new(50, 50), 20, 0), placedMedia, sourceGeometry, new(Rotation: 90));
    Check(
        Vector2.Distance(rotated.Center, new(50, 50)) < .001 && Math.Abs(rotated.AxisX.Y - 20) < .001,
        "attachment geometry follows quarter rotation and media aspect ratio"
    );
    var unlimited = new Settings
    {
        Attachments = Enumerable.Range(0, 150).Select(i => new MediaAttachment { Module = "face", Anchor = "nose_tip", Media = "example.png" }).ToArray()
    }.Normalize();
    Check(unlimited.Attachments.Length == 150, "multiple media can share one anchor without a fixed attachment-count limit");
    var mediaCache = new AttachmentMedia();
    var videoAttachment = attachment with
    {
        Media = "test.mp4"
    };
    mediaCache.SetVideo(videoAttachment.Id, videoAttachment.Media, placedMedia);
    Check(ReferenceEquals(mediaCache.Get(videoAttachment), placedMedia), "video attachment frames are handed from the decoder to the renderer");
    mediaCache.Errors[videoAttachment.Id] = "old failure";
    mediaCache.SettingsChanged([videoAttachment], [videoAttachment with { Media = "" }]);
    Check(
        mediaCache.Get(videoAttachment) == null && !mediaCache.Errors.ContainsKey(videoAttachment.Id),
        "clearing video removes old frames and errors immediately"
    );
    var activity = new GestureActivity();
    activity.Record("hands", "thumbs_up", 1000);
    Check(
        activity.Remaining("hands:thumbs_up", 1000) == 1200 && activity.Remaining("hands:thumbs_up", 1600) == 600 && activity.Remaining("hands:thumbs_up", 2300) == 0,
        "gesture feedback is transient and isolated by gesture"
    );
    var startup = AppRestart.StartInfo("C:/Example/APEX CameraD.exe", 12345);
    Check(
        !startup.UseShellExecute && startup.ArgumentList.SequenceEqual(new[] { "--restart-after", "12345" }),
        "restart uses a typed parent-process handoff without shell quoting"
    );
    Check(
        AppRestart.WaitForPreviousInstance(["--restart-after", "2147483647", "--ui-smoke", "output.png"])
            .SequenceEqual(new[] { "--ui-smoke", "output.png" }),
        "restart resumes startup if the previous process has already exited"
    );
    var fresh = new Settings().Normalize();
    Check(
        !fresh.Models.Face && !fresh.Models.Hands && !fresh.Models.Pose && !fresh.Models.Segmentation && fresh.RecognitionRules.All(r => r.Enabled) && fresh.Effects.Length == 0,
        "fresh install keeps recognition modules off, all built-in event rules ready, and effects empty"
    );
    Check(
        EffectCatalog.Ids.Length == 23 && new Settings { Effects = EffectCatalog.Ids.Select(EffectOptions.Create).ToArray() }.Normalize().Effects.Length == 23,
        "all twenty-three post-effects survive settings normalization"
    );
    Check(
        new Settings { Effects = [EffectOptions.Create("selective_color") with { Target = "person" }] }.Normalize().NeedsSegmentation && !new Settings { Effects = [EffectOptions.Create("letterbox") with { Target = "person" }] }.Normalize().NeedsSegmentation,
        "new scoped effects request masks while letterbox remains full-frame"
    );
    int fallbackLoads = 0;
    using (var module = new InferenceModule<TestProvider>(provider =>
    {
        fallbackLoads++;
        if (provider == "DirectML")
            throw new InvalidOperationException("test initialization failure");
        return new(provider);
    }))
        Check(
            module.Device == "CPU" && module.FallbackReason == "test initialization failure" && fallbackLoads == 2,
            "automatic CPU fallback on GPU initialization failure"
        );
    TestProvider? gpuProvider = null;
    int runtimeLoads = 0;
    using (var module = new InferenceModule<TestProvider>(provider =>
    {
        runtimeLoads++;
        var value = new TestProvider(provider);
        if (provider == "DirectML")
            gpuProvider = value;
        return value;
    }))
    {
        int runs = 0;
        module.Run(provider =>
        {
            runs++;
            if (provider.Name == "DirectML")
                throw new InvalidOperationException("test execution failure");
        });
        module.Run(_ => runs++);
        Check(
            module.Device == "CPU" && module.FallbackReason == "test execution failure" && gpuProvider!.Disposed && runtimeLoads == 2 && runs == 3,
            "GPU execution fallback retries once and remains on CPU"
        );
        bool failed = false;
        try
        {
            module.Run(_ => throw new InvalidOperationException("CPU failed"));
        }
        catch (InvalidOperationException)
        {
            failed = true;
        }

        Check(failed && runtimeLoads == 2, "CPU errors remain visible without infinite retry");
    }

    using (var other = new InferenceModule<TestProvider>(provider => new(provider)))
        Check(other.Device == "DirectML" && other.FallbackReason == null, "fallback is independent for each module");
    var mailbox = new EventMailbox();
    mailbox.Put([1], "recognition");
    mailbox.Put([2], "recognition");
    mailbox.Put([3], "face");
    mailbox.Put([4], "face");
    mailbox.Complete();
    var delivered = new List<byte>();
    await foreach (var item in mailbox.Read(default))
        delivered.Add(item[0]);
    Check(delivered.SequenceEqual(new byte[] { 1, 2, 4 }), "event mailbox preserves distinct triggers and coalesces continuous results");
    int explicitLoads = 0;
    bool explicitError = false;
    try
    {
        using var gpu = new InferenceModule<TestProvider>(backend =>
        {
            explicitLoads++;
            throw new InvalidOperationException("GPU unavailable");
        }, "GPU");
    }
    catch (InvalidOperationException)
    {
        explicitError = true;
    }

    Check(explicitError && explicitLoads == 1, "explicit GPU initialization never falls back to CPU");
    using (var cpu = new InferenceModule<TestProvider>(backend => new(backend), "CPU"))
    {
        Check(cpu.Device == "CPU" && cpu.FallbackReason == null, "explicit CPU bypasses DirectML");
        bool error = false;
        try
        {
            cpu.Run(_ => throw new InvalidOperationException("CPU unavailable"));
        }
        catch (InvalidOperationException)
        {
            error = true;
        }

        Check(error, "explicit CPU execution errors remain visible");
    }

    using (var gpu = new InferenceModule<TestProvider>(backend => new(backend), "GPU"))
    {
        bool error = false;
        try
        {
            gpu.Run(_ => throw new InvalidOperationException("GPU execution failed"));
        }
        catch (InvalidOperationException)
        {
            error = true;
        }

        Check(error && gpu.Device == "DirectML" && gpu.FallbackReason == null, "explicit GPU execution never silently falls back");
    }

    Check(!new Settings { Models = new(Segmentation: true) }.Normalize().Models.Segmentation, "segmentation is disabled when nothing needs a mask");
    Check(new Settings { Background = new(Mode: "blur") }.Normalize().Models.Segmentation, "background enables segmentation automatically");
    var scoped = new Settings
    {
        Effects = [EffectOptions.Create("chromatic") with
        {
            Target = "person"
        }

        ]
    };
    Check(scoped.Normalize().Models.Segmentation, "person-scoped effect enables segmentation automatically");
    Check(
        !(scoped with
        {
            Effects = [scoped.Effects[0] with { Enabled = false }]
        }).Normalize().Models.Segmentation,
        "disabling the last scoped effect releases segmentation"
    );
    var independent = new Settings
    {
        Models = new(FaceProcessing: new("CPU", 7, .7f), HandsProcessing: new("GPU", 12, .8f), PoseProcessing: new("Auto", 20, .4f))
    }.Normalize();
    Check(
        independent.Models.Processing("face").Backend == "CPU" && independent.Models.Processing("hands").Backend == "GPU" && independent.Models.Processing("pose").Hz == 20,
        "module backend/rate/confidence settings remain independent"
    );
    var rule = new RecognitionRule
    {
        Module = "hands",
        Gesture = "thumbs_up",
        Side = "any",
        EventName = "thumbs_any",
        MinDuration = 200,
        Cooldown = 1000
    };
    var rules = new[] {
        rule
    };
    var ruleEngine = new RecognitionEvents();
    RawFrame EventFrame(double ms) => new((long)ms, ms, DateTimeOffset.UtcNow, 1, 1, [0, 0, 0, 255]);
    RecognitionMatch Both(RecognitionRule _) => new(.99f, ["left", "right"]);
    RecognitionMatch NoMatch(RecognitionRule _) => new(0, []);
    Check(ruleEngine.Evaluate("hands", rules, EventFrame(100), "test", Both).Length == 0, "recognition rule waits for hold duration");
    var fired = ruleEngine.Evaluate("hands", rules, EventFrame(300), "test", Both);
    Check(
        fired.Length == 1 && fired[0].MatchedSides.Length == 2 && fired[0].Name == "thumbs_any",
        "either-hand rule emits once for two matching hands"
    );
    Check(ruleEngine.Evaluate("hands", rules, EventFrame(500), "test", Both).Length == 0, "recognition rule does not repeat while held");
    ruleEngine.Evaluate("hands", rules, EventFrame(600), "test", NoMatch);
    ruleEngine.Evaluate("hands", rules, EventFrame(700), "test", Both);
    Check(ruleEngine.Evaluate("hands", rules, EventFrame(900), "test", Both).Length == 0, "recognition cooldown suppresses an early repeat");
    Check(ruleEngine.Evaluate("hands", rules, EventFrame(1300), "test", Both).Length == 1, "recognition rule rearms after release and cooldown");
    ruleEngine.Reset();
    ruleEngine.Evaluate("hands", rules, EventFrame(2000), "test", Both);
    Check(ruleEngine.Evaluate("hands", rules, EventFrame(3000), "test", Both).Length == 0, "stale frame gap cannot count toward hold");
    Check(ruleEngine.Evaluate("hands", [], EventFrame(3100), "test", Both).Length == 0, "removed recognition rule stops events");
    var handPoints = Enumerable.Range(0, 21).Select(i => new HandPoint(i, 0, 0, 0)).ToArray();
    var twoHands = new HandTrackingResult(
        1,
        "test",
        1,
        0,
        DateTimeOffset.UtcNow,
        0,
        "present",
        "hands",
        [new("left", 0, .99f, "thumbs_up", handPoints), new("right", 1, .99f, "fist", handPoints)],
        new()
    );
    Check(
        RecognitionEvents.Hands(rule with
        {
            Side = "right"
        }, twoHands).Sides.Length == 0 && RecognitionEvents.Hands(rule with
        {
            Side = "left"
        }, twoHands).Sides.SequenceEqual(new[] { "left" }),
        "right-hand rule ignores matching left-hand gesture"
    );
    var facePoints = Array.Empty<FacePoint>();
    var faceSample = new FaceTrackingResult(1, "test", 1, 0, DateTimeOffset.UtcNow, 0, "present", "face", 1, null, facePoints, [], new(0, .04f, .25f, .02f, .85f), new());
    Check(
        RecognitionEvents.Face(new()
        {
            Module = "face",
            Gesture = "smile"
        }, faceSample).Score > .8f && RecognitionEvents.Face(new()
        {
            Module = "face",
            Gesture = "wink",
            Side = "left"
        }, faceSample).Score > .8f && RecognitionEvents.Face(new()
        {
            Module = "face",
            Gesture = "wink",
            Side = "right"
        }, faceSample).Score == 0,
        "facial rule signals distinguish smile and left/right wink"
    );
    var automaticGestures = new Settings().Normalize();
    Check(
        automaticGestures.RecognitionRules.Length == 9 && new[] { "face", "hands", "pose" }.All(m => RecognitionCatalog.Gestures(m).All(g => automaticGestures.RecognitionRules.Any(r => r.Module == m && r.Gesture == g && r.Enabled))),
        "all supported gestures are automatically available with stable event names"
    );
    var preserved = (automaticGestures with
    {
        RecognitionRules = automaticGestures.RecognitionRules.Select(r => r.Gesture == "thumbs_up" ? r with { Enabled = false, EventName = "my_thumb", Threshold = .85f } : r)
        .ToArray()
    }

    ).Normalize();
    Check(
        !preserved.RecognitionRules.Single(r => r.Gesture == "thumbs_up").Enabled && preserved.RecognitionRules.Single(r => r.Gesture == "thumbs_up").EventName == "my_thumb",
        "normalization preserves user event names and disabled gestures"
    );
    var normalized = (new Settings
    {
        Effects = [new()
        {
            Id = "glitch",
            MinDuration = 9999,
            MaxDuration = 1,
            NoiseSize = 78
        },
            new()
            {
                Id = "glitch"
            }

        ],
        Image = new(Zoom: float.NaN)
    }

    ).Normalize();
    Check(
        normalized.Effects.Length == 1 && normalized.Effects[0].MinDuration == 20 && normalized.Effects[0].MaxDuration == 3000 && normalized.Effects[0].NoiseSize == 80,
        "range normalization and effect uniqueness"
    );
    Check(float.IsFinite(normalized.Image.Zoom), "reject NaN transform");
    Check(
        ColorValues.FromHsv(0, 1, 1) == System.Windows.Media.Colors.Red && ColorValues.FromHsv(120, 1, 1) == System.Windows.Media.Colors.Lime && ColorValues.FromHsv(240, 1, 1) == System.Windows.Media.Colors.Blue,
        "color palette HSV primary colors"
    );
    Check(
        ColorValues.TryHex("#12aBcD", out var parsedColor) && ColorValues.Hex(parsedColor) == "#12ABCD" && !ColorValues.TryHex("##123456", out _) && !ColorValues.TryHex("#ZZZZZZ", out _),
        "color palette validates and normalizes HEX input"
    );
    var hsv = ColorValues.ToHsv(parsedColor);
    Check(ColorValues.FromHsv(hsv.Hue, hsv.Saturation, hsv.Value) == parsedColor, "color palette RGB/HSV roundtrip");
    var ico = new System.Windows.Media.Imaging.IconBitmapDecoder(
        new Uri(Path.Combine(AppContext.BaseDirectory, "Assets/app-icon.ico")),
        System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat,
        System.Windows.Media.Imaging.BitmapCacheOption.OnLoad
    );
    Check(
        ico.Frames.Count == 9 && ico.Frames.Any(f => f.PixelWidth == 16) && ico.Frames.Any(f => f.PixelWidth == 256),
        "application ICO contains nine Windows icon sizes"
    );
    CameraMode[] modes = [new(1280, 720, 30, "NV12"), new(1280, 720, 60, "MJPG"), new(1920, 1080, 30, "MJPG"), new(1920, 1080, 30, "NV12")];
    Check(
        CameraModes.Select(modes, new(Width: 1920, Height: 1080, Fps: 30, Subtype: "MJPG"))?.Subtype == "MJPG",
        "explicit camera format is honored"
    );
    Check(
        CameraModes.Select(modes, new(Width: 1920, Height: 1080, Fps: 30))?.Subtype == "NV12",
        "automatic format preference preserves requested dimensions"
    );
    Check(
        CameraModes.Select(modes, new(Width: 1920, Height: 1080, Fps: 30, Subtype: "MISSING"))?.Width == 1920,
        "missing imported format falls back to a supported mode"
    );
    Check(Vector2.Distance(PoseGeometry.ToOutput(.2f, .3f, new()), new(.2f, .3f)) < .0001, "preview overlay identity mapping");
    Check(
        Vector2.Distance(PoseGeometry.ToOutput(.2f, .3f, new(Mirror: true, Rotation: 90)), new(.7f, .8f)) < .0001,
        "preview overlay follows mirror and quarter rotation"
    );
    Check(
        Vector2.Distance(PoseGeometry.ToOutput(.75f, .5f, new(Zoom: 2, CropX: 1)), new(.5f, .5f)) < .0001,
        "preview overlay follows zoom and framing position"
    );
    var store = new SettingsStore(root);
    store.Save(normalized);
    Check(store.Load().Effects.Length == 1, "atomic settings roundtrip");
    store.SavePreset("test", normalized);
    Check(store.ReadPreset("test").Effects.Length == 1, "preset roundtrip");
    store.SavePreset("rules", independent with
    {
        RecognitionRules = [rule]
    });
    Check(
        store.ReadPreset("rules").RecognitionRules.Single(r => r.Id == rule.Id).EventName == "thumbs_any" && store.ReadPreset("rules").Models.Processing("hands").Backend == "GPU",
        "rules and explicit module backends survive preset roundtrip"
    );
    store.SavePreset(
        "media",
        new()
        {
            Obs = new(AwayEnabled: true, AbsenceDelay: 5500, Opacity: .4f),
            Attachments = [attachment with { Media = "hat.png", OffsetY = -.5f }]
        }
    );
    var restoredMedia = store.ReadPreset("media");
    Check(
        restoredMedia.Obs.AwayEnabled && restoredMedia.Obs.AbsenceDelay == 5500 && restoredMedia.Obs.Opacity == .4f && restoredMedia.Attachments.Single().OffsetY == -.5f,
        "OBS replacement, opacity, and attachment transforms survive preset roundtrip"
    );
    var resetDirectory = Path.Combine(root, "reset");
    var resetStore = new SettingsStore(resetDirectory);
    resetStore.Save(new()
    {
        Models = new(Face: true),
        Effects = [EffectOptions.Create("sepia")],
        Obs = new(AwayEnabled: true),
        Attachments = [attachment with { Media = "hat.png" }]
    });
    resetStore.SavePreset("keep", new()
    {
        Effects = [EffectOptions.Create("vignette")]
    });
    await File.WriteAllTextAsync(Path.Combine(resetDirectory, "credentials.json"), "credentials must stay");
    await File.WriteAllTextAsync(Path.Combine(resetDirectory, "authorized-apps.json"), "app grants must stay");
    resetStore.ResetCurrent();
    var resetSettings = resetStore.Load();
    Check(
        resetSettings.Effects.Length == 0 && resetSettings.Attachments.Length == 0 && !resetSettings.Models.Face && !resetSettings.Obs.AwayEnabled && resetStore.Presets().Contains("keep") && await File.ReadAllTextAsync(Path.Combine(resetDirectory, "credentials.json")) == "credentials must stay" && await File.ReadAllTextAsync(Path.Combine(resetDirectory, "authorized-apps.json")) == "app grants must stay",
        "reset clears only current configuration and preserves presets and credentials"
    );
    bool traversal = false;
    try
    {
        store.ReadPreset("../secret");
    }
    catch (ArgumentException)
    {
        traversal = true;
    }

    Check(traversal, "preset path traversal blocked");
    using (var access = new ApiAccess(store))
    {
        var consent = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        access.RequestConsent = (_, ct) => consent.Task.WaitAsync(ct);
        var challenge = access.Request("Test native app", "read");
        Check(
            access.Poll(challenge.RequestId, challenge.RequestSecret).State == "pending" && access.Apps.Length == 0,
            "pairing grants no access before user consent"
        );
        Check(access.Poll(challenge.RequestId, new string('0', 64)).State == "not_found", "pairing polling secret is required");
        consent.SetResult(true);
        for (int i = 0; i < 100 && access.Apps.Length == 0; i++)
            await Task.Delay(10);
        await Task.Delay(1000);
        var approved = access.Poll(challenge.RequestId, challenge.RequestSecret);
        Check(approved.State == "approved" && approved.AccessToken?.Length == 64, "approved pairing returns an individual token");
        Check(access.Poll(challenge.RequestId, challenge.RequestSecret).State == "not_found", "pairing token can be collected only once");
        Check(
            access.Authenticate(approved.AccessToken!, false) == approved.ClientId && access.Authenticate(approved.AccessToken!, true) == null,
            "paired read token cannot gain control"
        );
        Check(!File.ReadAllText(Path.Combine(root, "authorized-apps.json")).Contains(approved.AccessToken!), "paired credentials persist as hashes only");
        using (var restored = new ApiAccess(store))
            Check(restored.Authenticate(approved.AccessToken!, false) == approved.ClientId, "paired grant survives restart");
        access.Revoke(approved.ClientId!);
        Check(access.Authenticate(approved.AccessToken!, false) == null, "revoked token immediately loses access");
        access.RequestConsent = (_, _) => Task.FromResult(false);
        var denied = access.Request("Declined app", "control");
        Check(access.Poll(denied.RequestId, denied.RequestSecret).State == "denied" && access.Apps.Length == 0, "declined pairing issues no credential");
        bool invalid = false;
        try
        {
            access.Request("App", "admin");
        }
        catch (ArgumentException)
        {
            invalid = true;
        }

        Check(invalid, "pairing rejects unknown permissions");
        access.RequestConsent = (_, _) => Task.FromResult(true);
        var control = access.Request("Control app", "control");
        for (int i = 0; i < 100 && access.Apps.Length == 0; i++)
            await Task.Delay(10);
        var controlResult = access.Poll(control.RequestId, control.RequestSecret);
        Check(
            controlResult.AccessToken != null && access.Authenticate(controlResult.AccessToken, true) == controlResult.ClientId,
            "explicitly approved control scope permits mutation"
        );
        access.RevokeAll();
    }

    using (var limited = new ApiAccess(store))
    {
        limited.RequestConsent = (_, ct) => Task.Delay(Timeout.Infinite, ct).ContinueWith(_ => false);
        for (int i = 0; i < 3; i++)
            limited.Request("Pending " + i, "read");
        bool capped = false;
        try
        {
            limited.Request("Fourth", "read");
        }
        catch (AccessLimitException)
        {
            capped = true;
        }

        Check(capped, "anonymous access requests have a bounded pending queue");
    }

    using (var renderer = new GpuRenderer(args.Contains("--ci")))
    {
        StylizationChecks.Run(renderer);
        AuraChecks.Run(renderer);
        await TapeAndResumeChecks.Run(root, renderer);
        await DemandAndMaskChecks.Run(root, args.Contains("--ci"), renderer);
        await AwayPipelineChecks.Run(args.Contains("--ci"));
        PresenceChecks.Render(renderer);
        OutputGeometryChecks.Run(renderer);
        PencilAndSpatialChecks.Run(renderer);
        GlassAsciiReturnChecks.Render(renderer);
        var raw = new RawFrame(1, Clock.Ms, DateTimeOffset.UtcNow, 4, 2, Enumerable.Range(0, 8).SelectMany(_ => new byte[] { 40, 80, 120, 255 }).ToArray());
        var rendered = renderer.Render(raw, null, new());
        Check(
            rendered.Bgra[0] == 40 && rendered.Bgra[1] == 80 && rendered.Bgra[2] == 120 && rendered.Bgra[3] == 255,
            "D3D11 color and channel preservation"
        );
        var transparent = renderer.Render(raw, null, new()
        {
            Background = new(Mode: "transparent"),
            Models = new(Segmentation: true)
        });
        Check(Enumerable.Range(0, 8).All(i => transparent.Bgra[i * 4 + 3] == 0), "missing mask hides source in transparent mode");
        var old = new MaskFrame(1, Clock.Ms - 5000, 1, 1, [1]);
        transparent = renderer.Render(raw, old, new()
        {
            Background = new(Mode: "transparent"),
            Models = new(Segmentation: true)
        });
        Check(transparent.Bgra[3] == 0, "stale mask hides source");
        var valid = new MaskFrame(1, raw.CapturedMs, 1, 1, [1]);
        rendered = renderer.Render(raw, valid, new()
        {
            Background = new(Mode: "transparent"),
            Models = new(Segmentation: true)
        });
        Check(rendered.Bgra[3] == 255, "valid person mask keeps foreground");
        var half = new MaskFrame(1, raw.CapturedMs, 1, 1, [.5f]);
        rendered = renderer.Render(raw, half, new()
        {
            Background = new(Mode: "transparent"),
            Models = new(Segmentation: true)
        });
        Check(Math.Abs(rendered.Bgra[3] - 128) <= 1 && Math.Abs(rendered.Bgra[2] - 120) <= 1, "soft mask preserves straight RGB without dark fringes");
        rendered = renderer.Render(raw, null, new()
        {
            Background = new(Mode: "color", Color: "#00FF00"),
            Models = new(Segmentation: true)
        });
        Check(rendered.Bgra[0] == 0 && rendered.Bgra[1] == 255 && rendered.Bgra[2] == 0, "missing person leaves replacement background only");
        var noPerson = new MaskFrame(1, raw.CapturedMs, 1, 1, [0]);
        rendered = renderer.Render(
            raw,
            noPerson,
            new()
            {
                Background = new(Mode: "color", Color: "#00FF00"),
                Models = new(Segmentation: true),
                Effects = [EffectOptions.Create("scanlines") with { Target = "person", Intensity = 100 }]
            }
        );
        Check(rendered.Bgra[1] == 255, "person-scoped effect leaves background unchanged");
        rendered = renderer.Render(raw, noPerson, new()
        {
            Background = new(Mode: "color", Color: "#253148"),
            Models = new(Segmentation: true)
        });
        Check(
            Math.Abs(rendered.Bgra[0] - 0x48) <= 1 && Math.Abs(rendered.Bgra[1] - 0x31) <= 1 && Math.Abs(rendered.Bgra[2] - 0x25) <= 1,
            "GPU fill preserves the selected sRGB palette color"
        );
        rendered = renderer.Render(raw, noPerson, new()
        {
            Background = new(Mode: "image", Media: ""),
            Models = new(Segmentation: true)
        });
        Check(rendered.Bgra[3] == 0, "empty media selection leaves the replacement background transparent");
        var overlayMedia = new RawFrame(1, Clock.Ms, DateTimeOffset.UtcNow, 1, 1, [0, 255, 0, 255]);
        var layer = new OverlayLayer("gpu-test", overlayMedia, new(2, 1), new(2, 0), new(0, 2));
        var composed = renderer.Render(raw, null, new(), [layer]);
        Check(composed.Bgra[(0 * 4 + 1) * 4 + 1] == 255 && composed.Bgra[(0 * 4 + 1) * 4 + 2] == 0, "GPU composites an opaque attachment at its anchor");
        Check(composed.Bgra[2] == raw.Bgra[2], "GPU attachment leaves pixels outside its quad unchanged");
        var red = overlayMedia with
        {
            Bgra = [0, 0, 255, 128]
        };
        var transparentComposed = renderer.Render(raw, null, new()
        {
            Background = new(Mode: "transparent")
        }, [layer with { Media = red }]);
        Check(
            transparentComposed.Bgra[1 * 4 + 2] == 255 && Math.Abs(transparentComposed.Bgra[1 * 4 + 3] - 128) <= 1,
            "GPU attachment preserves straight alpha over transparent camera output"
        );
        var edgeMedia = new RawFrame(1, Clock.Ms, DateTimeOffset.UtcNow, 2, 1, [0, 0, 255, 255, 0, 0, 0, 0]);
        var edge = renderer.Render(raw, null, new()
        {
            Background = new(Mode: "transparent")
        }, [new("edge", edgeMedia, new(2, 1), new(4, 0), new(0, 2))]);
        Check(
            edge.Bgra[1 * 4 + 2] >= 254 && edge.Bgra[1 * 4 + 3] is >= 190 and <= 192,
            "bilinear overlay sampling avoids dark fringes at transparent PNG edges"
        );
        var pageOpacityOnly = renderer.Render(raw, null, new()
        {
            Obs = new(Opacity: .25f)
        });
        Check(pageOpacityOnly.Bgra.SequenceEqual(raw.Bgra), "OBS opacity never changes native preview or PNG pixels");
        var stacked = renderer.Render(raw, null, new(), [layer, layer with { Id = "red-top", Media = red with { Bgra = [0, 0, 255, 255] } }]);
        Check(stacked.Bgra[1 * 4 + 2] == 255 && stacked.Bgra[1 * 4 + 1] == 0, "later attachments render on top through GPU ping-pong compositing");
        var primary = new RawFrame(50, Clock.Ms, DateTimeOffset.UtcNow, 3, 1, [0, 0, 255, 255, 0, 255, 0, 255, 255, 0, 0, 255]);
        var bw = renderer.Render(primary, null, new()
        {
            Effects = [EffectOptions.Create("monochrome")]
        });
        Check(
            Enumerable.Range(0, 3)
                .All(i => bw.Bgra[i * 4] == bw.Bgra[i * 4 + 1] && bw.Bgra[i * 4 + 1] == bw.Bgra[i * 4 + 2] && bw.Bgra[i * 4 + 3] == 255),
            "black-and-white removes chroma while preserving alpha"
        );
        var selective = renderer.Render(primary, null, new()
        {
            Effects = [EffectOptions.Create("selective_color")]
        });
        Check(
            selective.Bgra[2] == 255 && selective.Bgra[0] == 0 && selective.Bgra[4] == selective.Bgra[5] && selective.Bgra[5] == selective.Bgra[6] && selective.Bgra[8] == selective.Bgra[9],
            "selective color keeps red while green and blue become monochrome"
        );
        var greenKey = renderer.Render(primary, null, new()
        {
            Effects = [EffectOptions.Create("selective_color") with { KeyColor = "#00FF00" }]
        });
        Check(
            greenKey.Bgra[5] == 255 && greenKey.Bgra[4] == 0 && greenKey.Bgra[0] == greenKey.Bgra[1] && greenKey.Bgra[1] == greenKey.Bgra[2],
            "selective color follows the chosen key hue"
        );
        var hueSource = new RawFrame(50, Clock.Ms, DateTimeOffset.UtcNow, 2, 1, [0, 0, 255, 255, 128, 128, 128, 255]);
        var huePositive = renderer.Render(hueSource, null, new()
        {
            Effects = [EffectOptions.Create("color_adjust") with { Hue = 120 }]
        });
        var hueNegative = renderer.Render(hueSource, null, new()
        {
            Effects = [EffectOptions.Create("color_adjust") with { Hue = -120 }]
        });
        Check(
            huePositive.Bgra[1] >= 254 && huePositive.Bgra[0] <= 1 && huePositive.Bgra[2] <= 1 && hueNegative.Bgra[0] >= 254 && hueNegative.Bgra[1] <= 1,
            "hue rotation maps red to green or blue in both directions"
        );
        Check(huePositive.Bgra.Skip(4).SequenceEqual(hueSource.Bgra.Skip(4)), "hue rotation preserves neutral gray and alpha");
        var hueScoped = renderer.Render(
            raw,
            noPerson,
            new()
            {
                Background = new(Mode: "color", Color: "#00FF00"),
                Effects = [EffectOptions.Create("color_adjust") with { Hue = 120, Target = "person" }]
            }
        );
        Check(hueScoped.Bgra[1] == 255 && hueScoped.Bgra[0] == 0 && hueScoped.Bgra[2] == 0, "person hue rotation leaves the background unchanged");
        var neutral = renderer.Render(raw, null, new()
        {
            Effects = [EffectOptions.Create("color_adjust")]
        });
        Check(neutral.Bgra.Zip(raw.Bgra, (a, b) => Math.Abs(a - b)).All(d => d <= 1), "neutral gamma/contrast/brightness preserve source colors");
        var brighter = renderer.Render(raw, null, new()
        {
            Effects = [EffectOptions.Create("color_adjust") with { Brightness = 20 }]
        });
        Check(brighter.Bgra[2] > raw.Bgra[2] && brighter.Bgra[3] == 255, "brightness correction changes RGB without changing alpha");
        var sep = renderer.Render(raw, null, new()
        {
            Effects = [EffectOptions.Create("sepia")]
        });
        Check(sep.Bgra[2] > sep.Bgra[1] && sep.Bgra[1] > sep.Bgra[0], "sepia creates ordered warm red/green/blue channels");
        var pixelFrame = new RawFrame(
            49,
            Clock.Ms,
            DateTimeOffset.UtcNow,
            8,
            8,
            Enumerable.Range(0, 64).SelectMany(i => new byte[] { (byte)(i * 3), (byte)(i * 2), (byte)i, 255 }).ToArray()
        );
        var pixel = renderer.Render(pixelFrame, null, new()
        {
            Effects = [EffectOptions.Create("pixelate") with { PixelSize = 4 }]
        });
        Check(
            pixel.Bgra[0] == pixel.Bgra[4] && pixel.Bgra[0] == pixel.Bgra[8 * 4] && !pixel.Bgra.SequenceEqual(pixelFrame.Bgra),
            "pixelation creates stable square blocks"
        );
        var posterized = renderer.Render(pixelFrame, null, new()
        {
            Effects = [EffectOptions.Create("posterize") with { ColorLevels = 3 }]
        });
        Check(posterized.Bgra.Where((_, i) => i % 4 != 3).All(v => v is 0 or 127 or 128 or 255), "posterization quantizes sRGB channel levels");
        var grainA = renderer.Render(pixelFrame, null, new()
        {
            Effects = [EffectOptions.Create("film_grain") with { Intensity = 50 }]
        });
        var grainB = renderer.Render(
            pixelFrame with
            {
                Number = 50,
                CapturedMs = pixelFrame.CapturedMs + 250
            },
            null,
            new()
            {
                Effects = [EffectOptions.Create("film_grain") with { Intensity = 50 }]
            }
        );
        Check(
            !grainA.Bgra.SequenceEqual(grainB.Bgra) && grainA.Bgra.Where((_, i) => i % 4 == 3).All(v => v == 255),
            "film grain changes across frames and preserves alpha"
        );
        foreach (var id in new[] {
            "film_grain",
            "posterize",
            "pixelate"
        }

        )
        {
            var scopedResult = renderer.Render(raw, noPerson, new()
            {
                Background = new(Mode: "color", Color: "#00FF00"),
                Effects = [EffectOptions.Create(id) with { Target = "person" }]
            });
            Check(
                scopedResult.Bgra[1] == 255 && scopedResult.Bgra[0] == 0 && scopedResult.Bgra[2] == 0,
                id + " person scope leaves the background unchanged"
            );
        }

        var whiteFrame = new RawFrame(51, Clock.Ms, DateTimeOffset.UtcNow, 20, 20, Enumerable.Repeat((byte)255, 20 * 20 * 4).ToArray());
        var vig = renderer.Render(whiteFrame, null, new()
        {
            Effects = [EffectOptions.Create("vignette") with { Intensity = 100 }]
        });
        Check(vig.Bgra[0] < vig.Bgra[(10 * 20 + 10) * 4] && vig.Bgra[(10 * 20 + 10) * 4] > 250, "vignette darkens corners and keeps the center clear");
        var bars = renderer.Render(whiteFrame, null, new()
        {
            Effects = [EffectOptions.Create("letterbox") with { BarHeight = 20 }]
        });
        Check(
            bars.Bgra[0] == 0 && bars.Bgra[3] == 255 && bars.Bgra[(10 * 20 + 10) * 4] == 255,
            "letterbox adds opaque top/bottom bars without changing the center"
        );
        var barOverlay = renderer.Render(
            whiteFrame,
            null,
            new()
            {
                Effects = [EffectOptions.Create("letterbox") with { BarHeight = 20 }]
            },
            [new("matte-cover", overlayMedia, new(10, 10), new(20, 0), new(0, 20))]
        );
        Check(
            barOverlay.Bgra[0] == 0 && barOverlay.Bgra[1] == 0 && barOverlay.Bgra[(10 * 20 + 10) * 4 + 1] == 255,
            "letterbox stays above attached media"
        );
        var scopeFrame = primary with
        {
            CapturedMs = Clock.Ms
        };
        var scopeMask = new MaskFrame(50, scopeFrame.CapturedMs, 3, 1, [1, 0, 0]);
        var scopedMono = renderer.Render(scopeFrame, scopeMask, new()
        {
            Effects = [EffectOptions.Create("monochrome") with { Target = "person" }]
        });
        Check(
            scopedMono.Bgra[0] == scopedMono.Bgra[1] && scopedMono.Bgra[1] == scopedMono.Bgra[2] && scopedMono.Bgra[5] == 255,
            "new color effects obey person/background scope"
        );
        rendered = renderer.Render(raw, null, new()
        {
            Image = new(Rotation: 90)
        });
        Check(rendered.Width == 2 && rendered.Height == 4, "quarter rotation swaps dimensions");
        rendered = renderer.Render(raw, null, new()
        {
            Effects = [EffectOptions.Create("glitch"), EffectOptions.Create("chromatic"), EffectOptions.Create("scanlines")]
        });
        Check(rendered.Bgra.Length == 32, "all native shader effects execute");
    }

    foreach (var model in new[] {
        "segmentation",
        "pose_rtmpose",
        "face_detector",
        "face_landmarks_detector",
        "palm_detector",
        "hand_landmarks"
    }

    )
    {
        using var session = new InferenceSession(Path.Combine(AppContext.BaseDirectory, "models", model + ".onnx"));
        Console.WriteLine(model + " inputs " + string.Join("; ", session.InputMetadata.Select(p => $"{p.Key}: {p.Value.ElementType.Name} [{string.Join(',', p.Value.Dimensions)}]")));
        Console.WriteLine(" outputs " + string.Join("; ", session.OutputMetadata.Select(p => $"{p.Key}: [{string.Join(',', p.Value.Dimensions)}]")));
    }

    var photo = new System.Windows.Media.Imaging.BitmapImage(new Uri(Path.Combine(AppContext.BaseDirectory, "Fixtures/astronaut.png")));
    var converted = new System.Windows.Media.Imaging.FormatConvertedBitmap(photo, System.Windows.Media.PixelFormats.Bgra32, null, 0);
    var photoBytes = new byte[converted.PixelWidth * converted.PixelHeight * 4];
    converted.CopyPixels(photoBytes, converted.PixelWidth * 4, 0);
    var faceFrame = new RawFrame(10, Clock.Ms, DateTimeOffset.UtcNow, converted.PixelWidth, converted.PixelHeight, photoBytes);
    using (var face = new FaceInference(id => new InferenceSession(Path.Combine(AppContext.BaseDirectory, "models", id == "face_landmarks" ? "face_landmarks_detector.onnx" : "face_detector.onnx"))))
    {
        var result = face.Process(faceFrame, "test", new()
        {
            Models = new(Face: true)
        });
        Console.WriteLine("face fixture: " + JsonData.Serialize(new
        {
            result.State,
            result.Confidence,
            result.Bounds,
            result.Features,
            result.Measurements
        }));
        var faceAttachment = new MediaAttachment
        {
            Module = "face",
            Anchor = "nose_tip"
        };
        var anchors = AttachmentGeometry.Resolve(faceAttachment, faceFrame, new()
        {
            Models = new(Face: true)
        }, result, null, null);
        Check(
            anchors.Length == 1 && Vector2.Distance(anchors[0].Center, new Vector2(result.Landmarks[1].X * faceFrame.Width, result.Landmarks[1].Y * faceFrame.Height)) < .01,
            "nose media uses the actual face landmark"
        );
        Check(
            AttachmentGeometry.Resolve(faceAttachment, faceFrame with
            {
                CapturedMs = faceFrame.CapturedMs + 5000
            }, new()
            {
                Models = new(Face: true)
            }, result, null, null).Length == 0,
            "attachment hides after landmark tracking becomes stale"
        );
        Check(result.State == "present" && result.Landmarks.Length == 478, "face model detects 478 real landmarks on public portrait");
        var nose = result.Features.Single(p => p.Name == "nose_tip");
        var mouth = result.Features.Single(p => p.Name == "mouth_center");
        Check(nose.X is > .3f and < .6f && nose.Y is > .1f and < .4f && mouth.Y > nose.Y, "face ROI landmarks map to nose and mouth in original image");
        var blank = face.Process(new(11, Clock.Ms, DateTimeOffset.UtcNow, 128, 128, new byte[128 * 128 * 4]), "test", new()
        {
            Models = new(Face: true)
        });
        Check(blank.State == "lost" && blank.Landmarks.Length == 0, "empty frame does not retain a stale face mesh");
        var crop = new System.Windows.Media.Imaging.CroppedBitmap(converted, new System.Windows.Int32Rect(155, 40, 155, 185));
        var closeBytes = new byte[crop.PixelWidth * crop.PixelHeight * 4];
        crop.CopyPixels(closeBytes, crop.PixelWidth * 4, 0);
        var close = face.Process(new(12, Clock.Ms, DateTimeOffset.UtcNow, crop.PixelWidth, crop.PixelHeight, closeBytes), "test", new()
        {
            Models = new(Face: true)
        });
        Check(
            close.State == "present" && close.Landmarks.Length == 478 && close.Features.Single(p => p.Name == "mouth_center").Y > close.Features.Single(p => p.Name == "nose_tip").Y,
            "face close-up works without visible arms or legs"
        );
    }

    RawFrame ReadHand(string filename)
    {
        var bitmap = new System.Windows.Media.Imaging.BitmapImage(new Uri(Path.Combine(AppContext.BaseDirectory, "Fixtures", filename)));
        var bgra = new System.Windows.Media.Imaging.FormatConvertedBitmap(bitmap, System.Windows.Media.PixelFormats.Bgra32, null, 0);
        var bytes = new byte[bgra.PixelWidth * bgra.PixelHeight * 4];
        bgra.CopyPixels(bytes, bgra.PixelWidth * 4, 0);
        return new(20, Clock.Ms, DateTimeOffset.UtcNow, bgra.PixelWidth, bgra.PixelHeight, bytes);
    }

    var thumbFrame = ReadHand("thumb_up.jpg");
    using (var hands = new HandInference(id => new InferenceSession(Path.Combine(AppContext.BaseDirectory, "models", id + ".onnx"))))
    {
        foreach (var filename in new[] {
            "thumb_up.jpg",
            "right_hands.jpg",
            "pointing_up.jpg"
        }

        )
        {
            var result = hands.Process(ReadHand(filename), "hand-test", new()
            {
                Models = new(Hands: true)
            });
            Console.WriteLine("HAND " + filename + " " + string.Join(", ", result.Hands.Select(h => $"{h.Side}: {h.Gesture} ({h.Confidence:0.000})")));
            Check(
                result.Hands.Length == (filename == "right_hands.jpg" ? 2 : 1) && result.Hands.All(h => h.Landmarks.Length == 21),
                "hand landmarks without body: " + filename
            );
            if (filename == "thumb_up.jpg")
                Check(result.Hands[0].Gesture == "thumbs_up", "real thumbs-up fixture is classified");
        }

        foreach (var (filename, expected) in new[] {
            ("fist.jpg", "fist"),
            ("victory.jpg", "victory"),
            ("right_hands.jpg", "open_palm")
        }

        )
        {
            var result = hands.Process(ReadHand(filename), "official-fixture", new());
            Console.WriteLine("GESTURE " + expected + ": " + string.Join(", ", result.Hands.Select(h => h.Gesture)));
            Check(result.Hands.Length > 0 && result.Hands.All(h => h.Gesture == expected), "public MediaPipe gesture fixture: " + expected);
        }

        var blank = hands.Process(new(21, Clock.Ms, DateTimeOffset.UtcNow, 256, 256, new byte[256 * 256 * 4]), "hand-test", new());
        Check(blank.State == "lost" && blank.Hands.Length == 0, "blank image clears hand results");
    }

    var handSettings = new Settings
    {
        Models = new(Hands: true),
        RecognitionRules = RecognitionCatalog.Defaults().Select(r => r with { MinDuration = 0, Cooldown = 100 }).ToArray()
    };
    using (var tracking = new TrackingEngine(() => handSettings))
    {
        var handEventMs = Clock.Ms;
        var events = new System.Collections.Concurrent.ConcurrentQueue<string>();
        tracking.Message += value =>
        {
            using var json = JsonDocument.Parse(JsonData.Serialize(value));
            if (json.RootElement.GetProperty("type").GetString() == "recognition")
                events.Enqueue(json.RootElement.GetProperty("name").GetString()!);
        };
        tracking.Submit(thumbFrame with
        {
            CapturedMs = handEventMs
        });
        for (int i = 0; i < 600 && tracking.LatestHands == null && tracking.Hands.State != "error"; i++)
            await Task.Delay(50);
        Console.WriteLine("Hands backend: " + JsonData.Serialize(tracking.Hands));
        Check(
            tracking.Hands.State == "ready" && tracking.LatestHands?.Hands.FirstOrDefault()?.Gesture == "thumbs_up",
            "automatic backend executes native hand pipeline: " + tracking.Hands.Error
        );
        for (int i = 0; i < 50 && events.IsEmpty; i++)
            await Task.Delay(10);
        Check(events.Any(e => e.EndsWith("_thumbs_up")), "hand gesture event is emitted without body tracking");
        int before = events.Count;
        tracking.Submit(thumbFrame with
        {
            Number = 24,
            CapturedMs = handEventMs + 100
        });
        await Task.Delay(250);
        Check(events.Count == before, "held hand gesture is not fired repeatedly");
        handSettings = new();
        tracking.Refresh();
        for (int i = 0; i < 100 && tracking.Hands.State != "disabled"; i++)
            await Task.Delay(10);
        Check(tracking.Hands.State == "disabled" && tracking.LatestHands == null, "disabling hands clears results without camera frames");
    }

    RawFrame CropFrame(RawFrame f, int x, int y, int w, int h)
    {
        var bytes = new byte[w * h * 4];
        for (int row = 0; row < h; row++)
            Buffer.BlockCopy(f.Bgra, ((y + row) * f.Width + x) * 4, bytes, row * w * 4, w * 4);
        return f with
        {
            Width = w,
            Height = h,
            Bgra = bytes
        };
    }

    var yoga = ReadHand("pose.jpg");
    var upperYoga = CropFrame(yoga, 170, 180, 650, 250);
    var upperPortrait = CropFrame(faceFrame, 80, 35, 350, 310);
    using (var rtm = new PoseInference(id => new InferenceSession(Path.Combine(AppContext.BaseDirectory, "models", id + ".onnx"))))
    {
        var upper = rtm.Process(upperYoga);
        Check(
            upper.Length == 17 && upper.Single(p => p.Name == "left_shoulder").Confidence > .5f && upper.Single(p => p.Name == "right_shoulder").Confidence > .5f,
            "RTMPose finds both shoulders with legs and hips outside the frame"
        );
        Check(
            Math.Abs(upper.Single(p => p.Name == "left_wrist").X - .81f) < .08f && Math.Abs(upper.Single(p => p.Name == "right_wrist").X - .19f) < .08f,
            "RTMPose locates visible wrists on a cropped upper body"
        );
        var portrait = rtm.Process(upperPortrait);
        Check(
            portrait.Single(p => p.Name == "left_shoulder").Confidence > .5f && portrait.Single(p => p.Name == "right_shoulder").Confidence > .5f && portrait.Where(p => p.Name.EndsWith("_wrist")).All(p => p.Confidence < .5f),
            "head-and-shoulders crop keeps shoulders without confident invisible wrists"
        );
        var blank = rtm.Process(new(30, Clock.Ms, DateTimeOffset.UtcNow, 256, 256, new byte[256 * 256 * 4]));
        Check(blank.Take(11).Count(p => p.Confidence >= .5f) < 3, "blank frame does not report a confident upper body");
    }

    using (var automaticPose = new TrackingEngine(() => new() { Models = new(Pose: true) }))
    {
        automaticPose.Submit(upperYoga with
        {
            Number = 450,
            CapturedMs = Clock.Ms
        });
        for (int i = 0; i < 600 && automaticPose.Latest == null && automaticPose.Pose.State != "error"; i++)
            await Task.Delay(50);
        Console.WriteLine("RTMPose automatic backend: " + JsonData.Serialize(automaticPose.Pose));
        Check(
            automaticPose.Pose.State == "ready" && automaticPose.Latest?.State == "present" && automaticPose.Latest.Points.Length == 17,
            "automatic RTMPose backend processes upper body without legs"
        );
    }

    var modelSettings = new Settings
    {
        Background = new(Mode: "transparent"),
        Models = new(Segmentation: true, Pose: true, Face: true, FaceProcessing: new("CPU"), PoseProcessing: new("CPU"))
    };
    using (var tracking = new TrackingEngine(() => modelSettings))
    {
        var frame = faceFrame with
        {
            Number = 100,
            CapturedMs = Clock.Ms
        };
        tracking.Submit(frame);
        for (int attempt = 0; attempt < 600 && tracking.Latest == null && tracking.Pose.State != "error"; attempt++)
            await Task.Delay(50);
        Check(
            tracking.Pose.State == "ready" && tracking.Latest?.Points.Length == 17,
            "native pose inference produces 17 named points: " + tracking.Pose.Error
        );
        Check(
            tracking.Segmentation.State == "ready" && tracking.Mask?.Values.Length == 256 * 256,
            "native segmentation produces 256x256 mask: " + tracking.Segmentation.Error
        );
        Check(tracking.Face.Device == "CPU" && tracking.Pose.Device == "CPU", "worker honors explicit per-module CPU selection");
        Check(
            tracking.Face.State == "ready" && tracking.LatestFace?.Landmarks.Length == 478,
            "shared tracking worker runs native face module: " + tracking.Face.Error
        );
        modelSettings = new();
        tracking.Refresh();
        for (int attempt = 0; attempt < 100 && (tracking.Pose.State != "disabled" || tracking.Segmentation.State != "disabled" || tracking.Face.State != "disabled"); attempt++)
            await Task.Delay(10);
        Check(
            tracking.Pose.State == "disabled" && tracking.Segmentation.State == "disabled" && tracking.Face.State == "disabled" && tracking.LatestFace == null && tracking.Mask == null && tracking.Latest == null,
            "disabled models release results without new camera frames"
        );
    }

    await using (var pipeline = new VideoPipeline(new(), args.Contains("--ci")))
    await using (var server = new LocalServer(pipeline, store, 17481))
    {
        var mediaStops = new List<string>();
        pipeline.MediaRequested += mediaStops.Add;
        pipeline.Update(pipeline.Settings with
        {
            Background = new(Mode: "video", Media: "example.mp4")
        });
        pipeline.Update(pipeline.Settings with
        {
            Background = pipeline.Settings.Background with
            {
                Media = ""
            }
        });
        Check(
            mediaStops.Last() == "" && pipeline.Settings.Background.Media == "",
            "clearing media requests immediate playback stop without camera frames"
        );
        pipeline.Update(new());
        await server.Start();
        using var http = new HttpClient
        {
            BaseAddress = new Uri(server.Origin)
        };
        server.Access.RequestConsent = (_, _) => Task.FromResult(true);
        async Task<string> Token(string scope)
        {
            var request = server.Access.Request("Test " + scope, scope);
            for (int i = 0; i < 20; i++)
            {
                var result = server.Access.Poll(request.RequestId, request.RequestSecret);
                if (result.AccessToken != null)
                    return result.AccessToken;
                await Task.Delay(1000);
            }

            throw new Exception("Token approval failed");
        }

        var readToken = await Token("read");
        var controlToken = await Token("control");
        Check((await http.GetAsync("/obs/state")).StatusCode == HttpStatusCode.Unauthorized, "OBS state rejects missing output credentials");
        using (var obsStateRequest = new HttpRequestMessage(HttpMethod.Get, "/obs/state"))
        {
            obsStateRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", server.Tokens.Obs);
            var obsResponse = await http.SendAsync(obsStateRequest);
            using var json = JsonDocument.Parse(await obsResponse.Content.ReadAsStringAsync());
            Check(
                obsResponse.IsSuccessStatusCode && json.RootElement.GetProperty("opacity").GetDouble() == 1 && !json.RootElement.GetProperty("away").GetBoolean(),
                "OBS page receives default opacity and disabled replacement state"
            );
        }

        var placeholderPath = Path.Combine(root, "placeholder.png");
        await File.WriteAllBytesAsync(placeholderPath, VideoPipeline.TransparentPng());
        pipeline.Update(new()
        {
            Obs = new(AwayEnabled: true, AwayMode: "image", Media: placeholderPath, Opacity: .35f)
        });
        Check(
            (await http.GetAsync("/obs/media?token=" + server.Tokens.Obs + "&path=does-not-exist")).IsSuccessStatusCode,
            "OBS media endpoint serves only the configured placeholder"
        );
        Check((await http.GetAsync("/obs/media?token=" + readToken)).StatusCode == HttpStatusCode.Unauthorized, "API read token cannot fetch OBS media");
        Check(
            (await http.GetAsync("/obs/media?token=" + server.Tokens.Obs + "&key=stale")).StatusCode == HttpStatusCode.NotFound,
            "stale placeholder media key is rejected"
        );
        pipeline.Update(new());
        Check((await http.GetAsync("/api/v1/status")).StatusCode == HttpStatusCode.Unauthorized, "API denies missing credentials");
        http.DefaultRequestHeaders.Add("Origin", "https://evil.example");
        Check(
            (await http.PostAsJsonAsync("/api/v1/access/requests", new
            {
                appName = "Untrusted web page",
                scope = "control"
            })).StatusCode == HttpStatusCode.Forbidden,
            "public pairing rejects foreign browser origins before prompting"
        );
        http.DefaultRequestHeaders.Remove("Origin");
        server.Access.RequestConsent = (_, _) => Task.FromResult(true);
        var pair = await http.PostAsJsonAsync("/api/v1/access/requests", new
        {
            appName = "Integration app",
            scope = "read"
        });
        Check(pair.StatusCode == HttpStatusCode.Accepted, "anonymous pairing endpoint accepts a local request");
        var challenge = (await pair.Content.ReadFromJsonAsync<AccessChallenge>())!;
        AccessPoll? credential = null;
        for (int i = 0; i < 5; i++)
        {
            var poll = await http.PostAsJsonAsync("/api/v1/access/token", new
            {
                requestId = challenge.RequestId,
                requestSecret = challenge.RequestSecret
            });
            credential = await poll.Content.ReadFromJsonAsync<AccessPoll>();
            if (credential?.State == "approved")
                break;
            await Task.Delay(1000);
        }

        Check(credential?.AccessToken != null, "HTTP pairing delivers credential after consent callback");
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", credential!.AccessToken);
        Check((await http.GetAsync("/api/v1/status")).IsSuccessStatusCode, "individual app token reads API");
        Check(
            (await http.PostAsync("/api/v1/effects/glitch/trigger", null)).StatusCode == HttpStatusCode.Unauthorized,
            "individual read grant cannot control API"
        );
        using (var pairedSocket = new ClientWebSocket())
        {
            await pairedSocket.ConnectAsync(new($"ws://127.0.0.1:17481/api/v1/events?token={credential.AccessToken}&types=status"), default);
            var initial = new byte[8192];
            await pairedSocket.ReceiveAsync(initial, default);
            server.Access.Revoke(credential.ClientId!);
            Check((await http.GetAsync("/api/v1/status")).StatusCode == HttpStatusCode.Unauthorized, "HTTP access stops after individual revocation");
            using var closed = new CancellationTokenSource(3000);
            bool disconnected = false;
            try
            {
                while (true)
                {
                    var result = await pairedSocket.ReceiveAsync(initial, closed.Token);
                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        disconnected = true;
                        break;
                    }
                }
            }
            catch (WebSocketException)
            {
                disconnected = true;
            }

            Check(disconnected, "revocation disconnects the app's active WebSocket");
        }

        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", readToken);
        Check((await http.GetAsync("/api/v1/status")).IsSuccessStatusCode, "read token can read status");
        Check(
            (await http.PostAsync("/api/v1/effects/glitch/trigger", null)).StatusCode == HttpStatusCode.Unauthorized,
            "read token cannot control effects"
        );
        http.DefaultRequestHeaders.Add("Origin", "https://evil.example");
        Check((await http.GetAsync("/api/v1/status")).StatusCode == HttpStatusCode.Forbidden, "foreign Origin is rejected");
        http.DefaultRequestHeaders.Remove("Origin");
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", controlToken);
        pipeline.Update(new()
        {
            Effects = [EffectOptions.Create("glitch")]
        });
        Check((await http.PostAsync("/api/v1/effects/glitch/trigger", null)).IsSuccessStatusCode, "control token triggers glitch");
        var response = await http.PatchAsync(
            "/api/v1/effects/glitch",
            new StringContent("{\"noiseSize\":83,\"minDuration\":3000,\"maxDuration\":20}", System.Text.Encoding.UTF8, "application/json")
        );
        Check(response.IsSuccessStatusCode && pipeline.Settings.Effects[0].NoiseSize == 80, "API normalizes effect patch");
        Check((await http.GetAsync("/api/v1/tracking/hands/latest")).IsSuccessStatusCode, "hands have a dedicated authenticated HTTP endpoint");
        Check((await http.GetAsync("/api/v1/tracking/face/latest")).IsSuccessStatusCode, "face results have a dedicated authenticated HTTP endpoint");
        pipeline.Update(pipeline.Settings with
        {
            Models = new(Face: true)
        });
        using (var faceSocket = new ClientWebSocket())
        {
            await faceSocket.ConnectAsync(new($"ws://127.0.0.1:17481/api/v1/events?token={readToken}&types=face&hz=15"), default);
            pipeline.Tracking.Submit(faceFrame with
            {
                Number = 200,
                CapturedMs = Clock.Ms
            });
            using var limit = new CancellationTokenSource(10000);
            using var message = new MemoryStream();
            var chunk = new byte[8192];
            System.Net.WebSockets.WebSocketReceiveResult part;
            do
            {
                part = await faceSocket.ReceiveAsync(chunk, limit.Token);
                message.Write(chunk, 0, part.Count);
            }
            while (!part.EndOfMessage);
            using var faceJson = JsonDocument.Parse(message.ToArray());
            Check(
                faceJson.RootElement.GetProperty("type").GetString() == "face" && faceJson.RootElement.GetProperty("data").GetProperty("landmarks").GetArrayLength() == 478,
                "face-only WebSocket subscription delivers all 478 landmarks"
            );
            faceSocket.Abort();
        }

        pipeline.Update(pipeline.Settings with
        {
            Models = new()
        });
        for (int i = 0; i < 100 && pipeline.Tracking.Face.State != "disabled"; i++)
            await Task.Delay(10);
        pipeline.Update(new()
        {
            Models = new(Hands: true)
        });
        using (var handsSocket = new ClientWebSocket())
        {
            await handsSocket.ConnectAsync(new($"ws://127.0.0.1:17481/api/v1/events?token={readToken}&types=hands&hz=15"), default);
            pipeline.Tracking.Submit(thumbFrame with
            {
                Number = 201,
                CapturedMs = Clock.Ms
            });
            using var limit = new CancellationTokenSource(20000);
            using var message = new MemoryStream();
            var chunk = new byte[8192];
            WebSocketReceiveResult part;
            do
            {
                part = await handsSocket.ReceiveAsync(chunk, limit.Token);
                message.Write(chunk, 0, part.Count);
            }
            while (!part.EndOfMessage);
            using var json = JsonDocument.Parse(message.ToArray());
            var data = json.RootElement.GetProperty("data");
            Check(
                json.RootElement.GetProperty("type").GetString() == "hands" && data.GetProperty("hands")[0].GetProperty("landmarks").GetArrayLength() == 21 && data.GetProperty("hands")[0].GetProperty("gesture").GetString() == "thumbs_up",
                "hands-only WebSocket subscription delivers landmarks and gesture"
            );
            handsSocket.Abort();
        }

        pipeline.Update(new());
        var apiRule = rule with
        {
            MinDuration = 0,
            EventName = "right_thumb",
            Side = "right"
        };
        pipeline.Update(new()
        {
            Models = new(Hands: true),
            RecognitionRules = [apiRule, apiRule with { Id = Guid.NewGuid().ToString("N"), EventName = "other_thumb" }]
        });
        Check((await http.GetAsync("/api/v1/recognition/rules")).IsSuccessStatusCode, "configured recognition rules have an authenticated endpoint");
        using (var recognitionSocket = new ClientWebSocket())
        {
            // The previous hands-only frame may still be within the inference rate limit.
            // This test submits one frame, so wait one processing interval before sending it.
            await Task.Delay(TimeSpan.FromMilliseconds(1000d / pipeline.Settings.Models.Processing("hands").Hz));
            await recognitionSocket.ConnectAsync(new($"ws://127.0.0.1:17481/api/v1/events?token={readToken}&types=recognition&ruleIds={apiRule.Id}"), default);
            pipeline.Tracking.Submit(thumbFrame with
            {
                Number = 301,
                CapturedMs = Clock.Ms
            });
            using var limit = new CancellationTokenSource(20000);
            var chunk = new byte[8192];
            var part = await recognitionSocket.ReceiveAsync(chunk, limit.Token);
            using var json = JsonDocument.Parse(chunk.AsSpan(0, part.Count).ToArray());
            Check(
                json.RootElement.GetProperty("type").GetString() == "recognition" && json.RootElement.GetProperty("name").GetString() == "right_thumb" && json.RootElement.GetProperty("side").GetString() == "right",
                "named recognition subscription delivers configured right-thumb event"
            );
            using var exclusion = new CancellationTokenSource(300);
            bool filtered = false;
            try
            {
                await recognitionSocket.ReceiveAsync(chunk, exclusion.Token);
            }
            catch (OperationCanceledException)
            {
                filtered = true;
            }

            Check(filtered, "recognition name filter excludes another simultaneous rule");
            recognitionSocket.Abort();
        }

        pipeline.Update(new());
        var builtinSettings = new Settings
        {
            Models = new(Hands: true)
        };
        builtinSettings = builtinSettings with
        {
            RecognitionRules = builtinSettings.RecognitionRules.Select(r => r.Module == "hands" && r.Gesture == "thumbs_up" ? r with { MinDuration = 0 } : r).ToArray()
        };
        pipeline.Update(builtinSettings);
        using (var rightSocket = new ClientWebSocket())
        using (var leftSocket = new ClientWebSocket())
        {
            await rightSocket.ConnectAsync(new($"ws://127.0.0.1:17481/api/v1/events?token={readToken}&types=recognition&names=hands_thumbs_up&side=right"), default);
            await leftSocket.ConnectAsync(new($"ws://127.0.0.1:17481/api/v1/events?token={readToken}&types=recognition&names=hands_thumbs_up&side=left"), default);
            pipeline.Tracking.Submit(thumbFrame with
            {
                Number = 401,
                CapturedMs = Clock.Ms
            });
            var data = new byte[8192];
            using var deadlineSide = new CancellationTokenSource(20000);
            var packet = await rightSocket.ReceiveAsync(data, deadlineSide.Token);
            using var json = JsonDocument.Parse(data.AsSpan(0, packet.Count).ToArray());
            Check(
                json.RootElement.GetProperty("name").GetString() == "hands_thumbs_up",
                "built-in gesture can be subscribed to by name and right-hand filter"
            );
            using var excludeLeft = new CancellationTokenSource(300);
            bool filteredLeft = false;
            try
            {
                await leftSocket.ReceiveAsync(data, excludeLeft.Token);
            }
            catch (OperationCanceledException)
            {
                filteredLeft = true;
            }

            Check(filteredLeft, "left-hand subscription ignores a right-hand gesture");
            rightSocket.Abort();
            leftSocket.Abort();
        }

        pipeline.Update(new());
        for (int i = 0; i < 200 && server.ApiClients != 0; i++)
            await Task.Delay(10);
        Check(server.ApiClients == 0, "closed face/hand subscriptions are released");
        using var first = new ClientWebSocket();
        using var second = new ClientWebSocket();
        var wsUrl = $"ws://127.0.0.1:17481/api/v1/events?token={readToken}&types=status&hz=2";
        await first.ConnectAsync(new(wsUrl), default);
        await second.ConnectAsync(new(wsUrl), default);
        var buffer = new byte[8192];
        using var deadline = new CancellationTokenSource(5000);
        var a = await first.ReceiveAsync(buffer, deadline.Token);
        var b = await second.ReceiveAsync(buffer, deadline.Token);
        Check(a.Count > 0 && b.Count > 0 && server.ApiClients == 2, "two independent API clients receive status");
        pipeline.Update(pipeline.Settings with
        {
            BrowserOutputEnabled = true
        });
        using var video = new ClientWebSocket();
        await video.ConnectAsync(new($"ws://127.0.0.1:17481/video?token={server.Tokens.Obs}"), default);
        using var videoBytes = new MemoryStream();
        WebSocketReceiveResult image;
        do
        {
            image = await video.ReceiveAsync(buffer, deadline.Token);
            videoBytes.Write(buffer, 0, image.Count);
        }
        while (!image.EndOfMessage);
        videoBytes.Position = 0;
        var png = new System.Windows.Media.Imaging.PngBitmapDecoder(videoBytes, System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
        Check(png.Frames[0].PixelWidth == pipeline.Settings.Camera.Width, "OBS receives the branded source-off slate without camera access");
        first.Abort();
        second.Abort();
        video.Abort();
        Check(!JsonData.Serialize(store.ReadPreset("test")).Contains(controlToken), "presets contain no credentials");
    }

    OutputLifecycleChecks.Run(root);
    await VirtualCameraChecks.Run(root, args.Contains("--ci"));
    await VirtualCameraHostChecks.Run();
    await NativeStreamProbe.Run();
    await CaptureHostChecks.Run(root, args.Contains("--ci"));
    await PresetChecks.Run(root);
    await DirectUpdateChecks.Run(root);
    await ReleaseChecks.Run(root, args.Contains("--ci"));
    Console.WriteLine("All functional checks passed. No camera or performance benchmark was run.");
}
finally
{
    Directory.Delete(root, true);
}

sealed class TestProvider(string name) : IDisposable
{
    public string Name => name;

    public bool Disposed
    {
        get; private set;
    }

    public void Dispose() => Disposed = true;
}
