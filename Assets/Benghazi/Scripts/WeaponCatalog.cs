using System;
using System.Collections.Generic;
using UnityEngine;

// The armoury's weapons as data (the owner: "the categories apart - machine guns, rifles, snipers, sub-machine guns,
// pistols, launchers, grenades - and a structure that takes new weapons later without touching the code each time").
//
//   WeaponDef      one weapon: its category, its names and what the armoury says of it (Arabic and English, raw: the
//                  screen shapes them), its figures, what it can take (camouflage, the full coat, optics, a muzzle
//                  device), how its picture is broken down in the modification view, and what it is in the game
//                  (its binding: the machine gun the man carries, his rifle, the SVD, the RPG, a kind of grenade).
//                  Its versions (a PKM with each of its sights, the SVD with its flash hider or its suppressor) are
//                  WeaponVariants inside it, each with its own picture.
//   WeaponCatalog  the list, loaded from Resources/Weapons/WeaponCatalog (made from the defaults below by the editor
//                  command Alkarama > Weapons > Write catalogue assets, then edited there). Without the asset the same
//                  defaults are made in memory, so the game never depends on it being there.
//
// A new weapon: a WeaponDef asset in its category, added to the catalogue's list - it shows in its tab with its
// picture (modelResource: a prefab under Resources) and its figures. To be TAKEN into the field it needs a binding the
// game knows how to carry (WeaponController); one without ("None") is shown as "not issued yet", never as a choice
// that silently does nothing. The categories with no weapon yet (sub-machine guns, pistols) say so in their tab.
[CreateAssetMenu(menuName = "Alkarama/Weapon catalogue", fileName = "WeaponCatalog")]
public class WeaponCatalog : ScriptableObject
{
    public WeaponDef[] weapons = new WeaponDef[0];

    public const int CategoryCount = 7;
    public static string CategoryAr(WeaponCategory c) => c switch
    {
        WeaponCategory.MachineGun => "الرشاشات", WeaponCategory.Rifle => "البنادق", WeaponCategory.Sniper => "القناصات",
        WeaponCategory.Smg => "الغدارات", WeaponCategory.Pistol => "المسدسات", WeaponCategory.Launcher => "القواذف", _ => "القنابل"
    };
    public static string CategoryEn(WeaponCategory c) => c switch
    {
        WeaponCategory.MachineGun => "MACHINE GUNS", WeaponCategory.Rifle => "RIFLES", WeaponCategory.Sniper => "SNIPERS",
        WeaponCategory.Smg => "SMGs", WeaponCategory.Pistol => "PISTOLS", WeaponCategory.Launcher => "LAUNCHERS", _ => "GRENADES"
    };

    static WeaponCatalog current;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { current = null; byEntry.Clear(); }

    /// <summary>The catalogue: the asset if there is one (and it is whole), else the defaults.</summary>
    public static WeaponCatalog Get()
    {
        if (current) return current;
        var a = Resources.Load<WeaponCatalog>("Weapons/WeaponCatalog");
        bool whole = a && a.weapons != null && a.weapons.Length > 0;
        if (whole) foreach (var w in a.weapons) if (!w) { whole = false; break; }
        current = whole ? a : Defaults();
        if (a && !whole) Debug.LogWarning("[weapons] the catalogue asset is empty or has a missing entry: the built-in list is used");
        return current;
    }

    public IEnumerable<WeaponDef> In(WeaponCategory c) { foreach (var w in weapons) if (w && w.category == c) yield return w; }
    public WeaponDef Find(WeaponBinding b, int key) { foreach (var w in weapons) if (w && w.binding == b && (b == WeaponBinding.Svd || b == WeaponBinding.Rpg || w.bindingKey == key)) return w; return null; }

    static readonly Dictionary<int, (WeaponDef, WeaponVariant)> byEntry = new();
    /// <summary>The weapon and version a preview picture shows.</summary>
    public (WeaponDef def, WeaponVariant v) ByEntry(int entry)
    {
        if (byEntry.Count == 0)
            foreach (var w in weapons) if (w) foreach (var v in w.variants) if (v != null && v.previewEntry >= 0) byEntry[v.previewEntry] = (w, v);
        return byEntry.TryGetValue(entry, out var r) ? r : (null, null);
    }

    // ---------------------------------------------------------------------------------------------------------
    // The defaults: the armoury as it was written in GameStart, moved here word for word
    static WeaponVariant V(string key, int entry, string subAr, string subEn, string l1Ar, string l1En, string l2Ar, string l2En, Vector3 stats, string mag, string reload, string sightAr = "", string sightEn = "", string nameAr = null, string nameEn = null)
        => new WeaponVariant { key = key, previewEntry = entry, subAr = subAr, subEn = subEn, line1Ar = l1Ar, line1En = l1En, line2Ar = l2Ar, line2En = l2En, stats = stats, mag = mag, reload = reload, sightAr = sightAr, sightEn = sightEn, nameAr = nameAr, nameEn = nameEn };

