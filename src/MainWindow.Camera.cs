using System.Windows;
using System.Windows.Controls;

namespace ApexCamera;

public sealed partial class MainWindow
{
    readonly Dictionary<string, CameraMode[]> modeCache = [];
    Action? cameraModesRefresh;
    StackPanel? cameraControls;
    TextBlock? modeSummary;
    readonly Dictionary<string, Task> modeRequests = [];
    int modeQueryCount;

    async Task QueryModes(string deviceId, bool force = false)
    {
        if (deviceId == "" || closing)
            return;
        if (modeRequests.TryGetValue(deviceId, out var pending))
        {
            await pending;
            return;
        }

        if (!force && modeCache.ContainsKey(deviceId))
            return;
        if (pipeline.Wanted)
        {
            if (pipeline.CaptureDeviceId == deviceId && pipeline.AvailableModes.Length > 0)
                modeCache[deviceId] = pipeline.AvailableModes;
            return;
        }

        async Task Read()
        {
            modeQueryCount++;
            UpdateStatus();
            try
            {
                CameraMode[] modes;
                if (smokeMode)
                {
                    await Task.Yield();
                    modes = [new(1280, 720, 30, "NV12"), new(1280, 720, 60, "MJPG"), new(1920, 1080, 30, "NV12"), new(1920, 1080, 30, "MJPG"), new(1920, 1080, 30, "YUY2")];
                }
                else
                    modes = await pipeline.Modes(deviceId);
                modeCache[deviceId] = modes;
            }
            finally
            {
                modeQueryCount--;
                if (!closing)
                {
                    if (page == "camera" && pipeline.Settings.Camera.DeviceId == deviceId)
                        cameraModesRefresh?.Invoke();
                    UpdateStatus();
                }
            }
        }

        var task = Read();
        modeRequests[deviceId] = task;
        try
        {
            await task;
        }
        finally
        {
            modeRequests.Remove(deviceId);
        }
    }

