using System;
using System.IO;
using UnityEngine;

// Persistent Story Campaign Checkpoint & Mission Unlock Manager for "ثمن الكرامة" (Price of Dignity).
// Writes safely to Application.persistentDataPath/price_of_dignity_save.json (no PlayerPrefs registry failures).
public static class CheckpointSystem
{
    [Serializable]
    public class SaveData
    {
        public bool hasCheckpoint;
        public int missionIndex;        // 0 = Dawn of the Lighthouse — Part 1
        public int phaseIndex = 1;      // 1..6 inside Part 1
        public string phaseTitleAr = "";
        public string phaseTitleEn = "";
        public int difficultyLevel = 1;
        public int primaryWeapon = 0;
        public int machineGun = 0, mgOptic = 0, secondWeapon = 0, grenade = 0;
        public int timeOfDay = 0;
        public int[] selectedSquad = new[] { 0, 1, 2 };
        public int killsAtCheckpoint = 0;
        public bool part1Completed = false;
        public string savedAt = "";
    }

    static SaveData cached;
    static bool loaded;

    static string SavePath => Path.Combine(Application.persistentDataPath, "price_of_dignity_save.json");

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { cached = null; loaded = false; }

    public static SaveData Data
    {
        get
        {
            if (!loaded) Load();
            return cached;
        }
    }

    public static bool HasActiveCheckpoint => Data.hasCheckpoint && Data.phaseIndex >= 1 && Data.phaseIndex <= 6;
    public static bool AnyMissionUnlocked => Data.part1Completed;

    public static void Load()
    {
        loaded = true;
        try
        {
            if (File.Exists(SavePath))
            {
                string json = File.ReadAllText(SavePath);
                var parsed = JsonUtility.FromJson<SaveData>(json);
                if (parsed != null) { cached = parsed; return; }
            }
        }
        catch (Exception e) { Debug.LogWarning("[checkpoint] load skipped: " + e.Message); }
        cached = new SaveData();
    }

    static void Persist()
    {
        try
        {
            string dir = Path.GetDirectoryName(SavePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(SavePath, JsonUtility.ToJson(cached, true));
        }
        catch (Exception e) { Debug.LogWarning("[checkpoint] write skipped: " + e.Message); }
    }

    public static void SavePhase(int phase, string titleAr, string titleEn, int kills)
    {
        var d = Data;
        d.hasCheckpoint = true;
        d.missionIndex = 0;
        d.phaseIndex = Mathf.Clamp(phase, 1, 6);
        d.phaseTitleAr = titleAr;
        d.phaseTitleEn = titleEn;
        d.difficultyLevel = (int)Difficulty.Current;
        d.primaryWeapon = HeroRoster.PrimaryWeapon;
        d.machineGun = HeroRoster.MachineGun; d.mgOptic = HeroRoster.PkmOptic; d.secondWeapon = HeroRoster.SecondWeapon; d.grenade = HeroRoster.Grenade;
        d.timeOfDay = HeroRoster.StartTimeOfDay;
        d.selectedSquad = HeroRoster.SelectedSquad.Count == HeroRoster.SquadSize
            ? HeroRoster.SelectedSquad.ToArray()
            : new[] { 0, 1, 2 };
        d.killsAtCheckpoint = kills;
        d.savedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        Persist();
        Debug.Log($"[checkpoint] saved Phase {d.phaseIndex}/6 ({d.phaseTitleEn})");
        if (TacticalHud.Instance) TacticalHud.Instance.ShowCheckpointToast();
    }

    public static void MarkPart1Complete()
    {
        var d = Data;
        d.part1Completed = true;
        d.hasCheckpoint = false;
        d.phaseIndex = 1;
        d.savedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        Persist();
        Debug.Log("[checkpoint] Dawn of the Lighthouse Part 1 marked COMPLETE (Mission Select unlocked)");
    }

    public static void ClearCurrentCheckpoint()
    {
        var d = Data;
        d.hasCheckpoint = false;
        d.phaseIndex = 1;
        d.phaseTitleAr = "";
        d.phaseTitleEn = "";
        d.killsAtCheckpoint = 0;
        Persist();
    }

    public static void ApplyCheckpointToRoster()
    {
        var d = Data;
        HeroRoster.EnsureLoaded();
        HeroRoster.Mode = HeroRoster.MissionMode.VerticalSlice;
        HeroRoster.PrimaryWeapon = d.primaryWeapon;
        HeroRoster.MachineGun = Mathf.Clamp(d.machineGun, 0, 1); HeroRoster.PkmOptic = Mathf.Clamp(d.mgOptic, 0, HeroRoster.MachineGun == 1 ? 3 : 2); HeroRoster.SecondWeapon = Mathf.Clamp(d.secondWeapon, 0, 2); HeroRoster.Grenade = Mathf.Clamp(d.grenade, 0, 2);
        HeroRoster.StartTimeOfDay = d.timeOfDay;
        if (d.selectedSquad != null && d.selectedSquad.Length == HeroRoster.SquadSize)
        {
            HeroRoster.SelectedSquad.Clear();
            foreach (int id in d.selectedSquad) HeroRoster.SelectedSquad.Add(id);
        }
        Difficulty.Set((Difficulty.Level)Mathf.Clamp(d.difficultyLevel, 0, Difficulty.Profiles.Length - 1), "checkpoint");
    }
}
