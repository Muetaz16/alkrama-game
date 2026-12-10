using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

// Benghazi.exe -lookprobe [-looktag before|after]: the picture as the game draws it - the faces, the street, the shade -
// for the documentary look (owner, Dec 2026). Writes ../unity_shots_urp/look_<tag>/looklog.txt and look_*.png:
//   faces       the hero, a squad mate and an enemy, close, at dawn, noon, sunset and midnight; for each face the
//               brightness of the skin (10th / 50th / 90th centile of the display values inside the face), how much of
//               it is burnt (> 0.95) and how much is black (< 0.03)
//   preview     the set-up screen's close-up of the hero (CharacterPreview)
//   street      the Corniche wide at noon, afternoon and sunset; a narrow street in shade with a man standing in it
//   the gun     over the shoulder; first person at the ready, on the sights, firing
//   cost        the frame time over 5 s looking down the Corniche (vsync off), and every console error and warning
public class LookProbe : MonoBehaviour
{
    static bool on;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-lookprobe")) return;
        on = true; var go = new GameObject("LookProbe"); DontDestroyOnLoad(go); go.AddComponent<LookProbe>();
    }

    readonly List<(string who, GameObject g)> cheekFor = new(); HashSet<string> cheekWho = new();
    StreamWriter log; string dir; Camera cam; PlayerController pc; WeaponController wc; int errors, warnings; readonly List<string> msgs = new();
    void L(string s) { log.WriteLine($"{Time.realtimeSinceStartup:F1}  {s}"); log.Flush(); }
    void OnLog(string m, string st, LogType t)
    {
        if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert) { errors++; lock (msgs) msgs.Add("ERROR " + m.Split('\n')[0]); }
        else if (t == LogType.Warning) { warnings++; lock (msgs) msgs.Add("WARNING " + m.Split('\n')[0]); }
    }

    bool forcing; Vector3 fFrom, fAt; float fFov = 50f;
    void OnEnable() { UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += Force; Application.logMessageReceivedThreaded += OnLog; }
    void OnDisable() { UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering -= Force; Application.logMessageReceivedThreaded -= OnLog; }
    void Force(UnityEngine.Rendering.ScriptableRenderContext ctx, Camera c)
    {
        if (!forcing || c != cam) return;
        cam.transform.position = fFrom; cam.transform.LookAt(fAt); cam.fieldOfView = fFov;
    }

    // the main camera put where it is wanted for a while (the eye - TimeOfDay's exposure - settles on what it sees), then
    // one frame of it drawn into a picture of its own: everything the game draws, its grade included, without the HUD
    IEnumerator Shot(string file, Vector3 from, Vector3 at, float fov, float settle, params (string who, Vector3 head)[] faces)
    {
        ThirdPersonCamera.Hold = true; fFrom = from; fAt = at; fFov = fov; forcing = true;
        float t0 = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - t0 < settle) yield return null;
        yield return new WaitForEndOfFrame();
        HeroLight.From(from);
        cheekWho = new HashSet<string>(cheekFor.Select(cf => cf.who)); Grab(file, faces); cheekFor.Clear(); cheekWho.Clear();
        forcing = false; ThirdPersonCamera.Hold = false; yield return null;
    }
    // the camera as the game has put it (over the shoulder, first person): drawn as it stands
    IEnumerator AsIs(string file, float settle)
    {
        float t0 = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - t0 < settle) yield return null;
        yield return new WaitForEndOfFrame();
        Grab(file);
    }

    const int W = 1600, H = 900;
    Color32[] skinPx;
    // The cheeks found in the picture, not on the rig (no eye bones; a head that looks down puts its brow nearer the lens
    // than its nose, so no point of the mesh says where a cheek is): the skin inside the face disc - skin as the skin
    // shader tells it from the texture (a second, unlit drawing of the frame: _SkinDebug), so a balaclava the colour of a
    // face in this light is not taken for one (Dec 2026: with a colour test on the lit picture the mate's mask read as
    // cheeks) - in the band from 35 to 60 % of its height, either side of the middle 20 % (the nose). A face with under
    // 250 skin pixels is covered (mask, shemagh).
    string SkinCheeks(string who, Color32[] px, float cx, float cy, float r, List<(float x, float y, float r)> marks, List<(string, float)> vals)
    {
        double mr = 0, mg = 0, mb = 0; int mn = 0;
        for (int i = 0; i < px.Length; i += 13) { mr += px[i].r; mg += px[i].g; mb += px[i].b; mn++; }
        float kr = (float)(mg / Mathf.Max(1, (float)mr)), kb = (float)(mg / Mathf.Max(1, (float)mb));
        var skin = new List<(int x, int y)>();
        for (int y = (int)(cy - r); y <= cy + r; y++) for (int x = (int)(cx - r); x <= cx + r; x++)
        {
            if (x < 0 || y < 0 || x >= W || y >= H || (x - cx) * (x - cx) + (y - cy) * (y - cy) > r * r) continue;
            var q = px[y * W + x]; float R = q.r * kr, G = q.g, B = q.b * kb, l = Lum(q);
            if (skinPx != null)
            {
                // white in the mask (a grey, as the grade leaves it) and not the same as the picture (anything not drawn by the skin
                // shader - the sky, a wall - is the same in both)
                var k = skinPx[y * W + x]; int dd = Mathf.Abs(k.r - q.r) + Mathf.Abs(k.g - q.g) + Mathf.Abs(k.b - q.b);
                if (k.r < 150 || Mathf.Abs(k.r - k.g) > 30 || Mathf.Abs(k.g - k.b) > 30 || dd < 40 || l > 0.97f) continue;
            }
            else if (l < 0.025f || l > 0.97f || R < G * 1.04f || G < B * 0.98f || (R - B) > R * 0.62f) continue;
            skin.Add((x, y));
        }
        if (skin.Count < 250) return $" | {who}: face covered ({skin.Count} skin px)";
        // the cheeks' height from the head, not from the skin's own reach (Dec 2026: at sunset, the face close and lit low,
        // the neck's skin stretched the band down and the marks fell on the jaw): the disc's middle (HeadOf, 6 cm over a head
        // bone that sits at the jaw) falls at the tip of the nose in these pictures, the cheekbones level with it and a little
        // over - -0.15 to +0.20 of the disc's radius (r is 1.2 x 8 cm), y up the picture
        float b0 = cy - 0.15f * r, b1 = cy + 0.20f * r;
        var band = skin.Where(p => p.y >= b0 && p.y <= b1).ToList();
        if (band.Count < 80) return $" | {who}: cheeks not found";
        var xs = band.Select(p => p.x).OrderBy(x => x).ToList(); float mid = xs[xs.Count / 2], gap = 0.1f * (xs[xs.Count - 1] - xs[0]);
        string o = ""; var lv = new List<float>();
        foreach (var (name, side) in new[] { ("cheek L", -1), ("cheek R", 1) })
        {
            var pts = band.Where(p => (p.x - mid) * side > gap).ToList();
            if (pts.Count < 30) { o += $" | {who} {name}: too few"; continue; }
            var lum = pts.Select(p => Lum(px[p.y * W + p.x])).OrderBy(v => v).ToList(); float med = lum[lum.Count / 2];
            float sr = pts.Sum(p => (float)px[p.y * W + p.x].r), sg = pts.Sum(p => (float)px[p.y * W + p.x].g);
            marks.Add(((float)pts.Average(p => p.x), (float)pts.Average(p => p.y), 6f)); vals.Add(($"{who} {name}", med)); lv.Add(med);
            o += $" | {who} {name} {med:F2} (r/g {sr / Mathf.Max(1, sg):F2}, {pts.Count} px)";
        }
        return o;
    }

    void Grab(string file, params (string who, Vector3 head)[] faces)
    {
        var rt = RenderTexture.GetTemporary(W, H, 24, RenderTextureFormat.ARGB32); var keep = cam.targetTexture;
        cam.targetTexture = rt; cam.Render(); cam.targetTexture = keep;
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false); var was = RenderTexture.active; RenderTexture.active = rt;
        tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply(); RenderTexture.active = was; RenderTexture.ReleaseTemporary(rt);
        File.WriteAllBytes(Path.Combine(dir, file), tex.EncodeToPNG());
        var px = tex.GetPixels32();
        // where there are cheeks to find: the same frame again with every man drawn as his skin mask (white skin, black
        // all else, unlit) - a balaclava or a shemagh the colour of a face in this light is not skin in its texture
        skinPx = null;
        if (cheekWho.Count > 0)
        {
            var rs = FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None); var mpb = new MaterialPropertyBlock();
            foreach (var r in rs) { r.GetPropertyBlock(mpb); mpb.SetFloat("_SkinDebug", 1f); r.SetPropertyBlock(mpb); }
            var rt2 = RenderTexture.GetTemporary(W, H, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt2; cam.Render(); cam.targetTexture = keep;
            foreach (var r in rs) { r.GetPropertyBlock(mpb); mpb.SetFloat("_SkinDebug", 0f); r.SetPropertyBlock(mpb); }
            var mt = new Texture2D(W, H, TextureFormat.RGB24, false); RenderTexture.active = rt2; mt.ReadPixels(new Rect(0, 0, W, H), 0, 0); mt.Apply(); RenderTexture.active = was; RenderTexture.ReleaseTemporary(rt2);
            skinPx = mt.GetPixels32(); Destroy(mt);
        }
        // the whole picture: how much is burnt, how much crushed
        int burnt = 0, black = 0; for (int i = 0; i < px.Length; i += 7) { float l = Lum(px[i]); if (l > 0.95f) burnt++; else if (l < 0.03f) black++; }
        int n = px.Length / 7;
        string line = $"{file}: picture burnt {100f * burnt / n:F1} %, black {100f * black / n:F1} %";
        var marks = new List<(float x, float y, float r)>(); var cheekVals = new List<(string, float)>();
        foreach (var (who, head0) in faces)
        {
            // the face: a disc of 8 cm round the middle of the head, as the camera sees it (a cheek: 1.2 cm) - the head where it
            // is in this frame, not where it was when the camera was aimed (Dec 2026: in the settle at sunset his head came up
            // 5-8 cm, the disc stayed low and the cheek marks fell on his jaw)
            bool cheek = who.Contains("cheek");
            var cf = cheekFor.FirstOrDefault(q => q.who == who); var head = cf.g ? HeadOf(cf.g) : head0;
            if (cf.g && (head - head0).sqrMagnitude > 0.0004f) line += $" | {who}: head moved {(head - head0).magnitude * 100:F0} cm in the settle";
            var c = cam.WorldToScreenPoint(head); var e = cam.WorldToScreenPoint(head + cam.transform.right * (cheek ? 0.012f : 0.08f));
            float sx = (float)W / cam.pixelWidth, sy = (float)H / cam.pixelHeight;
            float cx = c.x * sx, cy = c.y * sy, r = Mathf.Abs(e.x - c.x) * sx;
            if (c.z < 0 || r < 3) { line += $" | {who}: not in view"; continue; }
            var ls = new List<float>();
            for (int y = (int)(cy - r); y <= cy + r; y++) for (int x = (int)(cx - r); x <= cx + r; x++)
                { if (x < 0 || y < 0 || x >= W || y >= H || (x - cx) * (x - cx) + (y - cy) * (y - cy) > r * r) continue; ls.Add(Lum(px[y * W + x])); }
            if (ls.Count < 10) { line += $" | {who}: too small"; continue; }
            ls.Sort(); float Q(float f) => ls[Mathf.Clamp((int)(f * (ls.Count - 1)), 0, ls.Count - 1)];
            if (cheek)
            {
                float sr = 0, sg = 0, sb = 0; int sn = 0;
                for (int y = (int)(cy - r); y <= cy + r; y++) for (int x = (int)(cx - r); x <= cx + r; x++)
                    { if (x < 0 || y < 0 || x >= W || y >= H || (x - cx) * (x - cx) + (y - cy) * (y - cy) > r * r) continue; var q = px[y * W + x]; sr += q.r; sg += q.g; sb += q.b; sn++; }
                marks.Add((cx, cy, r)); cheekVals.Add((who, Q(0.5f))); line += $" | {who} {Q(0.5f):F2} (r/g {sr / Mathf.Max(1, sg):F2}, g/b {sg / Mathf.Max(1, sb):F2})"; continue;
            }
            if (cheekWho.Contains(who)) line += SkinCheeks(who, px, cx, cy, r * 1.2f, marks, cheekVals);
            float fb = ls.Count(v => v > 0.95f) * 100f / ls.Count, fk = ls.Count(v => v < 0.03f) * 100f / ls.Count;
            line += $" | {who}: shade {Q(0.1f):F2} mid {Q(0.5f):F2} lit {Q(0.9f):F2} (lit/shade {Q(0.9f) / Mathf.Max(0.01f, Q(0.1f)):F1}:1), burnt {fb:F1} %, black {fk:F1} %, {ls.Count} px";
        }
        // per face: the lit and the shaded cheek, and their ratio on the screen
        foreach (var grp in cheekVals.GroupBy(cv => cv.Item1.Split(' ')[0]))
        { var v = grp.Select(q => q.Item2).ToList(); if (v.Count == 2) line += $" | {grp.Key}: shaded cheek {v.Min():F2}, lit cheek {v.Max():F2} ({v.Max() / Mathf.Max(0.01f, v.Min()):F1}:1)"; }
        L(line);
        if (marks.Count > 0)
        {
            foreach (var (mx, my, mr) in marks)
                for (int a = 0; a < 64; a++) { int x = (int)(mx + (mr + 2) * Mathf.Cos(a * 0.0982f)), y = (int)(my + (mr + 2) * Mathf.Sin(a * 0.0982f)); if (x >= 0 && y >= 0 && x < W && y < H) tex.SetPixel(x, y, Color.green); }
            tex.Apply(); File.WriteAllBytes(Path.Combine(dir, "marks_" + file), tex.EncodeToPNG());
        }
        Destroy(tex);
    }
    static float Lum(Color32 c) => (0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b) / 255f;

    static Vector3 HeadOf(GameObject g)
    {
        var a = g ? g.GetComponentInChildren<Animator>() : null; var h = a && a.isHuman ? a.GetBoneTransform(HumanBodyBones.Head) : null;
        return h ? h.position + Vector3.up * 0.06f : (g ? g.transform.position + Vector3.up * 1.68f : Vector3.zero);
    }

    // how open to the sky a place is: a fan of rays up from it
    static float Openness(Vector3 p)
    {
        int open = 0, n = 24;
        for (int i = 0; i < n; i++)
        {
            float el = Mathf.Lerp(15f, 80f, (i % 6) / 5f) * Mathf.Deg2Rad, az = i * 2.39996f;
            var d = new Vector3(Mathf.Sin(az) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Cos(az) * Mathf.Cos(el));
            if (!Physics.Raycast(p, d, 60f, ~(1 << 2), QueryTriggerInteraction.Ignore)) open++;
        }
        return (float)open / n;
    }

    GameObject Freeze(Component c)
    {
        if (!c) return null; var g = c.gameObject;
        foreach (var mb in g.GetComponents<MonoBehaviour>()) if (mb is EnemyAI || mb is SquadMateAI) mb.enabled = false;
        var ag = g.GetComponent<NavMeshAgent>(); if (ag) ag.enabled = false;
        return g;
    }

    IEnumerator Start()
    {
        string tag = "now"; var a = System.Environment.GetCommandLineArgs(); for (int i = 0; i < a.Length - 1; i++) if (a[i] == "-looktag") tag = a[i + 1];
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp/look_" + tag)); Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, "look_*.png")) File.Delete(f);
        log = new StreamWriter(Path.Combine(dir, "looklog.txt"));
        yield return new WaitForSecondsRealtime(1.2f);
        Loc.Set(Loc.Lang.Arabic);
        HeroRoster.Mode = HeroRoster.MissionMode.FreeAssault; Difficulty.Set(Difficulty.Level.Advanced, "lookprobe");
        GameStart.DeployForTest(HeroRoster.MissionMode.FreeAssault);
        yield return new WaitForSecondsRealtime(3.0f);
        cam = Camera.main; pc = FindFirstObjectByType<PlayerController>(); wc = pc.GetComponent<WeaponController>(); var ph = pc.GetComponent<PlayerHealth>();
        var rig = FindFirstObjectByType<ThirdPersonCamera>();
        pc.externalInput = true; if (wc) wc.externalInput = true; if (rig) rig.externalInput = true; if (ph) ph.invulnerable = true;
        foreach (var sp in FindObjectsByType<EnemySpawner>(FindObjectsSortMode.None)) sp.enabled = false;
        var threats = EnemyThreats.Instance; if (threats) threats.enabled = false;
        errors = warnings = 0; lock (msgs) msgs.Clear();
        var rp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
        L($"tag {tag}; pipeline {(rp ? rp.name : "-")}; quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}; {SystemInfo.graphicsDeviceName} {SystemInfo.graphicsDeviceType}; {Screen.width}x{Screen.height}");
        foreach (var m in SquadManager.Mates.Concat(SquadManager.Troopers).ToList()) Freeze(m);
        yield return new WaitForSeconds(1.0f);
        L($"look: {CharacterLookReport()}");
        L($"one look: {(LookStandard.Before ? "BEFORE (-lookbefore)" : "new")}; {LookStandard.PipelineInfo}");
        L($"character look: {(CharacterLook.Active ? CharacterLook.Info + "; " + CharacterLook.LightInfo : "off")}; hero lamps: {HeroLight.Info}");

        // ---------------------------------------------------------------- the three men side by side
        if (wc) wc.SetView(false);
        // the same way in every run (the spawn's own facing differs from run to run, and with it where the sun is on a face)
        var me = pc.transform; var F = new Vector3(0.6f, 0f, -0.8f).normalized; var R = Vector3.Cross(Vector3.up, F);
        me.rotation = Quaternion.LookRotation(F); yield return null; me.rotation = Quaternion.LookRotation(F);
        var mate = Freeze(SquadManager.Mates.FirstOrDefault(m => m && m.gameObject.activeInHierarchy));
        var enemy = Freeze(EnemyAI.All.Where(e => e && !e.IsDead && e.gameObject.activeInHierarchy).OrderBy(e => Vector3.Distance(e.transform.position, me.position)).FirstOrDefault());
        foreach (var e in EnemyAI.All.ToList()) if (e && e.gameObject != enemy) e.gameObject.SetActive(false);
        void Put(GameObject g, Vector3 p) { if (!g) return; if (NavMesh.SamplePosition(p, out var h, 2f, NavMesh.AllAreas)) p = h.position; g.transform.SetPositionAndRotation(p, Quaternion.LookRotation(F)); }
        Put(mate, me.position + R * 1.7f); Put(enemy, me.position - R * 1.7f);
        L($"the faces: hero {pc.name}, mate {(mate ? mate.name : "NONE")}, enemy {(enemy ? enemy.name : "NONE")}");
        yield return new WaitForSeconds(0.8f);
        var times = new[] { 0, 1, 3, 4 };
        foreach (int k in times)
        {
            TimeOfDay.Set(k, true); yield return new WaitForSeconds(0.8f);
            string tn = TimeOfDay.Presets[k].name.ToLower();
            foreach (var (who, g) in new[] { ("hero", pc.gameObject), ("mate", mate), ("enemy", enemy) })
            {
                if (!g) continue; var h = HeadOf(g);
                if (who == "hero") { me.rotation = Quaternion.LookRotation(F); L($"hero faces {Vector3.Angle(me.forward, F):F0} deg off the set way"); }
                cheekFor.Add((who, g));
                yield return Shot($"look_face_{tn}_{who}.png", h + F * 0.95f + R * 0.28f + Vector3.up * 0.04f, h, 24f, 0.9f, (who, h));
            }
            yield return Shot($"look_group_{tn}.png", me.position + Vector3.up * 1.5f + F * 5.2f + R * 0.6f, me.position + Vector3.up * 1.25f, 40f, 0.6f,
                ("hero", HeadOf(pc.gameObject)), ("mate", HeadOf(mate)), ("enemy", HeadOf(enemy)));
        }

        // THE TRUE SHADED SIDE: the hero turned so the sun comes from his side and seen from in front - one cheek in the sun,
        // the other in its shade (the shots above are from the set way: at noon he looks down with the sun over him and both
        // cheeks are lit, so their ratio is not a lighting ratio). Noon and sunset.
        foreach (int k in new[] { 1, 3 })
        {
            TimeOfDay.Set(k, true); yield return new WaitForSeconds(0.8f);
            var sunGo = RenderSettings.sun; if (!sunGo) break;
            var toSun = -Vector3.ProjectOnPlane(sunGo.transform.forward, Vector3.up).normalized; if (toSun.sqrMagnitude < 0.5f) toSun = R;
            var Fs = Vector3.Cross(Vector3.up, toSun).normalized;          // the sun on his left
            // (a low sun - sunset, 6 deg - is behind the Corniche's sea wall where he stands, his whole face in shade and the
            // ratio 1:1 says nothing: he is walked to the nearest walkable place where his head sees the sun, and back after)
            Vector3 home = me.position, sun3 = -sunGo.transform.forward; bool moved = false;
            bool SeesSun(Vector3 head) => !Physics.Raycast(head + sun3 * 0.6f, sun3, 400f, ~(1 << 2), QueryTriggerInteraction.Ignore);
            if (!SeesSun(HeadOf(pc.gameObject)))
            {
                Vector3 spot = Vector3.zero; float bestD = 1e9f;
                for (int ring = 1; ring < 16 && bestD > 1e8f; ring++)
                    for (int j = 0; j < 24; j++)
                    {
                        var c = home + Quaternion.Euler(0, j * 15f, 0) * Vector3.forward * (ring * 4f);
                        if (!NavMesh.SamplePosition(c, out var nh, 2f, NavMesh.AllAreas)) continue;
                        var hp = nh.position + Vector3.up * 1.65f;
                        if (!SeesSun(hp) || Physics.Raycast(hp, Fs, 1.2f, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue;     // the lens in front of him clear too
                        float d = (nh.position - home).sqrMagnitude; if (d < bestD) { bestD = d; spot = nh.position; }
                    }
                if (bestD < 1e8f) { var ccs = pc.GetComponent<CharacterController>(); if (ccs) ccs.enabled = false; me.position = spot; if (ccs) ccs.enabled = true; moved = true; yield return new WaitForSeconds(0.6f); }
                L($"   (the sun hidden where he stood: {(moved ? $"walked {Mathf.Sqrt(bestD):F0} m to where his head sees it" : "no place nearby sees it")})");
            }
            // (the head looks where the aim does - the camera's yaw and the player's - so both are turned with him: turned
            // alone, his body went round and his face stayed in profile to the lens)
            float ys = Mathf.Atan2(Fs.x, Fs.z) * Mathf.Rad2Deg; var rig2 = FindFirstObjectByType<ThirdPersonCamera>();
            for (int i = 0; i < 20; i++) { me.rotation = Quaternion.LookRotation(Fs); pc.yaw = ys; if (rig2) rig2.yaw = ys; yield return null; }
            var h = HeadOf(pc.gameObject);
            cheekFor.Add(("heroside", pc.gameObject));
            yield return Shot($"look_side_{TimeOfDay.Presets[k].name.ToLower()}_hero.png", h + Fs * 0.85f + Vector3.up * 0.02f, h, 24f, 0.9f, ("heroside", h));
            L($"   (side-lit: the sun {Vector3.Angle(Fs, toSun):F0} deg off his facing, {sunGo.transform.eulerAngles.x:F0} deg high; the lit cheek is the one toward the sun)");
            if (moved) { var ccs = pc.GetComponent<CharacterController>(); if (ccs) ccs.enabled = false; me.position = home; if (ccs) ccs.enabled = true; yield return null; }
        }
        { float yf = Mathf.Atan2(F.x, F.z) * Mathf.Rad2Deg; var rig3 = FindFirstObjectByType<ThirdPersonCamera>(); for (int i = 0; i < 10; i++) { me.rotation = Quaternion.LookRotation(F); pc.yaw = yf; if (rig3) rig3.yaw = yf; yield return null; } }

        // every squad mate's face at noon (some wear a balaclava: the one with a face to see is named)
        TimeOfDay.Set(1, true); yield return new WaitForSeconds(0.8f);
        int mk = 0;
        foreach (var sm in SquadManager.Mates.ToList())
        {
            if (!sm || sm.gameObject == mate) continue; mk++;
            var g = sm.gameObject; var keepP = g.transform.position; var keepR = g.transform.rotation;
            Put(g, me.position + R * 1.7f + F * 0.01f); yield return new WaitForSeconds(0.3f);
            var h = HeadOf(g);
            cheekFor.Add(($"mate{mk}", g));
            yield return Shot($"look_face_noon_mate{mk}.png", h + F * 0.95f + R * 0.28f + Vector3.up * 0.04f, h, 24f, 0.7f, ($"mate{mk}", h));
            g.transform.SetPositionAndRotation(keepP, keepR);
        }
        if (mate) Put(mate, me.position + R * 1.7f);

        // ---------------------------------------------------------------- the street
        TimeOfDay.Set(2, true); yield return new WaitForSeconds(0.8f);
        foreach (int k in new[] { 1, 2, 3 })
        {
            TimeOfDay.Set(k, true); yield return new WaitForSeconds(0.8f);
            yield return Shot($"look_corniche_{TimeOfDay.Presets[k].name.ToLower()}.png", me.position + Vector3.up * 1.75f - F * 2.5f, me.position + Vector3.up * 1.2f + F * 40f, 55f, 1.2f);
        }
        TimeOfDay.Set(2, true); yield return new WaitForSeconds(0.8f);
        // a narrow street in shade: of the walkable places 15-80 m off, the one with least sky (and some)
        Vector3 best = Vector3.zero; float bestOpen = 9; Vector3 bestDir = F;
        for (int ring = 0; ring < 14; ring++)
            for (int k = 0; k < 36; k++)
            {
                var c = me.position + Quaternion.Euler(0, k * 10f, 0) * F * (15f + ring * 11f);
                if (!NavMesh.SamplePosition(c, out var h, 3f, NavMesh.AllAreas)) continue;
                var p = h.position + Vector3.up * 1.6f; float o = Openness(p);
                if (o < 0.05f || o >= bestOpen) continue;
                if (Physics.Raycast(p, Vector3.up, 60f, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue;     // a roof over it: a room or an arcade, not a street
                // the longest way along it
                float far = 0; Vector3 fd = F;
                for (int j = 0; j < 16; j++) { var d = Quaternion.Euler(0, j * 22.5f, 0) * Vector3.forward; float dd = Physics.Raycast(p, d, out var hh, 40f, ~(1 << 2), QueryTriggerInteraction.Ignore) ? hh.distance : 40f; if (dd > far) { far = dd; fd = d; } }
                if (far < 12f) continue;
                best = h.position; bestOpen = o; bestDir = fd;
            }
        if (bestOpen < 9 && mate)
        {
            mate.transform.SetPositionAndRotation(best + bestDir * 4f, Quaternion.LookRotation(-bestDir));
            yield return new WaitForSeconds(0.5f);
            var mh = HeadOf(mate); L($"   the mate in the alley sees {CharacterLook.SkySeen(mate) * 100:F0} % of the sky light (CharacterLook, {(CharacterLook.SkyShade ? "on" : "off: -noskyshade")})");
            L($"the narrow street: at {best}, open to the sky {bestOpen * 100:F0} %");
            yield return Shot("look_alley_afternoon.png", best + Vector3.up * 1.6f, mh - Vector3.up * 0.3f, 45f, 1.6f, ("mate in shade", mh));
            yield return Shot("look_alley_face.png", mh + (best - mh).normalized * 0.95f + Vector3.up * 0.02f, mh, 24f, 1.2f, ("mate in shade", mh));
        }
        else L("the narrow street: none found");
        if (mate) Put(mate, me.position + R * 1.7f);

        // ---------------------------------------------------------------- the gun
        if (rig) { rig.externalInput = true; }
        wc.SetView(false); yield return new WaitForSeconds(0.6f);
        yield return AsIs("look_ots_afternoon.png", 1.0f);
        wc.SetView(true); yield return new WaitForSeconds(0.8f);
        yield return AsIs("look_fp_ready.png", 0.6f);
        wc.aimHeld = true; pc.aiming = true; yield return new WaitForSeconds(0.7f);
        yield return AsIs("look_fp_ads.png", 0.3f);
        // firing: what the screen shows (the flash is drawn on the gun's own camera), the frame of each shot, the brightest kept
        wc.fireHeld = true; float tf = Time.time; bool flash = false; Texture2D shotTex = null; float bestL = -1;
        while (Time.time - tf < 0.8f)
        {
            yield return null; bool shot = Time.time - WeaponController.LastShotTime < 0.001f;
            yield return new WaitForEndOfFrame();
            if (!shot) continue; flash = true;
            var sc = ScreenCapture.CaptureScreenshotAsTexture(); float l = 0; var sp = sc.GetPixels32(); for (int i = 0; i < sp.Length; i += 97) l += Lum(sp[i]);
            if (l > bestL) { if (shotTex) Destroy(shotTex); shotTex = sc; bestL = l; } else Destroy(sc);
        }
        if (shotTex) { File.WriteAllBytes(Path.Combine(dir, "look_fp_firing.png"), shotTex.EncodeToPNG()); Destroy(shotTex); }
        L($"firing: a shot {(flash ? "in" : "NOT in")} the picture's frame (last shot {Time.time - WeaponController.LastShotTime:F2} s before), weapon {wc.current}");
        wc.fireHeld = false; wc.aimHeld = false; pc.aiming = false; yield return new WaitForSeconds(0.6f);
        yield return FireShot("look_fp_firing_hip.png");
        wc.fireHeld = false; yield return new WaitForSeconds(0.4f);

        // ---------------------------------------------------------------- the preview screen
        CharacterPreview.HoldYaw = 16f;
        for (int i = 0; i < 6; i++) { CharacterPreview.Picture(HeroRoster.Uniform, false); CharacterPreview.Aim(1.62f, 0.17f); yield return null; }
        CharacterPreview.Save(Path.Combine(dir, "look_preview_face.png"));
        for (int i = 0; i < 4; i++) { CharacterPreview.Picture(HeroRoster.Uniform, false); CharacterPreview.Aim(1.1f, 1.0f); yield return null; }
        CharacterPreview.Save(Path.Combine(dir, "look_preview_whole.png"));
        CharacterPreview.HoldYaw = float.NaN;
        yield return new WaitForSeconds(0.5f);

        // ---------------------------------------------------------------- the cost
        wc.SetView(false); QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
        fFrom = me.position + Vector3.up * 1.75f - F * 2.5f; fAt = me.position + Vector3.up * 1.2f + F * 40f; fFov = 55f; forcing = true; ThirdPersonCamera.Hold = true;
        yield return new WaitForSecondsRealtime(1.0f);
        var dts = new List<float>(); float t1 = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - t1 < 5f) { yield return null; dts.Add(Time.unscaledDeltaTime * 1000f); }
        forcing = false; ThirdPersonCamera.Hold = false;
        dts.Sort(); L($"frame time down the Corniche (afternoon, vsync off): mean {dts.Average():F2} ms, median {dts[dts.Count / 2]:F2}, 95th {dts[(int)(dts.Count * 0.95f)]:F2} ms over {dts.Count} frames");

        L($"console: {errors} errors, {warnings} warnings {(errors == 0 && warnings == 0 ? "PASS" : "FAIL")}");
        lock (msgs) foreach (var m in msgs.Distinct().Take(30)) L("   " + m);
        L("done"); log.Close();
        Application.Quit();
    }

    // a burst, the screen kept at the frame of the shot with the most light in it (the flash is on the gun's own camera)
    IEnumerator FireShot(string file)
    {
        wc.fireHeld = true; float tf = Time.time; Texture2D keep = null; float keepL = -1; int shots = 0;
        while (Time.time - tf < 0.8f)
        {
            yield return null; bool shot = Time.time - WeaponController.LastShotTime < 0.001f;
            yield return new WaitForEndOfFrame();
            if (!shot) continue; shots++;
            var sc = ScreenCapture.CaptureScreenshotAsTexture(); float l = 0; var sp = sc.GetPixels32(); for (int i = 0; i < sp.Length; i += 97) l += Lum(sp[i]);
            if (l > keepL) { if (keep) Destroy(keep); keep = sc; keepL = l; } else Destroy(sc);
        }
        wc.fireHeld = false;
        if (keep) { File.WriteAllBytes(Path.Combine(dir, file), keep.EncodeToPNG()); Destroy(keep); }
        L($"{file}: {shots} shots in the burst");
    }

    // what the characters' skin is drawn with (CharacterLook, when it is there)
    static string CharacterLookReport()
    {
        var shaders = new Dictionary<string, int>();
        foreach (var r in FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None))
            foreach (var m in r.sharedMaterials) { if (!m) continue; var n = m.shader.name; shaders[n] = shaders.TryGetValue(n, out var c) ? c + 1 : 1; }
        return string.Join(", ", shaders.OrderByDescending(kv => kv.Value).Take(8).Select(kv => $"{kv.Key} x{kv.Value}"));
    }
}
