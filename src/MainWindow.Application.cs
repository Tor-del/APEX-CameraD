using System.Windows;
using System.Windows.Controls;

namespace ApexCamera;

public sealed partial class MainWindow
{
    bool closePrompt, checkingUpdates;
    Func<DirectUpdates> createUpdateClient = () => new();
    Func<CancellationToken, Task<ReleaseUpdate?>> findLatestUpdate = cancellation => new ReleaseUpdates().Check(AppInfo.Version, cancellation);
    readonly CancellationTokenSource applicationStop = new();

    enum CloseAction
    {
        Cancel,
        Hide,
        Exit
    }

    CloseAction ConfirmClose(bool toTray)
    {
        if (!pipeline.Settings.Ui.ConfirmExit)
            return toTray ? CloseAction.Hide : CloseAction.Exit;
        var action = toTray ? CloseAction.Hide : CloseAction.Exit;
        var dialog = CloseDialog(toTray, out var remember, () => action = CloseAction.Exit);
        if (dialog.ShowDialog() != true)
            return CloseAction.Cancel;
        if (remember.IsChecked == true)
        {
            Apply(s => s with { Ui = s.Ui with { ConfirmExit = false } });
            store.Save(pipeline.Settings);
        }

        return action;
    }

    Window CloseDialog(bool toTray, out CheckBox remember, Action? exitSelected = null)
    {
        var dialog = SimpleDialog(T(toTray ? "Скрыть приложение?" : "Завершить приложение?", toTray ? "Hide application?" : "Exit application?"), out var panel);
        panel.Children.Add(Heading(dialog.Title, 23));
        panel.Children.Add(Paragraph(T(
                    toTray ? "Приложение продолжит работать в трее." : "Камера, распознавание и видеовывод будут остановлены.",
                    toTray ? "The application will keep running in the system tray." : "Camera, recognition and video output will stop."
                )));
        remember = new CheckBox
        {
            Content = T("Больше не спрашивать", "Don't ask again"),
            Foreground = foreground,
            Margin = new Thickness(0, 8, 0, 16),
            Name = "RememberClose"
        };
        panel.Children.Add(remember);
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        var cancel = Btn(T("Отмена", "Cancel"), () => dialog.DialogResult = false);
        cancel.Name = "CancelClose";
        cancel.IsCancel = true;
        cancel.Margin = new Thickness(0, 0, 8, 0);
        row.Children.Add(cancel);
        if (toTray)
        {
            var exit = Btn(
                T("Закрыть", "Exit"),
                () =>
                {
                    exitSelected?.Invoke();
                    dialog.DialogResult = true;
                }
            );
            exit.Name = "ExitInsteadOfHide";
            exit.Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(exit);
        }

        var accept = Btn(T(toTray ? "Скрыть" : "Завершить", toTray ? "Hide" : "Exit"), () => dialog.DialogResult = true);
        accept.Name = "AcceptClose";
        accept.Margin = new Thickness(0);
        row.Children.Add(accept);
        panel.Children.Add(row);
        return dialog;
    }

    async Task RequestClose(bool toTray = false)
    {
        if (closing || closePrompt)
            return;
        closePrompt = true;
        try
        {
            if (!IsVisible)
                ShowWindow();
            var action = ConfirmClose(toTray);
            if (action == CloseAction.Cancel)
                return;
            if (action == CloseAction.Hide)
                Hide();
            else
                await Exit();
        }
        finally
        {
            closePrompt = false;
        }
    }

    void SetStartWithWindows(bool enabled)
    {
        try
        {
            if (!smokeMode)
                StartupRegistration.Set(enabled);
            Apply(s => s with { Ui = s.Ui with { StartWithWindows = enabled } });
            store.Save(pipeline.Settings);
        }
        catch (Exception e)
        {
            System.Windows.MessageBox.Show(this, e.Message, Title);
            BuildPage();
        }
    }

