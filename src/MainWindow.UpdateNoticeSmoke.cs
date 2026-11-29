using System.Windows;
using System.Windows.Threading;

namespace ApexCamera;

public sealed partial class MainWindow
{
    async Task UpdateNoticeFocusSmoke(ReleaseUpdate update)
    {
        var previousState = WindowState;
        try
        {
            WindowState = WindowState.Minimized;
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            QueueUpdateNotice(update, false);
            if (pendingUpdate != update || updateDialogOpen || TryShowPendingUpdate())
                throw new InvalidOperationException("Update notification must wait while minimized");
            Hide();
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            if (pendingUpdate != update || TryShowPendingUpdate() || IsVisible)
                throw new InvalidOperationException("Update notification restored the hidden/tray window");
            // A manual network response arriving after Hide must obey the same focus rule.
            QueueUpdateNotice(update, true);
            if (pendingUpdate != update || TryShowPendingUpdate())
                throw new InvalidOperationException("Manual update result must not pop up after losing visibility");
        }
        finally
        {
            pendingUpdate = null;
            pendingUpdateManual = false;
            WindowState = previousState;
            Show();
            Activate();
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        }
    }
}
