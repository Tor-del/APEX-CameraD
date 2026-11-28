Texture2D Base : register(t0);
Texture2D Overlay : register(t1);
SamplerState LinearClamp : register(s0);
cbuffer Placement : register(b0) {float4 centerSize;float4 axes;float4 options;};
struct VSOut {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;};
float4 PremultipliedLoad(int2 p,int2 size){float4 c=Overlay.Load(int3(clamp(p,int2(0,0),size-1),0));c.rgb*=c.a;return c;}
float4 SampleOverlay(float2 uv){uint w,h;Overlay.GetDimensions(w,h);int2 size=int2(w,h);float2 p=uv*float2(w,h)-0.5;int2 a=int2(floor(p));float2 t=frac(p);return lerp(lerp(PremultipliedLoad(a,size),PremultipliedLoad(a+int2(1,0),size),t.x),lerp(PremultipliedLoad(a+int2(0,1),size),PremultipliedLoad(a+int2(1,1),size),t.x),t.y);}
float4 PS(VSOut input):SV_TARGET {
    if(input.uv.y<options.y||input.uv.y>1-options.y)return float4(0,0,0,1);
    float4 back=Base.Sample(LinearClamp,input.uv);
    float2 p=input.uv*centerSize.zw-centerSize.xy;
    float determinant=axes.x*axes.w-axes.y*axes.z;
    if(abs(determinant)<0.00001)return back;
    float2 uv=float2(p.x*axes.w-p.y*axes.z,axes.x*p.y-axes.y*p.x)/determinant+0.5;
    if(any(uv<0)||any(uv>1))return back;
    float4 over=SampleOverlay(uv);over*=options.x;
    float alpha=over.a+back.a*(1-over.a);
    return float4(alpha>0.000001?(over.rgb+back.rgb*back.a*(1-over.a))/alpha:0,alpha);
}
