using System.Collections.Generic;
using System.Text;
using UnityEngine;

// What is settled before a stage, in the one order it is settled in (owner, Dec 2026):
//   1 the weapons  ->  2 the comrades  ->  3 the character and his uniform  ->  4 the stage starts.
// A step can be confirmed only when every step before it has been, and the stage starts only when all three have.
// Going back to change an earlier step is allowed; it does not undo the later ones.
// At the start the choice is written down (Taken) and can be checked against what is really in the stage (Verify):
// the weapons on him, the three who came, the man and the uniform on his body and on his first-person arms.
public static class MissionLoadout
{
    public const int Weapons = 0, Comrades = 1, Character = 2, Start = 3, Steps = 4;
    static readonly bool[] done = new bool[3];
    /// <summary>The set-up is being gone through (the menu's own way in). Tests that start a mission directly do not go through it.</summary>
    public static bool Active { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Active = false; done[0] = done[1] = done[2] = false; Taken = null; }

    public static void Begin() { Active = true; done[0] = done[1] = done[2] = false; CharacterRoster.Select(0); CharacterRoster.ApplyCommandLine(); }          // (owner, 16 Dec 2026: the main hero - Bazaza's head - is always the default; another man only by choosing him here)
    public static void End() { Active = false; }
    public static bool Done(int step) => step >= 0 && step < 3 && done[step];
    /// <summary>May step be opened / confirmed now? Only when all before it are confirmed.</summary>
    public static bool CanEnter(int step) { for (int i = 0; i < step && i < 3; i++) if (!done[i]) return false; return step >= 0 && step < Steps; }
    /// <summary>The first step not yet confirmed (Start when all are).</summary>
    public static int Next { get { for (int i = 0; i < 3; i++) if (!done[i]) return i; return Start; } }
    public static bool Ready => done[0] && done[1] && done[2] && Problem(Weapons) == null && Problem(Comrades) == null && Problem(Character) == null;

    /// <summary>Why a step cannot be confirmed as it stands (null: it can). [0] Arabic, [1] English.</summary>
    public static string[] Problem(int step)
    {
        if (step == Weapons)
        {
            if (HeroRoster.MachineGun < 0 || HeroRoster.MachineGun >= GunFactory.MgCount || HeroRoster.SecondWeapon < 0 || HeroRoster.SecondWeapon > 2 || HeroRoster.Grenade < 0 || HeroRoster.Grenade > 2)
                return new[] { "العتاد خارج القاعدة: رشاش + سلاح ثانٍ واحد + نوع قنابل واحد", "The load breaks the rule: a machine gun, one second weapon, one kind of grenade" };
            if (HeroRoster.SecondWeapon == 0 && !GunFactory.RifleInstalled(HeroRoster.Rifle)) return new[] { "البندقية المختارة غير متوفرة", "The rifle chosen is not installed" };
        }
        else if (step == Comrades)
        {
            if (HeroRoster.SelectedSquad.Count != HeroRoster.SquadSize) return new[] { $"اختر {HeroRoster.SquadSize} رفاق (المختار {HeroRoster.SelectedSquad.Count})", $"Choose {HeroRoster.SquadSize} comrades ({HeroRoster.SelectedSquad.Count} chosen)" };
            var seen = new HashSet<int>(); foreach (int id in HeroRoster.SelectedSquad) if (!seen.Add(id)) return new[] { "رفيق مكرّر", "A comrade is chosen twice" };
        }
        else if (step == Character)
        {
            if (CharacterRoster.Selected < 0 || CharacterRoster.Selected >= CharacterRoster.Count) return new[] { "اختر شخصية", "Choose a character" };
            if (HeroRoster.Uniform < 0 || HeroRoster.Uniform >= SoldierUniform.Kinds) return new[] { "اختر بدلة", "Choose a uniform" };
        }
        return null;
    }

    /// <summary>Confirm a step: refused out of order, or while it has a problem.</summary>
    public static bool Confirm(int step)
    {
        if (step < 0 || step >= 3 || !CanEnter(step) || Problem(step) != null) return false;
        done[step] = true; return true;
    }

    // ---- what was taken into the stage ----
    public class Snapshot
    {
        public int machineGun, mgOptic, secondWeapon, rifle, rifleStock, grenade, startWeapon, character, uniform, sleeves; public int[] squad; public bool viaSetup;
        public override string ToString() => $"machine gun {machineGun} (sight {mgOptic}), second weapon {secondWeapon}, rifle {rifle} (stock {rifleStock}), grenade {grenade}, in his hands {startWeapon}; comrades [{string.Join(",", squad)}]; character {character} ({CharacterRoster.All[character].callEn}), uniform {uniform}, sleeves {sleeves}; through the set-up: {viaSetup}";
    }
    public static Snapshot Taken { get; private set; }
    /// <summary>Written down as the stage starts (GameStart.Deploy).</summary>
    public static void Capture()
    {
        Taken = new Snapshot
        {
            machineGun = HeroRoster.MachineGun, mgOptic = HeroRoster.PkmOptic, secondWeapon = HeroRoster.SecondWeapon, rifle = HeroRoster.Rifle, rifleStock = HeroRoster.RifleStock, grenade = HeroRoster.Grenade, startWeapon = HeroRoster.StartWeapon,
            character = CharacterRoster.Selected, uniform = SoldierUniform.PlayerKind, sleeves = SoldierUniform.PlayerRolled ? 1 : 0, squad = HeroRoster.SelectedSquad.ToArray(), viaSetup = Active && Ready
        };
    }

