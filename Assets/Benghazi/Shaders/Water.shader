// Mediterranean sea for the Corniche: two scrolling normal maps for the waves, sky reflection with
// fresnel, sun glitter, colour by real depth (turquoise in the shallows, deep blue further out),
// foam where the water meets the rocks and the sea wall, soft edge, fog. URP forward, transparent.
Shader "Benghazi/Water"
{
    Properties
    {
        _ShallowColor ("Shallow", Color) = (0.16, 0.62, 0.62, 1)
        _DeepColor ("Deep", Color) = (0.02, 0.17, 0.28, 1)
        _DepthFade ("Depth to deep (m)", Float) = 6
        [Normal][NoScaleOffset] _WaveNormal ("Wave normals", 2D) = "bump" {}
        _WaveScale ("Wave size (m)", Float) = 9
        _WaveStrength ("Wave strength", Range(0, 2)) = 0.7
        _WaveSpeed ("Wave speed", Float) = 0.35
        _FoamColor ("Foam", Color) = (0.95, 0.97, 0.97, 1)
        _FoamDistance ("Foam width (m)", Float) = 0.9
        _Glitter ("Sun glitter", Float) = 5
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Water"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_WaveNormal); SAMPLER(sampler_WaveNormal);
            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor, _DeepColor, _FoamColor;
                float _DepthFade, _WaveScale, _WaveStrength, _WaveSpeed, _FoamDistance, _Glitter;
            CBUFFER_END
            // A man in the water (set by PlayerController): xyz where he is, w how far in he is (0 none .. 1 swimming).
            // The depth buffer sees his body just under the surface and would call it a sand bar - turquoise and
            // ringed with foam. Round him the water keeps its open-sea colour, with only a little wash of foam,
            // and stays clear enough to see him through it.
            float4 _Swimmer;

            struct Attributes { float4 positionOS : POSITION; float4 color : COLOR; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 screenPos : TEXCOORD1;
                float fogFactor : TEXCOORD2;
                float lift : TEXCOORD3;          // how much of the swell lifts the surface here (SeaSurf: 0 under the town)
            };

            // The swell: four long, gentle waves rolling in from the open sea (crests 0.25-0.45 m, 4-18 m long, deep-water
            // speeds), the same four as SeaWaves.cs, which rocks the boats on them. x: the height, yz: the slope.
            float3 Swell(float2 xz, float t)
            {
                const float2 dirs[4] = { float2(-0.86, 0.52), float2(-0.51, 0.86), float2(-0.98, 0.20), float2(-0.02, 1.0) };
                const float4 lw[4] = { float4(18.0, 0.21, 0, 0), float4(11.5, 0.12, 1.3, 0), float4(7.0, 0.065, 2.9, 0), float4(4.3, 0.032, 4.1, 0) };
                float3 r = 0;
                [unroll] for (int i = 0; i < 4; i++)
                {
                    float k = 6.2831853 / lw[i].x, w = sqrt(9.81 * k);
                    float ph = k * dot(dirs[i], xz) - w * t + lw[i].z;
                    // a little peaked (sharper crests, flatter troughs), as real swell is
                    float s = sin(ph), c = cos(ph), pk = 1 + 0.35 * s;
                    r.x += lw[i].y * s * pk;
                    r.yz += lw[i].y * k * c * (1 + 0.7 * s) * dirs[i];
                }
                return r;
            }

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                // the surface rides the swell (SeaSurf.cs cut the sea into a lattice and set the red channel)
                o.lift = v.color.r;
                o.positionWS.y += Swell(o.positionWS.xz, _Time.y).x * o.lift;
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.screenPos = ComputeScreenPos(o.positionCS);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }


            half3 Waves(float2 xz, float t)
            {
                // two layers moving in different directions, a third, larger swell
                float2 uv1 = xz / _WaveScale + float2(0.11, 0.07) * t;
                float2 uv2 = xz / (_WaveScale * 0.63) + float2(-0.06, 0.13) * t;
                float2 uv3 = xz / (_WaveScale * 3.7) + float2(0.03, -0.02) * t;
                half3 a = UnpackNormal(SAMPLE_TEXTURE2D(_WaveNormal, sampler_WaveNormal, uv1));
                half3 b = UnpackNormal(SAMPLE_TEXTURE2D(_WaveNormal, sampler_WaveNormal, uv2));
                half3 c = UnpackNormal(SAMPLE_TEXTURE2D(_WaveNormal, sampler_WaveNormal, uv3));
                half2 d = (a.xy + b.xy) * _WaveStrength + c.xy * (_WaveStrength * 0.8);
                return normalize(half3(d.x, 1.0, d.y));
            }

            half4 frag(Varyings i) : SV_Target
            {
                float t = _Time.y * _WaveSpeed;
                half3 n = Waves(i.positionWS.xz, t);
                // the swell tilts the ripples with it; seen from a low eye its slopes make the long bands of light and dark
                float3 sw = Swell(i.positionWS.xz, _Time.y);
                n = normalize(n + half3(-sw.y, 0, -sw.z) * 1.15);
                half3 v = GetWorldSpaceNormalizeViewDir(i.positionWS);

                // how deep the water is here, from the depth buffer (sea floor / rocks / wall below)
                float2 suv = i.screenPos.xy / i.screenPos.w;
                float sceneZ = LinearEyeDepth(SampleSceneDepth(suv), _ZBufferParams);
                float depth = max(0, sceneZ - i.screenPos.w);

                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half shadow = lerp(0.55, 1.0, sun.shadowAttenuation);

                // body colour: shallow turquoise -> deep blue, lit by sun and sky
                half nearMan = saturate(1 - distance(i.positionWS.xz, _Swimmer.xz) / 3.2) * _Swimmer.w;
                nearMan *= nearMan * (3 - 2 * nearMan);
                // (owner, 8 Dec 2026: a white block in the sea in front of him, in his own shape.) What the depth buffer
                // has just under the surface round him is his body, not the sea bed: there the water is as deep as the
                // open sea for its colour and its foam - only its see-through keeps the true depth, so he shows through
                float depthW = lerp(depth, max(depth, 8.0), nearMan);
                half deep = saturate(depthW / _DepthFade);
                half3 body = lerp(_ShallowColor.rgb, _DeepColor.rgb, deep * deep * (3 - 2 * deep));
                half3 ambient = SampleSH(half3(0, 1, 0));
                body *= ambient * 0.9 + sun.color * saturate(sun.direction.y) * 0.55 * shadow;
                // light comes through the thin tops of the crests: a touch of green-turquoise on them, darker troughs
                body *= 1 + saturate(sw.x * 6) * 0.35 - saturate(-sw.x * 6) * 0.12;

                // sky reflection with fresnel
                half fres = 0.02 + 0.98 * pow(1 - saturate(dot(n, v)), 5);
                half3 refl = GlossyEnvironmentReflection(reflect(-v, n), 0.06, 1);
                half3 col = lerp(body, refl, saturate(fres * 1.1));

                // sun glitter
                half3 h = normalize(sun.direction + v);
                half spec = pow(saturate(dot(n, h)), 700) * _Glitter + pow(saturate(dot(n, h)), 90) * 0.25;
                col += sun.color * spec * shadow;

                // foam at the shore and round the rocks, broken up by the waves
                // the wash runs up and back (the foam line breathes with a ~7 s period) and small breakers roll in:
                // bands of foam that move from deeper water towards the beach and die in the last metre and a half
                float surge = 0.8 + 0.3 * sin(_Time.y * 0.9) + 0.12 * sin(_Time.y * 2.3 + 1.7);
                // (the line at most 0.4 m deep, and lace, not a sheet: over the whole swash zone of this flat beach it was
                // solid white - the owner's "snow" in front of the camera on the sand)
                half foamLine = 1 - saturate(depthW / (min(_FoamDistance, 0.4) * surge));
                half breakup = saturate((n.x + n.z) * 3 + 0.55);
                half foam = saturate(foamLine * 1.4 - (1 - breakup) * 1.25);
                float roll = sin(depthW * 4.6 + _Time.y * 1.45 + sw.x * 9);
                // (the breakers' band was 1.6 m deep and the crests' 3 m: on this gentle beach that is tens of metres of
                // white seen low along the sand, read as snow and ice in the owner's picture - now a metre and 1.6 m)
                half breaker = smoothstep(0.70, 0.97, roll) * saturate(1 - depthW / 1.0) * saturate(depthW * 6) * saturate(breakup * 1.3);
                foam = max(foam, breaker * 0.6);
                // the swell breaking: as a crest comes into the last three metres of depth it tumbles white, and the
                // highest crests out at sea show a fleck of white cap
                half shoal = saturate(1 - depthW / 1.6) * saturate(depthW * 3) * i.lift;
                half crestFoam = smoothstep(0.14, 0.32, sw.x) * shoal * saturate(breakup * 1.4);
                half whiteCap = smoothstep(0.30, 0.44, sw.x) * saturate(breakup * 2 - 0.9) * 0.45 * i.lift;
                foam = max(foam, max(crestFoam * 0.85, whiteCap));
                foam *= 1 - nearMan * 0.9;                                    // a wash round him, not a white ring
                col = lerp(col, _FoamColor.rgb * (ambient * 0.85 + sun.color * 0.5 * shadow), foam * 0.85);

                // see-through in the shallows, solid further out
                half alpha = saturate(lerp(0.55, 1.0, deep) + fres * 0.4 + foam);
                alpha = lerp(alpha, saturate(0.62 + fres * 0.3), nearMan);           // he shows through the water he is in (dark sea over him, not foam)
                alpha *= saturate(depth * 2.5);                                     // (a film of water over the sand: the wet sand shows, not a turquoise sheet)
                col = MixFog(col, i.fogFactor);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
