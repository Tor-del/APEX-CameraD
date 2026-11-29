using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ApexCamera;

public static class ColorValues
{
    public static Color FromHsv(double hue, double saturation, double value)
    {
        hue = ((hue % 360) + 360) % 360;
        saturation = Math.Clamp(saturation, 0, 1);
        value = Math.Clamp(value, 0, 1);
        double c = value * saturation, x = c * (1 - Math.Abs(hue / 60 % 2 - 1)), m = value - c;
        var (r, g, b) = hue switch
        {
            < 60 => (c, x, 0d),
            < 120 => (x, c, 0d),
            < 180 => (0d, c, x),
            < 240 => (0d, x, c),
            < 300 => (x, 0d, c),
            _ => (c, 0d, x)
        };
        return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }

    public static (double Hue, double Saturation, double Value) ToHsv(Color color)
    {
        double r = color.R / 255d, g = color.G / 255d, b = color.B / 255d, max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), delta = max - min;
        double hue = delta == 0 ? 0 : max == r ? 60 * ((g - b) / delta % 6) : max == g ? 60 * ((b - r) / delta + 2) : 60 * ((r - g) / delta + 4);
        return ((hue + 360) % 360, max == 0 ? 0 : delta / max, max);
    }

    public static string Hex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    public static bool TryHex(string? text, out Color color)
    {
        color = Colors.Black;
        if (text == null)
            return false;
        text = text.Trim();
        if (text.StartsWith('#'))
            text = text[1..];
        if (text.Length != 6 || !int.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
            return false;
        color = Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        return true;
    }
}

public sealed class ColorSpectrum : FrameworkElement
{
    public double Hue
    {
        get; set;
    }
    public double Saturation
    {
        get; set;
    }
    public double Value { get; set; } = 1;

    public event Action? SelectionChanged;

    public ColorSpectrum()
    {
        Focusable = true;
        Height = 210;
        Cursor = Cursors.Cross;
        AutomationProperties.SetName(this, "Color saturation and brightness");
        ToolTip = "← → saturation · ↑ ↓ brightness";
        MouseLeftButtonDown += (_, e) =>
        {
            Focus();
            CaptureMouse();
            Select(e.GetPosition(this));
            e.Handled = true;
        };
        MouseMove += (_, e) =>
        {
            if (IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed)
                Select(e.GetPosition(this));
        };
        MouseLeftButtonUp += (_, _) => ReleaseMouseCapture();
        KeyDown += (_, e) =>
        {
            double step = Keyboard.Modifiers.HasFlag(ModifierKeys.Control) ? .05 : .01;
            switch (e.Key)
            {
                case Key.Left:
                    Saturation -= step;
                    break;
                case Key.Right:
                    Saturation += step;
                    break;
                case Key.Up:
                    Value += step;
                    break;
                case Key.Down:
                    Value -= step;
                    break;
                default:
                    return;
            }

            Saturation = Math.Clamp(Saturation, 0, 1);
            Value = Math.Clamp(Value, 0, 1);
            Changed();
            e.Handled = true;
        };
        GotKeyboardFocus += (_, _) => InvalidateVisual();
        LostKeyboardFocus += (_, _) => InvalidateVisual();
    }

    void Select(Point p)
    {
        Saturation = Math.Clamp(p.X / Math.Max(1, ActualWidth), 0, 1);
        Value = 1 - Math.Clamp(p.Y / Math.Max(1, ActualHeight), 0, 1);
        Changed();
    }

    void Changed()
    {
        InvalidateVisual();
        SelectionChanged?.Invoke();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var rect = new Rect(RenderSize);
        dc.PushClip(new RectangleGeometry(rect, 6, 6));
        dc.DrawRectangle(new SolidColorBrush(ColorValues.FromHsv(Hue, 1, 1)), null, rect);
        dc.DrawRectangle(new LinearGradientBrush(Colors.White, Colors.Transparent, new Point(0, .5), new Point(1, .5)), null, rect);
        dc.DrawRectangle(new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, new Point(.5, 0), new Point(.5, 1)), null, rect);
        var selected = new Point(Saturation * ActualWidth, (1 - Value) * ActualHeight);
        dc.DrawEllipse(null, new Pen(Brushes.Black, 3.5), selected, 6, 6);
        dc.DrawEllipse(null, new Pen(Brushes.White, 1.8), selected, 6, 6);
        dc.Pop();
        if (IsKeyboardFocused)
            dc.DrawRoundedRectangle(null, new Pen(SystemColors.HighlightBrush, 2), new Rect(1, 1, Math.Max(0, ActualWidth - 2), Math.Max(0, ActualHeight - 2)), 6, 6);
    }
}

