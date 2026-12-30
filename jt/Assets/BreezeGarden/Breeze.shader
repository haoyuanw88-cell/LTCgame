Shader "Breeze/Brush" {
Properties { _MainTex("Fur",2D)="white"{} _Clock("Time",Float)=0 _Pet("Pet",Float)=0 }
SubShader {
 Tags{"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque"}
 Pass{
 Cull Off
 HLSLPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
 float4 _Foot;
 float _Sleep,_Valid;
 float _Grid,_Step,_Clock,_Pet,_Dusk;
 float4 _Friend0,_Friend1,_Friend2;
 float shade(float2 p){
 float2 q=p+float2(.49,.17);
 return exp(-dot(q,q)*2.5)+exp(-dot(p,p)*7);
 }
 float hash(float2 p){return frac(sin(dot(p,float2(41.21,79.1)))*4358.62);}
 float wash(float2 p){
 float2 a=floor(p),f=smoothstep(0,1,frac(p));
 return lerp(lerp(hash(a),hash(a+float2(1,0)),f.x),lerp(hash(a+float2(0,1)),hash(a+1),f.x),f.y);
 }
 struct V {float4 pos:POSITION;float3 n:NORMAL;float4 c:COLOR;float2 uv:TEXCOORD0;};
 struct F {float4 pos:SV_POSITION;float3 c:COLOR;float2 uv:TEXCOORD0;float3 w:TEXCOORD1;};
 F vert(V v){
 F o;float t=_Clock;float3 p=TransformObjectToWorld(v.pos.xyz);
 float gust=sin(p.x*1.4+p.z*.8-t*2.6)*.5+.5;
 float wind=.06+gust*gust*.93+.15*sin(p.x*3.2+p.z*1.7-t*5);
 float flex=v.uv.x;
 if(_Pet>.5){
 if(_Sleep>.5 && v.uv.x>.0556 && v.uv.x<.1111 && abs(v.pos.x)>.00087 && abs(v.pos.x)<.00185 && abs(v.pos.z-.00609)<.00057){
 float3 eyelid=v.pos.xyz;
 float dx=(abs(eyelid.x)-.00137)/.00033;
 eyelid.z=.00609+(eyelid.z-.00609)*.16+.00014*dx*dx;
 eyelid.x*=1.04;
 p=TransformObjectToWorld(eyelid);
 }
 float3 n=TransformObjectToWorldNormal(v.n);
 float lit=saturate(dot(n,normalize(float3(.65,.8,-.4)))*.6+.45);
 o.c=lerp(float3(.58,.53,.58),float3(1.13,1.06,.94),lit);
 if(_Step>.5 && v.pos.z<.0015 && abs(v.pos.x)>.0003) p.y+=max(0,sin(t*10)*sign(v.pos.x))*.036;
 }else{
 p.x+=flex*wind;p.z+=flex*.25*sin(t*3+p.z);p.y-=flex*.27*gust;
 o.c=v.c.rgb*(1+gust*min(flex,.18));
 if(v.uv.y>1.5){p.x+=.25*sin(t*1.7+p.z);p.z+=.1*sin(t*2+p.x);}
 }
 o.w=p;o.pos=TransformWorldToHClip(p);o.uv=v.uv;return o;
 }
 half4 frag(F i):SV_Target{
 float3 c=i.c;
 if(_Pet>.5)c*=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv).rgb;
 else if(i.uv.y>.5 && i.uv.y<1.5){
 float2 q=i.w.xz;
 float bank=q.y+9.6-1.4*cos(q.x*.38)-.38*sin(q.x*.76);
 float wave=wash(float2(q.x*1.8-_Clock*.8,bank*8+sin(q.x*2+_Clock)));
 float edge=abs(bank+1.72)+.1*wave;
 c=lerp(float3(.07,.23,.29),float3(.32,.65,.61),smoothstep(.4,1.52,edge));
 c+=smoothstep(.78,.92,wave)*.39+smoothstep(1.35,1.48,edge)*.28;
 }
 float2 p=i.w.xz;
 float2 a=p-_Friend0.xz,b=p-_Friend1.xz,d=p-_Friend2.xz;
 float light=exp(-.42*min(dot(a,a),min(dot(b,b),dot(d,d))));
 float2 uv=p+float2(0,i.w.y*.84);
 float brush=wash(uv*float2(9,16)+wash(uv*4)*2);
 float haze=wash(uv*.32+float2(-_Clock*.065,0)+brush*.068);
 if(_Pet<.5){
 float2 slant=float2(p.x,p.y-.37*p.x);
 float trees=smoothstep(.48,.68,wash(slant*float2(.24,.81)+haze*.45+brush*.08));
 float shadow=saturate(trees*.55+(.85-haze)*.66+.53*(shade(a)+shade(b)+shade(d)));
 c*=lerp(float3(1.16,1.07,.92),float3(.34,.41,.61),shadow*saturate(1-i.w.y*.54));
 c*=.91+.17*brush;
 } 
 float glow=saturate((i.w.z+1)*.083);
 c=lerp(c,float3(.93,.62,.4),.039+glow*.14);
 c+=pow(haze,4)*float3(.24,.13,.045);
 c=lerp(c,c*float3(.11,.17,.36)+float3(.016,.023,.06)+light*c*float3(1.35,.81,.22),_Dusk);
 if(_Grid>.5 && _Pet<.5 && i.w.y<.012 && abs(p.x)<12 && abs(p.y)<8){
 if(all(p>=_Foot.xy)&&all(p<_Foot.xy+_Foot.zw))c=lerp(c,_Valid>.5?float3(.18,.83,.31):float3(1,.16,.07),.65);
 float2 g=abs(frac(p+.5)-.5);
 c=lerp(c,float3(1,.94,.68),.78*(1-smoothstep(.01,.035,min(g.x,g.y))));
 }
 return half4(c,1);
 }
 ENDHLSL
 }
}
}