    void CameraPage()
    {
        body.Children.Add(Heading(T("Камера", "Camera")));
        var devices = new ComboBox
        {
            MinHeight = 34
        };
        System.Windows.Automation.AutomationProperties.SetName(devices, T("Устройство камеры", "Camera device"));
        var resolution = new ComboBox
        {
            MinHeight = 34
        };
        var fps = new ComboBox
        {
            MinHeight = 34
        };
        var format = new ComboBox
        {
            MinHeight = 34
        };
        bool updating = false;
        var formatHelp = Paragraph("");
        var resolutionHelp = Paragraph("");
        var fpsHelp = Paragraph("");
        var modeInfo = Paragraph("");
        foreach (var (c, label) in new[] {
            (resolution, T("Разрешение", "Resolution")),
            (fps, T("Частота кадров", "Frame rate")),
            (format, T("Формат камеры", "Camera format"))
        }

        )
            System.Windows.Automation.AutomationProperties.SetName(c, label);
        CameraMode[] Modes() => modeCache.TryGetValue(pipeline.Settings.Camera.DeviceId, out var cached) ? cached : [];
        (int W, int H) Size() => resolution.SelectedItem is ResolutionItem r ? (r.Width, r.Height) : (pipeline.Settings.Camera.Width, pipeline.Settings.Camera.Height);
        void FillFormats()
        {
            var size = Size();
            var rate = fps.SelectedItem is int value ? value : pipeline.Settings.Camera.Fps;
            var options = Modes().Where(m => m.Width == size.W && m.Height == size.H && m.Fps == rate).Select(m => m.Subtype)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(CameraModes.FormatRank)
                .ToArray();
            if (Modes().Length == 0 && pipeline.Settings.Camera.Subtype != "")
                options = [pipeline.Settings.Camera.Subtype];
            format.ItemsSource = new[] {
                new FormatItem("", T("Автоматически", "Automatic"))
            }.Concat(options.Select(v => new FormatItem(v, CameraModes.FormatLabel(v, pipeline.Settings.Ui.Language == "en"))))
                .ToArray();
            format.SelectedItem = format.Items.Cast<FormatItem>().FirstOrDefault(v => v.Id == pipeline.Settings.Camera.Subtype) ?? format.Items[0];
        }

        void FillRates()
        {
            var size = Size();
            var rates = Modes().Where(m => m.Width == size.W && m.Height == size.H).Select(m => m.Fps).Distinct().Order().ToArray();
            if (rates.Length == 0)
                rates = [pipeline.Settings.Camera.Fps];
            fps.ItemsSource = rates;
            fps.SelectedItem = rates.Contains(pipeline.Settings.Camera.Fps) ? pipeline.Settings.Camera.Fps : rates.OrderBy(r => Math.Abs(r - pipeline.Settings.Camera.Fps)).First();
            FillFormats();
        }

        void SaveSelection()
        {
            if (updating || starting)
                return;
            var size = Size();
            var rate = fps.SelectedItem is int v ? v : pipeline.Settings.Camera.Fps;
            var subtype = (format.SelectedItem as FormatItem)?.Id ?? "";
            _ = ChangeCamera(pipeline.Settings.Camera with
            {
                Width = size.W,
                Height = size.H,
                Fps = rate,
                Subtype = subtype
            });
            Explain();
        }

        void Explain()
        {
            resolutionHelp.Text = T("Разрешение: больше деталей — выше нагрузка.", "Resolution: more detail means higher load.");
            fpsHelp.Text = T("FPS: выше — плавнее движение и больше нагрузка.", "FPS: higher means smoother motion and more load.");
            var selected = (format.SelectedItem as FormatItem)?.Id ?? "";
            formatHelp.Text = T("Формат: ", "Format: ") + (selected switch
            {
                "MJPG" or "MJPEG" => T("M-JPEG — сжатое видео, меньше поток по USB.", "M-JPEG — compressed video, less USB bandwidth."),
                "NV12" => T("NV12 — без JPEG-сжатия, удобен для обработки.", "NV12 — no JPEG compression, suited to processing."),
                "YUY2" => T("YUY2 — несжатое видео, больше поток по USB.", "YUY2 — uncompressed video, more USB bandwidth."),
                "" => T("Авто — подходящий режим камеры.", "Auto — a suitable camera mode."),
                _ => selected + T(" — формат камеры.", " — camera format.")
            });
            modeInfo.Text = pipeline.Settings.Camera.DeviceId == "" ? T("Выберите камеру в списке.", "Select a camera from the list.") : Modes().Length == 0 ? (pipeline.Error ?? T("Загрузка режимов камеры…", "Loading camera modes…")) : "";
            modeInfo.Visibility = modeInfo.Text == "" ? Visibility.Collapsed : Visibility.Visible;
        }

        void Fill()
        {
            updating = true;
            try
            {
                var modes = Modes();
                var sizes = modes.Select(m => (m.Width, m.Height)).Distinct().Select(s => new ResolutionItem(s.Width, s.Height)).ToArray();
                if (sizes.Length == 0)
                    sizes = [new(pipeline.Settings.Camera.Width, pipeline.Settings.Camera.Height)];
                resolution.ItemsSource = sizes;
                resolution.SelectedItem = sizes.FirstOrDefault(r => r.Width == pipeline.Settings.Camera.Width && r.Height == pipeline.Settings.Camera.Height) ?? sizes[0];
                FillRates();
                resolution.IsEnabled = fps.IsEnabled = format.IsEnabled = modes.Length > 0;
            }
            finally
            {
                updating = false;
            }

            if (Modes().Length > 0)
                SaveSelection();
            else
                Explain();
        }

        cameraModesRefresh = Fill;
        devices.SelectionChanged += async (_, _) =>
        {
            if (updating || devices.SelectedItem is not CameraDevice d)
                return;
            await ChangeCamera(pipeline.Settings.Camera with
            {
                DeviceId = d.Id
            });
            Fill();
            if (!smokeMode && !closing && !pipeline.Wanted)
                await RetryCapture();
        };
        resolution.SelectionChanged += (_, _) =>
        {
            if (updating)
                return;
            updating = true;
            try
            {
                FillRates();
            }
            finally
            {
                updating = false;
            }

            SaveSelection();
        };
        fps.SelectionChanged += (_, _) =>
        {
            if (updating)
                return;
            updating = true;
            try
            {
                FillFormats();
            }
            finally
            {
                updating = false;
            }

            SaveSelection();
        };
        format.SelectionChanged += (_, _) => SaveSelection();
        async Task RefreshDevices(bool force = false)
        {
            try
            {
                var list = smokeMode ? new CameraDevice[] {
                    new(
                    "demo",
                    recordingGuide ? T("Демонстрационная камера", "Demo camera") : T("Демонстрационная камера (UI-проверка)", "Demo camera (UI check)")
                )
                } : await CameraCapture.Devices();
                if (!devices.IsLoaded && page != "camera")
                    return;
                updating = true;
                try
                {
                    devices.ItemsSource = list;
                    devices.SelectedItem = list.FirstOrDefault(d => d.Id == pipeline.Settings.Camera.DeviceId) ?? (pipeline.Settings.Camera.DeviceId != "" ? list.FirstOrDefault() : null);
                }
                finally
                {
                    updating = false;
                }

                var selected = devices.SelectedItem as CameraDevice;
                if (selected != null && (selected.Id != pipeline.Settings.Camera.DeviceId || force))
                    await ChangeCamera(pipeline.Settings.Camera with
                    {
                        DeviceId = selected.Id
                    }, force);
                Fill();
                if (selected != null)
                {
                    await QueryModes(selected.Id);
                    Fill();
                }
                else
                    modeInfo.Text = list.Length > 0 ? T("Выберите камеру в списке.", "Select a camera from the list.") : T("Камеры не найдены. Подключите устройство и обновите список.", "No cameras found. Connect a device and refresh the list.");
            }
            catch (Exception e)
            {
                modeInfo.Text = e.Message;
            }
        }

        cameraControls = new StackPanel();
        cameraControls.Children.Add(Paragraph(T("Устройство", "Device")));
        var deviceRow = new Grid
        {
            Name = "CameraDeviceRow"
        };
        deviceRow.ColumnDefinitions.Add(new()
        {
            Width = new GridLength(1, GridUnitType.Star)
        });
        deviceRow.ColumnDefinitions.Add(new()
        {
            Width = GridLength.Auto
        });
        deviceRow.Children.Add(devices);
        var refresh = Btn("", async () => await RefreshDevices(true));
        refresh.Name = "RefreshCameraDevices";
        refresh.Content = new TextBlock
        {
            Text = "\uE72C",
            FontFamily = new System.Windows.Media.FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = 16
        };
        refresh.ToolTip = T("Обновить устройства и режимы камеры", "Refresh devices and camera modes");
        System.Windows.Automation.AutomationProperties.SetName(refresh, (string)refresh.ToolTip);
        refresh.Margin = new Thickness(8, 0, 0, 0);
        refresh.Width = 38;
        refresh.Height = 36;
        refresh.Padding = new Thickness(8);
        Grid.SetColumn(refresh, 1);
        deviceRow.Children.Add(refresh);
        cameraControls.Children.Add(deviceRow);
        cameraControls.Children.Add(modeInfo);
        var qualityRow = new Grid
        {
            Name = "CameraQualityRow"
        };
        int column = 0;
        foreach (var (label, control) in new[] {
            (T("Разрешение", "Resolution"), resolution),
            (T("Частота · FPS", "Frame rate · FPS"), fps),
            (T("Формат", "Format"), format)
        }

        )
        {
            qualityRow.ColumnDefinitions.Add(new()
            {
                Width = new GridLength(1, GridUnitType.Star)
            });
            var cell = new StackPanel
            {
                Margin = new Thickness(0, 0, column < 2 ? 10 : 0, 0)
            };
            cell.Children.Add(Paragraph(label));
            cell.Children.Add(control);
            Grid.SetColumn(cell, column++);
            qualityRow.Children.Add(cell);
        }

        cameraControls.Children.Add(qualityRow);
        cameraControls.Children.Add(resolutionHelp);
        cameraControls.Children.Add(fpsHelp);
        cameraControls.Children.Add(formatHelp);
        modeSummary = Paragraph("");
        AddCard(T("Устройство и качество изображения", "Device & image quality"), cameraControls, modeSummary);
        CameraEditorCard(false);
        SourceCropCard();
        Fill();
        _ = RefreshDevices();
    }

    sealed record ResolutionItem(int Width, int Height)
    {
        public override string ToString() => CameraModes.ResolutionLabel(Width, Height);
    }

    sealed record FormatItem(string Id, string Label)
    {
        public override string ToString() => Label;
    }
}
