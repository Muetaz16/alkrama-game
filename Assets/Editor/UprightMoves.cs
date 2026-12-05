// The player stands, walks and runs like a soldier on his feet, not in the crouch of the combat pack: the upright
// Mixamo rifle clips (Rifle Idle, and the Basic Shooter Pack's walks, runs and strafes, owner's account, Dec 2026)
// in Characters/Soldier/Animations/Upright are imported the way the other clips are and put into the player's
// Locomotion tree in place of the combat pack's idle, walks and runs. The sprints stay (the owner likes the rifle
// up in one hand at a sprint), and so do crouching, lying down, the turns and everything the enemies use.
//   Unity -batchmode -executeMethod UprightMoves.Run
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

public static class UprightMoves
{
    const string Dir = "Assets/Benghazi/Characters/Soldier";
    const string Up = Dir + "/Animations/Upright";
    const string Controller = Dir + "/Soldier.controller";

    public static void Run()
    {
        var avatar = AssetDatabase.LoadAllAssetsAtPath(Dir + "/Soldier.fbx").OfType<Avatar>().First();
        foreach (var path in Directory.GetFiles(Up, "*.fbx"))
        {
            var p = path.Replace('\\', '/'); var name = Path.GetFileNameWithoutExtension(p);
            var mi = (ModelImporter)AssetImporter.GetAtPath(p);
            mi.animationType = ModelImporterAnimationType.Human;
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel; mi.sourceAvatar = null; // bones are mixamorig7:, so each clip gets its own humanoid avatar and retargets
            mi.importAnimation = true; mi.materialImportMode = ModelImporterMaterialImportMode.None;
            var clips = mi.defaultClipAnimations;
            foreach (var c in clips)
            {
                // as SoldierSetup.ImportClips: looping, facing kept, the travel left to the code (not in the pose)
                c.name = name; c.loopTime = true; c.loopPose = true;
                c.lockRootRotation = true; c.keepOriginalOrientation = true;
                c.lockRootHeightY = true; c.keepOriginalPositionY = true;
                c.lockRootPositionXZ = false; c.keepOriginalPositionXZ = false;
            }
            mi.clipAnimations = clips; mi.SaveAndReimport();
        }
        AnimationClip C(string n) => AssetDatabase.LoadAllAssetsAtPath($"{Up}/{n}.fbx").OfType<AnimationClip>().First(c => !c.name.StartsWith("__preview__"));

        // the two run strafes come unnamed: which way each goes is in its own travel
        var sa = C("up run strafe a"); var sb = C("up run strafe b");
        Debug.Log($"[upright] strafe a travels {sa.averageSpeed:F2}, strafe b {sb.averageSpeed:F2}");
        var runLeft = sa.averageSpeed.x < sb.averageSpeed.x ? sa : sb; var runRight = runLeft == sa ? sb : sa;
        foreach (var n in new[] { "up idle", "up walk forward", "up walk backward", "up walk left", "up walk right", "up run forward", "up run backward" })
            Debug.Log($"[upright] {n}: {C(n).length:F2} s, travels {C(n).averageSpeed:F2} m/s");

        var ac = AssetDatabase.LoadAssetAtPath<AnimatorController>(Controller);
        var loco = ac.layers[0].stateMachine.states.Select(s => s.state).First(s => s.name == "Locomotion");
        var turn = (BlendTree)loco.motion;
        var move = turn.children.Select(c => c.motion).OfType<BlendTree>().First(t => t.name == "Move");
        var sprints = move.children.Where(c => c.motion && c.motion.name.StartsWith("sprint")).ToArray();
        var kids = new System.Collections.Generic.List<ChildMotion>();
        // Each clip sits in the blend at the speed its planted foot really travels back under him (measured in the game,
        // AutoTest -gaitonly "clip pace", Dec 2026), not at the speed the game asks for: the tree then mixes the
        // strides to whatever he is doing, so the boots stay planted instead of skating. (Laid out at 1.92 / 4.8 /
        // 7.2 m/s the feet covered only 1.31 / 3.46 / 5.92.) The upright clips play brisker than Mixamo recorded them
        // - a fighter's pace - and the sprint a little faster to reach his top speed.
        void Add(Motion m, Vector2 at, float k) => kids.Add(new ChildMotion { motion = m, position = at, timeScale = k, directBlendParameter = "VelX" });
        Add(C("up idle"), Vector2.zero, 1f);
        // The walk (owner, Dec 2026: the upright stroll "does not look like he is fighting"): the combat pack's tactical
        // walk - rifle up at the shoulder, knees soft, heel-to-toe - in all eight directions, laid out at the walking
        // pace the game asks for (1.92 m/s) so nothing of the run is mixed in. Its planted foot covers 1.72-1.82 m/s
        // there, which PlayerController.Gait already plays it up to.
        AnimationClip W(string n) => AssetDatabase.LoadAllAssetsAtPath($"{Dir}/Animations/{n}.fbx").OfType<AnimationClip>().First(c => !c.name.StartsWith("__preview__"));
        const float wk = 1.92f, wd = wk * 0.7071f;
        Add(W("walk forward"), new Vector2(0, wk), 1f); Add(W("walk backward"), new Vector2(0, -wk), 1f);
        Add(W("walk left"), new Vector2(-wk, 0), 1f); Add(W("walk right"), new Vector2(wk, 0), 1f);
        Add(W("walk forward left"), new Vector2(-wd, wd), 1f); Add(W("walk forward right"), new Vector2(wd, wd), 1f);
        Add(W("walk backward left"), new Vector2(-wd, -wd), 1f); Add(W("walk backward right"), new Vector2(wd, -wd), 1f);
        Add(C("up run forward"), new Vector2(0, 3.46f), 1.45f); Add(C("up run backward"), new Vector2(0, -2.57f), 1.45f);
        Add(runLeft, new Vector2(-2.83f, 0), 1.45f); Add(runRight, new Vector2(3.2f, 0), 1.45f);
        const float sprintK = 7.2f / 5.92f;
        foreach (var c in sprints) Add(c.motion, c.position, sprintK);
        move.children = kids.ToArray();
        EditorUtility.SetDirty(move); EditorUtility.SetDirty(ac); AssetDatabase.SaveAssets();
        Debug.Log($"[upright] player Locomotion: {string.Join(", ", move.children.Select(c => $"{c.motion.name} {c.position} x{c.timeScale:F2}"))}");
    }
}
