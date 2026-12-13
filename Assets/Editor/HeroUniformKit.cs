using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

// HERO MILITARY PRECISION KIT (Reference-locked to media_1797079141456_95bed8e9.jpg):
// Builds two crisp skinned 3D meshes directly on PlayerBodyHero.asset's exact skeleton & bindposes:
//   1. Resources/Uniform/HeroCollarAndPatch.asset:
//      - Submesh 0 (active uniform camo): Sculpted 3D Folded Military BDU Shirt Collar (crisp upright
//        inner stand + smooth folded outer collar leaves opening in a sharp V at the throat, tucking
//        cleanly inside the plate carrier straps and 100% masking the jagged inner Meshy body seam!)
//      - Submesh 1 (dedicated 1024x640 embroidered Libyan flag material): Curved 3D physical Velcro
//        Libyan National Flag arm patches (8.4 x 5.2 x 0.25 cm) on BOTH outer upper sleeves!
//   2. Resources/Uniform/HeroLongCuffs.asset:
//      - Crisp 3D Tailored Buttoned Military Wrist Cuffs covering the wrist-to-glove seam on long-sleeved
//        uniforms with razor-sharp beveled hems (automatically toggled off when sleeves are rolled!).
//
//   Unity -batchmode -quit -projectPath <proj> -executeMethod HeroUniformKit.Build
public static class HeroUniformKit
{
    const string BodyPath = "Assets/Benghazi/Characters/Player/PlayerBodyHero.asset";
    const string CollarPatchOut = "Assets/Benghazi/Resources/Uniform/HeroCollarAndPatch.asset";
    const string CuffsOut = "Assets/Benghazi/Resources/Uniform/HeroLongCuffs.asset";
    const string FlagAlbedo = "Assets/Benghazi/Resources/HeroOutfits/libya_flag_patch.png";
    const string FlagNormal = "Assets/Benghazi/Resources/HeroOutfits/libya_flag_patch_normal.png";
    const string FlagMatOut = "Assets/Benghazi/Resources/HeroOutfits/LibyaFlagPatch.mat";

    static float W(BoneWeight b, int i) =>
        (b.boneIndex0 == i ? b.weight0 : 0f) +
        (b.boneIndex1 == i ? b.weight1 : 0f) +
        (b.boneIndex2 == i ? b.weight2 : 0f) +
        (b.boneIndex3 == i ? b.weight3 : 0f);

    static float[] CollarTops = { 1.511f, 1.537f, 1.561f, 1.575f, 1.588f, 1.599f, 1.602f, 1.600f, 1.600f, 1.591f, 1.583f, 1.600f, 1.590f, 1.605f, 1.599f, 1.600f, 1.594f, 1.586f, 1.598f, 1.593f, 1.579f, 1.547f, 1.543f, 1.528f };

    [MenuItem("Tools/Hero: build 3D collar, wrist cuffs, and Libyan flag arm patches")]
    public static void Build()
    {
        var body = AssetDatabase.LoadAssetAtPath<Mesh>(BodyPath);
        if (!body) { Debug.LogError("[hero kit] no PlayerBodyHero.asset"); return; }

        // 1. Configure & create the dedicated embroidered Libyan Flag Patch material
        ConfigureFlagTextures();
        BuildFlagMaterial();

        var root = PrefabUtility.LoadPrefabContents(SoldierSetup.PrefabPath);
        Transform[] bones;
        Animator an;
        try
        {
            var smr = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r => r.sharedMesh == body);
            an = root.GetComponentInChildren<Animator>();
            if (!smr || !an || !an.isHuman) { Debug.LogError("[hero kit] missing body SMR or humanoid animator"); return; }
            bones = smr.bones;

            var bp = body.bindposes;
            int Ix(HumanBodyBones h) { var t = an.GetBoneTransform(h); return t ? System.Array.IndexOf(bones, t) : -1; }
            Vector3 Joint(int i) => bp[i].inverse.MultiplyPoint3x4(Vector3.zero);

            int headIx = Ix(HumanBodyBones.Head);
            int neckIx = Ix(HumanBodyBones.Neck);
            int upperChestIx = Ix(HumanBodyBones.UpperChest);
            if (upperChestIx < 0) upperChestIx = Ix(HumanBodyBones.Chest);

            var v = body.vertices;
            var uv = body.uv;
            var bw = body.boneWeights;

            // Find clean pure-cloth camo UV patch on the body's upper-back/sleeve area (same UV works on desert, m81, forest!)
            Vector2 clothUvCenter = FindCleanCamoUv(v, uv, bw, upperChestIx);

            // Compute clean neck axis center from neck vertices around y = 1.56..1.60
            var nkVerts = Enumerable.Range(0, v.Length).Where(i => v[i].y > 1.555f && v[i].y < 1.605f && Mathf.Abs(v[i].x) < 0.08f && W(bw[i], neckIx) + W(bw[i], headIx) > 0.2f).ToArray();
            Vector2 neckC = nkVerts.Length > 10
                ? new Vector2((float)nkVerts.Average(i => v[i].x), (float)nkVerts.Average(i => v[i].z))
                : new Vector2(0f, 0.015f);

            // Build Mesh 1: 3D Folded Military BDU Collar (submesh 0) + 3D Curved Libyan Flag Arm Patches (submesh 1)
            BuildCollarAndPatches(body, v, bw, neckC, clothUvCenter, neckIx, upperChestIx,
                Ix(HumanBodyBones.LeftUpperArm), Ix(HumanBodyBones.LeftLowerArm),
                Ix(HumanBodyBones.RightUpperArm), Ix(HumanBodyBones.RightLowerArm), Joint);

            // Build Mesh 2: 3D Tailored Buttoned Wrist Cuffs for Long Sleeves
            BuildWristCuffs(body, v, bw, clothUvCenter,
                Ix(HumanBodyBones.LeftLowerArm), Ix(HumanBodyBones.LeftHand),
                Ix(HumanBodyBones.RightLowerArm), Ix(HumanBodyBones.RightHand), Joint);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[hero kit] Built HeroCollarAndPatch.asset, HeroLongCuffs.asset, and LibyaFlagPatch.mat");
    }

