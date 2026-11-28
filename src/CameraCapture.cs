using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Devices.Enumeration;
using Windows.Graphics.Imaging;
using Windows.Media.Capture;
using Windows.Media.Capture.Frames;
using Windows.Media.MediaProperties;

namespace ApexCamera;
public sealed record CameraDevice(string Id,string Name) {public override string ToString()=>Name;}
public sealed record CameraMode(int Width,int Height,int Fps,string Subtype) {public override string ToString()=>$"{Width} × {Height} · {Fps} FPS ({Subtype})";}
public sealed class CameraCapture : IAsyncDisposable
{
    MediaCapture? capture; MediaFrameReader? reader; long number; int busy;bool stopping;
    MediaStreamType streamType=MediaStreamType.VideoRecord;
    public event Action<RawFrame>? Frame; public event Action<string>? Failed;
    public CameraMode? Actual {get;private set;}
    public CameraMode[] AvailableModes {get;private set;}=[];
    public string DeviceId {get;private set;}="";
    public static async Task<CameraDevice[]> Devices()=> (await DeviceInformation.FindAllAsync(DeviceClass.VideoCapture)).Where(d=>!d.Name.Contains("APEX CameraD",StringComparison.OrdinalIgnoreCase)).Select(d=>new CameraDevice(d.Id,d.Name)).ToArray();
    public async Task<CameraMode[]> Open(string deviceId)
    {
        await Stop();stopping=false;AvailableModes=[];DeviceId=deviceId;
        capture=new MediaCapture();
        try {
            await capture.InitializeAsync(new MediaCaptureInitializationSettings {VideoDeviceId=deviceId,StreamingCaptureMode=StreamingCaptureMode.Video,MemoryPreference=MediaCaptureMemoryPreference.Cpu,SharingMode=MediaCaptureSharingMode.ExclusiveControl});
            capture.Failed+=OnFailed;
            streamType=capture.FrameSources.Values.Any(s=>s.Info.SourceKind==MediaFrameSourceKind.Color&&s.Info.MediaStreamType==MediaStreamType.VideoRecord)?MediaStreamType.VideoRecord:MediaStreamType.VideoPreview;
            return AvailableModes=CameraModes.Usable(capture.VideoDeviceController.GetAvailableMediaStreamProperties(streamType).OfType<VideoEncodingProperties>().Select(p=>new CameraMode((int)p.Width,(int)p.Height,(int)Math.Round(p.FrameRate.Numerator/(double)Math.Max(1,p.FrameRate.Denominator)),p.Subtype)));
        }catch{await Stop();throw;}
    }
    public async Task Start(CameraOptions options)
    {
        if(capture==null)await Open(options.DeviceId);
        var modes=capture!.VideoDeviceController.GetAvailableMediaStreamProperties(streamType).OfType<VideoEncodingProperties>().ToArray();
        var selected=CameraModes.Select(AvailableModes,options)??throw new InvalidOperationException("No camera modes");
        var mode=modes.First(m=>(int)m.Width==selected.Width&&(int)m.Height==selected.Height&&m.Subtype==selected.Subtype&&(int)Math.Round(m.FrameRate.Numerator/(double)Math.Max(1,m.FrameRate.Denominator))==selected.Fps);
        await capture.VideoDeviceController.SetMediaStreamPropertiesAsync(streamType,mode);
        var source=capture.FrameSources.Values.FirstOrDefault(s=>s.Info.SourceKind==MediaFrameSourceKind.Color && s.Info.MediaStreamType==streamType)??capture.FrameSources.Values.FirstOrDefault(s=>s.Info.SourceKind==MediaFrameSourceKind.Color)??throw new InvalidOperationException("No color frame source");
        reader=await capture.CreateFrameReaderAsync(source,MediaEncodingSubtypes.Bgra8);
        reader.AcquisitionMode=MediaFrameReaderAcquisitionMode.Realtime;
        reader.FrameArrived+=Arrived;
        var result=await reader.StartAsync();if(result!=MediaFrameReaderStartStatus.Success)throw new InvalidOperationException("Camera start: "+result);
        var fmt=source.CurrentFormat;
        Actual=new((int)fmt.VideoFormat.Width,(int)fmt.VideoFormat.Height,(int)Math.Round(fmt.FrameRate.Numerator/(double)Math.Max(1,fmt.FrameRate.Denominator)),fmt.Subtype);
    }
    void OnFailed(MediaCapture sender,MediaCaptureFailedEventArgs e)=>Failed?.Invoke($"Camera: {e.Message} (0x{e.Code:X})");
    void Arrived(MediaFrameReader sender,MediaFrameArrivedEventArgs args)
    {
        if(stopping||Interlocked.Exchange(ref busy,1)!=0)return;
        try {
            using var frame=sender.TryAcquireLatestFrame();
            using var bitmap=frame?.VideoMediaFrame?.SoftwareBitmap;
            if(bitmap==null)return;
            using var converted=SoftwareBitmap.Convert(bitmap,BitmapPixelFormat.Bgra8,BitmapAlphaMode.Ignore);
            var bytes=new byte[converted.PixelWidth*converted.PixelHeight*4];converted.CopyToBuffer(bytes.AsBuffer());
            Frame?.Invoke(new(Interlocked.Increment(ref number),Clock.Ms,DateTimeOffset.UtcNow,converted.PixelWidth,converted.PixelHeight,bytes));
        }catch(Exception e){if(!stopping)Failed?.Invoke(e.Message);}finally{Volatile.Write(ref busy,0);}
    }
    public async Task Stop()
    {
        stopping=true;
        if(reader!=null){reader.FrameArrived-=Arrived;try{await reader.StopAsync();}catch{}reader.Dispose();reader=null;}
        if(capture!=null){capture.Failed-=OnFailed;capture.Dispose();capture=null;}
        Actual=null;
    }
    public async ValueTask DisposeAsync()=>await Stop();
}
