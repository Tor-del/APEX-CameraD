using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ApexCamera;
public sealed partial class VideoPipeline : IAsyncDisposable
{
    readonly LatestChannel<RawFrame> frames=new();readonly CancellationTokenSource stop=new();readonly Task worker;readonly object settingsLock=new();
    readonly SemaphoreSlim cameraLock=new(1);readonly GpuRenderer renderer; readonly CameraCapture camera;readonly CaptureRetryPolicy retry;int failureCleanup;
    Settings settings;int generation;double captureStarted;readonly FrameCadence renderCadence=new(),pngCadence=new();long received,rendered;string? mediaPath;readonly LatestChannel<(OutputFrame Frame,int Generation)> output=new();readonly Task encoder;
    public TrackingEngine Tracking {get;}
    public Settings Settings {get{lock(settingsLock)return settings;}}
    public string CameraState {get;private set;}="stopped";public string RenderState {get;private set;}="ready";
    public double LastCapturedMs {get;private set;}
    public string? Error {get;private set;}public CameraMode? Actual=>camera.Actual;public bool Wanted {get;private set;}
    public CameraMode[] AvailableModes=>camera.AvailableModes;
    public string CaptureDeviceId=>camera.DeviceId;public bool SharedCapture=>camera.Shared;
    public OutputFrame? LatestFrame {get;private set;}public byte[]? LatestPng {get;private set;}
    public string Gpu=>renderer.Adapter;
    public Func<bool>? NeedsPng {get;set;}
    public Func<bool>? NeedsPreview {get;set;}public Func<int>? NativeOutputRate {get;set;}
    public static int RequiredRenderRate(bool preview,bool browser,int browserFps,int nativeFps)=>Math.Max(preview?30:0,Math.Max(browser?Math.Clamp(browserFps,1,60):0,Math.Clamp(nativeFps,0,60)));
    Settings EffectiveSettings{get{var value=Settings;return NeedsPng?.Invoke()==true?value:value with{Obs=value.Obs with{AwayEnabled=false}};}}
    public void OutputsChanged(){if(NeedsPng?.Invoke()!=true)LatestPng=null;Tracking.Refresh();}
    public event Action<OutputFrame>? Preview;
    public event Action<byte[]>? Png;
    public event Action? Changed;
    public event Action<string>? MediaRequested;
    volatile RawFrame? mediaVideoFrame;
    readonly System.Diagnostics.Stopwatch rateClock=System.Diagnostics.Stopwatch.StartNew();long rateReceived,rateRendered;double captureFps,outputFps;
    public VideoPipeline(Settings settings,bool softwareRenderer=false,CameraCapture? cameraCapture=null,CaptureRetryPolicy? retryPolicy=null){retry=retryPolicy??new();camera=cameraCapture??new();this.settings=settings.Normalize();renderer=new(softwareRenderer);Tracking=new(()=>EffectiveSettings);camera.Frame+=f=>{if(!Wanted||CameraState is not("running" or "starting"))return;retry.Reset();LastCapturedMs=f.CapturedMs;Interlocked.Increment(ref received);frames.Put(f);Tracking.Submit(f);};camera.Failed+=CaptureFailed;worker=Task.Run(Render);encoder=Task.Run(Encode);lastDemand=Clock.Ms;demandWorker=Task.Run(DemandLoop);}
    public void Update(Settings next){bool changedMedia,resetAbsence;MediaAttachment[] previousAttachments;lock(settingsLock){var value=next.Normalize();previousAttachments=settings.Attachments;resetAbsence=value.Obs.AwayEnabled!=settings.Obs.AwayEnabled;changedMedia=value.Background.Media!=settings.Background.Media||value.Background.Mode!=settings.Background.Mode;settings=value;}AttachmentMedia.SettingsChanged(previousAttachments,Settings.Attachments);if(resetAbsence){absence.Reset();PersonPresent=null;}if(changedMedia){mediaVideoFrame=null;if(CameraState!="error")Error=null;MediaRequested?.Invoke("");}Tracking.Refresh();Changed?.Invoke();}
    public async Task<CameraMode[]> Modes(string deviceId){await cameraLock.WaitAsync();try{if(!HasCaptureDemand)return [];if(Wanted)return deviceId==camera.DeviceId?camera.AvailableModes:[];CameraState="configuring";Error=null;var modes=await camera.Open(deviceId);CameraState="stopped";return modes;}catch(Exception e){Error=e.Message;CameraState="error";return [];}finally{if(!Wanted)await camera.Stop();cameraLock.Release();Changed?.Invoke();}}
    void ClearCaptureOutput(){absence.Reset();PersonPresent=null;Tracking.Clear();LatestFrame=null;LatestPng=null;Png?.Invoke(TransparentPng());}
    void CaptureFailed(string error){if(!Wanted)return;if(Interlocked.Exchange(ref failureCleanup,1)!=0)return;retry.Failed(Clock.Ms);Interlocked.Increment(ref generation);Error=CameraConflict.Message(error,Settings.Ui.Language=="en");CameraState="error";ClearCaptureOutput();Changed?.Invoke();_ = CleanupFailure();async Task CleanupFailure(){await cameraLock.WaitAsync();try{await camera.Stop();}catch(Exception e){Error+="\n"+e.Message;}finally{cameraLock.Release();Volatile.Write(ref failureCleanup,0);Changed?.Invoke();}}}
    public void CheckCaptureHealth(){if(Wanted&&CameraState=="running"&&Clock.Ms-LastCapturedMs>5000)CaptureFailed("camera_stalled");}
    public async Task Start(bool automatic=false){await cameraLock.WaitAsync();try{if(automatic&&(!Wanted||CameraState is not("standby" or "error")))return;if(!automatic)retry.Reset();Wanted=true;Interlocked.Increment(ref generation);CameraState="starting";Error=null;ClearCaptureOutput();if(!HasCaptureDemand){CameraState="standby";return;}await camera.Stop();LastCapturedMs=captureStarted=Clock.Ms;await camera.Start(Settings.Camera);if(Wanted&&HasCaptureDemand){lastDemand=Clock.Ms;LastCapturedMs=Clock.Ms;CameraState="running";}else{await camera.Stop();CameraState=Wanted?"standby":"stopped";}}catch(Exception e){retry.Failed(Clock.Ms);Error=e is TimeoutException?(Settings.Ui.Language=="en"?"The camera driver did not respond. Close other camera applications and try again.":"Драйвер камеры не ответил. Закройте другие приложения, использующие камеру, и попробуйте снова."):CameraConflict.Message(e.Message,Settings.Ui.Language=="en");CameraState="error";ClearCaptureOutput();await camera.Stop();}finally{cameraLock.Release();Changed?.Invoke();}}
    public async Task Stop(bool preserveWanted=false){await cameraLock.WaitAsync();try{if(!preserveWanted){Wanted=false;retry.Reset();}Interlocked.Increment(ref generation);CameraState="stopping";ClearCaptureOutput();Changed?.Invoke();await camera.Stop();CameraState=camera.LastStopForced?"error":"stopped";if(camera.LastStopForced)Error=Settings.Ui.Language=="en"?"Windows did not stop the camera in time. Its capture process was terminated; you can start again.":"Windows не завершила остановку камеры вовремя. Процесс захвата завершён; можно запустить камеру снова.";}finally{cameraLock.Release();Changed?.Invoke();}}
    public void SetVideoBackground(RawFrame? frame)=>mediaVideoFrame=frame;
    public void Trigger()=>renderer.Trigger();
    async Task Render(){try{await foreach(var f in frames.Read(stop.Token)){
        if(CameraState!="running"||f.CapturedMs<captureStarted)continue;var version=Volatile.Read(ref generation);var config=EffectiveSettings;
        // Both gates follow capture time: variable render cost must not change browser cadence.
        int rate=RequiredRenderRate(NeedsPreview?.Invoke()!=false,NeedsPng?.Invoke()==true,config.OutputFps,NativeOutputRate?.Invoke()??0);if(!renderCadence.Take(f.CapturedMs,rate))continue;
        try{
            if(mediaPath!=config.Background.Media+"|"+config.Background.Mode){mediaPath=config.Background.Media+"|"+config.Background.Mode;mediaVideoFrame=null;renderer.SetBackground(1,1,[0,0,0,0]);
                if(config.Background.Mode=="image"&&config.Background.Media!=""){
                    if(!File.Exists(config.Background.Media))throw new FileNotFoundException("Background image missing",config.Background.Media);
                    var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;bitmap.UriSource=new Uri(config.Background.Media);bitmap.EndInit();bitmap.Freeze();
                    var converted=new FormatConvertedBitmap(bitmap,PixelFormats.Bgra32,null,0);converted.Freeze();var bytes=new byte[converted.PixelWidth*converted.PixelHeight*4];converted.CopyPixels(bytes,converted.PixelWidth*4,0);renderer.SetBackground(converted.PixelWidth,converted.PixelHeight,bytes);
                }
                MediaRequested?.Invoke(config.Background.Mode=="video"?config.Background.Media:"");
            }
            if(config.Background.Mode=="video"&&mediaVideoFrame is {} video)renderer.SetBackground(video.Width,video.Height,video.Bgra);
            UpdatePresence(f,config);var result=renderer.Render(f,Tracking.Mask,config,AttachmentLayers(f,config));if(version!=Volatile.Read(ref generation)||CameraState!="running")continue;
            LatestFrame=result;Interlocked.Increment(ref rendered);RenderState="ready";Preview?.Invoke(result);if(NeedsPng?.Invoke()==true&&pngCadence.Take(f.CapturedMs,config.OutputFps)){output.Put((result,version));}
        }catch(Exception e){Error=e.Message;RenderState="error";LatestFrame=null;LatestPng=null;Png?.Invoke(TransparentPng());Changed?.Invoke();}
    }}catch(OperationCanceledException){} }
    async Task Encode(){try{await foreach(var item in output.Read(stop.Token)){
        var frame=item.Frame;if(NeedsPng?.Invoke()!=true||CameraState!="running"||LatestFrame==null||item.Generation!=Volatile.Read(ref generation))continue;
        var bitmap=BitmapSource.Create(frame.Width,frame.Height,96,96,PixelFormats.Bgra32,null,frame.Bgra,frame.Width*4);bitmap.Freeze();
        var codec=new PngBitmapEncoder();codec.Frames.Add(BitmapFrame.Create(bitmap));using var stream=new MemoryStream();codec.Save(stream);
        if(CameraState!="running"||LatestFrame==null||item.Generation!=Volatile.Read(ref generation))continue;var data=stream.ToArray();LatestPng=data;Png?.Invoke(data);
    }}catch(OperationCanceledException){} }
    public (double Capture,double Output) FrameRates {get{lock(rateClock){var elapsed=rateClock.Elapsed.TotalSeconds;if(elapsed>=1){captureFps=(received-rateReceived)/elapsed;outputFps=(rendered-rateRendered)/elapsed;rateReceived=received;rateRendered=rendered;rateClock.Restart();}return(captureFps,outputFps);}}}
    public object Status(){var rates=FrameRates;return new {schemaVersion=1,sessionId=Tracking.SessionId,camera=new{state=CameraState,requested=Settings.Camera,actual=Actual,error=Error},renderer=new{state=RenderState,backend="Direct3D11",gpu=Gpu,framesReceived=Interlocked.Read(ref received),framesRendered=Interlocked.Read(ref rendered),framesSkipped=Math.Max(0,received-rendered),captureFps=rates.Capture,outputFps=rates.Output},modules=new{segmentation=Tracking.Segmentation,pose=Tracking.Pose,hands=Tracking.Hands,face=Tracking.Face},maskAgeMs=Tracking.Mask is {} m?Clock.Ms-m.CapturedMs:(double?)null,diagnostics=new{segmentationMs=Tracking.SegmentationMs,poseMs=Tracking.PoseMs,faceMs=Tracking.FaceMs,handsMs=Tracking.HandsMs,workingSetBytes=Environment.WorkingSet,gpuMemoryBytes=(long?)null},output=new{state=LatestFrame==null?"idle":"ready",transport="png-websocket",fpsLimit=Settings.OutputFps}};}
    public object LatestTracking()=>new {schemaVersion=1,data=Tracking.Latest,ageMs=Tracking.Latest is {} t?Clock.Ms-t.CapturedMs:(double?)null,state=Tracking.Latest==null?"unavailable":Clock.Ms-Tracking.Latest.CapturedMs>500?"stale":Tracking.Latest.State};
    public object LatestFaceTracking()=>new {schemaVersion=1,data=Tracking.LatestFace,ageMs=Tracking.LatestFace is {} t?Clock.Ms-t.CapturedMs:(double?)null,state=Tracking.LatestFace==null?"unavailable":Clock.Ms-Tracking.LatestFace.CapturedMs>500?"stale":Tracking.LatestFace.State};
    public object LatestHandTracking()=>new {schemaVersion=1,data=Tracking.LatestHands,ageMs=Tracking.LatestHands is {} t?Clock.Ms-t.CapturedMs:(double?)null,state=Tracking.LatestHands==null?"unavailable":Clock.Ms-Tracking.LatestHands.CapturedMs>500?"stale":Tracking.LatestHands.State};
    public static byte[] TransparentPng()=>Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVQIHWP4z8DwHwAFgAI/ScLttAAAAABJRU5ErkJggg==");
    public async ValueTask DisposeAsync(){Wanted=false;stop.Cancel();await demandWorker;try{await demandOperation;}catch{}await Stop();frames.Complete();output.Complete();await Task.WhenAll(worker,encoder);Tracking.Dispose();renderer.Dispose();await camera.DisposeAsync();stop.Dispose();cameraLock.Dispose();}
}
