using UnityEngine;

// THE FOUR MEN THE PLAYER CAN GO IN AS (owner, 10 Dec 2026, the AAA heroes-and-legends brief - before it six roles of one
// man). ONE BODY, ONE RIG: every hero wears the hero's body (PlayerBodyHero) with its six outfits, its webbing, knife and
// belt, its shoulder and its clips; what tells one from another is his own head (CharacterHeads: fitted on that body by
// Editor/HeroHeads.cs from his bust), the tone of his forearms and hands (his face's), and what he can do:
//   - the main hero (id 0, BAZAZA) has everything - the whole of the hero's library of moves
//   - the other three (AHMED AL-ZWAY, ABDULAZIZ AL-SUBAIHI, HISHAM AL-RISHI) every weapon, sight, reload, carry and throw,
//     first and third person, either shoulder; the plain moves (walk, run, sprint, crouch, prone, a plain jump, the vault
//     over a low wall a stage may need); two punches (jab, cross) and three knife moves (slash, cut down, stab)
//   - everyone swims (the stages open in the sea: DiverIntro)
// A mission may be locked to one of them (LockedCharacter); each remembers the uniform and the sleeves last put on him.
public static class CharacterRoster
{
    public class Character
    {
        public int id; public string nameAr, nameEn, head;
        public string callAr, callEn;          // (kept for the old tests and saves: his name)
        public int uniform, sleeves;            // what he comes in (SoldierUniform kinds; sleeves 1 = rolled above the elbow)
    }

    public const int Count = 4;
    public static readonly Character[] All = Make();
    static Character[] Make()
    {
        // the names are the source files' names, one for one (Resources/Data/legends_manifest.json); the keys are their heads
        string[] key = { "hero_0_main", "hero_1", "hero_2", "hero_3" };
        string[] ar = { "بزازة", "أحمد الزوي", "عبد العزيز الصبيحي", "هشام الريشي" }, en = { "BAZAZA", "AHMED AL-ZWAY", "ABDULAZIZ AL-SUBAIHI", "HISHAM AL-RISHI" };
        int[] uni = { SoldierUniform.Hero, SoldierUniform.Hero, SoldierUniform.Woodland, SoldierUniform.Forest }, slv = { 0, 0, 1, 0 };          // (the main hero's sleeves down: owner's picture of him, 16 Dec 2026)
        var a = new Character[Count];
        for (int i = 0; i < Count; i++) a[i] = new Character { id = i, head = key[i], nameAr = ar[i], nameEn = en[i], callAr = ar[i], callEn = en[i], uniform = uni[i], sleeves = slv[i] };
        return a;
    }

    static readonly int[] uniformOf = new int[Count], sleevesOf = new int[Count];
    public static int Selected { get; private set; }
    public static Character Current => All[Mathf.Clamp(Selected, 0, Count - 1)];

    // ---------------------------------------------------------------- what each can do
    /// <summary>The whole of the hero's library (D:/Alkarama/meshy_hero/clips): the main hero alone.</summary>
    public static bool HasFullClips => Selected == 0;
    /// <summary>Punches he knows: the main hero all of them; the others the jab and the cross.</summary>
    public static int MaxPunchMoves => HasFullClips ? 99 : 2;
    /// <summary>Knife moves he knows: the main hero all five; the others the slash, the cut down and the stab.</summary>
    public static int MaxKnifeMoves => HasFullClips ? 5 : 3;
    /// <summary>Everyone swims.</summary>
    public static bool CanSwim => true;
    /// <summary>The slide into cover, the roll, the acrobatics: the main hero's.</summary>
    public static bool CanAdvancedMoves => HasFullClips;
    /// <summary>The knife moves by ViewModel's kinds: CutAcross (slash), CutDown, Thrust (stab) for every man; StabDown and RipBack the main hero's.</summary>
    public static bool KnowsKnife(int kind) => HasFullClips || kind == ViewModel.CutAcross || kind == ViewModel.CutDown || kind == ViewModel.Thrust;
    /// <summary>The punches of the library by name: the jab and the cross for every man, the rest the main hero's.</summary>
    public static readonly string[] BasicPunches = { "Left_Jab_from_Guard", "Boxing_Guard_Prep_Straight_Punch" };
    public static bool KnowsMove(string clip) => HasFullClips || System.Array.IndexOf(BasicPunches, clip) >= 0;

    // ---------------------------------------------------------------- a mission locked to one man
    /// <summary>-1: the player chooses; 0..3: the mission is his (the set-up shows only him, -character cannot change it).</summary>
    public static int LockedCharacter { get; private set; } = -1;
    public static void Lock(int id) { LockedCharacter = id < 0 ? -1 : Mathf.Clamp(id, 0, Count - 1); if (LockedCharacter >= 0) Select(LockedCharacter); }
    public static void Unlock() => LockedCharacter = -1;
    public static bool Locked => LockedCharacter >= 0;