    void AboutPage()
    {
        body.Children.Add(Heading(T("О приложении", "About")));
        var identity = new Grid();
        identity.ColumnDefinitions.Add(new()
        {
            Width = GridLength.Auto
        });
        identity.ColumnDefinitions.Add(new()
        {
            Width = new GridLength(1, GridUnitType.Star)
        });
        identity.Children.Add(new Image { Source = AppIcon.Image, Width = 64, Height = 64, Margin = new Thickness(0, 0, 18, 0), VerticalAlignment = VerticalAlignment.Top });
        var details = new StackPanel();
        Grid.SetColumn(details, 1);
        identity.Children.Add(details);
        var title = Heading("APEX CameraD", 25);
        title.Margin = new Thickness(0, 0, 0, 4);
        details.Children.Add(title);
        details.Children.Add(new TextBlock { Text = T("Версия ", "Version ") + AppInfo.Version, Foreground = muted });
        var information = new StackPanel
        {
            Margin = new Thickness(20)
        };
        information.Children.Add(identity);
        information.Children.Add(Paragraph(T("Автор: Tor-del · При поддержке OpenAI Codex", "Created by Tor-del · With support from OpenAI Codex")));
        information.Children.Add(Paragraph(T("Тестировщик: Krit", "Tester: Krit")));
        information.Children.Add(GitHubLink("GitHub · Tor-del/APEX-CameraD", AppInfo.Repository));
        information.Children.Add(Btn(T("Проверить обновления", "Check for updates"), async () => await CheckUpdates(true)));
        body.Children.Add(new Border { Background = card, CornerRadius = new CornerRadius(8), BorderBrush = (System.Windows.Media.Brush)Resources["ApexBorder"], BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 12), Child = information });
        AddCard(
            T("Компоненты и лицензии", "Components & licenses"),
            Paragraph(T(
                    "Нативный C# / Direct3D 11. Распознавание выполняется локально с ONNX Runtime и DirectML. Лицензии компонентов и моделей находятся в папке licenses и docs/THIRD-PARTY-NOTICES.md.",
                    "Native C# / Direct3D 11. Recognition runs locally with ONNX Runtime and DirectML. Component and model licenses are included in licenses and docs/THIRD-PARTY-NOTICES.md."
                ))
        );
        AddCard(
            T("Диагностика", "Diagnostics"),
            Paragraph(pipeline.Gpu + "\n" + store.DirectoryPath),
            Btn(
                T("Скопировать состояние без секретов", "Copy status without credentials"),
                () => System.Windows.Clipboard.SetText(JsonData.Serialize(new { pipeline = pipeline.Status(), obsClients = server.ObsClients, apiClients = server.ApiClients }))
            )
        );
    }

    TextBlock GitHubLink(string label, string url)
    {
        var text = new TextBlock
        {
            Name = "AboutRepository",
            Margin = new Thickness(0, 0, 0, 14),
            TextWrapping = TextWrapping.Wrap
        };
        var link = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(label))
        {
            NavigateUri = new Uri(url),
            Foreground = accent,
            ToolTip = url
        };
        link.RequestNavigate += (_, e) =>
        {
            OpenGitHub(e.Uri.AbsoluteUri);
            e.Handled = true;
        };
        text.Inlines.Add(link);
        return text;
    }

    void OpenGitHub(string url)
    {
        try
        {
            AppInfo.OpenLink(url);
        }
        catch (Exception e)
        {
            System.Windows.MessageBox.Show(this, e.Message, Title);
        }
    }

    async Task CheckUpdates(bool manual)
    {
        if (checkingUpdates || closing)
            return;
        checkingUpdates = true;
        try
        {
            var update = await new ReleaseUpdates().Check(AppInfo.Version, applicationStop.Token);
            if (closing)
                return;
            if (update == null)
            {
                if (manual && CanShowUpdateNotice)
                    System.Windows.MessageBox.Show(this, T("Установлена актуальная версия.", "You're up to date."), Title);
                return;
            }

            if (!manual && pipeline.Settings.Ui.SkippedRelease == update.Tag)
                return;
            QueueUpdateNotice(update, manual);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e)
        {
            if (manual && CanShowUpdateNotice)
                System.Windows.MessageBox.Show(this, T("Не удалось проверить обновления: ", "Could not check for updates: ") + e.Message, Title);
        }
        finally
        {
            checkingUpdates = false;
        }
    }

    Window UpdateDialog(ReleaseUpdate update)
    {
        var dialog = SimpleDialog(T("Доступно обновление", "Update available"), out var panel);
        dialog.Width = 580;
        var header = new Grid();
        header.ColumnDefinitions.Add(new()
        {
            Width = GridLength.Auto
        });
        header.ColumnDefinitions.Add(new()
        {
            Width = new GridLength(1, GridUnitType.Star)
        });
        header.Children.Add(new Image { Source = AppIcon.Image, Width = 48, Height = 48, Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center });
        var identity = new StackPanel();
        Grid.SetColumn(identity, 1);
        header.Children.Add(identity);
        var heading = Heading(T("Новая версия доступна", "A new version is available"), 22);
        heading.Margin = new Thickness(0, 0, 0, 6);
        identity.Children.Add(heading);
        identity.Children.Add(new TextBlock { Text = T("APEX CameraD · Стабильный выпуск", "APEX CameraD · Stable release"), Foreground = muted, FontSize = 12 });
        panel.Children.Add(header);
        var versions = new Grid { Margin = new Thickness(0, 20, 0, 16) };
        versions.ColumnDefinitions.Add(new());
        versions.ColumnDefinitions.Add(new() { Width = new GridLength(40) });
        versions.ColumnDefinitions.Add(new());
        TextBlock? availableVersion = null;
        Border VersionCard(string caption, string version, bool latest)
        {
            var content = new StackPanel();
            content.Children.Add(new TextBlock { Text = caption, FontSize = 12, Foreground = muted, Margin = new Thickness(0, 0, 0, 5) });
            var number = new TextBlock { Text = version, FontSize = 22, FontWeight = latest ? FontWeights.SemiBold : FontWeights.Normal, Foreground = foreground };
            content.Children.Add(number);
            if (latest) availableVersion = number;
            return new Border
            {
                Background = (System.Windows.Media.Brush)Resources[latest ? "ApexSelection" : "ApexCard"],
                CornerRadius = new CornerRadius(8), Padding = new Thickness(16, 12, 16, 12), Child = content
            };
        }
        versions.Children.Add(VersionCard(T("Установлена", "Installed"), AppInfo.Version, false));
        var arrow = new TextBlock { Text = "→", Foreground = muted, FontSize = 20, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(arrow, 1);
        versions.Children.Add(arrow);
        var latest = VersionCard(T("Новая версия", "New version"), update.Version, true);
        Grid.SetColumn(latest, 2);
        versions.Children.Add(latest);
        panel.Children.Add(versions);
        bool busy = false, handingOff = false;
        CancellationTokenSource? downloadStop = null;
        var download = Btn(T("Скачать и установить", "Download and install"), () => { });
        download.Name = "DownloadUpdate";
        download.IsDefault = BuildFeatures.EnableDirectUpdates;
        download.SetResourceReference(Control.BackgroundProperty, "ApexAccent");
        download.SetResourceReference(Control.ForegroundProperty, "ApexAccentText");
        download.SetResourceReference(Control.BorderBrushProperty, "ApexAccent");
        download.HorizontalAlignment = HorizontalAlignment.Stretch;
        download.Height = 44;
        download.FontWeight = FontWeights.SemiBold;
        download.Margin = new Thickness(0, 0, 0, 8);
        download.Visibility = BuildFeatures.EnableDirectUpdates ? Visibility.Visible : Visibility.Collapsed;
        var feedback = new Grid { Height = 110 };
        var phase = new TextBlock { Text = T("Готово к загрузке", "Ready to download"), FontWeight = FontWeights.SemiBold, Foreground = foreground, Margin = new Thickness(0, 5, 110, 0) };
        var progress = new ProgressBar { Name = "UpdateProgress", Height = 4, VerticalAlignment = VerticalAlignment.Bottom, Maximum = 100, Visibility = Visibility.Hidden };
        progress.SetResourceReference(Control.ForegroundProperty, "ApexAccent");
        var message = new TextBlock
        {
            Name = "UpdateMessage", TextWrapping = TextWrapping.Wrap, Foreground = muted, FontSize = 12,
            Height = 52, Margin = new Thickness(0, 37, 0, 0), VerticalAlignment = VerticalAlignment.Top,
            Text = BuildFeatures.EnableDirectUpdates
                ? T("Проверим установщик по SHA-256 и сохраним ваши настройки. После установки приложение перезапустится.",
                    "We will verify the installer with SHA-256 and save your settings. The app will restart after installation.")
                : T("Обновлениями этой сборки управляет платформа распространения.", "Updates for this build are managed by its distribution platform.")
        };
        if (!BuildFeatures.EnableDirectUpdates) phase.Text = T("Обновление через платформу", "Update through your platform");
        var cancel = Btn(T("Отменить", "Cancel"), () => downloadStop?.Cancel());
        cancel.Name = "CancelUpdate";
        cancel.HorizontalAlignment = HorizontalAlignment.Right;
        cancel.VerticalAlignment = VerticalAlignment.Top;
        cancel.Margin = new Thickness(0);
        cancel.MinHeight = 30;
        cancel.Padding = new Thickness(10, 4, 10, 4);
        cancel.Visibility = Visibility.Hidden;
        feedback.Children.Add(progress);
        feedback.Children.Add(phase);
        feedback.Children.Add(message);
        feedback.Children.Add(cancel);
        panel.Children.Add(new Border { BorderBrush = (System.Windows.Media.Brush)Resources["ApexBorder"], BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 0, 0, 16), Child = feedback });
        panel.Children.Add(download);
        var secondary = new System.Windows.Controls.Primitives.UniformGrid { Columns = BuildFeatures.EnableDirectUpdates ? 2 : 1 };
        var notes = Btn(T("Что нового ↗", "Release notes ↗"), () => OpenGitHub(update.ReleaseUrl));
        notes.HorizontalAlignment = HorizontalAlignment.Stretch;
        notes.Margin = new Thickness(0, 0, 8, 0);
        secondary.Children.Add(notes);
        var manual = Btn(T("Скачать вручную ↗", "Download manually ↗"), () =>
        {
            if (BuildFeatures.EnableDirectUpdates && !busy) OpenGitHub(update.InstallerUrl);
        });
        manual.Name = "ManualDownloadUpdate";
        manual.HorizontalAlignment = HorizontalAlignment.Stretch;
        manual.Margin = new Thickness(0);
        manual.Visibility = download.Visibility;
        secondary.Children.Add(manual);
        panel.Children.Add(secondary);
        panel.Children.Add(new Border { Height = 1, Background = (System.Windows.Media.Brush)Resources["ApexBorder"], Margin = new Thickness(0, 20, 0, 12) });
        var row = new Grid();
        row.ColumnDefinitions.Add(new()
        {
            Width = new GridLength(1, GridUnitType.Star)
        });
        row.ColumnDefinitions.Add(new()
        {
            Width = GridLength.Auto
        });
        var skip = Btn(
            T("Пропустить версию", "Skip version"),
            () =>
            {
                if (busy) return;
                Apply(s => s with { Ui = s.Ui with { SkippedRelease = update.Tag } });
                store.Save(pipeline.Settings);
                dialog.DialogResult = false;
            }
        );
        skip.Name = "SkipUpdate";
        skip.FontSize = 12;
        skip.Padding = new Thickness(0, 8, 0, 8);
        skip.Background = System.Windows.Media.Brushes.Transparent;
        skip.BorderThickness = new Thickness(0);
        skip.HorizontalAlignment = HorizontalAlignment.Left;
        skip.Margin = new Thickness(0, 0, 8, 0);
        row.Children.Add(skip);
        var later = Btn(T("Не сейчас", "Not now"), () => { if (!busy) dialog.DialogResult = false; });
        later.Name = "DeferUpdate";
        later.IsCancel = true;
        later.Margin = new Thickness(0);
        Grid.SetColumn(later, 1);
        row.Children.Add(later);
        download.Click += async (_, _) =>
        {
            if (busy || closing || !BuildFeatures.EnableDirectUpdates) return;
            busy = true;
            download.IsEnabled = manual.IsEnabled = later.IsEnabled = skip.IsEnabled = false;
            cancel.Visibility = Visibility.Visible;
            phase.Text = T("Загрузка обновления", "Downloading update");
            message.ToolTip = null;
            download.Content = T("Загрузка…", "Downloading…");
            progress.Visibility = Visibility.Visible;
            progress.IsIndeterminate = true;
            downloadStop = CancellationTokenSource.CreateLinkedTokenSource(applicationStop.Token);
            message.Text = T("Загрузка и проверка установщика…", "Downloading and verifying the installer…");
            try
            {
                phase.Text = T("Проверяем последнюю версию", "Checking the latest version");
                update = await findLatestUpdate(downloadStop.Token) ?? throw new InvalidOperationException(T("Обновление больше не доступно.", "The update is no longer available."));
                availableVersion!.Text = update.Version;
                phase.Text = T("Загрузка обновления", "Downloading update");
                using var updater = createUpdateClient();
                var reporting = new Progress<UpdateProgress>(p =>
                {
                    if (!busy || handingOff) return;
                    progress.IsIndeterminate = !p.Total.HasValue;
                    if (p.Total > 0) progress.Value = 100.0 * p.Received / p.Total.Value;
                    message.Text = T("Загрузка: ", "Downloading: ") + (p.Received / 1048576.0).ToString("F1") + " MB" +
                        (p.Total > 0 ? " / " + (p.Total.Value / 1048576.0).ToString("F1") + " MB" : "");
                });
                using var prepared = await updater.Prepare(update, store.DirectoryPath, reporting, downloadStop.Token);
                phase.Text = T("Установщик проверен", "Installer verified");
                message.Text = T("Подготовка установки…", "Preparing installation…");
                await prepared.StartHelper(Environment.ProcessPath!, pipeline.Settings.Ui.Language, downloadStop.Token);
                downloadStop.Token.ThrowIfCancellationRequested();
                // Fail while the app is still usable if saving or helper preparation fails.
                store.Save(pipeline.Settings);
                prepared.Commit();
                handingOff = true;
                cancel.IsEnabled = false;
                dialog.Close();
                await Exit();
            }
            catch (OperationCanceledException)
            {
                phase.Text = T("Загрузка остановлена", "Download stopped");
                message.Text = T("Загрузка отменена или истекло время ожидания. Можно повторить попытку.", "Download canceled or timed out. You can try again.");
            }
            catch (Exception e)
            {
                phase.Text = T("Не удалось обновить", "Could not update");
                message.Text = T("Обновление не выполнено. Повторите попытку или скачайте вручную. ", "Update failed. Try again or download manually. ") + e.Message;
                message.ToolTip = e.ToString();
            }
            finally
            {
                busy = false;
                downloadStop.Dispose();
                downloadStop = null;
                progress.IsIndeterminate = false;
                progress.Visibility = Visibility.Hidden;
                download.Content = T("Скачать и установить", "Download and install");
                cancel.Visibility = Visibility.Hidden;
                download.IsEnabled = manual.IsEnabled = later.IsEnabled = skip.IsEnabled = true;
            }
        };
        dialog.Closing += (_, e) =>
        {
            if (busy && !handingOff && !closing) { e.Cancel = true; downloadStop?.Cancel(); }
        };
        dialog.Closed += (_, _) => downloadStop?.Cancel();
        panel.Children.Add(row);
        return dialog;
    }
}
