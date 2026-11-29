using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace ApexCamera;

public sealed partial class MainWindow
{
    async Task ReleaseSmoke(Func<FrameworkElement, string, Task> capture)
    {
        IEnumerable<FrameworkElement> Elements(DependencyObject node)
        {
            if (node is FrameworkElement element)
                yield return element;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                foreach (var child in Elements(VisualTreeHelper.GetChild(node, i)))
                    yield return child;
        }

        foreach (bool animated in new[] {
            false,
            true
        }

        )
        {
            var splash = StartupBrand.Show(animated);
            try
            {
                var icon = Elements(splash).OfType<Image>().Single(e => e.Name == "SplashIcon");
                var scale = ((TransformGroup)icon.RenderTransform).Children.OfType<ScaleTransform>().Single();
                bool expected = animated && SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;
                if (scale.HasAnimatedProperties != expected)
                    throw new InvalidOperationException("Splash animation ignores accessibility or app settings");
                double initial = scale.ScaleX;
                await capture(splash, animated ? "splash-animated-start" : "splash-static");
                if (expected)
                {
                    await Task.Delay(650);
                    if (Math.Abs(initial - scale.ScaleX) < .0001)
                        throw new InvalidOperationException("Splash icon animation did not advance");
                    await capture(splash, "splash-animated-later");
                }
            }
            finally
            {
                splash.Close();
            }
        }

        var original = pipeline.Settings;
        page = "settings";
        BuildPage();
        UpdateLayout();
        var selectors = (Grid)Elements(body).Single(e => e.Name == "GeneralSelectors");
        var options = Elements(selectors).OfType<ComboBox>().ToArray();
        if (options.Length != 2 || Math.Abs(options[0].ActualWidth - options[1].ActualWidth) > .5 || Math.Abs(options[0].TranslatePoint(new Point(), this).Y - options[1].TranslatePoint(new Point(), this).Y) > 1)
            throw new InvalidOperationException("Theme and language must use equal compact widths on the same row");
        await capture(this, "settings-general");
        var menu = (ScrollViewer)nav!.Parent;
        if (menu.ScrollableHeight > 0.5)
            throw new InvalidOperationException("Navigation scrolls at the default window size");
        page = "about";
        BuildPage();
        pageScroll!.ScrollToHome();
        await capture(this, "about");
        foreach (bool toTray in new[] {
            false,
            true
        }

        )
        {
            var close = CloseDialog(toTray, out var remember);
            close.Show();
            close.UpdateLayout();
            var cancel = (Button)Elements(close).Single(e => e.Name == "CancelClose");
            var accept = (Button)Elements(close).Single(e => e.Name == "AcceptClose");
            if (Elements(close).OfType<Button>().Any(b => Math.Abs(b.ActualHeight - accept.ActualHeight) > .5))
                throw new InvalidOperationException("Close dialog buttons have different heights");
            if (Elements(close).Any(e => e.Name == "ExitInsteadOfHide") != toTray)
                throw new InvalidOperationException("The hide dialog is missing its exit choice");
            await capture(close, toTray ? "hide-confirmation" : "close-confirmation");
            if (remember.IsChecked == true)
                throw new InvalidOperationException("Close suppression is checked by default");
            close.Close();
        }

        _ = Dispatcher.BeginInvoke(
            DispatcherPriority.ApplicationIdle,
            () =>
            {
                var prompt = OwnedWindows.OfType<Window>().Single(w => Elements(w).Any(e => e.Name == "ExitInsteadOfHide"));
                ((Button)Elements(prompt).Single(e => e.Name == "ExitInsteadOfHide")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
        );
        if (ConfirmClose(true) != CloseAction.Exit || closing)
            throw new InvalidOperationException("Exit from the hide dialog did not select direct shutdown");
        var update = new ReleaseUpdate(
            "v9.9.9",
            "9.9.9",
            "https://github.com/Tor-del/APEX-CameraD/releases/download/v9.9.9/APEX-CameraD-Setup-9.9.9-x64.exe",
            "https://github.com/Tor-del/APEX-CameraD/releases/tag/v9.9.9"
        );
        await UpdateNoticeFocusSmoke(update);
        var dialog = UpdateDialog(update);
        dialog.Show();
        await capture(dialog, "update-dialog");
        dialog.Close();
        var skip = UpdateDialog(update);
        _ = Dispatcher.BeginInvoke(
            DispatcherPriority.ApplicationIdle,
            () => ((Button)Elements(skip).Single(e => e.Name == "SkipUpdate")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent))
        );
        skip.ShowDialog();
        if (pipeline.Settings.Ui.SkippedRelease != update.Tag || store.Load().Ui.SkippedRelease != update.Tag)
            throw new InvalidOperationException("Skipping an update was not persisted");
        var consent = AccessDialog(new(
                "test",
                "APEX ChatD",
                "read",
                "A1B2-C3D4",
                DateTimeOffset.UtcNow.AddMinutes(2),
                [new("chatd.like", "Лайк для ChatD", "hands", "thumbs_up", "right"), new("chatd.smile", "Улыбка для ChatD", "face", "smile")]
            ));
        consent.Show();
        await capture(consent, "access-gestures");
        consent.Close();
        page = "hands";
        BuildPage();
        int count = pipeline.Settings.RecognitionRules.Length;
        var create = RecognitionRuleDialog("hands");
        create.Show();
        await capture(create, "new-gesture");
        create.Close();
        create = RecognitionRuleDialog("hands");
        _ = Dispatcher.BeginInvoke(
            DispatcherPriority.ApplicationIdle,
            () =>
            {
                ((TextBox)Elements(create).Single(e => e.Name == "NewGestureName")).Text = "Лайк для стрима";
                ((Button)Elements(create).Single(e => e.Name == "ConfirmNewGesture")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
        );
        create.ShowDialog();
        if (pipeline.Settings.RecognitionRules.Length != count + 1)
            throw new InvalidOperationException("Creating a gesture failed");
        var added = pipeline.Settings.RecognitionRules.Last();
        var card = Elements(body).OfType<Border>().Single(e => e.Name == "GestureCard" && (string)e.Tag == added.Id + ":");
        card.BringIntoView();
        await capture(this, "custom-gesture");
        ((Button)Elements(card).Single(e => e.Name == "DeleteRecognitionRule")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        store.Save(pipeline.Settings);
        if (pipeline.Settings.RecognitionRules.Length != count || store.Load().RecognitionRules.Any(r => r.Id == added.Id))
            throw new InvalidOperationException("Deleting a gesture failed");
        pipeline.Update(original);
    }
}