    // ---------------------------------------------------------------- the player's own name
    /// <summary>What the player calls himself (raw, as typed: Arabic or Latin, 24 letters at most); empty: the hero's name.</summary>
    public static string PlayerName { get; private set; } = "";
    public const int NameMax = 24;
    const string NameKey = "player_name";
    public static void SetPlayerName(string s)
    {
        s = Clean(s); PlayerName = s;
        PlayerPrefs.SetString(NameKey, s); PlayerPrefs.Save();
    }
    /// <summary>The name to show - raw (shape it with UiKit.ShapeIfArabic / ArabicText.Shape for the screen).</summary>
    public static string DisplayPlayerName(bool arabic = true) => !string.IsNullOrEmpty(PlayerName) ? PlayerName : arabic ? Current.nameAr : Current.nameEn;
    public static string Clean(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var sb = new System.Text.StringBuilder();
        foreach (var c in s) if (!char.IsControl(c) && c != '<' && c != '>' && c != '{' && c != '}') sb.Append(c);          // (no rich-text tags, no JSON breakers)
        var t = System.Text.RegularExpressions.Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
        return t.Length > NameMax ? t.Substring(0, NameMax).TrimEnd() : t;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        for (int i = 0; i < Count; i++) { uniformOf[i] = All[i].uniform; sleevesOf[i] = All[i].sleeves; }
        Selected = 0; LockedCharacter = -1;
        PlayerName = Clean(PlayerPrefs.GetString(NameKey, ""));
        // "-character N" on the command line: that man, in what he comes in (unless "-uniform" / "-sleeves" say otherwise - HeroRoster reads those);
        // "-lockcharacter N": the mission is his; "-playername X": the player's name
        var a = System.Environment.GetCommandLineArgs(); int k = System.Array.IndexOf(a, "-character");
        if (k >= 0 && k + 1 < a.Length && int.TryParse(a[k + 1], out int v)) pending = Mathf.Clamp(v, 0, Count - 1); else pending = -1;
        k = System.Array.IndexOf(a, "-lockcharacter"); pendingLock = k >= 0 && k + 1 < a.Length && int.TryParse(a[k + 1], out int lv) ? Mathf.Clamp(lv, 0, Count - 1) : -1;
        k = System.Array.IndexOf(a, "-playername"); if (k >= 0 && k + 1 < a.Length) PlayerName = Clean(a[k + 1]);
    }
    static int pending = -1, pendingLock = -1;
    /// <summary>The command line's choice, once (the set-up begins, or a mission is started straight from a test).</summary>
    public static void ApplyCommandLine()
    {
        if (pending >= 0) { int p = pending; pending = -1; Select(p); }
        if (pendingLock >= 0) { int p = pendingLock; pendingLock = -1; Lock(p); }
    }

    /// <summary>He is the one going in: what was last put on him is what the player wears (body and first-person arms
    /// both take it from HeroRoster.Uniform / Sleeves through SoldierUniform.DressPlayer), and his head goes on.</summary>
    public static void Select(int i)
    {
        i = Mathf.Clamp(i, 0, Count - 1);
        if (Locked) i = LockedCharacter;
        Selected = i; HeroRoster.Uniform = uniformOf[i]; HeroRoster.Sleeves = SoldierUniform.CanRoll(uniformOf[i]) ? sleevesOf[i] : 0;
    }
    /// <summary>A uniform put on the man now chosen (kept for him).</summary>
    public static void Wear(int uniform, int sleeves)
    {
        uniform = Mathf.Clamp(uniform, 0, SoldierUniform.Kinds - 1); sleeves = SoldierUniform.CanRoll(uniform) ? Mathf.Clamp(sleeves, 0, 1) : 0;
        uniformOf[Selected] = uniform; sleevesOf[Selected] = sleeves; HeroRoster.Uniform = uniform; HeroRoster.Sleeves = sleeves;
    }
    /// <summary>From a save: the man (a save from the six roles: clamped to the four), and what he had on.</summary>
    public static void Restore(int character, int uniform, int sleeves) { Selected = Mathf.Clamp(character, 0, Count - 1); if (Locked) Selected = LockedCharacter; Wear(System.Array.IndexOf(SoldierUniform.HeroKinds, uniform) >= 0 ? uniform : SoldierUniform.Hero, sleeves); }          // (an olive or urban grey from an older save: the desert)
    public static int UniformOf(int i) => uniformOf[Mathf.Clamp(i, 0, Count - 1)];
    public static int SleevesOf(int i) => sleevesOf[Mathf.Clamp(i, 0, Count - 1)];
}
