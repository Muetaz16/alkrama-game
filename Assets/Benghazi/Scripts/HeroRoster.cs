using System;
using System.Collections.Generic;
using UnityEngine;

// The 40-character roster (owner, 10 Dec 2026: from 100 to 40, the legends first) of Price of Dignity / ثمن الكرامة (Benghazi, Derna, Ajdabiya, 2014-2018).
// Before every assault mission the player selects 7 companions from up to 100 playable/companion heroes
// plus their own weapon loadout. Historical heroes are placed first; an optional JSON file at
// Resources/Data/heroes_100.json can override or supply the full historical 100-character list without code changes.
public static class HeroRoster
{
    public enum Role { Commander, Breacher, Sniper, Support, Recon, Medic }

    [Serializable]
    public class HeroProfile
    {
        public int id;
        public string nameAr, nameEn, rankAr, callsignAr, cityAr, bioAr;
        public Role role;
        public int weaponIndex;       // 0 = AK-47, 1 = SVD Dragunov
        public float accuracy = 1f;   // 0.85 .. 1.35
        public float resilience = 1f; // health / composure multiplier
        public float voicePitch = 1f;
        public bool historical;
        public string headKey;        // his own head on the hero's body (CharacterHeads: Resources/Heads/head_<key>); empty: the body's own
    }

    [Serializable] class RosterJson { public HeroProfile[] heroes; }

    public enum MissionMode { VerticalSlice, FreeAssault }

    public static HeroProfile[] All { get; private set; }
    public static readonly List<int> SelectedSquad = new();       // always 3 commando companions (+ Player = 4-man Commando Fireteam)
    public const int SquadSize = 3;
    public const int RosterCapacity = 40;

