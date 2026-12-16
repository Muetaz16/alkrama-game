using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// EVERY MODEL ADDED FROM NOW ON, BROUGHT TO THE GAME'S STANDARD BY ITSELF (owner, 16 Dec 2026: "people - weapons - cars - buildings
// ... active by itself at the first model added"). Put a model (.glb .gltf .fbx .obj .dae .blend) anywhere under Assets - best in
// Assets/Benghazi/Incoming/People, Weapons, Cars or Buildings, which says what it is - and when Unity has imported it this makes, beside
// it, <name>_Ready/:
//   <name>.prefab                        the one to use: its real size, feet on the ground, light probes, shadows, mesh LODs, collider
//   <material>_base / _normal / _ms.png  the game's three sheets (metal R, occlusion G, smoothness A), 1K, 2K or 4K by what the source holds
//   <material>.mat                       URP Lit as the game's own materials are set, with the second detail normal
//   report.txt                           what was found and what was done, line by line
// What is done to it: hard faceting smoothed (edges past the kind's angle kept), tangents made; the shade of its own shape baked by
// rays (occlusion); relief drawn from the colour where there is no normal map; cavities darkened, the edges of painted metal worn; blacks,
// whites, middle and saturation brought inside the range the game's finished sheets measure; smoothness inside the kind's range, so nothing
// shines that should not. The lighting needs nothing per model: probes, sun, sky, dew and the men's skin find it by its materials.
//
// The model file's own data is never changed, nor anything that was in the project before: those are written down in
// ProjectSettings/AssetStandard.txt (by guid, so a file may be moved). A model is done once; "Do the selected models again" repeats it.
// The numbers are in Assets/Editor/AssetStandard.asset (AssetStandardProfile). Docs/graphics/asset-standard.md
// AssetStandardSheets.cs holds the pixel and ray work.
public static partial class AssetStandard
{
    const string Record = "ProjectSettings/AssetStandard.txt", ProfilePath = "Assets/Editor/AssetStandard.asset", Menu = "Benghazi/Asset standard/";
    static readonly string[] Ext = { ".glb", ".gltf", ".fbx", ".obj", ".dae", ".blend" };
    // folders with a pipeline of their own, which already brings what it makes to the game's standard
    static readonly string[] Own = { "Assets/_MeshyTmp/", "Assets/ThirdParty/", "Assets/Benghazi/Models/StreetPack/", "Assets/Benghazi/Models/CityOSM/", "Assets/Benghazi/Models/Wildlife/", "Assets/Benghazi/Characters/Soldier/", "Assets/Benghazi/Characters/Player/", "_Ready/" };
    static readonly string[] Incoming = { "People", "Weapons", "Cars", "Buildings", "Props" };

