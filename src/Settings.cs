using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Security.AccessControl;
using System.Security.Principal;

namespace ApexCamera;
public sealed record CameraOptions(string DeviceId = "", int Width = 1280, int Height = 720, int Fps = 30, string Subtype = "");
public sealed record ImageOptions(bool Mirror = false, int Rotation = 0, float Zoom = 1, float CropX = 0, float CropY = 0,bool Enabled=true);
public sealed record EffectOptions
{
    public float CropLeft {get;init;}public float CropRight {get;init;}public float CropTop {get;init;}public float CropBottom {get;init;}public bool CropResize {get;init;}
    public float TransformScaleX {get;init;}=100;public float TransformScaleY {get;init;}=100;public float TransformX {get;init;}public float TransformY {get;init;}public float TransformRotation {get;init;}public bool TransformFlipX {get;init;}public bool TransformFlipY {get;init;}
    public float ParticleAmount {get;init;}=50;
    public int ParticleDuration {get;init;}=1400;public float ParticleSize {get;init;}=6;public float ParticleTravel {get;init;}=180;
    public string Id { get; init; } = "chromatic";
    public bool Enabled { get; init; } = true;
    public string Target { get; init; } = "frame";
    public float OffsetX { get; init; } = 3; public float OffsetY { get; init; } = 1;
    public bool Radial { get; init; } public float Modulation { get; init; } = 15;
    public float Intensity { get; init; } = 100;
    public float Weak { get; init; } = 30; public float Strong { get; init; } = 80;
    public float Probability { get; init; } = 15;
    public int MinDuration { get; init; } = 120; public int MaxDuration { get; init; } = 260;
    public int MinInterval { get; init; } = 1800; public int MaxInterval { get; init; } = 3500;
    public float Columns { get; init; } = 5; public int NoiseSize { get; init; } = 64;
    public float ColorShift { get; init; } = 3; public string Trigger { get; init; } = "random";
    public float Density { get; init; } = 125; public float Speed { get; init; }
    public float Gamma {get;init;}=1;public float Contrast {get;init;}public float Brightness {get;init;}public float Hue {get;init;}
    public float VignetteRadius {get;init;}=.5f;public float VignetteSoftness {get;init;}=.8f;
    public float BarHeight {get;init;}=12;
    public float MaskCornerRadius {get;init;}=.2f;public string MaskShape {get;init;}="circle";public string MaskImage {get;init;}="";public string MaskChannel {get;init;}="auto";public float MaskScale {get;init;}=.9f;public float MaskX {get;init;}public float MaskY {get;init;}public float MaskRotation {get;init;}public float MaskFeather {get;init;}=1;public bool MaskInvert {get;init;}
    public float GrainSize {get;init;}=1;public float GrainSpeed {get;init;}=30;public float GrainDirection {get;init;}=90;public float GrainEvolution {get;init;}=24;
    public float VhsShift {get;init;}=12;public float VhsBandHeight {get;init;}=3;public float VhsSpeed {get;init;}=1;public int ColorLevels {get;init;}=6;public int PixelSize {get;init;}=12;
    public string AuraColor {get;init;}="#66AAFF";public float AuraRadius {get;init;}=35;public float AuraPulseSpeed {get;init;}=1;public float AuraPulseAmount {get;init;}
    public float OutlineWidth {get;init;}=1.5f;public float OutlineSensitivity {get;init;}=60;public float OutlineSoftness {get;init;}=20;public string OutlineColor {get;init;}="#161616";
    public float CartoonRadius {get;init;}=3;public float CartoonSmoothness {get;init;}=65;
    public string KeyColor {get;init;}="#FF0000";public float ColorTolerance {get;init;}=10;public float ColorSoftness {get;init;}=5;public float MinSaturation {get;init;}=25;
    public static EffectOptions Create(string id) => new() { Id = id, Target=id=="aura"?"person":"frame", Intensity = id == "scanlines" ? 25 : id=="vignette"?60:id=="aura"?70:id=="film_grain"?15:100 };
    public EffectOptions Normalize() {
        float left=Clamp(CropLeft,0,99),right=Clamp(CropRight,0,99),top=Clamp(CropTop,0,99),bottom=Clamp(CropBottom,0,99);
        float horizontal=Math.Max(1,(left+right)/99),vertical=Math.Max(1,(top+bottom)/99);
        return this with {
        CropLeft=left/horizontal,CropRight=right/horizontal,CropTop=top/vertical,CropBottom=bottom/vertical,
        TransformScaleX=Clamp(TransformScaleX,10,400),TransformScaleY=Clamp(TransformScaleY,10,400),TransformX=Clamp(TransformX,-100,100),TransformY=Clamp(TransformY,-100,100),TransformRotation=Clamp(TransformRotation,-180,180),
        ParticleAmount=Clamp(ParticleAmount,0,100),ParticleDuration=Math.Clamp(ParticleDuration,200,10000),ParticleSize=Clamp(ParticleSize,2,32),ParticleTravel=Clamp(ParticleTravel,20,600),
        Target = Id=="aura"?"person":Id is not("letterbox" or "mask" or "crop" or "transform")&&Target is "person" or "background" ? Target : "frame",
        MaskCornerRadius=Clamp(MaskCornerRadius,0,1),MaskShape=MaskShape is "square" or "rounded" or "star" or "image" or "triangle" or "diamond" or "hexagon"?MaskShape:"circle",MaskImage=MaskImage??"",MaskChannel=MaskChannel is "alpha" or "brightness"?MaskChannel:"auto",MaskScale=Clamp(MaskScale,.05f,2),MaskX=Clamp(MaskX,-1,1),MaskY=Clamp(MaskY,-1,1),MaskRotation=Clamp(MaskRotation,-180,180),MaskFeather=Clamp(MaskFeather,0,40),GrainSize=Clamp(GrainSize,1,8),GrainSpeed=Clamp(GrainSpeed,0,300),GrainDirection=Clamp(GrainDirection,0,360),GrainEvolution=Clamp(GrainEvolution,0,60),VhsShift=Clamp(VhsShift,0,80),VhsBandHeight=Clamp(VhsBandHeight,1,40),VhsSpeed=Clamp(VhsSpeed,0,5),ColorLevels=Math.Clamp(ColorLevels,2,32),PixelSize=Math.Clamp(PixelSize,2,100),
        Hue=Clamp(Hue,-180,180),
        AuraColor=System.Text.RegularExpressions.Regex.IsMatch(AuraColor??"","^#[0-9a-fA-F]{6}$")?AuraColor!:"#66AAFF",AuraRadius=Clamp(AuraRadius,1,160),AuraPulseSpeed=Clamp(AuraPulseSpeed,0,4),AuraPulseAmount=Clamp(AuraPulseAmount,0,100),OutlineWidth=Clamp(OutlineWidth,.5f,32),OutlineSensitivity=Clamp(OutlineSensitivity,0,100),OutlineSoftness=Clamp(OutlineSoftness,1,100),OutlineColor=System.Text.RegularExpressions.Regex.IsMatch(OutlineColor??"","^#[0-9a-fA-F]{6}$")?OutlineColor!:"#161616",CartoonRadius=Clamp(CartoonRadius,1,8),CartoonSmoothness=Clamp(CartoonSmoothness,0,100),
        Gamma=Clamp(Gamma,.1f,3),Contrast=Clamp(Contrast,-100,100),Brightness=Clamp(Brightness,-100,100),VignetteRadius=Clamp(VignetteRadius,0,1.4f),VignetteSoftness=Clamp(VignetteSoftness,.01f,1.4f),BarHeight=Clamp(BarHeight,0,45),KeyColor=System.Text.RegularExpressions.Regex.IsMatch(KeyColor??"","^#[0-9a-fA-F]{6}$")?KeyColor!:"#FF0000",ColorTolerance=Clamp(ColorTolerance,0,180),ColorSoftness=Clamp(ColorSoftness,.1f,90),MinSaturation=Clamp(MinSaturation,0,100),
        OffsetX = Clamp(OffsetX,-80,80), OffsetY = Clamp(OffsetY,-80,80), Modulation=Clamp(Modulation,0,100), Intensity=Clamp(Intensity,0,100),
        Weak=Clamp(Weak,0,100),Strong=Clamp(Strong,0,100),Probability=Clamp(Probability,0,100),Columns=Clamp(Columns,1,100),ColorShift=Clamp(ColorShift,0,50),
        MinDuration=Step(Math.Min(MinDuration,MaxDuration),20,3000,20),MaxDuration=Step(Math.Max(MinDuration,MaxDuration),20,3000,20),
        MinInterval=Step(Math.Min(MinInterval,MaxInterval),100,20000,100),MaxInterval=Step(Math.Max(MinInterval,MaxInterval),100,20000,100),
        NoiseSize=Step(NoiseSize,16,256,16), Density=Clamp(Density,5,400),Speed=Clamp(Speed,-200,200),Trigger=Trigger=="manual"?"manual":"random"
    };
    }
    public static float Clamp(float x,float min,float max)=>float.IsFinite(x)?Math.Clamp(x,min,max):min;
    static int Step(int x,int min,int max,int step)=>(int)Math.Round(Math.Clamp(x,min,max)/(double)step)*step;
}
public sealed record BackgroundOptions(string Mode="original",string Color="#253148",string Media="",float Blur=12,float Softness=.12f,float Smoothing=.5f,int MaxMaskAge=250);
public sealed record RecognitionOptions(string Backend="Auto",int Hz=15,float Confidence=.5f)
{
    public RecognitionOptions Normalize()=>this with{Backend=Backend is "CPU" or "GPU"?Backend:"Auto",Hz=Math.Clamp(Hz,1,30),Confidence=EffectOptions.Clamp(Confidence,.1f,.95f)};
}
public sealed record ModelOptions([property:JsonIgnore] bool Segmentation=false,bool Pose=false,bool Face=false,float FaceSmoothing=.35f,bool Hands=false,RecognitionOptions? FaceProcessing=null,RecognitionOptions? HandsProcessing=null,RecognitionOptions? PoseProcessing=null)
{
    public RecognitionOptions Processing(string module)=>module switch{"face"=>FaceProcessing??new(Confidence:.6f),"hands"=>HandsProcessing??new(Confidence:.65f),_=>PoseProcessing??new()};
}
public sealed record UiOptions(string Theme="system",string Language="ru",bool CloseToTray=false,bool Animations=true,bool ShowSkeleton=false,bool ShowFaceLandmarks=true,bool ShowHandLandmarks=true,bool StartMinimized=false,bool StartWithWindows=false,bool ConfirmExit=true,string SkippedRelease="",bool VirtualCameraEnabled=false,bool CaptureWasRunning=false);
public sealed record Settings
{
    // Away fields retain their serialized location for compatibility with existing presets.
    public ObsOptions Obs {get;init;}=new();
    [JsonIgnore] public ImageOptions ActiveImage=>Image.Enabled?Image:new();
    public SourceCropOptions SourceCrop {get;init;}=new();
    public VirtualOutputOptions VirtualOutput {get;init;}=new();
    public MediaAttachment[] Attachments {get;init;}=[];
    public RecognitionRule[] RecognitionRules {get;init;}=RecognitionCatalog.Defaults();
    [JsonIgnore] public bool NeedsSegmentation=>Obs.AwayEnabled||Background.Mode!="original"||Effects.Any(e=>e.Enabled&&e.Target is "person" or "background");
    public int SchemaVersion { get; init; } = 1;
    public CameraOptions Camera { get; init; } = new(); public ImageOptions Image { get; init; } = new();
    public EffectOptions[] Effects { get; init; } = [];
    public BackgroundOptions Background { get; init; } = new(); public ModelOptions Models { get; init; } = new();
    public UiOptions Ui { get; init; } = new(); public int OutputFps { get; init; } = 30; public bool BrowserOutputEnabled {get;init;}
    public Settings Normalize() {
        if(SchemaVersion!=1)throw new InvalidDataException("Unsupported settings schema");
        var c=Camera??new();var i=Image??new();var b=Background??new();var m=Models??new();var u=Ui??new();
        return this with { Camera=c with { Width=Math.Clamp(c.Width,160,3840),Height=Math.Clamp(c.Height,120,2160),Fps=Math.Clamp(c.Fps,1,60),Subtype=System.Text.RegularExpressions.Regex.IsMatch(c.Subtype??"","^[A-Za-z0-9_-]{0,32}$")?(c.Subtype??"").ToUpperInvariant():""},
            Image=i with {Rotation=i.Rotation is 90 or 180 or 270?i.Rotation:0,Zoom=EffectOptions.Clamp(i.Zoom,1,4),CropX=EffectOptions.Clamp(i.CropX,-1,1),CropY=EffectOptions.Clamp(i.CropY,-1,1)},
            Effects=(Effects??[]).Where(e=>e!=null && EffectCatalog.IsSupported(e.Id)).DistinctBy(e=>e.Id).Select(e=>e.Normalize()).ToArray(),
            Background=b with {Mode=b.Mode is "transparent" or "blur" or "color" or "image" or "video"?b.Mode:"original",Color=System.Text.RegularExpressions.Regex.IsMatch(b.Color??"","^#[0-9a-fA-F]{6}$")?b.Color!:"#253148",Media=b.Media??"",Blur=EffectOptions.Clamp(b.Blur,0,40),Softness=EffectOptions.Clamp(b.Softness,.01f,.5f),Smoothing=EffectOptions.Clamp(b.Smoothing,0,.95f),MaxMaskAge=Math.Clamp(b.MaxMaskAge,50,1000)},
            SourceCrop=(SourceCrop??new()).Normalize(),VirtualOutput=(VirtualOutput??new()).Normalize(),Obs=(Obs??new()).Normalize(Effects),Attachments=(Attachments??[]).Where(a=>a!=null&&a.Module is "face" or "hands" or "pose").Select(a=>a.Normalize()).DistinctBy(a=>a.Id).ToArray(),
            RecognitionRules=RecognitionCatalog.Normalize(RecognitionRules),
            Models=m with {Segmentation=Obs?.AwayEnabled==true||b.Mode is "transparent" or "blur" or "color" or "image" or "video"||(Effects??[]).Any(e=>e!=null&&e.Enabled&&EffectCatalog.IsSupported(e.Id)&&e.Id is not("letterbox" or "mask" or "crop" or "transform")&&e.Target is "person" or "background"),FaceProcessing=m.Processing("face").Normalize(),HandsProcessing=m.Processing("hands").Normalize(),PoseProcessing=m.Processing("pose").Normalize(),FaceSmoothing=EffectOptions.Clamp(m.FaceSmoothing,0,.9f)},
            Ui=u with {Theme=u.Theme is "light" or "dark"?u.Theme:"system",Language=u.Language=="en"?"en":"ru"},
            OutputFps=Math.Clamp(OutputFps,1,60)};
    }
}
public static class JsonData
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented=true,NumberHandling=JsonNumberHandling.Strict };
    public static string Serialize<T>(T value)=>JsonSerializer.Serialize(value,Options);
}
public sealed partial class SettingsStore
{
    static readonly object writeLock=new();
    public string DirectoryPath {get;}
    public SettingsStore(string? directory=null){DirectoryPath=directory??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"APEX CameraD");Directory.CreateDirectory(DirectoryPath);if(directory==null){var acl=new DirectorySecurity();acl.SetAccessRuleProtection(true,false);var user=WindowsIdentity.GetCurrent().User!;acl.AddAccessRule(new FileSystemAccessRule(user,FileSystemRights.FullControl,InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,PropagationFlags.None,AccessControlType.Allow));acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid,null),FileSystemRights.FullControl,InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,PropagationFlags.None,AccessControlType.Allow));new DirectoryInfo(DirectoryPath).SetAccessControl(acl);}}
    public Settings Load(){try{return (JsonSerializer.Deserialize<Settings>(File.ReadAllText(Path.Combine(DirectoryPath,"settings.json")),JsonData.Options)??new()).Normalize();}catch{return new();}}
    public Settings ResetCurrent(){var defaults=new Settings().Normalize();if(ActivePresetId!=null){var id=CreatePreset(defaults.Ui.Language=="ru"?"Основной":"Default",defaults);SelectPreset(id);}Save(defaults);return defaults;}
    public void Save(Settings settings){lock(writeLock){var normalized=settings.Normalize();Write(Path.Combine(DirectoryPath,"settings.json"),normalized);var active=ActivePresetId;if(active!=null)SavePreset(active,normalized);}}
    public static void Write<T>(string path,T value){lock(writeLock){var tmp=path+".tmp";using(var s=new FileStream(tmp,FileMode.Create,FileAccess.Write,FileShare.None)){JsonSerializer.Serialize(s,value,JsonData.Options);s.Flush(true);}File.Move(tmp,path,true);}}
    public string[] Presets()=>System.IO.Directory.GetFiles(DirectoryPath,"preset-*.json").Select(Path.GetFileNameWithoutExtension).Select(x=>x![7..]).ToArray();
    static string SafeId(string id)=>System.Text.RegularExpressions.Regex.IsMatch(id,"^[a-zA-Z0-9_-]{1,64}$")?id:throw new ArgumentException("Invalid preset ID");
    public void SavePreset(string id,Settings value)=>Write(Path.Combine(DirectoryPath,"preset-"+SafeId(id)+".json"),value.Normalize() with {Ui=new()});
    public Settings ReadPreset(string id)=>(JsonSerializer.Deserialize<Settings>(File.ReadAllText(Path.Combine(DirectoryPath,"preset-"+SafeId(id)+".json")),JsonData.Options)??throw new InvalidDataException()).Normalize();
}
