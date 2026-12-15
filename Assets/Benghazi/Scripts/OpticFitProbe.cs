using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

// -opticfitprobe (owner, 14 Dec 2026): each optic on each gun of the armoury and each can on each rifle, measured where it
// stands - the Meshy optics and cans of GunOptics - and pictured close from the right:
//   seat    the gap between the optic clamp's seat (its own y 0) and the highest point of the gun under its footprint (the
//           rail's teeth or the mount's), across 12 mm, along the clamp: + it floats, - it sinks (mm)
//   clash   points of the gun inside the optic's box above its seat (the rear sight, the front sight, the cover): how many,
//           the deepest one (mm), and what it is
//   can     the can's axis against the bore line of the muzzle device inside it (mm across), and the gun's furthest point
//           from the axis within the can's length: over the can's radius, something stands through it (the front sight)
// Writes unity_shots_urp/opticfit/opticfit.log and <gun>_<optic>_mount.png, <rifle>_can.png.
[DefaultExecutionOrder(32000)]
public class OpticFitProbe : MonoBehaviour
{
    static bool on;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-opticfitprobe")) return;
        on = true; var go = new GameObject("OpticFitProbe"); DontDestroyOnLoad(go); go.AddComponent<OpticFitProbe>();
    }
    StreamWriter log; string dir; Camera cam;
    void L(string s) { log.WriteLine(s); log.Flush(); }

    // (15 Dec 2026, owner: "a NATO gun's rear sight folds down to lie on the rail under any optic") the machined rear sight's
    // leaf: with an optic on, turned 90 degrees and its highest point how far over its own hinge; with the iron sights, standing
    static readonly string[] FoldGuns = { "m4a1", "hk416", "hk417", "scarh", "hk437", "famas", "g36k", "m249", "hk_mg5" };
    void Fold(Transform gun, string name, int k)
    {
        var pv = GunFactory.Find(gun, "cad rear sight"); string on = k == 0 ? "iron" : new[] { "", "holo", "reddot", "4x" }[k];
        if (!pv) { if (System.Array.IndexOf(FoldGuns, name) >= 0) L($"{name,-14} {on,-6} REAR SIGHT: no folding sight made - FAIL"); return; }
        float top = float.MinValue, hingeY = gun.InverseTransformPoint(pv.position).y;
        foreach (var mf in pv.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!mf.sharedMesh) continue; var m = gun.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            foreach (var v in mf.sharedMesh.vertices) top = Mathf.Max(top, m.MultiplyPoint3x4(v).y);
        }
        float ang = Quaternion.Angle(pv.localRotation, Quaternion.identity); bool shown = pv.gameObject.activeInHierarchy;
        bool ok = k == 0 ? shown && ang < 0.5f : !shown || Mathf.Abs(ang - 90f) < 0.5f;
        L($"{name,-14} {on,-6} REAR SIGHT: {(k == 0 ? "standing" : shown ? "folded" : "taken off")}, turned {ang:F0} deg, its top {(top - hingeY) * 1000f:F1} mm over its hinge - {(ok ? "PASS" : "FAIL")}");
    }
    static readonly string[] OptKey = { "", "optic_holo", "optic_reddot", "optic_sniper" }, OptName = { "iron", "holo", "reddot", "4x" };
    static readonly string[] Glass = { "holo window", "dot lens", "4x lens", "4x eyepiece" };

    void Pic(string file, Vector3 at, Vector3 from, float fov)
    {
        var go = new GameObject("fit camera"); var c = go.AddComponent<Camera>(); if (cam) c.CopyFrom(cam); c.fieldOfView = fov; c.nearClipPlane = 0.01f; c.enabled = false;
        c.cullingMask = ~0; go.transform.position = from; go.transform.rotation = Quaternion.LookRotation(at - from, Vector3.up);
        var rt = new RenderTexture(960, 540, 24); c.targetTexture = rt; c.Render();
        RenderTexture.active = rt; var tex = new Texture2D(960, 540, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 960, 540), 0, 0); tex.Apply(); RenderTexture.active = null;
        File.WriteAllBytes(Path.Combine(dir, file), tex.EncodeToPNG()); c.targetTexture = null; Destroy(rt); Destroy(tex); Destroy(go);
    }
    // every vertex of the gun but the parts named, in the space of 'into'
    static List<(Vector3 p, string what)> Points(Transform gun, Transform into, System.Func<Transform, bool> skip)
    {
        var o = new List<(Vector3, string)>();
        foreach (var mf in gun.GetComponentsInChildren<MeshFilter>(false))
        {
            var r = mf.GetComponent<MeshRenderer>(); if (!r || !r.enabled || !mf.sharedMesh) continue;
            bool sk = false; for (var x = mf.transform; x && x != gun; x = x.parent) if (skip(x)) { sk = true; break; }
            if (sk) continue;
            if (!mf.sharedMesh.isReadable) continue;
            var m = into.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            foreach (var v in mf.sharedMesh.vertices) o.Add((m.MultiplyPoint3x4(v), mf.name));
        }
        return o;
    }
    // the optic's underside and top over a 1 mm grid (its own space), and the gun's surfaces in the same columns: the seat
    // under the clamp (x +-6 mm, the clamp's length) and every column where the gun stands over the optic's underside
    // (over the rail's own top - the rail under the clamp and the jaws round it are the seat, not a clash)
    void Optic(Transform gun, string name, int k)
    {
        var model = gun.GetComponentsInChildren<Transform>(false).FirstOrDefault(x => x.name == OptKey[k]);
        if (!model) { L($"{name,-14} {OptName[k],-6} no model"); return; }
        var mt = GunFactory.OpticInfo(OptKey[k]); float hl = Mathf.Max(0.01f, mt.clampLen * 0.5f);
        const float st = 0.001f; float x0 = -mt.width * 0.5f - 0.002f, z0 = mt.rearZ - 0.002f;
        int nx = Mathf.CeilToInt((mt.width + 0.004f) / st) + 1, nz = Mathf.CeilToInt((mt.frontZ - mt.rearZ + 0.004f) / st) + 1, n = nx * nz;
        var low = new float[n]; var top = new float[n]; var gmax = new float[n]; var gname = new string[n];
        for (int c = 0; c < n; c++) { low[c] = top[c] = float.NaN; gmax[c] = float.NegativeInfinity; }
        GunFactory.SurfaceGrid(model, model, null, x0, z0, st, nx, nz, -0.05f, 0.2f, (i, j, y, nm) => { int c = i * nz + j; if (float.IsNaN(low[c]) || y < low[c]) low[c] = y; if (float.IsNaN(top[c]) || y > top[c]) top[c] = y; });
        float seat = float.NegativeInfinity; string seatName = "";
        GunFactory.SurfaceGrid(gun, model, x => x == model || Glass.Contains(x.name), x0, z0, st, nx, nz, -0.03f, mt.height + 0.01f, (i, j, y, nm) =>
        {
            int c = i * nz + j; float px = x0 + i * st, pz = z0 + j * st;
            if (Mathf.Abs(px) <= 0.006f && Mathf.Abs(pz) <= hl && y <= 0.003f && y > seat) { seat = y; seatName = nm; }
            if (!float.IsNaN(top[c]) && y < top[c] && y > gmax[c]) { gmax[c] = y; gname[c] = nm; }
        });
        int clash = 0; float pen = 0f, zLo = 9f, zHi = -9f; string cw = "";
        for (int i = 0; i < nx; i++) for (int j = 0; j < nz; j++)
        {
            int c = i * nz + j; if (float.IsNaN(low[c]) || float.IsNegativeInfinity(gmax[c])) continue;
            float d = gmax[c] - Mathf.Max(low[c], 0f); if (d <= 0.0008f) continue;
            clash++; float gz = gun.InverseTransformPoint(model.TransformPoint(new Vector3(x0 + i * st, gmax[c], z0 + j * st))).z;
            zLo = Mathf.Min(zLo, gz); zHi = Mathf.Max(zHi, gz); if (d > pen) { pen = d; cw = gname[c]; }
        }
        float gap = float.IsNegativeInfinity(seat) ? float.NaN : -seat * 1000f;
        string v = float.IsNaN(gap) ? "FAIL (no rail under it)" : Mathf.Abs(gap) <= 0.5f && clash == 0 ? "PASS" : "FAIL";
        var seatAt = gun.InverseTransformPoint(model.position);
        L($"{name,-14} {OptName[k],-6} clamp at z {seatAt.z:F3} y {seatAt.y:F4}: seat gap {gap,6:+0.00;-0.00} mm ({seatName}); clash {clash} mm2{(clash > 0 ? $", {pen * 1000:F1} mm into the optic's underside at gun z {zLo:F3}..{zHi:F3} ({cw})" : "")} - {v}");
        // (14 Dec 2026, the AK family's two mountings: the sight line over the receiver's cover - the highest gun surface
        //  under the optic's middle line, the optic, its mount and riser left out, the median of the columns over the
        //  clamp +-30 mm - and over the bore, the muzzle's height; the side mount of the AK-47/74/103 against the AK-12's rail)
        {
            var colTop = new Dictionary<int, float>(); float sy = seatAt.y;
            GunFactory.SurfaceGrid(gun, gun, x => x == model || x.name == "rifle optics" || x.name == "rifle mount" || x.name.Contains("riser") || x.name.StartsWith("Optic") && x.name.Length == 6 || Glass.Contains(x.name),
                -0.004f, seatAt.z - 0.03f, 0.001f, 9, 61, sy - 0.12f, sy - 0.0005f, (i, j, y, nm) => { int c = i * 61 + j; if (!colTop.ContainsKey(c) || y > colTop[c]) colTop[c] = y; });
            var tops = colTop.Values.OrderBy(y => y).ToList(); float cover = tops.Count > 0 ? tops[tops.Count / 2] : float.NaN;
            var mz = gun.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == "Muzzle home") ?? gun.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == "Muzzle");
            float axis = sy + mt.opticCenterY, bore = mz ? gun.InverseTransformPoint(mz.position).y : float.NaN;
            L($"{name,-14} {OptName[k],-6} HEIGHT sight line {axis * 1000:F1} mm: over the seat {mt.opticCenterY * 1000:F1}, over the cover {(axis - cover) * 1000:F1} (cover top {cover * 1000:F1}), over the bore {(axis - bore) * 1000:F1}; optic {(mt.frontZ - mt.rearZ) * 1000:F0} mm long, {mt.height * 1000:F0} mm tall over its seat {(sy - cover) * 1000:F1} mm over the cover");
        }
        var at = model.position + model.up * mt.opticCenterY * 0.5f + model.forward * (mt.rearZ + mt.frontZ) * 0.5f;
        float span = Mathf.Max(0.10f, mt.frontZ - mt.rearZ);
        Pic($"{name}_{OptName[k]}_mount.png", at, at + gun.right * span * 2.0f + gun.up * 0.02f, 24f);
    }
    void Can(Transform gun, string name)
    {
        var can = gun.GetComponentsInChildren<Transform>(false).FirstOrDefault(x => x.name == "rifle suppressor");
        var model = can ? can.GetComponentsInChildren<Transform>(false).FirstOrDefault(x => x.name.StartsWith("suppressor_")) : null;
        if (!model) { L($"{name,-14} can    no model"); return; }
        var mt = GunFactory.OpticInfo(model.name);
        var pts = Points(gun, model, x => x == model || x.name == "rifle kit" || x.name == "rifle optics" || x.name == "Magazine");
        // the muzzle device inside the can's rear: its middle across is the bore line
        // the muzzle device inside the can's seat in 1 mm slices - or, where the barrel ends short of it (the AK-47), inside its
        // stub: the middle of each slice's outline, and their median - a brake cut on one side does not pull it off the bore
        var mids = new List<Vector2>();
        void Slices(float a, float b)
        {
            for (float z = a; z < b; z += 0.001f)
            {
                float zz = z; var sl = pts.Where(p => p.p.z >= zz && p.p.z < zz + 0.001f && new Vector2(p.p.x, p.p.y).magnitude < mt.canRadius).Select(p => p.p).ToList();
                if (sl.Count < 3) continue;
                mids.Add(new Vector2((sl.Min(p => p.x) + sl.Max(p => p.x)) * 0.5f, (sl.Min(p => p.y) + sl.Max(p => p.y)) * 0.5f));
            }
        }
        Slices(0.004f, 0.045f); if (mids.Count < 3) { mids.Clear(); Slices(mt.rearZ + 0.002f, 0.004f); }
        Vector2 c = mids.Count > 0 ? new Vector2(Median(mids.Select(m => m.x)), Median(mids.Select(m => m.y))) : new Vector2(float.NaN, float.NaN);
        float rMax = 0f; string rw = "";
        foreach (var (p, w) in pts) if (p.z > mt.rearZ && p.z < mt.canFrontZ) { float r = new Vector2(p.x, p.y).magnitude; if (r > rMax) { rMax = r; rw = w; } }
        float off = c.magnitude * 1000f; bool through = rMax > mt.canRadius - 0.001f;
        string v = !float.IsNaN(off) && off <= 0.5f && !through ? "PASS" : "FAIL";
        L($"{name,-14} can    {model.name}: axis off the bore {off:F2} mm ({c.x * 1000:+0.00;-0.00}, {c.y * 1000:+0.00;-0.00}) from {mids.Count} slices of the muzzle device; the gun's furthest point within the can {rMax * 1000:F1} mm from its axis (can {mt.canRadius * 1000:F1}: {(through ? "THROUGH it - " + rw : "inside")}) - {v}");
        var at = model.position + model.forward * 0.02f;
        Pic($"{name}_can.png", at, at + gun.right * 0.45f + gun.up * 0.03f, 26f);
    }
    static float Median(IEnumerable<float> a) { var l = a.OrderBy(x => x).ToList(); return l.Count == 0 ? float.NaN : l[l.Count / 2]; }
    IEnumerator Start()
    {
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp/opticfit")); Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, "*.png")) File.Delete(f);
        log = new StreamWriter(Path.Combine(dir, "opticfit.log"));
        yield return new WaitForSecondsRealtime(1.2f);
        HeroRoster.Mode = HeroRoster.MissionMode.FreeAssault; Difficulty.Set(Difficulty.Level.Advanced, "opticfitprobe");
        GameStart.DeployForTest(HeroRoster.MissionMode.FreeAssault);
        yield return new WaitForSecondsRealtime(2.0f);
        var pc = FindFirstObjectByType<PlayerController>(); cam = Camera.main;
        foreach (var e in EnemyAI.All.ToList()) if (e) e.gameObject.SetActive(false);
        Vector3 stage = (pc ? pc.transform.position : Vector3.zero) + Vector3.up * 40f;
        string[] rifles = { "ak47", "ak74", "ak12", "ak103b", "ak103g", "m4a1", "hk416", "hk417", "scarh", "hk437", "famas", "g36k" };
        int pass = 0, fail = 0;
        for (int rk = 0; rk < rifles.Length; rk++)
        {
            if (!GunFactory.RifleInstalled(rk)) continue;
            for (int k = 1; k <= 3; k++)
            {
                var holder = new GameObject("fit holder").transform; holder.position = stage; holder.rotation = Quaternion.identity;
                var t = GunFactory.AK(holder, true, rk); GunFactory.RifleSetOptic(t, k); GunFactory.RifleSetKit(t, true, 0);
                yield return null; Optic(t, rifles[rk], k); Fold(t, rifles[rk], k);
                if (k == 1) { Can(t, rifles[rk]); GunFactory.RifleSetOptic(t, 0); Fold(t, rifles[rk], 0); GunFactory.RifleSetOptic(t, k); }
                Destroy(holder.gameObject); yield return null;
            }
        }
        for (int mk = 0; mk < GunFactory.MgKeys.Length; mk++)
            for (int k = 1; k <= 3; k++)
            {
                var holder = new GameObject("fit holder").transform; holder.position = stage; holder.rotation = Quaternion.identity;
                var t = GunFactory.GPMG(holder, mk); GunFactory.PkmSetOptic(t, k);
                yield return null; Optic(t, GunFactory.MgKeys[mk], k); Fold(t, GunFactory.MgKeys[mk], k);
                if (k == 1) { GunFactory.PkmSetOptic(t, 0); Fold(t, GunFactory.MgKeys[mk], 0); GunFactory.PkmSetOptic(t, k); }
                Destroy(holder.gameObject); yield return null;
            }
        // (owner, 14 Dec 2026: "mounted right, or reversed?") each optic on the M4A1 and each can, from its right, its left, above
        // and from behind (the eye's side): the holo's battery cap at the front on the right, the reflex sight's lens in front
        // of its emitter's deck, the scope's eyepiece and power ring at the back, its bell in front, its windage on the right
        for (int k = 1; k <= 3; k++)
        {
            var holder = new GameObject("orient holder").transform; holder.position = stage; holder.rotation = Quaternion.identity;
            int rk = 5; var t = GunFactory.AK(holder, true, rk); GunFactory.RifleSetOptic(t, k); yield return null;
            var model = t.GetComponentsInChildren<Transform>(false).FirstOrDefault(x => x.name == OptKey[k]);
            if (model)
            {
                var mt = GunFactory.OpticInfo(OptKey[k]); float span = Mathf.Max(0.12f, mt.frontZ - mt.rearZ);
                var at = model.position + model.up * mt.opticCenterY * 0.6f + model.forward * (mt.rearZ + mt.frontZ) * 0.5f;
                Pic($"orient_{OptName[k]}_right.png", at, at + t.right * span * 2.2f + t.up * 0.03f, 26f);
                Pic($"orient_{OptName[k]}_left.png", at, at - t.right * span * 2.2f + t.up * 0.03f, 26f);
                Pic($"orient_{OptName[k]}_top.png", at, at + t.up * span * 2.4f - t.forward * 0.01f, 26f);
                var eye = model.position + model.up * mt.opticCenterY;
                Pic($"orient_{OptName[k]}_rear.png", eye, eye - t.forward * 0.45f + t.up * 0.02f + t.right * 0.02f, 24f);
            }
            Destroy(holder.gameObject); yield return null;
        }
        foreach (int rk in new[] { 0, 5 })
        {
            var holder = new GameObject("orient holder").transform; holder.position = stage; holder.rotation = Quaternion.identity;
            var t = GunFactory.AK(holder, true, rk); GunFactory.RifleSetOptic(t, 0); GunFactory.RifleSetKit(t, true, 0); yield return null;
            var can = t.GetComponentsInChildren<Transform>(false).FirstOrDefault(x => x.name == "rifle suppressor");
            if (can) { var at = can.position + can.forward * 0.09f; Pic($"orient_can_{rifles[rk]}_right.png", at, at + t.right * 0.42f + t.up * 0.04f, 30f); Pic($"orient_can_{rifles[rk]}_left.png", at, at - t.right * 0.42f + t.up * 0.04f, 30f); }
            Destroy(holder.gameObject); yield return null;
        }
        log.Close();
        var text = File.ReadAllText(Path.Combine(dir, "opticfit.log")); pass = text.Split('\n').Count(l => l.TrimEnd().EndsWith("PASS")); fail = text.Split('\n').Count(l => l.TrimEnd().EndsWith("FAIL"));
        File.AppendAllText(Path.Combine(dir, "opticfit.log"), $"optics slid along their rails: {GunFactory.OpticShiftLog}\nOpticFitProbe: {pass} PASS, {fail} FAIL\n");
        Application.Quit();
    }
}
