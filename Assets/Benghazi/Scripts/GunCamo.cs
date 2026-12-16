using System.Collections.Generic;
using UnityEngine;

// The weapons' camouflage, a finish chosen in the armoury for each gun (the owner's three photographs):
//
//   0  the gun's own finish (black polymer, the wood of the SVD and the PKM, the M249's grey polymer)
//   1  the Saiqa desert: sand, pale dust, coyote earth, a little olive, small umber spots (the first finish, kept)
//   2  woodland (the first photograph): a mid green ground, big brown and dark-green shapes stretched along the gun,
//      black twig-like strokes over them and a few small khaki spots - dark overall, greyed, never a toy green
//   3  three-colour desert (the second photograph): a tan ground, big soft khaki-grey shapes, brown ones drawn out
//      along the gun with a thin darker rim round them
//   4  desert earth (the third photograph): a pinkish sand, broad brown shapes outlined and streaked in a dark
//      chocolate, a little khaki-grey - the darkest and warmest of the deserts
//
// What it goes on, and nothing else: the furniture that is painted on a real gun - the polymer stocks, grips and
// handguards (the G36's whole polymer receiver, as on the real one), the wood of the SVD and the PKM painted over.
// It is a swap of materials only, by the material each part already has: the steel, the barrel, the bolt, the sights
// and the optics, their glass, the magazines and the ammunition box, the rubber pads, the brass are never in the map,
// so no part can be painted that would not be. The same mesh, the same UVs, the same bounds: nothing in the hands,
// the reload, the optics or the prefabs can move.
//
// The surface stays the gun's own: each camo texture carries the normal map of the material it covers (the polymer's
// pebble grain, the wood's grain and pores, laid out exactly as before) and its gloss, a little dulled (matt paint);
// the edges, bevels and rivets are geometry and are untouched. The pattern is made in metres from the material's own
// UV scale (MeshPlan: one tile is su x sv metres), so a blotch is the same 3-8 cm on every gun and is round, not
// smeared, on the SVD's long thin wood tile; the tile is widened to at least ~0.3 m, so it never visibly repeats on a
// stock. Made only when asked for (the armoury chip, the loadout), once, at 512-1024 px: the frame does not change.
public static partial class GunFactory
{
    public const int CamoCount = 5;
    // the finish of each: its own (0), the Saiqa desert (1), woodland (2), three-colour desert (3), desert earth (4)
    public static int RifleSkin => Rifle != RifleAk47 ? Mathf.Clamp(HeroRoster.RifleCamo, 0, CamoCount - 1) : 0;
    public static int SvdSkin => Mathf.Clamp(HeroRoster.SvdCamo, 0, CamoCount - 1);
    public static int MgSkin => Mathf.Clamp(HeroRoster.MgCamo, 0, CamoCount - 1);
    // the full coat (the AK-74, the FAL, the G36): the paint goes over the steel as well - the receiver, the cover, the
    // barrel and its furniture, the magazine, the rail and the optic bodies - as a rifle sprayed whole in the field.
    // Never on the glass (its own material), the bore, the bolt and charging handle in the white (mBare: steel rubbed
    // bright by use), and the worn strip along the sharp edges (mEdge) is laid over the paint, so the corners show steel
    public static bool RifleCamoFull => HeroRoster.RifleCamoFull && RifleSkin > 0;
    // the same on the machine guns (their receiver, cover and top rail; the M249's receiver and feed cover; the PKM's
    // and the M249's optic bodies) and on the SVD (its receiver and the suppressor's can). Never the barrels: a machine
    // gun's barrel runs too hot for paint to stay on it - nor the belts, the brass, the pouch's cloth or the glass
    public static bool MgCamoFull => HeroRoster.MgCamoFull && MgSkin > 0;
    public static bool SvdCamoFull => HeroRoster.SvdCamoFull && SvdSkin > 0;
    /// <summary>The finish of each as one number (pattern + 10 for the full coat): what the guns in the hands were built in.</summary>
    public static int MgSkinKey => MgSkin + (MgCamoFull ? 10 : 0);
    public static int SvdSkinKey => SvdSkin + (SvdCamoFull ? 10 : 0);

