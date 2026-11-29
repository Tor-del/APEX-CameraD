using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ApexCamera;

public sealed partial class MainWindow
{
    async Task ActivatePreset(string id)
    {
        if (starting || closing)
            throw new InvalidOperationException("Camera reconfiguration is in progress");
        if (id == store.ActivePresetId)
            return;
        var next = store.ReadPreset(id);
        bool restart = next.Camera != pipeline.Settings.Camera;
        Task Select()
        {
            saveTimer.Stop();
            store.Save(pipeline.Settings);
            store.SelectPreset(id);
            Apply(s => next with { Ui = s.Ui });
            store.Save(pipeline.Settings);
            BuildPage();
            return Task.CompletedTask;
        }

        if (restart)
            await ChangeCapture(Select);
        else
            await Select();
    }

    Task DeactivatePreset()
    {
        saveTimer.Stop();
        store.Save(pipeline.Settings);
        store.ClearActivePreset();
        BuildPage();
        return Task.CompletedTask;
    }

    async Task PresetAction(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception e)
        {
            System.Windows.MessageBox.Show(this, e.Message, Title);
            BuildPage();
        }
    }

    string? PresetNameDialog(string title, string initial)
    {
        var dialog = SimpleDialog(title, out var panel);
        panel.Children.Add(Paragraph(T("Имя пресета", "Preset name")));
        var name = new TextBox
        {
            Text = initial,
            MaxLength = 80,
            MinHeight = 34
        };
        panel.Children.Add(name);
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        var cancel = Btn(T("Отмена", "Cancel"), () => dialog.DialogResult = false);
        cancel.IsCancel = true;
        cancel.Margin = new Thickness(0, 8, 8, 0);
        row.Children.Add(cancel);
        var accept = Btn(T("Готово", "Done"), () => dialog.DialogResult = true);
        accept.IsDefault = true;
        accept.Margin = new Thickness(0, 8, 0, 0);
        row.Children.Add(accept);
        name.TextChanged += (_, _) => accept.IsEnabled = RecognitionRule.ValidLabel(name.Text);
        panel.Children.Add(row);
        return dialog.ShowDialog() == true ? name.Text.Trim() : null;
    }

    async Task CreatePreset(string? duplicateId = null)
    {
        store.Save(pipeline.Settings);
        var current = store.ListPresets().FirstOrDefault(p => p.Id == duplicateId);
        var initial = current == null ? T("Новый пресет", "New preset") : T("Копия — ", "Copy — ") + current.Name;
        if (initial.Length > 80)
            initial = initial[..80];
        var name = PresetNameDialog(T(current == null ? "Новый пресет" : "Дублировать пресет", current == null ? "New preset" : "Duplicate preset"), initial);
        if (name == null)
            return;
        store.CreatePreset(name, current == null ? new() : store.ReadPreset(current.Id));
        BuildPage();
        await Task.CompletedTask;
    }

    async Task DeletePreset(string id)
    {
        var list = store.ListPresets();
        if (list.Length < 2)
            return;
        var name = list.First(p => p.Id == id).Name;
        if (System.Windows.MessageBox.Show(
            this,
            T("Удалить пресет «", "Delete preset “") + name + T("»?", "”?"),
            Title,
            MessageBoxButton.YesNo,
            MessageBoxImage.Question,
            MessageBoxResult.No
        ) != MessageBoxResult.Yes)
            return;
        if (id == store.ActivePresetId)
            await ActivatePreset(list.First(p => p.Id != id).Id);
        store.DeletePreset(id);
        BuildPage();
    }

    async Task ImportPreset()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "JSON|*.json"
        };
        if (dialog.ShowDialog() != true)
            return;
        if (new FileInfo(dialog.FileName).Length > 16777216)
            throw new InvalidDataException("Preset exceeds 16 MB");
        var value = (JsonSerializer.Deserialize<Settings>(File.ReadAllText(dialog.FileName), JsonData.Options) ?? throw new InvalidDataException()).Normalize();
        var name = Path.GetFileNameWithoutExtension(dialog.FileName);
        if (name.Length > 80)
            name = name[..80];
        store.CreatePreset(name, value);
        BuildPage();
        await Task.CompletedTask;
    }

    void ExportPreset(string id)
    {
        store.Save(pipeline.Settings);
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "JSON|*.json",
            FileName = "APEX-CameraD-preset.json"
        };
        if (dialog.ShowDialog() == true)
            SettingsStore.Write(dialog.FileName, store.ReadPreset(id));
    }

    void PresetsPage()
    {
        body.Children.Add(Heading(T("Пресеты", "Presets")));
        var entries = store.ListPresets();
        var controls = new List<UIElement>();
        var actions = new StackPanel
        {
            Name = "PresetActions",
            Orientation = Orientation.Horizontal
        };
        actions.Children.Add(Btn(T("Создать", "New"), async () => await PresetAction(() => CreatePreset())));
        actions.Children.Add(Btn(T("Импортировать", "Import"), async () => await PresetAction(ImportPreset)));
        foreach (var button in actions.Children.OfType<Button>())
            button.Margin = new Thickness(0, 3, 8, 5);
        controls.Add(actions);
        var rows = new StackPanel
        {
            Name = "PresetList"
        };
        foreach (var entry in entries)
        {
            var id = entry.Id;
            bool active = id == store.ActivePresetId;
            var row = new Grid
            {
                Margin = new Thickness(12, 8, 8, 8)
            };
            row.ColumnDefinitions.Add(new()
            {
                Width = GridLength.Auto
            });
            row.ColumnDefinitions.Add(new()
            {
                Width = new GridLength(1, GridUnitType.Star)
            });
            row.ColumnDefinitions.Add(new()
            {
                Width = GridLength.Auto
            });
            var enabled = new CheckBox
            {
                Name = "ActivatePreset",
                Tag = id,
                IsChecked = active,
                IsEnabled = !starting,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0),
                ToolTip = T("Использовать пресет", "Use preset")
            };
            System.Windows.Automation.AutomationProperties.SetName(enabled, T("Использовать пресет: ", "Use preset: ") + entry.Name);
            enabled.Click += async (_, _) => await PresetAction(() => enabled.IsChecked == true ? ActivatePreset(id) : DeactivatePreset());
            row.Children.Add(enabled);
            var name = new TextBlock
            {
                Text = entry.Name,
                TextTrimming = TextTrimming.CharacterEllipsis,
                ToolTip = entry.Name,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            };
            Grid.SetColumn(name, 1);
            row.Children.Add(name);
            Button? more = null;
            more = IconButton(
                "\uE712",
                T("Действия с пресетом", "Preset actions"),
                () =>
                {
                    var menu = new ContextMenu
                    {
                        Resources = Resources,
                        PlacementTarget = more,
                        Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom
                    };
                    if (!SystemParameters.HighContrast)
                    {
                        menu.Style = (Style)FindResource(typeof(ContextMenu));
                        menu.ItemContainerStyle = (Style)FindResource(typeof(MenuItem));
                    }

                    void Item(string label, Func<Task> action, bool enabled = true)
                    {
                        var item = new MenuItem
                        {
                            Header = label,
                            IsEnabled = enabled
                        };
                        item.Click += async (_, _) =>
                        {
                            menu.IsOpen = false;
                            await PresetAction(action);
                        };
                        menu.Items.Add(item);
                    }

                    Item(T("Дублировать", "Duplicate"), () => CreatePreset(id));
                    Item(
                            T("Переименовать", "Rename"),
                            () =>
                            {
                                var name = PresetNameDialog(T("Переименовать пресет", "Rename preset"), entry.Name);
                                if (name != null)
                                {
                                    store.RenamePreset(id, name);
                                    BuildPage();
                                }

                                return Task.CompletedTask;
                            }
                        );
                    Item(
                            T("Экспортировать", "Export"),
                            () =>
                            {
                                ExportPreset(id);
                                return Task.CompletedTask;
                            }
                        );
                    Item(T("Удалить", "Delete"), () => DeletePreset(id), entries.Length > 1);
                    more!.ContextMenu = menu;
                    menu.IsOpen = true;
                }
            );
            more.Name = "PresetMore";
            more.Tag = id;
            Grid.SetColumn(more, 2);
            row.Children.Add(more);
            rows.Children.Add(new Border { Tag = id, Background = active ? (Brush)Resources["ApexSelection"] : (Brush)Resources["ApexControl"], BorderBrush = active ? accent : (Brush)Resources["ApexBorder"], BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 4, 0, 4), Child = row });
        }

        controls.Add(new ScrollViewer { Content = rows, MaxHeight = 420, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 8, 0, 4) });
        controls.Add(Paragraph(store.ActivePresetId == null ? T("Пресет не выбран. Текущие настройки сохраняются отдельно.", "No preset selected. Current settings are saved separately.") : T("Изменения активного пресета сохраняются автоматически.", "Changes to the active preset are saved automatically.")));
        AddCard(T("Мои пресеты", "My presets"), controls.ToArray());
    }
}
