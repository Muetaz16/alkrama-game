using UnityEngine;

// How hard the fight is. Four levels, chosen on the screen before the game starts (GameStart) or with
// "-difficulty <beginner|advanced|expert|nosurvive>" on the command line:
//   BEGINNER FIGHTER      few men, slow to react, poor shots - but they still fight and still come for you
//   ADVANCED FIGHTER      the game as it was tuned: the numbers below are the ones the enemy always had
//   EXPERT FIGHTER        more of them, quicker, better shots, half of them go round your side
//   YOU WILL NOT SURVIVE  a district full of them, fast and accurate, and nearly all of them push
// The fighters are fierce at every level and none of them ever runs away; only the degree changes - how many
// there are, how fast they react, how well they shoot, how hard they press and go round you.
// EnemyAI reads how a man fights from here, EnemySpawner (the director) reads how many there are and how soon.
// Until a level is chosen everything reads ADVANCED, so nothing changes for code that never asks.
public static class Difficulty
{
    public enum Level { Beginner, Advanced, Expert, NoSurvive }

    public struct Profile
    {
        public string name, arabic, line, arabicLine; // HUD/menu name + tactical description in EN & AR
        // the director: how many, how soon
        public int maxAlive;                    // enemies alive at once, at most (streets; open ground and buildings take a share of it)
        public int areaBudget;                  // men one stretch of streets sends at you before it is cleared (open ground x0.6, a building x0.5, more deeper in)
        public float interval;                  // seconds between two men coming into the fight
        public float contactDist, contactTime;  // the quiet start ends this far from the start point, or this long after your first steps
        public int maxElevated;                 // men on roofs and balconies at once
        public float straggler;                 // seconds between the odd man who still turns up in a cleared area
        public float waveScale;                 // scales Story Mode phase targets & reinforcement waves
        // the man: how well he fights
        public float enemyHealth;               // HP per hostile (scales cleanly with chosen difficulty)
        public float react;                     // x reaction time
        public float tempo;                     // x pauses behind cover and between bursts
        public int burst;                       // rounds added to every burst
        public float accuracy;                  // x chance that a round hits
        public float missSpread;                // x how wide his misses go
        public float damageMin, damageMax;      // what one round does to you
        public float advance;                   // 0-1: how readily he leaves his cover and comes for you
        public float flank;                     // share of the men who go round your side
        public float huntAfter;                 // x seconds before he comes looking once he has lost you
        public float longSight;                 // metres a rifleman covering open ground can see and fire (everyone else: 60)
        public int grenades;
        // how awake they are (the men on foot before they know you are there; the crew of a gun truck always):
        public float awarenessRate;             // x how fast a man who has you in view makes you out
        public float instantDetectDist;         // metres: standing in the open this close to him, with a clear line, he has you at once - whichever way he faces
        public float visionHalfAngle;           // degrees either side of where he looks that he sees at all
        public float heavyReactSec;             // the gunner of a heavy gun: seconds from seeing you to his first burst
        public float turretYawSpeed;            // degrees a second his gun comes round
        public float heavyAccScale;             // x his chance to hit, and how tight his bursts are
    }

