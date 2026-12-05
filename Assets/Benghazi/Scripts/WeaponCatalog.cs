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
        d.camo = camo; d.fullCoat = full; d.optics = optics; d.muzzle = muzzle; d.side = b == WeaponBinding.Rifle; d.weightKg = kg; d.explodeCuts = cuts; d.variants = vs; return d;      // (side: the assault rifles, the barrel clamp of GunRifleKit)
    }

    public static WeaponCatalog Defaults()
    {
        var c = CreateInstance<WeaponCatalog>(); c.name = "WeaponCatalog (built in)";
        const string mgHoloL1 = "نافذة مربعة واسعة فيها حلقة تحيط بنقطة: أسرع التقاط للهدف القريب والمتحرك.", mgHoloL1En = "A wide square window, a ring round a dot: the fastest on to a close or moving target.";
        const string dotL2 = "مجال رؤيته أضيق من الهولوغرافي، ونقطته أصغر وأوضح في الضوء القوي.", dotL2En = "A narrower view than the holographic sight; a smaller dot, clearer in strong light.";
        c.weapons = new[]
        {
            // ---- the machine guns: every man carries one
            W("pkm", WeaponCategory.MachineGun, "رشاش PKM", "PKM", WeaponBinding.MachineGun, 0, true, true, true, false, 7.5f + 4 * 3.9f, new Vector3(0.27f, 0.60f, 0.93f),
                V("iron", 1, "رشاش متوسط  ·  7.62×54  ·  شريط 100 طلقة", "General-purpose MG  ·  7.62×54R  ·  100-round belt",
                    "النسخة العادية: فريضة وشعيرة، أوسع مجال رؤية ولا شيء فيها يتعطل.", "The plain gun: notch and post, the widest view, nothing to go wrong.",
                    "ارمِ برشقات قصيرة من 3 إلى 5 طلقات؛ وانبطح ليُفتح المنصب ويثبت الرشاش.", "Fire short bursts of 3 to 5; go prone and the bipod comes down to steady it.",
                    new Vector3(0.62f, 0.62f, 0.88f), "100 / 300", "6.6", "مهداف حديدي", "Iron sights", "رشاش PKM · بدون ناظور", "PKM · IRON SIGHTS"),
                V("holo", 2, "رشاش متوسط  ·  ناظور هولوغرافي  ·  100 طلقة", "General-purpose MG  ·  holographic sight  ·  100 rounds", mgHoloL1, mgHoloL1En,
                    "الحلقة بارتفاع رجل على 90 متراً، وتبقى صالحة ولو تغطى جزء من الزجاج.", "The ring is a man's height at 90 m, and it still works with part of the glass covered.",
                    new Vector3(0.62f, 0.68f, 0.88f), "100 / 300", "6.6", "هولوغرافي: حلقة ونقطة", "Holographic: ring and dot", "رشاش PKM · هولوغرافي", "PKM · HOLOGRAPHIC"),
                V("reddot", 3, "رشاش متوسط  ·  ناظور النقطة الحمراء  ·  100 طلقة", "General-purpose MG  ·  red-dot sight  ·  100 rounds",
                    "أنبوب دائري فيه نقطة حمراء واحدة: أدق النسخ على المسافات المتوسطة والبعيدة.", "A round tube with a single red dot: the most precise at medium and long range.", dotL2, dotL2En,
                    new Vector3(0.62f, 0.76f, 0.88f), "100 / 300", "6.6", "نقطة حمراء واحدة", "Single red dot", "رشاش PKM · نقطة حمراء", "PKM · RED DOT")),
            W("m249", WeaponCategory.MachineGun, "رشاش M249", "M249 SAW", WeaponBinding.MachineGun, 1, true, true, true, false, 7.5f + 4 * 1.6f, new Vector3(0.30f, 0.62f, 0.92f),
                V("iron", 4, "رشاش خفيف  ·  5.56×45  ·  حقيبة 100 طلقة", "Light machine gun  ·  5.56×45  ·  100-round pouch",
                    "أقصر وأخف ارتداداً من الـ PKM وأسرع رمياً، وله مقبض أمامي ومنصب ثنائي.", "Shorter than the PKM, softer in recoil and faster firing, with a handguard and a bipod.",
                    "طلقته أخف: ضررها ومداها أقل قليلاً. فتحة تسديد دائرية وشعيرة.", "Its round is lighter: a little less damage and reach. Aperture sight and post.",
                    new Vector3(0.46f, 0.54f, 1.0f), "100 / 300", "5.8", "مهداف حديدي", "Iron sights", "رشاش M249 · بدون ناظور", "M249 SAW · IRON SIGHTS"),
                V("holo", 5, "رشاش خفيف  ·  ناظور هولوغرافي  ·  100 طلقة", "Light machine gun  ·  holographic sight  ·  100 rounds", mgHoloL1, mgHoloL1En,
                    "مع ارتداد الـ M249 الخفيف تبقى الحلقة على الهدف طوال الرشقة.", "With the M249's light recoil the ring stays on the target through the burst.",
                    new Vector3(0.46f, 0.60f, 1.0f), "100 / 300", "5.8", "هولوغرافي: حلقة ونقطة", "Holographic: ring and dot", "رشاش M249 · هولوغرافي", "M249 SAW · HOLOGRAPHIC"),
                V("reddot", 6, "رشاش خفيف  ·  ناظور النقطة الحمراء  ·  100 طلقة", "Light machine gun  ·  red-dot sight  ·  100 rounds",
                    "أنبوب دائري فيه نقطة حمراء واحدة: أدق النسخ على المسافات المتوسطة.", "A round tube with a single red dot: the most precise at medium range.", dotL2, dotL2En,
                    new Vector3(0.46f, 0.68f, 1.0f), "100 / 300", "5.8", "نقطة حمراء واحدة", "Single red dot", "رشاش M249 · نقطة حمراء", "M249 SAW · RED DOT"),
                V("4x", 13, "رشاش خفيف  ·  ناظور مقرّب 4×  ·  100 طلقة", "Light machine gun  ·  4x sight  ·  100 rounds",
                    "ناظور منشوري بتكبير 4×: سهم أحمر مضيء، وتحته علامات الهبوط من 400 إلى 800 متر.", "A 4x prismatic sight: a lit red chevron, and under it the drop marks from 400 to 800 m.",
                    "للرمي البعيد من الحامل الثنائي؛ مجاله ضيق (7°) فهو أبطأ على الهدف القريب.", "For long bursts off the bipod; its field is narrow (7°), so it is slower on a close target.",
                    new Vector3(0.46f, 0.84f, 1.0f), "100 / 300", "5.8", "ناظور 4×: سهم أحمر وعلامات مسافة", "4x sight: red chevron and range marks", "رشاش M249 · ناظور 4×", "M249 SAW · 4x SIGHT")),

            // ---- the assault and battle rifles (the second weapon)
            W("ak47", WeaponCategory.Rifle, "بندقية AK-47", "AK-47 ASSAULT RIFLE", WeaponBinding.Rifle, 0, false, false, true, true, 3.5f + 9 * 0.82f, new Vector3(0.30f, 0.62f, 0.93f),
                V("rifle", 0, "بندقية اقتحام  ·  7.62×39  ·  30 طلقة", "Assault rifle  ·  7.62×39  ·  30 rounds",
                    "بندقية الاقتحام الأساسية: خفيفة وسريعة التلقيم.", "The standard assault rifle: light and quick to reload.",
                    "للقتال القريب والمتوسط في الشوارع وبين المباني.", "For close and medium range in the streets and between buildings.",
                    new Vector3(0.52f, 0.50f, 0.70f), "30 / 240", "3.2", "مهداف حديدي", "Iron sights")),
            W("ak74", WeaponCategory.Rifle, "بندقية AK-74", "AK-74 ASSAULT RIFLE", WeaponBinding.Rifle, 1, true, true, true, true, 3.4f + 9 * 0.70f, new Vector3(0.31f, 0.60f, 0.90f),
                V("rifle", 14, "بندقية اقتحام  ·  5.45×39  ·  30 طلقة", "Assault rifle  ·  5.45×39  ·  30 rounds",
                    "الكلاشنيكوف بعيار أصغر وأسرع: ارتداد أخف ومسار أكثر استقامة.", "The Kalashnikov in a smaller, faster calibre: lighter recoil, a flatter path.",
                    "مخزن بوليمر وكابح فوهة كبير: يبقى على الهدف في الرشقات.", "A polymer magazine and a big muzzle brake: it stays on target in bursts.",
                    new Vector3(0.48f, 0.56f, 0.72f), "30 / 240", "3.2", "مهداف حديدي", "Iron sights")),
            W("fal", WeaponCategory.Rifle, "بندقية FN FAL", "FN FAL BATTLE RIFLE", WeaponBinding.Rifle, 2, true, true, true, true, 4.3f + 9 * 0.75f, new Vector3(0.28f, 0.60f, 0.93f),
                V("rifle", 15, "بندقية معركة  ·  7.62×51  ·  20 طلقة", "Battle rifle  ·  7.62×51  ·  20 rounds",
                    "طلقة كاملة القوة: تخترق الغطاء الخفيف وتصيب بعيداً.", "A full-power round: it goes through light cover and hits far.",
                    "ارتداد قوي ومخزن أصغر: اضرب طلقة طلقة أو برشقات قصيرة.", "Hard recoil and a smaller magazine: single shots or short bursts.",
                    new Vector3(0.66f, 0.70f, 0.62f), "20 / 160", "3.4", "فتحة خلفية وشعيرة", "Aperture and post")),
            W("g36", WeaponCategory.Rifle, "بندقية G36", "G36 ASSAULT RIFLE", WeaponBinding.Rifle, 3, true, true, true, true, 3.6f + 9 * 0.50f, new Vector3(0.30f, 0.62f, 0.92f),
                V("rifle", 16, "بندقية اقتحام  ·  5.56×45  ·  30 طلقة", "Assault rifle  ·  5.56×45  ·  30 rounds",
                    "خفيفة وسريعة الرمي وثابتة: أسهل بندقية في البقاء على الهدف.", "Light, fast-firing and steady: the easiest rifle to keep on target.",
                    "منظار نقطة حمراء فوق المقبض ومقبض أمامي عمودي؛ أقل ضرراً للطلقة.", "A red dot on top of the carry handle and a vertical foregrip; less hit per round.",
                    new Vector3(0.46f, 0.60f, 0.80f), "30 / 240", "3.0", "نقطة حمراء", "Red dot")),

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
