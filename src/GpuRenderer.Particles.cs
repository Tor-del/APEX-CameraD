using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace ApexCamera;
public sealed partial class GpuRenderer
{
    ID3D11PixelShader? particlePixel;ID3D11Buffer? particleConstants;
    ID3D11Texture2D? transitionImage;ID3D11ShaderResourceView? transitionView;OutputFrame? transitionSource;
    bool triggerPass;
    public OutputFrame RenderTriggered(OutputFrame frame,EffectOptions effect,MaskFrame? mask=null){
        // Transient effects grade the composited transition, including its outgoing frozen frame.
        var config=new Settings{Effects=[effect with{Enabled=true,Target=effect.Id=="aura"?"person":"frame",Trigger="manual"}]};
        var priorUntil=until;var priorNext=nextGlitch;bool priorStrong=strong;int priorPending=Interlocked.Exchange(ref pendingTrigger,0);
        if(effect.Id=="glitch")Trigger();
        triggerPass=true;try{return Render(new(frame.Number,frame.CapturedMs,DateTimeOffset.UtcNow,frame.Width,frame.Height,frame.Bgra),mask,config);}finally{triggerPass=false;until=priorUntil;nextGlitch=priorNext;strong=priorStrong;Interlocked.CompareExchange(ref pendingTrigger,priorPending,0);}
    }
    readonly Dictionary<string,double> particleStarts=[];string? pendingParticle;
    [StructLayout(LayoutKind.Sequential)]struct ParticleParams{public Vector4 Size,Options,Transform,Mask;}
    public void TriggerParticle(string id)=>Interlocked.Exchange(ref pendingParticle,id);
    ID3D11Texture2D DrawFinalEffects(Settings settings,ID3D11Texture2D input,FrameTransition? transition,bool maskValid,double time){
        if(triggerPass)return DrawOutputGeometry(settings,input);
        string? replay=Interlocked.Exchange(ref pendingParticle,null);
        foreach(var id in particleStarts.Keys.Where(id=>!settings.Effects.Any(e=>e.Id==id&&e.Enabled)).ToArray())particleStarts.Remove(id);
        foreach(var effect in settings.Effects.Where(e=>e.Enabled&&e.Id is "disintegrate" or "reintegrate")){
            if(transition?.Effect.Id==effect.Id)continue;
            if(!particleStarts.ContainsKey(effect.Id)||replay==effect.Id)particleStarts[effect.Id]=time;
            float progress=(float)Math.Clamp((time-particleStarts[effect.Id])/effect.ParticleDuration,0,1);
            input=ParticlePass(input,null,effect,effect.Id=="reintegrate"?1-progress:progress,0,settings,maskValid);
        }
        input=DrawOutputGeometry(settings,input);
        if(transition!=null){
            var e=transition.Effect;
            input=ParticlePass(input,transition.From,e,transition.Progress,e.Id=="disintegrate"?1:e.Id=="reintegrate"?2:3,settings,maskValid);
        }
        return input;
    }
    ID3D11Texture2D ParticlePass(ID3D11Texture2D input,OutputFrame? from,EffectOptions effect,float progress,int mode,Settings settings,bool maskValid){
        if(particlePixel==null){particlePixel=device.CreatePixelShader(ShaderCompiler.Compile(System.IO.File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory,"Shaders/Particles.hlsl")),"PS","ps_5_0"));particleConstants=device.CreateBuffer((uint)Marshal.SizeOf<ParticleParams>(),BindFlags.ConstantBuffer);}
        if(from!=null&&!ReferenceEquals(from,transitionSource)){
            transitionView?.Dispose();transitionImage?.Dispose();transitionImage=Texture(from.Width,from.Height,Format.B8G8R8A8_UNorm_SRgb,BindFlags.ShaderResource);transitionView=device.CreateShaderResourceView(transitionImage);context.UpdateSubresource(from.Bgra,transitionImage,0,(uint)(from.Width*4));transitionSource=from;
        }
        EnsureOverlayTargets();bool original=ReferenceEquals(input,output);
        var p=new ParticleParams{Size=new(width,height,effect.ParticleSize,effect.ParticleTravel),Options=new(progress,mode,effect.Intensity/100,mode==0?(effect.Target=="person"?1:effect.Target=="background"?2:0):0),Transform=new(settings.Image.Mirror?1:0,settings.Image.Rotation/90,settings.Image.Zoom,settings.Image.CropX),Mask=new(settings.Image.CropY,settings.Background.Softness,maskValid?1:0,0)};
        context.PSSetShaderResource(0,null!);context.PSSetShaderResource(1,null!);context.PSSetShaderResource(2,null!);
        context.OMSetRenderTargets(original?overlayTarget!:target!);context.PSSetShader(particlePixel);context.PSSetConstantBuffer(0,particleConstants!);context.UpdateSubresource(in p,particleConstants!);context.PSSetShaderResource(0,original?outputView!:overlayScratchView!);context.PSSetShaderResource(1,from==null?(original?outputView!:overlayScratchView!):transitionView!);context.PSSetShaderResource(2,maskView!);context.Draw(3,0);
        context.PSSetShaderResource(0,null!);context.PSSetShaderResource(1,null!);context.PSSetShaderResource(2,null!);return original?overlayScratch!:output!;
    }
    void DisposeParticles(){particlePixel?.Dispose();particleConstants?.Dispose();transitionView?.Dispose();transitionImage?.Dispose();}
}