    public static readonly Profile[] Profiles =
    {
        new Profile { name = "BEGINNER", arabic = "مقاتل مبتدئ",
            line = "Fewer enemies (waves of up to 4), slower reaction, lower damage & lighter armor — ideal to learn the streets.",
            arabicLine = "عدد أقل من الخصوم (موجات حتى 4 مهاجمين)، رد فعل أبطأ وضرر أخف — مناسب للتعرّف على المحاور.",
            maxAlive = 4, areaBudget = 8, interval = 7.0f, contactDist = 40f, contactTime = 26f, maxElevated = 1, straggler = 42f, waveScale = 0.65f,
            enemyHealth = 70f, react = 1.85f, tempo = 1.55f, burst = -1, accuracy = 0.42f, missSpread = 1.55f, damageMin = 3f, damageMax = 5f,
            advance = 0.35f, flank = 0.2f, huntAfter = 1.55f, longSight = 78f, grenades = 0,
            awarenessRate = 0.65f, instantDetectDist = 6.5f, visionHalfAngle = 62f, heavyReactSec = 1.15f, turretYawSpeed = 52f, heavyAccScale = 0.55f },
        new Profile { name = "ADVANCED", arabic = "مقاتل متقدم",
            line = "Balanced tactical combat (waves of up to 6): disciplined cover use, fair accuracy and flanking.",
            arabicLine = "قتال تكتيكي متوازن (موجات حتى 6 مهاجمين): استخدام منظم للسواتر ودقة متوازنة والتفافات مدروسة.",
            maxAlive = 6, areaBudget = 14, interval = 5.2f, contactDist = 34f, contactTime = 21f, maxElevated = 2, straggler = 30f, waveScale = 1.0f,
            enemyHealth = 95f, react = 1.2f, tempo = 1.15f, burst = 0, accuracy = 0.78f, missSpread = 1.15f, damageMin = 5f, damageMax = 8f,
            advance = 0.55f, flank = 0.38f, huntAfter = 1.15f, longSight = 90f, grenades = 1,
            awarenessRate = 1.00f, instantDetectDist = 10f, visionHalfAngle = 75f, heavyReactSec = 0.70f, turretYawSpeed = 72f, heavyAccScale = 0.95f },
        new Profile { name = "EXPERT", arabic = "مقاتل خبير",
            line = "Hardcore urban battle (waves of up to 9): sharp rooftop marksmen, coordinated flanks and heavy fire.",
            arabicLine = "معركة مدن شرسة (موجات حتى 9 مهاجمين): قناصة أسطح حادّون، التفافات منسّقة ونيران كثيفة.",
            maxAlive = 9, areaBudget = 22, interval = 3.6f, contactDist = 28f, contactTime = 16f, maxElevated = 3, straggler = 20f, waveScale = 1.35f,
            enemyHealth = 115f, react = 0.85f, tempo = 0.85f, burst = 0, accuracy = 1.15f, missSpread = 0.88f, damageMin = 7f, damageMax = 11f,
            advance = 0.78f, flank = 0.58f, huntAfter = 0.85f, longSight = 102f, grenades = 2,
            awarenessRate = 1.55f, instantDetectDist = 15f, visionHalfAngle = 88f, heavyReactSec = 0.38f, turretYawSpeed = 98f, heavyAccScale = 1.30f },
        new Profile { name = "YOU WILL NOT SURVIVE", arabic = "أنت لن تنجو",
            line = "Extreme siege (waves of up to 13): relentless waves, lethal precision, grenades and constant pressure.",
            arabicLine = "حصار عنيف للغاية (موجات حتى 13 مهاجماً): موجات شرسة، دقة فتاكة وقنابل وضغط متواصل من كل الجهات.",
            maxAlive = 13, areaBudget = 34, interval = 2.4f, contactDist = 22f, contactTime = 13f, maxElevated = 4, straggler = 14f, waveScale = 1.75f,
            enemyHealth = 130f, react = 0.60f, tempo = 0.65f, burst = 1, accuracy = 1.48f, missSpread = 0.70f, damageMin = 10f, damageMax = 15f,
            advance = 0.94f, flank = 0.78f, huntAfter = 0.65f, longSight = 112f, grenades = 3,
            awarenessRate = 2.25f, instantDetectDist = 22f, visionHalfAngle = 105f, heavyReactSec = 0.18f, turretYawSpeed = 128f, heavyAccScale = 1.65f },
    };

    public static Level Current { get; private set; } = Level.Advanced;
    public static bool Chosen { get; private set; }             // false while the choice screen is up: the director waits for it
    public static Profile P => Profiles[(int)Current];
    public static string Name => Profiles[(int)Current].name;

    public static void Set(Level level, string how = "chosen")
    {
        Current = level; Chosen = true;
        var p = P;
        Debug.Log($"[director] difficulty {p.name} ({how}): at most {p.maxAlive} alive, {p.areaBudget} to a street area, one every {p.interval:F1} s");
    }

    public static bool TryParse(string s, out Level level)
    {
        level = Level.Advanced; if (string.IsNullOrEmpty(s)) return false;
        switch (s.Trim().ToLowerInvariant().Replace("-", "").Replace("_", ""))
        {
            case "beginner": case "easy": case "0": level = Level.Beginner; return true;
            case "advanced": case "normal": case "1": level = Level.Advanced; return true;
            case "expert": case "hard": case "2": level = Level.Expert; return true;
            case "nosurvive": case "nosurvival": case "youwillnotsurvive": case "3": level = Level.NoSurvive; return true;
        }
        return false;
    }

    // "-difficulty <name>" on the command line
    public static bool FromCommandLine(out Level level)
    {
        level = Level.Advanced;
        var a = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < a.Length - 1; i++) if (a[i] == "-difficulty") return TryParse(a[i + 1], out level);
        return false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { Current = Level.Advanced; Chosen = false; }
}
