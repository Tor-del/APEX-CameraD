using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ApexCamera;

public sealed partial class VideoPipeline : IAsyncDisposable
{
    readonly LatestChannel<RawFrame> frames = new();
    readonly CancellationTokenSource stop = new();
    readonly Task worker;
    readonly object settingsLock = new();
    readonly bool softwareRenderer;
    GpuRenderer? awayRenderer;
    readonly SemaphoreSlim cameraLock = new(1);
    readonly GpuRenderer renderer;
    readonly CameraCapture camera;
    readonly CaptureRetryPolicy retry;
    int failureCleanup;
    Settings settings;
    int generation;
    double captureStarted;
    readonly FrameCadence renderCadence = new(), pngCadence = new();
    long received, rendered, renderAttempts, cadenceSkips, encoded;
    double lastRenderMs, lastEncodeMs;
    bool pngUncompressed;
    string? mediaPath;
    readonly LatestChannel<(OutputFrame Frame, int Generation)> output = new();
    readonly Task encoder;

    public TrackingEngine Tracking
    {
        get;
    }

    public Settings Settings
    {
        get
        {
            lock (settingsLock)
                return settings;
        }
    }

    public string CameraState { get; private set; } = "stopped";
    public string RenderState { get; private set; } = "ready";
    public double LastCapturedMs
    {
        get; private set;
    }
    public string? Error
    {
        get; private set;
    }

    public CameraMode? Actual => camera.Actual;

    public bool Wanted
    {
        get; private set;
    }

    public CameraMode[] AvailableModes => camera.AvailableModes;

    public string CaptureDeviceId => camera.DeviceId;

    public bool SharedCapture => camera.Shared;

    readonly object editorLock = new();
    bool cropEditorActive;
    RawFrame? editorFrame;

    public bool CropEditorActive
    {
        get
        {
            lock (editorLock)
                return cropEditorActive;
        }

        set
        {
            lock (editorLock)
            {
                cropEditorActive = value;
                editorFrame = null;
            }
        }
    }

    public RawFrame? EditorFrame
    {
        get
        {
            lock (editorLock)
                return editorFrame;
        }
    }

    public OutputFrame? LatestFrame
    {
        get; private set;
    }
    public byte[]? LatestPng
    {
        get; private set;
    }

    public string Gpu => renderer.Adapter;

    public Func<bool>? NeedsPng
    {
        get; set;
    }
    public Func<bool>? NeedsPreview
    {
        get; set;
    }
    public Func<int>? NativeOutputRate
    {
        get; set;
    }

    public static int RequiredRenderRate(bool preview, bool browser, int browserFps, int nativeFps) => Math.Max(preview ? 30 : 0, Math.Max(browser ? Math.Clamp(browserFps, 1, 60) : 0, Math.Clamp(nativeFps, 0, 60)));

    Settings EffectiveSettings
    {
        get
        {
            var value = Settings;
            return HasCaptureDemand ? value : value with
            {
                Obs = value.Obs with
                {
                    AwayEnabled = false
                }
            };
        }
    }

    public void OutputsChanged()
    {
        if (NeedsPng?.Invoke() != true)
            LatestPng = null;
        Tracking.Refresh();
    }

    public event Action<OutputFrame>? Preview;
    public event Action<byte[]>? Png;
    public event Action? Changed;
    public event Action<string>? MediaRequested;

    volatile RawFrame? mediaVideoFrame;
    readonly System.Diagnostics.Stopwatch rateClock = System.Diagnostics.Stopwatch.StartNew();
    long rateReceived, rateRendered, rateEncoded;
    double captureFps, outputFps, encodedFps;

