using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using ComboBox = System.Windows.Controls.ComboBox;
using Orientation = System.Windows.Controls.Orientation;

namespace ApexCamera;

public sealed partial class MainWindow : Window
{
    readonly SettingsStore store;
    readonly VideoPipeline pipeline;
    readonly LocalServer server;
    readonly System.Windows.Forms.NotifyIcon tray = new();
    readonly DispatcherTimer timer = new()
    {
        Interval = TimeSpan.FromSeconds(1)
    }, saveTimer = new()
    {
        Interval = TimeSpan.FromMilliseconds(400)
    };
    readonly MediaPlayer backgroundPlayer = new();
    readonly DispatcherTimer mediaTimer = new()
    {
        Interval = TimeSpan.FromMilliseconds(66)
    };
    readonly StackPanel body = new();
    readonly PreviewSurface preview = new();
    readonly TextBlock status = new()
    {
        TextWrapping = TextWrapping.Wrap
    };
    readonly TextBlock modelStatus = new()
    {
        TextWrapping = TextWrapping.Wrap
    };
    StackPanel? nav;
    string page = "camera";
    bool exiting, closing, starting;
    bool rememberRuntimeOnExit = true;
    long lastPreview;
    OutputFrame? pendingPreview;
    int previewQueued;
    Brush surface = Brushes.White, foreground = Brushes.Black, muted = Brushes.Gray, card = Brushes.WhiteSmoke, accent = Brushes.DodgerBlue;
    string[] ids = ["camera", "effects", "background", "face", "hands", "pose", "presence", "obs", "vcam", "api", "presets", "settings", "guide", "about"];

    string T(string ru, string en) => pipeline.Settings.Ui.Language == "en" ? en : ru;

    readonly bool smokeMode;

    internal Task StartupReady { get; set; } = Task.CompletedTask;

    public MainWindow(
        SettingsStore? settingsStore = null,
        int port = 17381,
        bool uiSmoke = false,
        CameraCapture? cameraCapture = null,
        bool startMinimized = false
    )
    {
        Title = "APEX CameraD";
        Width = 1120;
        Height = 1020;
        MinWidth = 820;
        MinHeight = 650;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 14;
        AppIcon.Apply(this);
        Activated += (_, _) => Dispatcher.BeginInvoke(() => TryShowPendingUpdate(), DispatcherPriority.ContextIdle);
        IsVisibleChanged += (_, _) => UpdatePreviewDemand();
        StateChanged += (_, _) => UpdatePreviewDemand();
        smokeMode = uiSmoke;
        store = settingsStore ?? new();
        var initial = uiSmoke ? new Settings
        {
            Camera = new("demo", 1920, 1080, 30, "NV12"),
            Effects = [EffectOptions.Create("chromatic"), EffectOptions.Create("glitch"), EffectOptions.Create("scanlines")]
        } : store.Load();
        store.EnsureActivePreset(initial);
        pipeline = new(initial, cameraCapture: cameraCapture);
        bool hideAtStartup = !uiSmoke && (startMinimized || initial.Ui.StartMinimized);
        if (hideAtStartup)
        {
            ShowActivated = false;
            ShowInTaskbar = false;
            WindowState = WindowState.Minimized;
            previewNeeded = false;
        }

        server = new(pipeline, store, port);
        pipeline.NeedsPreview = () => previewNeeded;
        pipeline.NativeOutputRate = () => !virtualBusy && virtualCamera.ConsumersActive ? virtualCamera.Format.Fps : 0;
        pipeline.Preview += frame =>
        {
            if (!virtualBusy && virtualCamera.ConsumersActive)
                virtualCamera.Publish(pipeline.Settings.VirtualOutput.Composite(frame));
        };
        pipeline.Tracking.Message += OnRecognitionActivity;
        pipeline.Preview += OnPreview;
        pipeline.MediaRequested += path => Dispatcher.BeginInvoke(() => LoadVideo(path));
        pipeline.Changed += () => Dispatcher.BeginInvoke(() =>
        {
            if (!closing)
            {
                if (pipeline.CameraState == "running" && pipeline.AvailableModes.Length > 0 && (!modeCache.TryGetValue(pipeline.CaptureDeviceId, out var cached) || !cached.SequenceEqual(pipeline.AvailableModes)))
                {
                    modeCache[pipeline.CaptureDeviceId] = pipeline.AvailableModes;
                    cameraModesRefresh?.Invoke();
                }

                UpdateStatus();
            }
        });
        server.SettingsChanged += _ => Dispatcher.BeginInvoke(() =>
        {
            BuildPage();
        });
        server.Access.RequestConsent = ConfirmAccess;
        server.ActivatePreset = id => Dispatcher.InvokeAsync(() => ActivatePreset(id)).Task.Unwrap();
        server.EditSettings = change => Dispatcher.InvokeAsync(() =>
        {
            if (closing)
                throw new InvalidOperationException("Application is closing");
            saveTimer.Stop();
            var next = change(pipeline.Settings).Normalize();
            store.Save(next);
            pipeline.Update(next);
            SyncAttachmentVideos();
            BuildPage();
        }).Task;
        server.Access.Changed += () => Dispatcher.BeginInvoke(() =>
        {
            if (!closing && page == "api")
                BuildPage();
        });
        tray.Icon = new System.Drawing.Icon(Path.Combine(AppContext.BaseDirectory, "Assets/app-icon.ico"), 32, 32);
        tray.Text = "APEX CameraD";
        tray.Visible = true;
        tray.DoubleClick += (_, _) => Dispatcher.Invoke(ShowWindow);
        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add("APEX CameraD", null, (_, _) => Dispatcher.Invoke(ShowWindow));
        menu.Items.Add("Stop camera", null, async (_, _) => await Dispatcher.InvokeAsync(async () => await pipeline.Stop()).Task.Unwrap());
        menu.Items.Add("Exit", null, async (_, _) => await Dispatcher.InvokeAsync(() => RequestClose()).Task.Unwrap());
        tray.ContextMenuStrip = menu;
        Closing += (_, e) =>
        {
            if (exiting)
                return;
            e.Cancel = true;
            if (closing || closePrompt)
                return;
            Dispatcher.BeginInvoke(async () => await RequestClose(pipeline.Settings.Ui.CloseToTray));
        };
        Loaded += async (_, _) =>
        {
            try
            {
                await server.Start();
            }
            catch (Exception e)
            {
                System.Windows.MessageBox.Show(T("Локальный сервер не запущен: ", "Local server failed: ") + e.Message, Title);
            }

            BuildPage();
            if (!smokeMode)
            {
                try
                {
                    StartupRegistration.Set(pipeline.Settings.Ui.StartWithWindows);
                }
                catch (Exception error)
                {
                    status.Text = error.Message;
                }

                if (hideAtStartup)
                    Hide();
                await RestoreVirtualCamera();
                resumeInitialized = true;
                RememberRuntimeState();
            }
        };
        timer.Tick += (_, _) =>
        {
            pipeline.CheckCaptureHealth();
            UpdateStatus();
            SyncVirtualFormat();
        };
        timer.Start();
        saveTimer.Tick += (_, _) =>
        {
            saveTimer.Stop();
            try
            {
                store.Save(pipeline.Settings);
            }
            catch (Exception e)
            {
                status.Text = e.Message;
            }
        };
        backgroundPlayer.MediaEnded += (_, _) =>
        {
            backgroundPlayer.Position = TimeSpan.Zero;
            backgroundPlayer.Play();
        };
        backgroundPlayer.MediaFailed += (_, e) =>
        {
            modelStatus.Text = T("Ошибка фонового видео: ", "Background video error: ") + e.ErrorException.Message;
            pipeline.SetVideoBackground(null);
        };
        mediaTimer.Tick += (_, _) => VideoTick();
        ContentRendered += (_, _) => Dispatcher.BeginInvoke(
            async () =>
            {
                await StartupReady;
                if (closing)
                    return;
                ShowWelcomeIfNeeded();
                if (!smokeMode && !closing)
                    await CheckUpdates(false);
            },
            DispatcherPriority.Background
        );
        BuildShell();
    }

