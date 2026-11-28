using ApexCamera;
static class SourceCropChecks
{
    static void Check(bool ok,string text){if(!ok)throw new Exception(text);Console.WriteLine("PASS "+text);}
    public static void Run(){
        var raw=new RawFrame(10,1000,DateTimeOffset.UtcNow,8,6,Enumerable.Range(0,48).SelectMany(i=>new byte[]{(byte)i,20,60,255}).ToArray());var crop=new SourceCropOptions(2,0,2,2);var result=crop.Apply(raw);
        Check(result.Width==4&&result.Height==4&&Enumerable.Range(0,16).All(i=>result.Bgra[i*4]==raw.Bgra[((i/4)*8+i%4+2)*4]),"source crop removes camera pixels with no stretching or padding");
        Check(result.Number==raw.Number&&result.CapturedMs==raw.CapturedMs&&result.SourceCrop==crop&&raw.Bgra.Length==192,"source crop preserves timestamps and leaves captured buffers immutable");
        Check(ReferenceEquals(new SourceCropOptions().Apply(raw).Bgra,raw.Bgra),"neutral source crop avoids allocating another pixel buffer");
        var disabled=crop with{Enabled=false};Check(ReferenceEquals(disabled.Apply(raw).Bgra,raw.Bgra)&&disabled.Left==2,"source crop checkbox bypasses processing and retains margins");
        var bounded=new SourceCropOptions(100,100,100,100).Resolve(8,6);Check(bounded.Width==2&&bounded.Height==2&&bounded.X+bounded.Width<=8&&bounded.Y+bounded.Height<=6,"oversized margins retain a valid even source rectangle");
        var settings=new Settings{Camera=new(Width:1920,Height:1080,Fps:60),SourceCrop=new(160,90,160,90)};
        Check(VirtualVideoFormat.From(settings,null)==new VirtualVideoFormat(1600,900,60)&&VirtualVideoFormat.From(settings with{Image=new(Rotation:90)},null)==new VirtualVideoFormat(900,1600,60),"virtual format reflects real source crop before output rotation");
        Check(VirtualVideoFormat.From(settings with{Image=new(Rotation:90,Enabled:false)},null)==new VirtualVideoFormat(1600,900,60),"disabled framing keeps stored rotation but does not rotate the native format");
        var odd=VirtualVideoFormat.From(new(){SourceCrop=new(1,1,2,2)},new(640,480,30,"NV12"));odd.Validate();Check(odd.Width==636&&odd.Height==476,"odd crop margins still produce valid even NV12 dimensions");
        Check(settings.Camera.Width==1920&&settings.SourceCrop.Resolve(640,480).Width==320,"source crop adapts to actual capture size without changing the driver mode");
        var mask=new MaskFrame(raw.Number,Clock.Ms,8,6,Enumerable.Range(0,48).Select(i=>i%8<4?1f:0f).ToArray());var fresh=raw with{CapturedMs=mask.CapturedMs};
        var projected=OutputMask.Project(mask,fresh,new(){Image=new(Mirror:true)})!;
        Check(projected.Values[0]==0&&projected.Values[projected.Width-1]==1,"away person scopes project segmentation through source framing");
    }
}
