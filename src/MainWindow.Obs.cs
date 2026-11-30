using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace ApexCamera;

public sealed partial class MainWindow
{
    TextBlock? obsPresence, obsSizeText;

    void ObsPage()
    {
        body.Children.Add(Heading(T("Вывод в OBS", "OBS output")));
        var options = pipeline.Settings.Obs;
        var outputEnabled = Toggle(
            T("Включить браузерный вывод в OBS", "Enable OBS browser output"),
            pipeline.Settings.BrowserOutputEnabled,
            v => Apply(s => s with { BrowserOutputEnabled = v })
        );
        outputEnabled.Name = "ObsOutputEnabled";
        var opacity = Range(
            T("Непрозрачность в OBS, %", "OBS opacity, %"),
            options.Opacity * 100,
            0,
            100,
            1,
            v => Apply(s => s with { Obs = s.Obs with { Opacity = (float)v / 100 } })
        );
        opacity.Name = "ObsOpacity";
        var url = new TextBox
        {
            Text = recordingGuide ? "http://127.0.0.1:17381/obs#token=…" : server.ObsUrl,
            IsReadOnly = true,
            MinHeight = 34,
            VerticalContentAlignment = VerticalAlignment.Center,
            Name = "ObsUrl"
        };
        var linkRow = new Grid
        {
            Name = "ObsLinkRow"
        };
        linkRow.ColumnDefinitions.Add(new()
        {
            Width = new GridLength(1, GridUnitType.Star)
        });
        linkRow.ColumnDefinitions.Add(new()
        {
            Width = GridLength.Auto
        });
        linkRow.ColumnDefinitions.Add(new()
        {
            Width = GridLength.Auto
        });
        linkRow.Children.Add(url);
        var copy = OutlinedIconButton("\uE8C8", T("Скопировать URL OBS", "Copy OBS URL"), () => System.Windows.Clipboard.SetText(server.ObsUrl));
        Grid.SetColumn(copy, 1);
        linkRow.Children.Add(copy);
        var open = OutlinedIconButton(
            "\uE774",
            T("Открыть в браузере", "Open in browser"),
            () =>
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(server.ObsUrl) { UseShellExecute = true });
                }
                catch (Exception e)
                {
                    System.Windows.MessageBox.Show(this, e.Message, Title);
                }
            }
        );
        Grid.SetColumn(open, 2);
        linkRow.Children.Add(open);
        AddCard(
            T("Источник «Браузер»", "Browser Source"),
            outputEnabled,
            Paragraph(T(
                    "Передача кадров работает только при включённой опции и подключённом источнике «Браузер». Без подключений PNG не кодируется.",
                    "Frames are sent only while enabled and a Browser Source is connected. No PNG encoding occurs without clients."
                )),
            linkRow,
            ObsSetupButton(true),
            obsSizeText = Paragraph(""),
            Range(
                T("Частота браузерного вывода", "Browser output FPS limit"),
                pipeline.Settings.OutputFps,
                1,
                60,
                1,
                v => Apply(s => s with { OutputFps = (int)v })
            ),
            opacity,
            Paragraph(T("Меняет только страницу OBS. Предпросмотр не меняется.", "Applies only to the OBS page. The preview is unchanged."))
        );
    }

    void PresencePage()
    {
        body.Children.Add(Heading(T("Уход и возвращение", "Leaving and returning")));
        var options = pipeline.Settings.Obs;
        var outputEnabled = Toggle(
            T("Включить браузерный вывод в OBS", "Enable OBS browser output"),
            pipeline.Settings.BrowserOutputEnabled,
            v => Apply(s => s with { BrowserOutputEnabled = v })
        );
        outputEnabled.Name = "ObsOutputEnabled";
        var controls = new List<UIElement>
        {
            Toggle(
            T("Реагировать на уход и возвращение", "React to leaving and returning"),
            options.AwayEnabled,
            v =>
            {
                Apply(s => s with { Obs = s.Obs with { AwayEnabled = v } });
                BuildPage();
            }
        )
        };
        if (options.AwayEnabled)
        {
            controls.Add(Range(
                    T("Задержка отсутствия, с", "Absence delay, seconds"),
                    options.AbsenceDelay / 1000d,
                    0,
                    60,
                    .25,
                    v => Apply(s => s with { Obs = s.Obs with { AbsenceDelay = (int)Math.Round(v * 1000) } })
                ));
            controls.Add(Range(
                    T("Задержка возвращения, с", "Return delay, seconds"),
                    options.ReturnDelay / 1000d,
                    0,
                    60,
                    .25,
                    v => Apply(s => s with { Obs = s.Obs with { ReturnDelay = (int)Math.Round(v * 1000) } })
                ));
            controls.Add(Paragraph(T(
                    "После появления нужно непрерывно оставаться в кадре в течение задержки возвращения. Затем начнётся снятие эффектов отсутствия.",
                    "After reappearing, stay continuously in frame for the return delay. Removal of away effects starts afterwards."
                )));
            controls.Add(Choice(
                    T("Что показывать", "Show instead"),
                    ["camera", "last_empty_frame", "transparent", "color", "image", "video"],
                    options.AwayMode,
                    v =>
                    {
                        Apply(s => s with { Obs = s.Obs with { AwayMode = v, Media = v is "image" or "video" && s.Obs.Media != "" && (v == "image" ? !AttachmentMedia.IsImage(s.Obs.Media) : !AttachmentMedia.IsVideo(s.Obs.Media)) ? "" : s.Obs.Media } });
                        BuildPage();
                    },
                    [T("Оставить камеру", "Keep camera"), T("Последний кадр без человека", "Last frame without a person"), T("Прозрачный вывод", "Transparent output"), T("Цвет", "Color"), T("Изображение", "Image"), T("Видео", "Video")]
                ));
            if (options.AwayMode == "color")
            {
                var color = Btn(
                    options.Color + "  ·  " + T("Выбрать цвет…", "Choose color…"),
                    () =>
                    {
                        var picker = ColorDialog(pipeline.Settings.Obs.Color, value => Apply(s => s with { Obs = s.Obs with { Color = value } }));
                        if (picker.ShowDialog() == true)
                            BuildPage();
                    }
                );
                color.Name = "ObsAwayColor";
                controls.Add(color);
            }

            if (options.AwayMode == "last_empty_frame")
            {
                controls.Add(Range(
                    T("Интервал обновления кадра, с", "Frame update interval, seconds"),
                    options.EmptyFrameCaptureInterval / 1000d, 1, 60, .25,
                    v => Apply(s => s with { Obs = s.Obs with { EmptyFrameCaptureInterval = (int)Math.Round(v * 1000) } })
                ));
                controls.Add(Paragraph(T(
                    "Новый снимок сначала ждёт 1 с подтверждённого отсутствия. До подтверждения показывается предыдущий кадр; признаки человека или потеря распознавания отменяют снимок.",
                    "Each new snapshot waits for 1 second of confirmed absence. Until confirmed, the previous frame stays visible; foreground or lost detection cancels the snapshot."
                )));
                controls.Add(Paragraph(T(
                    "Во время задержки возвращения и снятия эффектов показывается сохранённый кадр, распознанный как пустой. Если его ещё нет — прозрачный вывод. Сборка из частиц начинается после снятия эффектов.",
                    "During the return delay and effect removal, shows a saved frame detected as empty. If none is available, output is transparent. Particle assembly starts after effect removal."
                )));
            }

            if (options.AwayMode is "image" or "video")
            {
                var actions = new WrapPanel
                {
                    Name = "ObsAwayMedia"
                };
                actions.Children.Add(Btn(
                        T("Выбрать файл…", "Choose file…"),
                        () =>
                        {
                            var dialog = new Microsoft.Win32.OpenFileDialog
                            {
                                Filter = options.AwayMode == "image" ? "Images|*.png;*.jpg;*.jpeg;*.bmp" : "Videos|*.mp4;*.webm;*.m4v"
                            };
                            if (dialog.ShowDialog() == true)
                            {
                                Apply(s => s with { Obs = s.Obs with { Media = dialog.FileName } });
                                BuildPage();
                            }
                        }
                    ));
                var clear = Btn(
                    T("Убрать файл", "Remove file"),
                    () =>
                    {
                        Apply(s => s with { Obs = s.Obs with { Media = "" } });
                        BuildPage();
                    }
                );
                clear.IsEnabled = options.Media != "";
                clear.Name = "ClearObsAwayMedia";
                actions.Children.Add(clear);
                foreach (var action in actions.Children.OfType<Button>())
                    action.Margin = new Thickness(0, 3, 8, 5);
                controls.Add(actions);
                controls.Add(Paragraph(options.Media == "" ? T("Файл не выбран — вывод будет прозрачным", "No file selected — transparent output") : Path.GetFileName(options.Media)));
                if (options.Media != "" && !File.Exists(options.Media))
                    controls.Add(Paragraph(T("Файл недоступен. Выберите другой файл или уберите выбор.", "File unavailable. Choose another file or clear the selection.")));
            }

            controls.Add(Paragraph(T(
                        "Режим действует в OBS и виртуальной камере. При возвращении снимаются эффекты отсутствия. Видео повторяется без звука.",
                        "Applies to OBS and virtual camera. Away effects are removed on return. Video loops silently."
                    )));
            obsPresence = Paragraph("");
            controls.Add(obsPresence);
        }

        AddCard(T("Когда человека нет в кадре", "When no person is in frame"), controls.ToArray());
        if (options.AwayEnabled)
        {
            var effectGroup = new StackPanel
            {
                Name = "AwayEffectGroup"
            };
            effectGroup.Children.Add(Paragraph(T(
                        "Этот список независим от обычной постобработки. Эффекты действуют всё время отсутствия и снимаются при возвращении. «Оставить камеру» накладывает их поверх обычного потока.",
                        "Independent from ordinary effects. This group stays active while away and is removed on return. Keep camera overlays it on the normal stream."
                    )));
            effectGroup.Children.Add(Range(
                    T("Время применения эффектов, мс", "Apply effects over, ms"),
                    options.AwayDuration,
                    0,
                    10000,
                    100,
                    v => Apply(s => s with { Obs = s.Obs with { AwayDuration = (int)v } })
                ));
            effectGroup.Children.Add(Range(
                    T("Время снятия эффектов, мс", "Remove effects over, ms"),
                    options.ReturnDuration,
                    0,
                    10000,
                    100,
                    v => Apply(s => s with { Obs = s.Obs with { ReturnDuration = (int)v } })
                ));
            EffectList(true, effectGroup);
            AddCard(T("Эффекты при отсутствии", "Effects while away"), effectGroup);
            var assembly = options.ReturnAssembly!;
            var returning = new List<UIElement>();
            var toggle = Toggle(
                T("Собирать человека из частиц при появлении", "Assemble the person from particles on return"),
                assembly.Enabled,
                v =>
                {
                    Apply(s => s with { Obs = s.Obs with { ReturnAssembly = s.Obs.ReturnAssembly! with { Enabled = v } } });
                    BuildPage();
                }
            );
            toggle.Name = "ReturnAssemblyEnabled";
            returning.Add(toggle);
            if (assembly.Enabled)
            {
                var assemblySettings = new StackPanel();
                assemblySettings.Children.Add(Range(
                        T("Длительность сборки, мс", "Assembly duration, ms"),
                        assembly.Duration,
                        200,
                        10000,
                        100,
                        v => Apply(s => s with { Obs = s.Obs with { ReturnAssembly = s.Obs.ReturnAssembly! with { Duration = (int)v } } })
                    ));
                assemblySettings.Children.Add(Range(
                        T("Размер частиц, пкс", "Particle size, px"),
                        assembly.ParticleSize,
                        2,
                        32,
                        1,
                        v => Apply(s => s with { Obs = s.Obs with { ReturnAssembly = s.Obs.ReturnAssembly! with { ParticleSize = (float)v } } })
                    ));
                assemblySettings.Children.Add(Range(
                        T("Разлёт частиц, пкс", "Particle travel, px"),
                        assembly.ParticleTravel,
                        20,
                        600,
                        10,
                        v => Apply(s => s with { Obs = s.Obs with { ReturnAssembly = s.Obs.ReturnAssembly! with { ParticleTravel = (float)v } } })
                    ));
                assemblySettings.Children.Add(Paragraph(T(
                            "Сборка применяется только к человеку; фон остаётся видимым. Её параметры не зависят от эффектов отсутствия.",
                            "Assembly affects only the person and keeps the background visible. Its settings are independent of the away effects."
                        )));
                returning.Add(new Expander { Name = "ReturnAssemblySettings", Header = T("Настройки сборки", "Assembly settings"), Content = assemblySettings, IsExpanded = false });
            }

            AddCard(T("При возвращении", "On return"), returning.ToArray());
        }

        UpdateObsPresence();
    }

    void UpdateObsPresence()
    {
        if (obsSizeText != null)
            obsSizeText.Text = T("Разрешение по источнику: ", "Resolution follows the source: ") + (pipeline.Actual == null ? T("камера выключена", "camera is off") : SourceOutputFormat().Label) + T(". Размер источника в OBS масштабирует изображение на сцене.", ". The OBS source size scales the image within the scene.");
        if (obsPresence == null)
            return;
        obsPresence.Text = pipeline.CameraState != "running" ? T("Ожидание камеры", "Waiting for camera") : pipeline.AwayActive ? pipeline.PersonPresent == true ? T("Ожидание задержки возвращения…", "Waiting for return delay…") : T("Режим отсутствия включён", "Away mode active") : pipeline.PersonPresent == true ? T("Человек в кадре", "Person present") : pipeline.PersonPresent == false ? T("Ожидание задержки отсутствия…", "Waiting for absence delay…") : T("Ожидание определения присутствия…", "Waiting for presence detection…");
        if (pipeline.CameraState == "running" && pipeline.Settings.Obs is { AwayEnabled: true, UsesEmptyCameraFrame: true })
            obsPresence.Text += "\n" + (pipeline.HasCleanCameraFrame
                ? T("Пустой кадр сохранён.", "Empty frame saved.")
                : T("Ожидание пустого кадра для сохранения; до этого удержание даёт прозрачный вывод.", "Waiting for an empty frame to save; until then the hold uses transparent output."));
        if (pipeline.PresenceMedia.Errors.TryGetValue(VideoPipeline.PresenceMediaId, out var mediaError))
            obsPresence.Text += "\n" + mediaError;
        if (pipeline.Tracking.Segmentation.State == "error")
            obsPresence.Text = T("Ошибка определения присутствия: ", "Presence detection error: ") + pipeline.Tracking.Segmentation.Error;
    }
}
