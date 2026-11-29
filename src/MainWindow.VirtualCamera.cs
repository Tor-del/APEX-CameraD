using System.Windows;
using System.Windows.Controls;

namespace ApexCamera;

public sealed partial class MainWindow
{
    readonly VirtualCameraDevice virtualCamera = new();
    TextBlock? virtualStatus, virtualFormatText;
    volatile bool virtualBusy;
    Image? virtualPreview;
    byte[]? virtualPreviewPixels;
    VirtualVideoFormat? virtualDesiredFormat;
    double virtualFormatChanged;
    bool resumeInitialized;
    Task virtualActionTask = Task.CompletedTask;
    string? virtualRestoreError;

    void RememberRuntimeState()
    {
        if (!resumeInitialized || smokeMode || closing || starting || virtualBusy)
            return;
        var ui = VirtualCameraResume.Remember(pipeline.Settings.Ui, virtualCamera.Registered, pipeline.Wanted);
        if (ui == pipeline.Settings.Ui)
            return;
        pipeline.Update(pipeline.Settings with
        {
            Ui = ui
        });
        store.Save(pipeline.Settings);
    }

    VirtualVideoFormat SourceOutputFormat() => VirtualVideoFormat.From(pipeline.Settings, pipeline.Actual);

    async Task VirtualCameraAction(Func<Task> action, bool automatic = false)
    {
        if (virtualBusy || closing)
            return;
        virtualBusy = true;
        virtualRestoreError = null;
        BuildPage();
        async Task Execute()
        {
            try
            {
                await action();
            }
            catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223)
            {
                virtualRestoreError = automatic && virtualCamera.Registered && !virtualCamera.Installed ? T(
                    "Обновление компонента виртуальной камеры отменено. Нажмите «Обновить», чтобы повторить.",
                    "Virtual camera component update canceled. Click Update to retry."
                ) : null;
                status.Text = T("Установка отменена", "Setup canceled");
            }
            catch (Exception e)
            {
                virtualRestoreError = virtualCamera.Registered && !virtualCamera.Installed ? T("Компонент виртуальной камеры требует обновления.", "The virtual camera component needs an update.") : T(
                    "Виртуальная камера недоступна. Откройте её раздел и повторите подключение.",
                    "Virtual camera unavailable. Open its settings and try again."
                );
                status.Text = virtualRestoreError;
                System.Diagnostics.Debug.WriteLine(e);
            }
            finally
            {
                virtualBusy = false;
                if (!closing)
                {
                    RememberRuntimeState();
                    BuildPage();
                }
            }
        }

