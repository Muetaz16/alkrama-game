using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

// "-setupprobe": the set-up before a stage, gone through as the buttons do it, and what comes of it in the stage.
//   the order      the stage will not start, and a later step will not confirm, until the steps before it are confirmed
//   the six        each character put on the player: the uniform on his body and on his first-person arms, his rig unchanged
//   the handover   weapons, comrades, character and uniform in the stage against what was chosen (MissionLoadout.Verify)
//   the cost       frame time in the stage
// Writes ../unity_shots_urp/setupprobe.log and setup_*.png.
public class SetupProbe : MonoBehaviour
{
    static bool on;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-setupprobe")) return;
        on = true; var go = new GameObject("SetupProbe"); DontDestroyOnLoad(go); go.AddComponent<SetupProbe>();
    }

    StreamWriter log; string dir; int exceptions, fails;
    // THE NECK IN THE COLLAR: round the neck's axis (neck bone to head bone) in 24 sectors, the shirt's edge - the highest
    // point of the body's own cloth near the neck, not of its folded head and neck - and the worn head's skin at that height.
    // The gap is the edge's distance from the axis less the skin's: under 0 the edge cuts into the neck.
    public static System.Text.StringBuilder Dump;
    public static string CollarGap(GameObject man, out float gMin, out float gMax, out int bins)
    {
        gMin = float.MaxValue; gMax = float.MinValue; bins = 0;
        var an = man.GetComponent<Animator>(); if (!an || !an.isHuman) return "no rig";
        var nb = an.GetBoneTransform(HumanBodyBones.Neck); var hb = an.GetBoneTransform(HumanBodyBones.Head); if (!nb || !hb) return "no neck";
        SkinnedMeshRenderer body = null, head = null;
        foreach (var r in man.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (!r.sharedMesh) continue;
            if (r.name.StartsWith("Head ")) head = r; else if (!body && r.sharedMesh.name.StartsWith(HeroOutfit.MeshName)) body = r;
        }
        if (!body || !head) return $"body {(body ? "found" : "none")}, head {(head ? "found" : "none")}";
        var bm = body.sharedMesh; if (!bm.isReadable) return "body not readable";
        var neckSet = new System.Collections.Generic.HashSet<Transform>(nb.GetComponentsInChildren<Transform>(true));
        var bw = bm.boneWeights; var bones = body.bones;
        var axis = (hb.position - nb.position).normalized; var o = nb.position;
        var ref0 = Vector3.ProjectOnPlane(an.transform.forward, axis).normalized; var ref1 = Vector3.Cross(axis, ref0);
        Vector3[] fold = null; int off = bm.GetBlendShapeIndex("HeadOff"); if (off >= 0) { fold = new Vector3[bm.vertexCount]; bm.GetBlendShapeFrameVertices(off, bm.GetBlendShapeFrameCount(off) - 1, fold, null, null); }
        var bake = new Mesh(); body.BakeMesh(bake, true); var bv = bake.vertices; var bmx = body.transform.localToWorldMatrix;
        if (Dump != null) { var o0 = o; for (int i = 0; i < bv.Length; i++) { var w0 = bmx.MultiplyPoint3x4(bv[i]); if ((w0 - o0).magnitude < 0.25f) Dump.AppendLine($"B {w0.x:F4} {w0.y:F4} {w0.z:F4} {(fold != null ? fold[i].magnitude : 0f):F4}"); } }
        var rimT = new float[24]; var rimR = new float[24]; for (int k = 0; k < 24; k++) rimT[k] = float.MinValue; int nCloth = 0, nSkin = 0; float dMin = float.MaxValue; string dBone = "";
        for (int i = 0; i < bv.Length && i < bw.Length; i++)
        {
            var w = bmx.MultiplyPoint3x4(bv[i]) - o; if (w.sqrMagnitude < dMin) { dMin = w.sqrMagnitude; dBone = bw[i].boneIndex0 >= 0 && bw[i].boneIndex0 < bones.Length && bones[bw[i].boneIndex0] ? bones[bw[i].boneIndex0].name : "?"; }
            if (fold != null && fold[i].sqrMagnitude > 0.02f * 0.02f) continue;          // cloth: what HeadOff leaves where it is (its head and neck fold away; the collar's opening moves 11 mm at most)
            if (fold == null) { int bi = bw[i].boneIndex0; if (bi < 0 || bi >= bones.Length || !bones[bi] || neckSet.Contains(bones[bi])) continue; }
            float t = Vector3.Dot(w, axis); var rv = w - axis * t; float r = rv.magnitude;
            if (r < 0.03f || r > 0.11f || t < -0.02f || t > 0.20f) continue;          // (the neck bone sits inside the top of his chest: the collar is 5-15 cm up its line)
            float a = Mathf.Atan2(Vector3.Dot(rv, ref1), Vector3.Dot(rv, ref0)); int k2 = ((int)Mathf.Floor((a + Mathf.PI) / (2f * Mathf.PI) * 24f)) % 24;
            nCloth++; if (t > rimT[k2]) { rimT[k2] = t; rimR[k2] = r; }
        }
        var hbake = new Mesh(); head.BakeMesh(hbake, true); var hv = hbake.vertices; var hmx = head.transform.localToWorldMatrix;
        var skin = new float[24]; for (int k = 0; k < 24; k++) skin[k] = -1f;
        if (Dump != null) foreach (var v in hv) { var w0 = hmx.MultiplyPoint3x4(v); if ((w0 - o).magnitude < 0.25f) Dump.AppendLine($"H {w0.x:F4} {w0.y:F4} {w0.z:F4} 0"); }
        foreach (var v in hv)
        {
            var w = hmx.MultiplyPoint3x4(v) - o; float t = Vector3.Dot(w, axis); var rv = w - axis * t; float r = rv.magnitude;
            float a = Mathf.Atan2(Vector3.Dot(rv, ref1), Vector3.Dot(rv, ref0)); int k2 = ((int)Mathf.Floor((a + Mathf.PI) / (2f * Mathf.PI) * 24f)) % 24;
            if (rimT[k2] == float.MinValue || Mathf.Abs(t - rimT[k2]) > 0.010f || r > 0.12f) continue;
            nSkin++; if (r > skin[k2]) skin[k2] = r;
        }
        if (Application.isPlaying) Object.Destroy(hbake); else Object.DestroyImmediate(hbake);
        var sb = new System.Text.StringBuilder(); float sum = 0;
        if (Application.isPlaying) { } 
        for (int k = 0; k < 24; k++)
        {
            if (rimT[k] == float.MinValue || skin[k] < 0f) { sb.Append(" -"); continue; }
            float g = (rimR[k] - skin[k]) * 1000f; gMin = Mathf.Min(gMin, g); gMax = Mathf.Max(gMax, g); sum += g; bins++; sb.Append($" {g:F0}");
        }
        var bakeB = bake.bounds; if (Application.isPlaying) Object.Destroy(bake); else Object.DestroyImmediate(bake);
        if (bins == 0) { gMin = gMax = 0; return $"no sector measured ({nCloth} cloth points near the neck, {nSkin} of the head at the edge, {hv.Length} head points, body {bv.Length} / weights {bw.Length}; nearest body point {Mathf.Sqrt(dMin) * 100f:F1} cm from the neck bone, on {dBone}; neck at {o}, body at {body.transform.position} scale {body.transform.lossyScale}; baked bounds {bakeB} centre in the world {bmx.MultiplyPoint3x4(bakeB.center)})"; }
        return $"edge to skin {gMin:F1}..{gMax:F1} mm, mean {sum / bins:F1}, {bins}/24 sectors (from the front round his right:{sb})";
    }

    // THE NECK, NO BAND (owner, 12 Dec 2026, the hard reset: the NeckBand is gone; its 3-9 mm gap is not the measure).
    // holes: open edges of the worn head not on its neck's own edge - the longest ring (points welded by place), wanted 0;
    // stretch: over the head's lower third - the neck - each triangle's UV-to-surface map, its larger stretch over its
    // smaller (1 is even; the fan stripes of a stretched skirt read 4-10), the 99th percentile, wanted 1.8 or less;
    // pierce: sectors of the 24 round the neck where the worn neck stands out through the shirt's collar edge by over 1 mm.
    public static string NeckChecks(GameObject man, out int holes, out float stretch, out int pierce)
    {
        holes = -1; stretch = 99f; pierce = -1;
        if (!man) return "no man";
        SkinnedMeshRenderer head = null; foreach (var r in man.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (r.sharedMesh && r.name.StartsWith("Head ")) head = r;
        if (!head || !head.sharedMesh.isReadable) return "no readable head";
        var m = head.sharedMesh; var P = m.vertices; var UV = m.uv; var T = m.triangles;
        float ymin = float.MaxValue, ymax = float.MinValue; foreach (var p in P) { ymin = Mathf.Min(ymin, p.y); ymax = Mathf.Max(ymax, p.y); }
        var id = new int[P.Length]; var at = new System.Collections.Generic.Dictionary<Vector3Int, int>();
        for (int i = 0; i < P.Length; i++) { var k = Vector3Int.RoundToInt(P[i] * 20000f); if (!at.TryGetValue(k, out int w)) at[k] = w = i; id[i] = w; }
        var edges = new System.Collections.Generic.Dictionary<long, int>();
        for (int t = 0; t < T.Length; t += 3) for (int e = 0; e < 3; e++)
        {
            int a = id[T[t + e]], b = id[T[t + (e + 1) % 3]]; if (a == b) continue; long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
            edges.TryGetValue(key, out int n); edges[key] = n + 1;
        }
        // (the head is cut at the collar in the game, not at its foot in the build: its neck's own edge is the longest ring of
        //  open edges, wherever it lies; every open edge of any other ring is a hole)
        var adj = new System.Collections.Generic.Dictionary<int, System.Collections.Generic.List<int>>(); int openN = 0;
        foreach (var kv in edges) if (kv.Value == 1)
        {
            int a = (int)(kv.Key >> 32), b = (int)(kv.Key & 0xffffffff); openN++;
            if (!adj.TryGetValue(a, out var la)) adj[a] = la = new System.Collections.Generic.List<int>(); la.Add(b);
            if (!adj.TryGetValue(b, out var lb)) adj[b] = lb = new System.Collections.Generic.List<int>(); lb.Add(a);
        }
        var seenV = new System.Collections.Generic.HashSet<int>(); int biggest = 0;
        foreach (var v0 in adj.Keys)
        {
            if (seenV.Contains(v0)) continue; int deg = 0; var st2 = new System.Collections.Generic.Stack<int>(); st2.Push(v0); seenV.Add(v0);
            while (st2.Count > 0) { int v = st2.Pop(); deg += adj[v].Count; foreach (var o in adj[v]) if (seenV.Add(o)) st2.Push(o); }
            biggest = Mathf.Max(biggest, deg / 2);
        }
        holes = openN - biggest;
        var st = new System.Collections.Generic.List<float>(); float neckTop = ymin + (ymax - ymin) * 0.33f;
        if (UV != null && UV.Length == P.Length)
            for (int t = 0; t < T.Length; t += 3)
            {
                int a = T[t], b = T[t + 1], c = T[t + 2]; if (Mathf.Max(P[a].y, Mathf.Max(P[b].y, P[c].y)) > neckTop) continue;
                Vector3 e1 = P[b] - P[a], e2 = P[c] - P[a]; Vector2 u1 = UV[b] - UV[a], u2 = UV[c] - UV[a];
                float det = u1.x * u2.y - u2.x * u1.y; if (Mathf.Abs(det) < 1e-12f) continue;
                var Su = (e1 * u2.y - e2 * u1.y) / det; var Sv = (e2 * u1.x - e1 * u2.x) / det;      // the surface per unit u and per unit v
                float A = Vector3.Dot(Su, Su), B = Vector3.Dot(Su, Sv), C = Vector3.Dot(Sv, Sv);
                float root = Mathf.Sqrt(Mathf.Max(0f, (A - C) * (A - C) + 4f * B * B)); float s1 = Mathf.Sqrt((A + C + root) * 0.5f), s2 = Mathf.Sqrt(Mathf.Max(1e-20f, (A + C - root) * 0.5f));
                st.Add(s1 / s2);
            }
        st.Sort(); stretch = st.Count > 0 ? st[Mathf.Min(st.Count - 1, (int)(st.Count * 0.99f))] : 99f;
        var gap = CollarGap(man, out float gMin, out float gMax, out int bins);
        pierce = 0; var parts = gap.Split(':'); if (parts.Length > 1) foreach (var tok in parts[parts.Length - 1].Trim(' ', ')').Split(' ')) if (float.TryParse(tok, out float g) && g < -1f) pierce++;
        if (bins == 0) pierce = -1;
        return $"open edges off the neck's edge {holes}; neck UV stretch (99th pct of {st.Count} triangles) {stretch:F2}, 95th {(st.Count > 0 ? st[(int)(st.Count * 0.95f)] : 0f):F2}, median {(st.Count > 0 ? st[st.Count / 2] : 0f):F2}; collar {gap}";
    }

    void L(string s) { log.WriteLine($"{Time.realtimeSinceStartup:F1}  {s}"); log.Flush(); }
    void C(string what, bool ok) { if (!ok) fails++; L($"{what} - {(ok ? "PASS" : "FAIL")}"); }
    void OnLog(string msg, string st, LogType t) { if (t == LogType.Exception) { exceptions++; if (exceptions <= 5) L("EXCEPTION " + msg + " | " + st.Split('\n').FirstOrDefault()); } }
    IEnumerator Shot(string file) { yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(Path.Combine(dir, file)); yield return new WaitForSecondsRealtime(0.35f); }

    IEnumerator Start()
    {
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp")); Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, "setup_*.png")) File.Delete(f);
        log = new StreamWriter(Path.Combine(dir, "setupprobe.log"));
        Application.logMessageReceived += OnLog;
        yield return new WaitForSecondsRealtime(2f);
        Loc.Set(Loc.Lang.Arabic);
        var pc = FindFirstObjectByType<PlayerController>(); var an = pc ? pc.GetComponentInChildren<Animator>() : null;
        if (!pc || !an) { L("no player - FAIL"); Finish(); yield break; }
        string rig0 = MissionLoadout.RigPrint(an.gameObject);
        L("rig before anything is chosen: " + rig0);
        C($"four heroes to choose from ({CharacterRoster.Count}), each with a head of his own built ({string.Join(", ", System.Array.ConvertAll(CharacterRoster.All, c => c.head + (CharacterHeads.Has(c.head) ? "" : " MISSING")))})", CharacterRoster.Count == 4 && CharacterRoster.All.Length == 4 && System.Array.TrueForAll(CharacterRoster.All, c => CharacterHeads.Has(c.head)));

        // ---- the order ----
        GameStart.BeginSetupForTest(); yield return null;
        C($"the set-up opens on the weapons (screen {GameStart.ScreenNow})", GameStart.ScreenNow == GameStart.ScreenState.Armory);
        yield return Shot("setup_1_weapons.png");
        bool launched = GameStart.LaunchForTest(); yield return null;
        C($"start refused with nothing confirmed (menu still open {GameStart.MenuOpen}, sent to {GameStart.ScreenNow})", !launched && GameStart.MenuOpen && GameStart.ScreenNow == GameStart.ScreenState.Armory);
        C("character step refused before the weapons and the comrades", !GameStart.ConfirmStepForTest(MissionLoadout.Character) && !MissionLoadout.Done(MissionLoadout.Character));
        C("comrades step refused before the weapons", !GameStart.ConfirmStepForTest(MissionLoadout.Comrades) && !MissionLoadout.Done(MissionLoadout.Comrades));
        // 1 the weapons: the M249 and the sniper rifle
        HeroRoster.MachineGun = 1; HeroRoster.PkmOptic = 0; HeroRoster.SecondWeapon = 2; HeroRoster.PrimaryWeapon = 3; HeroRoster.Grenade = 2;
        bool went = GameStart.ConfirmStepForTest(MissionLoadout.Weapons);
        C($"weapons confirmed, on to the comrades (screen {GameStart.ScreenNow})", went && GameStart.ScreenNow == GameStart.ScreenState.SquadPicker);
        yield return Shot("setup_2_comrades.png");
        // 2 the comrades: two is not a team
        HeroRoster.EnsureLoaded(); HeroRoster.SelectedSquad.Clear(); HeroRoster.SelectedSquad.Add(1); HeroRoster.SelectedSquad.Add(3);
        went = GameStart.ConfirmStepForTest(MissionLoadout.Comrades);
        C($"two comrades refused (\"{GameStart.SetupMessage}\")", !went && GameStart.ScreenNow == GameStart.ScreenState.SquadPicker);
        launched = GameStart.LaunchForTest(); yield return null;
        C("start refused with the comrades not confirmed", !launched && GameStart.MenuOpen);
        HeroRoster.SelectedSquad.Add(5);
        went = GameStart.ConfirmStepForTest(MissionLoadout.Comrades);
        C($"three comrades confirmed, on to the character (screen {GameStart.ScreenNow})", went && GameStart.ScreenNow == GameStart.ScreenState.Character);
        // 3 the role and its uniform: each of the six on the man on show, then the third as he comes
        for (int i = 0; i < CharacterRoster.Count; i++)
        {
            CharacterRoster.Select(i); yield return new WaitForSecondsRealtime(0.8f);
            C($"on show, role {i + 1} {CharacterRoster.All[i].callEn}: the man on the screen wears {CharacterPreview.Worn}", MissionLoadout.Wears(CharacterPreview.Worn, CharacterRoster.UniformOf(i), CharacterRoster.SleevesOf(i)));
            yield return Shot($"setup_3_character_{i + 1}.png");
            // the neck: no hole in the head, no stretched skin, nothing through the collar (owner, 12 Dec 2026, in the NeckBand's place)
            {
                var info = NeckChecks(CharacterPreview.Man, out int holes, out float stretch, out int pierce);
                C($"role {i + 1} neck: {info}", holes == 0 && stretch <= 1.8f && pierce == 0);
            }
        }
        // the hero's outfits on his Meshy body (owner, 8 Dec 2026): each of his three uniforms and its sleeves, front-on
        {
            int wasU = HeroRoster.Uniform, wasS = HeroRoster.Sleeves;
            foreach (int k in SoldierUniform.HeroKinds) for (int s = 0; s < 2; s++)
            {
                CharacterRoster.Wear(k, s); SoldierUniform.DressPlayer(); CharacterPreview.HoldYaw = 18f; CharacterPreview.Aim(0, 0);
                CharacterPreview.Picture(HeroRoster.Uniform, HeroRoster.Sleeves == 1 && SoldierUniform.CanRoll(HeroRoster.Uniform));
                yield return null; yield return null;
                CharacterPreview.Save(Path.Combine(dir, $"setup_outfit_{k}_{(s == 1 ? "rolled" : "long")}.png"));
            }
            CharacterRoster.Wear(wasU, wasS); SoldierUniform.DressPlayer(); CharacterPreview.HoldYaw = float.NaN;
        }
        // close on him, held still: his collar and neck, his trunk front and back, an arm
        foreach (int who in new[] { 0, 2, 3, 4, 5 })
        {
            CharacterRoster.Select(who); yield return new WaitForSecondsRealtime(0.5f);
            foreach (var (tag, h, half, yaw) in new[] { ("neck_front", 1.56f, 0.26f, 0f), ("neck_side", 1.56f, 0.26f, 80f), ("neck_back", 1.56f, 0.26f, 180f), ("trunk_front", 1.2f, 0.5f, 10f), ("trunk_back", 1.2f, 0.5f, 190f), ("trunk_side", 1.2f, 0.5f, 90f), ("legs_front", 0.8f, 0.5f, -30f), ("legs_side", 0.8f, 0.5f, -90f), ("boots_front", 0.3f, 0.36f, -25f), ("boots_side", 0.3f, 0.36f, -90f), ("head_side", 1.72f, 0.17f, 75f), ("arm_side", 1.3f, 0.4f, 90f) })
            {
                CharacterPreview.HoldYaw = yaw; CharacterPreview.Aim(h, half); yield return null; yield return null;
                CharacterPreview.Save(Path.Combine(dir, $"setup_close_{who + 1}_{tag}.png"));
            }
        }
        // (a measuring pass on the back of his neck: his body alone, then everything but his body - which of them draws what)
        if (System.Environment.GetEnvironmentVariable("HERO_NAPEDIAG") == "1" && CharacterPreview.Man)
        {
            CharacterRoster.Select(0); yield return new WaitForSecondsRealtime(0.5f);
            CharacterPreview.HoldYaw = 180f; CharacterPreview.Aim(1.56f, 0.26f); yield return null; yield return null;
            var rs = CharacterPreview.Man.GetComponentsInChildren<Renderer>(true); var on = new System.Collections.Generic.List<bool>();
            foreach (var r in rs) { on.Add(r.enabled); var sm = r as SkinnedMeshRenderer; var mf = r.GetComponent<MeshFilter>(); Debug.Log($"[napediag] {r.name} mesh {(sm ? sm.sharedMesh?.name : mf ? mf.sharedMesh?.name : "-")} enabled {r.enabled} active {r.gameObject.activeInHierarchy} bounds {r.bounds.center} {r.bounds.size} mats {string.Join(",", System.Linq.Enumerable.Select(r.sharedMaterials, m => m ? m.name : "null"))}"); }
            bool Body(Renderer r) { var sm = r as SkinnedMeshRenderer; return sm && sm.sharedMesh && sm.sharedMesh.name.StartsWith("PlayerBody"); }
            foreach (var r in rs) r.enabled = Body(r); yield return null; CharacterPreview.Save(Path.Combine(dir, "setup_diag_nape_body.png"));
            for (int k = 0; k < rs.Length; k++) rs[k].enabled = on[k] && !Body(rs[k]); yield return null; CharacterPreview.Save(Path.Combine(dir, "setup_diag_nape_rest.png"));
            for (int k = 0; k < rs.Length; k++) rs[k].enabled = on[k];
            foreach (var r in rs) if (Body(r)) { var ms = r.materials; for (int k = 1; k < ms.Length; k++) ms[k].color = Color.magenta; r.materials = ms; }
            yield return null; CharacterPreview.Save(Path.Combine(dir, "setup_diag_nape_tint.png"));
        }
        // his face in each of its shapes, close and held (HeroFace)
        CharacterRoster.Select(0); yield return new WaitForSecondsRealtime(0.5f);
        foreach (var (tag, shapes) in new[] { ("rest", new string[0]), ("aim", new[] { "BrowFurrow", "Squint", "JawSet" }), ("raise", new[] { "BrowRaise" }), ("smile", new[] { "Smile" }), ("blink", new[] { "Blink" }), ("jaw", new[] { "JawOpen" }) })
        {
            var hold = new System.Collections.Generic.Dictionary<string, float>(); foreach (var sn in shapes) hold[sn] = 100f; HeroFace.Hold = hold;
            CharacterPreview.HoldYaw = 12f; CharacterPreview.Aim(1.555f, 0.15f); yield return null; yield return null; yield return null;
            CharacterPreview.Save(Path.Combine(dir, $"setup_face_{tag}.png"));
        }
        HeroFace.Hold = null;
        CharacterPreview.HoldYaw = float.NaN; CharacterPreview.Aim(0, 0);
        L("the man on show: " + CharacterPreview.Info);
        // (the four reshapings of the old body's hands and arms are not done on the Meshy hero - SoldierUniform.SlimHands skips
        //  his mesh: "his hands are his own, in a fingerless glove"; his arms were made leaner on the mesh itself, HeroArms.cs.
        //  These lines checked a body he no longer wears and failed with nothing to measure, 12 Dec 2026)
        bool meshyHero = false; foreach (var smr in an.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (smr.sharedMesh && smr.sharedMesh.name.StartsWith(HeroOutfit.MeshName)) meshyHero = true;
        C($"his hands drawn in from the glove's padding: {(meshyHero ? "the Meshy hero: his own hands, not reshaped" : SoldierUniform.SlimInfo)}", meshyHero || SoldierUniform.SlimInfo.Contains("vertices drawn in"));
        C($"his forearms a fit man's (right, width x depth): {(meshyHero ? "the Meshy hero: leaner on the mesh (HeroArms)" : SoldierUniform.ForearmInfo)}", meshyHero || SoldierUniform.ForearmInfo.Contains("points"));
        C($"his upper arms a fit man's (right, front-back x up-down): {(meshyHero ? "the Meshy hero: leaner on the mesh (HeroArms)" : SoldierUniform.UpperArmInfo)}", meshyHero || SoldierUniform.UpperArmInfo.Contains("points"));
        C($"his fingers a man's, not the glove's tubes (right hand, width x depth): {(meshyHero ? "the Meshy hero: his own fingers" : SoldierUniform.FingerInfo)}", meshyHero || (SoldierUniform.FingerInfo.Contains("I ") && SoldierUniform.FingerInfo.Contains("L ")));
        // the page as the owner asked for it (8 Dec 2026): no role cards, one large viewport the player turns by hand, in to his face and back
        // his stance from every side, and his hands and arms close (owner, 9 Dec 2026: the stance, the arms, the fingers out of the glove)
        foreach (var (tag, yaw) in new[] { ("front", 0f), ("quarter", 45f), ("side", 90f), ("back", 180f) })
        {
            CharacterPreview.ResetView(); yield return null; CharacterPreview.Turn(Mathf.DeltaAngle(CharacterPreview.Yaw, yaw), 0f);
            yield return new WaitForSecondsRealtime(0.4f); yield return Shot($"setup_3_pose_{tag}.png");
        }
        CharacterPreview.ResetView(); CharacterPreview.HoldYaw = 0f; CharacterPreview.Aim(0.80f, 0.14f, -0.27f); yield return null; yield return null; yield return Shot("setup_3_pose_hand_r.png");
        CharacterPreview.Aim(0.80f, 0.14f, 0.27f); yield return null; yield return null; yield return Shot("setup_3_pose_hand_l.png");
        CharacterPreview.HoldYaw = 0f; CharacterPreview.Aim(1.10f, 0.42f, -0.30f); yield return null; yield return null; yield return Shot("setup_3_pose_arm.png");
        CharacterPreview.HoldYaw = 90f; CharacterPreview.Aim(1.10f, 0.42f, 0f); yield return null; yield return null; yield return Shot("setup_3_pose_arm_side.png");
        CharacterPreview.HoldYaw = 180f; CharacterPreview.Aim(1.10f, 0.42f, 0.30f); yield return null; yield return null; yield return Shot("setup_3_pose_arm_back.png");
        // the knife on his carrier and each long gun at the low ready (owner, 10 Dec 2026, the AAA brief)
        {
            var wcP = pc.GetComponent<WeaponController>(); var bg = pc.GetComponent<BodyGear>();
            L($"the knife's sheath on the carrier: {BodyGear.SheathInfo}; the sling: {Slings.CamoOn}");
            int was = wcP ? wcP.current : 0, wasRifle = HeroRoster.Rifle, wasMg = HeroRoster.MachineGun;
            CharacterPreview.ReadyWanted = false; wcP?.HoldForTest(0); yield return null; yield return null;
            foreach (var (tag, yaw, ac) in new[] { ("front", 0f, 0.12f), ("quarter", 35f, 0.16f), ("side", 80f, 0.20f) })
            { CharacterPreview.HoldYaw = yaw; CharacterPreview.Aim(1.36f, 0.19f, ac); yield return null; yield return null; CharacterPreview.Save(Path.Combine(dir, $"setup_knife_{tag}.png")); }
            CharacterPreview.ReadyWanted = true;
            var guns = new (int w, int rifle, int mg, string nm)[] { (0, 0, -1, "ak47"), (0, 1, -1, "ak74"), (0, 2, -1, "ak12"), (0, 3, -1, "ak103b"), (0, 4, -1, "ak103g"), (0, 5, -1, "m4a1"), (0, 6, -1, "hk416"), (0, 7, -1, "hk417"), (0, 8, -1, "scarh"), (0, 9, -1, "hk437"), (0, 10, -1, "famas"), (0, 11, -1, "g36k"), (1, -1, -1, "svd"), (3, -1, 0, "pkm"), (3, -1, 1, "m249") };
            foreach (var (w, rifle, mg, nm) in guns)
            {
                if (!wcP) break; if (rifle > 0 && !GunFactory.RifleInstalled(rifle)) { L($"ready {nm}: not installed"); continue; }
                if (rifle >= 0 && HeroRoster.Rifle != rifle) { HeroRoster.Rifle = rifle; wcP.ApplyLoadout(); yield return null; }
                if (mg >= 0) { HeroRoster.MachineGun = mg; wcP.ApplyLoadout(); yield return null; }
                wcP.HoldForTest(w); yield return null; yield return null;
                foreach (var (tag, yaw) in new[] { ("front", 8f), ("quarter", 38f), ("side", 82f) })
                { CharacterPreview.HoldYaw = yaw; CharacterPreview.Aim(1.05f, 0.62f, 0f); yield return null; yield return null; CharacterPreview.Save(Path.Combine(dir, $"setup_ready_{nm}_{tag}.png")); }
                CharacterPreview.HoldYaw = 20f; CharacterPreview.Aim(1.20f, 0.20f, 0.05f); yield return null; yield return null; CharacterPreview.Save(Path.Combine(dir, $"setup_ready_{nm}_hands.png"));
                L($"ready {nm}: {CharacterPreview.ReadyInfo}; wrists bent R {CharacterPreview.WristBendR:F0} L {CharacterPreview.WristBendL:F0} deg; the strap: {CharacterPreview.SlingClearanceOnShow}");
            }
            HeroRoster.Rifle = wasRifle; HeroRoster.MachineGun = wasMg; wcP?.ApplyLoadout(); yield return null; wcP?.HoldForTest(was);
            // the sling in each of his uniforms
            int wasU = HeroRoster.Uniform, wasS = HeroRoster.Sleeves;
            foreach (int k in SoldierUniform.HeroKinds)
            {
                CharacterRoster.Wear(k, 0); SoldierUniform.DressPlayer(); CharacterPreview.Picture(HeroRoster.Uniform, false);
                CharacterPreview.HoldYaw = 200f; CharacterPreview.Aim(1.25f, 0.45f, 0f); yield return null; yield return null; yield return null;
                CharacterPreview.Save(Path.Combine(dir, $"setup_sling_{k}_back.png")); L($"uniform {k}: the sling {Slings.CamoOn}, straps drawn {Slings.Shown} on him, {CharacterPreview.SlingsShownOnShow} on the man on show - {(CharacterPreview.SlingsShownOnShow > 0 ? "PASS" : "FAIL")}");
                CharacterPreview.HoldYaw = 150f; CharacterPreview.Aim(1.38f, 0.22f, -0.10f); yield return null; yield return null; CharacterPreview.Save(Path.Combine(dir, $"setup_sling_{k}_close.png"));
            }
            // the cuffs on the gloves and the shoulders, at ease (owner, 10 Dec 2026: "the shoulder, the sleeves")
            CharacterPreview.ReadyWanted = false; wcP?.HoldForTest(0);
            foreach (int k in SoldierUniform.HeroKinds) for (int sl = 0; sl < 2; sl++)
            {
                if (sl == 1 && !SoldierUniform.CanRoll(k)) continue;
                CharacterRoster.Wear(k, sl); SoldierUniform.DressPlayer(); CharacterPreview.Picture(HeroRoster.Uniform, sl == 1);
                string tg = $"{k}_{(sl == 1 ? "rolled" : "long")}";
                foreach (var (nm, yaw, h, half, ac) in new[] { ("cuff_front", 0f, 0.86f, 0.13f, -0.25f), ("cuff_side", 75f, 0.86f, 0.13f, 0.02f), ("shoulder_front", 0f, 1.42f, 0.24f, -0.16f), ("shoulder_side", 85f, 1.38f, 0.26f, 0f), ("shoulder_back", 180f, 1.42f, 0.30f, 0f) })
                {
                    CharacterPreview.HoldYaw = yaw; CharacterPreview.Aim(h, half, ac); yield return null; yield return null; yield return null; CharacterPreview.Save(Path.Combine(dir, $"setup_{nm}_{tg}.png"));
                    if (nm.StartsWith("shoulder") && k == SoldierUniform.HeroKinds[0] && sl == 0)
                    {
                        log.WriteLine($"[setup] shoulder pivot, {nm}: {HeroShoulder.Info}");
                        HeroShoulder.On = false; yield return null; yield return null; yield return null; CharacterPreview.Save(Path.Combine(dir, $"setup_{nm}_{tg}_nopivot.png")); HeroShoulder.On = true; yield return null;
                    }
                }
            }
            CharacterPreview.ReadyWanted = true;
            CharacterRoster.Wear(wasU, wasS); SoldierUniform.DressPlayer();
        }
        CharacterPreview.HoldYaw = float.NaN; CharacterPreview.Aim(0, 0);
        CharacterPreview.ResetView(); yield return null; yield return null;
        C("viewport: he turns by himself until the player takes him", CharacterPreview.Spinning);
        float y0 = CharacterPreview.Yaw; CharacterPreview.Turn(150f, 12f); yield return null; yield return null;
        C($"viewport: dragged round {Mathf.DeltaAngle(y0, CharacterPreview.Yaw):F0} deg (asked 150), tilted {CharacterPreview.Pitch:F0} deg (asked 12), held there", !CharacterPreview.Spinning && Mathf.Abs(Mathf.DeltaAngle(y0 + 150f, CharacterPreview.Yaw)) < 1f && Mathf.Abs(CharacterPreview.Pitch - 12f) < 0.01f);
        yield return new WaitForSecondsRealtime(0.6f); yield return Shot("setup_3_view_turned.png");
        CharacterPreview.Turn(0f, -90f); C($"viewport: the tilt stops at {CharacterPreview.Pitch:F0} deg below", CharacterPreview.Pitch >= -12.01f);
        CharacterPreview.ResetView(); CharacterPreview.FocusFace(); yield return new WaitForSecondsRealtime(1.4f);
        C($"viewport: in on his face (lens {CharacterPreview.ZoomNow:F2} of the way), facing it", CharacterPreview.ZoomNow > 0.97f && !CharacterPreview.Spinning);
        yield return Shot("setup_3_view_face.png");
        // the four heroes close, front, his right, his left and back (owner, 12 Dec 2026, the hard reset's visual gate: set
        // beside the reference shirt - the collar, the neck in it, the nape, the shoulders)
        {
            // (hp147: putting the head on the player by hand remade the man on show, and the copy went back to the chosen man's
            //  head - all four sets were Bazaza's. Each hero is now chosen in the roster, as the player does: the player, the
            //  copy, the tone and his own uniform all follow)
            int sel0 = CharacterRoster.Selected;
            for (int hi = 0; hi < CharacterRoster.Count; hi++)
            {
                CharacterRoster.Select(hi); SoldierUniform.DressPlayer(); yield return null; yield return null; yield return null;
                string key = CharacterRoster.Current.head;
                C($"hero {key}: his own head on the man on show ({CharacterHeads.Worn(CharacterPreview.Man)}) and on the player ({CharacterHeads.Worn(an.gameObject)})", CharacterHeads.Worn(CharacterPreview.Man) == key && CharacterHeads.Worn(an.gameObject) == key);
                {
                    // (the throat's own tone, hp151: Bazaza's did not change the picture - what each body has, man on show and player)
                    string Thr(GameObject g)
                    {
                        if (!g) return "-"; var blk = new MaterialPropertyBlock();
                        foreach (var r in g.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                        {
                            var m = r.sharedMaterial; if (!m || !m.HasProperty("_NeckToneShift")) continue; r.GetPropertyBlock(blk);
                            return $"{r.name}: throat x{blk.GetColor("_NeckToneShift")}, mask mode {m.GetFloat("_SkinMaskMode")}, throat on {m.GetFloat("_ThroatMask")}";
                        }
                        return "no skin body";
                    }
                    log.WriteLine($"[setup] hero {key} throat - on show {Thr(CharacterPreview.Man)}; player {Thr(an.gameObject)}; heads.json {CharacterHeads.NeckTone(key)}");
                }
                CharacterPreview.FocusFace(); CharacterPreview.ZoomBy(-0.38f);
                foreach (var (yaw, tag) in new[] { (0f, "front"), (90f, "right"), (-90f, "left"), (180f, "back") })
                {
                    CharacterPreview.HoldYaw = yaw; yield return new WaitForSecondsRealtime(0.9f);
                    CharacterPreview.Save(Path.Combine(dir, $"setup_macro_{key}_{tag}.png"));
                }
                var info = NeckChecks(CharacterPreview.Man, out int holes, out float stretch, out int pierce);
                C($"hero {key} neck: {info}", holes == 0 && stretch <= 1.8f && pierce == 0);
            }
            CharacterRoster.Select(sel0); SoldierUniform.DressPlayer(); yield return null; yield return null; CharacterPreview.HoldYaw = float.NaN; CharacterPreview.ResetView(); CharacterPreview.FocusFace(); yield return new WaitForSecondsRealtime(1.0f);
        }
        CharacterPreview.ZoomBy(-0.5f); yield return new WaitForSecondsRealtime(1.2f); yield return Shot("setup_3_view_half.png");
        CharacterPreview.FocusWhole(); yield return new WaitForSecondsRealtime(1.4f);
        C($"viewport: back to the whole man (lens {CharacterPreview.ZoomNow:F2})", CharacterPreview.ZoomNow < 0.03f);
        CharacterPreview.ResetView();
        // the combat pictures behind the menus: changing, never the same one twice running
        C($"menu pictures: {MenuBackdrop.Count} in Resources/MenuBg", MenuBackdrop.Count >= 2);
        int ch0 = MenuBackdrop.Changes; for (int k = 0; k < 16; k++) { MenuBackdrop.Next(); yield return null; yield return null; }
        C($"menu pictures: {MenuBackdrop.Changes - ch0} changes, {MenuBackdrop.Repeats} straight repeats", MenuBackdrop.Changes - ch0 >= 12 && MenuBackdrop.Repeats == 0);
        yield return new WaitForSecondsRealtime(0.7f); yield return Shot("setup_3_view_fade.png");
        C("the man on show left the player's rig as it was", MissionLoadout.RigPrint(an.gameObject) == rig0);
        CharacterRoster.Select(2); yield return null;
        went = GameStart.ConfirmStepForTest(MissionLoadout.Character);
        C($"character confirmed, on to the start (screen {GameStart.ScreenNow})", went && GameStart.ScreenNow == GameStart.ScreenState.StorySetup);
        C("all three confirmed: ready", MissionLoadout.Ready);
        yield return Shot("setup_4_start.png");

        // ---- into the stage ----
        launched = GameStart.LaunchForTest();
        C($"the stage starts (menu open {GameStart.MenuOpen})", launched && !GameStart.MenuOpen);
        yield return new WaitForSecondsRealtime(4f);
        var ph = pc.GetComponent<PlayerHealth>(); if (ph) ph.invulnerable = true;
        foreach (var e in EnemyAI.All.ToList()) if (e) e.gameObject.SetActive(false);
        var wc = pc.GetComponent<WeaponController>(); pc.externalInput = true; if (wc) wc.externalInput = true;
        L("taken into the stage: " + MissionLoadout.Taken);
        C("taken through the set-up", MissionLoadout.Taken != null && MissionLoadout.Taken.viaSetup);
        foreach (var line in MissionLoadout.Verify()) { if (line.EndsWith("FAIL")) fails++; L(line); }
        C("rig unchanged by the set-up and the start", MissionLoadout.RigPrint(an.gameObject) == rig0);
        yield return Shot("setup_5_stage_first_person.png");

        // ---- the six, one after another, on the man in the stage ----
        if (wc) wc.SetView(false); yield return new WaitForSecondsRealtime(0.6f);
        for (int i = 0; i < CharacterRoster.Count; i++)
        {
            CharacterRoster.Select(i); SoldierUniform.DressPlayer(); yield return new WaitForSecondsRealtime(0.4f);
            string worn = SoldierUniform.Worn(an.gameObject); var c = CharacterRoster.All[i];
            bool ok = MissionLoadout.Wears(worn, CharacterRoster.UniformOf(i), CharacterRoster.SleevesOf(i)) && ViewModel.ArmsWear == worn && MissionLoadout.RigPrint(an.gameObject) == rig0;
            C($"character {i + 1} {c.callEn} (head {CharacterHeads.Worn(an.gameObject) ?? "its own"}): body {worn}, arms {ViewModel.ArmsWear}, rig unchanged {MissionLoadout.RigPrint(an.gameObject) == rig0}", ok);
        }
        // ---- nothing on his thigh and the shirt over his trousers as he moves: standing, kneeling, running, the knife drawn ----
        CharacterRoster.Select(0); SoldierUniform.DressPlayer(); if (wc) wc.SetView(false);
        var gear = pc.GetComponent<BodyGear>(); var thigh = an.GetBoneTransform(HumanBodyBones.RightUpperLeg); var knee = an.GetBoneTransform(HumanBodyBones.RightLowerLeg);
        var shin = an.GetBoneTransform(HumanBodyBones.RightFoot);
        var thighL = an.GetBoneTransform(HumanBodyBones.LeftUpperLeg); var kneeL = an.GetBoneTransform(HumanBodyBones.LeftLowerLeg); var shinL = an.GetBoneTransform(HumanBodyBones.LeftFoot);
        float waited = 0f; while (DiverIntro.AnyCine && waited < 120f) { waited += Time.unscaledDeltaTime; yield return null; }          // (the opening scene moves him itself: wait for the controls)
        C($"the opening scene handed him over after {waited:F0} s", !DiverIntro.AnyCine);
        bool ext0 = pc.externalInput; pc.externalInput = true;          // (the keyboard would take the run and the kneel back each frame)
        pc.crouch = false; pc.sprint = true; pc.moveInput = Vector2.up; yield return new WaitForSecondsRealtime(1.5f);          // a few strides clear of the rock
        int hands0 = wc ? wc.current : 0;          // (the gun he came in with - in this loadout it may be the machine gun, slot 3)
        foreach (var st in new[] { "stand", "run", "kneel", "knife" })          // (running first: the stage opens with him in the sea, where he cannot kneel)
        {
            pc.crouch = st == "kneel"; pc.sprint = st == "run"; pc.moveInput = st == "run" ? Vector2.up : Vector2.zero; if (wc) wc.SelectSlot(st == "knife" ? 2 : 0);
            yield return new WaitForSecondsRealtime(0.5f); bool ran = false; float fastest = 0f; var camRig = Object.FindFirstObjectByType<ThirdPersonCamera>();
            for (int turn = 0; turn < (st == "run" ? 4 : 1) && !(ran && turn > 0); turn++)          // (rocks and the sea wall stand round where the scene leaves him: he tries each way)
            {
                if (turn > 0 && camRig) camRig.yaw += 90f;
                for (float w = 0f, len = st == "run" ? 2.2f : 1.6f; w < len && !(ran && st == "run"); w += Time.unscaledDeltaTime) { ran |= pc.Sprinting; fastest = Mathf.Max(fastest, pc.Speed); yield return null; }
            }
            if (ran) yield return new WaitForSecondsRealtime(0.5f);          // (he may meet the sea wall before the shot: sprinting at any time in the run counts)
            // nothing on his thigh (owner, Dec 2026: the sheath and its straps are gone); the knife in his hand, or in its
            // sheath on the front of his carrier, by the pistol's holster (the owner's picture of the uniform)
            bool onThigh = false; Transform hol = null; foreach (var t in pc.GetComponentsInChildren<Transform>(true)) { onThigh |= t.name == "knife sheath" || t.name.StartsWith("sheath strap"); if (t.name == "chest holster") hol = t; }
            var kn = wc ? wc.GunFor(2) : null; var chestB = an.GetBoneTransform(HumanBodyBones.UpperChest); if (!chestB) chestB = an.GetBoneTransform(HumanBodyBones.Chest);
            float kOff = kn && chestB ? Vector3.Distance(kn.position, chestB.position) : -1f, hOff = hol && chestB ? Vector3.Distance(hol.position, chestB.position) : -1f;
            // (the Meshy hero: the holster is part of his carrier, his body's own mesh - no object to find; the knife is in the
            //  sheath BodyGear hangs on the carrier, 'chest knife sheath', and is checked to be in it)
            bool meshy = gear && gear.MeshyCarrier; Transform shK = null; if (meshy) foreach (var t in pc.GetComponentsInChildren<Transform>(true)) if (t.name == "chest knife sheath") { shK = t; break; }
            float inSheath = kn && shK ? Vector3.Distance(kn.position, shK.position) : -1f;
            bool knifeShown = kn && kn.gameObject.activeInHierarchy && (st == "knife" || (kOff > 0.08f && kOff < 0.32f)) && (meshy ? st == "knife" || (shK && inSheath < 0.2f) : hol && hol.gameObject.activeInHierarchy && hOff > 0.08f && hOff < 0.3f);
            float bendR = thigh && knee && shin ? Vector3.Angle(knee.position - thigh.position, shin.position - knee.position) : 0f;
            float bendL = thighL && kneeL && shinL ? Vector3.Angle(kneeL.position - thighL.position, shinL.position - kneeL.position) : bendR;
            // (standing: the straighter leg - on the beach rocks the foot set on a rock bends its knee 60 deg while he stands
            //  upright on the other, 13 Dec 2026; kneeling: the more bent one, the knee he kneels on)
            float bend = st == "kneel" ? Mathf.Max(bendR, bendL) : Mathf.Min(bendR, bendL);
            C($"in the stage, {st}: nothing on his thigh {!onThigh}, knife and pistol on him {knifeShown} (knife {kOff * 100:F0} cm, holster {(meshy ? "his carrier's own" : (hOff * 100).ToString("F0") + " cm")} from the chest bone{(meshy ? $", the knife {inSheath * 100:F0} cm from its sheath's middle" : "")}), knee bent {bend:F0} deg (right {bendR:F0}, left {bendL:F0}; slot {(wc ? wc.current : -1)}, crouched {pc.crouch}, sprinting {pc.Sprinting}, sprinted in it {ran}, fastest {fastest:F1} m/s, stamina {pc.Stamina:F2}, swimming {pc.Swimming})", !onThigh && knifeShown && (st != "kneel" || (pc.crouch && bend > 45f)) && (st != "stand" || (!pc.crouch && bend < 30f)) && (st != "run" || ran));
            yield return Shot($"setup_6_stage_{st}.png");
            if (st == "stand" && meshy && shK && Camera.main)
            {
                // the knife in its sheath on his carrier, close, from in front (the rig set aside for the one picture: it would
                // pull the camera back behind him; his body drawn as in third person)
                var camT = Camera.main.transform; var rigT = Camera.main.GetComponentInParent<ThirdPersonCamera>() ?? Object.FindFirstObjectByType<ThirdPersonCamera>();
                var keepP = camT.position; var keepR = camT.rotation; bool rigOn = rigT && rigT.enabled; if (rigT) rigT.enabled = false;
                foreach (var r in pc.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                bool vmWas = wc && wc.View && wc.View.visible; if (wc && wc.View) wc.View.visible = false;
                // (for this picture only: the gun hung on its sling and his hands down at his sides, as the opening scene does it -
                //  at the ready the machine gun and his arm stand in front of the sheath)
                bool hangWas = gear && gear.hang; if (gear) gear.hang = true; var hipsB = an.GetBoneTransform(HumanBodyBones.Hips);
                PlayerBodyPose.ScriptW = 1f; for (int f = 0; f < 20; f++) { var hp = hipsB ? hipsB.position : an.transform.position + Vector3.up; PlayerBodyPose.ScriptL = hp - an.transform.right * 0.24f - Vector3.up * 0.12f + an.transform.forward * 0.04f; PlayerBodyPose.ScriptR = hp + an.transform.right * 0.24f - Vector3.up * 0.12f + an.transform.forward * 0.04f; yield return null; }
                var face = an.transform.forward; var side = (shK.position - an.transform.position); side -= Vector3.Dot(side, Vector3.up) * Vector3.up; float sgn = Vector3.Dot(side, an.transform.right) >= 0 ? 1f : -1f;          // (from the side the sheath is on: the gun at the ready covers the middle of his chest)
                camT.position = shK.position + face * 0.55f + an.transform.right * (0.30f * sgn) + Vector3.up * 0.05f; camT.LookAt(shK.position + Vector3.up * 0.03f);
                yield return null; yield return Shot("setup_6_stage_knife_close.png");
                camT.position = shK.position + face * 1.5f + an.transform.right * (0.55f * sgn) + Vector3.up * 0.05f; camT.LookAt(shK.position - Vector3.up * 0.25f);
                yield return null; yield return Shot("setup_6_stage_knife_body.png");
                PlayerBodyPose.ScriptW = 0f; if (gear) gear.hang = hangWas;
                if (wc && wc.View) wc.View.visible = vmWas; if (rigT) rigT.enabled = rigOn; camT.SetPositionAndRotation(keepP, keepR);
            }
            if (st != "knife") C($"in the stage, {st}: the rifle clear of his trunk by {(PlayerBodyPose.GunTorsoClear < 8f ? (PlayerBodyPose.GunTorsoClear * 100f).ToString("F1") + " cm" : "- (this gun is not shouldered by the pose: not measured)")} at least (pushed out on {PlayerBodyPose.GunTorsoPushes} frames)", PlayerBodyPose.GunTorsoClear > -0.03f);
            PlayerBodyPose.GunTorsoClear = 9f; PlayerBodyPose.GunTorsoPushes = 0;
        }
        pc.externalInput = ext0; pc.crouch = false; pc.sprint = false; pc.moveInput = Vector2.zero; if (wc) wc.SelectSlot(0); yield return new WaitForSecondsRealtime(0.6f);
        // his hands on the rifle in his own eyes, at the ready and on the sights (Dec 2026: the shot above is taken while the
        // opening scene still has him in the sea - these come after it has handed him over)
        if (wc)
        {
            bool wExt = wc.externalInput; wc.externalInput = true; wc.SetView(true); wc.aimHeld = false; wc.switchTo = hands0;
            for (float w = 0f; w < 4f && wc.current != hands0; w += Time.unscaledDeltaTime) { if (wc.switchTo < 0 && wc.current != hands0) wc.switchTo = hands0; yield return null; }          // (the knife is put away and the rifle brought up: SelectSlot alone was undone by the switch in progress)
            C($"first person: his gun in his hands (slot {wc.current}, came in with {hands0})", wc.current == hands0 && hands0 != 2);
            yield return new WaitForSecondsRealtime(3.2f);          // (past the calm low-ready's 2.5 s)
            yield return Shot("setup_7_fp_ready.png");
            L($"first person: the arms' materials: {(wc.View ? wc.View.ArmMatInfo : "no view")}");
            { var cp = Camera.main ? Camera.main.transform.position : Vector3.zero; var near = new System.Text.StringBuilder();
              foreach (var rr in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None)) if (rr.enabled && rr.gameObject.activeInHierarchy && rr.bounds.SqrDistance(cp) < 0.6f * 0.6f) near.Append($"{rr.name} (layer {rr.gameObject.layer}, {(rr.sharedMaterial ? rr.sharedMaterial.name : "-")}); ");
              L($"first person: what is drawn within 0.6 m of the eye: {near}"); }
            C($"first person: the arms' light ({(wc.View ? wc.View.ArmLightInfo : "no view")})", wc.View && wc.View.ArmLightInfo.Contains("fill"));
            wc.aimHeld = true; yield return new WaitForSecondsRealtime(1.0f);
            C($"first person on the sights: aiming {wc.Aiming}", wc.Aiming);
            yield return Shot("setup_7_fp_aim.png");
            wc.aimHeld = false; wc.SetView(false); wc.externalInput = wExt; yield return new WaitForSecondsRealtime(0.4f);
        }
        // a uniform put on a man is kept for him
        CharacterRoster.Select(4); CharacterRoster.Wear(SoldierUniform.Woodland, 1); CharacterRoster.Select(0); CharacterRoster.Select(4);
        C($"a uniform put on a character is kept for him (uniform {HeroRoster.Uniform}, sleeves {HeroRoster.Sleeves})", HeroRoster.Uniform == SoldierUniform.Woodland && HeroRoster.Sleeves == 1);

        // ---- the cost ----
        CharacterRoster.Select(2); SoldierUniform.DressPlayer(); if (wc) wc.SetView(true); yield return new WaitForSecondsRealtime(1f);
        float sum = 0, worst = 0; int n = 0;
        for (int f = 0; f < 240; f++) { yield return null; float dt = Time.unscaledDeltaTime * 1000f; sum += dt; worst = Mathf.Max(worst, dt); n++; }
        L($"frame time in the stage, first person: mean {sum / n:F2} ms, worst {worst:F1} ms over {n} frames (the display's refresh holds it near 16.7)");
        Finish();
    }

    void Finish()
    {
        L($"checks failed {fails} - {(fails == 0 ? "PASS" : "FAIL")}");
        L($"exceptions {exceptions} - {(exceptions == 0 ? "PASS" : "FAIL")}");
        L("done"); log.Close(); Application.Quit();
    }
}
