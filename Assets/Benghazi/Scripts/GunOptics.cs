using System;
using System.Collections.Generic;
using UnityEngine;

// (owner, 14 Dec 2026) The armoury's optics and suppressors, made from the Meshy models in D:/مصادر اللعبة/ملحقات بنادق AK
// (Tools/blender/build_optics_and_suppressors.py, Assets/Editor/OpticsBuilder.cs) in place of the ones drawn here in boxes
// and tubes:
//   optic_holo       the holographic sight on its quick-detach mount (Optic1)
//   optic_reddot     the enclosed red dot on its riser (Optic2)
//   optic_sniper     the variable scope on its cantilever mount (Optic3, the "4x": its picture still takes over in the sights)
//   suppressor_ak    the Russian threaded can - the five AKs        suppressor_nato  the quick-detach can - the seven NATO rifles
// An optic's own space: y 0 the roof of its clamp's channel (what lies on the rail's top), x 0 the middle of its window,
// z 0 the middle of its clamp, +z to the muzzle. A can's: (0, 0, 0) its seat on the muzzle, +z to its front.
// optics_meta.json gives each one's measures: the window's middle over the rail (opticCenterY), the glass's planes, the
// window's size, the eye's place behind it, a can's length.
public static partial class GunFactory
{
    [Serializable] public class OpticMeta
    {
        public string key, kind;
        public float opticCenterY, windowW, windowH, lensFrontZ, lensRearZ, rearZ, frontZ, eyeZ, clampLen, width, height, bottomY;
        public float canLength, canFrontZ, canRadius, stub;
        public float lensFrontR, lensRearR;                                    // (the scope: each end's lens, open through)
    }
    [Serializable] class OpticMetaList { public OpticMeta[] items; }
    static Dictionary<string, OpticMeta> opticMeta;
    /// <summary>The measures of an optic or a can (optics_meta.json); a blank one if the file or the key is missing.</summary>
    public static OpticMeta OpticInfo(string key)
    {
        if (opticMeta == null)
        {
            opticMeta = new Dictionary<string, OpticMeta>();
            var ta = Resources.Load<TextAsset>("Weapons/Optics/optics_meta");
            if (ta) { try { var l = JsonUtility.FromJson<OpticMetaList>(ta.text); if (l?.items != null) foreach (var it in l.items) opticMeta[it.key] = it; } catch (Exception e) { Debug.LogWarning("[optics] optics_meta.json: " + e.Message); } }
        }
        return opticMeta.TryGetValue(key, out var m) ? m : new OpticMeta { key = key };
    }
    static readonly Dictionary<string, (Mesh mesh, Material mat)> opticAssets = new Dictionary<string, (Mesh, Material)>();
    /// <summary>The model of an optic or a can, set in parent at pos (its own origin there); null if it is not in this copy of the game.</summary>
    static Transform OpticModel(Transform parent, string key, Vector3 pos)
    {
        if (!opticAssets.TryGetValue(key, out var a) || !a.mesh)
        {
            var mesh = Resources.Load<Mesh>("Weapons/Optics/" + key + "_body");
            var src = Resources.Load<Material>("Weapons/Optics/" + key + "_mat");
            a = (mesh, src ? new Material(src) { name = "OpticMat_" + key } : null); opticAssets[key] = a;
            if (!mesh) Debug.LogWarning("[optics] missing Weapons/Optics/" + key + "_body");
        }
        if (!a.mesh) return null;
        var go = new GameObject(key); go.transform.SetParent(parent, false); go.transform.localPosition = pos;
        go.AddComponent<MeshFilter>().sharedMesh = a.mesh;
        var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = a.mat ? a.mat : mScope; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go.transform;
    }

    // the machine guns' optic space (MgOptics, AcogOn): the rail's top at y 0.036, the optic's middle at z -0.160 - where the
    // drawn sights stood, so every mount made for them (the PKM's dovetail rail, the machine guns' cover rail, the rifles'
    // rails and side mounts) carries these as it carried those, and the eye comes within a few millimetres of where it was
    public const float OpticRailY = 0.036f, OpticMidZ = -0.160f;
    /// <summary>The seat of optic k in its node's space: (y the rail's top, z the clamp's middle) - the fit probes measure from it.</summary>
    public static Vector3 OpticSeat => new Vector3(0, OpticRailY, OpticMidZ);

