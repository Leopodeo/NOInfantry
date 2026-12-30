Shader "Hidden/VCS/Phosphor"
{
    Properties { _BodyHeat ("Thermal response",Float) = .8 }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" }
        Pass
        {
            Name "VISIBLE_HEAT"
            Cull Back ZTest LEqual ZWrite Off Offset -1, -1
            CGPROGRAM
            #pragma vertex thermalVert
            #pragma fragment thermalFrag
            #pragma target 4.5
            #include "UnityCG.cginc"
            float _BodyHeat;
            struct V {float4 clip:SV_POSITION;float3 normal:TEXCOORD0;float3 surface:TEXCOORD1;};
            V thermalVert(appdata_base input)
            {
                V o;o.clip=UnityObjectToClipPos(input.vertex);
                o.normal=UnityObjectToWorldNormal(input.normal);o.surface=input.vertex.xyz;
                return o;
            }
            half4 thermalFrag(V i):SV_Target
            {
                float3 n=normalize(i.normal);
                float flat=abs(dot(n,normalize(float3(.45,.84,.29))));
                float detail=.12*flat+.08*n.y-.065*n.x+.054*n.z;
                float residual=.026*sin(dot(i.surface,float3(6,7,3)));
                float heat=saturate(_BodyHeat+detail+residual);
                return half4(heat,heat,heat,1);
            }
            ENDCG
        }
        Pass
        {
            Name "SENSOR"
            Cull Off ZTest Always ZWrite Off
            CGPROGRAM
            #pragma vertex scopeVert
            #pragma fragment scopeFrag
            #pragma target 4.5
            #include "UnityCG.cginc"
            sampler2D _BlitTexture;
            sampler2D _VcsVisibleHeat;
            float4 _VcsGain;
            // Height of sensor, detector pitch blend and signal persistence.
            float4 _VcsOptics;
            float4 _BlitScaleBias;
            struct V {float4 p:SV_POSITION;float2 uv:TEXCOORD0;};
            V scopeVert(uint id:SV_VertexID)
            {
                V o;
                float2 q=float2((id<<1)&2,id&2);
                o.p=float4(q*2-1,0,1);
                #if UNITY_UV_STARTS_AT_TOP
                q.y=1-q.y;
                #endif
                o.uv=q*_BlitScaleBias.xy+_BlitScaleBias.zw;
                return o;
            }
            float noise(float2 p)
            {
                float3 h=frac(float3(p.xyx)*float3(.1031,.1021,.0969));
                h+=dot(h,h.yzx+33.33);
                return frac((h.x+h.y)*h.z);
            }
            float lire(float2 q)
            {
                float3 scene=max(0,tex2D(_BlitTexture,q).rgb);
                float heat=tex2D(_VcsVisibleHeat,q).r;
                float light=dot(scene,float3(.34,.52,.14));
                float sky=saturate((scene.b-scene.r)*4.9);
                float land=.058+.399*sqrt(saturate(light/(light+.50)))-.154*sky;
                float exhaust=.37*saturate((scene.r-1.6*scene.b)*.7);
                return saturate(lerp(land+exhaust,.472+.565*heat+light*.056,saturate(heat*4)));
            }
            half4 scopeFrag(V i):SV_Target
            {
                float2 uv=i.uv;
                float t=floor(_Time.y*29);
                float rows=clamp(_VcsOptics.x,240.,max(512.,_ScreenParams.y));
                float2 grid=float2(rows*_ScreenParams.x/_ScreenParams.y,rows);
                float2 row=floor(uv*grid);
                float2 texel=rcp(grid);
                float crawl=noise(float2(row.y,t));
                float band=noise(float2(floor(row.y*.13),floor(t/4)));
                float2 q=lerp(uv,(row+.5)*texel,_VcsOptics.y);
                q.x+=texel.x*((crawl-.5)*.49+(band-.5)*.31)*_VcsGain.y;
                float original=lire(q);
                float l=lire(q-float2(texel.x,0));
                float r=lire(q+float2(texel.x,0));
                float u=lire(q+float2(0,texel.y));
                float d=lire(q-float2(0,texel.y));
                float local=(l+r+u+d)*.25;
                float value=lerp(original,local,.16)+(original-local)*.44;
                float tail=max(0,lire(q-float2(texel.x*2.9,0))-value);
                value+=tail*_VcsOptics.z;
                float grain=(noise(row+float2(t*7,t*19))-.5)*.122;
                float lace=(crawl-.5)*.047+(band-.5)*.032;
                float lines=.5+.5*cos(uv.y*_ScreenParams.y*3.14159265+.31*sin(t*.4));
                float fixedColumn=(noise(float2(floor(row.x*.78),1))-.5)*.026;
                float dropout=step(.992,crawl)*step(.76,noise(float2(floor(row.x/63),t)))*.21;
                value=(value-.38)*_VcsGain.x+.38+_VcsGain.z;
                value=lerp(value,1-value,_VcsGain.w);
                value+=((grain+lace)*lerp(1,.62,smoothstep(.56,.91,original))+fixedColumn+dropout-lines*.084*value)*_VcsGain.y;
                float2 edge=(uv-.5)*float2(_ScreenParams.x/_ScreenParams.y,1);
                value=saturate(value*(1-.30*dot(edge,edge)));
                #if !defined(UNITY_COLORSPACE_GAMMA)
                value=value*value;
                #endif
                return float4(value*.945,value,value*.982,1);
            }
            ENDCG
        }
    }
    FallBack Off
}
