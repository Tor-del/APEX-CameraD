using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ApexCamera;

public sealed partial class MainWindow
{
    void OpenCropEditor(bool source, RawFrame? fixture = null)
    {
        var settings = pipeline.Settings;
        var crop = source ? (settings.SourceCrop with
        {
            Enabled = true
        }

        ) : settings.SourceCrop;
        var image = settings.Image;
        int rawWidth = fixture?.Width ?? pipeline.Actual?.Width ?? settings.Camera.Width, rawHeight = fixture?.Height ?? pipeline.Actual?.Height ?? settings.Camera.Height;
        var initialSize = source ? (rawWidth, rawHeight) : crop.OutputSize(rawWidth, rawHeight);
        int width = initialSize.Item1, height = initialSize.Item2;
        var dialog = SimpleDialog(T(source ? "Обрезка источника" : "Кадрирование", source ? "Source crop" : "Framing"), out var panel);
        dialog.Width = Math.Min(900, SystemParameters.WorkArea.Width - 32);
        dialog.MaxWidth = SystemParameters.WorkArea.Width - 32;
        dialog.MaxHeight = SystemParameters.WorkArea.Height - 32;
        panel.Margin = new Thickness(24, 20, 24, 12);
        var shell = new DockPanel();
        var footer = new Grid
        {
            Margin = new Thickness(24, 14, 24, 20)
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
        var footerHost = new Border
        {
            BorderBrush = (Brush)Resources["ApexBorder"],
            BorderThickness = new Thickness(0, 1, 0, 0),
            Child = footer
        };
        DockPanel.SetDock(footerHost, Dock.Bottom);
        shell.Children.Add(footerHost);
        shell.Children.Add(new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        dialog.Content = shell;
        panel.Children.Add(Heading(dialog.Title, 24));
        var help = Paragraph(T(
                "Тяните ручки или задайте точные значения. Изменения сохраняются только по кнопке «Применить».",
                "Drag the handles or enter exact values. Changes are saved only when you Apply."
            ));
        help.Margin = new Thickness(0, 0, 0, 14);
        panel.Children.Add(help);
        var editor = new CropEditorSurface
        {
            Height = Math.Clamp(SystemParameters.WorkArea.Height * .31, 180, 300),
            Uniform = !source,
            StandardGuides = source,
            SourceWidth = width,
            SourceHeight = height,
            EmptyMessage = T(
            "Предпросмотр появится после запуска камеры.\nТочные значения можно изменить уже сейчас.",
            "Start the camera to see a preview.\nYou can edit exact values now."
        )
        };
        panel.Children.Add(new Border { CornerRadius = new CornerRadius(8), ClipToBounds = true, Child = editor });
        int draftRotation = image.Rotation;
        bool syncing = false, valid = true, formatChanged = false;
        var inputs = new List<TextBox>();
        var output = new TextBlock
        {
            Foreground = foreground,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 12, 0, 0)
        };
        var validation = Paragraph("");
        validation.Margin = new Thickness(0, 6, 0, 0);
        validation.Foreground = Brushes.IndianRed;
        validation.Visibility = Visibility.Collapsed;
        Button? accept = null;
        ComboBox? outputChoice = null;
        Border? portraitWarning = null;
        bool outputChanged = false;
        string outputKey = source && (crop.KeepOutputSize || crop.OutputResolution == "crop") ? crop.OutputResolution : "auto";
        var row = new Grid
        {
            Margin = new Thickness(0, 14, 0, 0)
        };
        panel.Children.Add(row);
        var labels = source ? new[] {
            T("Слева, пкс", "Left, px"),
            T("Справа, пкс", "Right, px"),
            T("Сверху, пкс", "Top, px"),
            T("Снизу, пкс", "Bottom, px")
        } : new[] {
            T("Масштаб, ×", "Zoom, ×"),
            T("По горизонтали, %", "Horizontal, %"),
            T("По вертикали, %", "Vertical, %")
        };
        foreach (var label in labels)
        {
            int index = inputs.Count;
            row.ColumnDefinitions.Add(new()
            {
                Width = new GridLength(1, GridUnitType.Star)
            });
            var cell = new StackPanel
            {
                Margin = new Thickness(0, 0, index < labels.Length - 1 ? 12 : 0, 0)
            };
            cell.Children.Add(new TextBlock { Text = label, Foreground = muted, Margin = new Thickness(0, 0, 0, 6) });
            var input = new TextBox
            {
                MinHeight = 34,
                VerticalContentAlignment = VerticalAlignment.Center,
                Name = source ? new[] {
                    "EditorLeft",
                    "EditorRight",
                    "EditorTop",
                    "EditorBottom"
                }[index] : new[] {
                    "EditorZoom",
                    "EditorX",
                    "EditorY"
                }[index]
            };
            System.Windows.Automation.AutomationProperties.SetName(input, label);
            inputs.Add(input);
            cell.Children.Add(input);
            Grid.SetColumn(cell, index);
            row.Children.Add(cell);
        }

        SourceCropOptions DraftCrop()
        {
            var r = editor.Selection;
            return new(
                (int)Math.Round(r.X * width),
                (int)Math.Round(r.Y * height),
                (int)Math.Round((1 - r.Right) * width),
                (int)Math.Round((1 - r.Bottom) * height),
                true,
                outputKey != "crop",
                outputKey
            );
        }

        void UpdateOutput()
        {
            if (portraitWarning != null)
            {
                var exact = DraftCrop().OutputSize(width, height);
                portraitWarning.Visibility = outputKey == "crop" && exact.Width < exact.Height ? Visibility.Visible : Visibility.Collapsed;
            }

            var size = source ? DraftCrop().OutputSize(width, height) : (width, height);
            if (!source && draftRotation is 90 or 270)
                size = (size.Item2, size.Item1);
            output.Text = T("Выход: ", "Output: ") + size.Item1 + " × " + size.Item2 + (source && outputKey == "auto" ? T(" · автоматически", " · automatic") : "");
        }

        void ShowValues()
        {
            if (syncing)
                return;
            syncing = true;
            try
            {
                var r = editor.Selection;
                double[] values;
                if (source)
                {
                    var c = DraftCrop();
                    values = [c.Left, c.Right, c.Top, c.Bottom];
                }
                else
                {
                    double zoom = 1 / r.Width, span = 1 - r.Width;
                    values = [zoom, span < .00001 ? 0 : (r.X + r.Width / 2 - .5) * 200 / span, span < .00001 ? 0 : (r.Y + r.Height / 2 - .5) * 200 / span];
                }

                for (int i = 0; i < inputs.Count; i++)
                {
                    string text = values[i].ToString(source ? "0" : "0.##", CultureInfo.InvariantCulture);
                    if (inputs[i].Text != text)
                        inputs[i].Text = text;
                }

                valid = true;
                if (!formatChanged)
                    validation.Visibility = Visibility.Collapsed;
                if (accept != null)
                    accept.IsEnabled = !formatChanged;
                UpdateOutput();
            }
            finally
            {
                syncing = false;
            }
        }

        void ReadValues()
        {
            if (syncing)
                return;
            var v = new double[inputs.Count];
            valid = inputs.Select((box, i) => double.TryParse(box.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v[i]) && double.IsFinite(v[i]))
                .All(x => x);
            if (valid && source)
                valid = v.All(x => x >= 0 && x == Math.Truncate(x)) && v[0] + v[1] <= width - 2 && v[2] + v[3] <= height - 2;
            if (valid && !source)
                valid = v[0] >= 1 && v[0] <= 4 && Math.Abs(v[1]) <= 100 && Math.Abs(v[2]) <= 100;
            if (accept != null)
                accept.IsEnabled = valid && !formatChanged;
            if (!formatChanged)
            {
                validation.Text = T(
                    source ? "Укажите целые отступы: в кадре должно остаться не менее 2 × 2 пикселей." : "Масштаб: от 1 до 4; положение: от −100 до 100%.",
                    source ? "Enter whole-pixel margins leaving at least 2 × 2 pixels." : "Zoom: 1 to 4; position: −100 to 100%."
                );
                validation.Visibility = valid ? Visibility.Collapsed : Visibility.Visible;
            }

            if (!valid)
                return;
            syncing = true;
            try
            {
                if (source)
                    editor.Selection = new(v[0] / width, v[2] / height, (width - v[0] - v[1]) / width, (height - v[2] - v[3]) / height);
                else
                {
                    double size = 1 / v[0];
                    editor.Selection = new((1 - size) * (v[1] / 100 + 1) / 2, (1 - size) * (v[2] / 100 + 1) / 2, size, size);
                }

                UpdateOutput();
            }
            finally
            {
                syncing = false;
            }
        }

        foreach (var input in inputs)
            input.TextChanged += (_, _) => ReadValues();
        panel.Children.Add(validation);
        CheckBox? mirror = null;
        ComboBox? rotation = null;
        if (source)
        {
            var tools = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 12, 0, 0)
            };
            var guides = Toggle(T("Показывать разрешения", "Show resolutions"), true, v =>
            {
            });
            guides.Margin = new Thickness(0, 0, 24, 0);
            var magnetic = Toggle(T("Magnetic · привязка к пресетам", "Magnetic · snap to presets"), false, v => editor.Magnetic = v);
            magnetic.Margin = new Thickness(0);
            magnetic.Name = "EditorMagnetic";
            guides.Checked += (_, _) =>
            {
                editor.Guides = true;
                magnetic.IsEnabled = true;
                editor.Magnetic = magnetic.IsChecked == true;
                editor.InvalidateVisual();
            };
            guides.Unchecked += (_, _) =>
            {
                editor.Guides = false;
                magnetic.IsEnabled = false;
                editor.Magnetic = false;
                editor.InvalidateVisual();
            };
            tools.Children.Add(guides);
            tools.Children.Add(magnetic);
            panel.Children.Add(tools);
            var keys = new[] {
                "auto",
                "crop",
                "source"
            }.Concat(SourceCropOptions.StandardSizes.Select(SourceCropOptions.SizeKey))
                .ToArray();
            var names = new[] {
                T("Автоматический", "Automatic"),
                T("Точный размер обрезки", "Exact crop size"),
                T("Исходный размер камеры", "Original camera size")
            }.Concat(SourceCropOptions.StandardSizes.Select(s => $"{s.Width} × {s.Height}"))
                .ToArray();
            var choice = Choice(
                T("Размер выхода", "Output size"),
                keys,
                outputKey,
                v =>
                {
                    outputKey = v;
                    UpdateOutput();
                },
                names
            );
            choice.Margin = new Thickness(0, 4, 0, 0);
            outputChoice = ((StackPanel)choice).Children.OfType<ComboBox>().Single();
            outputChoice.Name = "EditorOutputSize";
            panel.Children.Add(choice);
        }
        else
        {
            var transform = new Grid
            {
                Margin = new Thickness(0, 14, 0, 0)
            };
            transform.ColumnDefinitions.Add(new()
            {
                Width = new GridLength(1, GridUnitType.Star)
            });
            transform.ColumnDefinitions.Add(new()
            {
                Width = new GridLength(1, GridUnitType.Star)
            });
            mirror = Toggle(T("Зеркальное отражение", "Mirror"), image.Mirror, v =>
            {
            });
            mirror.VerticalAlignment = VerticalAlignment.Center;
            transform.Children.Add(mirror);
            rotation = new ComboBox
            {
                ItemsSource = new[] {
                    "0°",
                    "90°",
                    "180°",
                    "270°"
                },
                SelectedIndex = image.Rotation / 90,
                MinHeight = 34
            };
            rotation.SelectionChanged += (_, _) =>
            {
                draftRotation = rotation.SelectedIndex * 90;
                UpdateOutput();
            };
            var rotateCell = new StackPanel
            {
                Margin = new Thickness(12, 0, 0, 0)
            };
            rotateCell.Children.Add(new TextBlock { Text = T("Поворот по часовой стрелке", "Clockwise rotation"), Foreground = muted, Margin = new Thickness(0, 0, 0, 6) });
            rotateCell.Children.Add(rotation);
            Grid.SetColumn(rotateCell, 1);
            transform.Children.Add(rotateCell);
            panel.Children.Add(transform);
            panel.Children.Add(Paragraph(T("Область показана до отражения и поворота.", "The region is shown before mirror and rotation.")));
        }

