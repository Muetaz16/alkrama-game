using System.IO;
using UnityEditor;
using UnityEngine;

// Writes the weapon catalogue as assets (Assets/Benghazi/Resources/Weapons): one WeaponDef per weapon, made from the
// built-in defaults (WeaponCatalog.Defaults), and the catalogue listing them. Run once; afterwards the assets are the
// ones to edit (a new weapon: Create > Alkarama > Weapon, then add it to the catalogue's list). An existing asset is
// left as it is unless "overwrite" - so the owner's edits are never lost by running it again.
public static class WeaponCatalogAssets
{
    const string Dir = "Assets/Benghazi/Resources/Weapons";

    [MenuItem("Alkarama/Weapons/Write catalogue assets")]
    public static void Run() => Write(false);
    [MenuItem("Alkarama/Weapons/Write catalogue assets (overwrite)")]
    public static void RunOverwrite() => Write(true);

    static void Write(bool overwrite)
    {
        Directory.CreateDirectory(Dir);
        var defaults = WeaponCatalog.Defaults();
        var path = Dir + "/WeaponCatalog.asset";
        var cat = AssetDatabase.LoadAssetAtPath<WeaponCatalog>(path);
        if (cat && !overwrite) { Debug.Log("[weapons] the catalogue asset is there already: left as it is"); return; }
        var list = new WeaponDef[defaults.weapons.Length];
        for (int i = 0; i < list.Length; i++)
        {
            var d = defaults.weapons[i]; var p = $"{Dir}/{d.id}.asset";
            var have = AssetDatabase.LoadAssetAtPath<WeaponDef>(p);
            if (have && !overwrite) { list[i] = have; continue; }
            if (have) AssetDatabase.DeleteAsset(p);
            AssetDatabase.CreateAsset(d, p); list[i] = d;
        }
        if (cat) AssetDatabase.DeleteAsset(path);
        cat = ScriptableObject.CreateInstance<WeaponCatalog>(); cat.weapons = list;
        AssetDatabase.CreateAsset(cat, path);
        AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
        Debug.Log($"[weapons] catalogue written: {list.Length} weapons in {Dir}");
    }
}
