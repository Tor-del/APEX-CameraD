using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ApexCamera;

public sealed partial class MainWindow
{
    void AddColorEffectControls(EffectOptions effect, List<UIElement> controls, Action<Func<EffectOptions, EffectOptions>> edit)
    {
        void R(string ru, string en, double value, double min, double max, double step, Func<EffectOptions, float, EffectOptions> change) => controls.Add(Range(T(ru, en), value, min, max, step, v => edit(e => change(e, (float)v))));
        void Strength() => R("Интенсивность, %", "Intensity, %", effect.Intensity, 0, 100, 1, (e, v) => e with { Intensity = v });
        FrameworkElement Axis(string label, float value, double min, double max, Func<EffectOptions, float, EffectOptions> change)
            => Range(label, value, min, max, 1, v => edit(e => change(e, (float)v)));
        void AxisGroup(string ru, string en, params FrameworkElement[] axes)
        {
            controls.Add(Paragraph(T(ru, en)));
            var row = new System.Windows.Controls.Primitives.UniformGrid { Columns = axes.Length };
            for (int i = 0; i < axes.Length; i++)
            {
                axes[i].Margin = new Thickness(0, 0, i == axes.Length - 1 ? 0 : 16, 10);
                if (axes[i] is Panel axisPanel)
                    foreach (var slider in axisPanel.Children.OfType<Slider>())
                        System.Windows.Automation.AutomationProperties.SetName(slider, T(ru, en) + " " + System.Windows.Automation.AutomationProperties.GetName(slider));
                row.Children.Add(axes[i]);
            }
            controls.Add(row);
        }
        switch (effect.Id)
        {
            case "crop":
                controls.Clear();
                controls.Add(Paragraph(T(
                            "Обрезает готовый поток вместе с медиа и эффектами. Размер выходного кадра сохраняется.",
                            "Crops the processed stream, including media and effects. Output frame dimensions stay the same."
                        )));
                R("Слева, %", "Left, %", effect.CropLeft, 0, 99, 1, (e, v) => e with { CropLeft = v });
                R("Справа, %", "Right, %", effect.CropRight, 0, 99, 1, (e, v) => e with { CropRight = v });
                R("Сверху, %", "Top, %", effect.CropTop, 0, 99, 1, (e, v) => e with { CropTop = v });
                R("Снизу, %", "Bottom, %", effect.CropBottom, 0, 99, 1, (e, v) => e with { CropBottom = v });
                controls.Add(Toggle(
                        T("Растянуть обрезанную область на весь кадр", "Stretch cropped area to the full frame"),
                        effect.CropResize,
                        v => edit(e => e with { CropResize = v })
                    ));
                Strength();
                controls.Add(Btn(
                        T("Сбросить обрезку", "Reset crop"),
                        () =>
                        {
                            edit(e => EffectOptions.Create("crop") with { Enabled = e.Enabled });
                            BuildPage();
                        }
                    ));
                break;
            case "transform":
                controls.Clear();
                controls.Add(Paragraph(T(
                            "Вращает готовый кадр как плоскость в 3D с перспективой. X — наклон вверх/вниз, Y — влево/вправо, Z — поворот в плоскости. Свободные области прозрачны.",
                            "Rotates the finished frame as a plane in 3D with perspective. X tilts up/down, Y turns left/right, Z rotates in the image plane. Empty areas stay transparent."
                        )));
                AxisGroup("Масштаб, %", "Scale, %",
                    Axis("X", effect.TransformScaleX, 10, 400, (e, v) => e with { TransformScaleX = v }),
                    Axis("Y", effect.TransformScaleY, 10, 400, (e, v) => e with { TransformScaleY = v }));
                AxisGroup("Положение, %", "Position, %",
                    Axis("X", effect.TransformX, -100, 100, (e, v) => e with { TransformX = v }),
                    Axis("Y", effect.TransformY, -100, 100, (e, v) => e with { TransformY = v }),
                    Axis("Z", effect.TransformZ, -50, 300, (e, v) => e with { TransformZ = v }));
                AxisGroup("Вращение, °", "Rotation, °",
                    Axis("X", effect.TransformRotationX, -180, 180, (e, v) => e with { TransformRotationX = v }),
                    Axis("Y", effect.TransformRotationY, -180, 180, (e, v) => e with { TransformRotationY = v }),
                    Axis("Z", effect.TransformRotation, -180, 180, (e, v) => e with { TransformRotation = v }));
                controls.Add(Paragraph(T("Отрицательная глубина приближает кадр, положительная — отдаляет. Повороты применяются в порядке X → Y → Z.", "Negative depth brings the frame closer; positive depth moves it away. Rotation order is X → Y → Z.")));
                controls.Add(Toggle(T("Отразить по горизонтали", "Flip horizontally"), effect.TransformFlipX, v => edit(e => e with { TransformFlipX = v })));
                controls.Add(Toggle(T("Отразить по вертикали", "Flip vertically"), effect.TransformFlipY, v => edit(e => e with { TransformFlipY = v })));
                Strength();
                controls.Add(Btn(
                        T("Сбросить трансформацию", "Reset transform"),
                        () =>
                        {
                            edit(e => EffectOptions.Create("transform") with { Enabled = e.Enabled });
                            BuildPage();
                        }
                    ));
                break;
            case "mask":
                controls.Clear();
                controls.Add(Choice(
                        T("Форма", "Shape"),
                        ["circle", "square", "rounded", "star", "image", "triangle", "diamond", "hexagon"],
                        effect.MaskShape,
                        v =>
                        {
                            edit(e => e with { MaskShape = v });
                            BuildPage();
                        },
                        [T("Круг", "Circle"), T("Квадрат", "Square"), T("Скруглённый квадрат", "Rounded square"), T("Звезда", "Star"), T("Изображение", "Image"), T("Треугольник", "Triangle"), T("Ромб", "Diamond"), T("Шестиугольник", "Hexagon")]
                    ));
                if (effect.MaskShape == "rounded")
                    R("Скругление углов, %", "Corner rounding, %", effect.MaskCornerRadius * 100, 0, 100, 1, (e, v) => e with { MaskCornerRadius = v / 100 });
                if (effect.MaskShape == "image")
                {
                    var media = new WrapPanel();
                    media.Children.Add(Btn(
                            T("Выбрать маску…", "Choose mask…"),
                            () =>
                            {
                                var dialog = new Microsoft.Win32.OpenFileDialog
                                {
                                    Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp"
                                };
                                if (dialog.ShowDialog() == true)
                                {
                                    edit(e => e with { MaskImage = dialog.FileName });
                                    BuildPage();
                                }
                            }
                        ));
                    media.Children.Add(Btn(
                            T("Убрать", "Clear"),
                            () =>
                            {
                                edit(e => e with { MaskImage = "" });
                                BuildPage();
                            }
                        ));
                    controls.Add(media);
                    controls.Add(Paragraph(System.IO.Path.GetFileName(effect.MaskImage)));
                    controls.Add(Choice(
                            T("Канал маски", "Mask channel"),
                            ["auto", "alpha", "brightness"],
                            effect.MaskChannel,
                            v => edit(e => e with { MaskChannel = v }),
                            [T("Автоматически", "Automatic"), T("Прозрачность", "Alpha"), T("Яркость", "Brightness")]
                        ));
                }

                R("Масштаб, %", "Scale, %", effect.MaskScale * 100, 5, 200, 1, (e, v) => e with { MaskScale = v / 100 });
                R("Сдвиг X, %", "Offset X, %", effect.MaskX * 100, -100, 100, 1, (e, v) => e with { MaskX = v / 100 });
                R("Сдвиг Y, %", "Offset Y, %", effect.MaskY * 100, -100, 100, 1, (e, v) => e with { MaskY = v / 100 });
                R("Поворот, °", "Rotation, °", effect.MaskRotation, -180, 180, 1, (e, v) => e with { MaskRotation = v });
                R("Мягкость края, пкс", "Feather, px", effect.MaskFeather, 0, 40, 1, (e, v) => e with { MaskFeather = v });
                controls.Add(Toggle(T("Инвертировать", "Invert"), effect.MaskInvert, v => edit(e => e with { MaskInvert = v })));
                break;
            case "aura":
                controls.Clear();
                controls.Add(Paragraph(T("Сияние вокруг человека", "Glow around the person")));
                var aura = Btn(
                    T("Цвет ауры: ", "Aura color: ") + effect.AuraColor,
                    () =>
                    {
                        var picker = ColorDialog(effect.AuraColor, v => edit(e => e with { AuraColor = v }));
                        if (picker.ShowDialog() == true)
                            BuildPage();
                    }
                );
                controls.Add(aura);
                R("Размер, пкс", "Size, px", effect.AuraRadius, 1, 160, 1, (e, v) => e with { AuraRadius = v });
                Strength();
                R("Частота пульсации, Гц", "Pulse frequency, Hz", effect.AuraPulseSpeed, 0, 4, .1, (e, v) => e with { AuraPulseSpeed = v });
                R("Сила пульсации, %", "Pulse amount, %", effect.AuraPulseAmount, 0, 100, 1, (e, v) => e with { AuraPulseAmount = v });
                break;
            case "outline":
                R("Толщина, пкс", "Width, px", effect.OutlineWidth, .5, 32, .5, (e, v) => e with { OutlineWidth = v });
                R("Чувствительность, %", "Sensitivity, %", effect.OutlineSensitivity, 0, 100, 1, (e, v) => e with { OutlineSensitivity = v });
                R("Мягкость, %", "Softness, %", effect.OutlineSoftness, 1, 100, 1, (e, v) => e with { OutlineSoftness = v });
                var ink = Btn(
                    "",
                    () =>
                    {
                        var picker = ColorDialog(effect.OutlineColor, value => edit(e => e with { OutlineColor = value }));
                        if (picker.ShowDialog() == true)
                            BuildPage();
                    }
                );
                var swatch = new StackPanel
                {
                    Orientation = Orientation.Horizontal
                };
                swatch.Children.Add(new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 10, 0), Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(effect.OutlineColor)) });
                swatch.Children.Add(new TextBlock { Text = T("Цвет контура: ", "Outline color: ") + effect.OutlineColor, VerticalAlignment = VerticalAlignment.Center });
                ink.Content = swatch;
                System.Windows.Automation.AutomationProperties.SetName(ink, T("Выбрать цвет контура", "Choose outline color"));
                controls.Add(ink);
                Strength();
                break;
            case "cartoon":
                R("Сглаживание деталей, %", "Detail smoothing, %", effect.CartoonSmoothness, 0, 100, 1, (e, v) => e with { CartoonSmoothness = v });
                R("Радиус сглаживания, пкс", "Smoothing radius, px", effect.CartoonRadius, 1, 8, .5, (e, v) => e with { CartoonRadius = v });
                R("Уровней тона", "Tone levels", effect.ColorLevels, 2, 32, 1, (e, v) => e with { ColorLevels = (int)v });
                Strength();
                break;
            case "stained_glass":
                R("Размер фрагментов, пкс", "Pane size, px", effect.GlassCellSize, 8, 100, 1, (e, v) => e with { GlassCellSize = (int)v });
                R("Толщина переплёта, пкс", "Lead width, px", effect.GlassLeadWidth, .25, 6, .25, (e, v) => e with { GlassLeadWidth = v });
                R("Насыщенность, %", "Saturation, %", effect.GlassSaturation, 0, 200, 1, (e, v) => e with { GlassSaturation = v });
                R("Уровней цвета", "Color levels", effect.GlassColorLevels, 2, 32, 1, (e, v) => e with { GlassColorLevels = (int)v });
                controls.Add(Btn(T("Цвет переплёта: ", "Lead color: ") + effect.GlassLeadColor, () =>
                {
                    var picker = ColorDialog(effect.GlassLeadColor, v => edit(e => e with { GlassLeadColor = v }));
                    if (picker.ShowDialog() == true) BuildPage();
                }));
                Strength();
                break;
            case "ascii":
                controls.Add(Toggle(T("Цветные символы", "Colored characters"), effect.AsciiColor, v => edit(e => e with { AsciiColor = v })));
                controls.Add(Toggle(T("Светлый фон", "Light background"), effect.AsciiLightBackground, v => edit(e => e with { AsciiLightBackground = v })));
                R("Высота символов, пкс", "Character height, px", effect.AsciiCellSize, 8, 48, 1, (e, v) => e with { AsciiCellSize = (int)v });
                R("Контраст, %", "Contrast, %", effect.AsciiContrast, 0, 100, 1, (e, v) => e with { AsciiContrast = v });
                Strength();
                controls.Add(Paragraph(T("Изображение складывается из символов .:-=+*#%@. Фон эффекта сохраняет исходную прозрачность.", "Builds the image from .:-=+*#%@ characters. The effect background preserves the original transparency.")));
                break;
            case "pencil":
                controls.Add(Toggle(T("Цветные карандаши", "Colored pencils"), effect.PencilColor, v => edit(e => e with { PencilColor = v })));
                R("Толщина штриха, пкс", "Stroke width, px", effect.PencilWidth, .5, 4, .25, (e, v) => e with { PencilWidth = v });
                R("Детализация, %", "Detail, %", effect.PencilDetail, 0, 100, 1, (e, v) => e with { PencilDetail = v });
                R("Контраст, %", "Contrast, %", effect.PencilContrast, 0, 100, 1, (e, v) => e with { PencilContrast = v });
                R("Штриховка и текстура, %", "Hatching and texture, %", effect.PencilTexture, 0, 100, 1, (e, v) => e with { PencilTexture = v });
                Strength();
                break;
            case "vhs":
                Strength();
                R("Сдвиг строк, пкс", "Line shift, px", effect.VhsShift, 0, 80, 1, (e, v) => e with { VhsShift = v });
                R("Высота полосы, пкс", "Band height, px", effect.VhsBandHeight, 1, 40, 1, (e, v) => e with { VhsBandHeight = v });
                R("Скорость", "Speed", effect.VhsSpeed, 0, 5, .1, (e, v) => e with { VhsSpeed = v });
                break;
            case "film_grain":
                Strength();
                R("Размер зерна, пкс", "Grain size, px", effect.GrainSize, 1, 8, 1, (e, v) => e with { GrainSize = v });
                R("Скорость движения, пкс/с", "Drift speed, px/s", effect.GrainSpeed, 0, 300, 1, (e, v) => e with { GrainSpeed = v });
                R("Направление, °", "Direction, °", effect.GrainDirection, 0, 360, 1, (e, v) => e with { GrainDirection = v });
                R("Обновление рисунка, Гц", "Pattern refresh, Hz", effect.GrainEvolution, 0, 60, 1, (e, v) => e with { GrainEvolution = v });
                controls.Add(Paragraph(T(
                            "0° — вправо, 90° — вниз. Нулевое обновление сохраняет рисунок зерна.",
                            "0° is right, 90° is down. Zero refresh preserves the grain pattern."
                        )));
                break;
            case "posterize":
                R("Уровней на канал", "Levels per channel", effect.ColorLevels, 2, 32, 1, (e, v) => e with { ColorLevels = (int)v });
                Strength();
                break;
            case "pixelate":
                R("Размер блока, пкс", "Block size, px", effect.PixelSize, 2, 100, 1, (e, v) => e with { PixelSize = (int)v });
                break;
            case "color_adjust":
                R("Гамма", "Gamma", effect.Gamma, .1, 3, .05, (e, v) => e with { Gamma = v });
                R("Контраст, %", "Contrast, %", effect.Contrast, -100, 100, 1, (e, v) => e with { Contrast = v });
                R("Яркость, %", "Brightness, %", effect.Brightness, -100, 100, 1, (e, v) => e with { Brightness = v });
                R("Оттенок, °", "Hue, °", effect.Hue, -180, 180, 1, (e, v) => e with { Hue = v });
                break;
            case "monochrome":
            case "sepia":
                Strength();
                break;
            case "vignette":
                Strength();
                R("Размер светлой области, %", "Clear area size, %", effect.VignetteRadius * 100, 0, 140, 1, (e, v) => e with { VignetteRadius = v / 100 });
                R("Растушёвка, %", "Feathering, %", effect.VignetteSoftness * 100, 1, 140, 1, (e, v) => e with { VignetteSoftness = v / 100 });
                break;
            case "letterbox":
                controls.Clear();
                R("Высота каждой полосы, %", "Height of each bar, %", effect.BarHeight, 0, 45, .5, (e, v) => e with { BarHeight = v });
                break;
            case "selective_color":
                var color = Btn(
                    "",
                    () =>
                    {
                        var picker = ColorDialog(effect.KeyColor, value => edit(e => e with { KeyColor = value }));
                        if (picker.ShowDialog() == true)
                            BuildPage();
                    }
                );
                var label = new StackPanel
                {
                    Orientation = Orientation.Horizontal
                };
                label.Children.Add(new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 10, 0), Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(effect.KeyColor)) });
                label.Children.Add(new TextBlock { Text = T("Сохраняемый цвет: ", "Preserved color: ") + effect.KeyColor, VerticalAlignment = VerticalAlignment.Center });
                color.Content = label;
                System.Windows.Automation.AutomationProperties.SetName(color, T("Выбрать сохраняемый цвет", "Choose preserved color"));
                controls.Add(color);
                R("Допуск оттенка, °", "Hue tolerance, °", effect.ColorTolerance, 0, 180, 1, (e, v) => e with { ColorTolerance = v });
                R("Мягкость перехода, °", "Hue feathering, °", effect.ColorSoftness, .1, 90, .5, (e, v) => e with { ColorSoftness = v });
                R("Минимальная насыщенность, %", "Minimum saturation, %", effect.MinSaturation, 0, 100, 1, (e, v) => e with { MinSaturation = v });
                Strength();
                break;
        }
    }
}
