using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace ApexCamera;

// Pixel margins before inference. Optional aspect fit keeps the capture canvas stable.
public sealed record SourceCropOptions(int Left=0,int Top=0,int Right=0,int Bottom=0,bool Enabled=true,bool KeepOutputSize=false,string OutputResolution="source")
{
    public static readonly (int Width,int Height)[] StandardSizes=[(320,240),(640,360),(640,480),(960,540),(1280,720),(1280,960),(1920,1080),(2560,1440),(3840,2160)];
    static readonly Dictionary<string,(int Width,int Height)> sizesByKey=StandardSizes.ToDictionary(SizeKey);
    public static string SizeKey((int Width,int Height) size)=>$"{size.Width}x{size.Height}";
    public (int Width,int Height)? Recommendation(int width,int height){var crop=Resolve(width,height);return StandardSizes.Where(s=>s.Width<=crop.Width&&s.Height<=crop.Height).OrderByDescending(s=>s.Width*s.Height).Select(s=>((int Width,int Height)?)s).FirstOrDefault();}
    [System.Text.Json.Serialization.JsonIgnore] public bool Active=>Enabled&&(Left!=0||Top!=0||Right!=0||Bottom!=0);
    public SourceCropOptions Normalize()=>new(Math.Clamp(Left,0,3838),Math.Clamp(Top,0,3838),Math.Clamp(Right,0,3838),Math.Clamp(Bottom,0,3838),Enabled,KeepOutputSize,OutputResolution is "auto" or "crop"||OutputResolution!=null&&sizesByKey.ContainsKey(OutputResolution)?OutputResolution!:"source");
    public (int Width,int Height) AutomaticSize(int width,int height){var r=Resolve(width,height);return StandardSizes.Where(s=>s.Width>=r.Width&&s.Height>=r.Height).OrderBy(s=>(long)s.Width*s.Height).ThenBy(s=>Math.Abs(s.Width/(double)s.Height-r.Width/(double)r.Height)).Select(s=>((int Width,int Height)?)s).FirstOrDefault()??(r.Width,r.Height);}
    public (int Width,int Height) OutputSize(int width,int height){if(!Enabled)return(width,height);var r=Resolve(width,height);if(!KeepOutputSize)return(r.Width,r.Height);if(OutputResolution=="auto")return AutomaticSize(width,height);return OutputResolution!=null&&sizesByKey.TryGetValue(OutputResolution,out var size)?size:(width,height);}
    public (int X,int Y,int Width,int Height) Resolve(int width,int height){
        if(!Active||width<2||height<2)return(0,0,width,height);
        int x=Math.Clamp(Left,0,width-2),y=Math.Clamp(Top,0,height-2);
        int w=Math.Max(2,width-x-Math.Max(0,Right)),h=Math.Max(2,height-y-Math.Max(0,Bottom));
        // NV12 requires even dimensions; discard at most one extra right/bottom pixel.
        return(x,y,w/2*2,h/2*2);
    }
    public RawFrame Apply(RawFrame frame){
        var r=Resolve(frame.Width,frame.Height);var output=OutputSize(frame.Width,frame.Height);
        if(!Enabled||r.X==0&&r.Y==0&&r.Width==frame.Width&&r.Height==frame.Height&&output==(frame.Width,frame.Height))return frame with{SourceCrop=this};
        var pixels=new byte[r.Width*r.Height*4];
        for(int y=0;y<r.Height;y++)Buffer.BlockCopy(frame.Bgra,((r.Y+y)*frame.Width+r.X)*4,pixels,y*r.Width*4,r.Width*4);
        if(KeepOutputSize){
            double scale=Math.Min(output.Width/(double)r.Width,output.Height/(double)r.Height);
            int fitWidth=Math.Clamp((int)Math.Round(r.Width*scale),1,output.Width),fitHeight=Math.Clamp((int)Math.Round(r.Height*scale),1,output.Height);
            // Camera alpha is ignored by capture; explicitly produce opaque image pixels and transparent padding.
            var image=BitmapSource.Create(r.Width,r.Height,96,96,PixelFormats.Bgr32,null,pixels,r.Width*4);image.Freeze();
            var resized=new TransformedBitmap(image,new ScaleTransform(fitWidth/(double)r.Width,fitHeight/(double)r.Height));resized.Freeze();
            var converted=new FormatConvertedBitmap(resized,PixelFormats.Bgra32,null,0);converted.Freeze();
            var fitted=new byte[converted.PixelWidth*converted.PixelHeight*4];converted.CopyPixels(fitted,converted.PixelWidth*4,0);
            int w=Math.Min(output.Width,converted.PixelWidth),h=Math.Min(output.Height,converted.PixelHeight),x=(output.Width-w)/2,y=(output.Height-h)/2;
            var canvas=new byte[output.Width*output.Height*4];
            for(int row=0;row<h;row++)Buffer.BlockCopy(fitted,row*converted.PixelWidth*4,canvas,((y+row)*output.Width+x)*4,w*4);
            return frame with{Width=output.Width,Height=output.Height,Bgra=canvas,SourceCrop=this,HasSourcePadding=true};
        }
        return frame with{Width=r.Width,Height=r.Height,Bgra=pixels,SourceCrop=this};
    }
}
