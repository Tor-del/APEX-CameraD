using ApexCamera;

static class AuraChecks
{
    static void Check(bool ok, string text)
    {
        if (!ok)
            throw new Exception(text);
        Console.WriteLine("PASS " + text);
    }

    public static void Run(GpuRenderer renderer)
    {
        const int size = 128;
        var pixels = Enumerable.Range(0, size * size).SelectMany(_ => new byte[] { 80, 100, 140, 255 }).ToArray();
        var raw = new RawFrame(1, Clock.Ms, DateTimeOffset.UtcNow, size, size, pixels);
        var mask = new MaskFrame(
            1,
            raw.CapturedMs,
            size,
            size,
            Enumerable.Range(0, size * size).Select(i => Math.Abs(i % size - 64) < 20 && Math.Abs(i / size - 64) < 32 ? 1f : 0f).ToArray()
        );
        var aura = EffectOptions.Create("aura") with
        {
            AuraColor = "#FF0000",
            AuraRadius = 20,
            Intensity = 100
        };
        OutputFrame Render(EffectOptions effect, MaskFrame? m) => renderer.Render(raw, m, new()
        {
            Background = new(Mode: "transparent"),
            Effects = [effect]
        });
        int At(int x, int y, int channel) => (y * size + x) * 4 + channel;
        var result = Render(aura, mask);
        Check(
            result.Bgra[At(86, 64, 3)] > 0 && result.Bgra[At(86, 64, 2)] > 250 && result.Bgra[At(86, 64, 0)] < 2,
            "aura adds the selected color and alpha outside the person"
        );
        Check(result.Bgra[At(64, 64, 0)] == 80 && result.Bgra[At(64, 64, 3)] == 255, "aura preserves the person's interior");
        var wider = Render(aura with
        {
            AuraRadius = 60
        }, mask);
        Check(wider.Bgra[At(105, 64, 3)] > result.Bgra[At(105, 64, 3)], "larger aura extends farther into the background");
        Check(Render(aura with
        {
            Intensity = 0
        }, mask).Bgra[At(86, 64, 3)] == 0, "zero aura intensity is a bypass");
        Check(Render(aura, null).Bgra.Where((_, i) => i % 4 == 3).All(v => v == 0), "missing segmentation cannot produce a stale aura");
        var bars = renderer.Render(
            raw,
            mask,
            new()
            {
                Background = new(Mode: "transparent"),
                Effects = [aura with { AuraRadius = 160 }, EffectOptions.Create("letterbox") with { BarHeight = 20 }]
            }
        );
        Check(Enumerable.Range(0, size).All(x => bars.Bgra[At(x, 0, 0)] == 0 && bars.Bgra[At(x, 0, 2)] == 0), "aura preserves letterbox bars");
        Check(
            Math.Abs(GpuRenderer.AuraPulse(1, 100, .25) - 1) < .001 && Math.Abs(GpuRenderer.AuraPulse(1, 100, .75)) < .001 && GpuRenderer.AuraPulse(0, 100, 9) == 1 && GpuRenderer.AuraPulse(1, 0, 9) == 1,
            "aura pulse amount and frequency have deterministic limits"
        );
        var colorRaw = raw with
        {
            Bgra = Enumerable.Range(0, size * size).SelectMany(_ => new byte[] { 60, 100, 180, 255 }).ToArray()
        };
        var cartoon = renderer.Render(colorRaw, null, new()
        {
            Effects = [EffectOptions.Create("cartoon") with { ColorLevels = 2, CartoonSmoothness = 0 }]
        });
        Check(
            Math.Abs(cartoon.Bgra[0] / (double)cartoon.Bgra[2] - 1.0 / 3) < .02 && Math.Abs(cartoon.Bgra[1] / (double)cartoon.Bgra[2] - 100.0 / 180) < .02,
            "cartoon tonal simplification preserves color ratios instead of clipping RGB channels"
        );
    }
}
