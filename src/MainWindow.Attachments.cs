using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ApexCamera;

public sealed partial class MainWindow
{
    readonly HashSet<string> expandedAttachments = [];
    readonly Dictionary<string, TextBlock> attachmentErrorLabels = [];

    string AttachmentAnchorName(string module, string anchor)
    {
        if (anchor.StartsWith("point_"))
            return T("Точка лица №", "Face point #") + anchor[6..];
        var bone = anchor.Split(':');
        if (bone.Length == 3)
            return T("Кость: ", "Bone: ") + AttachmentAnchorName(module, bone[1]) + " → " + AttachmentAnchorName(module, bone[2]);
        if (int.TryParse(anchor, out int index))
            return module == "face" ? T("Точка ", "Point ") + index : AttachmentAnchorName(module, AttachmentGeometry.HandNames[Math.Clamp(index, 0, 20)]);
        if (pipeline.Settings.Ui.Language == "en")
            return anchor.Replace('_', ' ');
        if (anchor == "head")
            return "Голова";
        if (anchor == "nose_tip" || anchor == "nose")
            return "Кончик носа";
        if (anchor == "chin")
            return "Подбородок";
        if (anchor == "mouth_center")
            return "Центр рта";
        return anchor.Replace("left_", "Лев. ").Replace("right_", "Прав. ").Replace("shoulder", "плечо").Replace("elbow", "локоть")
            .Replace("wrist", "запястье")
            .Replace("eye", "глаз")
            .Replace("ear", "ухо")
            .Replace("hip", "таз")
            .Replace("knee", "колено")
            .Replace("ankle", "лодыжка")
            .Replace("thumb", "Большой палец")
            .Replace("index", "Указательный")
            .Replace("middle", "Средний")
            .Replace("ring", "Безымянный")
            .Replace("pinky", "Мизинец")
            .Replace("_tip", " · кончик")
            .Replace("_mcp", " · основание")
            .Replace("_cmc", " · основание")
            .Replace("_pip", " · средний сустав")
            .Replace("_dip", " · крайний сустав")
            .Replace("_ip", " · сустав");
    }

