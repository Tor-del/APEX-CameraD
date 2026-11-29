using ApexCamera;
using System.Text.Json;

static class PresenceChecks
{
    public static void Preview(string path)
    {
        var image = new System.Windows.Media.Imaging.BitmapImage(new Uri(System.IO.Path.Combine(AppContext.BaseDirectory, "Fixtures/astronaut.png")));
        var bitmap = new System.Windows.Media.Imaging.FormatConvertedBitmap(image, System.Windows.Media.PixelFormats.Bgra32, null, 0);
        var bytes = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
        bitmap.CopyPixels(bytes, bitmap.PixelWidth * 4, 0);
        var raw = new RawFrame(900, Clock.Ms, DateTimeOffset.UtcNow, bitmap.PixelWidth, bitmap.PixelHeight, bytes);
        using var gpu = new GpuRenderer(true);
        var visual = new System.Windows.Media.DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            for (int row = 0; row < 2; row++)
            {
                var id = "disintegrate";
                gpu.Render(raw, null, new());
                var config = new Settings
                {
                    Effects = [EffectOptions.Create(id) with
                    {
                        ParticleSize = 5,
                        ParticleDuration = 1000,
                        ParticleTravel = 160
                    }

                    ]
                };
                gpu.Render(raw, null, config);
                for (int col = 0; col < 4; col++)
                {
                    float progress = new[] {
                        0f,
                        .35f,
                        .65f,
                        1f
                    }[col];
                    var frame = gpu.Render(raw, null, config with
                    {
                        Effects = [config.Effects[0] with { ParticleAmount = (row == 0 ? progress : 1 - progress) * 100 }]
                    });
                    var output = System.Windows.Media.Imaging.BitmapSource.Create(frame.Width, frame.Height, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, frame.Bgra, frame.Width * 4);
                    int left = col * 256, top = row * 284;
                    dc.DrawRectangle(System.Windows.Media.Brushes.Black, null, new(left, top, 256, 28));
                    dc.DrawText(
                        new System.Windows.Media.FormattedText(
                            $"{id} · {progress:P0}",
                            System.Globalization.CultureInfo.InvariantCulture,
                            System.Windows.FlowDirection.LeftToRight,
                            new System.Windows.Media.Typeface("Segoe UI"),
                            14,
                            System.Windows.Media.Brushes.White,
                            1
                        ),
                        new(left + 8, top + 3)
                    );
                    for (int y = 0; y < 256; y += 16)
                        for (int x = 0; x < 256; x += 16)
                            dc.DrawRectangle(
                                (x / 16 + y / 16) % 2 == 0 ? System.Windows.Media.Brushes.DimGray : System.Windows.Media.Brushes.Gray,
                                null,
                                new(left + x, top + 28 + y, 16, 16)
                            );
                    dc.DrawImage(output, new System.Windows.Rect(left, top + 28, 256, 256));
                }
            }
        }

