namespace ApexCamera;
// Advance a deadline instead of measuring from the last arrival. Otherwise a
// 30-FPS source arriving just under 33.33 ms repeatedly gets reduced to 15 FPS.
public sealed class FrameCadence
{
    double due;int rate;
    public void Reset(){due=0;rate=0;}
    public bool Take(double now,int fps){
        if(fps<=0){Reset();return false;}double period=1000d/fps;
        if(rate!=fps||due==0){rate=fps;due=now+period;return true;}
        if(now+Math.Min(2,period*.06)<due)return false;
        due=now-due>period?now+period:due+period;return true;
    }
}