        virtualActionTask = Execute();
        await virtualActionTask;
    }

    void SyncVirtualFormat()
    {
        if (closing || virtualBusy || starting || !virtualCamera.Active)
            return;
        var format = SourceOutputFormat();
        if (format == virtualCamera.Format)
        {
            virtualDesiredFormat = null;
            return;
        }

        if (virtualDesiredFormat != format)
        {
            virtualDesiredFormat = format;
            virtualFormatChanged = Clock.Ms;
            return;
        }

        if (virtualCamera.ConsumersActive)
        {
            virtualFormatChanged = Clock.Ms;
            return;
        }

        if (!VirtualCameraResume.CanSwitchFormat(virtualCamera.ConsumersActive, Clock.Ms - virtualFormatChanged))
            return;
        _ = VirtualCameraAction(
            async () =>
            {
                await virtualCamera.Stop();
                if (!closing)
                    await virtualCamera.Start(format);
            },
            true
        );
    }

    async Task RestoreVirtualCamera()
    {
        if (smokeMode)
            return;
        var resume = pipeline.Settings.Ui with
        {
            VirtualCameraEnabled = virtualCamera.Registered
        };
        await VirtualCameraAction(
            () => VirtualCameraResume.Restore(
                resume,
                async () =>
                {
                    if (closing)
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
                },
                async () =>
                {
                    if (!closing)
                        await virtualCamera.Start(SourceOutputFormat());
                },
                virtualCamera.Registered && !virtualCamera.Installed ? () => virtualCamera.Install(false) : null
            ),
            true
        );
    }

    async Task SetVirtualCameraEnabled(bool enabled)
    {
        await VirtualCameraAction(async () =>
        {
            if (enabled)
            {
                if (!virtualCamera.Installed)
                    await virtualCamera.Install(false);
                await virtualCamera.Start(SourceOutputFormat());
            }
            else
                await virtualCamera.Install(true);
        });
    }

    void VirtualCameraPage()
    {
        body.Children.Add(Heading(T("Виртуальная камера", "Virtual camera")));
        var controls = new List<UIElement>();
        var enabled = new CheckBox
        {
            Name = "VirtualCameraEnabled",
            Content = T("Включить виртуальную камеру", "Enable virtual camera"),
            IsChecked = virtualCamera.Registered,
            IsEnabled = VirtualCameraDevice.Supported && !virtualBusy,
            Margin = new Thickness(0, 4, 0, 12)
        };
        enabled.Click += async (_, _) => await SetVirtualCameraEnabled(enabled.IsChecked == true);
        controls.Add(enabled);
        virtualFormatText = Paragraph(SourceOutputFormat().Label + " · NV12 / RGB32");
        controls.Add(virtualFormatText);
        virtualStatus = Paragraph("");
        virtualStatus.Name = "VirtualCameraStatus";
        controls.Add(virtualStatus);
        if (!VirtualCameraDevice.Supported)
            controls.Add(Paragraph(T("Требуется Windows 11", "Windows 11 required")));
        if (virtualCamera.Registered && !virtualCamera.Installed)
        {
            var update = Btn(T("Обновить компонент…", "Update component…"), async () => await RepairVirtualCamera());
            update.IsEnabled = !virtualBusy;
            controls.Add(update);
        }

        controls.Add(ObsSetupButton(false));
        AddCard("APEX CameraD", controls.ToArray());
        var chroma = pipeline.Settings.VirtualOutput;
        AddCard(
            "Chroma Key",
            ChromaToggle(
                T("Заменять прозрачность цветом", "Replace transparency with color"),
                chroma.ChromaKeyEnabled,
                v =>
                {
                    Apply(s => s with { VirtualOutput = s.VirtualOutput with { ChromaKeyEnabled = v } });
                    BuildPage();
                }
            ),
            Btn(
                chroma.ChromaKeyColor + " · " + T("Выбрать цвет…", "Choose color…"),
                () =>
                {
                    var picker = ColorDialog(
                                pipeline.Settings.VirtualOutput.ChromaKeyColor,
                                value => Apply(s => s with { VirtualOutput = s.VirtualOutput with { ChromaKeyColor = value } })
                            );
                    if (picker.ShowDialog() == true)
                        BuildPage();
                }
            ),
            Paragraph(T(
                    "Цвет подставляется вместо прозрачных и полупрозрачных участков только в виртуальной камере.",
                    "Composites transparent and translucent areas over this color in the virtual camera."
                ))
        );
        if (virtualCamera.Registered)
            AddVirtualPreview();
        UpdateVirtualCameraStatus();
    }

    CheckBox ChromaToggle(string label, bool value, Action<bool> change)
    {
        var control = Toggle(label, value, change);
        control.Name = "VirtualChromaKeyEnabled";
        return control;
    }

    void AddVirtualPreview()
    {
        virtualPreviewPixels = null;
        virtualPreview = new Image
        {
            Name = "VirtualOutputPreview",
            Stretch = System.Windows.Media.Stretch.Uniform,
            Height = 280
        };
        AddCard(
            T("Предпросмотр выхода", "Output preview"),
            new Border { Background = System.Windows.Media.Brushes.Black, CornerRadius = new CornerRadius(7), ClipToBounds = true, Child = virtualPreview }
        );
        UpdateVirtualPreview();
    }

    void UpdateVirtualPreview()
    {
        if (virtualPreview == null)
            return;
        var frame = pipeline.CameraState == "running" ? pipeline.LatestFrame : pipeline.StandbyFrame();
        if (frame == null || ReferenceEquals(virtualPreviewPixels, frame.Bgra))
            return;
        virtualPreviewPixels = frame.Bgra;
        frame = pipeline.Settings.VirtualOutput.Composite(frame);
        var bitmap = System.Windows.Media.Imaging.BitmapSource.Create(frame.Width, frame.Height, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, frame.Bgra, frame.Width * 4);
        bitmap.Freeze();
        virtualPreview.Source = bitmap;
    }

    void UpdateVirtualCameraStatus()
    {
        UpdateVirtualPreview();
        if (virtualFormatText != null)
            virtualFormatText.Text = (virtualCamera.Active ? virtualCamera.Format : SourceOutputFormat()).Label + " · NV12 / RGB32" + (virtualCamera.Active && virtualCamera.Format != SourceOutputFormat() ? T(" · формат подключения сохранён; изображение ", " · connected format retained; image ") + SourceOutputFormat().Width + " × " + SourceOutputFormat().Height : "");
        if (virtualStatus == null)
            return;
        virtualStatus.Text = virtualBusy ? T("Выполняется операция…", "Working…") : virtualCamera.PendingCleanup && !virtualCamera.Registered ? T("Удалена. Занятые файлы очистятся после перезагрузки Windows.", "Removed. In-use files will be cleaned up after Windows restarts.") : !virtualCamera.Registered ? T("Не установлена", "Not installed") : !virtualCamera.Active ? T("Недоступна", "Unavailable") : virtualCamera.ConsumersActive ? T("Поток используется", "Stream in use") : T("Ожидание потребителя", "Waiting for a consumer");
    }
}
