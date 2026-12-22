using Arcanum.Data.Content;
using Arcanum.Data.Inventory;
using Arcanum.Data.Maps;
using Arcanum.Simulation.Equipment;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-RENDER-4176 (AC1): the installed NPC rows whose stored art (field 1) disagrees with what the wield hooks would write for the body armour their map data lists (ledger BA1, BA2, BA10).</summary>
[TestClass]
public sealed class AreaBodyArmorArtDisagreementCensusTests
{
    private const int CurrentArtSlot = 0, BaseArtSlot = 23, UseArtSlot = 44;

    /// <summary>Opt-in (DAT_ROOT = the game folder): per whole map the NPC rows with a stored art whose armour part differs from the hooks' result for the listed body armour (or for none); counts and row ids only, nothing else is printed.</summary>
    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void Installed_npc_art_against_the_wield_hooks_result_for_the_listed_body_armour()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        int maps = 0, npcs = 0, agree = 0, noHolder = 0, unreadUse = 0, refused = 0;
        int armourDisagree = 0, bareDisagree = 0;
        var ids = new List<string>();
        var sample = "";
        foreach (var map in WorldCatalog.Open(stack).Maps.Where(m => m.Name != "arcanum1-024-fixed"))
        {
            Arcanum.Data.Area.AreaSnapshot snapshot;
            try { snapshot = InteriorLoads.Load(root, map.Name)!.Snapshot; }
            catch (Exception error) when (error is InvalidOperationException or Arcanum.Data.Area.AreaException) { continue; }
            maps++;
            var inventory = AreaInventoryReader.Read(snapshot).Inventory;
            var objects = snapshot.Objects.ToDictionary(row => row.Key);
            foreach (var row in snapshot.Objects.Where(row => row.Type == 16))
            {
                if (row.EffectiveFields.FirstOrDefault(f => f.Slot == CurrentArtSlot) is not { Number: { } art }) continue;
                npcs++;
                if (inventory is null || !inventory.TryGetHolder(row.Key.SourceIndex, out var holder)) { noHolder++; continue; }
                var stored = unchecked((uint)art);
                var baseArt = row.EffectiveFields.FirstOrDefault(f => f.Slot == BaseArtSlot)?.Number is { } b ? unchecked((uint)b) : stored;
                uint? use = null; var listed = false;
                foreach (var index in holder.Items)
                {
                    if (!inventory.TryGetItem(index, out var item) || item.InventoryLocation != (int)EquipmentSlot.Armor) continue;
                    listed = true;
                    use = objects[item.Key].EffectiveFields.FirstOrDefault(f => f.Slot == UseArtSlot)?.Number is { } u ? unchecked((uint)u) : null;
                    break;
                }
                if (listed && use is null) { unreadUse++; continue; }
                var hooks = BodyArmorArtRules.WornArt(stored, baseArt, use);
                if (hooks is null) { refused++; continue; }
                if (ArmorPart(hooks.Value) == ArmorPart(stored)) { agree++; continue; }
                if (listed) armourDisagree++; else bareDisagree++;
                ids.Add($"{map.Name}#{row.Key.SourceIndex}");
                if (ids.Count == 1) sample = $"{map.Name}#{row.Key.SourceIndex} stored=0x{stored:X8} base=0x{baseArt:X8}";
            }
        }
        Console.WriteLine($"ARC-RENDER-4176 maps={maps} npc rows={npcs} (no holder {noHolder}, unread use art {unreadUse}, hooks refuse part {refused}): agree {agree}, disagree with listed armour {armourDisagree}, disagree bare {bareDisagree}");
        Console.WriteLine("ARC-RENDER-4176 first row: " + sample);
        Console.WriteLine("ARC-RENDER-4176 rows: " + string.Join(", ", ids));
        // First observation 2026-12-19 (installed 1.0.7.4 data): 80 maps, 2236 NPC rows; 53 with an armour part and no body armour listed, none with a listed armour whose part differs.
        Assert.AreEqual((80, 2236, 0, 1), (maps, npcs, unreadUse, refused), "the installed data's NPC rows changed");
        Assert.AreEqual((2182, 0, 53), (agree, armourDisagree, bareDisagree), "the census changed: update ledger BA10 and the doc of ARC-RENDER-4176");
    }

    private static uint ArmorPart(uint art) => (art >> 20) & 15;
}
