// The hero, out of the game and into Blender (owner, Dec 2026): his whole body as the player wears it - the owner's
// head and neck on the soldier's uniform, plate carrier and kit, with his own camouflage - skinned to the soldier's
// skeleton in its bind pose (the T-pose), to be sculpted by hand and brought back.
//   Tools > Export Character to Desktop (Blender)       or
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod HeroExport.Run
// Unity writes what Blender needs into Desktop/AlKarama_Hero_Blender/source (hero.json: bones, mesh, weights, UVs,
// shape keys, materials; textures/), then runs Blender (Tools/blender/hero_to_fbx.py) to build the FBX Binary and a
// .blend beside it. No FBX Exporter package: it is not in the project and would have to be downloaded.
// Only the drawn triangles go out: the soldier's helmet, mask and sci-fi armour are still in the vertex list (taken off
// by their triangles), and with them the file would carry 31 000 loose vertices.
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class HeroExport
{
    public const string FolderName = "AlKarama_Hero_Blender";
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    [MenuItem("Tools/Export Character to Desktop (Blender)")]
    public static void Menu() => Export(true);
    public static void Run() => Export(false);

    static void Export(bool interactive)
    {
        string desk = System.Environment.GetFolderPath(System.Environment.SpecialFolder.DesktopDirectory);
        var cl = System.Environment.GetCommandLineArgs(); int ci = System.Array.IndexOf(cl, "-heroOut");          // (a folder of the caller's choosing: the Desktop one may hold the owner's own sculpt)
        string outDir = ci >= 0 && ci + 1 < cl.Length ? cl[ci + 1] : Path.Combine(desk, FolderName), src = Path.Combine(outDir, "source"), texDir = Path.Combine(outDir, "textures");
        Directory.CreateDirectory(src); Directory.CreateDirectory(texDir);

        var root = PrefabUtility.LoadPrefabContents(SoldierSetup.PrefabPath);
        try
        {
            var smr = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Ch15");
            var others = root.GetComponentsInChildren<Renderer>(true).Where(r => r != smr).Select(r => r.name).ToArray();
            var mesh = smr.sharedMesh; var bones = smr.bones; var bind = mesh.bindposes;
            var toWorld = smr.transform.localToWorldMatrix;
            var sb = new StringBuilder(1 << 24);
            sb.Append("{\"source\":").Append(Q(AssetDatabase.GetAssetPath(mesh))).Append(",\"prefab\":").Append(Q(SoldierSetup.PrefabPath));
            sb.Append(",\"game_height\":1.84,\"others_left_out\":[").Append(string.Join(",", others.Select(Q))).Append("]");

            // the bones: name, parent (in this list), and where each one is in the bind pose (world, the prefab at the origin)
            sb.Append(",\"bones\":[");
            for (int i = 0; i < bones.Length; i++)
            {
                var w = toWorld * bind[i].inverse;
                int parent = bones[i] && bones[i].parent ? System.Array.IndexOf(bones, bones[i].parent) : -1;
                if (i > 0) sb.Append(',');
                sb.Append("{\"name\":").Append(Q(bones[i] ? bones[i].name : "bone" + i)).Append(",\"parent\":").Append(parent).Append(",\"m\":[");
                for (int r = 0; r < 4; r++) for (int c = 0; c < 4; c++) { if (r + c > 0) sb.Append(','); sb.Append(F(w[r, c])); }
                sb.Append("]}");
            }
            sb.Append(']');

            // the vertices the drawn triangles use, renumbered
            var used = new bool[mesh.vertexCount]; var subs = new List<int[]>();
            for (int s = 0; s < mesh.subMeshCount; s++) { var t = mesh.GetTriangles(s); subs.Add(t); foreach (var i in t) used[i] = true; }
            var map = new int[mesh.vertexCount]; int n = 0;
            for (int i = 0; i < used.Length; i++) map[i] = used[i] ? n++ : -1;
            var v = mesh.vertices; var nr = mesh.normals; var uv = mesh.uv; var bw = mesh.boneWeights;
            sb.Append(",\"vertex_count\":").Append(n).Append(",\"dropped_unused\":").Append(mesh.vertexCount - n);
            void Vec3s(string key, Vector3[] a, bool dir)
            {
                sb.Append(",\"").Append(key).Append("\":["); bool first = true;
                for (int i = 0; i < a.Length; i++) if (used[i]) { var p = dir ? toWorld.MultiplyVector(a[i]).normalized : toWorld.MultiplyPoint3x4(a[i]); if (!first) sb.Append(','); first = false; sb.Append(F(p.x)).Append(',').Append(F(p.y)).Append(',').Append(F(p.z)); }
                sb.Append(']');
            }
            Vec3s("positions", v, false);
            if (nr.Length == v.Length) Vec3s("normals", nr, true);
            sb.Append(",\"uv\":["); { bool first = true; for (int i = 0; i < v.Length; i++) if (used[i]) { var t = uv.Length == v.Length ? uv[i] : Vector2.zero; if (!first) sb.Append(','); first = false; sb.Append(F(t.x)).Append(',').Append(F(t.y)); } }
            sb.Append("],\"weights\":["); { bool first = true; for (int i = 0; i < v.Length; i++) if (used[i]) { var b = bw[i]; if (!first) sb.Append(','); first = false; sb.Append(b.boneIndex0).Append(',').Append(F(b.weight0)).Append(',').Append(b.boneIndex1).Append(',').Append(F(b.weight1)).Append(',').Append(b.boneIndex2).Append(',').Append(F(b.weight2)).Append(',').Append(b.boneIndex3).Append(',').Append(F(b.weight3)); } }
            sb.Append("],\"submeshes\":[");
            for (int s = 0; s < subs.Count; s++) { if (s > 0) sb.Append(','); sb.Append('[').Append(string.Join(",", subs[s].Select(i => map[i].ToString(Inv)))).Append(']'); }
            sb.Append(']');

            // shape keys (blend shapes), if he has any: the last frame of each, for the vertices kept
            sb.Append(",\"shapes\":[");
            var dv = new Vector3[mesh.vertexCount]; var dn = new Vector3[mesh.vertexCount]; var dt = new Vector3[mesh.vertexCount];
            for (int k = 0; k < mesh.blendShapeCount; k++)
            {
                mesh.GetBlendShapeFrameVertices(k, mesh.GetBlendShapeFrameCount(k) - 1, dv, dn, dt);
                if (k > 0) sb.Append(',');
                sb.Append("{\"name\":").Append(Q(mesh.GetBlendShapeName(k))).Append(",\"d\":[");
                bool first = true; for (int i = 0; i < dv.Length; i++) if (used[i]) { var p = toWorld.MultiplyVector(dv[i]); if (!first) sb.Append(','); first = false; sb.Append(F(p.x)).Append(',').Append(F(p.y)).Append(',').Append(F(p.z)); }
                sb.Append("]}");
            }
            sb.Append(']');

            // the materials as he wears them: the soldier's two body textures swapped for his own camouflage (SoldierUniform)
            var h1001 = Resources.Load<Texture2D>("Uniform/hero_1001"); var h1002 = Resources.Load<Texture2D>("Uniform/hero_1002");
            var mats = smr.sharedMaterials; var copied = new List<string>();
            sb.Append(",\"materials\":[");
            for (int s = 0; s < mats.Length; s++)
            {
                var m = mats[s]; if (s > 0) sb.Append(',');
                string mn = m ? Clean(m.name) : "Material" + s;
                sb.Append("{\"name\":").Append(Q(mn));
                if (m)
                {
                    Texture baseTex = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : m.mainTexture;
                    if (baseTex && baseTex.name.StartsWith("Ch15_1001_Diffuse") && h1001) baseTex = h1001;
                    else if (baseTex && baseTex.name.StartsWith("Ch15_1002_Diffuse") && h1002) baseTex = h1002;
                    var col = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white;
                    sb.Append(",\"color\":[").Append(F(col.r)).Append(',').Append(F(col.g)).Append(',').Append(F(col.b)).Append(',').Append(F(col.a)).Append(']');
                    float sm = m.HasProperty("_Smoothness") ? m.GetFloat("_Smoothness") : 0.5f;
                    if (m.name.StartsWith("Ch15_body") && sm > 0.3f) sm = 0.2f; else if (m.name.StartsWith("PlayerBody") && sm < 0.2f) sm = 0.26f;    // as SoldierUniform.Matte
                    sb.Append(",\"roughness\":").Append(F(1f - sm)).Append(",\"metallic\":").Append(F(m.HasProperty("_Metallic") ? m.GetFloat("_Metallic") : 0f));
                    void Tex(string key, Texture t, string suffix)
                    {
                        string p = t ? AssetDatabase.GetAssetPath(t) : null;
                        if (string.IsNullOrEmpty(p) || !File.Exists(p)) return;
                        string file = $"{mn}_{suffix}{Path.GetExtension(p).ToLowerInvariant()}";
                        File.Copy(p, Path.Combine(texDir, file), true); copied.Add(file);
                        sb.Append(",\"").Append(key).Append("\":").Append(Q("textures/" + file));
                    }
                    Tex("base_color", baseTex, "BaseColor");
                    if (m.HasProperty("_BumpMap")) Tex("normal", m.GetTexture("_BumpMap"), "Normal");
                    if (m.HasProperty("_MetallicGlossMap")) Tex("metallic_smoothness", m.GetTexture("_MetallicGlossMap"), "MetallicSmoothness");
                    if (m.HasProperty("_OcclusionMap")) Tex("occlusion", m.GetTexture("_OcclusionMap"), "Occlusion");
                }
                sb.Append('}');
            }
            sb.Append("]}");
            File.WriteAllText(Path.Combine(src, "hero.json"), sb.ToString());
            Debug.Log($"[hero export] {n} vertices ({mesh.vertexCount - n} unused left out), {subs.Sum(t => t.Length) / 3} triangles, {bones.Length} bones, {mesh.blendShapeCount} shape keys, {mats.Length} materials, {copied.Count} textures -> {outDir}; left out (not his body): {string.Join(", ", others)}");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }

        // Blender builds the FBX Binary and the .blend
        string blender = FindBlender(), script = Path.GetFullPath("Tools/blender/hero_to_fbx.py");
        if (blender == null) { Debug.LogError("[hero export] Blender not found: run  blender -b -P Tools/blender/hero_to_fbx.py -- \"" + outDir + "\""); return; }
        var psi = new System.Diagnostics.ProcessStartInfo(blender, $"-b --factory-startup -P \"{script}\" -- \"{outDir}\"") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        using (var p = System.Diagnostics.Process.Start(psi))
        {
            string so = p.StandardOutput.ReadToEnd(), se = p.StandardError.ReadToEnd(); p.WaitForExit();
            File.WriteAllText(Path.Combine(src, "blender_log.txt"), so + "\n" + se);
            foreach (var line in so.Split('\n').Where(l => l.StartsWith("[hero]"))) Debug.Log(line.Trim());
            if (p.ExitCode != 0 || !File.Exists(Path.Combine(outDir, "AlKarama_Hero.fbx"))) Debug.LogError($"[hero export] Blender failed (exit {p.ExitCode}): see {Path.Combine(src, "blender_log.txt")}");
            else if (interactive) EditorUtility.RevealInFinder(Path.Combine(outDir, "AlKarama_Hero.fbx"));
        }
    }

    static string FindBlender()
    {
        foreach (var baseDir in new[] { @"C:\Program Files\Blender Foundation", @"C:\Program Files (x86)\Blender Foundation" })
            if (Directory.Exists(baseDir))
                foreach (var d in Directory.GetDirectories(baseDir).OrderByDescending(x => x))
                    if (File.Exists(Path.Combine(d, "blender.exe"))) return Path.Combine(d, "blender.exe");
        return null;
    }

    static string F(float x) => x.ToString("0.######", Inv);
    static string Q(string s) => "\"" + (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    static string Clean(string s) => new string(s.Replace(" (Instance)", "").Select(c => char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_').ToArray());
}
