// EVERY CHARACTER'S SKIN (owner, Dec 2026, the documentary-look brief): URP Lit, with what skin does that stone does not -
// light let in and given back red past the turning line, an oily second sheen, pores close up, wet eyes that hold a
// point of sky, a sheen on hair, a soft fuzz on cloth. Made from Benghazi/HeroSkin (still the hero's head's until
// CharacterLookSetup moves it); with the street's occlusion, now a contact shadow of 0.32 m (it was 0.9 m: wedges).
// Put on a character: Tools > Character look > Apply to selection (or CharacterLook at run time, for anyone spawned).
Shader "Benghazi/CharacterSkin"
{
    Properties
    {
        // Specular vs Metallic workflow
        _WorkflowMode("WorkflowMode", Float) = 1.0

        [MainTexture] _BaseMap("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor("Color", Color) = (1,1,1,1)

        _Cutoff("Alpha Cutoff", Range(0.0, 1.0)) = 0.5

        _Smoothness("Smoothness", Range(0.0, 1.0)) = 0.5
        _SmoothnessTextureChannel("Smoothness texture channel", Float) = 0

        _Metallic("Metallic", Range(0.0, 1.0)) = 0.0
        _MetallicGlossMap("Metallic", 2D) = "white" {}

        _SpecColor("Specular", Color) = (0.2, 0.2, 0.2)
        _SpecGlossMap("Specular", 2D) = "white" {}

        [ToggleOff] _SpecularHighlights("Specular Highlights", Float) = 1.0
        [ToggleOff] _EnvironmentReflections("Environment Reflections", Float) = 1.0
        [ToggleOff] _ScreenSpaceReflections("Screen Space Reflections", Float) = 1.0
        [ToggleOff] _ScreenSpaceReflectionsContributeTransparent("Screen Space Reflections Contribute Transparent", Float) = 1.0

        _BumpScale("Scale", Float) = 1.0
        _BumpMap("Normal Map", 2D) = "bump" {}

        _Parallax("Scale", Range(0.005, 0.08)) = 0.005
        _ParallaxMap("Height Map", 2D) = "black" {}

        _OcclusionStrength("Strength", Range(0.0, 1.0)) = 1.0
        _OcclusionMap("Occlusion", 2D) = "white" {}

        [HDR] _EmissionColor("Color", Color) = (0,0,0)
        _EmissionMap("Emission", 2D) = "white" {}

        _DetailMask("Detail Mask", 2D) = "white" {}
        _DetailAlbedoMapScale("Scale", Range(0.0, 2.0)) = 1.0
        _DetailAlbedoMap("Detail Albedo x2", 2D) = "linearGrey" {}
        _DetailNormalMapScale("Scale", Range(0.0, 2.0)) = 1.0
        [Normal] _DetailNormalMap("Normal Map", 2D) = "bump" {}

        // ---- the skin (Benghazi/CharacterSkin): every character's, the hero's, his squad's, the enemy's
        [Enum(Colour,0,Whole,1,Mask,2)] _SkinMaskMode("Skin is (colour test / all of it / the mask's red)", Float) = 0
        _SkinMaskMap("Skin mask (R)", 2D) = "black" {}
        _SubsurfaceColor("Subsurface colour", Color) = (0.82, 0.44, 0.32, 1)
        _SubsurfaceStrength("Subsurface strength", Range(0, 1)) = 0.26
        _SubsurfaceRadius("Subsurface reach (wrap)", Range(0.05, 1)) = 0.48
        _TransmissionStrength("Light through ears and nose", Range(0, 1)) = 0.18
        _SkinRoughnessMin("Skin roughness min", Range(0, 1)) = 0.50
        _SkinRoughnessMax("Skin roughness max", Range(0, 1)) = 0.62
        _SecondLobeWeight("Second (oily) lobe", Range(0, 1)) = 0.06
        _SecondLobeRoughness("Second lobe roughness", Range(0.05, 1)) = 0.22
        [Normal] _MicroNormalMap("Pores (micro normal)", 2D) = "bump" {}
        _MicroNormalTiling("Pores tiling", Float) = 48
        _MicroNormalStrength("Pores strength", Range(0, 2)) = 0.55
        _MicroNormalFadeStart("Pores fade start (m)", Float) = 1.2
        _MicroNormalFadeEnd("Pores fade end (m)", Float) = 4.5
        _CavityStrength("Cavity (pores darken)", Range(0, 1)) = 0.35
        _CatchlightStrength("Catchlight in wet eyes", Range(0, 4)) = 1.4
        _CatchlightSmoothness("Wet from smoothness", Range(0, 1)) = 0.78
        _HairSheen("Hair sheen", Range(0, 1)) = 0
        _HairShift("Hair sheen shift", Range(-1, 1)) = 0.12
        _ClothFuzz("Cloth fuzz", Range(0, 1)) = 0.18
        [HideInInspector] _SkyVisibility("How much sky the man sees (CharacterLook, per man)", Range(0, 1)) = 1
        [HideInInspector] _SkinDebug("Draw only what is skin (LookProbe)", Float) = 0
        // the skin of a body brought to the head it wears (CharacterHeads, per man by MaterialPropertyBlock: the forearms and the
        // fingers out of the gloves take his face's tone - one body sheet for every man, no copy per man and outfit)
        [HideInInspector] _SkinToneShift("Skin tone shift (CharacterHeads, per man)", Color) = (1, 1, 1, 1)
        // (owner, 12 Dec 2026, "fix the seam": the body's throat in the shirt's V, under the head's neck, its own shift on top -
        //  the skin mask's green, Tools/hero_throat_mask.py; per man from HeroHeads' render match, CharacterHeads)
        [HideInInspector] _NeckToneShift("Throat tone shift (CharacterHeads, per man)", Color) = (1, 1, 1, 1)
        [HideInInspector] _ThroatMask("The mask's green is the throat (HeroOutfit, the hero sheets only)", Float) = 0

        // SRP batching compatibility for Clear Coat (Not used in Lit)
        [HideInInspector] _ClearCoatMask("_ClearCoatMask", Float) = 0.0
        [HideInInspector] _ClearCoatSmoothness("_ClearCoatSmoothness", Float) = 0.0

        // Blending state
        _Surface("__surface", Float) = 0.0
        _Blend("__blend", Float) = 0.0
        _Cull("__cull", Float) = 2.0
        [ToggleUI] _AlphaClip("__clip", Float) = 0.0
        [HideInInspector] _SrcBlend("__src", Float) = 1.0
        [HideInInspector] _DstBlend("__dst", Float) = 0.0
        [HideInInspector] _SrcBlendAlpha("__srcA", Float) = 1.0
        [HideInInspector] _DstBlendAlpha("__dstA", Float) = 0.0
        [HideInInspector] _ZWrite("__zw", Float) = 1.0
        [HideInInspector] _BlendModePreserveSpecular("_BlendModePreserveSpecular", Float) = 1.0
        [HideInInspector] _AlphaToMask("__alphaToMask", Float) = 0.0
        [HideInInspector] _AddPrecomputedVelocity("_AddPrecomputedVelocity", Float) = 0.0
        [HideInInspector] _XRMotionVectorsPass("_XRMotionVectorsPass", Float) = 1.0

        [ToggleUI] _ReceiveShadows("Receive Shadows", Float) = 1.0
        // Editmode props
        _QueueOffset("Queue offset", Float) = 0.0

        // ObsoleteProperties
        [HideInInspector] _MainTex("BaseMap", 2D) = "white" {}
        [HideInInspector] _Color("Base Color", Color) = (1, 1, 1, 1)
        [HideInInspector] _GlossMapScale("Smoothness", Float) = 0.0
        [HideInInspector] _Glossiness("Smoothness", Float) = 0.0
        [HideInInspector] _GlossyReflections("EnvironmentReflections", Float) = 0.0

        [HideInInspector][NoScaleOffset]unity_Lightmaps("unity_Lightmaps", 2DArray) = "" {}
        [HideInInspector][NoScaleOffset]unity_LightmapsInd("unity_LightmapsInd", 2DArray) = "" {}
        [HideInInspector][NoScaleOffset]unity_ShadowMasks("unity_ShadowMasks", 2DArray) = "" {}
    }

    SubShader
    {
        // Universal Pipeline tag is required. If Universal render pipeline is not set in the graphics settings
        // this Subshader will fail. One can add a subshader below or fallback to Standard built-in to make this
        // material work with both Universal Render Pipeline and Builtin Unity Pipeline
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "UniversalMaterialType" = "Lit"
            "IgnoreProjector" = "True"
        }
        LOD 300

        // ------------------------------------------------------------------
        //  Forward pass. Shades all light in a single pass. GI + emission + Fog
        Pass
        {
            // Lightmode matches the ShaderPassName set in UniversalRenderPipeline.cs. SRPDefaultUnlit and passes with
            // no LightMode tag are also rendered by Universal Render Pipeline
            Name "ForwardLit"
            Tags
            {
                "LightMode" = "UniversalForward"
            }

            // -------------------------------------
            // Render State Commands
            Blend[_SrcBlend][_DstBlend], [_SrcBlendAlpha][_DstBlendAlpha]
            ZWrite[_ZWrite]
            Cull[_Cull]
            AlphaToMask[_AlphaToMask]

            HLSLPROGRAM
            #pragma target 2.0

            // -------------------------------------
            // Shader Stages
            #pragma vertex LitPassVertex
            #pragma fragment CharacterSkinFragment

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local _PARALLAXMAP
            #pragma shader_feature_local _RECEIVE_SHADOWS_OFF
            #pragma shader_feature_local _ _DETAIL_MULX2 _DETAIL_SCALED
            #pragma shader_feature_local_fragment _SURFACE_TYPE_TRANSPARENT
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local_fragment _ _ALPHAPREMULTIPLY_ON _ALPHAMODULATE_ON
            #pragma shader_feature_local_fragment _EMISSION
            #pragma shader_feature_local_fragment _METALLICSPECGLOSSMAP
            #pragma shader_feature_local_fragment _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
            #pragma shader_feature_local_fragment _OCCLUSIONMAP
            #pragma shader_feature_local_fragment _SPECULARHIGHLIGHTS_OFF
            #pragma shader_feature_local_fragment _ENVIRONMENTREFLECTIONS_OFF
            #pragma shader_feature_local_fragment _SCREENSPACEREFLECTIONS_OFF
            #pragma shader_feature_local_fragment _SPECULAR_SETUP

            // -------------------------------------
            // Universal Pipeline keywords
#if defined(UNITY_PLATFORM_META_QUEST)
            #pragma multi_compile _ META_QUEST_LIGHTUNROLL
#endif
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SCREEN_SPACE_REFLECTION
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_IRRADIANCE
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION     // (the street's occlusion is a 0.32 m contact shadow now: it draws the eye sockets and under the nose, not wedges)
            #pragma multi_compile_fragment _ _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
#if defined(UNITY_PLATFORM_META_QUEST)
            #pragma multi_compile _ META_QUEST_ORTHO_PROJ
            #pragma multi_compile _ META_QUEST_NO_SPOTLIGHTS_LIGHT_LOOP
#endif
            #include_with_pragmas "Packages/com.unity.render-pipelines.core/ShaderLibrary/FoveatedRenderingKeywords.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"


            // -------------------------------------
            // Unity defined keywords
            #pragma multi_compile _ LIGHTMAP_SHADOW_MIXING
            #pragma multi_compile _ SHADOWS_SHADOWMASK
            #pragma multi_compile _ DIRLIGHTMAP_COMBINED
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile_fragment _ LIGHTMAP_BICUBIC_SAMPLING
            #pragma multi_compile_fragment _ REFLECTION_PROBE_ROTATION
            #pragma multi_compile _ DYNAMICLIGHTMAP_ON
            #pragma multi_compile _ USE_LEGACY_LIGHTMAPS
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_fragment _ DEBUG_DISPLAY
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ProbeVolumeVariants.hlsl"

            //--------------------------------------
            // GPU Instancing
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            #include "CharacterSkinInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"

            // the light every character carries (CharacterLook sets these each frame, 0 on the set-up screen's camera, which
            // has its own lamps): a soft fill from the lens's side, sized so the shaded side of a face sits 3-4 times under
            // the lit side whatever the time of day, and the sky's edge along the head and shoulders - less of it in shade
            half4 _CharacterFill;
            half4 _CharacterRim;

            // WHAT IS SKIN, IN THE PICTURE: a mask the material names (all of it, or a texture's red), or else its colour -
            // skin lies red to orange (hue 0-36 degrees: khaki and sand are past 40), well saturated but not near black
            // (hair, a beard, a black vest) nor grey (cloth, webbing, steel)
            half DisplayMax(half3 c)
            {
            #ifndef UNITY_COLORSPACE_GAMMA
                c = LinearToSRGB(c);
            #endif
                return max(c.r, max(c.g, c.b));
            }
            half CharacterSkinMask(half3 c, float2 uv)
            {
                if (_SkinMaskMode > 1.5) return SAMPLE_TEXTURE2D(_SkinMaskMap, sampler_BaseMap, uv).r;
                if (_SkinMaskMode > 0.5) return 1;
            #ifndef UNITY_COLORSPACE_GAMMA
                c = LinearToSRGB(c);          // (the numbers below are display values: in linear light sand and khaki passed for skin)
            #endif
                half mx = max(c.r, max(c.g, c.b)), mn = min(c.r, min(c.g, c.b));
                half sat = (mx - mn) / max(mx, 0.001h);
                half hue = (c.g - c.b) / max(mx - mn, 0.001h);              // 0 red .. 1 yellow, while red is the largest
                half redMost = smoothstep(0.0h, 0.015h, c.r - max(c.g, c.b));
                half hueOk = smoothstep(-0.08h, 0.06h, hue) * (1.0h - smoothstep(0.56h, 0.68h, hue));
                half satOk = smoothstep(0.14h, 0.24h, sat) * (1.0h - smoothstep(0.9h, 0.97h, sat));
                half valOk = smoothstep(0.025h, 0.07h, mx);
                return redMost * hueOk * satOk * valOk;
            }

            // what one light does to skin, hair and cloth beyond what URP Lit has drawn
            half3 CharacterLight(Light l, half3 N, half3 V, SurfaceData s, half skin, half hair)
            {
                half ndl = dot(N, l.direction), nl = saturate(ndl), sh = l.shadowAttenuation;
                half3 radiance = l.color * l.distanceAttenuation;
                half3 sss = s.albedo * _SubsurfaceColor.rgb;
                // 1. light let in: the band just past the turning line (a pre-integrated wrap), and the red edge of a soft
                //    shadow across the face - neither ever in full shadow
                half w = _SubsurfaceRadius;
                half band = saturate((ndl + w) / (1.0h + w)) - nl;
                half edge = 4.0h * sh * (1.0h - sh) * saturate(ndl + 0.25h);
                half3 r = sss * radiance * (band * sh + edge * 0.5h) * (_SubsurfaceStrength * skin);
                // the light through the thin parts (ears, nostrils) with the light behind them
                half3 tl = normalize(l.direction + N * 0.35h);
                half back = pow(saturate(dot(V, -tl)), 4.0h);
                r += sss * radiance * back * (_TransmissionStrength * skin * 0.5h) * (0.35h + 0.65h * sh);
                // 2. skin's second, oily sheen: a tighter lobe over Lit's broad one (F0 of skin 0.028)
                half3 H = SafeNormalize(float3(l.direction) + float3(V));
                half nh = saturate(dot(N, H)), lh = saturate(dot(l.direction, H));
                half a = _SecondLobeRoughness * _SecondLobeRoughness, a2 = a * a;
                half d = nh * nh * (a2 - 1.0h) + 1.00001h;
                half spec = a2 / ((d * d) * max(0.1h, lh * lh) * (a * 4.0h + 2.0h));
                r += radiance * (spec * 0.028h * nl * sh * _SecondLobeWeight * skin * s.occlusion);
                // 3. hair: a band of sheen across the strands (Kajiya-Kay, the strands taken to run down the head)
                half3 T = normalize(half3(0.0h, 1.0h, 0.0h) - N * N.y + N * _HairShift + half3(0.0h, 0.0001h, 0.0h));
                half th = dot(T, H), sinTH = sqrt(saturate(1.0h - th * th));
                half kk = pow(sinTH, 90.0h) * 0.6h + pow(sinTH, 14.0h) * 0.12h;
                r += radiance * (s.albedo * 2.0h + 0.04h) * (kk * nl * sh * hair * _HairSheen);
                return r;
            }

            void CharacterSkinFragment(
                Varyings input
                , out half4 outColor : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            #if defined(_PARALLAXMAP)
            #if defined(REQUIRES_TANGENT_SPACE_VIEW_DIR_INTERPOLATOR)
                half3 viewDirTS = input.viewDirTS;
            #else
                half3 viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half3 viewDirTS = GetViewDirectionTangentSpace(input.tangentWS, input.normalWS, viewDirWS);
            #endif
                ApplyPerPixelDisplacement(viewDirTS, input.uv);
            #endif
                SurfaceData surfaceData;
                InitializeStandardLitSurfaceData(input.uv, surfaceData);
            #ifdef LOD_FADE_CROSSFADE
                LODFadeCrossFade(input.positionCS);
            #endif
                half skin = CharacterSkinMask(surfaceData.albedo, input.uv);
                surfaceData.albedo = lerp(surfaceData.albedo, saturate(surfaceData.albedo * _SkinToneShift.rgb), skin);
                if (_SkinMaskMode > 1.5 && _ThroatMask > 0.5)
                {
                    half throat = SAMPLE_TEXTURE2D(_SkinMaskMap, sampler_BaseMap, input.uv).g;
                    surfaceData.albedo = lerp(surfaceData.albedo, saturate(surfaceData.albedo * _NeckToneShift.rgb), throat);
                }
                half hair =(1.0h - skin) * (1.0h - smoothstep(0.03h, 0.10h, DisplayMax(surfaceData.albedo)));
                // (LookProbe: what is skin, white, unlit - a mask or a shemagh is told from a face by its texture, not by the light on it)
                if (_SkinDebug > 0.5h)
                {
                    outColor = half4(skin, skin, skin, 1.0h);
            #ifdef _WRITE_RENDERING_LAYERS
                    outRenderingLayers = EncodeMeshRenderingLayer();
            #endif
                    return;
                }
                // skin is never as dull as chalk nor as glossy as wet paint (roughness 0.38-0.58)
                surfaceData.smoothness = lerp(surfaceData.smoothness, clamp(surfaceData.smoothness, 1.0h - _SkinRoughnessMax, 1.0h - _SkinRoughnessMin), skin);
                half wet = smoothstep(_CatchlightSmoothness, min(1.0h, _CatchlightSmoothness + 0.12h), surfaceData.smoothness) * (1.0h - skin);
                // pores, close up only (they shimmer far off), and the dark in them
                float dist = distance(GetCameraPositionWS(), input.positionWS);
                half near = saturate((_MicroNormalFadeEnd - dist) / max(_MicroNormalFadeEnd - _MicroNormalFadeStart, 0.01h));
                half3 micro = UnpackNormalScale(SAMPLE_TEXTURE2D(_MicroNormalMap, sampler_MicroNormalMap, input.uv * _MicroNormalTiling), _MicroNormalStrength * near * skin);
            #if defined(_NORMALMAP) || defined(_DETAIL)
                surfaceData.normalTS = normalize(half3(surfaceData.normalTS.xy + micro.xy, surfaceData.normalTS.z * micro.z));
            #endif
                surfaceData.occlusion *= 1.0h - saturate((1.0h - micro.z) * 6.0h) * _CavityStrength;
                // the sky he can see (CharacterLook casts a fan of rays up from over his head every half second): in an alley or
                // under an arcade the sky's light, its reflection, the fill and the rim are taken down; the sun's light is not
                // (its shadow does that) - a light probe that follows all five times of day, with nothing baked
                surfaceData.occlusion *= _SkyVisibility;

                InputData inputData;
                InitializeInputData(input, surfaceData.normalTS, inputData);
                SETUP_DEBUG_TEXTURE_DATA(inputData, UNDO_TRANSFORM_TEX(input.uv, _BaseMap));
            #if defined(_DBUFFER)
                ApplyDecalToSurfaceData(input.positionCS, surfaceData, inputData);
            #endif
                InitializeBakedGIData(input, inputData);
                half4 color = UniversalFragmentPBR(inputData, surfaceData);

                half3 N = inputData.normalWS, V = inputData.viewDirectionWS;
                half4 shadowMask = CalculateShadowMask(inputData);
                Light mainLight = GetMainLight(inputData.shadowCoord, inputData.positionWS, shadowMask);
                half3 add = CharacterLight(mainLight, N, V, surfaceData, skin, hair);
            #if defined(_ADDITIONAL_LIGHTS)
                uint pixelLightCount = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(pixelLightCount)
                    add += CharacterLight(GetAdditionalLight(lightIndex, inputData.positionWS, shadowMask), N, V, surfaceData, skin, hair);
                LIGHT_LOOP_END
            #endif
                // a point of sky in a wet eye: the bright sky above and beside the lens, as a window is in a portrait
                half3 skyUp = max(SampleSH(half3(0.0h, 1.0h, 0.0h)), half3(0.0h, 0.0h, 0.0h));
                float3 camUp = UNITY_MATRIX_V[1].xyz, camRight = UNITY_MATRIX_V[0].xyz;
                half3 Lc = normalize(float3(V) + camUp * 0.45 + camRight * 0.25);
                half cl = pow(saturate(dot(reflect(-V, N), Lc)), 64.0h);
                add += (skyUp * 2.5h + mainLight.color * 0.15h) * (cl * wet * _CatchlightStrength * surfaceData.occlusion);
                // cloth: the soft fuzz at its edges, from the sky and the sun
                half nv = saturate(dot(N, V));
                half fuzz = pow(1.0h - nv, 4.0h) * _ClothFuzz * (1.0h - skin) * (1.0h - wet) * (1.0h - hair);
                add += surfaceData.albedo * (SampleSH(N) + mainLight.color * saturate(dot(N, mainLight.direction) + 0.3h) * mainLight.shadowAttenuation * 0.5h) * (fuzz * 0.6h * surfaceData.occlusion);

                // the fill and the sky's rim
                half3 fillDir = normalize(float3(V) + float3(0.0, 0.35, 0.0));
                add += surfaceData.albedo * _CharacterFill.rgb * (saturate(dot(N, fillDir) * 0.75h + 0.25h) * surfaceData.occlusion);
                half rimW = pow(1.0h - nv, 3.0h) * saturate(N.y * 0.6h + 0.4h) * lerp(0.4h, 1.0h, mainLight.shadowAttenuation);
                add += _CharacterRim.rgb * (surfaceData.albedo + 0.04h) * (rimW * surfaceData.occlusion);
                color.rgb += add;
                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                color.a = OutputAlpha(color.a, IsSurfaceTypeTransparent());
                outColor = color;
            #ifdef _WRITE_RENDERING_LAYERS
                outRenderingLayers = EncodeMeshRenderingLayer();
            #endif
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags
            {
                "LightMode" = "ShadowCaster"
            }

            // -------------------------------------
            // Render State Commands
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull[_Cull]

            HLSLPROGRAM
            #pragma target 2.0

            // -------------------------------------
            // Shader Stages
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local_fragment _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A

            //--------------------------------------
            // GPU Instancing
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            // -------------------------------------
            // Universal Pipeline keywords

            // -------------------------------------
            // Unity defined keywords
            #pragma multi_compile _ LOD_FADE_CROSSFADE

            // This is used during shadow map generation to differentiate between directional and punctual light shadows, as they use different formulas to apply Normal Bias
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            // -------------------------------------
            // Includes
            #include "CharacterSkinInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            // Lightmode matches the ShaderPassName set in UniversalRenderPipeline.cs. SRPDefaultUnlit and passes with
            // no LightMode tag are also rendered by Universal Render Pipeline
            Name "GBuffer"
            Tags
            {
                "LightMode" = "UniversalGBuffer"
            }

            // -------------------------------------
            // Render State Commands
            ZWrite[_ZWrite]
            ZTest LEqual
            Cull[_Cull]

            HLSLPROGRAM
            #pragma target 4.5

            // Deferred Rendering Path does not support the OpenGL-based graphics API:
            // Desktop OpenGL, OpenGL ES 3.0, WebGL 2.0.
            #pragma exclude_renderers gles3 glcore

            // -------------------------------------
            // Shader Stages
            #pragma vertex LitGBufferPassVertex
            #pragma fragment LitGBufferPassFragment

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            //#pragma shader_feature_local_fragment _ALPHAPREMULTIPLY_ON
            #pragma shader_feature_local_fragment _EMISSION
            #pragma shader_feature_local_fragment _METALLICSPECGLOSSMAP
            #pragma shader_feature_local_fragment _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
            #pragma shader_feature_local_fragment _OCCLUSIONMAP
            #pragma shader_feature_local _PARALLAXMAP
            #pragma shader_feature_local _ _DETAIL_MULX2 _DETAIL_SCALED

            #pragma shader_feature_local_fragment _SPECULARHIGHLIGHTS_OFF
            #pragma shader_feature_local_fragment _ENVIRONMENTREFLECTIONS_OFF
            #pragma shader_feature_local_fragment _SCREENSPACEREFLECTIONS_OFF
            #pragma shader_feature_local_fragment _SPECULAR_SETUP
            #pragma shader_feature_local _RECEIVE_SHADOWS_OFF

            // -------------------------------------
            // Universal Pipeline keywords
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            //#pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            //#pragma multi_compile _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _SCREEN_SPACE_REFLECTION
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3
            #pragma multi_compile_fragment _ _RENDER_PASS_ENABLED
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #include_with_pragmas "Packages/com.unity.render-pipelines.core/ShaderLibrary/FoveatedRenderingKeywords.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"

            // -------------------------------------
            // Unity defined keywords
            #pragma multi_compile _ LIGHTMAP_SHADOW_MIXING
            #pragma multi_compile _ SHADOWS_SHADOWMASK
            #pragma multi_compile _ DIRLIGHTMAP_COMBINED
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile_fragment _ LIGHTMAP_BICUBIC_SAMPLING
            #pragma multi_compile_fragment _ REFLECTION_PROBE_ROTATION
            #pragma multi_compile _ DYNAMICLIGHTMAP_ON
            #pragma multi_compile _ USE_LEGACY_LIGHTMAPS
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_IRRADIANCE
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ProbeVolumeVariants.hlsl"

            //--------------------------------------
            // GPU Instancing
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            // -------------------------------------
            // Includes
            #include "CharacterSkinInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitGBufferPass.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/GBufferOutputFormat.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags
            {
                "LightMode" = "DepthOnly"
            }

            // -------------------------------------
            // Render State Commands
            ZWrite On
            ColorMask R
            Cull[_Cull]

            HLSLPROGRAM
            #pragma target 2.0

            // -------------------------------------
            // Shader Stages
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local _PARALLAXMAP
            #pragma shader_feature_local_fragment _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A

            // -------------------------------------
            // Unity defined keywords
            #pragma multi_compile _ LOD_FADE_CROSSFADE

            //--------------------------------------
            // GPU Instancing
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            // -------------------------------------
            // Includes
            #include "CharacterSkinInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            ENDHLSL
        }

        // This pass is used when drawing to a _CameraNormalsTexture texture
        Pass
        {
            Name "DepthNormals"
            Tags
            {
                "LightMode" = "DepthNormals"
            }

            // -------------------------------------
            // Render State Commands
            ZWrite On
            Cull[_Cull]

            HLSLPROGRAM
            #pragma target 2.0

            // -------------------------------------
            // Shader Stages
            #pragma vertex DepthNormalsVertex
            #pragma fragment DepthNormalsFragment

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local _PARALLAXMAP
            #pragma shader_feature_local _ _DETAIL_MULX2 _DETAIL_SCALED
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local_fragment _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
            #pragma shader_feature_local_fragment _METALLICSPECGLOSSMAP
            #pragma shader_feature_local_fragment _SCREENSPACEREFLECTIONS_OFF
            #pragma shader_feature_local_fragment _SCREENSPACEREFLECTIONSCONTRIBUTETRANSPARENT_OFF

            // -------------------------------------
            // Unity defined keywords
            #pragma multi_compile _ LOD_FADE_CROSSFADE

            // -------------------------------------
            // Universal Pipeline keywords
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile _ _WRITE_SMOOTHNESS
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT

            //--------------------------------------
            // GPU Instancing
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            // -------------------------------------
            // Includes
            #include "CharacterSkinInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitDepthNormalsPass.hlsl"
            ENDHLSL
        }

        // This pass it not used during regular rendering, only for lightmap baking.
        Pass
        {
            Name "Meta"
            Tags
            {
                "LightMode" = "Meta"
            }

            // -------------------------------------
            // Render State Commands
            Cull Off

            HLSLPROGRAM
            #pragma target 2.0

            // -------------------------------------
            // Shader Stages
            #pragma vertex UniversalVertexMeta
            #pragma fragment UniversalFragmentMetaLit

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local_fragment _SPECULAR_SETUP
            #pragma shader_feature_local_fragment _EMISSION
            #pragma shader_feature_local_fragment _METALLICSPECGLOSSMAP
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local_fragment _ _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
            #pragma shader_feature_local _ _DETAIL_MULX2 _DETAIL_SCALED
            #pragma shader_feature_local_fragment _SPECGLOSSMAP
            #pragma shader_feature EDITOR_VISUALIZATION

            // -------------------------------------
            // Includes
            #include "CharacterSkinInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitMetaPass.hlsl"

            ENDHLSL
        }

        Pass
        {
            Name "Universal2D"
            Tags
            {
                "LightMode" = "Universal2D"
            }

            // -------------------------------------
            // Render State Commands
            Blend[_SrcBlend][_DstBlend]
            ZWrite[_ZWrite]
            Cull[_Cull]

            HLSLPROGRAM
            #pragma target 2.0

            // -------------------------------------
            // Shader Stages
            #pragma vertex vert
            #pragma fragment frag

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local_fragment _ALPHAPREMULTIPLY_ON

            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            // -------------------------------------
            // Includes
            #include "CharacterSkinInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/Utils/Universal2D.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "MotionVectors"
            Tags { "LightMode" = "MotionVectors" }
            ColorMask RG

            HLSLPROGRAM
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma shader_feature_local_vertex _ADD_PRECOMPUTED_VELOCITY

            #include "CharacterSkinInput.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ObjectMotionVectors.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "XRMotionVectors"
            Tags { "LightMode" = "XRMotionVectors" }
            ColorMask RGBA

            // Stencil write for obj motion pixels
            Stencil
            {
                WriteMask 1
                Ref 1
                Comp Always
                Pass Replace
            }

            HLSLPROGRAM
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile _ APPLICATION_SPACE_WARP_MOTION_TRANSPARENT
            #pragma shader_feature_local_vertex _ADD_PRECOMPUTED_VELOCITY
            #define APPLICATION_SPACE_WARP_MOTION 1

            #include "CharacterSkinInput.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ObjectMotionVectors.hlsl"
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
