namespace ApexCamera;

public sealed record FrameTransition(OutputFrame From,EffectOptions Effect,float Progress);

// Render-worker state. Reversing a transition starts from the last displayed frame.
public sealed class PresenceTransition
{
    bool away;double started;OutputFrame? from;EffectOptions? effect;int duration;
    public void Reset(){away=false;from=null;effect=null;}
    public FrameTransition? Update(bool active,double capturedMs,ObsOptions options,OutputFrame? previous,EffectOptions[]? effects=null){
        if(active!=away){
            away=active;string id=active?options.AwayEffect:options.ReturnEffect;
            effect=EffectCatalog.IsSupported(id)?(effects??[]).FirstOrDefault(e=>e.Id==id)??EffectOptions.Create(id):null;
            from=previous;started=capturedMs;duration=options.TransitionDuration;
        }
        if(from==null||effect==null)return null;
        float progress=(float)Math.Clamp((capturedMs-started)/duration,0,1);
        if(progress>=1){from=null;effect=null;return null;}
        return new(from,effect,progress);
    }
}
