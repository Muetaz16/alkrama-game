using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// The heads-and-collar brief (owner, 11 Dec 2026): what the pale diamond in the shirt's V is. Every point of the hero body
// in front of the neck, between 5 cm under the collar's top and the collar's top, where HeadOff leaves it (or folds it);
// its texel in each of the six outfit sheets, and whether CharacterSkin's own skin test passes it (the tone is put on skin
// only). Writes D:/Alkarama/unity_shots_urp/throat_audit.log.
public static class ThroatAudit
{
    public static void Run()
    {
        var log = new System.Text.StringBuilder();
        var root = PrefabUtility.LoadPrefabContents(SoldierSetup.PrefabPath);
        try
        {
            var smr = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r => r.sharedMesh && r.sharedMesh.name.StartsWith(HeroOutfit.MeshName));
            var m = smr.sharedMesh; var v = m.vertices; var uv = m.uv; int off = m.GetBlendShapeIndex("HeadOff");
            var d = new Vector3[v.Length]; if (off >= 0) m.GetBlendShapeFrameVertices(off, 0, d, null, null);
            var man = JsonUtility.FromJson<Man>(File.ReadAllText("Assets/Benghazi/Resources/Data/heads.json"));
            float top = man.collarTop; log.AppendLine($"collar top {top:F3}, body neck {man.bodyNeckY:F3}, submeshes {m.subMeshCount}, materials {string.Join(", ", smr.sharedMaterials.Select(x => x ? x.name : "null"))}");
            // the neck's axis: the mean of the points 2-6 cm over the collar's top
            var ring = Enumerable.Range(0, v.Length).Where(i => v[i].y > top + 0.02f && v[i].y < top + 0.06f).Select(i => v[i]).ToArray();
            var c = new Vector3(ring.Average(p => p.x), 0, ring.Average(p => p.z));
            float zFront = ring.Max(p => p.z);
            log.AppendLine($"neck axis x {c.x:F3} z {c.z:F3}, its front z {zFront:F3}");
            var pick = Enumerable.Range(0, v.Length).Where(i => { var p = v[i] + d[i]; return p.y > top - 0.05f && p.y < top + 0.01f && p.z > c.z && Mathf.Abs(p.x - c.x) < 0.05f && (v[i] - c).z > 0; }).ToArray();
            int folded = pick.Count(i => d[i].magnitude > 0.01f);
            log.AppendLine($"{pick.Length} points in front of the neck under the collar's top ({folded} of them moved by HeadOff more than 1 cm)");
            foreach (var sheet in new[] { "body_desert_rolled", "body_desert_long", "body_m81_rolled", "body_forest_long" })
            {
                var tex = Resources.Load<Texture2D>("HeroOutfits/" + sheet); if (!tex) { log.AppendLine(sheet + ": none"); continue; }
                var path = AssetDatabase.GetAssetPath(tex); var t2 = new Texture2D(2, 2); t2.LoadImage(File.ReadAllBytes(path));
                int skin = 0, n = 0; var hist = new System.Collections.Generic.List<string>();
                foreach (var i in pick)
                {
                    var col = t2.GetPixelBilinear(uv[i].x, uv[i].y); n++; float s = Skin(col); if (s > 0.5f) skin++;
                    if (hist.Count < 14 && (v[i] + d[i]).y > top - 0.02f) hist.Add($"({(v[i] + d[i]).y - top:+0.000;-0.000} m: {col.r:F2} {col.g:F2} {col.b:F2} skin {s:F2}{(d[i].magnitude > 0.01f ? " folded" : "")})");
                }
                log.AppendLine($"{sheet}: {skin}/{n} pass the skin test; near the top: {string.Join(" ", hist)}");
                Object.DestroyImmediate(t2);
            }
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        File.WriteAllText("D:/Alkarama/unity_shots_urp/throat_audit.log", log.ToString());
    }
    [System.Serializable] class Man { public float collarTop, bodyNeckY; }
    // CharacterSkin.shader CharacterSkinMask, mode 0
    static float Skin(Color c)
    {
        float mx = Mathf.Max(c.r, Mathf.Max(c.g, c.b)), mn = Mathf.Min(c.r, Mathf.Min(c.g, c.b));
        float sat = (mx - mn) / Mathf.Max(mx, 0.001f), hue = (c.g - c.b) / Mathf.Max(mx - mn, 0.001f);
        float S(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }
        float redMost = S(0f, 0.015f, c.r - Mathf.Max(c.g, c.b)), hueOk = S(-0.08f, 0.06f, hue) * (1 - S(0.56f, 0.68f, hue)), satOk = S(0.14f, 0.24f, sat) * (1 - S(0.9f, 0.97f, sat)), valOk = S(0.025f, 0.07f, mx);
        return redMost * hueOk * satOk * valOk;
    }
}
