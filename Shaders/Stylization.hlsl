// Bounded spatial filters after color grading, before media attachments.
// Input/output use straight alpha; interpolation and neighborhood weights account
// for alpha and the selected segmentation region to avoid transparent-edge halos.
Texture2D Image : register(t0);
Texture2D Segmentation : register(t1);
SamplerState LinearClamp : register(s0);
cbuffer Settings : register(b0){
    float4 size;
    float4 transform; // mirror, quarter turns, zoom, crop X
    float4 options; // 0 cartoon / 1 outlines / 2 VHS / 3 pencil / 4 glass / 5 ASCII, scope, valid mask, letterbox
    float4 parameters; // intensity, radius/width, smoothing/sensitivity, levels/softness
    float4 ink; // linear RGB
    float4 maskOptions; // crop Y, segmentation feathering
    float4 motion;
};
struct VSOut {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;};
float3 toSrgb(float3 c){return float3(c.r<=0.0031308?12.92*c.r:1.055*pow(max(c.r,0),1/2.4)-0.055,c.g<=0.0031308?12.92*c.g:1.055*pow(max(c.g,0),1/2.4)-0.055,c.b<=0.0031308?12.92*c.b:1.055*pow(max(c.b,0),1/2.4)-0.055);}
float3 toLinear(float3 c){return float3(c.r<=0.04045?c.r/12.92:pow((c.r+0.055)/1.055,2.4),c.g<=0.04045?c.g/12.92:pow((c.g+0.055)/1.055,2.4),c.b<=0.04045?c.b/12.92:pow((c.b+0.055)/1.055,2.4));}
float coverage(float2 uv){
    if(options.y==0)return 1;
    float a=0;
    if(options.z>0){
        float2 p=(uv-0.5)/transform.z;
        if(transform.y==1)p=float2(p.y,-p.x);else if(transform.y==2)p=-p;else if(transform.y==3)p=float2(-p.y,p.x);
        if(transform.x>0)p.x=-p.x;
        p+=float2(transform.w,maskOptions.x)*(0.5-0.5/transform.z);
        a=smoothstep(0.5-maskOptions.y,0.5+maskOptions.y,Segmentation.SampleLevel(LinearClamp,p+0.5,0).r);
    }
    return options.y==1?a:1-a;
}
float4 loadPremultiplied(int2 p){float4 c=Image.Load(int3(clamp(p,int2(0,0),int2(size.xy)-1),0));c.rgb*=c.a;return c;}
float4 sampleImage(float2 uv){
    float2 p=uv*size.xy-0.5;int2 a=int2(floor(p));float2 t=frac(p);
    float4 c=lerp(lerp(loadPremultiplied(a),loadPremultiplied(a+int2(1,0)),t.x),lerp(loadPremultiplied(a+int2(0,1)),loadPremultiplied(a+int2(1,1)),t.x),t.y);
    c.rgb=c.a>0.00001?c.rgb/c.a:0;return c;
}
float2 glassSite(float2 cell){
    return cell+.18+.64*frac(sin(float2(dot(cell,float2(127.1,311.7)),dot(cell,float2(269.5,183.3))))*43758.5453);
}
float3 glassColor(float2 uv,float3 original){
    float2 coordinate=uv*size.xy/parameters.y,cell=floor(coordinate),nearest=0,second=0;
    float firstDistance=1e8,secondDistance=1e8;
    [unroll] for(int y=-1;y<=1;y++){[unroll] for(int x=-1;x<=1;x++){
        float2 site=glassSite(cell+float2(x,y)),delta=site-coordinate;float distance=dot(delta,delta);
        if(distance<firstDistance){secondDistance=firstDistance;second=nearest;firstDistance=distance;nearest=site;}
        else if(distance<secondDistance){secondDistance=distance;second=site;}
    }}
    float boundary=(secondDistance-firstDistance)/max(2*length(second-nearest),.00001)*parameters.y;
    float3 sum=0;float total=0;
    [unroll] for(int i=0;i<5;i++){
        float2 offset=i==0?float2(0,0):i==1?float2(-.15,0):i==2?float2(.15,0):i==3?float2(0,-.15):float2(0,.15);
        float2 position=(nearest+offset)*parameters.y/size.xy;
        float4 sample=sampleImage(position);float weight=sample.a*coverage(position);
        sum+=sample.rgb*weight;total+=weight;
    }
    float3 color=total>.00001?toSrgb(sum/total):original;
    float value=dot(color,float3(.2126,.7152,.0722));
    color=saturate(value+(color-value)*parameters.w);
    color=round(color*(motion.y-1))/(motion.y-1);
    color=saturate(color+saturate(1-boundary/(parameters.z+2))*.035);
    float lead=1-smoothstep(max(0,parameters.z*.5-.5),parameters.z*.5+.5,boundary);
    return lerp(color,toSrgb(ink.rgb),lead);
}
// Packed 5x7 bitmap glyphs: space . : - = + * # % @. One blank column/row separates cells.
static const uint2 asciiGlyphs[10]={uint2(0,0),uint2(0,12672),uint2(12672,396),uint2(1015808,0),uint2(31744,31),uint2(1020032,132),uint2(1030816,686),uint2(359754,10591),uint2(266833,563),uint2(712238,14871)};
float3 asciiColor(float2 uv,float3 original){
    float2 cellSize=float2(max(6,round(parameters.y*.75)),parameters.y);
    float2 coordinate=uv*size.xy,cell=floor(coordinate/cellSize);
    float3 sum=0;float total=0;
    [unroll] for(int y=0;y<3;y++){[unroll] for(int x=0;x<3;x++){
        float2 position=(cell+float2(.2+x*.3,.2+y*.3))*cellSize/size.xy;
        float4 sample=sampleImage(position);float weight=sample.a*coverage(position);
        sum+=sample.rgb*weight;total+=weight;
    }}
    float3 color=total>.00001?toSrgb(sum/total):original;
    float luminance=saturate((dot(color,float3(.2126,.7152,.0722))-.5)*(.5+parameters.z*1.5)+.5);
    uint glyph=(uint)round((motion.z>.5?1-luminance:luminance)*9);
    uint2 pixel=(uint2)floor(frac(coordinate/cellSize)*float2(6,8));
    uint2 bits=asciiGlyphs[min(glyph,9)];
    uint row=pixel.y<4?(bits.x>>(pixel.y*5)):(bits.y>>((pixel.y-4)*5));
    float mark=pixel.x<5&&pixel.y<7?((row>>pixel.x)&1):0;
    float3 paper=motion.z>.5?float3(1,1,1):float3(0,0,0);
    float3 pigment=motion.y>.5?color:1-paper;
    return lerp(paper,pigment,mark);
}
float4 PS(VSOut input):SV_TARGET{
    float2 uv=input.uv;float4 base=Image.Load(int3(int2(input.pos.xy),0));
    float region=coverage(uv);if(base.a<0.00001||region<0.00001||uv.y<options.w||uv.y>1-options.w)return base;
    float3 original=toSrgb(base.rgb),result=original;
    if(options.x<0.5){
        float3 sum=original;float total=1;
        if(parameters.z>0){
            sum=0;total=0;float sigma=0.025+parameters.z*0.35;
            [loop] for(int y=-2;y<=2;y++){[loop] for(int x=-2;x<=2;x++){
                float2 delta=float2(x,y),position=uv+delta*parameters.y*0.5/size.xy;
                float4 sample=sampleImage(position);float3 rgb=toSrgb(sample.rgb),difference=rgb-original;
                float weight=exp(-dot(delta,delta)/4-dot(difference,difference)/(2*sigma*sigma))*sample.a*coverage(position);
                sum+=rgb*weight;total+=weight;
            }}
        }
        float3 smoothed=saturate(sum/max(total,0.00001));float value=max(smoothed.r,max(smoothed.g,smoothed.b));float quantized=round(value*(parameters.w-1))/(parameters.w-1);float tone=lerp(value,quantized,0.65);result=value>0.00001?smoothed*(tone/value):smoothed;
    }else if(options.x<1.5){
        float2 gradient=0,alphaGradient=0;
        [loop] for(int y=-1;y<=1;y++){[loop] for(int x=-1;x<=1;x++){
            if(x==0&&y==0)continue;float2 position=uv+float2(x,y)*parameters.y/size.xy;
            float4 sample=sampleImage(position);float regionAlpha=sample.a*coverage(position);
            float3 rgb=regionAlpha>0.00001?toSrgb(sample.rgb):original;
            float2 kernel=float2(x*(y==0?2:1),y*(x==0?2:1));gradient+=dot(rgb,float3(0.2126,0.7152,0.0722))*kernel;alphaGradient+=regionAlpha*kernel;
        }}
        float edge=max(length(gradient),length(alphaGradient))*0.25;
        float threshold=0.02+(1-parameters.z)*0.6;
        float amount=smoothstep(threshold,threshold+max(0.005,parameters.w*0.25),edge);
        result=toSrgb(lerp(base.rgb,ink.rgb,amount));
    }
    if(options.x>2.5&&options.x<3.5){
        float luminance=dot(original,float3(.2126,.7152,.0722));
        float mean=0,total=0;
        [loop] for(int y=-2;y<=2;y++){[loop] for(int x=-2;x<=2;x++){
            float2 delta=float2(x,y),position=uv+delta*parameters.y/size.xy;
            float4 neighbor=sampleImage(position);
            float weight=exp(-dot(delta,delta)/4)*neighbor.a*coverage(position);
            mean+=dot(toSrgb(neighbor.rgb),float3(.2126,.7152,.0722))*weight;total+=weight;
        }}
        mean=total>.00001?mean/total:luminance;
        float dodge=saturate((luminance+.015)/(mean+.015));
        float tone=pow(dodge,1+parameters.z*3)*(1-(1-luminance)*.32);
        float2 pixel=uv*size.xy;
        float hatch=smoothstep(.72,.98,cos((pixel.x+pixel.y*1.4)/parameters.y*1.1));
        float cross=smoothstep(.78,.99,cos((pixel.x-pixel.y*1.2)/parameters.y*1.25));
        float grain=frac(sin(dot(floor(pixel),float2(12.9898,78.233)))*43758.5453);
        tone-=motion.y*((1-luminance)*hatch*.22+saturate(.45-luminance)*cross*.3+(1-grain)*.055);
        tone=saturate((tone-.5)*(.5+parameters.w*1.5)+.5);
        float3 pigment=motion.z>.5?original:float3(.045,.045,.045);
        result=lerp(pigment,float3(1,1,1),tone);
    }
    if(options.x>3.5&&options.x<4.5)result=glassColor(uv,original);
    if(options.x>4.5)result=asciiColor(uv,original);
    if(options.x>1.5&&options.x<2.5){float band=floor(uv.y*size.y/parameters.w);float t=motion.x*parameters.z;float displacement=(sin(band*2.17+t*6.283185)*0.6+sin(band*0.37-t*2.4)*0.4)*parameters.y;float2 position=uv+float2(displacement/size.x,0);float4 shifted=sampleImage(position);return float4(lerp(base.rgb,shifted.rgb,parameters.x*region*coverage(position)*shifted.a),base.a);}
    return float4(lerp(base.rgb,toLinear(saturate(result)),parameters.x*region),base.a);
}