    static void ConfigureFlagTextures()
    {
        AssetDatabase.ImportAsset(FlagAlbedo, ImportAssetOptions.ForceSynchronousImport);
        if (AssetImporter.GetAtPath(FlagAlbedo) is TextureImporter ta)
        {
            ta.textureType = TextureImporterType.Default;
            ta.sRGBTexture = true;
            ta.maxTextureSize = 1024;
            ta.anisoLevel = 8;
            ta.filterMode = FilterMode.Trilinear;
            ta.mipmapEnabled = true;
            ta.wrapMode = TextureWrapMode.Clamp;
            ta.textureCompression = TextureImporterCompression.CompressedHQ;
            ta.SaveAndReimport();
        }
        AssetDatabase.ImportAsset(FlagNormal, ImportAssetOptions.ForceSynchronousImport);
        if (AssetImporter.GetAtPath(FlagNormal) is TextureImporter tn)
        {
            tn.textureType = TextureImporterType.NormalMap;
            tn.sRGBTexture = false;
            tn.maxTextureSize = 1024;
            tn.anisoLevel = 8;
            tn.filterMode = FilterMode.Trilinear;
            tn.mipmapEnabled = true;
            tn.wrapMode = TextureWrapMode.Clamp;
            tn.textureCompression = TextureImporterCompression.CompressedHQ;
            tn.SaveAndReimport();
        }
    }

    static void BuildFlagMaterial()
    {
        var sh = Shader.Find("Universal Render Pipeline/Lit");
        var mat = AssetDatabase.LoadAssetAtPath<Material>(FlagMatOut);
        if (!mat) { mat = new Material(sh) { name = "LibyaFlagPatch" }; AssetDatabase.CreateAsset(mat, FlagMatOut); }
        else mat.shader = sh;

        var alb = AssetDatabase.LoadAssetAtPath<Texture2D>(FlagAlbedo);
        var nrm = AssetDatabase.LoadAssetAtPath<Texture2D>(FlagNormal);
        mat.SetTexture("_BaseMap", alb);
        mat.SetColor("_BaseColor", Color.white);
        if (nrm) { mat.SetTexture("_BumpMap", nrm); mat.SetFloat("_BumpScale", 0.75f); mat.EnableKeyword("_NORMALMAP"); }
        mat.SetFloat("_Metallic", 0f);
        mat.SetFloat("_Smoothness", 0.14f); // Matte embroidered tactical thread
        EditorUtility.SetDirty(mat);
    }

    static Vector2 FindCleanCamoUv(Vector3[] v, Vector2[] uv, BoneWeight[] bw, int chestIx)
    {
        // Locate a pure-camo shirt/trouser UV patch (bright sand-tan in desert sheet, green/brown woodland in M81 sheet)
        // Strictly avoids dark olive pouches, gloves, and skin!
        var texD = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        var texM = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        bool ok = System.IO.File.Exists("Assets/Benghazi/Resources/HeroOutfits/body_desert_rolled.png")
               && System.IO.File.Exists("Assets/Benghazi/Resources/HeroOutfits/body_m81_rolled.png");
        if (ok)
        {
            texD.LoadImage(System.IO.File.ReadAllBytes("Assets/Benghazi/Resources/HeroOutfits/body_desert_rolled.png"));
            texM.LoadImage(System.IO.File.ReadAllBytes("Assets/Benghazi/Resources/HeroOutfits/body_m81_rolled.png"));
        }
        Vector2 best = new Vector2(0.25f, 0.25f);
        float bestScore = -1f;
        for (int i = 0; i < v.Length && i < uv.Length; i++)
        {
            // Sample on lower untucked shirt or upper thigh (100% pure uniform fabric, never vest/pouches/skin)
            if (v[i].y < 0.62f || v[i].y > 1.06f || Mathf.Abs(v[i].x) > 0.24f) continue;
            if (!ok) { best = uv[i]; break; }
            bool clean = true;
            float score = 0f;
            for (int dx = -2; dx <= 2 && clean; dx++)
                for (int dy = -2; dy <= 2 && clean; dy++)
                {
                    float u = uv[i].x + dx * 0.012f, vv = uv[i].y + dy * 0.012f;
                    if (u < 0.03f || u > 0.97f || vv < 0.03f || vv > 0.97f) { clean = false; break; }
                    Color cd = texD.GetPixelBilinear(u, vv), cm = texM.GetPixelBilinear(u, vv);
                    // Desert cloth must be light sand/tan (not dark olive pouch), M81 must clearly differ (green/brown)
                    float diff = Mathf.Abs(cd.r - cm.r) + Mathf.Abs(cd.g - cm.g) + Mathf.Abs(cd.b - cm.b);
                    if (diff < 0.20f || cd.r < 0.45f || cd.g < 0.38f) { clean = false; break; }
                    score += diff + cd.r * 0.5f;
                }
            if (clean && score > bestScore) { bestScore = score; best = uv[i]; }
        }
        Object.DestroyImmediate(texD);
        Object.DestroyImmediate(texM);
        Debug.Log($"[hero kit] Pure camo cloth UV patch found at ({best.x:F3}, {best.y:F3}) score={bestScore:F2}");
        return best;
    }

