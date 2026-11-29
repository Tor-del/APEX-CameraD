using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ApexCamera;

public sealed partial class MainWindow
{
    Border? virtualNotice;
    TextBlock? virtualNoticeText;
    Button? retryCaptureButton, updateVirtualButton;
    Border? obsSuccessNotice;
    TextBlock? obsSuccessText;
    string? obsSuccessMessage;
    double obsSuccessUntil;

    Border ObsSuccessNotice()
    {
        var row = new DockPanel();
        var dismiss = Btn("×", () =>
        {
            obsSuccessMessage = null;
            UpdateObsSuccessNotice();
        });
        dismiss.Margin = new Thickness(12, 0, 0, 0);
        dismiss.Background = Brushes.Transparent;
        dismiss.BorderThickness = new Thickness(0);
        dismiss.ToolTip = T("Закрыть уведомление", "Dismiss notification");
        DockPanel.SetDock(dismiss, Dock.Right);
        row.Children.Add(dismiss);
        obsSuccessText = new TextBlock
        {
            Foreground = foreground,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        };
        row.Children.Add(obsSuccessText);
        bool dark = ((SolidColorBrush)surface).Color.R < 128;
        obsSuccessNotice = new Border
        {
            Name = "ObsSuccessNotice",
            Visibility = Visibility.Collapsed,
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(14, 8, 10, 8),
            Margin = new Thickness(0, 8, 12, 0),
            BorderThickness = new Thickness(1),
            BorderBrush = SystemParameters.HighContrast ? foreground : new SolidColorBrush(Color.FromRgb(55, 150, 100)),
            Background = SystemParameters.HighContrast ? surface : new SolidColorBrush(dark ? Color.FromRgb(29, 62, 45) : Color.FromRgb(218, 244, 228)),
            Child = row
        };
        UpdateObsSuccessNotice();
        return obsSuccessNotice;
    }

    void ShowObsSetupResult(ObsSetupResult result, string scene)
    {
        obsSuccessMessage = T(
            result.AddedToScene ? "Источник успешно добавлен в сцену «" : "Источник успешно обновлён в сцене «",
            result.AddedToScene ? "Source added successfully to “" : "Source updated successfully in “"
        ) + scene + T("».", "”.");
        obsSuccessUntil = Clock.Ms + 8000;
        UpdateObsSuccessNotice();
    }

    void UpdateObsSuccessNotice()
    {
        if (obsSuccessNotice == null || obsSuccessText == null)
            return;
        bool visible = obsSuccessMessage != null && Clock.Ms < obsSuccessUntil;
        obsSuccessNotice.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        obsSuccessText.Text = visible ? obsSuccessMessage! : "";
    }

    Border ErrorNotice(string name, TextBlock text, Button action)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new()
        {
            Width = new GridLength(1, GridUnitType.Star)
        });
        grid.ColumnDefinitions.Add(new()
        {
            Width = GridLength.Auto
        });
        text.TextWrapping = TextWrapping.Wrap;
        text.VerticalAlignment = VerticalAlignment.Center;
        text.Margin = new Thickness(0, 0, 12, 0);
        grid.Children.Add(text);
        Grid.SetColumn(action, 1);
        grid.Children.Add(action);
        bool dark = ((SolidColorBrush)surface).Color.R < 128;
        text.Foreground = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : new SolidColorBrush(dark ? Colors.WhiteSmoke : Color.FromRgb(125, 25, 30));
        if (!SystemParameters.HighContrast)
        {
            action.Background = new SolidColorBrush(dark ? Color.FromRgb(105, 42, 46) : Color.FromRgb(250, 207, 211));
            action.BorderBrush = new SolidColorBrush(dark ? Color.FromRgb(245, 112, 121) : Color.FromRgb(185, 38, 48));
            action.Foreground = new SolidColorBrush(dark ? Colors.WhiteSmoke : Color.FromRgb(117, 20, 30));
        }

        return new Border
        {
            Name = name,
            Visibility = Visibility.Collapsed,
            Child = grid,
            Background = SystemParameters.HighContrast ? SystemColors.WindowBrush : new SolidColorBrush(dark ? Color.FromRgb(68, 38, 38) : Color.FromRgb(253, 231, 233)),
            BorderBrush = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : new SolidColorBrush(Color.FromRgb(209, 52, 56)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(14, 10, 14, 10),
            Margin = new Thickness(0, 8, 12, 0)
        };
    }

    string CameraNoticeMessage() => T(
        "Камера недоступна. Возможно, её использует другое приложение. Закройте в нём камеру и повторите подключение.",
        "Camera unavailable. Another application may be using it. Close the camera there and try again."
    ) + (pipeline.RetryPending && pipeline.HasCaptureDemand ? T($" Повтор через {pipeline.RetrySeconds} с.", $" Retrying in {pipeline.RetrySeconds} s.") : "");

    void ShowCameraNotice(string? error)
    {
        if (cameraNotice == null || cameraNoticeText == null)
            return;
        cameraNotice.Visibility = error == null ? Visibility.Collapsed : Visibility.Visible;
        cameraNoticeText.Text = error == null ? "" : CameraNoticeMessage();
        if (retryCaptureButton != null)
            retryCaptureButton.IsEnabled = !starting && modeQueryCount == 0;
    }

    void ShowVirtualNotice(string? error)
    {
        if (virtualNotice == null || virtualNoticeText == null)
            return;
        virtualNotice.Visibility = error == null ? Visibility.Collapsed : Visibility.Visible;
        virtualNoticeText.Text = error ?? "";
        if (updateVirtualButton != null)
        {
            updateVirtualButton.Content = virtualCamera.Registered && !virtualCamera.Installed ? T("Обновить", "Update") : T("Открыть раздел", "Open settings");
            updateVirtualButton.IsEnabled = !virtualBusy;
        }
    }

    async Task RetryCapture()
    {
        if (starting || closing || modeQueryCount > 0)
            return;
        starting = true;
        UpdateStatus();
        try
        {
            await pipeline.Start();
        }
        finally
        {
            starting = false;
            UpdateStatus();
        }
    }

    async Task RepairVirtualCamera()
    {
        await VirtualCameraAction(async () =>
        {
            await virtualCamera.Stop();
            await virtualCamera.Install(false);
            if (!closing)
                await virtualCamera.Start(SourceOutputFormat());
        });
    }
}
