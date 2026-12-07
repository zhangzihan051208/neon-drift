// 对话页面画 AI 立绘用（DialogueScene）：以头为中心做椭圆渐隐，离头太远的碎片淡掉，只留贴着人物的一圈；
// 头以下的部分椭圆拉长，像全息投影一样往下慢慢淡出。_Tint 用来压暗不说话的一方。
Shader "Hidden/NeonDrift/LiveMask"
{
    Properties { _MainTex ("Texture", 2D) = "white" {} _C ("Center (uv)", Vector) = (0.5, 0.5, 0, 0) _R ("Radii (uv): x, up, down", Vector) = (0.4, 0.3, 0.5, 0) _Tint ("Tint", Color) = (1, 1, 1, 1) }
    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" }
        Cull Off ZWrite Off ZTest Always Lighting Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex; float4 _C, _R; fixed4 _Tint;
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert (appdata_base v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.texcoord.xy; return o; }
            fixed4 frag (v2f i) : SV_Target
            {
                fixed4 c = tex2D(_MainTex, i.uv) * _Tint;
                float2 d = i.uv - _C.xy;
                d.x /= _R.x; d.y /= (d.y > 0 ? _R.y : _R.z);           // uv 的 y 朝上：头上方用 up 半径，头下方用 down 半径
                c.a *= 1 - smoothstep(0.72, 1.0, length(d));
            #if !defined(UNITY_COLORSPACE_GAMMA)
                c.rgb = LinearToGammaSpace(c.rgb);                       // 界面（IMGUI）在线性颜色空间里按 gamma 输出，和 GUI 自带的着色器一致，不然会发暗
            #endif
                return c;
            }
            ENDCG
        }
    }
}
