// 沿雨地逐行打散招牌倒影。只动地面的反光，楼体、弹道和人物轮廓始终稳定。
Shader "NeonDrift/RainReflection"
{
    Properties
    {
        [MainTexture] _MainTex ("Texture", 2D) = "white" {}
        _Intensity ("Intensity", Float) = 2.5
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend One One
        ZWrite Off
        Cull Off

        Pass
        {
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 positionOS : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float _Intensity;
                float4 _MainTex_TexelSize;
            CBUFFER_END

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.uv = i.uv;
                o.color = i.color;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // 两行一个雨纹，偏移限制在源图三个像素以内。湿路面由下往上逐渐收光。
                float row = floor(i.uv.y * _MainTex_TexelSize.w * .5);
                float fleck = frac(52.982 * frac(row * .067111));
                float crest = sin(row * .68 - _Time.y * 2.45 + fleck * 2.4);
                float shift = round(crest * (1.0 + 1.65 * fleck));
                float2 uv = i.uv + float2(shift * _MainTex_TexelSize.x, 0);
                half4 t = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv) * i.color;
                t.a *= lerp(.36, 1.28, fleck) * (1.0 - .65 * smoothstep(.18, .99, i.uv.y));
                t.a *= 1.0 + .18 * crest;
                return half4(t.rgb * t.a * _Intensity, t.a);
            }
            ENDHLSL
        }
    }
}
