using UnityEngine;

// Our side's uniform: army field camouflage, olive and tan, with a ranger-green vest and kit (Resources/Uniform/desert_*.png,
// made from the model's own urban-grey textures by mapping their light and dark to olive, tan and dark green).
// Worn by the player and his squad; the enemy keeps the model's own textures, which EnemyAI lightens to a plain
// pale khaki and tops with a sand headwrap, so the two sides still read apart: patterned olive against flat
// pale khaki. Only per-object material copies are changed (the model's shared materials are the enemy's too).
// "-urbancamo" on the command line keeps the old dark grey look.
public static class SoldierUniform
{
    public static readonly bool Desert = !System.Environment.CommandLine.Contains("-urbancamo");
    static Texture2D d1001, d1002, h1001, h1002, w1001, w1002, f1001, f1002, hr1001, wr1001, fr1001, hr1002, wr1002, rolledN;

    /// <summary>'hero': the player's own (owner, Dec 2026) - three-colour desert camouflage on the cloth, coyote brown on
    /// the plate carrier, chest rig and pouches, desert-tan boots, black gloves (Resources/Uniform/hero_*.png, made by
    /// Tools/blender/hero_uniform_raster.py and Tools/hero_uniform.py). Only he wears it: the squad keeps the olive, so
    /// the hero stands out among his men and our side still reads apart from the enemy's flat pale khaki.</summary>
    public static void Dress(GameObject root, bool hero = false) => Dress(root, hero ? Hero : Olive);

    /// <summary>The uniforms a man can wear: the hero's three-colour desert with sand-tan gloves, the army's olive, the
    /// model's own urban grey. The player's is HeroRoster.Uniform, chosen before the stage; PlayerKind is what he has on.</summary>
    public const int Hero = 0, Olive = 1, Urban = 2, Woodland = 3, Forest = 4, Kinds = 5;
    /// <summary>The uniforms the hero is offered (owner, 8 Dec 2026, his seven pictures): the three-colour desert, the green
    /// four-colour woodland, the brown forest woodland. The olive and the urban grey stay for the squad and old saves.</summary>
    public static readonly int[] HeroKinds = { Hero, Woodland, Forest };
    /// <summary>ONE MAN, OUTFITS THAT CHANGE ON HIM (owner, Dec 2026). The man is the same in every one - his head, his
    /// body, his rig and its weights are never touched; an outfit is only which sheets his cloth and kit are drawn from:
    /// the camouflage (three-colour desert, four-colour woodland, the army's olive, urban grey) and, for the first two,
    /// the sleeves down or rolled above the elbow (the forearm bare: skin on the sleeve's own texels and the cloth's
    /// folds taken out of its normal map there). Nothing is added to or taken off the mesh, so no outfit can put cloth
    /// through an arm, a thigh or a gun that another does not.</summary>
    public static bool CanRoll(int kind) => kind == Hero || kind == Woodland || kind == Forest;
    public static bool PlayerRolled => HeroRoster.Sleeves == 1 && CanRoll(PlayerKind);
    static Texture2D oc1001, oc1002, uc1001, uc1002; static bool ownTried;
    static Texture2D cleanN1, cleanN2; static bool cleanTried; static Texture n1002;
    static Texture n1001;             // the cloth sheet's own normal map, kept for when the sleeves come down again
    public static int PlayerKind => Desert ? Mathf.Clamp(HeroRoster.Uniform, 0, Kinds - 1) : Urban;
    static Texture u1001, u1002;      // the model's own two, kept for the urban grey once something else has been put on

