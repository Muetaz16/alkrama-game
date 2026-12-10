// The hero's Meshy moves for the enemies (owner, Dec 2026: "the hit reactions, the deaths, the wounded walk from
// meshy_hero/clips"). The clips are the humanoid .anim files MeshyClips.cs made from the owner's FBXs (muscle curves,
// so they play on the soldier's skeleton every enemy wears). Added to the enemy's controller (Enemy.controller):
//   base layer - the deaths: Dead, dying_backwards, Fall_Dead_from_Abdominal_Injury, BeHit_FlyUp_inplace (a blast)
//               beside the six it had; EnemyAI chooses by where the round came from and struck (EnemyRagdoll takes the
//               body a moment into the fall, so only the clip's first half second shows)
//   "Flinch"  - over the spine and head only (his arms keep the rifle's hold): Hit_Reaction, Face_Punch_Reaction(_2);
//               EnemyAI fades its weight in on the hit and out over ~0.7 s
//   "Hurt"    - over the legs and spine: Injured_Walk, looped, at "HurtSpeed"; EnemyAI brings it in when he walks
//               forward wounded (below 35 % of his health)
// Run again it changes nothing (each state and layer is put back as it was). SoldierSetup.BuildEnemyController calls it.
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod EnemyMoves.Run
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

public static class EnemyMoves
{
    const string Controller = "Assets/Benghazi/Characters/Soldier/Enemy.controller";
    const string Mask = "Assets/Benghazi/Characters/Soldier/";
    public static readonly string[] Deaths = { "Dead", "dying_backwards", "Fall_Dead_from_Abdominal_Injury", "BeHit_FlyUp_inplace" };
    public static readonly string[] Flinches = { "Hit_Reaction", "Face_Punch_Reaction", "Face_Punch_Reaction_2" };
    const string Limp = "Injured_Walk";

    public static void Run()
    {
        var ac = AssetDatabase.LoadAssetAtPath<AnimatorController>(Controller);
        if (!ac) { Debug.LogError("[enemy moves] no " + Controller); return; }
        Add(ac);
        AssetDatabase.SaveAssets();
    }

    static AnimationClip Clip(string n)
    {
        var c = AssetDatabase.LoadAssetAtPath<AnimationClip>($"{MeshyClips.Out}/{n}.anim");
        if (!c) Debug.LogError("[enemy moves] missing clip " + n);
        return c;
    }