    static void BuildCollarAndPatches(
        Mesh body, Vector3[] v, BoneWeight[] bw, Vector2 neckC, Vector2 clothUv,
        int neckIx, int chestIx,
        int armLIx, int foreLIx, int armRIx, int foreRIx, System.Func<int, Vector3> Joint)
    {
        var pos = new List<Vector3>();
        var uvs = new List<Vector2>();
        var wts = new List<BoneWeight>();
        var trisCollar = new List<int>();
        var trisFlag = new List<int>();
        var trisShirt = new List<int>();

        // =========================================================================
        // PART A: SCULPTED SMOOTH FOLDED BDU SHIRT COLLAR (Submesh 0)
        // Pure analytical 96-segment x 11-station smooth rolled military BDU collar
        // matching Reference Images 2 & 3 — ZERO noisy BodySurfaceR stair-steps,
        // soft rounded collar stand + flat starched folded lapels + solid hemmed
        // V-front end-caps, cleanly separated +6..8 mm from neck skin!
        // =========================================================================
        const int Segs = 96;
        const int Rows = 11;
        const float StartDeg = 16f;   // crisp authentic open BDU V-throat showing crew-neck undershirt
        const float EndDeg = 344f;
        int colBase = pos.Count;

        // Clean torso-dominant skin weights so collar stays anchored to shirt/plate-carrier and never tears when head turns
        BoneWeight CollarWeight(int row, float absDeg)
        {
            float nk = row <= 3 ? 0.08f : 0.015f;
            if (absDeg < 50f) nk *= 0.25f;
            if (neckIx < 0 || chestIx < 0) return new BoneWeight { boneIndex0 = Mathf.Max(0, chestIx), weight0 = 1f };
            return new BoneWeight { boneIndex0 = chestIx, weight0 = 1f - nk, boneIndex1 = neckIx, weight1 = nk };
        }

        for (int j = 0; j <= Segs; j++)
        {
            float tCol = j / (float)Segs;
            float deg = Mathf.Lerp(StartDeg, EndDeg, tCol);
            float radA = deg * Mathf.Deg2Rad;
            float absDeg = Mathf.Abs(Mathf.DeltaAngle(0f, deg)); // 16 at front V, 180 at back nape
            var dir = new Vector3(Mathf.Sin(radA), 0f, Mathf.Cos(radA));

            // Smooth authentic BDU collar stand curve (Reference Images 2 & 3):
            float vBlend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(16f, 78f, absDeg));
            float foldY = Mathf.Lerp(1.506f, 1.584f, vBlend);

            // Smooth starched folded collar lapels resting flat & crisp on upper chest (ZERO sawtooth steps!)
            float leafDrop;
            if (absDeg < 36f)
                leafDrop = Mathf.Lerp(0.022f, 0.052f, Mathf.SmoothStep(0f, 1f, (absDeg - 16f) / 20f));
            else if (absDeg < 76f)
                leafDrop = Mathf.Lerp(0.052f, 0.038f, Mathf.SmoothStep(0f, 1f, (absDeg - 36f) / 40f));
            else
                leafDrop = Mathf.Lerp(0.038f, 0.035f, Mathf.SmoothStep(0f, 1f, (absDeg - 76f) / 104f));

            // Generous crisp separation from neck skin (+6..8 mm all round) and kissing the nape cleanly at back
            float backTight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(95f, 172f, absDeg));
            float rInX = 0.0645f;
            float rInZ = Mathf.Lerp(0.0715f, 0.0575f, backTight);
            float rIn = Mathf.Sqrt(Mathf.Pow(rInX * Mathf.Sin(radA), 2f) + Mathf.Pow(rInZ * Mathf.Cos(radA), 2f));

