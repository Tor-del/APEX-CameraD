using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace ApexCamera;

public sealed partial class MainWindow
{
    public async Task ClosingWithoutPromptSmoke(string output)
    {
        pipeline.Update(pipeline.Settings with
        {
            Ui = pipeline.Settings.Ui with
            {
                ConfirmExit = false,
                CloseToTray = false
            }
        });
        var completed = new TaskCompletionSource();
        Closed += (_, _) =>
        {
            File.WriteAllText(output + ".closing.txt", "PASS: unconfirmed window close succeeds from the first request.");
            completed.TrySetResult();
        };
        Close();
        await completed.Task;
    }

    async Task ClosingSmoke(string output)
    {
        IEnumerable<FrameworkElement> Elements(DependencyObject node)
        {
            if (node is FrameworkElement element)
                yield return element;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                foreach (var item in Elements(VisualTreeHelper.GetChild(node, i)))
                    yield return item;
        }

        pipeline.Update(pipeline.Settings with
        {
            Ui = pipeline.Settings.Ui with
            {
                ConfirmExit = true,
                CloseToTray = false
            }
        });
        var closed = new TaskCompletionSource();
        int prompts = 0;
        bool accepted = false;
        var poll = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(40)
        };
        poll.Tick += (_, _) =>
        {
            var dialog = OwnedWindows.OfType<Window>().FirstOrDefault(w => Elements(w).Any(e => e.Name == "AcceptClose"));
            if (dialog == null)
                return;
            prompts++;
            var name = prompts == 1 ? "CancelClose" : "AcceptClose";
            ((Button)Elements(dialog).Single(e => e.Name == name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (prompts == 1)
                Dispatcher.BeginInvoke(
                    DispatcherPriority.ApplicationIdle,
                    () =>
                    {
                        if (closing || !IsVisible)
                            throw new InvalidOperationException("Canceled window close was not canceled");
                        accepted = true;
                        Close();
                    }
                );
        };
        Closed += (_, _) =>
        {
            poll.Stop();
            if (accepted && prompts == 2)
                File.WriteAllText(output + ".closing.txt", "PASS: one close request opens confirmation after Closing; cancel and subsequent confirmed close succeed.");
            closed.TrySetResult();
        };
        poll.Start();
        Close();
        await closed.Task;
    }
}
