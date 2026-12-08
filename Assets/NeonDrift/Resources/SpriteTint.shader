// 敌人的像素图（EnemySprite）：在原色上混一个颜色。_Flash.rgb 是颜色，_Flash.a 是混多少：预警混黄、挨打混白。
// 顶点色照常相乘（倒戈时整台带一点金、尸体淡出都靠它）。
Shader "Hidden/NeonDrift/SpriteTint"
{
    Properties { _MainTex ("Texture", 2D) = "white" {} _Flash ("Flash (rgb, a = amount)", Color) = (1, 1, 1, 0) }
    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" "CanUseSpriteAtlas" = "True" }
        Cull Off ZWrite Off Lighting Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex; fixed4 _Flash;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            v2f vert (appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.uv; o.color = v.color; return o; }
            fixed4 frag (v2f i) : SV_Target
            {
                fixed4 c = tex2D(_MainTex, i.uv);
            #if !defined(UNITY_COLORSPACE_GAMMA)
                // 线性颜色空间里直接混，暗部的明暗层次会被一起抹平成一块纯色；换到 gamma 空间混，细节还看得见
                c.rgb = GammaToLinearSpace(lerp(LinearToGammaSpace(c.rgb), LinearToGammaSpace(_Flash.rgb), _Flash.a));
            #else
                c.rgb = lerp(c.rgb, _Flash.rgb, _Flash.a);
            #endif
                return c * i.color;
            }
            ENDCG
        }
    }
}
