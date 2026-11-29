using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace ApexCamera;

public sealed partial class MainWindow
{
    async Task CropEditorSmoke(Func<FrameworkElement, string, Task> capture)
    {
        var original = pipeline.Settings;
        const int width = 1280, height = 720;
        var pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int i = (y * width + x) * 4;
                pixels[i] = (byte)(40 + x * 80 / width);
                pixels[i + 1] = (byte)(70 + y * 100 / height);
                pixels[i + 2] = (byte)(80 + x * 100 / width);
                pixels[i + 3] = 255;
            }

        var frame = new RawFrame(1, Clock.Ms, DateTimeOffset.UtcNow, width, height, pixels);
        IEnumerable<FrameworkElement> Elements(DependencyObject node)
        {
            if (node is FrameworkElement e)
                yield return e;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                foreach (var child in Elements(VisualTreeHelper.GetChild(node, i)))
                    yield return child;
        }

        try
        {
            foreach (var theme in new[] {
                "light",
                "dark"
            }

            )
                foreach (bool source in new[] {
                    true,
                    false
                }

                )
                    foreach (bool accept in new[] {
                        false,
                        true
                    }

                    )
                        foreach (bool unchanged in source && accept ? new[] {
                            false,
                            true
                        } : new[] {
                            false
                        }

                        )
                        {
                            pipeline.Update(original with
                            {
                                Ui = original.Ui with
                                {
                                    Theme = theme
                                },
                                SourceCrop = unchanged ? new(160, 90, 480, 270, KeepOutputSize: true, OutputResolution: "auto") : new(),
                                Image = new()
                            });
                            BuildShell();
                            var before = pipeline.Settings;
                            Exception? failure = null;
                            int notices = 0;
                            var edit = Dispatcher.BeginInvoke(
                                DispatcherPriority.ApplicationIdle,
                                async () =>
                                {
                                    Window? dialog = null;
                                    try
                                    {
                                        await Task.Delay(250);
                                        dialog = OwnedWindows.OfType<Window>().Single(w => Elements(w).OfType<CropEditorSurface>().Any());
                                        var editor = Elements(dialog).OfType<CropEditorSurface>().Single();
                                        for (int i = 0; i < 40 && editor.Frame == null; i++)
                                            await Task.Delay(50);
                                        if (editor.Frame == null)
                                            throw new InvalidOperationException("Editor did not receive the source frame");
                                        if (Elements(dialog).Any(e => e.Name == "SourceFormatWarning"))
                                            throw new InvalidOperationException("Format-change notices must not be inline");
                                        editor.Selection = new Rect(.125, .125, .5, .5);
                                        editor.InvalidateVisual();
                                        if (pipeline.Settings != before)
                                            throw new InvalidOperationException("Draft crop changed the live settings");
                                        var left = Elements(dialog).OfType<TextBox>().Single(b => b.Name == (source ? "EditorLeft" : "EditorZoom"));
                                        if (left.Text != (source ? "160" : "2"))
                                            throw new InvalidOperationException("Editor numeric fields did not follow the handles");
                                        var applyButton = Elements(dialog).OfType<Button>().Single(b => b.Content as string == T("Применить", "Apply"));
                                        left.Text = "invalid";
                                        if (applyButton.IsEnabled)
                                            throw new InvalidOperationException("Invalid numeric geometry can be applied");
                                        left.Text = source ? "160" : "2";
                                        Elements(dialog).OfType<Button>().Single(b => b.Name == "ResetEditor").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                                        if (editor.Selection != new Rect(0, 0, 1, 1) || pipeline.Settings != before)
                                            throw new InvalidOperationException("Reset must change only the draft");
                                        editor.Selection = new Rect(.125, .125, .5, .5);
                                        var cancelButton = Elements(dialog).OfType<Button>().Single(b => b.Content as string == T("Отмена", "Cancel"));
                                        dialog.UpdateLayout();
                                        if (applyButton.TranslatePoint(new Point(), dialog).X - (cancelButton.TranslatePoint(new Point(), dialog).X + cancelButton.ActualWidth) < 11)
                                            throw new InvalidOperationException("Editor footer actions have insufficient spacing");
                                        if (source)
                                        {
                                            var magnet = Elements(dialog).OfType<CheckBox>().Single(c => c.Name == "EditorMagnetic");
                                            if (magnet.IsChecked == true || editor.Magnetic)
                                                throw new InvalidOperationException("Magnetic must be off by default");
                                            magnet.IsChecked = true;
                                            if (!editor.Magnetic)
                                                throw new InvalidOperationException("Magnetic toggle did not enable snapping");
                                            magnet.IsChecked = false;
                                            if (editor.Magnetic)
                                                throw new InvalidOperationException("Magnetic toggle did not disable snapping");
                                            var outputChoice = Elements(dialog).OfType<ComboBox>().Single(b => b.Name == "EditorOutputSize");
                                            var warning = Elements(dialog).Single(e => e.Name == "SourcePortraitWarning");
                                            editor.Selection = new Rect(.1, .1, .2, .6);
                                            outputChoice.SelectedIndex = 1;
                                            if (warning.Visibility != Visibility.Visible)
                                                throw new InvalidOperationException("Exact portrait crops need a warning");
                                            await capture(dialog, "source-portrait-warning-" + theme);
                                            outputChoice.SelectedIndex = 0;
                                            if (warning.Visibility != Visibility.Collapsed)
                                                throw new InvalidOperationException("Automatic output must not show a portrait warning");
                                            editor.Selection = new Rect(.125, .125, .5, .5);
                                        }

                                        await capture(
                                                dialog,
                                                (source ? "source-crop-editor" : "framing-editor") + (accept ? "-apply" : "-cancel") + "-" + theme + (unchanged ? "-unchanged" : "")
                                            );
                                        var apply = Elements(dialog).OfType<Button>().Single(b => b.Content as string == T("Применить", "Apply"));
                                        if (!apply.IsEnabled)
                                            throw new InvalidOperationException("Editor Apply stayed disabled");
                                        if (accept)
                                        {
                                            if (source && !unchanged)
                                                _ = Dispatcher.BeginInvoke(
                                                        DispatcherPriority.ApplicationIdle,
                                                        async () =>
                                                        {
                                                            Window? notice = null;
                                                            try
                                                            {
                                                                await Task.Delay(100);
                                                                notice = OwnedWindows.OfType<Window>().Single(w => w.Name == "SourceSizeNotice");
                                                                notices++;
                                                                await capture(notice, "source-size-notice-" + theme);
                                                                ((Button)Elements(notice).Single(e => e.Name == "AcceptSourceSizeNotice")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                                                            }
                                                            catch (Exception e)
                                                            {
                                                                failure = e;
                                                                notice?.Close();
                                                            }
                                                        }
                                                    );
                                            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                                        }
                                        else
                                            dialog.DialogResult = false;
                                    }
                                    catch (Exception e)
                                    {
                                        failure = e;
                                        dialog?.Close();
                                    }
                                }
                            );
                            OpenCropEditor(source, frame);
                            await edit.Task;
                            if (failure != null)
                                throw failure;
                            if (!accept && pipeline.Settings != before)
                                throw new InvalidOperationException("Cancel changed saved geometry");
                            if (accept && (source ? pipeline.Settings.SourceCrop.Left != 160 || pipeline.Settings.SourceCrop.Top != 90 || pipeline.Settings.SourceCrop.Right != 480 || pipeline.Settings.SourceCrop.Bottom != 270 : Math.Abs(pipeline.Settings.Image.Zoom - 2) > .001 || Math.Abs(pipeline.Settings.Image.CropX + .5) > .001 || Math.Abs(pipeline.Settings.Image.CropY + .5) > .001))
                                throw new InvalidOperationException("Editor selection did not map back to source geometry");
                            if (notices != (source && accept && !unchanged ? 1 : 0))
                                throw new InvalidOperationException("Source size notices must match actual dimension changes only");
                            if (pipeline.CropEditorActive)
                                throw new InvalidOperationException("Editor left source-frame retention enabled");
                        }

            foreach (var state in new[] {
                "single",
                "multiple",
                "stopped"
            }

            )
            {
                var targets = state == "stopped" ? new[] {
                    new ObsTarget
                    {
                        Executable = "C:/OBS/bin/64bit/obs64.exe",
                        ConfigRoot = "fixture"
                    }
                } : Enumerable.Range(1, state == "single" ? 1 : 2)
                    .Select(i => new ObsTarget { ProcessId = 100 + i, Executable = "C:/OBS/bin/64bit/obs64.exe", ConfigRoot = "fixture", WindowTitle = "OBS Studio · " + (i == 1 ? "Основной эфир" : "Запись") })
                    .ToArray();
                if (state == "stopped")
                {
                    ObsTarget? ready = null;
                    var launchDialog = ObsLaunchDialog(
                        targets,
                        t => ready = t,
                        fixtureStart: async token =>
                        {
                            await Task.Delay(250, token);
                            return new ObsTarget
                            {
                                ProcessId = 103,
                                Executable = targets[0].Executable,
                                ConfigRoot = "fixture",
                                WindowTitle = "OBS Studio · Запущена"
                            };
                        }
                    );
                    launchDialog.Show();
                    await capture(launchDialog, "obs-launch-step");
                    if (Elements(launchDialog).Any(e => e.Name == "ObsDestinationScene"))
                        throw new InvalidOperationException("The launch step must not show import controls");
                    ((Button)Elements(launchDialog).Single(e => e.Name == "LaunchObs")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await capture(launchDialog, "obs-launch-waiting");
                    for (int i = 0; i < 30 && ready == null; i++)
                        await Task.Delay(50);
                    if (ready == null || launchDialog.IsVisible)
                        throw new InvalidOperationException("Ready OBS did not finish the separate launch step");
                    targets = [ready];
                }

                var obs = ObsSetupDialog(true, targets, preferredPid: targets[0].ProcessId);
                obs.Show();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                var chooser = Elements(obs).OfType<ComboBox>().Single(b => b.Name == "ObsTarget");
                if (chooser.Items.Count != targets.Length)
                    throw new InvalidOperationException("OBS instance choices are missing");
                if (state == "multiple")
                {
                    chooser.SelectedIndex = 1;
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                }

                var scenes = Elements(obs).OfType<ComboBox>().Single(b => b.Name == "ObsDestinationScene");
                if (scenes.Items.Count != 3 || scenes.SelectedIndex != 0)
                    throw new InvalidOperationException("OBS scenes must select the first available scene");
                if (((Button)Elements(obs).Single(e => e.Name == "ObsSetupAction")).Content as string != T("Добавить источник", "Add source"))
                    throw new InvalidOperationException("The import button must retain its single purpose");
                await capture(obs, "obs-setup-" + state);
                obs.Close();
            }

            foreach (bool added in new[] {
                true,
                false
            }

            )
            {
                int imports = 0;
                var target = new ObsTarget
                {
                    ProcessId = 103,
                    ConfigRoot = "fixture",
                    WindowTitle = "OBS · Test"
                };
                var obs = ObsSetupDialog(
                    true,
                    [target],
                    fixtureImport: () =>
                    {
                        imports++;
                        return Task.FromResult(new ObsSetupResult("APEX CameraD", added));
                    }
                );
                obs.Show();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                var add = Elements(obs).OfType<Button>().Single(b => b.Name == "ObsSetupAction");
                add.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                add.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (obs.IsVisible || imports != 1 || obsSuccessNotice?.Visibility != Visibility.Visible || obsSuccessText?.Text.Contains(T(added ? "добавлен" : "обновлён", added ? "added" : "updated")) != true)
                    throw new InvalidOperationException("Successful OBS import must close the dialog and show one accurate confirmation");
                await capture(this, added ? "obs-source-added" : "obs-source-updated");
                obsSuccessMessage = null;
                UpdateObsSuccessNotice();
            }
        }
        finally
        {
            pipeline.Update(original);
            BuildShell();
        }
    }
}
