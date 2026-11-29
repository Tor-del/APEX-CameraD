using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ApexCamera;

public sealed partial class MainWindow
{
    Task<bool> ConfirmAccess(AccessRequest request, CancellationToken cancellation) => Dispatcher.InvokeAsync(() =>
    {
        if (closing || cancellation.IsCancellationRequested)
            return false;
        ShowWindow();
        var dialog = AccessDialog(request);
        using var registration = cancellation.Register(() => Dispatcher.BeginInvoke(() =>
        {
            if (dialog.IsVisible)
                dialog.DialogResult = false;
        }));
        return dialog.ShowDialog() == true && !cancellation.IsCancellationRequested;
    }).Task;

    Window AccessDialog(AccessRequest request)
    {
        var dialog = new Window
        {
            Title = T("Запрос доступа к APEX CameraD", "APEX CameraD access request"),
            Owner = this,
            Width = 500,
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
        var panel = new StackPanel
        {
            Margin = new Thickness(24)
        };
        panel.Children.Add(Heading(T("Разрешить подключение?", "Allow connection?"), 23));
        panel.Children.Add(new TextBlock { Text = request.AppName, FontSize = 20, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
        panel.Children.Add(Paragraph(request.Scope == "control" ? T("Запрашивает чтение данных и управление эффектами и пресетами.", "Requests access to tracking data and control of effects and presets.") : T(
                    "Запрашивает чтение состояния, координат тела и событий. Управление не разрешается.",
                    "Requests read access to status, body landmarks and events. Control is not allowed."
                )));
        if (request.Gestures is { Length: > 0 } gestures)
        {
            panel.Children.Add(Heading(T("Будут добавлены жесты", "Gestures to be added"), 17));
            foreach (var gesture in gestures)
                panel.Children.Add(Paragraph(gesture.Name + " — " + RuleGestureName(gesture.Gesture) + (RecognitionCatalog.HasSide(gesture.Module, gesture.Gesture) ? " · " + RuleSideName(gesture.Side) : "") + "\n" + T("Событие: ", "Event: ") + gesture.Key));
            panel.Children.Add(Paragraph(T(
                        "Камера и распознавание сами не включаются. Правила можно изменить или удалить; отзыв доступа удаляет правила интеграции.",
                        "Camera and recognition stay off until you enable them. Rules can be edited or deleted; revoking access removes this integration's rules."
                    )));
        }

        panel.Children.Add(new TextBlock { Text = request.UserCode, FontFamily = new FontFamily("Consolas"), FontSize = 30, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 10) });
        panel.Children.Add(Paragraph(T(
                    "Сверьте код в подключаемом приложении. Имя указано самим приложением и не подтверждает его подлинность. Разрешайте только начатый вами запрос. Доступ можно отозвать в разделе API.",
                    "Compare this code in the requesting app. The name is supplied by that app and does not verify its identity. Approve only a request you initiated. Access can be revoked in the API section."
                )));
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        var deny = Btn(T("Отклонить", "Decline"), () => dialog.DialogResult = false);
        deny.IsCancel = true;
        deny.Margin = new Thickness(0, 8, 8, 0);
        buttons.Children.Add(deny);
        var allow = Btn(T("Разрешить", "Allow"), () => dialog.DialogResult = true);
        allow.Background = accent;
        allow.Foreground = Brushes.White;
        allow.Margin = new Thickness(0, 8, 0, 0);
        buttons.Children.Add(allow);
        panel.Children.Add(buttons);
        dialog.MaxHeight = 720;
        dialog.Content = new ScrollViewer
        {
            Content = panel,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        return dialog;
    }

    void ApiPage()
    {
        body.Children.Add(Heading(T("API и подключения", "API & connections")));
        AddCard(
            T("Подключить другое приложение", "Connect another app"),
            Paragraph(T(
                    "Начните подключение в стороннем приложении. APEX CameraD покажет запрос с названием, правами и кодом. После вашего разрешения приложение получит собственный токен автоматически.",
                    "Start the connection in another app. APEX CameraD will show its name, requested permissions and a code. If you approve, the app receives its own token automatically."
                )),
            Paragraph("POST " + server.Origin + "/api/v1/access/requests"),
            Btn(
                T("Копировать адрес запроса доступа", "Copy access request endpoint"),
                () => System.Windows.Clipboard.SetText(server.Origin + "/api/v1/access/requests")
            ),
            Paragraph(T(
                    "Документация и примеры подключения находятся в docs/API.md и examples. Запросы доступны только с этого компьютера.",
                    "The pairing protocol and client examples are in docs/API.md and examples. Requests are local to this computer."
                ))
        );
        var apps = server.Access.Apps;
        if (apps.Length == 0)
            AddCard(
                T("Разрешённые приложения", "Authorized apps"),
                Paragraph(T("Пока ни одному приложению не выдан доступ.", "No app has been authorized yet."))
            );
        foreach (var app in apps)
        {
            var id = app.Id;
            AddCard(
                app.AppName,
                Paragraph(app.Scope == "control" ? T("Чтение и управление", "Read and control") : T("Только чтение", "Read only")),
                Paragraph(T("Разрешено: ", "Approved: ") + app.ApprovedAt.ToLocalTime().ToString("g")),
                Btn(
                    T("Отозвать доступ", "Revoke access"),
                    () =>
                    {
                        server.Access.Revoke(id);
                        BuildPage();
                    }
                )
            );
        }

        body.Children.Add(Btn(
                T("Отозвать все доступы и заменить ключ OBS", "Revoke all access and rotate OBS key"),
                () =>
                {
                    server.RotateTokens();
                    status.Text = T("Доступы отозваны. Обновите URL OBS.", "Access revoked. Update the OBS URL.");
                    BuildPage();
                }
            ));
    }
}
