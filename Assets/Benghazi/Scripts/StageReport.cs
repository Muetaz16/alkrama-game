using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// The end of a stage: a tactical assessment of how the man fought it, the way an instructor writes up a run on the
// range - not a kill counter. What it weighs, all measured during the stage (StageStats):
//   accuracy      rounds that struck a target against rounds fired; the share of head shots
//   reaction      how fast he answered fire: from the moment a round hit him to his next shot; and the first contact
//   courage       kills at close quarters, fighting on under fire, not lying out of the fight
//   tactical sense fighting from a low stance or a mount (cover), the wounds he took for each man he put down,
//                 the deaths, the side tasks (captives freed, stores blown), the squad kept on its feet
// One mark out of 100 for each, a grade overall, a few lines of what went well and what to work on - and four
// small buttons under it: replay the stage, go on to the next, quit, or the main menu.
public static class StageStats
{
    public static int Phase; public static float StartedAt;
    public static int Shots, Hits0, Kills, Heads, CloseKills, Deaths, MatesDowned, Freed0, Blown0;
    public static float Damage, FightTime, LowTime, UnderFireTime, ReactSum; public static int ReactN;
    public static float FirstContactAt = -1, FirstShotAfterContact = -1;
    static float hurtAt = -1, lastHurt = -99;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Begin(0); }

    public static void Begin(int phase)
    {
        Phase = phase; StartedAt = Time.time; Shots = Kills = Heads = CloseKills = Deaths = MatesDowned = 0;
        Damage = FightTime = LowTime = UnderFireTime = ReactSum = 0; ReactN = 0; FirstContactAt = FirstShotAfterContact = -1; hurtAt = -1; lastHurt = -99;
        var wc = Object.FindFirstObjectByType<WeaponController>(); Hits0 = wc ? wc.hits : 0;
        Freed0 = SideTasks.Freed; Blown0 = SideTasks.CachesBlown;
    }

    public static void Shot()
    {
        Shots++;
        if (hurtAt > 0) { ReactSum += Mathf.Min(6f, Time.time - hurtAt); ReactN++; hurtAt = -1; }
        if (FirstContactAt > 0 && FirstShotAfterContact < 0) FirstShotAfterContact = Time.time - FirstContactAt;
    }
    public static void Hurt(float amount) { Damage += amount; if (hurtAt < 0) hurtAt = Time.time; lastHurt = Time.time; if (FirstContactAt < 0) FirstContactAt = Time.time; }
    public static void Kill(Vector3 at, bool head, Transform player)
    {
        Kills++; if (head) Heads++;
        if (player && Vector3.Distance(at, player.position) < 18f) CloseKills++;
    }
    public static void Died() => Deaths++;
    public static void MateDown() => MatesDowned++;

    /// <summary>Every frame: how he stood in the fight (called by the report's keeper).</summary>
    internal static void Tick(PlayerController pc, TacticalMechanics tm)
    {
        bool fight = EnemyAI.All.Exists(e => e && !e.IsDead && e.Alerted);
        if (fight && FirstContactAt < 0) FirstContactAt = Time.time;
        if (!fight || !pc) return;
        float dt = Time.deltaTime; FightTime += dt;
        if (pc.crouch || pc.prone || (tm && tm.IsMounted) || MountedGun.On) LowTime += dt;
        if (Time.time - lastHurt < 3f) UnderFireTime += dt;
    }

    public struct Marks { public int accuracy, reaction, courage, sense, overall; public float acc, head, react, minutes; public int hits; }

    public static Marks Score(WeaponController wc)
    {
        var m = new Marks();
        m.hits = Mathf.Max(0, (wc ? wc.hits : 0) - Hits0);
        m.acc = Shots > 0 ? Mathf.Clamp01((float)m.hits / Shots) : 0f;
        m.head = Kills > 0 ? (float)Heads / Kills : 0f;
        m.react = ReactN > 0 ? ReactSum / ReactN : (FirstShotAfterContact >= 0 ? FirstShotAfterContact : 2.5f);
        m.minutes = Mathf.Max(0.5f, (Time.time - StartedAt) / 60f);
        int C(float v) => Mathf.Clamp(Mathf.RoundToInt(v), 0, 100);
        m.accuracy = Shots == 0 ? 50 : C(m.acc * 190f + m.head * 25f);
        m.reaction = C(100f - (m.react - 0.45f) * 24f);
        float close = Kills > 0 ? (float)CloseKills / Kills : 0f, perMin = Kills / m.minutes;
        m.courage = C(38f + close * 34f + Mathf.Min(18f, perMin * 7f) + Mathf.Min(10f, UnderFireTime * 0.4f) - Deaths * 12f);
        float low = FightTime > 1f ? LowTime / FightTime : 0.5f, perKill = Kills > 0 ? Damage / Kills : Damage;
        int side = (SideTasks.Freed - Freed0) + (SideTasks.CachesBlown - Blown0) * 2;
        m.sense = C(low * 42f + Mathf.Clamp(46f - perKill * 0.8f, 0f, 46f) + (Deaths == 0 ? 8f : -Deaths * 8f) + side * 3f - MatesDowned * 4f);
        m.overall = C(m.accuracy * 0.26f + m.reaction * 0.2f + m.courage * 0.24f + m.sense * 0.3f);
        return m;
    }

    public static string Grade(int o) => o >= 90 ? Loc.T("مقاتل نخبة — امتياز", "ELITE OPERATOR — DISTINCTION")
                                       : o >= 78 ? Loc.T("مقاتل متقدم — جيد جدًا", "ADVANCED — VERY GOOD")
                                       : o >= 62 ? Loc.T("مقاتل كفء — جيد", "COMPETENT — GOOD")
                                       : o >= 45 ? Loc.T("مقبول — يحتاج إلى تدريب", "PASSABLE — NEEDS TRAINING")
                                       : Loc.T("ضعيف — أعد المرحلة", "WEAK — RUN THE STAGE AGAIN");

    /// <summary>What went well and what to work on, in an instructor's words.</summary>
    public static List<string> Notes(Marks m)
    {
        var l = new List<string>();
        if (Shots >= 8 && m.acc < 0.22f) l.Add(Loc.T("الرماية مشتّتة: اثبت، صوّب، وأطلق طلقات مفردة أو رشقات قصيرة بدل الرشّ.", "Scattered fire: settle, aim, and fire single rounds or short bursts instead of spraying."));
        else if (Shots >= 8 && m.acc >= 0.45f) l.Add(Loc.T("رماية منضبطة واقتصاد في الذخيرة.", "Disciplined, economical shooting."));
        if (Kills >= 3 && m.head >= 0.4f) l.Add(Loc.T("نسبة عالية من الإصابات في الرأس — تصويب هادئ تحت الضغط.", "A high share of head shots — calm aim under pressure."));
        if (m.react > 2.2f) l.Add(Loc.T("الرد على النار بطيء: حين تُصاب، انخفض وردّ فورًا أو غيّر موقعك.", "Slow to answer fire: when you are hit, get low and fire back at once, or move."));
        else if (ReactN >= 2 && m.react < 1.0f) l.Add(Loc.T("ردّ فعل سريع على النار المعادية.", "Quick to answer enemy fire."));
        float low = FightTime > 1f ? LowTime / FightTime : 0.5f;
        if (FightTime > 20f && low < 0.25f) l.Add(Loc.T("قاتلت واقفًا في العراء أغلب الوقت: استعمل الساتر، انخفض [C]، وثبّت السلاح [B].", "You fought standing in the open most of the time: use cover, crouch [C], mount the weapon [B]."));
        else if (FightTime > 20f && low > 0.6f) l.Add(Loc.T("استعمال جيد للسواتر والوضعيات المنخفضة.", "Good use of cover and low stances."));
        if (Kills > 0 && Damage / Kills > 40f) l.Add(Loc.T("تتلقى إصابات كثيرة لكل هدف: تقدّم بين السواتر وادرس زوايا النار قبل التقدم.", "You take many wounds per target: move cover to cover and read the angles of fire before you go."));
        if (Kills >= 2 && (float)CloseKills / Kills > 0.5f) l.Add(Loc.T("جرأة في الاشتباك القريب.", "Bold at close quarters."));
        if (Deaths > 0) l.Add(Loc.T($"سقطت {Deaths} مرة — الحذر جزء من الشجاعة.", $"You fell {Deaths} time(s) — care is part of courage."));
        if (SideTasks.Freed - Freed0 > 0) l.Add(Loc.T($"حرّرت {SideTasks.Freed - Freed0} من الأسرى.", $"You freed {SideTasks.Freed - Freed0} captive(s)."));
        if (MatesDowned > 0) l.Add(Loc.T("أُصيب أحد رفاقك: غطِّ تقدّمهم بالنيران.", "One of your men went down: cover their moves with fire."));
        if (l.Count == 0) l.Add(Loc.T("أداء متوازن.", "A balanced run."));
        return l;
    }
}

