using UnityEngine;

// Strict single-language localization system (100% Arabic OR 100% English — never mixed in the same window).
// The player selects language FIRST on startup; every menu, HUD element, compass, radio transmission,
// weapon label, difficulty name, and options panel switches completely to the selected language.
public static class Loc
{
    public enum Lang { Arabic, English }
    public static Lang Current { get; private set; } = Lang.Arabic;
    public static bool Chosen { get; private set; }
    public static bool IsArabic => Current == Lang.Arabic;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Current = Lang.Arabic; Chosen = false; }

    public static void Set(Lang lang)
    {
        Current = lang;
        Chosen = true;
    }

    public static string T(string ar, string en) => IsArabic ? ar : en;

    public static string PkmName(int optic) => MgName(0, optic);

    // (16 Dec 2026, owner: "in play the HK mark is MK and the M4A1 is MK 4; the real name stays while choosing in the armoury")
    // inPlay: the name the HUD shows with the gun in the hands
    public static string MgName(int kind, int optic, bool inPlay = false)
    {
        string baseAr = kind switch
        {
            1 => "رشاش M249",
            2 => inPlay ? "رشاش MK MG5" : "رشاش HK MG5",
            3 => "رشاش M240B",
            4 => "رشاش PKP بيتشينيغ",
            _ => "رشاش PKM"
        };
        string baseEn = kind switch
        {
            1 => "M249 SAW",
            2 => inPlay ? "MK MG5" : "HK MG5",
            3 => "M240B",
            4 => "PKP PECHENEG",
            _ => "PKM"
        };
        return optic switch
        {
            1 => T(baseAr + " · هولوغرافي", baseEn + " · HOLOGRAPHIC"),
            2 => T(baseAr + " · نقطة حمراء", baseEn + " · RED DOT"),
            3 => T(baseAr + " · ناظور 4×", baseEn + " · 4x SIGHT"),
            _ => T(baseAr + " · بدون ناظور", baseEn + " · IRON SIGHTS")
        };
    }

    /// <summary>A NATO rifle's name in the HUD (13 Dec 2026): the HK417 and the SCAR-H as battle rifles, the HK437 as a carbine.</summary>
    public static string NatoRifleName(int rk) => rk switch
    {
        GunFactory.RifleM4a1 => T("بندقية MK 4", "MK 4 CARBINE"),
        GunFactory.RifleHk416 => T("بندقية MK416", "MK416 ASSAULT RIFLE"),
        GunFactory.RifleHk417 => T("بندقية MK417", "MK417 BATTLE RIFLE"),
        GunFactory.RifleScarH => T("بندقية SCAR-H", "SCAR-H BATTLE RIFLE"),
        GunFactory.RifleHk437 => T("بندقية MK437", "MK437 CARBINE"),
        GunFactory.RifleFamas => T("بندقية FAMAS", "FAMAS ASSAULT RIFLE"),
        GunFactory.RifleG36k => T("بندقية G36K", "G36K CARBINE"),
        _ => T("بندقية", "RIFLE")
    };

    public static string WeaponName(int index, string fallback) => index switch
    {
        0 => GunFactory.NatoRifle(GunFactory.Rifle) ? NatoRifleName(GunFactory.Rifle) : GunFactory.Rifle == GunFactory.RifleAk74 ? T("بندقية AK-74", "AK-74 ASSAULT RIFLE") : GunFactory.Rifle == GunFactory.RifleAk12 ? T("بندقية AK-12", "AK-12 ASSAULT RIFLE") : GunFactory.Rifle >= GunFactory.RifleAk103B ? T("بندقية AK-103", "AK-103 ASSAULT RIFLE") : T("بندقية AK-47", "AK-47 ASSAULT RIFLE"),
        1 => HeroRoster.SvdSuppressed ? T("قناصة دراغونوف SVD · بكاتم صوت", "SVD DRAGUNOV · SUPPRESSED") : T("قناصة دراغونوف SVD", "SVD DRAGUNOV SNIPER RIFLE"),
        2 => T("سكين قتالي", "COMBAT KNIFE"),
        3 => MgName(HeroRoster.MachineGun, HeroRoster.PkmOptic, true),
        4 => T("قاذف RPG-7", "RPG-7 LAUNCHER"),
        _ => fallback
    };

    public static string DifficultyName(Difficulty.Level level) => level switch
    {
        Difficulty.Level.Beginner => T("مقاتل مبتدئ", "BEGINNER FIGHTER"),
        Difficulty.Level.Advanced => T("مقاتل متقدم", "ADVANCED FIGHTER"),
        Difficulty.Level.Expert => T("مقاتل خبير", "EXPERT FIGHTER"),
        Difficulty.Level.NoSurvive => T("أنت لن تنجو", "YOU WILL NOT SURVIVE"),
        _ => T("مقاتل متقدم", "ADVANCED FIGHTER")
    };

    public static string DifficultyDesc(Difficulty.Level level) => level switch
    {
        Difficulty.Level.Beginner => T("عدد أقل من الأعداء، رد فعل أبطأ ودقة أقل — يقاتلون بشراسة دون تراجع.", "Fewer hostiles, slower reaction and lower accuracy. They still press hard."),
        Difficulty.Level.Advanced => T("عدو مدرّب بأعداد متوازنة يثبتك بالنار ويلتف عليك من الأجنحة.", "Drilled hostiles in balanced numbers: pinning fire and flanking."),
        Difficulty.Level.Expert => T("أعداد أكبر ودقة عالية، الأسطح والشرفات محمية وكل شارع كمين.", "High numbers and precision. Rooftops held; every street is an ambush."),
        Difficulty.Level.NoSurvive => T("الحي بالكامل ضدك — سرعة ودقة فائقة وهجوم لا يتوقف من كل اتجاه.", "The whole district against you. Fast, accurate, relentless from all sides."),
        _ => ""
    };

    public static string TimeName(int i) => i switch
    {
        5 => T("الفجر (05:30)", "DAWN (05:30)"),
        0 => T("الشروق (06:12)", "SUNRISE (06:12)"),
        1 => T("الظهر (12:42)", "NOON (12:42)"),
        2 => T("العصر (16:00)", "AFTERNOON (16:00)"),
        3 => T("الغروب (18:50)", "SUNSET (18:50)"),
        4 => T("قبيل الفجر (04:30)", "PRE-DAWN (04:30)"),
        _ => T("الفجر", "DAWN")
    };

    public static string QualityName(int level) => level switch
    {
        0 => T("الدنيا (HD)", "LOW (HD 720p)"),
        1 => T("القياسية (FHD)", "STANDARD (FHD)"),
        2 => T("العليا (2K)", "HIGH (2K)"),
        3 => T("الفائقة (4K)", "ULTRA (4K)"),
        _ => T("العليا (2K)", "HIGH (2K)")
    };
}
