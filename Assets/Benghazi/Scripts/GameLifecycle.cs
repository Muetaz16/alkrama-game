using UnityEngine;
using UnityEngine.SceneManagement;

// Centralized Scene Reload & System Lifecycle Manager for "ثمن الكرامة" (Price of Dignity).
// Solves Unity's AfterSceneLoad one-shot limitation: every time SceneManager.LoadScene reloads Corniche.unity
// (Restart Mission, Return to Main Menu, Resume Checkpoint), GameLifecycle cleanly clears all stale static
// caches and re-boots ALL 10 HDRP gameplay/HUD/squad/mission systems so the game NEVER falls back to legacy HUD!
public static class GameLifecycle
{
    public enum ReloadIntent
    {
        None,
        OpenMainMenu,
        RestartCurrentMission,
        ResumeCheckpoint,
        StartStoryPhase1,
        StartFreeAssault
    }

    public static ReloadIntent PendingIntent { get; private set; } = ReloadIntent.None;
    public static int PendingStoryPhase { get; private set; } = 1;
    static bool hooked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        PendingIntent = ReloadIntent.None;
        PendingStoryPhase = 1;
        if (hooked) { SceneManager.sceneLoaded -= OnSceneLoaded; hooked = false; }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void InitHook()
    {
        if (hooked) return;
        hooked = true;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    public static void ReloadToMainMenu()
    {
        BeginReload(ReloadIntent.OpenMainMenu, 1);
    }

    public static void RestartCurrentMission()
    {
        BeginReload(ReloadIntent.RestartCurrentMission, 1);
    }

    public static void ResumeFromCheckpoint()
    {
        if (!CheckpointSystem.HasActiveCheckpoint) { BeginReload(ReloadIntent.StartStoryPhase1, 1); return; }
        CheckpointSystem.ApplyCheckpointToRoster();
        BeginReload(ReloadIntent.ResumeCheckpoint, CheckpointSystem.Data.phaseIndex);
    }

    public static void LaunchFreshStory(int startPhase = 1)
    {
        HeroRoster.Mode = HeroRoster.MissionMode.VerticalSlice;
        BeginReload(ReloadIntent.StartStoryPhase1, Mathf.Clamp(startPhase, 1, 6));
    }

    public static void LaunchFreeAssault()
    {
        HeroRoster.Mode = HeroRoster.MissionMode.FreeAssault;
        BeginReload(ReloadIntent.StartFreeAssault, 1);
    }

    static void BeginReload(ReloadIntent intent, int phase)
    {
        PendingIntent = intent;
        PendingStoryPhase = phase;
        Time.timeScale = 1f;
        AudioListener.pause = false;
        ClearAllSceneStatics();
        int idx = SceneManager.GetActiveScene().buildIndex;
        Debug.Log($"[lifecycle] reloading scene {idx} with intent={intent} phase={phase}");
        SceneManager.LoadScene(idx >= 0 ? idx : 0);
    }

    static void ClearAllSceneStatics()
    {
        EnemyAI.All.Clear();
        SquadManager.Mates.Clear();
        EnemySpawner.Transitions.Clear();
        WeaponController.LastShotTime = -99f;
        CarDamage.ClearSceneCaches();
        BuildingDoor.ClearSceneCaches();
        CombatSurface.ClearSceneCaches();
        CombatFx.ClearSceneCaches();
        CombatAudio.ClearSceneCaches();
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // Only run re-bootstrap on reloads (initial cold boot is handled by [RuntimeInitializeOnLoadMethod])
        if (PendingIntent == ReloadIntent.None) return;

        var intent = PendingIntent;
        int phase = PendingStoryPhase;
        PendingIntent = ReloadIntent.None;
        PendingStoryPhase = 1;

        Time.timeScale = 1f;
        AudioListener.pause = false;
        ClearAllSceneStatics();

        if (!Object.FindFirstObjectByType<PlayerController>()) return;

        // Re-bootstrap ALL 10 HDRP runtime systems that AfterSceneLoad created on cold boot!
        GraphicsQuality.EnsureBooted();
        TimeOfDay.EnsureBooted();
        HitFeedback.EnsureBooted();
        PlayerBodyPose.EnsureBooted();
        WeaponPickups.EnsureBooted();
        TacticalMechanics.EnsureBooted();
        TacticalHud.EnsureBooted();
        SquadManager.EnsureBooted();
        MissionDirector.EnsureBooted();
        GameStart.EnsureBootedAfterReload(intent, phase);

        Debug.Log($"[lifecycle] scene '{scene.name}' re-bootstrapped cleanly (intent={intent}, phase={phase}, TacticalHud={(TacticalHud.Instance != null)}, SquadMgr={(SquadManager.Instance != null)})");
    }
}
