namespace ApexCamera;
public sealed class CaptureRetryPolicy
{
    readonly object gate=new();readonly int[] delays;int attempts;double? due;
    public CaptureRetryPolicy(params int[] delaysMs){delays=delaysMs.Length==0?[5000,10000,20000]:delaysMs;}
    public void Reset(){lock(gate){attempts=0;due=null;}}
    public void Failed(double now){lock(gate)due=attempts<delays.Length?now+delays[attempts]:null;}
    public bool Pending {get{lock(gate)return due!=null;}}
    public int Seconds(double now){lock(gate)return due is {} at?Math.Max(0,(int)Math.Ceiling((at-now)/1000)):0;}
    public bool Take(double now,bool wanted,bool demand){lock(gate){if(!wanted||!demand||due==null||now<due)return false;attempts++;due=null;return true;}}
}