    void AddAttachments(string module)
    {
        body.Children.Add(Heading(T("Медиа на точках и костях", "Media attached to landmarks"), 20));
        var add = Btn(
            T("＋ Добавить медиа", "＋ Add media"),
            () =>
            {
                var attachment = new MediaAttachment
                {
                    Module = module,
                    Anchor = AttachmentGeometry.Anchors(module)[0]
                };
                expandedAttachments.Add(attachment.Id);
                Apply(s => s with { Attachments = [.. s.Attachments, attachment] });
                BuildPage();
                Dispatcher.BeginInvoke(() =>
                {
                    if (page == module)
                        body.Children.OfType<Border>().FirstOrDefault(b => b.Tag as string == attachment.Id)?.BringIntoView();
                });
            }
        );
        add.Name = "AddAttachment";
        body.Children.Add(add);
        foreach (var attachment in pipeline.Settings.Attachments.Where(a => a.Module == module))
        {
            var id = attachment.Id;
            void Edit(Func<MediaAttachment, MediaAttachment> change) => Apply(s => s with { Attachments = s.Attachments.Select(a => a.Id == id ? change(a) : a).ToArray() });
            var content = new StackPanel
            {
                Name = "AttachmentSettings",
                Margin = new Thickness(16, 0, 16, 12),
                Visibility = expandedAttachments.Contains(id) ? Visibility.Visible : Visibility.Collapsed
            };
            var files = new WrapPanel();
            files.Children.Add(Btn(
                    T("Выбрать файл…", "Choose file…"),
                    () =>
                    {
                        var dialog = new Microsoft.Win32.OpenFileDialog
                        {
                            Filter = "Images and videos|*.png;*.jpg;*.jpeg;*.bmp;*.mp4;*.webm;*.wmv;*.avi;*.mov;*.m4v",
                            CheckFileExists = true
                        };
                        if (dialog.ShowDialog() == true)
                        {
                            Edit(a => a with { Media = dialog.FileName });
                            BuildPage();
                        }
                    }
                ));
            var clear = Btn(
                T("Убрать файл", "Remove file"),
                () =>
                {
                    Edit(a => a with { Media = "" });
                    BuildPage();
                }
            );
            clear.Name = "ClearAttachmentMedia";
            clear.IsEnabled = attachment.Media != "";
            files.Children.Add(clear);
            foreach (var action in files.Children.OfType<Button>())
                action.Margin = new Thickness(0, 3, 8, 5);
            content.Children.Add(files);
            var filename = Paragraph(attachment.Media == "" ? T("Файл не выбран", "No file selected") : Path.GetFileName(attachment.Media));
            filename.ToolTip = attachment.Media;
            content.Children.Add(filename);
            var anchors = AttachmentGeometry.Anchors(module);
            content.Children.Add(Choice(
                    T("Точка или кость", "Landmark or bone"),
                    anchors,
                    attachment.Anchor,
                    v =>
                    {
                        Edit(a => a with { Anchor = v });
                        BuildPage();
                    },
                    anchors.Select(a => AttachmentAnchorName(module, a)).ToArray()
                ));
            if (module == "hands")
                content.Children.Add(Choice(
                        T("Рука", "Hand"),
                        ["any", "left", "right"],
                        attachment.Side,
                        v => Edit(a => a with { Side = v }),
                        [T("Обе", "Both"), T("Левая", "Left"), T("Правая", "Right")]
                    ));
            content.Children.Add(Range(T("Сдвиг X, %", "Offset X, %"), attachment.OffsetX * 100, -500, 500, 1, v => Edit(a => a with { OffsetX = (float)v / 100 })));
            content.Children.Add(Range(T("Сдвиг Y, %", "Offset Y, %"), attachment.OffsetY * 100, -500, 500, 1, v => Edit(a => a with { OffsetY = (float)v / 100 })));
            content.Children.Add(Range(T("Масштаб, %", "Scale, %"), attachment.Scale * 100, 1, 1000, 1, v => Edit(a => a with { Scale = (float)v / 100 })));
            content.Children.Add(Toggle(T("Следовать повороту привязки", "Follow anchor rotation"), attachment.FollowRotation, v => Edit(a => a with { FollowRotation = v })));
            content.Children.Add(Range(T("Поворот, °", "Rotation, °"), attachment.Rotation, -180, 180, 1, v => Edit(a => a with { Rotation = (float)v })));
            content.Children.Add(Paragraph(T(
                        "Размер и смещение — относительно привязки. При её потере медиа скрывается. Последнее добавленное медиа рисуется сверху.",
                        "Size and offsets are relative to the anchor. Media hides when tracking is lost. Later attachments render on top."
                    )));
            var error = Paragraph("");
            error.Visibility = Visibility.Collapsed;
            attachmentErrorLabels[id] = error;
            content.Children.Add(error);
            var header = new Grid
            {
                Margin = new Thickness(8)
            };
            header.ColumnDefinitions.Add(new()
            {
                Width = new GridLength(1, GridUnitType.Star)
            });
            header.ColumnDefinitions.Add(new()
            {
                Width = GridLength.Auto
            });
            header.ColumnDefinitions.Add(new()
            {
                Width = GridLength.Auto
            });
            var title = Btn(
                "",
                () =>
                {
                    if (!expandedAttachments.Remove(id))
                        expandedAttachments.Add(id);
                    content.Visibility = expandedAttachments.Contains(id) ? Visibility.Visible : Visibility.Collapsed;
                }
            );
            title.Name = "AttachmentHeader";
            title.Tag = id;
            title.HorizontalAlignment = HorizontalAlignment.Stretch;
            title.HorizontalContentAlignment = HorizontalAlignment.Left;
            title.FontWeight = FontWeights.SemiBold;
            title.Background = Brushes.Transparent;
            title.BorderThickness = new Thickness(0);
            title.Margin = new Thickness(0);
            void Title()
            {
                title.Content = (expandedAttachments.Contains(id) ? "⌄  " : "›  ") + (attachment.Media == "" ? AttachmentAnchorName(module, attachment.Anchor) : Path.GetFileName(attachment.Media));
            }

            title.Click += (_, _) => Title();
            Title();
            header.Children.Add(title);
            bool enabled = attachment.Enabled;
            Button? eye = null;
            void Eye()
            {
                if (eye != null)
                    ((TextBlock)eye.Content).Text = enabled ? "\uE890" : "\uED1A";
                title.Opacity = enabled ? 1 : .55;
            }

            eye = IconButton(
                "",
                T("Включить / выключить медиа", "Toggle media"),
                () =>
                {
                    enabled = !enabled;
                    Edit(a => a with { Enabled = enabled });
                    Eye();
                }
            );
            eye.Name = "AttachmentEye";
            Eye();
            Grid.SetColumn(eye, 1);
            header.Children.Add(eye);
            var remove = IconButton(
                "\uE74D",
                T("Удалить медиа", "Remove media"),
                () =>
                {
                    expandedAttachments.Remove(id);
                    Apply(s => s with { Attachments = s.Attachments.Where(a => a.Id != id).ToArray() });
                    BuildPage();
                }
            );
            remove.Name = "RemoveAttachment";
            Grid.SetColumn(remove, 2);
            header.Children.Add(remove);
            var stack = new StackPanel();
            stack.Children.Add(header);
            stack.Children.Add(content);
            body.Children.Add(new Border { Name = "AttachmentCard", Tag = id, Background = card, BorderBrush = (Brush)Resources["ApexBorder"], BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 8, 0, 4), Child = stack });
        }
    }

    void UpdateAttachmentErrors()
    {
        foreach (var (id, label) in attachmentErrorLabels)
        {
            label.Text = pipeline.AttachmentMedia.Errors.TryGetValue(id, out var message) ? message : "";
            label.Visibility = label.Text == "" ? Visibility.Collapsed : Visibility.Visible;
        }
    }
}
