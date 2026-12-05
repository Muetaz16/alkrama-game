using System.Collections.Generic;
using UnityEngine;

// The picture of a weapon in the armoury screen: not a drawing but the weapon itself - the same model the player
// will hold - on a stand of its own high above the map, lit by two lamps and photographed from the side by a
// camera of its own into a texture. It turns slowly a little either way, so its shape reads.
//
// Fourteen things can be shown (the 14th: the M249 with its 4x sight): AK-47, the PKM and the M249 SAW each in three versions (iron sights, holographic sight,
// red-dot sight), the SVD Dragunov (with its flash hider), the RPG-7, the three hand grenades (frag, stun, smoke) and
// the SVD with its suppressor. The camera only runs while a menu is asking for the picture.
public static class WeaponPreview
{
    public const int Count = 17;
    /// <summary>What each entry is: the weapon's number in the game and, for the PKM, which sight is on it.</summary>
    public static readonly (int weapon, int optic, int kind)[] Entry = { (0, 0, 0), (3, 0, 0), (3, 1, 0), (3, 2, 0), (3, 0, 1), (3, 1, 1), (3, 2, 1), (1, 0, 0), (4, 0, 0), (9, 0, 0), (9, 0, 1), (9, 0, 2), (1, 1, 0), (3, 3, 1), (0, 0, 1), (0, 0, 2), (0, 0, 3) };      // 15th and 16th: the AK-74 and the FAL

    public static int Index(int weapon, int optic, int kind = 0) => weapon == 9 ? 9 + Mathf.Clamp(kind, 0, 2) : weapon == 0 ? (kind == 1 ? 14 : kind == 2 ? 15 : kind == 3 ? 16 : 0) : weapon == 3 ? (kind == 1 && optic == 3 ? 13 : 1 + (kind == 1 ? 3 : 0) + Mathf.Clamp(optic, 0, 2)) : weapon == 1 ? (optic == 1 ? 12 : 7) : 8;

    static Transform root, pivot; static Camera cam; static RenderTexture rt; static Keeper keeper;
    static readonly Transform[] model = new Transform[Count]; static readonly Bounds[] box = new Bounds[Count], frame = new Bounds[Count];
    static int shown = -1; static readonly int[] shownCamo = new int[Count];
    static readonly Vector3 Home = new(0, 1500f, 0);

    class Keeper : MonoBehaviour
    {
        public int lastAsked;
        void LateUpdate()
        {
            // nobody asked for the picture this frame or the last: stop photographing
            if (cam && cam.enabled && Time.frameCount > lastAsked + 2) cam.enabled = false;
            // three-quarter view, muzzle towards the lens, swinging slowly a little either way (less when broken down:
            // the labels follow their parts)
            if (pivot) pivot.localRotation = Quaternion.Euler(0, 24f - explodeT * 8f + Mathf.Sin(Time.unscaledTime * 0.5f) * 9f * (1f - explodeT * 0.6f), 0) * Quaternion.Euler(-3f, 0, 4f);
            Animate();
        }
    }

