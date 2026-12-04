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
        src.volume = Volume * level * level;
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
        src.volume = Volume * level * level;
        if (level <= 0f && target <= 0f && src.isPlaying) src.Pause();      // kept where it was, for the next pause
    }
}

public class MenuMusicFader : MonoBehaviour { void Update() => MenuMusic.Tick(); }