            // Pure smooth analytical lapel flare (Reference Image 2 & 3): flat starched collar points sitting cleanly
            // PROUD over the crew-neck undershirt & tucked inner chest, tapering cleanly beside the plate-carrier straps!
            float frontBell = absDeg < 70f ? Mathf.Sin(Mathf.Clamp01((absDeg - 16f) / 54f) * Mathf.PI) : 0f;
            float rOut = rIn + 0.028f + frontBell * 0.030f;
            float rMid = Mathf.Lerp(rIn + 0.015f, rOut, 0.62f);

            // 11 smooth stations: deep inner tuck -> smooth stand -> softly rounded 4-step cloth roll crest -> smooth lapel -> rolled 3mm hem
            float[] ys = {
                Mathf.Min(foldY - 0.052f, 1.454f),
                foldY - 0.022f,
                foldY - 0.005f,
                foldY + 0.0018f,
                foldY + 0.0040f,
                foldY + 0.0022f,
                foldY - leafDrop * 0.24f,
                foldY - leafDrop * 0.56f,
                foldY - leafDrop * 0.88f,
                foldY - leafDrop,
                foldY - leafDrop + 0.0024f
            };
            float[] rs = {
                rIn - 0.0035f,
                rIn - 0.0005f,
                rIn + 0.0014f,
                rIn + 0.0035f,
                rIn + 0.0068f,
                rIn + 0.0105f,
                Mathf.Lerp(rIn + 0.011f, rMid, 0.55f),
                rMid,
                Mathf.Lerp(rMid, rOut, 0.78f),
                rOut,
                rOut - 0.0034f
            };

