using System.Text.Json;
using ApexCamera;

static class EmptyFrameCaptureChecks
{
    static void Check(bool valid, string message)
    {
        if (!valid) throw new Exception(message);
        Console.WriteLine("PASS " + message);
    }

    public static void Run()
    {
        var capture = new EmptyFrameCapture();
        long number = 0;
        double time = 1000;
        RawFrame Frame() => new(number, time, DateTimeOffset.UtcNow, 8, 8, new byte[8 * 8 * 4]);
        MaskFrame Mask(bool foreground = false) => new(number, time, 1, 1, [0]) { SourceFrame = Frame(), SourceHasForeground = foreground };
        MaskFrame? Tick(double at, int interval = 2000, bool? present = false, bool foreground = false)
        {
            number++;
            time = at;
            return capture.Update(Mask(foreground), Frame(), present, interval);
        }
        Check(Tick(1000) == null && Tick(1500) == null, "snapshot waits for future empty-scene confirmation");
        var first = Tick(2000);
        Check(first?.CapturedMs == 1000, "confirmed publication uses the older candidate, not the most recent unconfirmed image");
        Check(Tick(2500) == null && Tick(3000) == null && Tick(3500) == null, "configured interval prevents overly frequent snapshot updates");
        Check(Tick(4000)?.CapturedMs == 3000, "two-second interval publishes successive confirmed snapshots two seconds apart");

        capture.Reset();
        Tick(1000);
        Check(Tick(1500, foreground: true) == null && Tick(2000) == null && Tick(2500) == null && Tick(3000)?.CapturedMs == 2000,
            "raw foreground cancels the candidate before smoothed presence becomes true");
        capture.Reset();
        Tick(1000);
        Check(Tick(1500, present: true) == null && Tick(2000) == null && Tick(2500) == null && Tick(3000)?.CapturedMs == 2000,
            "detected person cancels a pending empty frame");
        capture.Reset();
        Tick(1000);
        Check(Tick(1500, present: null) == null && Tick(2000) == null && Tick(2500) == null && Tick(3000)?.CapturedMs == 2000,
            "unknown detection restarts the entire confirmation window");
        capture.Reset();
        Tick(1000);
        time = 2000;
        var old = new MaskFrame(1, 1000, 1, 1, [0]) { SourceFrame = new(1, 1000, DateTimeOffset.UtcNow, 8, 8, new byte[256]), SourceHasForeground = false };
        Check(capture.Update(old, Frame(), false, 2000) == null, "one repeated mask cannot confirm its own snapshot");
        Check(Tick(2501) == null && Tick(3000) == null && Tick(3501)?.CapturedMs == 2501, "inference gap resets candidate confirmation");
        capture.Reset();
        Tick(1000);
        Check(Tick(1500, interval: 5000) == null && Tick(2000, interval: 5000) == null && Tick(2500, interval: 5000)?.CapturedMs == 1500,
            "changing capture interval restarts a pending confirmation");
        capture.Reset();
        Tick(1000, interval: 60000);
        Tick(1500, interval: 60000);
        Check(Tick(2000, interval: 60000)?.CapturedMs == 1000, "first snapshot is confirmed promptly even with a sixty-second update interval");
        capture.Reset();
        Tick(1000);
        Check(Tick(500) == null && Tick(1000) == null && Tick(1500)?.CapturedMs == 500, "clock rewind resets capture scheduling");

        var isolated = new float[256 * 256];
        isolated[100] = .9f;
        Check(!EmptyFrameCapture.HasForeground(isolated, 256, 256), "isolated mask noise does not block an empty snapshot");
        var fragment = new float[256 * 256];
        for (int y = 0; y < 4; y++) for (int x = 0; x < 4; x++) fragment[y * 256 + x] = .7f;
        Check(EmptyFrameCapture.HasForeground(fragment, 256, 256), "small coherent partial-entry region blocks capture before ordinary presence threshold");
        Check(EmptyFrameCapture.HasForeground([float.NaN], 1, 1) && EmptyFrameCapture.HasForeground([0], 2, 2), "invalid foreground evidence is rejected conservatively");
        Check(new ObsOptions().EmptyFrameCaptureInterval == 2000 && new ObsOptions(EmptyFrameCaptureInterval: -1).Normalize().EmptyFrameCaptureInterval == 1000 && new ObsOptions(EmptyFrameCaptureInterval: 999999).Normalize().EmptyFrameCaptureInterval == 60000,
            "capture interval defaults to two seconds and is bounded to one through sixty seconds");
        var restored = JsonSerializer.Deserialize<ObsOptions>(JsonData.Serialize(new ObsOptions(AwayMode: "last_empty_frame", EmptyFrameCaptureInterval: 5250)), JsonData.Options)!.Normalize();
        Check(restored.EmptyFrameCaptureInterval == 5250 && JsonSerializer.Deserialize<ObsOptions>("{}", JsonData.Options)!.EmptyFrameCaptureInterval == 2000,
            "capture interval persists and old profiles receive its safe default");
    }
}
