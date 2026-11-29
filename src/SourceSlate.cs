using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ApexCamera;

public sealed class SourceSlate
{
    readonly object gate = new();
    string key = "";
    byte[] pixels = [], png = [];
    int width, height;
    static BitmapSource? brand;

    public static BitmapSource Brand()
    {
        if (brand != null)
            return brand;
        var visual = new DrawingVisual();
        using (var draw = visual.RenderOpen())
        {
            draw.DrawRectangle(new SolidColorBrush(Color.FromRgb(24, 27, 33)), null, new Rect(0, 0, 1280, 720));
            var icon = new BitmapImage();
            icon.BeginInit();
            icon.CacheOption = BitmapCacheOption.OnLoad;
            icon.UriSource = new Uri(Path.Combine(AppContext.BaseDirectory, "Assets/app-icon.png"));
            icon.EndInit();
            icon.Freeze();
            draw.DrawImage(icon, new Rect(416, 20, 448, 448));
            var title = new FormattedText(
                "APEX CameraD",
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
                80,
                Brushes.White,
                1
            );
            draw.DrawText(title, new Point((1280 - title.Width) / 2, 522));
        }

        var result = new RenderTargetBitmap(1280, 720, 96, 96, PixelFormats.Pbgra32);
        result.Render(visual);
        result.Freeze();
        return brand = result;
    }

    public (OutputFrame Frame, byte[] Png) Get(int w, int h, string language, bool starting = false)
    {
        lock (gate)
        {
            var next = $"{w}:{h}:{language}:{starting}";
            if (next != key)
            {
                var visual = new DrawingVisual();
                using (var draw = visual.RenderOpen())
                {
                    draw.DrawRectangle(new SolidColorBrush(Color.FromRgb(24, 27, 33)), null, new Rect(0, 0, w, h));
                    var image = new BitmapImage();
                    image.BeginInit();
                    image.CacheOption = BitmapCacheOption.OnLoad;
                    image.UriSource = new Uri(Path.Combine(AppContext.BaseDirectory, "Assets/app-icon.png"));
                    image.EndInit();
                    image.Freeze();
                    double size = Math.Min(w, h) * .52;
                    var rect = new Rect((w - size) / 2, (h - size) / 2, size, size);
                    draw.DrawImage(image, rect);
                    double radius = size * .15;
                    var center = new Point(rect.Right - radius * .5, rect.Bottom - radius * .5);
                    draw.DrawEllipse(new SolidColorBrush(Color.FromRgb(24, 27, 33)), null, center, radius * 1.24, radius * 1.24);
                    var pen = new Pen(starting ? Brushes.Goldenrod : Brushes.IndianRed, Math.Max(2, size * .025));
                    draw.DrawEllipse(null, pen, center, radius, radius);
                    double d = radius * .68;
                    draw.DrawLine(pen, new Point(center.X - d, center.Y + d), new Point(center.X + d, center.Y - d));
                }

                var target = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                target.Render(visual);
                target.Freeze();
                pixels = new byte[w * h * 4];
                target.CopyPixels(pixels, w * 4, 0);
                for (int i = 0; i < pixels.Length; i += 4)
                {
                    int a = pixels[i + 3];
                    if (a > 0 && a < 255)
                        for (int c = 0; c < 3; c++)
                            pixels[i + c] = (byte)Math.Min(255, (pixels[i + c] * 255 + a / 2) / a);
                    pixels[i + 3] = 255;
                }

                var bitmap = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pixels, w * 4);
                bitmap.Freeze();
                var codec = new PngBitmapEncoder();
                codec.Frames.Add(BitmapFrame.Create(bitmap));
                using var stream = new MemoryStream();
                codec.Save(stream);
                png = stream.ToArray();
                width = w;
                height = h;
                key = next;
            }

            return (new(-1, Clock.Ms, width, height, pixels), png);
        }
    }
}
