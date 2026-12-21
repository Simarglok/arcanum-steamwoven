using System.Text;
using System.Text.RegularExpressions;
using Arcanum.Data.Combat;
using Arcanum.Data.Content;
using Arcanum.Data.Messages;
using Arcanum.Simulation.Character;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>Opt-in ARC-SCRIPT-4021 census (DAT_ROOT = the game folder, ledger IV101): the placed NPCs of the 79 maps map mode opens whose auto-level scheme buys spells, tech degrees or tech skills (a magick or tech point write), those whose
/// dialog can join them, and those placed wearing or carrying an item with a wield-on or wield-off script.</summary>
[TestClass]
public sealed class FollowerSchemeCensusRealDataTests
{
    private const int DialogPoint = 9;

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void The_npcs_that_level_into_magick_or_tech_are_counted()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        byte[] Bytes(string key) => stack.Read(stack.Resolve(key).Candidates[0]).Bytes!.ToArray();
        MesFile Table(string path) => MesFile.Parse(Bytes(path)).File!;
        var rules = AreaAdvancement.Rules(Table(AreaAdvancement.GameSchemesPath), Table(AreaAdvancement.UserSchemesPath), Table(AreaAdvancement.SpellsPath), out var detail);
        Assert.IsNotNull(rules, detail);
        bool Writes(int scheme) => rules.Scheme(scheme)?.Steps.Any(step => step.Track is AdvancementTrack.College or AdvancementTrack.TechDiscipline or AdvancementTrack.TechSkill) == true;
        Assert.IsFalse(Writes(AutoLevelRules.StandardNpcScheme), "the standard NPC rule buys no point");

        var join = new Regex(@"[{,]\s*jo\s*\d", RegexOptions.IgnoreCase);
        var joining = new SortedSet<string>(StringComparer.Ordinal);
        var wearing = new List<string>();
        var lighting = new List<string>();
        int maps = 0, writing = 0, inspected = 0;
        var first = InteriorLoads.Load(root, "crematorium-lev 1")!;
        foreach (var destination in first.Destinations!.Values)
        {
            if (InteriorLoads.Load(root, destination.Name) is not { } load) continue;
            maps++;
            var inventory = Arcanum.Data.Inventory.AreaInventoryReader.Read(load.Snapshot, default).Inventory;
            foreach (var row in load.Snapshot.Objects.GroupBy(AreaUseScriptHost.EntityId).Select(group => group.First()))
            {
                if (CombatFieldReader.Read(row).Fields is not { Critter: { } critter } fields || !Writes(critter.AutoLevelScheme)) continue;
                writing++;
                foreach (var dialog in fields.Object.ScriptAttachments.Where(a => a.Point == DialogPoint && a.Script > 0))
                    foreach (var key in stack.Keys("dlg/").Where(k => k.StartsWith($"dlg/{dialog.Script:00000}", StringComparison.Ordinal)))
                        if (join.IsMatch(Encoding.Latin1.GetString(Bytes(key)))) joining.Add($"{key[4..^4]}:{critter.AutoLevelScheme}");
                if (inventory?.Holders.FirstOrDefault(holder => holder.Key == row.Key) is not { } holder) continue;
                inspected++;
                // ARC-SCRIPT-4037: an item with light flags (item flags bits 9..12) on the NPC's list, worn or carried.
                foreach (var lit in inventory.ListOf(holder.SourceIndex).Where(item => ((item.ItemFlags >> 9) & 0xF) != 0))
                    lighting.Add($"{destination.Name}:{row.PrototypeNumber}:{critter.AutoLevelScheme}:{lit.Prototype}");
                foreach (var item in inventory.ListOf(holder.SourceIndex).Where(item => item.Scripts.Any(script => script.Sap is 24 or 25)))
                    wearing.Add($"{destination.Name}:{row.PrototypeNumber}:{critter.AutoLevelScheme}:{item.Prototype}");
            }
        }
        Console.WriteLine($"ARC-SCRIPT-4021 census maps={maps} writing={writing} joining={string.Join(",", joining)} wield-script-items={string.Join(",", wearing)}");
        Assert.AreEqual((79, 54), (maps, writing));
        Assert.AreEqual(writing, inspected, "every qualifying NPC's list was read (ARC-SCRIPT-4037: a skipped one would hide a light item)");
        CollectionAssert.AreEqual(new[] { "01074raven:103", "01324virgil:91", "01375swyft:67", "01381jormund:61", "01647tollo_underhill:104", "01649zan_alurin:105", "01650vollinger:51", "01712virgil_after_death:101" },
            joining.ToArray());
        CollectionAssert.AreEqual(Array.Empty<string>(), lighting.ToArray(), "no placed NPC with a magick or tech scheme lists an item with light flags (ARC-SCRIPT-4037)");
        CollectionAssert.AreEqual(new[] { "roseborough inn2:17101:72:8180" }, wearing.ToArray());
    }
}
