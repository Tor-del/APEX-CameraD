using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace ApexCamera;

public sealed partial class MainWindow
{
    async Task GuideSmoke(Func<FrameworkElement, string, Task> capture)
    {
        IEnumerable<FrameworkElement> Elements(DependencyObject node)
        {
            if (node is FrameworkElement e)
                yield return e;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                foreach (var child in Elements(VisualTreeHelper.GetChild(node, i)))
                    yield return child;
        }

        var original = pipeline.Settings;
        foreach (var language in new[] {
            "ru",
            "en"
        }

        )
        {
            pipeline.Update(original with
            {
                Ui = original.Ui with
                {
                    Language = language
                }
            });
            BuildShell();
            page = "settings";
            BuildPage();
            await capture(this, "settings-" + language);
            var dialog = GuideDialog();
            dialog.Show();
            try
            {
                await capture(dialog, "guide-" + language + "-welcome");
                for (int step = 1; step <= 4; step++)
                {
                    ((Button)Elements(dialog).Single(e => e.Name == "GuideNext")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    var video = (MediaElement)Elements(dialog).Single(e => e.Name == "GuideVideo");
                    for (int i = 0; i < 50 && video.NaturalVideoWidth == 0; i++)
                        await Task.Delay(100);
                    if (video.Source == null || video.NaturalVideoWidth == 0 || !video.IsMuted)
                        throw new InvalidOperationException("Guide clip failed to decode: " + language + " " + step);
                    await capture(dialog, "guide-" + language + "-" + step);
                }

                ((Button)Elements(dialog).Single(e => e.Name == "GuideBack")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (((TextBlock)Elements(dialog).Single(e => e.Name == "GuidePosition")).Text != "3 / 4")
                    throw new InvalidOperationException("Guide Back did not return to the previous step");
            }
            finally
            {
                dialog.Close();
            }

            string before = page;
            _ = Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => guideWindow!.Close());
            nav!.Children.OfType<Button>().Single(b => b.Tag as string == "guide").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (page != before)
                throw new InvalidOperationException("Guide navigation replaced the selected section");
        }

        pipeline.Update(original);
        BuildShell();
    }
}
