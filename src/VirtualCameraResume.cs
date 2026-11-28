namespace ApexCamera;
public static class VirtualCameraResume
{
    public static UiOptions Remember(UiOptions ui,bool virtualEnabled,bool captureRunning)=>ui with{VirtualCameraEnabled=virtualEnabled,CaptureWasRunning=captureRunning};
    public static async Task Restore(UiOptions ui,Func<Task> capture,Func<Task> virtualCamera){if(ui.CaptureWasRunning)await capture();if(ui.VirtualCameraEnabled)await virtualCamera();}
}
