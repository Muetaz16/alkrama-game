using UnityEditor;
using UnityEngine;

// Writes the five time-of-day profiles (Resources/Lighting/TOD_*.asset) from TimeOfDayProfile.Defaults when they are
// missing - the build does it before building (SoldierSetup.BuildWindows), so a player never falls back to code. Once
// written they are the owner's to edit in the inspector: they are never overwritten, unless "-todreset" is on the
// command line (or the menu's Reset item is used).
public static class TimeOfDayProfileAssets
{
    const string Folder = "Assets/Resources/Lighting";

    [MenuItem("Benghazi/Lighting/Create missing time-of-day profiles")]
    public static void EnsureAll() { Write(System.Environment.CommandLine.Contains("-todreset")); DetailNormalAssets.EnsureAll(); }      // (and the second normal layer on the city and the guns)

    [MenuItem("Benghazi/Lighting/Reset time-of-day profiles to the brief")]
    public static void ResetAll() => Write(true);

    static void Write(bool reset)
    {
        if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Resources", "Lighting");
        int made = 0;
        for (int i = 0; i < TimeOfDayProfile.Names.Length; i++)
        {
            string path = $"{Folder}/TOD_{TimeOfDayProfile.Names[i]}.asset";
            var have = AssetDatabase.LoadAssetAtPath<TimeOfDayProfile>(path);
            if (have && !reset) continue;
            var p = TimeOfDayProfile.Defaults(i);
            if (have) { EditorUtility.CopySerialized(p, have); EditorUtility.SetDirty(have); Object.DestroyImmediate(p); }
            else AssetDatabase.CreateAsset(p, path);
            made++;
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"[tod] profiles: {made} written in {Folder}{(reset ? " (reset to the brief)" : "")}");
    }
}
