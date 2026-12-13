// Turns the AK of the Stein Games "Classic Weapons Pack" (CC0) into the rifle the game holds.
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod WeaponImport.Run
// The pack's rifle is one skinned mesh on a skeleton (magazine, slide, trigger, selector ...). The game wants
// plain meshes under named nodes it can move and copy: "Magazine" (swapped in a reload, and cloned for the fresh
// one), "Bolt/handle" (the charging handle), "Muzzle", "Sight", "Eject", "GripL". So the mesh is baked and cut up by
// the bone each triangle hangs on, brought to the size and place of the rifle the game was tuned for (magazine
// well and muzzle where they were, so the hands still meet it), and saved as Resources/Guns/ak_stein.prefab.
// Its textures are repacked for URP: metal in red and smoothness in alpha of one map, occlusion in another.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class WeaponImport
{
    const string Dir = "Assets/Benghazi/Models/Weapons/Stein/AK47", Out = "Assets/Resources/Guns";
    // the pack's rifle is drawn larger than life (1.03 m over all; an AK-47 is 0.88 m)
    // and placed so that its pistol grip, the underside of its handguard and its butt plate are where those of the
    // rifle the hands were set up for are (measured from both: see ../unity_shots_urp/weapon_profile.txt)
    const float Scale = 0.855f; static readonly Vector3 Shift = new(0f, -0.021f, 0.014f);

    public static void Run()
    {
        var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(Dir + "/SKM_AK47.fbx");
        if (!fbx) { Debug.LogError("[weapon] " + Dir + "/SKM_AK47.fbx is missing"); EditorApplication.Exit(1); return; }
        var mi = (ModelImporter)AssetImporter.GetAtPath(Dir + "/SKM_AK47.fbx");
        if (!mi.isReadable) { mi.isReadable = true; mi.SaveAndReimport(); fbx = AssetDatabase.LoadAssetAtPath<GameObject>(Dir + "/SKM_AK47.fbx"); }
        var mat = Materials(out var brass);

        var inst = Object.Instantiate(fbx); inst.transform.position = Vector3.zero; inst.transform.rotation = Quaternion.identity;
        // the big renderer is the rifle; the small one is an optic rail over the dust cover, which this rifle does not carry
        var sk = inst.GetComponentsInChildren<SkinnedMeshRenderer>(true).OrderByDescending(r => r.sharedMesh.triangles.Length).First();
        var src = sk.sharedMesh; var baked = new Mesh(); sk.BakeMesh(baked, true);
        var toWorld = sk.transform.localToWorldMatrix;
        Vector3 Fit(Vector3 world) => world * Scale + Shift;
        var v = baked.vertices.Select(p => Fit(toWorld.MultiplyPoint3x4(p))).ToArray();
        var n = baked.normals.Select(p => toWorld.MultiplyVector(p).normalized).ToArray();
        var tg = baked.tangents.Select(t => { var d = toWorld.MultiplyVector(new Vector3(t.x, t.y, t.z)).normalized; return new Vector4(d.x, d.y, d.z, t.w); }).ToArray();
        var uv = src.uv; var bw = src.boneWeights; var bones = sk.bones.Select(b => b ? b.name : "").ToArray();
        Vector3 Node(string name, Vector3 dflt) { var t = inst.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == name); return t ? Fit(t.position) : dflt; }
        Vector3 muzzle = Node("FX_FIRE", new Vector3(0, 0.07f, 0.63f)), slide = Node("SLIDE", new Vector3(0, 0.095f, 0.2f)), eject = Node("FX_CASING", new Vector3(0.03f, 0.075f, 0.143f)), front = Node("IRONSIGHT", new Vector3(0, 0.12f, 0.6f));

        // which part a triangle belongs to: by the bone it is weighted to most
        int Part(int vert) { string b = bones[bw[vert].boneIndex0]; return b.StartsWith("MAGAZINE") || b == "BULLET" ? 1 : b == "SLIDE" ? 2 : 0; }
        var groups = new Dictionary<(int part, int sub), List<int>>();
        for (int s = 0; s < src.subMeshCount; s++)
        {
            var t = src.GetTriangles(s);
            for (int k = 0; k < t.Length; k += 3)
            {
                int p = Part(t[k]); var key = (p, s);
                if (!groups.TryGetValue(key, out var l)) groups[key] = l = new List<int>();
                l.Add(t[k]); l.Add(t[k + 1]); l.Add(t[k + 2]);
            }
        }
        Directory.CreateDirectory(Out);
        const string meshPath = Out + "/ak_stein_meshes.asset"; AssetDatabase.DeleteAsset(meshPath);
        var holder = new Mesh { name = "ak_stein" }; AssetDatabase.CreateAsset(holder, meshPath);
        Mesh Make(int part, Vector3 origin, string name, out Material[] mats)
        {
            var subs = groups.Keys.Where(k => k.part == part).Select(k => k.sub).OrderBy(x => x).ToList(); mats = subs.Select(s => s == 0 ? mat : brass).ToArray();
            var map = new Dictionary<int, int>(); var nv = new List<Vector3>(); var nn = new List<Vector3>(); var nt = new List<Vector4>(); var nu = new List<Vector2>();
            var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 }; var tris = new List<int[]>();
            foreach (int s in subs)
            {
                var o = new List<int>();
                foreach (int i in groups[(part, s)])
                {
                    if (!map.TryGetValue(i, out int j)) { j = nv.Count; map[i] = j; nv.Add(v[i] - origin); nn.Add(n[i]); nt.Add(tg[i]); nu.Add(uv[i]); }
                    o.Add(j);
                }
                tris.Add(o.ToArray());
            }
            m.SetVertices(nv); m.SetNormals(nn); m.SetTangents(nt); m.SetUVs(0, nu); m.subMeshCount = tris.Count;
            for (int s = 0; s < tris.Count; s++) m.SetTriangles(tris[s], s);
            m.RecalculateBounds(); AssetDatabase.AddObjectToAsset(m, holder);
            return m;
        }
        var root = new GameObject("ak_stein");
        GameObject Child(Transform parent, string name, Vector3 at) { var g = new GameObject(name); g.transform.SetParent(parent, false); g.transform.localPosition = at; return g; }
        void Draw(GameObject g, Mesh m, Material[] mats) { g.AddComponent<MeshFilter>().sharedMesh = m; var r = g.AddComponent<MeshRenderer>(); r.sharedMaterials = mats; r.shadowCastingMode = ShadowCastingMode.Off; }
        Draw(Child(root.transform, "body", Vector3.zero), Make(0, Vector3.zero, "ak_stein_body", out var m0), m0);
        var magNode = Child(root.transform, "Magazine", Vector3.zero);
        var magMesh = Make(1, Vector3.zero, "ak_stein_mag", out var m1); Draw(Child(magNode.transform, "mag", Vector3.zero), magMesh, m1);
        // the charging handle: the part of the slide that stands out to the right of the receiver
        var slideMesh = Make(2, slide, "ak_stein_slide", out var m2);
        var sb = slideMesh.bounds; var handleAt = slide + new Vector3(sb.max.x - 0.008f, sb.center.y, sb.center.z);
        var bolt = Child(root.transform, "Bolt", slide); var handle = Child(bolt.transform, "handle", handleAt - slide);
        var ch = Child(bolt.transform, "charging handle", Vector3.zero); Draw(ch, slideMesh, m2);
        Child(root.transform, "Muzzle", muzzle);
        // the eye lines up on the rear sight, level with the top of the front sight post
        Child(root.transform, "Sight", new Vector3(0, front.y, 0.25f));          // the rear sight leaf
        Child(root.transform, "Eject", eject);
        Child(root.transform, "GripL", new Vector3(-0.03f, 0.04f, 0.32f));        // the side of the lower handguard
        const string prefab = Out + "/ak_stein.prefab"; AssetDatabase.DeleteAsset(prefab);
        PrefabUtility.SaveAsPrefabAsset(root, prefab);
        var all = root.GetComponentsInChildren<MeshFilter>().Select(f => f.sharedMesh).ToArray();
        var b = new Bounds(); bool any = false; foreach (var r in root.GetComponentsInChildren<Renderer>()) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
        Debug.Log($"[weapon] ak_stein.prefab: body {all[0].triangles.Length / 3} tris, magazine {magMesh.triangles.Length / 3} (bounds {magMesh.bounds.center:F3} size {magMesh.bounds.size:F3}), slide {slideMesh.triangles.Length / 3}; " +
                  $"over all {b.size.z:F3} m long, bounds centre {b.center:F3} size {b.size:F3}; muzzle {muzzle:F3}, slide {slide:F3}, handle {handleAt:F3}, front sight {front:F3}, eject {eject:F3}");
        File.WriteAllText("../unity_shots_urp/weapon_import.txt", $"magazine bounds centre {magMesh.bounds.center:F4} size {magMesh.bounds.size:F4} min {magMesh.bounds.min:F4} max {magMesh.bounds.max:F4}\nbody bounds min {all[0].bounds.min:F4} max {all[0].bounds.max:F4}\nmuzzle {muzzle:F4} slide {slide:F4} handle {handleAt:F4} front sight {front:F4} eject {eject:F4}\n");
        // the rifle's outline, slice by slice along its length: where the grip, the handguard and the stock are
        {
            var bv = all[0].vertices; var prof = new System.Text.StringBuilder("z      minY   maxY   halfWidth  (body without magazine and slide)\n");
            for (float z = -0.24f; z < 0.68f; z += 0.02f)
            {
                float lo = 9, hi = -9, wd = 0; int cnt = 0;
                foreach (var q in bv) if (q.z >= z && q.z < z + 0.02f) { lo = Mathf.Min(lo, q.y); hi = Mathf.Max(hi, q.y); wd = Mathf.Max(wd, Mathf.Abs(q.x)); cnt++; }
                if (cnt > 0) prof.Append($"{z,6:F2} {lo,6:F3} {hi,6:F3} {wd,6:F3}   {cnt}\n");
            }
            var sv = slideMesh.vertices; float sx = sv.Max(q => q.x), sz0 = sv.Where(q => q.x > sx - 0.012f).Min(q => q.z), sz1 = sv.Where(q => q.x > sx - 0.012f).Max(q => q.z), sy0 = sv.Where(q => q.x > sx - 0.012f).Min(q => q.y), sy1 = sv.Where(q => q.x > sx - 0.012f).Max(q => q.y);
            prof.Append($"charging handle knob (gun space): x to {slide.x + sx:F3}, y {slide.y + sy0:F3}..{slide.y + sy1:F3}, z {slide.z + sz0:F3}..{slide.z + sz1:F3}\n");
            File.WriteAllText("../unity_shots_urp/weapon_profile.txt", prof.ToString());
        }
        Object.DestroyImmediate(root); Object.DestroyImmediate(inst); Object.DestroyImmediate(baked);
        AssetDatabase.SaveAssets();
    }

    // the pack's colour, normal and roughness / metal / occlusion maps, as a URP Lit material
    static Material Materials(out Material brass)
    {
        string rmao = Dir + "/T_AK47_RMAO.png", ms = Dir + "/T_AK47_MetalSmooth.png", ao = Dir + "/T_AK47_Occlusion.png";
        var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true); t.LoadImage(File.ReadAllBytes(rmao));
        var px = t.GetPixels32(); var a = new Color32[px.Length]; var o = new Color32[px.Length];
        for (int i = 0; i < px.Length; i++)
        {
            byte rough = px[i].r, metal = px[i].g, occ = px[i].b;
            a[i] = new Color32(metal, metal, metal, (byte)(255 - rough)); o[i] = new Color32(occ, occ, occ, 255);
        }
        var ta = new Texture2D(t.width, t.height, TextureFormat.RGBA32, false, true); ta.SetPixels32(a); File.WriteAllBytes(ms, ta.EncodeToPNG());
        var to = new Texture2D(t.width, t.height, TextureFormat.RGBA32, false, true); to.SetPixels32(o); File.WriteAllBytes(ao, to.EncodeToPNG());
        Object.DestroyImmediate(t); Object.DestroyImmediate(ta); Object.DestroyImmediate(to);
        AssetDatabase.Refresh();
        void Import(string p, bool normal, bool linear, bool alpha)
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(p); if (!ti) return;
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default; ti.sRGBTexture = !normal && !linear; ti.maxTextureSize = 2048; ti.mipmapEnabled = true; ti.anisoLevel = 16;
            if (alpha) ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.SaveAndReimport();
        }
        Import(Dir + "/T_AK47_C.png", false, false, false); Import(Dir + "/T_AK47_N.png", true, true, false); Import(ms, false, true, true); Import(ao, false, true, false);
        var sh = Shader.Find("Universal Render Pipeline/Lit");
        const string mp = Out + "/ak_stein.mat"; AssetDatabase.DeleteAsset(mp);
        var m = new Material(sh) { name = "ak_stein" };
        m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/T_AK47_C.png")); m.SetColor("_BaseColor", Color.white);
        m.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/T_AK47_N.png")); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP");
        m.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>(ms)); m.EnableKeyword("_METALLICSPECGLOSSMAP"); m.SetFloat("_Metallic", 1f); m.SetFloat("_Smoothness", 1f); m.SetFloat("_GlossMapScale", 1f); m.SetFloat("_Cull", 0f);     // (13 Dec 2026: the map holds what the light sees - Tools/bake_ak47_pbr.py)
        m.SetTexture("_OcclusionMap", AssetDatabase.LoadAssetAtPath<Texture2D>(ao)); m.EnableKeyword("_OCCLUSIONMAP"); m.SetFloat("_OcclusionStrength", 1f);
        m.enableInstancing = true; AssetDatabase.CreateAsset(m, mp);
        const string bp = Out + "/ak_stein_brass.mat"; AssetDatabase.DeleteAsset(bp);
        brass = new Material(sh) { name = "ak_stein_brass" }; brass.SetColor("_BaseColor", new Color(0.62f, 0.47f, 0.2f)); brass.SetFloat("_Metallic", 0.68f); brass.SetFloat("_Smoothness", 0.42f); brass.SetFloat("_Cull", 0f);
        AssetDatabase.CreateAsset(brass, bp);
        return m;
    }
}
