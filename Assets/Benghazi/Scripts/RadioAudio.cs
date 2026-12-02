using System.Collections.Generic;
using UnityEngine;

// Military field radio audio + drop-in voice/SFX pipeline for Price of Dignity (ثمن الكرامة).
// Works out-of-the-box with realistic synthesized squelch/chirp/static AND automatically plays real recorded
// Libyan Barqawi voice lines or CC0 SFX dropped into Assets/Resources/Audio/Radio/ or Assets/Resources/Audio/SFX/
// with real-time tactical radio filtering (high-pass 420 Hz, low-pass 2800 Hz, subtle distortion).
public class RadioAudio : MonoBehaviour
{
    static RadioAudio inst;
    static AudioClip chirpClip, squelchTail;
    static readonly Dictionary<string, AudioClip> loaded = new();
    AudioSource radioSrc, sfxSrc;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { inst = null; chirpClip = null; squelchTail = null; loaded.Clear(); }

    static RadioAudio Ensure()
    {
        if (inst) return inst;
        var go = new GameObject("Military Radio Audio");
        DontDestroyOnLoad(go);
        inst = go.AddComponent<RadioAudio>();
        inst.Setup();
        return inst;
    }

    void Setup()
    {
        radioSrc = gameObject.AddComponent<AudioSource>();
        radioSrc.spatialBlend = 0f; radioSrc.playOnAwake = false; radioSrc.volume = 0.65f;
        // Real-time military VHF radio filter chain: turns any clean mic recording into authentic combat comms
        var hp = gameObject.AddComponent<AudioHighPassFilter>(); hp.cutoffFrequency = 420f; hp.highpassResonanceQ = 1.2f;
        var lp = gameObject.AddComponent<AudioLowPassFilter>(); lp.cutoffFrequency = 2850f; lp.lowpassResonanceQ = 1.1f;
        var dist = gameObject.AddComponent<AudioDistortionFilter>(); dist.distortionLevel = 0.22f;

        sfxSrc = new GameObject("RadioSfx").AddComponent<AudioSource>();
        sfxSrc.transform.SetParent(transform, false);
        sfxSrc.spatialBlend = 0f; sfxSrc.playOnAwake = false; sfxSrc.volume = 0.42f;

        // Prefer real CC0 radio beep if placed in Resources/Audio/SFX/radio_beep
        chirpClip = LoadOptional("Audio/SFX/radio_beep") ?? BuildRadioChirp();
        squelchTail = LoadOptional("Audio/SFX/radio_static") ?? BuildSquelchTail();
    }

    public static AudioClip LoadOptional(string resourcePath)
    {
        if (loaded.TryGetValue(resourcePath, out var clip)) return clip;
        clip = Resources.Load<AudioClip>(resourcePath);
        loaded[resourcePath] = clip;
        return clip;
    }

    public static void PlayChirp(float pitch = 1f)
    {
        var r = Ensure();
        if (!r || !r.sfxSrc || !chirpClip) return;
        r.sfxSrc.pitch = Mathf.Clamp(pitch, 0.88f, 1.15f);
        r.sfxSrc.PlayOneShot(chirpClip, 0.55f);
    }

    /// <summary>Plays a recorded Barqawi voice clip from Resources/Audio/Radio/&lt;clipName&gt; if present, otherwise plays tactical squelch.</summary>
    public static void PlayVoice(string clipName, float pitch = 1f)
    {
        var r = Ensure();
        if (!r) return;
        PlayChirp(pitch);
        if (!string.IsNullOrEmpty(clipName))
        {
            var clip = LoadOptional("Audio/Radio/" + clipName);
            if (clip && r.radioSrc)
            {
                r.radioSrc.pitch = Mathf.Clamp(pitch, 0.92f, 1.08f);
                r.radioSrc.PlayOneShot(clip, 0.9f);
                return;
            }
        }
        if (squelchTail && r.sfxSrc) r.sfxSrc.PlayOneShot(squelchTail, 0.28f);
    }

    // Authentic Motorola/VHF tactical key-up chirp + brief band-limited static burst
    static AudioClip BuildRadioChirp()
    {
        const int rate = 22050;
        int n = (int)(rate * 0.22f);
        var d = new float[n];
        var rnd = new System.Random(2014);
        float lp = 0f, hp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)rate;
            float env = t < 0.01f ? t / 0.01f : Mathf.Exp(-(t - 0.01f) * 14f);
            float w = (float)rnd.NextDouble() * 2f - 1f;
            lp += (w - lp) * 0.25f;
            hp = lp - hp * 0.6f;
            float tone = (t < 0.065f) ? Mathf.Sin(2f * Mathf.PI * 1480f * t) * 0.35f
                       : (t < 0.115f) ? Mathf.Sin(2f * Mathf.PI * 1180f * t) * 0.25f : 0f;
            d[i] = Mathf.Clamp((tone + hp * 0.32f) * env, -0.95f, 0.95f);
        }
        var c = AudioClip.Create("RadioChirp", n, 1, rate, false);
        c.SetData(d, 0);
        return c;
    }

    static AudioClip BuildSquelchTail()
    {
        const int rate = 22050;
        int n = (int)(rate * 0.16f);
        var d = new float[n];
        var rnd = new System.Random(2018);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float x = i / (float)n;
            float w = (float)rnd.NextDouble() * 2f - 1f;
            lp += (w - lp) * 0.22f;
            d[i] = lp * (1f - x) * 0.45f;
        }
        var c = AudioClip.Create("RadioSquelch", n, 1, rate, false);
        c.SetData(d, 0);
        return c;
    }
}
