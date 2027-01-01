Shader "NeonDrift/PumpFlood"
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
                // 世界坐标保证同一位置的所有积水都采到相同的波纹。
                float2 p=floor(i.world*20)/20;
                float t=floor(_Time.y*15)/15;
                float2 flow=float2(p.x-.5*p.y,-.5*p.x-p.y);
                flow.x-=t*.95;
                float s=noise2(flow*float2(.42,1.4));
                float a=noise2(flow*float2(1.3,4.7)+s*2);
                float ripple=noise2(p*float2(2,17)+float2(-t,2*t)+s);
                float n=floor((s*.48+a*.32+ripple*.2)*12)/12;
                float3 rgb=lerp(float3(.061,.098,.115),float3(.255,.292,.276),n);
                rgb+=step(.66,n)*float3(.057,.015,0);
                rgb+=step(.86,ripple)*.078;

                return half4(SRGBToLinear(rgb),i.state.a);
            }
            ENDHLSL
        }
    }
}
