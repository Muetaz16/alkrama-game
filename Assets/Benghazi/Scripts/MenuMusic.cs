using UnityEngine;

// The owner's march for the menus ("Audio/Music/menu_theme": a military march over a battle in the distance): it
// starts with the very first screen (the choice of language) and loops for as long as the menus are open. It fades
// out the moment a mission begins, and comes back whenever the game is paused (the pause menu), fading out again
// when the fight is taken up. It plays while the game is stopped (time scale 0, listener paused); test runs stay silent.
public static class MenuMusic
{
    public const float Volume = 0.80f, FadeOut = 1.6f, FadeIn = 0.9f;
    static AudioSource src; static bool missionStarted; static float level, target; static float fadeTime = FadeIn;

    /// <summary>True once the first mission has started (the first menus are over).</summary>
    public static bool Finished => missionStarted;
    public static bool Playing => src && src.isPlaying && target > 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { src = null; missionStarted = false; level = target = 0; }

    static bool Silent => System.Environment.CommandLine.Contains("-autotest") || System.Environment.CommandLine.Contains("-fullplaytest")
        || System.Environment.CommandLine.Contains("-squadprobe") || System.Environment.CommandLine.Contains("-threatprobe");

    /// <summary>A menu is open: the march plays (from where it was, fading in when it comes back for the pause menu).</summary>
    public static void Play()
    {
        if (!Application.isPlaying || Silent) return;
        if (!src)
        {
            var clip = Resources.Load<AudioClip>("Audio/Music/menu_theme"); if (!clip) return;
            var go = new GameObject("Menu Music"); Object.DontDestroyOnLoad(go);
            src = go.AddComponent<AudioSource>();
            src.clip = clip; src.loop = true; src.spatialBlend = 0; src.volume = 0; src.priority = 0;
            src.ignoreListenerPause = true;           // the menus pause the listener: the march goes on under them
            src.bypassReverbZones = true;
            go.AddComponent<MenuMusicFader>();
            level = missionStarted ? 0f : 1f;         // the very first screen: at full volume from the first note
            Debug.Log($"[music] menu march playing: {clip.length:F1} s, looped, {clip.channels} ch {clip.frequency} Hz");
        }
        else if (target <= 0) Debug.Log("[music] paused: the menu march comes back");
        target = 1; fadeTime = FadeIn;
        if (!src.isPlaying) src.Play();
        src.volume = Volume * MusicSettings.MenuFactor * level * level;
    }

    /// <summary>A mission has begun: fade the march out.</summary>
    public static void MissionStarted()
    {
        missionStarted = true;
        StopForGame("first mission");
    }

    /// <summary>The menu is closed and the fight goes on: fade the march out.</summary>
    public static void Resumed() => StopForGame("back in the fight");

    static void StopForGame(string why)
    {
        if (!src || target <= 0) return;
        target = 0; fadeTime = FadeOut;
        Debug.Log($"[music] {why}: the menu march fades out");
    }

    internal static void Tick()
    {
        if (!src) return;
        level = Mathf.MoveTowards(level, target, Time.unscaledDeltaTime / fadeTime);
        src.volume = Volume * MusicSettings.MenuFactor * level * level;
        if (level <= 0f && target <= 0f && src.isPlaying) src.Pause();      // kept where it was, for the next pause
    }
}

public class MenuMusicFader : MonoBehaviour { void Update() => MenuMusic.Tick(); }

// The owner's song over the fight ("Audio/Music/stage_anthem": "يا وطننا دونك سرايا نموت", the owner's own file, converted
// to 44.1 kHz with its 3.5 s of leading silence cut; streamed, Vorbis in the build): it starts the moment a stage begins and
// loops under the battle. The pause menu pauses it where it is (the listener is paused; the menu march plays instead)
// and it carries on with the fight; leaving the mission (main menu, restart, quit) ends it with the scene.
public static class StageMusic
{
    public const float Volume = 0.30f;          // a dense sung track (RMS -11 dBFS): under the guns, never over them (times the stage level: very low by default)
    static AudioSource src;
    public static bool Playing => src && src.isPlaying;
    public static int Starts;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { src = null; Starts = 0; }

    static bool Silent => System.Environment.CommandLine.Contains("-autotest") || System.Environment.CommandLine.Contains("-fullplaytest")
        || System.Environment.CommandLine.Contains("-squadprobe") || System.Environment.CommandLine.Contains("-threatprobe");

    public static void StageStarted()
    {
        if (!Application.isPlaying || Silent) return;
        if (!src)
        {
            var clip = Resources.Load<AudioClip>("Audio/Music/stage_anthem"); if (!clip) { Debug.LogWarning("[music] no stage anthem"); return; }
            var go = new GameObject("Stage Music");                       // a scene object: gone with the scene
            src = go.AddComponent<AudioSource>();
            src.clip = clip; src.loop = true; src.spatialBlend = 0; src.priority = 0; src.bypassReverbZones = true;
            src.ignoreListenerPause = false;                               // the pause menu holds it where it is
        }
        src.volume = Volume * MusicSettings.StageFactor;
        if (!src.isPlaying) { src.time = 0; src.Play(); Starts++; Debug.Log($"[music] the stage anthem: {src.clip.length:F0} s, looped"); }
    }

    public static void Stop() { if (src) src.Stop(); }
    /// <summary>The music level was changed in the options: at once, under the fight.</summary>
    public static void Apply() { if (src) src.volume = Volume * MusicSettings.StageFactor; }
}

// The music, two settings (the owner): the STAGE's song under the fight - very low by default, heard but always under the
// battle - and the MENUS' march - loud by default, and it can be turned down or muted. Kept between games.
public static class MusicSettings
{
    // the stage: off, very low (the default), low, medium
    static readonly float[] stageFactors = { 0f, 0.42f, 0.70f, 1.0f };
    // the menus: off, low, medium, high (the default)
    static readonly float[] menuFactors = { 0f, 0.45f, 0.75f, 1.0f };
    public const int StageDefault = 1, MenuDefault = 3;
    static int stage = -1, menu = -1, menuBeforeMute = MenuDefault;
    public static int StageLevel
    {
        get { if (stage < 0) stage = Mathf.Clamp(PlayerPrefs.GetInt("music_stage_level", StageDefault), 0, 3); return stage; }
        set { stage = Mathf.Clamp(value, 0, 3); PlayerPrefs.SetInt("music_stage_level", stage); PlayerPrefs.Save(); StageMusic.Apply(); }
    }
    public static int MenuLevel
    {
        get { if (menu < 0) menu = Mathf.Clamp(PlayerPrefs.GetInt("music_menu_level", MenuDefault), 0, 3); return menu; }
        set { menu = Mathf.Clamp(value, 0, 3); if (menu > 0) menuBeforeMute = menu; PlayerPrefs.SetInt("music_menu_level", menu); PlayerPrefs.Save(); }
    }
    /// <summary>The quick mute of the menus' march (the button in the corner of the menus).</summary>
    public static void ToggleMenuMute() => MenuLevel = MenuLevel > 0 ? 0 : menuBeforeMute;
    public static float StageFactor => stageFactors[StageLevel];
    public static float MenuFactor => menuFactors[MenuLevel];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { stage = menu = -1; }
}
