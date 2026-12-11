using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

// "-neckprobe [-necktag T]": the heads-collar-hands-sling brief (owner, 11 Dec 2026), macro pictures of the man on show.
//   for each of the four heroes, in the uniform each was given and in the three uniforms for the sling:
//   the neck and collar front / three-quarter / side / nape, the hands on the gun, the sling over the shoulder, the whole man;
//   the renderers on the neck told apart (Collar off, Head off) for Ahmed; numbers: the head worn, HeadOff, the skirt.
// Writes ../unity_shots_urp/neck_T.log and neck_T_*.png.
public class NeckProbe : MonoBehaviour
{
    static bool on;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-neckprobe")) return;
        on = true; var go = new GameObject("NeckProbe"); DontDestroyOnLoad(go); go.AddComponent<NeckProbe>();
    }

    StreamWriter log; string dir, tg = "a"; int errors, warnings, fails;
    void L(string s) { log.WriteLine($"{Time.realtimeSinceStartup:F1}  {s}"); log.Flush(); }
    void C(string what, bool ok) { if (!ok) fails++; L($"{what} - {(ok ? "PASS" : "FAIL")}"); }
    void OnLog(string msg, string st, LogType t)
    {
        if (t == LogType.Exception || t == LogType.Error) { errors++; if (errors <= 8) L($"{t} {msg} | {st.Split('\n').FirstOrDefault()}"); }
        else if (t == LogType.Warning) { warnings++; if (warnings <= 12) L("warning " + msg); }
    }
    void Pic(string name) => CharacterPreview.Save(Path.Combine(dir, $"neck_{tg}_{name}.png"));
    IEnumerator Shot(string file) { yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"neck_{tg}_{file}.png")); yield return new WaitForSecondsRealtime(0.35f); }
    IEnumerator At(float yaw, float h, float half, float across = 0f)
    {
        CharacterPreview.HoldYaw = yaw; CharacterPreview.Aim(h, half, across); CharacterPreview.Picture(HeroRoster.Uniform, true);
        yield return null; yield return null; yield return null;
    }

    IEnumerator Start()
    {
        var args = System.Environment.GetCommandLineArgs(); int ti = System.Array.IndexOf(args, "-necktag"); if (ti >= 0 && ti + 1 < args.Length) tg = args[ti + 1];
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp")); Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, $"neck_{tg}_*.png")) File.Delete(f);
        log = new StreamWriter(Path.Combine(dir, $"neck_{tg}.log"));
        Application.logMessageReceived += OnLog;
        yield return new WaitForSecondsRealtime(2f);
        Loc.Set(Loc.Lang.Arabic);
        var pc = FindFirstObjectByType<PlayerController>(); var an = pc ? pc.GetComponentInChildren<Animator>() : null;
        if (!pc || !an) { L("no player - FAIL"); Finish(); yield break; }
        GameStart.BeginSetupForTest(); yield return null;
        HeroRoster.MachineGun = 0; HeroRoster.SecondWeapon = 0; HeroRoster.PrimaryWeapon = 0; HeroRoster.Rifle = 0; HeroRoster.RifleOptic = 0; HeroRoster.RifleCamo = 0; HeroRoster.RifleSuppressed = false; HeroRoster.RifleSide = 0;
        GameStart.ConfirmStepForTest(MissionLoadout.Weapons); yield return null;
        HeroRoster.SelectedSquad.Clear(); HeroRoster.SelectedSquad.AddRange(new[] { 0, 1, 2 });
        GameStart.ConfirmStepForTest(MissionLoadout.Comrades); yield return null;
        CharacterRoster.SetPlayerName("صقر بنغازي");
        yield return new WaitForSecondsRealtime(0.8f);

        for (int i = 0; i < CharacterRoster.Count; i++)
        {
            var c = CharacterRoster.All[i];
            CharacterRoster.Select(i); SoldierUniform.DressPlayer(); yield return new WaitForSecondsRealtime(0.9f);
            var man = CharacterPreview.Man; var body = CharacterHeads.Body(man); int off = body ? body.sharedMesh.GetBlendShapeIndex("HeadOff") : -1;
            var head = man ? man.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r => r.name.StartsWith("Head ")) : null;
            C($"hero {i} {c.nameEn}: on show wears {CharacterHeads.Worn(man)} (his {c.head}), HeadOff {(off >= 0 ? body.GetBlendShapeWeight(off) : -1):F0}%, head mesh {(head ? head.sharedMesh.name + " " + head.sharedMesh.vertexCount + " pts" : "none")}",
                CharacterHeads.Worn(man) == c.head && off >= 0 && body.GetBlendShapeWeight(off) > 99f && head);
            if (body) { var bmat = body.sharedMaterials[0]; L($"   body material {bmat.name} ({bmat.shader.name}): skin mask mode {(bmat.HasProperty("_SkinMaskMode") ? bmat.GetFloat("_SkinMaskMode") : -1)}, mask {(bmat.HasProperty("_SkinMaskMap") && bmat.GetTexture("_SkinMaskMap") ? bmat.GetTexture("_SkinMaskMap").name : "none")}, sheet {(bmat.GetTexture("_BaseMap") ? bmat.GetTexture("_BaseMap").name : "none")}; all its materials: {string.Join(" | ", body.sharedMaterials.Select(mm => mm ? mm.name + " [" + mm.shader.name + "] " + (mm.GetTexture("_BaseMap") ? mm.GetTexture("_BaseMap").name : "-") : "null"))}; submeshes {body.sharedMesh.subMeshCount}; other renderers on the body's parent: {string.Join(", ", body.transform.parent.Cast<Transform>().Select(t => t.name))}; collar renderers on show {man.GetComponentsInChildren<SkinnedMeshRenderer>(true).Count(r => r.name == "Collar")}, on the player {an.GetComponentsInChildren<SkinnedMeshRenderer>(true).Count(r => r.name == "Collar")}"); }
            if (i == 0) yield return Shot("screen_0");
            if (i == 1) yield return Shot("screen_1");
            foreach (var (tag, yaw) in new[] { ("front", 0f), ("q34", 35f), ("side", 80f), ("nape", 180f), ("q34l", -35f) })
            { yield return At(yaw, 1.50f, 0.13f); Pic($"{i}_neck_{tag}"); }
            yield return At(0f, 1.60f, 0.15f); Pic($"{i}_face");
            yield return At(10f, 1.15f, 0.26f); Pic($"{i}_hands");
            yield return At(-30f, 1.15f, 0.26f); Pic($"{i}_hands_l");
            yield return At(30f, 1.12f, 0.12f, 0.12f); Pic($"{i}_grip_r");
            yield return At(0f, 0, 0); Pic($"{i}_whole");
            yield return At(90f, 1.15f, 0.55f); Pic($"{i}_ready_side"); yield return At(-60f, 1.15f, 0.55f); Pic($"{i}_ready_q34");
            C($"hero {i}: the wrists at the ready bent {CharacterPreview.WristBendR:F0} deg (right, on the grip) and {CharacterPreview.WristBendL:F0} deg (left, under the handguard) off the forearm (under 40), the gun turned {CharacterPreview.ReadyRoll:F0} deg; {CharacterPreview.WristDiag}", CharacterPreview.WristBendR >= 0f && CharacterPreview.WristBendR < 40f && CharacterPreview.WristBendL < 40f);
            if (i == 1)
            {
                // which renderer draws what at the neck: the collar's leaves off, then his head off
                var col = man.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r => r.name == "Collar");
                if (col) { col.enabled = false; yield return At(0f, 1.50f, 0.13f); Pic($"{i}_dx_nocollar"); col.enabled = true; }
                if (head) { head.enabled = false; yield return At(0f, 1.50f, 0.13f); Pic($"{i}_dx_nohead"); head.enabled = true; }
                L($"renderers on show: {string.Join(", ", man.GetComponentsInChildren<Renderer>(false).Where(r => r.enabled).Select(r => r.name).Take(40))}");
            }
            // long sleeves: the cuff over the glove
            CharacterRoster.Wear(c.uniform, 0); SoldierUniform.DressPlayer(); yield return new WaitForSecondsRealtime(0.5f);
            yield return At(20f, 1.05f, 0.14f, 0.18f); Pic($"{i}_cuff_long_r");
            yield return At(-20f, 1.15f, 0.14f, -0.15f); Pic($"{i}_cuff_long_l");
            CharacterRoster.Wear(c.uniform, 1); SoldierUniform.DressPlayer(); yield return new WaitForSecondsRealtime(0.5f);
            yield return At(20f, 1.05f, 0.14f, 0.18f); Pic($"{i}_cuff_rolled_r");
            CharacterRoster.Wear(c.uniform, c.sleeves); SoldierUniform.DressPlayer(); yield return null;
        }
        // the sling in the three uniforms (hero 0)
        CharacterRoster.Select(0);
        foreach (var k in SoldierUniform.HeroKinds)
        {
            CharacterRoster.Wear(k, 1); SoldierUniform.DressPlayer(); yield return new WaitForSecondsRealtime(0.6f);
            yield return At(150f, 1.30f, 0.32f); Pic($"sling_{k}_back");
            yield return At(60f, 1.30f, 0.32f); Pic($"sling_{k}_side");
            yield return At(-10f, 1.25f, 0.40f); Pic($"sling_{k}_front");
            L($"sling on show: {CharacterPreview.SlingsShownOnShow} straps; {Slings.CamoOn}; {Slings.LookInfo}");
        }
        CharacterPreview.HoldYaw = float.NaN; CharacterPreview.Aim(0, 0);
        Finish();
    }

    void Finish()
    {
        L($"console: {errors} errors or exceptions, {warnings} warnings; {fails} checks failed");
        log.Close(); Application.Quit(fails > 0 ? 1 : 0);
    }
}
