using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

// The owner's support of the commandos in the middle of the battle, in the order the owner set it:
//  1. BTR      when the fighting in the open grows heavy (Al-Sabri), a BTR-90 drives up behind the squad, stops in
//              the open, drops its ten men by the side doors and fights: the 30 mm 2A42 in slow, spaced bursts at the
//              enemy and at the big facades they fire from, the coaxial PKT at those close in. Its men are regulars -
//              weaker than the commandos - most of them fall; those who live fight on to the end of the stage, a
//              wide fan of fire round the squad that helps it forward.
//  2. BTR LOST the enemy brings it down with rockets; most of its men are martyred round it.
//  3. Mi-24    soon after, the helicopter comes in from the sea (a shot of it passing low over the wreck): two S-8
//              rockets into the thickest of the enemy, then the nose gun, then it circles, fires again and leaves.
//  4. MiG-23   later, when the commandos are halfway to the lighthouse and the enemy closes round them: the pilots
//              on the radio (Brig. Gen. pilot Idris al-Obaidi, Brig. Gen. pilot Jamal bin Amer, and at times Maj.
//              Gen. pilot Mohammed al-Manfour); the men on the ground raise their rifles to the jets as they pass
//              low; then the lead comes down out of the sky through the sound barrier (the vapour cone, the double
//              crack) onto the enemy's rear - his ammunition, his supplies, his operations room, his sniper posts and
//              his armour - huge blasts, the ground shaking, while the infantry fight goes on.
//  5. LULL     after the strikes the battle dies down: the enemy's fire comes in short, spaced bursts (Lull).
// Sounds are generated (SupportAudio): the 2A42's heavy spaced thuds, the BTR's diesel, the Hind's rotor and
// turbines and its gun, the S-8's launch, the MiG's roar and the sonic boom.
public class BattleSupport : MonoBehaviour
{
    public enum Phase { Waiting, BtrComing, BtrFighting, BtrLost, Heli, Between, Jets, Lull }
    public static BattleSupport Instance { get; private set; }
    public static Phase Now { get; private set; } = Phase.Waiting;
    /// <summary>0..1: how far the enemy's fire, the far-off battle and his reinforcements have died down after the strikes.</summary>
    public static float Lull;
    public static bool ProbeFast;                       // the support probe: the same, quicker
    public static bool ProbeManoeuvre;                  // ... with the BTR's fight long enough to see it change position
    public static int BtrRounds, BtrFacadeRounds, BtrKills, CoaxRounds, TroopsOut, TroopsLost, HeliRockets, HeliRounds, HeliKills, JetPasses, BombsDropped, StrikeKills, Salutes, Booms, TargetsHit;
    public static int TroopsInFiles; public static float BtrAdvanceM, BtrLeeShare = -1, BtrFiredBeforeOut; public static bool BtrEntryShot;
    public static float BtrAt = -1, BtrStoppedAt = -1, BtrLostAt = -1, HeliAt = -1, JetsAt = -1, LullAt = -1;
    public static string Log = "", Pilots = "";
    public static Vector3 LastStrike;
    public static readonly List<Vector3> StrikePoints = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Instance = null; Now = Phase.Waiting; Lull = 0; ProbeFast = ProbeManoeuvre = false; Log = Pilots = ""; StrikePoints.Clear();
        BtrRounds = BtrFacadeRounds = BtrKills = CoaxRounds = TroopsOut = TroopsLost = HeliRockets = HeliRounds = HeliKills = JetPasses = BombsDropped = StrikeKills = Salutes = Booms = TargetsHit = 0;
        BtrAt = BtrStoppedAt = BtrLostAt = HeliAt = JetsAt = LullAt = -1;
        TroopsInFiles = 0; BtrAdvanceM = 0; BtrLeeShare = -1; BtrFiredBeforeOut = 0; BtrEntryShot = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (Instance || !FindFirstObjectByType<PlayerController>()) return;
        Instance = new GameObject("Battle Support").AddComponent<BattleSupport>();
    }

    static void Note(string s) { Log += $"{Time.time:F1} {s}\n"; Debug.Log("[support] " + s); }

    PlayerController pc; PlayerHealth ph; WeaponController wc; Transform player;
    BtrUnit btr; float heavyT, phaseT;
    public BtrUnit Btr => btr;

    void Start()
    {
        pc = FindFirstObjectByType<PlayerController>(); player = pc ? pc.transform : null;
        ph = pc ? pc.GetComponent<PlayerHealth>() : null; wc = pc ? pc.GetComponent<WeaponController>() : null;
        AirCine.Prewarm();
    }

    static float T(float normal, float fast) => ProbeFast ? fast : normal;

    // the axis of the attack: from the Corniche toward the lighthouse
    Vector3 Ahead()
    {
        var md = MissionDirector.Active; var d = md ? md.LighthouseAt - md.StartGround : (player ? player.forward : Vector3.forward); d.y = 0;
        return d.sqrMagnitude > 0.01f ? d.normalized : Vector3.forward;
    }

    void Update()
    {
        if (!player || GameStart.MenuOpen) return;
        var md = MissionDirector.Active; if (!md) return;
        var st = md.Current; float now = Time.time;
        bool story = HeroRoster.Mode == HeroRoster.MissionMode.VerticalSlice;
        if (st == MissionDirector.Stage.PartComplete || st < MissionDirector.Stage.CornicheLine) return;

        switch (Now)
        {
            case Phase.Waiting:
            {
                // the fighting in the open grows heavy: in the streets of Al-Sabri (or a free skirmish well under way),
                // a good number of them on the squad for a while
                // (the story: the heavy battle on the Corniche - the beach and the seafront taken, the squad ashore and dug in
                // by a tall building, the counter-attack coming - or later, in the streets of Al-Sabri)
                bool heavy = story && MissionDirector.HeavyBattle && st == MissionDirector.Stage.CornicheLine;
                bool stage = story ? heavy || st >= MissionDirector.Stage.SabriStreets : now - Mathf.Max(0, EnemyThreats.FightAt) > 150f && EnemyThreats.FightAt > 0;
                if (!stage) return;
                int near = EnemyAI.All.Count(e => e && !e.IsDead && e.Alerted && Vector3.Distance(e.transform.position, player.position) < 80f);
                heavyT += Time.deltaTime * (near >= 4 ? 1f : near >= 2 ? 0.4f : 0.15f);
                if (heavyT < T(heavy ? 10f : 16f, 0f) || (!heavy && !OpenAround(player.position))) return;     // by the building: it finds its own open ground
                if (CallBtr()) { Now = Phase.BtrComing; phaseT = now; }
                else heavyT = T(10f, 0f);                // no room for it here: look again a little later
                break;
            }
            case Phase.BtrComing:
                if (btr && btr.Stopped && BtrStoppedAt < 0) BtrStoppedAt = now;
                if (btr && btr.Ready) { Now = Phase.BtrFighting; phaseT = now; btr.StartManoeuvre(); }
                else if (!btr) Now = Phase.Waiting;
                break;
            case Phase.BtrFighting:
                // it fights a good while; the enemy brings it down when its rockets come (or once most of its men are down)
                // it has carried its men out of the open; it fights on from there until the enemy's rocket finds it
                if (now - phaseT > T(55f, ProbeManoeuvre ? 48f : 10f) || (TroopsLost >= 5 && now - phaseT > T(25f, ProbeManoeuvre ? 48f : 6f)))
                {
                    Now = Phase.BtrLost; phaseT = now; StartCoroutine(BtrIsHit());
                }
                break;
            case Phase.BtrLost:
                if (now - phaseT > T(14f, 5f)) { Now = Phase.Heli; phaseT = now; HeliAt = now; StartCoroutine(HeliComes()); }
                break;
            case Phase.Heli: break;                      // HeliComes moves it on
            case Phase.Between:
            {
                // the jets: the commandos halfway to the lighthouse and the enemy closing round them
                float prog = md.Progress(player.position);
                bool half = story ? (st >= MissionDirector.Stage.ZawiyaStrongpoint || prog > 0.48f) : now - phaseT > 90f;
                if (ProbeFast) half = true;
                if (!half) return;
                int quads = 0, alive = 0; var q = new bool[4];
                foreach (var e in EnemyAI.All)
                {
                    if (!e || e.IsDead) continue; var d = e.transform.position - player.position; d.y = 0; if (d.magnitude > 75f) continue;
                    alive++; float a = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg + 180f; q[Mathf.Clamp((int)(a / 90f), 0, 3)] = true;
                }
                foreach (var b in q) if (b) quads++;
                bool encircled = quads >= 3 || alive >= 6;
                if (encircled || now - phaseT > T(70f, 2f)) { Now = Phase.Jets; phaseT = now; JetsAt = now; StartCoroutine(JetsCome(encircled)); }
                break;
            }
            case Phase.Lull:
                // the lull holds; at the lighthouse, the enemy's last stand, it lifts a little
                Lull = Mathf.MoveTowards(Lull, st >= MissionDirector.Stage.LighthouseBattle ? 0.55f : 1f, Time.deltaTime / 8f);
                break;
        }
    }

    /// <summary>Open ground: the sky over him clear and room round him (not a lane between houses).</summary>
    bool OpenAround(Vector3 p)
    {
        if (Physics.Raycast(p + Vector3.up * 2f, Vector3.up, 40f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
        int free = 0;
        for (int i = 0; i < 8; i++) { var d = Quaternion.Euler(0, i * 45f, 0) * Vector3.forward; if (!Physics.Raycast(p + Vector3.up * 1.5f, d, 12f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) free++; }
        return free >= 4;
    }

    // ============================================================ the BTR ============================================================
    internal static readonly Vector3 BtrHalf = new Vector3(1.62f, 1.05f, 3.95f), BtrCentre = new Vector3(0, 1.25f, 0.05f);

    /// <summary>The probe: the BTR now, wherever the squad is.</summary>
    public bool ForceBtr() { if (Now != Phase.Waiting) return false; if (!CallBtr()) return false; Now = Phase.BtrComing; phaseT = Time.time; return true; }

    public bool CallBtr()
    {
        var ahead = Ahead(); var side = Vector3.Cross(Vector3.up, ahead);
        // where it will stop: in the open a little behind the squad and to one side, its gun able to reach over them
        Vector3 stop = player.position - ahead * 14f + side * (Random.value < 0.5f ? -7f : 7f); var rot = Quaternion.LookRotation(ahead);
        if (!Clearance.Find(ref stop, ref rot, BtrHalf, BtrCentre, null, 30f)) { Note("BTR: no open ground for it near the squad"); return false; }
        // where it comes from: back along the axis of the attack (or a little to either side of it), on the walkable map,
        // with a way to the stop that its hull can drive - planned as its agent will plan it (off the street pack's
        // cover where it can be), and the hull swept along it: no barrier, drum or wreck of the pack in the way
        Vector3 from = stop; var frot = rot; bool drive = false; string tried = "";
        foreach (float turn in new[] { 0f, 25f, -25f, 50f, -50f })
        {
            var f0 = stop - Quaternion.Euler(0, turn, 0) * ahead * 75f; var fr0 = rot;
            if (!Clearance.Find(ref f0, ref fr0, BtrHalf, BtrCentre, null, 40f)) { tried += $" {turn:F0}: no ground;"; continue; }
            var path = new NavMeshPath(); var filt = new NavMeshQueryFilter { agentTypeID = 0, areaMask = NavMesh.AllAreas }; filt.SetAreaCost(3, 100f);
            if (!NavMesh.CalculatePath(f0, stop, filt, path) || path.status != NavMeshPathStatus.PathComplete) { tried += $" {turn:F0}: no way;"; continue; }
            float len = 0; for (int i = 1; i < path.corners.Length; i++) len += Vector3.Distance(path.corners[i - 1], path.corners[i]);
            if (len >= 160f) { tried += $" {turn:F0}: {len:F0} m;"; continue; }
            var met = HullMeetsPack(path.corners, stop);
            if (met != null) { tried += $" {turn:F0}: {met};"; continue; }
            from = f0; frot = fr0; drive = true; break;
        }
        if (tried.Length > 0) Note("BTR approach:" + tried);
        if (!drive) { from = stop - ahead * 0.5f; frot = rot; }
        if (drive && path0(from, stop) is Vector3 dir && dir.sqrMagnitude > 0.01f) frot = Quaternion.LookRotation(dir);
        var go = new GameObject("BTR-90 (support)"); go.transform.SetPositionAndRotation(from, frot);
        btr = go.AddComponent<BtrUnit>(); btr.Init(this, stop, rot, drive);
        BtrAt = Time.time;
        Note($"BTR called: {(drive ? $"drives {Vector3.Distance(from, stop):F0} m" : "set down")} to {stop:F0}, {Vector3.Distance(stop, player.position):F0} m from the player");
        TacticalHud.PostRadio(Loc.T("قائد الناقلة", "BTR commander"), Loc.T("ناقلة BTR في الطريق إليكم للإسناد — ثمانية رجال معنا!", "BTR coming up in support - eight men aboard!"));
        RadioAudio.PlayChirp(0.92f);
        return true;
    }
    /// <summary>The BTR's hull swept along a path every metre (its last 8 m, the stop Clearance found clear, left out):
    /// the street pack's piece or the city's street prop (a skip, a kiosk) it would meet (null: none). The city's own kerbs and lamp posts it brushes it has always
    /// slid by (NoClip); a barrier line or a drum cluster across a narrow way held it until its time ran out.</summary>
    static string HullMeetsPack(Vector3[] corners, Vector3 stop)
    {
        var h = new Vector3(BtrHalf.x, Mathf.Max(0.05f, BtrHalf.y - 0.15f), BtrHalf.z);
        for (int i = 1; i < corners.Length; i++)
        {
            var p0 = corners[i - 1]; var p1 = corners[i]; var dv = p1 - p0; dv.y = 0; float l = dv.magnitude; if (l < 0.05f) continue;
            var rot = Quaternion.LookRotation(dv / l);
            for (float s = 0; s <= l; s += 1f)
            {
                var g = Vector3.Lerp(p0, p1, s / l); if (Vector3.Distance(g, stop) < 8f) continue;
                foreach (var col in Physics.OverlapBox(g + rot * (BtrCentre + new Vector3(0, 0.15f, 0)), h, rot, ~(1 << 2), QueryTriggerInteraction.Ignore))
                {
                    if (NoClip.IsMan(col) || col.attachedRigidbody) continue;
                    for (var x = col.transform; x; x = x.parent)
                        if (x.name.StartsWith("pack ") || (x.parent && (x.parent.name == "Street Pack" || x.parent.name == "Street props"))) return $"{x.name} at {g:F0}";
                }
            }
        }
        return null;
    }
    static Vector3? path0(Vector3 a, Vector3 b) { var p = new NavMeshPath(); if (!NavMesh.CalculatePath(a, b, NavMesh.AllAreas, p) || p.corners.Length < 2) return null; var d = p.corners[1] - p.corners[0]; d.y = 0; return d; }

    static readonly string[] trooperAr = { "الجندي عبدالسلام", "الجندي فرج", "العريف سالم", "الجندي مفتاح", "الجندي ونيس", "الرقيب حمد", "الجندي عادل", "الجندي صالح", "العريف خالد", "الجندي مصطفى" };
    static readonly string[] trooperEn = { "Pte. Abdelsalam", "Pte. Faraj", "Cpl. Salem", "Pte. Muftah", "Pte. Wanis", "Sgt. Hamad", "Pte. Adel", "Pte. Saleh", "Cpl. Khaled", "Pte. Mustafa" };

    const int Squad = 8;
    // their places in the BTR's lee: two files of four down its tail, left and right of the centre line (its own space)
    static Vector3 FileSlot(int i) { int file = i & 1, k = i >> 1; return new Vector3(file == 0 ? -1.15f : 1.15f, 0f, -4.9f - k * 1.85f); }

    /// <summary>The entry: three seconds on the ground in front of it as it rolls up, the turret already traversing and
    /// opening up (the owner: "it enters with a three-second cinematic and starts firing").</summary>
    public IEnumerator BtrEntry(BtrUnit u)
    {
        var ahead = Ahead(); var side = Vector3.Cross(Vector3.up, ahead);
        var stopAt = u.StopPoint; float s = Vector3.Dot(stopAt - player.position, side) >= 0 ? 1f : -1f;
        var cam = stopAt + ahead * 10f + side * s * 8f; 
        if (Physics.Raycast(cam + Vector3.up * 20f, Vector3.down, out var g, 40f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) cam = g.point;
        cam += Vector3.up * 0.9f;
        u.OpenFire(0.5f);
        yield return Cinematic(3f, Loc.T("ناقلة BTR-90 تدخل المعركة للإسناد", "A BTR-90 rolls into the fight in support"), k =>
        {
            var look = u ? u.transform.position + Vector3.up * 1.7f + u.transform.forward * 1.5f : stopAt;
            return (cam + side * s * k * 1.2f, look, Mathf.Lerp(44f, 36f, k));
        }, "support_btr_entry");
        BtrEntryShot = true;
    }

    /// <summary>Stopped, its front to the enemy, the gun working: the eight men out of the side doors (the hull between
    /// them and the enemy), straight back along it into two files in its lee; then it rolls forward slowly, still
    /// firing, the files crouched behind it, until they are out of the open - and only then do they break to their
    /// places in the fight.</summary>
    public IEnumerator Deploy(BtrUnit u)
    {
        var sp = FindFirstObjectByType<EnemySpawner>(); var sq = SquadManager.Instance;
        if (!sp || !sp.enemyPrefab || !sq) { Note("BTR: no soldier model or no squad to fight beside"); u.Ready = true; yield break; }
        // the gun first: a couple of bursts on the enemy before a door opens
        u.OpenFire(0f);
        yield return new WaitForSeconds(T(2.4f, 1.6f));
        BtrFiredBeforeOut = BtrRounds + CoaxRounds;
        TacticalHud.PostRadio(Loc.T("قائد الناقلة", "BTR commander"), Loc.T("انزلوا من الجانبين! صفّين خلف الناقلة — لا أحد يخرج من ظلّها!", "Dismount both sides! Two files behind the hull - nobody leaves its cover!"));
        RadioAudio.PlayChirp(0.92f);
        var men = new List<SquadMateAI>();
        for (int i = 0; i < Squad; i++)
        {
            if (!u || u.Wrecked) break;
            var door = (i & 1) == 0 ? u.Built.doorL : u.Built.doorR;
            var at = door.position - u.transform.forward * 0.6f; if (NavMesh.SamplePosition(at, out var nh, 2.5f, NavMesh.AllAreas)) at = nh.position;
            var go = Instantiate(sp.enemyPrefab, at, Quaternion.LookRotation(u.transform.forward));
            go.name = $"Trooper_{i + 1}";
            var oldEnemy = go.GetComponent<EnemyAI>(); if (oldEnemy) DestroyImmediate(oldEnemy);
            // the enemy's jalabiya and head cloth off (the prefab is the enemy's): back to the whole soldier, who then
            // gets our army's camouflage and the friendly arm band (SquadMateAI) - out of the doors in white robes,
            // the BTR's men looked like the men they had come to fight
            var robe = go.GetComponent<EnemyRobe>(); if (robe) robe.Remove();
            var oldCC = go.GetComponent<CharacterController>(); if (oldCC) DestroyImmediate(oldCC);
            var prof = new HeroRoster.HeroProfile { id = 900 + i, nameAr = trooperAr[i], nameEn = trooperEn[i], role = i == 5 ? HeroRoster.Role.Support : HeroRoster.Role.Breacher, weaponIndex = 0, accuracy = 0.72f, resilience = 1f, voicePitch = Random.Range(0.92f, 1.1f) };
            // where he goes once the files break: a fan ahead of the squad, his file's side
            float x = ((i >> 1) - 1.5f) * 5.5f + ((i & 1) == 0 ? -4f : 4f), y = 6f + (i >> 1) * 2.5f + Random.Range(-1f, 1f);
            var m = go.AddComponent<SquadMateAI>(); m.InitTrooper(prof, 3 + i, new Vector2(x, y), player, sq);
            m.EscortOf = u.transform; m.EscortLocal = FileSlot(i);
            SquadManager.Troopers.Add(m); TroopsOut++; men.Add(m);
            yield return new WaitForSeconds(T(0.45f, 0.35f));      // a man every half second, the two doors in turn
        }
        Note($"BTR: {TroopsOut} men out, firing {BtrFiredBeforeOut} rounds before the doors opened");
        // the files form up in its lee
        float t0 = Time.time;
        while (Time.time - t0 < T(6f, 5f))
        {
            TroopsInFiles = men.Count(m => m && !m.IsDown && u && (m.transform.position - u.transform.TransformPoint(m.EscortLocal)).magnitude < 1.6f);
            if (TroopsInFiles >= men.Count(m => m && !m.IsDown)) break;
            yield return null;
        }
        Note($"BTR: {TroopsInFiles} men in two files behind it");
        // forward: out of the open ground, slowly, still firing, the men behind it
        if (u && !u.Wrecked)
        {
            var ahead = Ahead(); var from = u.transform.position; Vector3 to = from; bool can = false;
            foreach (var dist in new[] { 26f, 18f, 11f })
            {
                to = from + ahead * dist; var rot = Quaternion.LookRotation(ahead);
                if (!Clearance.Find(ref to, ref rot, BtrHalf, BtrCentre, u.transform, 5f)) continue;
                var path = new NavMeshPath();
                if (!NavMesh.CalculatePath(from, to, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) continue;
                float len = 0; for (int i = 1; i < path.corners.Length; i++) len += Vector3.Distance(path.corners[i - 1], path.corners[i]);
                if (len < dist * 1.5f) { can = true; break; }
            }
            if (can)
            {
                TacticalHud.PostRadio(Loc.T("قائد الناقلة", "BTR commander"), Loc.T("نتقدّم! ابقوا خلف الهيكل — امشوا مع الناقلة!", "Moving up! Stay behind the hull - walk with the vehicle!"));
                var go = StartCoroutine(u.Advance(to, 1.9f));
                int samples = 0, lee = 0;
                while (u && u.Advancing)
                {
                    foreach (var m in men)
                    {
                        if (!m || m.IsDown) continue; var l = u.transform.InverseTransformPoint(m.transform.position);
                        samples++; if (l.z < -3.2f && Mathf.Abs(l.x) < 2.4f) lee++;
                    }
                    yield return new WaitForSeconds(0.5f);
                }
                BtrLeeShare = samples > 0 ? lee / (float)samples : -1;
                BtrAdvanceM = u ? Vector3.Distance(from, u.transform.position) : 0;
                Note($"BTR: advanced {BtrAdvanceM:F0} m, its men in its lee {BtrLeeShare:P0} of the time");
            }
            else Note("BTR: no room ahead to advance - the men break from where they are");
        }
        // out of the open: the files break to their places
        foreach (var m in men) if (m) m.ReleaseEscort();
        TacticalHud.PostRadio(Loc.T("قائد الناقلة", "BTR commander"), Loc.T("انتشروا! خذوا مواقعكم وغطّوا المغاوير!", "Break! Take your positions and cover the commandos!"));
        if (u) u.Ready = true;
    }

    public static void TrooperFell(SquadMateAI m)
    {
        TroopsLost++;
        if (TroopsLost == 1 || TroopsLost == 4 || TroopsLost == 7)
            TacticalHud.PostRadio(Loc.T("قائد الناقلة", "BTR commander"), TroopsLost == 7 ? Loc.T("سقط أغلب رجالنا شهداء… من بقي يواصل مع المغاوير!", "Most of our men are martyred... the rest fight on with the commandos!")
                                                                                            : Loc.T($"سقط {m.DisplayName} شهيدًا! واصلوا الرماية!", $"{m.DisplayName} is down - martyred! Keep firing!"));
    }

    // the enemy's rockets: two at the BTR, from the nearest of them with a line to it
    IEnumerator BtrIsHit()
    {
        if (!btr) yield break;
        btr.HoldStill();                         // no more changing position: it stops where it is
        foreach (var m in SquadManager.Troopers) if (m) m.ReleaseEscort();
        var p = btr.transform.position + Vector3.up * 1.4f;
        var shooters = EnemyAI.All.Where(e => e && !e.IsDead).OrderBy(e => Vector3.Distance(e.transform.position, p)).Take(3).ToList();
        for (int k = 0; k < 2; k++)
        {
            if (btr) p = btr.transform.position + Vector3.up * 1.4f;     // where it rolled to as it stopped
            // (the man picked may have died, or been taken away, since the first rocket)
            var sh = shooters.Count > 0 ? shooters[k % shooters.Count] : null;
            Vector3 from = sh && !sh.IsDead ? sh.transform.position + Vector3.up * 1.5f : p + Ahead() * 70f + Vector3.up * 3f;
            if ((from - p).magnitude > 140f) from = p + (from - p).normalized * 140f;
            if (k == 0) TacticalHud.PostRadio(Loc.T("قائد الناقلة", "BTR commander"), Loc.T("آر بي جي على الناقلة! آر بي جي!", "RPG on the BTR! RPG!"));
            yield return Rocket(from, p + Random.insideUnitSphere * 0.4f, 85f, false, () =>
            {
                EnemyThreats.Blast(p, k == 0 ? 6f : 9f, 200f, 40f, null, BlastKind.Rpg);
                if (btr) btr.Hit(k == 1);
            });
            yield return new WaitForSeconds(T(1.6f, 1.0f));
        }
        BtrLostAt = Time.time; Note($"BTR destroyed; its men alive {SquadManager.Troopers.Count}");
        TacticalHud.PostRadio(Loc.T("اللواء ونيس بوخمادة", "Maj. Gen. Wanis Bukhamada"), Loc.T("فقدنا الناقلة… رحم الله الشهداء. طلبنا الإسناد الجوي — اصمدوا!", "We lost the BTR... God have mercy on the martyred. Air support requested - hold on!"));
        // most of its men fall round it: those still standing beyond three are cut down over the next while
        var left = SquadManager.Troopers.Where(t => t && !t.IsDown).OrderBy(t => Vector3.Distance(t.transform.position, p)).ToList();
        int extra = Mathf.Max(0, left.Count - 3);
        for (int i = 0; i < extra; i++)
        {
            yield return new WaitForSeconds(Random.Range(T(2.5f, 0.8f), T(6f, 1.6f)));
            var t = left[i]; if (!t || t.IsDown) continue;
            var e = EnemyAI.All.Where(x => x && !x.IsDead).OrderBy(x => Vector3.Distance(x.transform.position, t.transform.position)).FirstOrDefault();
            var from = e ? e.transform.position + Vector3.up * 1.4f : t.transform.position + Ahead() * 40f + Vector3.up * 2f;
            for (int r = 0; r < 3; r++) { CombatFx.Tracer(from, t.transform.position + Vector3.up * 1.2f, false); CombatAudio.Shot(CombatAudio.Ak, from, false); }
            t.TakeDamage(999f);
        }
    }

    // ============================================================ the Mi-24 ============================================================
    // The way a Hind works a target it can see (the owner: "as an expert in combat rotary-wing flying"):
    //   in low and fast behind its own lines (30 m, 250 km/h) so the enemy hears it before he sees it;
    //   the pop-up some 300 m short: a hard climb to 80-90 m, the nose over at the top, and a shallow dive onto the target,
    //   nose on it - the pods are fixed, the pilot aims the whole machine; the pair of S-8s at about 200 m, the nose gun after;
    //   the break before it overflies them: a hard banked turn away, flares going out behind it, back down low;
    //   a racetrack round behind its own side and a second run from another heading (never the same line twice), the
    //   gun only; then out low toward the sea.
    // It is flown along a smooth line at the speeds a Hind would hold, its attitude from its own motion: nose down
    // with speed and with acceleration, up as it slows, banked into every turn (bank = atan(lateral g)).
    public static int HeliPasses, HeliFlares; public static float HeliMinAlt = 999, HeliMaxBank, HeliRocketRange;

    IEnumerator HeliComes()
    {
        var ahead = Ahead(); var side = Vector3.Cross(Vector3.up, ahead); float sg = Random.value < 0.5f ? 1f : -1f; var S = side * sg;
        var wreck = btr ? btr.transform.position : player.position;
        var target = EnemyCluster(wreck + ahead * 45f, 26f, out int men);
        float y0 = Mathf.Max(wreck.y, target.y);
        Vector3 H(Vector3 v, float up) { v.y = y0 + up; return v; }
        var d2 = (ahead - S * 0.8f).normalized; var p2 = Vector3.Cross(Vector3.up, d2) * sg;
        var way = new[]
        {
            H(target - ahead * 700f + S * 60f, 30f),   // 0  in from the sea, low
            H(target - ahead * 420f + S * 25f, 28f),   // 1  low and fast over its own side
            H(target - ahead * 305f + S * 12f, 66f),   // 2  the pop-up
            H(target - ahead * 235f + S * 6f, 84f),    // 3  the top: nose over
            H(target - ahead * 120f, 47f),             // 4  the dive, nose on them: rockets, then the gun
            H(target - ahead * 72f + S * 62f, 40f),    // 5  the break, flares
            H(target - ahead * 70f + S * 235f, 36f),   // 6  extending away, low
            H(target - ahead * 255f + S * 300f, 34f),  // 7  the racetrack, behind its own side
            H(target - d2 * 330f, 32f),                // 8  set up on a new heading
            H(target - d2 * 240f, 76f),                // 9  the second pop-up
            H(target - d2 * 112f, 44f),                // 10 the dive: the gun
            H(target - d2 * 66f - p2 * 70f, 38f),      // 11 the break the other way, flares
            H(target - ahead * 330f - S * 260f, 40f),  // 12 out
            H(target - ahead * 900f - S * 380f, 60f),  // 13 gone, toward the sea
        };
        var speed = new[] { 70f, 70f, 54f, 44f, 58f, 60f, 66f, 64f, 62f, 50f, 56f, 60f, 70f, 74f };
        var fp = new FlightPath(way, speed);
        var go = new GameObject("Mi-24 (support)"); go.transform.SetPositionAndRotation(way[0], Quaternion.LookRotation(ahead));
        var heli = go.AddComponent<HeliUnit>(); heli.Init();
        HeliPasses = HeliFlares = 0; HeliMinAlt = 999; HeliMaxBank = 0; HeliRocketRange = 0;
        Note($"Mi-24 in: target {men} men at {target:F0}, {Vector3.Distance(target, player.position):F0} m from the player; path {fp.Length:F0} m");
        TacticalHud.PostRadio(Loc.T("الطيار المروحي", "Helicopter pilot"), Loc.T("هنا المروحية… نرى الناقلة المدمّرة، حددوا لنا موقع العدو!", "Helicopter here... we see the burning BTR - mark the enemy for us!"));
        RadioAudio.PlayChirp(0.98f);

        // the flight, on its own; the attack below keys off how far along it is
        float s = 0, v = speed[0]; bool flying = true; System.Func<Vector3?> nose = () => null;
        IEnumerator Fly()
        {
            while (heli && s < fp.Length)
            {
                var want = fp.SpeedAt(s); v = Mathf.MoveTowards(v, want, 9f * Time.deltaTime); s += v * Time.deltaTime;
                heli.Track(fp.At(s), nose());
                HeliMinAlt = Mathf.Min(HeliMinAlt, heli.transform.position.y - y0); HeliMaxBank = Mathf.Max(HeliMaxBank, Mathf.Abs(heli.Bank));
                yield return null;
            }
            flying = false;
        }
        StartCoroutine(Fly());

        // the shot: from the ground by the wreck, on a long lens, looking back along the run-in - low over the
        // rooftops, then the climb of the pop-up out of the smoke and onto the sky. Taken once it is near enough to
        // be more than a grey speck in the haze (it came in from 700 m, behind the smoke of the battle); the view
        // leads it a little, the way an operator keeps room ahead of what he follows.
        while (flying && s < fp.WayS(1) - 30f) yield return null;
        var camAt = CameraSpot(wreck, ahead, S, way[2]);
        yield return Cinematic(T(5.5f, 4.0f), Loc.T("مروحية Mi-24 تدخل على ارتفاع منخفض ثم ترتفع للانقضاض", "A Mi-24 comes in low, then pops up for its attack run"), u =>
        {
            var hp = heli ? heli.transform.position + heli.Velocity * 0.3f : way[2];
            return (camAt, hp + Vector3.up * 0.5f, Mathf.Lerp(20f, 42f, Mathf.Clamp01(1f - Vector3.Distance(camAt, hp) / 420f)));
        }, "support_heli_arrives", new CineOpts { lag = 0.16f, hand = 0.22f });

        // from the cockpit: the pilot's eye in the raised rear seat, looking down the nose over the gunner's bubble -
        // the top of the pop-up, the nose going over, the dive onto them and the pair of rockets leaving the pods. The
        // horizon takes only half its bank (the whole of it turns stomachs); the airframe's buzz, nothing more.
        // (Behind the canopy and over it, as it was first, the blades swept a black slab right across the frame; inside
        // the pilot's bubble the armoured glass, drawn from both sides, filled it. So: just in front of the pilot's
        // glass, over the gunner's bubble - the pilot's view over the gunner's head.)
        Vector3 Cockpit() => heli ? heli.transform.TransformPoint(0, 2.75f, 6.62f) : way[3];
        StartCoroutine(Cinematic(T(4.5f, 3.5f), Loc.T("من قمرة الطيار: الأنف ينخفض نحو الهدف", "From the cockpit: the nose goes over onto the target"), u =>
        {
            var p = Cockpit();
            var look = heli ? heli.transform.TransformPoint(0, -5.5f, 60f) : target;
            return (p, look, 54f);
        }, "support_heli_cockpit", new CineOpts
        {
            lag = 0.05f, hand = 0.04f, maxKick = 0.12f,
            up = () => heli ? Vector3.Slerp(Vector3.up, heli.transform.up, 0.5f) : Vector3.up,
            kick = () => 0.05f,
        }));

        // ---- the first run: the dive, nose on them; the pair of rockets at about 200 m, the gun after ----
        float sTop = fp.WayS(3), sDive = fp.WayS(4), sBreak = fp.WayS(5);
        while (flying && s < sTop) yield return null;
        nose = () => target + Vector3.up * 1f;
        HeliPasses++;
        TacticalHud.PostRadio(Loc.T("الطيار المروحي", "Helicopter pilot"), Loc.T("داخل للهجوم… الهدف في المنظار!", "Running in... target in the sight!"));
        while (flying && heli && Vector3.Distance(heli.transform.position, target) > 215f && s < sDive) yield return null;
        if (heli) HeliRocketRange = Vector3.Distance(heli.transform.position, target);
        for (int k = 0; k < 2 && heli; k++)
        {
            var pod = heli.Built.pods[k];
            HeliRockets++;
            SupportAudio.Play(SupportAudio.Rocket, pod.position, 1f, Random.Range(0.95f, 1.05f), 40f);
            var aim = target + new Vector3(Random.Range(-3f, 3f), 0, Random.Range(-3f, 3f));
            StartCoroutine(Rocket(pod.position + pod.forward * 1.2f, aim, 300f, true, () =>
            {
                int before = EnemyAI.All.Count(e => e && !e.IsDead);
                EnemyThreats.Blast(aim, 8f, 260f, 60f, null, BlastKind.HeliRocket); Booms++;
                HeliKills += Mathf.Max(0, before - EnemyAI.All.Count(e => e && !e.IsDead));
            }));
            yield return new WaitForSeconds(0.32f);
        }
        while (flying && heli && Vector3.Distance(heli.transform.position, target) > 165f && s < sDive) yield return null;
        var e1 = GunTarget(target); if (heli && e1.HasValue) StartCoroutine(heli.Burst(e1.Value, 1.4f));
        while (flying && s < sDive + 10f) yield return null;
        nose = () => null;                                    // the break: off the target, banked hard away
        StartCoroutine(Flares(heli));
        if (Vector3.Distance(target, player.position) < 90f)
            TacticalHud.PostRadio(Loc.T("الطيار المروحي", "Helicopter pilot"), Loc.T("صاروخان على الهدف! ننعطف ونعود بالرشاش.", "Two rockets on target! Breaking off - coming round with the gun."));

        // ---- the second run, from another heading: the gun ----
        float sTop2 = fp.WayS(9), sDive2 = fp.WayS(10);
        while (flying && s < sTop2) yield return null;
        var t2 = GunTarget(target) ?? target;
        nose = () => t2 + Vector3.up;
        HeliPasses++;
        // through the gunner's sight: stabilised, so the horizon stays level and the ring stays on the man whatever
        // the airframe does; a narrow field; the gun's hammering a fraction of a degree (the aim stays readable),
        // the tracers going out from under the view and the strikes round the mark
        var sightAt = t2 + Vector3.up * 0.8f;
        StartCoroutine(Cinematic(T(4.2f, 3.2f), Loc.T("منظار الرامي: الرشاش الأمامي على الهدف", "The gunner's sight: the nose gun on the target"), u =>
        {
            var p = heli ? heli.transform.TransformPoint(0, 0.95f, 8.9f) : sightAt + Vector3.up * 60f;
            return (p, sightAt, 20f);
        }, "support_heli_gunsight", new CineOpts
        {
            lag = 0.1f, hand = 0.06f, maxKick = 0.22f, sight = true,
            kick = () => heli && heli.Firing ? 0.2f : 0.02f,
        }));
        while (flying && heli && s < sDive2 - 25f) { if (Vector3.Distance(heli.transform.position, t2) < 190f) break; yield return null; }
        if (heli) yield return heli.Burst(t2, T(1.5f, 1.2f));
        var t3 = GunTarget(t2); if (heli && t3.HasValue && s < sDive2 + 5f) { nose = () => t3.Value + Vector3.up; sightAt = t3.Value + Vector3.up * 0.8f; yield return heli.Burst(t3.Value, 0.9f); }
        while (flying && s < sDive2 + 8f) yield return null;
        nose = () => null;
        StartCoroutine(Flares(heli));
        TacticalHud.PostRadio(Loc.T("الطيار المروحي", "Helicopter pilot"), Loc.T("الذخيرة نفدت تقريبًا، ننسحب… بالتوفيق يا أبطال!", "Nearly out of ammunition, pulling out... good luck, heroes!"));
        while (flying) yield return null;
        if (heli) Destroy(heli.gameObject);
        Note($"Mi-24 out: {HeliPasses} runs, rockets {HeliRockets} from {HeliRocketRange:F0} m, gun rounds {HeliRounds}, flares {HeliFlares}, lowest {HeliMinAlt:F0} m, hardest bank {HeliMaxBank:F0} deg");
        Now = Phase.Between; phaseT = Time.time;
    }

    /// <summary>A place on the ground near 'near' for a camera looking at 'look': nobody within 4 m of it, nothing solid
    /// round it, and a clear line to what it looks at.</summary>
    Vector3 CameraSpot(Vector3 near, Vector3 ahead, Vector3 side, Vector3 look)
    {
        Vector3 best = near + side * 12f - ahead * 10f + Vector3.up * 1.5f;
        foreach (var off in new[] { side * 12f - ahead * 10f, -side * 12f - ahead * 10f, side * 18f - ahead * 4f, -side * 18f - ahead * 4f, -ahead * 20f, side * 22f - ahead * 16f })
        {
            var p = near + off;
            if (Physics.Raycast(p + Vector3.up * 30f, Vector3.down, out var g, 60f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) p = g.point;
            p += Vector3.up * 1.5f;
            if (Physics.CheckSphere(p, 1.2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
            bool men = false;
            foreach (var m in SquadManager.Mates) if (m && Vector3.Distance(m.transform.position, p) < 4f) men = true;
            foreach (var m in SquadManager.Troopers) if (m && Vector3.Distance(m.transform.position, p) < 4f) men = true;
            if (player && Vector3.Distance(player.position, p) < 4f) men = true;
            if (btr && Vector3.Distance(btr.transform.position, p) < 7f) men = true;
            if (men) continue;
            // a lamp post or a sign right in front of the lens splits the frame: the first 30 m along the view must be clear, a body wide
            var lv = (look - p).normalized;
            if (Physics.SphereCast(p, 0.6f, lv, out _, 30f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
            if (Physics.Linecast(p, look, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) { best = p; continue; }
            return p;
        }
        return best;
    }

    /// <summary>The nose gun's next man: the nearest of the enemy to 'near' that is well clear of our own.</summary>
    Vector3? GunTarget(Vector3 near)
    {
        var e = EnemyAI.All.Where(x => x && !x.IsDead && Safe(x.transform.position, 18f)).OrderBy(x => Vector3.Distance(x.transform.position, near)).FirstOrDefault();
        return e ? e.transform.position : (Vector3?)null;
    }

    static Material flareMat, flareSmokeMat;
    /// <summary>The flares at the break: pairs out of the dispensers either side, burning white as they fall behind it, each
    /// with its own trail of smoke.</summary>
    IEnumerator Flares(HeliUnit h)
    {
        if (!flareMat) { flareMat = new Material(Rp.Fx) { name = "flare glow" }; flareMat.color = new Color(1f, 0.93f, 0.78f, 1f); flareMat.renderQueue = 3100; }
        if (!flareSmokeMat) { flareSmokeMat = new Material(Rp.Fx) { name = "flare smoke" }; flareSmokeMat.color = new Color(0.92f, 0.92f, 0.9f, 0.55f); flareSmokeMat.renderQueue = 3090; }
        for (int i = 0; i < 4 && h; i++)
        {
            for (int sd = -1; sd <= 1; sd += 2)
            {
                var from = h.transform.position + h.transform.right * sd * 1.2f - h.transform.forward * 4f - Vector3.up * 0.6f;
                StartCoroutine(Flare(from, h.Velocity * 0.55f + h.transform.right * sd * 14f - h.transform.forward * 6f + Vector3.down * 4f));
                HeliFlares++;
            }
            yield return new WaitForSeconds(0.28f);
        }
    }
    IEnumerator Flare(Vector3 p, Vector3 v)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere); Destroy(go.GetComponent<Collider>()); go.name = "flare"; go.layer = 2;
        go.GetComponent<MeshRenderer>().sharedMaterial = flareMat; go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var tr = go.AddComponent<TrailRenderer>(); tr.sharedMaterial = flareSmokeMat; tr.time = 1.8f; tr.minVertexDistance = 0.3f; tr.alignment = LineAlignment.View;
        tr.widthCurve = new AnimationCurve(new Keyframe(0, 0.22f), new Keyframe(1, 0.9f)); tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        tr.colorGradient = new Gradient { colorKeys = new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(new Color(0.8f, 0.8f, 0.8f), 1) }, alphaKeys = new[] { new GradientAlphaKey(0.45f, 0), new GradientAlphaKey(0f, 1) } };
        float t = 0, life = Random.Range(3.0f, 3.8f);
        while (t < life)
        {
            float dt = Time.deltaTime; t += dt;
            v += Vector3.down * 9.81f * 0.45f * dt; v *= 1f - 0.9f * dt;           // heavy drag: they hang behind it and sink
            p += v * dt; go.transform.position = p;
            go.transform.localScale = Vector3.one * (0.55f + 0.2f * Mathf.PerlinNoise(t * 20f, p.x)) * (1f - t / life * 0.6f);
            yield return null;
        }
        Destroy(go.GetComponent<MeshRenderer>()); Destroy(go, tr.time);
    }

    /// <summary>The middle of the biggest knot of the enemy near 'around', at least 'keep' metres from the player
    /// and from every man on his side.</summary>
    Vector3 EnemyCluster(Vector3 around, float keep, out int men)
    {
        Vector3 best = around; int bestN = 0; float bestD = 1e9f;
        var list = EnemyAI.All.Where(e => e && !e.IsDead && Safe(e.transform.position, keep)).ToList();
        foreach (var e in list)
        {
            int n = list.Count(o => Vector3.Distance(o.transform.position, e.transform.position) < 12f);
            float d = Vector3.Distance(e.transform.position, around);
            if (n > bestN || (n == bestN && d < bestD)) { bestN = n; bestD = d; best = e.transform.position; }
        }
        men = bestN;
        if (bestN == 0)
        {
            // nobody to see: the street ahead, where they come from
            best = player.position + Ahead() * 70f;
            if (Physics.Raycast(best + Vector3.up * 60f, Vector3.down, out var h, 120f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) best = h.point;
        }
        return best;
    }

    /// <summary>Far enough from the player, his squad and the BTR's men for a blast of this size.</summary>
    bool Safe(Vector3 p, float keep)
    {
        if (player && Vector3.Distance(p, player.position) < keep) return false;
        foreach (var m in SquadManager.Mates) if (m && Vector3.Distance(p, m.transform.position) < keep) return false;
        foreach (var m in SquadManager.Troopers) if (m && Vector3.Distance(p, m.transform.position) < keep * 0.8f) return false;
        return true;
    }

    // a rocket in flight: its body, the flame and the smoke behind it; 'onHit' when it gets there
    public IEnumerator Rocket(Vector3 from, Vector3 to, float speed, bool big, System.Action onHit)
    {
        var go = new GameObject(big ? "S-8 rocket" : "RPG rocket"); go.layer = 2;
        var dir = (to - from).normalized; go.transform.SetPositionAndRotation(from, Quaternion.LookRotation(dir));
        RpgModel.Round(go.transform, false); if (big) go.transform.localScale = Vector3.one * 1.6f;
        CombatFx.Muzzle(from, dir, true, false);
        if (!big) WarAudio.RpgLaunch(from, false);
        WarAudio.Rocket(go.transform, big);              // its motor in flight, and the fly-by if it passes close
        float d = Vector3.Distance(from, to), t = 0, dur = d / speed; var last = from;
        while (t < dur)
        {
            t += Time.deltaTime; var p = Vector3.Lerp(from, to, t / dur) + Vector3.up * Mathf.Sin(t / dur * Mathf.PI) * d * 0.015f;
            go.transform.position = p; CombatFx.Tracer(last, p, false, true); last = p;
            yield return null;
        }
        Destroy(go);
        onHit?.Invoke();
    }

    // ============================================================ the MiG-23s ============================================================
    IEnumerator JetsCome(bool encircled)
    {
        var ahead = Ahead(); var side = Vector3.Cross(Vector3.up, ahead);
        string lead = Loc.T("العميد طيار إدريس العبيدي", "Brig. Gen. pilot Idris al-Obaidi");
        bool manfour = Random.value < 0.35f;
        string wing = manfour ? Loc.T("اللواء طيار محمد المنفور", "Maj. Gen. pilot Mohammed al-Manfour") : Loc.T("العميد طيار جمال بن عامر", "Brig. Gen. pilot Jamal bin Amer");
        Pilots = lead + " / " + wing;
        Note($"jets called ({(encircled ? "the squad encircled" : "the time")}), pilots {Pilots}");
        TacticalHud.PostRadio(Loc.T("اللواء ونيس بوخمادة", "Maj. Gen. Wanis Bukhamada"), Loc.T("المغاوير محاصرون في منتصف المحور! نطلب الطيران الحربي على خطوطهم الخلفية!", "The commandos are surrounded halfway up the axis! Calling the jets onto their rear!"));
        RadioAudio.PlayChirp(0.9f);
        yield return new WaitForSeconds(T(3f, 1f));
        TacticalHud.PostRadio(lead, Loc.T("هنا صقر واحد… في الطريق إليكم. الأهداف: مخازن الذخيرة، الإمداد، غرفة العمليات وأوكار القناصة.", "Falcon One... inbound. Targets: ammunition, supplies, the operations room and the sniper nests."), 0.9f);
        RadioAudio.PlayChirp(0.9f);
        yield return new WaitForSeconds(T(2.5f, 1f));
        TacticalHud.PostRadio(wing, Loc.T("صقر اثنان معك… الله أكبر.", "Falcon Two with you... Allahu Akbar."), 0.95f);

        // the rear targets: his posts, his trucks and armour, his depots - all well beyond the squad
        var targets = RearTargets(ahead, side);
        foreach (var tg in targets) Depot(tg.p, tg.kind);

        // 1. the salute: the jets low over the squad, the men raising their rifles to them
        var jets = new List<JetUnit>();
        for (int i = 0; i < 2; i++) { var g = new GameObject(i == 0 ? "MiG-23 lead" : "MiG-23 wing"); jets.Add(g.AddComponent<JetUnit>()); jets[i].Init(); }
        var over = player.position + Vector3.up * 75f;
        var a0 = over - ahead * 1300f + side * 40f; var a1 = over + ahead * 1300f + side * 40f;
        foreach (var m in SquadManager.Mates.Concat(SquadManager.Troopers)) if (m && !m.IsDown) { m.Salute(T(6f, 4.5f), player.position + ahead * 40f); Salutes++; }
        var crowd = SquadManager.Mates.Where(m => m && !m.IsDown).Select(m => m.transform.position).DefaultIfEmpty(player.position).Aggregate(Vector3.zero, (a, b) => a + b);
        int cn = Mathf.Max(1, SquadManager.Mates.Count(m => m && !m.IsDown)); crowd /= cn; if (SquadManager.Mates.Count(m => m && !m.IsDown) == 0) crowd = player.position;
        JetPasses++;
        // where to stand among the men: the place whose view up to the pass is clearest of the battle's smoke (a
        // plume standing between the lens and the jets hid them whole)
        Vector3 jetMid = Vector3.Lerp(a0, a1, 0.5f), jetLate = Vector3.Lerp(a0, a1, 0.62f);
        var eyeOff = new[] { -ahead * 5f + side * 3.5f, -ahead * 5f - side * 3.5f, -ahead * 9f + side * 1.5f, ahead * 3f + side * 5f, ahead * 3f - side * 5f, -ahead * 2f + side * 8f, -ahead * 2f - side * 8f };
        Vector3 saluteEye = crowd + eyeOff[0] + Vector3.up; float clearest = float.MaxValue;
        foreach (var off in eyeOff)
        {
            var e = crowd + off + Vector3.up;
            if (Physics.CheckSphere(e, 0.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
            float sm = CombatFx.SmokeAcross(e, jetMid) + CombatFx.SmokeAcross(e, jetLate);
            if (sm < clearest - 0.01f) { clearest = sm; saluteEye = e; }
        }
        Note($"salute camera: smoke across its view {clearest:F2}");
        yield return Cinematic(T(6.0f, 4.5f), Loc.T("تحية من الأرض للجو — نسور سلاح الجو الليبي فوق المغاوير", "A salute from the ground to the sky - the Libyan Air Force over the commandos"), u =>
        {
            float k = Mathf.Lerp(0.30f, 0.70f, u);
            jets[0].Fly(Vector3.Lerp(a0, a1, k), ahead); jets[1].Fly(Vector3.Lerp(a0, a1, k - 0.025f) - side * 28f + Vector3.up * 6f, ahead);
            var eye = saluteEye;
            float up = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.25f, 0.6f, u));
            var look = Vector3.Lerp(crowd + Vector3.up * 1.6f, jets[0].transform.position, up);
            return (eye, look, Mathf.Lerp(55f, 36f, up));          // the lens closes on the jets as the view goes up to them
        }, "support_salute", new CineOpts { lag = 0.2f, hand = 0.3f });
        foreach (var j in jets) j.gameObject.SetActive(false);

        // 2. the dive: the lead comes down through the sound barrier onto the rear
        LullAt = -1;
        for (int pass = 0; pass < 2; pass++)
        {
            var jet = jets[pass]; jet.gameObject.SetActive(true);
            var mine = targets.Where((x, i) => i % 2 == pass).ToList(); if (mine.Count == 0) mine = targets;
            var aimC = mine.Aggregate(Vector3.zero, (a, b) => a + b.p) / mine.Count;
            var from = aimC - ahead * 1500f + side * (pass == 0 ? 160f : -160f) + Vector3.up * 620f;
            var release = aimC - ahead * 380f + Vector3.up * 200f;
            var pullOut = aimC + ahead * 500f + Vector3.up * 420f;
            bool cine = pass == 0;
            var diveCam = Vector3.Lerp(from, release, 0.8f) - side * 55f - Vector3.up * 16f;
            float dur = T(5.5f, 4.0f); bool boomed = false, dropped = false;
            System.Func<float, (Vector3, Vector3, float)> shot = u =>
            {
                var p = u < 0.72f ? Vector3.Lerp(from, release, Mathf.Pow(u / 0.72f, 0.85f)) : Vector3.Lerp(release, pullOut, (u - 0.72f) / 0.28f);
                var dir = u < 0.72f ? (release - from).normalized : (pullOut - release).normalized;
                jet.Fly(p, dir);
                // the sound barrier: the cone round it and the double crack at the moment it goes through
                bool cone = u > 0.40f && u < 0.70f; jet.Vapour(cone);
                if (!boomed && u > 0.42f) { boomed = true; SupportAudio.Play(SupportAudio.Boom, p, 1f, 1f, 2000f, 1f); CombatFx.Shake(1.6f, 1.2f); AirCine.Jolt(0.6f); Booms++; }
                if (!dropped && u > 0.72f) { dropped = true; jet.Drop(mine.Select(x => x.p).ToList()); BombsDropped += mine.Count; }
                // the camera: an operator on a fixed point beside the dive line, a little under it, on a long lens -
                // the jet far up against the sky, coming down at him, the lens opening as it nears, the pass (the
                // speed is in how fast the view has to swing), then it going away onto the town; then hard on the
                // targets. (Behind it from above, as it was, the ground below was the flat edge of the map.)
                Vector3 eye = u < 0.72f ? diveCam : aimC - ahead * 160f + Vector3.up * 40f + side * 60f;      // abeam: the cone seen side on
                Vector3 look = u < 0.72f ? p + dir * 4f : aimC + Vector3.up * 6f;
                float d = Vector3.Distance(eye, p);
                return (eye, look, u < 0.72f ? Mathf.Clamp(2f * Mathf.Atan(34f / d) * Mathf.Rad2Deg, 9f, 55f) : 40f);
            };
            if (cine) yield return Cinematic(dur, Loc.T("الطائرة تخترق حاجز الصوت وتنقضّ على إمدادات العدو وغرف عملياته", "The jet goes through the sound barrier and dives on the enemy's supplies and operations rooms"), u => shot(u), "support_dive", new CineOpts { lag = 0.12f, hand = 0.18f });
            else { float t = 0; while (t < dur) { t += Time.deltaTime; shot(t / dur); yield return null; } }
            if (cine) yield return Cinematic(T(4.0f, 3.0f), Loc.T("انفجارات هائلة في مؤخرة العدو — مخازن الذخيرة تنفجر", "Huge blasts in the enemy's rear - the ammunition goes up"), u =>
            {
                jet.Fly(Vector3.Lerp(pullOut, pullOut + ahead * 1400f + Vector3.up * 500f, u), ahead);
                // a slow push in on the fires from the high ground, the view rising with the smoke; the blasts jolt it
                float push = Mathf.SmoothStep(0, 1, u);
                return (aimC - ahead * Mathf.Lerp(165f, 140f, push) + Vector3.up * Mathf.Lerp(40f, 34f, push) + side * Mathf.Lerp(58f, 50f, push), aimC + Vector3.up * (6f + u * 10f), 42f);
            }, "support_strike", new CineOpts { lag = 0.25f, hand = 0.3f });
            jet.gameObject.SetActive(false);
            if (pass == 0)
                TacticalHud.PostRadio(lead, Loc.T("أصبنا مخازن الذخيرة وغرفة العمليات… الأهداف دُمّرت. صقر اثنان، الدور عليك.", "Ammunition dumps and the operations room hit... targets destroyed. Falcon Two, your turn."), 0.9f);
            yield return new WaitForSeconds(T(5f, 1.5f));
        }
        foreach (var j in jets) if (j) Destroy(j.gameObject, 1f);
        TacticalHud.PostRadio(wing, Loc.T("الأهداف الخلفية مدمّرة بالكامل… عائدون إلى القاعدة. الله معكم.", "The rear targets are wiped out... returning to base. God be with you."), 0.95f);
        yield return new WaitForSeconds(T(3f, 1f));
        TacticalHud.PostRadio(Loc.T("اللواء ونيس بوخمادة", "Maj. Gen. Wanis Bukhamada"), Loc.T("العدو مرتبك بعد الضربة الجوية — تقدّموا بحذر وصفّوا ما تبقى!", "The enemy is reeling after the strike - advance carefully and clear what's left!"));
        Now = Phase.Lull; LullAt = Time.time;
        Note($"strikes done: bombs {BombsDropped}, targets hit {TargetsHit}, killed {StrikeKills}; the lull begins");
    }

    struct RearTarget { public Vector3 p; public int kind; }
    // kind: 0 ammunition, 1 supplies, 2 operations room, 3 sniper post, 4 armour / a truck
    List<RearTarget> RearTargets(Vector3 ahead, Vector3 side)
    {
        var list = new List<RearTarget>();
        var md = MissionDirector.Active; float myProg = md ? md.Progress(player.position) : 0;
        foreach (var e in EnemyAI.All) if (e && !e.IsDead && e.Posted && Vector3.Distance(e.transform.position, player.position) > 65f && list.Count < 2) list.Add(new RearTarget { p = e.transform.position, kind = 3 });
        foreach (var t in Technical.All) if (t && !t.Out && Vector3.Distance(t.transform.position, player.position) > 65f && list.Count < 3) list.Add(new RearTarget { p = t.transform.position, kind = 4 });
        // the depots: further along the axis, in the open, on the ground
        float[] fwd = { 105f, 130f, 92f, 150f }; float[] off = { -30f, 22f, 45f, -8f }; int[] kinds = { 0, 1, 2, 0 };
        for (int i = 0; i < 4 && list.Count < 5; i++)
        {
            var q = player.position + ahead * fwd[i] + side * off[i];
            if (NavMesh.SamplePosition(q, out var nh, 25f, NavMesh.AllAreas) && Vector3.Distance(nh.position, player.position) > 70f) q = nh.position;
            else if (Physics.Raycast(q + Vector3.up * 80f, Vector3.down, out var h, 200f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) q = h.point;
            if (Vector3.Distance(q, player.position) < 70f) continue;
            list.Add(new RearTarget { p = q, kind = kinds[i] });
        }
        return list;
    }

    readonly List<GameObject> depots = new();
    // what the jets are coming for, so it can be seen going up: stacks of ammunition boxes, sacks and drums, the
    // operations room's tent and its aerial
    void Depot(Vector3 p, int kind)
    {
        if (kind >= 3) return;
        var root = new GameObject(kind == 0 ? "enemy ammunition dump" : kind == 1 ? "enemy supplies" : "enemy operations room");
        root.transform.position = p; depots.Add(root);
        var box = Rp.Lit("Depot ammo box", new Color(0.26f, 0.29f, 0.17f), 0.1f, 0.3f); var sack = Rp.Lit("Depot sacks", new Color(0.62f, 0.55f, 0.40f), 0f, 0.15f);
        var drum = Rp.Lit("Depot drum", new Color(0.18f, 0.24f, 0.30f), 0.4f, 0.35f); var tent = Rp.Lit("Depot tent", new Color(0.42f, 0.38f, 0.26f), 0f, 0.1f);
        for (int i = 0; i < (kind == 2 ? 3 : 9); i++)
        {
            var at = new Vector3((i % 3 - 1) * 0.9f, 0.25f + (i / 3) * 0.5f, (i % 2) * 0.6f);
            var g = GameObject.CreatePrimitive(kind == 1 && i % 2 == 0 ? PrimitiveType.Cylinder : PrimitiveType.Cube); Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(root.transform, false); g.transform.localPosition = at; g.transform.localRotation = Quaternion.Euler(0, Random.Range(-12f, 12f), 0);
            g.transform.localScale = kind == 1 && i % 2 == 0 ? new Vector3(0.6f, 0.45f, 0.6f) : new Vector3(0.8f, 0.45f, 0.5f);
            g.GetComponent<MeshRenderer>().sharedMaterial = kind == 0 ? box : i % 2 == 0 ? drum : sack;
        }
        if (kind == 2)
        {
            var t = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(t.GetComponent<Collider>()); t.transform.SetParent(root.transform, false);
            t.transform.localPosition = new Vector3(0, 1.2f, 2.4f); t.transform.localScale = new Vector3(4.2f, 2.4f, 3.2f); t.GetComponent<MeshRenderer>().sharedMaterial = tent;
            var a = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Destroy(a.GetComponent<Collider>()); a.transform.SetParent(root.transform, false);
            a.transform.localPosition = new Vector3(1.8f, 3.6f, 2.4f); a.transform.localScale = new Vector3(0.04f, 2.4f, 0.04f); a.GetComponent<MeshRenderer>().sharedMaterial = drum;
        }
    }

    /// <summary>A bomb lands: the huge blast, the ground shaking even at the squad, the dump going up after it.</summary>
    public void BombHit(Vector3 p)
    {
        StrikePoints.Add(p); LastStrike = p;
        int before = EnemyAI.All.Count(e => e && !e.IsDead);
        foreach (var t in Technical.All) if (t && !t.Out && Vector3.Distance(t.transform.position, p) < 16f) { var hp = t.GetComponentInChildren<Damageable>(); if (hp) hp.Hit(5000f, p, Vector3.up); }
        EnemyThreats.Blast(p, 16f, 400f, 80f, null, BlastKind.Airstrike);      // its rolling thunder is in the recording
        StrikeKills += Mathf.Max(0, before - EnemyAI.All.Count(e => e && !e.IsDead));
        float d = player ? Vector3.Distance(player.position, p) : 999f;
        CombatFx.Shake(Mathf.Lerp(5.5f, 1.8f, Mathf.InverseLerp(40f, 220f, d)), 1.6f);
        var cm = Camera.main; if (cm) AirCine.Jolt(Mathf.Lerp(0.7f, 0.15f, Mathf.InverseLerp(60f, 320f, Vector3.Distance(cm.transform.position, p))));   // a shot running: its operator feels it
        GameObject dump = null; foreach (var g in depots) if (g && Vector3.Distance(g.transform.position, p) < 20f) { dump = g; break; }
        if (dump) { TargetsHit++; StartCoroutine(Secondaries(dump)); }
        else if (Vector3.Distance(p, player.position) > 30f) TargetsHit++;
    }

    IEnumerator Secondaries(GameObject dump)
    {
        var p = dump.transform.position; Destroy(dump, 0.05f);
        for (int i = 0; i < 4; i++)
        {
            yield return new WaitForSeconds(Random.Range(0.5f, 1.4f));
            var q = p + new Vector3(Random.Range(-6f, 6f), 0.5f, Random.Range(-6f, 6f));
            CombatFx.Explosion(q, 1.6f); CombatAudio.Explosion(q);
            for (int k = 0; k < 6; k++) CombatFx.Tracer(q, q + (Random.onUnitSphere + Vector3.up * 1.4f).normalized * Random.Range(12f, 30f), false, true);   // rounds cooking off
        }
    }

    // ============================================================ the cinematics ============================================================
    public static bool Cine { get; private set; }
    // o: the air shots' operator and look (AirCine); none: the camera put exactly where 'at' says, as before
    IEnumerator Cinematic(float secs, string line, System.Func<float, (Vector3 pos, Vector3 look, float fov)> at, string shot, CineOpts o = null)
    {
        var cam = Camera.main; if (!cam) { float t0 = 0; while (t0 < secs) { t0 += Time.deltaTime; at(t0 / secs); yield return null; } yield break; }
        while (MissionDirector.CineCam || MountedGun.Cine || DiverIntro.Running) yield return null;
        Cine = true; MissionDirector.CineCam = true; MissionDirector.CineCaption(line);
        bool hold0 = ThirdPersonCamera.Hold; ThirdPersonCamera.Hold = true;
        bool inv0 = ph && ph.invulnerable; if (ph) ph.invulnerable = true;
        bool pf = pc && pc.frozen, wf = wc && wc.frozen; if (pc) pc.frozen = true; if (wc) wc.frozen = true;
        var eyePos = cam.transform.position; var eyeRot = cam.transform.rotation; float fov0 = cam.fieldOfView;
        var vm = wc ? wc.View : null; bool vmShown = vm && vm.visible; if (vm) vm.visible = false;
        float t = 0; bool snapped = false;
        if (o != null) o.name = shot;
        var op = o != null ? AirCine.Begin(cam, o) : null;
        while (t < secs)
        {
            var k = UnityEngine.InputSystem.Keyboard.current; if (k != null && (k.spaceKey.wasPressedThisFrame || k.enterKey.wasPressedThisFrame)) { while (t < secs) { t += 0.05f; at(Mathf.Min(1f, t / secs)); } break; }
            t += Time.deltaTime; var a = at(Mathf.Min(1f, t / secs));
            if (op) op.Step(a.pos, a.look, a.fov, Time.deltaTime);
            else
            {
                var dir = a.look - a.pos; if (dir.sqrMagnitude < 1e-4f) dir = Vector3.forward;
                cam.transform.SetPositionAndRotation(a.pos, Quaternion.LookRotation(dir)); cam.fieldOfView = a.fov;
            }
            if (!snapped && t > secs * 0.55f) { snapped = true; ShotTaken?.Invoke(shot); }
            yield return null;
        }
        if (op) op.End();
        cam.transform.SetPositionAndRotation(eyePos, eyeRot); cam.fieldOfView = fov0;
        if (vm) vm.visible = vmShown;
        if (ph) ph.invulnerable = inv0; if (pc) pc.frozen = pf; if (wc) wc.frozen = wf;
        ThirdPersonCamera.Hold = hold0; MissionDirector.CineCam = false; MissionDirector.CineCaption(""); Cine = false;
    }
    /// <summary>The probe's hook: called once in the middle of each cinematic shot, with its name.</summary>
    public static System.Action<string> ShotTaken;
}

// ===================================================================================================================
// The BTR on the ground: drives up, stops, drops its men, fights with the 2A42 and the coaxial PKT; burns when hit.
// ===================================================================================================================
public class BtrUnit : MonoBehaviour
{
    public GunFactory.BtrBuilt Built { get; private set; }
    public bool Stopped { get; private set; }
    public bool Wrecked { get; private set; }
    /// <summary>Its men out and carried out of the open: from now it is fighting where it stands.</summary>
    public bool Ready; public bool Advancing { get; private set; }
    public Vector3 StopPoint => stop;
    bool entered;
    BattleSupport boss; NavMeshAgent agent; Vector3 stop; Quaternion stopRot; bool drive;
    AudioSource engine; float yaw, pitch, nextBurst, nextCoax; int burstLeft; float burstGap; Vector3 aimAt; bool atFacade; EnemyAI target;
    float arriveBy, accS, lastSigned; VehicleCrush crush;

    public void Init(BattleSupport b, Vector3 stopAt, Quaternion stopRotation, bool driveIn)
    {
        boss = b; stop = stopAt; stopRot = stopRotation; drive = driveIn;
        Built = GunFactory.Btr(transform);
        // its body for rounds and for the men to keep out of: the hull, the turret
        var col = new GameObject("Body collider"); col.transform.SetParent(transform, false);
        // (the Meshy model's measured off it: hull and turret)
        Bounds hull = Built.measured ? Built.hullBox : new Bounds(new Vector3(0, 1.30f, 0.05f), new Vector3(3.0f, 1.5f, 7.6f));
        Bounds tur = Built.measured ? Built.turretBox : new Bounds(new Vector3(0, 2.20f, 0.30f), new Vector3(1.7f, 0.5f, 2.0f));
        var bc = col.AddComponent<BoxCollider>(); bc.center = hull.center; bc.size = hull.size;
        var tc = col.AddComponent<BoxCollider>(); tc.center = tur.center; tc.size = tur.size;
        var obs = gameObject.AddComponent<NavMeshObstacle>(); obs.carving = false; obs.shape = NavMeshObstacleShape.Box;
        obs.center = new Vector3(0, (hull.max.y + 0.05f) * 0.5f, hull.center.z); obs.size = new Vector3(hull.size.x, hull.max.y - 0.05f, hull.size.z); obs.enabled = !drive;
        engine = SupportAudio.Loop(gameObject, SupportAudio.Diesel, 0.85f, 18f, 500f);
        if (drive)
        {
            agent = gameObject.AddComponent<NavMeshAgent>();
            agent.speed = 7.5f; agent.acceleration = 3.2f; agent.angularSpeed = 55f; agent.radius = 1.6f; agent.height = 2.6f; agent.stoppingDistance = 1.0f; KeepOffCover(agent);
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance; agent.autoBraking = true;
            agent.Warp(transform.position); agent.SetDestination(stop);
            arriveBy = Time.time + 32f;
        }
        else { transform.SetPositionAndRotation(stop, stopRot); Arrive(); }
        NoClip.ForVehicle(gameObject, Built.turret); crush = GetComponent<VehicleCrush>();
        VehicleWheels.Attach(gameObject, Built.root, Built.wheels, 0.18f, 26f);          // its eight wheels: the roll, the front two axles' steer, on the ground
        // silent until its entry: the shot of it rolling up is when it opens fire
        nextBurst = nextCoax = Time.time + 999f;
        if (!drive) { entered = true; boss.StartCoroutine(boss.BtrEntry(this)); }
    }

    /// <summary>The street pack's cover (CityDetail.StreetPack) lies in the walkable map's "Cover" area, a band 2 m
    /// round each piece: the hull keeps out of it unless there is no other way (a man's shortest way squeezes between
    /// two barriers, where the hull would stall against them).</summary>
    static void KeepOffCover(NavMeshAgent a) { a.SetAreaCost(3, 100f); }

    void Arrive()
    {
        if (Stopped) return;
        Stopped = true;
        if (agent) { agent.isStopped = true; agent.enabled = false; }
        var obs = GetComponent<NavMeshObstacle>(); if (obs) obs.enabled = true;
        StartCoroutine(boss.Deploy(this));
    }

    void Update()
    {
        if (Wrecked) return;
        float dt = Time.deltaTime;
        // the drive: the engine labouring up, the wheels turning
        float speed = agent && agent.enabled ? agent.velocity.magnitude : 0f;
        if (!Stopped && agent && agent.enabled)
        {
            bool there = !agent.pathPending && agent.remainingDistance < 2.0f;
            if (!entered && !agent.pathPending && agent.remainingDistance < 24f) { entered = true; boss.StartCoroutine(boss.BtrEntry(this)); }
            if (there || Time.time > arriveBy) Arrive();
        }
        if (engine) { engine.pitch = Mathf.Lerp(engine.pitch, 0.78f + Mathf.Clamp01(speed / 7f) * 0.45f, dt * 2f); engine.volume = Mathf.Lerp(engine.volume, 0.65f + Mathf.Clamp01(speed / 7f) * 0.35f, dt * 2f); }
        // the hull on its springs: the nose up as it pulls away, down as it brakes (backing, the other way round)
        float signed = Advancing ? (agent && agent.enabled ? Vector3.Dot(agent.velocity, transform.forward) : crush ? crush.RamSpeed : 0f) : 0f;
        accS = Mathf.Lerp(accS, (signed - lastSigned) / Mathf.Max(dt, 1e-3f), dt * 4f); lastSigned = signed;
        if (Stopped && Built.body) Built.body.localRotation = Quaternion.Slerp(Built.body.localRotation, Quaternion.Euler(Mathf.Clamp(-accS * 0.9f, -1.8f, 2.4f), 0, 0), dt * 3f);
        Fight(dt);
    }

    // the 30 mm: slow, spaced, heavy - three to five rounds a burst a quarter-second apart, at the nearest of the enemy
    // it can see, or at the face of a big building they fire from; the coaxial PKT at men close in
    void Fight(float dt)
    {
        float now = Time.time;
        if (!Stopped && now < nextBurst) { AimTurret(dt); return; }
        if (burstLeft <= 0 && now >= nextBurst)
        {
            target = PickTarget(out aimAt, out atFacade);
            if (!target && !atFacade && suppress)
            {
                // nobody in sight: suppressing fire on the nearest of them, at the cover he is behind
                var e = EnemyAI.All.Where(x => x && !x.IsDead && Vector3.Distance(x.transform.position, transform.position) < 260f).OrderBy(x => Vector3.Distance(x.transform.position, transform.position)).FirstOrDefault();
                if (e) { aimAt = e.transform.position + Vector3.up * 1.0f; atFacade = true; }
            }
            if (target || atFacade) { burstLeft = Random.Range(3, 6); burstGap = 0; }
            nextBurst = now + Random.Range(2.6f, 4.2f);
        }
        if (target && !target.IsDead) aimAt = target.transform.position + Vector3.up * 1.0f;
        bool onIt = AimTurret(dt);
        if (burstLeft > 0 && onIt)
        {
            burstGap -= dt;
            if (burstGap <= 0) { burstGap = 0.27f; burstLeft--; Cannon(); }
        }
        if (now >= nextCoax && burstLeft <= 0)
        {
            nextCoax = now + Random.Range(1.6f, 3.2f);
            var e = EnemyAI.All.Where(x => x && !x.IsDead && Vector3.Distance(x.transform.position, transform.position) < 75f).OrderBy(x => Vector3.Distance(x.transform.position, transform.position)).FirstOrDefault();
            if (e && Sees(e.transform.position + Vector3.up)) StartCoroutine(Coax(e));
        }
    }

    /// <summary>The gun free: its first burst after this many seconds.</summary>
    bool suppress;
    public void OpenFire(float after) { if (Wrecked) return; suppress = true; nextBurst = Mathf.Min(nextBurst, Time.time + after); nextCoax = Mathf.Min(nextCoax, Time.time + after + 1.5f); }

    /// <summary>Roll forward to 'to' at a walking pace, the gun still working, then stop again.</summary>
    public IEnumerator Advance(Vector3 to, float speed)
    {
        Advancing = true;
        var obs = GetComponent<NavMeshObstacle>(); if (obs) obs.enabled = false;
        if (!agent) agent = gameObject.AddComponent<NavMeshAgent>();
        agent.enabled = true; agent.radius = 1.6f; agent.height = 2.6f; agent.angularSpeed = 25f; agent.acceleration = 0.9f; agent.speed = speed; agent.stoppingDistance = 0.8f; agent.autoBraking = true; KeepOffCover(agent);
        agent.obstacleAvoidanceType = ObstacleAvoidanceType.NoObstacleAvoidance;
        agent.Warp(transform.position); agent.isStopped = false; agent.SetDestination(to);
        float t0 = Time.time, limit = Vector3.Distance(transform.position, to) / speed + 10f;
        while (!Wrecked && Time.time - t0 < limit)
        {
            if (!agent.pathPending && agent.remainingDistance < 1.0f) break;
            yield return null;
        }
        if (agent && agent.enabled) { agent.isStopped = true; agent.enabled = false; }
        if (obs) obs.enabled = true;
        Advancing = false;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Under fire it does not sit still: from where it settled with its men (the centre of its ground) it changes
    // position east, west and south in turn - 12 to 20 m each leg, a few seconds' halt between, the 30 mm and the
    // coax working the whole time. Its ground: 30 m round the centre, never forward of it toward the enemy, every
    // leg a clear place for the hull (Clearance) the walk map reaches by a short road; it waits for a man in its
    // way; backing (the place behind it) it keeps its bow to the enemy. Where the low wall round the lighthouse
    // field stands across a leg and the walk map has no short way round, it goes straight through it (VehicleDrive.Ram).
    // ---------------------------------------------------------------------------------------------------------
    public const float AreaRadius = 30f;
    public Vector3 AreaCentre { get; private set; }
    public static int Legs, LegsEast, LegsWest, LegsSouth, LegsSkipped, LegsRam; public static float Farthest, LegSeconds; public static string LegLog = "";
    Coroutine manoeuvre; bool hold;
    public void StartManoeuvre()
    {
        if (Wrecked || manoeuvre != null) return;
        AreaCentre = transform.position; Legs = LegsEast = LegsWest = LegsSouth = LegsSkipped = LegsRam = 0; Farthest = 0; LegSeconds = 0; LegLog = "";
        manoeuvre = StartCoroutine(Manoeuvre());
    }
    public void HoldStill() { hold = true; if (agent && agent.enabled && agent.isOnNavMesh) agent.isStopped = true; }

    IEnumerator Manoeuvre()
    {
        bool fast = BattleSupport.ProbeFast;
        var legs = new[] { (Vector3.right, "east", "شرقاً"), (Vector3.left, "west", "غرباً"), (Vector3.back, "south", "جنوباً") };
        float radioAt = -99f; int k = 0;
        yield return new WaitForSeconds(fast ? 2f : Random.Range(4f, 6f));
        while (!Wrecked && !hold)
        {
            bool went = false;
            for (int tries = 0; tries < legs.Length && !went && !hold && !Wrecked; tries++, k++)
            {
                var (dir, en, ar) = legs[k % legs.Length];
                if (!Plan(AreaCentre + dir * Random.Range(12f, 20f), out var to, out bool ram)) { LegsSkipped++; LegLog += $"{en}: no room; "; continue; }
                if (Time.time - radioAt > 14f)
                {
                    radioAt = Time.time;
                    TacticalHud.PostRadio(Loc.T("قائد الناقلة", "BTR commander"), Loc.T($"نغيّر الموقع {ar}! ابتعدوا عن العجلات — المدفع يواصل!", $"Changing position, {en}! Clear of the wheels - the gun keeps firing!"));
                }
                float t0 = Time.time; var from = transform.position;
                Advancing = true;
                if (ram) { LegsRam++; yield return VehicleDrive.Ram(transform, agent, to, 5.5f, BattleSupport.BtrHalf.z, BattleSupport.BtrHalf.x, () => hold || Wrecked); }
                else yield return Drive(to, fast ? 5f : 4.2f);
                Advancing = false;
                var obs = GetComponent<NavMeshObstacle>(); if (obs) obs.enabled = true;
                float moved = Vector3.Distance(from, transform.position);
                Farthest = Mathf.Max(Farthest, Vector3.Distance(new Vector3(transform.position.x, 0, transform.position.z), new Vector3(AreaCentre.x, 0, AreaCentre.z)));
                LegSeconds += Time.time - t0;
                if (moved > 5f)
                {
                    Legs++; went = true;
                    if (en == "east") LegsEast++; else if (en == "west") LegsWest++; else LegsSouth++;
                }
                LegLog += $"{en}{(ram ? " (through the wall)" : "")}: {moved:F0} m in {Time.time - t0:F0} s; ";
            }
            if (!went) { yield return new WaitForSeconds(4f); continue; }
            yield return new WaitForSeconds(fast ? 2.5f : Random.Range(5f, 8f));
        }
    }

    /// <summary>A place for the hull near 'want', inside its ground, reached by a short road (or straight through the low wall).</summary>
    bool Plan(Vector3 want, out Vector3 to, out bool ram)
    {
        to = want; ram = false;
        if (!NavMesh.SamplePosition(want, out var nh, 5f, NavMesh.AllAreas)) return false;
        to = nh.position; var rot = transform.rotation;
        if (!Clearance.Find(ref to, ref rot, BattleSupport.BtrHalf, BattleSupport.BtrCentre, transform, 5f)) return false;
        var flat = new Vector3(to.x - AreaCentre.x, 0, to.z - AreaCentre.z);
        if (flat.magnitude > AreaRadius) return false;
        // never forward of its ground toward the enemy (the axis of the attack), never on to a man of ours
        var md = MissionDirector.Active; var ahead = md ? md.LighthouseAt - md.StartGround : transform.forward; ahead.y = 0;
        if (ahead.sqrMagnitude > 0.01f && Vector3.Dot(flat, ahead.normalized) > 14f) return false;
        foreach (var m in SquadManager.Mates) if (m && Vector3.Distance(m.transform.position, to) < 5f) return false;
        foreach (var m in SquadManager.Troopers) if (m && Vector3.Distance(m.transform.position, to) < 4f) return false;
        var pc = FindFirstObjectByType<PlayerController>(); if (pc && Vector3.Distance(pc.transform.position, to) < 6f) return false;
        float straight = Vector3.Distance(new Vector3(transform.position.x, 0, transform.position.z), new Vector3(to.x, 0, to.z));
        var path = new NavMeshPath();
        bool road = NavMesh.CalculatePath(transform.position, to, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete;
        if (road)
        {
            float len = 0; for (int i = 1; i < path.corners.Length; i++) len += Vector3.Distance(path.corners[i - 1], path.corners[i]);
            foreach (var c in path.corners) if (new Vector3(c.x - AreaCentre.x, 0, c.z - AreaCentre.z).magnitude > AreaRadius + 6f) road = false;
            if (len > straight * 1.7f + 4f) road = false;
        }
        if (road) return true;
        // the low wall across it, and level ground: through it, if it can gather speed first and has its bow that way
        var dir = to - transform.position; dir.y = 0;
        if (Vector3.Angle(transform.forward, dir) > 60f) return false;
        ram = LowWall.Crossing(transform.position, to, BattleSupport.BtrHalf.x, transform, out float first) > 0 && first > BattleSupport.BtrHalf.z + 2.5f;
        return ram;
    }

    /// <summary>On the walk map to 'to': slow into the turns, the hull swung round no faster than it can, backing when the place is behind it.</summary>
    IEnumerator Drive(Vector3 to, float top)
    {
        var obs = GetComponent<NavMeshObstacle>(); if (obs) obs.enabled = false;
        if (!agent) agent = gameObject.AddComponent<NavMeshAgent>();
        agent.enabled = true; agent.radius = 1.6f; agent.height = 2.6f; agent.angularSpeed = 30f; agent.acceleration = 1.8f; agent.speed = top; agent.stoppingDistance = 1.0f; agent.autoBraking = true; KeepOffCover(agent);
        agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance; agent.avoidancePriority = 10;
        agent.Warp(transform.position); agent.updateRotation = false; agent.isStopped = false; agent.SetDestination(to);
        bool reverse = Vector3.Dot((to - transform.position).normalized, transform.forward) < -0.3f;
        float t0 = Time.time, limit = Vector3.Distance(transform.position, to) / top * 2.5f + 10f;
        while (!Wrecked && !hold && Time.time - t0 < limit)
        {
            float dt = Time.deltaTime;
            if (!agent.pathPending && agent.remainingDistance < 1.2f) break;
            bool man = VehicleDrive.ManAhead(transform, BattleSupport.BtrHalf.z, BattleSupport.BtrHalf.x, 4f, reverse);
            agent.isStopped = man; if (man) ManBrakes++;
            var v = agent.desiredVelocity; v.y = 0;
            if (v.sqrMagnitude > 0.04f)
            {
                var want = reverse ? -v : v;
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(want), 30f * dt);
                // slow while the hull is still swinging on to the way it is going: no crabbing sideways
                float off = Vector3.Angle(transform.forward, want);
                agent.speed = top * Mathf.Lerp(1f, 0.12f, Mathf.InverseLerp(8f, 70f, off));
            }
            yield return null;
        }
        if (agent && agent.enabled) { agent.isStopped = true; agent.enabled = false; }
    }
    public static int ManBrakes;

    bool AimTurret(float dt)
    {
        var local = Built.body.InverseTransformPoint(aimAt) - Built.turret.localPosition;
        float wantYaw = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, wantPitch = Mathf.Clamp(Mathf.Atan2(local.y - 0.26f, new Vector2(local.x, local.z).magnitude) * Mathf.Rad2Deg, -4f, 60f);
        yaw = Mathf.MoveTowardsAngle(yaw, wantYaw, 38f * dt); pitch = Mathf.MoveTowards(pitch, wantPitch, 25f * dt);
        Built.turret.localRotation = Quaternion.Euler(0, yaw, 0); Built.cradle.localRotation = Quaternion.Euler(-pitch, 0, 0);
        return Mathf.Abs(Mathf.DeltaAngle(yaw, wantYaw)) < 2.5f && Mathf.Abs(pitch - wantPitch) < 2.5f;
    }

    bool Sees(Vector3 p)
    {
        var from = Built.eye.position;
        foreach (var h in Physics.RaycastAll(from, (p - from).normalized, Vector3.Distance(from, p) - 1.2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            if (!h.collider.transform.IsChildOf(transform) && !NoClip.IsMan(h.collider)) return false;
        return true;
    }

    EnemyAI PickTarget(out Vector3 at, out bool facade)
    {
        facade = false; at = transform.position + transform.forward * 50f;
        EnemyAI best = null; float bd = 1e9f;
        foreach (var e in EnemyAI.All)
        {
            if (!e || e.IsDead) continue; float d = Vector3.Distance(e.transform.position, transform.position);
            if (d > 230f || d < 8f || d >= bd) continue;
            if (!Sees(e.transform.position + Vector3.up)) continue;
            bd = d; best = e;
        }
        if (best) { at = best.transform.position + Vector3.up; return best; }
        // nobody in the open: the face of a big building ahead, where they fire from (the owner: "it shells the big facades")
        var fwd = transform.forward;
        for (int i = 0; i < 8; i++)
        {
            var dir = Quaternion.Euler(Random.Range(-8f, 18f) * -1f, Random.Range(-55f, 55f), 0) * fwd;
            if (Physics.Raycast(Built.eye.position, dir, out var h, 180f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && h.distance > 25f && !h.collider.attachedRigidbody)
            {
                var top = h.collider.bounds.max.y;
                if (top - transform.position.y > 6f && Mathf.Abs(h.normal.y) < 0.4f) { facade = true; at = h.point; return null; }
            }
        }
        return null;
    }

    void Cannon()
    {
        var mz = Built.muzzle; var dir = mz.forward;
        var aim = aimAt + Random.insideUnitSphere * (atFacade ? 0.8f : 1.2f);
        dir = (aim - mz.position).normalized;
        BattleSupport.BtrRounds++; if (atFacade) BattleSupport.BtrFacadeRounds++;
        CombatFx.Muzzle(mz.position, dir, true, false);
        if (!WarAudio.Fire(WarAudio.Gun.Cannon30, mz.position, false)) SupportAudio.Play(SupportAudio.Cannon, mz.position, 1f, Random.Range(0.96f, 1.04f), 30f);   // the 2A42
        // the gun's kick through the hull
        Built.body.localRotation = Quaternion.Euler(-0.5f, 0, Random.Range(-0.25f, 0.25f));
        bool met = Physics.Raycast(mz.position, dir, out var h, 300f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        var end = met ? h.point : mz.position + dir * 300f;
        CombatFx.Tracer(mz.position, end, false, true);
        if (met)
        {
            if (CarDamage.Hit(h, dir, true) == CarDamage.None) CombatFx.Impact(h, dir, true);
            // the high-explosive round: a small burst where it lands - men within two metres or so
            if (BattleSupport.BtrRounds % 2 == 0 || atFacade) { CombatFx.Explosion(end - dir * 0.3f, 1.5f); CombatAudio.Blast(end, BlastKind.Cannon30mm); }
            for (int i = EnemyAI.All.Count - 1; i >= 0; i--)
            {
                var e = EnemyAI.All[i]; if (!e || e.IsDead) continue;
                float d = Vector3.Distance(e.transform.position + Vector3.up, end);
                if (d < 2.6f) { e.Hit(Mathf.Lerp(140f, 40f, d / 2.6f), e.transform.position + Vector3.up, dir); if (e.IsDead) BattleSupport.BtrKills++; }
            }
        }
    }

    IEnumerator Coax(EnemyAI e)
    {
        for (int i = 0; i < 6 && e && !e.IsDead; i++)
        {
            var from = Built.coax.position; var to = e.transform.position + Vector3.up * 1.1f + Random.insideUnitSphere * 0.7f; var dir = (to - from).normalized;
            BattleSupport.CoaxRounds++;
            CombatFx.Tracer(from, to, false, i % 3 == 0); CombatFx.Muzzle(from, dir, false, false); CombatAudio.Shot(CombatAudio.Pkm, from, false);
            if (Random.value < 0.3f) { e.Hit(30f, to, dir); if (e.IsDead) BattleSupport.BtrKills++; }
            yield return new WaitForSeconds(0.085f);
        }
    }

    /// <summary>A rocket strikes it: the first cripples it, the second finishes it - fire, smoke, the gun silent.</summary>
    public void Hit(bool final)
    {
        if (Wrecked) return;
        CombatFx.Explosion(transform.position + Vector3.up * 1.6f, 1.6f);
        if (!final) { burstLeft = 0; nextBurst = Time.time + 999f; return; }
        Wrecked = true;
        if (engine) engine.Stop();
        TechnicalModel.Burn(transform);
        Built.cradle.localRotation = Quaternion.Euler(6f, 0, 0);
        var fire = gameObject.AddComponent<CarFire>();
    }
}

// ===================================================================================================================
// The Mi-24: flown by script (its nose down into the way it goes, banked into turns), the rotor turning, its gun.
// ===================================================================================================================
public class HeliUnit : MonoBehaviour
{
    public GunFactory.HeliBuilt Built { get; private set; }
    AudioSource rotorSnd, gunSnd; Vector3 vel, lastPos; float rotorA, tailA, bank;

    public void Init()
    {
        Built = GunFactory.Mi24(transform);
        rotorSnd = SupportAudio.Loop(gameObject, SupportAudio.Rotor, 1f, 45f, 1800f, 0.6f);
        gunSnd = SupportAudio.Loop(gameObject, SupportAudio.HeliGun, 0f, 40f, 1500f); gunSnd.Stop();
        lastPos = transform.position;
    }

    void LateUpdate()
    {
        float dt = Mathf.Max(Time.deltaTime, 1e-4f);
        rotorA += 1440f * dt; tailA += 4300f * dt;
        Built.rotor.localRotation = Quaternion.Euler(0, rotorA, 0); Built.tailRotor.localRotation = Quaternion.Euler(tailA, 0, 0);
        vel = Vector3.Lerp(vel, (transform.position - lastPos) / dt, dt * 4f); lastPos = transform.position;
        if (rotorSnd) rotorSnd.pitch = 1f + Mathf.Clamp(vel.magnitude / 120f, 0f, 0.12f);
        Downwash(dt);
    }

    public bool Firing => gunSnd && gunSnd.isPlaying;

    // The rotor's wash where it is low (under ~2 rotor diameters): dust rolling out along the ground, spray off the
    // sea - a few soft puffs, thicker the lower it is, never a wall: it is there for the height, not to hide anything.
    float dustT;
    void Downwash(float dt)
    {
        dustT -= dt; if (dustT > 0) return; dustT = 0.1f;
        const float reach = 40f;
        var from = transform.position - Vector3.up * 0.5f;
        Vector3 g; bool sea;
        if (Physics.Raycast(from, Vector3.down, out var h, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) { g = h.point; sea = g.y < CombatSurface.WaterLevel + 0.2f; }
        else if (from.y - CombatSurface.WaterLevel < reach) { g = new Vector3(from.x, CombatSurface.WaterLevel, from.z); sea = true; }
        else return;
        float k = 1f - Mathf.Clamp01((from.y - g.y) / reach);
        int n = Mathf.RoundToInt(k * k * 8f);
        var col = sea ? new Color32(232, 240, 246, 95) : new Color32(204, 186, 150, 110);
        for (int i = 0; i < n; i++)
        {
            float a = Random.value * 6.2832f; var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            CombatFx.Dust(g + d * Random.Range(2f, 7f) + Vector3.up * 0.3f, d * Random.Range(7f, 13f) * (0.4f + k) + Vector3.up * Random.Range(0.3f, 1.2f), Random.Range(2.5f, 5f), Random.Range(1.4f, 2.4f), col);
        }
    }

    public float Bank { get; private set; }
    public Vector3 Velocity => pv;
    Vector3 pv, pa; bool tracking;
    /// <summary>Put it at p (a point on its flight line) and give it the attitude of its motion: the nose along its track,
    /// or held on 'aim' in an attack run; down with speed and acceleration, up as it slows; banked into its turns.</summary>
    public void Track(Vector3 p, Vector3? aim)
    {
        float dt = Mathf.Max(Time.deltaTime, 1e-4f);
        var v = (p - transform.position) / dt;
        if (!tracking) { tracking = true; pv = v; pa = Vector3.zero; }
        pa = Vector3.Lerp(pa, (v - pv) / dt, Mathf.Clamp01(dt * 2.2f)); pv = Vector3.Lerp(pv, v, Mathf.Clamp01(dt * 7f));
        transform.position = p;
        var hv = new Vector3(pv.x, 0, pv.z); float spd = hv.magnitude;
        var fwd = spd > 4f ? hv / spd : new Vector3(transform.forward.x, 0, transform.forward.z).normalized;
        float pitch;
        var right0 = Vector3.Cross(Vector3.up, fwd);
        float aF = Vector3.Dot(pa, fwd), aL = Vector3.Dot(pa, right0);
        if (aim.HasValue)
        {
            var d = aim.Value - p; var fl = new Vector3(d.x, 0, d.z);
            if (fl.sqrMagnitude > 1f) fwd = Vector3.Slerp(fwd, fl.normalized, 0.85f).normalized;
            pitch = Mathf.Clamp(Mathf.Atan2(-d.y, fl.magnitude) * Mathf.Rad2Deg - 1.5f, -5f, 35f);
        }
        else
        {
            float gamma = Mathf.Atan2(pv.y, Mathf.Max(spd, 1f)) * Mathf.Rad2Deg;
            pitch = Mathf.Clamp(spd * 0.09f, 0f, 7f) + Mathf.Atan2(aF, 9.81f) * Mathf.Rad2Deg * 0.7f - gamma * 0.55f;
            pitch = Mathf.Clamp(pitch, -12f, 16f);
        }
        float bank = Mathf.Clamp(-Mathf.Atan2(aL, 9.81f) * Mathf.Rad2Deg, -50f, 50f);
        Bank = Mathf.Lerp(Bank, bank, Mathf.Clamp01(dt * 3f));
        var q = Quaternion.LookRotation(fwd) * Quaternion.Euler(pitch, 0, Bank);
        transform.rotation = Quaternion.Slerp(transform.rotation, q, Mathf.Clamp01(dt * 4f));
    }

    /// <summary>Put it here, nose along 'fwd', nosed down by 'dive' degrees.</summary>
    public void FlyTo(Vector3 p, Vector3 fwd, float dive)
    {
        transform.position = p; fwd.y = 0; if (fwd.sqrMagnitude < 1e-4f) fwd = transform.forward;
        var flat = Quaternion.LookRotation(fwd.normalized);
        transform.rotation = Quaternion.Slerp(transform.rotation, flat * Quaternion.Euler(dive + Mathf.Clamp(vel.magnitude * 0.18f, 0, 12f), 0, 0), Time.deltaTime * 2.5f);
    }

    /// <summary>Fly toward a point at up to this speed, turning like a helicopter: banked into it.</summary>
    public void FlyTowards(Vector3 p, float speed)
    {
        var d = p - transform.position; float dist = d.magnitude; if (dist < 0.1f) return;
        var step = d / dist * Mathf.Min(dist, speed * Time.deltaTime);
        transform.position += step;
        var flat = new Vector3(d.x, 0, d.z); if (flat.sqrMagnitude < 0.01f) flat = transform.forward;
        float turn = Vector3.SignedAngle(new Vector3(transform.forward.x, 0, transform.forward.z), flat, Vector3.up);
        bank = Mathf.Lerp(bank, Mathf.Clamp(-turn * 0.5f, -25f, 25f), Time.deltaTime * 2f);
        var q = Quaternion.LookRotation(flat.normalized) * Quaternion.Euler(Mathf.Clamp(speed * 0.22f, 0f, 12f), 0, bank);
        transform.rotation = Quaternion.Slerp(transform.rotation, q, Time.deltaTime * 1.4f);
    }

    /// <summary>A burst of the nose gun at a point: the turret swings onto it, tracers, rounds landing round it.</summary>
    public IEnumerator Burst(Vector3 at, float secs)
    {
        float t = 0, next = 0;
        if (gunSnd) { gunSnd.volume = 1f; gunSnd.Play(); }
        while (t < secs)
        {
            t += Time.deltaTime; next -= Time.deltaTime;
            var local = Built.gunYaw.parent.InverseTransformPoint(at) - Built.gunYaw.localPosition;
            Built.gunYaw.localRotation = Quaternion.Euler(0, Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -60f, 60f), 0);
            Built.gunPitch.localRotation = Quaternion.Euler(Mathf.Clamp(-Mathf.Atan2(local.y, new Vector2(local.x, local.z).magnitude) * Mathf.Rad2Deg, -20f, 60f), 0, 0);
            if (next <= 0)
            {
                next = 0.05f; BattleSupport.HeliRounds++;
                var from = Built.gunMuzzle.position; var to = at + new Vector3(Random.Range(-2.5f, 2.5f), 0, Random.Range(-2.5f, 2.5f));
                var dir = (to - from).normalized;
                if (Physics.Raycast(from, dir, out var h, 400f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) { to = h.point; CombatFx.Impact(h, dir, true, true); }
                CombatFx.Tracer(from, to, false, BattleSupport.HeliRounds % 2 == 0); CombatFx.Muzzle(from, dir, true, false);
                for (int i = EnemyAI.All.Count - 1; i >= 0; i--)
                {
                    var e = EnemyAI.All[i]; if (!e || e.IsDead) continue;
                    if (Vector3.Distance(e.transform.position + Vector3.up, to) < 1.6f) { e.Hit(55f, to, dir); if (e.IsDead) BattleSupport.HeliKills++; }
                }
            }
            yield return null;
        }
        if (gunSnd) gunSnd.Stop();
    }
}

// ===================================================================================================================
// A MiG-23: flown on a line by script; its roar; the vapour cone at the sound barrier; its bombs.
// ===================================================================================================================
public class JetUnit : MonoBehaviour
{
    public GunFactory.JetBuilt Built { get; private set; }
    AudioSource roar; float flicker;

    public void Init()
    {
        Built = GunFactory.MiG23(transform);
        roar = SupportAudio.Loop(gameObject, SupportAudio.Jet, 1f, 90f, 4000f, 1f);
    }

    public void Fly(Vector3 p, Vector3 dir)
    {
        transform.position = p; if (dir.sqrMagnitude > 1e-4f) transform.rotation = Quaternion.LookRotation(dir.normalized);
        flicker += Time.deltaTime * 30f;
        if (Built.burner) Built.burner.localScale = new Vector3(1f, 1f, 0.85f + 0.25f * Mathf.PerlinNoise(flicker, 0.3f));
    }

    public void Vapour(bool on)
    {
        if (!Built.vapour) return;
        if (Built.vapour.gameObject.activeSelf != on) Built.vapour.gameObject.SetActive(on);
        if (on) Built.vapour.localScale = Vector3.one * (0.9f + 0.15f * Mathf.PerlinNoise(flicker * 0.5f, 2f));
    }

    /// <summary>Let the bombs go: each falls on its own target.</summary>
    public void Drop(List<Vector3> targets)
    {
        for (int i = 0; i < Built.bombs.Length; i++)
        {
            var b = Built.bombs[i]; if (!b) continue;
            var to = targets[i % targets.Count] + new Vector3(Random.Range(-3f, 3f), 0, Random.Range(-3f, 3f));
            b.SetParent(null, true);
            float secs = 1.6f + i * 0.18f;
            WarAudio.Incoming(to, secs);                  // the whistle, timed to end as it lands
            BattleSupport.Instance.StartCoroutine(Fall(b, to, secs));
        }
    }

    static IEnumerator Fall(Transform b, Vector3 to, float secs)
    {
        var from = b.position; float t = 0;
        while (t < secs && b)
        {
            t += Time.deltaTime; float u = t / secs;
            var p = Vector3.Lerp(from, to, u) + Vector3.up * Mathf.Sin(u * Mathf.PI) * 18f * (1f - u);
            var d = p - b.position; if (d.sqrMagnitude > 1e-4f) b.rotation = Quaternion.LookRotation(d);
            b.position = p; yield return null;
        }
        if (b) Object.Destroy(b.gameObject);
        if (BattleSupport.Instance) BattleSupport.Instance.BombHit(to);
    }
}

// ===================================================================================================================
// The support's sounds, generated (the owner: "search for them, and if they are not found, simulate them"):
//   Cannon  the 2A42: a deep, hard thud and the crack, the slap off the buildings - its rounds a quarter second apart
//   Diesel  the BTR's V8 diesel: the low firing beat, its harmonics, the turbo's whine
//   Rotor   the Hind: the blade slap at five blades to a turn, a heavier beat each turn, the turbines' whine
//   HeliGun the four-barrelled 12.7 mm: a tearing buzz
//   Rocket  the S-8 leaving its pod: the bang and the long hiss
//   Jet     the MiG's roar with the afterburner's crackle (the Doppler of the pass is Unity's)
//   Boom    the sonic boom: the double crack of the N-wave and the rumble after it
//   Rumble  under a bomb: the ground's own long roll
// ===================================================================================================================
public static class SupportAudio
{
    public const int Cannon = 0, Diesel = 1, Rotor = 2, HeliGun = 3, Rocket = 4, Jet = 5, Boom = 6, Rumble = 7;
    static AudioClip[] clips;
    const int Rate = 44100;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { clips = null; }

    public static AudioClip Clip(int id)
    {
        // each made the first time it is wanted, not all eight in one frame (the 30 mm and the bomb's rumble are the
        // ordnance studio's now - WarAudio - and are made only if something still asks for them)
        clips ??= new AudioClip[8];
        if (!clips[id]) clips[id] = id switch
        {
            Cannon => Make("2A42 shot", GenCannon(1.1f, 11)),
            Diesel => Make("BTR diesel", GenDiesel(2f, 12)),
            Rotor => Make("Mi-24 rotor", GenRotor(1.5f, 13)),
            HeliGun => Make("Mi-24 gun", GenHeliGun(0.5f, 14)),
            Rocket => Make("S-8 launch", GenRocket(1.8f, 15)),
            Jet => Make("MiG-23 roar", GenJet(3f, 16)),
            Boom => Make("Sonic boom", GenBoom(3f, 17)),
            _ => Make("Bomb rumble", GenRumble(4f, 18)),
        };
        return clips[id];
    }
    public static int Generated => clips == null ? 0 : clips.Count(c => c);

    static AudioClip Make(string name, float[] d) { var c = AudioClip.Create(name, d.Length, 1, Rate, false); c.SetData(d, 0); return c; }

    static readonly List<AudioSource> pool = new();
    /// <summary>A one-shot in the world.</summary>
    public static void Play(int id, Vector3 p, float vol, float pitch, float minDist, float spread = 0.3f)
    {
        AudioSource s = null;
        foreach (var a in pool) if (a && !a.isPlaying) { s = a; break; }
        if (!s)
        {
            var go = new GameObject("support sound"); Object.DontDestroyOnLoad(go);
            s = go.AddComponent<AudioSource>(); s.playOnAwake = false; s.spatialBlend = 1f; s.rolloffMode = AudioRolloffMode.Logarithmic; s.dopplerLevel = 0f;
            pool.Add(s);
        }
        s.outputAudioMixerGroup = WarAudio.Group(id == Rocket ? "HeavyOrdnance" : "Vehicles");
        s.transform.position = p; s.clip = Clip(id); s.volume = vol * Mathf.Clamp01(CombatAudio.ExplosionLevel); s.pitch = pitch;
        s.minDistance = minDist; s.maxDistance = Mathf.Max(minDist * 40f, 1500f); s.spread = spread * 180f; s.Play();
    }

    /// <summary>A loop that goes with a vehicle.</summary>
    public static AudioSource Loop(GameObject on, int id, float vol, float minDist, float maxDist, float doppler = 0f)
    {
        var s = on.AddComponent<AudioSource>(); s.clip = Clip(id); s.loop = true; s.playOnAwake = false; s.spatialBlend = 1f;
        s.rolloffMode = AudioRolloffMode.Logarithmic; s.minDistance = minDist; s.maxDistance = maxDist; s.dopplerLevel = doppler; s.volume = vol;
        s.outputAudioMixerGroup = WarAudio.Group("Vehicles");
        s.time = Random.Range(0f, s.clip.length * 0.9f); s.Play(); return s;
    }

    // ---- generators ----
    static float Lp(ref float st, float x, float hz) { float a = 1f - Mathf.Exp(-2f * Mathf.PI * hz / Rate); st += (x - st) * a; return st; }
    static void Normalize(float[] d, float peak) { float m = 1e-6f; foreach (var v in d) m = Mathf.Max(m, Mathf.Abs(v)); for (int i = 0; i < d.Length; i++) d[i] *= peak / m; }
    static void Seam(float[] d, int n) { for (int i = 0; i < n; i++) { float u = i / (float)n; d[d.Length - n + i] = Mathf.Lerp(d[d.Length - n + i], d[i], u); } }   // a loop's ends blended

    static float[] GenCannon(float secs, int seed)
    {
        var r = new System.Random(seed); int n = (int)(secs * Rate); var d = new float[n]; float l1 = 0, l2 = 0, l3 = 0, ph = 0;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate, w = (float)r.NextDouble() * 2 - 1;
            float crack = w * Mathf.Exp(-t * 420f) * 1.0f;                                                      // the muzzle's crack
            float body = Lp(ref l1, w, 900f) * Mathf.Exp(-t * 26f) * 2.2f;                                      // the blast
            float f = Mathf.Lerp(38f, 70f, Mathf.Exp(-t * 18f)); ph += 2 * Mathf.PI * f / Rate;
            float thud = Mathf.Sin(ph) * Mathf.Exp(-t * 9f) * 1.1f;                                             // the deep thud that is the 30 mm's
            float clank = (t > 0.055f && t < 0.075f ? Lp(ref l3, w, 2600f) * 1.2f : 0f) * Mathf.Exp(-(t - 0.055f) * 120f);   // the breech
            float slap = t > 0.16f ? Lp(ref l2, w, 500f) * Mathf.Exp(-(t - 0.16f) * 8f) * 0.9f : 0f;            // the slap back off the buildings
            float tail = Lp(ref l2, w, 220f) * Mathf.Exp(-t * 3.2f) * 0.6f;
            d[i] = crack + body + thud + clank + slap + tail;
        }
        Normalize(d, 0.95f); return d;
    }

    static float[] GenDiesel(float secs, int seed)
    {
        var r = new System.Random(seed); int n = (int)(secs * Rate); var d = new float[n]; float l1 = 0, l2 = 0;
        const float f0 = 40f;                       // the firing beat (80 cycles in 2 s: the loop closes)
        var phase = new float[8]; for (int k = 0; k < 8; k++) phase[k] = (float)r.NextDouble() * 6.28f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate, w = (float)r.NextDouble() * 2 - 1;
            float beat = Mathf.Repeat(t * f0, 1f), pulse = Mathf.Exp(-beat * 9f);
            float h = 0; for (int k = 1; k <= 8; k++) h += Mathf.Sin(2 * Mathf.PI * f0 * k * t + phase[k - 1]) / (k * 0.9f);
            float knock = Lp(ref l1, w, 700f) * pulse * 1.6f;
            float rumble = Lp(ref l2, w, 120f) * 1.4f;
            float turbo = Mathf.Sin(2 * Mathf.PI * 2400f * t) * 0.04f;
            d[i] = h * (0.55f + 0.45f * pulse) * 0.5f + knock + rumble + turbo;
        }
        Seam(d, 2000); Normalize(d, 0.8f); return d;
    }

    static float[] GenRotor(float secs, int seed)
    {
        var r = new System.Random(seed); int n = (int)(secs * Rate); var d = new float[n]; float l1 = 0, l2 = 0, l3 = 0;
        const float blade = 20f, turn = 4f;         // 240 turns a minute, five blades
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate, w = (float)r.NextDouble() * 2 - 1;
            float b = Mathf.Repeat(t * blade, 1f), slapEnv = Mathf.Exp(-b * 14f);
            float heavy = 0.75f + 0.25f * Mathf.Pow(Mathf.Max(0f, Mathf.Cos(2 * Mathf.PI * t * turn)), 6f);
            float slap = Lp(ref l1, w, 320f) * slapEnv * heavy * 3.2f + Mathf.Sin(2 * Mathf.PI * 62f * t) * slapEnv * 0.5f;
            float wash = Lp(ref l2, w, 1400f) * 0.25f;
            float turbine = (Mathf.Sin(2 * Mathf.PI * 4200f * t) * 0.05f + Mathf.Sin(2 * Mathf.PI * 6300f * t) * 0.03f) + Lp(ref l3, w, 3200f) * 0.08f;
            d[i] = slap + wash + turbine;
        }
        Seam(d, 1500); Normalize(d, 0.85f); return d;
    }

    static float[] GenHeliGun(float secs, int seed)
    {
        var r = new System.Random(seed); int n = (int)(secs * Rate); var d = new float[n]; float l1 = 0;
        const float rps = 76f;                      // about 4500 rounds a minute
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate, w = (float)r.NextDouble() * 2 - 1;
            float b = Mathf.Repeat(t * rps, 1f) / rps;
            float shot = w * Mathf.Exp(-b * 900f) + Lp(ref l1, w, 600f) * Mathf.Exp(-b * 120f) * 2.2f + Mathf.Sin(2 * Mathf.PI * 140f * t) * 0.25f;
            d[i] = shot;
        }
        Seam(d, 600); Normalize(d, 0.85f); return d;
    }

    static float[] GenRocket(float secs, int seed)
    {
        var r = new System.Random(seed); int n = (int)(secs * Rate); var d = new float[n]; float l1 = 0, l2 = 0, l3 = 0;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate, w = (float)r.NextDouble() * 2 - 1;
            float bang = Lp(ref l1, w, 1200f) * Mathf.Exp(-t * 30f) * 2.5f;
            float hiss = (Lp(ref l2, w, 4500f) - Lp(ref l3, w, 700f)) * Mathf.Clamp01(t * 12f) * Mathf.Exp(-t * 1.6f) * 1.4f;
            d[i] = bang + hiss;
        }
        Normalize(d, 0.9f); return d;
    }

    static float[] GenJet(float secs, int seed)
    {
        var r = new System.Random(seed); int n = (int)(secs * Rate); var d = new float[n]; float l1 = 0, l2 = 0, l3 = 0;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate, w = (float)r.NextDouble() * 2 - 1;
            float roar = Lp(ref l1, w, 380f) * 2.6f + (Lp(ref l2, w, 2400f) - l1) * 0.6f;
            float crackle = r.NextDouble() < 0.0016 ? (float)(r.NextDouble() * 2 - 1) * 2.5f : 0f;
            crackle = Lp(ref l3, crackle, 3000f) * 3f;
            float whine = Mathf.Sin(2 * Mathf.PI * 3100f * t) * 0.03f;
            d[i] = roar * (0.85f + 0.15f * Mathf.Sin(2 * Mathf.PI * 0.67f * t)) + crackle + whine;
        }
        Seam(d, 4000); Normalize(d, 0.9f); return d;
    }

    static float[] GenBoom(float secs, int seed)
    {
        var r = new System.Random(seed); int n = (int)(secs * Rate); var d = new float[n]; float l1 = 0, l2 = 0;
        const float a = 0.04f, len = 0.16f;          // the N-wave: a jump up, the long fall, the jump back - twice (bow and tail shocks)
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate, w = (float)r.NextDouble() * 2 - 1, x = 0;
            float u = t - a; if (u >= 0 && u < len) x = 1f - 2f * u / len;
            float raw = Lp(ref l1, x, 1800f) * 1.6f;
            float rumble = t > a ? Lp(ref l2, w, 90f) * Mathf.Exp(-(t - a) * 1.4f) * 7f : 0f;
            d[i] = raw + rumble;
        }
        Normalize(d, 1f); return d;
    }

    static float[] GenRumble(float secs, int seed)
    {
        var r = new System.Random(seed); int n = (int)(secs * Rate); var d = new float[n]; float l1 = 0, l2 = 0;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate, w = (float)r.NextDouble() * 2 - 1;
            d[i] = Lp(ref l1, w, 60f) * Mathf.Exp(-t * 0.9f) * 6f + Lp(ref l2, w, 240f) * Mathf.Exp(-t * 2.2f) * 1.5f + Mathf.Sin(2 * Mathf.PI * 32f * t) * Mathf.Exp(-t * 1.5f) * 0.6f;
        }
        Normalize(d, 1f); return d;
    }
}

/// <summary>A smooth line (Catmull-Rom) through the waypoints, measured along its length, with the speed wanted at each.</summary>
public sealed class FlightPath
{
    readonly List<Vector3> pts = new(); readonly List<float> cum = new(), spd = new(); readonly List<float> wayS = new();
    public float Length => cum[cum.Count - 1];
    const int Sub = 16;
    public FlightPath(Vector3[] way, float[] speeds)
    {
        int n = way.Length;
        for (int i = 0; i < n - 1; i++)
        {
            Vector3 p0 = way[Mathf.Max(i - 1, 0)], p1 = way[i], p2 = way[i + 1], p3 = way[Mathf.Min(i + 2, n - 1)];
            for (int k = 0; k < Sub; k++)
            {
                float u = k / (float)Sub, u2 = u * u, u3 = u2 * u;
                var p = 0.5f * (2f * p1 + (-p0 + p2) * u + (2f * p0 - 5f * p1 + 4f * p2 - p3) * u2 + (-p0 + 3f * p1 - 3f * p2 + p3) * u3);
                pts.Add(p); spd.Add(Mathf.Lerp(speeds[i], speeds[i + 1], Mathf.SmoothStep(0, 1, u)));
            }
        }
        pts.Add(way[n - 1]); spd.Add(speeds[n - 1]);
        cum.Add(0); for (int i = 1; i < pts.Count; i++) cum.Add(cum[i - 1] + Vector3.Distance(pts[i - 1], pts[i]));
        for (int i = 0; i < n; i++) wayS.Add(cum[Mathf.Min(i * Sub, cum.Count - 1)]);
    }
    int Seg(float s) { int lo = 0, hi = cum.Count - 1; s = Mathf.Clamp(s, 0, Length); while (hi - lo > 1) { int m = (lo + hi) / 2; if (cum[m] <= s) lo = m; else hi = m; } return lo; }
    public Vector3 At(float s) { int i = Seg(s); if (i >= pts.Count - 1) return pts[pts.Count - 1]; float u = Mathf.InverseLerp(cum[i], cum[i + 1], s); return Vector3.Lerp(pts[i], pts[i + 1], u); }
    public float SpeedAt(float s) { int i = Seg(s); if (i >= spd.Count - 1) return spd[spd.Count - 1]; return Mathf.Lerp(spd[i], spd[i + 1], Mathf.InverseLerp(cum[i], cum[i + 1], s)); }
    /// <summary>How far along the line waypoint i lies.</summary>
    public float WayS(int i) => wayS[Mathf.Clamp(i, 0, wayS.Count - 1)];
}
