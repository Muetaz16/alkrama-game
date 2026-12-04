using UnityEngine;

// The owner's march for the menus ("Audio/Music/menu_theme": a military march over a battle in the distance): it
// starts with the very first screen (the choice of language) and loops for as long as the menus are open. It fades
// out the moment a mission begins, and comes back whenever the game is paused (the pause menu), fading out again
// when the fight is taken up. It plays while the game is stopped (time scale 0, listener paused); test runs stay silent.
public static class MenuMusic
{
    public const float Volume = 0.55f, FadeOut = 1.6f, FadeIn = 0.9f;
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
        src.volume = Volume * MusicSettings.Factor * level * level;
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
        src.volume = Volume * MusicSettings.Factor * level * level;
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
    public const float Volume = 0.30f;          // a dense sung track (RMS -11 dBFS): under the guns, never over them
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
        src.volume = Volume * MusicSettings.Factor;
        if (!src.isPlaying) { src.time = 0; src.Play(); Starts++; Debug.Log($"[music] the stage anthem: {src.clip.length:F0} s, looped"); }
    }

    public static void Stop() { if (src) src.Stop(); }
    /// <summary>The music level was changed in the options: at once, under the fight.</summary>
    public static void Apply() { if (src) src.volume = Volume * MusicSettings.Factor; }
}

// The music's level, the player's choice in the options (the owner: "a little louder if he likes, never over the
// battle; or off, and only the sounds of the fight"): off, low, medium (as it was), high. Kept between games.
public static class MusicSettings
{
    static readonly float[] factors = { 0f, 0.6f, 1f, 1.45f };
    static int level = -1;
    public static int Level
    {
        get { if (level < 0) level = Mathf.Clamp(PlayerPrefs.GetInt("music_level", 2), 0, 3); return level; }
        set { level = Mathf.Clamp(value, 0, 3); PlayerPrefs.SetInt("music_level", level); PlayerPrefs.Save(); StageMusic.Apply(); }
    }
    public static float Factor => factors[Level];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { level = -1; }
}