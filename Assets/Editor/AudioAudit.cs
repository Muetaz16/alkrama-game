using System.IO;
using System.Reflection;
using UnityEngine;

// Tools: the game's own generated sounds written out as WAV files, to be measured (Tools/audio/measure_sfx.py).
// Batch: -executeMethod AudioAudit.DumpSynth (env AUDIO_AUDIT_DIR, default D:/Alkarama/audio_audit)
public static class AudioAudit
{
    [UnityEditor.MenuItem("Tools/Audio: write the generated sounds out")]
    public static void DumpSynth()
    {
        string dir = System.Environment.GetEnvironmentVariable("AUDIO_AUDIT_DIR") ?? "D:/Alkarama/audio_audit";
        Directory.CreateDirectory(dir);
        var ca = typeof(CombatAudio); var bf = BindingFlags.NonPublic | BindingFlags.Static;
        ca.GetField("sr", bf).SetValue(null, 44100);
        void W(string name, float[] d, int rate) { WriteWav(Path.Combine(dir, "synth_" + name + ".wav"), d, rate); Debug.Log($"[audio audit] {name}: {d.Length / (float)rate:F2} s"); }
        float[] G(string m, params object[] a) => (float[])ca.GetMethod(m, bf).Invoke(null, a);
        for (int v = 0; v < 2; v++) W("explosion_" + v, G("GenExplosion", 600 + v), 44100);
        W("ring", G("GenRing"), 44100);
        var voice = ca.GetNestedType("Voice", BindingFlags.NonPublic);
        W("hmg_enemy", G("GenGun", 901, System.Enum.Parse(voice, "Hmg"), true), 44100);
        W("pkm_enemy", G("GenGun", 861, System.Enum.Parse(voice, "Pkm"), true), 44100);
        W("sniper_heavy", G("GenSniper", 40), 44100);
        ca.GetField("sr", bf).SetValue(null, 22050);
        W("farboom", G("GenFarBoom", 740), 22050);
        W("hmg_far", G("GenHmgFar", 931), 22050);
        var sa = typeof(SupportAudio);
        foreach (var (m, secs, seed) in new[] { ("GenCannon", 1.1f, 11), ("GenRocket", 1.8f, 15), ("GenJet", 3f, 16), ("GenBoom", 3f, 17), ("GenRumble", 4f, 18), ("GenHeliGun", 0.5f, 14) })
            W("support_" + m.Substring(3).ToLower(), (float[])sa.GetMethod(m, bf).Invoke(null, new object[] { secs, seed }), 44100);
    }

    // (15 Dec 2026) the rifles' synthesized reports, one per round, and the two new sounds - for measure_sfx.py:
    // -executeMethod AudioAudit.DumpRifles (env AUDIO_AUDIT_DIR + "/rifles")
    public static void DumpRifles()
    {
        string dir = Path.Combine(System.Environment.GetEnvironmentVariable("AUDIO_AUDIT_DIR") ?? "D:/Alkarama/audio_audit", "rifles");
        Directory.CreateDirectory(dir);
        var ca = typeof(CombatAudio); var bf = BindingFlags.NonPublic | BindingFlags.Static;
        ca.GetField("sr", bf).SetValue(null, 44100);
        void W(string name, float[] d) { WriteWav(Path.Combine(dir, name + ".wav"), d, 44100); Debug.Log($"[audio audit] {name}: {d.Length / 44100f:F2} s"); }
        float[] G(string m, params object[] a) => (float[])ca.GetMethod(m, bf).Invoke(null, a);
        for (int v = 0; v < 2; v++)
        {
            W($"r762x39_{v}", G("GenAk", 101 + v * 7, false, 0));
            W($"r545x39_{v}", G("GenAk", 1101 + v * 7, false, 1));
            W($"r556x45_{v}", G("GenAk", 1301 + v * 7, false, 3));
            W($"r762x51_{v}", G("GenAk", 1201 + v * 7, false, 2));
            W($"r300blk_subsonic_suppressed_{v}", G("GenBlkQ", 1401 + v * 7));
            W($"boltcatch_{v}", G("GenBoltCatch", 1501 + v * 5));
            W($"mg_coveropen_{v}", G("GenCoverOpen", 1601 + v * 5));
            W($"mg_coverslam_{v}", G("GenCoverSlam", 1701 + v * 5));
            W($"mg_beltlay_{v}", G("GenBeltLay", 1801 + v * 5));
        }
    }
    public static void WriteWav(string path, float[] d, int rate)
    {
        using var w = new BinaryWriter(File.Create(path));
        w.Write("RIFF".ToCharArray()); w.Write(36 + d.Length * 4); w.Write("WAVEfmt ".ToCharArray()); w.Write(16); w.Write((short)3); w.Write((short)1);   // 32-bit float: a peak over full scale is kept, not clamped
        w.Write(rate); w.Write(rate * 4); w.Write((short)4); w.Write((short)32); w.Write("data".ToCharArray()); w.Write(d.Length * 4);
        foreach (var x in d) w.Write(x);
    }
}
