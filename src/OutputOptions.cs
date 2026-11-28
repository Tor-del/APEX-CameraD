using System.Text.RegularExpressions;

namespace ApexCamera;
public sealed record ObsOptions(bool AwayEnabled=false,int AbsenceDelay=3000,string AwayMode="transparent",string Color="#253148",string Media="",float Opacity=1)
{
    public ObsOptions Normalize()=>this with{AbsenceDelay=Math.Clamp(AbsenceDelay,0,60000),AwayMode=AwayMode is "color" or "image" or "video"?AwayMode:"transparent",Color=Regex.IsMatch(Color??"","^#[0-9a-fA-F]{6}$")?Color!:"#253148",Media=Media??"",Opacity=EffectOptions.Clamp(Opacity,0,1)};
}
public sealed record MediaAttachment
{
    public string Id {get;init;}=Guid.NewGuid().ToString("N");
    public string Module {get;init;}="face";
    public string Anchor {get;init;}="head";
    public string Side {get;init;}="any";
    public string Media {get;init;}="";
    public bool Enabled {get;init;}=true;
    public float OffsetX {get;init;}
    public float OffsetY {get;init;}
    public float Scale {get;init;}=1;
    public float Rotation {get;init;}
    public bool FollowRotation {get;init;}=true;
    public MediaAttachment Normalize()=>this with{Id=Regex.IsMatch(Id??"","^[A-Za-z0-9_-]{1,64}$")?Id!:Guid.NewGuid().ToString("N"),Anchor=AttachmentGeometry.Anchors(Module).Contains(Anchor)?Anchor:AttachmentGeometry.Anchors(Module)[0],Side=Side is "left" or "right"?Side:"any",Media=Media??"",OffsetX=EffectOptions.Clamp(OffsetX,-5,5),OffsetY=EffectOptions.Clamp(OffsetY,-5,5),Scale=EffectOptions.Clamp(Scale,.01f,10),Rotation=EffectOptions.Clamp(Rotation,-180,180)};
}
public sealed class AbsenceGate
{
    readonly object sync=new();double? since;double last;bool active;
    public bool Active {get{lock(sync)return active;}}
    public void Reset(){lock(sync){since=null;active=false;last=0;}}
    public bool Update(bool? present,double now,bool enabled,int delay){lock(sync){if(!enabled||present==true){since=null;active=false;last=now;return false;}if(present==null){since=null;last=now;return active;}if(now<last||now-last>2000)since=null;last=now;since??=now;if(now-since>=delay)active=true;return active;}}
}
