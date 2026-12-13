using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

// WarMixer.mixer, built from code (Unity has no public API for it: the editor's own UnityEditor.Audio classes, by
// reflection - each member checked to exist in 6000.6 before this was written).
//   Master        Attenuation, Lowpass "ConcussionCutoff" (exposed; WarAudio sweeps it 22 kHz -> 650 Hz -> 22 kHz), Compressor
//   Explosions    the blasts: post-fader Sends into the Duck Volumes below (the sidechain)
//   HeavyOrdnance cannon, rockets, whistles
//   SmallArms     every rifle and machine gun, the steps        Duck Volume: -28 dB threshold, 10 ms in, 300 ms out
//   Vehicles      engines, rotors, jets                         Duck Volume: as above, a little less
//   Voices        radio, cries, the tinnitus
//   Ambience      wind, surf, the far battle                   Duck Volume: as above
// The last word on peaks is not here (Unity's mixer has no brickwall): WarLimiter on the listener (-1 dBFS, look-ahead).
// Lives in Resources/Audio so the game can Resources.Load it. Batch: -executeMethod WarMixerBuilder.BuildAll
public static class WarMixerBuilder
{
    public const string MixerPath = "Assets/Resources/Audio/WarMixer.mixer";
    const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static readonly Assembly ed = typeof(Editor).Assembly;
    static readonly StringBuilder log = new();

    static Type T(string n) => ed.GetType("UnityEditor.Audio." + n) ?? throw new Exception("no type UnityEditor.Audio." + n);
    static object Call(object o, string m, params object[] a)
    {
        var t = o as Type ?? o.GetType();
        var mi = t.GetMethods(F).FirstOrDefault(x => x.Name == m && x.GetParameters().Length == a.Length) ?? throw new Exception($"no {t.Name}.{m}({a.Length})");
        return mi.Invoke(o is Type ? null : o, a);
    }
    static bool TryCall(object o, string m, params object[] a)
    {
        var mi = o.GetType().GetMethods(F).FirstOrDefault(x => x.Name == m && x.GetParameters().Length == a.Length);
        if (mi == null) return false; mi.Invoke(o, a); return true;
    }
    static object Get(object o, string p)
    {
        var t = o.GetType(); var pi = t.GetProperty(p, F); if (pi != null) return pi.GetValue(o);
        var fi = t.GetField(p, F) ?? throw new Exception($"no {t.Name}.{p}"); return fi.GetValue(o);
    }
    static void Set(object o, string p, object v)
    {
        var t = o.GetType(); var pi = t.GetProperty(p, F); if (pi != null && pi.CanWrite) { pi.SetValue(o, v); return; }
        var fi = t.GetField(p, F) ?? throw new Exception($"no settable {t.Name}.{p}"); fi.SetValue(o, v);
    }

    [MenuItem("Benghazi/Audio/Build WarMixer and reimport Ordnance")]
    public static void BuildAll()
    {
        log.Clear();
        try { Reimport(); Build(); Verify(); }
        catch (Exception e) { log.AppendLine("FAILED: " + e); Debug.LogError("[warmixer] " + e); }
        Debug.Log("[warmixer]\n" + log);
        var outDir = Environment.GetEnvironmentVariable("AUDIO_AUDIT_DIR") ?? "D:/Alkarama/audio_audit";
        try { Directory.CreateDirectory(outDir); File.WriteAllText(Path.Combine(outDir, "warmixer_build.log"), log.ToString()); } catch { }
    }

    static void Reimport()
    {
        var guids = AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/Resources/Audio/Ordnance" });
        foreach (var g in guids) AssetDatabase.ImportAsset(AssetDatabase.GUIDToAssetPath(g), ImportAssetOptions.ForceUpdate);
        int ok = 0; long mem = 0;
        foreach (var g in guids)
        {
            var p = AssetDatabase.GUIDToAssetPath(g); var ai = AssetImporter.GetAtPath(p) as AudioImporter; if (!ai) continue;
            var s = ai.defaultSampleSettings;
            if (ai.forceToMono && ai.loadInBackground && s.compressionFormat == AudioCompressionFormat.Vorbis) ok++;
            mem += (long)(new FileInfo(p).Length * (s.loadType == AudioClipLoadType.DecompressOnLoad ? 1.0 : 0.12));
        }
        log.AppendLine($"Ordnance: {guids.Length} clips reimported, {ok} mono / Vorbis / load in background; ~{mem / 1048576f:F1} MB in memory (short ones decompressed, long ones Vorbis in memory)");
    }

