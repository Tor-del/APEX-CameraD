// Straight linear RGBA in sRGB textures; all blending below is premultiplied.
Texture2D Current : register(t0);
Texture2D Previous : register(t1);
Texture2D Segmentation : register(t2);
SamplerState LinearClamp : register(s0);
cbuffer Settings : register(b0){
    float4 size; // width, height, particle size, travel in pixels
    float4 options; // progress, mode (single / out / in / fade), intensity, scope
    float4 transform;
    float4 maskOptions;
};
struct VSOut {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;};
float hash(float2 p){return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453);}
float4 premul(float4 c){return float4(c.rgb*c.a,c.a);}
float4 straight(float4 c){return float4(c.a>0.00001?c.rgb/c.a:0,saturate(c.a));}
float region(float2 uv){
    if(options.w==0)return 1;
    float a=0;
    if(maskOptions.z>0){float2 p=(uv-.5)/transform.z;
        if(transform.y==1)p=float2(p.y,-p.x);else if(transform.y==2)p=-p;else if(transform.y==3)p=float2(-p.y,p.x);
        if(transform.x>0)p.x=-p.x;p+=float2(transform.w,maskOptions.x)*(.5-.5/transform.z);
        a=smoothstep(.5-maskOptions.y,.5+maskOptions.y,Segmentation.SampleLevel(LinearClamp,p+.5,0).r);
    }
    return options.w==1?a:1-a;
}
float4 loadSource(int2 p,bool previous,int2 dimensions){
    p=clamp(p,int2(0,0),dimensions-1);
    return premul(previous?Previous.Load(int3(p,0)):Current.Load(int3(p,0)));
}
float4 source(float2 uv,bool previous){
    if(any(uv<0)||any(uv>1))return 0;
    uint w,h;if(previous)Previous.GetDimensions(w,h);else Current.GetDimensions(w,h);
    int2 dimensions=int2(w,h);float2 position=uv*dimensions-.5;int2 a=int2(floor(position));float2 t=frac(position);
    float4 c=lerp(lerp(loadSource(a,previous,dimensions),loadSource(a+int2(1,0),previous,dimensions),t.x),lerp(loadSource(a+int2(0,1),previous,dimensions),loadSource(a+int2(1,1),previous,dimensions),t.x),t.y);
    return c*region(uv);
}
float4 particles(float2 uv,float p,bool previous){
    float4 original=source(uv,previous);if(p<=0)return original;if(p>=1)return 0;
    float2 cell=floor(uv*size.xy/size.z);
    float detach=.12+.48*hash(cell+19);
    float stay=1-smoothstep(detach,detach+.08,p);float4 result=original*stay;
    // Inverse advection of a deterministic grid: bounded 3x3 search, no frame-dependent RNG.
    float2 wind=float2(1,-.45)*size.w*p*p;
    float2 candidate=floor((uv*size.xy-wind)/size.z);
    [unroll]for(int y=-1;y<=1;y++){[unroll]for(int x=-1;x<=1;x++){
        float2 c=candidate+float2(x,y);float n=hash(c);float start=.12+.48*hash(c+19);
        float life=saturate((p-start)/max(.01,1-start));
        float2 jitter=float2(sin(n*40+p*7),cos(n*30+p*5))*size.z*.65*p;
        float2 center=(c+.5)*size.z+wind+jitter;
        float radius=size.z*.45*(1-life);
        float2 delta=abs(uv*size.xy-center);
        float coverage=(1-smoothstep(max(0,radius-.8),radius+.2,max(delta.x,delta.y)))*smoothstep(start,start+.08,p)*(1-life);
        float4 dust=source((c+.5)*size.z/size.xy,previous)*coverage;
        result=dust+result*(1-dust.a);
    }}return result;
}
float4 PS(VSOut input):SV_TARGET{
    float2 uv=input.uv;float p=saturate(options.x);float4 current=premul(Current.SampleLevel(LinearClamp,uv,0));
    float4 old=premul(Previous.SampleLevel(LinearClamp,uv,0));float4 result;
    if(options.y==3)result=lerp(old,current,p);
    else if(options.y==1){float4 dust=particles(uv,p,true);result=dust+current*(1-dust.a);if(p<=0)result=old;}
    else if(options.y==2){float4 dust=particles(uv,1-p,false);result=dust+old*(1-dust.a)*(1-p);if(p<=0)result=old;}
    else {result=current*(1-region(uv))+particles(uv,p,false);return straight(lerp(current,result,options.z));}
    return straight(lerp(lerp(old,current,p),result,options.z));
}
