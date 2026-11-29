namespace ApexCamera;

public sealed partial class VideoPipeline
{
    readonly SourceSlate slate = new();
    Task demandWorker = Task.CompletedTask, demandOperation = Task.CompletedTask;
    double lastDemand, lastSlate;

    public bool RetryPending => retry.Pending;

    public int RetrySeconds => retry.Seconds(Clock.Ms);

    public Func<bool>? NeedsTracking
    {
        get; set;
    }

    public bool HasCaptureDemand => CaptureDemand.Needed(NeedsPreview?.Invoke() != false, NeedsPng?.Invoke() == true, (NativeOutputRate?.Invoke() ?? 0) > 0, NeedsTracking?.Invoke() == true);

    (OutputFrame Frame, byte[] Png) StandbySlate()
    {
        var format = VirtualVideoFormat.From(Settings, Actual);
        return slate.Get(format.Width, format.Height, Settings.Ui.Language, CameraState == "starting");
    }

    public OutputFrame StandbyFrame() => StandbySlate().Frame;
    public byte[] StandbyPng() => StandbySlate().Png;

    async Task PauseIdle()
    {
        await cameraLock.WaitAsync();
        try
        {
            if (Wanted && CameraState == "running" && !HasCaptureDemand)
            {
                Interlocked.Increment(ref generation);
                CameraState = "pausing";
                ClearCaptureOutput();
                await camera.Stop();
                CameraState = "standby";
                Changed?.Invoke();
            }
        }
        finally
        {
            cameraLock.Release();
        }
    }

    async Task DemandLoop()
    {
        try
        {
            while (!stop.IsCancellationRequested)
            {
                if (HasCaptureDemand)
                    lastDemand = Clock.Ms;
                if (demandOperation.IsCompleted)
                {
                    if (demandOperation.IsFaulted)
                    {
                        Error = demandOperation.Exception?.GetBaseException().Message;
                        Changed?.Invoke();
                    }

                    if (Wanted && CameraState == "standby" && HasCaptureDemand)
                        demandOperation = Start(true);
                    else if (CameraState == "error" && retry.Take(Clock.Ms, Wanted, HasCaptureDemand))
                        demandOperation = Start(true);
                    else if (Wanted && CameraState == "running" && !HasCaptureDemand && Clock.Ms - lastDemand >= 1000)
                        demandOperation = PauseIdle();
                }

                if (CameraState != "running" && Clock.Ms - lastSlate >= 500 && (NeedsPng?.Invoke() == true || (NativeOutputRate?.Invoke() ?? 0) > 0))
                {
                    lastSlate = Clock.Ms;
                    var value = StandbySlate();
                    if (NeedsPng?.Invoke() == true)
                    {
                        LatestPng = value.Png;
                        Png?.Invoke(value.Png);
                    }

                    if ((NativeOutputRate?.Invoke() ?? 0) > 0)
                        Preview?.Invoke(value.Frame);
                }

                await Task.Delay(200, stop.Token);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e)
        {
            Error = e.Message;
            Changed?.Invoke();
        }
    }
}
