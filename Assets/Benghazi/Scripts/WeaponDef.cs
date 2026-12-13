using System;
using UnityEngine;

// One weapon of the armoury as data (see WeaponCatalog). In a file of its own: Unity finds a ScriptableObject's
// script by the file's name.
public enum WeaponCategory { MachineGun, Rifle, Sniper, Smg, Pistol, Launcher, Grenade }
public enum WeaponBinding { None, MachineGun, Rifle, Svd, Rpg, Grenade }

[Serializable]
public class WeaponVariant
{
    public string key;                                  // "iron", "holo", "reddot", "4x", "flash", "suppressed"
    public int previewEntry = -1;                       // its picture (WeaponPreview.Entry)
    public string nameAr, nameEn;                       // its name, if not the weapon's
    public string subAr, subEn, line1Ar, line1En, line2Ar, line2En, sightAr, sightEn;
    public Vector3 stats;                               // damage, range, fire rate (0..1)
    public string mag, reload;
}

[CreateAssetMenu(menuName = "Alkarama/Weapon", fileName = "Weapon")]
public class WeaponDef : ScriptableObject
{
    public string id;
    public WeaponCategory category;
    public string nameAr, nameEn;
    public WeaponBinding binding;
    public int bindingKey;                              // the machine gun's kind, the rifle's number, the grenade's kind
    public bool camo, fullCoat, optics, muzzle;         // what it can take
    public bool side;                                   // a clamp on its barrel for a laser or a light (GunRifleKit)
    public bool stocks;                                 // its stock can be changed: the rifles of the AK arsenal (GunFactoryAk)
    public float weightKg;                              // with its ammunition, as carried
    public string modelResource;                        // a weapon with no builder in the code: its prefab under Resources
    [Tooltip("Where its picture is cut for the modification view, as fractions of its length from the butt: the stock's end, the fore-end's start, the muzzle device's start (0: the defaults)")]
    public Vector3 explodeCuts;
    public WeaponVariant[] variants = new WeaponVariant[0];

    /// <summary>Can it be carried into the field in this copy of the game?</summary>
    public bool Issued => binding switch
    {
        WeaponBinding.None => false,
        WeaponBinding.Rifle => GunFactory.RifleInstalled(bindingKey),
        _ => true
    };
}

