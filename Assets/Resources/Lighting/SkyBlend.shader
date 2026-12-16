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
        _Clean ("Clean gradient over the photograph", Range(0, 1)) = 0
        [HideInInspector] _EnvFace ("Face of the reflection cube, -1 the sky itself", Float) = -1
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
            // THE CLEAN SKY (owner's two cinematic pictures, 16 Dec 2026): a pale horizon rising into the zenith's blue, warm round the sun
            float4 _AirZenith, _AirHorizon, _AirGlow, _AirSun;      // rgb as seen on the screen (linear); Zenith.a how fast it rises, Horizon.a the gain, Glow.a its reach; Sun xyz toward the sun
            // what the eye should see, taken back through the ACES curve (ACES.hlsl's fit, in its own AP1 primaries): mixed as seen and
            // undone here per pixel - mixed before the curve, the blue of the far city went violet
            float3 UnAces(float3 o)
            {
                float3 y = float3(dot(o, float3(0.6131, 0.3395, 0.0474)), dot(o, float3(0.0702, 0.9164, 0.0135)), dot(o, float3(0.0206, 0.1096, 0.8698)));
                float l = dot(y, float3(0.2722, 0.6741, 0.0537)); y = clamp(l + (y - l) / 0.89, 0.0, 0.88);
                float3 a = 278.5085 - 293.6045 * y, b = 10.7772 - 88.7122 * y;
                float3 x = (-b + sqrt(b * b + 4.0 * a * 80.6889 * y)) / (2.0 * a);
                return max(float3(dot(x, float3(1.7051, -0.6218, -0.0833)), dot(x, float3(-0.1302, 1.1408, -0.0106)), dot(x, float3(-0.0240, -0.1290, 1.1530))), 0.0);
            }
            float3 CleanSky(float3 d)
            {
                float up = saturate(d.y);
                float3 c = lerp(_AirHorizon.rgb, _AirZenith.rgb, 1.0 - exp(-up * _AirZenith.a));
                float az = dot(normalize(d.xz + 1e-5), normalize(_AirSun.xz + 1e-5)) * 0.5 + 0.5;
                return UnAces(min(c + _AirGlow.rgb * pow(az, 3.0) * exp(-up * _AirGlow.a), 0.9)) * _AirHorizon.a;
            }
            float _Clean, _EnvFace;
            struct appdata { float4 vertex : POSITION; uint id : SV_VertexID; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert(appdata v)
            {
                v2f o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex); o.dir = v.vertex.xyz;
                // (TimeOfDaySystem.DrawEnv: the same sky onto one face of the reflection cube - a triangle over the face, each corner
                //  with its direction by the cube map's own layout)
                if (_EnvFace > -0.5)
                {
                    float2 q = float2((v.id << 1) & 2, v.id & 2) * 2.0 - 1.0; o.pos = float4(q.x, -q.y, 0.5, 1.0);
                    o.dir = _EnvFace < 0.5 ? float3(1, -q.y, -q.x) : _EnvFace < 1.5 ? float3(-1, -q.y, q.x) : _EnvFace < 2.5 ? float3(q.x, 1, q.y)
                          : _EnvFace < 3.5 ? float3(q.x, -1, -q.y) : _EnvFace < 4.5 ? float3(q.x, -q.y, 1) : float3(-q.x, -q.y, -1);
                }
                return o;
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
                half3 grade = lerp(_TintHorizon.rgb, _TintTop.rgb, smoothstep(0.02, 0.4, normalize(i.dir).y)) * unity_ColorSpaceDouble.rgb;     // (0.5 is no change)
                half3 c = lerp(a, b, _Blend) * _Tint.rgb * grade * unity_ColorSpaceDouble.rgb;
                if (_Clean > 0.001)
                {
                    float3 d = normalize(i.dir), k = CleanSky(d); float m = dot(d, _AirSun.xyz);
                    k += _AirSun.w * _AirGlow.rgb * ((_EnvFace > -0.5 ? 0.0 : smoothstep(0.99990, 0.99996, m) * 500.0) + pow(saturate(m), 900.0) * 14.0 + pow(saturate(m), 60.0) * 1.6);      // the disc and its halo
                    c = lerp(c, k, _Clean);
                }
                if (_EnvFace > -0.5) c = lerp(dot(c, float3(0.2126, 0.7152, 0.0722)).xxx, c, 0.45) * lerp(1.0, 0.3, smoothstep(0.0, -0.15, normalize(i.dir).y));      // (what a reflection sees below the horizon is the ground, not more sky; and half its blue is the street's - whole, the black guns went navy at noon)
                return half4(c, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