    static readonly Dictionary<Material, int> skinKey = new Dictionary<Material, int>();               // a painted material -> its base kind
    static readonly Dictionary<(Material, int), Material> skinMat = new Dictionary<(Material, int), Material>();
    static readonly Dictionary<Material, Material> skinBack = new Dictionary<Material, Material>();    // a camo material -> the one it covers
    static readonly Dictionary<(int, int), (TexSet t, Vector2 scale)> skinTex = new Dictionary<(int, int), (TexSet, Vector2)>();
    public static int SkinTexturesMade; public static float SkinMs;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetSkins() { gpmgPlace.Clear(); skinKey.Clear(); skinMat.Clear(); skinBack.Clear(); skinTex.Clear(); skinPx.Clear(); SkinTexturesMade = 0; SkinMs = 0; }
    // the pattern's own pixels, kept: the texture made from them is given to the card and can not be read back (defect 236:
    // GetPixels32 on it threw in the player on every frame, and no machine gun or arsenal rifle ever took a pattern)
    static readonly System.Collections.Generic.Dictionary<(int, int), (Color32[] px, int w, int h)> skinPx = new System.Collections.Generic.Dictionary<(int, int), (Color32[], int, int)>();

    // the materials a camouflage may go on: 0 the polymer (and its tinted copies), 1 the SVD's wood, 2 the PKM's wood;
    // 3 the steel - the full coat only (the parkerised and blued steel, the magazine's, the optics' anodised bodies)
    static void SkinBases()
    {
        if (skinKey.Count > 0) return;
        InitSvd();                                              // (the PKM's, the M249's and the rifles' as well)
        void Add(Material m, int key) { if (m && !skinKey.ContainsKey(m)) skinKey[m] = key; }
        Add(mPoly, 0); Add(mPkGrip, 0); Add(mSawPoly, 0); if (pkStock != null) Add(pkStock.mats[0], 0);
        Add(mSvdWood, 1); Add(mPkWood, 2);
        Add(mSteel, 3); Add(mCover, 3); Add(mMag, 3); Add(mScope, 3);
        Add(mPkSteel, 3); Add(mPkCover, 3); Add(mSawSteel, 3); Add(mSvdSteel, 3); Add(mSvdCan, 3);
        skinTile[mMag] = 0.08f;                                  // its UVs: 0.08 m a tile, not the steel's 0.16 (the paint came out half size)
    }
    static readonly Dictionary<Material, float> skinTile = new Dictionary<Material, float>();      // metres a UV tile covers, where not the kind's own