public class StageReport : MonoBehaviour
{
    public static bool Showing { get; private set; }
    public static string LastLog = ""; public static int Shown;
    static StageReport inst;
    int phase, replay; string title; StageStats.Marks marks; List<string> notes; int choice = -1; float keepScale = 1f; bool auto;
    PlayerController pc; WeaponController wc; TacticalMechanics tm;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Showing = false; inst = null; LastLog = ""; Shown = 0; }

    public static StageReport Ensure()
    {
        if (inst) return inst;
        inst = new GameObject("Stage report").AddComponent<StageReport>(); return inst;
    }

    void Update()
    {
        if (!pc) { pc = FindFirstObjectByType<PlayerController>(); if (pc) { wc = pc.GetComponent<WeaponController>(); tm = pc.GetComponent<TacticalMechanics>(); } }
        if (!Showing && !GameStart.MenuOpen) StageStats.Tick(pc, tm);
    }

    static bool Probe => System.Environment.CommandLine.Contains("probe") || System.Environment.CommandLine.Contains("-autotest") || System.Environment.CommandLine.Contains("-fullplaytest");

    /// <summary>The stage is over: the report, and the man's choice. Returns once he chose to go on (the other choices reload).</summary>
    public IEnumerator Show(int phaseNo, string stageTitle, int replayFrom = -1)
    {
        phase = phaseNo; replay = replayFrom > 0 ? replayFrom : phaseNo; title = stageTitle; marks = StageStats.Score(wc); notes = StageStats.Notes(marks); choice = -1; auto = Probe;
        LastLog = $"stage {phase}: overall {marks.overall} ({StageStats.Grade(marks.overall)}); accuracy {marks.accuracy} ({marks.hits}/{StageStats.Shots}, heads {StageStats.Heads}/{StageStats.Kills}), reaction {marks.reaction} ({marks.react:F1} s), courage {marks.courage}, tactical sense {marks.sense}; {notes.Count} notes";
        Debug.Log("[report] " + LastLog); Shown++;
        Showing = true; keepScale = Time.timeScale > 0 ? Time.timeScale : 1f;
        if (!auto) { Time.timeScale = 0f; AudioListener.pause = true; Cursor.lockState = CursorLockMode.None; Cursor.visible = true; if (pc) pc.frozen = true; if (wc) wc.frozen = true; }
        float t = 0;
        while (choice < 0) { t += Time.unscaledDeltaTime; if (auto && t > 2.5f) choice = 1; yield return null; }
        Showing = false;
        if (!auto) { Time.timeScale = keepScale; AudioListener.pause = false; if (pc) pc.frozen = false; if (wc) wc.frozen = false; if (Application.isFocused) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; } }
        switch (choice)
        {
            case 0: StageMusic.Stop(); GameLifecycle.LaunchFreshStory(replay); yield break;          // the stage again
            case 2: StageMusic.Stop(); Application.Quit(); yield break;
            case 3: StageMusic.Stop(); GameLifecycle.ReloadToMainMenu(); yield break;
        }
        StageStats.Begin(phase + 1);
    }

    static string Tx(string ar, string en) => Loc.T(ar, en);      // raw: shaped once, by Disp
    static string Disp(string s) => UiKit.ShapeIfArabic(s);

    void OnGUI()
    {
        if (!Showing || GameStart.MenuOpen) return;
        float w = Screen.width, h = Screen.height; UiKit.Ensure(h); GUI.depth = -300;
        UiKit.Fill(new Rect(0, 0, w, h), new Color(0f, 0f, 0f, 0.62f), 1f);
        float pw = Mathf.Min(w * 0.56f, h * 1.05f), ph = h * 0.74f, px = (w - pw) / 2f, py = (h - ph) / 2f;
        var r = new Rect(px, py, pw, ph);
        UiKit.DrawGlassPanel(r, new Color(0.03f, 0.04f, 0.05f, 0.90f), UiKit.BorderDim, UiKit.Gold);
        bool ar = Loc.IsArabic; var al = ar ? TextAnchor.UpperRight : TextAnchor.UpperLeft;
        float x = px + pw * 0.05f, iw = pw * 0.90f, y = py + ph * 0.04f;
        var stT = new GUIStyle(UiKit.StHudTitle) { alignment = al, wordWrap = false };
        var stS = new GUIStyle(UiKit.StHudSmall) { alignment = al, wordWrap = true };
        var stM = new GUIStyle(UiKit.StHudMed) { alignment = al };
        UiKit.LabelShadow(new Rect(x, y, iw, h * 0.05f), Disp(Tx("التقييم التكتيكي للمرحلة", "TACTICAL ASSESSMENT")), stT, UiKit.Gold); y += h * 0.05f;
        // whose assessment: the name the player gave (or his hero's), joined if Arabic whatever the menu's language
        UiKit.LabelShadow(new Rect(x, y, iw, h * 0.032f), UiKit.ShapeAny(Loc.T("المقاتل: ", "FIGHTER: ") + CharacterRoster.DisplayPlayerName(Loc.IsArabic)), new GUIStyle(UiKit.StHudSmall) { alignment = al }, UiKit.TextMain); y += h * 0.034f;
        UiKit.LabelShadow(new Rect(x, y, iw, h * 0.03f), Disp(title), stS, UiKit.TextMuted); y += h * 0.04f;
        UiKit.LabelShadow(new Rect(x, y, iw, h * 0.045f), Disp($"{marks.overall} / 100  ·  {StageStats.Grade(marks.overall)}"), stM, marks.overall >= 62 ? UiKit.Emerald : new Color(1f, 0.55f, 0.35f)); y += h * 0.06f;
        void Bar(string name, int v, string detail)
        {
            float bh = h * 0.012f, lw = iw * 0.30f, bw = iw * 0.40f;
            float lx = ar ? x + iw - lw : x, bx = ar ? x + iw - lw - bw - 10f : x + lw + 10f, dx = ar ? x : bx + bw + 10f;
            var stL = new GUIStyle(UiKit.StHudSmall) { alignment = ar ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft };
            UiKit.LabelShadow(new Rect(lx, y, lw, h * 0.03f), Disp(name), stL, UiKit.TextMain);
            UiKit.Fill(new Rect(bx, y + h * 0.009f, bw, bh), new Color(1, 1, 1, 0.12f), 1f);
            float k = v / 100f; var col = Color.Lerp(new Color(0.9f, 0.35f, 0.25f), UiKit.Emerald, k);
            UiKit.Fill(new Rect(ar ? bx + bw * (1 - k) : bx, y + h * 0.009f, bw * k, bh), col, 1f);
            var stD = new GUIStyle(UiKit.StMicroLead) { alignment = ar ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft };
            UiKit.LabelShadow(new Rect(dx, y, iw * 0.30f - 20f, h * 0.03f), Disp($"{v}  ·  {detail}"), stD, UiKit.TextMuted);
            y += h * 0.038f;
        }
        Bar(Tx("دقة التصويب", "Accuracy"), marks.accuracy, Tx($"{Mathf.RoundToInt(marks.acc * 100)}% · رأس {StageStats.Heads}", $"{Mathf.RoundToInt(marks.acc * 100)}% · heads {StageStats.Heads}"));
        Bar(Tx("سرعة الاستجابة", "Reaction"), marks.reaction, Tx($"{marks.react:F1} ث", $"{marks.react:F1} s"));
        Bar(Tx("الشجاعة والإقدام", "Courage"), marks.courage, Tx($"قريب {StageStats.CloseKills} / {StageStats.Kills}", $"close {StageStats.CloseKills} / {StageStats.Kills}"));
        Bar(Tx("الذكاء التكتيكي", "Tactical sense"), marks.sense, Tx($"إصابات {Mathf.RoundToInt(StageStats.Damage)}", $"wounds {Mathf.RoundToInt(StageStats.Damage)}"));
        y += h * 0.01f;
        UiKit.LabelShadow(new Rect(x, y, iw, h * 0.03f), Disp(Tx($"المدة {marks.minutes:F1} د  ·  أُطلقت {StageStats.Shots}  ·  حُيِّد {StageStats.Kills}  ·  سقطت {StageStats.Deaths}", $"time {marks.minutes:F1} min  ·  fired {StageStats.Shots}  ·  down {StageStats.Kills}  ·  fell {StageStats.Deaths}")), stS, UiKit.TextMuted);
        y += h * 0.045f;
        foreach (var n in notes) { UiKit.LabelShadow(new Rect(x, y, iw, h * 0.05f), Disp("•  " + n), stS, UiKit.TextMain); y += h * 0.042f; if (y > py + ph * 0.84f) break; }
        // the four small buttons
        string[] lab = { Tx("إعادة المرحلة", "REPLAY STAGE"), Tx("المرحلة التالية", "NEXT STAGE"), Tx("خروج", "QUIT"), Tx("القائمة الرئيسية", "MAIN MENU") };
        float bw2 = iw / 4f - 8f, bh2 = h * 0.042f, by = py + ph - bh2 - ph * 0.04f;
        var stB = new GUIStyle(UiKit.StHudSmall) { alignment = TextAnchor.MiddleCenter };
        for (int i = 0; i < 4; i++)
        {
            int idx = ar ? 3 - i : i; var br = new Rect(x + i * (bw2 + 10.6f), by, bw2, bh2);
            bool hover = br.Contains(Event.current.mousePosition);
            UiKit.Fill(br, idx == 1 ? new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, hover ? 0.42f : 0.26f) : new Color(1, 1, 1, hover ? 0.16f : 0.07f), 1f);
            UiKit.LabelShadow(br, Disp(lab[idx]), stB, idx == 1 ? UiKit.Gold : UiKit.TextMain);
            if (Event.current.type == EventType.MouseDown && hover) { choice = idx; Event.current.Use(); }
        }
    }
}