    public VideoPipeline(Settings settings, bool softwareRenderer = false, CameraCapture? cameraCapture = null, CaptureRetryPolicy? retryPolicy = null)
    {
        this.softwareRenderer = softwareRenderer;
        retry = retryPolicy ?? new();
        camera = cameraCapture ?? new();
        this.settings = settings.Normalize();
        renderer = new(softwareRenderer);
        Tracking = new(() => EffectiveSettings);
        camera.Frame += f =>
        {
            if (!Wanted || CameraState is not ("running" or "starting"))
                return;
            retry.Reset();
            LastCapturedMs = f.CapturedMs;
            Interlocked.Increment(ref received);
            lock (editorLock)
                editorFrame = cropEditorActive ? f : null;
            var cropped = Settings.SourceCrop.Apply(f);
            if (cropped.SourceCrop != Settings.SourceCrop)
                return;
            frames.Put(cropped);
            Tracking.Submit(cropped);
        };
        camera.Failed += CaptureFailed;
        worker = Task.Run(Render);
        encoder = Task.Run(Encode);
        lastDemand = Clock.Ms;
        demandWorker = Task.Run(DemandLoop);
    }

    public void Update(Settings next)
    {
        bool changedMedia, resetAbsence, cropChanged;
        ObsOptions previousPresence;
        MediaAttachment[] previousAttachments;
        lock (settingsLock)
        {
            var value = next.Normalize();
            var sourceWidth = Actual?.Width ?? value.Camera.Width;
            var sourceHeight = Actual?.Height ?? value.Camera.Height;
            cropChanged = value.SourceCrop.Resolve(sourceWidth, sourceHeight) != settings.SourceCrop.Resolve(sourceWidth, sourceHeight) || value.SourceCrop.KeepOutputSize != settings.SourceCrop.KeepOutputSize || value.SourceCrop.OutputSize(sourceWidth, sourceHeight) != settings.SourceCrop.OutputSize(sourceWidth, sourceHeight);
            previousPresence = settings.Obs;
            previousAttachments = settings.Attachments;
            resetAbsence = value.Obs.AwayEnabled != settings.Obs.AwayEnabled;
            changedMedia = value.Background.Media != settings.Background.Media || value.Background.Mode != settings.Background.Mode;
            settings = value;
        }

        AttachmentMedia.SettingsChanged(previousAttachments, Settings.Attachments);
        PresenceMedia.SettingsChanged(
            [new() { Id = PresenceMediaId, Media = previousPresence.Media }],
            [new() { Id = PresenceMediaId, Media = Settings.Obs.Media, Enabled = Settings.Obs.AwayEnabled }]
        );
        if (cropChanged)
        {
            Interlocked.Increment(ref generation);
            captureStarted = Clock.Ms;
            ClearCaptureOutput(Settings.SourceCrop.KeepOutputSize);
        }

        if (resetAbsence)
        {
            absence.Reset();
            Interlocked.Exchange(ref presenceReset, 1);
            PersonPresent = null;
        }

        if (changedMedia)
        {
            mediaVideoFrame = null;
            if (CameraState != "error")
                Error = null;
            MediaRequested?.Invoke("");
        }

        if (!Settings.BrowserOutputEnabled)
            LatestPng = null;
        Tracking.Refresh();
        Changed?.Invoke();
    }

    public async Task<CameraMode[]> Modes(string deviceId)
    {
        await cameraLock.WaitAsync();
        try
        {
            if (!HasCaptureDemand)
                return [];
            if (Wanted)
                return deviceId == camera.DeviceId ? camera.AvailableModes : [];
            CameraState = "configuring";
            Error = null;
            var modes = await camera.Open(deviceId);
            CameraState = "stopped";
            return modes;
        }
        catch (Exception e)
        {
            Error = e.Message;
            CameraState = "error";
            return [];
        }
        finally
        {
            if (!Wanted)
                await camera.Stop();
            cameraLock.Release();
            Changed?.Invoke();
        }
    }

    void ClearCaptureOutput(bool keepPublishedSize = false)
    {
        lock (editorLock)
            editorFrame = null;
        Volatile.Write(ref awayMediaNeeded, 0);
        absence.Reset();
        Interlocked.Exchange(ref presenceReset, 1);
        PersonPresent = null;
        Tracking.Clear();
        LatestFrame = null;
        LatestPng = null;
        if (!keepPublishedSize)
            Png?.Invoke(TransparentPng());
    }