    static void Ensure()
    {
        if (root) return;
        root = new GameObject("Weapon preview stand").transform; root.position = Home;
        for (int k = 0; k < Count; k++) shownCamo[k] = -1;          // (the machine guns are built in the player's finish: always set it once)
        keeper = root.gameObject.AddComponent<Keeper>();
        pivot = new GameObject("Turntable").transform; pivot.SetParent(root, false);
        for (int i = 0; i < Count; i++)
        {
            var holder = new GameObject("Preview " + i).transform; holder.SetParent(pivot, false);
            var (w, optic, kind) = Entry[i];
            Transform m = w == 0 ? GunFactory.AK(holder, true, kind) : w == 3 ? GunFactory.MG(holder, kind) : w == 1 ? GunFactory.Svd(holder, optic == 1) : w == 9 ? GunFactory.Grenade(holder, kind) : RpgModel.Build(holder, false);
            if (w == 3) GunFactory.PkmSetOptic(m, optic);
            // the PKM and the M249 on show stand on their bipods, legs down and spread, as in the photographs
            if (w == 3)
            {
                var bp = GunFactory.Find(m, "Bipod"); if (bp) bp.localEulerAngles = new Vector3(-100f, 0, 0);       // a little forward of straight down
                var ll = GunFactory.Find(m, "LegL"); if (ll) ll.localEulerAngles = new Vector3(0, 24f, 0);
                var lr = GunFactory.Find(m, "LegR"); if (lr) lr.localEulerAngles = new Vector3(0, -24f, 0);
            }
            // its middle on the turntable's axis. A rifle is framed with its suppressor on (13 cm past the muzzle), so the
            // can is never cut off at the picture's edge; its parts are cut along the bare rifle (box)
            Bounds Measure()
            {
                bool any = false; var b = new Bounds();
                foreach (var r in holder.GetComponentsInChildren<Renderer>(false))
                {
                    var lb = new Bounds(holder.InverseTransformPoint(r.bounds.center), r.bounds.size);
                    if (!any) { b = lb; any = true; } else b.Encapsulate(lb);
                }
                return b;
            }
            var bare = Measure(); var fr = bare;
            if (w == 0) { GunFactory.RifleSetKit(m, true, 0); fr = Measure(); GunFactory.RifleSetKit(m, false, 0); }
            holder.localPosition = -fr.center; box[i] = bare; frame[i] = fr; model[i] = holder;
            holder.gameObject.SetActive(false);
        }
        var cg = new GameObject("Preview camera"); cg.transform.SetParent(root, false);
        cam = cg.AddComponent<Camera>();
        // a long lens from a little above: the proportions stay true and the gun has depth
        cam.orthographic = false; cam.fieldOfView = Fov; cam.nearClipPlane = 0.1f; cam.farClipPlane = 12f;
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.022f, 0.026f, 0.032f, 1f);
        cam.allowHDR = false; cam.depth = -50; cam.enabled = false;
        cg.transform.localPosition = ViewDir * 3f; cg.transform.LookAt(root.position);
        rt = new RenderTexture(1920, 800, 24, RenderTextureFormat.ARGB32) { name = "Weapon preview", antiAliasing = 8 };
        cam.targetTexture = rt;
        // studio backdrop: a pool of light behind the gun fading to black, and a soft shadow on the table under it
        backdrop = Sheet("Preview backdrop", Glow(new Color(0.20f, 0.22f, 0.25f), 1f), new Vector3(-1.6f, 0.1f, 0), Quaternion.LookRotation(Vector3.left), new Vector3(5.5f, 2.6f, 1));
        shadow = Sheet("Preview shadow", Glow(Color.black, 0.62f), Vector3.zero, Quaternion.LookRotation(Vector3.down, Vector3.forward), new Vector3(0.5f, 1.7f, 1));
        shadow.SetParent(pivot, false);
        // three lamps: a warm key over the lens, a strong cold rim from behind that draws the edges of the steel, a low fill
        Lamp(new Vector3(2.4f, 1.9f, 1.3f), new Color(1f, 0.95f, 0.88f), 3.6f);
        Lamp(new Vector3(-1.3f, 1.5f, -1.6f), new Color(0.70f, 0.82f, 1f), 4.2f);
        Lamp(new Vector3(1.4f, -0.8f, -1.5f), new Color(0.8f, 0.84f, 0.95f), 0.9f);
        Lamp(new Vector3(0.6f, 2.4f, 0.2f), new Color(1f, 0.98f, 0.95f), 1.4f);
    }

    const float Fov = 15f; static readonly Vector3 ViewDir = new Vector3(1f, 0.17f, 0.06f).normalized;
    static Transform backdrop, shadow;
    static Transform Sheet(string name, Texture2D tex, Vector3 at, Quaternion rot, Vector3 scale)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Quad); g.name = name; Object.Destroy(g.GetComponent<Collider>());
        g.transform.SetParent(root, false); g.transform.localPosition = at; g.transform.localRotation = rot; g.transform.localScale = scale;
        var r = g.GetComponent<MeshRenderer>(); r.sharedMaterial = new Material(Rp.Fx) { name = name, mainTexture = tex }; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return g.transform;
    }
    // a soft round patch of one colour, fading out to nothing at the edge
    static Texture2D Glow(Color c, float strength)
    {
        const int n = 128; var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color[n * n];
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            float d = new Vector2(x - n / 2f + 0.5f, y - n / 2f + 0.5f).magnitude / (n / 2f), a = Mathf.Clamp01(1 - d); a = a * a * (3 - 2 * a);
            px[y * n + x] = new Color(c.r, c.g, c.b, a * strength);
        }
        t.SetPixels(px); t.Apply(); return t;
    }

    static void Lamp(Vector3 at, Color c, float power)
    {
        var g = new GameObject("Preview lamp"); g.transform.SetParent(root, false); g.transform.localPosition = at;
        var l = g.AddComponent<Light>(); l.type = LightType.Point; l.range = 7f; l.color = c; l.intensity = power; l.shadows = LightShadows.None;
    }

    /// <summary>The picture of entry i (see Entry). Call it every frame the picture is on the screen.</summary>
    public static Texture Picture(int i)
    {
        Ensure();
        i = Mathf.Clamp(i, 0, Count - 1);
        if (i != shown)
        {
            for (int k = 0; k < Count; k++) model[k].gameObject.SetActive(k == i);
            shown = i;
            // the frame fits the longest weapon a little loosely, so they keep their sizes against each other
            bool small = Entry[i].weapon == 9;
            float len = Mathf.Max(frame[i].size.z, small ? 0.30f : 0.9f), tall = Mathf.Max(frame[i].size.y, small ? 0.13f : 0.2f);
            float half = Mathf.Max(len * 0.54f / cam.aspect, tall * 0.70f), dist = half / Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad);
            baseDist = dist; cam.transform.localPosition = ViewDir * dist * (1f + 0.42f * explodeT); cam.transform.LookAt(root.position);
            if (shadow) { shadow.localPosition = new Vector3(0, -box[i].size.y * 0.5f - 0.03f, 0); shadow.localScale = small ? new Vector3(0.16f, 0.16f, 1) : new Vector3(0.55f, len * 1.25f, 1); }
        }
        // each on show in the finish chosen for it (the material only: built once, swapped here) - the AK-74, FAL and
        // G36, the SVD, the PKM and the M249; the AK-47, the RPG and the grenades have none
        var (ew, _, ek) = Entry[i];
        int camo = ew == 0 ? (ek > 0 ? Mathf.Clamp(HeroRoster.RifleCamo, 0, GunFactory.CamoCount - 1) : 0) : ew == 1 ? GunFactory.SvdSkin : ew == 3 ? GunFactory.MgSkin : 0;
        bool full = camo > 0 && (ew == 0 ? ek > 0 && HeroRoster.RifleCamoFull : ew == 1 ? HeroRoster.SvdCamoFull : ew == 3 && HeroRoster.MgCamoFull);
        // the rifles with the optic chosen for them (GunRifleOptics), and the full coat
        // and its accessories (GunRifleKit): the suppressor, the laser or the light
        int opt = ew == 0 ? GunFactory.RifleOpt : 0, kit = ew == 0 ? (GunFactory.RifleQuiet ? 1 : 0) + GunFactory.RifleSideOn * 2 : 0, key = camo * 10 + (full ? 100 : 0) + opt + kit * 1000;
        if (key != shownCamo[i]) { shownCamo[i] = key; if (ew == 0) { GunFactory.RifleSetOptic(model[i], opt); GunFactory.RifleSetKit(model[i], GunFactory.RifleQuiet, GunFactory.RifleSideOn); } GunFactory.SetSkin(model[i], camo, full); }
        keeper.lastAsked = Time.frameCount;
        if (!cam.enabled) cam.enabled = true;
        return rt;
    }

    // ---------------------------------------------------------------------------------------------------------
    // The modification view: the weapon broken down into its parts, drawn apart along it - the stock back, the
    // fore-end and barrel forward, the muzzle device further, the magazine down, the optic up - and back together
    // again, eased over a third of a second. Only this picture's own copy of the gun is touched: never the guns in
    // the hands, their prefabs, their animation or their IK. The real rifles' meshes are single pieces (all their
    // steel in one, all their black in another): those are cut in this copy at the planes along the gun where the
    // real one comes apart (WeaponDef.explodeCuts), each triangle to the side its middle is on. Once per gun.
    public enum Part { Stock, Receiver, Fore, Muzzle, Magazine, Optic }
    public const int PartCount = 6;
    static float explodeT, baseDist; static bool explode;
    sealed class Mover { public Transform t; public Vector3 home, off; public Part part; }
    sealed class Breakdown { public readonly List<Mover> movers = new(); public readonly List<Renderer>[] parts = new List<Renderer>[PartCount]; }
    static readonly Breakdown[] broken = new Breakdown[Count];
    public static int Shown => shown;
    public static float ExplodeT => explodeT;

    /// <summary>Break the weapon on show down (true) or put it together (false).</summary>
    public static void Explode(bool on) { explode = on; if (on && shown >= 0 && broken[shown] == null) broken[shown] = Break(shown); }

    static void Animate()
    {
        explodeT = Mathf.MoveTowards(explodeT, explode ? 1f : 0f, Time.unscaledDeltaTime / 0.35f);
        float e = Mathf.SmoothStep(0, 1, explodeT);
        for (int i = 0; i < Count; i++)
        {
            var b = broken[i]; if (b == null) continue;
            float k = i == shown ? e : 0f;
            foreach (var m in b.movers) if (m.t) m.t.localPosition = m.home + m.off * k;
        }
        if (cam && shown >= 0 && baseDist > 0) { cam.transform.localPosition = ViewDir * baseDist * (1f + 0.42f * e); cam.transform.LookAt(root.position); }
    }

    // a part known by its name, else Receiver (the rest is cut along the gun): the magazine, the optics and their mounts,
    // the rifle's suppressor (with the muzzle) and its barrel clamp with the laser or the light (with the fore-end)
    static Part NameKind(string name)
    {
        var n = name.ToLowerInvariant();
        if (n.StartsWith("magazine")) return Part.Magazine;
        if (n.StartsWith("optic") || n.Contains("rifle optics") || n.Contains("rifle mount") || n.Contains("scope") || n.Contains("pso") || n.Contains("g36 sights")) return Part.Optic;
        if (n == "rifle suppressor") return Part.Muzzle;
        if (n == "rifle side clamp") return Part.Fore;
        return Part.Receiver;
    }
    static Part ByName(Transform t, Transform holder)
    {
        for (var x = t; x && x != holder; x = x.parent) { var k = NameKind(x.name); if (k != Part.Receiver) return k; }
        return Part.Receiver;
    }
    // the outermost node of that kind: it moves, and all in it with it
    static Transform NamedNode(Transform t, Transform holder, Part p)
    {
        Transform best = null;
        for (var x = t; x && x != holder; x = x.parent) if (NameKind(x.name) == p) best = x;
        return best ? best : t;
    }

    static Breakdown Break(int i)
    {
        var holder = model[i]; var b = new Breakdown(); for (int k = 0; k < PartCount; k++) b.parts[k] = new List<Renderer>();
        var (def, _) = WeaponCatalog.Get().ByEntry(i);
        var cuts = def && def.explodeCuts != Vector3.zero ? def.explodeCuts : new Vector3(0.30f, 0.62f, 0.93f);
        var bx = box[i]; float L = Mathf.Max(0.2f, bx.size.z), z0 = bx.min.z, zS = z0 + L * cuts.x, zF = z0 + L * cuts.y, zM = z0 + L * cuts.z;
        Part Region(float z) => z < zS ? Part.Stock : z > zM ? Part.Muzzle : z > zF ? Part.Fore : Part.Receiver;
        Vector3 Off(Part p) => p switch
        {
            Part.Stock => new Vector3(0, 0, -0.13f * L), Part.Fore => new Vector3(0, 0, 0.10f * L), Part.Muzzle => new Vector3(0, 0, 0.21f * L),
            Part.Magazine => new Vector3(0, -0.13f * L, 0.02f * L), Part.Optic => new Vector3(0, 0.085f * L, 0), _ => Vector3.zero
        };
        var moverOf = new Dictionary<Transform, Part>();
        var toHolder = holder.worldToLocalMatrix;
        foreach (var r in holder.GetComponentsInChildren<MeshRenderer>(true))
        {
            var named = ByName(r.transform, holder);
            if (named != Part.Receiver) { var node = NamedNode(r.transform, holder, named); moverOf[node] = named; b.parts[(int)named].Add(r); continue; }
            var mf = r.GetComponent<MeshFilter>(); var mesh = mf ? mf.sharedMesh : null;
            if (!mesh) continue;
            // where its pieces lie along the gun
            var M = toHolder * r.transform.localToWorldMatrix;
            if (!mesh.isReadable)
            {
                var c = holder.InverseTransformPoint(r.bounds.center); var p = Region(c.z);
                if (p != Part.Receiver) moverOf[r.transform] = p; b.parts[(int)p].Add(r); continue;
            }
            var v = mesh.vertices; var zs = new float[v.Length];
            for (int k = 0; k < v.Length; k++) zs[k] = M.MultiplyPoint3x4(v[k]).z;
            var lists = new List<int>[PartCount, mesh.subMeshCount]; var used = new bool[PartCount];
            for (int sm = 0; sm < mesh.subMeshCount; sm++)
            {
                var tri = mesh.GetTriangles(sm);
                for (int k = 0; k + 2 < tri.Length; k += 3)
                {
                    var p = Region((zs[tri[k]] + zs[tri[k + 1]] + zs[tri[k + 2]]) / 3f);
                    (lists[(int)p, sm] ??= new List<int>()).AddRange(new[] { tri[k], tri[k + 1], tri[k + 2] }); used[(int)p] = true;
                }
            }
            int nUsed = 0; for (int k = 0; k < PartCount; k++) if (used[k]) nUsed++;
            if (nUsed <= 1)
            {
                Part only = Part.Receiver; for (int k = 0; k < PartCount; k++) if (used[k]) only = (Part)k;
                if (only != Part.Receiver) moverOf[r.transform] = only; b.parts[(int)only].Add(r); continue;
            }
            // cut: a copy of the mesh for each part with only that part's triangles, the original hidden
            for (int k = 0; k < PartCount; k++)
            {
                if (!used[k]) continue;
                var pm = Object.Instantiate(mesh); pm.name = mesh.name + " (" + (Part)k + ")";
                for (int sm = 0; sm < mesh.subMeshCount; sm++) pm.SetTriangles(lists[k, sm] ?? new List<int>(), sm, false);
                // its own bounds, from its own triangles: the label falls on this piece, not on the whole gun's middle
                Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity;
                for (int sm = 0; sm < mesh.subMeshCount; sm++) if (lists[k, sm] != null) foreach (var ix in lists[k, sm]) { lo = Vector3.Min(lo, v[ix]); hi = Vector3.Max(hi, v[ix]); }
                pm.bounds = new Bounds((lo + hi) * 0.5f, hi - lo);
                var g = new GameObject("part " + (Part)k); g.transform.SetParent(r.transform, false);
                g.AddComponent<MeshFilter>().sharedMesh = pm;
                var nr = g.AddComponent<MeshRenderer>(); nr.sharedMaterials = r.sharedMaterials; nr.shadowCastingMode = r.shadowCastingMode;
                b.parts[k].Add(nr);
                if (k != (int)Part.Receiver) moverOf[g.transform] = (Part)k;
            }
            r.enabled = false;
        }
        // a node inside another that moves goes with it: moved once
        foreach (var kv in moverOf)
        {
            bool inner = false;
            for (var x = kv.Key.parent; x && x != holder; x = x.parent) if (moverOf.ContainsKey(x)) { inner = true; break; }
            if (inner) continue;
            var t = kv.Key; var off = Off(kv.Value);
            var local = t.parent ? t.parent.InverseTransformVector(holder.TransformVector(off)) : off;
            b.movers.Add(new Mover { t = t, home = t.localPosition, off = local, part = kv.Value });
        }
        return b;
    }

    // ---- where each label points: a point ON the part's own surface, not the middle of its pieces' boxes (the middle
    // of a fore-end and its bipod was a point in the air beside the legs). For the long parts - stock, receiver,
    // fore-end, muzzle - the vertex nearest to the bore line at three places along the part (its middle, a third
    // in from each end), on the side the camera sees; for the magazine and the optic the same at their own middle
    // height. Each kept as a vertex of a mesh on its own transform, so it rides the part when it is drawn apart.
    // Worked out again only when the part's shown pieces change (another optic, the suppressor put on).
    public const int AnchorCount = 3;
    static readonly Transform[,] anchorT = new Transform[PartCount, AnchorCount];
    static readonly Vector3[,] anchorP = new Vector3[PartCount, AnchorCount];
    static readonly int[] anchorKey = new int[PartCount]; static int anchorShown = -1; static Transform anchorMuzzle;
    static readonly List<Vector3> av = new List<Vector3>(); static readonly List<int> ai = new List<int>();
    static readonly float[] anchorF = { 0.5f, 0.3f, 0.7f };
    // the stock: toward its butt and at its own middle height (a buffer tube at the bore is the receiver's end to the eye)
    static readonly float[] anchorStockF = { 0.35f, 0.2f, 0.5f };

    static void Anchors()
    {
        var b = broken[shown]; var holder = model[shown];
        if (anchorShown != shown) { anchorShown = shown; for (int k = 0; k < PartCount; k++) anchorKey[k] = 0; anchorMuzzle = GunFactory.Find(holder, "Muzzle"); }
        var toHolder = holder.worldToLocalMatrix;
        float boreY = anchorMuzzle ? holder.InverseTransformPoint(anchorMuzzle.position).y : 0f;
        for (int k = 0; k < PartCount; k++)
        {
            int key = 17;
            foreach (var r in b.parts[k]) if (r && r.enabled && r.gameObject.activeInHierarchy) key = key * 31 + r.GetHashCode();
            if (key == anchorKey[k]) continue;
            anchorKey[k] = key;
            for (int c = 0; c < AnchorCount; c++) anchorT[k, c] = null;
            // the part's extent from the vertices of its triangles (a cut piece keeps all the mesh's vertices)
            Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity; Renderer biggest = null; float bigV = -1;
            foreach (var r in b.parts[k])
            {
                if (!r || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                var mf = r.GetComponent<MeshFilter>(); var mesh = mf ? mf.sharedMesh : null;
                float vol = r.bounds.size.x * r.bounds.size.y * r.bounds.size.z; if (vol > bigV) { bigV = vol; biggest = r; }
                if (!mesh || !mesh.isReadable) continue;
                var M = toHolder * r.transform.localToWorldMatrix; mesh.GetVertices(av);
                for (int sm = 0; sm < mesh.subMeshCount; sm++) { mesh.GetIndices(ai, sm); foreach (int i in ai) { var q = M.MultiplyPoint3x4(av[i]); lo = Vector3.Min(lo, q); hi = Vector3.Max(hi, q); } }
            }
            if (!biggest) continue;
            if (lo.x > hi.x) { for (int c = 0; c < AnchorCount; c++) { anchorT[k, c] = biggest.transform; anchorP[k, c] = biggest.transform.InverseTransformPoint(biggest.bounds.center); } continue; }
            bool lengthwise = k != (int)Part.Magazine && k != (int)Part.Optic;
            var ideal = new Vector3[AnchorCount]; var best = new float[AnchorCount];
            for (int c = 0; c < AnchorCount; c++)
            {
                bool stock = k == (int)Part.Stock;
                float y = lengthwise && !stock ? Mathf.Clamp(boreY, lo.y, hi.y) : (lo.y + hi.y) * 0.5f;
                ideal[c] = new Vector3(hi.x, y, Mathf.Lerp(lo.z, hi.z, stock ? anchorStockF[c] : anchorF[c])); best[c] = float.MaxValue;
            }
            foreach (var r in b.parts[k])
            {
                if (!r || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                var mf = r.GetComponent<MeshFilter>(); var mesh = mf ? mf.sharedMesh : null;
                if (!mesh || !mesh.isReadable) continue;
                var M = toHolder * r.transform.localToWorldMatrix; mesh.GetVertices(av);
                for (int sm = 0; sm < mesh.subMeshCount; sm++)
                {
                    mesh.GetIndices(ai, sm);
                    foreach (int i in ai)
                    {
                        var q = M.MultiplyPoint3x4(av[i]);
                        for (int c = 0; c < AnchorCount; c++)
                        {
                            float dx = (q.x - ideal[c].x) * 0.35f, dy = q.y - ideal[c].y, dz = q.z - ideal[c].z, d = dx * dx + dy * dy + dz * dz;
                            if (d < best[c]) { best[c] = d; anchorT[k, c] = r.transform; anchorP[k, c] = av[i]; }
                        }
                    }
                }
            }
        }
    }

    /// <summary>Where each part's label points in its picture (0..1 across and up): AnchorCount places on the part's own
    /// surface, the first the preferred; NaN for a part the weapon on show has not (or not now).</summary>
    public static void PartAnchors(Vector2[,] res)
    {
        for (int k = 0; k < PartCount; k++) for (int c = 0; c < AnchorCount; c++) res[k, c] = new Vector2(float.NaN, float.NaN);
        if (!cam || shown < 0 || broken[shown] == null) return;
        Anchors();
        for (int k = 0; k < PartCount; k++)
            for (int c = 0; c < AnchorCount; c++)
            {
                var t = anchorT[k, c]; if (!t || !t.gameObject.activeInHierarchy) continue;
                var v = cam.WorldToViewportPoint(t.TransformPoint(anchorP[k, c])); res[k, c] = new Vector2(v.x, v.y);
            }
    }

    /// <summary>The box each part covers in the picture (0..1, y up): for keeping the leader lines off the other parts.
    /// Empty (zero size) for a part not shown.</summary>
    public static void PartRects(Rect[] res)
    {
        for (int k = 0; k < PartCount; k++) res[k] = Rect.zero;
        if (!cam || shown < 0 || broken[shown] == null) return;
        for (int k = 0; k < PartCount; k++)
        {
            float x0 = 2, y0 = 2, x1 = -1, y1 = -1;
            foreach (var r in broken[shown].parts[k])
            {
                if (!r || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                var bb = r.bounds;
                for (int c = 0; c < 8; c++)
                {
                    var w = new Vector3((c & 1) == 0 ? bb.min.x : bb.max.x, (c & 2) == 0 ? bb.min.y : bb.max.y, (c & 4) == 0 ? bb.min.z : bb.max.z);
                    var v = cam.WorldToViewportPoint(w); x0 = Mathf.Min(x0, v.x); x1 = Mathf.Max(x1, v.x); y0 = Mathf.Min(y0, v.y); y1 = Mathf.Max(y1, v.y);
                }
            }
            if (x1 > x0) res[k] = Rect.MinMaxRect(x0, y0, x1, y1);
        }
    }
}
