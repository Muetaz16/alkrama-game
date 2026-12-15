// Two photographed skies (latitude-longitude panoramas) blended by _Blend, each turned about the vertical so its sun
// stands where the game's sun is, with its own exposure. TimeOfDaySystem drives it: the sky crossfades with the clock
// instead of swapping (the old swap dimmed the sky to 12 % and brought the next one up).
Shader "Benghazi/SkyBlend"
{
    Properties
    {
        [NoScaleOffset] _TexA ("Sky A (HDR)", 2D) = "grey" {}
        [NoScaleOffset] _TexB ("Sky B (HDR)", 2D) = "grey" {}
        _RotA ("Rotation A", Range(0, 360)) = 0
        _RotB ("Rotation B", Range(0, 360)) = 0
        _ExpA ("Exposure A", Range(0, 8)) = 1
        _ExpB ("Exposure B", Range(0, 8)) = 1
        _Blend ("Blend", Range(0, 1)) = 0
        _Tint ("Tint", Color) = (0.5, 0.5, 0.5, 1)
        _TintTop ("Grade at the zenith", Color) = (0.5, 0.5, 0.5, 1)
        _TintHorizon ("Grade at the horizon", Color) = (0.5, 0.5, 0.5, 1)
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _TexA, _TexB; half4 _TexA_HDR, _TexB_HDR;
            float _RotA, _RotB, _ExpA, _ExpB, _Blend; half4 _Tint, _TintTop, _TintHorizon;
            struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert(appdata v)
            {
                v2f o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex); o.dir = v.vertex.xyz; return o;
            }
            // the same turn and the same mapping as Skybox/Panoramic (360, latitude-longitude)
            float3 Turn(float3 d, float deg) { float a = deg * UNITY_PI / 180.0; float s, c; sincos(a, s, c); float2 xz = mul(float2x2(c, -s, s, c), d.xz); return float3(xz.x, d.y, xz.y); }
            float2 Radial(float3 d) { d = normalize(d); float lat = acos(d.y); float lon = atan2(d.z, d.x); return float2(0.5, 1.0) - float2(lon, lat) * float2(0.5 / UNITY_PI, 1.0 / UNITY_PI); }
            half3 Sample(sampler2D t, half4 hdr, float3 d, float rot)
            {
                float2 uv = Radial(Turn(d, rot));
                // the seam: the derivative of the longitude jumps there, so sample the level-0 mip (no line down the sky)
                return DecodeHDR(tex2Dlod(t, float4(uv, 0, 0)), hdr);
            }
            half4 frag(v2f i) : SV_Target
            {
                half3 a = _Blend < 0.999 ? Sample(_TexA, _TexA_HDR, i.dir, _RotA) * _ExpA : 0;
                half3 b = _Blend > 0.001 ? Sample(_TexB, _TexB_HDR, i.dir, _RotB) * _ExpB : 0;
                half3 grade = lerp(_TintHorizon.rgb, _TintTop.rgb, smoothstep(0.02, 0.4, normalize(i.dir).y)) * 2.0;     // (0.5 is no change)
                half3 c = lerp(a, b, _Blend) * _Tint.rgb * grade * unity_ColorSpaceDouble.rgb;
                return half4(c, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