    void ShowWindow()
    {
        ShowInTaskbar = true;
        Show();
        WindowState = WindowState.Normal;
        Activate();
        ShowWelcomeIfNeeded();
    }

    void Apply(Func<Settings, Settings> update)
    {
        pipeline.Update(update(pipeline.Settings));
        SyncAttachmentVideos();
        RefreshPreview();
        saveTimer.Stop();
        saveTimer.Start();
    }

    TextBlock Heading(string text, int size = 28) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = FontWeights.SemiBold,
        Foreground = foreground,
        Margin = new Thickness(0, 0, 0, 14)
    };
    TextBlock Paragraph(string text) => new()
    {
        Text = text,
        Foreground = muted,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 8, 0, 12)
    };

    Button Btn(string text, Action action)
    {
        var b = new Button
        {
            Content = text,
            Padding = new Thickness(14, 8, 14, 8),
            Margin = new Thickness(0, 3, 0, 5),
            BorderThickness = new Thickness(1),
            MinHeight = 36,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        b.SetResourceReference(Control.BackgroundProperty, "ApexControl");
        b.SetResourceReference(Control.ForegroundProperty, "ApexText");
        b.SetResourceReference(Control.BorderBrushProperty, "ApexControlBorder");
        b.Click += (_, _) => action();
        System.Windows.Automation.AutomationProperties.SetName(b, text);
        return b;
    }

    void AddCard(string title, params UIElement[] controls)
    {
        var stack = new StackPanel
        {
            Margin = new Thickness(20, 18, 20, 18)
        };
        stack.Children.Add(Heading(title, 17));
        foreach (var c in controls)
            stack.Children.Add(c);
        body.Children.Add(new Border { Background = card, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), BorderBrush = (Brush)Resources["ApexBorder"], Margin = new Thickness(0, 0, 0, 12), Child = stack });
    }

    CheckBox Toggle(string name, bool value, Action<bool> change)
    {
        var c = new CheckBox
        {
            Content = name,
            IsChecked = value,
            Foreground = foreground,
            Margin = new Thickness(0, 5, 0, 8)
        };
        c.Checked += (_, _) => change(true);
        c.Unchecked += (_, _) => change(false);
        return c;
    }

    FrameworkElement Choice(string label, string[] values, string value, Action<string> change, string[]? labels = null)
    {
        var panel = new StackPanel();
        panel.Children.Add(Paragraph(label));
        var combo = new ComboBox
        {
            ItemsSource = labels ?? values,
            SelectedIndex = Math.Max(0, Array.IndexOf(values, value)),
            MinHeight = 34,
            Margin = new Thickness(0, 0, 0, 8)
        };
        System.Windows.Automation.AutomationProperties.SetName(combo, label);
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedIndex >= 0)
                change(values[combo.SelectedIndex]);
        };
        panel.Children.Add(combo);
        return panel;
    }

    FrameworkElement Range(string name, double val, double min, double max, double step, Action<double> change)
    {
        var panel = new StackPanel
        {
            Margin = new Thickness(0, 5, 0, 10)
        };
        var label = Paragraph($"{name}: {val:0.##}");
        label.Margin = new Thickness(0, 0, 0, 2);
        panel.Children.Add(label);
        var slider = new Slider
        {
            Minimum = min,
            Maximum = max,
            Value = val,
            TickFrequency = step,
            IsSnapToTickEnabled = true,
            SmallChange = step,
            LargeChange = step * 5
        };
        System.Windows.Automation.AutomationProperties.SetName(slider, name);
        slider.ValueChanged += (_, _) =>
        {
            label.Text = $"{name}: {slider.Value:0.##}";
            change(slider.Value);
        };
        panel.Children.Add(slider);
        return panel;
    }

    void BuildPage()
    {
        virtualStatus = null;
        virtualPreview = null;
        ClearGestureIndicators();
        obsPresence = null;
        sourceCropSummary = null;
        attachmentErrorLabels.Clear();
        if (recognitionFooter != null)
        {
            recognitionFooter.Visibility = Visibility.Collapsed;
            recognitionFooter.Child = null;
        }

        cameraModesRefresh = null;
        cameraControls = null;
        modeSummary = null;
        trackingSummary = null;
        faceSummary = null;
        handSummary = null;
        if (nav != null)
            foreach (var b in nav.Children.OfType<Button>())
            {
                b.Background = b.Tag as string == page ? new SolidColorBrush(SystemParameters.HighContrast ? SystemColors.HighlightColor : ((SolidColorBrush)accent).Color)
                {
                    Opacity = .22
                } : Brushes.Transparent;
            }

        if (modelStatus.Parent is Panel parent)
            parent.Children.Remove(modelStatus);
        body.Children.Clear();
        switch (page)
        {
            case "camera":
                CameraPage();
                break;
            case "effects":
                EffectsPage();
                break;
            case "background":
                BackgroundPage();
                break;
            case "face":
                RecognitionPage("face");
                break;
            case "hands":
                RecognitionPage("hands");
                break;
            case "pose":
                RecognitionPage("pose");
                break;
            case "presence":
                PresencePage();
                break;
            case "obs":
                ObsPage();
                break;
            case "vcam":
                VirtualCameraPage();
                break;
            case "api":
                ApiPage();
                break;
            case "presets":
                PresetsPage();
                break;
            case "about":
                AboutPage();
                break;
            default:
                SettingsPage();
                break;
        }

        UpdateStatus();
        UpdatePreviewDemand();
    }

    void EffectsPage()
    {
        body.Children.Add(Heading(T("Постэффекты", "Effects")));
        body.Children.Add(Paragraph(T(
                    "Человек и фон обрабатываются отдельно, затем весь кадр. Медиа добавляются после цветовых эффектов; обрезка и трансформации обрабатывают готовый поток.",
                    "Person and background layers are processed before the whole frame. Media follows color effects; crop and transforms process the finished stream."
                )));
        if (pipeline.Settings.NeedsSegmentation)
            body.Children.Add(modelStatus);
        EffectList(false);
    }

    void EffectList(bool away, Panel? host = null)
    {
        host ??= body;
        AddEffectButton(away, host);
        foreach (var effect in EffectItems(away))
        {
            var id = effect.Id;
            void Edit(Func<EffectOptions, EffectOptions> update) => EditEffect(id, away, update);
            var controls = new List<UIElement>
            {
                Choice(
                T("Область", "Target"),
                ["frame", "person", "background"],
                effect.Target,
                v => Edit(e => e with { Target = v }),
                [T("Весь кадр", "Whole frame"), T("Человек", "Person"), T("Фон", "Background")]
            )
            };
            void R(string name, double val, double min, double max, double step, Func<EffectOptions, float, EffectOptions> update) => controls.Add(Range(name, val, min, max, step, v => Edit(e => update(e, (float)v))));
            if (id == "chromatic")
            {
                R(T("Сдвиг X, пкс", "Offset X, px"), effect.OffsetX, -80, 80, 1, (e, v) => e with { OffsetX = v });
                R(T("Сдвиг Y, пкс", "Offset Y, px"), effect.OffsetY, -80, 80, 1, (e, v) => e with { OffsetY = v });
                controls.Add(Toggle(T("Усиление к краям", "Radial modulation"), effect.Radial, v => Edit(e => e with { Radial = v })));
                R(T("Радиальное смещение, %", "Radial offset, %"), effect.Modulation, 0, 100, 1, (e, v) => e with { Modulation = v });
                R(T("Интенсивность, %", "Intensity, %"), effect.Intensity, 0, 100, 1, (e, v) => e with { Intensity = v });
            }
            else if (id == "glitch")
            {
                controls.Add(Choice(
                        T("Срабатывание", "Trigger"),
                        ["random", "manual"],
                        effect.Trigger,
                        v => Edit(e => e with { Trigger = v }),
                        [T("Случайно", "Random"), T("Вручную / API", "Manual / API")]
                    ));
                R(T("Слабое искажение, %", "Weak strength, %"), effect.Weak, 0, 100, 1, (e, v) => e with { Weak = v });
                R(T("Сильное искажение, %", "Strong strength, %"), effect.Strong, 0, 100, 1, (e, v) => e with { Strong = v });
                R(T("Вероятность сильного, %", "Strong probability, %"), effect.Probability, 0, 100, 1, (e, v) => e with { Probability = v });
                R(T("Длительность минимум, мс", "Min duration, ms"), effect.MinDuration, 20, 3000, 20, (e, v) => e with { MinDuration = (int)v });
                R(T("Длительность максимум, мс", "Max duration, ms"), effect.MaxDuration, 20, 3000, 20, (e, v) => e with { MaxDuration = (int)v });
                R(T("Интервал минимум, мс", "Min interval, ms"), effect.MinInterval, 100, 20000, 100, (e, v) => e with { MinInterval = (int)v });
                R(T("Интервал максимум, мс", "Max interval, ms"), effect.MaxInterval, 100, 20000, 100, (e, v) => e with { MaxInterval = (int)v });
                R(T("Размер блоков, %", "Block size, %"), effect.Columns, 1, 100, 1, (e, v) => e with { Columns = v });
                R(T("Карта шума", "Noise texture"), effect.NoiseSize, 16, 256, 16, (e, v) => e with { NoiseSize = (int)v });
                R(T("Цветовой сдвиг, пкс", "Color shift, px"), effect.ColorShift, 0, 50, 1, (e, v) => e with { ColorShift = v });
                controls.Add(Btn(
                        T("Запустить глич", "Trigger glitch"),
                        () =>
                        {
                            if (away)
                                pipeline.TriggerAwayGlitch();
                            else
                                pipeline.Trigger();
                        }
                    ));
            }
            else if (id == "scanlines")
            {
                R(T("Плотность, %", "Density, %"), effect.Density, 5, 400, 1, (e, v) => e with { Density = v });
                R(T("Интенсивность, %", "Intensity, %"), effect.Intensity, 0, 100, 1, (e, v) => e with { Intensity = v });
                R(T("Скорость, %", "Scroll speed, %"), effect.Speed, -200, 200, 1, (e, v) => e with { Speed = v });
            }

            if (id == "disintegrate")
                R(T("Степень распыления, %", "Disintegration amount, %"), effect.ParticleAmount, 0, 100, 1, (e, v) => e with { ParticleAmount = v });
            AddColorEffectControls(effect, controls, Edit);
            AddEffectCard(effect, controls, away, host);
        }
    }

    string EffectName(string id) => id switch
    {
        "chromatic" => T("Хроматическая аберрация", "Chromatic aberration"),
        "glitch" => T("Глич", "Glitch"),
        "scanlines" => T("Сканлинии", "Scanlines"),
        "vignette" => T("Виньетка", "Vignette"),
        "monochrome" => T("Чёрно-белый", "Black & white"),
        "color_adjust" => T("Цветокоррекция", "Color correction"),
        "letterbox" => T("Каше", "Letterbox"),
        "sepia" => T("Сепия", "Sepia"),
        "selective_color" => T("Цветовой акцент", "Selective color"),
        "film_grain" => T("Зерно плёнки", "Film grain"),
        "posterize" => T("Постеризация", "Posterization"),
        "pixelate" => T("Пикселизация", "Pixelation"),
        "outline" => T("Контуры", "Outlines"),
        "cartoon" => T("Мультяшная заливка", "Cartoon fill"),
        "pencil" => T("Карандашный рисунок", "Pencil drawing"),
        "stained_glass" => T("Витраж", "Stained glass"),
        "ascii" => T("ASCII-символы", "ASCII characters"),
        "aura" => T("Аура", "Aura"),
        "vhs" => T("Сдвиг строк", "Line jitter"),
        "mask" => T("Маска", "Mask"),
        "crop" => T("Обрезка", "Crop"),
        "transform" => T("Трансформация кадра 3D", "3D frame transform"),
        "disintegrate" => T("Распыление на частицы", "Particle disintegration"),
        _ => id
    };

    void SettingsPage()
    {
        body.Children.Add(Heading(T("Настройки", "Settings")));
        var u = pipeline.Settings.Ui;
        var selectors = new Grid
        {
            Name = "GeneralSelectors"
        };
        var theme = Choice(
            T("Тема", "Theme"),
            ["system", "light", "dark"],
            u.Theme,
            v =>
            {
                Apply(s => s with { Ui = s.Ui with { Theme = v } });
                BuildShell();
            },
            [T("Системная", "System"), T("Светлая", "Light"), T("Тёмная", "Dark")]
        );
        selectors.ColumnDefinitions.Add(new()
        {
            Width = new GridLength(1, GridUnitType.Star)
        });
        selectors.ColumnDefinitions.Add(new()
        {
            Width = new GridLength(1, GridUnitType.Star)
        });
        theme.Margin = new Thickness(0, 0, 8, 0);
        selectors.Children.Add(theme);
        var language = Choice(
            T("Язык", "Language"),
            ["ru", "en"],
            u.Language,
            v =>
            {
                Apply(s => s with { Ui = s.Ui with { Language = v } });
                BuildShell();
            },
            ["Русский", "English"]
        );
        language.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(language, 1);
        selectors.Children.Add(language);
        AddCard(T("Интерфейс", "Interface"), selectors);
        AddCard(
            T("Запуск и закрытие", "Startup and closing"),
            Toggle(
                T("Закрытие окна сворачивает в трей", "Close window to tray"),
                u.CloseToTray,
                v => Apply(s => s with { Ui = s.Ui with { CloseToTray = v } })
            ),
            Toggle(T("Запускать свёрнутым", "Start minimized"), u.StartMinimized, v => Apply(s => s with { Ui = s.Ui with { StartMinimized = v } })),
            Toggle(T("Запускать при входе в Windows", "Start with Windows"), u.StartWithWindows, SetStartWithWindows),
            Toggle(T("Подтверждать закрытие", "Confirm closing"), u.ConfirmExit, v => Apply(s => s with { Ui = s.Ui with { ConfirmExit = v } }))
        );
        AddCard(
            T("Сброс конфигурации", "Reset configuration"),
            Btn(T("Сбросить настройки и перезапустить", "Reset settings and restart"), async () => await ConfirmResetConfiguration()),
            Paragraph(T(
                    "Текущая конфигурация будет сброшена. Пресеты и доступы API/OBS сохранятся.",
                    "The current configuration will be reset. Presets and API/OBS access will be preserved."
                ))
        );
        body.Children.Add(Btn(T("Завершить приложение", "Exit application"), async () => await RequestClose()));
    }

    void LoadVideo(string path)
    {
        backgroundPlayer.Close();
        if (attachmentVideos.Count == 0)
            mediaTimer.Stop();
        if (path == "")
            return;
        try
        {
            if (!File.Exists(path))
                throw new FileNotFoundException("Background video missing", path);
            backgroundPlayer.IsMuted = true;
            backgroundPlayer.Open(new Uri(path));
            backgroundPlayer.Play();
            mediaTimer.Start();
        }
        catch (Exception e)
        {
            modelStatus.Text = e.Message;
        }
    }

    void VideoTick()
    {
        AttachmentVideoTick();
        if (backgroundPlayer.NaturalVideoWidth == 0 || backgroundPlayer.NaturalVideoHeight == 0)
            return;
        int w = Math.Min(1920, backgroundPlayer.NaturalVideoWidth), h = (int)(w * (double)backgroundPlayer.NaturalVideoHeight / backgroundPlayer.NaturalVideoWidth);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
            dc.DrawVideo(backgroundPlayer, new Rect(0, 0, w, h));
        var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var bytes = new byte[w * h * 4];
        bitmap.CopyPixels(bytes, w * 4, 0);
        pipeline.SetVideoBackground(new(0, Clock.Ms, DateTimeOffset.UtcNow, w, h, bytes));
    }

    public async Task UiSmoke(string imagePath, string? faceFixture = null)
    {
        var original = pipeline.Settings;
        if (smokeMode && (!modeCache.ContainsKey("demo") || modeQueryCount != 0))
            throw new InvalidOperationException("Automatic camera capability query did not complete");
        foreach (var id in ids)
        {
            page = id;
            BuildPage();
            UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }

        async Task Capture(FrameworkElement element, string suffix)
        {
            await Task.Delay(100);
            void Invalidate(DependencyObject node)
            {
                if (node is UIElement ui)
                    ui.InvalidateVisual();
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                    Invalidate(VisualTreeHelper.GetChild(node, i));
            }

            Invalidate(element);
            element.UpdateLayout();
            if (element == this && inlinePreview?.Visibility == Visibility.Visible)
            {
                var point = inlinePreview.TranslatePoint(new Point(), this);
                if (!inlinePreview.IsVisible || point.Y < 0 || point.Y + inlinePreview.ActualHeight > ActualHeight)
                    throw new InvalidOperationException("Sidebar preview is outside the window");
            }

            var bitmap = new RenderTargetBitmap((int)element.ActualWidth, (int)element.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(element);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.ChangeExtension(imagePath, suffix + ".png"));
            encoder.Save(file);
        }

        foreach (var theme in new[] {
            "light",
            "dark"
        }

        )
        {
            pipeline.Update(original with
            {
                Ui = original.Ui with
                {
                    Theme = theme
                }
            });
            page = "camera";
            BuildShell();
            UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            await Capture(this, theme);
        }

        page = "effects";
        expandedEffects.Clear();
        BuildPage();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        await Capture(this, "effects");
        expandedEffects.Add("chromatic");
        BuildPage();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        await Capture(this, "effect-expanded");
        pipeline.Update(original with
        {
            Effects = []
        });
        BuildPage();
        effectAddButton?.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (openEffectMenu != null)
        {
            await Capture(openEffectMenu, "effect-menu");
            openEffectMenu.IsOpen = false;
        }

        pipeline.Update(original);
        await EffectSmoke(faceFixture, Capture);
        await PresenceSmoke(Capture);
        await OutputGeometrySmoke(Capture);
        foreach (var module in new[] {
            "face",
            "hands",
            "pose"
        }

        )
        {
            page = module;
            BuildPage();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            await Capture(this, "tracking-" + module);
        }

        IEnumerable<FrameworkElement> Elements(DependencyObject node)
        {
            if (node is FrameworkElement element)
                yield return element;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                foreach (var child in Elements(VisualTreeHelper.GetChild(node, i)))
                    yield return child;
        }

        foreach (var module in new[] {
            "face",
            "hands",
            "pose"
        }

        )
        {
            page = module;
            BuildPage();
            UpdateLayout();
            var cards = Elements(body).OfType<Border>().Where(e => e.Name == "GestureCard").ToArray();
            if (cards.Length != RecognitionCatalog.Gestures(module).Length || !Elements(body).Any(e => e.Name == "AddRecognitionRule"))
                throw new InvalidOperationException("Built-in gestures are not shown automatically");
            var advanced = (Expander)Elements(body).Single(e => e.Name == "RecognitionAdvanced");
            if (advanced.IsExpanded)
                throw new InvalidOperationException("Advanced settings are not collapsed by default");
            if (recognitionFooter?.IsVisible != true || Elements(pageScroll!).Contains(recognitionFooter))
                throw new InvalidOperationException("Live status is not outside the page scroller");
            var footerY = recognitionFooter.TranslatePoint(new Point(), this).Y;
            var editor = cards[0];
            ((Button)Elements(editor).Single(e => e.Name == "GestureHeader")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            UpdateLayout();
            pageScroll!.ScrollToEnd();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            UpdateLayout();
            if (Math.Abs(recognitionFooter.TranslatePoint(new Point(), this).Y - footerY) > .5)
                throw new InvalidOperationException("Live status moved when the page scrolled");
            await Capture(this, "rule-" + module);
            var name = (TextBox)Elements(editor).First(e => e.Name == "RecognitionEventName");
            var ruleId = (string)name.Tag;
            name.Text = "bad name";
            if (pipeline.Settings.RecognitionRules.Single(r => r.Id == ruleId).EventName == "bad name")
                throw new InvalidOperationException("Invalid event name was stored");
            name.Text = module + "_demo";
            if (pipeline.Settings.RecognitionRules.Single(r => r.Id == ruleId).EventName != module + "_demo")
                throw new InvalidOperationException("Event name did not save");
            var eye = (Button)Elements(editor).Single(e => e.Name == "GestureEye");
            eye.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (pipeline.Settings.RecognitionRules.Single(r => r.Id == ruleId).Enabled)
                throw new InvalidOperationException("Gesture eye did not disable events");
            eye.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            advanced.IsExpanded = true;
            pageScroll.ScrollToHome();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            await Capture(this, "advanced-" + module);
        }

        pipeline.Update(original);
        await GestureFeedbackSmoke(Capture);
        await MediaSmoke(imagePath, faceFixture, Capture);
        page = "presets";
        BuildPage();
        UpdateLayout();
        await Capture(this, "presets");
        var presetActions = (StackPanel)Elements(body).Single(e => e.Name == "PresetActions");
        if (presetActions.Orientation != Orientation.Horizontal || presetActions.Children.OfType<Button>().Select(b => b.TranslatePoint(new Point(), presetActions).Y).Distinct().Count() != 1)
            throw new InvalidOperationException("Preset buttons do not share a row");
        if (captureButton?.HorizontalAlignment != HorizontalAlignment.Stretch || detachButton?.HorizontalAlignment != HorizontalAlignment.Stretch)
            throw new InvalidOperationException("Preview actions are not full width");
        var savedWidth = Width;
        Width = MinWidth;
        page = "presets";
        BuildPage();
        UpdateLayout();
        var compactActions = (StackPanel)Elements(body).Single(e => e.Name == "PresetActions");
        if (compactActions.Children.OfType<FrameworkElement>().Sum(e => e.ActualWidth + e.Margin.Left + e.Margin.Right) > compactActions.ActualWidth + 1)
            throw new InvalidOperationException("Preset buttons overflow at minimum window width");
        await Capture(this, "presets-compact");
        Width = savedWidth;
        page = "camera";
        BuildPage();
        UpdateLayout();
        var deviceRow = (Grid)Elements(body).Single(e => e.Name == "CameraDeviceRow");
        if (deviceRow.Children.Count != 2 || !deviceRow.Children.OfType<Button>().Any(b => b.Name == "RefreshCameraDevices" && Grid.GetColumn(b) == 1))
            throw new InvalidOperationException("Device refresh is not beside the selector");
        var handFixture = faceFixture == null ? null : Path.Combine(Path.GetDirectoryName(Path.GetFullPath(faceFixture))!, "thumb_up.jpg");
        if (handFixture != null && File.Exists(handFixture))
        {
            var photo = new BitmapImage(new Uri(handFixture));
            var formatted = new FormatConvertedBitmap(photo, PixelFormats.Bgra32, null, 0);
            var pixels = new byte[formatted.PixelWidth * formatted.PixelHeight * 4];
            formatted.CopyPixels(pixels, formatted.PixelWidth * 4, 0);
            using var model = new HandInference(id => new Microsoft.ML.OnnxRuntime.InferenceSession(TrackingEngine.ModelPath(id)));
            var result = model.Process(
                new(1, Clock.Ms, DateTimeOffset.UtcNow, formatted.PixelWidth, formatted.PixelHeight, pixels),
                "ui-hands",
                new()
                {
                    Models = new(Hands: true)
                }
            );
            if (result.Hands.Length != 1 || result.Hands[0].Gesture != "thumbs_up")
                throw new InvalidOperationException("Hand fixture did not recognize thumbs up");
            var view = new PreviewSurface
            {
                Width = 640,
                Height = 640,
                Frame = formatted,
                Hands = result,
                Options = original with
                {
                    Models = new(Hands: true)
                }
            };
            view.Measure(new Size(640, 640));
            view.Arrange(new Rect(0, 0, 640, 640));
            await Capture(view, "hand-thumb");
        }

        var poseFixture = faceFixture == null ? null : Path.Combine(Path.GetDirectoryName(Path.GetFullPath(faceFixture))!, "pose.jpg");
        if (poseFixture != null && File.Exists(poseFixture))
        {
            var photo = new BitmapImage(new Uri(poseFixture));
            var crop = new CroppedBitmap(photo, new Int32Rect(170, 180, 650, 250));
            var formatted = new FormatConvertedBitmap(crop, PixelFormats.Bgra32, null, 0);
            var pixels = new byte[formatted.PixelWidth * formatted.PixelHeight * 4];
            formatted.CopyPixels(pixels, formatted.PixelWidth * 4, 0);
            using var model = new PoseInference(id => new Microsoft.ML.OnnxRuntime.InferenceSession(TrackingEngine.ModelPath(id)));
            var upperPoints = model.Process(new(2, Clock.Ms, DateTimeOffset.UtcNow, formatted.PixelWidth, formatted.PixelHeight, pixels));
            var view = new PreviewSurface
            {
                Width = 780,
                Height = 300,
                Frame = formatted,
                Pose = new(1, "upper-body", 2, Clock.Ms, DateTimeOffset.UtcNow, Clock.Ms, "present", "pose", upperPoints, new()),
                Options = original with
                {
                    Models = new(Pose: true),
                    Ui = original.Ui with
                    {
                        ShowSkeleton = true
                    }
                }
            };
            view.Measure(new Size(780, 300));
            view.Arrange(new Rect(0, 0, 780, 300));
            await Capture(view, "upper-body");
        }

        var backgroundDemo = original with
        {
            Ui = original.Ui with
            {
                Theme = "dark"
            }
        };
        page = "background";
        pipeline.Update(backgroundDemo);
        BuildShell();
        foreach (var mode in new[] {
            "original",
            "transparent",
            "blur",
            "color",
            "image",
            "video"
        }

        )
        {
            pipeline.Update(backgroundDemo with
            {
                Background = new(Mode: mode),
                Models = backgroundDemo.Models with
                {
                    Segmentation = mode != "original"
                }
            });
            BuildPage();
            UpdateLayout();
            var names = Elements(body).Select(e => e.Name).ToHashSet();
            if (names.Contains("BackgroundColor") != (mode == "color") || names.Contains("BackgroundMedia") != (mode is "image" or "video") || names.Contains("BackgroundBlur") != (mode == "blur") || names.Contains("BackgroundMask") != (mode != "original"))
                throw new InvalidOperationException("Irrelevant background controls are visible: " + mode);
            await Capture(this, "background-" + mode);
        }

        pipeline.Update(backgroundDemo with
        {
            Background = new(Mode: "color", Color: "#326FA8")
        });
        BuildPage();
        bool colorAccepted = false;
        var picker = ColorDialog("#326FA8", _ => colorAccepted = true);
        picker.Show();
        await Capture(picker, "color-palette");
        var hex = (TextBox)Elements(picker).Single(e => e.Name == "ColorHex");
        var confirm = (Button)Elements(picker).Single(e => e.Name == "ColorConfirm");
        hex.Text = "#ZZZZZZ";
        if (confirm.IsEnabled)
            throw new InvalidOperationException("Invalid HEX was accepted");
        hex.Text = "#F08020";
        if (!confirm.IsEnabled)
            throw new InvalidOperationException("Valid HEX was rejected");
        picker.Close();
        if (colorAccepted || pipeline.Settings.Background.Color != "#326FA8")
            throw new InvalidOperationException("Closing the color picker applied an unconfirmed color");
        pipeline.Update(backgroundDemo with
        {
            Background = new(Mode: "image", Media: faceFixture ?? "test-image.png")
        });
        BuildPage();
        UpdateLayout();
        ((Button)Elements(body).Single(e => e.Name == "ClearBackgroundMedia")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (pipeline.Settings.Background.Media != "")
            throw new InvalidOperationException("Remove media did not clear the selection");
        pipeline.Update(backgroundDemo with
        {
            Ui = backgroundDemo.Ui with
            {
                Theme = "light"
            },
            Background = new(Mode: "color", Color: "#326FA8")
        });
        BuildShell();
        await Capture(this, "background-color-light");
        var lightPicker = ColorDialog("#326FA8", _ =>
        {
        });
        lightPicker.Show();
        await Capture(lightPicker, "color-palette-light");
        lightPicker.Close();
        pipeline.Update(backgroundDemo);
        page = "tracking";
        BuildShell();
        ToggleDetached();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        if (previewWindow != null)
        {
            await Capture(previewWindow, "detached");
            ToggleDetached();
        }

        var dialog = AccessDialog(new("test", "Demo integration", "read", "A1B2-C3D4", DateTimeOffset.UtcNow.AddMinutes(2)));
        dialog.Show();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        await Capture(dialog, "access-dialog");
        dialog.Close();
        // Synthetic fixture only, to visually verify skeleton geometry without using a camera.
        var bytes = new byte[640 * 360 * 4];
        for (int i = 0; i < bytes.Length; i += 4)
        {
            bytes[i] = 45;
            bytes[i + 1] = 38;
            bytes[i + 2] = 30;
            bytes[i + 3] = 255;
        }

        var image = BitmapSource.Create(640, 360, 96, 96, PixelFormats.Bgra32, null, bytes, 640 * 4);
        image.Freeze();
        var points = new[] {
            new Keypoint("nose", .5f, .2f, 1),
            new("left_eye", .48f, .18f, 1),
            new("right_eye", .52f, .18f, 1),
            new("left_ear", .45f, .2f, 1),
            new("right_ear", .55f, .2f, 1),
            new("left_shoulder", .4f, .35f, 1),
            new("right_shoulder", .6f, .35f, 1),
            new("left_elbow", .3f, .25f, 1),
            new("right_elbow", .7f, .5f, 1),
            new("left_wrist", .25f, .1f, 1),
            new("right_wrist", .7f, .65f, 1),
            new("left_hip", .44f, .6f, 1),
            new("right_hip", .56f, .6f, 1),
            new("left_knee", .42f, .78f, 1),
            new("right_knee", .58f, .78f, 1),
            new("left_ankle", .4f, .95f, 1),
            new("right_ankle", .6f, .95f, 1)
        };
        var fixture = new PreviewSurface
        {
            Width = 640,
            Height = 360,
            Frame = image,
            Options = original with
            {
                Models = new(Pose: true),
                Ui = original.Ui with
                {
                    ShowSkeleton = true
                }
            },
            Pose = new(1, "fixture", 1, Clock.Ms, DateTimeOffset.UtcNow, Clock.Ms, "present", "pose", points, new())
        };
        fixture.Measure(new Size(640, 360));
        fixture.Arrange(new Rect(0, 0, 640, 360));
        await Capture(fixture, "synthetic-skeleton");
        if (faceFixture != null)
        {
            var photo = new BitmapImage(new Uri(Path.GetFullPath(faceFixture)));
            var formatted = new FormatConvertedBitmap(photo, PixelFormats.Bgra32, null, 0);
            var pixels = new byte[formatted.PixelWidth * formatted.PixelHeight * 4];
            formatted.CopyPixels(pixels, formatted.PixelWidth * 4, 0);
            using var model = new FaceInference(id => new Microsoft.ML.OnnxRuntime.InferenceSession(TrackingEngine.ModelPath(id)));
            var result = model.Process(
                new(1, Clock.Ms, DateTimeOffset.UtcNow, formatted.PixelWidth, formatted.PixelHeight, pixels),
                "ui-fixture",
                new()
                {
                    Models = new(Face: true)
                }
            );
            if (result.State != "present")
                throw new InvalidOperationException("Face fixture did not produce a face");
            var view = new PreviewSurface
            {
                Width = 640,
                Height = 640,
                Frame = formatted,
                Face = result,
                Options = original with
                {
                    Models = new(Face: true),
                    Ui = original.Ui with
                    {
                        ShowFaceLandmarks = true
                    }
                }
            };
            view.Measure(new Size(640, 640));
            view.Arrange(new Rect(0, 0, 640, 640));
            await Capture(view, "face-portrait");
        }

        pipeline.Update(original);
        await ReleaseSmoke(Capture);
        await CropEditorSmoke(Capture);
        await GuideSmoke(Capture);
        await WorkflowSmoke(Capture);
        await ResetSmoke(Capture);
        await ClosingSmoke(imagePath);
    }

    public async Task Exit()
    {
        if (closing)
            return;
        closing = true;
        try
        {
            await captureChangeTask;
            await virtualActionTask;
        }
        catch
        {
        }

        if (rememberRuntimeOnExit)
            pipeline.Update(pipeline.Settings with
            {
                Ui = VirtualCameraResume.Remember(pipeline.Settings.Ui, virtualCamera.Registered, pipeline.Wanted)
            });
        applicationStop.Cancel();
        ClearGestureIndicators();
        previewWindow?.Close();
        timer.Stop();
        mediaTimer.Stop();
        saveTimer.Stop();
        backgroundPlayer.Close();
        CloseAttachmentVideos();
        try
        {
            store.Save(pipeline.Settings);
            await virtualCamera.DisposeAsync();
            await server.DisposeAsync();
            await pipeline.DisposeAsync();
        }
        finally
        {
            tray.Visible = false;
            var trayImage = tray.Icon;
            tray.Icon = null;
            tray.Dispose();
            trayImage?.Dispose();
            exiting = true;
            Close();
            System.Windows.Application.Current.Shutdown();
        }
    }
}
