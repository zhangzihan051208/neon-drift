Shader "NeonDrift/ChannelProjection"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _Figure ("Portrait",2D) = "black" {}
        _Tint ("Signal", Color) = (1,1,1,1)
        _Mode ("Layer",Float) = 0
        _Open ("Sync",Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _Figure;
            float4 _Tint;
            float _Mode, _Open;
            struct V { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; };
            V vert(appdata_base v)
            {
                V o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.uv=v.texcoord.xy;
                return o;
            }
            float ring(float r,float radius,float width)
            {
                return 1-smoothstep(width,width+.012,abs(r-radius));
            }
            float4 frag(V i):SV_Target
            {
                float t=_Time.y;
                float2 uv=i.uv;
                float2 p=uv*2-1;
                float3 tint=_Tint.rgb;
                if (_Mode>.5)
                {
                    float r=length(p);
                    float a=atan2(p.y,p.x);
                    float ticks=step(.73,frac(a*10.186));
                    float arc=step(.22,frac(a*.955+t*.14));
                    float lines=ring(r,.81,.008)*arc+ring(r,.71,.022)*ticks+
                        ring(r,.60,.008)*.58+ring(r,.4,.022)*step(.32,frac(a*.637-t*.19));
                    float halo=pow(saturate(1-r),2);
                    if (_Mode>1.5)
                    {
                        float d=abs(p.x)+abs(p.y);
                        lines=ring(d,.66,.05)+ring(d,.86,.012)+step(d,.27);
                        halo=pow(saturate(1-d),2);
                    }
                    return float4(tint+lines*.32,saturate(lines*.9+halo*.75)*_Open);
                }
                float2 q=(floor(uv*256)+.5)/256;
                float burst=smoothstep(.72,.96,sin(t*3.1)*cos(t*.73));
                float row=floor(uv.y*26);
                float shift=frac(sin(row*13.47+floor(t*18))*378.213)-.5;
                q.x+=shift*step(.28,abs(shift))*(.006+burst*.112);
                float band=frac(t*.32);
                float sweep=saturate(1-abs(q.y-band)*45);
                q.x+=.006*sweep;
                float4 c=tex2D(_Figure,q);
                float outline=saturate(tex2D(_Figure,q+float2(.008,0)).a+
                    tex2D(_Figure,q-float2(.008,0)).a-2*c.a);
                float lines=.85+.15*step(.38,frac(uv.y*72-t*.5));
                float glow=saturate(1-abs(p.x)/(.15+uv.y*.7))*saturate(1-uv.y*2.7);
                float rays=.4+.6*pow(abs(sin(p.x*54/(uv.y+.3)+t)),12);
                float noise=frac(sin(dot(floor(uv*float2(65,90))+floor(t*8),float2(21.3,17.1)))*2157.8);
                float fade=smoothstep(.06,.34,uv.y+noise*.055);
                float split=.002+burst*.017;
                c.r=max(c.r,tex2D(_Figure,q+float2(split,0)).r*burst);
                c.b=max(c.b,tex2D(_Figure,q-float2(split,0)).b*burst);
                float3 rgb=lerp(tint, c.rgb*1.12+tint*(.018+.18*sweep),c.a*fade);
                float alpha=max((c.a*.88+outline*.7)*fade,glow*rays*.48);
                alpha=max(alpha,step(.975,noise)*saturate(1-abs(p.x))*saturate(1-uv.y*2.4));
                return float4(rgb*lines,alpha*saturate((_Open-uv.y)*9+1)*(1-burst*.26)*step(abs(q.x-.5),.499));
            }
            ENDHLSL
        }
    }
}