    static string SheetOf(int uniform) => uniform == SoldierUniform.Hero ? "hero_" : uniform == SoldierUniform.Woodland ? "wood_" : uniform == SoldierUniform.Forest ? "forest_" : uniform == SoldierUniform.Olive ? "desert_" : "Ch15_";
    /// <summary>The sheets a uniform is drawn from, as SoldierUniform.Worn names them.</summary>
    public static bool Wears(string worn, int uniform, int sleeves)
    {
        if (string.IsNullOrEmpty(worn)) return false;
        // (the Meshy hero wears HeroOutfit's own sheets, one per uniform and sleeves - body_desert_rolled ... - which the
        //  kit's sheet names above never matched: every hero failed "wears" though he wore what he chose, 12 Dec 2026)
        if (worn.StartsWith("body_")) { foreach (var s in worn.Split('+')) if (s != HeroOutfit.BodySheet(uniform, sleeves == 1)) return false; return true; }
        string p = SheetOf(uniform); bool rolledOn = worn.Contains("_r_1001");
        foreach (var s in worn.Split('+')) if (!s.StartsWith(p) && !(uniform == SoldierUniform.Urban && s.StartsWith("urban_"))) return false;          // (urban grey on the hero's own body: the model's sheets with the kit's marks cleaned out)
        return rolledOn == (sleeves == 1);
    }

    /// <summary>What is really in the stage against what was taken: one line for each thing, "... - PASS" or "... - FAIL".</summary>
    public static List<string> Verify()
    {
        var o = new List<string>(); var t = Taken;
        if (t == null) { o.Add("nothing was written down at the start - FAIL"); return o; }
        string P(bool ok) => ok ? "PASS" : "FAIL";
        var pc = Object.FindFirstObjectByType<PlayerController>(); var wc = pc ? pc.GetComponent<WeaponController>() : null;
        bool same = HeroRoster.MachineGun == t.machineGun && HeroRoster.PkmOptic == t.mgOptic && HeroRoster.SecondWeapon == t.secondWeapon && HeroRoster.Rifle == t.rifle && HeroRoster.RifleStock == t.rifleStock && HeroRoster.Grenade == t.grenade;
        o.Add($"weapons as chosen (machine gun {t.machineGun}, second {t.secondWeapon}, rifle {t.rifle} stock {t.rifleStock}, grenade {t.grenade}) - {P(same)}");
        if (!HeroRoster.Unrestricted)
        {
            var sb = new StringBuilder(); bool carry = true;
            for (int w = 0; w < 5; w++) { bool want = w == 2 || w == 3 || (w == 0 && t.secondWeapon == 0) || (w == 4 && t.secondWeapon == 1) || (w == 1 && t.secondWeapon == 2); carry &= HeroRoster.Carries(w) == want; if (HeroRoster.Carries(w)) sb.Append(w).Append(' '); }
            o.Add($"on him: slots {sb}- {P(carry)}");
        }
        if (wc) o.Add($"in his hands: slot {wc.current} (chosen {t.startWeapon}) - {P(wc.current == t.startWeapon)}");
        bool sq = HeroRoster.SelectedSquad.Count == t.squad.Length; for (int i = 0; sq && i < t.squad.Length; i++) sq &= HeroRoster.SelectedSquad[i] == t.squad[i];
        o.Add($"comrades as chosen [{string.Join(",", t.squad)}] - {P(sq)}");
        if (SquadManager.Mates.Count > 0)
        {
            var ids = new List<int>(); foreach (var m in SquadManager.Mates) if (m && m.Profile != null) ids.Add(m.Profile.id);
            bool came = ids.Count == t.squad.Length; foreach (int id in t.squad) came &= ids.Contains(id);
            o.Add($"comrades in the stage [{string.Join(",", ids)}] - {P(came)}");
        }
        else o.Add("comrades in the stage: not landed yet (the boat comes when the fight opens)");
        o.Add($"character {CharacterRoster.Selected} (chosen {t.character}) - {P(CharacterRoster.Selected == t.character)}");
        var an = pc ? pc.GetComponentInChildren<Animator>() : null; string worn = an ? SoldierUniform.Worn(an.gameObject) : "";
        o.Add($"uniform on his body: {worn} (chosen {t.uniform}, sleeves {t.sleeves}) - {P(Wears(worn, t.uniform, t.sleeves))}");
        o.Add($"first-person sleeves and gloves: {ViewModel.ArmsWear} - {P(ViewModel.ArmsWear == worn && worn.Length > 0)}");
        return o;
    }

    static long Tris(Mesh m) { long n = 0; for (int s = 0; s < m.subMeshCount; s++) n += m.GetIndexCount(s); return n / 3; }
    /// <summary>His rig as it stands: for each skinned mesh its mesh, vertices, bones, bind poses, blend shapes, UV sets
    /// and root bone. The same string before and after any change of character or uniform: nothing of the rig was touched.</summary>
    public static string RigPrint(GameObject root)
    {
        var sb = new StringBuilder();
        if (root) foreach (var r in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            var m = r.sharedMesh; if (!m || r.name == "Collar" || r.name.StartsWith("Head ")) continue;          // (nor his own head: CharacterHeads puts the chosen man's on beside the body and takes it off, the rig under it untouched)          // (the shirt collar is a renderer of its own beside the body, put on when he is first dressed)
            int uv = 0; for (int c = 0; c < 4; c++) if (m.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0 + c)) uv++;
            sb.Append($"{r.name}:{m.name}#{m.GetHashCode()} v{m.vertexCount} t{Tris(m)} b{r.bones.Length} bp{m.bindposes.Length} bs{m.blendShapeCount} uv{uv} root {(r.rootBone ? r.rootBone.name : "-")} mats {r.sharedMaterials.Length}; ");
        }
        return sb.ToString();
    }
}
