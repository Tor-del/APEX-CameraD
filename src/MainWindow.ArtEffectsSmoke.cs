using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ApexCamera;

public sealed partial class MainWindow
{
    public async Task ArtEffectsUiSmoke(string output)
    {
        if (!smokeMode) throw new InvalidOperationException("Requires isolated smoke profile.");
        async Task Capture(FrameworkElement element, string name)
        {
            await Task.Delay(100);
            element.UpdateLayout();
            var bitmap = new RenderTargetBitmap((int)element.ActualWidth, (int)element.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(element);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(output + "." + name + ".png");
            encoder.Save(file);
        }
        IEnumerable<FrameworkElement> Elements(DependencyObject node)
        {
            if (node is FrameworkElement element) yield return element;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                foreach (var child in Elements(VisualTreeHelper.GetChild(node, i))) yield return child;
        }
        await OutputGeometrySmoke(Capture);
        var original = pipeline.Settings;
        try
        {
            foreach (string language in new[] { "ru", "en" })
                foreach (bool away in new[] { false, true })
                {
                    var effect = EffectOptions.Create("pencil");
                    pipeline.Update(WithEffectItems(original with { Ui = original.Ui with { Language = language }, Obs = original.Obs with { AwayEnabled = away } }, away, [effect]));
                    expandedEffects.Add(away ? "away:pencil" : "pencil");
                    page = away ? "presence" : "effects";
                    BuildShell();
                    UpdateLayout();
                    var names = new[]
                    {
                        T("Толщина штриха, пкс", "Stroke width, px"), T("Детализация, %", "Detail, %"),
                        T("Контраст, %", "Contrast, %"), T("Штриховка и текстура, %", "Hatching and texture, %"), T("Интенсивность, %", "Intensity, %")
                    };
                    {
                        var sliders = Elements(body).OfType<Slider>().Where(s => names.Contains(System.Windows.Automation.AutomationProperties.GetName(s))).ToArray();
                        if (sliders.Length != 5) throw new InvalidOperationException("Pencil controls incomplete.");
                        sliders[0].Value = 2.5;
                        sliders[1].Value = 80;
                        sliders[2].Value = 60;
                        sliders[3].Value = 75;
                        sliders[4].Value = 70;
                        var colored = Elements(body).OfType<CheckBox>().Single(b => b.Content as string == T("Цветные карандаши", "Colored pencils"));
                        colored.IsChecked = true;
                        if (EffectItems(away).Single() is not { PencilWidth: 2.5f, PencilDetail: 80, PencilContrast: 60, PencilTexture: 75, Intensity: 70, PencilColor: true })
                            throw new InvalidOperationException("Pencil controls do not update saved settings.");
                    }
                    pageScroll!.ScrollToEnd();
                    await Capture(this, "pencil-" + (away ? "away-" : "") + language);
                }
            foreach (string language in new[] { "ru", "en" })
            {
                foreach (bool away in new[] { false, true })
                    foreach (string id in new[] { "stained_glass", "ascii" })
                    {
                        pipeline.Update(WithEffectItems(original with { Ui = original.Ui with { Language = language }, Obs = original.Obs with { AwayEnabled = away } }, away, [EffectOptions.Create(id)]));
                        expandedEffects.Add((away ? "away:" : "") + id);
                        page = away ? "presence" : "effects";
                        BuildShell();
                        UpdateLayout();
                        Slider Find(string name) => Elements(body).OfType<Slider>().Single(s => System.Windows.Automation.AutomationProperties.GetName(s) == name);
                        if (id == "stained_glass")
                        {
                            Find(T("Размер фрагментов, пкс", "Pane size, px")).Value = 32;
                            Find(T("Толщина переплёта, пкс", "Lead width, px")).Value = 3;
                            Find(T("Насыщенность, %", "Saturation, %")).Value = 150;
                            Find(T("Уровней цвета", "Color levels")).Value = 12;
                            Find(T("Интенсивность, %", "Intensity, %")).Value = 80;
                            if (EffectItems(away).Single() is not { GlassCellSize: 32, GlassLeadWidth: 3, GlassSaturation: 150, GlassColorLevels: 12, Intensity: 80 })
                                throw new InvalidOperationException("Stained-glass controls are not bound to their parameters.");
                        }
                        else
                        {
                            Find(T("Высота символов, пкс", "Character height, px")).Value = 16;
                            Find(T("Контраст, %", "Contrast, %")).Value = 65;
                            Find(T("Интенсивность, %", "Intensity, %")).Value = 75;
                            Elements(body).OfType<CheckBox>().Single(b => b.Content as string == T("Цветные символы", "Colored characters")).IsChecked = false;
                            Elements(body).OfType<CheckBox>().Single(b => b.Content as string == T("Светлый фон", "Light background")).IsChecked = true;
                            if (EffectItems(away).Single() is not { AsciiCellSize: 16, AsciiContrast: 65, AsciiColor: false, AsciiLightBackground: true, Intensity: 75 })
                                throw new InvalidOperationException("ASCII controls are not bound to their parameters.");
                        }
                        pageScroll!.ScrollToEnd();
                        await Capture(this, id + "-" + (away ? "away-" : "") + language);
                    }
                pipeline.Update(original with { Ui = original.Ui with { Language = language }, Obs = new(AwayEnabled: true, ReturnDelay: 2750, ReturnDuration: 900) });
                page = "presence";
                BuildShell();
                UpdateLayout();
                var returnDelay = Elements(body).OfType<Slider>().Single(s => System.Windows.Automation.AutomationProperties.GetName(s) == T("Задержка возвращения, с", "Return delay, seconds"));
                if (returnDelay.Value != 2.75) throw new InvalidOperationException("Return delay control must show seconds.");
                returnDelay.Value = 3.5;
                var absenceDelay = Elements(body).OfType<Slider>().Single(s => System.Windows.Automation.AutomationProperties.GetName(s) == T("Задержка отсутствия, с", "Absence delay, seconds"));
                absenceDelay.Value = 2.25;
                if (pipeline.Settings.Obs is not { ReturnDelay: 3500, AbsenceDelay: 2250, ReturnDuration: 900 })
                    throw new InvalidOperationException("Return/absence delays must remain independent of transition duration.");
                ComboBox Replacement() => Elements(body).OfType<ComboBox>().Single(c => System.Windows.Automation.AutomationProperties.GetName(c) == T("Что показывать", "Show instead"));
                if (Replacement().SelectedIndex != 0) throw new InvalidOperationException("Live camera must remain the default replacement.");
                Replacement().SelectedIndex = 1;
                if (pipeline.Settings.Obs.AwayMode != "last_empty_frame") throw new InvalidOperationException("Empty-frame menu selection is not bound to settings.");
                var captureInterval = Elements(body).OfType<Slider>().Single(s => System.Windows.Automation.AutomationProperties.GetName(s) == T("Интервал обновления кадра, с", "Frame update interval, seconds"));
                if (captureInterval.Value != 2) throw new InvalidOperationException("Empty-frame interval must default to two seconds.");
                captureInterval.Value = 5.25;
                if (pipeline.Settings.Obs.EmptyFrameCaptureInterval != 5250) throw new InvalidOperationException("Empty-frame interval must be stored in milliseconds.");
                store.Save(pipeline.Settings);
                if (store.Load().Obs is not { ReturnDelay: 3500, AwayMode: "last_empty_frame", EmptyFrameCaptureInterval: 5250 }) throw new InvalidOperationException("Return delay, capture interval or empty-frame menu choice was not persisted.");
                pageScroll!.ScrollToHome();
                await Capture(this, "return-delay-" + language);
                var modes = new[] { "camera", "last_empty_frame", "transparent", "color", "image", "video" };
                foreach (string mode in new[] { "color", "transparent", "image", "video", "camera", "last_empty_frame" })
                {
                    Replacement().SelectedIndex = Array.IndexOf(modes, mode);
                    UpdateLayout();
                    var matches = Elements(body).OfType<CheckBox>().Where(b => b.Name == "HoldCleanFrameUntilReturn").ToArray();
                    if (matches.Length != 0 || pipeline.Settings.Obs.AwayMode != mode)
                        throw new InvalidOperationException("Replacement menu must select each mode without showing the removed checkbox.");
                    var intervals = Elements(body).OfType<Slider>().Where(s => System.Windows.Automation.AutomationProperties.GetName(s) == T("Интервал обновления кадра, с", "Frame update interval, seconds")).ToArray();
                    if (intervals.Length != (mode == "last_empty_frame" ? 1 : 0) || pipeline.Settings.Obs.EmptyFrameCaptureInterval != 5250)
                        throw new InvalidOperationException("Capture interval must be visible only for empty-frame mode and retain its value across modes.");
                }
                pageScroll!.ScrollToHome();
                await Capture(this, "last-empty-frame-" + language);
            }
        }
        finally { pipeline.Update(original); }
        File.WriteAllText(output + ".txt", "PASS art controls, main/away groups, return-delay and last-empty-frame menu persistence, all modes and Russian/English UI.");
    }
}