    void CaptureFailed(string error)
    {
        if (!Wanted)
            return;
        if (Interlocked.Exchange(ref failureCleanup, 1) != 0)
            return;
        retry.Failed(Clock.Ms);
        Interlocked.Increment(ref generation);
        Error = CameraConflict.Message(error, Settings.Ui.Language == "en");
        CameraState = "error";
        ClearCaptureOutput();
        Changed?.Invoke();
        _ = CleanupFailure();
        async Task CleanupFailure()
        {
            await cameraLock.WaitAsync();
            try
            {
                await camera.Stop();
            }
            catch (Exception e)
            {
                Error += "\n" + e.Message;
            }
            finally
            {
                cameraLock.Release();
                Volatile.Write(ref failureCleanup, 0);
                Changed?.Invoke();
            }
        }
    }

    public void CheckCaptureHealth()
    {
        if (Wanted && CameraState == "running" && Clock.Ms - LastCapturedMs > 5000)
            CaptureFailed("camera_stalled");
    }

    public async Task Start(bool automatic = false)
    {
        await cameraLock.WaitAsync();
        try
        {
            if (automatic && (!Wanted || CameraState is not ("standby" or "error")))
                return;
            if (!automatic)
                retry.Reset();
            Wanted = true;
            Interlocked.Increment(ref generation);
            CameraState = "starting";
            Error = null;
            ClearCaptureOutput();
            if (!HasCaptureDemand)
            {
                CameraState = "standby";
                return;
            }

            await camera.Stop();
            LastCapturedMs = captureStarted = Clock.Ms;
            await camera.Start(Settings.Camera);
            if (Wanted && HasCaptureDemand)
            {
                lastDemand = Clock.Ms;
                LastCapturedMs = Clock.Ms;
                CameraState = "running";
            }
            else
            {
                await camera.Stop();
                CameraState = Wanted ? "standby" : "stopped";
            }
        }
        catch (Exception e)
        {
            retry.Failed(Clock.Ms);
            Error = e is TimeoutException ? (Settings.Ui.Language == "en" ? "The camera driver did not respond. Close other camera applications and try again." : "Драйвер камеры не ответил. Закройте другие приложения, использующие камеру, и попробуйте снова.") : CameraConflict.Message(e.Message, Settings.Ui.Language == "en");
            CameraState = "error";
            ClearCaptureOutput();
            await camera.Stop();
        }
        finally
        {
            cameraLock.Release();
            Changed?.Invoke();
        }
    }

    public async Task Stop(bool preserveWanted = false)
    {
        await cameraLock.WaitAsync();
        try
        {
            if (!preserveWanted)
            {
                Wanted = false;
                retry.Reset();
            }

            Interlocked.Increment(ref generation);
            CameraState = "stopping";
            ClearCaptureOutput();
            Changed?.Invoke();
            await camera.Stop();
            CameraState = camera.LastStopForced ? "error" : "stopped";
            if (camera.LastStopForced)
                Error = Settings.Ui.Language == "en" ? "Windows did not stop the camera in time. Its capture process was terminated; you can start again." : "Windows не завершила остановку камеры вовремя. Процесс захвата завершён; можно запустить камеру снова.";
        }
        finally
        {
            cameraLock.Release();
            Changed?.Invoke();
        }
    }

    public void SetVideoBackground(RawFrame? frame) => mediaVideoFrame = frame;
    public void Trigger() => renderer.Trigger();

    int pendingAwayGlitch;

    public void TriggerAwayGlitch() => Interlocked.Exchange(ref pendingAwayGlitch, 1);