            for (int r = 0; r < Rows; r++)
            {
                Vector3 p = new Vector3(neckC.x, ys[r], neckC.y) + dir * rs[r];
                pos.Add(p);
                float uOff = (Mathf.PingPong(tCol * 2.2f, 1f) - 0.5f) * 0.095f;
                float vOff = (r / (float)(Rows - 1) - 0.5f) * 0.055f;
                uvs.Add(new Vector2(Mathf.Clamp(clothUv.x + uOff, 0.02f, 0.98f), Mathf.Clamp(clothUv.y + vOff, 0.02f, 0.98f)));
                wts.Add(CollarWeight(r, absDeg));
            }
            if (j > 0)
            {
                for (int r = 0; r < Rows - 1; r++)
                {
                    int a0 = colBase + (j - 1) * Rows + r;
                    int b0 = colBase + j * Rows + r;
                    trisCollar.AddRange(new[] { a0, b0, a0 + 1, b0, b0 + 1, a0 + 1 });
                }
            }
        }
        // Duplicate collar backside with subtle 1.8 mm inner thickness offset so collar lapels look like tailored double-layer cotton!
        int colCount = pos.Count - colBase;
        int colBackStart = pos.Count;
        for (int i = 0; i < colCount; i++)
        {
            Vector3 p = pos[colBase + i];
            Vector3 inDir = new Vector3(p.x - neckC.x, 0f, p.z - neckC.y);
            if (inDir.sqrMagnitude > 1e-6f) inDir.Normalize();
            pos.Add(p - inDir * 0.0018f);
            uvs.Add(uvs[colBase + i]);
            wts.Add(wts[colBase + i]);
        }
        int tcOrig = trisCollar.Count;
        for (int t = 0; t < tcOrig; t += 3)
            trisCollar.AddRange(new[] { trisCollar[t] - colBase + colBackStart, trisCollar[t + 2] - colBase + colBackStart, trisCollar[t + 1] - colBase + colBackStart });
        // Stitch solid hemmed end-caps along the two V-front lapel cut edges (j = 0 and j = Segs)
        foreach (int jEnd in new[] { 0, Segs })
        {
            bool flip = jEnd == Segs;
            for (int r = 0; r < Rows - 1; r++)
            {
                int f0 = colBase + jEnd * Rows + r, f1 = f0 + 1;
                int b0 = colBackStart + jEnd * Rows + r, b1 = b0 + 1;
                if (!flip) trisCollar.AddRange(new[] { f0, f1, b0, b0, f1, b1 });
                else trisCollar.AddRange(new[] { f0, b0, f1, b0, b1, f1 });
            }
        }

        // =========================================================================
        // PART A2: CLEAN MATTE TACTICAL CREW-NECK UNDERSHIRT (Submesh 2 — Reference Image 3!)
        // Pure smooth analytical stretched-cotton crew-neck undershirt — ZERO stair-steps!
        // =========================================================================
        const int U_Segs = 72;
        const int U_Rows = 9;
        int uBase = pos.Count;
        var bwChest = new BoneWeight { boneIndex0 = Mathf.Max(0, chestIx), weight0 = 1f };
        for (int j = 0; j <= U_Segs; j++)
        {
            float fu = j / (float)U_Segs;
            float deg = fu * 360f;
            float radA = fu * Mathf.PI * 2f;
            float absDeg = Mathf.Abs(Mathf.DeltaAngle(0f, deg));
            var dir = new Vector3(Mathf.Sin(radA), 0f, Mathf.Cos(radA));
            float frontMask = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(32f, 78f, absDeg));
            float rimY = Mathf.Lerp(1.512f, 1.542f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 140f, absDeg)));
            float rNeckX = 0.0598f;
            float rNeckZ = Mathf.Lerp(0.0642f, 0.0554f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(70f, 175f, absDeg)));
            float rRim = Mathf.Sqrt(Mathf.Pow(rNeckX * Mathf.Sin(radA), 2f) + Mathf.Pow(rNeckZ * Mathf.Cos(radA), 2f));
            float[] uys = {
                rimY - 0.008f,
                rimY - 0.001f,
                rimY + 0.0022f,
                rimY - 0.0028f,
                rimY - 0.015f,
                rimY - 0.030f,
                rimY - 0.046f,
                rimY - 0.062f,
                rimY - 0.076f
            };
            float frontFlare = frontMask * 0.022f;
            float[] baseR = {
                rRim - 0.0032f,
                rRim - 0.0005f,
                rRim + 0.0018f,
                rRim + 0.0046f,
                rRim + 0.021f + frontFlare * 0.50f,
                rRim + 0.038f + frontFlare * 0.90f,
                rRim + 0.048f + frontFlare * 1.00f,
                rRim + 0.052f + frontFlare * 0.85f,
                rRim + 0.046f
            };
            for (int r = 0; r < U_Rows; r++)
            {
                pos.Add(new Vector3(neckC.x, uys[r], neckC.y) + dir * baseR[r]);
                uvs.Add(new Vector2(fu, r / (float)(U_Rows - 1)));
                wts.Add(bwChest);
            }
            if (j > 0)
            {
                for (int r = 0; r < U_Rows - 1; r++)
                {
                    int a0 = uBase + (j - 1) * U_Rows + r;
                    int b0 = uBase + j * U_Rows + r;
                    trisShirt.AddRange(new[] { a0, b0, a0 + 1, b0, b0 + 1, a0 + 1 });
                }
            }
        }

        // =========================================================================
        // PART B: CURVED 3D EMBROIDERED LIBYAN NATIONAL FLAG VELCRO ARM PATCHES (Submesh 1)
        // Mounted cleanly on BOTH Left & Right outer upper sleeves (7.4 x 4.6 x 0.26 cm),
        // sampled ON TOP of BDUUpperSleeve + paired with HeroMuscleArms blendshape so the
        // flag rides 100% flush on BOTH +5% (Bazaza/Abdulaziz) & +8% (Ahmed/Hisham) arms!
        // =========================================================================
        var vUpper = (Vector3[])v.Clone();
        int uSlIdx = body.GetBlendShapeIndex("BDUUpperSleeve");
        if (uSlIdx >= 0)
        {
            var dv = new Vector3[v.Length];
            body.GetBlendShapeFrameVertices(uSlIdx, body.GetBlendShapeFrameCount(uSlIdx) - 1, dv, null, null);
            for (int i = 0; i < v.Length; i++) vUpper[i] += dv[i];
        }
        var muscleDeltaMap = new Dictionary<int, Vector3>();

        var armSides = new[] {
            (side: -1, upIx: armLIx, loIx: foreLIx, name: "Left"),
            (side: +1, upIx: armRIx, loIx: foreRIx, name: "Right")
        };

        foreach (var arm in armSides)
        {
            if (arm.upIx < 0 || arm.loIx < 0) continue;
            Vector3 S = Joint(arm.upIx), E = Joint(arm.loIx);
            Vector3 along = (E - S).normalized;        // shoulder -> elbow (becomes DOWN when arm hangs!)
            float len = (E - S).magnitude;
            // In T-pose: +Y is the OUTER face of the upper arm (faces away from ribs when lowered!)
            Vector3 outer = Vector3.ProjectOnPlane(Vector3.up, along).normalized;
            // Front (+Z) of the arm
            Vector3 front = Vector3.ProjectOnPlane(Vector3.forward, along).normalized;
            // Re-orthogonalize outer
            outer = Vector3.Cross(along, front).normalized;
            if (Vector3.Dot(outer, Vector3.up) < 0f) outer = -outer;

            // Patch physical dimensions: 7.4 cm wide x 4.6 cm tall x 2.5 mm thick — centered squarely inside the sculpted RED deltoid cap!
            float halfW = 0.037f;
            float halfH = 0.023f;
            float thick = 0.0026f;
            float tCenter = 0.22f;

            // Measure exact outer sleeve surface radius under the patch grid (8 cols x 5 rows) INCLUDING BDUUpperSleeve loft!
            const int U_SEG = 8, V_SEG = 5;
            var armPts = new List<Vector3>();
            for (int i = 0; i < vUpper.Length; i++)
                if (W(bw[i], arm.upIx) > 0.35f) armPts.Add(vUpper[i]);

            float[,] surfR = new float[U_SEG + 1, V_SEG + 1];
            float[,] angGrid = new float[U_SEG + 1, V_SEG + 1];
            float[,] tGrid = new float[U_SEG + 1, V_SEG + 1];

            // Approximate base sleeve radius at tCenter to map arc width cleanly onto sleeve curvature
            float baseR = 0.068f;
            {
                var rsList = new List<float>();
                foreach (var p in armPts)
                {
                    float t = Vector3.Dot(p - S, along) / len;
                    if (Mathf.Abs(t - tCenter) > 0.08f) continue;
                    var perp = p - S - along * (t * len);
                    if (Vector3.Dot(perp.normalized, outer) > 0.65f) rsList.Add(perp.magnitude);
                }
                if (rsList.Count > 5) { rsList.Sort(); baseR = rsList[(int)(rsList.Count * 0.85f)]; }
            }

            float maxAng = halfW / Mathf.Max(0.05f, baseR); // radians curved around sleeve

            for (int iu = 0; iu <= U_SEG; iu++)
            {
                float fu = iu / (float)U_SEG; // 0 = viewer left, 1 = viewer right
                // Viewer looking straight at the outer arm:
                //   Left arm (side=-1): Front (+Z) is viewer LEFT (fu=0), Back (-Z) is viewer RIGHT (fu=1)
                //   Right arm (side=+1): Back (-Z) is viewer LEFT (fu=0), Front (+Z) is viewer RIGHT (fu=1)
                float sFront = arm.side < 0 ? (1f - 2f * fu) : (2f * fu - 1f);
                float a = sFront * maxAng;

                for (int iv = 0; iv <= V_SEG; iv++)
                {
                    float fv = iv / (float)V_SEG; // 0 = bottom (Green, toward elbow +along), 1 = top (Red, toward shoulder -along)
                    float tPos = tCenter + (0.5f - fv) * (2f * halfH / len);
                    angGrid[iu, iv] = a;
                    tGrid[iu, iv] = tPos;

                    Vector3 rDir = (outer * Mathf.Cos(a) + front * Mathf.Sin(a)).normalized;
                    float bestR = baseR;
                    foreach (var p in armPts)
                    {
                        float pt = Vector3.Dot(p - S, along) / len;
                        if (Mathf.Abs(pt - tPos) > 0.045f) continue;
                        var perp = p - S - along * (pt * len);
                        float pm = perp.magnitude;
                        if (pm < 0.04f || pm > 0.12f) continue;
                        if (Vector3.Dot(perp / pm, rDir) > 0.94f && pm > bestR) bestR = pm;
                    }
                    surfR[iu, iv] = bestR;
                }
            }

            // Smooth the measured surface radius slightly so the Velcro patch looks crisp, ironed & taut (not lumpy!)
            for (int pass = 0; pass < 3; pass++)
            {
                var tmp = (float[,])surfR.Clone();
                for (int iu = 0; iu <= U_SEG; iu++)
                    for (int iv = 0; iv <= V_SEG; iv++)
                    {
                        float sum = surfR[iu, iv] * 2f; int cnt = 2;
                        if (iu > 0) { sum += surfR[iu - 1, iv]; cnt++; }
                        if (iu < U_SEG) { sum += surfR[iu + 1, iv]; cnt++; }
                        if (iv > 0) { sum += surfR[iu, iv - 1]; cnt++; }
                        if (iv < V_SEG) { sum += surfR[iu, iv + 1]; cnt++; }
                        tmp[iu, iv] = Mathf.Max(surfR[iu, iv], sum / cnt);
                    }
                surfR = tmp;
            }

            // Build top face (front of patch, proud by +thick + 1.5mm clearance) AND crisp beveled side skirt!
            var bwArm = new BoneWeight { boneIndex0 = arm.upIx, weight0 = 1f };
            int[,] topIdx = new int[U_SEG + 1, V_SEG + 1];
            int[,] botIdx = new int[U_SEG + 1, V_SEG + 1];

            for (int iu = 0; iu <= U_SEG; iu++)
            {
                float fu = iu / (float)U_SEG;
                for (int iv = 0; iv <= V_SEG; iv++)
                {
                    float fv = iv / (float)V_SEG;
                    float a = angGrid[iu, iv];
                    float tPos = tGrid[iu, iv];
                    Vector3 rDir = (outer * Mathf.Cos(a) + front * Mathf.Sin(a)).normalized;
                    Vector3 centerOnAxis = S + along * (tPos * len);

                    topIdx[iu, iv] = pos.Count;
                    pos.Add(centerOnAxis + rDir * (surfR[iu, iv] + 0.0020f + thick));
                    uvs.Add(new Vector2(fu, fv));
                    wts.Add(bwArm);
                    // Exact +10% radial deltoid ride for HeroMuscleArms blendshape (50% = +5% Bazaza/Abdulaziz, 80% = +8% Ahmed/Hisham)
                    muscleDeltaMap[topIdx[iu, iv]] = rDir * (surfR[iu, iv] * 0.100f);

                    botIdx[iu, iv] = pos.Count;
                    pos.Add(centerOnAxis + rDir * (surfR[iu, iv] + 0.0010f));
                    uvs.Add(new Vector2(0.01f, 0.01f)); // dark stitched border edge color
                    wts.Add(bwArm);
                    muscleDeltaMap[botIdx[iu, iv]] = rDir * (surfR[iu, iv] * 0.100f);
                }
            }

            // Top face triangles (ensure outward normal along +outer!)
            for (int iu = 0; iu < U_SEG; iu++)
            {
                for (int iv = 0; iv < V_SEG; iv++)
                {
                    int a = topIdx[iu, iv], b = topIdx[iu + 1, iv], c = topIdx[iu + 1, iv + 1], d = topIdx[iu, iv + 1];
                    Vector3 nTest = Vector3.Cross(pos[b] - pos[a], pos[c] - pos[a]);
                    if (Vector3.Dot(nTest, outer) >= 0f)
                        trisFlag.AddRange(new[] { a, b, c, a, c, d });
                    else
                        trisFlag.AddRange(new[] { a, c, b, a, d, c });
                }
            }

            // Crisp 3D Velcro border walls around all 4 perimeter edges of the patch
            void AddEdgeWall(int t0, int t1, int b0, int b1, Vector3 outHint)
            {
                Vector3 nTest = Vector3.Cross(pos[t1] - pos[t0], pos[b1] - pos[t0]);
                if (Vector3.Dot(nTest, outHint) >= 0f)
                    trisFlag.AddRange(new[] { t0, t1, b1, t0, b1, b0 });
                else
                    trisFlag.AddRange(new[] { t0, b1, t1, t0, b0, b1 });
            }
            for (int iu = 0; iu < U_SEG; iu++)
            {
                AddEdgeWall(topIdx[iu, 0], topIdx[iu + 1, 0], botIdx[iu, 0], botIdx[iu + 1, 0], along);
                AddEdgeWall(topIdx[iu + 1, V_SEG], topIdx[iu, V_SEG], botIdx[iu + 1, V_SEG], botIdx[iu, V_SEG], -along);
            }
            for (int iv = 0; iv < V_SEG; iv++)
            {
                Vector3 leftHint = arm.side < 0 ? front : -front;
                AddEdgeWall(topIdx[0, iv + 1], topIdx[0, iv], botIdx[0, iv + 1], botIdx[0, iv], leftHint);
                AddEdgeWall(topIdx[U_SEG, iv], topIdx[U_SEG, iv + 1], botIdx[U_SEG, iv], botIdx[U_SEG, iv + 1], -leftHint);
            }
        }

        var mesh = new Mesh { name = "HeroCollarAndPatch" };
        mesh.SetVertices(pos);
        mesh.SetUVs(0, uvs);
        mesh.subMeshCount = 3;
        mesh.SetTriangles(trisCollar, 0);
        mesh.SetTriangles(trisFlag, 1);
        mesh.SetTriangles(trisShirt, 2);
        mesh.boneWeights = wts.ToArray();
        mesh.bindposes = body.bindposes;
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        var mDv = new Vector3[pos.Count];
        var mZero = new Vector3[pos.Count];
        foreach (var kv in muscleDeltaMap) mDv[kv.Key] = kv.Value;
        mesh.AddBlendShapeFrame("HeroMuscleArms", 100f, mDv, mZero, mZero);

        AssetDatabase.DeleteAsset(CollarPatchOut);
        AssetDatabase.CreateAsset(mesh, CollarPatchOut);
        Debug.Log($"[hero kit] HeroCollarAndPatch: {pos.Count} verts, collar {trisCollar.Count / 3} tris, flag patches {trisFlag.Count / 3} tris, undershirt {trisShirt.Count / 3} tris");
    }

    static void BuildWristCuffs(
        Mesh body, Vector3[] v, BoneWeight[] bw, Vector2 clothUv,
        int foreLIx, int handLIx, int foreRIx, int handRIx, System.Func<int, Vector3> Joint)
    {
        // Account for SleevesDown + BDULongForearm blendshape deltas so the 3D buttoned wrist cuff wraps cleanly OVER the tailored BDU long sleeve!
        var vLong = (Vector3[])v.Clone();
        foreach (var bsName in new[] { "SleevesDown", "BDULongForearm" })
        {
            int idx = body.GetBlendShapeIndex(bsName);
            if (idx < 0) continue;
            var dv = new Vector3[v.Length];
            body.GetBlendShapeFrameVertices(idx, body.GetBlendShapeFrameCount(idx) - 1, dv, null, null);
            for (int i = 0; i < v.Length; i++) vLong[i] += dv[i];
        }

        var pos = new List<Vector3>();
        var uvs = new List<Vector2>();
        var wts = new List<BoneWeight>();
        var tris = new List<int>();

        foreach (var (foreIx, handIx) in new[] { (foreLIx, handLIx), (foreRIx, handRIx) })
        {
            if (foreIx < 0 || handIx < 0) continue;
            Vector3 E = Joint(foreIx), Wr = Joint(handIx);
            Vector3 along = (Wr - E).normalized;
            float L = (Wr - E).magnitude;
            Vector3 ey = Vector3.ProjectOnPlane(Vector3.up, along).normalized;
            Vector3 ez = Vector3.Cross(along, ey).normalized;

            const int SEGS = 28;
            // 5 stations along sleek tailored buttoned military wrist cuff (snug over bent glove wrist, zero rigid gap)
            float[] ts = { 0.78f, 0.82f, 0.89f, 0.960f, 0.982f };
            float[] offs = { -0.001f, 0.0010f, 0.0013f, 0.0008f, -0.0030f };
            int R = ts.Length;

            var armPts = new List<Vector3>();
            for (int i = 0; i < vLong.Length; i++)
                if (W(bw[i], foreIx) + W(bw[i], handIx) > 0.35f) armPts.Add(vLong[i]);

            float[,] rad = new float[SEGS, R];
            for (int s = 0; s < SEGS; s++)
            {
                float ang = s * Mathf.PI * 2f / SEGS;
                Vector3 rDir = ey * Mathf.Cos(ang) + ez * Mathf.Sin(ang);
                for (int r = 0; r < R; r++)
                {
                    float best = 0.036f;
                    foreach (var p in armPts)
                    {
                        float pt = Vector3.Dot(p - E, along) / L;
                        if (Mathf.Abs(pt - ts[r]) > 0.055f) continue;
                        var perp = p - E - along * (pt * L);
                        float pm = perp.magnitude;
                        if (pm < 0.02f || pm > 0.085f) continue;
                        if (Vector3.Dot(perp / pm, rDir) > 0.92f && pm > best) best = pm;
                    }
                    rad[s, r] = best;
                }
            }

            // Smooth cuff circumference so it reads as a crisp tailored military BDU buttoned cuff
            for (int pass = 0; pass < 3; pass++)
            {
                for (int r = 0; r < R; r++)
                {
                    var sm = new float[SEGS];
                    for (int s = 0; s < SEGS; s++)
                        sm[s] = (rad[(s + SEGS - 1) % SEGS, r] + 2f * rad[s, r] + rad[(s + 1) % SEGS, r]) * 0.25f;
                    for (int s = 0; s < SEGS; s++) rad[s, r] = Mathf.Max(rad[s, r], sm[s]);
                }
            }

            int baseIdx = pos.Count;
            for (int s = 0; s <= SEGS; s++)
            {
                int ss = s % SEGS;
                float ang = ss * Mathf.PI * 2f / SEGS;
                Vector3 rDir = ey * Mathf.Cos(ang) + ez * Mathf.Sin(ang);
                for (int r = 0; r < R; r++)
                {
                    Vector3 p = E + along * (ts[r] * L) + rDir * (rad[ss, r] + offs[r]);
                    pos.Add(p);
                    float uOff = (Mathf.PingPong(s / (float)SEGS * 2f, 1f) - 0.5f) * 0.095f;
                    float vOff = (r / (float)(R - 1) - 0.5f) * 0.050f;
                    uvs.Add(new Vector2(Mathf.Clamp(clothUv.x + uOff, 0.02f, 0.98f), Mathf.Clamp(clothUv.y + vOff, 0.02f, 0.98f)));
                    float hw = r == 2 ? 0.14f : r == 3 ? 0.36f : r >= 4 ? 0.48f : 0.0f;
                    wts.Add(new BoneWeight { boneIndex0 = foreIx, weight0 = 1f - hw, boneIndex1 = handIx, weight1 = hw });
                }
                if (s > 0)
                {
                    for (int r = 0; r < R - 1; r++)
                    {
                        int a = baseIdx + (s - 1) * R + r, b = baseIdx + s * R + r;
                        Vector3 nTest = Vector3.Cross(pos[b] - pos[a], pos[a + 1] - pos[a]);
                        if (Vector3.Dot(nTest, rDir) >= 0f)
                            tris.AddRange(new[] { a, b, a + 1, b, b + 1, a + 1 });
                        else
                            tris.AddRange(new[] { a, a + 1, b, b, a + 1, b + 1 });
                    }
                }
            }
        }

        var mesh = new Mesh { name = "HeroLongCuffs" };
        mesh.SetVertices(pos);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.boneWeights = wts.ToArray();
        mesh.bindposes = body.bindposes;
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();

        AssetDatabase.DeleteAsset(CuffsOut);
        AssetDatabase.CreateAsset(mesh, CuffsOut);
        Debug.Log($"[hero kit] HeroLongCuffs: {pos.Count} verts, {tris.Count / 3} tris");
    }

    public static void BuildAllCollarNeckAndWindows()
    {
        HeroHeads.RedoHeadOff();
        HeroHeads.Run();
        Build();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        SoldierSetup.BuildWindows();
    }

    public static void RebuildCollarAndWindows()
    {
        HeroHeads.RedoHeadOff();
        Build();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        SoldierSetup.BuildWindows();
    }
}
