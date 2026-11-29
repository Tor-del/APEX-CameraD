using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ApexCamera;

public sealed partial class MainWindow
{
    bool obsSetupBusy;

    Button ObsSetupButton(bool browser)
    {
        var button = Btn(T("Добавить источник в OBS…", "Add source to OBS…"), () => OpenObsSetup(browser));
        button.Name = browser ? "AddObsBrowserSource" : "AddObsCameraSource";
        button.Margin = new Thickness(0, 16, 0, 10);
        button.IsEnabled = !obsSetupBusy && (browser || virtualCamera.Registered);
        return button;
    }

    async void OpenObsSetup(bool browser)
    {
        if (obsSetupBusy)
            return;
        obsSetupBusy = true;
        try
        {
            var found = await Task.Run(ObsDiscovery.Find);
            obsSetupBusy = false;
            int? preferred = null;
            if (!found.Any(t => t.Running))
            {
                ObsTarget? ready = null;
                ObsLaunchDialog(found, t => ready = t).ShowDialog();
                if (ready == null)
                    return;
                preferred = ready.ProcessId;
            }

            ObsSetupDialog(browser, preferredPid: preferred).ShowDialog();
        }
        catch (Exception e)
        {
            System.Windows.MessageBox.Show(this, e.Message, Title);
        }
        finally
        {
            obsSetupBusy = false;
            BuildPage();
        }
    }

