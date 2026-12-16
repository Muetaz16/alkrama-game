#ifndef BENGHAZI_CITYSTONE_INCLUDED
#define BENGHAZI_CITYSTONE_INCLUDED

half3 StoneRatio(float2 uv, half3 invMean) { return SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).rgb * invMean; }

void CityStoneFragment(
    Varyings input
    , bool front : SV_IsFrontFace
    , out half4 outColor : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
#ifdef LOD_FADE_CROSSFADE
    LODFadeCrossFade(input.positionCS);
#endif
    float3 p = input.positionWS; half3 n = normalize(input.normalWS); if (!front) n = -n;      // (a two-sided slab seen from behind)
    float s = _BaseMap_ST.x; half amount = saturate(_Parallax * 12.5h);

    half3 w = abs(n); w = w * w; w = w * w; w /= (w.x + w.y + w.z);
    float2 ux = p.zy * s, uy = p.xz * s, uz = p.xy * s;
    half3 invMean = 1.0h / max(SAMPLE_TEXTURE2D_LOD(_BaseMap, sampler_BaseMap, float2(0.5, 0.5), 11).rgb, 0.02h);
    half3 tx = StoneRatio(ux, invMean) * w.x + StoneRatio(uy, invMean) * w.y + StoneRatio(uz, invMean) * w.z;
    // the same scan over seven times the distance: no two slabs alike, and no repeat to see down a long wall
    float2 um = (w.y > 0.5h ? p.xz : (w.x > w.z ? p.zy : p.xy)) * s * 0.137 + 0.37;
    half big = dot(StoneRatio(um, invMean), half3(0.299h, 0.587h, 0.114h));
    half3 alb = _BaseColor.rgb * tx * lerp(1.0h, big, 0.55h);

    // rain marks: the scan drawn out down the wall; dust: on what faces up, caught in the hollows
    half wall = saturate(1.0h - abs(n.y) * 1.6h);
    half run = dot(StoneRatio(float2((w.x > w.z ? p.z : p.x) * s * 0.9, p.y * s * 0.07), invMean), half3(0.333h, 0.333h, 0.333h));
    alb *= lerp(1.0h, saturate(0.35h + 0.65h * run * run), amount * wall * 0.8h);
    half dust = saturate(n.y * 1.5h - 0.45h) * saturate(1.25h - 0.6h * dot(tx, half3(0.333h, 0.333h, 0.333h))) * amount;
    alb = lerp(alb, half3(0.36h, 0.285h, 0.2h), dust * 0.6h);
    alb *= lerp(1.0h, lerp(0.62h, 1.0h, saturate(p.y * 1.4)), amount * wall);      // splashed and scuffed along its foot

    // the scan's relief, from the three sides (whiteout blend)
    half3 bx = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, ux), _BumpScale);
    half3 by = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uy), _BumpScale);
    half3 bz = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uz), _BumpScale);
    half3 nw = normalize(half3(0, bx.y, bx.x) * w.x + half3(by.x, 0, by.y) * w.y + half3(bz.x, bz.y, 0) * w.z + n);

    // the scan's own occlusion (G) and smoothness (A), baked from its relief (Tools/surface_bake.py); none (white) keeps the old guess
    half4 mk = SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, ux) * w.x + SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, uy) * w.y + SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, uz) * w.z;
    half mkMean = max(SAMPLE_TEXTURE2D_LOD(_MetallicGlossMap, sampler_MetallicGlossMap, float2(0.5, 0.5), 11).a, 0.02h);

    SurfaceData surfaceData = (SurfaceData)0;
    surfaceData.albedo = clamp(alb, 0.01h, 0.82h); surfaceData.alpha = 1; surfaceData.metallic = _Metallic; surfaceData.smoothness = saturate(_Smoothness * mk.a / mkMean * saturate(0.6h + 0.4h * tx.g));
    surfaceData.normalTS = half3(0, 0, 1); surfaceData.occlusion = mk.g * saturate(0.55h + 0.45h * tx.g);

    InputData inputData;
    InitializeInputData(input, surfaceData.normalTS, inputData);
    inputData.normalWS = nw;
#if defined(_DBUFFER)
    ApplyDecalToSurfaceData(input.positionCS, surfaceData, inputData);
#endif
    InitializeBakedGIData(input, inputData);
    half4 color = UniversalFragmentPBR(inputData, surfaceData);
    color.rgb = MixFog(color.rgb, inputData.fogCoord);
    outColor = half4(color.rgb, 1);
#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}
#endif
