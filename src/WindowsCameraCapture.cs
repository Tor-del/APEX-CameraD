using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Devices.Enumeration;
using Windows.Graphics.Imaging;
using Windows.Media.Capture;
using Windows.Media.Capture.Frames;
using Windows.Media.MediaProperties;

namespace ApexCamera;

public sealed class WindowsCameraCapture : ICameraBackend
{
    MediaCapture? capture;
    MediaFrameReader? reader;
    long number;
    int busy;
    volatile bool stopping, starting;
    volatile string? startupFailure;

    public bool Shared
    {
        get; private set;
    }

    readonly object failureGate = new();
    MediaStreamType streamType = MediaStreamType.VideoRecord;

    public event Action<RawFrame>? Frame;
    public event Action<string>? Failed;

    public CameraMode? Actual
    {
        get; private set;
    }
    public CameraMode[] AvailableModes { get; private set; } = [];
    public string DeviceId { get; private set; } = "";

    public static async Task<CameraDevice[]> Devices() => (await DeviceInformation.FindAllAsync(DeviceClass.VideoCapture)).Where(d => !d.Name.Contains("APEX CameraD", StringComparison.OrdinalIgnoreCase))
        .Select(d => new CameraDevice(d.Id, d.Name))
        .ToArray();
    public async Task<CameraMode[]> Open(string deviceId) => await OpenMode(deviceId, false);

    async Task<CameraMode[]> OpenMode(string deviceId, bool shared)
    {
        await Stop();
        stopping = false;
        AvailableModes = [];
        DeviceId = deviceId;
        Shared = shared;
        capture = new MediaCapture();
        try
        {
            await capture.InitializeAsync(new MediaCaptureInitializationSettings { VideoDeviceId = deviceId, StreamingCaptureMode = StreamingCaptureMode.Video, MemoryPreference = MediaCaptureMemoryPreference.Cpu, SharingMode = shared ? MediaCaptureSharingMode.SharedReadOnly : MediaCaptureSharingMode.ExclusiveControl });
            capture.Failed += OnFailed;
            capture.CaptureDeviceExclusiveControlStatusChanged += ControlChanged;
            streamType = capture.FrameSources.Values.Any(s => s.Info.SourceKind == MediaFrameSourceKind.Color && s.Info.MediaStreamType == MediaStreamType.VideoRecord) ? MediaStreamType.VideoRecord : MediaStreamType.VideoPreview;
            return AvailableModes = CameraModes.Usable(capture.VideoDeviceController.GetAvailableMediaStreamProperties(streamType).OfType<VideoEncodingProperties>()
                    .Select(p => new CameraMode((int)p.Width, (int)p.Height, (int)Math.Round(p.FrameRate.Numerator / (double)Math.Max(1, p.FrameRate.Denominator)), p.Subtype)));
        }
        catch (Exception e) when (!shared && CameraConflict.IsSharingError(e.HResult))
        {
            await Stop();
            return await OpenMode(deviceId, true);
        }
        catch
        {
            await Stop();
            throw;
        }
    }

    public async Task Start(CameraOptions options)
    {
        starting = true;
        startupFailure = null;
        try
        {
            try
            {
                await StartMode(options);
                CheckStartup();
            }
            catch (Exception e) when (!Shared && CameraConflict.IsSharingError(e.HResult))
            {
                await Stop();
                starting = true;
                startupFailure = null;
                await OpenMode(options.DeviceId, true);
                await StartMode(options);
                CheckStartup();
            }
        }
        finally
        {
            starting = false;
        }
    }

    void CheckStartup()
    {
        string? failure;
        lock (failureGate)
        {
            starting = false;
            failure = startupFailure;
            startupFailure = null;
        }

        if (failure == "camera_conflict")
            throw new System.Runtime.InteropServices.COMException(failure, CameraConflict.SharingHResult);
        if (failure != null)
            throw new InvalidOperationException(failure);
    }

    void ReportFailure(string error)
    {
        lock (failureGate)
        {
            if (starting)
            {
                startupFailure = error;
                return;
            }
        }

        Failed?.Invoke(error);
    }

