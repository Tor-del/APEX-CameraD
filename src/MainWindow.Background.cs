using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ApexCamera;

public sealed partial class MainWindow
{
    void BackgroundPage()
    {
        body.Children.Add(Heading(T("Фон", "Background")));
        var b = pipeline.Settings.Background;
        bool replacement = b.Mode != "original", media = b.Mode is "image" or "video";
        bool needsMask = replacement || pipeline.Settings.Effects.Any(e => e.Enabled && e.Target is "person" or "background");
        string Description() => b.Mode switch
        {
            "original" => T(
            "Фон камеры сохраняется. Дополнительные настройки фона не требуются.",
            "The original camera background is preserved. No background settings are needed."
        ),
            "transparent" => T(
            "Фон вокруг человека становится прозрачным. Для OBS используйте браузерный источник с альфа-каналом.",
            "The background around the person becomes transparent. Use the OBS Browser Source for alpha output."
        ),
            "blur" => T("Человек остаётся резким, исходный фон размывается.", "The person stays sharp while the original background is blurred."),
            "color" => T("Фон заменяется выбранным цветом.", "The background is replaced by the selected color."),
            "image" => T(
            "Фон заменяется локальным изображением. Без выбранного файла область фона прозрачна.",
            "The background is replaced by a local image. With no file selected, the background area is transparent."
        ),
            _ => T(
            "Локальное видео повторяется без звука. Без выбранного файла область фона прозрачна.",
            "A local video loops without sound. With no file selected, the background area is transparent."
        )
        };
        AddCard(
            T("Режим фона", "Background mode"),
            Choice(
                T("Как обработать фон", "Background processing"),
                ["original", "transparent", "blur", "color", "image", "video"],
                b.Mode,
                v =>
                {
                    Apply(s => s with { Background = s.Background with { Mode = v, Media = CompatibleMedia(v, s.Background.Media) ? s.Background.Media : "" } });
                    BuildPage();
                },
                [T("Исходный", "Original"), T("Прозрачный", "Transparent"), T("Размытый", "Blurred"), T("Цвет", "Color"), T("Изображение", "Image"), T("Видео", "Video")]
            ),
            Paragraph(Description())
        );
        if (b.Mode == "color")
        {
            var choose = Btn(
                "",
                () =>
                {
                    var picker = ColorDialog(pipeline.Settings.Background.Color, value => Apply(s => s with { Background = s.Background with { Color = value } }));
                    if (picker.ShowDialog() == true)
                        BuildPage();
                }
            );
            choose.Name = "BackgroundColor";
            var content = new StackPanel
            {
                Orientation = Orientation.Horizontal
            };
            content.Children.Add(new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(b.Color)), BorderBrush = (Brush)Resources["ApexControlBorder"], BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 10, 0) });
            content.Children.Add(new TextBlock { Text = b.Color.ToUpperInvariant() + "  ·  " + T("Выбрать цвет…", "Choose color…"), VerticalAlignment = VerticalAlignment.Center });
            choose.Content = content;
            System.Windows.Automation.AutomationProperties.SetName(choose, T("Выбрать цвет фона", "Choose background color"));
            AddCard(T("Цвет заливки", "Fill color"), choose);
        }

        if (media)
        {
            var actions = new WrapPanel
            {
                Name = "BackgroundMedia"
            };
            var select = Btn(
                T("Выбрать файл…", "Choose file…"),
                () =>
                {
                    var dialog = new Microsoft.Win32.OpenFileDialog
                    {
                        Filter = b.Mode == "image" ? "Images|*.png;*.jpg;*.jpeg;*.bmp" : "Videos|*.mp4;*.wmv;*.avi;*.mov",
                        CheckFileExists = true,
                        Multiselect = false
                    };
                    if (dialog.ShowDialog() == true)
                    {
                        Apply(s => s with { Background = s.Background with { Media = dialog.FileName } });
                        BuildPage();
                    }
                }
            );
            select.Margin = new Thickness(0, 3, 8, 5);
            actions.Children.Add(select);
            var clear = Btn(
                T("Убрать файл", "Remove file"),
                () =>
                {
                    Apply(s => s with { Background = s.Background with { Media = "" } });
                    BuildPage();
                }
            );
            clear.Name = "ClearBackgroundMedia";
            clear.IsEnabled = b.Media != "";
            actions.Children.Add(clear);
            var file = Paragraph(b.Media == "" ? T("Файл не выбран", "No file selected") : Path.GetFileName(b.Media));
            file.ToolTip = b.Media;
            var controls = new List<UIElement>
            {
                actions,
                file
            };
            if (b.Media != "" && !File.Exists(b.Media))
                controls.Add(Paragraph(T("Файл недоступен. Выберите другой или уберите текущий выбор.", "File unavailable. Choose another file or remove the selection.")));
            AddCard(b.Mode == "image" ? T("Изображение фона", "Background image") : T("Видео фона", "Background video"), controls.ToArray());
        }

        if (b.Mode == "blur")
        {
            var blur = Range(T("Сила размытия", "Blur strength"), b.Blur, 0, 40, 1, v => Apply(s => s with { Background = s.Background with { Blur = (float)v } }));
            blur.Name = "BackgroundBlur";
            AddCard(T("Размытие фона", "Background blur"), blur);
        }

        if (needsMask)
        {
            var mask = new StackPanel
            {
                Name = "BackgroundMask"
            };
            if (!replacement)
                mask.Children.Add(Paragraph(T("Маска нужна активным постэффектам на человеке или фоне.", "The mask is used by active effects targeting the person or background.")));
            mask.Children.Add(Range(
                    T("Мягкость края", "Edge softness"),
                    b.Softness,
                    .01,
                    .5,
                    .01,
                    v => Apply(s => s with { Background = s.Background with { Softness = (float)v } })
                ));
            mask.Children.Add(Range(
                    T("Стабилизация маски", "Mask stabilization"),
                    b.Smoothing,
                    0,
                    .95,
                    .05,
                    v => Apply(s => s with { Background = s.Background with { Smoothing = (float)v } })
                ));
            mask.Children.Add(new Expander
            {
                Header = T("Дополнительно: возраст маски", "Advanced: mask age"),
                Content = Range(
                    T("Допустимый возраст, мс", "Maximum age, ms"),
                    b.MaxMaskAge,
                    50,
                    1000,
                    10,
                    v => Apply(s => s with { Background = s.Background with { MaxMaskAge = (int)v } })
                ),
                Foreground = foreground
            });
            mask.Children.Add(Paragraph(T(
                        "Отделение фона включается автоматически, пока маска нужна фону или активным эффектам.",
                        "Segmentation runs automatically while the background or active effects need a mask."
                    )));
            AddCard(T("Края человека", "Person edges"), mask, modelStatus);
        }
    }

    static bool CompatibleMedia(string mode, string path) => mode is not ("image" or "video") || path == "" || (mode == "image" ? new[] {
        ".png",
        ".jpg",
        ".jpeg",
        ".bmp"
    } : new[] {
        ".mp4",
        ".wmv",
        ".avi",
        ".mov"
    }

    ).Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
}
