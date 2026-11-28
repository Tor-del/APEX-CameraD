namespace ApexCamera;

// Pixel margins in the unmirrored camera image. A real crop, with no scaling or padding.
public sealed record SourceCropOptions(int Left=0,int Top=0,int Right=0,int Bottom=0,bool Enabled=true)
{
    [System.Text.Json.Serialization.JsonIgnore] public bool Active=>Enabled&&(Left!=0||Top!=0||Right!=0||Bottom!=0);
    public SourceCropOptions Normalize()=>new(Math.Clamp(Left,0,3838),Math.Clamp(Top,0,3838),Math.Clamp(Right,0,3838),Math.Clamp(Bottom,0,3838),Enabled);
    public (int X,int Y,int Width,int Height) Resolve(int width,int height){
        if(!Active||width<2||height<2)return(0,0,width,height);
        int x=Math.Clamp(Left,0,width-2),y=Math.Clamp(Top,0,height-2);
        int w=Math.Max(2,width-x-Math.Max(0,Right)),h=Math.Max(2,height-y-Math.Max(0,Bottom));
        // NV12 requires even dimensions; discard at most one extra right/bottom pixel.
        return(x,y,w/2*2,h/2*2);
    }
    public RawFrame Apply(RawFrame frame){
        var r=Resolve(frame.Width,frame.Height);
        if(r.X==0&&r.Y==0&&r.Width==frame.Width&&r.Height==frame.Height)return frame with{SourceCrop=this};
        var pixels=new byte[r.Width*r.Height*4];
        for(int y=0;y<r.Height;y++)Buffer.BlockCopy(frame.Bgra,((r.Y+y)*frame.Width+r.X)*4,pixels,y*r.Width*4,r.Width*4);
        return frame with{Width=r.Width,Height=r.Height,Bgra=pixels,SourceCrop=this};
    }
}
