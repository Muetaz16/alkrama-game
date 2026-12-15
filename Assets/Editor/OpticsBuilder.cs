using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
// The three optics and the two suppressors (Tools/blender/build_optics_and_suppressors.py wrote them into
// Resources/Weapons/Optics: <key>.bin, <key>_base/_normal/_ms.png 2048, optics_meta.json): one readable Mesh asset per
// part (<key>_body.asset) and one URP Lit material per texture set (<key>_mat.mat, named OpticMat_<key>): opaque, both
// faces drawn (a generated shell is open in places), the metal from _ms.R and the smoothness from _ms.A as the bake wrote
// them (0.36-0.52 / 0.22-0.34). The glass is not here: GunFactory lays its own lens in each window (holoGlass, dotGlass).
//   Unity -batchmode -quit -projectPath <proj> -executeMethod OpticsBuilder.BuildAll
public static class OpticsBuilder
{
    const string Dir = "Assets/Benghazi/Resources/Weapons/Optics";
    static readonly string[] Keys = { "optic_holo", "optic_reddot", "optic_sniper", "suppressor_ak", "suppressor_nato" };
    [MenuItem("Alkarama/Weapons/Build optics and suppressors")]
    public static void BuildAll()
    {
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        var sh = Shader.Find("Universal Render Pipeline/Lit");
        if (!sh) { Debug.LogError("[optics] URP Lit shader not found"); return; }
        int built = 0, tris = 0;
        foreach (var k in Keys) if (Build(k, sh, ref tris)) built++;
        AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
        Debug.Log($"[optics] OpticsBuilder complete: {built}/{Keys.Length} built, {tris} triangles in all.");
    }
    [MenuItem("Alkarama/Weapons/Build optics and suppressors & Build Windows")]
    public static void BuildAllAndWindows() { BuildAll(); SoldierSetup.BuildWindows(); }

    static bool Build(string key, Shader sh, ref int trisAll)
    {
        string bin = $"{Dir}/{key}.bin";
        if (!File.Exists(bin)) { Debug.LogError($"[optics] missing {bin}"); return false; }
        Tex($"{Dir}/{key}_base.png", true, false); Tex($"{Dir}/{key}_normal.png", false, true); Tex($"{Dir}/{key}_ms.png", false, false);
        var bt = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Dir}/{key}_base.png");
        var nt = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Dir}/{key}_normal.png");
        var mt = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Dir}/{key}_ms.png");
        if (!bt || !mt) { Debug.LogError($"[optics] {key}: a texture is missing"); return false; }
        string mp = $"{Dir}/{key}_mat.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(mp); bool isNew = !mat;
        if (!mat) mat = new Material(sh);
        mat.shader = sh; mat.name = $"OpticMat_{key}";
        mat.SetColor("_BaseColor", Color.white); mat.SetTexture("_BaseMap", bt);
        if (nt) { mat.SetTexture("_BumpMap", nt); mat.SetFloat("_BumpScale", 0.8f); mat.EnableKeyword("_NORMALMAP"); }
        mat.SetTexture("_MetallicGlossMap", mt); mat.SetFloat("_Metallic", 1f); mat.SetFloat("_Smoothness", 1f); mat.EnableKeyword("_METALLICSPECGLOSSMAP");
        mat.SetTexture("_OcclusionMap", mt); mat.SetFloat("_OcclusionStrength", 0.9f); mat.EnableKeyword("_OCCLUSIONMAP");
        mat.SetFloat("_EnvironmentReflections", 1f); mat.SetFloat("_SpecularHighlights", 1f);
        mat.SetFloat("_Cull", 0f); mat.SetFloat("_Surface", 0f); mat.SetFloat("_AlphaClip", 0f);
        mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT"); mat.renderQueue = -1;
        if (isNew) AssetDatabase.CreateAsset(mat, mp); else EditorUtility.SetDirty(mat);
        var sb = new StringBuilder();
        using (var br = new BinaryReader(File.OpenRead(bin)))
        {
            if (Encoding.ASCII.GetString(br.ReadBytes(4)) != "GPMG") { Debug.LogError($"[optics] bad magic in {bin}"); return false; }
            int n = br.ReadInt32();
            for (int p = 0; p < n; p++)
            {
                string pn = Encoding.ASCII.GetString(br.ReadBytes(br.ReadByte()));
                br.ReadSingle(); br.ReadSingle(); br.ReadSingle();
                int nv = br.ReadInt32(), ntr = br.ReadInt32();
                var v = new Vector3[nv]; var no = new Vector3[nv]; var uv = new Vector2[nv]; var t = new int[ntr * 3];
                for (int i = 0; i < nv; i++) v[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                for (int i = 0; i < nv; i++) no[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                for (int i = 0; i < nv; i++) uv[i] = new Vector2(br.ReadSingle(), br.ReadSingle());
                for (int i = 0; i < ntr * 3; i++) t[i] = br.ReadInt32();
                string meshPath = $"{Dir}/{key}_{pn}.asset"; AssetDatabase.DeleteAsset(meshPath);
                var mesh = new Mesh { name = $"{key}_{pn}", indexFormat = nv > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
                mesh.SetVertices(v); mesh.SetNormals(no); mesh.SetUVs(0, uv); mesh.SetTriangles(AkArsenalBuilder.NoSlivers(v, t), 0);
                mesh.RecalculateTangents(); mesh.RecalculateBounds();
                AssetDatabase.CreateAsset(mesh, meshPath); trisAll += ntr; sb.Append($" {pn} {ntr}");
            }
        }
        Debug.Log($"[optics] {key}:{sb}");
        return true;
    }
    static void Tex(string path, bool srgb, bool normal)
    {
        var imp = AssetImporter.GetAtPath(path) as TextureImporter; if (!imp) return;
        imp.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default; imp.sRGBTexture = srgb;
        imp.maxTextureSize = 2048; imp.anisoLevel = 16; imp.mipmapEnabled = true; imp.isReadable = srgb;      // (the albedo: GunCamo reads it to lay the full coat over it)
        imp.textureCompression = TextureImporterCompression.CompressedHQ; imp.SaveAndReimport();
    }
}
