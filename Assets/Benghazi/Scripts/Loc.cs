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

    public static string PkmName(int optic) => optic switch
    {
        1 => T("رشاش PKM · هولوغرافي", "PKM · HOLOGRAPHIC"),
        2 => T("رشاش PKM · نقطة حمراء", "PKM · RED DOT"),
        _ => T("رشاش PKM · بدون ناظور", "PKM · IRON SIGHTS")
    };

    public static string MgName(int kind, int optic) => kind != 1 ? PkmName(optic) : optic switch
    {
        1 => T("رشاش M249 · هولوغرافي", "M249 SAW · HOLOGRAPHIC"),
        2 => T("رشاش M249 · نقطة حمراء", "M249 SAW · RED DOT"),
        3 => T("رشاش M249 · ناظور 4×", "M249 SAW · 4x SIGHT"),
        _ => T("رشاش M249 · بدون ناظور", "M249 SAW · IRON SIGHTS")
    };

    public static string WeaponName(int index, string fallback) => index switch
    {
        0 => GunFactory.G36 ? T("بندقية G36", "G36 ASSAULT RIFLE") : GunFactory.Fal ? T("بندقية FN FAL", "FN FAL BATTLE RIFLE") : GunFactory.Ak74 ? T("بندقية AK-74", "AK-74 ASSAULT RIFLE") : T("بندقية AK-47", "AK-47 ASSAULT RIFLE"),
        1 => HeroRoster.SvdSuppressed ? T("قناصة دراغونوف SVD · بكاتم صوت", "SVD DRAGUNOV · SUPPRESSED") : T("قناصة دراغونوف SVD", "SVD DRAGUNOV SNIPER RIFLE"),
        2 => T("سكين قتالي", "COMBAT KNIFE"),
        3 => MgName(HeroRoster.MachineGun, HeroRoster.PkmOptic),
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
        0 => T("الفجر (05:40)", "DAWN (05:40)"),
        1 => T("الظهر (12:30)", "NOON (12:30)"),
        2 => T("العصر (16:00)", "AFTERNOON (16:00)"),
        3 => T("الغروب (18:50)", "SUNSET (18:50)"),
        4 => T("منتصف الليل (00:10)", "MIDNIGHT (00:10)"),
        _ => T("الفجر", "DAWN")
    };

    public static string QualityName(int level) => level switch
    {
        0 => T("منخفض", "LOW"),
        1 => T("متوسط", "MEDIUM"),
        2 => T("عالٍ (موصى به)", "HIGH (RECOMMENDED)"),
        3 => T("فائق (سينمائي)", "ULTRA (CINEMATIC)"),
        _ => T("عالٍ", "HIGH")
    };
}
