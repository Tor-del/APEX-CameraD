using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ApexCamera;

public sealed record CropEditorFrame(BitmapSource Bitmap, int SourceWidth, int SourceHeight);

public static class CropEditorPreview
{
    // Frozen, bounded bitmaps can cross threads; only the latest completed frame reaches the UI.
    public static CropEditorFrame Build(RawFrame raw, SourceCropOptions? crop = null)
    {
        var frame = crop?.Apply(raw) ?? raw;
        BitmapSource bitmap = BitmapSource.Create(frame.Width, frame.Height, 96, 96, PixelFormats.Bgra32, null, frame.Bgra, frame.Width * 4);
        bitmap.Freeze();
        double scale = Math.Min(1, Math.Min(960d / frame.Width, 540d / frame.Height));
        if (scale < 1)
        {
            var resized = new TransformedBitmap(bitmap, new ScaleTransform(scale, scale));
            resized.Freeze();
            var pixels = new byte[resized.PixelWidth * resized.PixelHeight * 4];
            resized.CopyPixels(pixels, resized.PixelWidth * 4, 0);
            bitmap = BitmapSource.Create(resized.PixelWidth, resized.PixelHeight, 96, 96, PixelFormats.Bgra32, null, pixels, resized.PixelWidth * 4);
            bitmap.Freeze();
        }

        return new(bitmap, frame.Width, frame.Height);
    }
}
