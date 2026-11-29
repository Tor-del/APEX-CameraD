using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ApexCamera;

public sealed partial class MainWindow
{
    readonly HashSet<string> expandedRecognition = [];

    string RuleGestureName(string id) => id switch
    {
        "smile" => T("Улыбка (экспериментально)", "Smile (experimental)"),
        "mouth_open" => T("Открытый рот", "Mouth open"),
        "blink" => T("Моргание обоими глазами", "Both eyes closed"),
        "wink" => T("Подмигивание", "Wink"),
        "arm_raised" => T("Поднятая рука", "Arm raised"),
        _ => GestureName(id)
    };
    string RuleSideName(string side) => side switch
    {
        "left" => T("Левая", "Left"),
        "right" => T("Правая", "Right"),
        _ => T("Любая", "Either")
    };
    string RuleTitle(RecognitionRule rule) => rule.Id.StartsWith("builtin_") && rule.Name == RecognitionCatalog.Label(rule.Gesture) ? RuleGestureName(rule.Gesture) : rule.Name;

    void AddRecognitionRules(string module)
    {
        body.Children.Add(Heading(T("Жесты и события", "Gestures & events"), 20));
        var add = Btn(T("Добавить жест", "Add gesture"), () => NewRecognitionRule(module));
        add.Name = "AddRecognitionRule";
        add.IsEnabled = pipeline.Settings.RecognitionRules.Length < 256;
        body.Children.Add(add);
        foreach (var rule in pipeline.Settings.RecognitionRules.Where(r => r.Module == module))
        {
            var id = rule.Id;
            var key = id + ":";
            void Edit(Func<RecognitionRule, RecognitionRule> update) => Apply(s => s with { RecognitionRules = s.RecognitionRules.Select(r => r.Id == id ? update(r) : r).ToArray() });
            var stack = new StackPanel();
            var content = new StackPanel
            {
                Margin = new Thickness(16, 0, 16, 12),
                Visibility = expandedRecognition.Contains(key) ? Visibility.Visible : Visibility.Collapsed,
                Name = "GestureSettings"
            };
            var title = Btn(
                "",
                () =>
                {
                    if (!expandedRecognition.Remove(key))
                        expandedRecognition.Add(key);
                    content.Visibility = expandedRecognition.Contains(key) ? Visibility.Visible : Visibility.Collapsed;
                }
            );
            title.Name = "GestureHeader";
            title.Tag = key;
            title.HorizontalAlignment = HorizontalAlignment.Stretch;
            title.HorizontalContentAlignment = HorizontalAlignment.Left;
            title.FontWeight = FontWeights.SemiBold;
            title.Background = Brushes.Transparent;
            title.BorderThickness = new Thickness(0);
            title.Margin = new Thickness(0);
            string display = RuleTitle(rule);
            void UpdateTitle()
            {
                title.Content = new TextBlock
                {
                    Text = (expandedRecognition.Contains(key) ? "⌄  " : "›  ") + display,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                title.ToolTip = display;
                System.Windows.Automation.AutomationProperties.SetName(title, display);
            }

            title.Click += (_, _) => UpdateTitle();
            UpdateTitle();
            content.Children.Add(Paragraph(T("Имя жеста", "Gesture name")));
            var label = new TextBox
            {
                Text = display,
                MaxLength = 80,
                MinHeight = 34,
                Name = "RecognitionDisplayName"
            };
            label.TextChanged += (_, _) =>
            {
                if (RecognitionRule.ValidLabel(label.Text))
                {
                    display = label.Text.Trim();
                    Edit(r => r with { Name = display });
                    UpdateTitle();
                }
            };
            content.Children.Add(label);
            content.Children.Add(Paragraph(T("Тип жеста", "Gesture type")));
            content.Children.Add(new TextBox { Text = RuleGestureName(rule.Gesture), IsReadOnly = true, MinHeight = 34, Name = "RecognitionGestureType" });
            if (rule.OwnerAppId != null)
                content.Children.Add(Paragraph(T("Интеграция: ", "Integration: ") + rule.OwnerAppName));
            if (RecognitionCatalog.HasSide(module, rule.Gesture))
                content.Children.Add(Choice(
                        T("Сторона", "Side"),
                        ["any", "left", "right"],
                        rule.Side,
                        v => Edit(r => r with { Side = v }),
                        [RuleSideName("any"), RuleSideName("left"), RuleSideName("right")]
                    ));
            content.Children.Add(Paragraph(T("Имя события API", "API event name")));
            var name = new TextBox
            {
                Text = rule.EventName,
                MinHeight = 34,
                MaxLength = 64,
                Name = "RecognitionEventName",
                Tag = id
            };
            var validation = Paragraph("");
            validation.Visibility = Visibility.Collapsed;
            name.TextChanged += (_, _) =>
            {
                bool valid = RecognitionRule.ValidName(name.Text);
                validation.Visibility = valid ? Visibility.Collapsed : Visibility.Visible;
                validation.Text = T("Начните с латинской буквы, без пробелов: A–Z, 0–9, _ . : -", "Start with a Latin letter; no spaces: A–Z, 0–9, _ . : -");
                if (valid)
                    Edit(r => r with { EventName = name.Text });
            };
            content.Children.Add(name);
            content.Children.Add(validation);
            content.Children.Add(Range(T("Порог срабатывания", "Trigger threshold"), rule.Threshold, .1, .95, .05, v => Edit(r => r with { Threshold = (float)v })));
            content.Children.Add(Range(T("Удерживать жест, мс", "Hold gesture, ms"), rule.MinDuration, 0, 5000, 50, v => Edit(r => r with { MinDuration = (int)v })));
            content.Children.Add(Range(T("Пауза между событиями, мс", "Event cooldown, ms"), rule.Cooldown, 100, 30000, 100, v => Edit(r => r with { Cooldown = (int)v })));
            if (rule.Gesture == "smile")
                content.Children.Add(Paragraph(T("Оценка геометрии рта. Подстройте порог под своё лицо.", "Mouth geometry score. Adjust the threshold for your face.")));
            content.Children.Add(Paragraph("ID: " + id));
            var header = new Grid
            {
                Margin = new Thickness(8)
            };
            header.ColumnDefinitions.Add(new()
            {
                Width = new GridLength(1, GridUnitType.Star)
            });
            for (int i = 0; i < 3; i++)
                header.ColumnDefinitions.Add(new()
                {
                    Width = GridLength.Auto
                });
            header.Children.Add(title);
            var badge = new TextBlock
            {
                Name = "GesturePulse",
                Text = T("Сработало", "Triggered"),
                Foreground = accent,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            Grid.SetColumn(badge, 1);
            header.Children.Add(badge);
            bool enabled = rule.Enabled;
            Button? eye = null;
            void UpdateEye()
            {
                if (eye == null)
                    return;
                var text = T(enabled ? "Выключить событие" : "Включить событие", enabled ? "Disable event" : "Enable event");
                eye.ToolTip = text;
                System.Windows.Automation.AutomationProperties.SetName(eye, text);
                ((TextBlock)eye.Content).Text = enabled ? "\uE890" : "\uED1A";
                title.Opacity = enabled ? 1 : .55;
            }

            eye = IconButton(
                "",
                T("Включить / выключить событие", "Toggle event"),
                () =>
                {
                    enabled = !enabled;
                    Edit(r => r with { Enabled = enabled });
                    UpdateEye();
                }
            );
            eye.Name = "GestureEye";
            UpdateEye();
            Grid.SetColumn(eye, 2);
            header.Children.Add(eye);
            var remove = IconButton(
                "\uE74D",
                T("Удалить жест", "Delete gesture"),
                () =>
                {
                    Apply(s => s with { RecognitionRules = s.RecognitionRules.Where(r => r.Id != id).ToArray() });
                    expandedRecognition.Remove(key);
                    BuildPage();
                }
            );
            remove.Name = "DeleteRecognitionRule";
            Grid.SetColumn(remove, 3);
            header.Children.Add(remove);
            stack.Children.Add(header);
            stack.Children.Add(content);
            var border = new Border
            {
                Name = "GestureCard",
                Tag = key,
                Background = card,
                CornerRadius = new CornerRadius(8),
                BorderBrush = (Brush)Resources["ApexBorder"],
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 8, 0, 4),
                Child = stack
            };
            body.Children.Add(border);
            gestureIndicators[key] = (border, badge);
            FlashGesture(key);
        }
    }

    void NewRecognitionRule(string module) => RecognitionRuleDialog(module).ShowDialog();

    Window RecognitionRuleDialog(string module)
    {
        var gestures = RecognitionCatalog.Gestures(module);
        string gesture = gestures[0];
        var dialog = SimpleDialog(T("Добавить жест", "Add gesture"), out var panel);
        panel.Children.Add(Paragraph(T("Имя жеста", "Gesture name")));
        var name = new TextBox
        {
            Text = RuleGestureName(gesture),
            MaxLength = 80,
            MinHeight = 34
        };
        panel.Children.Add(name);
        panel.Children.Add(Choice(T("Распознаваемый жест", "Recognized gesture"), gestures, gesture, v => gesture = v, gestures.Select(RuleGestureName).ToArray()));
        name.Name = "NewGestureName";
        var add = Btn(
            T("Добавить", "Add"),
            () =>
            {
                if (!RecognitionRule.ValidLabel(name.Text) || pipeline.Settings.RecognitionRules.Length >= 256)
                    return;
                var rule = new RecognitionRule
                {
                    Module = module,
                    Gesture = gesture,
                    Name = name.Text.Trim(),
                    EventName = module + "_" + gesture + "_" + Guid.NewGuid().ToString("N")[..8],
                    Threshold = module == "hands" ? .75f : module == "pose" ? .5f : .6f
                };
                Apply(s => s with { RecognitionRules = s.RecognitionRules.Append(rule).ToArray() });
                expandedRecognition.Add(rule.Id + ":");
                dialog.DialogResult = true;
                BuildPage();
            }
        );
        add.Name = "ConfirmNewGesture";
        name.TextChanged += (_, _) => add.IsEnabled = RecognitionRule.ValidLabel(name.Text);
        panel.Children.Add(add);
        return dialog;
    }

    Window SimpleDialog(string title, out StackPanel panel)
    {
        var dialog = new Window
        {
            Title = title,
            Owner = this,
            Width = 520,
            MaxHeight = 700,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = surface,
            Foreground = foreground,
            FontFamily = FontFamily,
            FontSize = 14,
            ShowInTaskbar = false,
            Resources = Resources
        };
        StyleTitleBar(dialog);
        panel = new StackPanel
        {
            Margin = new Thickness(24)
        };
        dialog.Content = new ScrollViewer
        {
            Content = panel,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        return dialog;
    }
}
