using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ApexCamera;

public sealed partial class MainWindow
{
    volatile bool previewNeeded = true;

    void UpdatePreviewDemand()
    {
        bool wasNeeded = previewNeeded;
        previewNeeded = ((previewWindow == null || virtualPreview != null) && IsVisible && WindowState != WindowState.Minimized) || (previewWindow?.IsVisible == true && previewWindow.WindowState != WindowState.Minimized);
        if (previewNeeded && pipeline.LatestFrame is { } frame)
            OnPreview(frame);
        if (!closing && !smokeMode && previewNeeded && !wasNeeded && page == "camera" && (!modeCache.TryGetValue(pipeline.Settings.Camera.DeviceId, out var modes) || modes.Length == 0))
            _ = QueryModes(pipeline.Settings.Camera.DeviceId, true);
    }

    Window? previewWindow;
    PreviewSurface? detachedPreview;

    void ToggleDetached()
    {
        if (previewWindow != null)
        {
            previewWindow.Close();
            return;
        }

        detachedPreview = new()
        {
            Frame = preview.Frame,
            Options = pipeline.Settings,
            Pose = pipeline.Tracking.Latest,
            Face = pipeline.Tracking.LatestFace,
            Hands = pipeline.Tracking.LatestHands
        };
        var window = new Window
        {
            Title = T("APEX CameraD — предпросмотр", "APEX CameraD — preview"),
            Width = 680,
            Height = 450,
            MinWidth = 320,
            MinHeight = 240,
            Topmost = true,
            Background = surface,
            Foreground = foreground,
            FontFamily = FontFamily,
            FontSize = 14,
            Resources = Resources
        };
        previewWindow = window;
        StyleTitleBar(window);
        window.Content = detachedPreview;
        window.StateChanged += (_, _) => UpdatePreviewDemand();
        window.IsVisibleChanged += (_, _) => UpdatePreviewDemand();
        window.Closed += (_, _) =>
        {
            previewWindow = null;
            detachedPreview = null;
            if (inlinePreview != null)
                inlinePreview.Visibility = Visibility.Visible;
            UpdateStatus();
            UpdatePreviewDemand();
        };
        if (inlinePreview != null)
            inlinePreview.Visibility = Visibility.Collapsed;
        window.Show();
        UpdateStatus();
        UpdatePreviewDemand();
    }

    void RefreshPreview()
    {
        preview.Options = pipeline.Settings;
        preview.Pose = pipeline.Tracking.Latest;
        preview.Face = pipeline.Tracking.LatestFace;
        preview.Hands = pipeline.Tracking.LatestHands;
        preview.Refresh();
        if (detachedPreview != null)
        {
            detachedPreview.Frame = preview.Frame;
            detachedPreview.Options = pipeline.Settings;
            detachedPreview.Pose = preview.Pose;
            detachedPreview.Face = preview.Face;
            detachedPreview.Hands = preview.Hands;
            detachedPreview.Refresh();
        }
    }

    string CameraStateName() => pipeline.CameraState switch
    {
        "running" => T("Камера работает", "Camera running"),
        "standby" => T("Ожидание потребителя", "Waiting for a consumer"),
        "pausing" => T("Приостановка камеры…", "Pausing camera…"),
        "starting" => T("Подключение камеры…", "Connecting…"),
        "stopping" => T("Остановка камеры…", "Stopping camera…"),
        "configuring" => T("Чтение режимов…", "Reading modes…"),
        "error" => T("Ошибка камеры", "Camera error"),
        _ => T("Камера остановлена", "Camera stopped")
    };

