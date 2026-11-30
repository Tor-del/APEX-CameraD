Texture2D Image : register(t0);
cbuffer Settings : register(b0){float4 sizeMode;float4 crop;float4 placement;float4 scaleFlip;float4 axisX;float4 axisY;float4 normal;};
struct VSOut {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;};
float4 loadPremultiplied(int2 p){
    if(any(p<0)||any(p>=int2(sizeMode.xy)))return 0;
    float4 c=Image.Load(int3(p,0));return float4(c.rgb*c.a,c.a);
}
float4 sampleImage(float2 uv){
    float2 p=uv*sizeMode.xy-.5;int2 a=int2(floor(p));float2 t=frac(p);
    float4 c=lerp(lerp(loadPremultiplied(a),loadPremultiplied(a+int2(1,0)),t.x),lerp(loadPremultiplied(a+int2(0,1)),loadPremultiplied(a+int2(1,1)),t.x),t.y);
    return float4(c.a>0.00001?c.rgb/c.a:0,saturate(c.a));
}
float4 PS(VSOut input):SV_TARGET{
    float2 uv=input.uv;
    if(sizeMode.z<.5){
        if(sizeMode.w>.5){
            uv=crop.xy+uv*(1-crop.xy-crop.zw);
            float2 middle=(crop.xy+1-crop.zw)*.5;
            uv=clamp(uv,min(crop.xy+.5/sizeMode.xy,middle),max(1-crop.zw-.5/sizeMode.xy,middle));
        }
        else {if(any(uv<crop.xy)||any(uv>1-crop.zw))return 0;return Image.Load(int3(int2(input.pos.xy),0));}
    }else{
        float2 p=(uv-.5-placement.xy)*sizeMode.xy;
        if(placement.w>.5){
            float3 ray=float3(p,axisX.w);float denominator=dot(normal.xyz,ray);
            if(abs(normal.z)<.00001||abs(denominator)<axisX.w*.00001)return 0;
            float t=normal.z*(axisX.w+axisY.w)/denominator;
            if(t<.02)return 0;
            float3 hit=ray*t-float3(0,0,axisX.w+axisY.w);
            p=float2(dot(hit,axisX.xyz),dot(hit,axisY.xyz));
        }else{
            float c=cos(placement.z),s=sin(placement.z);
            p=float2(c*p.x+s*p.y,-s*p.x+c*p.y);
        }
        uv=p/(sizeMode.xy*scaleFlip.xy)*scaleFlip.zw+.5;
    }
    if(any(uv<0)||any(uv>1))return 0;
    return sampleImage(uv);
}
