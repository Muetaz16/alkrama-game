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
        public int rifleCamo = 0;       // 0 black, 1 Saiqa desert, 2 woodland, 3 three-colour desert, 4 desert earth (a save from before it has none: black)
        public int svdCamo = 0, mgCamo = 0;
        public bool rifleSuppressed = false; public bool mgSuppressed = false; public int rifleSide = 0; public int uniform = 0; public int sleeves = 0; public int character = 0;      // (a save from before them: its own muzzle, nothing on the barrel)
        public int rifleOptic = 0; public bool rifleCamoFull = false, mgCamoFull = false, svdCamoFull = false;      // (a save from before them: its own sights, the furniture only)
        public int rifle = 0;           // 0 AK-47, 1 AK-74, 2 AK-12, 3 AK-103 black, 4 AK-103 green (a save from before it has none: the AK-47)
        public int rifleSet = 0;        // 1: the numbers above are the AK arsenal's (13 Dec 2026). A save from before it counted 2 = FAL, 3 = G36 - rifles the armoury no longer has: it gets the AK-47
        public int rifleStock = 0;      // the stock on a rifle of the arsenal: 0 its own, 1 EVO, 2 tactical, 3 wire folder, 4 triangle folder
        public int timeOfDay = TimeOfDay.Fajr;
        public int[] selectedSquad = new[] { 0, 1, 2 };
        public string playerName = "";      // the player's own name, raw as typed (a save from before it: none - the hero's name is shown)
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
        d.machineGun = HeroRoster.MachineGun; d.mgOptic = HeroRoster.PkmOptic; d.secondWeapon = HeroRoster.SecondWeapon; d.grenade = HeroRoster.Grenade; d.rifle = HeroRoster.Rifle; d.rifleSet = 1; d.rifleStock = HeroRoster.RifleStock; d.rifleCamo = HeroRoster.RifleCamo; d.svdCamo = HeroRoster.SvdCamo; d.mgCamo = HeroRoster.MgCamo; d.rifleOptic = HeroRoster.RifleOptic; d.rifleCamoFull = HeroRoster.RifleCamoFull; d.mgCamoFull = HeroRoster.MgCamoFull; d.svdCamoFull = HeroRoster.SvdCamoFull; d.rifleSuppressed = HeroRoster.RifleSuppressed; d.mgSuppressed = HeroRoster.MgSuppressed; d.rifleSide = HeroRoster.RifleSide; d.uniform = HeroRoster.Uniform; d.sleeves = HeroRoster.Sleeves; d.character = CharacterRoster.Selected; d.playerName = CharacterRoster.PlayerName;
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
        HeroRoster.MachineGun = Mathf.Clamp(d.machineGun, 0, GunFactory.MgCount - 1); HeroRoster.PkmOptic = Mathf.Clamp(d.mgOptic, 0, 3); HeroRoster.SecondWeapon = Mathf.Clamp(d.secondWeapon, 0, 2); HeroRoster.Grenade = Mathf.Clamp(d.grenade, 0, 2);
        int savedRifle = d.rifleSet >= 1 || d.rifle <= 1 ? d.rifle : 0;
        HeroRoster.Rifle = GunFactory.RifleInstalled(savedRifle) ? savedRifle : 0; HeroRoster.RifleStock = Mathf.Clamp(d.rifleStock, 0, GunFactory.AkStockCount - 1); HeroRoster.RifleCamo = Mathf.Clamp(d.rifleCamo, 0, GunFactory.CamoCount - 1); HeroRoster.SvdCamo = Mathf.Clamp(d.svdCamo, 0, GunFactory.CamoCount - 1); HeroRoster.MgCamo = Mathf.Clamp(d.mgCamo, 0, GunFactory.CamoCount - 1); HeroRoster.RifleOptic = Mathf.Clamp(d.rifleOptic, 0, GunFactory.RifleOpticCount - 1); HeroRoster.RifleCamoFull = d.rifleCamoFull; HeroRoster.MgCamoFull = d.mgCamoFull; HeroRoster.SvdCamoFull = d.svdCamoFull; HeroRoster.RifleSuppressed = d.rifleSuppressed; HeroRoster.MgSuppressed = d.mgSuppressed; HeroRoster.RifleSide = Mathf.Clamp(d.rifleSide, 0, 2); CharacterRoster.Restore(d.character, d.uniform, d.sleeves); if (!string.IsNullOrEmpty(d.playerName)) CharacterRoster.SetPlayerName(d.playerName); SoldierUniform.DressPlayer();      // its model gone from this copy of the game (or a number it does not know): the AK-47
        HeroRoster.StartTimeOfDay = d.timeOfDay;
        if (d.selectedSquad != null && d.selectedSquad.Length == HeroRoster.SquadSize)
        {
            // (a save from the 100-man roster: a comrade past the 40 is dropped, and the first free legends fill his place)
            HeroRoster.SelectedSquad.Clear();
            foreach (int id in d.selectedSquad) if (id >= 0 && id < HeroRoster.RosterCapacity && !HeroRoster.SelectedSquad.Contains(id)) HeroRoster.SelectedSquad.Add(id);
            HeroRoster.EnsureDefaultSquad();
        }
        Difficulty.Set((Difficulty.Level)Mathf.Clamp(d.difficultyLevel, 0, Difficulty.Profiles.Length - 1), "checkpoint");
    }
}
