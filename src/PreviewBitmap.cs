using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ApexCamera;

// Owned and updated by the UI thread; inline and detached views share this image.
internal sealed class PreviewBitmap
{
    WriteableBitmap? bitmap;

    public BitmapSource Update(OutputFrame frame)
    {
        if (bitmap == null || bitmap.PixelWidth != frame.Width || bitmap.PixelHeight != frame.Height)
            bitmap = new WriteableBitmap(frame.Width, frame.Height, 96, 96, PixelFormats.Bgra32, null);
        bitmap.WritePixels(new System.Windows.Int32Rect(0, 0, frame.Width, frame.Height), frame.Bgra, frame.Width * 4, 0);
        return bitmap;
    }
}