    static AvatarMask MakeMask(string name, params AvatarMaskBodyPart[] on)
    {
        string path = Mask + name + ".mask";
        var m = AssetDatabase.LoadAssetAtPath<AvatarMask>(path);
        if (!m) { m = new AvatarMask(); AssetDatabase.CreateAsset(m, path); }
        for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++) m.SetHumanoidBodyPartActive((AvatarMaskBodyPart)i, on.Contains((AvatarMaskBodyPart)i));
        m.transformCount = 0;
        EditorUtility.SetDirty(m);
        return m;
    }

    /// <summary>A walk's pace read off its feet (for an in-place clip): the planted foot goes back under the hips at the
    /// speed he walks. Sampled on the soldier's model.</summary>
    public static float Pace(string n)
    {
        var clip = Clip(n); if (!clip) return 0;
        var model = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(EnemyBodies.SoldierFbx));
        var a = model.GetComponent<Animator>(); float pace = 0;
        try
        {
            var hips = a.GetBoneTransform(HumanBodyBones.Hips); var fl = a.GetBoneTransform(HumanBodyBones.LeftFoot); var fr = a.GetBoneTransform(HumanBodyBones.RightFoot);
            var b = new Bounds(model.transform.position, Vector3.zero); foreach (var r in model.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
            float scale = b.size.y > 0.1f ? 1.8f / b.size.y : 1f;
            const float dt = 1f / 60f; var speeds = new System.Collections.Generic.List<float>();
            float? lastL = null, lastR = null; float strideMin = 1e9f, strideMax = -1e9f;
            for (float t = 0; t < clip.length; t += dt)
            {
                clip.SampleAnimation(model, t);
                var h = hips.position; var fwd = Vector3.ProjectOnPlane(hips.forward, Vector3.up).normalized; if (fwd.sqrMagnitude < 0.1f) fwd = Vector3.forward;
                float zl = Vector3.Dot(fl.position - h, fwd) * scale, zr = Vector3.Dot(fr.position - h, fwd) * scale;
                bool leftDown = fl.position.y < fr.position.y;
                if (lastL.HasValue) { float v = -((leftDown ? zl - lastL.Value : zr - lastR.Value) / dt); if (v > 0) speeds.Add(v); }
                lastL = zl; lastR = zr; strideMin = Mathf.Min(strideMin, zl); strideMax = Mathf.Max(strideMax, zl);
            }
            speeds.Sort(); pace = speeds.Count > 0 ? speeds[speeds.Count / 2] : 0;
            Debug.Log($"[enemy moves] {n}: pace off its feet {pace:F2} m/s (planted foot under the hips), the left foot swings {strideMin:F2}..{strideMax:F2} m");
        }
        finally { Object.DestroyImmediate(model); }
        return pace;
    }

    public static void Add(AnimatorController ac)
    {
        if (!ac.parameters.Any(p => p.name == "HurtSpeed"))
            ac.AddParameter(new AnimatorControllerParameter { name = "HurtSpeed", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
        // the deaths, on the base layer beside the old six
        var sm = ac.layers[0].stateMachine;
        foreach (var n in Deaths)
        {
            var clip = Clip(n); if (!clip) continue;
            var st = sm.states.Select(s => s.state).FirstOrDefault(s => s.name == n) ?? sm.AddState(n, new Vector3(650, 60 * System.Array.IndexOf(Deaths, n) + 300, 0));
            st.motion = clip; st.writeDefaultValues = true;
        }
        // the layers, made again from nothing each time
        var layers = ac.layers.Where(l => l.name != "Flinch" && l.name != "Hurt").ToList();
        ac.layers = layers.ToArray();
        var flinchMask = MakeMask("EnemyFlinch", AvatarMaskBodyPart.Body, AvatarMaskBodyPart.Head);
        var hurtMask = MakeMask("EnemyHurt", AvatarMaskBodyPart.Body, AvatarMaskBodyPart.LeftLeg, AvatarMaskBodyPart.RightLeg, AvatarMaskBodyPart.LeftFootIK, AvatarMaskBodyPart.RightFootIK);

        var fsm = new AnimatorStateMachine { name = "Flinch", hideFlags = HideFlags.HideInHierarchy };
        AssetDatabase.AddObjectToAsset(fsm, ac);
        var none = fsm.AddState("None", new Vector3(300, 0, 0)); fsm.defaultState = none; none.writeDefaultValues = false;
        foreach (var n in Flinches)
        {
            var clip = Clip(n); if (!clip) continue;
            var st = fsm.AddState(n, new Vector3(300, 80 + 70 * System.Array.IndexOf(Flinches, n), 0)); st.motion = clip; st.writeDefaultValues = false;
            var back = st.AddTransition(none); back.hasExitTime = true; back.exitTime = 0.95f; back.duration = 0.1f;
        }
        ac.AddLayer(new AnimatorControllerLayer { name = "Flinch", stateMachine = fsm, avatarMask = flinchMask, blendingMode = AnimatorLayerBlendingMode.Override, defaultWeight = 0f });

        var hsm = new AnimatorStateMachine { name = "Hurt", hideFlags = HideFlags.HideInHierarchy };
        AssetDatabase.AddObjectToAsset(hsm, ac);
        var limpClip = Clip(Limp);
        var limp = hsm.AddState(Limp, new Vector3(300, 0, 0)); limp.motion = limpClip; limp.speedParameterActive = true; limp.speedParameter = "HurtSpeed"; limp.writeDefaultValues = false;
        hsm.defaultState = limp;
        ac.AddLayer(new AnimatorControllerLayer { name = "Hurt", stateMachine = hsm, avatarMask = hurtMask, blendingMode = AnimatorLayerBlendingMode.Override, defaultWeight = 0f, iKPass = false });

        EditorUtility.SetDirty(ac);
        // what the clips are like (the limp's pace sets EnemyAI.InjuredS)
        foreach (var n in Deaths.Concat(Flinches).Append(Limp))
        {
            var c = Clip(n); if (!c) continue;
            Debug.Log($"[enemy moves] {n}: {c.length:F2} s, loops {c.isLooping}, average speed {c.averageSpeed.magnitude:F2} m/s ({c.averageSpeed}), humanoid {c.humanMotion}");
        }
        Pace(Limp); Pace("Walking"); Pace("Walk_Forward_While_Shooting");
        Debug.Log($"[enemy moves] {ac.name}: layers {string.Join(", ", ac.layers.Select(l => l.name))}; base states {ac.layers[0].stateMachine.states.Length}");
    }
}
