using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace ApexCamera;

public sealed partial class MainWindow
{
    readonly GestureActivity gestureActivity = new();
    readonly Dictionary<string, (Border Card, TextBlock Badge)> gestureIndicators = [];
    readonly Dictionary<string, DispatcherTimer> gestureExpiryTimers = [];

    void ClearGestureIndicators()
    {
        foreach (var timer in gestureExpiryTimers.Values)
            timer.Stop();
        gestureExpiryTimers.Clear();
        gestureIndicators.Clear();
    }

    void OnRecognitionActivity(object value)
    {
        if (value is not RecognitionEvent e)
            return;
        gestureActivity.Record(e.RuleId, "", Clock.Ms);
        if (!closing && !Dispatcher.HasShutdownStarted)
            Dispatcher.BeginInvoke(() => FlashGesture(e.RuleId + ":"));
    }

    void FlashGesture(string key)
    {
        if (!gestureIndicators.TryGetValue(key, out var view))
            return;
        double remaining = gestureActivity.Remaining(key, Clock.Ms);
        if (remaining <= 0)
            return;
        var border = view.Card;
        var badge = view.Badge;
        badge.BeginAnimation(OpacityProperty, null);
        badge.Opacity = 1;
        badge.Visibility = Visibility.Visible;
        border.BorderBrush = accent;
        void Finish()
        {
            badge.Visibility = Visibility.Collapsed;
            border.BorderBrush = (Brush)Resources["ApexBorder"];
        }

        bool animate = pipeline.Settings.Ui.Animations && SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;
        if (animate)
        {
            var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(remaining * .6))
            {
                BeginTime = TimeSpan.FromMilliseconds(remaining * .4),
                FillBehavior = FillBehavior.HoldEnd
            };
            badge.BeginAnimation(OpacityProperty, fade, HandoffBehavior.SnapshotAndReplace);
        }

        if (gestureExpiryTimers.Remove(key, out var previous))
            previous.Stop();
        var clear = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(remaining)
        };
        gestureExpiryTimers[key] = clear;
        clear.Tick += (_, _) =>
        {
            clear.Stop();
            if (gestureExpiryTimers.TryGetValue(key, out var current) && ReferenceEquals(current, clear))
            {
                gestureExpiryTimers.Remove(key);
                badge.BeginAnimation(OpacityProperty, null);
                Finish();
            }
        };
        clear.Start();
    }
}
