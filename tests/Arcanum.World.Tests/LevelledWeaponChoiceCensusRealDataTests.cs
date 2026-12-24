using System.Text;
using System.Text.RegularExpressions;
using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Messages;
using Arcanum.Data.Scripts;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>Opt-in ARC-AI-5508 census (DAT_ROOT = the game folder): for the placed NPCs of every installed map a dialog or their own script can make a follower, the weapon the best-items choice takes with the recruit's skills (the old reading) and with
/// those of the sheet its scheme bought at the level it has then, up to level 50: among the weapons it has (its own and its inventory source's lines), and for every pair of installed weapons it may wear (the hero can give it any), whether the winner is
/// another one at level 50. With ammunition for each; the art check is left out. Prints prototype numbers and script file names, no original text.</summary>
[TestClass]
public sealed class LevelledWeaponChoiceCensusRealDataTests
{
    private const int MaxLevel = 50;

    [TestMethod, TestCategory("RealData")]
    public void The_companions_whose_weapon_choice_changes_with_their_level_are_listed()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        var installed = InstalledCompanions.Read(root);
        var all = installed.Weapons;
        using var session = InstalledCompanions.Session(root, installed.Hero);
        var ammunition = Enumerable.Range(0, SessionAmmoRecord.AmmoTypes).ToDictionary(type => type, _ => 1000);
        var companions = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var rearmed = new SortedSet<string>(StringComparer.Ordinal);
        var gifts = 0;
        foreach (var (who, recruited, _, input, own) in installed.All)
        {
            if (recruited is not { } build) { companions[who] = "no sheet"; continue; }
            var wearer = build.Wearer(build.Loaded.Conditions);
            EquipmentCandidate Candidate(int n) => new(all[n].Item) { Worth = all[n].Worth, Throwable = all[n].Throwable, Weight = all[n].Weight };
            bool Wears(int n) => EquipmentRules.CheckWear(all[n].Item, EquipmentSlot.Weapon, wearer, new Dictionary<EquipmentSlot, EquipmentItem>()) == EquipmentRefusal.None;
            EquipmentChooser Chooser(SessionCritterCombat npc) => npc.Chooser(build.Loaded) with { Ammunition = ammunition };
            int? Best(EquipmentChooser chooser) =>
                EquipmentChoice.ChooseBest(EquipmentSlot.Weapon, own.Select(Candidate).ToArray(), at => Wears(own[at]), null, chooser) is { } index ? own[index] : null;
            var recruit = Chooser(session.WithNpcEffects(build));
            var last = Best(recruit);
            var line = $"{last?.ToString() ?? "none"}";
            for (var level = input.Loaded.Sheet.Level; level < MaxLevel; level++)
            {
                if (session.LevelFollower(session.Version, input.Loaded, input.Modifiers, new(level, level + 1)).Disposition != GameSessionDisposition.Changed) break;
                if (Best(Chooser(session.Levelled(build))) is var best && best == last) continue;
                line += $" {level + 1}:{last?.ToString() ?? "none"}>{best?.ToString() ?? "none"}";
                last = best;
                rearmed.Add(who);
            }
            var levelled = Chooser(session.Levelled(build));
            var every = all.Keys.Where(Wears).Select(n => (Before: EquipmentChoice.WeaponScore(Candidate(n), recruit), After: EquipmentChoice.WeaponScore(Candidate(n), levelled))).ToArray();
            int pairs = 0, flips = 0;
            for (var a = 0; a < every.Length; a++)
                for (var b = a + 1; b < every.Length; b++)
                {
                    pairs++;
                    if (every[b].Before >= every[a].Before != every[b].After >= every[a].After) flips++;
                }
            if (flips > 0) gifts++;
            static string Levels(EquipmentChooser c) => $"{c.MeleeLevel}/{c.BowLevel}/{c.ThrowingLevel}/{c.FirearmsLevel}";
            companions[who] = $"level={input.Loaded.Sheet.Level} scheme={input.Loaded.AutoLevelScheme} levels={Levels(recruit)}>{Levels(levelled)} own=[{string.Join(',', own)}] {line} pairs={flips}/{pairs}";
        }
        foreach (var (who, line) in companions) Console.WriteLine($"ARC-AI-5508 {who} {line}");
        Assert.AreEqual(38, companions.Count, "script and prototype pairs (ARC-WORLD-5507)");
        // First observation 2026-12-24 (installed 1.0.7.4 data): Doc Roberts takes 6051 for 6053 at level 45; no other companion changes among the weapons it has, and for 21 some pair of given weapons has another winner.
        CollectionAssert.AreEqual(new[] { "scr9:01280docroberts:17102" }, rearmed.ToArray());
        StringAssert.Contains(companions["scr9:01280docroberts:17102"], "6053 45:6053>6051 ");
        // 21 while the choice read the recruit's stats; since ARC-COMBAT-5590 the bought strength's damage bonus and the aptitude count too (the getter 0x4B0490 in the damage 0x465F70), as in the original.
        Assert.AreEqual(26, gifts);
    }
}
