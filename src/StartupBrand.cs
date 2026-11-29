using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace ApexCamera;

public static class StartupBrand
{
    public static readonly TimeSpan MinimumDisplayTime = TimeSpan.FromSeconds(2);

    public static async Task CloseWhenReady(Window window, TimeSpan visibleFor)
    {
        var remaining = MinimumDisplayTime - visibleFor;
        if (remaining > TimeSpan.Zero)
            await Task.Delay(remaining);
        if (window.IsVisible)
            window.Close();
    }

    public static Window Show(bool animate = true)
    {
        bool contrast = SystemParameters.HighContrast;
        var text = contrast ? SystemColors.WindowTextBrush : Brushes.White;
        var background = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1),
            GradientStops = new()
            {
                new(Color.FromRgb(16, 23, 37), 0),
                new(Color.FromRgb(31, 48, 66), .52),
                new(Color.FromRgb(19, 26, 37), 1)
            }
        };
        var content = new Grid
        {
            Width = 640,
            Height = 360,
            Clip = new RectangleGeometry(new Rect(0, 0, 640, 360), 18, 18)
        };
        if (!contrast)
            content.Children.Add(new Border { Background = new RadialGradientBrush { Center = new Point(.5, .23), GradientOrigin = new Point(.5, .23), RadiusX = .6, RadiusY = .85, GradientStops = new() { new(Color.FromArgb(55, 65, 167, 229), 0), new(Colors.Transparent, 1) } } });
        var scale = new ScaleTransform(1, 1);
        var offset = new TranslateTransform();
        var transforms = new TransformGroup();
        transforms.Children.Add(scale);
        transforms.Children.Add(offset);
        var icon = new Image
        {
            Name = "SplashIcon",
            Source = AppIcon.Image,
            Width = 224,
            Height = 224,
            Margin = new Thickness(0, 8, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            RenderTransformOrigin = new Point(.5, .5),
            RenderTransform = transforms
        };
        RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
        content.Children.Add(icon);
        content.Children.Add(new TextBlock { Text = "APEX CameraD", Foreground = text, FontFamily = new FontFamily("Segoe UI"), FontSize = 40, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 260, 0, 0) });
        content.Children.Add(new Border { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(16), Padding = new Thickness(9, 4, 9, 4), CornerRadius = new CornerRadius(6), Background = contrast ? SystemColors.WindowBrush : new SolidColorBrush(Color.FromArgb(100, 8, 15, 24)), Child = new TextBlock { Name = "SplashVersion", Text = "v" + AppInfo.Version, Foreground = contrast ? text : Brushes.LightGray, FontSize = 12 } });
        var card = new Border
        {
            Name = "SplashCard",
            CornerRadius = new CornerRadius(18),
            Background = contrast ? SystemColors.WindowBrush : background,
            BorderBrush = contrast ? text : new SolidColorBrush(Color.FromArgb(65, 150, 192, 220)),
            BorderThickness = new Thickness(1),
            Child = content,
            Effect = contrast ? null : new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 28,
                ShadowDepth = 8,
                Direction = 270,
                Opacity = .48
            }
        };
        var outer = new Grid
        {
            Margin = new Thickness(28)
        };
        outer.Children.Add(card);
        var window = new Window
        {
            Title = "APEX CameraD",
            Width = 698,
            Height = 418,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true,
            ShowInTaskbar = false,
            ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Background = Brushes.Transparent,
            Content = outer
        };
        if (animate && SystemParameters.ClientAreaAnimation && !contrast)
        {
            DoubleAnimation Loop(double from, double to) => new(from, to, TimeSpan.FromSeconds(1.4))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase
                {
                    EasingMode = EasingMode.EaseInOut
                }
            };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, Loop(1, 1.025));
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, Loop(1, 1.025));
            offset.BeginAnimation(TranslateTransform.YProperty, Loop(0, -3));
        }

        window.Closed += (_, _) =>
        {
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            offset.BeginAnimation(TranslateTransform.YProperty, null);
        };
        window.Show();
        window.Dispatcher.Invoke(() =>
        {
        }, DispatcherPriority.Render);
        return window;
    }
}
