using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

// "-audioprobe": the war audio brief (owner, 11 Dec 2026), checked in the built game, nothing taken on trust.
//   the clips      all 88 of Resources/Audio/Ordnance loaded (asynchronously; the time it took), the mixer's groups
//   each kind      at 10, 65 and 220 m: its delay (d/343), the layers it got (Close / Far / Slapback / Shrapnel /
//                  Debris / Concussion) - and the delay heard: the speakers' output recorded after the limiter
//   a wall         a blast behind something solid: muffled (occluded)
//   concussion     under 16 m: the world dull (cutoff down to ~650 Hz) and back to 22 kHz within ~3.5 s
//   stacking       three of the biggest at 10 m at once: the limiter's input and output peaks (<= -1 dBFS out)
//   the rest       the 30 mm, the twin 23 and the 14.5 near and far, an RPG launched, a rocket past the ear (the
//                  fly-by), a bomb's whistle timed to its landing
//   the cost       frame time quiet and in a barrage, in this one run; console errors and warnings
// Writes ../unity_shots_urp/audioprobe.log and audioprobe_*.wav (the speakers, for Tools/audio/measure_sfx.py).
public class AudioBlastProbe : MonoBehaviour
{
    static bool on;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-audioprobe")) return;
        on = true; var go = new GameObject("AudioBlastProbe"); DontDestroyOnLoad(go); go.AddComponent<AudioBlastProbe>();
    }

    StreamWriter log; string dir; int errors, warnings, fails;
    void L(string s) { log.WriteLine($"{Time.realtimeSinceStartup:F1}  {s}"); log.Flush(); }
    void C(string what, bool ok) { if (!ok) fails++; L($"{what} - {(ok ? "PASS" : "FAIL")}"); }
    void OnLog(string msg, string st, LogType t)
    {
        if (t == LogType.Exception || t == LogType.Error) { errors++; if (errors <= 8) L($"{t} {msg} | {st.Split('\n').FirstOrDefault()}"); }
        else if (t == LogType.Warning) { warnings++; if (warnings <= 12) L("warning " + msg); }
    }

    Transform ear; Vector3 E => ear ? ear.position : Vector3.zero;
    Vector3 At(float d, float az) { var dir = Quaternion.Euler(0, az, 0) * Vector3.forward; var p = E + dir * d; p.y = E.y - 1.4f; return p; }

    IEnumerator Start()
    {
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp")); Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, "audioprobe_*.wav")) File.Delete(f);
        log = new StreamWriter(Path.Combine(dir, "audioprobe.log"));
        Application.logMessageReceived += OnLog;
        L($"audio: {AudioSettings.outputSampleRate} Hz, {AudioSettings.speakerMode}, dsp buffer {AudioSettings.GetConfiguration().dspBufferSize}");
        float t0 = Time.realtimeSinceStartup;
        while (!WarAudio.ClipsReady && Time.realtimeSinceStartup - t0 < 20f) yield return null;
        C($"ordnance clips: {WarAudio.Loaded}/{WarAudio.Expected}, loaded in {WarAudio.LoadSeconds:F2} s (asynchronously, the game running)", WarAudio.ClipsReady);
        var mr = WarAudio.MixerReport(); C(mr, !mr.Contains("MISSING") && !mr.Contains("NOT") && !mr.StartsWith("no"));
        // into the stage (the menu holds time at 0 and pauses the listener), the enemies and their fire switched off
        HeroRoster.Mode = HeroRoster.MissionMode.FreeAssault;
        GameStart.DeployForTest(HeroRoster.MissionMode.FreeAssault);
        yield return new WaitForSecondsRealtime(3.5f);
        var pc = FindFirstObjectByType<PlayerController>(); var ph = pc ? pc.GetComponent<PlayerHealth>() : null; if (ph) ph.invulnerable = true;
        foreach (var sp in FindObjectsByType<EnemySpawner>(FindObjectsSortMode.None)) sp.enabled = false;
        if (EnemyThreats.Instance) EnemyThreats.Instance.enabled = false;
        foreach (var t in FindObjectsByType<Technical>(FindObjectsSortMode.None)) t.enabled = false;     // their guns too
        // and our own side's (the BTR's 30 mm goes through WarAudio itself, so muting would not take it out of the measurement)
        foreach (var b in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            if (b is BattleSupport || b is BtrUnit || b is HeliUnit || b is SquadMateAI || b.GetType().Name == "MountedGun") b.enabled = false;
        foreach (var co in FindObjectsByType<BattleSupport>(FindObjectsSortMode.None)) co.StopAllCoroutines();
        foreach (var e in FindObjectsByType<EnemyAI>(FindObjectsSortMode.None)) { e.enabled = false; foreach (var c in e.GetComponentsInChildren<Collider>()) c.enabled = false; }
        CombatFx.ShakeScale = 0f;
        L($"in the stage: time scale {Time.timeScale}, listener paused {AudioListener.pause}, menu {GameStart.MenuOpen}");
        C("the stage running (time moving, the listener not paused)", Time.timeScale > 0.5f && !AudioListener.pause);
        yield return new WaitForSecondsRealtime(1.5f);
        var al = FindAnyObjectByType<AudioListener>(); ear = al ? al.transform : null;
        if (!ear) { L("no listener - FAIL"); fails++; Finish(); yield break; }
        WarAudio.Blast(E + Vector3.up * 5000f, BlastKind.Grenade);       // wakes the listener's chain (low-pass, limiter, tap) far out of reach
        yield return null;
        var tap = al.GetComponent<WarTap>() ?? al.gameObject.AddComponent<WarTap>();
        var lim = al.GetComponent<WarLimiter>();
        var chain = al.GetComponents<Component>().Select(c => c.GetType().Name).ToArray();
        C($"the listener's chain, in order: {string.Join(" -> ", chain)}", lim && System.Array.IndexOf(chain, "WarLimiter") > System.Array.IndexOf(chain, "AudioLowPassFilter"));
        // keep the stage's own fighting out of the measurements as far as possible
        CombatAudio.AmbienceLevel = 0f;

        // the measurements alone: everything else paused (the BTR, the comrades' fire, the beds), WarAudio's own voices and
        // the tinnitus through - so what the recorder hears is only the blast under test
        var wa = GameObject.Find("WarAudio");
        var muted = FindObjectsByType<AudioSource>(FindObjectsSortMode.None).Where(s => s && !s.mute && !(wa && s.transform.IsChildOf(wa.transform))).ToList();
        foreach (var s in muted) s.mute = true;
        L($"   {muted.Count} other sources muted for the measurements (the music, the beds, the vehicles)");
        // ---------------------------------------------------------------- each kind at 10, 65 and 220 m
        foreach (BlastKind k in System.Enum.GetValues(typeof(BlastKind)))
        {
            foreach (float d in new[] { 10f, 65f, 220f })
            {
                float az = Clear(d);
                tap.Arm(d < 100f ? 3.0f : 3.5f); while (!tap.Started) yield return null;
                double trig = AudioSettings.dspTime;
                var line = WarAudio.Blast(At(d, az), k) ?? "nothing";
                double offset = trig - tap.StartDsp;
                L($"   {line}");
                bool layers = d <= CloseEnd ? line.Contains("Close") && !line.Contains("Far x") : d >= 130f ? line.Contains("Far") && !line.Contains("Close x") : line.Contains("Close") && line.Contains("Far");
                C($"   {k} at {d:F0} m: the band's layers ({(d <= CloseEnd ? "Close only" : d >= 130f ? "Far only" : "Close and Far")})", layers);
                while (tap.Recording) yield return null;
                var file = $"audioprobe_{k}_{d:F0}m.wav"; tap.Save(Path.Combine(dir, file));
                float on = tap.Onset(0.02f), heard = (float)(on - offset);
                float want = Vector3.Distance(E, At(d, az)) / WarAudio.SpeedOfSound;
                float dd = Vector3.Distance(E, At(d, az));
                float lead = k == BlastKind.Airstrike ? 0.045f : 0f;      // a bomb: the ground shock comes through the earth first, up to 45 ms ahead
                if (dd < 30f)       // the fragments come first (d/1200), the blast at d/343
                    C($"   {k} at {d:F0} m: first heard after {heard * 1000f:F1} ms (fragments d/1200 = {dd / WarAudio.FragmentSpeed * 1000f:F1} ms, the blast d/343 = {want * 1000f:F1} ms; trigger {offset * 1000f:F0} ms into {file}), peak {20f * Mathf.Log10(tap.Peak + 1e-9f):F1} dBFS",
                      on >= 0 && heard > Mathf.Min(dd / WarAudio.FragmentSpeed, want - lead) - 0.004f && heard < want + 0.012f + lead * 0.4f);
                else
                    C($"   {k} at {d:F0} m: heard after {heard * 1000f:F1} ms (d/343 = {want * 1000f:F1} ms{(lead > 0 ? ", its ground shock up to 45 ms ahead" : "")}; trigger {offset * 1000f:F0} ms into {file}), peak {20f * Mathf.Log10(tap.Peak + 1e-9f):F1} dBFS",
                      on >= 0 && heard > want - lead - 0.012f - 0.03f * want && heard < want + 0.012f + 0.03f * want);
                yield return Quiet();          // each measured alone: the last one's tail (3-6 s) gone first
            }
        }

        // ---------------------------------------------------------------- a wall between
        {
            var (ok, p, wallName, wd) = BehindWall();
            if (ok)
            {
                var line = WarAudio.Blast(p, BlastKind.Rpg); L($"   {line}");
                C($"a blast behind {wallName} ({wd:F0} m off): occluded, muffled", line != null && line.Contains("occluded"));
            }
            else C("a blast behind a wall: no wall within 40 m of the listener to hide one behind", false);
            yield return new WaitForSecondsRealtime(3f);
        }
        // ---------------------------------------------------------------- the street round him
        {
            int hits = 0; for (int i = 0; i < 6; i++) if (Physics.Raycast(E, Quaternion.Euler(0, i * 60f, 0) * Vector3.forward, 60f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) hits++;
            int s0 = WarAudio.Slaps; WarAudio.Blast(At(40f, Clear(40f)), BlastKind.Grenade);
            L($"the street here: {hits} of 6 rays meet a wall within 60 m; a grenade at 40 m gave {WarAudio.Slaps - s0} slapback taps ({WarAudio.Last})");
            C("slapback follows the street (taps only where there are walls)", (hits == 0) == (WarAudio.Slaps - s0 == 0) || hits > 0);
            yield return new WaitForSecondsRealtime(3f);
        }
        // ---------------------------------------------------------------- concussion
        {
            WarAudio.Blast(At(7f, Clear(7f)), BlastKind.Grenade);
            float tmin = 22000f, ts = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - ts < 1.2f) { tmin = Mathf.Min(tmin, WarAudio.Cutoff); yield return null; }
            float back = -1f;
            while (Time.realtimeSinceStartup - ts < 6f) { if (WarAudio.Cutoff >= 21000f) { back = Time.realtimeSinceStartup - ts; break; } yield return null; }
            C($"concussion at 7 m: cutoff down to {tmin:F0} Hz, back to 22 kHz after {back:F1} s (want under 1 kHz, back in 2.5-4 s)", tmin < 1000f && back > 2.5f && back < 4.2f);
            yield return new WaitForSecondsRealtime(1f);
        }
        // ---------------------------------------------------------------- three of the biggest at once
        {
            WarLimiter.ResetStats(); tap.Arm(4f); while (!tap.Started) yield return null;
            WarAudio.Blast(At(10f, Clear(10f)), BlastKind.Airstrike); WarAudio.Blast(At(12f, Clear(12f) + 30f), BlastKind.CarBomb); WarAudio.Blast(At(9f, Clear(9f) - 30f), BlastKind.Mine);
            // and the worst case: three more on top, all within 5 m
            for (int i = 0; i < 3; i++) WarAudio.Blast(At(4f + i, Clear(4f) + 120f * i), (BlastKind)(i * 2));
            while (tap.Recording) yield return null; tap.Save(Path.Combine(dir, "audioprobe_stack3.wav"));
            float pin = 20f * Mathf.Log10(WarLimiter.PeakIn + 1e-9f), pout = 20f * Mathf.Log10(WarLimiter.PeakOut + 1e-9f), gr = 20f * Mathf.Log10(WarLimiter.MinGain + 1e-9f);
            C($"six blasts at once (an airstrike, a car bomb, a mine at 9-12 m, three more at 4-6 m): limiter in {pin:F1} dBFS, out {pout:F1} dBFS, most taken {gr:F1} dB, {WarLimiter.Clamped} samples held at the ceiling by the safety, speakers' peak {20f * Mathf.Log10(tap.Peak + 1e-9f):F1} dBFS",
              WarLimiter.PeakIn > 0.01f && WarLimiter.PeakOut <= WarLimiter.Ceiling + 1e-4f && tap.Peak <= WarLimiter.Ceiling + 1e-3f);
            yield return new WaitForSecondsRealtime(1.5f);
        }
        foreach (var s in muted) if (s) s.mute = false;
        // ---------------------------------------------------------------- the guns, the launch, the rocket, the whistle
        foreach (WarAudio.Gun g in System.Enum.GetValues(typeof(WarAudio.Gun)))
            foreach (float d in new[] { 20f, 200f })
            {
                bool ok = true; int played = 0; string why = "";
                for (int r = 0; r < 4; r++) { bool o = WarAudio.Fire(g, At(d, 90f), false); ok &= o; if (o) played++; else why = WarAudio.Why; yield return new WaitForSecondsRealtime(g == WarAudio.Gun.Kpv ? 0.11f : g == WarAudio.Gun.Zu23 ? 0.06f : 0.4f); }
                C($"{g} at {d:F0} m: {played} of 4 rounds played{(ok ? "" : " - " + why)}", ok);
                yield return new WaitForSecondsRealtime(0.8f);
            }
        { int l0 = WarAudio.Launches; WarAudio.RpgLaunch(At(30f, 200f), false); WarAudio.RpgLaunch(E, true); C("RPG launches (an enemy's at 30 m, the player's own)", WarAudio.Launches - l0 == 2); yield return new WaitForSecondsRealtime(2.5f); }
        {
            int f0 = WarAudio.Flybys; var rk = new GameObject("probe rocket"); var side = ear.right;
            var a = E - ear.forward * 150f + side * 7f; var b = E + ear.forward * 150f + side * 7f; rk.transform.position = a;
            WarAudio.Rocket(rk.transform, false); float ts = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - ts < 2.5f) { rk.transform.position = Vector3.Lerp(a, b, (Time.realtimeSinceStartup - ts) / 2.5f); yield return null; }
            Destroy(rk);
            C($"a rocket past the ear at 7 m (120 m/s): its motor with Doppler, fly-bys {WarAudio.Flybys - f0}", WarAudio.Flybys - f0 == 1);
            yield return new WaitForSecondsRealtime(1f);
        }
        {
            int i0 = WarAudio.Incomings; var to = At(120f, Clear(120f)); WarAudio.Incoming(to, 1.6f); L("   " + WarAudio.Last);
            yield return new WaitForSecondsRealtime(1.6f); WarAudio.Blast(to, BlastKind.Airstrike);
            C("a bomb's whistle timed to its landing", WarAudio.Incomings - i0 == 1);
            yield return new WaitForSecondsRealtime(4f);
        }

        // ---------------------------------------------------------------- the cost
        {
            float quiet = 0, busy = 0; int nq = 0, nb = 0; float ts = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - ts < 4f) { yield return null; quiet += Time.unscaledDeltaTime * 1000f; nq++; }
            ts = Time.realtimeSinceStartup; float next = 0; var kinds = (BlastKind[])System.Enum.GetValues(typeof(BlastKind)); int shot = 0;
            while (Time.realtimeSinceStartup - ts < 4f)
            {
                if (Time.realtimeSinceStartup - ts >= next) { next += 0.25f; WarAudio.Blast(At(Random.Range(8f, 300f), Random.Range(0f, 360f)), kinds[shot++ % kinds.Length]); }
                yield return null; busy += Time.unscaledDeltaTime * 1000f; nb++;
            }
            quiet /= Mathf.Max(1, nq); busy /= Mathf.Max(1, nb);
            C($"frame time: {quiet:F2} ms quiet, {busy:F2} ms in a barrage of {shot} blasts in 4 s (+{busy - quiet:F2} ms)", busy - quiet < 1.0f);
        }
        L($"counts: blasts {WarAudio.Blasts}, slaps {WarAudio.Slaps}, zips {WarAudio.Zips}, debris {WarAudio.Debris}, concussions {WarAudio.Concussions}, occluded {WarAudio.Occluded}, fly-bys {WarAudio.Flybys}, incoming {WarAudio.Incomings}, gun rounds {WarAudio.GunShots}, launches {WarAudio.Launches}");
        yield return new WaitForSecondsRealtime(2f);
        C("no errors in the console", errors == 0);
        Finish();
    }
    const float CloseEnd = WarAudio.CloseEnd;
    IEnumerator Quiet() { foreach (var a in FindObjectsByType<AudioSource>(FindObjectsSortMode.None)) if (a && a.isPlaying && a.loop == false && a.clip && a.clip.length > 2.5f) a.Stop(); yield return new WaitForSecondsRealtime(0.4f); }

    // a direction with nothing in the way for d metres (so the open-air checks are open air)
    float Clear(float d)
    {
        float best = 0, far = -1;
        for (int i = 0; i < 24; i++)
        {
            float az = i * 15f; var p = At(d, az);
            bool hit = Physics.Linecast(p + Vector3.up * 0.5f, E, out var h, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && !h.collider.transform.IsChildOf(ear.root);
            if (!hit) return az;
            float hd = Vector3.Distance(h.point, E); if (hd > far) { far = hd; best = az; }
        }
        return best;
    }

    (bool, Vector3, string, float) BehindWall()
    {
        for (int i = 0; i < 24; i++)
        {
            var dir = Quaternion.Euler(0, i * 15f, 0) * Vector3.forward;
            if (Physics.Raycast(E, dir, out var h, 40f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && h.distance > 3f && !h.collider.transform.IsChildOf(ear.root))
                return (true, h.point + dir * 5f, h.collider.name, h.distance);
        }
        return (false, Vector3.zero, "", 0);
    }

    void Finish()
    {
        L($"console: {errors} errors or exceptions, {warnings} warnings; {fails} checks failed");
        log.Close(); Application.Quit(fails > 0 ? 1 : 0);
    }
}

/// <summary>For the probe: what reaches the speakers (after the limiter), recorded for a few seconds when armed.</summary>
public class WarTap : MonoBehaviour
{
    float[] buf; volatile int n, want; volatile bool armed, rec; int chans = 2, rate = 48000;
    public double StartDsp { get; private set; }
    public bool Recording => armed || rec;
    public bool Started => !armed && (rec || n > 0);
    public float Peak { get; private set; }
    public void Arm(float secs) { rate = AudioSettings.outputSampleRate; int w = (int)(secs * rate) * chans; if (buf == null || buf.Length < w) buf = new float[w]; want = w; n = 0; armed = true; }
    void OnAudioFilterRead(float[] data, int channels)
    {
        if (armed) { armed = false; rec = true; chans = channels; StartDsp = AudioSettings.dspTime; }
        if (!rec) return;
        int m = Mathf.Min(data.Length, want - n); System.Array.Copy(data, 0, buf, n, m); n += m;
        if (n >= want) rec = false;
    }
    // the first moment (s) the sound rises above 'rel' of its peak and clearly above what was already playing (-1 if silent)
    public float Onset(float rel)
    {
        float pk = 0; for (int i = 0; i < n; i++) pk = Mathf.Max(pk, Mathf.Abs(buf[i])); Peak = pk; if (pk < 1e-4f) return -1;
        // the ground before the event: what is playing already (the stage) - the onset must rise clearly above it
        float floor = 0; int i0 = Mathf.Min(n, (int)(0.02f * rate) * chans); for (int i = 0; i < i0; i++) floor = Mathf.Max(floor, Mathf.Abs(buf[i]));
        float th = Mathf.Max(pk * rel, floor * 2.5f);
        for (int i = 0; i < n; i++) if (Mathf.Abs(buf[i]) > th) return i / chans / (float)rate;
        return -1;
    }
    public void Save(string path)
    {
        Onset(0.02f);
        using var w = new BinaryWriter(File.Create(path));
        int bytes = n * 4;
        w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes); w.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
        w.Write(16); w.Write((short)3); w.Write((short)chans); w.Write(rate); w.Write(rate * chans * 4); w.Write((short)(chans * 4)); w.Write((short)32);
        w.Write(System.Text.Encoding.ASCII.GetBytes("data")); w.Write(bytes);
        for (int i = 0; i < n; i++) w.Write(buf[i]);
    }
}
