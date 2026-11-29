using System.Diagnostics;
using System.Buffers.Binary;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ApexCamera;

static class StreamingPngChecks
{
    static void Check(bool ok, string text)
    {
        if (!ok)
            throw new Exception(text);
        Console.WriteLine("PASS " + text);
    }

    static byte[] Wpf(int w, int h, byte[] pixels)
    {
        var bitmap = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pixels, w * 4);
        bitmap.Freeze();
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    public static void Run()
    {
        using var encoder = new StreamingPngEncoder();
        var random = new Random(1847);
        foreach (var (w, h) in new[] {
            (1, 1),
            (3, 7),
            (256, 128),
            (17, 3),
            (1280, 720)
        }

        )
        {
            var pixels = new byte[w * h * 4];
            random.NextBytes(pixels);
            var encoded = encoder.Encode(w, h, pixels);
            using var stream = new MemoryStream(encoded);
            var decoded = new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
            var bgra = new FormatConvertedBitmap(decoded, PixelFormats.Bgra32, null, 0);
            var roundtrip = new byte[pixels.Length];
            bgra.CopyPixels(roundtrip, w * 4, 0);
            Check(
                decoded.PixelWidth == w && decoded.PixelHeight == h && roundtrip.SequenceEqual(pixels),
                $"streaming PNG preserves exact BGRA and alpha at {w}x{h}"
            );
            for (int start = 8; start < encoded.Length;)
            {
                int length = BinaryPrimitives.ReadInt32BigEndian(encoded.AsSpan(start, 4));
                uint crc = uint.MaxValue;
                foreach (byte value in encoded.AsSpan(start + 4, length + 4))
                {
                    crc ^= value;
                    for (int bit = 0; bit < 8; bit++)
                        crc = (crc & 1) != 0 ? 0xedb88320u ^ (crc >> 1) : crc >> 1;
                }

                Check(~crc == BinaryPrimitives.ReadUInt32BigEndian(encoded.AsSpan(start + 8 + length, 4)), "PNG chunk passes an independent CRC check");
                start += length + 12;
            }

            using (var uncompressed = new StreamingPngEncoder(uncompressed: true))
            {
                var raw = uncompressed.Encode(w, h, pixels, 30);
                using var rawStream = new MemoryStream(raw);
                var rawDecoded = new PngBitmapDecoder(rawStream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
                var rawBgra = new FormatConvertedBitmap(rawDecoded, PixelFormats.Bgra32, null, 0);
                var rawPixels = new byte[pixels.Length];
                rawBgra.CopyPixels(rawPixels, w * 4, 0);
                Check(uncompressed.LastUncompressed && rawPixels.SequenceEqual(pixels), $"uncompressed live PNG preserves exact BGRA and alpha at {w}x{h}");
            }

            var original = encoded.ToArray();
            random.NextBytes(pixels);
            encoder.Encode(w, h, pixels);
            Check(encoded.SequenceEqual(original), "encoding the next frame does not modify previously returned PNG bytes");
        }

        bool rejected = false;
        try
        {
            encoder.Encode(2, 2, new byte[15]);
        }
        catch (ArgumentException)
        {
            rejected = true;
        }

        Check(rejected, "PNG encoder rejects incomplete pixel buffers");
    }

    public static void Benchmark()
    {
        var fixture = new BitmapImage(new Uri(Path.Combine(AppContext.BaseDirectory, "Fixtures/astronaut.png")));
        foreach (var (w, h) in new[] {
            (1280, 720),
            (1920, 1080)
        }

        )
        {
            var scaled = new TransformedBitmap(fixture, new ScaleTransform((double)w / fixture.PixelWidth, (double)h / fixture.PixelHeight));
            var bgra = new FormatConvertedBitmap(scaled, PixelFormats.Bgra32, null, 0);
            var pixels = new byte[w * h * 4];
            bgra.CopyPixels(pixels, w * 4, 0);
            // Add deterministic camera-like sensor noise to avoid benchmarking only an easy still image.
            var random = new Random(273);
            for (int i = 0; i < pixels.Length; i += 4)
            {
                for (int c = 0; c < 3; c++)
                    pixels[i + c] = (byte)Math.Clamp(pixels[i + c] + random.Next(-4, 5), 0, 255);
                pixels[i + 3] = (byte)((i / 4) % 256);
            }

            using var encoder = new StreamingPngEncoder();
            foreach (var (name, encode) in new (string, Func<byte[]>)[] {
                ("WPF PNG", () => Wpf(w, h, pixels)),
                ("Streaming PNG", () => encoder.Encode(w, h, pixels))
            }

            )
            {
                for (int i = 0; i < 5; i++)
                    encode();
                var times = new List<double>();
                long bytes = 0;
                for (int i = 0; i < 20; i++)
                {
                    var watch = Stopwatch.StartNew();
                    var result = encode();
                    times.Add(watch.Elapsed.TotalMilliseconds);
                    bytes += result.Length;
                }

                times.Sort();
                Console.WriteLine($"{w}x{h} {name}: median {times[10]:F2} ms, p95 {times[18]:F2} ms, mean size {bytes / 20 / 1024} KiB");
            }
        }
    }
}
