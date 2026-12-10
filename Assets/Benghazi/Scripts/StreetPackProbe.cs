using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

// Benghazi.exe -streetprobe [-nopack]: the owner's street pack in the city (CityDetail.StreetPack). Writes
// ../unity_shots_urp/streetprobe.log and street_*.png:
//   the count       every kind placed (wrecks under Cars, cover under City Detail/Street Pack, the mast), their
//                   triangles, how many burn; and how far each piece's lowest corner is from the ground under it
//   the pictures    the Corniche at three places along it, the wrecks close, a barrier line, a container, drums, the
//                   player standing and crouched behind a barrier, the mast from the Corniche and on its roof
//   the rounds      a round from 6 m at 0.6 m up at each barrier, container and wreck: what it met first (it must be the
//                   piece); one aimed 25 cm over a barrier from where a crouched man's eye is: nothing of the barrier met
//   the lane        down the Corniche every 2 m, the widest clear lane across it (at least 5.5 m wanted); a walkable path
//                   along the Corniche from end to end
//   frame time      the same view down the Corniche for 5 s, vsync off (-nopack: the pack taken out, for the before)
public class StreetPackProbe : MonoBehaviour
{
    static bool on;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-streetprobe")) return;
        on = true; var go = new GameObject("StreetPackProbe"); DontDestroyOnLoad(go); go.AddComponent<StreetPackProbe>();
    }

    StreamWriter log; string dir; Camera cam; PlayerController pc;
    void L(string s) { log.WriteLine($"{Time.realtimeSinceStartup:F1}  {s}"); log.Flush(); }
    static string P(bool ok) => ok ? "PASS" : "FAIL";

    // the camera set again just before it renders (the first-person rig moves it in its own late update - with only the
    // coroutine setting it, some pictures came out from the man's own eyes with his rifle in them)
    bool forcing; Vector3 fFrom, fAt; float fFov;
    void OnEnable() { UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += Force; }
    void OnDisable() { UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering -= Force; }
    void Force(UnityEngine.Rendering.ScriptableRenderContext ctx, Camera c)
    {
        if (!forcing || c != cam) return;
        cam.transform.position = fFrom; cam.transform.LookAt(fAt); cam.fieldOfView = fFov;
        var vm = pc ? pc.GetComponent<WeaponController>().View : null; if (vm) vm.visible = false;
        // his body drawn (the game leaves it a shadow only while he looks through his own eyes, and sets that each frame)
        if (bodyShown != null) foreach (var r in bodyShown) if (r) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
    }
    List<Renderer> bodyShown;

    IEnumerator Frame(Vector3 from, Vector3 at, string file, float fov = 50f)
    {
        ThirdPersonCamera.Hold = true; float f0 = cam.fieldOfView; var vm = pc.GetComponent<WeaponController>().View; bool vis = vm && vm.visible; if (vm) vm.visible = false;
        fFrom = from; fAt = at; fFov = fov; forcing = true;
        for (int i = 0; i < 4; i++) { cam.transform.position = from; cam.transform.LookAt(at); cam.fieldOfView = fov; yield return new WaitForEndOfFrame(); }
        var tex = ScreenCapture.CaptureScreenshotAsTexture(); File.WriteAllBytes(Path.Combine(dir, file), tex.EncodeToPNG()); Destroy(tex);
        forcing = false; yield return null;
        cam.fieldOfView = f0; ThirdPersonCamera.Hold = false; if (vm) vm.visible = vis;
    }

    static Transform Find(string name) { foreach (var t in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)) if (t.name == name) return t; return null; }
    static string Kind(Transform t) { var n = t.name.StartsWith("pack ") ? t.name.Split(' ')[1] : t.name.Replace("(Clone)", "").Trim(); return n; }

    IEnumerator Start()
    {
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp")); Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, "street_*.png")) File.Delete(f);
        log = new StreamWriter(Path.Combine(dir, "streetprobe.log"));
        yield return new WaitForSecondsRealtime(1.2f);
        Loc.Set(Loc.Lang.Arabic);
        HeroRoster.Mode = HeroRoster.MissionMode.FreeAssault; Difficulty.Set(Difficulty.Level.Advanced, "streetprobe");
        GameStart.DeployForTest(HeroRoster.MissionMode.FreeAssault);
        yield return new WaitForSecondsRealtime(2.0f);
        cam = Camera.main; pc = FindFirstObjectByType<PlayerController>(); var wc = pc.GetComponent<WeaponController>(); var ph = pc.GetComponent<PlayerHealth>();
        var rig = FindFirstObjectByType<ThirdPersonCamera>();
        pc.externalInput = true; if (wc) wc.externalInput = true; if (rig) rig.externalInput = true; if (ph) ph.invulnerable = true;
        // the enemies held off for the pictures and the timing (they would walk into the frames)
        foreach (var sp in FindObjectsByType<EnemySpawner>(FindObjectsSortMode.None)) sp.enabled = false;
        foreach (var e in FindObjectsByType<EnemyAI>(FindObjectsSortMode.None)) e.gameObject.SetActive(false);

        var pack = Find("Street Pack"); var cars = Find("Cars");
        bool nopack = System.Environment.CommandLine.Contains("-nopack");
        var packCars = cars ? cars.Cast<Transform>().Where(t => t.name.StartsWith("pack ")).ToList() : new List<Transform>();
        var replaced = cars ? cars.Cast<Transform>().Where(t => t.name.StartsWith("replaced: ")).ToList() : new List<Transform>();
        if (nopack)
        {
            if (pack) pack.gameObject.SetActive(false);
            foreach (var t in packCars) t.gameObject.SetActive(false);
            foreach (var t in replaced) t.gameObject.SetActive(true);
            L($"-nopack: the street pack taken out ({packCars.Count} wrecks off, {replaced.Count} city cars back)");
            yield return FrameTime();
            log.Close(); Application.Quit(); yield break;
        }
        if (!pack) { L("no Street Pack in the scene - FAIL"); log.Close(); Application.Quit(); yield break; }

        // ---------------------------------------------------------------- the count
        var pieces = pack.Cast<Transform>().Where(t => !t.name.StartsWith("corniche path")).ToList();
        LoadPath(pack);
        var all = pieces.Concat(packCars).ToList();
        var byKind = all.GroupBy(Kind).OrderBy(g => g.Key);
        int TrisOf(Transform t) { var mf = t.GetComponentsInChildren<MeshFilter>().FirstOrDefault(m => m.name == "LOD0"); return mf && mf.sharedMesh ? (int)(mf.sharedMesh.triangles.Length / 3) : 0; }
        foreach (var g in byKind) L($"  {g.Key}: {g.Count()} placed, LOD0 {TrisOf(g.First())} triangles");
        int burning = packCars.Count(t => t.GetComponent<CarFire>());
        int cityCarsLeft = cars ? cars.Cast<Transform>().Count(t => t.gameObject.activeSelf && !t.name.StartsWith("pack ") && CityCars.InPlay(t.position)) : 0;
        L($"count: {packCars.Count} wrecks of the pack ({burning} burning), {pieces.Count} cover pieces and the mast, {replaced.Count} city cars stood in for; city cars still in the battle area {cityCarsLeft} (CityCars made {CityCars.Saloons} of them saloons); wrecked share of the cars in play {(float)packCars.Count / Mathf.Max(1, packCars.Count + cityCarsLeft):P0} - {P(packCars.Count >= 2 * cityCarsLeft)}");
        // on the ground: each piece's LOD0 corners against the ground under them
        int floating = 0, sunk = 0, diag = 0; float worst = 0; string worstName = ""; var floaters = new List<(float gap, string name)>();
        foreach (var t in all)
        {
            if (t.name == "telecom mast") continue;
            var mf = t.GetComponentsInChildren<MeshFilter>().FirstOrDefault(m => m.name == "LOD0"); if (!mf) continue;
            // the lowest point of the mesh (in the world) in each quarter of its footprint: what touches the ground
            // there, however the piece is turned (a drum on its side, a car on its tyres, three broken blocks)
            var m = mf.transform.localToWorldMatrix; var vs = mf.sharedMesh.vertices; var wcen = mf.GetComponent<Renderer>() ? mf.GetComponent<Renderer>().bounds.center : mf.transform.position;   // its middle (a drum's pivot is the middle of its base: on its side, one end)
            var r = new[] { t.right, t.forward, t.up }.Select(x => new Vector3(x.x, 0, x.z)).OrderByDescending(x => x.sqrMagnitude).First().normalized; var fw = new Vector3(-r.z, 0, r.x);   // a drum on its side: its right points up
            var low = new Vector3?[4];
            foreach (var v in vs)
            {
                var w0 = m.MultiplyPoint3x4(v); var d = w0 - wcen; int q = (Vector3.Dot(d, r) >= 0 ? 1 : 0) + (Vector3.Dot(d, fw) >= 0 ? 2 : 0);
                if (low[q] == null || w0.y < low[q].Value.y) low[q] = w0;
            }
            foreach (var lq in low)
            {
                if (lq == null) continue; var w = lq.Value;
                var hits = Physics.RaycastAll(w + Vector3.up * 0.5f, Vector3.down, 6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore).Where(h => !h.collider.transform.IsChildOf(t) && !(pack && h.collider.transform.IsChildOf(pack) && h.collider.transform != t)).OrderBy(h => h.distance).ToList();
                if (hits.Count == 0) continue;
                float gap = w.y - hits[0].point.y;
                if (gap > 0.15f && diag < 4)
                {
                    diag++; var any = Physics.RaycastAll(w + Vector3.up * 0.5f, Vector3.down, 6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore).Where(h => !h.collider.transform.IsChildOf(t)).OrderBy(h => h.distance).Take(3)
                        .Select(h => $"{(h.collider.transform.parent ? h.collider.transform.parent.name + "/" : "")}{h.collider.name} (layer {h.collider.gameObject.layer}) at {h.point.y:F2}");
                    L($"   {t.name} at {t.position:F1}, up {Vector3.Angle(t.up, Vector3.up):F0} deg: corner {w:F2} - under it {string.Join("; ", any)}; counted as the ground {hits[0].collider.name} at {hits[0].point.y:F2}");
                }
                if (gap > 0.06f) { floating++; floaters.Add((gap, t.name)); } if (gap < -0.35f) { sunk++; floaters.Add((gap, t.name)); }
                if (Mathf.Abs(gap) > Mathf.Abs(worst)) { worst = gap; worstName = t.name; }
            }
        }
        L($"on the ground: corners more than 6 cm above it {floating}, more than 35 cm into it {sunk}; worst {worst * 100:F0} cm ({worstName}) - {P(floating <= all.Count * 4 / 20 && sunk <= all.Count * 4 / 20 && worst > -0.35f && floaters.All(x => x.gap < 0.10f))} (at most 5 % of the corners, none 10 cm up); of {all.Count * 4} corners{(floaters.Count > 0 ? "; " + string.Join(", ", floaters.OrderByDescending(x => Mathf.Abs(x.gap)).Take(8).Select(x => $"{x.name} {x.gap * 100:F0} cm")) : "")}");

        // ---------------------------------------------------------------- the rounds
        int tried = 0, stopped = 0, brokenTried = 0, brokenStopped = 0; var missed = new List<string>(); var blockedBy = new List<string>();
        foreach (var t in all.Where(t => t.name != "telecom mast" && !Kind(t).StartsWith("rubble")))
        {
            var col = t.GetComponentsInChildren<Collider>().Where(c => c.gameObject.layer != 2).ToArray(); if (col.Length == 0) continue;
            var bnd = col[0].bounds; foreach (var c in col) bnd.Encapsulate(c.bounds);
            var target = new Vector3(bnd.center.x, Mathf.Min(bnd.min.y + 0.6f, bnd.center.y), bnd.center.z);
            var side = Vector3.Cross(Vector3.up, t.forward).normalized; if (Random.value < 0.5f) side = -side;
            float reach = Mathf.Max(bnd.extents.x, bnd.extents.z);
            // three rounds across its length (a quarter in from each end, and the middle): it stops two of them at least
            int hit = 0, shots = 0;
            foreach (float k in new[] { -0.25f, 0f, 0.25f })
            {
                var tg = target + t.forward * (k * 2f * Mathf.Abs(Vector3.Dot(bnd.extents, new Vector3(Mathf.Abs(t.forward.x), Mathf.Abs(t.forward.y), Mathf.Abs(t.forward.z)))));
                var from = tg + side * (reach + 6f);
                if (Physics.Raycast(from, (tg - from).normalized, out var h, 30f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    if (h.collider.transform.IsChildOf(t)) { hit++; shots++; }
                    else if (h.distance < 6f + reach * 0.5f) { blockedBy.Add($"{t.name} ({h.collider.name})"); }     // something else in front of it: not a test of it
                    else { shots++; missed.Add($"{t.name} ({h.collider.name})"); }
                }
                else { shots++; missed.Add($"{t.name} (nothing)"); }
            }
            if (shots < 2) continue;
            // the broken barrier is three blocks with gaps between them: a round through a gap is right, it is counted apart
            if (Kind(t) == "barrier_damaged") { brokenTried++; if (hit >= 2 || hit == shots) brokenStopped++; continue; }
            tried++; if (hit >= 2 || hit == shots) stopped++;
            if (tried >= 60 && brokenTried >= 6) break;
        }
        L($"rounds from 6 m at 0.6 m up (three along each piece): {stopped} of {tried} pieces stopped two or more - {P(stopped >= tried * 0.9f)}; rays that went by: {missed.Count}{(missed.Count > 0 ? " (" + string.Join(", ", missed.Take(6)) + ")" : "")}; pieces with another in front, not counted: {blockedBy.Select(x => x.Split(' ')[0]).Distinct().Count()}; the broken barrier (gaps between its blocks) stopped two or more {brokenStopped} of {brokenTried}");

        // ---------------------------------------------------------------- the lane down the Corniche
        var cornA = PathAt(0).p; var cornB = PathAt(PathLen).p; float len = PathLen;
        L($"the Corniche: {(path.Count > 2 ? $"its own line, {path.Count} points" : "two ends (no path in the scene)")}, {cornA:F0} -> {cornB:F0}, {len:F0} m");
        float minLane = 99; int narrow = 0, samples = 0; var narrowAt = new List<string>();
        for (float s = 0; s <= len; s += 2f)
        {
            var (c, fwd) = PathAt(s); var across = new Vector3(-fwd.z, 0, fwd.x);
            if (!Physics.Raycast(c + Vector3.up * 30f, Vector3.down, out var g, 60f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
            samples++;
            // the widest clear run across the street at 0.35-2.4 m, 0.25 m steps, out to 9 m each side
            float run = 0, best = 0;
            for (float o = -9f; o <= 9f; o += 0.25f)
            {
                bool free = !Physics.CheckBox(g.point + across * o + Vector3.up * 1.375f, new Vector3(0.125f, 1.025f, 1f), Quaternion.LookRotation(fwd), ~(1 << 21), QueryTriggerInteraction.Ignore);
                run = free ? run + 0.25f : 0; best = Mathf.Max(best, run);
            }
            minLane = Mathf.Min(minLane, best);
            if (best < 5.5f)
            {
                narrow++;
                var what = Physics.OverlapBox(g.point + Vector3.up * 1.375f, new Vector3(2.75f, 1.025f, 1f), Quaternion.LookRotation(fwd), ~(1 << 21), QueryTriggerInteraction.Ignore).Select(x => x.transform.root == x.transform ? x.name : (x.transform.parent ? x.transform.parent.name : x.name)).Distinct();
                narrowAt.Add($"{g.point:F0} {best:F1} m ({string.Join(", ", what.Take(3))})");
            }
        }
        L($"lane down the Corniche: {samples} places every 2 m, the narrowest clear width {minLane:F1} m, places under 5.5 m {narrow} - {P(narrow == 0)}{(narrowAt.Count > 0 ? "; " + string.Join("; ", narrowAt.Take(5)) : "")}");
        var nav = new NavMeshPath();
        bool pathOk = NavMesh.SamplePosition(cornA, out var na, 6f, NavMesh.AllAreas) && NavMesh.SamplePosition(cornB, out var nb, 6f, NavMesh.AllAreas) && NavMesh.CalculatePath(na.position, nb.position, NavMesh.AllAreas, nav) && nav.status == NavMeshPathStatus.PathComplete;
        float pl = 0; for (int i = 1; i < nav.corners.Length; i++) pl += Vector3.Distance(nav.corners[i - 1], nav.corners[i]);
        L($"walkable path along the Corniche end to end: {(pathOk ? $"complete, {pl:F0} m for {len:F0} m of street" : "none")} - {P(pathOk && pl < len * 1.35f)}");

        // ---------------------------------------------------------------- the vehicles' ways through the pack
        yield return null; VehicleRoutes(pc.transform.position);

        // ---------------------------------------------------------------- the pictures
        for (int i = 0; i < 3; i++)
        {
            var (c, fwd) = PathAt(len * (0.2f + 0.3f * i)); var across = new Vector3(-fwd.z, 0, fwd.x);
            var (ahead, _) = PathAt(len * (0.2f + 0.3f * i) + 30f);
            Physics.Raycast(c + Vector3.up * 30f, Vector3.down, out var g, 60f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var eye = g.point + Vector3.up * 2.2f + across * 1.5f;
            yield return Frame(eye, ahead + Vector3.up * 0.6f, $"street_corniche_{i + 1}.png", 62f);
        }
        Transform Nearest(System.Func<Transform, bool> q, Vector3 near) => all.Where(q).OrderBy(t => (t.position - near).sqrMagnitude).FirstOrDefault();
        var mid = PathAt(len * 0.5f).p;
        IEnumerator Close(Transform t, string file, float dist, float up, float fov = 45f)
        {
            if (!t) { L($"{file}: none placed"); yield break; }
            // the piece's own meshes (a burning wreck's smoke and fire reach tens of metres: framed on them, the camera stood off over the sea)
            var b = t.GetComponentsInChildren<Renderer>().Where(r => r is MeshRenderer || r is SkinnedMeshRenderer).Select(r => r.bounds).Aggregate((x, y) => { x.Encapsulate(y); return x; });
            var dirTo = (t.right * 0.8f + t.forward * 0.6f).normalized;
            // from the side of the piece that is open (not into a wall)
            if (Physics.Raycast(b.center, dirTo, dist + 0.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) dirTo = -dirTo;
            yield return Frame(b.center + dirTo * (b.extents.magnitude + dist) + Vector3.up * up, b.center, file, fov);
        }
        yield return Close(Nearest(t => t.name.Contains("burning"), mid), "street_close_burning.png", 3.5f, 1.2f);
        yield return Close(Nearest(t => t.name.StartsWith("pack car_") && t.name.Contains("burnt") && !t.name.Contains("burning"), mid), "street_close_burnt.png", 2.5f, 1.0f);
        yield return Close(Nearest(t => t.name.StartsWith("pack car_") && t.name.Contains("wreck"), mid), "street_close_wreck.png", 2.5f, 1.0f);
        yield return Close(Nearest(t => Kind(t).StartsWith("van") || Kind(t).StartsWith("pickup"), mid), "street_close_van.png", 2.5f, 1.0f);
        yield return Close(Nearest(t => Kind(t).StartsWith("bus"), mid), "street_close_bus.png", 3f, 1.5f);
        yield return Close(Nearest(t => Kind(t).StartsWith("barrier_damaged"), mid), "street_close_barrier_broken.png", 2f, 0.8f);
        yield return Close(Nearest(t => Kind(t).StartsWith("container"), mid), "street_close_container.png", 3f, 1.2f);
        yield return Close(Nearest(t => Kind(t).StartsWith("barrel"), mid), "street_close_drums.png", 1.6f, 0.9f);
        yield return Close(Nearest(t => Kind(t).StartsWith("sandbags"), mid), "street_close_sandbags.png", 2f, 1.0f);
        yield return Close(Nearest(t => Kind(t).StartsWith("rubble"), mid), "street_close_rubble.png", 2.5f, 1.2f);

        // the man behind a barrier: standing, then crouched, seen from the side; and a round over it from his eye
        var bar = Nearest(t => Kind(t) == "barrier_a", mid);
        if (bar)
        {
            var back = bar.position - bar.right * 0.95f; back.y = bar.position.y + 0.05f;
            if (Physics.Raycast(back + Vector3.up * 2f, Vector3.down, out var gb, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) back.y = gb.point.y + 0.05f;
            var cc = pc.GetComponent<CharacterController>(); if (cc) cc.enabled = false;
            pc.transform.SetPositionAndRotation(back, Quaternion.LookRotation(bar.right)); if (cc) cc.enabled = true;
            // seen from outside him: the over-the-shoulder view draws his body (the first-person one only the gun)
            var tpc = FindFirstObjectByType<ThirdPersonCamera>(); bool fp = tpc && tpc.firstPerson; if (tpc) tpc.firstPerson = false;
            { var vmT = pc.GetComponent<WeaponController>().View; bodyShown = pc.GetComponentsInChildren<Renderer>().Where(r => (r is SkinnedMeshRenderer || r is MeshRenderer) && !(vmT && r.transform.IsChildOf(vmT.transform))).ToList(); }
            pc.crouch = false; yield return new WaitForSeconds(1.0f);
            // from where he and the barrier are both in clear sight: eight places round it, 4.5 m out, the first whose
            // line to him meets nothing but him and the barrier
            var aim = (bar.position + back) / 2f + Vector3.up * 0.8f; var side = bar.position + bar.forward * 4.2f + Vector3.up * 1.0f;
            // on his side of it, behind and to one side of him (from the far side the barrier hides him)
            foreach (float ang in new[] { 55f, -55f, 75f, -75f, 35f, -35f, 90f, -90f })
            {
                var dir = Quaternion.Euler(0, ang, 0) * -bar.right; var cand = aim + dir * 4.5f + Vector3.up * 0.5f;
                if (Physics.CheckSphere(cand, 0.4f, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue;
                var hitsTo = Physics.RaycastAll(cand, (aim - cand).normalized, Vector3.Distance(cand, aim), ~(1 << 2), QueryTriggerInteraction.Ignore);
                if (hitsTo.All(h => h.collider.transform.IsChildOf(bar) || h.collider.transform.IsChildOf(pc.transform))) { side = cand; break; }
            }
            yield return Frame(side, aim, "street_cover_standing.png", 50f);
            pc.crouch = true; yield return new WaitForSeconds(1.2f);
            yield return Frame(side, aim - Vector3.up * 0.2f, "street_cover_crouched.png", 50f);
            var barCol = bar.GetComponentInChildren<Collider>(); float top = barCol.bounds.max.y;
            var eyeC = back + Vector3.up * 1.15f;                                  // a crouched man's eye, behind it
            var over = new Vector3(bar.position.x, top + 0.25f, bar.position.z) + bar.right * 0.2f;
            bool clearOver = !Physics.Raycast(eyeC, (over - eyeC).normalized, out var ho, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || !ho.collider.transform.IsChildOf(bar);
            var low = new Vector3(bar.position.x, bar.position.y + 0.5f, bar.position.z);
            bool coversLow = Physics.Raycast(low + bar.right * 6f, -bar.right, out var hl, 7f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && hl.collider.transform.IsChildOf(bar);
            L($"behind a barrier ({Kind(bar)}, top {top - bar.position.y:F2} m): a round from the crouched eye 25 cm over its top clears it {clearOver}; one at 0.5 m from the far side stops in it {coversLow} - {P(clearOver && coversLow)}");
            pc.crouch = false; if (tpc) tpc.firstPerson = fp; bodyShown = null;
        }

        // the mast: from the Corniche, and on its roof
        var mast = pack.Find("telecom mast");
        if (mast)
        {
            var mb = mast.GetComponentsInChildren<Renderer>().Select(r => r.bounds).Aggregate((x, y) => { x.Encapsulate(y); return x; });
            // from the first place along the Corniche path whence the mast's upper half is in clear sight (a block between
            // hid it from the path's middle)
            var upper = new Vector3(mb.center.x, mb.center.y + mb.extents.y * 0.4f, mb.center.z);
            var fromC = PathAt(len * 0.45f).p; Physics.Raycast(fromC + Vector3.up * 30f, Vector3.down, out var gc, 60f); fromC = gc.point + Vector3.up * 1.7f;
            for (float sm = 0; sm <= len; sm += 6f)
            {
                var q = PathAt(sm).p; if (!Physics.Raycast(q + Vector3.up * 30f, Vector3.down, out var gq, 60f)) continue;
                var eye = gq.point + Vector3.up * 1.7f; float dm = Vector3.Distance(eye, upper); if (dm < 50f) continue;
                var hitsM = Physics.RaycastAll(eye, (upper - eye).normalized, dm, ~(1 << 2), QueryTriggerInteraction.Ignore);
                if (hitsM.All(h => h.collider.transform.IsChildOf(mast))) { fromC = eye; break; }
            }
            L($"   the mast seen from the Corniche at {fromC:F0}, {Vector3.Distance(fromC, upper):F0} m off");
            yield return Frame(fromC, upper - Vector3.up * mb.extents.y * 0.3f, "street_mast_from_corniche.png", 30f);
            var roofAt = mast.position; var awayDir = (roofAt - fromC); awayDir.y = 0; awayDir.Normalize();
            yield return Frame(roofAt - awayDir * 7f + Vector3.up * 3.0f, roofAt + Vector3.up * 1.5f, "street_mast_roof.png", 55f);
            yield return Frame(roofAt - awayDir * 26f + Vector3.up * 6f, roofAt + Vector3.up * 7f, "street_mast_whole.png", 50f);
            // the base on the roof: the four corners of its LOD0 footprint against the slab under them
            var mf = mast.GetComponentsInChildren<MeshFilter>().First(m => m.name == "LOD0"); var b = mf.sharedMesh.bounds; var mm = mf.transform.localToWorldMatrix;
            var gaps = new List<float>();
            foreach (var c in new[] { new Vector3(b.min.x, 0, b.min.z), new Vector3(b.max.x, 0, b.min.z), new Vector3(b.min.x, 0, b.max.z), new Vector3(b.max.x, 0, b.max.z) })
            {
                var w = mm.MultiplyPoint3x4(c * 0.92f + new Vector3(0, b.min.y, 0));
                var hs = Physics.RaycastAll(w + Vector3.up * 2f, Vector3.down, 6f).Where(h => !h.collider.transform.IsChildOf(mast)).OrderBy(h => h.distance).ToList();
                gaps.Add(hs.Count > 0 ? w.y - hs[0].point.y : 99f);
            }
            L($"the mast: at {mast.position:F1}, {mb.size.y:F1} m tall over a roof at {mast.position.y:F1} m; its feet over the slab {string.Join(", ", gaps.Select(g => $"{g * 100:F0} cm"))} - {P(gaps.All(g => g > -0.2f && g < 0.08f))}");
        }
        else L("the mast: not placed - FAIL");

        yield return FrameTime();
        L("done");
        log.Close(); Application.Quit();
    }

    /// <summary>The ways the BTR (and a technical) would drive with the pack in the street: the walkable map's path as the
    /// BTR's agent plans it (the "Cover" band round each piece dear to it, BtrUnit.KeepOffCover), and its hull swept along
    /// that path every metre - what the hull would meet. Down the Corniche both ways, and from ten places 60-120 m out on
    /// the wide streets to the player's start (where the BTR comes up from). The pack's own pieces met are the test (the
    /// city's lamps and walls at a corner the path cuts were there before it).</summary>
    void VehicleRoutes(Vector3 home)
    {
        var routes = new List<(Vector3 a, Vector3 b)> { (PathAt(0).p, PathAt(PathLen).p), (PathAt(PathLen).p, PathAt(0).p) };
        var rnd = new System.Random(7);
        for (int tries = 0; routes.Count < 12 && tries < 400; tries++)
        {
            float ang = (float)rnd.NextDouble() * Mathf.PI * 2f, d = 60f + (float)rnd.NextDouble() * 60f;
            var q = home + new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang)) * d;
            if (!NavMesh.SamplePosition(q, out var nh, 4f, NavMesh.AllAreas)) continue;
            if (!Physics.CheckBox(nh.position + Vector3.up * 1.3f, new Vector3(4f, 1f, 4f), Quaternion.identity, ~((1 << 2) | (1 << 21)), QueryTriggerInteraction.Ignore))
                routes.Add((nh.position, home));
        }
        foreach (var (name, half, centre) in new[] { ("BTR", new Vector3(1.62f, 1.05f, 3.95f), new Vector3(0, 1.25f, 0.05f)), ("technical", new Vector3(1.05f, 0.85f, 2.65f), new Vector3(0, 1.05f, 0f)) })
        {
            int ok = 0, done = 0, packHits = 0, cityHits = 0; float metres = 0; var what = new Dictionary<string, int>(); var where = new List<Vector3>();
            foreach (var (a, b) in routes)
            {
                var f = new NavMeshQueryFilter { agentTypeID = 0, areaMask = NavMesh.AllAreas }; f.SetAreaCost(3, 100f);
                var path = new NavMeshPath();
                if (!NavMesh.CalculatePath(a, b, f, path) || path.status != NavMeshPathStatus.PathComplete) continue;
                done++; bool clear = true;
                for (int i = 1; i < path.corners.Length; i++)
                {
                    var p0 = path.corners[i - 1]; var p1 = path.corners[i]; var dv = p1 - p0; dv.y = 0; float l = dv.magnitude; if (l < 0.05f) continue;
                    var rot = Quaternion.LookRotation(dv / l);
                    for (float s = 0; s <= l; s += 1f)
                    {
                        var g = Vector3.Lerp(p0, p1, s / l); metres += 1f;
                        if (Vector3.Distance(g, b) < 6f || Vector3.Distance(g, a) < 6f) continue;               // its own start and stop
                        var c = g + rot * (centre + new Vector3(0, 0.15f, 0)); var h = new Vector3(half.x, Mathf.Max(0.05f, half.y - 0.15f), half.z);
                        foreach (var col in Physics.OverlapBox(c, h, rot, ~(1 << 2), QueryTriggerInteraction.Ignore))
                        {
                            if (NoClip.IsMan(col) || col.attachedRigidbody) continue;
                            var tr = col.transform; bool pack = false;
                            for (var x = tr; x; x = x.parent) if (x.name == "Street Pack" || x.name.StartsWith("pack ")) { pack = true; break; }
                            if (pack) { packHits++; clear = false; var key = Kind(PackRoot(tr)); what[key] = what.TryGetValue(key, out var n) ? n + 1 : 1; if (where.Count < 6 && (where.Count == 0 || Vector3.Distance(where[^1], g) > 8f)) where.Add(g); }
                            else cityHits++;
                        }
                    }
                }
                if (clear) ok++;
            }
            L($"vehicle ways ({name}, hull {half.x * 2:F1} x {half.z * 2:F1} m): {done} of {routes.Count} planned, {metres:F0} m swept; clear of the pack {ok} of {done}; the hull met the pack {packHits} times{(what.Count > 0 ? " (" + string.Join(", ", what.OrderByDescending(k => k.Value).Take(5).Select(k => $"{k.Key} {k.Value}")) + ")" : "")}, the city's own things {cityHits}{(where.Count > 0 ? "; at " + string.Join(" ", where.Select(x => $"{x:F0}")) : "")} - {P(done >= 8 && ok >= done - 1)}");
        }
    }
    static Transform PackRoot(Transform t)
    {
        for (var x = t; x; x = x.parent) if (x.name.StartsWith("pack ") || (x.parent && x.parent.name == "Street Pack")) return x;
        return t;
    }

    // the Corniche's own line (CityDetail.StreetPack leaves it as "Street Pack/corniche path"); without it, its two
    // ends in the map data, (106,-216) -> (158,-6) in Unity
    readonly List<Vector3> path = new();
    float PathLen;
    void LoadPath(Transform pack)
    {
        path.Clear();
        var pt = pack ? pack.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith("corniche path")) : null;
        if (pt) foreach (Transform c in pt) path.Add(c.position);
        if (path.Count < 2) { path.Clear(); path.Add(new Vector3(106f, 0, -216f)); path.Add(new Vector3(158f, 0, -6f)); }
        PathLen = 0; for (int i = 1; i < path.Count; i++) PathLen += Flat(path[i] - path[i - 1]).magnitude;
    }
    static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
    /// <summary>The point s metres along the line (held to its ends) and the way it runs there.</summary>
    (Vector3 p, Vector3 fwd) PathAt(float s)
    {
        s = Mathf.Clamp(s, 0, PathLen);
        for (int i = 1; i < path.Count; i++)
        {
            var d = Flat(path[i] - path[i - 1]); float l = d.magnitude; if (l < 1e-3f) continue;
            if (s <= l || i == path.Count - 1) return (path[i - 1] + d * Mathf.Min(1f, s / l), d / l);
            s -= l;
        }
        return (path[0], Vector3.forward);
    }

    IEnumerator FrameTime()
    {
        if (path.Count == 0) LoadPath(Find("Street Pack"));
        var (c, f) = PathAt(PathLen * 0.25f); Physics.Raycast(c + Vector3.up * 30f, Vector3.down, out var g, 60f);
        var eye = g.point + Vector3.up * 1.7f;
        int vs = QualitySettings.vSyncCount; int fr = Application.targetFrameRate;
        QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
        ThirdPersonCamera.Hold = true;
        var ms = new List<float>();
        for (float t = 0; t < 6f; t += Time.unscaledDeltaTime)
        {
            float yaw = Mathf.Sin(t * 0.6f) * 25f;
            var look = Quaternion.LookRotation(Quaternion.Euler(0, yaw, 0) * f) * Quaternion.Euler(4f, 0, 0);
            cam.transform.SetPositionAndRotation(eye, look); fFrom = eye; fAt = eye + look * Vector3.forward * 10f; fFov = cam.fieldOfView; forcing = true;
            if (t > 1f) ms.Add(Time.unscaledDeltaTime * 1000f);
            yield return null;
        }
        forcing = false; ThirdPersonCamera.Hold = false; QualitySettings.vSyncCount = vs; Application.targetFrameRate = fr;
        ms.Sort();
        L($"frame time down the Corniche (vsync off, {ms.Count} frames): mean {ms.Average():F2} ms, median {ms[ms.Count / 2]:F2} ms, 95th {ms[(int)(ms.Count * 0.95f)]:F2} ms; draw calls n/a");
    }
}
