namespace ApexCamera;

public sealed partial class MainWindow
{
    Task captureChangeTask = Task.CompletedTask;

    async Task ChangeCapture(Func<Task> update)
    {
        if (starting || closing)
            return;
        starting = true;
        UpdateStatus();
        async Task Execute()
        {
            try
            {
                await CaptureReconfiguration.Run(
                    pipeline.Wanted,
                    () => pipeline.Stop(),
                    () => closing ? Task.CompletedTask : update(),
                    () => closing ? Task.CompletedTask : pipeline.Start()
                );
            }
            finally
            {
                starting = false;
                if (!closing)
                {
                    cameraModesRefresh?.Invoke();
                    UpdateStatus();
                }
            }
        }

        captureChangeTask = Execute();
        await captureChangeTask;
    }

    async Task ChangeCamera(CameraOptions camera, bool forceQuery = false)
    {
        if (camera == pipeline.Settings.Camera && !forceQuery)
            return;
        try
        {
            await ChangeCapture(async () =>
            {
                Apply(s => s with { Camera = camera });
                await QueryModes(camera.DeviceId, forceQuery);
                if (!closing && modeCache.TryGetValue(camera.DeviceId, out var modes) && CameraModes.Select(modes, camera) is { } selected)
                    Apply(s => s with { Camera = s.Camera with { Width = selected.Width, Height = selected.Height, Fps = selected.Fps, Subtype = camera.Subtype == "" ? "" : selected.Subtype } });
            });
        }
        catch (Exception e)
        {
            status.Text = e.Message;
        }
    }
}