        var sheet = new System.Windows.Media.Imaging.RenderTargetBitmap(1024, 568, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        sheet.Render(visual);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(sheet));
        using var file = System.IO.File.Create(path);
        encoder.Save(file);
    }

    static void Check(bool ok, string text)
    {
        if (!ok)
            throw new Exception(text);
        Console.WriteLine("PASS " + text);
    }

    public static void Run()
    {
        var frame = new OutputFrame(1, 1000, 3, 1, [90, 80, 70, 0, 100, 60, 20, 128, 90, 80, 70, 255]);
        var key = new VirtualOutputOptions(true, "#20C040");
        var output = key.Composite(frame);
        Check(
            output.Bgra.Take(4).SequenceEqual(new byte[] { 64, 192, 32, 255 }) && output.Bgra.Skip(8).SequenceEqual(frame.Bgra.Skip(8)),
            "chroma replaces transparent pixels and preserves opaque RGB"
        );
        Check(
            Math.Abs(output.Bgra[4] - 82) <= 1 && Math.Abs(output.Bgra[5] - 126) <= 1 && frame.Bgra[3] == 0,
            "chroma blends soft alpha without mutating shared pixels"
        );
        var settings = new Settings
        {
            Obs = new(
            AwayEnabled: true,
            AwayMode: "camera",
            AwayEffects: [EffectOptions.Create("vhs") with { VhsShift = 42 }, EffectOptions.Create("disintegrate") with { ParticleAmount = 70 }],
            AwayDuration: 2000,
            ReturnDuration: 1000,
            ReturnAssembly: new(true, 2500, 8, 200)
        ),
            Effects = [EffectOptions.Create("vhs") with
            {
                VhsShift = 10
            }

            ]
        }.Normalize();
        var restored = JsonSerializer.Deserialize<Settings>(JsonData.Serialize(settings), JsonData.Options)!.Normalize();
        Check(
            restored.Obs.AwayEffects!.SequenceEqual(settings.Obs.AwayEffects!) && restored.Obs.ReturnAssembly == settings.Obs.ReturnAssembly && restored.Obs.AwayMode == "camera",
            "independent away group and return assembly survive settings roundtrip"
        );
        var changed = (restored with
        {
            Effects = [EffectOptions.Create("vhs") with
            {
                VhsShift = 5
            }

            ]
        }

        ).Normalize();
        Check(changed.Obs.AwayEffects![0].VhsShift == 42, "changing ordinary effects never changes away parameters");
        var legacy = new Settings
        {
            Obs = new(AwayEnabled: true, AwayEffect: "vhs", ReturnEffect: "reintegrate", TransitionDuration: 1700),
            Effects = [EffectOptions.Create("vhs")with { VhsShift = 31,
                Enabled = false }, EffectOptions.Create("reintegrate")]
        }.Normalize();
        Check(
            legacy.Obs.AwayEffects![0].VhsShift == 31 && legacy.Obs.AwayEffects[0].Enabled && legacy.Obs.AwayEffect == "" && legacy.Obs.ReturnEffect == "" && legacy.Obs.ReturnAssembly!.Enabled && legacy.Effects.Length == 1,
            "old presence selections migrate once and global reintegration is removed"
        );
        var gate = new PresenceTransition();
        var initial = gate.Update(false, 1000, settings.Obs);
        Check(initial == new PresenceMix(0, 1), "initial person detection does not start return assembly");
        Check(
            gate.Update(true, 1100, settings.Obs).AwayAmount == 0 && gate.Update(true, 2100, settings.Obs).AwayAmount == .5f && gate.Update(true, 3100, settings.Obs).AwayAmount == 1 && gate.Update(true, 9000, settings.Obs).AwayAmount == 1,
            "away group fades in once and remains applied throughout absence"
        );
        var returning = gate.Update(false, 9100, settings.Obs);
        Check(returning.AwayAmount == 1 && returning.AssemblyProgress == 0, "return starts independent assembly and removal of away effects");
        var midway = gate.Update(false, 9600, settings.Obs);
        Check(midway.AwayAmount == .5f && Math.Abs(midway.AssemblyProgress - .2f) < .001, "group removal and person assembly have independent durations");
        var interrupted = gate.Update(true, 9600, settings.Obs);
        Check(
            interrupted.AwayAmount == .5f && interrupted.AssemblyProgress == 1,
            "leaving during a return continues from the current mix and cancels assembly"
        );
        gate.Reset();
        var instant = settings.Obs with
        {
            AwayDuration = 0,
            ReturnDuration = 0
        };
        Check(
            gate.Update(true, 10000, instant).AwayAmount == 1 && gate.Update(false, 10001, instant).AwayAmount == 0,
            "zero duration applies and removes the group immediately"
        );
        Check(
            EffectCatalog.IsSupported("disintegrate") && !EffectCatalog.IsSupported("reintegrate"),
            "one static particle effect remains in the ordinary catalog"
        );
    }

    public static void Render(GpuRenderer gpu)
    {
        const int w = 64, h = 48;
        var raw = new RawFrame(900, Clock.Ms, DateTimeOffset.UtcNow, w, h, Enumerable.Range(0, w * h).SelectMany(_ => new byte[] { 40, 100, 180, 255 }).ToArray());
        var normal = gpu.Render(raw, null, new());
        var padded = new SourceCropOptions(16, 0, 16, 0, KeepOutputSize: true).Apply(raw);
        var paddedOutput = gpu.Render(padded, null, new());
        Check(
            paddedOutput.Width == w && paddedOutput.Height == h && paddedOutput.Bgra[3] == 0 && paddedOutput.Bgra[(h / 2 * w + w / 2) * 4 + 3] == 255,
            "GPU preserves fixed-crop padding alpha and the original output canvas"
        );
        var zoomedPadding = gpu.Render(padded, null, new()
        {
            Image = new(Zoom: 1.1f)
        });
        Check(
            Enumerable.Range(0, w * h).Any(i => zoomedPadding.Bgra[i * 4 + 3] > 0 && zoomedPadding.Bgra[i * 4 + 3] < 255) && Enumerable.Range(0, w * h).Where(i => zoomedPadding.Bgra[i * 4 + 3] > 0).All(i => zoomedPadding.Bgra[i * 4 + 2] >= 179),
            "framing resamples transparent fixed-crop borders without darkening their RGB"
        );
        OutputFrame Dust(float amount, double offset = 0) => gpu.Render(
            raw with
            {
                CapturedMs = raw.CapturedMs + offset
            },
            null,
            new()
            {
                Effects = [EffectOptions.Create("disintegrate") with { ParticleAmount = amount }]
            }
        );
        var gone = Dust(100);
        Check(
            Dust(0).Bgra.SequenceEqual(normal.Bgra) && Enumerable.Range(0, w * h).All(i => gone.Bgra[i * 4 + 3] == 0),
            "static particles have exact zero and fully dispersed endpoints"
        );
        var half = Dust(50);
        Check(half.Bgra.SequenceEqual(Dust(50, 5000).Bgra), "particle amount is static and never advances with capture time");
        Check(
            !half.Bgra.SequenceEqual(normal.Bgra) && !half.Bgra.SequenceEqual(Dust(75).Bgra),
            "changing the amount slider changes the dispersion stage"
        );
        var none = new MaskFrame(raw.Number, raw.CapturedMs, 1, 1, [0]);
        var scoped = gpu.Render(raw, none, new()
        {
            Effects = [EffectOptions.Create("disintegrate") with { Target = "person", ParticleAmount = 100 }]
        });
        Check(scoped.Bgra.SequenceEqual(normal.Bgra), "person dispersion leaves the background intact when no person is present");
        normal = normal with
        {
            CapturedMs = Clock.Ms
        };
        var mask = new MaskFrame(raw.Number, normal.CapturedMs, w, h, Enumerable.Range(0, w * h).Select(i => i % w < w / 2 ? 1f : 0f).ToArray());
        var assembled = gpu.RenderProcessed(normal, [EffectOptions.Create("disintegrate") with { Target = "person", ParticleAmount = 100 }], mask, isolateState: true);
        Check(
            Enumerable.Range(0, w * h).All(i => assembled.Bgra[i * 4 + 3] == (i % w < w / 2 ? 0 : 255)),
            "return assembly hides only the person and preserves the background"
        );
        var plate = normal with
        {
            Bgra = Enumerable.Range(0, w * h).SelectMany(_ => new byte[] { 0, 200, 0, 255 }).ToArray()
        };
        var filled = gpu.OverFrames(plate, assembled);
        Check(
            filled.Bgra[1] == 200 && filled.Bgra[3] == 255 && filled.Bgra[(w - 1) * 4] == normal.Bgra[(w - 1) * 4],
            "return assembly can reveal the clean background behind the person without changing live background pixels"
        );
        var empty = normal with
        {
            Bgra = new byte[normal.Bgra.Length]
        };
        var grade = gpu.RenderProcessed(empty, [EffectOptions.Create("monochrome")]);
        Check(Enumerable.Range(0, w * h).All(i => grade.Bgra[i * 4 + 3] == 0), "away postprocessing preserves transparent replacement alpha");
        var blend = gpu.BlendFrames(normal, empty, .5f);
        Check(Math.Abs(blend.Bgra[3] - 128) <= 1 && Math.Abs(blend.Bgra[2] - 180) <= 1, "presence mixing preserves straight RGB at partial alpha");
        var group = gpu.RenderProcessed(normal, [EffectOptions.Create("monochrome"), EffectOptions.Create("crop") with { CropLeft = 25 }]);
        Check(
            group.Bgra[3] == 0 && group.Bgra[(w / 2) * 4] == group.Bgra[(w / 2) * 4 + 1],
            "away groups support multiple ordinary effect types including output geometry"
        );
    }
}