public sealed partial class MainWindow
{
    Window ColorDialog(string initial, Action<string> accept)
    {
        var dialog = new Window
        {
            Title = T("Цвет фона", "Background color"),
            Owner = this,
            Width = 440,
            MaxHeight = Math.Max(300, SystemParameters.WorkArea.Height - 48),
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
            Background = surface,
            Foreground = foreground,
            FontFamily = FontFamily,
            FontSize = 14,
            Resources = Resources,
            Icon = Icon
        };
        StyleTitleBar(dialog);
        var panel = new StackPanel
        {
            Margin = new Thickness(22)
        };
        panel.Children.Add(Heading(T("Выберите цвет", "Choose a color"), 23));
        var spectrum = new ColorSpectrum();
        AutomationProperties.SetName(spectrum, T("Насыщенность и яркость", "Saturation and brightness"));
        spectrum.ToolTip = T("← → насыщенность · ↑ ↓ яркость", "← → saturation · ↑ ↓ brightness");
        panel.Children.Add(spectrum);
        var hue = new Slider
        {
            Minimum = 0,
            Maximum = 360,
            SmallChange = 1,
            LargeChange = 15,
            IsMoveToPointEnabled = true,
            Margin = new Thickness(0, 12, 0, 8),
            Height = 28
        };
        if (!SystemParameters.HighContrast)
            hue.Style = (Style)FindResource("HueSlider");
        hue.Background = new LinearGradientBrush(
            new GradientStopCollection { new(Colors.Red, 0), new(Colors.Yellow, 1d / 6), new(Colors.Lime, 2d / 6), new(Colors.Cyan, .5), new(Colors.Blue, 4d / 6), new(Colors.Magenta, 5d / 6), new(Colors.Red, 1) },
            new Point(0, .5),
            new Point(1, .5)
        );
        AutomationProperties.SetName(hue, T("Цветовой тон", "Hue"));
        panel.Children.Add(hue);
        var swatches = new WrapPanel
        {
            Margin = new Thickness(0, 4, 0, 8)
        };
        panel.Children.Add(swatches);
        var hex = new TextBox
        {
            Name = "ColorHex",
            MinHeight = 36,
            MaxLength = 7,
            Width = 130
        };
        AutomationProperties.SetName(hex, "HEX #RRGGBB");
        var sample = new Border
        {
            Width = 44,
            Height = 36,
            CornerRadius = new CornerRadius(5),
            Margin = new Thickness(0, 0, 12, 0),
            BorderThickness = new Thickness(1),
            BorderBrush = (Brush)Resources["ApexControlBorder"]
        };
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal
        };
        row.Children.Add(sample);
        row.Children.Add(hex);
        panel.Children.Add(Paragraph("HEX · #RRGGBB"));
        panel.Children.Add(row);
        var channels = new TextBox[3];
        var rgb = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 10, 0, 0)
        };
        string[] names = [T("Красный", "Red"), T("Зелёный", "Green"), T("Синий", "Blue")];
        for (int i = 0; i < 3; i++)
        {
            var group = new StackPanel
            {
                Margin = new Thickness(0, 0, 12, 0)
            };
            group.Children.Add(new TextBlock { Text = names[i], Foreground = muted, Margin = new Thickness(0, 0, 0, 5) });
            channels[i] = new TextBox
            {
                Width = 86,
                MinHeight = 36,
                MaxLength = 3
            };
            AutomationProperties.SetName(channels[i], names[i]);
            group.Children.Add(channels[i]);
            rgb.Children.Add(group);
        }

        panel.Children.Add(rgb);
        var error = new TextBlock
        {
            Foreground = Brushes.IndianRed,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 0),
            Visibility = Visibility.Collapsed
        };
        panel.Children.Add(error);
        bool updating = false;
        Color selected = ColorValues.TryHex(initial, out var parsed) ? parsed : Colors.Black;
        var apply = Btn(T("Выбрать", "Select"), () =>
        {
            accept(ColorValues.Hex(selected));
            dialog.DialogResult = true;
        });
        apply.Name = "ColorConfirm";
        apply.Background = accent;
        apply.Foreground = Brushes.White;
        apply.IsDefault = true;
        var cancel = Btn(T("Отмена", "Cancel"), () => dialog.DialogResult = false);
        cancel.IsCancel = true;
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 14, 0, 0)
        };
        cancel.Margin = new Thickness(0, 0, 8, 0);
        apply.Margin = new Thickness(0);
        actions.Children.Add(cancel);
        actions.Children.Add(apply);
        panel.Children.Add(actions);
        void Set(Color color, bool updateHex = true)
        {
            updating = true;
            try
            {
                selected = color;
                var hsv = ColorValues.ToHsv(color);
                hue.Value = hsv.Hue;
                spectrum.Hue = hsv.Hue;
                spectrum.Saturation = hsv.Saturation;
                spectrum.Value = hsv.Value;
                spectrum.InvalidateVisual();
                sample.Background = new SolidColorBrush(color);
                if (updateHex)
                    hex.Text = ColorValues.Hex(color);
                channels[0].Text = color.R.ToString();
                channels[1].Text = color.G.ToString();
                channels[2].Text = color.B.ToString();
                apply.IsEnabled = true;
                error.Visibility = Visibility.Collapsed;
            }
            finally
            {
                updating = false;
            }
        }

        void FromSpectrum()
        {
            if (updating)
                return;
            var color = ColorValues.FromHsv(spectrum.Hue, spectrum.Saturation, spectrum.Value);
            updating = true;
            try
            {
                selected = color;
                hex.Text = ColorValues.Hex(color);
                channels[0].Text = color.R.ToString();
                channels[1].Text = color.G.ToString();
                channels[2].Text = color.B.ToString();
                sample.Background = new SolidColorBrush(color);
                apply.IsEnabled = true;
                error.Visibility = Visibility.Collapsed;
            }
            finally
            {
                updating = false;
            }
        }

        spectrum.SelectionChanged += FromSpectrum;
        hue.ValueChanged += (_, _) =>
        {
            if (updating)
                return;
            spectrum.Hue = hue.Value;
            spectrum.InvalidateVisual();
            FromSpectrum();
        };
        hex.TextChanged += (_, _) =>
        {
            if (updating)
                return;
            if (ColorValues.TryHex(hex.Text, out var value))
                Set(value, false);
            else
            {
                apply.IsEnabled = false;
                error.Text = T("Введите цвет в формате #RRGGBB.", "Enter a color in #RRGGBB format.");
                error.Visibility = Visibility.Visible;
            }
        };
        foreach (var field in channels)
            field.TextChanged += (_, _) =>
            {
                if (updating)
                    return;
                if (channels.All(c => byte.TryParse(c.Text, out _)))
                    Set(Color.FromRgb(byte.Parse(channels[0].Text), byte.Parse(channels[1].Text), byte.Parse(channels[2].Text)));
                else
                {
                    apply.IsEnabled = false;
                    error.Text = T("Каналы RGB: целые числа от 0 до 255.", "RGB channels must be integers from 0 to 255.");
                    error.Visibility = Visibility.Visible;
                }
            };
        foreach (var color in new[] {
            Colors.White,
            Colors.Black,
            Colors.Gray,
            Colors.Red,
            Colors.Orange,
            Colors.Gold,
            Colors.LimeGreen,
            Colors.Cyan,
            Colors.DodgerBlue,
            Colors.MediumPurple,
            Colors.HotPink,
            Colors.Pink
        }

        )
        {
            var swatch = Btn(ColorValues.Hex(color), () => Set(color));
            swatch.Width = 27;
            swatch.Height = 27;
            swatch.MinHeight = 0;
            swatch.Padding = new Thickness(0);
            swatch.Margin = new Thickness(0, 0, 4, 5);
            swatch.Background = new SolidColorBrush(color);
            swatch.Content = null;
            swatch.ToolTip = ColorValues.Hex(color);
            swatches.Children.Add(swatch);
        }

        Set(selected);
        dialog.Content = new ScrollViewer
        {
            Content = panel,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        return dialog;
    }
}