    // Player pre-mission deployment choices
    public static int PrimaryWeapon = 0;                          // 0 = AK-47, 1 = SVD Dragunov, 3 = PKM, 4 = RPG-7
    public static int PkmOptic = 0;                               // the machine gun's sight: 0 iron sights, 1 holographic sight, 2 red-dot sight, 3 4x prismatic (all 5 GPMGs)
    // THE STRICT RULE OF WHAT ONE MAN CARRIES (README 8a): a machine gun, ONE second weapon, ONE kind of grenade, a knife.
    //   machine gun + assault rifle | machine gun + RPG-7 with four rounds | machine gun + sniper rifle
    public static int MachineGun = 0;                             // 0 = PKM, 1 = M249 SAW, 2 = HK MG5, 3 = M240B, 4 = PKP Pecheneg
    public static int SecondWeapon = 0;                           // 0 = AK-47, 1 = RPG-7 with four rounds, 2 = SVD Dragunov
    public static int Rifle = 0;                                  // the assault rifle he takes: 0 = AK-47, 1 = AK-74, 2 = AK-12, 3 = AK-103 black, 4 = AK-103 green (each when its model is installed: GunFactory.RifleInstalled)
    public static int RifleStock = 0;                             // the stock on a rifle of the arsenal (1-4): 0 its own, 1 EVO, 2 tactical, 3 wire folder, 4 triangle folder (GunFactoryAk)
    public static int RifleCamo = 0;                              // the AK-74's, FAL's or G36's finish: 0 black polymer, 1 Saiqa desert, 2 woodland, 3 three-colour desert, 4 desert earth (GunCamo)
    public static int SvdCamo = 0, MgCamo = 0;                    // the SVD's and the machine gun's: 0 their own finish, then the same four
    public static bool RifleCamoFull = false;
    public static bool MgCamoFull = false, SvdCamoFull = false;  // the same over the machine gun's and the SVD's steel                     // the rifle's camouflage over its steel and magazine too (GunCamo)
    public static int RifleOptic = 0;                             // the rifle's optic: 0 its own sights, 1 holographic, 2 red dot, 3 4x (GunRifleOptics)
    public static bool RifleSuppressed = false;                   // the rifle's muzzle: false its own device (brake, compensator, flash hider), true a suppressor (GunRifleKit)
    public static int RifleSide = 0;                              // on the clamp on its barrel: 0 nothing, 1 a visible laser, 2 a weapon light
    public static bool MgSuppressed = false;                      // the machine gun's heat-proof can (only the M249, the HK MG5 and the PKP take one: GunFactory.MgCanFits)
    public static bool SvdSuppressed = false;                     // the SVD he takes: false with its flash hider, true with a suppressor
    public static int Uniform = CmdInt("-uniform", 0);            // his uniform, chosen before the stage: 0 three-colour desert with sand-tan gloves, 1 army olive, 2 urban grey (SoldierUniform) - body and first-person arms alike
    static int CmdInt(string flag, int def) { var a = Environment.GetCommandLineArgs(); int i = Array.IndexOf(a, flag); return i >= 0 && i + 1 < a.Length && int.TryParse(a[i + 1], out int v) ? v : def; }
    public static int Sleeves = CmdInt("-sleeves", 0);            // 0 down, 1 rolled above the elbow (the desert and the woodland only: SoldierUniform.CanRoll)
    public static int Grenade = 0;                                // 0 = fragmentation, 1 = stun, 2 = smoke: four of the one kind
    public const int GrenadeCount = 4, RpgRounds = 3;          // (the one in the tube and the two in the pack - owner, 11 Dec 2026: "1 / 2")
    /// <summary>The test harness alone carries everything (it has to try every weapon in one run).</summary>
    public static bool Unrestricted = System.Environment.CommandLine.Contains("-autotest") || System.Environment.CommandLine.Contains("-fullplaytest")
        || System.Environment.CommandLine.Contains("-threatprobe") || System.Environment.CommandLine.Contains("-squadprobe");
    /// <summary>Is weapon w (0 AK, 1 SVD, 2 knife, 3 machine gun, 4 RPG-7) on him?</summary>
    public static bool Carries(int w) => Unrestricted || w == 2 || w == 3 || (w == 0 && SecondWeapon == 0) || (w == 4 && SecondWeapon == 1) || (w == 1 && SecondWeapon == 2);
    public static int SecondIndex => SecondWeapon == 1 ? 4 : SecondWeapon == 2 ? 1 : 0;
    /// <summary>What is in his hands when the mission starts.</summary>
    public static int StartWeapon => Carries(PrimaryWeapon) ? PrimaryWeapon : 3;
    public static int TacticalEquipment = 0;                      // 0 = Smoke + Flashbang, 1 = Extra Smoke, 2 = Extra Flash
    public static int StartTimeOfDay = TimeOfDay.Fajr;             // (owner, 16 Dec 2026: every stage begins at dawn)
    public static MissionMode Mode = MissionMode.VerticalSlice;

    public static string RoleArabic(Role r) => r switch
    {
        Role.Commander => "قائد عمليات",
        Role.Breacher => "اقتحام ومشاة",
        Role.Sniper => "قناص واستطلاع",
        Role.Support => "إسناد ناري",
        Role.Recon => "استخبارات ورصد",
        Role.Medic => "إسعاف ميداني",
        _ => "مقاتل"
    };

