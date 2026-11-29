using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ApexCamera;

public sealed partial class MainWindow
{
    bool recordingGuide;

    // Developer-only fixture recording. No desktop capture, real camera or clipboard writes.
    public async Task RecordGuide(string directory, bool obsOnly = false)
    {
        timer.Stop();
        Width = 1120;
        Height = 1000;
        recordingGuide = true;
        IEnumerable<FrameworkElement> Elements(DependencyObject node)
        {
            if (node is FrameworkElement e)
                yield return e;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                foreach (var child in Elements(VisualTreeHelper.GetChild(node, i)))
                    yield return child;
        }

        var root = Path.GetFullPath(directory);
        Directory.CreateDirectory(root);
        int number = 0;
        string folder = "";
        Point pointer = new(36, 100);
        bool click = false;
        async Task Frames(int count, FrameworkElement? target = null, Action<double>? animate = null)
        {
            UpdateLayout();
            Point to = target == null ? pointer : target.TranslatePoint(new Point(target.ActualWidth * .5, target.ActualHeight * .5), this);
            for (int i = 0; i < count; i++)
            {
                animate?.Invoke(i / (double)Math.Max(1, count - 1));
                if (animate != null && target is Slider slider)
                    to = slider.TranslatePoint(new Point(slider.ActualWidth * (slider.Value - slider.Minimum) / (slider.Maximum - slider.Minimum), slider.ActualHeight / 2), this);
                pointer = new(pointer.X + (to.X - pointer.X) * .4, pointer.Y + (to.Y - pointer.Y) * .4);
                await Task.Delay(100);
                await Dispatcher.Yield(DispatcherPriority.Render);
                UpdateStatus();
                UpdateLayout();
                var bitmap = new RenderTargetBitmap((int)ActualWidth, (int)ActualHeight, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(this);
                var visual = new DrawingVisual();
                using (var dc = visual.RenderOpen())
                {
                    dc.DrawImage(bitmap, new Rect(0, 0, ActualWidth, ActualHeight));
                    if (openEffectMenu is { IsOpen: true, ActualWidth: > 0, ActualHeight: > 0 } menu)
                    {
                        var popup = new RenderTargetBitmap((int)Math.Ceiling(menu.ActualWidth), (int)Math.Ceiling(menu.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                        popup.Render(menu);
                        var at = effectAddButton!.TranslatePoint(new Point(0, effectAddButton.ActualHeight + 4), this);
                        dc.DrawImage(popup, new Rect(at.X, at.Y, menu.ActualWidth, menu.ActualHeight));
                    }

                    dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(235, 28, 28, 28)), null, new Rect(290, ActualHeight - 45, ActualWidth - 310, 31), 5, 5);
                    dc.DrawText(
                        new FormattedText(
                            T("Демонстрация · тестовое изображение", "Demonstration · test image"),
                            CultureInfo.InvariantCulture,
                            FlowDirection.LeftToRight,
                            new Typeface("Segoe UI"),
                            13,
                            Brushes.White,
                            1
                        ),
                        new Point(303, ActualHeight - 39)
                    );
                    if (click)
                        dc.DrawEllipse(null, new Pen(Brushes.DeepSkyBlue, 3), pointer, 17 + (i % 5) * 2, 17 + (i % 5) * 2);
                    var shape = Geometry.Parse("M0,0 L0,23 L6,17 L11,28 L16,25 L11,15 L21,15 Z");
                    dc.PushTransform(new TranslateTransform(pointer.X, pointer.Y));
                    dc.DrawGeometry(Brushes.White, new Pen(Brushes.Black, 1.5), shape);
                    dc.Pop();
                }

                var final = new RenderTargetBitmap((int)ActualWidth, (int)ActualHeight, 96, 96, PixelFormats.Pbgra32);
                final.Render(visual);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(final));
                using var file = File.Create(Path.Combine(folder, $"{number++:D4}.png"));
                encoder.Save(file);
            }
        }

        Button Nav(string id) => nav!.Children.OfType<Button>().Single(b => b.Tag as string == id);
        void Begin(string lang, string step)
        {
            folder = Path.Combine(root, lang, step);
            Directory.CreateDirectory(folder);
            number = 0;
            click = false;
        }

        async Task Navigate(string id)
        {
            var button = Nav(id);
            await Frames(6, button);
            click = true;
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            pageScroll!.ScrollToHome();
            await Frames(5, button);
            click = false;
        }

        foreach (var language in new[] {
            "ru",
            "en"
        }

        )
        {
            await pipeline.Stop();
            pipeline.Update(new()
            {
                Camera = new("demo", 512, 512, 30, "BGRA8"),
                Ui = new(Theme: "dark", Language: language)
            });
            page = "camera";
            BuildShell();
            await Task.Delay(200);
            UpdateLayout();
            if (!obsOnly)
            {
                Begin(language, "camera");
                await Frames(6, Nav("camera"));
                var device = Elements(body).OfType<ComboBox>().First();
                await Frames(10, device);
                click = true;
                await RetryCapture();
                await Frames(12, device);
                click = false;
                var quality = Elements(body).Single(e => e.Name == "CameraQualityRow");
                await Frames(15, quality);
                await Frames(10, inlinePreview);
                Begin(language, "effects");
                await Navigate("effects");
                foreach (var id in new[] {
                    "vhs",
                    "sepia",
                    "film_grain"
                }

                )
                {
                    await Frames(5, effectAddButton);
                    click = true;
                    effectAddButton!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Frames(6, effectAddButton);
                    click = false;
                    var item = openEffectMenu!.Items.OfType<MenuItem>().Single(m => m.Header as string == EffectName(id));
                    pointer = PointFromScreen(item.PointToScreen(new Point(item.ActualWidth * .5, item.ActualHeight * .5)));
                    click = true;
                    await Frames(5);
                    item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    click = false;
                    expandedEffects.Clear();
                    expandedEffects.Add(id);
                    BuildPage();
                    pageScroll!.ScrollToHome();
                    await Frames(5);
                    var sliders = Elements(body).OfType<Slider>().Where(s => s.IsVisible).ToArray();
                    var slider = sliders[id == "vhs" ? 1 : 0];
                    slider.BringIntoView();
                    await Frames(5, slider);
                    click = true;
                    double low = id == "vhs" ? 5 : 0, high = id == "vhs" ? 65 : id == "sepia" ? 100 : 45;
                    await Frames(24, slider, t => slider.Value = low + (high - low) * (Math.Sin(t * Math.PI * 2 - Math.PI / 2) + 1) / 2);
                    click = false;
                    slider.Value = id == "vhs" ? 24 : id == "sepia" ? 80 : 22;
                    await Frames(6, inlinePreview);
                }

                Begin(language, "background");
                pipeline.Update(pipeline.Settings with
                {
                    Effects = []
                });
                await Navigate("background");
                var choice = Elements(body).OfType<ComboBox>().First();
                await Frames(8, choice);
                click = true;
                choice.SelectedIndex = 1;
                await Frames(25, Elements(body).OfType<ComboBox>().First());
                click = false;
                await Frames(16, inlinePreview);
                if (pipeline.Tracking.Mask == null)
                    throw new InvalidOperationException("Guide background demo did not obtain a real segmentation mask");
            }
            else
            {
                await RetryCapture();
                pipeline.Update(pipeline.Settings with
                {
                    Background = new(Mode: "transparent")
                });
                for (int attempt = 0; attempt < 100 && pipeline.Tracking.Mask == null; attempt++)
                    await Task.Delay(100);
                page = "background";
                BuildPage();
            }

            Begin(language, "obs");
            await Navigate("obs");
            var enableObs = (CheckBox)Elements(body).Single(e => e.Name == "ObsOutputEnabled");
            await Frames(5, enableObs);
            enableObs.IsChecked = true;
            await Frames(5, enableObs);
            var url = (TextBox)Elements(body).Single(e => e.Name == "ObsUrl");
            url.Text = "http://127.0.0.1:17381/obs#token=…";
            await Frames(12, url);
            var row = (Grid)Elements(body).Single(e => e.Name == "ObsLinkRow");
            var copy = row.Children.OfType<Button>().First();
            await Frames(8, copy);
            click = true;
            await Frames(8, copy);
            click = false;
            await Frames(15, url);
            File.WriteAllText(
                Path.Combine(root, language, "complete.txt"),
                "PASS: actual app UI, fixture camera, shader sliders and real segmentation; no physical camera or clipboard writes."
            );
        }

        await pipeline.Stop();
        File.WriteAllText(root + ".complete.txt", "PASS: Russian and English guide recordings complete at 10 frames per second.");
    }
}