    /// <summary>Put camouflage "pattern" (0: the gun's own finish) on a gun built by this factory - its furniture, or with
    /// "full" its steel and magazine too; a camouflage already on it is taken off first, so it can be changed at will.</summary>
    public static void SetSkin(Transform gun, int pattern, bool full = false)
    {
        if (!gun) return; SkinBases();
        pattern = Mathf.Clamp(pattern, 0, CamoCount - 1); if (pattern == 0) full = false;
        var mag = Find(gun, "Magazine");
        // (15 Dec 2026, owner's MG5 pictures: a speckled block under a black sight) a desert-railed gun's optics are in the
        // sights' black (GunOptics.PaintOpticsLikeRail) and the full coat could not reach them - but the riser and clamps
        // under them, the sights' own material, took the pattern: the mount is left whole, in its sight's finish
        var mount = DesertRail(gun.name.ToLowerInvariant()) ? Find(gun, "OpticRailMount") : null;
        foreach (var r in gun.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (mount && r.transform.IsChildOf(mount)) continue;
            bool inMag = mag && r.transform.IsChildOf(mag);     // the spare magazines are cloned from it: painted only in the full coat
            var ms = r.sharedMaterials; bool any = false;
            for (int i = 0; i < ms.Length; i++)
            {
                var m = ms[i]; if (!m) continue;
                if (skinBack.TryGetValue(m, out var under)) m = under;
                // (the Meshy optics and cans: their anodised black painted with the full coat only, as the drawn ones were)
                if (m.name.StartsWith("OpticMat_"))
                {
                    var want = pattern > 0 && full ? GpmgSkinMaterial(m, pattern, true) : m;
                    if (want != ms[i]) { ms[i] = want; any = true; }
                    continue;
                }
                if (m.name.StartsWith("GpmgMat_"))
                {
                    bool isBelt = r.gameObject.name.Contains("belt");
                    bool paint = pattern > 0 && !isBelt && (full || !inMag);
                    var want = paint ? GpmgSkinMaterial(m, pattern, full) : m;
                    if (want != ms[i]) { ms[i] = want; any = true; }
                    continue;
                }
                if (!skinKey.TryGetValue(m, out int key)) continue;
                bool paint2 = pattern > 0 && (full || key != 3 && !inMag);
                var want2 = paint2 ? SkinMaterial(m, pattern) : m;
                if (want2 != ms[i]) { ms[i] = want2; any = true; }
            }
            if (any) r.sharedMaterials = ms;
        }
    }
    // the first finish's call, kept
    public static void SetCamo(Transform rifle, bool desert) => SetSkin(rifle, desert ? 1 : 0);

    public static string SkinName(int p) => p == 1 ? "SaiqaDesert" : p == 2 ? "Woodland" : p == 3 ? "TriDesert" : p == 4 ? "DesertEarth" : "";
    public static bool IsSkin(Material m) => m && skinBack.ContainsKey(m);