    /// <summary>Puts uniform 'kind' on every skinned mesh under root - also over another uniform already on it. The
    /// player's body and the copy of his arms seen in first person (ViewModel.BuildArms) both come through here with
    /// PlayerKind, so the sleeves and gloves in his hands are always the ones on his body.</summary>
    public static void Dress(GameObject root, int kind, bool rolled = false)
    {
        if (!root) return;
        if (!Desert) kind = Urban;
        if (!d1001) { d1001 = Resources.Load<Texture2D>("Uniform/desert_1001"); d1002 = Resources.Load<Texture2D>("Uniform/desert_1002"); }
        if (kind == Hero && !h1001) { h1001 = Resources.Load<Texture2D>("Uniform/hero_1001"); h1002 = Resources.Load<Texture2D>("Uniform/hero_1002"); }
        if (kind == Hero && !(h1001 && h1002)) kind = Olive;
        if (kind == Woodland && !w1001) { w1001 = Resources.Load<Texture2D>("Uniform/wood_1001"); w1002 = Resources.Load<Texture2D>("Uniform/wood_1002"); }
        if (kind == Woodland && !(w1001 && w1002)) kind = Olive;
        if (kind == Forest && !f1001) { f1001 = Resources.Load<Texture2D>("Uniform/forest_1001"); f1002 = Resources.Load<Texture2D>("Uniform/forest_1002"); }
        if (kind == Forest && !(f1001 && f1002)) kind = Woodland;
        rolled &= CanRoll(kind);
        if (rolled && !rolledN) { hr1001 = Resources.Load<Texture2D>("Uniform/hero_r_1001"); wr1001 = Resources.Load<Texture2D>("Uniform/wood_r_1001"); fr1001 = Resources.Load<Texture2D>("Uniform/forest_r_1001"); rolledN = Resources.Load<Texture2D>("Uniform/rolled_1001_normal"); hr1002 = Resources.Load<Texture2D>("Uniform/hero_r_1002"); wr1002 = Resources.Load<Texture2D>("Uniform/wood_r_1002"); }          // (the _r_1002 sheets: the sleeve's cuff at the wrist is his skin when the sleeves are rolled - Tools/hero_hands.py; lost in the merge of 9 Dec 2026, put back. The forest has none: its own 1002)
        if (rolled && !(hr1001 && wr1001 && fr1001 && rolledN)) rolled = false;
        if (kind == Olive && !(d1001 && d1002)) kind = Urban;
        bool hero = Collar(root);          // the player's own body (the hero's mesh): the kit is off it, so every outfit on it is drawn from sheets with the kit's marks cleaned out
        if (hero) SlimHands(root);          // (his hands a hand's size, not the padded glove's: once, on his body's mesh)
        if (hero && !ownTried) { ownTried = true; oc1001 = Resources.Load<Texture2D>("Uniform/desert_c_1001"); oc1002 = Resources.Load<Texture2D>("Uniform/desert_c_1002"); uc1001 = Resources.Load<Texture2D>("Uniform/urban_1001"); uc1002 = Resources.Load<Texture2D>("Uniform/urban_1002"); }
        foreach (var r in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            foreach (var m in r.materials)
            {
                if (!m.HasProperty("_BaseMap")) continue;
                var t = m.GetTexture("_BaseMap");
                if (!t) continue;
                int which = Sheet(t);
                if (which == 1 && t.name.StartsWith("Ch15_") && !u1001) u1001 = t;
                if (which == 2 && t.name.StartsWith("Ch15_") && !u1002) u1002 = t;
                Texture to = which == 1 ? (kind == Hero ? (rolled ? hr1001 : h1001) : kind == Woodland ? (rolled ? wr1001 : w1001) : kind == Forest ? (rolled ? fr1001 : f1001) : kind == Olive ? (hero && oc1001 ? oc1001 : d1001) : hero && uc1001 ? uc1001 : u1001) : which == 2 ? (kind == Hero ? (rolled && hr1002 ? hr1002 : h1002) : kind == Woodland ? (rolled && wr1002 ? wr1002 : w1002) : kind == Forest ? f1002 : kind == Olive ? (hero && oc1002 ? oc1002 : d1002) : hero && uc1002 ? uc1002 : u1002) : null;
                // the hero's two outfits have normal maps of their own: the print of the kit taken off him (the belt, the
                // harness, the arm bands, the spine unit) smoothed out, his throat and the collar's stand smooth (Tools/hero_uniform.py)
                bool own = kind == Hero || kind == Woodland || kind == Forest || hero;
                if (own && !cleanTried) { cleanTried = true; cleanN1 = Resources.Load<Texture2D>("Uniform/clean_1001_normal"); cleanN2 = Resources.Load<Texture2D>("Uniform/clean_1002_normal"); }
                if (which == 1 && m.HasProperty("_BumpMap"))
                {
                    var bn = m.GetTexture("_BumpMap"); if (bn && bn != rolledN && bn != cleanN1 && !n1001) n1001 = bn;
                    var want = rolled ? rolledN : own && cleanN1 ? cleanN1 : n1001; if (want && bn != want) m.SetTexture("_BumpMap", want);
                }
                if (which == 2 && m.HasProperty("_BumpMap"))
                {
                    var bn = m.GetTexture("_BumpMap"); if (bn && bn != cleanN2 && !n1002) n1002 = bn;
                    var want = own && cleanN2 ? cleanN2 : n1002; if (want && bn != want) m.SetTexture("_BumpMap", want);
                }
                if (to && to != t) m.SetTexture("_BaseMap", to);
                Matte(m);
            }
        HeroOutfit.Apply(root, kind, rolled);          // the hero's Meshy body: its own sheets for each uniform, and the carrier he chose
    }

    /// <summary>The hero's shirt collar (owner, Dec 2026: the uniform's own collar, turned down and open at the throat -
    /// the model's is a tube closed to the jaw). Its two leaves are a small mesh of their own (Assets/Editor/HeroCollar.cs),
    /// skinned by the body's own bones with the body's own bind poses and drawn from the body's cloth sheet: put beside
    /// the body's renderer once, it bends with him and wears what he wears. The body's mesh and rig are not touched.</summary>
    static Mesh collarMesh; static bool collarTried;
    static bool Collar(GameObject root)
    {
        SkinnedMeshRenderer body = null; bool has = false;
        foreach (var r in root.GetComponentsInChildren<SkinnedMeshRenderer>(true)) { if (r.name == "Collar") has = true; if (!body && r.sharedMesh && r.sharedMesh.name.StartsWith("PlayerBody")) body = r; }
        if (!body) return false;
        if (has || root.name == "FP Arms") return true;          // (the arms seen in first person are a copy of the body: no collar or shirt tail in front of the lens)
        if (!collarTried) { collarTried = true; collarMesh = Resources.Load<Mesh>("Uniform/PlayerCollar"); }
        if (!collarMesh || collarMesh.bindposes.Length != body.bones.Length) return true;
        Material cloth = null; foreach (var m in body.sharedMaterials) if (m && m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") && Sheet(m.GetTexture("_BaseMap")) == 1) { cloth = m; break; }
        if (!cloth) return true;
        var go = new GameObject("Collar"); go.layer = body.gameObject.layer; go.transform.SetParent(body.transform.parent, false);
        go.transform.SetLocalPositionAndRotation(body.transform.localPosition, body.transform.localRotation); go.transform.localScale = body.transform.localScale;
        var c = go.AddComponent<SkinnedMeshRenderer>(); c.sharedMesh = collarMesh; c.bones = body.bones; c.rootBone = body.rootBone; c.localBounds = body.localBounds;
        c.sharedMaterial = new Material(cloth) { name = cloth.name + " collar" }; if (c.sharedMaterial.HasProperty("_BumpScale")) c.sharedMaterial.SetFloat("_BumpScale", 0.3f);          // (a pressed collar: the trouser leg's folds, where its patch of the sheet lies, are not its own) c.shadowCastingMode = body.shadowCastingMode; c.receiveShadows = body.receiveShadows; c.updateWhenOffscreen = body.updateWhenOffscreen;
        if (collarMesh.subMeshCount > 1)
        {
            // the shirt's buttons: matt plastic, the colour of none of the prints
            var bm = new Material(cloth) { name = "Shirt button" }; bm.SetTexture("_BaseMap", null); if (bm.HasProperty("_BumpMap")) bm.SetTexture("_BumpMap", null);
            if (bm.HasProperty("_BaseColor")) bm.SetColor("_BaseColor", new Color(0.25f, 0.22f, 0.16f)); c.sharedMaterials = new[] { c.sharedMaterial, bm };
        }
        return true;
    }

    // HIS HANDS, NOT THE GLOVE'S (owner, 8 Dec 2026: "the hands flattened and swollen"). The model's hands are a padded
    // glove, one piece with the sleeve: measured on its texels' bind-pose positions, its cuff over the wrist is 8.5 x 7 cm
    // across (a man's wrist is about 6 x 4) and the palm 4 cm thick (about 3). Painted as skin (Tools/hero_hands.py) the
    // padding read as a swollen hand and forearm, in his hands in first person most of all. Here the hero's body mesh is
    // copied once and, in the hand's own frame (from its bind pose: along the hand to the middle finger's root, across the
    // palm from the little finger to the index, and through it), the wrist and cuff are drawn in to 0.68 of their thickness
    // and 0.80 of their width, the palm to 0.82 of its thickness, about the middle of each slice; the fingers (about 2 cm,
    // a finger's own) and the thumb as they are, every factor eased in and out along the hand so nothing steps. Only the
    // vertices' positions move: the bones, the weights, the UVs, the blend shapes and the normals are the mesh's own. The
    // first-person arms and the man on show are copies of this body, so they come with it.
    public static string SlimInfo = "";
    static readonly System.Collections.Generic.Dictionary<Mesh, Mesh> slimOf = new();
    static void SlimHands(GameObject root)
    {
        var an = root.GetComponentInChildren<Animator>(true); if (!an || !an.isHuman) return;
        foreach (var r in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            var mesh = r.sharedMesh;
            if (!mesh || !mesh.name.StartsWith("PlayerBody") || mesh.name.StartsWith(HeroOutfit.MeshName) || mesh.name.Contains("slim hands") || mesh.name.Contains("arms only")) continue;          // (not the Meshy hero: his hands are his own, a hand's size in a fingerless glove - slimmed they came out crushed)
            if (!slimOf.TryGetValue(mesh, out var sm)) { sm = MakeSlim(r, an); slimOf[mesh] = sm; }
            if (sm) r.sharedMesh = sm;
        }
    }

    static Mesh MakeSlim(SkinnedMeshRenderer r, Animator an)
    {
        var mesh = r.sharedMesh; var bones = r.bones; var bind = mesh.bindposes;
        if (!mesh.isReadable || bind.Length != bones.Length) { SlimInfo = "mesh not readable"; return null; }
        int Ix(HumanBodyBones b) { var t = an.GetBoneTransform(b); return t ? System.Array.IndexOf(bones, t) : -1; }
        var v = mesh.vertices; var bw = mesh.boneWeights; if (bw.Length != v.Length) return null;
        int moved = 0; float most = 0; var sb = new System.Text.StringBuilder(); var fingerMoved = new bool[v.Length];
        for (int h = 0; h < 2; h++)
        {
            bool L = h == 0;
            int hi = Ix(L ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand), mi = Ix(L ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
            int ii = Ix(L ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal), li = Ix(L ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal);
            int fi = Ix(L ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
            if (hi < 0 || mi < 0 || ii < 0 || li < 0 || fi < 0) continue;
            // the thumb's bones (their weight keeps a vertex where it is) and every bone of the hand
            var thumbB = new System.Collections.Generic.HashSet<int>(); var handB = new System.Collections.Generic.HashSet<int>();
            foreach (var b in L ? new[] { HumanBodyBones.LeftThumbProximal, HumanBodyBones.LeftThumbIntermediate, HumanBodyBones.LeftThumbDistal } : new[] { HumanBodyBones.RightThumbProximal, HumanBodyBones.RightThumbIntermediate, HumanBodyBones.RightThumbDistal })
            { int k = Ix(b); if (k >= 0) thumbB.Add(k); }
            for (int k = 0; k < bones.Length; k++) if (bones[k] && bones[k].IsChildOf(bones[hi])) handB.Add(k);
            var H = bind[hi];
            Vector3 InHand(int bi) => H.MultiplyPoint3x4(bind[bi].inverse.MultiplyPoint3x4(Vector3.zero));
            Vector3 pm = InHand(mi); float u = pm.magnitude / 0.095f; if (u < 1e-6f) continue;        // (the mesh's units: the wrist to the middle finger's root is about 9.5 cm)
            Vector3 Ax = pm.normalized, S = Vector3.ProjectOnPlane(InHand(ii) - InHand(li), Ax).normalized, Nn = Vector3.Cross(Ax, S);
            float W(BoneWeight w, System.Collections.Generic.HashSet<int> set) => (set.Contains(w.boneIndex0) ? w.weight0 : 0) + (set.Contains(w.boneIndex1) ? w.weight1 : 0) + (set.Contains(w.boneIndex2) ? w.weight2 : 0) + (set.Contains(w.boneIndex3) ? w.weight3 : 0);
            float Wf(BoneWeight w) => (w.boneIndex0 == fi ? w.weight0 : 0) + (w.boneIndex1 == fi ? w.weight1 : 0) + (w.boneIndex2 == fi ? w.weight2 : 0) + (w.boneIndex3 == fi ? w.weight3 : 0);
            // the vertices of this hand and its cuff: held by the hand or the forearm, from 8 cm behind the wrist out
            var idx = new System.Collections.Generic.List<int>(); var pa = new System.Collections.Generic.List<Vector3>();
            for (int k = 0; k < v.Length; k++)
            {
                float wh = W(bw[k], handB), wf = Wf(bw[k]); if (wh + wf < 0.5f) continue;
                var p = H.MultiplyPoint3x4(v[k]); float a = Vector3.Dot(p, Ax) / u;
                if (a < -0.080f || a > 0.25f || Vector3.ProjectOnPlane(p, Ax).magnitude / u > 0.12f) continue;
                idx.Add(k); pa.Add(new Vector3(a, Vector3.Dot(p, S) / u, Vector3.Dot(p, Nn) / u));
            }
            // the middle of each 5 mm slice (thumb left out: it hangs below the palm in the bind pose)
            const int Bins = 70; var sMin = new float[Bins]; var sMax = new float[Bins]; var nMin = new float[Bins]; var nMax = new float[Bins];
            for (int b = 0; b < Bins; b++) { sMin[b] = nMin[b] = 9f; sMax[b] = nMax[b] = -9f; }
            int Bin(float a) => Mathf.Clamp(Mathf.FloorToInt((a + 0.080f) / 0.005f), 0, Bins - 1);
            for (int q = 0; q < idx.Count; q++)
            {
                if (W(bw[idx[q]], thumbB) > 0.2f) continue; var c = pa[q]; int b = Bin(c.x);
                sMin[b] = Mathf.Min(sMin[b], c.y); sMax[b] = Mathf.Max(sMax[b], c.y); nMin[b] = Mathf.Min(nMin[b], c.z); nMax[b] = Mathf.Max(nMax[b], c.z);
            }
            float wristW0 = 0, wristT0 = 0, wristW1 = 0, wristT1 = 0; { int b = Bin(-0.02f); wristW0 = sMax[b] - sMin[b]; wristT0 = nMax[b] - nMin[b]; }
            for (int q = 0; q < idx.Count; q++)
            {
                var c = pa[q]; int b = Bin(c.x); if (sMax[b] < sMin[b]) continue;
                // the factors along the hand: 1 on the sleeve, the wrist's from 7 to 4 cm behind the joint, the palm's from 1 cm out,
                // back to 1 over the knuckles (8 to 10 cm out)
                float inW = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-0.070f, -0.040f, c.x)), toPalm = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-0.005f, 0.015f, c.x)), out1 = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.080f, 0.100f, c.x));
                float kn = Mathf.Lerp(1f, Mathf.Lerp(0.68f, 0.82f, toPalm), inW * (1 - out1)), ks = Mathf.Lerp(1f, Mathf.Lerp(0.80f, 0.95f, toPalm), inW * (1 - out1));
                float keep = Mathf.Clamp01(W(bw[idx[q]], thumbB) * 1.5f); kn = Mathf.Lerp(kn, 1f, keep); ks = Mathf.Lerp(ks, 1f, keep);
                float sc = (sMax[b] + sMin[b]) * 0.5f, nc = (nMax[b] + nMin[b]) * 0.5f;
                float s2 = sc + (c.y - sc) * ks, n2 = nc + (c.z - nc) * kn;
                if (Mathf.Abs(s2 - c.y) + Mathf.Abs(n2 - c.z) < 1e-5f) continue;
                var p = H.MultiplyPoint3x4(v[idx[q]]); var d = (S * (s2 - c.y) + Nn * (n2 - c.z)) * u;
                v[idx[q]] = H.inverse.MultiplyPoint3x4(p + d); moved++; most = Mathf.Max(most, (s2 - c.y) * (s2 - c.y) + (n2 - c.z) * (n2 - c.z));
                if (b == Bin(-0.02f)) { wristW1 = Mathf.Max(wristW1, Mathf.Abs(s2 - sc) * 2); wristT1 = Mathf.Max(wristT1, Mathf.Abs(n2 - nc) * 2); }
            }
            sb.Append($"{(L ? "left" : "right")}: wrist {wristW0 * 100:F1} x {wristT0 * 100:F1} cm -> {wristW1 * 100:F1} x {wristT1 * 100:F1}; ");
            moved += ShapeFingers(L, v, bw, bones, bind, H, u, Nn, Ix, sb, fingerMoved);
            moved += ShapeForearm(L, v, bw, H, u, S, InHand(fi), fi, handB, sb, fingerMoved);
            int ua = Ix(L ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
            if (ua >= 0) moved += ShapeUpperArm(L, v, bw, H, u, InHand(ua), InHand(fi), ua, sb, fingerMoved);
            moved += LayWristBand(L, mesh, v, H, u, S, Nn, Ax, sb, fingerMoved);
        }
        if (moved == 0) { SlimInfo = "no hand found"; return null; }
        var nr = mesh.normals; if (nr.Length == v.Length) { FingerNormals(mesh, v, nr, fingerMoved); }
        var m2 = Object.Instantiate(mesh); m2.name = mesh.name + " (slim hands)"; m2.vertices = v; if (nr.Length == v.Length) m2.normals = nr; m2.RecalculateBounds();
        SlimInfo = sb + $"{moved} vertices drawn in, at most {Mathf.Sqrt(most) * 100:F1} cm";
        return m2;
    }

    // HIS FINGERS (owner, 8 Dec 2026: the fingers in first person "plastic sausages"). The glove's fingers are round tubes
    // of one thickness to the end - measured on the mesh 21-23 mm across and as deep at the root, 18-20 mm still at the
    // tip, the little finger 38 mm at its root (the glove's seam). A man's are oval, deeper than wide no more, narrowing
    // to the tip with the joints standing a little proud and the back of the last joint flat over the nail. Each finger
    // here is followed along its own bones (root -> middle joint -> last joint -> tip, the tip as far past the last joint
    // as 0.85 of the joint before), cut in 12 slices, and each slice drawn about its own middle to the size of a grown
    // man's finger at that place (a 184 cm man: index root 20 x 18 mm, its tip 15 x 12), never made larger, the joints
    // left 5 % fuller than the bone between them, the back of the last joint flattened; eased in from the knuckle so the
    // palm (MakeSlim above) runs on into it. Normals of what moved are taken again from the moved surface.
    static readonly float[][] FingerMm =       // width, depth (mm) at the root, the middle joint, the last joint, near the tip
    {
        new[] { 22f, 19f, 21f, 17f, 19.5f, 14.5f, 18f, 12.5f },   // thumb: its first bone, the joint, the pad
        new[] { 20f, 18f, 19f, 17f, 16.5f, 14.5f, 15f, 12f },     // index
        new[] { 20.5f, 18.5f, 19.5f, 17.5f, 17f, 15f, 15.5f, 12.5f },
        new[] { 19f, 17f, 18f, 16.5f, 16f, 14f, 14.5f, 12f },     // ring
        new[] { 17f, 15.5f, 16f, 14.5f, 14f, 12.5f, 13f, 11f },   // little
    };
    public static string FingerInfo = "";
    static int ShapeFingers(bool L, Vector3[] v, BoneWeight[] bw, Transform[] bones, Matrix4x4[] bind, Matrix4x4 H, float u, Vector3 Nn,
        System.Func<HumanBodyBones, int> Ix, System.Text.StringBuilder sb, bool[] flag)
    {
        int first = (int)(L ? HumanBodyBones.LeftThumbProximal : HumanBodyBones.RightThumbProximal), moved = 0;
        var Hi = H.inverse; var line = new System.Text.StringBuilder();
        for (int f = 0; f < 5; f++)
        {
            int b0 = Ix((HumanBodyBones)(first + f * 3)), b1 = Ix((HumanBodyBones)(first + f * 3 + 1)), b2 = Ix((HumanBodyBones)(first + f * 3 + 2));
            if (b0 < 0 || b1 < 0 || b2 < 0) continue;
            Vector3 P(int bi) => H.MultiplyPoint3x4(bind[bi].inverse.MultiplyPoint3x4(Vector3.zero));
            var J = new Vector3[4]; J[0] = P(b0); J[1] = P(b1); J[2] = P(b2); J[3] = J[2] + (J[2] - J[1]) * 0.85f;
            float Wb(BoneWeight w) => (w.boneIndex0 == b0 || w.boneIndex0 == b1 || w.boneIndex0 == b2 ? w.weight0 : 0) + (w.boneIndex1 == b0 || w.boneIndex1 == b1 || w.boneIndex1 == b2 ? w.weight1 : 0)
                + (w.boneIndex2 == b0 || w.boneIndex2 == b1 || w.boneIndex2 == b2 ? w.weight2 : 0) + (w.boneIndex3 == b0 || w.boneIndex3 == b1 || w.boneIndex3 == b2 ? w.weight3 : 0);
            // each vertex of the finger: where along it (0 root .. 3 tip, past 3 on the cap), its slice's frame
            var ks = new System.Collections.Generic.List<int>(); var ts = new System.Collections.Generic.List<float>(); var rs = new System.Collections.Generic.List<Vector2>();
            var dirs = new Vector3[3]; var sides = new Vector3[3]; var ups = new Vector3[3];
            for (int s = 0; s < 3; s++)
            {
                dirs[s] = (J[s + 1] - J[s]).normalized; ups[s] = Vector3.ProjectOnPlane(Nn, dirs[s]).normalized;
                sides[s] = Vector3.Cross(dirs[s], ups[s]);
            }
            for (int k = 0; k < v.Length; k++)
            {
                if (Wb(bw[k]) < 0.5f) continue;
                var p = H.MultiplyPoint3x4(v[k]); float best = 1e9f, bt = 0; int bs = 0;
                for (int s = 0; s < 3; s++)
                {
                    float len = (J[s + 1] - J[s]).magnitude; float a = Vector3.Dot(p - J[s], dirs[s]);
                    float ac = s == 2 ? Mathf.Max(a, 0) : Mathf.Clamp(a, 0, len); if (s == 0) ac = Mathf.Min(a, len);
                    float d = (p - (J[s] + dirs[s] * ac)).sqrMagnitude; if (d < best) { best = d; bt = s + ac / len; bs = s; }
                }
                var r = p - (J[bs] + dirs[bs] * ((bt - bs) * (J[bs + 1] - J[bs]).magnitude));
                ks.Add(k); ts.Add(bt); rs.Add(new Vector2(Vector3.Dot(r, sides[bs]), Vector3.Dot(r, ups[bs])));
            }
            if (ks.Count < 20) continue;
            const int N = 12; var lo = new Vector2[N]; var hi = new Vector2[N];
            for (int b = 0; b < N; b++) { lo[b] = new Vector2(9, 9); hi[b] = new Vector2(-9, -9); }
            int Bn(float t) => Mathf.Clamp(Mathf.FloorToInt(t / 3f * N), 0, N - 1);
            for (int q = 0; q < ks.Count; q++) { int b = Bn(ts[q]); lo[b] = Vector2.Min(lo[b], rs[q]); hi[b] = Vector2.Max(hi[b], rs[q]); }
            float rootW = 0, rootD = 0, tipW = 0, tipD = 0;
            var mm = FingerMm[f];
            for (int q = 0; q < ks.Count; q++)
            {
                float t = ts[q]; int b = Bn(t); var size = (hi[b] - lo[b]) / u * 1000f; if (size.x < 5 || size.y < 5) continue;
                float tc = Mathf.Clamp(t, 0f, 2.95f); int seg = Mathf.Min((int)tc, 2); float e = tc - seg;
                float tw = Mathf.Lerp(mm[seg * 2], mm[seg * 2 + 2], e), td = Mathf.Lerp(mm[seg * 2 + 1], mm[seg * 2 + 3], e);
                float joint = Mathf.Max(0, 1 - Mathf.Abs(tc - 1f) * 3f) + Mathf.Max(0, 1 - Mathf.Abs(tc - 2f) * 3f);    // the two joints
                tw *= 1 + 0.05f * joint - 0.02f; td *= 1 + 0.05f * joint - 0.02f;
                float fw = Mathf.Clamp(tw / size.x, 0.62f, 1f), fd = Mathf.Clamp(td / size.y, 0.62f, 1f);
                if (f == 0) fw = fd = Mathf.Clamp((tw + td) / (size.x + size.y), 0.62f, 1f);      // (the thumb turned on its own axis: drawn in evenly, no flat back)
                float ease = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.05f, 0.45f, t)); fw = Mathf.Lerp(1, fw, ease); fd = Mathf.Lerp(1, fd, ease);
                var c = (hi[b] + lo[b]) * 0.5f; var r = rs[q]; var r2 = new Vector2(c.x + (r.x - c.x) * fw, c.y + (r.y - c.y) * fd);
                if (f > 0 && t > 2.3f && r2.y > c.y) r2.y = c.y + (r2.y - c.y) * Mathf.Lerp(1f, 0.82f, Mathf.InverseLerp(2.3f, 2.7f, t));      // the nail's flat back
                if ((r2 - r).sqrMagnitude < 1e-12f) continue;
                int seg2 = Mathf.Clamp((int)t, 0, 2); var d = (sides[seg2] * (r2.x - r.x) + ups[seg2] * (r2.y - r.y));
                v[ks[q]] = Hi.MultiplyPoint3x4(H.MultiplyPoint3x4(v[ks[q]]) + d); flag[ks[q]] = true; moved++;
                if (b == 1) { rootW = Mathf.Max(rootW, size.x * fw); rootD = Mathf.Max(rootD, size.y * fd); }
                if (b == 10) { tipW = Mathf.Max(tipW, size.x * fw); tipD = Mathf.Max(tipD, size.y * fd); }
            }
            int b1s = 1, b10 = 10;
            line.Append($"{"TIMRL"[f]} {(hi[b1s] - lo[b1s]).x / u * 1000:F0}x{(hi[b1s] - lo[b1s]).y / u * 1000:F0}->{rootW:F0}x{rootD:F0}, tip {(hi[b10] - lo[b10]).x / u * 1000:F0}x{(hi[b10] - lo[b10]).y / u * 1000:F0}->{tipW:F0}x{tipD:F0} mm; ");
        }
        sb.Append($"{(L ? "left" : "right")} fingers {line}");
        if (!L) FingerInfo = line.ToString();
        return moved;
    }

    // HIS FOREARMS (owner, 8 Dec 2026, his picture in the desert shirt, sleeves rolled: "a muscular, balanced build,
    // 184 cm / 85 kg, the forearm and upper arm brought out without bulk"). Measured on the mesh the forearm was round
    // under the elbow (85 x 85 mm) and pinched to about 60 mm by its middle - a tube and then a wrist. A fit man's is
    // wider than deep from the elbow down, fullest a fifth of the way along (the brachioradialis on the thumb's side,
    // the flexors under it), then tapers steadily to a flat wrist. Each 5 % slice of the forearm, elbow to wrist, is
    // drawn or eased about its own middle toward that profile (never more than 0.85..1.22 of itself), the thumb side's
    // muscle a little fuller in the upper third and the flexors under the palm side; nothing above the elbow's turn and
    // eased out before the wrist, where the hand's own pass (MakeSlim) takes over. Positions only.
    static readonly float[] ArmT = { 0f, 0.2f, 0.4f, 0.6f, 0.8f, 1f };
    static readonly float[] ArmWmm = { 96f, 100f, 90f, 78f, 66f, 62f }, ArmDmm = { 86f, 86f, 75f, 62f, 50f, 46f };      // (owner, 8 Dec 2026, beside his picture: the forearm read flat and thin - the depth under the elbow had been pressed from 87 to 75 mm; now as deep as it is, and fuller: a fit forearm 30 cm round under the elbow)
    public static string ForearmInfo = "", ForearmSlices = "";
    static int ShapeForearm(bool L, Vector3[] v, BoneWeight[] bw, Matrix4x4 H, float u, Vector3 S, Vector3 elbow, int fi,
        System.Collections.Generic.HashSet<int> handB, System.Text.StringBuilder sb, bool[] flag)
    {
        float len = elbow.magnitude; if (len < 0.05f * u) return 0;
        Vector3 ax = -elbow / len;                                  // elbow -> wrist (the wrist is the hand's origin)
        Vector3 sf = Vector3.ProjectOnPlane(S, ax).normalized;      // across: from the little finger's side to the thumb's
        Vector3 nf = Vector3.Cross(ax, sf);
        if (Vector3.Dot(nf, H.MultiplyVector(Vector3.up)) < 0) nf = -nf;      // the back of the forearm (palms down in the bind pose)
        var Hi = H.inverse;
        var ks = new System.Collections.Generic.List<int>(); var ts = new System.Collections.Generic.List<float>(); var rs = new System.Collections.Generic.List<Vector2>();
        for (int k = 0; k < v.Length; k++)
        {
            var w = bw[k]; float wf = (w.boneIndex0 == fi ? w.weight0 : 0) + (w.boneIndex1 == fi ? w.weight1 : 0) + (w.boneIndex2 == fi ? w.weight2 : 0) + (w.boneIndex3 == fi ? w.weight3 : 0);
            if (wf < 0.5f) continue;
            var p = H.MultiplyPoint3x4(v[k]) - elbow; float t = Vector3.Dot(p, ax) / len;
            if (t < -0.05f || t > 0.95f) continue;
            var r = Vector3.ProjectOnPlane(p, ax); if (r.magnitude > 0.09f * u) continue;
            ks.Add(k); ts.Add(t); rs.Add(new Vector2(Vector3.Dot(r, sf), Vector3.Dot(r, nf)));
        }
        if (ks.Count < 30) return 0;
        const int N = 20; var lo = new Vector2[N]; var hi = new Vector2[N]; var cnt = new int[N];
        for (int b = 0; b < N; b++) { lo[b] = new Vector2(9, 9); hi[b] = new Vector2(-9, -9); }
        int Bn(float t) => Mathf.Clamp(Mathf.FloorToInt((t + 0.05f) / 1.0f * N), 0, N - 1);
        for (int q = 0; q < ks.Count; q++) { int b = Bn(ts[q]); lo[b] = Vector2.Min(lo[b], rs[q]); hi[b] = Vector2.Max(hi[b], rs[q]); cnt[b]++; }
        // the slices' sizes smoothed along the arm (a coarse mesh: a slice may catch only one side of the arm)
        var size = new Vector2[N]; var mid = new Vector2[N];
        for (int b = 0; b < N; b++)
        {
            Vector2 acc = Vector2.zero, cm = Vector2.zero; float wsum = 0;
            for (int d = -1; d <= 1; d++) { int c = b + d; if (c < 0 || c >= N || cnt[c] < 4) continue; float ww = d == 0 ? 2f : 1f; acc += (hi[c] - lo[c]) * ww; cm += (hi[c] + lo[c]) * 0.5f * ww; wsum += ww; }
            size[b] = wsum > 0 ? acc / wsum : Vector2.zero; mid[b] = wsum > 0 ? cm / wsum : Vector2.zero;
        }
        float Prof(float[] arr, float t) { t = Mathf.Clamp01(t); int i = Mathf.Min((int)(t / 0.2f), 4); return Mathf.Lerp(arr[i], arr[i + 1], (t - ArmT[i]) / 0.2f); }
        int moved = 0; var line = new System.Text.StringBuilder();
        float[] at = { 0.2f, 0.5f, 0.8f }; var before = new Vector2[3]; var after = new Vector2[3];
        for (int q = 0; q < ks.Count; q++)
        {
            float t = ts[q]; int b = Bn(t); var sz = size[b] / u * 1000f; if (sz.x < 20 || sz.y < 20) continue;
            float fw = Mathf.Clamp(Prof(ArmWmm, t) / sz.x, 0.85f, 1.30f), fd = Mathf.Clamp(Prof(ArmDmm, t) / sz.y, 0.85f, 1.24f);          // (0.85 below: the mesh's own bump 40-45 % down, 82 mm deep between 79 and 77, is drawn down to the line)
            float ease = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-0.05f, 0.08f, t)) * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.84f, 0.98f, t)));          // (on to the wrist, 8 Dec 2026: eased out from 68 %, the last third stayed 48 x 39 mm, thinner than the cuff of the hand under it - a ring with an edge round his wrist)
            var c = mid[b]; var r = rs[q]; var rel = r - c;
            // the muscle bellies: the thumb side's (brachioradialis, over the top) and the flexors under the palm side
            float belly = Mathf.Exp(-Mathf.Pow((t - 0.22f) / 0.16f, 2));
            float ang = Mathf.Atan2(rel.y, rel.x);                  // 0 = thumb side, +90 = back, -90 = palm side
            float br = Mathf.Max(0, Mathf.Cos(ang - 0.6f)), fl = Mathf.Max(0, Mathf.Cos(ang + 1.9f));
            float kx = Mathf.Lerp(1, fw, ease) * (1 + 0.08f * belly * br * ease), ky = Mathf.Lerp(1, fd, ease) * (1 + 0.06f * belly * fl * ease);
            var r2 = c + new Vector2(rel.x * kx, rel.y * ky);
            if ((r2 - r).sqrMagnitude < 1e-12f) continue;
            v[ks[q]] = Hi.MultiplyPoint3x4(H.MultiplyPoint3x4(v[ks[q]]) + sf * (r2.x - r.x) + nf * (r2.y - r.y)); flag[ks[q]] = true; moved++;
            for (int j = 0; j < 3; j++) if (b == Bn(at[j])) { before[j] = sz; after[j] = new Vector2(sz.x * kx, sz.y * ky); }
        }
        for (int j = 0; j < 3; j++) line.Append($"{at[j] * 100:F0}%: {before[j].x:F0}x{before[j].y:F0}->{after[j].x:F0}x{after[j].y:F0} mm; ");
        if (!L) { var sl = new System.Text.StringBuilder(" slices"); for (int b = 0; b < N; b++) { var z = size[b] / u * 1000f; sl.Append($" {b * 5 - 5}:{z.x:F0}x{z.y:F0}({cnt[b]})"); } ForearmSlices = sl.ToString(); }
        sb.Append($"{(L ? "left" : "right")} forearm {line}");
        if (!L) ForearmInfo = $"{moved} points, " + line;
        return moved;
    }

    // HIS WRIST (owner, 8 Dec 2026, beside his picture with the sleeves rolled: a bare wrist; "yes, the wrist"). The wrist
    // is three pieces of the model that do not join: the forearm, open 1.5 cm behind the wrist; the hand, open 0.6 cm past
    // it; and between them a band 4 cm long (the glove's cuff) that overlaps both and stood out of both - a ring with an
    // edge round his wrist, wider than the arm above it and the hand below. Measured on the mesh (HeroDiag.WristShells).
    // The band is found as its own piece (its points joined by its triangles, where they meet in place) and laid, round
    // him at every angle, onto a line from the forearm's end to the hand's start: flush with them across the gap, its two
    // ends tucked 1 mm under the forearm and the hand so neither edge shows. Positions only (its normals are made again
    // from its moved surface with the fingers').
    public static string WristInfo = "";
    static int LayWristBand(bool L, Mesh mesh, Vector3[] v, Matrix4x4 H, float u, Vector3 S, Vector3 Nn, Vector3 Ax, System.Text.StringBuilder sb, bool[] flag)
    {
        // the points round the wrist, in the hand's frame (metres): along the hand, across the palm, through it
        var at = new System.Collections.Generic.Dictionary<int, Vector3>();
        for (int k = 0; k < v.Length; k++)
        {
            var p = H.MultiplyPoint3x4(v[k]) / u; var q = new Vector3(Vector3.Dot(p, Ax), Vector3.Dot(p, S), Vector3.Dot(p, Nn));
            if (q.x < -0.14f || q.x > 0.06f || new Vector2(q.y, q.z).magnitude > 0.09f) continue;
            at[k] = q;
        }
        if (at.Count < 50) return 0;
        // its pieces: joined by triangles, and where two points lie in one place (a seam of the layout)
        var par = new System.Collections.Generic.Dictionary<int, int>(); foreach (var k in at.Keys) par[k] = k;
        int Root(int a) { while (par[a] != a) { par[a] = par[par[a]]; a = par[a]; } return a; }
        void Join(int a, int b) { int ra = Root(a), rb = Root(b); if (ra != rb) par[ra] = rb; }
        var place = new System.Collections.Generic.Dictionary<Vector3Int, int>();
        foreach (var k in at.Keys) { var key = Vector3Int.RoundToInt(v[k] * 5000f); if (place.TryGetValue(key, out int o)) Join(k, o); else place[key] = k; }
        for (int sm = 0; sm < mesh.subMeshCount; sm++)
        {
            var tri = mesh.GetTriangles(sm);
            for (int t = 0; t < tri.Length; t += 3)
            {
                int a = tri[t], b = tri[t + 1], c = tri[t + 2];
                if (at.ContainsKey(a) && at.ContainsKey(b) && at.ContainsKey(c)) { Join(a, b); Join(b, c); }
            }
        }
        int Most(float a0, float a1)
        {
            var n = new System.Collections.Generic.Dictionary<int, int>();
            foreach (var kv in at) if (kv.Value.x >= a0 && kv.Value.x <= a1) { int r = Root(kv.Key); n.TryGetValue(r, out int c); n[r] = c + 1; }
            int best = -1, bn = 0; foreach (var kv in n) if (kv.Value > bn) { bn = kv.Value; best = kv.Key; }
            return best;
        }
        int band = Most(-0.012f, 0.002f), fore = Most(-0.06f, -0.04f), hand = Most(0.02f, 0.04f);
        if (band < 0 || fore < 0 || hand < 0 || band == fore || band == hand) { sb.Append($"{(L ? "left" : "right")} wrist: no band of its own; "); return 0; }
        // the forearm's end and the hand's start: their middles, and how far out they stand at each of 12 angles
        const int Ang = 12; const float F0 = -0.035f, F1 = -0.015f, H0 = 0.006f, H1 = 0.020f;
        Vector2 Mid(int piece, float a0, float a1) { Vector2 m = Vector2.zero; int n = 0; foreach (var kv in at) if (Root(kv.Key) == piece && kv.Value.x >= a0 && kv.Value.x <= a1) { m += new Vector2(kv.Value.y, kv.Value.z); n++; } return n > 0 ? m / n : Vector2.zero; }
        Vector2 cf = Mid(fore, F0, F1), ch = Mid(hand, H0, H1);
        float Angle(Vector2 d) { float g = Mathf.Atan2(d.y, d.x) / (2 * Mathf.PI) * Ang; return g < 0 ? g + Ang : g; }
        float[] Out(int piece, float a0, float a1, Vector2 c)
        {
            var r = new float[Ang]; for (int g = 0; g < Ang; g++) r[g] = -1;
            foreach (var kv in at) if (Root(kv.Key) == piece && kv.Value.x >= a0 && kv.Value.x <= a1) { var d = new Vector2(kv.Value.y, kv.Value.z) - c; int g = Mathf.RoundToInt(Angle(d)) % Ang; r[g] = Mathf.Max(r[g], d.magnitude); }
            for (int pass = 0; pass < Ang; pass++) for (int g = 0; g < Ang; g++) if (r[g] < 0) { float a = r[(g + 1) % Ang], b = r[(g + Ang - 1) % Ang]; if (a > 0 || b > 0) r[g] = a > 0 && b > 0 ? (a + b) / 2 : Mathf.Max(a, b); }
            return r;
        }
        // the line: from the forearm's end to the hand's start, each as it is (the hand's own start brought onto a line to
        // the hand further on was tried the same day: the palm is 88 mm across 3.5 cm past the wrist, and its start crumpled)
        const float HE = H0; Vector2 ch2 = ch;
        float[] rf = Out(fore, F0, F1, cf), rh = Out(hand, H0, H1, ch);
        float At(float[] r, float g) { int g0 = Mathf.FloorToInt(g) % Ang, g1 = (g0 + 1) % Ang; return Mathf.Lerp(r[g0], r[g1], g - Mathf.Floor(g)); }
        int moved = 0; float worst = 0, before = 0, after = 0;
        foreach (var (piece, upTo) in new[] { (band, 1f) })
        {
            var pts = new System.Collections.Generic.List<int>(); foreach (var kv in at) if (Root(kv.Key) == piece && kv.Value.x <= upTo) pts.Add(kv.Key);
            var rel = new Vector2[pts.Count]; var tt = new float[pts.Count]; var gg = new float[pts.Count];
            for (int q = 0; q < pts.Count; q++)
            {
                var p = at[pts[q]]; float t = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(F1, HE, p.x)); tt[q] = t;
                rel[q] = new Vector2(p.y, p.z) - Vector2.Lerp(cf, ch2, t); gg[q] = Angle(rel[q]);
            }
            for (int q = 0; q < pts.Count; q++)
            {
                var p = at[pts[q]]; float env = 0;          // its outer face here: the farthest of the piece's points near it (each has an inner face too)
                for (int o = 0; o < pts.Count; o++)
                {
                    if (Mathf.Abs(at[pts[o]].x - p.x) > 0.006f) continue;
                    float dg = Mathf.Abs(gg[o] - gg[q]); dg = Mathf.Min(dg, Ang - dg); if (dg > 0.75f) continue;
                    env = Mathf.Max(env, rel[o].magnitude);
                }
                if (env < 0.005f) continue;
                // the band 1 mm under the forearm's end and under the hand's start where it runs beneath them
                float tuck = piece != band ? 0f : 0.001f * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-0.017f, -0.012f, p.x))) + 0.001f * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.003f, 0.007f, p.x));
                float want = Mathf.Lerp(At(rf, gg[q]), At(rh, gg[q]), tt[q]) - tuck; if (want <= 0.005f) continue;
                float k = Mathf.Clamp(want / env, 0.6f, 1.3f);
                if (piece == hand) k = Mathf.Lerp(k, 1f, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.015f, HE, p.x)));
                var c = Vector2.Lerp(cf, ch2, tt[q]); var n2 = c + rel[q] * k; var cur = c + rel[q];
                var hp = H.MultiplyPoint3x4(v[pts[q]]);
                v[pts[q]] = H.inverse.MultiplyPoint3x4(hp + (S * (n2.x - cur.x) + Nn * (n2.y - cur.y)) * u); flag[pts[q]] = true; moved++;
                worst = Mathf.Max(worst, Mathf.Abs(k - 1)); if (piece == band && rel[q].magnitude >= env - 1e-5f) { before = Mathf.Max(before, env); after = Mathf.Max(after, env * k); }
            }
        }
        var bandN = 0; foreach (var k in at.Keys) if (Root(k) == band) bandN++;
        var rh0 = Out(hand, H0, H1, ch);
        float mf = 0, mh = 0, mh0 = 0; for (int g = 0; g < Ang; g++) { mf = Mathf.Max(mf, rf[g]); mh = Mathf.Max(mh, rh[g]); mh0 = Mathf.Max(mh0, rh0[g]); }
        string line = $"band {bandN} points laid ({moved} moved, at most {worst * 100:F0} %); widest {before * 2000:F0} -> {after * 2000:F0} mm across; forearm's end {mf * 2000:F0}, hand's start {mh0 * 2000:F0}";
        sb.Append($"{(L ? "left" : "right")} wrist {line}; "); if (!L) WristInfo = line;
        return moved;
    }

    // HIS UPPER ARMS (owner, 8 Dec 2026, beside his picture in the desert shirt: "fill the biceps and triceps - taut and
    // balanced, strength and agility at 184 cm / 85 kg, no bulk"). A fit man's upper arm is about 36 cm round in a shirt:
    // deeper front to back (the biceps in front, the triceps behind) than it is high, fullest a little past the middle
    // (the biceps' belly at 60 % of the way to the elbow, the triceps' long head higher, at 40 %), narrowing to the
    // elbow. Each 5 % slice from the shoulder to the elbow is filled about its own middle toward that profile - never
    // less than it was, never more than 1.24 of itself front to back (1.15 up and down) - and eased out toward the shoulder's turn and the elbow's,
    // where the joints bend. Positions only: no weight, UV or bone is touched.
    static readonly float[] UpT = { 0f, 0.25f, 0.5f, 0.75f, 1f };
    static readonly float[] UpDmm = { 112f, 118f, 120f, 110f, 96f }, UpHmm = { 110f, 106f, 102f, 96f, 88f };
    public static string UpperArmInfo = "";
    static int ShapeUpperArm(bool L, Vector3[] v, BoneWeight[] bw, Matrix4x4 H, float u, Vector3 shoulder, Vector3 elbow, int ua, System.Text.StringBuilder sb, bool[] flag)
    {
        var axv = elbow - shoulder; float len = axv.magnitude; if (len < 0.10f * u) return 0;
        Vector3 ax = axv / len;
        Vector3 fw = Vector3.ProjectOnPlane(H.MultiplyVector(Vector3.forward), ax).normalized;      // his front (the biceps' side)
        Vector3 upv = Vector3.Cross(fw, ax); if (Vector3.Dot(upv, H.MultiplyVector(Vector3.up)) < 0) upv = -upv;
        var Hi = H.inverse;
        var ks = new System.Collections.Generic.List<int>(); var ts = new System.Collections.Generic.List<float>(); var rs = new System.Collections.Generic.List<Vector2>();
        for (int k = 0; k < v.Length; k++)
        {
            var w = bw[k]; float wu = (w.boneIndex0 == ua ? w.weight0 : 0) + (w.boneIndex1 == ua ? w.weight1 : 0) + (w.boneIndex2 == ua ? w.weight2 : 0) + (w.boneIndex3 == ua ? w.weight3 : 0);
            if (wu < 0.5f) continue;
            var p = H.MultiplyPoint3x4(v[k]) - shoulder; float t = Vector3.Dot(p, ax) / len;
            if (t < 0.05f || t > 0.95f) continue;
            var r = Vector3.ProjectOnPlane(p, ax); if (r.magnitude > 0.10f * u) continue;
            ks.Add(k); ts.Add(t); rs.Add(new Vector2(Vector3.Dot(r, fw), Vector3.Dot(r, upv)));
        }
        if (ks.Count < 30) { sb.Append($"{(L ? "left" : "right")} upper arm: {ks.Count} points only; "); return 0; }
        const int N = 20; var lo = new Vector2[N]; var hi = new Vector2[N]; var cnt = new int[N];
        for (int b = 0; b < N; b++) { lo[b] = new Vector2(9, 9); hi[b] = new Vector2(-9, -9); }
        int Bn(float t) => Mathf.Clamp(Mathf.FloorToInt(t * N), 0, N - 1);
        for (int q = 0; q < ks.Count; q++) { int b = Bn(ts[q]); lo[b] = Vector2.Min(lo[b], rs[q]); hi[b] = Vector2.Max(hi[b], rs[q]); cnt[b]++; }
        var size = new Vector2[N]; var mid = new Vector2[N];
        for (int b = 0; b < N; b++)
        {
            Vector2 acc = Vector2.zero, cm = Vector2.zero; float wsum = 0;
            for (int d = -1; d <= 1; d++) { int c = b + d; if (c < 0 || c >= N || cnt[c] < 4) continue; float ww = d == 0 ? 2f : 1f; acc += (hi[c] - lo[c]) * ww; cm += (hi[c] + lo[c]) * 0.5f * ww; wsum += ww; }
            size[b] = wsum > 0 ? acc / wsum : Vector2.zero; mid[b] = wsum > 0 ? cm / wsum : Vector2.zero;
        }
        float Prof(float[] arr, float t) { t = Mathf.Clamp01(t); int i = Mathf.Min((int)(t / 0.25f), 3); return Mathf.Lerp(arr[i], arr[i + 1], (t - UpT[i]) / 0.25f); }
        int moved = 0; var line = new System.Text.StringBuilder();
        float[] at = { 0.3f, 0.5f, 0.7f }; var before = new Vector2[3]; var after = new Vector2[3];
        for (int q = 0; q < ks.Count; q++)
        {
            float t = ts[q]; int b = Bn(t); var sz = size[b] / u * 1000f; if (sz.x < 30 || sz.y < 30) continue;
            float fd = Mathf.Clamp(Prof(UpDmm, t) / sz.x, 1f, 1.24f), fh = Mathf.Clamp(Prof(UpHmm, t) / sz.y, 1f, 1.15f);      // (front to back up to 1.24: at 1.15 the arm stopped 18 mm short of the profile toward the elbow, 8 Dec 2026)
            float ease = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.08f, 0.25f, t)) * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.78f, 0.93f, t)));
            var c = mid[b]; var r = rs[q]; var rel = r - c;
            float ang = Mathf.Atan2(rel.y, rel.x);                   // 0 = his front, 180 = his back
            float bic = Mathf.Max(0, Mathf.Cos(ang)) * Mathf.Exp(-Mathf.Pow((t - 0.60f) / 0.18f, 2));
            float tri = Mathf.Max(0, -Mathf.Cos(ang)) * Mathf.Exp(-Mathf.Pow((t - 0.40f) / 0.20f, 2));
            float kx = Mathf.Lerp(1, fd, ease) * (1 + 0.07f * (bic + tri) * ease), ky = Mathf.Lerp(1, fh, ease);
            var r2 = c + new Vector2(rel.x * kx, rel.y * ky);
            if ((r2 - r).sqrMagnitude < 1e-12f) continue;
            v[ks[q]] = Hi.MultiplyPoint3x4(H.MultiplyPoint3x4(v[ks[q]]) + fw * (r2.x - r.x) + upv * (r2.y - r.y)); flag[ks[q]] = true; moved++;
            for (int j = 0; j < 3; j++) if (b == Bn(at[j])) { before[j] = sz; after[j] = new Vector2(sz.x * kx, sz.y * ky); }
        }
        for (int j = 0; j < 3; j++) line.Append($"{at[j] * 100:F0}%: {before[j].x:F0}x{before[j].y:F0}->{after[j].x:F0}x{after[j].y:F0} mm; ");
        sb.Append($"{(L ? "left" : "right")} upper arm {line}");
        if (!L) UpperArmInfo = $"{moved} points, " + line;
        return moved;
    }

    /// <summary>The normals of the moved finger vertices, from the moved surface (faces summed by area round each point,
    /// the points that share a place welded so the UV seams do not show).</summary>
    static void FingerNormals(Mesh mesh, Vector3[] v, Vector3[] nr, bool[] flag)
    {
        var key = new System.Collections.Generic.Dictionary<Vector3Int, Vector3>();
        Vector3Int K(Vector3 p) => new Vector3Int(Mathf.RoundToInt(p.x * 20000f), Mathf.RoundToInt(p.y * 20000f), Mathf.RoundToInt(p.z * 20000f));
        for (int sm = 0; sm < mesh.subMeshCount; sm++)
        {
            if (mesh.GetTopology(sm) != MeshTopology.Triangles) continue;
            var tri = mesh.GetTriangles(sm);
            for (int i = 0; i < tri.Length; i += 3)
            {
                int a = tri[i], b = tri[i + 1], c = tri[i + 2]; if (!flag[a] && !flag[b] && !flag[c]) continue;
                var fn = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
                foreach (int x in new[] { a, b, c }) { var kk = K(v[x]); key[kk] = (key.TryGetValue(kk, out var s) ? s : Vector3.zero) + fn; }
            }
        }
        float agree = 0;      // (which way round the triangles wind: against the mesh's own normals)
        for (int k = 0; k < v.Length; k++) if (flag[k] && key.TryGetValue(K(v[k]), out var n)) agree += Vector3.Dot(n.normalized, nr[k]);
        float sg = agree < 0 ? -1f : 1f;
        for (int k = 0; k < v.Length; k++)
            if (flag[k] && key.TryGetValue(K(v[k]), out var n) && n.sqrMagnitude > 1e-20f) nr[k] = n.normalized * sg;
    }

    /// <summary>The player's choice put on him, body and first-person arms - when the mission starts from the menu
    /// (he is in the scene before the choice is made) and when a save is loaded.</summary>
    public static void DressPlayer()
    {
        var pc = Object.FindFirstObjectByType<PlayerController>(); if (!pc) return;
        var an = pc.GetComponentInChildren<Animator>(); if (an) { Dress(an.gameObject, PlayerKind, PlayerRolled); CharacterHeads.Wear(an.gameObject, CharacterRoster.Current.head); }          // (his own head: the hero he chose - CharacterHeads)
        var wc = pc.GetComponent<WeaponController>(); if (wc && wc.View) wc.View.Redress();
        // the commandos in what he wears, always (owner, 10 Dec 2026): a uniform changed or a save loaded with them in the stage
        foreach (var m in SquadManager.Mates) if (m && CharacterHeads.Body(m.gameObject)) { var ma = m.GetComponentInChildren<Animator>(); if (ma) Dress(ma.gameObject, PlayerKind, PlayerRolled); }
    }

    // which of the soldier's two texture sheets this is (1 cloth, 2 kit, gloves and boots), whatever uniform is on it; 0 neither
    static int Sheet(Texture t)
    {
        var n = t.name; bool ours = n.StartsWith("Ch15_") || n.StartsWith("desert_") || n.StartsWith("hero_") || n.StartsWith("wood_") || n.StartsWith("forest_") || n.StartsWith("urban_");
        return !ours ? 0 : n.Contains("1001") ? 1 : n.Contains("1002") ? 2 : 0;
    }

    /// <summary>What is on him now, for the tests: the names of his two sheets.</summary>
    public static string Worn(GameObject root)
    {
        var s = new System.Collections.Generic.SortedSet<string>();
        if (root) foreach (var r in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            foreach (var m in r.sharedMaterials)
            {
                if (!m || !m.HasProperty("_BaseMap")) continue; var t = m.GetTexture("_BaseMap");
                // the hero's body wears HeroOutfit's own sheets (body_desert_rolled ...), which Sheet() does not know: without
                // this a test comparing two hero bodies compared "" with "" and passed whatever they wore
                if (t && (Sheet(t) > 0 || (r.sharedMesh && r.sharedMesh.name.StartsWith(HeroOutfit.MeshName) && t.name.StartsWith("body_")))) s.Add(t.name);
            }
        return string.Join("+", s);
    }

    /// <summary>Cloth reads as cloth (Dec 2026): the soldier model's two body materials came in at smoothness 0.45 with
    /// no gloss map - a wet, plastic sheen over the whole uniform and kit in the sun. Cotton ripstop and nylon webbing
    /// sit near 0.2; the normal map keeps the weave. The scanned face (PlayerBody) gets a skin's soft sheen instead of
    /// chalk: 0.12 -> 0.26. Used for our side here and for the enemy (EnemyAI).</summary>
    public static void Matte(Material m)
    {
        if (!m || !m.HasProperty("_Smoothness")) return;
        if (m.name.StartsWith("Ch15_body") && m.GetFloat("_Smoothness") > 0.3f) m.SetFloat("_Smoothness", 0.2f);
        else if (m.name.StartsWith("PlayerBody") && m.GetFloat("_Smoothness") < 0.2f) m.SetFloat("_Smoothness", 0.26f);
    }
}
