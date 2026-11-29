using System.Windows;
using System.Windows.Controls;

namespace ApexCamera;

public sealed partial class MainWindow
{
    TextBlock? sourceCropSummary;

    void SourceCropCard() => CameraEditorCard(true);

    void CameraEditorCard(bool source)
    {
        var row = new Grid();
        row.ColumnDefinitions.Add(new()
        {
            Width = new GridLength(1, GridUnitType.Star)
        });
        row.ColumnDefinitions.Add(new()
        {
            Width = GridLength.Auto
        });
        string title = T(source ? "Обрезка источника" : "Кадрирование", source ? "Source crop" : "Framing");
        var toggle = Toggle(
            title,
            source ? pipeline.Settings.SourceCrop.Enabled : pipeline.Settings.Image.Enabled,
            v =>
            {
                if (source)
                    Apply(s => s with { SourceCrop = s.SourceCrop with { Enabled = v } });
                else
                    Apply(s => s with { Image = s.Image with { Enabled = v } });
            }
        );
        toggle.Name = source ? "SourceCropEnabled" : "FramingEnabled";
        toggle.VerticalAlignment = VerticalAlignment.Center;
        toggle.FontWeight = FontWeights.SemiBold;
        toggle.Margin = new Thickness(0);
        row.Children.Add(toggle);
        var edit = Btn(T("Редактировать…", "Edit…"), () => OpenCropEditor(source));
        edit.Name = source ? "EditSourceCrop" : "EditFraming";
        edit.Margin = new Thickness(16, 0, 0, 0);
        Grid.SetColumn(edit, 1);
        row.Children.Add(edit);
        var content = new StackPanel
        {
            Margin = new Thickness(20, 16, 20, 16)
        };
        content.Children.Add(row);
        if (source)
        {
            sourceCropSummary = Paragraph("");
            sourceCropSummary.Margin = new Thickness(0, 10, 0, 0);
            content.Children.Add(sourceCropSummary);
        }

        body.Children.Add(new Border { Background = card, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), BorderBrush = (System.Windows.Media.Brush)Resources["ApexBorder"], Margin = new Thickness(0, 0, 0, 12), Child = content });
        UpdateSourceCropSummary();
    }

    void UpdateSourceCropSummary()
    {
        if (sourceCropSummary == null)
            return;
        var size = SourceOutputFormat();
        sourceCropSummary.Text = T("Выход: ", "Output: ") + size.Width + " × " + size.Height;
    }
}
