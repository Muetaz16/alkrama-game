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
        public string name, arabic, line;       // HUD name, the name on the menu, one line about it
        // the director: how many, how soon
        public int maxAlive;                    // enemies alive at once, at most (streets; open ground and buildings take a share of it)
        public int areaBudget;                  // men one stretch of streets sends at you before it is cleared (open ground x0.6, a building x0.5, more deeper in)
        public float interval;                  // seconds between two men coming into the fight
        public float contactDist, contactTime;  // the quiet start ends this far from the start point, or this long after your first steps
        public int maxElevated;                 // men on roofs and balconies at once
        public float straggler;                 // seconds between the odd man who still turns up in a cleared area
        // the man: how well he fights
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
    }

    public static readonly Profile[] Profiles =
    {
        new Profile { name = "BEGINNER", arabic = "مقاتل مبتدئ", line = "Few fighters, slower to react, poorer shots. They still come for you.",
            maxAlive = 4, areaBudget = 5, interval = 7f, contactDist = 40f, contactTime = 30f, maxElevated = 1, straggler = 50f,
            react = 1.6f, tempo = 1.4f, burst = -1, accuracy = 0.55f, missSpread = 1.4f, damageMin = 4f, damageMax = 6f,
            advance = 0.35f, flank = 0.2f, huntAfter = 1.5f, longSight = 80f, grenades = 1 },
        new Profile { name = "ADVANCED", arabic = "مقاتل متقدم", line = "A drilled enemy in fair numbers: he pins you from the front and comes round the side.",
            maxAlive = 7, areaBudget = 9, interval = 5f, contactDist = 34f, contactTime = 24f, maxElevated = 2, straggler = 35f,
            react = 1f, tempo = 1f, burst = 0, accuracy = 1f, missSpread = 1f, damageMin = 6f, damageMax = 10f,
            advance = 0.65f, flank = 0.4f, huntAfter = 1f, longSight = 95f, grenades = 1 },
        new Profile { name = "EXPERT", arabic = "مقاتل خبير", line = "More of them, quick and accurate. Roofs and balconies are held; every street is a trap.",
            maxAlive = 10, areaBudget = 14, interval = 3.5f, contactDist = 28f, contactTime = 20f, maxElevated = 3, straggler = 25f,
            react = 0.75f, tempo = 0.8f, burst = 0, accuracy = 1.25f, missSpread = 0.85f, damageMin = 8f, damageMax = 12f,
            advance = 0.8f, flank = 0.6f, huntAfter = 0.8f, longSight = 105f, grenades = 1 },
        new Profile { name = "YOU WILL NOT SURVIVE", arabic = "أنت لن تنجو", line = "The whole district is against you. Fast, accurate, relentless, from every side.",
            maxAlive = 14, areaBudget = 22, interval = 2.2f, contactDist = 25f, contactTime = 16f, maxElevated = 4, straggler = 15f,
            react = 0.55f, tempo = 0.62f, burst = 1, accuracy = 1.55f, missSpread = 0.7f, damageMin = 11f, damageMax = 16f,
            advance = 0.95f, flank = 0.8f, huntAfter = 0.6f, longSight = 110f, grenades = 2 },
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
