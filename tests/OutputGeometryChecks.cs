using ApexCamera;
using System.Text.Json;
using System.Numerics;

static class OutputGeometryChecks
{
    static void Check(bool value, string message)
    {
        if (!value)
            throw new Exception(message);
        Console.WriteLine("PASS " + message);
    }

    public static void Run(GpuRenderer gpu)
    {
        var normalized = new Settings
        {
            Effects = [EffectOptions.Create("crop") with
            {
                CropLeft = 90,
                CropRight = 90,
                CropTop = float.NaN,
                CropBottom = 200,
                Target = "person"
            },
                EffectOptions.Create("transform") with
                {
                    TransformScaleX = 0,
                    TransformScaleY = 900,
                    TransformRotation = 800,
                    Target = "background"
                }

            ]
        }.Normalize();
        var crop = normalized.Effects[0];
        var transform = normalized.Effects[1];
        Check(
            crop.CropLeft + crop.CropRight <= 99.001f && crop.CropTop + crop.CropBottom <= 99.001f && transform.TransformScaleX == 10 && transform.TransformScaleY == 400 && transform.TransformRotation == 180 && !normalized.NeedsSegmentation,
            "output geometry bounds keep a nonempty crop and never require segmentation"
        );
        var config = new Settings
        {
            Effects = [EffectOptions.Create("crop") with
            {
                CropLeft = 12,
                CropBottom = 20,
                CropResize = true
            },
                EffectOptions.Create("transform") with
                {
                    TransformX = 25,
                    TransformScaleY = 75,
                    TransformRotation = 35,
                    TransformFlipX = true,
                    TransformFlipY = true
                }

            ]
        }.Normalize();
        Check(
            JsonSerializer.Deserialize<Settings>(JsonData.Serialize(config), JsonData.Options)!.Normalize().Effects.SequenceEqual(config.Effects),
            "crop and transform parameters survive settings roundtrip"
        );
        const int w = 8, h = 4;
        int At(int x, int y) => (y * w + x) * 4;
        var raw = new RawFrame(
            100,
            Clock.Ms,
            DateTimeOffset.UtcNow,
            w,
            h,
            Enumerable.Range(0, w * h).SelectMany(i => new byte[] { (byte)(i % w * 20), (byte)(i / w * 60), 160, 255 }).ToArray()
        );
        var baseline = gpu.Render(raw, null, new());
        OutputFrame Render(EffectOptions effect) => gpu.Render(raw, null, new()
        {
            Effects = [effect]
        });
        Check(
            Render(EffectOptions.Create("crop")).Bgra.SequenceEqual(baseline.Bgra) && Render(EffectOptions.Create("transform")).Bgra.SequenceEqual(baseline.Bgra),
            "neutral crop and transform preserve exact output pixels"
        );
        Check(
            gpu.Render(raw, null, new()
            {
                Image = new(Mirror: true, Rotation: 90, Zoom: 2, Enabled: false)
            }).Bgra.SequenceEqual(baseline.Bgra),
            "framing checkbox bypasses saved source mirror, rotation and zoom"
        );
        var cut = Render(EffectOptions.Create("crop") with
        {
            CropLeft = 25,
            CropRight = 25,
            CropTop = 25,
            CropBottom = 25
        });
        Check(
            cut.Width == w && cut.Height == h && Enumerable.Range(0, w * h).All(i => cut.Bgra[i * 4 + 3] == (i % w >= 2 && i % w < 6 && i / w >= 1 && i / w < 3 ? 255 : 0)) && cut.Bgra[At(3, 1)] == raw.Bgra[At(3, 1)],
            "four crop margins create transparency while preserving canvas size and retained pixels"
        );
        var stretched = Render(EffectOptions.Create("crop") with
        {
            CropLeft = 50,
            CropResize = true
        });
        Check(
            Enumerable.Range(0, w * h).All(i => stretched.Bgra[i * 4] >= 80 && stretched.Bgra[i * 4 + 3] == 255),
            "crop stretch fills the canvas using only the selected source area without transparent borders"
        );
        var flip = Render(EffectOptions.Create("transform") with
        {
            TransformFlipX = true,
            TransformFlipY = true
        });
        Check(
            Enumerable.Range(0, w * h).All(i => flip.Bgra.Skip(i * 4).Take(4).SequenceEqual(baseline.Bgra.Skip((w * h - 1 - i) * 4).Take(4))),
            "post transform mirrors both axes with correct channel and alpha preservation"
        );
        var rotated = Render(EffectOptions.Create("transform") with
        {
            TransformRotation = 180
        });
        Check(
            rotated.Bgra.Zip(flip.Bgra).All(pair => Math.Abs(pair.First - pair.Second) <= 1),
            "arbitrary output rotation uses the image center and pixel aspect ratio"
        );
        var shifted = Render(EffectOptions.Create("transform") with
        {
            TransformX = 25
        });
        Check(
            shifted.Bgra[At(0, 1) + 3] == 0 && shifted.Bgra[At(1, 1) + 3] == 0 && shifted.Bgra.Skip(At(2, 1)).Take(4).SequenceEqual(baseline.Bgra.Skip(At(0, 1)).Take(4)),
            "post transform shifts the stream and leaves transparent exposed areas"
        );
        var small = Render(EffectOptions.Create("transform") with
        {
            TransformScaleX = 50,
            TransformScaleY = 50
        });
        Check(small.Bgra[3] == 0 && small.Bgra[At(4, 2) + 3] == 255, "independent output scale shrinks the stream around its center");
        Check(
            Render(EffectOptions.Create("crop") with
            {
                CropLeft = 80,
                Intensity = 0
            }).Bgra.SequenceEqual(baseline.Bgra) && Render(EffectOptions.Create("transform") with
            {
                TransformX = 80,
                Enabled = false
            }).Bgra.SequenceEqual(baseline.Bgra),
            "zero strength and disabled geometry effects bypass processing"
        );
        var marker = new RawFrame(1, raw.CapturedMs, DateTimeOffset.UtcNow, 1, 1, [0, 255, 0, 255]);
        var layer = new OverlayLayer("geometry-test", marker, new Vector2(1, 2), new Vector2(2, 0), new Vector2(0, 4));
        var overlay = gpu.Render(raw, null, new()
        {
            Effects = [EffectOptions.Create("crop") with { CropLeft = 25 }]
        }, [layer]);
        Check(overlay.Bgra[At(0, 2) + 3] == 0, "post crop clips attached media as well as camera pixels");
        var key = new VirtualOutputOptions(true, "#00FF00").Composite(shifted);
        Check(key.Bgra.Take(4).SequenceEqual(new byte[] { 0, 255, 0, 255 }), "exposed geometry areas use the virtual chroma key color");
        var alpha = raw with
        {
            Bgra = Enumerable.Range(0, w * h).SelectMany(i => i % w < 4 ? new byte[] { 0, 0, 0, 0 } : new byte[] { 0, 0, 255, 255 }).ToArray()
        };
        var edge = gpu.RenderTriggered(new(alpha.Number, alpha.CapturedMs, w, h, alpha.Bgra), EffectOptions.Create("transform") with
        {
            TransformX = 6.25f
        });
        Check(
            Enumerable.Range(0, w * h).Where(i => edge.Bgra[i * 4 + 3] > 0 && edge.Bgra[i * 4 + 3] < 255).Any() && Enumerable.Range(0, w * h).Where(i => edge.Bgra[i * 4 + 3] > 0).All(i => edge.Bgra[i * 4 + 2] >= 254),
            "resampling preserves straight RGB at soft transparent edges without black fringes"
        );
    }
}