    static Material GpmgSkinMaterial(Material baseM, int pattern, bool full)
    {
        int pKey = pattern + (full ? 10 : 0);
        if (skinMat.TryGetValue((baseM, pKey), out var cached) && cached) return cached;
        var m = new Material(baseM) { name = "GunCamo" + SkinName(pattern) + (full ? "Full_" : "_") + baseM.name };
        var (camoSet, _) = SkinTextures(0, pattern);
        var srcTex = baseM.GetTexture("_BaseMap") as Texture2D;
        skinPx.TryGetValue((0, pattern), out var camo);
        if (srcTex && camo.px != null && srcTex.isReadable)
        {
            int w = Mathf.Min(1024, srcTex.width), h = Mathf.Min(1024, srcTex.height);
            int sw = srcTex.width, sh = srcTex.height, cw = camo.w, ch = camo.h;
            var spx = srcTex.GetPixels32();
            var cpx = camo.px;
            var outPx = new Color32[w * h];
            float blend = full ? 0.80f : 0.54f;
            // (15 Dec 2026, owner: "the German machine gun still has black spots and its lines deformed") the pattern was laid
            // on the texture sheet's own grid: on a generated gun's sheet - hundreds of islands, each at its own scale and
            // turn - it broke at every island's edge and its dark spots fell anywhere. Now by the place on the gun: each
            // texel's point and face from the gun's own meshes, the pattern (GpmgCamoTile m a tile) seen along the side, the
            // top and the front and blended by the face's turn (triplanar) - one continuous coat over the islands
            bool placed = GpmgPlaceMap(baseM.name.StartsWith("GpmgMat_") ? baseM.name.Substring(8) : null, w, out var placeP, out var placeN);
            float pxm = cw / GpmgTile(baseM.name);
            // (16 Dec 2026) the paint's hold is measured against the gun's own coat, not against white: on the black guns (the
            // M4A1, the HK437, the G36K, the M249...) a coat of 18 % let half the pattern through and it hardly showed
            var hist = new int[256]; for (int i = 0; i < spx.Length; i += 7) hist[(spx[i].r * 77 + spx[i].g * 150 + spx[i].b * 29) >> 8]++;
            int half = 0, medL = 0; while (medL < 255 && (half += hist[medL]) < spx.Length / 14) medL++;
            float lumK = 0.5f / Mathf.Clamp(medL / 255f, 0.10f, 0.5f);
            Color32 At(float u, float v) { int ix = (int)Mathf.Repeat(u * pxm, cw), iy = (int)Mathf.Repeat(v * pxm, ch); return cpx[Mathf.Min(iy, ch - 1) * cw + Mathf.Min(ix, cw - 1)]; }
            for (int y = 0; y < h; y++)
            {
                int sy = y * sh / h, cy = (y * 2) % ch;
                for (int x = 0; x < w; x++)
                {
                    int sx = x * sw / w, cx = (x * 2) % cw;
                    var sb = spx[sy * sw + sx];
                    var cb = cpx[cy * cw + cx];
                    int pi = y * w + x;
                    if (placed && placeN[pi] != Vector3.zero)
                    {
                        var p = placeP[pi]; var n = placeN[pi];
                        float ax = n.x * n.x, ay = n.y * n.y, az = n.z * n.z; ax *= ax; ay *= ay; az *= az; float sum = ax + ay + az;
                        Color32 c1 = At(p.z, p.y), c2 = At(p.z, p.x + 0.137f), c3 = At(p.x + 0.211f, p.y + 0.073f);       // side, top, front (each its own part of the pattern)
                        cb = new Color32(B8((c1.r * ax + c2.r * ay + c3.r * az) / sum), B8((c1.g * ax + c2.g * ay + c3.g * az) / sum), B8((c1.b * ax + c2.b * ay + c3.b * az) / sum), 255);
                    }
                    // Keep deep crevices dark and modulate camo by underlying luminance so rivets/vents stay crisp
                    float lum = (sb.r * 0.299f + sb.g * 0.587f + sb.b * 0.114f) / 255f * lumK;
                    float shade = Mathf.Lerp(0.45f, 1.18f, Mathf.Clamp01(lum * 1.45f));
                    float t = blend * Mathf.Clamp01(lum * 3.5f);
                    float r = Mathf.Lerp(sb.r, cb.r * shade, t);
                    float g = Mathf.Lerp(sb.g, cb.g * shade, t);
                    float b = Mathf.Lerp(sb.b, cb.b * shade, t);
                    outPx[y * w + x] = new Color32(B8(r), B8(g), B8(b), 255);
                }
            }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = m.name + "_Base", wrapMode = TextureWrapMode.Repeat, anisoLevel = 8 };
            tex.SetPixels32(outPx); tex.Apply(true, true);
            m.SetTexture("_BaseMap", tex);
        }
        else
        {
            Color tint = pattern == 1 ? new Color(0.84f, 0.78f, 0.64f) : pattern == 2 ? new Color(0.56f, 0.64f, 0.50f) : pattern == 3 ? new Color(0.86f, 0.79f, 0.68f) : new Color(0.76f, 0.64f, 0.52f);
            m.SetColor("_BaseColor", Color.Lerp(Color.white, tint, full ? 0.85f : 0.55f));
        }
        // (13 Dec 2026, the per-part bake: the map's metal is the bare steel's, 0.44-0.58 - a full coat of paint over it is
        //  no metal: the map is let go and the coat is one matte paint. With the pattern on the furniture only, the map
        //  stays - the steel under the thin pattern is still steel - a little duller)
        if (full) { m.DisableKeyword("_METALLICSPECGLOSSMAP"); m.SetFloat("_Metallic", 0.10f); m.SetFloat("_Smoothness", 0.22f); }
        else if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.80f);
        skinMat[(baseM, pKey)] = m; skinBack[m] = baseM;
        return m;
    }

    // the camouflage tile the machine guns' coat is cut from: the polymer kind's, 4 x 0.09 m square (SkinTextures, key 0) -
    // the MG5's twice that (15 Dec 2026, Docs/weapons/mg5-replica-brief.md: its 20-40 mm blobs on the new smooth plates read
    // as dents in the light; at 0.72 m they are 40-80 mm, as a painted coat's, and only in the colour)
    const float GpmgCamoTile = 0.36f;
    static float GpmgTile(string matName) => matName != null && matName.StartsWith("GpmgMat_hk_mg5") ? GpmgCamoTile * 2f : GpmgCamoTile;
    static readonly Dictionary<(string, int), (Vector3[] p, Vector3[] n)> gpmgPlace = new Dictionary<(string, int), (Vector3[], Vector3[])>();
    /// <summary>Per texel of a w x w sheet of the machine gun "key": the point on the gun it paints and its face's normal
    /// (zero where no face is): the body, the top cover and the ammo box, each at its node (GunFactoryGpmg), rasterised in
    /// their UVs; two texels past each island's edge filled from it (the mips read there). Once per gun and size.</summary>
    static bool GpmgPlaceMap(string key, int w, out Vector3[] P, out Vector3[] N)
    {
        P = N = null;
        // (15 Dec 2026) "<gun>_rcv": the MG5's rear receiver made in code (Tools/mg5_receiver.py), on its own sheet - its two
        // meshes, the one on the gun and the one on the cover's hinge, placed as the gun's own; "<gun>_parts": its furniture
        // (Tools/mg5_parts.py), one on the gun and the pouch on the box's node
        bool rcv = key != null && key.EndsWith("_rcv"), parts = key != null && key.EndsWith("_parts");
        string mk = rcv ? key.Substring(0, key.Length - 4) : parts ? key.Substring(0, key.Length - 6) : key;
        int kind = mk == null ? -1 : System.Array.IndexOf(MgKeys, mk);
        // (16 Dec 2026) the NATO rifles as well: their new sheets have hundreds of islands too
        int rk = kind < 0 && mk != null ? System.Array.IndexOf(AkKeys, mk) : -1; if (rk >= 0 && !NatoRifle(rk)) rk = -1;
        if (kind < 0 && rk < 0) return false;
        if (gpmgPlace.TryGetValue((key, w), out var have)) { P = have.p; N = have.n; return P != null; }
        var meta = GpmgInfo(Mathf.Max(kind, 0)); var am = rk >= 0 ? AkInfo(rk) : null; string dir = rk >= 0 ? RifleDir(rk) : "Weapons/MG/";
        P = new Vector3[w * w]; N = new Vector3[w * w]; int filled = 0;
        var placed = am != null ? new[] { ("body", Vector3.zero), ("mag", am.MagPivotV), ("bolt", am.BoltPosV), ("stock_factory", am.StockMountV), ("sight", am.leafPivot != null && am.leafPivot.Length >= 3 ? new Vector3(am.leafPivot[0], am.leafPivot[1], am.leafPivot[2]) : am.SightV) }
                   : rcv ? new[] { ("rcv_body", Vector3.zero), ("rcv_cover", meta.CoverHingeV) }
                   : parts ? new[] { ("parts_body", Vector3.zero), ("parts_mag", meta.MagPivotV) }
                   : new[] { ("body", Vector3.zero), ("cover", meta.CoverHingeV), ("mag", meta.MagPivotV), ("handle", meta.BoltPosV), ("sight", meta.V(meta.leafPivot, meta.SightIronV)) };
        foreach (var (part, off) in placed)
        {
            var mesh = Resources.Load<Mesh>($"{dir}{mk}_{part}");
            if (!mesh || !mesh.isReadable) continue;
            var v = mesh.vertices; var uv = mesh.uv; var t = mesh.triangles;
            if (uv == null || uv.Length != v.Length) continue;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 va = v[t[i]], vb = v[t[i + 1]], vc = v[t[i + 2]];
                var fn = Vector3.Cross(vb - va, vc - va); if (fn.sqrMagnitude < 1e-16f) continue; fn.Normalize();
                Vector2 a = uv[t[i]] * w, b = uv[t[i + 1]] * w, c = uv[t[i + 2]] * w;
                float den = (b.y - c.y) * (a.x - c.x) + (c.x - b.x) * (a.y - c.y); if (Mathf.Abs(den) < 1e-9f) continue;
                int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)))), x1 = Mathf.Min(w - 1, Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x))));
                int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y)))), y1 = Mathf.Min(w - 1, Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y))));
                for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
                {
                    float px = x + 0.5f, py = y + 0.5f;
                    float l1 = ((b.y - c.y) * (px - c.x) + (c.x - b.x) * (py - c.y)) / den, l2 = ((c.y - a.y) * (px - c.x) + (a.x - c.x) * (py - c.y)) / den, l3 = 1f - l1 - l2;
                    if (l1 < -0.02f || l2 < -0.02f || l3 < -0.02f) continue;
                    int k = y * w + x; if (N[k] == Vector3.zero) filled++;
                    P[k] = va * l1 + vb * l2 + vc * l3 + off; N[k] = fn;
                }
            }
        }
        for (int pass = 0; pass < 2; pass++)
        {
            var N2 = (Vector3[])N.Clone(); var P2 = (Vector3[])P.Clone();
            for (int y = 0; y < w; y++) for (int x = 0; x < w; x++)
            {
                int k = y * w + x; if (N[k] != Vector3.zero) continue;
                int s = x > 0 && N[k - 1] != Vector3.zero ? k - 1 : x < w - 1 && N[k + 1] != Vector3.zero ? k + 1 : y > 0 && N[k - w] != Vector3.zero ? k - w : y < w - 1 && N[k + w] != Vector3.zero ? k + w : -1;
                if (s >= 0) { N2[k] = N[s]; P2[k] = P[s]; }
            }
            N = N2; P = P2;
        }
        if (filled == 0) { P = N = null; }
        gpmgPlace[(key, w)] = (P, N);
        return P != null;
    }

    static Material SkinMaterial(Material baseM, int pattern)
    {
        if (skinMat.TryGetValue((baseM, pattern), out var m) && m) return m;
        int key = skinKey[baseM];
        var (t, scale) = SkinTextures(key, pattern);
        string name = key == 0 && pattern == 1 && baseM == mPoly ? "GunCamoDesert" : "GunCamo" + SkinName(pattern) + "_" + baseM.name;
        // paint fills the wood's grain a little: its bump softer than the bare wood's
        m = Rp.Pbr(name, t.albedo, t.normal, t.ms, Color.white, 1f, key == 0 ? 1f : key == 3 ? 0.10f : 0.55f);
        // a material whose UVs run at another scale than its kind's: the paint scaled to the same size in metres
        float kindTile = key == 1 ? 0.40f : key == 2 ? 0.30f : key == 3 ? 0.16f : 0.09f;
        if (skinTile.TryGetValue(baseM, out float tile)) scale *= tile / kindTile;
        m.SetTextureScale("_BaseMap", scale);
        skinMat[(baseM, pattern)] = m; skinBack[m] = baseM;
        return m;
    }

    // ---- the textures: one per (base kind, pattern)
    static (TexSet, Vector2) SkinTextures(int key, int pattern)
    {
        if (skinTex.TryGetValue((key, pattern), out var have)) return have;
        float t0 = Time.realtimeSinceStartup;
        // the base material's own tile, made again as it was made (the same seeds) at a size fit for the paint, and the
        // metres one tile covers on the gun (the MeshPlan scales: polymer 0.09 m square, the SVD's wood 0.40 x 0.10 m
        // along and across, the PKM's 0.30 x 0.11 m)
        TexData b; float su, sv;
        if (key == 1) { b = WoodData(512, 256, 73, 9, 0.12f, 0.85f); su = 0.40f; sv = 0.10f; }
        else if (key == 2) { b = WoodData(512, 256, 61, 0, 0.17f, 0.72f); su = 0.30f; sv = 0.11f; }
        else if (key == 3) { b = SteelData(256, 0.02f, 11, new Color32(74, 77, 84, 255), 0.70f, 0.40f, 0.45f); su = 0.16f; sv = 0.16f; }      // (pSteel: 0.16 m)
        else { b = PolymerData(256, 15); su = 0.09f; sv = 0.09f; }
        // tiles enough of it that the pattern covers at least ~0.3 m each way before it repeats
        int rx = Mathf.Clamp(Mathf.CeilToInt(0.30f / su - 0.01f), 1, 4), ry = Mathf.Clamp(Mathf.CeilToInt(0.30f / sv - 0.01f), 1, 4);
        var d = CamoPaint(pattern, b, rx, ry, su * rx, sv * ry, key == 0 ? 0.8f : 0.7f, 41 + pattern * 13 + key * 101);
        skinPx[(key, pattern)] = (d.albedo, d.w, d.h);
        var t = Upload(d, "GunCamo" + SkinName(pattern) + key);
        var res = (t, new Vector2(1f / rx, 1f / ry));
        skinTex[(key, pattern)] = res; SkinTexturesMade++; SkinMs += (Time.realtimeSinceStartup - t0) * 1000f;
        return res;
    }

    static readonly Color32 WlGreen = new(80, 86, 60, 255), WlBrown = new(90, 69, 50, 255), WlDark = new(50, 59, 41, 255), WlBlack = new(31, 30, 28, 255), WlKhaki = new(140, 128, 99, 255);
    // (first 166/150/120 tan and 140/137/110 khaki: the khaki was lost against the tan and the gun read cream and brown -
    //  the tan a step darker, the khaki greyer-green and darker, as in the photographs)
    // (first 160/138/113 sand and 116/86/63 brown over half the gun: on the SVD it read as its own bare wood - the sand
    //  greyer, the brown darker and cooler and over less of it, more khaki, a thicker dark outline)
    static readonly Color32 TeSand = new(154, 140, 118, 255), TeKhaki = new(124, 118, 96, 255), TeBrown = new(102, 79, 60, 255), TeDark = new(54, 43, 35, 255);
    static readonly Color32 TdTan = new(158, 142, 114, 255), TdKhaki = new(122, 120, 94, 255), TdBrown = new(116, 90, 66, 255), TdRim = new(86, 68, 51, 255);

    // the paint over the base tile b (laid rx x ry times): its colour from the pattern, worked out in metres (mx x my is
    // what the whole texture covers), a faint mottle of the base's own tone through it; the base's normal map as it
    // is; its gloss times "gloss" and never above a matt paint's
    static TexData CamoPaint(int pattern, TexData b, int rx, int ry, float mx, float my, float gloss, int seed)
    {
        int w = b.w * rx, h = b.h * ry; var rnd = new System.Random(seed);
        int C(float metres, float cell) => Mathf.Max(1, Mathf.RoundToInt(metres / cell));
        // cells in metres: what sets the size of the blotches, the same on every gun
        float[] L(float cx, float cy, int oct = 3, float con = 1.7f) => Fbm(w, h, C(mx, cx), C(my, cy), oct, 0.5f, con, rnd);
        float[] n1, n2, n3, n4, n5;
        if (pattern == 1) { n1 = L(0.09f, 0.09f); n2 = L(0.072f, 0.072f); n3 = L(0.072f, 0.072f); n4 = L(0.045f, 0.045f, 3, 1.8f); n5 = null; }
        else if (pattern == 2) { n1 = L(0.11f, 0.065f); n2 = L(0.09f, 0.055f); n3 = L(0.07f, 0.04f, 3, 1.5f); n4 = L(0.06f, 0.06f); n5 = L(0.035f, 0.03f, 3, 1.8f); }
        else if (pattern == 4) { n1 = L(0.12f, 0.07f); n2 = L(0.10f, 0.055f); n3 = L(0.06f, 0.035f, 3, 1.5f); n4 = L(0.06f, 0.06f); n5 = null; }
        else { n1 = L(0.13f, 0.075f); n2 = L(0.085f, 0.045f); n3 = null; n4 = null; n5 = null; }
        var tone = L(0.0225f, 0.0225f, 3, 1.4f);
        // the base's own brightness, for its mottle (the wood's darker grain shows faintly through the paint)
        float avg = 0; for (int i = 0; i < b.albedo.Length; i++) avg += b.albedo[i].r + b.albedo[i].g + b.albedo[i].b; avg = Mathf.Max(1f, avg / b.albedo.Length);
        var d = new TexData { w = w, h = h, albedo = new Color32[w * h], normal = new Color32[w * h], ms = new Color32[w * h] };
        Color Mix(Color a, Color32 c, float t) => Color.Lerp(a, c, t);
        for (int y = 0, i = 0; y < h; y++) for (int x = 0; x < w; x++, i++)
        {
            int j = (y % b.h) * b.w + (x % b.w);
            Color c;
            if (pattern == 1)
            {
                c = CamoSand; c = Mix(c, CamoDust, SS(0.37f, 0.34f, n1[i])); c = Mix(c, CamoEarth, SS(0.58f, 0.61f, n2[i]));
                c = Mix(c, CamoOlive, SS(0.71f, 0.735f, n3[i])); c = Mix(c, CamoUmber, SS(0.72f, 0.75f, n4[i]));
            }
            else if (pattern == 2)
            {
                c = WlGreen; c = Mix(c, WlBrown, SS(0.53f, 0.56f, n1[i])); c = Mix(c, WlDark, SS(0.62f, 0.65f, n2[i]) * (1 - SS(0.6f, 0.63f, n1[i]) * 0.5f));
                c = Mix(c, WlKhaki, SS(0.70f, 0.73f, n5[i]));
                // the black: twig-like strokes - a narrow band of one noise, broken where another is low
                float stroke = SS(0.045f, 0.028f, Mathf.Abs(n3[i] - 0.5f)) * SS(0.48f, 0.56f, n4[i]);
                c = Mix(c, WlBlack, stroke);
            }
            else if (pattern == 4)
            {
                c = TeSand; c = Mix(c, TeKhaki, SS(0.53f, 0.56f, n1[i]));
                float br = SS(0.59f, 0.61f, n2[i]), rim = SS(0.555f, 0.575f, n2[i]) * (1 - SS(0.60f, 0.62f, n2[i]));
                c = Mix(c, TeBrown, br); c = Mix(c, TeDark, rim * 0.85f);
                // dark streaks through the brown, as in the photograph
                c = Mix(c, TeDark, SS(0.03f, 0.018f, Mathf.Abs(n3[i] - 0.5f)) * br * SS(0.5f, 0.6f, n4[i]));
            }
            else
            {
                c = TdTan; c = Mix(c, TdKhaki, SS(0.52f, 0.55f, n1[i]));
                float br = SS(0.615f, 0.64f, n2[i]), rim = SS(0.595f, 0.612f, n2[i]) * (1 - br);
                c = Mix(c, TdRim, rim * 0.75f); c = Mix(c, TdBrown, br);
            }
            float lum = (b.albedo[j].r + b.albedo[j].g + b.albedo[j].b) / avg, k = 0.91f + 0.09f * Mathf.Clamp(lum, 0.6f, 1.4f) + 0.06f * (tone[i] - 0.5f);
            d.albedo[i] = new Color32(B8(c.r * 255f * k), B8(c.g * 255f * k), B8(c.b * 255f * k), 255);
            d.normal[i] = b.normal[j];
            d.ms[i] = new Color32(0, 255, 0, (byte)Mathf.Min(b.ms[j].a * gloss, 0.5f * 255f));     // paint: no metal, matt
        }
        return d;
    }
}
