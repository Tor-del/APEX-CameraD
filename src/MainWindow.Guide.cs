using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ApexCamera;

public sealed partial class MainWindow
{
    Window? guideWindow;
    bool welcomeScheduled;

    void ShowWelcomeIfNeeded()
    {
        if (smokeMode || closing || !StartupReady.IsCompletedSuccessfully || welcomeScheduled || store.WelcomeSeen || !IsVisible || WindowState == WindowState.Minimized)
            return;
        welcomeScheduled = true;
        ShowGuide(true);
    }

    void ShowGuide(bool firstRun = false)
    {
        if (closing)
            return;
        if (guideWindow != null)
        {
            guideWindow.Activate();
            return;
        }

        var dialog = GuideDialog();
        guideWindow = dialog;
        try
        {
            dialog.ShowDialog();
            if (firstRun)
                store.CompleteWelcome();
        }
        finally
        {
            guideWindow = null;
        }
    }

    Window GuideDialog()
    {
        string[] titles = [T("Добро пожаловать в APEX CameraD", "Welcome to APEX CameraD"), T("1. Подключите камеру", "1. Connect your camera"), T("2. Добавьте постэффекты", "2. Add post-effects"), T("3. Настройте фон", "3. Choose a background"), T("4. Передайте изображение в OBS", "4. Send video to OBS")];
        string[] descriptions = [T(
            "Добавляйте эффекты к изображению камеры, меняйте фон и передавайте результат в OBS. Для начала достаточно четырёх шагов.",
            "Add effects to your camera, change the background and send the result to OBS. Get started in four steps."
        ), T(
            "Откройте «Камера» и выберите устройство. После выбора камера запустится автоматически. При необходимости выберите разрешение и FPS; результат виден в предпросмотре слева.",
            "Open Camera and select your device. Capture starts automatically after you choose it. Adjust resolution and FPS if needed; the preview is on the left."
        ), T(
            "Откройте «Постэффекты» → «Добавить эффект». Попробуйте VHS, сепию и зерно плёнки. Нажмите заголовок эффекта, чтобы открыть ползунки. Глаз включает и выключает эффект, корзина удаляет его.",
            "Open Effects → Add effect. Try VHS, Sepia and Film grain. Click an effect title to reveal its sliders. The eye toggles an effect; the bin removes it."
        ), T(
            "Откройте «Фон» и выберите «Прозрачный». Приложение автоматически отделит человека от фона. Вместо прозрачности можно выбрать цвет, изображение, видео или размытие.",
            "Open Background and choose Transparent. The app automatically separates the person from the background. You can also choose a color, image, video or blur."
        ), T(
            "Откройте «Вывод в OBS», включите браузерный вывод и нажмите значок копирования рядом со ссылкой. В OBS: «Источники» → «+» → «Браузер». Вставьте ссылку в поле URL. Укажите ширину и высоту выбранного разрешения камеры. Для передачи изображения APEX CameraD должен оставаться запущенным.",
            "Open OBS output, enable browser output and click Copy beside the link. In OBS: Sources → + → Browser. Paste the link into URL. Set Width and Height to your selected camera resolution. Keep APEX CameraD running while sending video."
        )];
        string[] clips = ["", "camera", "effects", "background", "obs"];
        var area = SystemParameters.WorkArea;
        var dialog = new Window
        {
            Name = "GettingStartedDialog",
            Title = T("Как начать пользоваться", "Getting started"),
            Owner = this,
            Width = Math.Min(1020, area.Width - 40),
            Height = Math.Min(850, area.Height - 40),
            MinWidth = 640,
            MinHeight = 540,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = surface,
            Foreground = foreground,
            FontFamily = FontFamily,
            FontSize = 14,
            Resources = Resources,
            ShowInTaskbar = false
        };
        StyleTitleBar(dialog);
        AppIcon.Apply(dialog);
        var layout = new Grid
        {
            Margin = new Thickness(24)
        };
        layout.RowDefinitions.Add(new()
        {
            Height = GridLength.Auto
        });
        layout.RowDefinitions.Add(new()
        {
            Height = new GridLength(1, GridUnitType.Star)
        });
        layout.RowDefinitions.Add(new()
        {
            Height = GridLength.Auto
        });
        var title = Heading("", 25);
        layout.Children.Add(title);
        var content = new Grid();
        content.RowDefinitions.Add(new()
        {
            Height = GridLength.Auto
        });
        content.RowDefinitions.Add(new()
        {
            Height = new GridLength(1, GridUnitType.Star)
        });
        var description = Paragraph("");
        description.FontSize = 15;
        description.LineHeight = 23;
        description.Margin = new Thickness(0, 0, 0, 16);
        content.Children.Add(description);
        var mediaGrid = new Grid
        {
            Background = Brushes.Black,
            ClipToBounds = true
        };
        mediaGrid.ToolTip = T("Дважды нажмите, чтобы развернуть окно", "Double-click to maximize the window");
        mediaGrid.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount == 2)
                dialog.WindowState = dialog.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        };
        Grid.SetRow(mediaGrid, 1);
        content.Children.Add(mediaGrid);
        var poster = new Image
        {
            Stretch = Stretch.Uniform
        };
        mediaGrid.Children.Add(poster);
        var video = new MediaElement
        {
            Name = "GuideVideo",
            LoadedBehavior = MediaState.Manual,
            UnloadedBehavior = MediaState.Close,
            IsMuted = true,
            Volume = 0,
            Stretch = Stretch.Uniform
        };
        mediaGrid.Children.Add(video);
        var mediaError = new TextBlock
        {
            Foreground = Brushes.White,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(20),
            VerticalAlignment = VerticalAlignment.Bottom,
            Visibility = Visibility.Collapsed
        };
        mediaGrid.Children.Add(mediaError);
        Grid.SetRow(content, 1);
        layout.Children.Add(content);
        var footer = new Grid
        {
            Margin = new Thickness(0, 16, 0, 0)
        };
        footer.ColumnDefinitions.Add(new()
        {
            Width = new GridLength(1, GridUnitType.Star)
        });
        footer.ColumnDefinitions.Add(new()
        {
            Width = GridLength.Auto
        });
        footer.ColumnDefinitions.Add(new()
        {
            Width = GridLength.Auto
        });
        footer.ColumnDefinitions.Add(new()
        {
            Width = GridLength.Auto
        });
        var position = new TextBlock
        {
            Name = "GuidePosition",
            Foreground = muted,
            VerticalAlignment = VerticalAlignment.Center
        };
        footer.Children.Add(position);
        int step = 0;
        bool playing = false;
        var playback = Btn("", () =>
        {
        });
        playback.Name = "GuidePlayback";
        var back = Btn(T("Назад", "Back"), () =>
        {
        });
        back.Name = "GuideBack";
        var next = Btn("", () =>
        {
        });
        next.Name = "GuideNext";
        foreach (var (button, column) in new[] {
            (playback, 1),
            (back, 2),
            (next, 3)
        }

        )
        {
            button.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(button, column);
            footer.Children.Add(button);
        }

        Grid.SetRow(footer, 2);
        layout.Children.Add(footer);
        void PlaybackLabel() => playback.Content = playing ? T("Пауза", "Pause") : T("Воспроизвести", "Play");
        void Render()
        {
            video.Stop();
            video.Close();
            video.Source = null;
            playing = false;
            title.Text = titles[step];
            description.Text = descriptions[step];
            position.Text = step == 0 ? T("Начало", "Welcome") : $"{step} / 4";
            back.IsEnabled = step > 0;
            next.Content = step == 4 ? T("Готово", "Done") : step == 0 ? T("Начать", "Start") : T("Далее", "Next");
            playback.Visibility = step == 0 ? Visibility.Collapsed : Visibility.Visible;
            mediaError.Visibility = Visibility.Collapsed;
            poster.Visibility = Visibility.Visible;
            if (step == 0)
            {
                poster.Source = SourceSlate.Brand();
                video.Visibility = Visibility.Collapsed;
                return;
            }

            var folder = Path.Combine(AppContext.BaseDirectory, "Assets", "Guide", pipeline.Settings.Ui.Language);
            var imagePath = Path.Combine(folder, clips[step] + ".png");
            poster.Source = File.Exists(imagePath) ? new BitmapImage(new Uri(imagePath)) : null;
            var videoPath = Path.Combine(folder, clips[step] + ".mp4");
            if (!File.Exists(videoPath))
            {
                video.Visibility = Visibility.Collapsed;
                playback.IsEnabled = false;
                mediaError.Text = T("Демонстрация недоступна. Следуйте инструкции выше.", "Demo unavailable. Follow the instructions above.");
                mediaError.Visibility = Visibility.Visible;
                return;
            }

            playback.IsEnabled = true;
            video.Visibility = Visibility.Visible;
            video.Source = new Uri(videoPath);
            playing = pipeline.Settings.Ui.Animations;
            PlaybackLabel();
            if (playing)
                video.Play();
            else
            {
                video.Play();
                video.Pause();
            }
        }

        playback.Click += (_, _) =>
        {
            playing = !playing;
            if (playing)
                video.Play();
            else
                video.Pause();
            PlaybackLabel();
        };
        back.Click += (_, _) =>
        {
            if (step > 0)
            {
                step--;
                Render();
            }
        };
        next.Click += (_, _) =>
        {
            if (step == 4)
            {
                dialog.Close();
                return;
            }

            step++;
            Render();
        };
        video.MediaOpened += (_, _) => poster.Visibility = Visibility.Collapsed;
        video.MediaEnded += (_, _) =>
        {
            if (playing)
            {
                video.Position = TimeSpan.Zero;
                video.Play();
            }
        };
        video.MediaFailed += (_, _) =>
        {
            poster.Visibility = Visibility.Visible;
            mediaError.Text = T("Не удалось воспроизвести демонстрацию. Следуйте инструкции выше.", "The demo could not be played. Follow the instructions above.");
            mediaError.Visibility = Visibility.Visible;
        };
        dialog.Content = layout;
        dialog.Loaded += (_, _) => Render();
        dialog.Closed += (_, _) =>
        {
            video.Stop();
            video.Close();
        };
        return dialog;
    }
}
