using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace ApexCamera;

public sealed partial class MainWindow
{
    Border? cameraNotice;
    TextBlock? cameraNoticeText;
    string? notifiedCameraError;
    Border? recognitionFooter;
    ScrollViewer? pageScroll;
    Button? captureButton, detachButton;
    Border? inlinePreview;

    void BuildShell()
    {
        bool dark = pipeline.Settings.Ui.Theme == "dark";
        if (pipeline.Settings.Ui.Theme == "system")
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                dark = key?.GetValue("AppsUseLightTheme") is int v && v == 0;
            }
            catch
            {
            }

        surface = new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark ? "#202020" : "#F3F3F3"));
        card = new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark ? "#2D2D2D" : "#FFFFFF"));
        foreground = dark ? Brushes.WhiteSmoke : Brushes.Black;
        muted = dark ? Brushes.LightGray : Brushes.DimGray;
        accent = new SolidColorBrush(SystemParameters.WindowGlassColor);
        if (SystemParameters.HighContrast)
        {
            surface = SystemColors.WindowBrush;
            card = SystemColors.ControlBrush;
            foreground = SystemColors.WindowTextBrush;
            muted = foreground;
            accent = SystemColors.HighlightBrush;
        }

        Resources.MergedDictionaries.Clear();
        Resources["ApexSurface"] = surface;
        Resources["ApexCard"] = card;
        Resources["ApexText"] = foreground;
        Resources["ApexAccent"] = accent;
        Resources["ApexBorder"] = new SolidColorBrush(dark ? Color.FromRgb(75, 75, 75) : Color.FromRgb(208, 208, 208));
        Resources["ApexHover"] = new SolidColorBrush(dark ? Color.FromRgb(61, 61, 61) : Color.FromRgb(234, 234, 234));
        Resources["ApexMuted"] = muted;
        Brush ColorBrush(string value) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
        Resources["ApexControl"] = ColorBrush(dark ? "#353535" : "#FBFBFB");
        Resources["ApexControlFocus"] = ColorBrush(dark ? "#202020" : "#FFFFFF");
        Resources["ApexControlBorder"] = ColorBrush(dark ? "#555555" : "#C4C4C4");
        Resources["ApexControlUnderline"] = ColorBrush(dark ? "#9A9A9A" : "#8A8A8A");
        Resources["ApexPopup"] = ColorBrush(dark ? "#2B2B2B" : "#F9F9F9");
        Resources["ApexSelection"] = new SolidColorBrush(((SolidColorBrush)accent).Color)
        {
            Opacity = .24
        };
        Resources["ApexAccentText"] = Brushes.White;
        Resources["ApexPopupAnimation"] = pipeline.Settings.Ui.Animations && SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast ? System.Windows.Controls.Primitives.PopupAnimation.Fade : System.Windows.Controls.Primitives.PopupAnimation.None;
        if (SystemParameters.HighContrast)
        {
            foreach (var key in new[] {
                "ApexControl",
                "ApexControlFocus",
                "ApexPopup"
            }

            )
                Resources[key] = SystemColors.ControlBrush;
            Resources["ApexControlBorder"] = SystemColors.ControlTextBrush;
            Resources["ApexAccentText"] = SystemColors.HighlightTextBrush;
        }

        if (!SystemParameters.HighContrast)
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/APEX CameraD;component/Themes/Fluent.xaml", UriKind.Relative) });
        Background = surface;
        Foreground = foreground;
        StyleTitleBar(this);
        if (preview.Parent is Border old)
            old.Child = null;
        if (status.Parent is Panel oldPanel)
            oldPanel.Children.Remove(status);
        if (body.Parent is ScrollViewer oldScroll)
            oldScroll.Content = null;
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new()
        {
            Width = new GridLength(282)
        });
        grid.ColumnDefinitions.Add(new()
        {
            Width = new GridLength(1, GridUnitType.Star)
        });
        var sidebar = new DockPanel
        {
            Margin = new Thickness(14, 16, 12, 10),
            LastChildFill = true
        };
        var brand = new StackPanel
        {
            Margin = new Thickness(8, 0, 0, 10)
        };
        brand.Children.Add(new TextBlock { Text = "APEX CameraD", FontSize = 23, FontWeight = FontWeights.SemiBold });
        brand.Children.Add(new TextBlock { Text = T("Камера и эффекты", "Camera & effects"), Foreground = muted, Margin = new Thickness(0, 4, 0, 0) });
        DockPanel.SetDock(brand, Dock.Top);
        sidebar.Children.Add(brand);
        nav = new();
        string[] names = [T("Камера", "Camera"), T("Постэффекты", "Effects"), T("Фон", "Background"), T("Распознавание лица", "Face recognition"), T("Распознавание жестов", "Hand gestures"), T("Положение тела", "Body landmarks"), T("Уход и возвращение", "Leaving and returning"), T("Вывод в OBS", "OBS output"), T("Виртуальная камера", "Virtual camera"), T("API и подключения", "API & connections"), T("Пресеты", "Presets"), T("Настройки", "Settings"), T("Как пользоваться", "How to use"), T("О приложении", "About")];
        string[] glyphs = ["\uE714", "\uE771", "\uE790", "\uE77B", "\uE8D7", "\uE77B", "\uE77B", "\uE714", "\uE714", "\uE774", "\uE8F1", "\uE713", "\uE897", "\uE946"];
        for (int i = 0; i < ids.Length; i++)
        {
            var id = ids[i];
            var button = Btn(
                names[i],
                () =>
                {
                    if (id == "guide")
                    {
                        ShowGuide();
                        return;
                    }

                    page = id;
                    BuildPage();
                    pageScroll?.ScrollToHome();
                }
            );
            button.MinHeight = 38;
            button.Padding = new Thickness(10, 7, 10, 7);
            button.VerticalContentAlignment = VerticalAlignment.Center;
            button.Margin = new Thickness(0, 0, 0, 1);
            button.BorderThickness = new Thickness(0);
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            var content = new Grid
            {
                VerticalAlignment = VerticalAlignment.Center
            };
            content.ColumnDefinitions.Add(new()
            {
                Width = new GridLength(28)
            });
            content.ColumnDefinitions.Add(new()
            {
                Width = GridLength.Auto
            });
            var icon = NavigationIcon(glyphs[i], names[i]);
            content.Children.Add(icon);
            var label = new TextBlock
            {
                Text = names[i],
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(label, 1);
            content.Children.Add(label);
            button.Content = content;
            button.Tag = id;
            nav.Children.Add(button);
        }

        var menuScroll = new ScrollViewer
        {
            Content = nav,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        var lower = new StackPanel
        {
            Margin = new Thickness(0, 8, 0, 0)
        };
        var previewHeading = Heading(T("Предпросмотр", "Preview"), 16);
        previewHeading.Margin = new Thickness(0, 0, 0, 8);
        lower.Children.Add(previewHeading);
        preview.DoubleClicked = ToggleDetached;
        inlinePreview = new Border
        {
            Child = preview,
            Height = 144,
            Margin = new Thickness(0, 0, 0, 8),
            CornerRadius = new CornerRadius(7),
            Visibility = previewWindow == null ? Visibility.Visible : Visibility.Collapsed
        };
        lower.Children.Add(inlinePreview);
        status.Foreground = muted;
        status.FontSize = 12;
        status.MaxHeight = 130;
        status.ToolTip = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 450
        };
        ((TextBlock)status.ToolTip).SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(TextBlock.Text)) { Source = status });
        status.Margin = new Thickness(2, 0, 0, 6);
        lower.Children.Add(status);
        captureButton = Btn("", async () => await ToggleCapture());
        captureButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        captureButton.Background = accent;
        captureButton.Foreground = Brushes.White;
        lower.Children.Add(captureButton);
        detachButton = Btn("", ToggleDetached);
        detachButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        lower.Children.Add(detachButton);
        DockPanel.SetDock(lower, Dock.Bottom);
        sidebar.Children.Add(lower);
        sidebar.Children.Add(menuScroll);
        grid.Children.Add(sidebar);
        var contentHost = new DockPanel
        {
            Margin = new Thickness(18, 24, 16, 16),
            LastChildFill = true
        };
        var notices = new StackPanel();
        notices.Children.Add(ObsSuccessNotice());
        cameraNoticeText = new TextBlock();
        retryCaptureButton = Btn(T("Повторить", "Retry"), async () => await RetryCapture());
        retryCaptureButton.Name = "RetryCapture";
        cameraNotice = ErrorNotice("CameraAccessNotice", cameraNoticeText, retryCaptureButton);
        notices.Children.Add(cameraNotice);
        virtualNoticeText = new TextBlock();
        updateVirtualButton = Btn(
            "",
            async () =>
            {
                if (virtualCamera.Registered && !virtualCamera.Installed)
                    await RepairVirtualCamera();
                else
                {
                    page = "vcam";
                    BuildPage();
                    pageScroll?.ScrollToHome();
                }
            }
        );
        updateVirtualButton.Name = "UpdateVirtualComponent";
        virtualNotice = ErrorNotice("VirtualComponentNotice", virtualNoticeText, updateVirtualButton);
        notices.Children.Add(virtualNotice);
        DockPanel.SetDock(notices, Dock.Bottom);
        contentHost.Children.Add(notices);
        recognitionFooter = new Border
        {
            Name = "RecognitionFooter",
            Visibility = Visibility.Collapsed,
            Background = card,
            CornerRadius = new CornerRadius(8),
            BorderBrush = (Brush)Resources["ApexBorder"],
            BorderThickness = new Thickness(1),
            Padding = new Thickness(16, 10, 16, 12),
            Margin = new Thickness(0, 10, 12, 0)
        };
        DockPanel.SetDock(recognitionFooter, Dock.Bottom);
        contentHost.Children.Add(recognitionFooter);
        pageScroll = new ScrollViewer
        {
            Content = body,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(0, 0, 12, 0)
        };
        contentHost.Children.Add(pageScroll);
        Grid.SetColumn(contentHost, 1);
        grid.Children.Add(contentHost);
        Content = grid;
        BuildPage();
        if (previewWindow != null)
        {
            previewWindow.Background = surface;
            previewWindow.Foreground = foreground;
            StyleTitleBar(previewWindow);
        }
    }

    Image NavigationIcon(string glyph, string label)
    {
        // Align the visible glyph, excluding the icon font's asymmetric line spacing.
        var text = new FormattedText(
            glyph,
            System.Globalization.CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            new Typeface("Segoe Fluent Icons, Segoe MDL2 Assets"),
            16,
            foreground,
            VisualTreeHelper.GetDpi(this).PixelsPerDip
        );
        var shape = text.BuildGeometry(new Point());
        var caption = new FormattedText(
            label,
            System.Globalization.CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            new Typeface(FontFamily, FontStyle, FontWeight, FontStretch),
            FontSize,
            foreground,
            VisualTreeHelper.GetDpi(this).PixelsPerDip
        );
        var captionBounds = caption.BuildGeometry(new Point()).Bounds;
        double offset = captionBounds.Top + captionBounds.Height / 2 - caption.Height / 2;
        return new Image
        {
            Source = new DrawingImage(new GeometryDrawing(foreground, null, shape)),
            Width = shape.Bounds.Width,
            Height = shape.Bounds.Height,
            RenderTransform = new TranslateTransform(0, offset),
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left
        };
    }

    async Task ToggleCapture()
    {
        if (starting || modeQueryCount > 0)
            return;
        starting = true;
        UpdateStatus();
        try
        {
            if (pipeline.Wanted)
                await pipeline.Stop();
            else
            {
                await pipeline.Start();
                if (pipeline.AvailableModes.Length > 0)
                    modeCache[pipeline.CaptureDeviceId] = pipeline.AvailableModes;
            }

            cameraModesRefresh?.Invoke();
        }
        finally
        {
            starting = false;
            UpdateStatus();
        }
    }
}
