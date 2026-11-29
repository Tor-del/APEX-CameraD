using ApexCamera;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

static class FrameOptimizationChecks
{
    static void Check(bool value, string message)
    {
        if (!value) throw new Exception(message);
        Console.WriteLine("PASS " + message);
    }

    static Func<OutputFrame, BitmapSource> PreviewUpdater()
    {
        var type = typeof(MainWindow).Assembly.GetType("ApexCamera.PreviewBitmap", true)!;
        return type.GetMethod("Update")!.CreateDelegate<Func<OutputFrame, BitmapSource>>(Activator.CreateInstance(type, true));
    }

    static Action<RawFrame> VideoUpdater(GpuRenderer gpu) => typeof(GpuRenderer)
        .GetMethod("SetVideoBackground", BindingFlags.Instance | BindingFlags.NonPublic)!
        .CreateDelegate<Action<RawFrame>>(gpu);

    public static void Run(bool benchmark, string? report)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { RunSta(benchmark, report); }
            catch (Exception e) { error = e; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error != null) ExceptionDispatchInfo.Capture(error).Throw();
    }

    static RawFrame Frame(int w, int h, int seed = 31)
    {
        var bytes = new byte[w * h * 4];
        new Random(seed).NextBytes(bytes);
        return new(1, Clock.Ms, DateTimeOffset.UtcNow, w, h, bytes);
    }

    static void RunSta(bool benchmark, string? report)
    {
        var random = new Random(9721);
        for (int i = 0; i < 100; i++)
        {
            var frame = Frame(random.Next(2, 100), random.Next(2, 100), i);
            var crop = new SourceCropOptions(random.Next(0, frame.Width), random.Next(0, frame.Height),
                random.Next(0, frame.Width), random.Next(0, frame.Height), Enabled: i % 13 != 0,
                KeepOutputSize: i % 4 != 0, OutputResolution: i % 3 == 0 ? "640x480" : "source");
            var original = (byte[])frame.Bgra.Clone();
            var expected = LegacyCrop(crop, frame);
            var actual = crop.Apply(frame);
            Check(actual.Width == expected.Width && actual.Height == expected.Height && actual.HasSourcePadding == expected.HasSourcePadding &&
                actual.Number == expected.Number && actual.CapturedMs == expected.CapturedMs && actual.CapturedUtc == expected.CapturedUtc &&
                actual.SourceCrop == expected.SourceCrop && actual.Bgra.AsSpan().SequenceEqual(expected.Bgra) && frame.Bgra.AsSpan().SequenceEqual(original),
                $"crop matches original pixels, alpha, geometry, metadata and input ownership, case {i}");
            if (!ReferenceEquals(actual.Bgra, frame.Bgra))
            {
                Array.Fill(frame.Bgra, (byte)0);
                Check(actual.Bgra.AsSpan().SequenceEqual(expected.Bgra), "processed crop owns its pixels after the captured buffer changes");
            }
        }
        // Exact-fit and no-scale letterbox paths, odd offsets, downscale and upscale.
        foreach (var crop in new[] { new SourceCropOptions(0, 0, 0, 0, KeepOutputSize: true, OutputResolution: "640x480"),
            new SourceCropOptions(1, 3, 1, 3, KeepOutputSize: true), new SourceCropOptions(40, 20, 40, 20, KeepOutputSize: true, OutputResolution: "640x480") })
        {
            var frame = Frame(720, 540);
            Check(crop.Apply(frame).Bgra.AsSpan().SequenceEqual(LegacyCrop(crop, frame).Bgra), "larger crop matches original resize exactly");
        }
        var update = PreviewUpdater();
        var surface = new PreviewSurface();
        int previewSeed = 1;
        foreach (var (w, h) in new[] { (320, 180), (320, 180), (180, 320), (640, 480), (320, 180) })
        {
            var f = Frame(w, h, previewSeed++);
            var frame = new OutputFrame(f.Number, f.CapturedMs, w, h, f.Bgra);
            var source = (byte[])f.Bgra.Clone();
            var bitmap = update(frame);
            var copied = new byte[source.Length];
            bitmap.CopyPixels(copied, w * 4, 0);
            Check(bitmap.PixelWidth == w && bitmap.PixelHeight == h && bitmap.Format == PixelFormats.Bgra32 && copied.AsSpan().SequenceEqual(source),
                "preview preserves full-resolution straight BGRA including alpha across size changes");
            Array.Fill(f.Bgra, (byte)0);
            bitmap.CopyPixels(copied, w * 4, 0);
            Check(copied.AsSpan().SequenceEqual(source), "preview owns its pixels independently of the input frame");
            surface.Frame = bitmap;
            surface.Measure(new Size(w, h)); surface.Arrange(new Rect(0, 0, w, h));
            var rendered = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            surface.Refresh(); rendered.Render(surface);
            var reference = new PreviewSurface { Frame = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, source, w * 4) };
            reference.Measure(new Size(w, h)); reference.Arrange(new Rect(0, 0, w, h));
            var target = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); target.Render(reference);
            var expectedPixels = new byte[source.Length]; var renderedPixels = new byte[source.Length];
            target.CopyPixels(expectedPixels, w * 4, 0); rendered.CopyPixels(renderedPixels, w * 4, 0);
            Check(expectedPixels.AsSpan().SequenceEqual(renderedPixels), "preview surface composition matches original bitmap");
        }
        using (var gpu = new GpuRenderer(true))
        {
            var video = VideoUpdater(gpu);
            var f = Frame(64, 48);
            var a = Frame(31, 23, 1); var b = Frame(31, 23, 2); var c = Frame(17, 13, 3);
            var m = new MaskFrame(1, f.CapturedMs, 8, 6, Enumerable.Repeat(.4f, 48).ToArray());
            var settings = new Settings { Background = new(Mode: "video", MaxMaskAge: 1000000) };
            foreach (var background in new[] { a, a, b, a, c, c, a })
            {
                video(background);
                var actual = gpu.Render(f, m, settings); var expected = FreshRender(f, m, settings, background);
                Check(actual.Bgra.AsSpan().SequenceEqual(expected.Bgra), "GPU cached uploads match forced uploads across repeat, replacement and resize");
                // Public setters must continue to accept mutable arrays.
                m.Values[0] = 1 - m.Values[0];
                gpu.SetBackground(1, 1, [80, 40, 20, 255]);
                video(background);
                Check(gpu.Render(f, m, settings).Bgra.AsSpan().SequenceEqual(FreshRender(f, m, settings, background).Bgra), "GPU cache invalidates after public background setter and mask mutation");
            }
            foreach (var (w, h) in new[] { (3, 16), (8, 6), (12, 4) })
            {
                var mask = m with { Width = w, Height = h, Values = Enumerable.Range(0, 48).Select(i => i / 48f).ToArray() };
                video(a);
                Check(gpu.Render(f, mask, settings).Bgra.AsSpan().SequenceEqual(FreshRender(f, mask, settings, a).Bgra), "GPU mask texture resizes even when its element count is unchanged");
            }
            var mutable = (byte[])a.Bgra.Clone();
            gpu.SetBackground(a.Width, a.Height, mutable);
            Array.Fill(mutable, (byte)127);
            gpu.SetBackground(a.Width, a.Height, mutable);
            Check(gpu.Render(f, m, settings).Bgra.AsSpan().SequenceEqual(FreshRender(f, m, settings, a with { Bgra = mutable }).Bgra), "public background setter uploads edits to the same array");
            var resizedFrame = Frame(96, 64);
            video(a);
            Check(gpu.Render(resizedFrame, m, settings).Bgra.AsSpan().SequenceEqual(FreshRender(resizedFrame, m, settings, a).Bgra), "cached mask and background remain correct after output resize");
        }
        if (!benchmark) return;
        var results = new List<object>();
        var large = Frame(1920, 1080);
        var cropOptions = new SourceCropOptions(161, 91, 159, 89, KeepOutputSize: true);
        Measure("crop-1080p-fixed", () => cropOptions.Apply(large), results);
        Measure("crop-1080p-to-720p", () => (cropOptions with { OutputResolution = "1280x720" }).Apply(large), results);
        var preview = PreviewUpdater(); var output = new OutputFrame(1, large.CapturedMs, large.Width, large.Height, large.Bgra);
        Measure("preview-1080p-update", () => preview(output), results);
        using (var gpu = new GpuRenderer())
        {
            var video = VideoUpdater(gpu);
            var mask = new MaskFrame(1, large.CapturedMs, 256, 256, Enumerable.Repeat(.4f, 256 * 256).ToArray());
            var settings = new Settings { Background = new(Mode: "video", MaxMaskAge: 1000000) };
            Console.WriteLine("GPU " + gpu.Adapter);
            Measure("gpu-1080p-repeated-mask-video", () => { video(large); return gpu.Render(large, mask, settings); }, results);
            int n = 0; var next = large;
            Measure("gpu-1080p-video-every-four-frames", () =>
            {
                if (n++ % 4 == 0) next = large with { Number = n };
                video(next); return gpu.Render(large, mask, settings);
            }, results);
        }
        var json = JsonSerializer.Serialize(new { utc = DateTimeOffset.UtcNow, framework = Environment.Version.ToString(), warmup = 20, samplesPerRound = 60, rounds = 3, results }, new JsonSerializerOptions { WriteIndented = true });
        Console.WriteLine(json);
        if (report != null) { Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(report))!); File.WriteAllText(report, json); }
    }

    static OutputFrame FreshRender(RawFrame source, MaskFrame mask, Settings settings, RawFrame background)
    {
        // A fresh device has no cached uploads, so the oracle cannot share a cache bug.
        using var renderer = new GpuRenderer(true);
        renderer.SetBackground(background.Width, background.Height, background.Bgra);
        return renderer.Render(source, mask, settings);
    }

    static void Measure(string name, Func<object> action, List<object> results)
    {
        object? last = null;
        for (int i = 0; i < 20; i++) last = action();
        var medians = new List<double>(); var allocations = new List<double>(); var all = new List<double>();
        for (int round = 0; round < 3; round++)
        {
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            var times = new double[60]; long allocated = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < times.Length; i++)
            {
                long start = Stopwatch.GetTimestamp(); last = action();
                times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            }
            allocations.Add((GC.GetAllocatedBytesForCurrentThread() - allocated) / 60d);
            Array.Sort(times); medians.Add(times[30]); all.AddRange(times);
        }
        all.Sort(); GC.KeepAlive(last);
        results.Add(new { name, medianMs = all[all.Count / 2], p95Ms = all[(int)(all.Count * .95)], roundMedianMs = medians, managedBytesPerCall = allocations.Average() });
    }

    // Frozen pre-optimization implementation: independent pixel oracle for WPF resize/alpha/rounding.
    static RawFrame LegacyCrop(SourceCropOptions options, RawFrame frame)
    {
        var crop = options.Resolve(frame.Width, frame.Height); var outputSize = options.OutputSize(frame.Width, frame.Height);
        if (!options.Enabled || crop.X == 0 && crop.Y == 0 && crop.Width == frame.Width && crop.Height == frame.Height && outputSize == (frame.Width, frame.Height))
            return frame with { SourceCrop = options };
        var croppedPixels = new byte[crop.Width * crop.Height * 4];
        for (int y = 0; y < crop.Height; y++) Buffer.BlockCopy(frame.Bgra, ((crop.Y + y) * frame.Width + crop.X) * 4, croppedPixels, y * crop.Width * 4, crop.Width * 4);
        if (options.KeepOutputSize)
        {
            double scale = Math.Min(outputSize.Width / (double)crop.Width, outputSize.Height / (double)crop.Height);
            int fitWidth = Math.Clamp((int)Math.Round(crop.Width * scale), 1, outputSize.Width), fitHeight = Math.Clamp((int)Math.Round(crop.Height * scale), 1, outputSize.Height);
            var image = BitmapSource.Create(crop.Width, crop.Height, 96, 96, PixelFormats.Bgr32, null, croppedPixels, crop.Width * 4); image.Freeze();
            var resized = new TransformedBitmap(image, new ScaleTransform(fitWidth / (double)crop.Width, fitHeight / (double)crop.Height)); resized.Freeze();
            var converted = new FormatConvertedBitmap(resized, PixelFormats.Bgra32, null, 0); converted.Freeze();
            var fittedPixels = new byte[converted.PixelWidth * converted.PixelHeight * 4]; converted.CopyPixels(fittedPixels, converted.PixelWidth * 4, 0);
            int copyWidth = Math.Min(outputSize.Width, converted.PixelWidth), copyHeight = Math.Min(outputSize.Height, converted.PixelHeight), offsetX = (outputSize.Width - copyWidth) / 2, offsetY = (outputSize.Height - copyHeight) / 2;
            var canvas = new byte[outputSize.Width * outputSize.Height * 4];
            for (int row = 0; row < copyHeight; row++) Buffer.BlockCopy(fittedPixels, row * converted.PixelWidth * 4, canvas, ((offsetY + row) * outputSize.Width + offsetX) * 4, copyWidth * 4);
            return frame with { Width = outputSize.Width, Height = outputSize.Height, Bgra = canvas, SourceCrop = options, HasSourcePadding = true };
        }
        return frame with { Width = crop.Width, Height = crop.Height, Bgra = croppedPixels, SourceCrop = options };
    }
}
