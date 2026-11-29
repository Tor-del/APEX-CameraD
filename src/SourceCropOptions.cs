using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ApexCamera;

// Pixel margins before inference. Optional aspect fit keeps the capture canvas stable.
public sealed record SourceCropOptions(
    int Left = 0,
    int Top = 0,
    int Right = 0,
    int Bottom = 0,
    bool Enabled = true,
    bool KeepOutputSize = false,
    string OutputResolution = "source"
)
{
    public static readonly (int Width, int Height)[] StandardSizes = [(320, 240), (640, 360), (640, 480), (960, 540), (1280, 720), (1280, 960), (1920, 1080), (2560, 1440), (3840, 2160)];
    static readonly Dictionary<string, (int Width, int Height)> sizesByKey = StandardSizes.ToDictionary(SizeKey);

    public static string SizeKey((int Width, int Height) size) => $"{size.Width}x{size.Height}";

    public (int Width, int Height)? Recommendation(int width, int height)
    {
        var crop = Resolve(width, height);
        return StandardSizes.Where(s => s.Width <= crop.Width && s.Height <= crop.Height).OrderByDescending(s => s.Width * s.Height)
            .Select(s => ((int Width, int Height)?)s)
            .FirstOrDefault();
    }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool Active => Enabled && (Left != 0 || Top != 0 || Right != 0 || Bottom != 0);

    public SourceCropOptions Normalize() => new(
        Math.Clamp(Left, 0, 3838),
        Math.Clamp(Top, 0, 3838),
        Math.Clamp(Right, 0, 3838),
        Math.Clamp(Bottom, 0, 3838),
        Enabled,
        KeepOutputSize,
        OutputResolution is "auto" or "crop" || OutputResolution != null && sizesByKey.ContainsKey(OutputResolution) ? OutputResolution! : "source"
    );

    public (int Width, int Height) AutomaticSize(int width, int height)
    {
        var crop = Resolve(width, height);
        return StandardSizes.Where(s => s.Width >= crop.Width && s.Height >= crop.Height).OrderBy(s => (long)s.Width * s.Height)
            .ThenBy(s => Math.Abs(s.Width / (double)s.Height - crop.Width / (double)crop.Height))
            .Select(s => ((int Width, int Height)?)s)
            .FirstOrDefault() ?? (crop.Width, crop.Height);
    }

    public (int Width, int Height) OutputSize(int width, int height)
    {
        if (!Enabled)
            return (width, height);
        var crop = Resolve(width, height);
        if (!KeepOutputSize)
            return (crop.Width, crop.Height);
        if (OutputResolution == "auto")
            return AutomaticSize(width, height);
        return OutputResolution != null && sizesByKey.TryGetValue(OutputResolution, out var size) ? size : (width, height);
    }

    public (int X, int Y, int Width, int Height) Resolve(int width, int height)
    {
        if (!Active || width < 2 || height < 2)
            return (0, 0, width, height);
        int left = Math.Clamp(Left, 0, width - 2), top = Math.Clamp(Top, 0, height - 2);
        int cropWidth = Math.Max(2, width - left - Math.Max(0, Right)), cropHeight = Math.Max(2, height - top - Math.Max(0, Bottom));
        // NV12 requires even dimensions; discard at most one extra right/bottom pixel.
        return (left, top, cropWidth / 2 * 2, cropHeight / 2 * 2);
    }

    public unsafe RawFrame Apply(RawFrame frame)
    {
        var crop = Resolve(frame.Width, frame.Height);
        var outputSize = OutputSize(frame.Width, frame.Height);
        if (!Enabled || crop.X == 0 && crop.Y == 0 && crop.Width == frame.Width && crop.Height == frame.Height && outputSize == (frame.Width, frame.Height))
            return frame with
            {
                SourceCrop = this
            };
        if (KeepOutputSize)
        {
            double scale = Math.Min(outputSize.Width / (double)crop.Width, outputSize.Height / (double)crop.Height);
            int fitWidth = Math.Clamp((int)Math.Round(crop.Width * scale), 1, outputSize.Width), fitHeight = Math.Clamp((int)Math.Round(crop.Height * scale), 1, outputSize.Height);
            // Camera alpha is ignored by capture; explicitly produce opaque image pixels and transparent padding.
            // WPF copies the selected rows while pinned. Keep its existing scaler and
            // Bgr32 alpha handling, without first copying the crop to a managed array.
            BitmapSource image;
            int sourceStride = checked(frame.Width * 4), sourceOffset = checked(crop.Y * sourceStride + crop.X * 4);
            int sourceBytes = checked((crop.Height - 1) * sourceStride + crop.Width * 4);
            fixed (byte* pixels = frame.Bgra.AsSpan(sourceOffset, sourceBytes))
            {
                image = BitmapSource.Create(crop.Width, crop.Height, 96, 96, PixelFormats.Bgr32, null,
                    (IntPtr)pixels, sourceBytes, sourceStride);
                image.Freeze();
            }
            var resized = new TransformedBitmap(image, new ScaleTransform(fitWidth / (double)crop.Width, fitHeight / (double)crop.Height));
            resized.Freeze();
            var converted = new FormatConvertedBitmap(resized, PixelFormats.Bgra32, null, 0);
            converted.Freeze();
            int copyWidth = Math.Min(outputSize.Width, converted.PixelWidth), copyHeight = Math.Min(outputSize.Height, converted.PixelHeight), offsetX = (outputSize.Width - copyWidth) / 2, offsetY = (outputSize.Height - copyHeight) / 2;
            var canvas = new byte[outputSize.Width * outputSize.Height * 4];
            // Copy directly into the centered canvas; untouched padding stays transparent.
            converted.CopyPixels(new System.Windows.Int32Rect(0, 0, copyWidth, copyHeight), canvas,
                outputSize.Width * 4, (offsetY * outputSize.Width + offsetX) * 4);
            return frame with
            {
                Width = outputSize.Width,
                Height = outputSize.Height,
                Bgra = canvas,
                SourceCrop = this,
                HasSourcePadding = true
            };
        }

        var croppedPixels = new byte[crop.Width * crop.Height * 4];
        for (int y = 0; y < crop.Height; y++)
            Buffer.BlockCopy(frame.Bgra, ((crop.Y + y) * frame.Width + crop.X) * 4, croppedPixels, y * crop.Width * 4, crop.Width * 4);
        return frame with
        {
            Width = crop.Width,
            Height = crop.Height,
            Bgra = croppedPixels,
            SourceCrop = this
        };
    }
}
