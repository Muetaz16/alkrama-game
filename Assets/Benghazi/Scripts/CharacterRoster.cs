using UnityEngine;

// The six men the player can go in as (owner, Dec 2026), chosen before the stage - after the weapons and the comrades.
// ONE BODY, ONE RIG: a character is data only - who he is in the team and what he is wearing. Nothing is added to or
// taken off the mesh, no bone, weight, blend shape or UV is touched: his outfit is which sheets the same cloth and kit
// are drawn from (SoldierUniform), so no character can put cloth through a knee pad, the grenade belt or a gun that
// another does not. Each remembers the uniform and the sleeves last put on him.
// 'head' names the head he wears: today all six wear the one scanned head ("owner") - a second head is a second key
// here and a second mesh for HeroHead, nothing else in the game changes.
public static class CharacterRoster
{
    public class Character
    {
        public int id; public string callAr, callEn, roleAr, roleEn, noteAr, noteEn, head = "owner";
        public int uniform, sleeves;          // what he comes in (SoldierUniform kinds; sleeves 1 = rolled above the elbow)
    }

    public const int Count = 6;
    public static readonly Character[] All =
    {
        new Character { id = 0, callAr = "النسر", callEn = "EAGLE", roleAr = "آمر المجموعة", roleEn = "TEAM LEADER", noteAr = "يقود الاقتحام ويوزّع النيران.", noteEn = "Leads the assault and directs fire.", uniform = SoldierUniform.Hero, sleeves = 0 },
        new Character { id = 1, callAr = "الجبل", callEn = "MOUNTAIN", roleAr = "رامي الرشاش", roleEn = "MACHINE GUNNER", noteAr = "يثبّت المحور بالنيران المتواصلة.", noteEn = "Holds the axis with sustained fire.", uniform = SoldierUniform.Hero, sleeves = 1 },
        new Character { id = 2, callAr = "الرعد", callEn = "THUNDER", roleAr = "مقتحم", roleEn = "BREACHER", noteAr = "أول الداخلين إلى المبنى.", noteEn = "First man through the door.", uniform = SoldierUniform.Woodland, sleeves = 1 },
        new Character { id = 3, callAr = "الظل", callEn = "SHADOW", roleAr = "قنّاص ورصد", roleEn = "MARKSMAN", noteAr = "يرصد الأسطح ويؤمّن التقدّم.", noteEn = "Watches the roofs and covers the advance.", uniform = SoldierUniform.Woodland, sleeves = 0 },
        new Character { id = 4, callAr = "البرق", callEn = "LIGHTNING", roleAr = "مهندس اقتحام", roleEn = "ASSAULT ENGINEER", noteAr = "يفتح الممرات ويزيل العوائق.", noteEn = "Opens the way and clears obstacles.", uniform = SoldierUniform.Forest, sleeves = 1 },
        new Character { id = 5, callAr = "الأمين", callEn = "GUARDIAN", roleAr = "مسعف ميداني", roleEn = "FIELD MEDIC", noteAr = "يبقي الفريق واقفاً تحت النار.", noteEn = "Keeps the team on its feet under fire.", uniform = SoldierUniform.Forest, sleeves = 0 },
    };

    static readonly int[] uniformOf = new int[Count], sleevesOf = new int[Count];
    public static int Selected { get; private set; }
    public static Character Current => All[Mathf.Clamp(Selected, 0, Count - 1)];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        for (int i = 0; i < Count; i++) { uniformOf[i] = All[i].uniform; sleevesOf[i] = All[i].sleeves; }
        Selected = 0;
        // "-character N" on the command line: that man, in what he comes in (unless "-uniform" / "-sleeves" say otherwise - HeroRoster reads those)
        var a = System.Environment.GetCommandLineArgs(); int k = System.Array.IndexOf(a, "-character");
        if (k >= 0 && k + 1 < a.Length && int.TryParse(a[k + 1], out int v)) pending = Mathf.Clamp(v, 0, Count - 1); else pending = -1;
    }
    static int pending = -1;
    /// <summary>The command line's choice, once (the set-up begins, or a mission is started straight from a test).</summary>
    public static void ApplyCommandLine() { if (pending >= 0) { int p = pending; pending = -1; Select(p); } }

    /// <summary>He is the one going in: what was last put on him is what the player wears (body and first-person arms
    /// both take it from HeroRoster.Uniform / Sleeves through SoldierUniform.DressPlayer).</summary>
    public static void Select(int i)
    {
        i = Mathf.Clamp(i, 0, Count - 1);
        Selected = i; HeroRoster.Uniform = uniformOf[i]; HeroRoster.Sleeves = SoldierUniform.CanRoll(uniformOf[i]) ? sleevesOf[i] : 0;
    }
    /// <summary>A uniform put on the man now chosen (kept for him).</summary>
    public static void Wear(int uniform, int sleeves)
    {
        uniform = Mathf.Clamp(uniform, 0, SoldierUniform.Kinds - 1); sleeves = SoldierUniform.CanRoll(uniform) ? Mathf.Clamp(sleeves, 0, 1) : 0;
        uniformOf[Selected] = uniform; sleevesOf[Selected] = sleeves; HeroRoster.Uniform = uniform; HeroRoster.Sleeves = sleeves;
    }
    /// <summary>From a save: the man, and what he had on (a save from before the six: the first of them).</summary>
    public static void Restore(int character, int uniform, int sleeves) { Selected = Mathf.Clamp(character, 0, Count - 1); Wear(System.Array.IndexOf(SoldierUniform.HeroKinds, uniform) >= 0 ? uniform : SoldierUniform.Hero, sleeves); }          // (an olive or urban grey from an older save: the desert)
    public static int UniformOf(int i) => uniformOf[Mathf.Clamp(i, 0, Count - 1)];
    public static int SleevesOf(int i) => sleevesOf[Mathf.Clamp(i, 0, Count - 1)];
}
