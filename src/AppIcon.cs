using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ApexCamera;

internal static class AppIcon
{
    static ImageSource? image;

    public static ImageSource Image
    {
        get
        {
            if (image == null)
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = new Uri("pack://application:,,,/Assets/app-icon.png", UriKind.Absolute);
                bitmap.DecodePixelWidth = 256;
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.EndInit();
                bitmap.Freeze();
                image = bitmap;
            }

            return image;
        }
    }

    public static void Apply(Window window) => window.Icon = Image;
}
