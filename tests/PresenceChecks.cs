using ApexCamera;
using System.Text.Json;

static class PresenceChecks
{
    public static void Preview(string path){
        var image=new System.Windows.Media.Imaging.BitmapImage(new Uri(System.IO.Path.Combine(AppContext.BaseDirectory,"Fixtures/astronaut.png")));
        var bitmap=new System.Windows.Media.Imaging.FormatConvertedBitmap(image,System.Windows.Media.PixelFormats.Bgra32,null,0);
        var bytes=new byte[bitmap.PixelWidth*bitmap.PixelHeight*4];bitmap.CopyPixels(bytes,bitmap.PixelWidth*4,0);
        var raw=new RawFrame(900,Clock.Ms,DateTimeOffset.UtcNow,bitmap.PixelWidth,bitmap.PixelHeight,bytes);
        using var gpu=new GpuRenderer(true);var visual=new System.Windows.Media.DrawingVisual();
        using(var dc=visual.RenderOpen()){
            for(int row=0;row<2;row++){
                var id=row==0?"disintegrate":"reintegrate";gpu.Render(raw,null,new());var config=new Settings{Effects=[EffectOptions.Create(id) with{ParticleSize=5,ParticleDuration=1000,ParticleTravel=160}]};
                gpu.Render(raw,null,config);
                for(int col=0;col<4;col++){
                    float progress=new[]{0f,.35f,.65f,1f}[col];var frame=gpu.Render(raw with{CapturedMs=raw.CapturedMs+progress*1000},null,config);
                    var output=System.Windows.Media.Imaging.BitmapSource.Create(frame.Width,frame.Height,96,96,System.Windows.Media.PixelFormats.Bgra32,null,frame.Bgra,frame.Width*4);
                    int left=col*256,top=row*284;
                    dc.DrawRectangle(System.Windows.Media.Brushes.Black,null,new(left,top,256,28));
                    dc.DrawText(new System.Windows.Media.FormattedText($"{id} · {progress:P0}",System.Globalization.CultureInfo.InvariantCulture,System.Windows.FlowDirection.LeftToRight,new System.Windows.Media.Typeface("Segoe UI"),14,System.Windows.Media.Brushes.White,1),new(left+8,top+3));
                    for(int y=0;y<256;y+=16)for(int x=0;x<256;x+=16)dc.DrawRectangle((x/16+y/16)%2==0?System.Windows.Media.Brushes.DimGray:System.Windows.Media.Brushes.Gray,null,new(left+x,top+28+y,16,16));
                    dc.DrawImage(output,new System.Windows.Rect(left,top+28,256,256));
                }
            }
        }
        var sheet=new System.Windows.Media.Imaging.RenderTargetBitmap(1024,568,96,96,System.Windows.Media.PixelFormats.Pbgra32);sheet.Render(visual);
        var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(sheet));using var file=System.IO.File.Create(path);encoder.Save(file);
    }
    static void Check(bool value,string message){if(!value)throw new Exception(message);Console.WriteLine("PASS "+message);}
    public static void Run(){
        var frame=new OutputFrame(1,1000,3,1,[90,80,70,0,100,60,20,128,90,80,70,255]);
        var chroma=new VirtualOutputOptions(true,"#20C040");var output=chroma.Composite(frame);
        Check(output.Bgra.Take(4).SequenceEqual(new byte[]{64,192,32,255})&&output.Bgra.Skip(8).SequenceEqual(frame.Bgra.Skip(8)),"chroma key replaces transparent pixels and preserves opaque RGB");
        Check(Math.Abs(output.Bgra[4]-82)<=1&&Math.Abs(output.Bgra[5]-126)<=1&&Math.Abs(output.Bgra[6]-26)<=1&&output.Bgra[7]==255&&frame.Bgra[3]==0,"chroma key blends partial alpha without modifying shared OBS pixels");
        Check(ReferenceEquals(new VirtualOutputOptions().Composite(frame),frame)&&new VirtualOutputOptions(true,"bad").Normalize().ChromaKeyColor=="#00FF00","chroma key defaults to bypass and validates palette colors");
        var settings=new Settings{VirtualOutput=chroma,Obs=new(AwayEnabled:true,AwayEffect:"disintegrate",ReturnEffect:"reintegrate",TransitionDuration:2000)}.Normalize();
        var restored=JsonSerializer.Deserialize<Settings>(JsonData.Serialize(settings),JsonData.Options)!.Normalize();
        Check(restored.VirtualOutput==chroma&&restored.Obs.AwayEffect=="disintegrate"&&restored.Obs.ReturnEffect=="reintegrate"&&restored.Obs.TransitionDuration==2000&&restored.NeedsSegmentation,"presence triggers and chroma key survive settings roundtrip");
        var controller=new PresenceTransition();Check(controller.Update(false,1000,settings.Obs,frame)==null,"initial presence does not fire a return effect");
        var start=controller.Update(true,1100,settings.Obs,frame);var middle=controller.Update(true,2100,settings.Obs,frame);
        Check(start is {Progress:0,Effect.Id:"disintegrate"}&&middle is {Progress:.5f}&&ReferenceEquals(start.From,middle.From),"absence effect fires once and keeps its frozen source through the delay");
        var reverse=controller.Update(false,2200,settings.Obs,output);Check(reverse is {Progress:0,Effect.Id:"reintegrate"}&&ReferenceEquals(reverse.From,output),"return interrupts an active transition from the displayed frame");
        Check(controller.Update(false,4200,settings.Obs,output)==null&&controller.Update(false,4300,settings.Obs,output)==null,"finished effects stop without retriggering on every frame");
        controller.Reset();var custom=EffectOptions.Create("glitch") with{Enabled=false,Intensity=42};
        Check(controller.Update(true,5000,settings.Obs with{AwayEffect="glitch"},frame,[custom])?.Effect.Intensity==42,"presence triggers reuse custom effect settings even when its idle eye is off");
    }
    public static void Render(GpuRenderer gpu){
        const int w=64,h=48;double time=Clock.Ms;var raw=new RawFrame(900,time,DateTimeOffset.UtcNow,w,h,Enumerable.Range(0,w*h).SelectMany(_=>new byte[]{40,100,180,255}).ToArray());
        var baseline=gpu.Render(raw,null,new());
        foreach(var id in new[]{"disintegrate","reintegrate"}){
            gpu.Render(raw,null,new());var config=new Settings{Effects=[EffectOptions.Create(id) with{ParticleDuration=1000,ParticleSize=4}]};
            var first=gpu.Render(raw,null,config);var half=gpu.Render(raw with{CapturedMs=time+500},null,config);var last=gpu.Render(raw with{CapturedMs=time+1000},null,config);
            int Alpha(OutputFrame f)=>Enumerable.Range(0,w*h).Sum(i=>f.Bgra[i*4+3]);
            Check(id=="disintegrate"?first.Bgra.SequenceEqual(baseline.Bgra)&&Alpha(last)==0:Alpha(first)==0&&last.Bgra.SequenceEqual(baseline.Bgra),id+" has exact opaque/transparent endpoints");
            Check(Alpha(half)>0&&Alpha(half)<w*h*255,id+" produces visible intermediate particles");
            var zero=gpu.Render(raw,null,config with{Effects=[config.Effects[0] with{Intensity=0}]});Check(zero.Bgra.SequenceEqual(baseline.Bgra),id+" respects zero intensity");
            var absent=new MaskFrame(raw.Number,raw.CapturedMs,1,1,[0]);var scoped=gpu.Render(raw,absent,config with{Effects=[config.Effects[0] with{Target="person"}]});Check(scoped.Bgra.SequenceEqual(baseline.Bgra),id+" person scope leaves empty foreground unchanged");
        }
        gpu.Render(raw,null,new());var blank=new Settings{Background=new(Mode:"transparent")};var from=baseline;
        var transition=gpu.Render(raw,new(raw.Number,raw.CapturedMs,1,1,[0]),blank,null,new(from,EffectOptions.Create("disintegrate"),0));
        Check(transition.Bgra.SequenceEqual(from.Bgra),"native absence transition starts from the last shown frame");
        transition=gpu.Render(raw,new(raw.Number,raw.CapturedMs,1,1,[0]),blank,null,new(from,EffectOptions.Create("disintegrate"),1));
        Check(Enumerable.Range(0,w*h).All(i=>transition.Bgra[i*4+3]==0),"native absence transition reaches transparent replacement");
        var away=gpu.Render(raw,null,new(){Background=new(Mode:"color",Color:"#00FF00")});
        var returned=gpu.Render(raw,null,new(),null,new(away,EffectOptions.Create("reintegrate"),1));Check(returned.Bgra.SequenceEqual(baseline.Bgra),"return particle transition fully restores camera output");
        var graded=gpu.RenderTriggered(baseline,EffectOptions.Create("monochrome"));
        Check(Enumerable.Range(0,w*h).All(i=>graded.Bgra[i*4]==graded.Bgra[i*4+1]&&graded.Bgra[i*4+1]==graded.Bgra[i*4+2]),"triggered effects grade the outgoing transition, including transparent replacements");
        var transparentGrade=gpu.RenderTriggered(transition,EffectOptions.Create("monochrome"));Check(Enumerable.Range(0,w*h).All(i=>transparentGrade.Bgra[i*4+3]==0),"event postprocessing preserves transparent replacement alpha");
        var key=new VirtualOutputOptions(true,"#00FF00").Composite(transition);Check(Enumerable.Range(0,w*h).All(i=>key.Bgra[i*4+1]==255&&key.Bgra[i*4+3]==255),"transparent native replacement becomes selected chroma key in virtual output");
    }
}
