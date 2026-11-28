Texture2D Input : register(t0);
Texture2D Segmentation : register(t1);
Texture2D Glow : register(t2);
SamplerState LinearClamp : register(s0);
cbuffer Settings : register(b0){
    float4 sizeRadius; // output size, radius in pixels, blur pass
    float4 transform; // mirror, quarter turns, zoom, crop X
    float4 options; // crop Y, mask softness, intensity, pulse
    float4 color; // linear RGB, letterbox
};
struct VSOut {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;};
float person(float2 uv){
    float2 p=(uv-0.5)/transform.z;
    if(transform.y==1)p=float2(p.y,-p.x);else if(transform.y==2)p=-p;else if(transform.y==3)p=float2(-p.y,p.x);
    if(transform.x>0)p.x=-p.x;
    p+=float2(transform.w,options.x)*(0.5-0.5/transform.z);
    return smoothstep(0.5-options.y,0.5+options.y,Segmentation.SampleLevel(LinearClamp,p+0.5,0).r);
}
float PSBlur(VSOut input):SV_TARGET{
    float sum=0,total=0;
    [unroll] for(int i=-4;i<=4;i++){
        float weight=exp(-i*i/8.0);
        float2 delta=(sizeRadius.w<0.5?float2(i,0):float2(0,i))*sizeRadius.z/4/sizeRadius.xy;
        float2 uv=input.uv+delta;
        sum+=(sizeRadius.w<0.5?person(uv):Input.SampleLevel(LinearClamp,uv,0).r)*weight;total+=weight;
    }
    return sum/total;
}
float4 PSComposite(VSOut input):SV_TARGET{
    float2 uv=input.uv;float4 base=Input.Load(int3(int2(input.pos.xy),0));
    if(uv.y<color.w||uv.y>1-color.w)return base;
    float glow=saturate(Glow.SampleLevel(LinearClamp,uv,0).r*3*options.z*options.w*(1-person(uv)));
    float alpha=base.a+glow*(1-base.a);
    float3 premultiplied=base.rgb*base.a*(1-glow)+color.rgb*glow;
    return float4(alpha>0.00001?premultiplied/alpha:0,alpha);
}
