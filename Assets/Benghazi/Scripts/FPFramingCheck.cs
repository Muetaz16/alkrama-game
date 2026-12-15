using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

// Benghazi.exe -fpframingcheck [-fptag before|after] [-fpright] (owner, Round 4, Dec 2026: the first-person gun's size, the
// optics' clearance and the framing against the modern shooter's pictures). Every weapon x every optic it takes x both
// shoulders, at the ready and on the sights, measured off the gun camera's own picture. Writes
// ../unity_shots_urp/fpframing_<tag>/framing.log, framing.csv and a picture of each (ready / ads).
//   Area%     the share of the screen the gun, its optic and the arms cover (drawn alone, the gun camera's copy)
//   TopY      the highest pixel of them (0 the bottom, 1 the top)
//   CrossPx   their pixels in the crosshair box |x-0.5| < 0.09, |y-0.5| < 0.09 (at the ready it must be empty)
//   OptX/OptT the optic and its mount alone: the edge nearest the middle (x) and its top
//   BackZ     the back of the receiver cover in front of the eye (cm)
//   Aim       on the sights, where the post's tip / the optic's dot falls (0.5, 0.5 the middle)
//   Palm      the support hand's palm to the gun (mm)
//   AWS       the muzzle as the gun camera draws it and as AsWorldSees hands it to the world (px apart)
// (14 Dec 2026, the owner: every rifle and machine gun the AK-47's size and height - the gate at the ready is now its distance,
//  the AK-47 iron's, the cover end at 0.335 and the stock root under 0.32; area and ClearPx, the nearest of the gun to the
//  crosshair in pixels of 1280x720, logged. What follows is the older gate, kept for the sights:)
// Gate, each row: crosshair box empty at the ready; TopY <= 0.52 on irons, <= 0.60 with an optic, the optic at x >= 0.58
// (right shoulder) / <= 0.42 (left); Area 13-20 % (rifles), 16-22 % (PKM, M249); on the sights the aim point within 0.005
// of the middle; palm within 3 mm; AsWorldSees within 1 px. And 0 console errors over the run.
public class FPFramingCheck : MonoBehaviour
{
    static bool on;
    // the AK-47 at the ready, iron sights, right shoulder (cod_gate52b, 14 Dec 2026): its share of the picture and its cover end's height
    const float AkArea = 18.4f, AkCoverY = 0.335f;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-fpframingcheck")) return;
        on = true; var go = new GameObject("FPFramingCheck"); DontDestroyOnLoad(go); go.AddComponent<FPFramingCheck>();
    }
    static string Arg(string name, string def)
    {
        var a = System.Environment.GetCommandLineArgs(); int i = System.Array.IndexOf(a, name);
        return i >= 0 && i + 1 < a.Length ? a[i + 1] : def;
    }

    StreamWriter log, csv; string dir; int errors; readonly List<string> errs = new();
    void L(string s) { log.WriteLine(s); log.Flush(); }
    void OnLog(string msg, string st, LogType t) { if (t == LogType.Exception || t == LogType.Error || t == LogType.Assert) { lock (errs) { errors++; if (errs.Count < 20) errs.Add(t + " " + msg.Split('\n')[0]); } } }

    struct Combo { public int stock; public string name; public int slot, rifle, mg, optic; public bool mgClass, irons; }
    static readonly string[] RifleNames = { "ak47", "ak74", "ak12", "ak103b", "ak103g", "m4a1", "hk416", "hk417", "scarh", "hk437", "famas", "g36k" }, RifleOpt = { "iron", "holo", "reddot", "4x" }, MgOpt = { "iron", "holo", "reddot", "4x" };

    WeaponController wc; ThirdPersonCamera rig; PlayerController pc; float lookYaw, lookPitch;
    int rows, fails;

    IEnumerator Start()
    {
        string tag = Arg("-fptag", "now");
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp/fpframing_" + tag));
        Directory.CreateDirectory(dir); foreach (var f in Directory.GetFiles(dir)) File.Delete(f);
        log = new StreamWriter(Path.Combine(dir, "framing.log")); csv = new StreamWriter(Path.Combine(dir, "framing.csv"));
        csv.WriteLine("combo,shoulder,state,area,topY,crossPx,optX,optTop,backZcm,yaw,roll,gunFov,aimX,aimY,palmMm,awsPx,verdict,why,magPct,magTop,coverX,coverY,tuneKey,clearPx"); csv.Flush();
        Application.logMessageReceivedThreaded += OnLog;
        Application.wantsToQuit += () => { try { string st = System.Environment.StackTrace.Replace("\n", " | "); Debug.Log($"[quit] asked at {Time.realtimeSinceStartup:F0} s by: {st.Substring(0, Mathf.Min(900, st.Length))}"); } catch { } return true; }; Application.focusChanged += f => Debug.Log($"[focus] {(f ? "back" : "lost")} at {Time.realtimeSinceStartup:F0} s");      // (runs end part-way and cleanly: a script's Quit shows its caller, a window closed from outside shows none)
        yield return new WaitForSecondsRealtime(1.5f);
        ViewModel.ProbeStill = !System.Environment.CommandLine.Contains("-fpsway");     // the pose the fit laid, held still (with -fpsway: as it breathes)
        GameStart.DeployForTest(HeroRoster.MissionMode.VerticalSlice, 6);
        yield return new WaitForSeconds(3f);
        pc = FindFirstObjectByType<PlayerController>(); if (!pc) { L("no player"); Finish(); yield break; }
        var ph = pc.GetComponent<PlayerHealth>(); if (ph) ph.invulnerable = true;
        // (not deactivated: other systems start coroutines on them, and an inactive one is a console error. Their minds off and
        //  out of the pictures)
        foreach (var e in EnemyAI.All.ToList()) if (e) { e.enabled = false; foreach (var r in e.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = true; }
        wc = pc.GetComponent<WeaponController>(); rig = FindFirstObjectByType<ThirdPersonCamera>();
        pc.externalInput = true; wc.externalInput = true; rig.externalInput = true; wc.SetView(true);
        HeroRoster.Unrestricted = true; lookYaw = rig.yaw; lookPitch = 2f;
        StartCoroutine(KeepCombat());
        yield return new WaitForSeconds(1f);
        L($"{SystemInfo.graphicsDeviceName} {Screen.width}x{Screen.height}; ViewFov {ViewModel.ViewFov:F1}; world fp fov {WeaponController.FirstPersonFov:F1}");

        var combos = new List<Combo>();
        for (int rk = 0; rk < GunFactory.RifleCount; rk++)
        {
            if (!GunFactory.RifleInstalled(rk)) { L($"rifle {RifleNames[rk]} not installed - skipped"); continue; }
            for (int o = 0; o < GunFactory.RifleOpticCount; o++) combos.Add(new Combo { name = $"{RifleNames[rk]}_{RifleOpt[o]}", slot = 0, rifle = rk, mg = -1, optic = o, irons = o == 0 });
            // (-fpstocks) the arsenal's rifles with each of the four other stocks, on the irons: the stock is behind the hands
            // and must change nothing of the picture ahead of them
            if (GunFactory.RifleTakesStocks(rk) && System.Environment.CommandLine.Contains("-fpstocks"))
                for (int sk = 1; sk < GunFactory.AkStockCount; sk++) combos.Add(new Combo { name = $"{RifleNames[rk]}_iron_{GunFactory.AkStockKeys[sk]}", slot = 0, rifle = rk, mg = -1, optic = 0, irons = true, stock = sk });
        }
        combos.Add(new Combo { name = "svd_pso1", slot = 1, rifle = -1, mg = -1, optic = 1 });
        for (int mk = 0; mk < GunFactory.MgCount; mk++)
            for (int o = 0; o < 4; o++)
                combos.Add(new Combo { name = $"{GunFactory.MgKeys[mk]}_{MgOpt[o]}", slot = 3, rifle = -1, mg = mk, optic = o, mgClass = true, irons = o == 0 });
        combos.Add(new Combo { name = "rpg7_iron", slot = 4, rifle = -1, mg = -1, optic = 0, irons = true });
        string only = Arg("-fponly", ""); if (only != "") combos = combos.Where(c => only.Split(',').Any(s => c.name.StartsWith(s))).ToList();
        bool rightOnly = System.Environment.CommandLine.Contains("-fpright");

        foreach (var c in combos)
        {
            // as the armory does it
            HeroRoster.SecondWeapon = 0; HeroRoster.PrimaryWeapon = 0;
            if (c.rifle >= 0) { HeroRoster.Rifle = c.rifle; HeroRoster.RifleOptic = c.optic; HeroRoster.RifleStock = c.stock; }
            else { HeroRoster.RifleOptic = 0; }
            if (c.mg >= 0) { HeroRoster.MachineGun = c.mg; HeroRoster.PkmOptic = c.optic; }
            wc.ApplyLoadout(); yield return null;
            wc.supportShoulder = false;
            wc.SelectSlot(c.slot == 0 ? 2 : 0); yield return new WaitForSeconds(0.5f);
            wc.SelectSlot(c.slot); yield return new WaitForSeconds(1.6f);
            // (13 Dec 2026: now and then the call lands while the put-away of the other is still running and is dropped - 6 of
            //  the arsenal's stock rows were lost so. Asked again, up to three times, before it counts as a failure)
            for (int again = 0; again < 3 && wc.current != c.slot; again++) { L($"  ({c.name}: still on slot {wc.current} - selected again)"); wc.SelectSlot(c.slot); yield return new WaitForSeconds(1.6f); }
            if (wc.current != c.slot) { L($"{c.name}: NOT selected (slot {wc.current}) - FAIL"); fails++; continue; }
            foreach (bool left in rightOnly || c.slot == 4 ? new[] { false } : new[] { false, true })      // (the RPG-7 is always on the right shoulder: WeaponController.leftShoulder)
            {
                wc.supportShoulder = left; wantAim = false; yield return new WaitForSeconds(left ? 1.8f : 0.6f);
                Look(); yield return new WaitForSeconds(0.6f);
                yield return Settle(false, 6f);
                string sh = left ? "L" : "R";
                // (-fptune, 14 Dec 2026: each gun brought to its share of the picture at the ready - rifles 18 %, machine guns 20 % -
                //  by its distance (ViewModel.ReadyNear): measured, moved by the root of the ratio, settled and measured again,
                //  up to eight times; the table written out at the end, ready_tune.txt beside the pictures)
                if (System.Environment.CommandLine.Contains("-fptune") && c.slot != 1 && c.slot != 4)
                {
                    int tmask = (1 << ViewModel.GunLayer) | (1 << ViewModel.ArmsLayer); float target = AkArea;
                    for (int it = 0; it < 8; it++)
                    {
                        yield return new WaitForEndOfFrame();
                        var pa = Draw(wc.View.ViewCamera, tmask, null);
                        string key = wc.View.TuneKeyNow; float s0 = wc.View.TuneScaleNow;
                        if (Mathf.Abs(pa.area - target) < 0.45f) { L($"  tune {key}: {pa.area:F2} % at {s0:F3} - kept"); break; }
                        float k = Mathf.Clamp(Mathf.Pow(pa.area / target, 0.6f), 0.8f, 1.25f);
                        wc.View.TuneScaleSet(s0 * k);
                        L($"  tune {key}: {pa.area:F2} % at {s0:F3} -> {s0 * k:F3}");
                        yield return new WaitForSeconds(0.4f); yield return Settle(false, 4f);
                    }
                }
                yield return Shot($"{c.name}_{sh}_ready.png");
                yield return new WaitForEndOfFrame();
                for (int again = 0; again < 3 && !(wc.View.visible && wc.View.aimT < 0.01f && !wc.View.Busy); again++)      // (caught put away or half on the sights: the ready again)
                {
                    L($"  (not at the ready under the shot: visible {wc.View.visible}, aimT {wc.View.aimT:F2}, busy {wc.View.Busy} - again)");
                    wantAim = false; yield return Settle(false, 6f); yield return Shot($"{c.name}_{sh}_ready.png"); yield return new WaitForEndOfFrame();
                }
                for (int tr = 0; tr < 4 && Probe0(); tr++) { yield return new WaitForSeconds(0.5f); yield return new WaitForEndOfFrame(); }
                Row(c, left, false);
                if (!left && System.Environment.CommandLine.Contains("-fpsightmacro")) SightMacro(c.name);
                if (System.Environment.CommandLine.Contains("-fpstates") && Arg("-fpstateson", "ak47_iron").Split(',').Contains(c.name)) yield return States(c, left);
                if (System.Environment.CommandLine.Contains("-fpcodstates") && Arg("-fpcodon", "ak47_iron,m4a1_iron,hk416_iron,hk_mg5_iron,pkm_iron").Split(',').Contains(c.name)) yield return CodStates(c, left);
                if (System.Environment.CommandLine.Contains("-fpreadyonly")) continue;
                wantAim = true; yield return new WaitForSeconds(1.9f); Look(); yield return new WaitForSeconds(0.3f);
                yield return Settle(true, 6f);
                yield return Shot($"{c.name}_{sh}_ads.png");
                yield return new WaitForEndOfFrame();
                // (the game let go of the aim under the shot - a mission event freezes the hands a moment: the aim taken again and the shot again)
                for (int again = 0; again < 3 && !OnSights; again++)
                {
                    L($"  (the aim was let go under the shot: Aiming {wc.Aiming}, aimT {wc.View.aimT:F2}, frozen {wc.frozen} - aimed again)");
                    wantAim = false; yield return new WaitForSeconds(0.6f); wantAim = true; yield return new WaitForSeconds(1.9f);
                    yield return Settle(true, 6f); yield return Shot($"{c.name}_{sh}_ads.png"); yield return new WaitForEndOfFrame();
                }
                for (int tr = 0; tr < 4 && !(c.slot == 1 || c.optic == 3 && c.slot != 4) && Probe0(); tr++) { yield return new WaitForSeconds(0.5f); yield return new WaitForEndOfFrame(); }      // (the 4x and the PSO-1: the scope's picture in place of the gun - nothing to draw again)
                Row(c, left, true);
                wantAim = false; yield return new WaitForSeconds(0.5f);
            }
            wc.supportShoulder = false;
        }
        // a burst on the AK, for the muzzle flash and the tracer where the muzzle is seen (AsWorldSees)
        HeroRoster.Rifle = 0; HeroRoster.RifleStock = 0; HeroRoster.RifleOptic = 0; HeroRoster.MachineGun = 0; HeroRoster.PkmOptic = 0; wc.ApplyLoadout(); wc.SelectSlot(0); yield return new WaitForSeconds(1.6f);
        Look(); wc.fireHeld = true; yield return new WaitForSeconds(0.13f); yield return Shot("ak47_fire_ready.png"); float aws = wc.View.AsWorldSeesErrorPx(); wc.fireHeld = false;
        L($"fire: muzzle as drawn vs AsWorldSees {aws:F2} px - {(aws <= 1f ? "PASS" : "FAIL")}"); if (aws > 1f) fails++;
        // the frame, on the AK at the ready
        yield return new WaitForSeconds(1f); int n = 0; float t0 = Time.realtimeSinceStartup; int fr0 = ViewModel.FitRuns;
        ViewModel.Prof.Clear(); ViewModel.Profiling = true; ViewModel.CostN = 0; ViewModel.CostCount = true;
        while (Time.realtimeSinceStartup - t0 < 3f) { n++; yield return null; }
        ViewModel.Profiling = false; ViewModel.CostCount = false;
        { var cs = ViewModel.CostSamples.Take(ViewModel.CostN).OrderBy(x => x).ToArray(); if (cs.Length > 0) L($"ViewModel per frame: median {cs[cs.Length / 2]:F2} ms, 95th {cs[(int)(cs.Length * 0.95f)]:F2} ms, max {cs[cs.Length - 1]:F2} ms over {cs.Length} frames"); }
        L($"frame: {(Time.realtimeSinceStartup - t0) * 1000f / n:F2} ms over {n} frames; ViewModel {ViewModel.CostMs:F2} ms; fits in the window {ViewModel.FitRuns - fr0}; {wc.View.PalmDebug()}");
        foreach (var kv in System.Linq.Enumerable.Take(System.Linq.Enumerable.OrderByDescending(ViewModel.Prof, q => q.Value), 8)) L($"  prof {kv.Key}: {kv.Value / n:F2} ms/frame");
        Finish();
    }

    void Look() { rig.yaw = lookYaw; rig.pitch = lookPitch; }
    // (a mission event - a radio cut-in, the battle support's camera - freezes the controls for a moment: the aim is let go, the
    //  gun hidden. Wait it out, then give the palm its second and a half to find its seat again)
    IEnumerator Settle(bool ads, float max)
    {
        float t0 = Time.time; bool waited = false;
        while (Time.time - t0 < max && (wc.View.Busy || (ads ? !(wc.Aiming && wc.View.aimT > 0.99f) : !wc.View.visible || wc.View.aimT > 0.01f))      /* (on the sights of a scope the gun is put away for its picture) */) { waited = true; yield return null; }
        if (waited) { L($"  (waited {Time.time - t0:F1} s for the {(ads ? "sights" : "ready")}: visible {wc.View.visible}, aimT {wc.View.aimT:F2})"); yield return new WaitForSeconds(1.6f); }
        // (the hold settled: the support palm's 90 frames of finding its seat on this pose done, as after a moment held still in play)
        float t1 = Time.time; while (Time.time - t1 < 3f && wc.View.PalmTriesNow(ads) < 90) yield return null;
    }
    bool OnSights => wc.Aiming && wc.View.aimT > 0.99f;
    bool wantAim;
    IEnumerator KeepCombat() { while (wc) { if (wc.View) wc.View.combatAt = Time.time; wc.externalInput = pc.externalInput = rig.externalInput = true; Look(); wc.aimHeld = wantAim; pc.aiming = wantAim; yield return null; } }      // (the deploy hands the controls back to the mouse a moment later: taken again every frame)      // (held every frame: a paused frame lets go of the aim button)
    IEnumerator Shot(string file) { yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(Path.Combine(dir, file)); yield return null; }

    // the gun camera's picture drawn again alone, magenta behind: everything else is gun, optic or arms
    struct Pic { public float area, top, minX, maxX, bottom, clear; public int cross; }
    Pic Draw(Camera src, int mask, System.Func<Renderer, bool> keep)
    {
        const int W = 640, H = 360;
        var off = new List<Renderer>();
        if (keep != null) foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None)) if (r.enabled && !r.forceRenderingOff && ((1 << r.gameObject.layer) & mask) != 0 && !keep(r)) { r.forceRenderingOff = true; off.Add(r); }
        var go = new GameObject("framing probe cam"); var c = go.AddComponent<Camera>(); c.CopyFrom(src); c.enabled = false;
        c.clearFlags = CameraClearFlags.SolidColor; c.backgroundColor = new Color(1, 0, 1, 1); c.cullingMask = mask; c.allowHDR = false; c.allowMSAA = false;
        var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32); c.targetTexture = rt; c.Render();
        var was = RenderTexture.active; RenderTexture.active = rt; var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply(); RenderTexture.active = was;
        foreach (var r in off) r.forceRenderingOff = false;
        var px = tex.GetPixels32(); var p = new Pic { minX = 2, maxX = -1, top = 0, bottom = 2, clear = 9999f }; int nn = 0;
        for (int i = 0; i < px.Length; i++)
        {
            var q = px[i]; if (q.r > 200 && q.g < 60 && q.b > 200) continue;
            nn++; int y = i / W, x = i % W; float fx = (x + 0.5f) / W, fy = (y + 0.5f) / H;
            if (fy > p.top) p.top = fy; if (fy < p.bottom) p.bottom = fy; if (fx < p.minX) p.minX = fx; if (fx > p.maxX) p.maxX = fx;
            if (Mathf.Abs(fx - 0.5f) < 0.09f && Mathf.Abs(fy - 0.5f) < 0.09f) p.cross++;
            float dcx = (fx - 0.5f) * 1280f, dcy = (fy - 0.5f) * 720f, dc = Mathf.Sqrt(dcx * dcx + dcy * dcy); if (dc < p.clear) p.clear = dc;      // (the nearest of the gun to the crosshair, in pixels of 1280x720)
        }
        p.area = nn * 100f / px.Length; c.targetTexture = null; Destroy(rt); Destroy(tex); Destroy(go);
        return p;
    }
    // the magazine (or the machine gun's ammo box) of the gun in the hands
    static bool IsMag(Renderer r)
    {
        for (var t = r.transform; t; t = t.parent)
        {
            string n = t.name.ToLowerInvariant();
            if (n == "mag" || n.EndsWith(" mag") || n.EndsWith("_mag") || n.StartsWith("mag ") || n.Contains("magazine") || n.Contains("ammo box")) return !n.Contains("pouch") && !n.Contains("vest");
            if (n.StartsWith("hold ")) break;
        }
        return false;
    }
    static bool IsOptic(Renderer r)
    {
        for (var t = r.transform; t; t = t.parent)
        {
            string n = t.name;
            if (n == "rifle optics" || n == "rifle mount" || n == "Optic1" || n == "Optic2" || n == "Optic3" || n.Contains("pso") || n.Contains("eyecup") || n.Contains("scope")) return true;
            if (n == "Hold 0" || n == "Hold 1" || n == "Hold 3" || n == "Hold 4") break;
        }
        return false;
    }

    // (the gun caught between two weapons or hidden: nothing drawn - wait and draw again rather than log a 0 %)
    bool Probe0() { var p = Draw(wc.View.ViewCamera, (1 << ViewModel.GunLayer) | (1 << ViewModel.ArmsLayer), null); if (p.area < 1f) { L($"  (nothing drawn: visible {wc.View.visible}, busy {wc.View.Busy}, slot {wc.current} - drawn again)"); return true; } return false; }
    void Row(Combo c, bool left, bool ads)
    {
        var vm = wc.View; var vc = vm.ViewCamera;
        int mask = (1 << ViewModel.GunLayer) | (1 << ViewModel.ArmsLayer);
        var all = Draw(vc, mask, null);
        bool hasOptic = !c.irons;
        var opt = hasOptic ? Draw(vc, mask, IsOptic) : new Pic { minX = -1, maxX = -1 };
        var mag = !ads ? Draw(vc, mask, IsMag) : new Pic(); var ce0 = vm.CoverEndViewport();
        var aim = vm.AimPointViewport(); float palm = vm.SupportPalmMm(), aws = vm.AsWorldSeesErrorPx(), back = vm.BackZcm; var rot = vm.ReadyTurnNow;
        if (!ads) L($"  cod {vm.TuneKeyNow}: {vm.MagDropNow}; ready {vm.ReadyTurnNow} cam fov {vc.fieldOfView:F1} aspect {vc.aspect:F3}");
        bool scopePic = ads && (c.slot == 1 || c.optic == 3);       // the 4x / the PSO-1: the scope's own picture takes over the screen
        var why = new List<string>();
        if (!ads)
        {
            if (c.slot != 4 && c.slot != 1)
            {
                // THE READY'S INVARIANTS (owner, 14 Dec 2026, his second picture): the top of the gun - rail, sights, optic - at
                // 0.52 of the height or under (owner, 14 Dec 2026: his second picture puts the front post at 0.52; was 0.48); the end of the receiver cover 0.76-0.94 across (mirrored from the left shoulder)
                // and 0.06-0.34 up; the root of the stock 0.84-0.99 across and 0-0.16 up; the magazine's bottom under the bottom
                // edge (and none of it hanging in the picture: drawn alone, nothing in front of it); 17-19 % of the screen for
                // a rifle, 19-21 for a machine gun
                var ce = vm.CoverEndViewport(); float cex = left ? 1 - ce.x : ce.x;
                // (and at its height: the cover end where the AK-47's stands, 0.335 up - lower only for a magazine that would hang)
                if (ce.z > 0 && ce.y < AkCoverY - 0.01f && !(mag.area > 0.05f)) why.Add($"cover end {ce.y:F3} under the AK-47's {AkCoverY:F3}");
                if (ce.z <= 0 || cex < 0.76f || cex > 0.94f || ce.y < 0.06f || ce.y > 0.34f) why.Add($"cover end ({ce.x:F2} {ce.y:F2})");
                var sr = vm.StockRootViewport(); float srx = left ? 1 - sr.x : sr.x;
                // (14 Dec 2026: the band's top from the reference itself - the AK-47 iron's stock root stands at 0.21 with its cover end at 0.335,
                //  the owner's size and height for every gun; 0.32 leaves the optics' and the FAMAS's steeper butts in it, 0.16 failed the AK-47)
                if (sr.z <= 0 || srx < 0.84f || srx > 0.99f || sr.y < 0f || sr.y > 0.32f) why.Add($"stock root ({sr.x:F2} {sr.y:F2})");
                if (mag.area > 0.05f && mag.bottom > 0.004f) why.Add($"magazine hangs in the picture, its bottom at {mag.bottom:F2}");
                if (mag.area > 0.05f) L($"  (magazine: {mag.area:F2} % of the screen shows, its top at {mag.top:F2}, its bottom under the edge)");
                // (owner, 14 Dec 2026: every rifle and machine gun at the AK-47's size - the size is the distance, the AK-47 iron's for all;
                //  the area of gun and arms is logged, not gated: a scope adds to it and the arms' crop takes from it)
                float near = vm.TuneScaleNow, akNear = left ? 1.1745f : 1.1738f;
                L($"  SIZE {c.name} {(left ? "L" : "R")}: distance {near:F4} (AK-47 {akNear:F4}), area {all.area:F1} % (AK-47 iron {AkArea} %)");
                if (Mathf.Abs(near - akNear) > 0.001f) why.Add($"distance {near:F4} not the AK-47's {akNear:F4}");
            }
            if (c.slot == 1 && (all.area < 13f || all.area > 20f)) why.Add($"area {all.area:F1} % not 13-20");      // (the SVD held to the rifles' band; the RPG-7 is in neither of the brief's bands - its area is logged, not gated)
        }
        else if (!scopePic)
        {
            if (Mathf.Abs(aim.x - 0.5f) > 0.005f || Mathf.Abs(aim.y - 0.5f) > 0.005f) why.Add($"aim ({aim.x:F3}, {aim.y:F3}) off the middle");
            // (13 Dec 2026, the iron zero: the post's tip and the rear sight's middle each within half a pixel of the screen's
            //  middle - the eye, the rear sight and the post on one line through the crosshair)
            if (c.irons)
            {
                var rear = vm.RearPointViewport(); float W = vc.pixelWidth, H = vc.pixelHeight;
                float pdx = (aim.x - 0.5f) * W, pdy = (aim.y - 0.5f) * H, rdx = (rear.x - 0.5f) * W, rdy = (rear.y - 0.5f) * H;
                float worst = Mathf.Max(Mathf.Max(Mathf.Abs(pdx), Mathf.Abs(pdy)), rear.x < 0 ? 0f : Mathf.Max(Mathf.Abs(rdx), Mathf.Abs(rdy)));
                L($"  IRON ZERO {c.name} {(left ? "L" : "R")}: post tip ({pdx:+0.00;-0.00}, {pdy:+0.00;-0.00}) px, rear sight middle ({rdx:+0.00;-0.00}, {rdy:+0.00;-0.00}) px of the screen's middle at {W:F0}x{H:F0} - {(worst <= 0.5f ? "PASS" : "FAIL")}");
                if (worst > 0.5f) why.Add($"iron zero {worst:F2} px");
            }
        }
        // (14 Dec 2026, the optics' zero: the middle of the window at its front glass and at its back each within half a pixel
        //  of the screen's middle - the eye on the window's axis, where the reticle is drawn - on the holo, the red dot and the
        //  scope, its picture over it or not)
        if (ads && c.optic > 0 && c.slot != 1)
        {
            var (wf, wr) = vm.OpticWindowViewport(); float W = vc.pixelWidth, H = vc.pixelHeight;
            if (wf.x < 0) why.Add("optic zero: no optic model");
            else
            {
                float fdx = (wf.x - 0.5f) * W, fdy = (wf.y - 0.5f) * H, rdx = (wr.x - 0.5f) * W, rdy = (wr.y - 0.5f) * H;
                float worst = Mathf.Max(Mathf.Max(Mathf.Abs(fdx), Mathf.Abs(fdy)), Mathf.Max(Mathf.Abs(rdx), Mathf.Abs(rdy)));
                L($"  OPTIC ZERO {c.name} {(left ? "L" : "R")}: window front ({fdx:+0.00;-0.00}, {fdy:+0.00;-0.00}) px, back ({rdx:+0.00;-0.00}, {rdy:+0.00;-0.00}) px of the screen's middle at {W:F0}x{H:F0} - {(worst <= 0.5f ? "PASS" : "FAIL")}");
                if (worst > 0.5f) why.Add($"optic zero {worst:F2} px");
            }
        }
        if (c.slot != 4 && !scopePic && !(palm > -3f && palm < 3f)) why.Add($"palm {palm:F1} mm");
        if (aws > 1f && !scopePic) why.Add($"AsWorldSees {aws:F1} px");      // (the scope's picture: no gun drawn, no muzzle seen)
        bool ok = why.Count == 0; rows++; if (!ok) fails++;
        float optX = !hasOptic ? -1 : left ? opt.maxX : opt.minX;
        string state = ads ? "ads" : "ready", sh = left ? "L" : "R";
        if (ads && vm.aimT < 0.95f) why.Add($"not on the sights: aimT {vm.aimT:F2}, Aiming {wc.Aiming}, reloading {wc.Reloading}, sprinting {pc.Sprinting}, menu {GameStart.MenuOpen}, busy {vm.Busy}");
        if (!ads) L($"  {c.name} {sh} {vm.FitDebug}");
        L($"  {c.name} {sh} {state} {vm.PalmDebug()}");
        L($"{c.name,-12} {sh} {state,-5} area {all.area,5:F1}% top {all.top:F2} cross {all.cross,5} optX {optX,5:F2} optTop {(hasOptic ? opt.top : -1),5:F2} backZ {back,5:F1} cm turn {rot.y,5:F1}/{rot.z,4:F1} fov {vc.fieldOfView,4:F1} aim ({aim.x:F3},{aim.y:F3}) palm {palm,5:F1} mm aws {aws:F2} - {(ok ? "PASS" : "FAIL " + string.Join("; ", why))}");
        csv.WriteLine($"{c.name},{sh},{state},{all.area:F2},{all.top:F3},{all.cross},{optX:F3},{(hasOptic ? opt.top : -1):F3},{back:F1},{rot.y:F1},{rot.z:F1},{vc.fieldOfView:F1},{aim.x:F4},{aim.y:F4},{palm:F1},{aws:F2},{(ok ? "PASS" : "FAIL")},{string.Join("; ", why)},{mag.area:F2},{mag.top:F3},{ce0.x:F3},{ce0.y:F3},{vm.TuneKeyNow},{all.clear:F0}"); csv.Flush();
    }

    // (-fpstates, owner 14 Dec 2026: the ready with the finger off the trigger, a burst with it on, the sprint - each with the
    //  gun camera's picture, two side pictures of the firing hand on its grip, and where the cover end and the hand stand)
    IEnumerator States(Combo c, bool left)
    {
        var vm = wc.View; var vc = vm.ViewCamera; string sh = left ? "L" : "R", tg = Arg("-fpstatetag", "now"); int mask = (1 << ViewModel.GunLayer) | (1 << ViewModel.ArmsLayer);
        ViewModel.TrigForce = 0; yield return new WaitForSeconds(0.4f);
        yield return Shot($"fp_{c.name}_{sh}_ready_{tg}.png"); yield return new WaitForEndOfFrame(); StateLine(c, sh, "ready", Draw(vc, mask, null)); Side($"fp_{c.name}_{sh}_ready_{tg}");
        ViewModel.TrigForce = -1; wc.fireHeld = true; yield return new WaitForSeconds(0.16f);
        yield return Shot($"fp_{c.name}_{sh}_firing_{tg}.png"); yield return new WaitForEndOfFrame(); StateLine(c, sh, "firing", Draw(vc, mask, null)); Side($"fp_{c.name}_{sh}_firing_{tg}");
        wc.fireHeld = false; yield return new WaitForSeconds(0.9f);
        ViewModel.ProbeSprint = true; yield return new WaitForSeconds(0.9f);
        yield return Shot($"fp_{c.name}_{sh}_sprint_{tg}.png"); yield return new WaitForEndOfFrame(); StateLine(c, sh, "sprint", Draw(vc, mask, null)); Side($"fp_{c.name}_{sh}_sprint_{tg}");
        ViewModel.ProbeSprint = false; yield return new WaitForSeconds(0.9f);
    }
    // (owner, 14 Dec 2026, his three pictures) the 45-deg low ready, the point-shooting lift from it, and the way to the sights
    // held at 0, 0.5 and 1 of it: a picture of each, the top of the gun and the aim logged
    IEnumerator CodStates(Combo c, bool left)
    {
        var vm = wc.View; var vc = vm.ViewCamera; string sh = left ? "L" : "R"; int mask = (1 << ViewModel.GunLayer) | (1 << ViewModel.ArmsLayer);
        void Line(string st) { var p = Draw(vc, mask, null); var a = vm.AimPointViewport(); var ce = vm.CoverEndViewport(); L($"  CODSTATE {c.name} {sh} {st}: area {p.area:F1}% top {p.top:F3} bottom {p.bottom:F3} cover end ({ce.x:F2}, {ce.y:F2}) aim ({(a.x - 0.5f) * Screen.width:+0.00;-0.00}, {(a.y - 0.5f) * Screen.height:+0.00;-0.00}) px from the middle; turn {vm.ReadyTurnNow}; point lift {vm.PointLiftNow:F1} deg"); }
        ViewModel.ProbeSprint = true; yield return new WaitForSeconds(0.9f); yield return new WaitForEndOfFrame();
        yield return Shot($"cod_{c.name}_{sh}_1lowready.png"); Line("low ready (sprint)");
        ViewModel.ProbeSprint = false; yield return new WaitForSeconds(0.9f);
        ViewModel.ProbePoint = true; float t0 = Time.time; yield return new WaitForSeconds(0.5f); yield return new WaitForEndOfFrame();
        yield return Shot($"cod_{c.name}_{sh}_2point.png"); Line("point shooting");
        foreach (var at in new[] { 0f, 0.5f, 1f })
        {
            WeaponController.ProbeAimT = at; yield return new WaitForSeconds(at > 0.99f ? 0.9f : 0.5f); yield return new WaitForEndOfFrame();
            yield return Shot($"cod_{c.name}_{sh}_3ads{Mathf.RoundToInt(at * 100):000}.png"); Line($"sights {at:F1}");
        }
        WeaponController.ProbeAimT = -1f; ViewModel.ProbePoint = false; yield return new WaitForSeconds(0.6f);
    }
    void StateLine(Combo c, string sh, string st, Pic p)
    {
        var vm = wc.View; var vc = vm.ViewCamera; var ce = vm.CoverEndViewport(); var g = vm.FiringGripWorld(); var hb = vm.FiringPalmMid;
        var gv = vc.WorldToViewportPoint(g); var hv = hb ? vc.WorldToViewportPoint(hb.position) : new Vector3(-1, -1, 0); float hg = hb ? Vector3.Distance(hb.position, g) * 1000f : -1;
        L($"  STATE {c.name} {sh} {st}: area {p.area:F1}% top {p.top:F2} cross {p.cross}; cover end at ({ce.x:F2}, {ce.y:F2}) {(ce.x >= 0 && ce.x <= 1 && ce.y >= 0 && ce.y <= 1 && ce.z > 0 ? "IN" : "OUT")}; grip at ({gv.x:F2}, {gv.y:F2}) {(gv.x >= 0 && gv.x <= 1 && gv.y >= 0 && gv.y <= 1 ? "IN" : "OUT")}; palm middle at ({hv.x:F2}, {hv.y:F2}), {hg:F0} mm from the grip point; trigger {vm.TrigNow:F2}; {vm.TriggerDebug()}; {vm.FiringHandDebug()}");
    }
    // (14 Dec 2026) the rear and the front sight close, from outside the gun camera: 3/4 from behind-left at 11 cm, and from
    // the side at 9 cm - the machined sights (GunCadSights.cs) seen as a man sees them on the bench
    void SightMacro(string file)
    {
        var vm = wc.View; var gt = vm.FiringHandBone; var gun = gt ? gt.root : null; if (!gun) return;
        int mask = (1 << ViewModel.GunLayer) | (1 << ViewModel.ArmsLayer); var vc = vm.ViewCamera;
        foreach (var anchor in new[] { "Sight", "FrontSight" })
        {
            Transform a = null; foreach (var t in gun.GetComponentsInChildren<Transform>(true)) if (t.name == anchor && t.gameObject.activeInHierarchy) { a = t; break; }
            if (!a) continue; var w = a.parent; var p = a.position - w.up * 0.006f;
            foreach (var (nm, way, dist) in new[] { ("q", (-w.forward - w.right * 0.8f + w.up * 0.45f).normalized, 0.11f), ("s", (-w.right + w.up * 0.12f).normalized, 0.09f) })
            {
                var go = new GameObject("sight macro cam"); var c = go.AddComponent<Camera>(); c.CopyFrom(vc); c.enabled = false; c.fieldOfView = 30f; c.nearClipPlane = 0.01f;
                c.clearFlags = CameraClearFlags.SolidColor; c.backgroundColor = new Color(0.55f, 0.6f, 0.66f, 1); c.cullingMask = mask;
                go.transform.position = p + way * dist; go.transform.LookAt(p, w.up);
                const int W = 900, H = 700; var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32); c.targetTexture = rt; c.Render();
                var was = RenderTexture.active; RenderTexture.active = rt; var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply(); RenderTexture.active = was;
                File.WriteAllBytes(Path.Combine(dir, $"macro_{file}_{anchor}_{nm}.png"), tex.EncodeToPNG()); c.targetTexture = null; Destroy(rt); Destroy(tex); Destroy(go);
            }
        }
    }
    // two pictures of the firing hand on its grip, from outside the gun camera: from the left and from the right of the gun
    void Side(string file)
    {
        var vm = wc.View; var vc = vm.ViewCamera; var g = vm.FiringGripWorld(); if (g == Vector3.zero) return; var gt = vm.FiringHandBone; var gun = gt ? gt.root : null;
        var ct = vc.transform; int mask = (1 << ViewModel.GunLayer) | (1 << ViewModel.ArmsLayer);
        foreach (var (nm, way) in new[] { ("left", -ct.right), ("right", ct.right) })
        {
            var go = new GameObject("state side cam"); var c = go.AddComponent<Camera>(); c.CopyFrom(vc); c.enabled = false; c.fieldOfView = 34f; c.nearClipPlane = 0.02f;
            c.clearFlags = CameraClearFlags.SolidColor; c.backgroundColor = new Color(0.55f, 0.6f, 0.66f, 1); c.cullingMask = mask;
            go.transform.position = g + (way * 0.95f + ct.forward * 0.25f + ct.up * 0.12f).normalized * 0.32f; go.transform.LookAt(g + ct.forward * 0.03f, ct.up);
            const int W = 900, H = 700; var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32); c.targetTexture = rt; c.Render();
            var was = RenderTexture.active; RenderTexture.active = rt; var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply(); RenderTexture.active = was;
            File.WriteAllBytes(Path.Combine(dir, $"{file}_side_{nm}.png"), tex.EncodeToPNG()); c.targetTexture = null; Destroy(rt); Destroy(tex); Destroy(go);
        }
    }

    void Finish()
    {
        L($"rows {rows}, failures {fails}; console errors {errors}");
        lock (errs) foreach (var e in errs) L("CONSOLE " + e);
        L($"FPFramingCheck: {(fails == 0 && errors == 0 ? "PASS" : "FAIL")}");
        if (System.Environment.CommandLine.Contains("-fptune")) { File.WriteAllText(Path.Combine(dir, "ready_tune.txt"), ViewModel.ReadyTuneText()); L("ready_tune.txt written"); }
        log.Flush(); csv.Flush(); Application.Quit();
    }
}
