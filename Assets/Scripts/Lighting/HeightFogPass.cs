using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

// The height fog's one full-screen pass (shader: Resources/Lighting/HeightFog), put into the game camera's frame by
// TimeOfDaySystem from RenderPipelineManager.beginCameraRendering - no renderer asset is edited, and the menu's preview
// cameras, the gun's overlay camera and the probes' cameras never get it. Render Graph only (URP 17): the camera's
// colour is read, the fogged picture written to a new texture of the same kind, and that becomes the camera's colour.
// After the transparent things (the depth texture is copied after them in this project: URP_Renderer m_CopyDepthMode 1),
// before the post-processing - so the exposure, the tonemapping and the grade see the fog as part of the scene.
public class HeightFogPass : ScriptableRenderPass
{
    readonly Material mat;
    class PassData { public TextureHandle src; public Material mat; }

    public HeightFogPass(Material m)
    {
        mat = m;
        renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
        ConfigureInput(ScriptableRenderPassInput.Depth);
        requiresIntermediateTexture = true;
        profilingSampler = new ProfilingSampler("Height fog");
    }

    public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
    {
        if (!mat) return;
        var res = frameData.Get<UniversalResourceData>();
        if (res.isActiveTargetBackBuffer) return;
        var src = res.activeColorTexture;
        var desc = renderGraph.GetTextureDesc(src);
        desc.name = "_HeightFogColor"; desc.clearBuffer = false;
        var dst = renderGraph.CreateTexture(desc);
        using (var builder = renderGraph.AddRasterRenderPass<PassData>("Height fog", out var pd, profilingSampler))
        {
            pd.src = src; pd.mat = mat;
            builder.UseTexture(src, AccessFlags.Read);
            if (res.cameraDepthTexture.IsValid()) builder.UseTexture(res.cameraDepthTexture, AccessFlags.Read);
            builder.SetRenderAttachment(dst, 0, AccessFlags.Write);
            builder.UseAllGlobalTextures(true);          // the depth texture and the sun's shadow map, bound globally by URP
            builder.AllowPassCulling(false);
            builder.SetRenderFunc((PassData d, RasterGraphContext ctx) => Blitter.BlitTexture(ctx.cmd, d.src, new Vector4(1, 1, 0, 0), d.mat, 0));
        }
        res.cameraColor = dst;
    }
}
