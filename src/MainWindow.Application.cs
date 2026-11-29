using System.Windows;
using System.Windows.Controls;

namespace ApexCamera;

public sealed partial class MainWindow
{
    bool closePrompt, checkingUpdates;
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
        dialog.Width = 560;
        var header = new Grid();
        header.ColumnDefinitions.Add(new()
        {
            Width = GridLength.Auto
        });
        header.ColumnDefinitions.Add(new()
        {
            Width = new GridLength(1, GridUnitType.Star)
        });
        header.Children.Add(new Image { Source = AppIcon.Image, Width = 56, Height = 56, Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Top });
        var identity = new StackPanel();
        Grid.SetColumn(identity, 1);
        header.Children.Add(identity);
        var heading = Heading(T("Доступно обновление", "Update available"), 24);
        heading.Margin = new Thickness(0, 0, 0, 6);
        identity.Children.Add(heading);
        identity.Children.Add(new TextBlock { Text = "APEX CameraD", Foreground = muted });
        panel.Children.Add(header);
        var versions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 22, 0, 8)
        };
        versions.Children.Add(new TextBlock { Text = AppInfo.Version + "   →   ", Foreground = muted, FontSize = 18, VerticalAlignment = VerticalAlignment.Center });
        versions.Children.Add(new Border { Background = (System.Windows.Media.Brush)Resources["ApexSelection"], CornerRadius = new CornerRadius(6), Padding = new Thickness(12, 6, 12, 6), Child = new TextBlock { Text = update.Version.ToString(), FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = foreground } });
        panel.Children.Add(versions);
        panel.Children.Add(Paragraph(T(
                    "Скачайте новую версию с GitHub Releases. После загрузки запустите установщик.",
                    "Download the new version from GitHub Releases, then run the installer."
                )));
        var notes = Btn(T("Что нового ↗", "Release notes ↗"), () => OpenGitHub(update.ReleaseUrl));
        notes.HorizontalAlignment = HorizontalAlignment.Left;
        notes.Background = System.Windows.Media.Brushes.Transparent;
        notes.BorderThickness = new Thickness(0);
        notes.Margin = new Thickness(0, 0, 0, 16);
        panel.Children.Add(notes);
        var row = new Grid();
        row.ColumnDefinitions.Add(new()
        {
            Width = new GridLength(1, GridUnitType.Star)
        });
        row.ColumnDefinitions.Add(new()
        {
            Width = GridLength.Auto
        });
        row.ColumnDefinitions.Add(new()
        {
            Width = GridLength.Auto
        });
        var skip = Btn(
            T("Пропустить релиз", "Skip release"),
            () =>
            {
                Apply(s => s with { Ui = s.Ui with { SkippedRelease = update.Tag } });
                store.Save(pipeline.Settings);
                dialog.DialogResult = false;
            }
        );
        skip.Name = "SkipUpdate";
        skip.FontSize = 12;
        skip.Background = System.Windows.Media.Brushes.Transparent;
        skip.BorderThickness = new Thickness(0);
        skip.HorizontalAlignment = HorizontalAlignment.Left;
        skip.Margin = new Thickness(0, 0, 8, 0);
        row.Children.Add(skip);
        var later = Btn(T("Не сейчас", "Not now"), () => dialog.DialogResult = false);
        later.Name = "DeferUpdate";
        later.IsCancel = true;
        later.Margin = new Thickness(0, 0, 8, 0);
        Grid.SetColumn(later, 1);
        row.Children.Add(later);
        var download = Btn(
            T("Скачать", "Download"),
            () =>
            {
                try
                {
                    AppInfo.OpenLink(update.InstallerUrl);
                    dialog.DialogResult = true;
                }
                catch (Exception e)
                {
                    System.Windows.MessageBox.Show(dialog, e.Message, Title);
                }
            }
        );
        download.Name = "DownloadUpdate";
        download.IsDefault = true;
        download.Background = accent;
        download.Foreground = (System.Windows.Media.Brush)Resources["ApexAccentText"];
        download.Margin = new Thickness(0);
        Grid.SetColumn(download, 2);
        row.Children.Add(download);
        panel.Children.Add(row);
        return dialog;
    }
}
