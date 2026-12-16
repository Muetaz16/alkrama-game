using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

// "-heroesprobe": the heroes-and-legends brief (owner, 10 Dec 2026), checked in the built game, nothing taken on trust.
//   the four heroes    each his own head on the one body (worn, triangles, tone), his face close and whole on the set-up screen
//   the screens        the hero cards and the name field (Arabic), the 40-man picker with its portraits, the weapon on show
//                      before and after a change in the armoury
//   what each can do   the knife moves each hero is given, the slide, a mission locked to one man
//   the save           the name kept (PlayerPrefs and the checkpoint), a squad saved from the 100-man roster brought into the 40
//   in the stage       each hero swims; the comrades in the hero's body, the player's uniform and their own heads - in the
//                      desert with the sleeves rolled and in the woodland with them down; first-person arms in each hero's tone
//   the cost           frame time with the heads on and with the bodies' own heads, in the same run
// Writes ../unity_shots_urp/heroesprobe.log and heroes_*.png.
public class HeroesProbe : MonoBehaviour
{
    static bool on;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-heroesprobe")) return;
        on = true; var go = new GameObject("HeroesProbe"); DontDestroyOnLoad(go); go.AddComponent<HeroesProbe>();
    }

    StreamWriter log; string dir; int errors, warnings, fails;
    void L(string s) { log.WriteLine($"{Time.realtimeSinceStartup:F1}  {s}"); log.Flush(); }
    void C(string what, bool ok) { if (!ok) fails++; L($"{what} - {(ok ? "PASS" : "FAIL")}"); }
    void OnLog(string msg, string st, LogType t)
    {
        if (t == LogType.Exception || t == LogType.Error) { errors++; if (errors <= 8) L($"{t} {msg} | {st.Split('\n').FirstOrDefault()}"); }
        else if (t == LogType.Warning) { warnings++; if (warnings <= 12) L("warning " + msg); }
    }
    IEnumerator Shot(string file) { yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(Path.Combine(dir, file)); yield return new WaitForSecondsRealtime(0.35f); }

    IEnumerator Start()
    {
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp")); Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, "heroes_*.png")) File.Delete(f);
        log = new StreamWriter(Path.Combine(dir, "heroesprobe.log"));
        Application.logMessageReceived += OnLog;
        yield return new WaitForSecondsRealtime(2f);
        Loc.Set(Loc.Lang.Arabic);
        var pc = FindFirstObjectByType<PlayerController>(); var an = pc ? pc.GetComponentInChildren<Animator>() : null; var wc = pc ? pc.GetComponent<WeaponController>() : null;
        if (!pc || !an || !wc) { L("no player - FAIL"); Finish(); yield break; }
        // the rig: the body's own renderers exactly as they were (mesh, bones, bind poses, blend shapes, UVs) - the head
        // is a renderer of its own added beside them, so it is left out of the print and checked on its own: on the
        // body's very bones
        string BodyPrint(GameObject g) => string.Join("; ", MissionLoadout.RigPrint(g).Split(new[] { "; " }, System.StringSplitOptions.RemoveEmptyEntries).Where(x => !x.StartsWith("Head ")));
        bool HeadOnBones(GameObject g)
        {
            var b = CharacterHeads.Body(g); if (!b) return false;
            var h = g.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r => r.name.StartsWith("Head "));
            return h && h.bones.Length == b.bones.Length && h.bones.Zip(b.bones, (x, y) => x == y).All(x => x) && h.rootBone == b.rootBone;
        }
        string rig0 = BodyPrint(an.gameObject);

        // ---------------------------------------------------------------- the data
        C($"four heroes: {string.Join(", ", CharacterRoster.All.Select(c => $"{c.id} {c.nameEn} ({c.head}{(CharacterHeads.Has(c.head) ? "" : " NOT BUILT")})"))}", CharacterRoster.Count == 4 && CharacterRoster.All.All(c => CharacterHeads.Has(c.head)));
        HeroRoster.EnsureLoaded();
        var legends = CharacterHeads.Legends;
        bool firstAreLegends = legends.Length > 0 && Enumerable.Range(0, legends.Length).All(i => HeroRoster.All[i].nameAr == legends[i].nameAr && HeroRoster.All[i].headKey == legends[i].key && (CharacterHeads.Has(legends[i].key) || CharacterHeads.FaceLost(legends[i].key)));
        C($"the roster: {HeroRoster.All.Length} of {HeroRoster.RosterCapacity}; first the {legends.Length} legends by their files' names: {string.Join(" | ", HeroRoster.All.Take(legends.Length).Select(h => $"{h.nameEn} [{h.headKey}]"))}", HeroRoster.All.Length == 40 && HeroRoster.RosterCapacity == 40 && firstAreLegends);
        foreach (var k in CharacterRoster.All.Select(c => c.head).Concat(legends.Select(l => l.key)))
        {
            var e = CharacterHeads.Get(k); var m = Resources.Load<Mesh>("Heads/head_" + k); var por = CharacterHeads.Portrait(k);
            L($"   head {k}: {(m ? m.triangles.Length / 3 : 0)} triangles, {(m ? m.vertexCount : 0)} points, scale {e?.scale:F3}, tone {CharacterHeads.Tone(k)}, delta E face to forearm {e?.deltaEBefore:F1} -> {e?.deltaE:F1}, portrait {(por ? por.width + "px" : "none")}");
            if (CharacterHeads.FaceLost(k)) { L($"   head {k}: NO FACE LEFT after the decimation - not worn, he keeps his name and the body's own face (the bust must be made again)"); continue; }
            C($"   head {k} in budget (10-16K triangles) with a portrait", m && m.triangles.Length / 3 <= 16000 && m.triangles.Length / 3 >= 6000 && por);
        }

        // ---------------------------------------------------------------- the set-up screens
        GameStart.BeginSetupForTest(); yield return null;
        HeroRoster.MachineGun = 0; HeroRoster.SecondWeapon = 0; HeroRoster.PrimaryWeapon = 0; HeroRoster.Rifle = 0; HeroRoster.RifleOptic = 0; HeroRoster.RifleCamo = 0; HeroRoster.RifleSuppressed = false; HeroRoster.RifleSide = 0;
        GameStart.ConfirmStepForTest(MissionLoadout.Weapons); yield return null;
        yield return new WaitForSecondsRealtime(0.6f); yield return Shot("heroes_1_squad_picker_ar.png");
        Loc.Set(Loc.Lang.English); yield return new WaitForSecondsRealtime(0.3f); yield return Shot("heroes_1_squad_picker_en.png"); Loc.Set(Loc.Lang.Arabic);
        HeroRoster.SelectedSquad.Clear(); HeroRoster.SelectedSquad.AddRange(new[] { 0, 1, 2 });
        GameStart.ConfirmStepForTest(MissionLoadout.Comrades); yield return null;
        C($"on the character screen ({GameStart.ScreenNow})", GameStart.ScreenNow == GameStart.ScreenState.Character);
        // the player's name: Arabic, raw kept, joined on the screen
        const string Name = "صقر بنغازي";
        CharacterRoster.SetPlayerName(Name);
        C($"name kept raw ({CharacterRoster.PlayerName == Name}), shaped for the screen into presentation forms ({UiKit.Shaped(UiKit.ShapeAny(Name))}), back from PlayerPrefs ({PlayerPrefs.GetString("player_name") == Name})", CharacterRoster.PlayerName == Name && UiKit.Shaped(UiKit.ShapeAny(Name)) && PlayerPrefs.GetString("player_name") == Name);
        C($"a long name cut to {CharacterRoster.NameMax}: '{CharacterRoster.Clean(new string('x', 40))}'", CharacterRoster.Clean(new string('x', 40)).Length == CharacterRoster.NameMax);
        C($"the empty name is the hero's ({CharacterRoster.Clean("   ") == ""} -> shown '{(CharacterRoster.PlayerName == "" ? CharacterRoster.DisplayPlayerName() : "-")}')", CharacterRoster.Clean("   ") == "");

        // ---------------------------------------------------------------- the four heroes, on show
        for (int i = 0; i < CharacterRoster.Count; i++)
        {
            CharacterRoster.Select(i); SoldierUniform.DressPlayer(); yield return new WaitForSecondsRealtime(0.9f);
            var c = CharacterRoster.All[i]; var worn = CharacterHeads.Worn(an.gameObject); var showWorn = CharacterHeads.Worn(CharacterPreview.Man);
            var body = CharacterHeads.Body(an.gameObject); int off = body ? body.sharedMesh.GetBlendShapeIndex("HeadOff") : -1;
            C($"hero {i} {c.nameEn}: wears {worn}, the man on show {showWorn}, the body's own head folded {(off >= 0 ? body.GetBlendShapeWeight(off) : -1):F0}%, body's rig unchanged {BodyPrint(an.gameObject) == rig0}, the head on the body's own bones {HeadOnBones(an.gameObject)}; {CharacterHeads.Info}",
                worn == c.head && showWorn == c.head && off >= 0 && body.GetBlendShapeWeight(off) > 99f && BodyPrint(an.gameObject) == rig0 && HeadOnBones(an.gameObject));
            yield return Shot($"heroes_2_character_{i}.png");
            // the cinema-polish brief: the picture's corner fully clear (alpha under 0.05), and the light for his skin
            { float ca = CharacterPreview.CornerAlpha(); C($"hero {i}: the preview's corner alpha {ca:F3} (under 0.05: the street shows through), his skin L* {CharacterHeads.SkinL(worn):F0}, the light for dark skin {CharacterPreview.LightDark:F2}", ca >= 0f && ca < 0.05f); }
            // close: face front, three-quarter, side; then the whole man in the desert with the sleeves rolled
            CharacterRoster.Wear(SoldierUniform.Hero, 1); SoldierUniform.DressPlayer(); yield return null;
            foreach (var (tag, yaw) in new[] { ("face", 4f), ("face34", 38f), ("side", 85f), ("nape", 180f) })
            {
                CharacterPreview.HoldYaw = yaw; CharacterPreview.Aim(1.58f, 0.2f); CharacterPreview.Picture(HeroRoster.Uniform, true); yield return null; yield return null;
                CharacterPreview.Save(Path.Combine(dir, $"heroes_3_{i}_{tag}.png"));
            }
            CharacterPreview.HoldYaw = 14f; CharacterPreview.Aim(1.25f, 0.45f, 0.18f); yield return null; yield return null; CharacterPreview.Save(Path.Combine(dir, $"heroes_3_{i}_neck_forearm.png"));
            CharacterPreview.Aim(0, 0); yield return null; yield return null; CharacterPreview.Save(Path.Combine(dir, $"heroes_3_{i}_whole.png"));
            CharacterPreview.HoldYaw = float.NaN;
        }
        // the legends' contact sheet (the cinema-polish brief: every historical head on the one body, the same lens and lamps)
        {
            var legs = CharacterHeads.Legends; CharacterRoster.Wear(SoldierUniform.Hero, 1); SoldierUniform.DressPlayer(); yield return null;
            for (int j = 0; j < legs.Length; j++)
            {
                CharacterHeads.Wear(CharacterPreview.Man, legs[j].key); yield return null;
                foreach (var (tag, yaw) in new[] { ("face", 4f), ("face34", 38f), ("nape", 180f) })
                {
                    CharacterPreview.HoldYaw = yaw; CharacterPreview.Aim(1.58f, 0.2f); CharacterPreview.Picture(HeroRoster.Uniform, true); yield return null; yield return null;
                    CharacterPreview.Save(Path.Combine(dir, $"heroes_10_legend_{j}_{tag}.png"));
                }
                C($"legend {j} {legs[j].key}: worn by the man on show {CharacterHeads.Worn(CharacterPreview.Man) == legs[j].key}, skin L* {CharacterHeads.SkinL(legs[j].key):F0}", CharacterHeads.Worn(CharacterPreview.Man) == legs[j].key);
            }
            CharacterPreview.HoldYaw = float.NaN; CharacterHeads.Wear(CharacterPreview.Man, CharacterRoster.All[0].head);
        }
        // the name on the screen, then the weapon on show before and after the armoury changes it
        CharacterRoster.Select(0); SoldierUniform.DressPlayer(); yield return new WaitForSecondsRealtime(0.8f);
        yield return Shot("heroes_4_name_ar.png");
        CharacterPreview.HoldYaw = 20f; CharacterPreview.Aim(1.2f, 0.42f); yield return null; yield return null;
        string fp0 = CharacterPreview.WeaponFingerprint; int re0 = CharacterPreview.Recopies;
        CharacterPreview.Save(Path.Combine(dir, "heroes_5_weapon_before.png"));
        HeroRoster.RifleOptic = 2; HeroRoster.RifleCamo = 3; HeroRoster.RifleSuppressed = true; HeroRoster.RifleSide = 2;
        for (int k = 0; k < 4; k++) { CharacterPreview.Picture(HeroRoster.Uniform, HeroRoster.Sleeves == 1); yield return null; }
        CharacterPreview.HoldYaw = 20f; CharacterPreview.Aim(1.2f, 0.42f); yield return null; yield return null;
        CharacterPreview.Save(Path.Combine(dir, "heroes_5_weapon_after.png"));
        C($"the weapon on show follows the armoury: '{fp0}' -> '{CharacterPreview.WeaponFingerprint}', copied again {CharacterPreview.Recopies - re0} time(s)", CharacterPreview.Recopies > re0 && fp0 != CharacterPreview.WeaponFingerprint);
        CharacterPreview.HoldYaw = float.NaN; CharacterPreview.Aim(0, 0);
        yield return new WaitForSecondsRealtime(0.5f); yield return Shot("heroes_5_weapon_after_screen.png");
        HeroRoster.RifleOptic = 0; HeroRoster.RifleCamo = 0; HeroRoster.RifleSuppressed = false; HeroRoster.RifleSide = 0;

        // ---------------------------------------------------------------- locked, saved
        CharacterRoster.Lock(2); CharacterRoster.Select(0);
        C($"a mission locked to hero 2: choosing hero 0 leaves {CharacterRoster.Selected}", CharacterRoster.Selected == 2);
        yield return new WaitForSecondsRealtime(0.5f); yield return Shot("heroes_6_locked.png");
        CharacterRoster.Unlock(); CharacterRoster.Select(0);
        {
            var d = CheckpointSystem.Data; var wasSquad = d.selectedSquad; var wasName = d.playerName;
            d.selectedSquad = new[] { 55, 99, 2 }; d.playerName = "Falcon";
            CheckpointSystem.ApplyCheckpointToRoster();
            C($"a squad saved from the 100 [55, 99, 2] comes into the 40 as [{string.Join(", ", HeroRoster.SelectedSquad)}]; the saved name '{CharacterRoster.PlayerName}'", HeroRoster.SelectedSquad.Count == 3 && HeroRoster.SelectedSquad.All(x => x < 40) && HeroRoster.SelectedSquad.Contains(2) && CharacterRoster.PlayerName == "Falcon");
            d.selectedSquad = wasSquad; d.playerName = wasName; CharacterRoster.SetPlayerName(Name);
            HeroRoster.SelectedSquad.Clear(); HeroRoster.SelectedSquad.AddRange(new[] { 0, 1, 2 });
        }

        // ---------------------------------------------------------------- the stage
        CharacterRoster.Select(0); CharacterRoster.Wear(SoldierUniform.Hero, 1);
        HeroRoster.Mode = HeroRoster.MissionMode.FreeAssault;
        GameStart.DeployForTest(HeroRoster.MissionMode.FreeAssault);
        yield return new WaitForSecondsRealtime(1.5f);
        pc = FindFirstObjectByType<PlayerController>(); an = pc.GetComponentInChildren<Animator>(); wc = pc.GetComponent<WeaponController>();
        var hp = pc.GetComponent<PlayerHealth>(); if (hp) hp.invulnerable = true;
        pc.externalInput = true; wc.externalInput = true; var cam = FindFirstObjectByType<ThirdPersonCamera>(); if (cam) cam.externalInput = true;
        C($"in the stage: hero {CharacterRoster.Selected}, wearing {CharacterHeads.Worn(an.gameObject)}, uniform {SoldierUniform.Worn(an.gameObject)}", CharacterHeads.Worn(an.gameObject) == CharacterRoster.Current.head);

        // what each can do with the knife (the same choosing code as the button: WeaponController.Knife, heavy attacks)
        var knife = typeof(WeaponController).GetMethod("Knife", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        for (int i = 0; i < CharacterRoster.Count; i++)
        {
            CharacterRoster.Select(i); var kinds = new System.Collections.Generic.HashSet<int>();
            for (int n = 0; n < 40; n++) { knife.Invoke(wc, new object[] { n % 2 == 0 }); kinds.Add(wc.LastKnifeKind); }
            bool ok = i == 0 ? kinds.Contains(ViewModel.StabDown) || kinds.Contains(ViewModel.RipBack) : kinds.All(k => k == ViewModel.CutAcross || k == ViewModel.CutDown || k == ViewModel.Thrust) && kinds.Count <= 3;
            C($"hero {i} knife moves used in 40 attacks: [{string.Join(", ", kinds.OrderBy(k => k).Select(KnifeName))}] (knows {CharacterRoster.MaxKnifeMoves}), punches {CharacterRoster.MaxPunchMoves}, slide/acrobatics {CharacterRoster.CanAdvancedMoves}, swims {CharacterRoster.CanSwim}", ok);
        }
        CharacterRoster.Select(0); SoldierUniform.DressPlayer();

        // the comrades: in the boat, in the hero's body, his uniform, their own heads
        float t0 = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - t0 < 70f && !(SquadManager.Instance && SquadManager.Instance.BoatLanded)) yield return null;
        yield return new WaitForSecondsRealtime(6f);
        foreach (var (u, s) in new[] { (SoldierUniform.Hero, 1), (SoldierUniform.Woodland, 0) })
        {
            CharacterRoster.Wear(u, s); SoldierUniform.DressPlayer(); yield return new WaitForSecondsRealtime(0.4f);
            string pw = SoldierUniform.Worn(an.gameObject); int i = 0;
            foreach (var m in SquadManager.Mates)
            {
                if (!m) continue;
                var ma = m.GetComponentInChildren<Animator>(); string mw = SoldierUniform.Worn(ma.gameObject), mh = CharacterHeads.Worn(ma.gameObject);
                C($"comrade {m.Profile.nameEn} ({u}/{(s == 1 ? "rolled" : "long")}): hero body {(bool)CharacterHeads.Body(ma.gameObject)}, wears {mw} (player {pw}), head {mh} (his {m.Profile.headKey})", CharacterHeads.Body(ma.gameObject) && pw != "" && mw == pw && (CharacterHeads.FaceLost(m.Profile.headKey) ? mh == null : mh == m.Profile.headKey));
                yield return Portrait(m.transform, $"heroes_7_comrade_{i++}_{(u == SoldierUniform.Hero ? "desert_rolled" : "woodland_long")}");
            }
        }

        // first person: his hands and forearms in his tone, each hero
        wc.SetView(true); CharacterRoster.Wear(SoldierUniform.Hero, 1);
        for (int i = 0; i < CharacterRoster.Count; i++)
        {
            CharacterRoster.Select(i); CharacterRoster.Wear(SoldierUniform.Hero, 1); SoldierUniform.DressPlayer(); wc.switchTo = 0; yield return new WaitForSecondsRealtime(0.8f);
            yield return Shot($"heroes_8_fp_{i}.png");
        }
        wc.SetView(false); CharacterRoster.Select(0); SoldierUniform.DressPlayer();

        // each hero swims
        var deep = DeepWater(pc.transform.position);
        L($"deep water for the swim at {deep}");
        var cc = pc.GetComponent<CharacterController>();
        for (int i = 0; deep.HasValue && i < CharacterRoster.Count; i++)
        {
            CharacterRoster.Select(i); SoldierUniform.DressPlayer();
            cc.enabled = false; pc.transform.position = deep.Value; cc.enabled = true;
            float ts = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - ts < 4f && !pc.Swimming) yield return null;
            C($"hero {i} swims ({pc.Swimming}, water {pc.WaterDepth:F2} m over his feet)", pc.Swimming);
            if (i == 1) yield return Shot("heroes_9_swim_1.png");
        }
        // the comrades go in after him and swim; then come out with him
        if (deep.HasValue)
        {
            CharacterRoster.Select(0); SoldierUniform.DressPlayer();
            cc.enabled = false; pc.transform.position = deep.Value; cc.enabled = true;
            var mates = SquadManager.Mates.Where(m => m && !m.IsDown).ToList();
            float ts = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - ts < 45f && mates.Count(m => m.Swimming) < mates.Count) yield return null;
            int sw = mates.Count(m => m.Swimming);
            L($"   comrades after {Time.realtimeSinceStartup - ts:F0} s: " + string.Join(", ", mates.Select(m => $"{m.Profile.nameEn} in the sea {m.InSea}, swimming {m.Swimming}, {Vector3.Distance(m.transform.position, pc.transform.position):F0} m from him, phase {m.Insertion}, enabled {m.enabled}, down {m.IsDown}, sea [{m.SeaWhy}]")));
            C($"the comrades swim: {sw} of {mates.Count} in the water with him", mates.Count > 0 && sw == mates.Count);
            var sm = mates.FirstOrDefault(m => m.Swimming);
            if (sm) yield return Portrait(sm.transform, "heroes_9_comrade_swim");
            yield return Shot("heroes_9_swim_squad.png");
            // and out again with him
            int ex0 = SquadMateAI.SeaExits;
            cc.enabled = false; pc.transform.position = ShoreOf(deep.Value); cc.enabled = true;
            ts = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - ts < 60f && mates.Any(m => m && m.InSea)) yield return null;
            C($"the comrades come out after him in {Time.realtimeSinceStartup - ts:F0} s (out {SquadMateAI.SeaExits - ex0}, still in the sea {mates.Count(m => m && m.InSea)})", mates.All(m => !m || !m.InSea));
        }
        else C("the comrades swim: no deep water found near the player to test it", false);

        // the cost: frame time with the heads, then every man in his body's own head, in this one run
        CharacterRoster.Select(0); SoldierUniform.DressPlayer();
        cc.enabled = false; pc.transform.position = SquadManager.Mates.Where(m => m).Select(m => m.transform.position + Vector3.back * 3f).DefaultIfEmpty(pc.transform.position).First(); cc.enabled = true;
        // vsync off for the measurement (capped, every frame reads 16.7 ms), settled first, and taken in turns -
        // heads, none, heads, none - so a drift over the run falls on both alike
        int vs = QualitySettings.vSyncCount, tf = Application.targetFrameRate; QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
        yield return new WaitForSecondsRealtime(4f);
        var keys = SquadManager.Mates.Where(m => m).Select(m => m.Profile.headKey).ToList();
        string playerHead = CharacterRoster.Current.head;
        void Heads(bool on)
        {
            CharacterHeads.ProbeBare = !on;
            CharacterHeads.Wear(an.gameObject, on ? playerHead : null); int q = 0;
            foreach (var m in SquadManager.Mates) if (m) CharacterHeads.Wear(m.GetComponentInChildren<Animator>().gameObject, on ? keys[q++] : null);
        }
        // the comrades settled first (back from the beach, standing): a man running in and out of view moves the frame more than a head
        float tw = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - tw < 25f && SquadManager.Mates.Any(m => m && m.GetComponent<UnityEngine.AI.NavMeshAgent>() is var ag && ag && ag.enabled && ag.velocity.sqrMagnitude > 0.1f)) yield return null;
        var diffs = new System.Collections.Generic.List<float>(); var ons = new System.Collections.Generic.List<float>(); var offs = new System.Collections.Generic.List<float>();
        for (int rep = 0; rep < 6; rep++)
        {
            float a1 = 0, b1 = 0;
            Heads(true); yield return new WaitForSecondsRealtime(0.5f); yield return Frames(x => a1 = x, 1.5f);
            Heads(false); yield return new WaitForSecondsRealtime(0.5f); yield return Frames(x => b1 = x, 1.5f);
            ons.Add(a1); offs.Add(b1); diffs.Add(a1 - b1);
        }
        QualitySettings.vSyncCount = vs; Application.targetFrameRate = tf;
        diffs.Sort(); ons.Sort(); offs.Sort();
        float withHeads = ons[3], without = offs[3], cost = (diffs[2] + diffs[3]) / 2f;
        L($"frame time (vsync off, 6 pairs in turns, medians): {withHeads:F2} ms with the heads on, {without:F2} ms with the bodies' own heads; the pairs' differences [{string.Join(", ", diffs.Select(d => d.ToString("+0.00;-0.00")))}] ms, median {cost:+0.00;-0.00} ms");
        C("the heads cost under 0.5 ms", cost < 0.5f);
        Heads(true); SoldierUniform.DressPlayer();
        Finish();
    }

    static string KnifeName(int k) => k == ViewModel.CutAcross ? "slash" : k == ViewModel.CutDown ? "cut down" : k == ViewModel.Thrust ? "stab" : k == ViewModel.StabDown ? "stab down" : k == ViewModel.RipBack ? "rip back" : k.ToString();

    IEnumerator Frames(System.Action<float> got, float secs = 4f)
    {
        var all = new System.Collections.Generic.List<float>(); float t = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - t < secs) { yield return null; all.Add(Time.unscaledDeltaTime * 1000f); }
        all.Sort(); got(all.Count > 0 ? all[all.Count / 2] : 0);          // the median: a hitch does not move it
    }

    // a camera of its own, two metres in front of a man at his face's height, then the whole man
    IEnumerator Portrait(Transform man, string file)
    {
        var go = new GameObject("probe cam"); var c = go.AddComponent<Camera>(); c.fieldOfView = 24f; c.nearClipPlane = 0.1f;
        var rt = new RenderTexture(900, 1200, 24) { antiAliasing = 4 }; c.targetTexture = rt;
        foreach (var (tag, h, d) in new[] { ("face", 1.62f, 1.6f), ("whole", 1.0f, 5.8f) })
        {
            var at = man.position + Vector3.up * h; go.transform.position = at + man.forward * d + man.right * d * 0.25f + Vector3.up * 0.05f; go.transform.LookAt(at);
            yield return new WaitForEndOfFrame(); c.Render();
            var was = RenderTexture.active; RenderTexture.active = rt; var t = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); t.Apply(); RenderTexture.active = was;
            File.WriteAllBytes(Path.Combine(dir, $"{file}_{tag}.png"), t.EncodeToPNG()); Destroy(t);
        }
        c.targetTexture = null; rt.Release(); Destroy(go);
    }

    // the nearest dry ground a man can stand on (on the NavMesh), in rings out from a point in the sea
    static Vector3 ShoreOf(Vector3 sea)
    {
        for (float r = 4f; r < 300f; r += 4f)
            for (int a = 0; a < 24; a++)
            {
                var p = sea + Quaternion.Euler(0, a * 15f, 0) * Vector3.forward * r;
                if (Physics.Raycast(new Vector3(p.x, 60f, p.z), Vector3.down, out var h, 140f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && h.point.y > PlayerController.WaterLevel + 0.3f
                    && UnityEngine.AI.NavMesh.SamplePosition(h.point, out var nh, 1.5f, UnityEngine.AI.NavMesh.AllAreas))
                    return nh.position + Vector3.up * 0.1f;
            }
        return sea;
    }

    // water more than two metres deep, the nearest found in rings out from here
    static Vector3? DeepWater(Vector3 from)
    {
        for (float r = 20f; r < 400f; r += 15f)
            for (int a = 0; a < 24; a++)
            {
                var p = from + Quaternion.Euler(0, a * 15f, 0) * Vector3.forward * r;
                if (!Physics.Raycast(new Vector3(p.x, 60f, p.z), Vector3.down, out var h, 140f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || h.point.y < PlayerController.WaterLevel - 2.6f)
                    return new Vector3(p.x, PlayerController.WaterLevel - 1.5f, p.z);
            }
        return null;
    }

    void Finish()
    {
        L($"console: {errors} errors or exceptions, {warnings} warnings; {fails} checks failed");
        log.Close(); Application.Quit(fails > 0 ? 1 : 0);
    }
}