        panel.Children.Add(output);
        if (source)
        {
            var portraitText = Paragraph(T(
                    "Портретное разрешение может некорректно работать в OBS. Выберите автоматический или типовой размер выхода.",
                    "Portrait resolution may not work correctly in OBS. Choose automatic or a standard output size."
                ));
            portraitText.Margin = new Thickness(0);
            portraitText.Foreground = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : foreground;
            bool dark = ((SolidColorBrush)surface).Color.R < 128;
            portraitWarning = new Border
            {
                Name = "SourcePortraitWarning",
                Visibility = Visibility.Collapsed,
                Background = SystemParameters.HighContrast ? SystemColors.WindowBrush : new SolidColorBrush(dark ? Color.FromRgb(80, 33, 38) : Color.FromRgb(255, 220, 224)),
                BorderBrush = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : new SolidColorBrush(Color.FromRgb(200, 65, 76)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 12, 0, 0),
                Child = portraitText
            };
            panel.Children.Add(portraitWarning);
        }

        var reset = Btn(
            T("Сбросить", "Reset"),
            () =>
            {
                outputKey = "auto";
                if (outputChoice != null)
                    outputChoice.SelectedIndex = 0;
                if (mirror != null)
                    mirror.IsChecked = false;
                if (rotation != null)
                    rotation.SelectedIndex = 0;
                editor.Selection = new(0, 0, 1, 1);
                ShowValues();
            }
        );
        reset.Name = "ResetEditor";
        reset.Background = Brushes.Transparent;
        reset.Margin = new Thickness(0);
        footer.Children.Add(reset);
        var cancel = Btn(T("Отмена", "Cancel"), () => dialog.DialogResult = false);
        cancel.IsCancel = true;
        cancel.Margin = new Thickness(16, 0, 12, 0);
        Grid.SetColumn(cancel, 1);
        footer.Children.Add(cancel);
        accept = Btn(
            T("Применить", "Apply"),
            () =>
            {
                ReadValues();
                if (!valid || formatChanged)
                    return;
                if (source)
                {
                    var draft = DraftCrop();
                    var before = settings.SourceCrop.OutputSize(rawWidth, rawHeight);
                    var after = draft.OutputSize(rawWidth, rawHeight);
                    outputChanged = before != after;
                    Apply(s => s with { SourceCrop = draft });
                }
                else
                {
                    var r = editor.Selection;
                    float zoom = (float)(1 / r.Width), span = (float)(1 - r.Width);
                    Apply(s => s with { Image = s.Image with { Enabled = true, Mirror = mirror!.IsChecked == true, Rotation = rotation!.SelectedIndex * 90, Zoom = zoom, CropX = span < .00001 ? 0 : (float)((r.X + r.Width / 2 - .5) * 2 / span), CropY = span < .00001 ? 0 : (float)((r.Y + r.Height / 2 - .5) * 2 / span) } });
                }

                dialog.DialogResult = true;
            }
        );
        accept.IsDefault = true;
        accept.Background = accent;
        accept.Foreground = (Brush)Resources["ApexAccentText"];
        accept.Margin = new Thickness(0);
        Grid.SetColumn(accept, 2);
        footer.Children.Add(accept);
        var valueRefresh = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(33)
        };
        valueRefresh.Tick += (_, _) =>
        {
            valueRefresh.Stop();
            ShowValues();
        };
        editor.SelectionChanged += () =>
        {
            if (syncing)
                return;
            if (editor.IsMouseCaptured)
            {
                if (!valueRefresh.IsEnabled)
                    valueRefresh.Start();
            }
            else
                ShowValues();
        };
        editor.DragCompleted += () =>
        {
            valueRefresh.Stop();
            ShowValues();
        };
        if (source)
        {
            var r = crop.Resolve(width, height);
            editor.Selection = new(r.X / (double)width, r.Y / (double)height, r.Width / (double)width, r.Height / (double)height);
        }
        else
        {
            double size = 1 / image.Zoom;
            editor.Selection = new((1 - size) * (image.CropX + 1) / 2, (1 - size) * (image.CropY + 1) / 2, size, size);
        }

        ShowValues();
        var refresh = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(66)
        };
        byte[]? previous = null;
        bool previewBusy = false, editorClosed = false;
        refresh.Tick += async (_, _) =>
        {
            if (previewBusy || editorClosed)
                return;
            var raw = fixture ?? pipeline.EditorFrame;
            if (raw == null || fixture == null && pipeline.CameraState != "running" || ReferenceEquals(previous, raw.Bgra))
                return;
            previous = raw.Bgra;
            previewBusy = true;
            try
            {
                var frame = await Task.Run(() => CropEditorPreview.Build(raw, source ? null : crop));
                if (editorClosed)
                    return;
                if (width != frame.SourceWidth || height != frame.SourceHeight)
                {
                    formatChanged = true;
                    accept.IsEnabled = false;
                    validation.Text = T("Размер камеры изменился. Откройте редактор заново.", "Camera dimensions changed. Reopen the editor.");
                    validation.Visibility = Visibility.Visible;
                    return;
                }

                editor.Frame = frame.Bitmap;
                editor.InvalidateVisual();
            }
            catch (Exception e)
            {
                if (!editorClosed)
                {
                    validation.Text = e.Message;
                    validation.Visibility = Visibility.Visible;
                }
            }
            finally
            {
                previewBusy = false;
            }
        };
        pipeline.CropEditorActive = true;
        refresh.Start();
        try
        {
            if (dialog.ShowDialog() == true && source && outputChanged)
                ShowSourceSizeNotice();
        }
        finally
        {
            editorClosed = true;
            refresh.Stop();
            valueRefresh.Stop();
            pipeline.CropEditorActive = false;
            BuildPage();
        }
    }

    Window SourceSizeNoticeDialog()
    {
        var notice = SimpleDialog(T("Размер выхода изменён", "Output size changed"), out var panel);
        notice.Name = "SourceSizeNotice";
        panel.Children.Add(Heading(notice.Title, 23));
        panel.Children.Add(Paragraph(T(
                    "Приложениям, использующим виртуальную камеру, может понадобиться перевыбрать камеру или перезапуститься. Пока камера используется, её подключённый формат сохраняется, а новое изображение вписывается в него.",
                    "Apps using the virtual camera may need to reselect it or restart. While the camera is in use, its connected format stays unchanged and the new image is fitted into it."
                )));
        var ok = Btn(T("Понятно", "OK"), () => notice.DialogResult = true);
        ok.Name = "AcceptSourceSizeNotice";
        ok.IsDefault = true;
        ok.IsCancel = true;
        ok.HorizontalAlignment = HorizontalAlignment.Right;
        ok.Margin = new Thickness(0, 12, 0, 0);
        panel.Children.Add(ok);
        return notice;
    }

    void ShowSourceSizeNotice() => SourceSizeNoticeDialog().ShowDialog();
}
