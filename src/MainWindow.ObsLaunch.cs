using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ApexCamera;

public sealed partial class MainWindow
{
    void FocusObsDialog(Window dialog)
    {
        if (!IsVisible)
            ShowWindow();
        dialog.Activate();
        bool topmost = dialog.Topmost;
        dialog.Topmost = true;
        dialog.Topmost = topmost;
        dialog.Focus();
    }

    Window ObsLaunchDialog(ObsTarget[] known, Action<ObsTarget> onReady, bool restart = false, Func<CancellationToken, Task<ObsTarget>>? fixtureStart = null)
    {
        var dialog = SimpleDialog(T(restart ? "Подготовить OBS" : "Запустить OBS", restart ? "Prepare OBS" : "Launch OBS"), out var panel);
        dialog.Name = "ObsLaunchDialog";
        dialog.Width = 600;
        panel.Children.Add(Heading(dialog.Title, 24));
        panel.Children.Add(Paragraph(T(
                    restart ? "Включим управление и запросим обычный перезапуск выбранной OBS. Эфир и запись автоматически возобновляться не будут." : "Запустим OBS и дождёмся её готовности. Затем автоматически откроется отдельное окно выбора сцены и добавления источника.",
                    restart ? "Enable control and request a normal restart of the selected OBS. Streaming and recording will not resume automatically." : "Launch OBS and wait until it is ready. A separate dialog for selecting a scene and adding the source will open automatically."
                )));
        ObsTarget? selected = known.FirstOrDefault();
        int? startedPid = null;
        bool disposed = false, busy = false;
        var identity = new TextBlock
        {
            Text = selected?.Label ?? T("OBS не найдена", "OBS not found"),
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap,
            Foreground = foreground
        };
        panel.Children.Add(identity);
        var path = Paragraph(selected?.Executable ?? T("Укажите файл obs64.exe.", "Locate obs64.exe."));
        path.FontSize = 12;
        panel.Children.Add(path);
        var browse = Btn(
            T("Указать OBS…", "Locate OBS…"),
            () =>
            {
                var file = new Microsoft.Win32.OpenFileDialog
                {
                    Filter = "OBS Studio|obs64.exe;obs32.exe"
                };
                if (file.ShowDialog(dialog) != true)
                    return;
                selected = new()
                {
                    Executable = file.FileName,
                    ConfigRoot = ObsDiscovery.RootFor(file.FileName)
                };
                startedPid = null;
                identity.Text = selected.Label;
                path.Text = file.FileName;
            }
        );
        browse.Visibility = restart ? Visibility.Collapsed : Visibility.Visible;
        browse.Margin = new Thickness(0, 0, 0, 14);
        panel.Children.Add(browse);
        var progress = new ProgressBar
        {
            IsIndeterminate = true,
            Height = 3,
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, 8, 0, 12)
        };
        panel.Children.Add(progress);
        var status = Paragraph(T("Следующий шаг — выбор сцены и добавление источника.", "Next: choose a scene and add the source."));
        status.Name = "ObsLaunchStatus";
        panel.Children.Add(status);
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0)
        };
        var cancel = Btn(T("Отмена", "Cancel"), () => dialog.Close());
        cancel.IsCancel = true;
        cancel.Margin = new Thickness(0, 0, 12, 0);
        actions.Children.Add(cancel);
        var launch = Btn(
            T(restart ? "Включить и перезапустить OBS" : "Запустить OBS", restart ? "Enable and restart OBS" : "Launch OBS"),
            () =>
            {
            }
        );
        launch.Name = "LaunchObs";
        launch.IsDefault = true;
        launch.Background = accent;
        launch.Foreground = (Brush)Resources["ApexAccentText"];
        launch.Margin = new Thickness(0);
        actions.Children.Add(launch);
        panel.Children.Add(actions);
        var lifetime = new CancellationTokenSource();
        launch.Click += async (_, _) =>
        {
            if (busy)
                return;
            if (selected == null)
            {
                status.Text = T("Укажите файл OBS перед запуском.", "Locate OBS before launching it.");
                return;
            }

            busy = true;
            obsSetupBusy = true;
            launch.IsEnabled = browse.IsEnabled = false;
            progress.Visibility = Visibility.Visible;
            try
            {
                ObsTarget ready;
                if (fixtureStart != null)
                    ready = await fixtureStart(lifetime.Token);
                else
                {
                    if (startedPid == null)
                    {
                        status.Text = T(
                            restart ? "Ожидание обычного закрытия OBS…" : "Подготовка и запуск OBS…",
                            restart ? "Waiting for OBS to close normally…" : "Preparing and launching OBS…"
                        );
                        startedPid = await Task.Run(() => ObsControlSetup.Start(selected, restart, lifetime.Token));
                    }

                    status.Text = T("OBS запускается. Ожидаем готовности списка сцен…", "OBS is starting. Waiting for its scene list…");
                    ready = await ObsLaunchMonitor.WaitForReady(
                        ct => Task.Run(
                            () => ObsDiscovery.Find()
                                .FirstOrDefault(t => t.Running && (startedPid == null || t.ProcessId == startedPid) && t.Executable.Equals(selected.Executable, StringComparison.OrdinalIgnoreCase) && t.ConfigRoot.Equals(selected.ConfigRoot, StringComparison.OrdinalIgnoreCase)),
                            ct
                        ),
                        ObsLaunchMonitor.Ready,
                        lifetime.Token
                    );
                }

                if (disposed)
                    return;
                FocusObsDialog(dialog);
                onReady(ready);
                dialog.Close();
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
            {
            }
            catch (Exception e)
            {
                if (!disposed)
                {
                    status.Text = e is TimeoutException ? T(
                        "OBS ещё не готова. Оставьте её открытой и нажмите «Продолжить ожидание».",
                        "OBS is not ready yet. Keep it open and choose Continue waiting."
                    ) : e.Message;
                    if (startedPid != null)
                        launch.Content = T("Продолжить ожидание", "Continue waiting");
                }
            }
            finally
            {
                busy = false;
                obsSetupBusy = false;
                if (!disposed)
                {
                    launch.IsEnabled = browse.IsEnabled = true;
                    progress.Visibility = Visibility.Collapsed;
                }
                else
                    lifetime.Dispose();
            }
        };
        dialog.Closed += (_, _) =>
        {
            disposed = true;
            lifetime.Cancel();
            if (!busy)
                lifetime.Dispose();
            obsSetupBusy = false;
        };
        return dialog;
    }
}
