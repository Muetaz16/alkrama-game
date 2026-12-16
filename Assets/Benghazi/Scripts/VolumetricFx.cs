using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The lit volumetric smoke and the fire flipbook (Round 4 VFX, Dec 2026) for the particle systems the game builds in code:
/// Atmosphere's columns over the ruins, CombatFx's blasts and CarFire. The shader is Benghazi/VolumetricSmoke (6-way lit
/// flipbooks rendered from real volumes in Blender; see the shader). Everything comes from Resources/VFX; if anything is
/// missing or the shader cannot run, <see cref="Ready"/> is false and the callers keep their old sprite smoke.
/// </summary>
public static class VolumetricFx
{
    static Material smokeBase, fireBase; static bool tried;
    // the streams the shader reads: TEXCOORD0 = this frame's uv, the next frame's uv; TEXCOORD1 = blend, ember, thickness bias
    static readonly System.Collections.Generic.List<ParticleSystemVertexStream> Streams = new()
    {
        ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV,
        ParticleSystemVertexStream.UV2, ParticleSystemVertexStream.AnimBlend, ParticleSystemVertexStream.Custom1XY,
    };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { tried = false; smokeBase = fireBase = null; }

    public static bool Ready
    {
        get
        {
            if (tried) return smokeBase;
            tried = true;
            if (System.Environment.CommandLine.Contains("-oldsmoke")) return false;
            var m = Resources.Load<Material>("VFX/VolumetricSmoke");
            var lt = Resources.Load<Texture2D>("VFX/smoke_billow_8x8_lightmap");
            var bt = Resources.Load<Texture2D>("VFX/smoke_billow_8x8_albedo_alpha");
            var ft = Resources.Load<Texture2D>("VFX/fire_explosion_8x8");
            if (!m || !m.shader || !m.shader.isSupported || !lt || !bt || !ft) return false;
            smokeBase = new Material(m) { name = "VFX smoke" };
            smokeBase.SetTexture("_LightTex", lt); smokeBase.SetTexture("_BackTex", bt); smokeBase.SetTexture("_FireTex", ft);
            smokeBase.SetFloat("_IsFire", 0f);
            fireBase = new Material(smokeBase) { name = "VFX fire" }; fireBase.SetFloat("_IsFire", 1f);
            return true;
        }
    }

    /// <summary>A smoke material of its own (each system has its own ember and density).</summary>
    public static Material Smoke(Color tint, float ember, float density = 1f, float softFade = 1.6f)
    {
        var m = new Material(smokeBase);
        m.SetColor("_Tint", tint); m.SetFloat("_EmberStrength", ember); m.SetFloat("_Density", density); m.SetFloat("_SoftFade", softFade);
        return m;
    }
    public static Material Fire(float intensity, float cover = 0.35f, float softFade = 0.8f)
    {
        var m = new Material(fireBase);
        m.SetFloat("_FireIntensity", intensity); m.SetFloat("_FireCover", cover); m.SetFloat("_SoftFade", softFade);
        return m;
    }

    /// <summary>Turns a particle system into a flipbook one: the 8 x 8 frames played once over each particle's life (each
    /// a little faster or slower), the frames blended, the ember from <paramref name="ember"/> over the life (null: none),
    /// a thickness bias in [bias0, bias1], random rotation and mirroring, and the given material.</summary>
    public static void Setup(ParticleSystem ps, Material m, AnimationCurve ember, float bias0 = -0.4f, float bias1 = 0.4f, float maxScreen = 1.2f, float frameEnd = 1f, float frameStart = 0f)
    {
        var ts = ps.textureSheetAnimation; ts.enabled = true; ts.mode = ParticleSystemAnimationMode.Grid;
        ts.numTilesX = 8; ts.numTilesY = 8; ts.animation = ParticleSystemAnimationType.WholeSheet; ts.cycleCount = 1;
        ts.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, frameStart, 1, Mathf.Lerp(frameStart, frameEnd, 0.82f)), AnimationCurve.Linear(0, frameStart + 0.06f, 1, frameEnd * 0.995f));
        ts.startFrame = 0;
        var cd = ps.customData; cd.enabled = true; cd.SetMode(ParticleSystemCustomData.Custom1, ParticleSystemCustomDataMode.Vector);
        cd.SetVectorComponentCount(ParticleSystemCustomData.Custom1, 2);
        cd.SetVector(ParticleSystemCustomData.Custom1, 0, ember != null ? new ParticleSystem.MinMaxCurve(1f, ember) : new ParticleSystem.MinMaxCurve(0f));
        cd.SetVector(ParticleSystemCustomData.Custom1, 1, new ParticleSystem.MinMaxCurve(bias0, bias1));
        var main = ps.main; main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = m; r.SetActiveVertexStreams(Streams);
        r.renderMode = ParticleSystemRenderMode.Billboard; r.flip = new Vector3(0.5f, 0.5f, 0f);
        r.maxParticleSize = maxScreen; r.minParticleSize = 0f;
        r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
        r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
    }

    /// <summary>Ember fading over the life: full at birth, gone at <paramref name="until"/> (0..1 of the life).</summary>
    public static AnimationCurve EmberFade(float peak, float until) => new(new Keyframe(0, peak, 0, 0), new Keyframe(until * 0.35f, peak * 0.8f), new Keyframe(until, 0f, 0, 0), new Keyframe(1, 0f));

    /// <summary>How strongly the fire under the smoke shows: weak against the noon sun, strong at night.</summary>
    public static float EmberForTime()
    {
        // night 0.6 (1.0 first: through the night-vision tube the columns' foot glowed as one big bright patch); less again
        // through the tube, whose gain does the rest
        switch (TimeOfDay.Current) { case 4: return TimeOfDay.Nvg ? 0.3f : 0.6f; case 0: case 3: case 5: return 0.6f; default: return 0.35f; }
    }
}
