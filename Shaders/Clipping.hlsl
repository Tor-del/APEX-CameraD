Texture2D Image : register(t0);
Texture2D Shape : register(t1);
SamplerState LinearClamp : register(s0);
cbuffer Settings : register(b0){float4 sizeShape;float4 placement;float4 options;float4 imageFit;};
struct VSOut {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;};
float starDistance(float2 p,float radius){float distance=1e10;bool inside=false;float2 previous=float2(0,-radius);[unroll]for(int i=1;i<=10;i++){float angle=i*0.628318531-1.570796327;float r=(i%2==0)?radius:radius*.43;float2 current=float2(cos(angle),sin(angle))*r;float2 edge=current-previous;float2 relative=p-previous;distance=min(distance,length(relative-edge*saturate(dot(relative,edge)/max(dot(edge,edge),.000001))));if((current.y>p.y)!=(previous.y>p.y)){float crossing=(previous.x-current.x)*(p.y-current.y)/(previous.y-current.y)+current.x;if(p.x<crossing)inside=!inside;}previous=current;}return inside?-distance:distance;}
float4 PS(VSOut input):SV_TARGET{
    float4 color=Image.Load(int3(int2(input.pos.xy),0));float2 p=(input.uv-placement.xy)*sizeShape.xy;float c=cos(placement.w),s=sin(placement.w);p=float2(c*p.x+s*p.y,-s*p.x+c*p.y);float radius=min(sizeShape.x,sizeShape.y)*placement.z*.5;float distance=0,coverage=1;
    if(sizeShape.z>3.5){float2 uv=p/imageFit.xy+.5;if(any(uv<0)||any(uv>1))coverage=0;else{coverage=Shape.SampleLevel(LinearClamp,uv,0).r;if(options.x>0){float2 d=options.x/imageFit.xy;coverage=(coverage*4+Shape.SampleLevel(LinearClamp,uv+float2(d.x,0),0).r+Shape.SampleLevel(LinearClamp,uv-float2(d.x,0),0).r+Shape.SampleLevel(LinearClamp,uv+float2(0,d.y),0).r+Shape.SampleLevel(LinearClamp,uv-float2(0,d.y),0).r)/8;}}}
    else{if(sizeShape.z<.5)distance=length(p)-radius;else if(sizeShape.z<1.5)distance=max(abs(p.x),abs(p.y))-radius;else if(sizeShape.z<2.5){float corner=radius*.2;float2 q=abs(p)-(radius-corner);distance=length(max(q,0))+min(max(q.x,q.y),0)-corner;}else distance=starDistance(p,radius);coverage=options.x>0?1-smoothstep(-options.x,options.x,distance):(distance<=0?1:0);}
    if(options.y>0)coverage=1-coverage;color.a*=lerp(1,coverage,sizeShape.w);return color;
}
