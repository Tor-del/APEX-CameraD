// APEX Camera native adaptation of postprocessing's glitch/aberration/scanline algorithms.
// Altered implementation; see licenses/postprocessing.txt. Not an original GLSL distribution.
Texture2D Source : register(t0);
Texture2D Mask : register(t1);
Texture2D Background : register(t2);
Texture2D Noise : register(t3);
SamplerState LinearClamp : register(s0);
SamplerState LinearWrap : register(s1);
cbuffer Params : register(b0) {
    float4 sizeTime; // width, height, seconds, preserve processed source alpha
    float4 transform; // mirror, quarter turns, zoom, cropX
    float4 back; // mode, blur, softness, valid mask
    float4 color;
    float4 ca; // offset xy, radial, modulation
    float4 fx; // ca intensity, scan density, scan intensity, scan speed
    float4 glitch; // active, columns, random, strength
    float4 seeds; // seed xy, distortion xy
    float4 target; // ca/glitch/scan scope: frame=0 person=1 bg=2; cropY
    float4 misc; // color shift, source width, source height, hue shift in turns
    float4 tone; // gamma, contrast, brightness, scope (-1 disabled)
    float4 monoSepia; // mono amount/scope, sepia amount/scope
    float4 colorKey; // sRGB target color, minimum saturation
    float4 selection; // amount, scope, hue tolerance, feathering
    float4 vignette; // amount, scope, radius, feathering
    float4 matte; // bar height, active color-grade scopes bit mask
    float4 grain; // intensity, scope, grain size, frame seed
    float4 poster; // intensity, scope, levels, unused
    float4 pixel; // intensity, scope, block size, unused
    float4 grainMotion; // velocity XY in pixels/s, animation time, unused
};
struct VSOut {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;};
VSOut VS(uint id:SV_VertexID) {VSOut o;o.uv=float2((id<<1)&2,id&2);o.pos=float4(o.uv*float2(2,-2)+float2(-1,1),0,1);return o;}
float2 sourceUv(float2 uv){
    float2 p=(uv-.5)/transform.z;
    if(transform.y==1)p=float2(p.y,-p.x);
    else if(transform.y==2)p=-p;
    else if(transform.y==3)p=float2(-p.y,p.x);
    if(transform.x>0)p.x=-p.x;
    p+=float2(transform.w,target.w)*(.5-.5/transform.z);
    return p+.5;
}
float alphaAt(float2 uv){return back.w>0?smoothstep(.5-back.z,.5+back.z,Mask.Sample(LinearClamp,sourceUv(uv)).r):0;}
float2 glitchUv(float2 uv,float layer){
    if(glitch.x<.5 || target.y!=layer)return uv;
    if(uv.y<seeds.z+glitch.y && uv.y>seeds.z-glitch.y*glitch.z)uv.y=seeds.x>0?1-(uv.y+seeds.w):seeds.w;
    if(uv.x<seeds.w+glitch.y && uv.x>seeds.w-glitch.y*glitch.z)uv.x=seeds.y>0?seeds.z:1-(uv.x+seeds.z);
    uv+=Noise.Sample(LinearWrap,uv*glitch.z*glitch.z).rg*seeds.xy*(glitch.z*.2);
    return uv;
}
float4 sourcePixel(int2 p){float4 c=Source.Load(int3(clamp(p,int2(0,0),int2(misc.yz)-1),0));return float4(c.rgb*c.a,c.a);}
float4 sourceColor(float2 uv){
    if(sizeTime.w<.5)return Source.Sample(LinearClamp,uv);
    float2 p=uv*misc.yz-.5;int2 a=int2(floor(p));float2 t=frac(p);
    float4 c=lerp(lerp(sourcePixel(a),sourcePixel(a+int2(1,0)),t.x),lerp(sourcePixel(a+int2(0,1)),sourcePixel(a+int2(1,1)),t.x),t.y);
    return float4(c.a>.00001?c.rgb/c.a:0,c.a);
}
float4 rawLayer(float2 uv,float layer){
    float2 p=sourceUv(uv);float4 src=sourceColor(p);src.a=sizeTime.w>.5?src.a:1;
    float a=alphaAt(uv);float4 bg=0;
    if(layer==1)return float4(src.rgb*a*src.a,a*src.a);
    if(back.x<.5)bg=src;
    else if(back.x>1.5 && back.x<2.5){
        float2 d=back.y/misc.yz;
        bg=Source.Sample(LinearClamp,p)*.2;
        bg+=Source.Sample(LinearClamp,p+float2(d.x,0))*.1+Source.Sample(LinearClamp,p-float2(d.x,0))*.1;
        bg+=Source.Sample(LinearClamp,p+float2(0,d.y))*.1+Source.Sample(LinearClamp,p-float2(0,d.y))*.1;
        bg+=Source.Sample(LinearClamp,p+d)*.1+Source.Sample(LinearClamp,p-d)*.1;
        bg+=Source.Sample(LinearClamp,p+float2(d.x,-d.y))*.1+Source.Sample(LinearClamp,p+float2(-d.x,d.y))*.1;bg.a=1;
    }else if(back.x>2.5 && back.x<3.5)bg=color;
    else if(back.x>3.5)bg=Background.Sample(LinearClamp,uv);
    return float4(bg.rgb*bg.a,bg.a)*(1-a);
}
float2 colorOffset(float2 uv,float layer){
    float2 shift=target.x==layer?ca.xy*(target.y==layer&&glitch.x>.5?fx.x:1)/sizeTime.xy:0;
    if(ca.z>0)shift*=smoothstep(ca.w,1,length(uv-.5)*1.41421356);
    float angle=floor(sizeTime.z*25)*2.39996;
    shift+=float2(cos(angle),sin(angle))*misc.x/sizeTime.xy*glitch.x*(target.y==layer?1:0);
    return shift;
}
float scanWeight(float2 uv,float layer){
    float scan=.5+.5*sin((uv.y*sizeTime.y*fx.y+sizeTime.z*fx.w)*3.14159265);
    return 1-fx.z*(target.z==layer?1:0)*(1-scan);
}
float3 toSrgb(float3 c){return float3(c.r<=0.0031308?12.92*c.r:1.055*pow(max(c.r,0),1/2.4)-0.055,c.g<=0.0031308?12.92*c.g:1.055*pow(max(c.g,0),1/2.4)-0.055,c.b<=0.0031308?12.92*c.b:1.055*pow(max(c.b,0),1/2.4)-0.055);}
float3 toLinear(float3 c){return float3(c.r<=0.04045?c.r/12.92:pow((c.r+0.055)/1.055,2.4),c.g<=0.04045?c.g/12.92:pow((c.g+0.055)/1.055,2.4),c.b<=0.04045?c.b/12.92:pow((c.b+0.055)/1.055,2.4));}
float2 hueSat(float3 c){float hi=max(c.r,max(c.g,c.b)),lo=min(c.r,min(c.g,c.b)),d=hi-lo;if(d<0.00001)return 0;float h=hi==c.r?(c.g-c.b)/d:hi==c.g?2+(c.b-c.r)/d:4+(c.r-c.g)/d;return float2(frac(h/6+1),d/max(hi,0.00001));}
float4 colorGrade(float4 value,float2 uv,float layer){
    if((((uint)matte.y)&(1u<<(uint)layer))==0||value.a<0.00001)return value;float3 c=value.rgb/value.a;
    if(tone.w==layer){float3 s=toSrgb(c);s=pow(saturate(s),1/max(tone.x,0.1));s=saturate((s-0.5)*(1+tone.y)+0.5+tone.z);if(misc.w!=0){float2 hs=hueSat(s);float3 rgb=saturate(abs(frac(hs.x+misc.w+float3(0,2.0/3.0,1.0/3.0))*6-3)-1);s=max(s.r,max(s.g,s.b))*lerp(float3(1,1,1),rgb,hs.y);}c=toLinear(s);}
    if(monoSepia.y==layer&&monoSepia.x>0)c=lerp(c,dot(c,float3(0.2126,0.7152,0.0722)).xxx,monoSepia.x);
    if(monoSepia.w==layer&&monoSepia.z>0){float3 s=toSrgb(c);float3 sep=saturate(float3(dot(s,float3(0.393,0.769,0.189)),dot(s,float3(0.349,0.686,0.168)),dot(s,float3(0.272,0.534,0.131))));c=lerp(c,toLinear(sep),monoSepia.z);}
    if(selection.y==layer&&selection.x>0){float2 hs=hueSat(toSrgb(c)),key=hueSat(colorKey.rgb);float distance=abs(hs.x-key.x);distance=min(distance,1-distance);float keep=(1-smoothstep(selection.z,selection.z+selection.w,distance))*smoothstep(colorKey.w-0.05,colorKey.w+0.05,hs.y)*(key.y>0.05?1:0);float luma=dot(c,float3(0.2126,0.7152,0.0722));c=lerp(c,lerp(luma.xxx,c,keep),selection.x);}
    if(poster.y==layer&&poster.x>0){float3 s=toSrgb(c);s=round(saturate(s)*(poster.z-1))/(poster.z-1);c=lerp(c,toLinear(s),poster.x);}
    if(grain.y==layer&&grain.x>0){float2 cell=floor((uv*sizeTime.xy-grainMotion.xy*grainMotion.z)/grain.z);float n=frac(sin(dot(cell,float2(12.9898,78.233))+grain.w*37.719)*43758.5453)-0.5;c=toLinear(saturate(toSrgb(c)+n*grain.x));}
    if(vignette.y==layer&&vignette.x>0){float fade=smoothstep(vignette.z,vignette.z+vignette.w,length((uv-0.5)*2));c*=1-vignette.x*fade;}
    return float4(c*value.a,value.a);
}
float4 processedLayer(float2 uv,float layer){
    float2 screenUv=uv;if(pixel.y==layer&&pixel.x>0)uv=lerp(uv,(floor(uv*sizeTime.xy/pixel.z)+0.5)*pixel.z/sizeTime.xy,pixel.x);uv=glitchUv(uv,layer);float4 base=rawLayer(uv,layer);
    float weight=max(target.x==layer?fx.x:0,target.y==layer?glitch.x:0);
    if(weight>0){float2 shift=colorOffset(uv,layer);float4 aberrated=base;aberrated.r=rawLayer(uv+shift,layer).r;aberrated.b=rawLayer(uv-shift,layer).b;base=lerp(base,aberrated,weight);}
    if(fx.z>0 && target.z==layer)base.rgb*=scanWeight(uv,layer);return colorGrade(base,screenUv,layer);
}
float4 composite(float2 uv){return processedLayer(uv,1)+processedLayer(uv,2);}
float4 PS(VSOut i):SV_TARGET {
    float2 uv=i.uv;if(pixel.y==0&&pixel.x>0)uv=lerp(uv,(floor(uv*sizeTime.xy/pixel.z)+0.5)*pixel.z/sizeTime.xy,pixel.x);uv=glitchUv(uv,0);float4 base=composite(uv);float weight=max(target.x==0?fx.x:0,target.y==0?glitch.x:0);
    if(weight>0){float2 shift=colorOffset(uv,0);float4 aberrated=base;aberrated.r=composite(uv+shift).r;aberrated.b=composite(uv-shift).b;base=lerp(base,aberrated,weight);}
    if(fx.z>0 && target.z==0)base.rgb*=scanWeight(uv,0);
    base=colorGrade(base,i.uv,0);
    if(i.uv.y<matte.x||i.uv.y>1-matte.x)return float4(0,0,0,1);
    // Layers use premultiplied linear RGB internally; PNG and WPF receive straight alpha.
    base.rgb=base.a>.00001?base.rgb/base.a:0;return saturate(base);
}
