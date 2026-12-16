using System;
using UnityEngine;

// THE GAME'S STANDARD FOR A NEW MODEL, AS NUMBERS (owner, 16 Dec 2026). One set per kind - people, weapons, vehicles, buildings, props -
// measured on the game's own finished sheets (Tools/asset_standard_measure.py), so a model added later is brought to what stands in the
// game now. Assets/Editor/AssetStandard.asset holds them: edit it in the inspector; AssetStandard.cs does the work.
public class AssetStandardProfile : ScriptableObject
{
    [Tooltip("New models are brought to the standard by themselves, the first time they are seen")] public bool automatic = true;
    public Kind[] kinds = Defaults();

    [Serializable] public class Kind
    {
        public string name;
        [Tooltip("Words in the folder or file name that mean this kind")] public string[] words;
        [Header("Sheets (pixels)")] public int minSheet = 1024, maxSheet = 4096;
        [Header("Colour (display luminance 0-1)")]
        public float black = 0.04f, white = 0.8f;
        [Tooltip("Middle brightness allowed: outside it the sheet is brought to the edge")] public float midMin = 0.14f, midMax = 0.5f;
        [Tooltip("Mean saturation allowed")] public float saturationMax = 0.3f;
        [Tooltip("Local contrast added when the sheet is flat (0-1)")] public float clarity = 0.25f;
        [Header("Surface")]
        public float smoothMin = 0.08f, smoothMax = 0.36f;
        [Tooltip("Relief drawn from the colour when the model has no normal map")] public float reliefFromColour = 2f;
        [Tooltip("Cavities darkened in the colour")] public float cavity = 0.12f;
        [Tooltip("Edges of painted metal worn lighter")] public float edgeWear = 0f;
        [Header("Baked shade (metres, strength)")] public float aoReach = 0.5f, aoStrength = 0.85f;
        [Header("Second (detail) normal")] public string detail = ""; public float detailScale = 0.3f, detailEvery = 0.5f;
        [Header("Shape")] [Tooltip("Edges softer than this are smoothed, degrees")] public float smoothAngle = 45f;
        [Tooltip("Real size of the longest side, metres")] public float sizeMin = 0.2f, sizeMax = 10f, sizeTypical = 1f;
        [Tooltip("A heavier model starts from a lighter copy of its shape")] public int maxTriangles = 60000;
        public bool collider = true, isStatic = false;
    }

    public const string Ph = "Assets/Benghazi/Textures/PolyHaven2k/", Micro = "Assets/Resources/Lighting/Detail/metal_micro_normal.png";
    public static Kind[] Defaults() => new[]
    {
        // (colour and smoothness: the median of the finished sheets, with room either side)
        new Kind { name = "person", words = new[] { "people", "person", "character", "soldier", "enemy", "enemies", "hero", "human", "civilian", "fighter", "man", "woman", "أشخاص", "شخص", "جندي" },
            minSheet = 2048, black = 0.04f, white = 0.78f, midMin = 0.17f, midMax = 0.42f, saturationMax = 0.3f, smoothMin = 0.12f, smoothMax = 0.42f, reliefFromColour = 1.4f, cavity = 0.1f,
            aoReach = 0.25f, aoStrength = 0.5f, smoothAngle = 80f, sizeMin = 1.4f, sizeMax = 2.3f, sizeTypical = 1.8f, maxTriangles = 120000, collider = false },
        new Kind { name = "weapon", words = new[] { "weapon", "gun", "rifle", "pistol", "launcher", "sniper", "smg", "shotgun", "ak47", "ak74", "grenade", "mortar", "knife", "أسلحة", "سلاح", "بندقية", "رشاش" },
            minSheet = 2048, black = 0.08f, white = 0.62f, midMin = 0.13f, midMax = 0.45f, saturationMax = 0.28f, smoothMin = 0.16f, smoothMax = 0.48f, reliefFromColour = 1.8f, cavity = 0.18f, edgeWear = 0.06f,
            aoReach = 0.06f, aoStrength = 0.9f, detail = Micro, detailScale = 0.3f, detailEvery = 0.05f, smoothAngle = 35f, sizeMin = 0.1f, sizeMax = 1.7f, sizeTypical = 0.9f, maxTriangles = 130000, collider = false },
        new Kind { name = "vehicle", words = new[] { "vehicle", "car", "truck", "tank", "jeep", "pickup", "bus", "van", "btr", "apc", "suv", "sedan", "motorcycle", "boat", "سيارات", "سيارة", "مركبة", "دبابة", "شاحنة" },
            minSheet = 2048, black = 0.03f, white = 0.72f, midMin = 0.16f, midMax = 0.48f, saturationMax = 0.32f, smoothMin = 0.08f, smoothMax = 0.42f, reliefFromColour = 1.8f, cavity = 0.16f, edgeWear = 0.05f,
            aoReach = 0.45f, aoStrength = 0.9f, detail = Micro, detailScale = 0.2f, detailEvery = 0.35f, smoothAngle = 40f, sizeMin = 2.4f, sizeMax = 14f, sizeTypical = 4.6f, maxTriangles = 120000 },
        new Kind { name = "building", words = new[] { "building", "house", "mosque", "tower", "wall", "shop", "hospital", "school", "villa", "architecture", "ruin", "bridge", "مباني", "مبنى", "بيت", "عمارة", "مسجد" },
            minSheet = 1024, black = 0.08f, white = 0.7f, midMin = 0.28f, midMax = 0.56f, saturationMax = 0.26f, smoothMin = 0.04f, smoothMax = 0.24f, reliefFromColour = 2.4f, cavity = 0.16f,
            aoReach = 1.6f, aoStrength = 0.9f, detail = Ph + "painted_plaster_wall_nor_gl_2k.jpg", detailScale = 0.4f, detailEvery = 1.2f, smoothAngle = 25f, sizeMin = 3f, sizeMax = 140f, sizeTypical = 14f, maxTriangles = 200000, isStatic = true },
        new Kind { name = "prop", words = new[] { "prop", "furniture", "barrel", "crate", "rock", "tree", "container", "barrier", "box", "lamp" },
            minSheet = 1024, maxSheet = 2048, black = 0.04f, white = 0.72f, midMin = 0.16f, midMax = 0.52f, saturationMax = 0.3f, smoothMin = 0.06f, smoothMax = 0.34f, cavity = 0.16f, edgeWear = 0.03f,
            aoReach = 0.4f, detail = Ph + "concrete_floor_worn_001_nor_gl_2k.jpg", detailScale = 0.18f, detailEvery = 0.5f, isStatic = true, sizeMin = 0.05f, sizeMax = 14f },
    };
}
