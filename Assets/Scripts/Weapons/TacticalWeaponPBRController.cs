using System.Collections.Generic;
using UnityEngine;

// THE FIRST-PERSON GUN'S METAL, BY THE HOUR (owner's third lighting brief, 15 Dec 2026 night: "metallic 0.45-0.56, smoothness
// 0.22-0.34 for parkerized, blued and anodized finishes; micro-dew +0.35 at dawn and midnight; MaterialPropertyBlock").
//
// What it does, and what it cannot:
//  - The gun in the hands (the ViewModel's root, layer GunLayer) gets a MaterialPropertyBlock per material slot. A block is
//    set only where a value differs from the material's own, and taken off again when nothing does - so at noon the gun is
//    drawn exactly as the owner signed it off, through the SRP batcher. (A block takes that renderer OUT of the SRP batcher;
//    it does not keep instancing, as the brief supposes. On the forty soldiers' guns it would cost hundreds of batches, so it
//    is the one gun in the hands only: 10-40 slots.)
//  - The ranges go on the bare metal parts whose metallic and smoothness are numbers on the material. Most of the arsenal's
//    guns read them from a texture (_METALLICSPECGLOSSMAP, the owner's calibrated _ms sheets: "matte steel, zero chrome");
//    URP's Lit then ignores _Metallic and uses _Smoothness as a multiplier on the sheet. Those keep their metal and get only
//    the dew - the multiplier x (1 + wetness). The brief's ranges are not forced onto them: that would mean repainting the
//    sheets the owner approved.
//  - The micro-normal (machining lines, phosphate grain, pits) is on the guns' material assets themselves, tiled 20x - set by
//    the editor at build time (DetailNormalAssets), so it costs no keyword switch and no material at run time.
//  - Edge wear on rails and receivers needs a curvature map and a shader that reads one; URP's Lit has neither. Not done here.
public static class TacticalWeaponPBRController
{
    public const float MetalMin = 0.45f, MetalMax = 0.56f, SmoothMin = 0.22f, SmoothMax = 0.34f;
    static readonly bool Off = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-nogunpbr") >= 0;

    class Slot { public Renderer r; public int i; public float s, met; public Color col; public bool map, metal, hasColor, blocked; }
    static readonly List<Slot> slots = new List<Slot>();
    static readonly List<Renderer> found = new List<Renderer>();
    static readonly List<Material> mats = new List<Material>();
    static MaterialPropertyBlock mpb;
    static ViewModel vm; static int shownAt = -99; static float scanAt, applied = -1f; static int metalSlots, mapSlots, blocked;
    static readonly int SmoothId = Shader.PropertyToID("_Smoothness"), MetalId = Shader.PropertyToID("_Metallic"), ColorId = Shader.PropertyToID("_BaseColor");

    public static void Tick(TimeOfDaySystem s)
    {
        if (Off) return;
        if (!vm)
        {
            if (Time.unscaledTime < scanAt) return;
            scanAt = Time.unscaledTime + 2f; vm = Object.FindAnyObjectByType<ViewModel>(); if (!vm) return;
        }
        // again when the gun in the hands changes, and every few seconds (a sight or a magazine put on)
        if (vm.Shown != shownAt || Time.unscaledTime > scanAt) { shownAt = vm.Shown; scanAt = Time.unscaledTime + 3f; Collect(); applied = -1f; }
        float wet = Mathf.Clamp01(s.S.wet);
        if (Mathf.Abs(wet - applied) < 0.004f) return;
        applied = wet; Apply(wet);
    }

    static void Collect()
    {
        Release();
        slots.Clear(); metalSlots = mapSlots = 0;
        var root = vm ? vm.Root : null; if (!root) return;
        root.GetComponentsInChildren(true, found);
        foreach (var r in found)
        {
            if (!r || r.gameObject.layer != ViewModel.GunLayer || r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
            r.GetSharedMaterials(mats);
            for (int i = 0; i < mats.Count; i++)
            {
                var m = mats[i];
                if (!m || !m.HasProperty(SmoothId) || m.renderQueue >= 2450 || !m.shader || m.shader.name != "Universal Render Pipeline/Lit") continue;
                var sl = new Slot { r = r, i = i, s = m.GetFloat(SmoothId), met = m.HasProperty(MetalId) ? m.GetFloat(MetalId) : 0f, hasColor = m.HasProperty(ColorId) };
                if (sl.hasColor) sl.col = m.GetColor(ColorId);
                sl.map = m.IsKeywordEnabled("_METALLICSPECGLOSSMAP");
                string n = m.name.ToLowerInvariant();
                sl.metal = !sl.map && (sl.met >= 0.3f || n.Contains("steel") || n.Contains("metal") || n.Contains("barrel") || n.Contains("bolt") || n.Contains("rail") || n.Contains("suppressor"));
                if (sl.map) mapSlots++; if (sl.metal) metalSlots++;
                slots.Add(sl);
            }
        }
    }

    static void Apply(float wet)
    {
        if (mpb == null) mpb = new MaterialPropertyBlock();
        blocked = 0;
        foreach (var sl in slots)
        {
            if (!sl.r) continue;
            float s = sl.s, met = sl.met; var col = sl.col;
            if (sl.metal) { s = Mathf.Clamp(s, SmoothMin, SmoothMax); met = Mathf.Clamp(met, MetalMin, MetalMax); }
            // the dew: smoothness x (1 + wet) - on a texture-driven part this is its multiplier; porous polymer and wood darken a little
            s = Mathf.Min(1f, s * (1f + wet));
            if (!sl.metal && !sl.map && sl.hasColor) col = new Color(col.r * (1f - 0.25f * wet), col.g * (1f - 0.25f * wet), col.b * (1f - 0.25f * wet), col.a);
            bool differs = Mathf.Abs(s - sl.s) > 1e-3f || Mathf.Abs(met - sl.met) > 1e-3f || (sl.hasColor && (col - sl.col).maxColorComponent > 1e-3f);
            if (!differs) { if (sl.blocked) { sl.r.SetPropertyBlock(null, sl.i); sl.blocked = false; } continue; }
            mpb.Clear(); mpb.SetFloat(SmoothId, s); mpb.SetFloat(MetalId, met); if (sl.hasColor) mpb.SetColor(ColorId, col);
            sl.r.SetPropertyBlock(mpb, sl.i); sl.blocked = true; blocked++;
        }
    }

    static void Release() { foreach (var sl in slots) if (sl.r && sl.blocked) { sl.r.SetPropertyBlock(null, sl.i); sl.blocked = false; } }
    public static void Restore() { Release(); slots.Clear(); vm = null; shownAt = -99; applied = -1f; }

    public static string Line() => Off ? "gun pbr off" : $"gun pbr {slots.Count} slots ({metalSlots} bare metal in range, {mapSlots} from their sheets) {blocked} blocks, wet {applied:F2}";
}
