using System.IO;
using System.Numerics;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ApexCamera;

static class PencilAndSpatialChecks
{
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        Console.WriteLine("PASS " + message);
    }

    public static void Run(GpuRenderer gpu, string? previewDirectory = null)
    {
        var pencil = EffectOptions.Create("pencil");
        var spatial = EffectOptions.Create("transform") with
        {
            TransformRotationX = 35, TransformRotationY = -40, TransformRotation = 18,
            TransformZ = 25, TransformScaleX = 85, TransformScaleY = 90, TransformFlipX = true
        };
        var settings = new Settings { Effects = [pencil with { PencilColor = true, PencilWidth = 3, PencilTexture = 70 }, spatial] };
        Check(JsonSerializer.Deserialize<Settings>(JsonData.Serialize(settings), JsonData.Options)!.Normalize().Effects.SequenceEqual(settings.Effects), "pencil and all 3D parameters survive JSON/preset roundtrip");
        var legacy = JsonSerializer.Deserialize<EffectOptions>("{\"id\":\"transform\",\"transformRotation\":35}", JsonData.Options)!.Normalize();
        Check(legacy.TransformRotation == 35 && legacy.TransformRotationX == 0 && legacy.TransformRotationY == 0 && legacy.TransformZ == 0, "old transform settings retain Z rotation with neutral new axes");
        var invalid = (spatial with { TransformRotationX = float.NaN, TransformRotationY = 500, TransformZ = float.PositiveInfinity, PencilWidth = 900, PencilTexture = -1 }).Normalize();
        Check(float.IsFinite(invalid.TransformRotationX) && invalid.TransformRotationY == 180 && float.IsFinite(invalid.TransformZ) && invalid.PencilWidth == 4 && invalid.PencilTexture == 0, "invalid pencil and 3D values are bounded and finite");

        const int w = 160, h = 120;
        var raw = new RawFrame(100, Clock.Ms, DateTimeOffset.UtcNow, w, h,
            Enumerable.Range(0, w * h).SelectMany(i => new byte[] { 60, (byte)(30 + i / w), (byte)(20 + i % w), 255 }).ToArray());
        OutputFrame Render(EffectOptions effect) => gpu.Render(raw, null, new() { Effects = [effect] });
        var baseline = gpu.Render(raw, null, new());
        var graphite = Render(pencil);
        Check(Enumerable.Range(0, w * h).All(i => Math.Abs(graphite.Bgra[i * 4] - graphite.Bgra[i * 4 + 1]) <= 1 && Math.Abs(graphite.Bgra[i * 4] - graphite.Bgra[i * 4 + 2]) <= 1), "graphite pencil produces neutral tones");
        Check(!graphite.Bgra.SequenceEqual(baseline.Bgra), "pencil changes the image");
        Check(Render(pencil with { PencilColor = true }).Bgra.Where((v, i) => i % 4 != 3).Zip(graphite.Bgra.Where((v, i) => i % 4 != 3)).Any(p => Math.Abs(p.First - p.Second) > 5), "colored pencils retain visible color");
        Check(graphite.Bgra.SequenceEqual(Render(pencil).Bgra), "pencil texture is stable across repeated frames");
        Check(!Render(pencil with { PencilTexture = 0 }).Bgra.SequenceEqual(Render(pencil with { PencilTexture = 100 }).Bgra), "pencil texture control changes the strokes");
        Check(!Render(pencil with { PencilContrast = 0 }).Bgra.SequenceEqual(Render(pencil with { PencilContrast = 100 }).Bgra), "pencil contrast control affects tonal shading");
        Check(Render(pencil with { Enabled = false }).Bgra.SequenceEqual(baseline.Bgra), "disabled pencil is an exact bypass");

        var step = raw with { Bgra = Enumerable.Range(0, w * h).SelectMany(i => i % w < w / 2 ? new byte[] { 40, 40, 40, 255 } : new byte[] { 220, 220, 220, 255 }).ToArray() };
        OutputFrame Sketch(EffectOptions effect) => gpu.Render(step, null, new() { Effects = [effect] });
        Check(!Sketch(pencil with { PencilDetail = 0 }).Bgra.SequenceEqual(Sketch(pencil with { PencilDetail = 100 }).Bgra), "pencil detail control affects image contours");
        Check(!Sketch(pencil with { PencilWidth = .5f }).Bgra.SequenceEqual(Sketch(pencil with { PencilWidth = 4 }).Bgra), "pencil width changes contour footprint");

        foreach (var effect in new[]
        {
            EffectOptions.Create("transform") with { TransformRotationX = 50 },
            EffectOptions.Create("transform") with { TransformRotationY = -50 },
            spatial,
            spatial with { Intensity = 50, TransformX = 12, TransformY = -5 }
        })
        {
            var rendered = Render(effect);
            float a = effect.Intensity / 100, distance = 2 * Math.Max(w, h);
            var rotation = Matrix4x4.CreateRotationX(effect.TransformRotationX * a * MathF.PI / 180)
                * Matrix4x4.CreateRotationY(effect.TransformRotationY * a * MathF.PI / 180)
                * Matrix4x4.CreateRotationZ(effect.TransformRotation * a * MathF.PI / 180);
            foreach (float u in new[] { .3f, .5f, .7f })
                foreach (float v in new[] { .3f, .5f, .7f })
                {
                    var point = Vector3.Transform(new Vector3(
                        (u - .5f) * w * (1 + (effect.TransformScaleX / 100 - 1) * a) * (effect.TransformFlipX ? -1 : 1),
                        (v - .5f) * h * (1 + (effect.TransformScaleY / 100 - 1) * a) * (effect.TransformFlipY ? -1 : 1), 0), rotation);
                    point.Z += distance * effect.TransformZ * a / 100;
                    var projected = new Vector2(point.X, point.Y) * distance / (distance + point.Z)
                        + new Vector2(w * (.5f + effect.TransformX * a / 100), h * (.5f + effect.TransformY * a / 100));
                    int index = ((int)projected.Y * w + (int)projected.X) * 4;
                    Check(rendered.Bgra[index + 3] == 255 && Math.Abs(rendered.Bgra[index + 2] - (20 + u * w - .5f)) < 5 && Math.Abs(rendered.Bgra[index + 1] - (30 + v * h - .5f)) < 5,
                        "GPU 3D projection agrees with independent forward matrix at " + u + "," + v);
                }
        }
        Check(Render(spatial with { Enabled = false }).Bgra.SequenceEqual(baseline.Bgra) && Render(spatial with { Intensity = 0 }).Bgra.SequenceEqual(baseline.Bgra), "disabled and zero-intensity 3D are exact bypasses");
        foreach (bool x in new[] { true, false })
        {
            var edge = EffectOptions.Create("transform") with { TransformRotationX = x ? 90 : 0, TransformRotationY = x ? 0 : 90 };
            Check(Render(edge).Bgra.All(v => v == 0), "edge-on " + (x ? "X" : "Y") + " plane is transparent without division artifacts");
            var reversed = edge with { TransformRotationX = x ? 180 : 0, TransformRotationY = x ? 0 : 180 };
            var flipped = EffectOptions.Create("transform") with { TransformFlipY = x, TransformFlipX = !x };
            Check(Render(reversed).Bgra.Zip(Render(flipped).Bgra).All(p => Math.Abs(p.First - p.Second) <= 1), "back of 3D plane preserves texture orientation for " + (x ? "X" : "Y"));
        }
        var far = Render(EffectOptions.Create("transform") with { TransformZ = 100 });
        int occupied = Enumerable.Range(0, w * h).Count(i => far.Bgra[i * 4 + 3] > 250);
        Check(Math.Abs(occupied - w * h / 4) < w, "positive Z depth produces perspective size reduction");
        var tilt = Render(EffectOptions.Create("transform") with { TransformRotationX = 55 });
        int top = Enumerable.Range(0, w * h / 2).Count(i => tilt.Bgra[i * 4 + 3] > 250);
        int bottom = Enumerable.Range(w * h / 2, w * h / 2).Count(i => tilt.Bgra[i * 4 + 3] > 250);
        Check(top > bottom + 100, "tilted plane exhibits perspective foreshortening rather than a 2D scale");

        foreach (bool crop in new[] { false, true })
        {
            raw = raw with { CapturedMs = Clock.Ms };
            var mask = new MaskFrame(raw.Number, raw.CapturedMs, w, h, Enumerable.Range(0, w * h).Select(i => i % w < w / 2 ? 1f : 0f).ToArray());
            var config = new Settings
            {
                Background = new(Mode: "transparent", MaxMaskAge: 1000),
                Effects = crop ? [EffectOptions.Create("crop") with { CropLeft = 15, CropTop = 10, CropResize = true }, spatial] : [spatial]
            };
            var result = gpu.Render(raw, mask, config);
            var projected = OutputMask.Project(mask, raw, config)!;
            int tested = 0, mismatches = 0;
            for (int y = 2; y < h - 2; y++)
                for (int x = 2; x < w - 2; x++)
                {
                    int mx = (int)((x + .5f) * projected.Width / w), my = (int)((y + .5f) * projected.Height / h);
                    float value = projected.Values[my * projected.Width + mx];
                    if (projected.Values[(my - 1) * projected.Width + mx] != value || projected.Values[(my + 1) * projected.Width + mx] != value || projected.Values[my * projected.Width + mx - 1] != value || projected.Values[my * projected.Width + mx + 1] != value) continue;
                    byte alpha = result.Bgra[(y * w + x) * 4 + 3];
                    if (alpha is > 5 and < 250) continue;
                    tested++;
                    if (Math.Abs(alpha / 255f - value) > .05f) mismatches++;
                }
            Check(tested > 10000 && mismatches < tested * .01, "CPU person mask follows GPU 3D geometry" + (crop ? " with resized crop" : ""));
            var styled = gpu.Render(raw, mask, config with { Effects = [pencil with { Target = "person" }] });
            Check(Enumerable.Range(0, w * h).All(i => styled.Bgra[i * 4 + 3] == (i % w < w / 2 ? 255 : 0)), "pencil preserves transparent segmentation alpha");
        }

        if (previewDirectory != null)
        {
            Directory.CreateDirectory(previewDirectory);
            var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "astronaut.png");
            var image = new FormatConvertedBitmap(new BitmapImage(new Uri(path)), PixelFormats.Bgra32, null, 0);
            var pixels = new byte[image.PixelWidth * image.PixelHeight * 4];
            image.CopyPixels(pixels, image.PixelWidth * 4, 0);
            var photo = new RawFrame(1, Clock.Ms, DateTimeOffset.UtcNow, image.PixelWidth, image.PixelHeight, pixels);
            foreach (var (name, effect) in new[] { ("original", pencil with { Enabled = false }), ("graphite", pencil), ("colored-pencil", pencil with { PencilColor = true }), ("transform-3d", spatial) })
            {
                var frame = gpu.Render(photo, null, new() { Effects = [effect] });
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(frame.Width, frame.Height, 96, 96, PixelFormats.Bgra32, null, frame.Bgra, frame.Width * 4)));
                using var file = File.Create(Path.Combine(previewDirectory, name + ".png"));
                encoder.Save(file);
            }
        }
    }
}