    public static string RoleEnglish(Role r) => r switch
    {
        Role.Commander => "COMMANDER",
        Role.Breacher => "BREACHER",
        Role.Sniper => "SNIPER",
        Role.Support => "FIRE SUPPORT",
        Role.Recon => "RECON / INTEL",
        Role.Medic => "FIELD MEDIC",
        _ => "INFANTRY"
    };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        All = null; SelectedSquad.Clear();
        PrimaryWeapon = 0; MachineGun = 0; SecondWeapon = 0; Rifle = 0; RifleStock = 0; RifleCamo = 0; SvdCamo = 0; MgCamo = 0; RifleCamoFull = false; MgCamoFull = false; SvdCamoFull = false; RifleOptic = 0; RifleSuppressed = false; RifleSide = 0; SvdSuppressed = false; MgSuppressed = false; Grenade = 0; PkmOptic = 0; TacticalEquipment = 0; StartTimeOfDay = TimeOfDay.Fajr; Mode = MissionMode.VerticalSlice;
    }

    public static void EnsureLoaded()
    {
        if (All != null && All.Length == RosterCapacity) return;
        if (All != null && All.Length > 0 && All.Length != RosterCapacity) SelectedSquad.RemoveAll(id => id < 0 || id >= RosterCapacity);

        // 1. Optional external data file: Resources/Data/heroes_100.json
        var json = Resources.Load<TextAsset>("Data/heroes_100");
        if (json != null && !string.IsNullOrEmpty(json.text))
        {
            try
            {
                var parsed = JsonUtility.FromJson<RosterJson>(json.text);
                if (parsed?.heroes != null && parsed.heroes.Length >= SquadSize)
                {
                    All = parsed.heroes.Length > RosterCapacity ? parsed.heroes[..RosterCapacity] : parsed.heroes;
                    for (int i = 0; i < All.Length; i++) All[i].id = i;
                    EnsureDefaultSquad();
                    return;
                }
            }
            catch (Exception e) { Debug.LogWarning("[roster] failed to parse heroes_100.json: " + e.Message); }
        }

        // 2. Built-in 40-hero roster: THE LEGENDS FIRST - the seven men of Resources/Data/legends_manifest.json, by the names
        //    of their busts one for one, each with his own head (CharacterHeads) - then the named historical fighter with no
        //    bust yet, then structured Barqawi slots (the hero body's own face) ready to be replaced 1-to-1.
        var list = new List<HeroProfile>(RosterCapacity);
        Role[] legendRole = { Role.Commander, Role.Breacher, Role.Support, Role.Commander, Role.Breacher, Role.Sniper, Role.Recon };
        int[] legendWeapon = { 0, 0, 0, 0, 0, 1, 0 };
        var legends = CharacterHeads.Legends;
        for (int i = 0; i < legends.Length && list.Count < RosterCapacity; i++)
        {
            var lg = legends[i]; var role = legendRole[i % legendRole.Length];
            list.Add(new HeroProfile
            {
                id = list.Count, nameAr = lg.nameAr, nameEn = lg.nameEn, headKey = lg.key,
                rankAr = "من أساطير معركة الكرامة", callsignAr = lg.nameAr.Split(' ')[^1], cityAr = "بنغازي",
                bioAr = lg.nameAr == "ونيس بوخمادة" ? "قائد القوات الخاصة (الصاعقة) — قيادة ميدانية وثبات استثنائي يرفع كفاءة الفصيل بالكامل."
                      : lg.nameAr == "سالم عفاريت" ? "مقاتل اقتحام شرس في حرب الشوارع وتطهير المباني والالتفاف السريع."
                      : lg.nameAr == "بوبكر الفسي" ? "إسناد ناري وتثبيت محاور القتال الحضري تحت أشد ظروف الاشتباك."
                      : "من أبطال معركة الكرامة في بنغازي.",
                role = role, weaponIndex = legendWeapon[i % legendWeapon.Length], accuracy = 1.22f + 0.02f * (i % 4), resilience = 1.25f + 0.03f * (i % 5), voicePitch = 0.92f + 0.02f * i, historical = true
            });
        }
        if (list.Count < RosterCapacity)
            list.Add(new HeroProfile
            {
                id = list.Count, nameAr = "عزمي البرغثي", nameEn = "Azmi Al-Barghathi",
                rankAr = "قناص ورصد ميداني", callsignAr = "المرصد", cityAr = "بنغازي",
                bioAr = "رصد الأسطح والكمائن وإصابة الأهداف البعيدة بدقة عالية لتأمين تقدم الرفاق.",
                role = Role.Sniper, weaponIndex = 1, accuracy = 1.35f, resilience = 1.20f, voicePitch = 1.02f, historical = true
            });

        string[] firstNames =
        {
            "مفتاح", "فرج", "صالح", "عمر", "خالد", "طارق", "رمضان", "إبراهيم", "سعد", "منصور",
            "عادل", "نوري", "يونس", "حسين", "جمال", "فيصل", "مراد", "وليد", "أحمد", "محمد",
            "عبدالسلام", "عبدالله", "سليمان", "مصطفى", "فتحي", "ناصر", "ماجد", "أيمن", "راشد", "بشير"
        };
        string[] barqawiSurnames =
        {
            "البرعصي", "العبيدي", "الدرسي", "العرفي", "المغربي", "العقوري", "الزوي", "الفارسي", "المسماري", "الشهيبي",
            "الفيتوري", "العبار", "الورفلي", "الشهومي", "المجبري", "المنفي", "القطراني", "بوجواري", "الفضيل", "القذافي",
            "المصراتي", "بوقعيقيص", "الهوني", "بوزعيتر", "الشريف", "الحداد", "الماجري", "بوسيف", "السعيطي", "بن علي"
        };
        string[] cities = { "بنغازي", "درنة", "إجدابيا", "المرج", "البيضاء", "طبرق" };
        string[] callsigns = { "النسر", "الرعد", "السهم", "الشهاب", "الذئب", "الصامد", "المقدام", "الراصد", "البرق", "الحارس" };
        Role[] roleCycle = { Role.Breacher, Role.Support, Role.Sniper, Role.Recon, Role.Medic, Role.Breacher, Role.Support, Role.Commander };

        var rnd = new System.Random(20140516);
        for (int id = list.Count; id < RosterCapacity; id++)
        {
            string fn = firstNames[(id * 7 + rnd.Next(3)) % firstNames.Length];
            string sn = barqawiSurnames[(id * 11 + rnd.Next(5)) % barqawiSurnames.Length];
            Role role = roleCycle[id % roleCycle.Length];
            string city = cities[id % cities.Length];
            string callsign = callsigns[id % callsigns.Length] + "-" + (id + 1);
            list.Add(new HeroProfile
            {
                id = id,
                nameAr = $"{fn} {sn}",
                nameEn = $"Fighter #{id + 1} ({RoleEnglish(role)})",
                rankAr = $"مقاتل — فصيل {city}",
                callsignAr = callsign,
                cityAr = city,
                bioAr = $"مقاتل من {city} — اختصاص {RoleArabic(role)} ضمن تشكيلة الأربعين بطلاً.",
                role = role,
                weaponIndex = role == Role.Sniper ? 1 : 0,
                accuracy = role == Role.Sniper ? 1.2f : role == Role.Commander ? 1.15f : 1.0f + (float)rnd.NextDouble() * 0.16f,
                resilience = role == Role.Support ? 1.25f : role == Role.Medic ? 1.15f : 1.0f + (float)rnd.NextDouble() * 0.18f,
                voicePitch = 0.90f + (float)rnd.NextDouble() * 0.22f,
                historical = false
            });
        }
        All = list.ToArray();
        EnsureDefaultSquad();
    }

    public static void EnsureDefaultSquad()
    {
        EnsureLoaded();
        SelectedSquad.RemoveAll(id => id < 0 || id >= All.Length);          // (a save or a list from the 100: nobody past the 40)
        while (SelectedSquad.Count > SquadSize) SelectedSquad.RemoveAt(SelectedSquad.Count - 1);
        for (int i = 0; i < All.Length && SelectedSquad.Count < SquadSize; i++) if (!SelectedSquad.Contains(All[i].id)) SelectedSquad.Add(All[i].id);
    }

    public static bool IsSelected(int id) => SelectedSquad.Contains(id);

    public static void Toggle(int id)
    {
        EnsureLoaded();
        if (SelectedSquad.Contains(id)) { SelectedSquad.Remove(id); return; }
        if (SelectedSquad.Count >= SquadSize) SelectedSquad.RemoveAt(SelectedSquad.Count - 1);
        SelectedSquad.Add(id);
    }

    public static HeroProfile Get(int id)
    {
        EnsureLoaded();
        if (id >= 0 && id < All.Length) return All[id];
        return All[0];
    }

    public static List<HeroProfile> GetSelectedProfiles()
    {
        EnsureDefaultSquad();
        var res = new List<HeroProfile>(SquadSize);
        foreach (int id in SelectedSquad) res.Add(Get(id));
        return res;
    }
}
