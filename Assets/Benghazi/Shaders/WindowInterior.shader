// Window panes with a room behind them (graphics roadmap, 15 Dec 2026). The kit's windows were a dark glossy slab
// (KitGlass) or a black backing (KitDark, a broken window): from the street every window was a hole. This is interior
// mapping: the view ray is traced, per pixel, into a box room behind the pane - side walls, back wall, floor, ceiling -
// on a grid laid along the facade (4 m bays, 3.2 m storeys, 4.5 m deep), so the room shifts with parallax as the player
// walks past, at the cost of one quad.
//   each room by its own hash: the plaster colour of a Benghazi flat (cream, pale green, pale blue, ochre), tiles on the
//   floor, a curtain drawn across part of some, soot in the burnt ones; lit only through its window - the sky ambient
//   and the sun's bounce falling off towards the back; at night a few have a weak lamp
//   glass (_Glass 1): Schlick fresnel on the reflection probe (ReflectionProbeRig: the street, not the sky), the sun's
//   highlight in the shadow map, a dusty tint and haze. _Glass 0 (a broken window): the room alone, darker.
// The facade frame comes from the pane's own normal (the kit's panes are vertical), so no tangent or UV is needed and
// the merged city meshes (CityDetail) need no change. _Rooms 0 gives back the old dark pane.
Shader "Benghazi/WindowInterior"
{
    Properties
    {
        _Glass ("Glass in the frame (0 broken)", Range(0, 1)) = 1
        _GlassTint ("Glass tint (dust)", Color) = (0.74, 0.76, 0.74, 1)
        _Haze ("Dust haze on the glass", Range(0, 0.2)) = 0.025
        _Roughness ("Glass roughness", Range(0, 1)) = 0.12
        _Rooms ("Room behind (0 = the old dark pane)", Range(0, 1)) = 1
        _RoomSize ("Room width, height, depth (m)", Vector) = (4, 3.2, 4.5, 0)
        _RoomLight ("Daylight into the rooms", Range(0, 2)) = 0.85
        _Burnt ("Share of burnt rooms", Range(0, 1)) = 0.28
        _Curtains ("Share of rooms with curtains", Range(0, 1)) = 0.45
        _Lamps ("Share of rooms lit at night", Range(0, 1)) = 0.07
        _BaseColor ("Pane colour with no room (fallback)", Color) = (0.09, 0.095, 0.1, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" "RenderType" = "Opaque" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _GlassTint, _BaseColor;
            float4 _RoomSize;
            half _Glass, _Haze, _Roughness, _Rooms, _RoomLight, _Burnt, _Curtains, _Lamps;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ProbeVolumeVariants.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float fogFactor : TEXCOORD2;
            };

            Varyings vert(Attributes v)
            {
                Varyings o; UNITY_SETUP_INSTANCE_ID(v);
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS; o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            // the rooms' paints are written as display colours
            half3 Paint(half3 c)
            {
            #ifdef UNITY_COLORSPACE_GAMMA
                return c;
            #else
                return pow(max(c, 0.0), 2.2);
            #endif
            }
            float Hash(float3 c) { c = frac(c * float3(0.1031, 0.1030, 0.0973)); c += dot(c, c.yzx + 33.33); return frac((c.x + c.y) * c.z); }

            // the room: x along the facade, y up, z into the building; ro on the pane (z = 0), rd into the room
            // the baked street at night (NightLamps): more of its rooms have a lamp, a brighter one
            float4 _StreetNight, _StreetNightWin;
            static half gLamps, gLampGain;

            half3 Room(float2 cellUV, float3 rd, float3 cell, half3 amb, half3 sunIn, half night, out float depth01)
            {
                float3 S = _RoomSize.xyz;
                float3 ro = float3(cellUV * S.xy, 0);
                float3 tP = abs((float3(rd.x > 0 ? S.x : 0, rd.y > 0 ? S.y : 0, S.z) - ro) / max(abs(rd), 1e-4));
                float t = min(tP.x, min(tP.y, tP.z));
                float3 hit = ro + rd * t;
                depth01 = saturate(hit.z / S.z);
                float h0 = Hash(cell), h1 = Hash(cell + 17.3), h2 = Hash(cell + 41.7), h3 = Hash(cell + 7.1);

                // the plaster of the walls: one of a Benghazi flat's colours, a little off each time
                static const half3 paints[5] = { half3(0.74, 0.69, 0.58), half3(0.62, 0.70, 0.62), half3(0.60, 0.67, 0.72), half3(0.76, 0.62, 0.44), half3(0.70, 0.68, 0.66) };
                half3 wall = paints[(int)(h0 * 4.999)] * (0.82 + 0.18 * h1);
                half3 albedo;
                if (t == tP.y)                                         // floor or ceiling
                {
                    if (rd.y < 0)
                    {
                        float2 tile = floor(hit.xz / 0.33);
                        half chk = fmod(abs(tile.x + tile.y), 2.0);
                        albedo = lerp(half3(0.36, 0.33, 0.30), half3(0.46, 0.43, 0.38), chk) * (0.8 + 0.2 * h2);
                        float2 g = abs(frac(hit.xz / 0.33) - 0.5);
                        albedo *= 1 - 0.25 * step(0.47, max(g.x, g.y));                  // grout
                    }
                    else albedo = half3(0.72, 0.71, 0.68);                               // the ceiling
                }
                else if (t == tP.z)                                    // the back wall: a door in some, a darker dado
                {
                    albedo = wall;
                    float dx = abs(hit.x - S.x * (0.25 + 0.5 * h3));
                    if (h2 > 0.5 && dx < 0.45 && hit.y < 2.1) albedo = half3(0.06, 0.055, 0.05);
                    else if (hit.y < 0.9) albedo *= 0.8;
                }
                else albedo = wall * (hit.y < 0.9 ? 0.8 : 1.0);          // a side wall

                // daylight only through the window: the sky's light and the sun's bounce, fading to the back of the room,
                // darker in the corners
                float3 e = min(hit, S - hit); half corner = saturate(min(min(e.x, e.y) * 2.2, 1.0)) * 0.35 + 0.65;
                half fall = lerp(1.0, 0.22, saturate(hit.z / S.z));
                half3 light = (amb + sunIn) * _RoomLight * fall * corner;
                // at night a few rooms with a weak, warm lamp under the ceiling
                if (h3 < gLamps) light += Paint(half3(1.0, 0.66, 0.36) * 0.55 * gLampGain) * night * (0.6 + 0.4 * saturate(1 - length(hit - float3(S.x * 0.5, S.y - 0.3, S.z * 0.55)) / 4.0));
                half3 c = Paint(albedo) * light;
                if (h1 < _Burnt) c *= lerp(0.18, 0.5, saturate(hit.y / S.y + h2 * 0.3));       // soot up the walls of the burnt ones
                return c;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 N = normalize(i.normalWS);
                float3 V = normalize(GetWorldSpaceViewDir(i.positionWS));
                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                Light sun = GetMainLight(shadowCoord);
                half sunLum = dot(sun.color, half3(0.2126, 0.7152, 0.0722));
                half night = 1 - saturate(sunLum * 3);
                // the room is lit by what reaches its window: the street's baked light where there is any, the open sky's elsewhere
            #if defined(PROBE_VOLUMES_L1) || defined(PROBE_VOLUMES_L2)
                half3 amb = SampleProbeVolumePixel(half3(0, 0, 0), GetAbsolutePositionWS(i.positionWS), N, V, i.positionCS.xy);
            #else
                half3 amb = SampleSH(N);
            #endif

                half3 room = _BaseColor.rgb * amb;
                if (_Rooms > 0.5 && abs(N.y) < 0.5)
                {
                    float3 T = normalize(cross(float3(0, 1, 0), N));
                    float3 rdW = -V;
                    float3 rd = float3(dot(rdW, T), rdW.y, dot(rdW, -N));
                    float2 p = float2(dot(i.positionWS, T), i.positionWS.y);
                    float2 cellF = p / _RoomSize.xy;
                    float3 cell = float3(floor(cellF), floor(dot(i.positionWS, N) * 0.5));
                    half3 sunIn = sun.color * saturate(dot(N, sun.direction)) * 0.35;          // the sun on the facade, bounced in
                    float depth01;
                    half inStreet = _StreetNight.w > 0 ? saturate((_StreetNight.w - distance(i.positionWS.xz, _StreetNight.xz)) / 6.0) : 0;
                    gLamps = lerp(_Lamps, max(_Lamps, _StreetNightWin.x), inStreet); gLampGain = lerp(1.0, _StreetNightWin.y, inStreet);
                    room = Room(frac(cellF), normalize(rd), cell, amb, sunIn, night, depth01);
                    // a curtain drawn across part of the window, just behind the glass
                    float hc = Hash(cell + 3.9);
                    if (hc < _Curtains)
                    {
                        float u = frac(cellF.x);
                        half side = hc < _Curtains * 0.5 ? step(u, 0.35 + hc) : step(0.65 - hc * 0.5, u);
                        half folds = 0.85 + 0.15 * sin(u * 90.0);
                        half3 cloth = lerp(half3(0.62, 0.58, 0.50), half3(0.45, 0.30, 0.24), Hash(cell + 9.2)) * folds;
                        room = lerp(room, Paint(cloth) * (amb + sunIn) * _RoomLight, side * 0.9);
                    }
                }
                else room = _BaseColor.rgb * amb;

                half3 col = room;
                if (_Glass > 0.5)
                {
                    half NoV = saturate(dot(N, V));
                    half F = 0.04 + 0.96 * pow(1 - NoV, 5);
                    float3 R = reflect(-V, N);
                    half3 refl = GlossyEnvironmentReflection(R, i.positionWS, _Roughness, 1, GetNormalizedScreenSpaceUV(i.positionCS));
                    float3 H = normalize(sun.direction + V);
                    half a2 = max(_Roughness * _Roughness, 0.002); a2 *= a2;
                    half NoH = saturate(dot(N, H)); half d = NoH * NoH * (a2 - 1) + 1;
                    half spec = a2 / (PI * d * d) * 0.25 * F;
                    half3 sunSpec = sun.color * sun.shadowAttenuation * sun.distanceAttenuation * spec * saturate(dot(N, sun.direction));
                    col = room * _GlassTint.rgb * (1 - F) + refl * F + sunSpec + _Haze * amb;
                }
                else col = room * 0.8;
                col = MixFog(col, i.fogFactor);
                return half4(col, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma vertex v
            #pragma fragment f
            #pragma multi_compile_instancing
            struct A { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 v(A a) : SV_POSITION { UNITY_SETUP_INSTANCE_ID(a); return TransformObjectToHClip(a.positionOS.xyz); }
            half f() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            HLSLPROGRAM
            #pragma vertex v
            #pragma fragment f
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Vr { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };
            Vr v(A a) { Vr o; UNITY_SETUP_INSTANCE_ID(a); o.positionCS = TransformObjectToHClip(a.positionOS.xyz); o.normalWS = TransformObjectToWorldNormal(a.normalOS); return o; }
            half4 f(Vr i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
            #if defined(_GBUFFER_NORMALS_OCT)
                float2 oct = PackNormalOctQuadEncode(n) * 0.5 + 0.5;
                return half4(PackFloat2To888(oct), 0);
            #else
                return half4(n, 0);
            #endif
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ColorMask 0
            HLSLPROGRAM
            #pragma vertex v
            #pragma fragment f
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 v(A a) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(a);
                float3 p = TransformObjectToWorld(a.positionOS.xyz), n = TransformObjectToWorldNormal(a.normalOS);
                float4 c = TransformWorldToHClip(ApplyShadowBias(p, n, _LightDirection));
            #if UNITY_REVERSED_Z
                c.z = min(c.z, UNITY_NEAR_CLIP_VALUE);
            #else
                c.z = max(c.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                return c;
            }
            half f() : SV_Target { return 0; }
            ENDHLSL
        }
    }
    FallBack Off
}
