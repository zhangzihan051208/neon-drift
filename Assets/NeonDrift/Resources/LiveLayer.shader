// 分层立绘叠进 RenderTexture 用（LivePortrait）。颜色照常按 alpha 混合，alpha 通道按「叠加覆盖」累积
// （Blend ..., One OneMinusSrcAlpha），这样整张立绘的透明度是对的：形象以外全透明，形象本身不透。
// 放在 Resources 里，打包时会被带上（Shader.Find 能找到）。
Shader "Hidden/NeonDrift/LiveLayer"
{
    Properties { _MainTex ("Texture", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" }
        Cull Off ZWrite Off ZTest Always Lighting Off
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert (appdata_base v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.texcoord.xy; return o; }
            fixed4 frag (v2f i) : SV_Target { return tex2D(_MainTex, i.uv); }
            ENDCG
        }
    }
}
