using System.IO;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ApexCamera;

static class GlassAsciiReturnChecks
{
    static void Check(bool valid, string message)
    {
        if (!valid) throw new Exception(message);
        Console.WriteLine("PASS " + message);
    }

    public static void Timers()
    {
        var gate = new AbsenceGate();
        Check(!gate.Update(true, 1000, true, 500, 1000), "initial person presence does not apply a return delay");
        Check(!gate.Update(false, 1100, true, 500, 1000) && gate.Update(false, 1600, true, 500, 1000), "absence delay still requires continuous absence");
        Check(gate.Update(true, 1700, true, 500, 1000) && gate.Update(true, 2699, true, 500, 1000) && !gate.Update(true, 2700, true, 500, 1000), "away mode stays active until continuous return delay expires");
        gate.Reset();
        gate.Update(false, 0, true, 0, 1000);
        gate.Update(true, 100, true, 0, 1000);
        Check(gate.Update(false, 900, true, 0, 1000) && gate.Update(true, 1000, true, 0, 1000) && gate.Update(true, 1999, true, 0, 1000) && !gate.Update(true, 2000, true, 0, 1000), "leaving during return delay restarts the full delay");
        gate.Reset();
        gate.Update(false, 0, true, 0, 1000);
        gate.Update(true, 100, true, 0, 1000);
        Check(gate.Update(null, 900, true, 0, 1000) && gate.Update(true, 1000, true, 0, 1000) && gate.Update(true, 1999, true, 0, 1000) && !gate.Update(true, 2000, true, 0, 1000), "unknown detection resets return timer without exposing the normal stream");
        gate.Reset();
        gate.Update(false, 0, true, 0, 1000);
        gate.Update(true, 100, true, 0, 1000);
        Check(gate.Update(true, 2500, true, 0, 1000) && gate.Update(true, 3499, true, 0, 1000) && !gate.Update(true, 3500, true, 0, 1000), "capture gaps cannot satisfy the return timer");
        gate.Reset();
        gate.Update(false, 0, true, 0, 1000);
        gate.Update(true, 100, true, 0, 1000);
        Check(gate.Update(true, 50, true, 0, 1000) && gate.Update(true, 1049, true, 0, 1000) && !gate.Update(true, 1050, true, 0, 1000), "clock rewind restarts return timing");
        gate.Reset();
        gate.Update(false, 0, true, 0, 1000);
        Check(!gate.Update(true, 100, false, 0, 1000) && !gate.Update(true, 200, true, 0, 1000), "disabling away mode clears both timers immediately");
        gate.Update(false, 300, true, 0);
        Check(!gate.Update(true, 301, true, 0), "legacy four-argument gate retains immediate return");

        var options = new ObsOptions(AwayEnabled: true, AbsenceDelay: 0, ReturnDelay: 1000, AwayDuration: 0, ReturnDuration: 1000, ReturnAssembly: new(true, 1000)).Normalize();
        var transition = new PresenceTransition();
        gate.Reset();
        transition.Update(gate.Update(false, 1000, true, 0, 1000), 1000, options);
        var holding = transition.Update(gate.Update(true, 1100, true, 0, 1000), 1100, options);
        var waiting = transition.Update(gate.Update(true, 1600, true, 0, 1000), 1600, options);
        var returning = transition.Update(gate.Update(true, 2100, true, 0, 1000), 2100, options);
        var fading = transition.Update(gate.Update(true, 2350, true, 0, 1000), 2350, options);
        Check(holding == new PresenceMix(1, 1) && waiting == holding && returning == new PresenceMix(1, 0) && fading == new PresenceMix(.75f, .25f), "return fade and assembly start after the detection delay, with independent duration");
        Check(new ObsOptions(ReturnDelay: -1).Normalize().ReturnDelay == 0 && new ObsOptions(ReturnDelay: 999999).Normalize().ReturnDelay == 60000, "return delay is bounded to 0..60 seconds");
        Check(JsonSerializer.Deserialize<ObsOptions>("{\"awayEnabled\":true,\"absenceDelay\":2500}", JsonData.Options)!.Normalize().ReturnDelay == 0, "legacy settings default to zero return delay");
        var settings = new Settings
        {
            Obs = options with { AbsenceDelay = 2750, ReturnDelay = 3250 },
            Effects = [EffectOptions.Create("stained_glass") with { GlassCellSize = 36, GlassLeadColor = "#BBCCDD" }, EffectOptions.Create("ascii") with { AsciiCellSize = 24, AsciiColor = false, AsciiLightBackground = true }]
        }.Normalize();
        var restored = JsonSerializer.Deserialize<Settings>(JsonData.Serialize(settings), JsonData.Options)!.Normalize();
        Check(restored.Obs.ReturnDelay == 3250 && restored.Obs.AbsenceDelay == 2750 && restored.Effects.SequenceEqual(settings.Effects), "return delay and new effects survive JSON/preset roundtrip");
        var invalid = (EffectOptions.Create("stained_glass") with { GlassCellSize = 0, GlassLeadWidth = float.NaN, GlassSaturation = 300, GlassColorLevels = 1, GlassLeadColor = "invalid", AsciiCellSize = 999, AsciiContrast = float.PositiveInfinity }).Normalize();
        Check(invalid is { GlassCellSize: 8, GlassLeadWidth: .25f, GlassSaturation: 200, GlassColorLevels: 2, GlassLeadColor: "#18202A", AsciiCellSize: 48, AsciiContrast: 0 }, "new effect parameters normalize invalid and nonfinite input");
    }