    /// <summary>The surfaces of root's meshes seen from straight above or below on a grid in space's x-z plane (cell (i, j) at
    /// x0 + i step, z0 + j step): hit(i, j, y, mesh name) for every triangle over every cell, y in space. Faces, not
    /// vertices: a rail drawn as a box has no vertex inside its top, and is found.</summary>
    public static void SurfaceGrid(Transform root, Transform space, Func<Transform, bool> skip, float x0, float z0, float step, int nx, int nz, float yLo, float yHi, Action<int, int, float, string> hit, bool inactive = false)
    {
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>(inactive))
        {
            var r = mf.GetComponent<MeshRenderer>(); var mesh = mf.sharedMesh;
            if (!r || !r.enabled && !inactive || !mesh || !mesh.isReadable) continue;
            bool sk = false; if (skip != null) for (var x = mf.transform; x && x != root.parent; x = x.parent) if (skip(x)) { sk = true; break; }
            if (sk) continue;
            var m = space.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            var v = mesh.vertices; var w = new Vector3[v.Length]; for (int i = 0; i < v.Length; i++) w[i] = m.MultiplyPoint3x4(v[i]);
            var t = mesh.triangles; string nm = mf.name;
            for (int q = 0; q + 2 < t.Length; q += 3)
            {
                Vector3 a = w[t[q]], b = w[t[q + 1]], c = w[t[q + 2]];
                if (Mathf.Max(a.y, Mathf.Max(b.y, c.y)) < yLo || Mathf.Min(a.y, Mathf.Min(b.y, c.y)) > yHi) continue;
                int i0 = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - x0) / step)), i1 = Mathf.Min(nx - 1, Mathf.FloorToInt((Mathf.Max(a.x, Mathf.Max(b.x, c.x)) - x0) / step));
                int j0 = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(a.z, Mathf.Min(b.z, c.z)) - z0) / step)), j1 = Mathf.Min(nz - 1, Mathf.FloorToInt((Mathf.Max(a.z, Mathf.Max(b.z, c.z)) - z0) / step));
                if (i0 > i1 || j0 > j1) continue;
                float den = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z); if (Mathf.Abs(den) < 1e-12f) continue;
                for (int i = i0; i <= i1; i++) for (int j = j0; j <= j1; j++)
                {
                    float px = x0 + i * step, pz = z0 + j * step;
                    float l1 = ((b.z - c.z) * (px - c.x) + (c.x - b.x) * (pz - c.z)) / den, l2 = ((c.z - a.z) * (px - c.x) + (a.x - c.x) * (pz - c.z)) / den, l3 = 1f - l1 - l2;
                    if (l1 < -1e-5f || l2 < -1e-5f || l3 < -1e-5f) continue;
                    float y = l1 * a.y + l2 * b.y + l3 * c.y;
                    if (y >= yLo && y <= yHi) hit(i, j, y, nm);
                }
            }
        }
    }
    /// <summary>The highest and the lowest surface of root (skipping what skip names) under a box of space: x within +-xHalf,
    /// z from z0 to z1, y from yLo to yHi; NaN if nothing is there.</summary>
    public static (float top, float low) SurfaceUnder(Transform root, Transform space, Func<Transform, bool> skip, float xHalf, float z0, float z1, float yLo, float yHi)
    {
        const float st = 0.001f; int nx = Mathf.CeilToInt(2 * xHalf / st) + 1, nz = Mathf.CeilToInt((z1 - z0) / st) + 1;
        var colTop = new float[nx * nz]; for (int i = 0; i < colTop.Length; i++) colTop[i] = float.NaN;
        SurfaceGrid(root, space, skip, -xHalf, z0, st, nx, nz, yLo, yHi, (i, j, y, n) => { int c = i * nz + j; if (float.IsNaN(colTop[c]) || y > colTop[c]) colTop[c] = y; });
        float top = float.NaN, low = float.NaN;
        foreach (var y in colTop) if (!float.IsNaN(y)) { if (float.IsNaN(top) || y > top) top = y; if (float.IsNaN(low) || y < low) low = y; }
        return (top, low);
    }

    // ---- the optic's place along its rail (14 Dec 2026) ----
    // A sight 330 mm long (optic_sniper) does not stand where a 100 mm one did: on one gun its eyepiece comes down on the
    // rear sight, on another its objective on the front sight or the carrying handle. So each optic is slid along its rail,
    // the least it takes, until nothing of the gun stands over its underside (more than 0.8 mm over the rail's own top) and
    // its clamp still lies on the rail as it did: measured once per gun and optic off the meshes, then kept.
    static readonly Dictionary<string, (float s, float lift)> opticShift = new Dictionary<string, (float, float)>();
    public static string OpticShiftLog = "";
    /// <summary>Slides optic node opt (its model modelKey at its seat) along z in its parent until it clears gun; skip names
    /// what is not there with an optic on (the folding sights, the other optics).</summary>
    static void FitOptic(Transform gun, Transform opt, string modelKey, string cacheKey, Func<Transform, bool> skip)
    {
        if (!gun || !opt) return;
        if (!opticShift.TryGetValue(cacheKey, out var sl))
        {
            float s = 0f, lift = 0f; var model = Find(opt, modelKey);
            if (model)
            {
                var mt = OpticInfo(modelKey); const float st = 0.001f, R = 0.090f;
                float hl = Mathf.Max(0.01f, mt.clampLen * 0.5f), x0 = -mt.width * 0.5f - 0.002f, z0 = mt.rearZ - 0.002f;
                int nx = Mathf.CeilToInt((mt.width + 0.004f) / st) + 1, nz = Mathf.CeilToInt((mt.frontZ - mt.rearZ + 0.004f) / st) + 1, nr = Mathf.RoundToInt(R / st), ng = nz + 2 * nr;
                var low = new float[nx * nz]; var top = new float[nx * nz]; for (int c = 0; c < low.Length; c++) low[c] = top[c] = float.NaN;
                SurfaceGrid(model, model, null, x0, z0, st, nx, nz, -0.05f, 0.2f, (i, j, y, n) => { int c = i * nz + j; if (float.IsNaN(low[c]) || y < low[c]) low[c] = y; if (float.IsNaN(top[c]) || y > top[c]) top[c] = y; }, true);
                // (the gun's surfaces in each column, all of them: one standing over the optic's top is no clash, one between
                //  its underside and its top is)
                var g = new List<float>[nx * ng]; var gn = new Dictionary<int, string>();
                SurfaceGrid(gun, model, x => x == opt || skip != null && skip(x), x0, z0 - R, st, nx, ng, -0.02f, mt.height + 0.005f, (i, j, y, n) => { int c = i * ng + j; (g[c] ??= new List<float>(2)).Add(y); gn[c] = n; });
                int ic0 = Mathf.CeilToInt((-0.006f - x0) / st), ic1 = Mathf.FloorToInt((0.006f - x0) / st);
                float Seat(int sh)
                {
                    float m = float.NegativeInfinity; int j0 = Mathf.CeilToInt((-hl - z0) / st) + nr + sh, j1 = Mathf.FloorToInt((hl - z0) / st) + nr + sh;
                    for (int i = ic0; i <= ic1; i++) for (int j = Mathf.Max(0, j0); j <= Mathf.Min(ng - 1, j1); j++) { var l = g[i * ng + j]; if (l != null) foreach (var y in l) if (y <= 0.003f && y > m) m = y; }
                    return m;
                }
                string why0 = "";
                bool Clear(int sh, float up = 0f)
                {
                    for (int i = 0; i < nx; i++) for (int j = 0; j < nz; j++)
                    {
                        float l = low[i * nz + j]; if (float.IsNaN(l)) continue;
                        var hs = g[i * ng + j + nr + sh]; if (hs == null) continue;
                        foreach (var y in hs) if (y > Mathf.Max(l + up, 0f) + 0.0008f && y < top[i * nz + j] + up)
                        {
                            if (sh == 0 && why0 == "") why0 = $"{gn[i * ng + j + nr + sh]} {(y - Mathf.Max(l, 0f)) * 1000:F1} mm up at optic z {(z0 + j * st) * 1000:F0} mm";
                            return false;
                        }
                    }
                    return true;
                }
                float seat0 = Seat(0); int best = int.MaxValue;
                for (int d = 0; d <= nr && best == int.MaxValue; d++)
                    foreach (int sh in d == 0 ? new[] { 0 } : new[] { d, -d })
                    {
                        float se = Seat(sh);
                        if (float.IsNegativeInfinity(se) || se < seat0 - 0.0005f || se > 0.0006f || !Clear(sh)) continue;
                        best = sh; break;
                    }
                // (nowhere along the rail - the M249's carrying handle under a 330 mm scope's objective: up on a riser block, as
                //  the HK MG5's sights are, the least that clears it)
                if (best == int.MaxValue)
                {
                    best = 0;
                    for (int up = 1; up <= 40; up++) if (Clear(0, up * st)) { lift = up * st; break; }
                    OpticShiftLog += lift > 0f ? $"{cacheKey}: up {lift * 1000:F0} mm on a riser (nowhere clear along {R * 1000:F0} mm of rail: {why0}); " : $"{cacheKey}: no clear place ({why0}); ";
                }
                else if (best != 0) OpticShiftLog += $"{cacheKey}: {best:+0;-0} mm; ";
                s = best * st;
            }
            sl = (s, lift); opticShift[cacheKey] = sl;
        }
        if (Mathf.Abs(sl.s) > 1e-6f || sl.lift > 0f) opt.localPosition += new Vector3(0, sl.lift, sl.s);
        if (sl.lift > 0f)
        {
            var m = Find(opt, modelKey); float lf = sl.lift;
            if (m) Emit(opt, $"{cacheKey} riser {Mathf.RoundToInt(lf * 1000)}", pkOptic, sc => sc.Box(V3(0f, m.localPosition.y - lf * 0.5f, m.localPosition.z), V3(0.022f, lf, 0.078f), 0.0015f));
        }
    }
    static bool OpticSkipRifle(Transform x) => x.name == "rifle optics" || x.name == "rifle kit" || x.name == "carry grip" || x.name == "carry mount" || x.name == "g36 sights" || x.name == "cad rear sight" || x.name == "Magazine";
    static bool OpticSkipMg(Transform x) => x.name.Length == 6 && x.name.StartsWith("Optic") || x.name == "Magazine" || x.name == "Belt";
    static readonly string[] OpticKeys = { null, "optic_holo", "optic_reddot", "optic_sniper" };
    /// <summary>Each of the three optics under node at its clear place on gun's rail.</summary>
    static void FitOptics(Transform gun, Transform node, string gunKey, bool mg)
    {
        for (int k = 1; k <= 3; k++) FitOptic(gun, Find(node, "Optic" + k), OpticKeys[k], gunKey + "_" + k, mg ? (Func<Transform, bool>)OpticSkipMg : OpticSkipRifle);
    }
    // the rail's top under the optics' clamps, off the rifle's own mesh (its lugs, within 6 mm of where the build put it)
    static readonly Dictionary<int, float> railTopAt = new Dictionary<int, float>();
    static float RailTopMeasured(Transform rifle, int rk, float top, float zc)
    {
        if (railTopAt.TryGetValue(rk, out var t)) return t;
        var (hi, _) = SurfaceUnder(rifle, rifle, OpticSkipRifle, 0.006f, zc - 0.031f, zc + 0.031f, top - 0.006f, top + 0.006f);
        t = float.IsNaN(hi) ? top : hi; railTopAt[rk] = t; return t;
    }
    // ---- (15 Dec 2026, owner: "the optic in the same paint as the gun's top rail") ----
    // The optics' sheets are black anodising; a gun whose rail is painted (the HK416/417's, SCAR-H's, MG5's tan) carries
    // them in its rail's colour: the rail's top as baked (bake_weapon_pbr.py -> Weapons/rail_paint.json), on the optic's own
    // light and shade (Tools/optic_paint_tex.py: a neutral sheet, its median 0.5 - the colour set to twice the rail's), in a
    // flat non-metal finish as a Cerakote is; the mount, the risers and the clamps under it the same. One material per optic
    // and finish, made once. (Superseded the same day, below: no rail is left out, and a tan one gives the sights' black.)
    // (15 Dec 2026, owner: "on every kind of weapon each optic repainted in the metal of the gun's rail; only the desert
    //  guns' optics in the black of their front and rear sights, that looks like black plastic") every gun's optics now: its
    //  rail's colour with the rail's own metal and smoothness as baked (a side-mounted gun - the AKs, the PKM - its
    //  receiver's wall where the mount clamps), however close to the optics' own black it is; a tan rail (the HK416 / 417,
    //  SCAR-H, MG5) gives its optics, risers and mount the sights' finish - mScope's black anodising, 30/31/33, metal 0.22,
    //  smoothness 0.42 (GunFactory.InitPbr), the very material the machined sights are cut in
    [Serializable] class RailPaint { public string key; public float[] rgb; public float[] ms; }
    [Serializable] class RailPaintList { public RailPaint[] items; }
    static Dictionary<string, RailPaint> railPaint;
    static readonly Dictionary<string, Material> paintedMats = new Dictionary<string, Material>();
    static readonly Color SightBlack = new Color32(30, 31, 33, 255);
    const float SightMetal = 0.22f, SightSmooth = 0.42f;
    static RailPaint RailEntry(string key)
    {
        if (railPaint == null)
        {
            railPaint = new Dictionary<string, RailPaint>();
            var ta = Resources.Load<TextAsset>("Weapons/rail_paint");
            if (ta) { try { var l = JsonUtility.FromJson<RailPaintList>(ta.text); if (l?.items != null) foreach (var it in l.items) if (it.rgb != null && it.rgb.Length >= 3) railPaint[it.key] = it; } catch (Exception e) { Debug.LogWarning("rail_paint: " + e.Message); } }
        }
        return key != null && railPaint.TryGetValue(key, out var r) ? r : null;
    }
    /// <summary>The colour of a gun's top rail as baked (false if it has none on record).</summary>
    public static bool RailPaintOf(string key, out Color c)
    {
        var r = RailEntry(key); c = r != null ? new Color(r.rgb[0], r.rgb[1], r.rgb[2], 1f) : Color.black; return r != null;
    }
    /// <summary>A tan rail: its optics take the sights' black.</summary>
    public static bool DesertRail(string key) => RailPaintOf(key, out var c) && Mathf.Max(c.r, c.g, c.b) - Mathf.Min(c.r, c.g, c.b) > 0.10f;
    /// <summary>The finish a gun's optics are painted in: colour, metal, smoothness (false if the gun has none on record).</summary>
    public static bool OpticFinishOf(string key, out Color c, out float metal, out float smooth)
    {
        metal = 0.02f; smooth = 0.26f;
        if (!RailPaintOf(key, out c)) return false;
        if (DesertRail(key)) { c = SightBlack; metal = SightMetal; smooth = SightSmooth; return true; }
        var r = RailEntry(key); if (r.ms != null && r.ms.Length >= 2) { metal = r.ms[0]; smooth = r.ms[1]; }
        return true;
    }
    /// <summary>Paints the optics, risers and mounts under roots in the gun's rail finish (see above); true if it did.</summary>
    public static bool PaintOpticsLikeRail(string key, params Transform[] roots)
    {
        if (!OpticFinishOf(key, out var rail, out float metal, out float smooth)) return false;
        bool desert = DesertRail(key);
        string hex = ColorUtility.ToHtmlStringRGB(rail) + "_" + Mathf.RoundToInt(metal * 100) + "_" + Mathf.RoundToInt(smooth * 100);
        foreach (var root in roots)
        {
            if (!root) continue;
            foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                var ms = mr.sharedMaterials; bool changed = false;
                for (int i = 0; i < ms.Length; i++)
                {
                    var m = ms[i]; if (!m) continue;
                    Material p = null;
                    if (m.name.StartsWith("OpticMat_")) p = PaintedMat(m, m.name.Substring(9), hex, rail, metal, smooth);
                    else if (m == mScope && !desert) p = PaintedMat(m, null, hex, rail, metal, smooth);        // (a tan gun's mount: mScope is the sights' black already)
                    if (p) { ms[i] = p; changed = true; }
                }
                if (changed) mr.sharedMaterials = ms;
            }
        }
        return true;
    }
    static Material PaintedMat(Material src, string opticKey, string hex, Color rail, float metal, float smooth)
    {
        string id = (opticKey ?? "mount") + "_" + hex;
        if (paintedMats.TryGetValue(id, out var p) && p) return p;
        Texture tex = opticKey != null ? Resources.Load<Texture2D>("Weapons/Optics/" + opticKey + "_paint") : Texture2D.whiteTexture;
        if (!tex) return null;
        p = new Material(src) { name = "OpticPaint_" + id };
        var c = opticKey != null ? new Color(rail.r * 2f, rail.g * 2f, rail.b * 2f, 1f) : rail;
        p.SetTexture("_BaseMap", tex); p.mainTexture = tex; p.SetColor("_BaseColor", c); if (p.HasProperty("_Color")) p.SetColor("_Color", c);
        p.DisableKeyword("_METALLICSPECGLOSSMAP"); p.SetTexture("_MetallicGlossMap", null);
        if (p.HasProperty("_Metallic")) p.SetFloat("_Metallic", metal);
        if (p.HasProperty("_Smoothness")) p.SetFloat("_Smoothness", smooth);
        paintedMats[id] = p; return p;
    }
}
