using ApexCamera;

static class SourceCropChecks
{
    static void Check(bool ok, string text)
    {
        if (!ok)
            throw new Exception(text);
        Console.WriteLine("PASS " + text);
    }

    public static void Run()
    {
        var automatic = new SourceCropOptions(KeepOutputSize: true, OutputResolution: "auto");
        Check(
            automatic.OutputSize(630, 450) == (640, 480) && automatic.OutputSize(1600, 900) == (1920, 1080) && automatic.OutputSize(1000, 700) == (1280, 720) && automatic.OutputSize(3840, 2162) == (3840, 2162),
            "automatic crop output picks the smallest containing preset, including 630 × 450 to 640 × 480"
        );
        Check(automatic.Normalize().OutputResolution == "auto", "automatic crop size survives normalization");
        Check(
            new SourceCropOptions(KeepOutputSize: false, OutputResolution: "crop").Normalize().OutputResolution == "crop",
            "explicit exact-crop mode survives reopening the editor"
        );
        var guide = CropMagnet.Guide(new System.Windows.Rect(.2, .1, .4, .6), .5, .5);
        Check(
            Math.Abs(guide.X + guide.Width / 2 - .4) < .00001 && Math.Abs(guide.Y + guide.Height / 2 - .4) < .00001,
            "standard resolution guides follow the center of the selection"
        );
        var fullHd = CropMagnet.Guide(new System.Windows.Rect(.7, .6, .2, .3), 1, 1);
        Check(
            fullHd == new System.Windows.Rect(0, 0, 1, 1) && SourceCropOptions.StandardSizes.Where(s => s.Width <= 1920 && s.Height <= 1080)
                .Select(s => CropMagnet.Guide(new System.Windows.Rect(.9, .9, .1, .1), s.Width / 1920d, s.Height / 1080d))
                .All(r => r.Left >= 0 && r.Top >= 0 && r.Right <= 1.00000001 && r.Bottom <= 1.00000001),
            "Full HD and smaller preset guides stay inside the image at every edge"
        );
        Check(
            CropMagnet.Constrain(new System.Windows.Rect(-2, 3, 1.2, 1.3)) == new System.Windows.Rect(0, 0, 1, 1),
            "invalid or oversized selections cannot escape the source bounds"
        );
        var snapped = CropMagnet.Snap(new System.Windows.Rect(.1, .1, .498, .498), 1280, 720, 640, 360, 2);
        Check(
            Math.Abs(snapped.Width - .5) < .00001 && Math.Abs(snapped.Height - .5) < .00001 && Math.Abs(snapped.X - .1) < .00001,
            "magnetic resize snaps to a standard size while retaining the opposite corner"
        );
        var outside = CropMagnet.Snap(new System.Windows.Rect(0, 0, .6, .7), 1280, 720, 640, 360, 2);
        var moved = CropMagnet.Move(new System.Windows.Rect(.1, .1, .5, .5), .00137, .00251);
        Check(
            Math.Abs(moved.X - .10137) < .0000001 && Math.Abs(moved.Y - .10251) < .0000001 && CropMagnet.Snap(moved, 1280, 720, 640, 360, -1) == moved,
            "dragging the region preserves subpixel movement and never snaps its position"
        );
        Check(outside == new System.Windows.Rect(0, 0, .6, .7), "magnetic resize leaves distant selections unchanged");
        Check(
            !VirtualCameraResume.CanSwitchFormat(true, 30000) && !VirtualCameraResume.CanSwitchFormat(false, 499) && VirtualCameraResume.CanSwitchFormat(false, 500),
            "virtual camera format changes wait for consumers to disconnect and the debounce to expire"
        );
        var raw = new RawFrame(10, 1000, DateTimeOffset.UtcNow, 8, 6, Enumerable.Range(0, 48).SelectMany(i => new byte[] { (byte)i, 20, 60, 255 }).ToArray());
        var crop = new SourceCropOptions(2, 0, 2, 2);
        var result = crop.Apply(raw);
        Check(
            result.Width == 4 && result.Height == 4 && Enumerable.Range(0, 16).All(i => result.Bgra[i * 4] == raw.Bgra[((i / 4) * 8 + i % 4 + 2) * 4]),
            "source crop removes camera pixels with no stretching or padding"
        );
        Check(
            result.Number == raw.Number && result.CapturedMs == raw.CapturedMs && result.SourceCrop == crop && raw.Bgra.Length == 192,
            "source crop preserves timestamps and leaves captured buffers immutable"
        );
        Check(ReferenceEquals(new SourceCropOptions().Apply(raw).Bgra, raw.Bgra), "neutral source crop avoids allocating another pixel buffer");
        var disabled = crop with
        {
            Enabled = false
        };
        Check(ReferenceEquals(disabled.Apply(raw).Bgra, raw.Bgra) && disabled.Left == 2, "source crop checkbox bypasses processing and retains margins");
        var bounded = new SourceCropOptions(100, 100, 100, 100).Resolve(8, 6);
        Check(
            bounded.Width == 2 && bounded.Height == 2 && bounded.X + bounded.Width <= 8 && bounded.Y + bounded.Height <= 6,
            "oversized margins retain a valid even source rectangle"
        );
        var settings = new Settings
        {
            Camera = new(Width: 1920, Height: 1080, Fps: 60),
            SourceCrop = new(160, 90, 160, 90)
        };
        Check(
            VirtualVideoFormat.From(settings, null) == new VirtualVideoFormat(1600, 900, 60) && VirtualVideoFormat.From(settings with
            {
                Image = new(Rotation: 90)
            }, null) == new VirtualVideoFormat(900, 1600, 60),
            "virtual format reflects real source crop before output rotation"
        );
        Check(
            VirtualVideoFormat.From(settings with
            {
                Image = new(Rotation: 90, Enabled: false)
            }, null) == new VirtualVideoFormat(1600, 900, 60),
            "disabled framing keeps stored rotation but does not rotate the native format"
        );
        var odd = VirtualVideoFormat.From(new()
        {
            SourceCrop = new(1, 1, 2, 2)
        }, new(640, 480, 30, "NV12"));
        odd.Validate();
        Check(odd.Width == 636 && odd.Height == 476, "odd crop margins still produce valid even NV12 dimensions");
        Check(
            settings.Camera.Width == 1920 && settings.SourceCrop.Resolve(640, 480).Width == 320,
            "source crop adapts to actual capture size without changing the driver mode"
        );
        var fixedCrop = crop with
        {
            KeepOutputSize = true
        };
        var fitted = fixedCrop.Apply(raw);
        Check(
            fitted.Width == 8 && fitted.Height == 6 && fitted.HasSourcePadding && Enumerable.Range(0, 48).All(i => fitted.Bgra[i * 4 + 3] == (i % 8 == 0 || i % 8 == 7 ? 0 : 255)),
            "fixed-size crop aspect-fits the selected square into the original canvas with transparent side padding"
        );
        var ignoredAlpha = raw with
        {
            Bgra = (byte[])raw.Bgra.Clone()
        };
        for (int i = 3; i < ignoredAlpha.Bgra.Length; i += 4)
            ignoredAlpha.Bgra[i] = 0;
        Check(fixedCrop.Apply(ignoredAlpha).Bgra[(1 * 8 + 3) * 4 + 3] == 255, "fixed-size crop treats camera alpha as opaque inside the fitted image");
        var stable = settings with
        {
            SourceCrop = settings.SourceCrop with
            {
                KeepOutputSize = true
            }
        };
        Check(
            VirtualVideoFormat.From(stable, null) == new VirtualVideoFormat(1920, 1080, 60) && VirtualVideoFormat.From(stable with
            {
                SourceCrop = stable.SourceCrop with
                {
                    Left = 500,
                    Bottom = 400
                }
            }, null) == new VirtualVideoFormat(1920, 1080, 60),
            "fixed-size crop keeps native format identical across margin and aspect-ratio changes"
        );
        var restored = System.Text.Json.JsonSerializer.Deserialize<Settings>(JsonData.Serialize(stable), JsonData.Options)!.Normalize();
        Check(restored.SourceCrop.KeepOutputSize, "fixed-size crop choice survives settings normalization and roundtrip");
        Check(
            SourceCropOptions.StandardSizes.All(s => s.Width > s.Height) && new SourceCropOptions(KeepOutputSize: true, OutputResolution: "720x1280").Normalize().OutputResolution == "source",
            "standard camera presets contain only landscape sizes and migrate removed portrait choices to input size"
        );
        var portraitSuggestion = new SourceCropOptions().Recommendation(1080, 1920);
        Check(
            portraitSuggestion is null || portraitSuggestion.Value.Width > portraitSuggestion.Value.Height,
            "recommendations never offer portrait resolutions even for a portrait source"
        );
        var standard = settings.SourceCrop with
        {
            KeepOutputSize = true,
            OutputResolution = "1280x720"
        };
        Check(
            standard.OutputSize(1920, 1080) == (1280, 720) && VirtualVideoFormat.From(settings with
            {
                SourceCrop = standard,
                Image = new(Rotation: 90)
            }, null) == new VirtualVideoFormat(720, 1280, 60),
            "selected standard resolution is shared by source output and rotated virtual formats"
        );
        Check(
            standard.Recommendation(1920, 1080) == (1280, 720) && standard.OutputResolution == "1280x720" && new SourceCropOptions(KeepOutputSize: true).OutputSize(1920, 1080) == (1920, 1080),
            "crop recommends 720p without automatically changing the input-size default"
        );
        Check(
            new SourceCropOptions(1900, 0, 0, 1060).Recommendation(1920, 1080) == null,
            "tiny retained regions do not recommend a resolution that requires upscaling"
        );
        Check(
            (standard with
            {
                OutputResolution = "123x456"
            }).Normalize().OutputResolution == "source",
            "nonstandard saved output dimensions fall back to the input resolution"
        );
        var resized = new SourceCropOptions(KeepOutputSize: true, OutputResolution: "640x480").Apply(raw);
        Check(
            resized.Width == 640 && resized.Height == 480 && resized.Bgra.Length == 640 * 480 * 4 && resized.Bgra[3] == 255,
            "standard canvas resizing applies even without crop margins"
        );
        var bypass = new SourceCropOptions(Enabled: false, KeepOutputSize: true, OutputResolution: "640x480");
        Check(
            bypass.OutputSize(8, 6) == (8, 6) && ReferenceEquals(bypass.Apply(raw).Bgra, raw.Bgra),
            "disabling source processing bypasses both margins and the standard canvas"
        );
        var roundtrip = System.Text.Json.JsonSerializer.Deserialize<Settings>(JsonData.Serialize(settings with
        {
            SourceCrop = standard
        }), JsonData.Options)!.Normalize();
        Check(roundtrip.SourceCrop.OutputResolution == "1280x720", "selected standard resolution survives settings roundtrip");
        var mask = new MaskFrame(raw.Number, Clock.Ms, 8, 6, Enumerable.Range(0, 48).Select(i => i % 8 < 4 ? 1f : 0f).ToArray());
        var fresh = raw with
        {
            CapturedMs = mask.CapturedMs
        };
        var projected = OutputMask.Project(mask, fresh, new()
        {
            Image = new(Mirror: true)
        })!;
        Check(projected.Values[0] == 0 && projected.Values[projected.Width - 1] == 1, "away person scopes project segmentation through source framing");
    }
}
