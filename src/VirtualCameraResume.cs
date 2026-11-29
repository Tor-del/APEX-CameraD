namespace ApexCamera;

public static class VirtualCameraResume
{
    public static bool CanSwitchFormat(bool consumersActive, double stableMilliseconds) => !consumersActive && stableMilliseconds >= 500;
    public static UiOptions Remember(UiOptions ui, bool virtualEnabled, bool captureRunning) => ui with
    {
        VirtualCameraEnabled = virtualEnabled,
        CaptureWasRunning = captureRunning
    };

    public static async Task Restore(UiOptions ui, Func<Task> capture, Func<Task> virtualCamera, Func<Task>? updateComponent = null)
    {
        if (ui.VirtualCameraEnabled && updateComponent != null)
            await updateComponent();
        if (ui.CaptureWasRunning)
            await capture();
        if (ui.VirtualCameraEnabled)
            await virtualCamera();
    }
}
