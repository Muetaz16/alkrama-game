// Two-pass GPU Dual-Kawase Frosted Glass Blur Shader for Price of Dignity / ثمن الكرامة menus.
// Pass 0: Blend & Kawase downsample-blur (supports live MenuBackdrop crossfade between _MainTex and _PrevTex).
// Pass 1: Kawase 4-tap diagonal blur pass (run ping-pong for smooth frosted glass refraction).
Shader "Hidden/Benghazi/MenuKawaseBlur"
{
    Properties
    {
        _MainTex ("Current Backdrop", 2D) = "black" {}
        _PrevTex ("Previous Backdrop", 2D) = "black" {}
        _Blend ("Crossfade Blend", Range(0,1)) = 1
        _Offset ("Kawase Offset", Float) = 1.5
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always

        // Pass 0: Blend prev/cur backdrop with initial 4-tap Kawase blur
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex, _PrevTex;
            float4 _MainTex_TexelSize;
            float _Blend, _Offset;

            float3 SampleBlended(float2 uv)
            {
                float3 c = tex2D(_MainTex, uv).rgb;
                if (_Blend < 0.999)
                {
                    float3 p = tex2D(_PrevTex, uv).rgb;
                    c = lerp(p, c, _Blend);
                }
                return c;
            }

            fixed4 frag(v2f_img i) : SV_Target
            {
                float2 d = _MainTex_TexelSize.xy * _Offset;
                float3 acc = SampleBlended(i.uv) * 0.20;
                acc += SampleBlended(i.uv + float2(-d.x, -d.y)) * 0.20;
                acc += SampleBlended(i.uv + float2( d.x, -d.y)) * 0.20;
                acc += SampleBlended(i.uv + float2(-d.x,  d.y)) * 0.20;
                acc += SampleBlended(i.uv + float2( d.x,  d.y)) * 0.20;
                return float4(acc, 1.0);
            }
            ENDCG
        }

        // Pass 1: Pure Kawase 5-tap wide blur pass
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float _Offset;

            fixed4 frag(v2f_img i) : SV_Target
            {
                float2 d = _MainTex_TexelSize.xy * _Offset;
                float3 acc = tex2D(_MainTex, i.uv).rgb * 0.20;
                acc += tex2D(_MainTex, i.uv + float2(-d.x, -d.y)) * 0.20;
                acc += tex2D(_MainTex, i.uv + float2( d.x, -d.y)) * 0.20;
                acc += tex2D(_MainTex, i.uv + float2(-d.x,  d.y)) * 0.20;
                acc += tex2D(_MainTex, i.uv + float2( d.x,  d.y)) * 0.20;
                return float4(acc, 1.0);
            }
            ENDCG
        }
    }
}