    async Task StartMode(CameraOptions options)
    {
        if (capture == null)
            await Open(options.DeviceId);
        var modes = capture!.VideoDeviceController.GetAvailableMediaStreamProperties(streamType).OfType<VideoEncodingProperties>().ToArray();
        var selected = CameraModes.Select(AvailableModes, options) ?? throw new InvalidOperationException("No camera modes");
        var mode = modes.First(m => (int)m.Width == selected.Width && (int)m.Height == selected.Height && m.Subtype == selected.Subtype && (int)Math.Round(m.FrameRate.Numerator / (double)Math.Max(1, m.FrameRate.Denominator)) == selected.Fps);
        if (!Shared)
            await capture.VideoDeviceController.SetMediaStreamPropertiesAsync(streamType, mode);
        var source = capture.FrameSources.Values.FirstOrDefault(s => s.Info.SourceKind == MediaFrameSourceKind.Color && s.Info.MediaStreamType == streamType) ?? capture.FrameSources.Values.FirstOrDefault(s => s.Info.SourceKind == MediaFrameSourceKind.Color) ?? throw new InvalidOperationException("No color frame source");
        reader = await capture.CreateFrameReaderAsync(source, MediaEncodingSubtypes.Bgra8);
        reader.AcquisitionMode = MediaFrameReaderAcquisitionMode.Realtime;
        reader.FrameArrived += Arrived;
        var result = await reader.StartAsync();
        if (result == MediaFrameReaderStartStatus.ExclusiveControlNotAvailable)
            throw new System.Runtime.InteropServices.COMException("Camera is controlled by another application", CameraConflict.SharingHResult);
        if (result != MediaFrameReaderStartStatus.Success)
            throw new InvalidOperationException("Camera start: " + result);
        var fmt = source.CurrentFormat;
        Actual = new(
            (int)fmt.VideoFormat.Width,
            (int)fmt.VideoFormat.Height,
            (int)Math.Round(fmt.FrameRate.Numerator / (double)Math.Max(1, fmt.FrameRate.Denominator)),
            fmt.Subtype
        );
    }

    void OnFailed(MediaCapture sender, MediaCaptureFailedEventArgs e)
    {
        if (!stopping && sender == capture)
            ReportFailure(CameraConflict.IsSharingError(unchecked((int)e.Code)) ? "camera_conflict" : $"Camera: {e.Message} (0x{e.Code:X})");
    }

    void ControlChanged(MediaCapture sender, MediaCaptureDeviceExclusiveControlStatusChangedEventArgs e)
    {
        if (sender == capture && !Shared && !stopping && e.Status == MediaCaptureDeviceExclusiveControlStatus.SharedReadOnlyAvailable)
            ReportFailure("camera_conflict");
    }

    void Arrived(MediaFrameReader sender, MediaFrameArrivedEventArgs args)
    {
        if (stopping || Interlocked.Exchange(ref busy, 1) != 0)
            return;
        try
        {
            using var frame = sender.TryAcquireLatestFrame();
            using var bitmap = frame?.VideoMediaFrame?.SoftwareBitmap;
            if (bitmap == null)
                return;
            using var converted = SoftwareBitmap.Convert(bitmap, BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore);
            var bytes = new byte[converted.PixelWidth * converted.PixelHeight * 4];
            converted.CopyToBuffer(bytes.AsBuffer());
            Frame?.Invoke(new(Interlocked.Increment(ref number), Clock.Ms, DateTimeOffset.UtcNow, converted.PixelWidth, converted.PixelHeight, bytes));
        }
        catch (Exception e)
        {
            if (!stopping)
                Failed?.Invoke(e.Message);
        }
        finally
        {
            Volatile.Write(ref busy, 0);
        }
    }

    public async Task Stop()
    {
        stopping = true;
        if (reader != null)
        {
            reader.FrameArrived -= Arrived;
            try
            {
                await reader.StopAsync();
            }
            catch
            {
            }

            reader.Dispose();
            reader = null;
        }

        if (capture != null)
        {
            capture.Failed -= OnFailed;
            capture.CaptureDeviceExclusiveControlStatusChanged -= ControlChanged;
            capture.Dispose();
            capture = null;
        }

        Actual = null;
    }

    public async ValueTask DisposeAsync() => await Stop();
}
