using ApexCamera;

static class StylizationChecks
{
    static void Check(bool value, string message)
    {
        if (!value)
            throw new Exception(message);
        Console.WriteLine("PASS " + message);
    }

    static RawFrame Frame(Func<int, int, byte[]> color) => new(1, Clock.Ms, DateTimeOffset.UtcNow, 16, 16, Enumerable.Range(0, 256).SelectMany(i => color(i % 16, i / 16)).ToArray());

    public static void Run(GpuRenderer renderer)
    {
        var step = Frame((x, y) => x < 8 ? [96, 96, 96, 255] : [224, 224, 224, 255]);
        int edge = (8 * 16 + 8) * 4;
        var lines = EffectOptions.Create("outline") with
        {
            OutlineWidth = 1,
            OutlineSensitivity = 100,
            OutlineColor = "#FF0000"
        };
        var outlined = renderer.Render(step, null, new()
        {
            Effects = [lines]
        });
        Check(
            outlined.Bgra[edge + 2] >= 254 && outlined.Bgra[edge] <= 1 && outlined.Bgra[edge + 1] <= 1,
            "outline detects the step and uses the selected ink color"
        );
        Check(Math.Abs(outlined.Bgra[(8 * 16 + 12) * 4] - 224) <= 1, "outline leaves flat regions unchanged");
        var thick = renderer.Render(step, null, new()
        {
            Effects = [lines with { OutlineWidth = 3 }]
        });
        int CountInk(OutputFrame image) => Enumerable.Range(0, 256).Count(i => image.Bgra[i * 4 + 2] > 240 && image.Bgra[i * 4] < 10);
        Check(CountInk(thick) > CountInk(outlined), "outline width increases the affected boundary");
        var texture = Frame((x, y) =>
        {
            byte v = x < 8 ? (byte)(((x + y) % 2 == 0) ? 100 : 120) : (byte)245;
            return [v, v, v, 255];
        });
        var fill = EffectOptions.Create("cartoon") with
        {
            CartoonRadius = 2,
            CartoonSmoothness = 100,
            ColorLevels = 32
        };
        var smooth = renderer.Render(texture, null, new()
        {
            Effects = [fill]
        });
        var quantized = renderer.Render(texture, null, new()
        {
            Effects = [fill with { CartoonSmoothness = 0 }]
        });
        int a = (8 * 16 + 3) * 4, b = (8 * 16 + 4) * 4;
        Check(
            Math.Abs(smooth.Bgra[a] - smooth.Bgra[b]) < Math.Abs(quantized.Bgra[a] - quantized.Bgra[b]),
            "cartoon fill smooths fine detail beyond posterization"
        );
        Check(smooth.Bgra[(8 * 16 + 12) * 4] - smooth.Bgra[(8 * 16 + 3) * 4] > 80, "cartoon fill keeps large contrasting regions distinct");
        foreach (var id in new[] {
            "outline",
            "pencil",
            "stained_glass",
            "ascii",
            "cartoon"
        }

        )
        {
            var disabled = renderer.Render(texture, null, new()
            {
                Effects = [EffectOptions.Create(id) with { Intensity = 0 }]
            });
            Check(disabled.Bgra.SequenceEqual(texture.Bgra), id + " zero intensity is an exact bypass");
            foreach (var scope in new[] {
                "person",
                "background"
            }

            )
            {
                var frame = Frame((x, y) =>
                {
                    byte value = (byte)(x % 4 < 2 ? 60 : 220);
                    return [value, value, value, 255];
                });
                var mask = new MaskFrame(frame.Number, frame.CapturedMs, 16, 16, Enumerable.Range(0, 256).Select(i => i % 16 < 8 ? 1f : 0f).ToArray());
                var result = renderer.Render(frame, mask, new()
                {
                    Effects = [EffectOptions.Create(id) with { Target = scope, OutlineSensitivity = 100 }]
                });
                var outside = Enumerable.Range(0, 256).Where(i => scope == "person" ? i % 16 >= 8 : i % 16 < 8);
                Check(
                    outside.All(i => Enumerable.Range(0, 4).All(c => Math.Abs(result.Bgra[i * 4 + c] - frame.Bgra[i * 4 + c]) <= 1)),
                    id + " preserves pixels outside " + scope + " scope"
                );
                Check(!result.Bgra.SequenceEqual(frame.Bgra), id + " changes pixels inside " + scope + " scope");
                var faded = mask with
                {
                    Values = mask.Values.Select(v => v * .5f).ToArray()
                };
                var alpha = renderer.Render(frame, faded, new()
                {
                    Background = new(Mode: "transparent"),
                    Effects = [EffectOptions.Create(id) with { Target = "person" }]
                });
                Check(
                    Enumerable.Range(0, 256).All(i => Math.Abs(alpha.Bgra[i * 4 + 3] - (i % 16 < 8 ? 128 : 0)) <= 1),
                    id + " preserves soft alpha without opaque outlines"
                );
            }
        }

        var fresh = Frame((x, y) => x < 8 ? [0, 0, 200, 255] : [0, 255, 0, 255]);
        var person = new MaskFrame(1, fresh.CapturedMs, 16, 16, Enumerable.Range(0, 256).Select(i => i % 16 < 8 ? 1f : 0f).ToArray());
        var noLeak = renderer.Render(fresh, person, new()
        {
            Effects = [fill with { Target = "person", CartoonRadius = 8 }]
        });
        Check(noLeak.Bgra[(8 * 16 + 7) * 4 + 1] == 0, "cartoon smoothing cannot bleed green background into the red person");
        foreach (bool mirror in new[] {
            true,
            false
        }

        )
        {
            var frame = Frame((x, y) =>
            {
                byte value = (byte)((x + y) % 4 < 2 ? 60 : 220);
                return [value, value, value, 255];
            });
            var mask = new MaskFrame(1, frame.CapturedMs, 16, 16, Enumerable.Range(0, 256).Select(i => i % 16 < 8 ? 1f : 0f).ToArray());
            var transform = mirror ? new ImageOptions(Mirror: true) : new ImageOptions(Rotation: 90);
            var baseline = renderer.Render(frame, null, new()
            {
                Image = transform
            });
            var styled = renderer.Render(frame, mask, new()
            {
                Image = transform,
                Effects = [lines with { Target = "person" }]
            });
            Check(
                Enumerable.Range(0, 256).Where(i => mirror ? i % 16 < 8 : i / 16 >= 8)
                    .All(i => Enumerable.Range(0, 4).All(c => Math.Abs(styled.Bgra[i * 4 + c] - baseline.Bgra[i * 4 + c]) <= 1)),
                "stylization scope follows " + (mirror ? "mirror" : "quarter rotation")
            );
        }

        var combined = renderer.Render(step, null, new()
        {
            Effects = [lines, fill]
        });
        Check(combined.Bgra[edge + 2] >= 254 && combined.Bgra[edge] <= 1, "outlines and cartoon fill work together");
    }
}
