Shader "NeonDrift/PumpArcs"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            struct V { float4 pos:SV_POSITION; float2 world:TEXCOORD0; float4 state:COLOR; };
            V vert(float3 p:POSITION,float4 state:COLOR)
            {
                V o;
                o.world=TransformObjectToWorld(p).xy;
                o.pos=TransformObjectToHClip(p);
                o.state=state;
                return o;
            }
            float hash21(float2 p)
            {
                float3 q=frac(p.xyx*float3(.1031,.103,.0973));
                q+=dot(q,q.yzx+33.33);
                return frac((q.x+q.y)*q.z);
            }
            float noise2(float2 p)
            {
                float2 i=floor(p),f=frac(p);
                f=f*f*(3-2*f);
                return lerp(lerp(hash21(i),hash21(i+float2(1,0)),f.x),
                    lerp(hash21(i+float2(0,1)),hash21(i+1),f.x),f.y);
            }
            half4 frag(V i):SV_Target
            {
                float2 p=floor(i.world*24)/24;
                float tick=floor(_Time.y*8);
                float2 q=p*float2(.45,.87)+float2(tick*3.1,tick*1.7);
                float field=noise2(q)+.24*noise2(q*4)+.105*noise2(q*11);
                float d=abs(field-.66);
                float gate=smoothstep(.35,.56,noise2(q*.83+14));
                float core=1-smoothstep(.012,.036,d);
                float halo=1-smoothstep(.025,.088,d);
                float branch=(1-smoothstep(.004,.023,abs(noise2(q*2.7)-.5)))*saturate(1-d*5);
                float power=max(core,branch*.82);
                float alpha=gate*max(power,.36*halo);
                clip(alpha-.025);
                return half4(lerp(float3(.018,.38,.95),float3(.88,1,1),power),alpha);
            }
            ENDHLSL
        }
    }
}