    async Task Render()
    {
        try
        {
            await foreach (var f in frames.Read(stop.Token))
            {
                if (CameraState != "running" || f.CapturedMs < captureStarted)
                    continue;
                var version = Volatile.Read(ref generation);
                var config = EffectiveSettings;
                if (f.SourceCrop != config.SourceCrop)
                    continue;
                // Both gates follow capture time: variable render cost must not change browser cadence.
                int rate = RequiredRenderRate(NeedsPreview?.Invoke() != false, NeedsPng?.Invoke() == true, config.OutputFps, NativeOutputRate?.Invoke() ?? 0);
                Interlocked.Increment(ref renderAttempts);
                if (!renderCadence.Take(f.CapturedMs, rate))
                {
                    Interlocked.Increment(ref cadenceSkips);
                    continue;
                }

                double renderStarted = Clock.Ms;
                try
                {
                    if (Interlocked.Exchange(ref presenceReset, 0) != 0)
                    {
                        presenceTransition.Reset();
                        awayCleanPlate = null;
                        verifiedAwayPlate = blankAwayPlate = null;
                        emptyFrameCapture.Reset();
                    }

                    var captureMask = Tracking.Mask;
                    UpdatePresence(f, config, captureMask);
                    var mix = presenceTransition.Update(AwayActive, f.CapturedMs, config.Obs);
                    if (mediaPath != config.Background.Media + "|" + config.Background.Mode)
                    {
                        mediaPath = config.Background.Media + "|" + config.Background.Mode;
                        mediaVideoFrame = null;
                        renderer.SetBackground(1, 1, [0, 0, 0, 0]);
                        if (config.Background.Mode == "image" && config.Background.Media != "")
                        {
                            try
                            {
                                if (!File.Exists(config.Background.Media))
                                    throw new FileNotFoundException("Background image missing", config.Background.Media);
                                var bitmap = new BitmapImage();
                                bitmap.BeginInit();
                                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                                bitmap.UriSource = new Uri(config.Background.Media);
                                bitmap.EndInit();
                                bitmap.Freeze();
                                var converted = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
                                converted.Freeze();
                                var bytes = new byte[converted.PixelWidth * converted.PixelHeight * 4];
                                converted.CopyPixels(bytes, converted.PixelWidth * 4, 0);
                                renderer.SetBackground(converted.PixelWidth, converted.PixelHeight, bytes);
                                PresenceMedia.Errors.TryRemove(PresenceMediaId, out _);
                            }
                            catch (Exception e) when (AwayActive)
                            {
                                PresenceMedia.Errors[PresenceMediaId] = e.Message;
                            }
                        }

                        MediaRequested?.Invoke(config.Background.Mode == "video" ? config.Background.Media : "");
                    }

                    if (config.Background.Mode == "video")
                    {
                        var video = mediaVideoFrame;
                        if (video != null)
                            renderer.SetVideoBackground(video);
                    }

                    var result = renderer.Render(f, captureMask, config, AttachmentLayers(f, config));
                    result = ApplyPresence(result, f, config, mix, captureMask);
                    if (version != Volatile.Read(ref generation) || CameraState != "running")
                        continue;
                    lastRenderMs = Clock.Ms - renderStarted;
                    LatestFrame = result;
                    Interlocked.Increment(ref rendered);
                    RenderState = "ready";
                    Preview?.Invoke(result);
                    if (NeedsPng?.Invoke() == true && pngCadence.Take(f.CapturedMs, config.OutputFps))
                    {
                        output.Put((result, version));
                    }
                }
                catch (Exception e)
                {
                    Error = e.Message;
                    RenderState = "error";
                    LatestFrame = null;
                    LatestPng = null;
                    Png?.Invoke(TransparentPng());
                    Changed?.Invoke();
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    async Task Encode()
    {
        using var codec = new StreamingPngEncoder();
        try
        {
            await foreach (var item in output.Read(stop.Token))
            {
                var frame = item.Frame;
                if (NeedsPng?.Invoke() != true || CameraState != "running" || LatestFrame == null || item.Generation != Volatile.Read(ref generation))
                    continue;
                double encodeStarted = Clock.Ms;
                var data = codec.Encode(frame.Width, frame.Height, frame.Bgra, Settings.OutputFps);
                pngUncompressed = codec.LastUncompressed;
                lastEncodeMs = Clock.Ms - encodeStarted;
                if (CameraState != "running" || LatestFrame == null || item.Generation != Volatile.Read(ref generation))
                    continue;
                LatestPng = data;
                Interlocked.Increment(ref encoded);
                Png?.Invoke(data);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    public (double Capture, double Output, double Encoded) FrameRates
    {
        get
        {
            lock (rateClock)
            {
                var elapsed = rateClock.Elapsed.TotalSeconds;
                if (elapsed >= 1)
                {
                    captureFps = (received - rateReceived) / elapsed;
                    outputFps = (rendered - rateRendered) / elapsed;
                    encodedFps = (encoded - rateEncoded) / elapsed;
                    rateReceived = received;
                    rateRendered = rendered;
                    rateEncoded = encoded;
                    rateClock.Restart();
                }

                return (captureFps, outputFps, encodedFps);
            }
        }
    }

    public (double RenderMs, double EncodeMs) ProcessingTimes => (lastRenderMs, lastEncodeMs);

    public object Status()
    {
        var rates = FrameRates;
        return new
        {
            schemaVersion = 1,
            sessionId = Tracking.SessionId,
            camera = new
            {
                state = CameraState,
                requested = Settings.Camera,
                actual = Actual,
                error = Error
            },
            renderer = new
            {
                state = RenderState,
                backend = "Direct3D11",
                gpu = Gpu,
                framesReceived = Interlocked.Read(ref received),
                framesRendered = Interlocked.Read(ref rendered),
                renderAttempts = Interlocked.Read(ref renderAttempts),
                cadenceSkips = Interlocked.Read(ref cadenceSkips),
                framesSkipped = Math.Max(0, received - rendered),
                captureFps = rates.Capture,
                outputFps = rates.Output
            },
            modules = new
            {
                segmentation = Tracking.Segmentation,
                pose = Tracking.Pose,
                hands = Tracking.Hands,
                face = Tracking.Face
            },
            maskAgeMs = Tracking.Mask is { } m ? Clock.Ms - m.CapturedMs : (double?)null,
            diagnostics = new
            {
                renderMs = lastRenderMs,
                pngEncodeMs = lastEncodeMs,
                pngCompression = pngUncompressed ? "none" : "fastest",
                segmentationMs = Tracking.SegmentationMs,
                poseMs = Tracking.PoseMs,
                faceMs = Tracking.FaceMs,
                handsMs = Tracking.HandsMs,
                workingSetBytes = Environment.WorkingSet,
                gpuMemoryBytes = (long?)null
            },
            output = new
            {
                state = LatestFrame == null ? "idle" : "ready",
                transport = "png-websocket",
                enabled = Settings.BrowserOutputEnabled,
                fpsLimit = Settings.OutputFps,
                encodedFps = rates.Encoded,
                framesEncoded = Interlocked.Read(ref encoded)
            }
        };
    }

    public object LatestTracking() => new
    {
        schemaVersion = 1,
        data = Tracking.Latest,
        ageMs = Tracking.Latest is { } t ? Clock.Ms - t.CapturedMs : (double?)null,
        state = Tracking.Latest == null ? "unavailable" : Clock.Ms - Tracking.Latest.CapturedMs > 500 ? "stale" : Tracking.Latest.State
    };
    public object LatestFaceTracking() => new
    {
        schemaVersion = 1,
        data = Tracking.LatestFace,
        ageMs = Tracking.LatestFace is { } t ? Clock.Ms - t.CapturedMs : (double?)null,
        state = Tracking.LatestFace == null ? "unavailable" : Clock.Ms - Tracking.LatestFace.CapturedMs > 500 ? "stale" : Tracking.LatestFace.State
    };
    public object LatestHandTracking() => new
    {
        schemaVersion = 1,
        data = Tracking.LatestHands,
        ageMs = Tracking.LatestHands is { } t ? Clock.Ms - t.CapturedMs : (double?)null,
        state = Tracking.LatestHands == null ? "unavailable" : Clock.Ms - Tracking.LatestHands.CapturedMs > 500 ? "stale" : Tracking.LatestHands.State
    };
    public static byte[] TransparentPng() => Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVQIHWP4z8DwHwAFgAI/ScLttAAAAABJRU5ErkJggg==");

    public async ValueTask DisposeAsync()
    {
        Wanted = false;
        stop.Cancel();
        await demandWorker;
        try
        {
            await demandOperation;
        }
        catch
        {
        }

        await Stop();
        frames.Complete();
        output.Complete();
        await Task.WhenAll(worker, encoder);
        Tracking.Dispose();
        renderer.Dispose();
        awayRenderer?.Dispose();
        await camera.DisposeAsync();
        stop.Dispose();
        cameraLock.Dispose();
    }
}