    static WeaponDef W(string id, WeaponCategory c, string ar, string en, WeaponBinding b, int key, bool camo, bool full, bool optics, bool muzzle, float kg, Vector3 cuts, params WeaponVariant[] vs)
    {
        var d = CreateInstance<WeaponDef>(); d.name = id; d.id = id; d.category = c; d.nameAr = ar; d.nameEn = en; d.binding = b; d.bindingKey = key;
        d.camo = camo; d.fullCoat = full; d.optics = optics; d.muzzle = muzzle; d.side = b == WeaponBinding.Rifle; d.stocks = b == WeaponBinding.Rifle && GunFactory.RifleTakesStocks(key); d.weightKg = kg; d.explodeCuts = cuts; d.variants = vs; return d;      // (side: the assault rifles, the barrel clamp of GunRifleKit)
    }

    public static WeaponCatalog Defaults()
    {
        var c = CreateInstance<WeaponCatalog>(); c.name = "WeaponCatalog (built in)";
        const string mgHoloL1 = "نافذة مربعة واسعة فيها حلقة تحيط بنقطة: أسرع التقاط للهدف القريب والمتحرك.", mgHoloL1En = "A wide square window, a ring round a dot: the fastest on to a close or moving target.";
        const string dotL2 = "مجال رؤيته أضيق من الهولوغرافي، ونقطته أصغر وأوضح في الضوء القوي.", dotL2En = "A narrower view than the holographic sight; a smaller dot, clearer in strong light.";
        c.weapons = new[]
        {
            // ---- the 5 real General-Purpose Machine Guns: every man carries one ----
            W("pkm", WeaponCategory.MachineGun, "رشاش PKM", "PKM", WeaponBinding.MachineGun, 0, true, true, true, true, 7.5f + 4 * 3.9f, new Vector3(0.27f, 0.60f, 0.93f),
                V("iron", 1, "رشاش متوسط  ·  7.62×54R  ·  تلقيم يميني  ·  شريط 100 طلقة", "General-purpose MG  ·  7.62×54R  ·  Right-fed  ·  100-round belt",
                    "النسخة القتالية الكلاسيكية: تلقيم من اليمين وقذف يساري، متانة أسطورية ومهداف حديدي واسع.", "Classic Kalashnikov GPMG: right-fed, left-eject, legendary reliability with wide iron sights.",
                    "ارمِ برشقات قصيرة من 3 إلى 5 طلقات؛ السند أسفل أسطوانة الغاز.", "Fire controlled 3–5 round bursts; support hand grips beneath the gas tube.",
                    new Vector3(0.66f, 0.62f, 0.85f), "100 / 300", "6.4", "مهداف حديدي", "Iron sights", "رشاش PKM · بدون ناظور", "PKM · IRON SIGHTS"),
                V("holo", 2, "رشاش متوسط  ·  ناظور هولوغرافي  ·  100 طلقة", "General-purpose MG  ·  holographic sight  ·  100 rounds", mgHoloL1, mgHoloL1En,
                    "الحلقة بارتفاع رجل على 90 متراً، وتبقى صالحة ولو تغطى جزء من الزجاج.", "The ring is a man's height at 90 m, and it still works with part of the glass covered.",
                    new Vector3(0.66f, 0.68f, 0.85f), "100 / 300", "6.4", "هولوغرافي: حلقة ونقطة", "Holographic: ring and dot", "رشاش PKM · هولوغرافي", "PKM · HOLOGRAPHIC"),
                V("reddot", 3, "رشاش متوسط  ·  ناظور النقطة الحمراء  ·  100 طلقة", "General-purpose MG  ·  red-dot sight  ·  100 rounds",
                    "أنبوب دائري فيه نقطة حمراء واحدة: أدق النسخ على المسافات المتوسطة والبعيدة.", "A round tube with a single red dot: precise at medium and long range.", dotL2, dotL2En,
                    new Vector3(0.66f, 0.76f, 0.85f), "100 / 300", "6.4", "نقطة حمراء واحدة", "Single red dot", "رشاش PKM · نقطة حمراء", "PKM · RED DOT"),
                V("4x", 17, "رشاش متوسط  ·  ناظور مقرّب 4×  ·  100 طلقة", "General-purpose MG  ·  4x sight  ·  100 rounds",
                    "ناظور منشوري 4× على سكة الغطاء: إسناد ناري بعيد المدى بقدرة اختراق عالية.", "4x prismatic optic on the top rail: long-range 7.62x54R suppression.",
                    "للتثبيت الناري البعيد؛ مجاله ضيق (7°) فهو أبطأ على الهدف القريب.", "For long-range fire support; narrow 7° field is slower up close.",
                    new Vector3(0.66f, 0.86f, 0.85f), "100 / 300", "6.4", "ناظور 4×: سهم أحمر وعلامات مسافة", "4x sight: red chevron and range marks", "رشاش PKM · ناظور 4×", "PKM · 4x SIGHT")),

            W("m249", WeaponCategory.MachineGun, "رشاش M249 SAW", "M249 SAW", WeaponBinding.MachineGun, 1, true, true, true, true, 7.5f + 4 * 1.6f, new Vector3(0.30f, 0.62f, 0.92f),
                V("iron", 4, "رشاش خفيف  ·  5.56×45  ·  تلقيم يساري  ·  حقيبة 100 طلقة", "Light machine gun  ·  5.56×45 NATO  ·  Left-fed  ·  100-round pouch",
                    "أقصر وأخف ارتداداً وأسرع رمياً (800 طلقة/د)، مثالي للاقتحام والحركة السريعة.", "Compact, low-recoil 800 RPM squad automatic weapon built for aggressive assaults.",
                    "طلقته أخف: ضررها أقل قليلاً لكن ثباتها عالٍ في الرشقات المتصلة.", "Lighter 5.56 round trades punch for superb controllability in sustained bursts.",
                    new Vector3(0.46f, 0.58f, 1.0f), "100 / 300", "5.6", "مهداف حديدي", "Iron sights", "رشاش M249 · بدون ناظور", "M249 SAW · IRON SIGHTS"),
                V("holo", 5, "رشاش خفيف  ·  ناظور هولوغرافي  ·  100 طلقة", "Light machine gun  ·  holographic sight  ·  100 rounds", mgHoloL1, mgHoloL1En,
                    "مع ارتداد الـ M249 الخفيف تبقى الحلقة على الهدف طوال الرشقة.", "With the M249's light recoil the ring stays on the target through the burst.",
                    new Vector3(0.46f, 0.64f, 1.0f), "100 / 300", "5.6", "هولوغرافي: حلقة ونقطة", "Holographic: ring and dot", "رشاش M249 · هولوغرافي", "M249 SAW · HOLOGRAPHIC"),
                V("reddot", 6, "رشاش خفيف  ·  ناظور النقطة الحمراء  ·  100 طلقة", "Light machine gun  ·  red-dot sight  ·  100 rounds",
                    "أنبوب دائري فيه نقطة حمراء واحدة: أدق النسخ على المسافات المتوسطة.", "A round tube with a single red dot: precise at medium range.", dotL2, dotL2En,
                    new Vector3(0.46f, 0.72f, 1.0f), "100 / 300", "5.6", "نقطة حمراء واحدة", "Single red dot", "رشاش M249 · نقطة حمراء", "M249 SAW · RED DOT"),
                V("4x", 13, "رشاش خفيف  ·  ناظور مقرّب 4×  ·  100 طلقة", "Light machine gun  ·  4x sight  ·  100 rounds",
                    "ناظور منشوري بتكبير 4×: سهم أحمر مضيء، وتحته علامات الهبوط من 400 إلى 800 متر.", "A 4x prismatic sight: a lit red chevron, and under it the drop marks from 400 to 800 m.",
                    "للرمي البعيد من الحامل الثنائي؛ مجاله ضيق (7°) فهو أبطأ على الهدف القريب.", "For long bursts off the bipod; narrow 7° field is slower on a close target.",
                    new Vector3(0.46f, 0.84f, 1.0f), "100 / 300", "5.6", "ناظور 4×: سهم أحمر وعلامات مسافة", "4x sight: red chevron and range marks", "رشاش M249 · ناظور 4×", "M249 SAW · 4x SIGHT")),

            W("hk_mg5", WeaponCategory.MachineGun, "رشاش HK MG5 الألماني", "HK MG5", WeaponBinding.MachineGun, 2, true, true, true, true, 9.9f + 4 * 3.2f, new Vector3(0.29f, 0.61f, 0.92f),
                V("iron", 18, "رشاش أغراض عامة حديث  ·  7.62×51 الناتو  ·  تلقيم يساري  ·  100 طلقة", "Modern German GPMG  ·  7.62×51 NATO  ·  Left-fed  ·  100-round belt",
                    "رشاش النخبة الألماني من Heckler & Koch: دقة استثنائية ومعدل رمي 720 طلقة/د مع تحكم فائق.", "Heckler & Koch's flagship 7.62 NATO GPMG: 720 RPM, surgical precision, refined recoil balance.",
                    "تلقيم يساري وقذف يميني وسكة بيكاتيني كاملة على الغطاء العلوي.", "Left-fed, right-ejecting with full-length NATO rail for every optic.",
                    new Vector3(0.65f, 0.74f, 0.92f), "100 / 300", "5.8", "مهداف حديدي", "Iron sights", "رشاش HK MG5 · بدون ناظور", "HK MG5 · IRON SIGHTS"),
                V("holo", 19, "رشاش حديث  ·  ناظور هولوغرافي  ·  7.62×51 الناتو", "Modern German GPMG  ·  holographic sight  ·  7.62×51 NATO", mgHoloL1, mgHoloL1En,
                    "توازن ألماني مثالي بين قوة 7.62 الناتو وسرعة الاشتباك في الشوارع.", "Combines 7.62 NATO stopping power with lightning-fast urban target acquisition.",
                    new Vector3(0.65f, 0.80f, 0.92f), "100 / 300", "5.8", "هولوغرافي: حلقة ونقطة", "Holographic: ring and dot", "رشاش HK MG5 · هولوغرافي", "HK MG5 · HOLOGRAPHIC"),
                V("reddot", 20, "رشاش حديث  ·  نقطة حمراء  ·  7.62×51 الناتو", "Modern German GPMG  ·  red-dot sight  ·  7.62×51 NATO",
                    "نقطة حمراء واضحة تثبت رشقات HK MG5 القاتلة على الأهداف المتوسطة.", "Crisp red dot maximizes the MG5's tight mid-range burst grouping.", dotL2, dotL2En,
                    new Vector3(0.65f, 0.86f, 0.92f), "100 / 300", "5.8", "نقطة حمراء واحدة", "Single red dot", "رشاش HK MG5 · نقطة حمراء", "HK MG5 · RED DOT"),
                V("4x", 21, "رشاش حديث  ·  ناظور مقرّب 4×  ·  7.62×51 الناتو", "Modern German GPMG  ·  4x sight  ·  7.62×51 NATO",
                    "قوة نارية جراحية حتى 800 متر — يجمع بين دقة بندقية القنص وكثافة الرشاش.", "Surgical suppression out to 800 m: marksman precision with belt-fed volume.",
                    "مثالي لإخماد النيران المعادية من الكورنيش والأسطح البعيدة.", "Ideal for neutralizing distant rooftops and fortified technicals.",
                    new Vector3(0.65f, 0.93f, 0.92f), "100 / 300", "5.8", "ناظور 4×: سهم أحمر وعلامات مسافة", "4x sight: red chevron and range marks", "رشاش HK MG5 · ناظور 4×", "HK MG5 · 4x SIGHT")),

            W("m240b", WeaponCategory.MachineGun, "رشاش M240B / FN MAG", "M240B (FN MAG)", WeaponBinding.MachineGun, 3, true, true, true, true, 12.5f + 4 * 3.2f, new Vector3(0.28f, 0.60f, 0.93f),
                V("iron", 22, "رشاش متوسط ثقيل  ·  7.62×51 الناتو  ·  تلقيم يساري وقذف سفلي", "Heavy GPMG  ·  7.62×51 NATO  ·  Left-fed, bottom-eject  ·  100 rounds",
                    "الرشاش الغربي الأشرس في اختراق التحصينات والمركبات، ثابت بوزنه العالي وقذفه السفلي.", "Legendary heavy 7.62 NATO workhorse: devastating penetration, bottom ejection, rock-steady weight.",
                    "قواعد المصنّع (TM 9-1005-313-10): يُسحب ذراع التعمير للخلف أولاً قبل فتح غطاء التلقيم.", "Authentic manual drill: bolt is cocked to the rear BEFORE lifting the feed cover.",
                    new Vector3(0.70f, 0.66f, 0.84f), "100 / 300", "6.2", "مهداف حديدي", "Iron sights", "رشاش M240B · بدون ناظور", "M240B · IRON SIGHTS"),
                V("holo", 23, "رشاش متوسط ثقيل  ·  ناظور هولوغرافي  ·  100 طلقة", "Heavy GPMG  ·  holographic sight  ·  100 rounds", mgHoloL1, mgHoloL1En,
                    "كثافة نيرانية ساحقة تخترق السواتر الخفيفة وتمنع العدو من رفع رأسه.", "Overwhelming barrier-punching suppression with rapid holographic tracking.",
                    new Vector3(0.70f, 0.72f, 0.84f), "100 / 300", "6.2", "هولوغرافي: حلقة ونقطة", "Holographic: ring and dot", "رشاش M240B · هولوغرافي", "M240B · HOLOGRAPHIC"),
                V("reddot", 24, "رشاش متوسط ثقيل  ·  نقطة حمراء  ·  100 طلقة", "Heavy GPMG  ·  red-dot sight  ·  100 rounds",
                    "نقطة حمراء دقيقة لتوجيه طلقات 7.62 الثقيلة نحو الآليات والتحصينات.", "Sharp single dot for directing heavy 7.62 bursts onto vehicles and bunkers.", dotL2, dotL2En,
                    new Vector3(0.70f, 0.80f, 0.84f), "100 / 300", "6.2", "نقطة حمراء واحدة", "Single red dot", "رشاش M240B · نقطة حمراء", "M240B · RED DOT"),
                V("4x", 25, "رشاش متوسط ثقيل  ·  ناظور مقرّب 4×  ·  100 طلقة", "Heavy GPMG  ·  4x sight  ·  100 rounds",
                    "أقصى مدى فعال وقوة اختراق في فئة الرشاشات المتوسطة مع ناظور 4×.", "Maximum effective reach and armor-piercing punch in the GPMG class.",
                    "انبطح أو استند إلى ساتر لحسم الاشتباكات بعيدة المدى.", "Brace behind cover or go prone to dominate long-range lanes.",
                    new Vector3(0.70f, 0.89f, 0.84f), "100 / 300", "6.2", "ناظور 4×: سهم أحمر وعلامات مسافة", "4x sight: red chevron and range marks", "رشاش M240B · ناظور 4×", "M240B · 4x SIGHT")),

            W("pkp", WeaponCategory.MachineGun, "رشاش PKP بيتشينيغ", "PKP PECHENEG", WeaponBinding.MachineGun, 4, true, true, true, true, 8.2f + 4 * 3.9f, new Vector3(0.28f, 0.61f, 0.93f),
                V("iron", 26, "رشاش روسي مطوّر  ·  7.62×54R  ·  سبطانة تبريد قسري  ·  100 طلقة", "Modernized Russian GPMG  ·  7.62×54R  ·  Forced-air shroud  ·  100 rounds",
                    "تطوير القوات الخاصة الروسية للـ PKM: سبطانة ثقيلة بتبريد هوائي قسري ودقة أعلى في الرشقات الطويلة.", "Russian Spetsnaz evolution of the PKM: heavy forced-air cooled barrel keeps groups tight under sustained fire.",
                    "تلقيم يميني وقذف يساري بقوة 7.62×54R الكاملة وثبات محسّن.", "Right-fed, left-ejecting full-power 7.62x54R with superior sustained accuracy.",
                    new Vector3(0.69f, 0.70f, 0.86f), "100 / 300", "6.2", "مهداف حديدي", "Iron sights", "رشاش PKP بيتشينيغ · بدون ناظور", "PKP PECHENEG · IRON SIGHTS"),
                V("holo", 27, "رشاش روسي مطوّر  ·  ناظور هولوغرافي  ·  100 طلقة", "Modernized Russian GPMG  ·  holographic sight  ·  100 rounds", mgHoloL1, mgHoloL1En,
                    "إسناد اقتحامي شرس بسبطانة لا تسخن سريعاً ونافذة هولوغرافية واضحة.", "Fierce assault suppression with sustained-fire barrel and wide holo window.",
                    new Vector3(0.69f, 0.76f, 0.86f), "100 / 300", "6.2", "هولوغرافي: حلقة ونقطة", "Holographic: ring and dot", "رشاش PKP بيتشينيغ · هولوغرافي", "PKP PECHENEG · HOLOGRAPHIC"),
                V("reddot", 28, "رشاش روسي مطوّر  ·  نقطة حمراء  ·  100 طلقة", "Modernized Russian GPMG  ·  red-dot sight  ·  100 rounds",
                    "نقطة حمراء تستثمر دقة السبطانة الثقيلة لـ PKP على المسافات المتوسطة.", "Single red dot leverages the Pecheneg's rigid heavy barrel at mid-range.", dotL2, dotL2En,
                    new Vector3(0.69f, 0.83f, 0.86f), "100 / 300", "6.2", "نقطة حمراء واحدة", "Single red dot", "رشاش PKP بيتشينيغ · نقطة حمراء", "PKP PECHENEG · RED DOT"),
                V("4x", 29, "رشاش روسي مطوّر  ·  ناظور مقرّب 4×  ·  100 طلقة", "Modernized Russian GPMG  ·  4x sight  ·  100 rounds",
                    "ناظور 4× يحوّل البيتشينيغ إلى منصة إسناد ثقيل فائقة الدقة حتى 800 متر.", "4x prismatic scope turns the Pecheneg into a high-precision 800 m fire-support platform.",
                    "ثبات استثنائي في الرمي المتواصل ضد التحصينات والمركبات.", "Exceptional stability during sustained bursts against fortified positions.",
                    new Vector3(0.69f, 0.91f, 0.86f), "100 / 300", "6.2", "ناظور 4×: سهم أحمر وعلامات مسافة", "4x sight: red chevron and range marks", "رشاش PKP بيتشينيغ · ناظور 4×", "PKP PECHENEG · 4x SIGHT")),

            // ---- the assault and battle rifles (the second weapon)
            W("ak47", WeaponCategory.Rifle, "بندقية AK-47", "AK-47 ASSAULT RIFLE", WeaponBinding.Rifle, 0, false, false, true, true, 3.5f + 9 * 0.82f, new Vector3(0.30f, 0.62f, 0.93f),
                V("rifle", 0, "بندقية اقتحام  ·  7.62×39  ·  30 طلقة", "Assault rifle  ·  7.62×39  ·  30 rounds",
                    "بندقية الاقتحام الأساسية: خفيفة وسريعة التلقيم.", "The standard assault rifle: light and quick to reload.",
                    "للقتال القريب والمتوسط في الشوارع وبين المباني.", "For close and medium range in the streets and between buildings.",
                    new Vector3(0.52f, 0.50f, 0.70f), "30 / 240", "3.2", "مهداف حديدي", "Iron sights")),
            // the AK arsenal (GunFactoryAk): four rifles, each with any of five stocks (the stock is chosen in the modification view)
            W("ak74", WeaponCategory.Rifle, "بندقية AK-74", "AK-74 ASSAULT RIFLE", WeaponBinding.Rifle, 1, true, true, true, true, 3.3f + 9 * 0.55f, new Vector3(0.30f, 0.60f, 0.915f),
                V("rifle", 14, "بندقية اقتحام  ·  5.45×39  ·  30 طلقة", "Assault rifle  ·  5.45×39  ·  30 rounds",
                    "الكلاشنيكوف بعيار أصغر وأسرع: ارتداد أخف ومسار أكثر استقامة.", "The Kalashnikov in a smaller, faster calibre: lighter recoil, a flatter path.",
                    "أثاث خشبي مصفّح وكابح فوهة كبير: يبقى على الهدف في الرشقات.", "Laminated wood furniture and a big muzzle brake: it stays on target in bursts.",
                    new Vector3(0.48f, 0.56f, 0.72f), "30 / 240", "3.2", "مهداف حديدي", "Iron sights")),
            W("ak12", WeaponCategory.Rifle, "بندقية AK-12", "AK-12 ASSAULT RIFLE", WeaponBinding.Rifle, 2, true, true, true, true, 3.5f + 9 * 0.55f, new Vector3(0.30f, 0.60f, 0.93f),
                V("rifle", 15, "بندقية اقتحام حديثة  ·  5.45×39  ·  30 طلقة", "Modern assault rifle  ·  5.45×39  ·  30 rounds",
                    "الجيل الأحدث من الكلاشنيكوف: سكة علوية كاملة للمناظير ورمي أسرع (700 طلقة/د).", "The newest Kalashnikov: a full top rail for optics and a faster rate of fire (700 rpm).",
                    "مهدافها الخلفي فتحة دائرية في مؤخرة الغطاء: خط تسديد أطول ورمي أثبت.", "Its rear sight is an aperture at the back of the cover: a longer sight line, steadier fire.",
                    new Vector3(0.48f, 0.60f, 0.76f), "30 / 240", "3.1", "فتحة خلفية وشعيرة", "Aperture and post")),
            W("ak103b", WeaponCategory.Rifle, "بندقية AK-103 سوداء", "AK-103 BLACK", WeaponBinding.Rifle, 3, true, true, true, true, 3.4f + 9 * 0.80f, new Vector3(0.30f, 0.60f, 0.915f),
                V("rifle", 16, "بندقية اقتحام  ·  7.62×39  ·  30 طلقة  ·  أثاث بوليمر أسود", "Assault rifle  ·  7.62×39  ·  30 rounds  ·  black polymer furniture",
                    "طلقة الـ AK-47 القوية في بندقية حديثة: أثاث بوليمر وكابح فوهة.", "The AK-47's hard-hitting round in a modern rifle: polymer furniture and a muzzle brake.",
                    "ضررها أعلى من 5.45 وارتدادها أقوى: برشقات قصيرة بين المباني.", "More hit than the 5.45 and more kick: short bursts between the buildings.",
                    new Vector3(0.52f, 0.54f, 0.70f), "30 / 240", "3.2", "مهداف حديدي", "Iron sights")),
            W("ak103g", WeaponCategory.Rifle, "بندقية AK-103 خضراء", "AK-103 GREEN", WeaponBinding.Rifle, 4, true, true, true, true, 3.4f + 9 * 0.80f, new Vector3(0.30f, 0.60f, 0.915f),
                V("rifle", 30, "بندقية اقتحام  ·  7.62×39  ·  30 طلقة  ·  أثاث زيتي", "Assault rifle  ·  7.62×39  ·  30 rounds  ·  olive furniture",
                    "النسخة ذات الأثاث الزيتي: الطلقة والأداء نفساهما.", "The olive-furniture version: the same round and the same handling.",
                    "أقل ظهوراً بين الأشجار والركام؛ برشقات قصيرة بين المباني.", "Less seen among trees and rubble; short bursts between the buildings.",
                    new Vector3(0.52f, 0.54f, 0.70f), "30 / 240", "3.2", "مهداف حديدي", "Iron sights")),
            // the NATO rifles (GunFactoryAk, 13 Dec 2026): each with its own stock; the optic stands on its own top rail
            W("m4a1", WeaponCategory.Rifle, "بندقية M4A1", "M4A1 CARBINE", WeaponBinding.Rifle, 5, true, true, true, true, 3.0f + 9 * 0.49f, new Vector3(0.30f, 0.60f, 0.915f),
                V("rifle", 31, "كاربين  ·  5.56×45  ·  30 طلقة", "Carbine  ·  5.56×45  ·  30 rounds",
                    "خفيفة وقصيرة وسريعة التلقيم: الأسرع في اليد بين البنادق.", "Light, short and quick to reload: the fastest rifle in the hand.",
                    "سكة علوية كاملة ومهداف خلفي بفتحة دائرية قابل للطي.", "A full top rail and a flip-up aperture rear sight.",
                    new Vector3(0.46f, 0.60f, 0.82f), "30 / 240", "2.8", "مهداف حديدي قابل للطي", "Flip-up iron sights")),
            W("hk416", WeaponCategory.Rifle, "بندقية HK416", "HK416 ASSAULT RIFLE", WeaponBinding.Rifle, 6, true, true, true, true, 3.5f + 9 * 0.49f, new Vector3(0.30f, 0.60f, 0.915f),
                V("rifle", 32, "بندقية اقتحام  ·  5.56×45  ·  30 طلقة  ·  طلاء رملي", "Assault rifle  ·  5.56×45  ·  30 rounds  ·  sand finish",
                    "مكبس غاز قصير: تبقى نظيفة وموثوقة في الغبار والرمل.", "A short-stroke gas piston: it stays clean and reliable in dust and sand.",
                    "أثقل قليلاً من M4 وأثبت في الرشقات.", "A little heavier than the M4 and steadier in bursts.",
                    new Vector3(0.47f, 0.64f, 0.78f), "30 / 240", "3.0", "مهداف حديدي قابل للطي", "Flip-up iron sights")),
            W("hk417", WeaponCategory.Rifle, "بندقية HK417", "HK417 BATTLE RIFLE", WeaponBinding.Rifle, 7, true, true, true, true, 4.4f + 9 * 0.70f, new Vector3(0.30f, 0.60f, 0.915f),
                V("rifle", 33, "بندقية رامي محدد  ·  7.62×51  ·  20 طلقة", "Marksman rifle  ·  7.62×51  ·  20 rounds",
                    "طلقة 7.62 الثقيلة: ضرر ومدى أكبر، للرمي الدقيق البعيد.", "The heavy 7.62 round: more hit and reach, for precise long shots.",
                    "ثقيلة وارتدادها قوي ومخزنها 20 طلقة: طلقات مفردة ورشقات قصيرة.", "Heavy, hard-kicking, a 20-round magazine: single shots and short bursts.",
                    new Vector3(0.66f, 0.80f, 0.52f), "20 / 160", "3.3", "مهداف حديدي قابل للطي", "Flip-up iron sights")),
            W("scarh", WeaponCategory.Rifle, "بندقية SCAR-H", "SCAR-H BATTLE RIFLE", WeaponBinding.Rifle, 8, true, true, true, true, 3.6f + 9 * 0.70f, new Vector3(0.30f, 0.60f, 0.915f),
                V("rifle", 34, "بندقية قتال  ·  7.62×51  ·  20 طلقة  ·  مقبض تلقيم جانبي", "Battle rifle  ·  7.62×51  ·  20 rounds  ·  side charging handle",
                    "طلقة 7.62 في هيكل أخف من HK417: مقبض التلقيم على الجانب الأيسر.", "The 7.62 round in a lighter frame than the HK417: the charging handle on the left.",
                    "أخمص قابل للطي وسكة علوية طويلة؛ ارتداد قوي.", "A folding stock and a long top rail; a hard kick.",
                    new Vector3(0.66f, 0.76f, 0.56f), "20 / 160", "3.2", "مهداف حديدي قابل للطي", "Flip-up iron sights")),
            W("hk437", WeaponCategory.Rifle, "بندقية HK437", "HK437 CARBINE", WeaponBinding.Rifle, 9, true, true, true, true, 3.1f + 9 * 0.55f, new Vector3(0.30f, 0.60f, 0.915f),
                V("rifle", 35, "كاربين قتال قريب  ·  300 BLK.  ·  30 طلقة", "Close-quarters carbine  ·  .300 BLK  ·  30 rounds",
                    "قصيرة وسريعة بين الغرف: طلقة ثقيلة بطيئة تضرب بقوة عن قرب.", "Short and quick between rooms: a heavy, slow round that hits hard up close.",
                    "تفقد قوتها بعد 300 متر؛ تعمل جيداً مع كاتم الصوت.", "It falls off past 300 m; it works well with the suppressor.",
                    new Vector3(0.54f, 0.44f, 0.84f), "30 / 240", "3.0", "مهداف حديدي قابل للطي", "Flip-up iron sights")),
            W("famas", WeaponCategory.Rifle, "بندقية FAMAS", "FAMAS ASSAULT RIFLE", WeaponBinding.Rifle, 10, true, true, true, true, 3.6f + 10 * 0.42f, new Vector3(0.30f, 0.60f, 0.915f),
                V("rifle", 36, "بندقية بولباب  ·  5.56×45  ·  25 طلقة", "Bullpup rifle  ·  5.56×45  ·  25 rounds",
                    "المخزن خلف القبضة: سبطانة طويلة في بندقية قصيرة، ومعدل رمي عالٍ جداً.", "The magazine behind the grip: a long barrel in a short rifle, and a very high rate of fire.",
                    "المهداف داخل مقبض الحمل؛ مخزن 25 طلقة يفرغ بسرعة.", "The sights inside the carrying handle; a 25-round magazine empties fast.",
                    new Vector3(0.45f, 0.58f, 0.80f), "25 / 225", "3.4", "مهداف داخل مقبض الحمل", "Sights in the carrying handle")),
            W("g36k", WeaponCategory.Rifle, "بندقية G36K", "G36K CARBINE", WeaponBinding.Rifle, 11, true, true, true, true, 3.3f + 9 * 0.46f, new Vector3(0.30f, 0.60f, 0.915f),
                V("rifle", 37, "كاربين  ·  5.56×45  ·  30 طلقة  ·  هيكل بوليمر", "Carbine  ·  5.56×45  ·  30 rounds  ·  polymer body",
                    "هيكل بوليمر خفيف ومخزن شفاف ترى فيه الطلقات الباقية.", "A light polymer body and a translucent magazine that shows the rounds left.",
                    "مقبض التلقيم أعلى الهيكل تحت سكة الحمل؛ أخمص قابل للطي.", "The charging handle on top under the carrying rail; a folding stock.",
                    new Vector3(0.46f, 0.58f, 0.80f), "30 / 240", "3.0", "فتحة خلفية وشعيرة", "Aperture and post")),

            // ---- the sniper and marksman rifles
            W("svd", WeaponCategory.Sniper, "قناصة دراغونوف SVD", "SVD DRAGUNOV SNIPER RIFLE", WeaponBinding.Svd, 0, true, true, false, true, 2.6f + 6 * 0.35f, new Vector3(0.26f, 0.64f, 0.95f),
                V("flash", 7, "بندقية قنص نصف آلية  ·  7.62×54  ·  ناظور PSO-1  ·  10 طلقات", "Semi-automatic marksman rifle  ·  7.62×54R  ·  PSO-1 sight  ·  10 rounds",
                    "طلقة دقيقة مع كل ضغطة زناد حتى 800 متر: للقناصين ورماة الأسطح.", "A precise round with each pull of the trigger, out to 800 m: for snipers and men on the roofs.",
                    "ناظور PSO-1 بتكبير 4×: سهم التصويب، وسلّم التصحيح، ومنحنى قياس المسافة لرجل طوله 1.7 م.", "The 4x PSO-1: the aiming chevron, the windage scale and the range-finding curve for a 1.7 m man.",
                    new Vector3(0.88f, 0.95f, 0.34f), "10 / 50", "2.7", "ناظور PSO-1 · مخمد اللهب", "PSO-1 sight · flash hider"),
                V("suppressed", 12, "بندقية قنص نصف آلية  ·  كاتم صوت  ·  ناظور PSO-1  ·  10 طلقات", "Semi-automatic marksman rifle  ·  suppressor  ·  PSO-1 sight  ·  10 rounds",
                    "لا لهب عند الفوهة، وصوت مكتوم لا يسمعه العدو إلا من قريب: تبقى مختبئاً بعد الطلقة.", "No flame at the muzzle and a muffled report the enemy hears only close by: you stay hidden after the shot.",
                    "الطلقة أسرع من الصوت فيبقى صوت فرقعتها؛ والكاتم يطيل البندقية ويثقلها قليلاً.", "The bullet is still supersonic, so its crack remains; the suppressor makes the rifle a little longer and heavier.",
                    new Vector3(0.86f, 0.92f, 0.34f), "10 / 50", "2.7", "ناظور PSO-1 · كاتم صوت", "PSO-1 sight · suppressor", "قناصة دراغونوف SVD · بكاتم صوت", "SVD DRAGUNOV · SUPPRESSED")),

            // ---- the launchers
            W("rpg7", WeaponCategory.Launcher, "قاذف RPG-7", "RPG-7 LAUNCHER", WeaponBinding.Rpg, 0, false, false, false, false, 6.3f + 4 * 2.6f, Vector3.zero,
                V("rpg", 8, "قاذف مضاد للآليات  ·  4 قذائف: واحدة ملقّمة + 3 على الظهر", "Anti-vehicle launcher  ·  4 rounds: 1 loaded + 3 on the back",
                    "السلاح الذي يدمّر الآليات المسلحة والسيارات المفخخة قبل وصولها.", "The weapon that destroys technicals and car bombs before they reach you.",
                    "تلقيمه بطيء وخلفه لهب: تأكد أن لا أحد ولا جدار وراءك.", "Slow to load, and it throws flame behind: nobody and no wall at your back.",
                    new Vector3(1f, 0.58f, 0.07f), "1 / 3", "4.8", "مهداف القاذف", "Launcher sight")),

            // ---- the grenades (one kind, four of them)
            W("m67", WeaponCategory.Grenade, "قنبلة يدوية قتالية  ·  M67", "Fragmentation grenade  ·  M67", WeaponBinding.Grenade, 0, false, false, false, false, 4 * 0.45f, Vector3.zero,
                V("frag", 9, "جسم فولاذي كروي  ·  صاعق 4 – 5 ثوانٍ  ·  × 4", "Round steel body  ·  4 – 5 s fuze  ·  × 4",
                    "تُرمى من وراء ساتر إلى غرفة أو خندق: شظاياها قاتلة حتى 5 أمتار وخطرة حتى 15.", "Thrown from cover into a room or a trench: lethal to 5 m, dangerous to 15.",
                    "اسحب الحلقة واترك الذراع ثم انبطح: لا تُرمى في مكان مكشوف أمامك.", "Pull the ring, let the spoon fly, get down: never into open ground in front of you.",
                    new Vector3(0.95f, 0.30f, 0.10f), "4", "3.5")),
            W("m84", WeaponCategory.Grenade, "قنبلة صوتية  ·  M84", "Stun grenade  ·  M84", WeaponBinding.Grenade, 1, false, false, false, false, 4 * 0.24f, Vector3.zero,
                V("stun", 10, "أنبوب فولاذي مثقوب  ·  وميض وانفجار بلا شظايا  ·  × 4", "Pierced steel tube  ·  flash and bang, no fragments  ·  × 4",
                    "تعمي وتصمّ من في الغرفة لثوانٍ: ادخل خلفها مباشرة قبل أن يفيقوا.", "Blinds and deafens a room for seconds: go in right behind it before they recover.",
                    "لا تقتل: هي للاقتحام وإنقاذ الرهائن، لا لتطهير الشارع.", "It does not kill: it is for entering rooms and rescues, not for clearing a street.",
                    new Vector3(0.15f, 0.30f, 0.10f), "4", "1.4")),
            W("m18", WeaponCategory.Grenade, "قنبلة دخانية  ·  M18", "Smoke grenade  ·  M18", WeaponBinding.Grenade, 2, false, false, false, false, 4 * 0.54f, Vector3.zero,
                V("smoke", 11, "علبة فولاذية  ·  ستار دخان 60 – 90 ثانية  ·  × 4", "Steel can  ·  a smoke screen for 60 – 90 s  ·  × 4",
                    "ستار بينك وبين القناص أو الرشاش: لعبور شارع مكشوف أو سحب جريح.", "A screen between you and a sniper or a machine gun: to cross an open street or pull out a wounded man.",
                    "ارمِها بين العدو وطريقك، وراقب اتجاه الريح من البحر.", "Throw it between the enemy and your route, and mind the wind off the sea.",
                    new Vector3(0f, 0.30f, 0.10f), "4", "1.6")),
        };
        return c;
    }
}
