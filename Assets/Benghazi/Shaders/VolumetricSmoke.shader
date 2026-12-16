// Benghazi/VolumetricSmoke - lit, volumetric-looking smoke and fire for particles (Round 4 VFX, Dec 2026).
//
// The flipbooks are real volumes rendered in Blender (Tools/blender/make_smoke_vfx.py, pack_smoke_vfx.py): 64 frames (8 x 8)
// of one puff's life, each frame lit from six directions ("6-way"):
//   _LightTex  (smoke_billow_8x8_lightmap)      RGB: light from the right, from above, from the front;  A: optical thickness
//   _BackTex   (smoke_billow_8x8_albedo_alpha)  RGB: light from the left, from below, from behind;      A: coverage
//   _FireTex   (fire_explosion_8x8)             RGB: the fire's own light (linear);                     A: coverage
// What the sun does to a particle is read from its six channels, weighed by where the sun stands to the particle's own
// right / up axes (from the derivatives of its texture coordinates: rotation and mirroring are followed) and the eye:
// the side facing the sun is lit warm, the thick core stays black, and seen against the sun its thin edge lights up
// (forward scattering, Henyey-Greenstein). The sky fills the shadows. At night the moon is the main light: the smoke only
// shows dark against the sky, and glows only where fire is under it (the ember stream).
//
// Particle vertex streams (set by VolumetricFx.Setup): Position, Color, UV, UV2, AnimBlend, Custom1.xy
//   Custom1.x  ember: how much fire light is in this puff (1 at a blast's or a fire's heart, falling to 0 as it rises)
//   Custom1.y  thickness bias (-1..1: thinner wisps, denser cores)
// One blend for both smoke and fire: premultiplied alpha (One, OneMinusSrcAlpha) - smoke covers, fire adds its light.
// Soft particles (scene depth: no hard line where a puff meets a wall, the road or a car), a fade close to the eye (a blast
// in the face does not fill the screen), the distance fog (MixFog), and the frames blended (no stepping).
Shader "Benghazi/VolumetricSmoke"
{
    Properties
    {
        _LightTex ("Lightmap: RGB right/top/front light, A thickness", 2D) = "black" {}
        _BackTex ("Albedo-alpha: RGB left/bottom/back light, A coverage", 2D) = "black" {}
        _FireTex ("Fire flipbook: RGB light, A coverage", 2D) = "black" {}
        [Toggle] _IsFire ("Fire (not smoke)", Float) = 0
        _Tint ("Smoke albedo (oily black)", Color) = (0.055, 0.05, 0.046, 1)
        _SunStrength ("Sun", Float) = 3.2
        _AmbientStrength ("Sky fill", Float) = 0.9
        _RimStrength ("Silver lining (forward scatter)", Float) = 3.5
        _RimG ("Forward scatter g", Range(0, 0.95)) = 0.72
        _CoreDark ("Core darkness", Range(0, 1)) = 0.85
        _EdgeGain ("Thin smoke albedo over the core's", Float) = 2.0
        _EmberColor ("Ember colour", Color) = (1, 0.33, 0.07, 1)
        _EmberStrength ("Ember strength (HDR)", Float) = 5
        _FireIntensity ("Fire intensity (HDR)", Float) = 7
        _FireCover ("Fire covers what is behind", Range(0, 1)) = 0.35
        _Density ("Coverage multiplier", Float) = 1
        _SoftFade ("Soft particles: fade over (m)", Float) = 1.6
        _NearFade ("Near the eye: invisible at x, full at y (m)", Vector) = (0.8, 3.0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "PreviewType" = "Plane" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma target 3.5

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_LightTex); SAMPLER(sampler_LightTex);
            TEXTURE2D(_BackTex);
            TEXTURE2D(_FireTex); SAMPLER(sampler_FireTex);

            half _SmokeRimCut;      // (a global, set by TimeOfDay: outside the material's buffer)

            CBUFFER_START(UnityPerMaterial)
                float4 _LightTex_ST, _BackTex_ST, _FireTex_ST;
                half4 _Tint, _EmberColor;
                half _IsFire, _SunStrength, _AmbientStrength, _RimStrength, _RimG, _CoreDark, _EdgeGain, _EmberStrength, _FireIntensity, _FireCover, _Density, _SoftFade;
                float4 _NearFade;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float4 uv : TEXCOORD0;          // xy this frame, zw the next
                float3 blend : TEXCOORD1;       // x AnimBlend, yz Custom1.xy
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float4 uv : TEXCOORD0;
                float3 blend : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
                float4 eyeFog : TEXCOORD3;       // x eye depth, y fog factor
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                o.positionWS = ws;
                o.positionCS = TransformWorldToHClip(ws);
                o.color = v.color;
                o.uv = v.uv;
                o.blend = v.blend;
                o.eyeFog = float4(-TransformWorldToView(ws).z, ComputeFogFactor(o.positionCS.z), 0, 0);
                return o;
            }

            // Henyey-Greenstein phase, normalised so g = 0 gives 1
            half HG(half cosT, half g)
            {
                half g2 = g * g;
                return (1 - g2) / pow(max(1e-3, 1 + g2 - 2 * g * cosT), 1.5);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float blend = saturate(i.blend.x);
                half ember = saturate(i.blend.y), bias = i.blend.z;

                // soft particles: fade where the puff meets what is behind it; and close to the eye
                float2 suv = i.positionCS.xy / _ScaledScreenParams.xy;
                float sceneZ = LinearEyeDepth(SampleSceneDepth(suv), _ZBufferParams);
                half soft = saturate((sceneZ - i.eyeFog.x) / max(0.01, _SoftFade));
                half nearF = saturate((i.eyeFog.x - _NearFade.x) / max(0.01, _NearFade.y - _NearFade.x));
                half fade = soft * nearF * i.color.a;

                if (_IsFire > 0.5)
                {
                    half4 f0 = SAMPLE_TEXTURE2D(_FireTex, sampler_FireTex, i.uv.xy);
                    half4 f1 = SAMPLE_TEXTURE2D(_FireTex, sampler_FireTex, i.uv.zw);
                    half4 f = lerp(f0, f1, blend);
                    half a = saturate(f.a * _Density) * fade;
                    half3 c = f.rgb * _FireIntensity * i.color.rgb;
                    c = MixFog(c, i.eyeFog.y);
                    return half4(c * a, a * _FireCover);
                }

                half4 lp = lerp(SAMPLE_TEXTURE2D(_LightTex, sampler_LightTex, i.uv.xy), SAMPLE_TEXTURE2D(_LightTex, sampler_LightTex, i.uv.zw), blend);
                half4 ln = lerp(SAMPLE_TEXTURE2D(_BackTex, sampler_LightTex, i.uv.xy), SAMPLE_TEXTURE2D(_BackTex, sampler_LightTex, i.uv.zw), blend);
                half cover = ln.a;
                half thick = saturate(lp.a * (1 + 0.6 * bias));

                // the particle's own frame from its texture coordinates (rotation and mirroring followed)
                float3 dp1 = ddx(i.positionWS), dp2 = ddy(i.positionWS);
                float2 du1 = ddx(i.uv.xy), du2 = ddy(i.uv.xy);
                float3 N = cross(dp1, dp2);
                float3 dp2p = cross(dp2, N), dp1p = cross(N, dp1);
                float3 T = dp2p * du1.x + dp1p * du2.x, B = dp2p * du1.y + dp1p * du2.y;
                float invmax = rsqrt(max(1e-20, max(dot(T, T), dot(B, B))));
                T *= invmax; B *= invmax;
                T = normalize(T + 1e-6); B = normalize(B + 1e-6);
                float3 V = normalize(GetWorldSpaceViewDir(i.positionWS));      // towards the eye

                Light sun = GetMainLight();
                half3 Ld = sun.direction;                                          // towards the light
                half x = dot(Ld, T), y = dot(Ld, B), z = dot(Ld, V);
                half3 w2 = half3(x * x, y * y, z * z); w2 /= max(1e-3, w2.x + w2.y + w2.z);
                half sixWay = w2.x * (x > 0 ? lp.r : ln.r) + w2.y * (y > 0 ? lp.g : ln.g) + w2.z * (z > 0 ? lp.b : ln.b);

                // forward scattering: the sun behind the smoke lights its thin edges (the silver lining)
                half phase = HG(-z, _RimG) * 0.08;
                half edge = (1 - thick) * cover;
                half3 sunC = sun.color.rgb;
                // (16 Dec) the moon is the night's "sun": its silver lining on the columns and the dust, under the night's +1.5 EV,
                // burnt to a cream bank along the horizon. TimeOfDay sets _SmokeRimCut (0 by day, 0.85 at night)
                half3 lit = sunC * (sixWay * _SunStrength + phase * edge * _RimStrength * (1 - _SmokeRimCut));

                // the sky into the shadows: more on the upper side, less in the thick core
                half3 sky = SampleSH(half3(0, 1, 0)) * 0.65 + SampleSH(-half3(0, 1, 0)) * 0.15 + SampleSH(V) * 0.2;
                half up = saturate(0.5 + 0.5 * (B.y * (ln.g < lp.g ? 1 : 0.6)));
                half3 amb = sky * _AmbientStrength * lerp(1, 1 - _CoreDark, thick) * (0.55 + 0.45 * (lp.g + ln.g * 0.3));

                // (graphics roadmap, 15 Dec 2026) oily smoke is black where it is thick and a brown-grey where it thins: the
                // particles scatter more than they absorb there. With the core's albedo (0.085) everywhere the columns were
                // flat black cut-outs whatever the sun did; the thin parts now take x_EdgeGain of it, the core keeps its own
                // (16 Dec) the gain brightens dark smoke only, and never past a dusty grey's 0.35: on a pale tint (the dust,
                // the mist) x3.4 made an albedo over 1, burning out to a white band along the night's horizon
                // (the gain and the cap were set on display values: in linear space their 2.2nd power)
            #ifdef UNITY_COLORSPACE_GAMMA
                half edgeGain = _EdgeGain, dusty = 0.35;
            #else
                half edgeGain = pow(max(_EdgeGain, 0.0), 2.2), dusty = 0.0993;
            #endif
                half3 thinAlb = max(_Tint.rgb, min(_Tint.rgb * edgeGain, dusty));
                half3 alb = lerp(thinAlb, _Tint.rgb, saturate(thick * 1.4));
                half3 col = alb * i.color.rgb * (lit + amb);

                // the fire under it: a glow deep in the thick core, more on the underside - never the whole puff
                half core = thick * thick;
                half below = core * (0.35 + 0.65 * saturate(ln.g * 1.6));
                col += _EmberColor.rgb * _EmberStrength * ember * below;

                half a = saturate(cover * _Density * (0.85 + 0.3 * bias)) * fade;
                col = MixFog(col, i.eyeFog.y);
                return half4(col * a, a);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