    public static void Render(GpuRenderer gpu, string? previews = null)
    {
        const int w = 192, h = 128;
        RawFrame Solid(byte b, byte g, byte r) => new(500, Clock.Ms, DateTimeOffset.UtcNow, w, h, Enumerable.Range(0, w * h).SelectMany(_ => new byte[] { b, g, r, 255 }).ToArray());
        var raw = Solid(50, 110, 180);
        var glass = EffectOptions.Create("stained_glass");
        var ascii = EffectOptions.Create("ascii");
        OutputFrame Draw(EffectOptions effect) => gpu.Render(raw, null, new() { Effects = [effect] });
        int RedLead(OutputFrame frame) => Enumerable.Range(0, w * h).Count(i => frame.Bgra[i * 4 + 2] > 200 && frame.Bgra[i * 4 + 1] < 40 && frame.Bgra[i * 4] < 40);
        var thin = Draw(glass with { GlassLeadColor = "#FF0000", GlassLeadWidth = .25f });
        var thick = Draw(glass with { GlassLeadColor = "#FF0000", GlassLeadWidth = 6 });
        Check(RedLead(thick) > RedLead(thin) + 1000, "stained-glass lead uses selected color and width");
        Check(!Draw(glass with { GlassCellSize = 8 }).Bgra.SequenceEqual(Draw(glass with { GlassCellSize = 48 }).Bgra), "stained-glass pane-size control changes geometry");
        Check(!Draw(glass with { GlassColorLevels = 2 }).Bgra.SequenceEqual(Draw(glass with { GlassColorLevels = 32 }).Bgra), "stained-glass color levels control tonal simplification");
        var gray = Draw(glass with { GlassSaturation = 0, GlassLeadColor = "#000000" });
        Check(Enumerable.Range(0, w * h).All(i => Math.Abs(gray.Bgra[i * 4] - gray.Bgra[i * 4 + 1]) <= 1 && Math.Abs(gray.Bgra[i * 4] - gray.Bgra[i * 4 + 2]) <= 1), "zero glass saturation produces grayscale panes");
        Check(Draw(glass).Bgra.SequenceEqual(Draw(glass).Bgra), "stained-glass pane geometry does not animate");

        raw = Solid(128, 128, 128);
        var glyph = Draw(ascii with { AsciiCellSize = 8, AsciiColor = false });
        int[] plus = [0, 4, 4, 31, 4, 4, 0, 0];
        Check(Enumerable.Range(0, 8).All(y => Enumerable.Range(0, 6).All(x => glyph.Bgra[(y * w + x) * 4] == (x < 5 && ((plus[y] >> x) & 1) != 0 ? 255 : 0))), "ASCII shader renders the exact 5x7 plus bitmap at the selected cell size");
        Check(Enumerable.Range(0, w * h).All(i => glyph.Bgra[i * 4] is 0 or 255 && glyph.Bgra[i * 4] == glyph.Bgra[i * 4 + 1] && glyph.Bgra[i * 4] == glyph.Bgra[i * 4 + 2]), "monochrome ASCII contains only foreground glyphs and paper");
        raw = Solid(0, 0, 0);
        Check(Draw(ascii with { AsciiColor = false }).Bgra.Where((_, i) => i % 4 != 3).All(v => v == 0), "black source maps to blank cells on dark ASCII paper");
        raw = Solid(255, 255, 255);
        Check(Draw(ascii with { AsciiColor = false, AsciiLightBackground = true }).Bgra.All(v => v == 255), "light ASCII background reverses the luminance ramp");
        raw = Solid(200, 80, 20);
        var colored = Draw(ascii);
        Check(Enumerable.Range(0, w * h).Any(i => colored.Bgra[i * 4] > colored.Bgra[i * 4 + 1] + 20 && colored.Bgra[i * 4 + 1] > colored.Bgra[i * 4 + 2] + 10), "colored ASCII preserves cell pigment hue");
        Check(!Draw(ascii with { AsciiCellSize = 8 }).Bgra.SequenceEqual(Draw(ascii with { AsciiCellSize = 24 }).Bgra), "ASCII size control changes glyph density");
        Check(Draw(ascii).Bgra.SequenceEqual(Draw(ascii).Bgra), "ASCII glyph layout is deterministic for a static image");
        raw = raw with { Bgra = Enumerable.Range(0, w * h).SelectMany(i => { byte v = (byte)(i % w * 255 / (w - 1)); return new byte[] { v, v, v, 255 }; }).ToArray() };
        Check(!Draw(ascii with { AsciiContrast = 0 }).Bgra.SequenceEqual(Draw(ascii with { AsciiContrast = 100 }).Bgra), "ASCII contrast changes the brightness-to-character ramp");
        foreach (var effect in new[] { glass, ascii })
        {
            var baseline = gpu.Render(raw, null, new());
            Check(Draw(effect with { Intensity = 0 }).Bgra.SequenceEqual(baseline.Bgra) && Draw(effect with { Enabled = false }).Bgra.SequenceEqual(baseline.Bgra), effect.Id + " zero intensity and disabled state are exact bypasses");
            var alpha = raw with { Bgra = raw.Bgra.Select((v, i) => i % 4 == 3 ? (byte)((i / 4) % 3 * 127) : v).ToArray() };
            var before = gpu.Render(alpha, null, new());
            var styled = gpu.Render(alpha, null, new() { Effects = [effect] });
            Check(Enumerable.Range(0, w * h).All(i => before.Bgra[i * 4 + 3] == styled.Bgra[i * 4 + 3]), effect.Id + " preserves soft and zero source alpha");
            var redGreen = Solid(0, 0, 200);
            var redBlue = Solid(0, 0, 200);
            for (int i = 0; i < w * h; i++)
                if (i % w >= w / 2)
                {
                    redGreen.Bgra[i * 4 + 1] = 255; redGreen.Bgra[i * 4 + 2] = 0;
                    redBlue.Bgra[i * 4] = 255; redBlue.Bgra[i * 4 + 2] = 0;
                }
            var mask = new MaskFrame(redGreen.Number, Clock.Ms, w, h, Enumerable.Range(0, w * h).Select(i => i % w < w / 2 ? 1f : 0f).ToArray());
            redGreen = redGreen with { CapturedMs = mask.CapturedMs };
            redBlue = redBlue with { CapturedMs = mask.CapturedMs };
            var config = new Settings { Effects = [effect with { Target = "person" }], Background = new(MaxMaskAge: 1000) };
            var a = gpu.Render(redGreen, mask, config);
            var b = gpu.Render(redBlue, mask, config);
            Check(Enumerable.Range(0, w * h).Where(i => i % w < w / 2).All(i => Enumerable.Range(0, 4).All(c => a.Bgra[i * 4 + c] == b.Bgra[i * 4 + c])), effect.Id + " cell averaging cannot leak another segmentation region's color");
        }
        if (previews != null)
        {
            Directory.CreateDirectory(previews);
            var image = new FormatConvertedBitmap(new BitmapImage(new Uri(Path.Combine(AppContext.BaseDirectory, "Fixtures/astronaut.png"))), PixelFormats.Bgra32, null, 0);
            var pixels = new byte[image.PixelWidth * image.PixelHeight * 4];
            image.CopyPixels(pixels, image.PixelWidth * 4, 0);
            var photo = new RawFrame(1, Clock.Ms, DateTimeOffset.UtcNow, image.PixelWidth, image.PixelHeight, pixels);
            foreach (var (name, effect) in new[] { ("stained-glass", glass), ("ascii-color", ascii with { AsciiCellSize = 10 }), ("ascii-mono", ascii with { AsciiColor = false, AsciiCellSize = 8 }), ("ascii-light", ascii with { AsciiLightBackground = true }) })
            {
                var frame = gpu.Render(photo, null, new() { Effects = [effect] });
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(frame.Width, frame.Height, 96, 96, PixelFormats.Bgra32, null, frame.Bgra, frame.Width * 4)));
                using var file = File.Create(Path.Combine(previews, name + ".png"));
                encoder.Save(file);
            }
        }
    }
}
