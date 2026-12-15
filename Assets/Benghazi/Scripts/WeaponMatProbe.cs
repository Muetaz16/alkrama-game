using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

// -weaponmatprobe [-wmtag <name>] [-wmnopics] [-wmonly <prefix,prefix>]: every weapon the game has, built as the game
// builds it, and every material on every renderer of it read back and held to the rules of the weapons' look:
//   - opaque (no transparency, no alpha clip, depth written) on everything but an optic's glass and the fx sheets;
//   - the metal no mirror: the smoothness the light sees (the map's alpha x the material's scale, or the scale alone)
//     at most 0.48, the metalness at most 0.78;
//   - the meshes whole: no collapsed triangle, none wound against its own normals.
// A line per material in weaponmat.csv, the faults in weaponmat.log, and with pictures: each weapon alone under the
// stage's sun 40 m over the street - its right side lit, the same side turned from the sun, and its receiver close.
[DefaultExecutionOrder(32000)]
public class WeaponMatProbe : MonoBehaviour
{
    static bool on;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-weaponmatprobe")) return;
        on = true; var go = new GameObject("WeaponMatProbe"); DontDestroyOnLoad(go); go.AddComponent<WeaponMatProbe>();
    }
    static string Arg(string name, string def) { var a = System.Environment.GetCommandLineArgs(); int i = System.Array.IndexOf(a, name); return i >= 0 && i + 1 < a.Length ? a[i + 1] : def; }

    StreamWriter log, csv; string dir; Camera cam; WeaponController wcon; int rows, faults;
    void L(string s) { log.WriteLine(s); log.Flush(); }
    bool holding; Vector3 hFrom, hAt; float hFov;
    void Apply() { if (!holding || !cam) return; cam.transform.position = hFrom; cam.transform.LookAt(hAt); cam.fieldOfView = hFov; if (wcon && wcon.View) wcon.View.visible = false; }
    void LateUpdate() => Apply();
    void OnEnable() => UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += BeforeDraw;
    void OnDisable() => UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering -= BeforeDraw;
    void BeforeDraw(UnityEngine.Rendering.ScriptableRenderContext c, Camera k) { if (k == cam) Apply(); }
    IEnumerator Frame(Vector3 from, Vector3 at, float fov, string file)
    {
        for (int i = 0; i < 4; i++) { ThirdPersonCamera.Hold = true; holding = true; hFrom = from; hAt = at; hFov = fov; Apply(); yield return new WaitForEndOfFrame(); }
        var tex = ScreenCapture.CaptureScreenshotAsTexture(); File.WriteAllBytes(Path.Combine(dir, file), tex.EncodeToPNG()); Destroy(tex);
    }

    static readonly string[] glassWords = { "glass", "lens", "reticle", "dot", "holo", "flash", "tracer", "glow", "laser", "beam", "light", "indicator", "smoke", "spark" };
    static bool Glass(string n) { n = n.ToLowerInvariant(); foreach (var k in glassWords) if (n.Contains(k)) return true; return false; }

    // a texture's channel read back whether or not it is readable: drawn small into a linear target
    static readonly Dictionary<Texture, (float mR50, float mR95, float a50, float a95)> mapStats = new Dictionary<Texture, (float, float, float, float)>();
    static (float mR50, float mR95, float a50, float a95) MapStats(Texture t)
    {
        if (mapStats.TryGetValue(t, out var s)) return s;
        var rt = RenderTexture.GetTemporary(192, 192, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        Graphics.Blit(t, rt); var was = RenderTexture.active; RenderTexture.active = rt;
        var px = new Texture2D(192, 192, TextureFormat.RGBA32, false, true); px.ReadPixels(new Rect(0, 0, 192, 192), 0, 0); px.Apply();
        RenderTexture.active = was; RenderTexture.ReleaseTemporary(rt);
        var c = px.GetPixels32(); Destroy(px);
        var rs = new List<float>(); var al = new List<float>();
        foreach (var p in c) { if (p.a < 3) continue; rs.Add(p.r / 255f); al.Add(p.a / 255f); }      // (the unused parts of the sheet are empty)
        if (rs.Count == 0) { rs.Add(0); al.Add(0); }
        rs.Sort(); al.Sort();
        s = (rs[rs.Count / 2], rs[(int)(rs.Count * 0.95f)], al[al.Count / 2], al[(int)(al.Count * 0.95f)]);
        return mapStats[t] = s;
    }

    void Audit(string weapon, Transform root, Transform skip = null)
    {
        var seen = new HashSet<(Material, Mesh)>();
        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
        {
            if (skip && r.transform.IsChildOf(skip)) continue;
            if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
            var mf = r.GetComponent<MeshFilter>(); var mesh = mf ? mf.sharedMesh : r is SkinnedMeshRenderer sk ? sk.sharedMesh : null;
            int tris = 0, degen = 0, flipped = 0;
            if (mesh && mesh.isReadable)
            {
                var v = mesh.vertices; var n = mesh.normals; var t = mesh.triangles; tris = t.Length / 3;
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    var cr = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                    if (cr.sqrMagnitude < 1e-20f) { degen++; continue; }
                    if (n.Length == v.Length && Vector3.Dot(cr, n[t[i]] + n[t[i + 1]] + n[t[i + 2]]) < 0) flipped++;
                }
            }
            else if (mesh) tris = (int)(mesh.GetIndexCount(0) / 3);
            foreach (var m in r.sharedMaterials)
            {
                if (!m) continue;
                if (!seen.Add((m, mesh))) continue;
                bool lit = m.shader && m.shader.name.Contains("Lit") && !m.shader.name.Contains("Unlit");
                bool glass = Glass(m.name) || r.name.ToLowerInvariant().Contains("lens") || r.name.ToLowerInvariant().Contains("reticle");
                float F(string p, float d) => m.HasProperty(p) ? m.GetFloat(p) : d;
                float surface = F("_Surface", 0), clip = F("_AlphaClip", 0), cull = F("_Cull", 2), zw = F("_ZWrite", 1), blend = F("_Blend", 0);
                float metalS = F("_Metallic", 0), smoothS = F("_Smoothness", 0), bump = F("_BumpScale", 0), occ = F("_OcclusionStrength", 0);
                var ms = m.HasProperty("_MetallicGlossMap") ? m.GetTexture("_MetallicGlossMap") : null; bool useMs = ms && m.IsKeywordEnabled("_METALLICSPECGLOSSMAP");
                float mEff50 = metalS, mEff95 = metalS, sEff50 = smoothS, sEff95 = smoothS;
                if (useMs) { var st = MapStats(ms); mEff50 = st.mR50; mEff95 = st.mR95; sEff50 = st.a50 * smoothS; sEff95 = st.a95 * smoothS; }
                var col = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white; float luma = col.r * 0.299f + col.g * 0.587f + col.b * 0.114f;
                var why = new List<string>();
                if (lit && !glass)
                {
                    if (surface != 0) why.Add("transparent surface");
                    if (clip != 0) why.Add("alpha clip");
                    if (zw == 0) why.Add("no depth write");
                    if (col.a < 0.99f) why.Add($"base alpha {col.a:F2}");
                    if (sEff95 > 0.48f) why.Add($"smoothness {sEff95:F2} > 0.48");
                    if (mEff95 > 0.78f) why.Add($"metal {mEff95:F2} > 0.78");
                    if (cull != 0) why.Add("back faces culled");
                }
                if (degen > 0) why.Add($"{degen} collapsed triangles");
                if (tris > 0 && flipped > tris * 0.02f) why.Add($"{flipped} of {tris} triangles wound against their normals");
                bool hard = why.Any(x => !x.StartsWith("back faces"));
                string verdict = why.Count == 0 ? "PASS" : hard ? "FAIL" : "NOTE";
                if (hard) faults++;
                rows++;
                csv.WriteLine($"{weapon},{r.name.Replace(',', ' ')},{m.name.Replace(',', ' ')},{(m.shader ? m.shader.name : "-")},{(glass ? "glass/fx" : lit ? "lit" : "other")},{surface:F0},{clip:F0},{blend:F0},{zw:F0},{cull:F0},{(useMs ? 1 : 0)},{mEff50:F2},{mEff95:F2},{sEff50:F2},{sEff95:F2},{bump:F2},{occ:F2},{luma:F2},{tris},{degen},{flipped},{verdict},{string.Join("; ", why)}");
                if (hard) L($"  FAIL {weapon} / {r.name} / {m.name}: {string.Join("; ", why)}");
            }
        }
        csv.Flush();
    }

    IEnumerator Start()
    {
        string tag = Arg("-wmtag", "now"); bool pics = !System.Environment.CommandLine.Contains("-wmnopics");
        string only = Arg("-wmonly", "");
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp/weaponmat_" + tag));
        Directory.CreateDirectory(dir); foreach (var f in Directory.GetFiles(dir)) File.Delete(f);
        log = new StreamWriter(Path.Combine(dir, "weaponmat.log")); csv = new StreamWriter(Path.Combine(dir, "weaponmat.csv"));
        csv.WriteLine("weapon,renderer,material,shader,class,surface,alphaClip,blend,zwrite,cull,msMap,metal50,metal95,smooth50,smooth95,bump,occlusion,baseLuma,tris,collapsed,flipped,verdict,why");
        yield return new WaitForSecondsRealtime(1.5f);
        GameStart.DeployForTest(HeroRoster.MissionMode.VerticalSlice, 6);
        yield return new WaitForSeconds(3f);
        var pc = FindFirstObjectByType<PlayerController>(); if (!pc) { L("no player"); Finish(); yield break; }
        var ph = pc.GetComponent<PlayerHealth>(); if (ph) ph.invulnerable = true;
        foreach (var e in EnemyAI.All.ToList()) if (e) e.enabled = false;
        wcon = pc.GetComponent<WeaponController>(); cam = Camera.main; pc.externalInput = true; if (wcon) wcon.externalInput = true;
        var sun = RenderSettings.sun; Vector3 toSun = sun ? -sun.transform.forward : new Vector3(0.4f, 0.8f, 0.4f).normalized;
        Vector3 sunFlat = new Vector3(toSun.x, 0, toSun.z).normalized;
        L($"{SystemInfo.graphicsDeviceName} {Screen.width}x{Screen.height}; sun {(sun ? sun.intensity : 0):F2} at {Vector3.Angle(toSun, Vector3.up):F0} deg from overhead; time of day {TimeOfDay.Name}");

        var list = new List<(string name, System.Func<Transform, Transform> build)>();
        string[] rifles = { "ak47", "ak74", "ak12", "ak103b", "ak103g", "m4a1", "hk416", "hk417", "scarh", "hk437", "famas", "g36k" }, optics = { "iron", "holo", "reddot", "4x" };
        for (int rk = 0; rk < GunFactory.RifleCount; rk++)
        {
            int r = rk; if (!GunFactory.RifleInstalled(r)) continue;
            list.Add(($"{rifles[r]}", p => GunFactory.AK(p, true, r)));
            for (int o = 1; o < 4; o++) { int oo = o; list.Add(($"{rifles[r]}_{optics[oo]}_kit", p => { var t = GunFactory.AK(p, true, r); GunFactory.RifleSetOptic(t, oo); GunFactory.RifleSetKit(t, oo == 1, oo == 2 ? 1 : oo == 3 ? 2 : 0); return t; })); }
            if (GunFactory.RifleTakesStocks(r)) for (int s = 1; s < GunFactory.AkStockCount; s++) { int ss = s; list.Add(($"{rifles[r]}_stock_{GunFactory.AkStockKeys[ss]}", p => { var t = GunFactory.AK(p, true, r); GunFactory.AkSetStock(t, ss); return t; })); }
        }
        for (int mk = 0; mk < GunFactory.MgCount; mk++)
        {
            int k = mk; list.Add(($"{GunFactory.MgKeys[k]}", p => GunFactory.GPMG(p, k)));
            for (int o = 1; o < 4; o++) { int oo = o; list.Add(($"{GunFactory.MgKeys[k]}_{optics[oo]}", p => { var t = GunFactory.GPMG(p, k); GunFactory.PkmSetOptic(t, oo); return t; })); }
        }
        list.Add(("svd", p => GunFactory.Svd(p, false))); list.Add(("svd_suppressed", p => GunFactory.Svd(p, true)));
        list.Add(("rpg7", p => RpgModel.Build(p, false))); list.Add(("rpg7_firstperson", p => RpgModel.Build(p, true)));
        for (int g = 0; g < 3; g++) { int gg = g; list.Add(($"grenade_{gg}", p => GunFactory.Grenade(p, gg))); }
        list.Add(("knife", p => GunFactory.Knife(p)));
        if (only != "") list = list.Where(x => only.Split(',').Any(s => x.name.StartsWith(s))).ToList();

        Vector3 stage = pc.transform.position + Vector3.up * 40f;
        foreach (var (name, build) in list)
        {
            var holder = new GameObject("probe " + name).transform; holder.position = stage;
            Transform t = null;
            try { t = build(holder); } catch (System.Exception ex) { L($"  FAIL {name}: not built - {ex.Message}"); faults++; }
            if (!t) { Destroy(holder.gameObject); continue; }
            yield return null; yield return null;
            Audit(name, holder);
            // (15 Dec 2026, owner: "every optic repainted in the metal of the gun's rail; the desert guns' in the black of
            //  their sights") an optic still in its own sheet is a fault; the finish the painted ones took, once per gun
            {
                int own = 0, painted = 0; string fin = "";
                foreach (var r in holder.GetComponentsInChildren<MeshRenderer>(true))
                    foreach (var m in r.sharedMaterials)
                    {
                        if (!m) continue;
                        if (m.name.StartsWith("OpticMat_suppressor")) continue;         // (a suppressor keeps its own steel: not an optic)
                        if (m.name.StartsWith("OpticMat_")) own++;
                        else if (m.name.StartsWith("OpticPaint_")) { painted++; if (fin == "") fin = m.name.Substring(m.name.IndexOf('_', 12) + 1); }
                    }
                if (own + painted > 0)
                {
                    L($"  optics {name}: {painted} painted ({fin}: rgb_metal_smooth), {own} left in their own sheet - {(own == 0 ? "PASS" : "FAIL")}");
                    if (own > 0) faults++;
                }
            }
            if (pics)
            {
                var b = new Bounds(); bool any = false;
                foreach (var r in holder.GetComponentsInChildren<MeshRenderer>(false)) { if (!r.enabled) continue; if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
                float len = Mathf.Max(0.12f, Mathf.Max(Mathf.Max(b.size.z, b.size.x), b.size.y * 2.1f)), fov = 20f, half = Mathf.Atan(Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * 16f / 9f);
                float d = len * 0.56f / Mathf.Tan(half);
                foreach (var (side, sign) in new[] { ("sun", 1f), ("shade", -1f) })
                {
                    // its right side (the ejection port's) to the sun, then the same side turned away from it
                    holder.rotation = Quaternion.LookRotation(Vector3.Cross(sunFlat * sign, Vector3.up), Vector3.up);
                    yield return null;
                    b = new Bounds(); any = false;
                    foreach (var r in holder.GetComponentsInChildren<MeshRenderer>(false)) { if (!r.enabled) continue; if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
                    Vector3 from = b.center + holder.right * d + Vector3.up * d * 0.10f;
                    yield return Frame(from, b.center, fov, $"{name}_{side}.png");
                    if (len > 0.5f)
                    {
                        Vector3 mid = holder.TransformPoint(new Vector3(0, 0.05f, 0.12f)); float dm = 0.20f / Mathf.Tan(half);
                        yield return Frame(mid + holder.right * dm + Vector3.up * dm * 0.12f, mid, fov, $"{name}_{side}_macro.png");
                        // (-wmvariants, defect 247: where a glint comes from - the same picture with the normal maps off, then
                        //  with no smoothness: what goes with the first is in the maps, with the second only in the geometry)
                        if (side == "sun" && System.Environment.CommandLine.Contains("-wmvariants"))
                        {
                            var mats = holder.GetComponentsInChildren<MeshRenderer>(false).SelectMany(r => r.sharedMaterials).Where(m => m).Distinct().ToList();
                            var bumps = mats.Select(m => m.HasProperty("_BumpScale") ? m.GetFloat("_BumpScale") : 1f).ToList();
                            var smooths = mats.Select(m => m.HasProperty("_Smoothness") ? m.GetFloat("_Smoothness") : 0.5f).ToList();
                            foreach (var m in mats) { m.DisableKeyword("_NORMALMAP"); if (m.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", 0f); }
                            yield return Frame(mid + holder.right * dm + Vector3.up * dm * 0.12f, mid, fov, $"{name}_{side}_macro_nonormal.png");
                            for (int i = 0; i < mats.Count; i++) { if (mats[i].GetTexture("_BumpMap")) mats[i].EnableKeyword("_NORMALMAP"); if (mats[i].HasProperty("_BumpScale")) mats[i].SetFloat("_BumpScale", bumps[i]); if (mats[i].HasProperty("_Smoothness")) mats[i].SetFloat("_Smoothness", 0f); }
                            yield return Frame(mid + holder.right * dm + Vector3.up * dm * 0.12f, mid, fov, $"{name}_{side}_macro_nosmooth.png");
                            for (int i = 0; i < mats.Count; i++) if (mats[i].HasProperty("_Smoothness")) mats[i].SetFloat("_Smoothness", smooths[i]);
                        }
                    }
                }
                holding = false; ThirdPersonCamera.Hold = false;
            }
            holder.gameObject.SetActive(false); Destroy(holder.gameObject);
        }
        // the guns on the trucks: the KPV and the twin 23, with their mounts (the truck and its men are not the weapon)
        if (only == "" || only.Contains("mounted"))
            foreach (bool twin in new[] { false, true })
            {
                var holder = new GameObject("probe technical").transform; holder.position = stage;
                TechnicalModel.Built tb = null;
                try { tb = TechnicalModel.Build(holder, twin); } catch (System.Exception ex) { L($"  FAIL mounted {(twin ? "zu23" : "kpv")}: not built - {ex.Message}"); faults++; }
                yield return null; yield return null;
                if (tb != null && tb.yaw) Audit(twin ? "mounted_zu23" : "mounted_kpv", tb.yaw, tb.gunner);
                if (pics && tb != null && tb.yaw)
                {
                    holder.rotation = Quaternion.LookRotation(Vector3.Cross(sunFlat, Vector3.up), Vector3.up); yield return null;
                    var c = tb.cradle ? tb.cradle.position : tb.yaw.position;
                    yield return Frame(c + holder.right * 3.2f + Vector3.up * 0.5f, c, 24f, $"mounted_{(twin ? "zu23" : "kpv")}_sun.png");
                    holding = false; ThirdPersonCamera.Hold = false;
                }
                holder.gameObject.SetActive(false); Destroy(holder.gameObject);
            }
        L($"{rows} materials read on {list.Count} weapons and the two mounted guns: {faults} faults - {(faults == 0 ? "PASS" : "FAIL")}");
        Finish();
    }
    void Finish() { log?.Close(); csv?.Close(); Application.Quit(); }
}
