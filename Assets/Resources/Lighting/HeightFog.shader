// THE AIR (owner's lighting brief, 15 Dec 2026: "volumetric fog, height falloff, anisotropy, rays piercing the morning
// mist"). URP 17.6 has no volumetric fog of its own (HDRP's is not in it), so this is the one most games ship: an analytic
// exponential HEIGHT fog, integrated exactly along each pixel's ray (dense on the sea and the street, thin over the roofs),
// lit by the sky and by the sun through a Henyey-Greenstein phase (the glow round a low sun), and - where the profile asks
// for shafts - a short march through the sun's own shadow map in the first metres, so the light between the buildings
// comes as rays. One full-screen pass over the opaque scene and the sky, before the transparent things.
Shader "Hidden/Benghazi/HeightFog"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off Blend Off
        Pass
        {
            Name "HeightFog"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_local _ _SHAFTS
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            float4 _FogParams;      // x density at the base (1/m), y height falloff (1/m), z base height (m), w max distance (m)
            float4 _FogParams2;     // x anisotropy g, y absorption share, z shafts strength, w shafts reach (m)
            float4 _FogAlbedo;      // rgb the air's colour
            float4 _FogSun;         // rgb the sun's light (game units), w unused
            float4 _FogSunDir;      // xyz toward the sun
            float4 _FogSky;         // rgb the sky's light in the air
            float4 _FogShaftSteps;  // x steps
            float4 _FogHeat;        // x shimmer (uv), y start distance (m), z time (s)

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
            float4 _AirFar;         // x density past the start (1/m), y start (m), z its height (m), w the clean sky's share

            float Phase(float g, float c) { float g2 = g * g; return (1.0 - g2) / pow(max(1.0 + g2 - 2.0 * g * c, 1e-4), 1.5); }   // HG x 4 pi (1 = isotropic)

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float raw = SampleSceneDepth(uv);
                // HEAT SHIMMER (owner's third lighting brief: noon over the hot street): the far ground near the horizon read a
                // pixel up or down, in bands that rise with time; never the near scene, never the sky
                float2 uvc = uv;
                if (_FogHeat.x > 0.0)
                {
                    float eye = LinearEyeDepth(raw, _ZBufferParams);
                #if UNITY_REVERSED_Z
                    bool skyH = raw <= 1e-6;
                #else
                    bool skyH = raw >= 1.0 - 1e-6;
                #endif
                    float w = skyH ? 0.0 : saturate((eye - _FogHeat.y) / 140.0) * saturate(1.0 - abs(uv.y - 0.5) * 2.2);
                    float wob = sin(uv.y * 900.0 - _FogHeat.z * 5.0 + sin(uv.x * 70.0 + _FogHeat.z * 1.3) * 2.0) * sin(uv.x * 23.0 + _FogHeat.z * 0.7);
                    float2 uv2 = uv + float2(0.25, 1.0) * wob * _FogHeat.x * w;
                    // (only where what it reads is far too: no near edge smeared onto the distance)
                    if (w > 0.0 && LinearEyeDepth(SampleSceneDepth(uv2), _ZBufferParams) > _FogHeat.y) uvc = uv2;
                }
                half4 col = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uvc, 0);
            #if UNITY_REVERSED_Z
                bool sky = raw <= 1e-6; float rawFar = 1e-6;
            #else
                bool sky = raw >= 1.0 - 1e-6; float rawFar = 1.0 - 1e-6;
            #endif
                float3 cam = GetCameraPositionWS();
                float3 wp = ComputeWorldSpacePosition(uv, sky ? rawFar : raw, UNITY_MATRIX_I_VP);
                float3 v = wp - cam; float dist = length(v); float3 dir = v / max(dist, 1e-4);
                dist = sky ? _FogParams.w : min(dist, _FogParams.w);

                // the optical depth of an exponential height fog along the ray, in closed form
                float k = _FogParams.y, h0 = cam.y - _FogParams.z;
                float d0 = _FogParams.x * exp(-k * h0);
                float kd = k * dir.y * dist;
                float od = abs(kd) > 1e-3 ? d0 * (1.0 - exp(-kd)) / (k * dir.y) : d0 * dist;
                float ext = od * (1.0 + _FogParams2.y);
                float T = exp(-ext);                                   // what of the scene comes through
                // THE DISTANCE: past a first clear stretch each block of the city goes a step further into the sky behind it, more at
                // the street than at the roofs; into the sky's own horizon colour, so the last row ends in it with no edge
                if (!sky && _AirFar.x > 0.0)
                {
                    float far = max(length(v) - _AirFar.y, 0.0) * _AirFar.x * lerp(0.45, 1.0, exp(-max(wp.y, 0.0) / _AirFar.z));
                    col.rgb = lerp(CleanSky(normalize(float3(dir.x, 0.02, dir.z))), col.rgb, exp(-far));
                }
                if (T > 0.9995) return col;

                // the light the air sends to the eye: the sky's, and the sun's through the phase
                float sunVis = 1.0;
            #if defined(_SHAFTS) && (defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE))
                {
                    // a short march through the shadow map in the near air, weighted by the fog's own density, jittered per
                    // pixel; what it finds replaces the sun's share of the near part of the ray
                    int n = (int)_FogShaftSteps.x; float L = min(dist, _FogParams2.w);
                    float j = InterleavedGradientNoise(input.positionCS.xy, 0);
                    float acc = 0, wsum = 0;
                    for (int s = 0; s < n; s++)
                    {
                        float t = (s + j) / n * L; float3 p = cam + dir * t;
                        float w = exp(-k * (p.y - _FogParams.z));
                        acc += MainLightRealtimeShadow(TransformWorldToShadowCoord(p)) * w; wsum += w;
                    }
                    float vis = acc / max(wsum, 1e-5);
                    // the near part's share of the light the whole ray scatters
                    float odNear = od * saturate(L / max(dist, 1e-3));
                    float share = saturate((1.0 - exp(-odNear * (1.0 + _FogParams2.y))) / max(1.0 - T, 1e-4));
                    sunVis = lerp(1.0, vis, share * saturate(_FogParams2.z));
                    sunVis *= lerp(1.0, 1.0 + 0.6 * (vis - 0.5), share * saturate(_FogParams2.z - 1.0));     // over 1: the rays a little harder
                }
            #endif
                float c = dot(dir, _FogSunDir.xyz);
                half3 inscatter = _FogAlbedo.rgb * (_FogSky.rgb + _FogSun.rgb * Phase(_FogParams2.x, c) * sunVis);
                float scatterShare = 1.0 / (1.0 + _FogParams2.y);      // what of the extinction is scattering, not absorption
                inscatter *= scatterShare;
                // (the photographed sky already holds the air's light: over it the fog may only add - the glow round the sun, the
                //  haze at the horizon - never darken it. The first pass drew noon's horizon navy)
                if (sky) inscatter = lerp(max(inscatter, col.rgb), col.rgb, _AirFar.w);
                col.rgb = col.rgb * T + inscatter * (1.0 - T);
                return col;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
