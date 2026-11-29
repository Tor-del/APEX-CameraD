using System.Windows;

namespace ApexCamera;

public sealed partial class MainWindow
{
    ReleaseUpdate? pendingUpdate;
    bool pendingUpdateManual, updateDialogOpen;

    bool CanShowUpdateNotice => !closing && !updateDialogOpen && IsVisible && IsActive && IsEnabled && WindowState != WindowState.Minimized;

    void QueueUpdateNotice(ReleaseUpdate update, bool manual)
    {
        pendingUpdate = update;
        pendingUpdateManual = manual;
        TryShowPendingUpdate();
    }

    bool TryShowPendingUpdate()
    {
        if (pendingUpdate == null)
            return false;
        if (!pendingUpdateManual && pipeline.Settings.Ui.SkippedRelease == pendingUpdate.Tag)
        {
            pendingUpdate = null;
            return false;
        }

        if (!CanShowUpdateNotice)
            return false;
        var update = pendingUpdate;
        pendingUpdate = null;
        pendingUpdateManual = false;
        updateDialogOpen = true;
        try
        {
            UpdateDialog(update).ShowDialog();
        }
        finally
        {
            updateDialogOpen = false;
        }

        return true;
    }
}
