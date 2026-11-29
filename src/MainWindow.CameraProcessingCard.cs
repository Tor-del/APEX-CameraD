using System.Windows;
using System.Windows.Controls;

namespace ApexCamera;

public sealed partial class MainWindow
{
    readonly HashSet<string> expandedCameraBlocks = [];

    void CameraProcessingCard(string key, string title, bool enabled, Action<bool> change, params UIElement[] controls)
    {
        var content = new StackPanel
        {
            Name = key + "Content",
            Margin = new Thickness(4, 6, 4, 4),
            Visibility = expandedCameraBlocks.Contains(key) ? Visibility.Visible : Visibility.Collapsed
        };
        foreach (var control in controls)
            content.Children.Add(control);
        var header = new Grid();
        header.ColumnDefinitions.Add(new()
        {
            Width = GridLength.Auto
        });
        header.ColumnDefinitions.Add(new()
        {
            Width = new GridLength(1, GridUnitType.Star)
        });
        var toggle = Toggle(title, enabled, change);
        toggle.Name = key + "Enabled";
        toggle.Content = null;
        toggle.Margin = new Thickness(4, 0, 8, 0);
        toggle.VerticalAlignment = VerticalAlignment.Center;
        toggle.ToolTip = title;
        System.Windows.Automation.AutomationProperties.SetName(toggle, T("Включить: ", "Enable: ") + title);
        header.Children.Add(toggle);
        var button = Btn(
            "",
            () =>
            {
                if (!expandedCameraBlocks.Remove(key))
                    expandedCameraBlocks.Add(key);
                content.Visibility = expandedCameraBlocks.Contains(key) ? Visibility.Visible : Visibility.Collapsed;
            }
        );
        void UpdateTitle() => button.Content = (expandedCameraBlocks.Contains(key) ? "⌄  " : "›  ") + title;
        button.Click += (_, _) => UpdateTitle();
        button.Name = key + "Header";
        button.FontSize = 17;
        button.FontWeight = FontWeights.SemiBold;
        button.Background = System.Windows.Media.Brushes.Transparent;
        button.BorderThickness = new Thickness(0);
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        button.HorizontalContentAlignment = HorizontalAlignment.Left;
        UpdateTitle();
        Grid.SetColumn(button, 1);
        header.Children.Add(button);
        var stack = new StackPanel
        {
            Margin = new Thickness(16, 10, 16, 10)
        };
        stack.Children.Add(header);
        stack.Children.Add(content);
        body.Children.Add(new Border { Name = key + "Card", Background = card, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), BorderBrush = (System.Windows.Media.Brush)Resources["ApexBorder"], Margin = new Thickness(0, 0, 0, 12), Child = stack });
    }
}