    Window ObsSetupDialog(bool browser, ObsTarget[]? fixture = null, int? preferredPid = null, Func<Task<ObsSetupResult>>? fixtureImport = null)
    {
        var dialog = SimpleDialog(T("Источник в OBS", "OBS source"), out var panel);
        dialog.Width = 680;
        dialog.MaxHeight = SystemParameters.WorkArea.Height - 32;
        panel.Children.Add(Heading(T("Добавить источник в OBS", "Add source to OBS"), 24));
        var intro = Paragraph(T(
                browser ? "Браузерный источник с текущей ссылкой и размером кадра." : "Источник «Устройство захвата видео» с виртуальной камерой APEX CameraD и настроенным фильтром «Хромакей».",
                browser ? "A Browser source with the current URL and frame size." : "A Video Capture Device source using the APEX CameraD virtual camera, with a matching Chroma Key filter."
            ));
        intro.Margin = new Thickness(0, 0, 0, 16);
        panel.Children.Add(intro);
        var statusText = new TextBlock
        {
            Name = "ObsSetupStatus",
            Foreground = foreground,
            TextWrapping = TextWrapping.Wrap
        };
        var statusCard = new Border
        {
            Background = (Brush)Resources["ApexSelection"],
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(14, 12, 14, 12),
            Margin = new Thickness(0, 0, 0, 16),
            Child = statusText
        };
        panel.Children.Add(statusCard);
        var setupControl = Btn("", () =>
        {
        });
        setupControl.Name = "PrepareObs";
        setupControl.Visibility = Visibility.Collapsed;
        setupControl.Margin = new Thickness(0, 0, 0, 16);
        panel.Children.Add(setupControl);
        panel.Children.Add(new TextBlock { Text = T("Окно OBS", "OBS window"), Foreground = muted, Margin = new Thickness(0, 0, 0, 6) });
        var targets = new ComboBox
        {
            Name = "ObsTarget",
            MinHeight = 36,
            DisplayMemberPath = nameof(ObsTarget.Label)
        };
        panel.Children.Add(targets);
        var browse = Btn(T("Указать OBS…", "Locate OBS…"), () =>
        {
        });
        browse.Background = Brushes.Transparent;
        browse.BorderThickness = new Thickness(0);
        browse.Margin = new Thickness(0, 6, 0, 14);
        panel.Children.Add(browse);
        panel.Children.Add(new TextBlock { Text = T("Сцена для источника", "Destination scene"), Foreground = muted, Margin = new Thickness(0, 0, 0, 6) });
        var sceneRow = new Grid();
        sceneRow.ColumnDefinitions.Add(new()
        {
            Width = new GridLength(1, GridUnitType.Star)
        });
        sceneRow.ColumnDefinitions.Add(new()
        {
            Width = GridLength.Auto
        });
        var scenes = new ComboBox
        {
            Name = "ObsDestinationScene",
            MinHeight = 36,
            IsEnabled = false
        };
        sceneRow.Children.Add(scenes);
        var refresh = Btn(T("Обновить", "Refresh"), () =>
        {
        });
        refresh.Margin = new Thickness(12, 0, 0, 0);
        Grid.SetColumn(refresh, 1);
        sceneRow.Children.Add(refresh);
        panel.Children.Add(sceneRow);
        var note = Paragraph(T(
                "Существующий источник будет обновлён без дублей. Другие сцены останутся выбранными как раньше.",
                "Existing sources are updated without duplicates. Your active scene stays unchanged."
            ));
        note.FontSize = 12;
        note.Margin = new Thickness(0, 10, 0, 16);
        panel.Children.Add(note);
        var advancedPanel = new StackPanel
        {
            Margin = new Thickness(0, 10, 0, 4)
        };
        var manual = Toggle(T("Указать подключение вручную", "Use manual connection settings"), false, v =>
        {
        });
        advancedPanel.Children.Add(manual);
        var fields = new Grid();
        fields.ColumnDefinitions.Add(new()
        {
            Width = new GridLength(120)
        });
        fields.ColumnDefinitions.Add(new()
        {
            Width = new GridLength(1, GridUnitType.Star)
        });
        var portBox = new StackPanel
        {
            Margin = new Thickness(0, 0, 12, 0)
        };
        portBox.Children.Add(new TextBlock { Text = T("Порт", "Port"), Foreground = muted, Margin = new Thickness(0, 0, 0, 6) });
        var port = new TextBox
        {
            Text = "4455",
            MinHeight = 34,
            IsEnabled = false
        };
        portBox.Children.Add(port);
        fields.Children.Add(portBox);
        var passwordBox = new StackPanel();
        passwordBox.Children.Add(new TextBlock { Text = T("Пароль", "Password"), Foreground = muted, Margin = new Thickness(0, 0, 0, 6) });
        var password = new PasswordBox
        {
            MinHeight = 34,
            IsEnabled = false
        };
        passwordBox.Children.Add(password);
        Grid.SetColumn(passwordBox, 1);
        fields.Children.Add(passwordBox);
        advancedPanel.Children.Add(fields);
        manual.Checked += (_, _) => port.IsEnabled = password.IsEnabled = true;
        manual.Unchecked += (_, _) => port.IsEnabled = password.IsEnabled = false;
        advancedPanel.Children.Add(Paragraph(T(
                    "Порт и пароль определяются из настроек выбранной OBS автоматически и не сохраняются в APEX CameraD. Ручной ввод нужен для нестандартного подключения.",
                    "The selected OBS port and password are read automatically and are not saved in APEX CameraD. Manual settings are for custom connections."
                )));
        panel.Children.Add(new Expander { Header = T("Дополнительные настройки", "Advanced settings"), Content = advancedPanel });
        var footer = new Grid
        {
            Margin = new Thickness(0, 22, 0, 0)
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
        panel.Children.Add(footer);
        var export = Btn(
            T("Сохранить файл…", "Save file…"),
            () =>
            {
                var save = new Microsoft.Win32.SaveFileDialog
                {
                    Filter = "OBS scene collection|*.json",
                    FileName = "APEX-CameraD-OBS.json"
                };
                if (save.ShowDialog(dialog) != true)
                    return;
                var size = SourceOutputFormat();
                File.WriteAllText(save.FileName, ObsSceneExport.Browser(server.ObsUrl, size.Width, size.Height));
                Apply(s => s with { BrowserOutputEnabled = true });
                statusText.Text = T(
                        "Файл сохранён. В OBS: «Коллекция сцен → Импорт». Он создаст отдельную коллекцию APEX CameraD.",
                        "File saved. In OBS: Scene Collection → Import. This creates a separate APEX CameraD collection."
                    );
            }
        );
        export.Visibility = browser ? Visibility.Visible : Visibility.Collapsed;
        export.FontSize = 12;
        export.Background = Brushes.Transparent;
        export.BorderThickness = new Thickness(0);
        export.Margin = new Thickness(0);
        footer.Children.Add(export);
        var close = Btn(T("Закрыть", "Close"), () => dialog.Close());
        close.IsCancel = true;
        close.Margin = new Thickness(12, 0, 12, 0);
        Grid.SetColumn(close, 1);
        footer.Children.Add(close);
        var action = Btn(T("Добавить источник", "Add source"), () =>
        {
        });
        action.Name = "ObsSetupAction";
        action.IsDefault = true;
        action.Background = accent;
        action.Foreground = (Brush)Resources["ApexAccentText"];
        action.Margin = new Thickness(0);
        Grid.SetColumn(action, 2);
        footer.Children.Add(action);
        ObsConnection? connection = null;
        ObsTarget? selected = null;
        bool filling = false, disposed = false, restartControl = false;
        var lifetime = new CancellationTokenSource();
        void Busy(bool value)
        {
            obsSetupBusy = value;
            targets.IsEnabled = refresh.IsEnabled = browse.IsEnabled = action.IsEnabled = advancedPanel.IsEnabled = !value;
            scenes.IsEnabled = !value && scenes.Items.Count > 0;
        }

        void ResetConnection()
        {
            connection?.Cancel();
            connection?.Dispose();
            connection = null;
            scenes.ItemsSource = null;
            scenes.IsEnabled = false;
        }

        void Status(string text)
        {
            if (!disposed)
                statusText.Text = text;
        }

        async Task Connect()
        {
            ResetConnection();
            restartControl = false;
            setupControl.Visibility = Visibility.Collapsed;
            if (fixture != null && selected?.Running == true)
            {
                scenes.ItemsSource = new[] {
                    "Основная сцена",
                    "Камера",
                    "Разговорный эфир"
                };
                scenes.SelectedIndex = 0;
                scenes.IsEnabled = true;
                Status(T("OBS подключена. Выберите сцену и добавьте источник.", "OBS connected. Choose a scene and add the source."));
                action.Content = T("Добавить источник", "Add source");
                return;
            }

            if (selected?.Running != true)
            {
                Status(selected == null ? T("OBS не найдена. Укажите файл obs64.exe.", "OBS not found. Locate obs64.exe.") : T(
                        "OBS не запущена. При запуске управление будет включено автоматически. Затем выберите сцену для источника.",
                        "OBS is not running. Control will be enabled automatically on launch. Then choose a destination scene."
                    ));
                setupControl.Content = T("Запустить OBS…", "Launch OBS…");
                setupControl.Visibility = selected != null ? Visibility.Visible : Visibility.Collapsed;
                action.IsEnabled = false;
                return;
            }

            Busy(true);
            action.Content = T("Добавить источник", "Add source");
            try
            {
                var credentials = await Task.Run(() => ObsDiscovery.ReadCredentials(selected.ConfigRoot));
                if (disposed)
                    return;
                int number = selected.PortOverride ?? credentials?.Port ?? 4455;
                string secret = selected.PasswordOverride ?? credentials?.Password ?? "";
                if (manual.IsChecked == true)
                {
                    if (!int.TryParse(port.Text, out number) || number is < 1 or > 65535)
                        throw new IOException(T("Укажите корректный порт.", "Enter a valid port."));
                    secret = password.Password;
                }
                else
                    port.Text = number.ToString();
                if (manual.IsChecked != true && credentials?.Enabled != true && ObsDiscovery.OwnsPort(selected.ProcessId!.Value, number) == false)
                {
                    restartControl = true;
                    setupControl.Content = T("Включить управление OBS…", "Enable OBS control…");
                    setupControl.Visibility = Visibility.Visible;
                    Status(T(
                            "Управление OBS выключено. Можно включить его автоматически с одним обычным перезапуском. OBS сможет запросить подтверждение закрытия; эфир и запись автоматически возобновляться не будут.",
                            "OBS control is disabled. Enable it automatically with one normal restart. OBS may ask you to confirm closing; streaming and recording will not resume automatically."
                        ));
                    return;
                }

                if (ObsDiscovery.OwnsPort(selected.ProcessId!.Value, number) == false)
                    throw new IOException(T(
                            "У выбранного окна OBS нет сервера управления на этом порту. В OBS включите «Сервис → Настройки сервера WebSocket → Включить сервер», затем нажмите «Обновить». Для нескольких копий OBS нужны разные порты.",
                            "The selected OBS window has no control server on this port. In OBS enable Tools → WebSocket Server Settings → Enable server, then Refresh. Multiple OBS copies need different ports."
                        ));
                Status(T("Подключение к выбранной OBS…", "Connecting to the selected OBS…"));
                var client = new ObsConnection();
                connection = client;
                await client.Connect(number, secret);
                if (disposed)
                    return;
                var response = await client.Request("GetSceneList", new
                {
                });
                if (disposed)
                    return;
                scenes.ItemsSource = response.GetProperty("scenes").EnumerateArray().Select(s => s.GetProperty("sceneName").GetString()!).ToArray();
                scenes.SelectedIndex = scenes.Items.Count > 0 ? 0 : -1;
                Status(T("OBS подключена. Выберите сцену и добавьте источник.", "OBS connected. Choose a scene and add the source."));
            }
            catch (Exception e)
            {
                ResetConnection();
                Status(e is OperationCanceledException ? T("Подключение отменено или время ожидания истекло.", "Connection canceled or timed out.") : e.Message);
            }
            finally
            {
                if (!disposed)
                {
                    Busy(false);
                    action.IsEnabled = connection != null && scenes.SelectedItem != null;
                    if (action.IsEnabled && preferredPid != null)
                    {
                        FocusObsDialog(dialog);
                        scenes.Focus();
                        preferredPid = null;
                    }
                }
            }
        }

        async Task Discover(int? preferred = null)
        {
            Busy(true);
            try
            {
                var found = fixture ?? await Task.Run(ObsDiscovery.Find);
                if (disposed)
                    return;
                filling = true;
                targets.ItemsSource = found;
                targets.SelectedItem = found.FirstOrDefault(t => t.ProcessId == preferred) ?? found.FirstOrDefault();
                selected = targets.SelectedItem as ObsTarget;
                filling = false;
            }
            finally
            {
                if (!disposed)
                    Busy(false);
            }

            if (!disposed)
            {
                await Connect();
            }
        }

        targets.SelectionChanged += async (_, _) =>
        {
            if (filling || disposed)
                return;
            selected = targets.SelectedItem as ObsTarget;
            manual.IsChecked = false;
            password.Clear();
            await Connect();
        };
        refresh.Click += async (_, _) =>
        {
            if (obsSetupBusy)
                return;
            await Discover(selected?.ProcessId);
        };
        browse.Click += async (_, _) =>
        {
            var file = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "OBS Studio|obs64.exe;obs32.exe"
            };
            if (file.ShowDialog(dialog) != true)
                return;
            filling = true;
            selected = new()
            {
                Executable = file.FileName,
                ConfigRoot = ObsDiscovery.RootFor(file.FileName)
            };
            targets.ItemsSource = new[] {
                selected
            };
            targets.SelectedIndex = 0;
            filling = false;
            await Connect();
        };
        setupControl.Click += (_, _) =>
        {
            if (obsSetupBusy || selected == null)
                return;
            ObsTarget? ready = null;
            dialog.Hide();
            ObsLaunchDialog(new[] { selected }, t => ready = t, restartControl).ShowDialog();
            if (ready == null)
            {
                dialog.Show();
                FocusObsDialog(dialog);
                return;
            }

            dialog.Close();
            ObsSetupDialog(browser, preferredPid: ready.ProcessId).ShowDialog();
        };
        action.Click += async (_, _) =>
        {
            if (disposed || obsSetupBusy || selected == null)
                return;
            if (connection == null && fixtureImport == null || scenes.SelectedItem is not string scene)
                return;
            Busy(true);
            try
            {
                var size = SourceOutputFormat();
                var chroma = pipeline.Settings.VirtualOutput.Normalize();
                var result = fixtureImport != null ? await fixtureImport() : await ObsSourceSetup.Ensure(connection!.Request, browser, server.ObsUrl, size.Width, size.Height, scene, chroma.ChromaKeyColor);
                if (browser)
                    Apply(s => s with { BrowserOutputEnabled = true });
                else
                    Apply(s => s with { VirtualOutput = chroma with { ChromaKeyEnabled = true } });
                dialog.Close();
                ShowObsSetupResult(result, scene);
            }
            catch (Exception e)
            {
                Status(e.Message);
            }
            finally
            {
                if (!disposed)
                    Busy(false);
            }
        };
        dialog.Loaded += async (_, _) => await Discover(preferredPid);
        dialog.Closed += (_, _) =>
        {
            disposed = true;
            lifetime.Cancel();
            ResetConnection();
            password.Clear();
            obsSetupBusy = false;
            lifetime.Dispose();
        };
        return dialog;
    }
}