    void UpdateStatus()
    {
        UpdateObsSuccessNotice();
        RememberRuntimeState();
        ShowCameraNotice(pipeline.CameraState == "error" ? pipeline.Error : null);
        ShowVirtualNotice(virtualRestoreError);
        if (pipeline.CameraState == "error" && pipeline.Error is { } cameraError && cameraError != notifiedCameraError)
        {
            notifiedCameraError = cameraError;
            if (!smokeMode && (!IsVisible || WindowState == WindowState.Minimized))
                tray.ShowBalloonTip(6000, T("Камера недоступна", "Camera unavailable"), CameraNoticeMessage(), System.Windows.Forms.ToolTipIcon.Warning);
        }
        else if (pipeline.CameraState != "error")
            notifiedCameraError = null;
        UpdateVirtualCameraStatus();
        if (closing)
            return;
        SyncAttachmentVideos();
        UpdateAttachmentErrors();
        UpdateObsPresence();
        UpdateSourceCropSummary();
        var rates = pipeline.FrameRates;
        status.Text = CameraStateName() + "\n" + (pipeline.Actual is { } actual ? $"{actual.Width} × {actual.Height} · {actual.Fps} FPS · {actual.Subtype}" : T("Изображение не передаётся", "No video output")) + $"\nFPS: {rates.Capture:0.0} → {rates.Output:0.0} · OBS: {server.ObsClients} · API: {server.ApiClients}" + (pipeline.SharedCapture ? "\n" + T("Совместный доступ: режим задаёт другое приложение.", "Shared access: another application controls the mode.") : "") + (pipeline.Error == null ? "" : "\n" + pipeline.Error);
        if (status.ToolTip is TextBlock fpsTip)
        {
            var times = pipeline.ProcessingTimes;
            fpsTip.Text = status.Text + "\n" + T("FPS: камера / обработка / PNG: ", "FPS: capture / render / PNG: ") + $"{rates.Capture:0.0} / {rates.Output:0.0} / {rates.Encoded:0.0}" + "\n" + T("Обработка / кодирование, мс: ", "Render / encode, ms: ") + $"{times.RenderMs:0.0} / {times.EncodeMs:0.0}";
        }

        if (captureButton != null)
        {
            captureButton.Content = starting || modeQueryCount > 0 ? T("Подождите…", "Please wait…") : pipeline.Wanted ? T("Остановить камеру", "Stop camera") : T("Запустить камеру", "Start camera");
            captureButton.IsEnabled = !starting && modeQueryCount == 0 && pipeline.CameraState != "configuring";
            System.Windows.Automation.AutomationProperties.SetName(captureButton, captureButton.Content.ToString());
        }

        if (detachButton != null)
            detachButton.Content = previewWindow == null ? T("↗ Отдельное окно", "↗ Detach preview") : T("↙ Вернуть предпросмотр", "↙ Dock preview");
        if (cameraControls != null)
            cameraControls.IsEnabled = !starting && modeQueryCount == 0 && pipeline.CameraState != "configuring";
        if (modeSummary != null)
        {
            var c = pipeline.Settings.Camera;
            modeSummary.Text = T("Выбрано: ", "Selected: ") + $"{c.Width} × {c.Height} · {c.Fps} FPS · {CameraModes.FormatLabel(c.Subtype, pipeline.Settings.Ui.Language == "en")}" + (pipeline.Actual == null ? "" : "\n" + T("Фактически: ", "Actual: ") + pipeline.Actual);
        }

        string ModuleLine(string label, ModuleStatus state) => label + ModuleName(state.State) + $" ({state.Device})" + (state.Error == null ? "" : "\n" + state.Error) + (state.FallbackReason == null ? "" : "\n" + T("Переход на CPU: ", "CPU fallback: ") + state.FallbackReason);
        modelStatus.Text = page switch
        {
            "background" or "effects" => ModuleLine(T("Отделение фона: ", "Segmentation: "), pipeline.Tracking.Segmentation),
            "face" => ModuleLine(T("Лицо: ", "Face: "), pipeline.Tracking.Face),
            "hands" => ModuleLine(T("Кисти: ", "Hands: "), pipeline.Tracking.Hands),
            "pose" => ModuleLine(T("Тело: ", "Body: "), pipeline.Tracking.Pose),
            _ => string.Join(
            "\n\n",
            ModuleLine(T("Выделение человека: ", "Person segmentation: "), pipeline.Tracking.Segmentation),
            ModuleLine(T("Положение тела: ", "Body landmarks: "), pipeline.Tracking.Pose),
            ModuleLine(T("Лицо: ", "Face: "), pipeline.Tracking.Face),
            ModuleLine(T("Кисти: ", "Hands: "), pipeline.Tracking.Hands)
        )
        };
        UpdateTrackingSummary();
        if (pipeline.CameraState != "running")
            preview.Frame = null;
        RefreshPreview();
    }

    string ModuleName(string state) => state switch
    {
        "disabled" => T("выключено", "off"),
        "loading" => T("загрузка", "loading"),
        "ready" => T("готово", "ready"),
        "error" => T("ошибка", "error"),
        _ => state
    };

    void OnPreview(OutputFrame frame)
    {
        pendingPreview = frame;
        if (!previewNeeded || closing || pipeline.CropEditorActive && detachedPreview == null)
            return;
        if (Interlocked.Exchange(ref previewQueued, 1) != 0)
            return;
        Dispatcher.BeginInvoke(
            () =>
            {
                try
                {
                    if (!previewNeeded || closing)
                        return;
                    var f = pendingPreview;
                    if (f == null || pipeline.CameraState != "running" || f.Number == lastPreview)
                        return;
                    lastPreview = f.Number;
                    var bitmap = BitmapSource.Create(f.Width, f.Height, 96, 96, PixelFormats.Bgra32, null, f.Bgra, f.Width * 4);
                    bitmap.Freeze();
                    preview.Frame = bitmap;
                    if (virtualPreview != null)
                    {
                        virtualPreviewPixels = null;
                        UpdateVirtualPreview();
                    }

                    RefreshPreview();
                }
                finally
                {
                    Volatile.Write(ref previewQueued, 0);
                }
            },
            DispatcherPriority.Render
        );
    }
}