    // ---------------------------------------------------------------------------------------- when
    static bool Auto => !Application.isBatchMode || Environment.CommandLine.Contains("-assetstandard");
    static bool queued, working;
    [InitializeOnLoadMethod] static void AtStart() { if (Auto) Queue(); }          // (what was added while the editor was shut)
    static void Queue() { if (queued) return; queued = true; EditorApplication.delayCall += () => { queued = false; ProcessNew(); }; }
    // (only the "after everything" callback: one before each model or texture would make Unity import the whole project again)
    class Watch : AssetPostprocessor
    {
        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] from) { if (Auto && !working && imported.Any(Ours)) Queue(); }
    }
    static bool IsModel(string p) => Ext.Contains(Path.GetExtension(p).ToLowerInvariant());
    static bool Ours(string p) => p.StartsWith("Assets/") && IsModel(p) && !Own.Any(p.Contains);

    static HashSet<string> Known() => new HashSet<string>(File.ReadAllLines(Record).Where(l => l.Length > 32 && l[0] != '#').Select(l => l.Substring(0, 32)));

    [MenuItem(Menu + "Count everything here now as done")]
    public static void Baseline()
    {
        var sb = new StringBuilder("# The models AssetStandard.cs has seen (guid, what was done). A model not written here is new: it is brought to the standard.\n"); int n = 0;
        foreach (var p in AssetDatabase.GetAllAssetPaths().Where(Ours).OrderBy(x => x)) { sb.Append(AssetDatabase.AssetPathToGUID(p)).Append(" before ").Append(p).Append('\n'); n++; }
        File.WriteAllText(Record, sb.ToString()); Debug.Log($"[standard] {n} models already in the project written down: they stay as they are");
        Profile();
        foreach (var f in Incoming) Folder("Assets/Benghazi/Incoming/" + f);
        AssetDatabase.SaveAssets();
    }
    static void Folder(string p)
    {
        if (AssetDatabase.IsValidFolder(p)) return;
        int i = p.LastIndexOf('/'); Folder(p.Substring(0, i)); AssetDatabase.CreateFolder(p.Substring(0, i), p.Substring(i + 1));
    }
    static AssetStandardProfile Profile()
    {
        var p = AssetDatabase.LoadAssetAtPath<AssetStandardProfile>(ProfilePath); if (p) return p;
        p = ScriptableObject.CreateInstance<AssetStandardProfile>(); AssetDatabase.CreateAsset(p, ProfilePath); return p;
    }

    /// <summary>Every model not written down yet. By itself after an import and when the editor opens; the build calls it too.</summary>
    [MenuItem(Menu + "Bring new models to the standard now")]
    public static void ProcessNew()
    {
        if (working || EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (!File.Exists(Record)) { Baseline(); return; }
        if (!Profile().automatic) return;
        var known = Known();
        var fresh = AssetDatabase.GetAllAssetPaths().Where(Ours).Where(p => !known.Contains(AssetDatabase.AssetPathToGUID(p))).ToArray();
        if (fresh.Length > 0) Run(fresh);
    }
    [MenuItem(Menu + "Do the selected models again")]
    static void Again() => Run(Selection.objects.Select(AssetDatabase.GetAssetPath).Where(IsModel).Distinct().ToArray());

    public static void Run(string[] paths)
    {
        working = true;
        try
        {
            for (int i = 0; i < paths.Length; i++)
            {
                var p = paths[i]; string what; var sw = System.Diagnostics.Stopwatch.StartNew();
                if (!Application.isBatchMode) EditorUtility.DisplayProgressBar("To the game's standard", Path.GetFileName(p), (float)i / paths.Length);
                // (a model that fails is written down too, or it would be tried again at every import; its line says so and the menu repeats it)
                try { what = new Job(p, Profile()).Do(); }
                catch (Exception e) { Debug.LogException(e); Debug.LogError($"[standard] {p} could not be finished: {e.Message}. The model is as it came; mend it and use {Menu}Do the selected models again"); what = "failed"; }
                File.AppendAllText(Record, $"{AssetDatabase.AssetPathToGUID(p)} {what} {p}\n"); Debug.Log($"[standard] {p}: {what} in {sw.Elapsed.TotalSeconds:F0} s");
            }
            AssetDatabase.SaveAssets();
        }
        finally { working = false; if (!Application.isBatchMode) EditorUtility.ClearProgressBar(); }
    }

    // ---------------------------------------------------------------------------------------- one model
    // what the maker gave one material; met / smooth -1: nothing was said
    class Src
    {
        public string name; public Pic baseMap, normal, mr, metal, rough, gloss, occ, emis; public Color col = Color.white, emit = Color.black; public float met = -1f, smooth = -1f;
        public int alpha; public float cut = 0.5f; public Vector2 tile = Vector2.one, offset = Vector2.zero;      // (alpha 0 solid, 1 cut out, 2 see-through; col linear)
    }

    partial class Job
    {
        readonly string path, dir, name; readonly AssetStandardProfile prof; readonly StringBuilder log = new StringBuilder(); AssetStandardProfile.Kind k;
        readonly Dictionary<Material, Material> made = new Dictionary<Material, Material>(); readonly HashSet<string> names = new HashSet<string>();
        Dictionary<string, Src> gltf;
        public Job(string p, AssetStandardProfile pr) { path = p; prof = pr; name = Safe(Path.GetFileNameWithoutExtension(p)); dir = Path.GetDirectoryName(p).Replace('\\', '/') + "/" + name + "_Ready"; }
        void L(string s) => log.Append(s).Append('\n');
        static string Safe(string s) { var b = new StringBuilder(); foreach (var c in s) b.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_'); return b.Length == 0 ? "model" : b.ToString(); }

        public string Do()
        {
            if (AssetImporter.GetAtPath(path) is ModelImporter mi)
            {
                bool ch = false;
                if (!mi.isReadable) { mi.isReadable = true; ch = true; }
                if (mi.meshCompression != ModelImporterMeshCompression.Off) { mi.meshCompression = ModelImporterMeshCompression.Off; ch = true; }
                if (mi.importTangents != ModelImporterTangents.CalculateMikk) { mi.importTangents = ModelImporterTangents.CalculateMikk; ch = true; }
                if (ch) mi.SaveAndReimport();
            }
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path); if (!model) throw new Exception("Unity made no object of it");
            if (!model.GetComponentsInChildren<Renderer>(true).Any(r => MeshOf(r))) return "no mesh (a clip), left:";
            var go = Object.Instantiate(model); GameObject root = null;
            try
            {
                go.transform.SetPositionAndRotation(Vector3.zero, model.transform.rotation);
                var rends = go.GetComponentsInChildren<Renderer>(true).Where(r => MeshOf(r)).ToArray(); long all = rends.Sum(r => Tris(MeshOf(r)));
                var box = BoxOf(rends); bool skinned = rends.Any(r => r is SkinnedMeshRenderer s && s.bones.Length > 8);
                L(path); k = Classify(box, skinned); L($"kind: {k.name}; {rends.Length} renderers, {all} triangles");
                Folder(dir);
                float scale = Size(box); string ext = Path.GetExtension(path).ToLowerInvariant();
                gltf = ext == ".glb" || ext == ".gltf" ? Gltf.Read(path, L) : null;

                // the shapes: smoothed, with tangents; kept in one file
                var meshes = new Dictionary<Mesh, Mesh>(); string mp = $"{dir}/{name}_meshes.asset"; bool first = true;
                AssetDatabase.DeleteAsset(mp);      // (this tool's own file, from an earlier go at the same model)
                foreach (var r in rends)
                {
                    var m = MeshOf(r);
                    if (!meshes.TryGetValue(m, out var n))
                    {
                        n = Lighter(Shape(m, r is SkinnedMeshRenderer), r is SkinnedMeshRenderer, all); meshes[m] = n;
                        if (first) { AssetDatabase.CreateAsset(n, mp); first = false; } else AssetDatabase.AddObjectToAsset(n, mp);
                    }
                    if (r is SkinnedMeshRenderer s) s.sharedMesh = n; else r.GetComponent<MeshFilter>().sharedMesh = n;
                }

                // the surfaces: each material once, over every face that wears it
                var uses = new Dictionary<Material, List<(Renderer r, int sub)>>(); var order = new List<Material>();
                foreach (var r in rends)
                {
                    var ms = r.sharedMaterials; int subs = MeshOf(r).subMeshCount;
                    for (int i = 0; i < ms.Length; i++)
                    {
                        if (!ms[i]) continue;
                        if (!uses.TryGetValue(ms[i], out var l)) { uses[ms[i]] = l = new List<(Renderer, int)>(); order.Add(ms[i]); }
                        l.Add((r, Mathf.Min(i, subs - 1)));
                    }
                }
                using (var rays = new Rays(rends, box.size.magnitude))
                    foreach (var m in order) made[m] = Surface(m, uses[m], rays, scale);

                foreach (var r in rends)
                {
                    r.sharedMaterials = r.sharedMaterials.Select(m => m ? made[m] : m).ToArray();
                    // the light on it: the city's probes, the street's reflections, shadows both ways
                    r.lightProbeUsage = LightProbeUsage.BlendProbes; r.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes; r.shadowCastingMode = ShadowCastingMode.On; r.receiveShadows = true;
                    if (!(r is MeshRenderer mr)) continue;
                    if (k.isStatic) GameObjectUtility.SetStaticEditorFlags(r.gameObject, StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.BatchingStatic | StaticEditorFlags.ReflectionProbeStatic);
                    mr.receiveGI = ReceiveGI.LightProbes;
                    if (k.collider && !r.GetComponent<Collider>()) r.gameObject.AddComponent<MeshCollider>().sharedMesh = MeshOf(r);
                }

                root = new GameObject(name); go.name = "Model"; go.transform.SetParent(root.transform, false); go.transform.localScale *= scale;
                if (k.name != "weapon") go.transform.localPosition = new Vector3(-box.center.x, -box.min.y, -box.center.z) * scale;      // (on its feet, in the middle; a gun keeps its maker's pivot)
                PrefabUtility.SaveAsPrefabAsset(root, $"{dir}/{name}.prefab", out bool ok); if (!ok) throw new Exception("the prefab was not written");
                File.WriteAllText($"{dir}/report.txt", log.ToString()); AssetDatabase.ImportAsset($"{dir}/report.txt");
                return $"done as {k.name}, {order.Count} materials:";
            }
            finally { if (root) Object.DestroyImmediate(root); if (go) Object.DestroyImmediate(go); }
        }

        static Mesh MeshOf(Renderer r) => r is SkinnedMeshRenderer s ? s.sharedMesh : r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var f) ? f.sharedMesh : null;
        static long Tris(Mesh m) { long n = 0; for (int i = 0; i < m.subMeshCount; i++) n += m.GetIndexCount(i) / 3; return n; }
        static Bounds BoxOf(Renderer[] rs) { var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b; }
        static string[] Words(string s) => Regex.Split(Regex.Replace(s, "([a-z])([A-Z])", "$1 $2").ToLowerInvariant(), @"[^\p{L}\p{Nd}]+").Where(x => x.Length > 1).ToArray();

        // what it is: the folder says it, else its name, else its shape
        AssetStandardProfile.Kind Classify(Bounds b, bool skinned)
        {
            AssetStandardProfile.Kind Named(string s)
            {
                var ws = Words(s).SelectMany(x => new[] { x, x.TrimEnd("0123456789".ToCharArray()) }).ToArray();
                return prof.kinds.FirstOrDefault(q => q.words.Any(w => ws.Any(x => x == w || x == w + "s")));
            }
            var parts = path.Split('/');
            for (int i = parts.Length - 2; i > 0; i--) { var q = Named(parts[i]); if (q != null) { L($"known by its folder, {parts[i]}"); return q; } }
            var byName = Named(Path.GetFileNameWithoutExtension(path)); if (byName != null) { L("known by its name"); return byName; }
            AssetStandardProfile.Kind K(string n) => prof.kinds.First(q => q.name == n);
            L("not named: known by its shape and size (put it in Incoming/People, Weapons, Cars or Buildings to be sure)");
            if (skinned) return K("person");
            float h = b.size.y, wide = Mathf.Max(b.size.x, b.size.z), thin = Mathf.Min(b.size.x, b.size.z), l = Mathf.Max(h, wide);
            if (l > 9f) return K("building");
            if (h > 1.5f * wide && h > 1.4f && h < 2.3f) return K("person");
            if (l > 2.5f && h < 0.6f * l && thin > 0.25f * l) return K("vehicle");
            if (l < 1.6f && thin < 0.2f * l && h < 0.5f * l) return K("weapon");
            return K("prop");
        }

        // its real size: as it came if that can be, else another unit (millimetres, centimetres, inches), else the kind's usual
        float Size(Bounds b)
        {
            float l = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)); if (l < 1e-6f) throw new Exception("it has no size");
            if (l >= k.sizeMin && l <= k.sizeMax) { L($"size: {l:F2} m, as it came"); return 1f; }
            float best = 0f, off = 1e9f;
            foreach (var f in new[] { 0.001f, 0.01f, 0.0254f, 100f, 1000f })
            {
                float s = l * f; if (s < k.sizeMin || s > k.sizeMax) continue;
                float d = Mathf.Abs(Mathf.Log(s / k.sizeTypical)); if (d < off) { off = d; best = f; }
            }
            // (a generator's model is one or two units long whatever it is: feet or tenths would "fit" it by chance - a gun 0.58 m long - so they are not tried, and a unit is believed only if it lands near the usual size)
            if (best > 0f && off < 0.7f) { L($"size: {l:F3} units, another unit: x{best} = {l * best:F2} m"); return best; }
            L($"size: {l:F3} units fits no unit; set to {k.sizeTypical} m, the usual for a {k.name} - CHECK IT"); return k.sizeTypical / l;
        }

        // ------------------------------------------------------------------------------------ the shape
        Mesh Shape(Mesh src, bool skinned)
        {
            if (!src.isReadable) throw new Exception($"the mesh {src.name} cannot be read (Read/Write off)");
            var m = Object.Instantiate(src); m.name = Safe(src.name); for (int i = 0; i < m.subMeshCount; i++) if (m.GetTopology(i) != MeshTopology.Triangles) return m;
            var v = m.vertices; var n = m.normals; var t = m.triangles; bool had = n.Length == v.Length; if (t.Length == 0) return m;
            // the faces at each place (welded at a hundred-thousandth of its size)
            float q = Mathf.Max(m.bounds.size.magnitude * 1e-5f, 1e-7f); var at = new Dictionary<Vector3Int, int>(v.Length); var id = new int[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                var c = new Vector3Int(Mathf.RoundToInt(v[i].x / q), Mathf.RoundToInt(v[i].y / q), Mathf.RoundToInt(v[i].z / q));
                if (!at.TryGetValue(c, out id[i])) { id[i] = at.Count; at[c] = id[i]; }
            }
            int F = t.Length / 3; var fn = new Vector3[F]; var deg = new float[t.Length]; var first = new int[at.Count + 1];
            for (int f = 0; f < F; f++)
            {
                Vector3 a = v[t[f * 3]], b = v[t[f * 3 + 1]], c = v[t[f * 3 + 2]]; var cr = Vector3.Cross(b - a, c - a) / (q * q); fn[f] = cr.sqrMagnitude > 1e-12f ? cr / cr.magnitude : Vector3.zero;
                for (int j = 0; j < 3; j++) { var o = v[t[f * 3 + j]]; deg[f * 3 + j] = Vector3.Angle((v[t[f * 3 + (j + 1) % 3]] - o) / q, (v[t[f * 3 + (j + 2) % 3]] - o) / q); first[id[t[f * 3 + j]] + 1]++; }
            }
            for (int i = 0; i < at.Count; i++) first[i + 1] += first[i];
            var fill = (int[])first.Clone(); var corners = new int[t.Length]; for (int c = 0; c < t.Length; c++) corners[fill[id[t[c]]]++] = c;
            float cos = Mathf.Cos(k.smoothAngle * Mathf.Deg2Rad); var sm = new Vector3[v.Length]; long soft = 0, flat = 0;
            for (int c = 0; c < t.Length; c++)
            {
                var me = fn[c / 3]; if (me == Vector3.zero) continue; var sum = Vector3.zero; int p = id[t[c]]; bool bends = false;
                for (int j = first[p]; j < first[p + 1]; j++) { var o = fn[corners[j] / 3]; float d = Vector3.Dot(me, o); if (d < cos) continue; sum += o * deg[corners[j]]; if (d < 0.9995f) bends = true; }
                sum = sum.normalized; sm[t[c]] += sum * deg[c];
                if (had && bends) { soft++; if (Vector3.Dot(n[t[c]], me) > 0.9998f && Vector3.Dot(sum, me) < 0.9997f) flat++; }
            }
            bool bad = !had || n.Count(x => !(x.sqrMagnitude > 0.25f)) > v.Length / 200, faceted = soft > 60 && flat > soft * 0.6f;
            if (bad || faceted)
            {
                for (int i = 0; i < v.Length; i++) sm[i] = sm[i].sqrMagnitude > 1e-12f ? sm[i] / sm[i].magnitude : had && n[i].sqrMagnitude > 0.1f ? n[i] : Vector3.up;
                m.normals = sm; L($"  {m.name}: {(bad ? "no usable normals" : $"faceted ({100 * flat / soft} % of its soft corners)")} -> smoothed, edges past {k.smoothAngle} deg kept");
            }
            if (m.uv.Length == v.Length && (bad || faceted || m.tangents.Length != v.Length)) m.RecalculateTangents();
            m.RecalculateBounds();
            return m;
        }

        // a shape heavier than the kind may be (a raw scan: a car of 888,000 triangles) starts from one of its own lighter levels, its normal
        // map still holding what went; then the levels for the distance
        Mesh Lighter(Mesh m, bool skinned, long all)
        {
            long F = Tris(m), may = (long)(k.maxTriangles * (double)F / Math.Max(all, 1)); if (F <= 2000 || m.blendShapeCount > 0 || Enumerable.Range(0, m.subMeshCount).Any(i => m.GetTopology(i) != MeshTopology.Triangles)) return m;
            try
            {
                if (all > k.maxTriangles)
                {
                    var lod = Object.Instantiate(m); MeshLodUtility.GenerateMeshLods(lod, 7); int lv = 0, subs = m.subMeshCount; int[][] ts = null; long now = F;
                    while (now > may && lv + 1 < lod.lodCount) { lv++; ts = Enumerable.Range(0, subs).Select(i => lod.GetTriangles(i, lv, true)).ToArray(); now = ts.Sum(x => (long)x.Length) / 3; }
                    Object.DestroyImmediate(lod);
                    if (ts != null && now > 0)
                    {
                        if (skinned) { for (int i = 0; i < subs; i++) m.SetTriangles(ts[i], i); }      // (its points stay: the bones hold on to them)
                        else
                        {
                            var to = new int[m.vertexCount]; var keep = new List<int>(); foreach (var t in ts) for (int i = 0; i < t.Length; i++) { if (to[t[i]] == 0) { keep.Add(t[i]); to[t[i]] = keep.Count; } t[i] = to[t[i]] - 1; }
                            T[] Of<T>(T[] a) => a.Length == to.Length ? keep.Select(i => a[i]).ToArray() : new T[0];
                            var o = new Mesh { name = m.name, indexFormat = keep.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16, vertices = Of(m.vertices), normals = Of(m.normals), tangents = Of(m.tangents), uv = Of(m.uv), uv2 = Of(m.uv2), colors32 = Of(m.colors32), subMeshCount = subs };
                            for (int i = 0; i < subs; i++) o.SetTriangles(ts[i], i); o.RecalculateBounds(); Object.DestroyImmediate(m); m = o;
                        }
                        L($"  {m.name}: {F} triangles, too many for a {k.name} -> {now}"); F = now;
                    }
                }
                if (!skinned) { MeshLodUtility.GenerateMeshLods(m, 5); L($"  {m.name}: {F} triangles, {m.lodCount} levels of detail"); }
            }
            catch (Exception e) { L($"  {m.name}: no levels of detail ({e.Message})"); }
            return m;
        }
    }
}
