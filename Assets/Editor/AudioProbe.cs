// The owner's vehicle recordings (Resources/Audio/Vehicles): how long each is, and its samples written out as raw
// mono float32 for a closer look outside Unity. Log only, nothing in the project changes.
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod AudioProbe.Run -- <out dir>
using UnityEditor;
using UnityEngine;

public static class AudioProbe
{
    public static void Run()
    {
        var a = System.Environment.GetCommandLineArgs(); int i = System.Array.IndexOf(a, "--");
        string outDir = i >= 0 && i + 1 < a.Length ? a[i + 1] : "Temp";
        string inDir = i >= 0 && i + 2 < a.Length ? a[i + 2] : "Assets/Resources/Audio/Vehicles";
        System.IO.Directory.CreateDirectory(outDir);
        foreach (var guid in AssetDatabase.FindAssets("t:AudioClip", new[] { inDir }))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var imp = (AudioImporter)AssetImporter.GetAtPath(path);
            var s = imp.defaultSampleSettings;
            if (s.loadType != AudioClipLoadType.DecompressOnLoad) { s.loadType = AudioClipLoadType.DecompressOnLoad; imp.defaultSampleSettings = s; imp.SaveAndReimport(); }
            var c = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (!c) { Debug.Log($"[audio] {path}: not loaded"); continue; }
            c.LoadAudioData();
            var d = new float[c.samples * c.channels]; c.GetData(d, 0);
            var mono = new float[c.samples];
            for (int k = 0; k < c.samples; k++) { float v = 0; for (int ch = 0; ch < c.channels; ch++) v += d[k * c.channels + ch]; mono[k] = v / c.channels; }
            var bytes = new byte[mono.Length * 4]; System.Buffer.BlockCopy(mono, 0, bytes, 0, bytes.Length);
            var name = System.IO.Path.GetFileNameWithoutExtension(path);
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(outDir, name + ".f32"), bytes);
            Debug.Log($"[audio] {name}: {c.length:F2} s, {c.frequency} Hz, {c.channels} ch, {c.samples} samples");
        }
    }
}