    static void Build()
    {
        if (File.Exists(MixerPath)) AssetDatabase.DeleteAsset(MixerPath);
        var ctrl = Call(T("AudioMixerController"), "CreateMixerControllerAtPath", MixerPath);
        var snap = Get(ctrl, "TargetSnapshot");
        var master = Get(ctrl, "masterGroup");

        object Group(string name)
        {
            var g = Call(ctrl, "CreateNewGroup", name, false);
            Call(ctrl, "AddChildToParent", g, master);
            return g;
        }
        object Effect(object group, string name)
        {
            var e = Activator.CreateInstance(T("AudioMixerEffectController"), name);
            TryCall(e, "PreallocateGUIDs");
            AssetDatabase.AddObjectToAsset((UnityEngine.Object)e, (UnityEngine.Object)ctrl);
            int at = ((Array)Get(group, "effects")).Length;          // after the fader (Attenuation)
            Call(group, "InsertEffect", e, at);
            return e;
        }
        void P(object e, string name, float v) => Call(e, "SetValueForParameter", ctrl, snap, name, v);

        var expl = Group("Explosions"); var heavy = Group("HeavyOrdnance"); var small = Group("SmallArms");
        var veh = Group("Vehicles"); var voices = Group("Voices"); var amb = Group("Ambience");
        // the faders: the ordnance on top, the beds under it
        Call(expl, "SetValueForVolume", ctrl, snap, 0f); Call(heavy, "SetValueForVolume", ctrl, snap, -1f);
        Call(small, "SetValueForVolume", ctrl, snap, 0f); Call(veh, "SetValueForVolume", ctrl, snap, -2f);
        Call(voices, "SetValueForVolume", ctrl, snap, 0f); Call(amb, "SetValueForVolume", ctrl, snap, -3f);

        // the sidechain: a blast pulls the guns, the engines and the beds down for ~0.3 s
        foreach (var (g, depth) in new[] { (small, -28f), (veh, -26f), (amb, -32f) })
        {
            var duck = Effect(g, "Duck Volume");
            P(duck, "Threshold", depth); P(duck, "Ratio", 4f); P(duck, "Attack Time", 0.01f); P(duck, "Release Time", 0.3f); P(duck, "Make-up Gain", 0f);
            var send = Effect(expl, "Send");
            Set(send, "sendTarget", duck);
            Call(send, "SetValueForMixLevel", ctrl, snap, 0f);
        }

        // Master: the concussion's low-pass (exposed), then a compressor to hold the sum together
        var lp = Effect(master, "Lowpass");
        P(lp, "Cutoff freq", 22000f); P(lp, "Resonance", 1f);
        var guid = Call(lp, "GetGUIDForParameter", "Cutoff freq");
        var path = Activator.CreateInstance(T("AudioEffectParameterPath"), master, lp, guid);
        Call(ctrl, "AddExposedParameter", path);
        var exp = (Array)Get(ctrl, "exposedParameters");
        for (int i = 0; i < exp.Length; i++)
        {
            var el = exp.GetValue(i); var gf = el.GetType().GetField("guid", F); var nf = el.GetType().GetField("name", F);
            if (gf != null && nf != null && gf.GetValue(el).Equals(guid)) { nf.SetValue(el, "ConcussionCutoff"); exp.SetValue(el, i); }
        }
        Set(ctrl, "exposedParameters", exp);
        var comp = Effect(master, "Compressor");
        P(comp, "Threshold", -4f); P(comp, "Attack", 10f); P(comp, "Release", 120f); P(comp, "Make up gain", 0f);

        TryCall(ctrl, "OnSubAssetChanged");
        EditorUtility.SetDirty((UnityEngine.Object)ctrl);
        AssetDatabase.SaveAssets();
        AssetDatabase.ImportAsset(MixerPath, ImportAssetOptions.ForceUpdate);
    }

    static void Verify()
    {
        var m = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
        if (!m) { log.AppendLine("FAIL: no mixer at " + MixerPath); return; }
        var groups = m.FindMatchingGroups("");
        log.AppendLine($"mixer {m.name}: {groups.Length} groups");
        foreach (var g in groups)
        {
            var fx = (Array)Get(g, "effects");
            var names = fx.Cast<object>().Select(e =>
            {
                string n = (string)Get(e, "effectName"); var tgt = Get(e, "sendTarget");
                return tgt != null && !tgt.Equals(null) ? $"{n} -> {Get(tgt, "effectName")} on {FindOwner(groups, tgt)}" : n;
            });
            log.AppendLine($"   {g.name}: {string.Join(", ", names)}");
        }
        var ctrl = (object)m; var exp = (Array)Get(ctrl, "exposedParameters");
        log.AppendLine("exposed: " + string.Join(", ", exp.Cast<object>().Select(e => (string)e.GetType().GetField("name", F).GetValue(e))));
    }
    static string FindOwner(AudioMixerGroup[] groups, object effect)
    {
        foreach (var g in groups) foreach (var e in (Array)Get(g, "effects")) if (e.Equals(effect)) return g.name;
        return "?";
    }
}

/// <summary>The ordnance studio's files: mono, Vorbis 0.75, loaded in the background; the short ones (shots, slaps,
/// zips) decompressed on load for no decode cost when they play, the long ones (blasts, debris) kept compressed.</summary>
public class OrdnanceImport : AssetPostprocessor
{
    void OnPreprocessAudio()
    {
        if (!assetPath.Replace('\\', '/').Contains("/Resources/Audio/Ordnance/")) return;
        var ai = (AudioImporter)assetImporter;
        ai.forceToMono = true; ai.loadInBackground = true; ai.ambisonic = false;
        long bytes = new FileInfo(assetPath).Length; bool longClip = bytes > 48000L * 2 * 2;      // over ~2 s of 16-bit mono
        var s = ai.defaultSampleSettings;
        s.loadType = longClip ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
        s.compressionFormat = AudioCompressionFormat.Vorbis; s.quality = 0.75f;
        s.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate; s.preloadAudioData = true;
        ai.defaultSampleSettings = s;
    }
}
