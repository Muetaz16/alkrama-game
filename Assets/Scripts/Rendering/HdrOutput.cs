using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

// HDR10 output (graphics roadmap, 15 Dec 2026). The player allows HDR display output (ProjectSettings: allow HDR display
// support, 10-bit) but keeps it off by default; it is turned on, on a display that reports HDR, by -hdr10 on the command
// line or the saved choice "gfx.hdr10" = 1 (F9 toggles it and saves it). URP then tonemaps to the display's own range
// (ACES with HDR output) with paper white at 200 nits and the peak the display reports. On an SDR display nothing
// changes and the log says why. Shown on the frame-rate line by Line().
public class HdrOutput : MonoBehaviour
{
    public const string Pref = "gfx.hdr10";
    public static HdrOutput Instance { get; private set; }
    public static string Status = "HDR10: not checked";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; Status = "HDR10: not checked"; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (Instance || Application.isBatchMode) return;
        var go = new GameObject("HDR output"); DontDestroyOnLoad(go); Instance = go.AddComponent<HdrOutput>();
    }

    void Start()
    {
        bool want = System.Environment.CommandLine.Contains("-hdr10") || PlayerPrefs.GetInt(Pref, 0) == 1;
        Apply(want);
    }

    public static bool Available => HDROutputSettings.main != null && HDROutputSettings.main.available;

    public static void Apply(bool on)
    {
        var d = HDROutputSettings.main;
        if (d == null || !d.available)
        {
            Status = $"HDR10: the display reports no HDR (SystemInfo flags {SystemInfo.hdrDisplaySupportFlags})";
            Debug.Log("[hdr] " + Status); return;
        }
        if (d.active != on) d.RequestHDRModeChange(on);
        if (on)
        {
            d.automaticHDRTonemapping = true;
            d.paperWhiteNits = 200f;
        }
        Status = on ? $"HDR10 on: {d.graphicsFormat}, peak {d.maxToneMapLuminance} nits, paper white {d.paperWhiteNits} nits"
                    : $"HDR10 off (display can: peak {d.maxToneMapLuminance} nits)";
        Debug.Log("[hdr] " + Status);
    }

    void Update()
    {
        var k = UnityEngine.InputSystem.Keyboard.current;
        if (k == null || !k.f9Key.wasPressedThisFrame || !Available) return;
        bool on = !HDROutputSettings.main.active;
        PlayerPrefs.SetInt(Pref, on ? 1 : 0); PlayerPrefs.Save();
        Apply(on);
    }
}
