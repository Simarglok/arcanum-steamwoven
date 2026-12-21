using Arcanum.Data.Area;
using Arcanum.Data.Characters;
using Arcanum.Data.Combat;
using Arcanum.Data.Content;
using Arcanum.Data.Inventory;
using Arcanum.Data.Maps;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Items;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// ARC-UI-5163 census, opt-in (<c>DAT_ROOT</c>, the game folder): whether the installed restocks can meet the insert check 0x466510 (ledger NL7, NT2). Every NPC and container of every installed map with an inventory source, the lines of its set taken
/// whole (the worst case: every line yields its item), the items' weights (their carried weight with the holder as a critter) against the NPC's carry weight (500 x base strength, at least 300), and the rectangles of the inventory art placed one after
/// the other by <see cref="InventoryGridRules.HolderFreeSlot"/> in a grid of 10 x 12 cells (NPC) or 96 rows (container). Counts only; no row or text is printed.
/// </summary>
[TestClass]
public sealed class RestockRoomWeightCensusRealDataTests
{
    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void The_installed_restock_sets_fit_the_weight_and_the_grid_of_their_holders()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        var loaded = AreaBarterData.Load(Path.Combine(root, "modules", "Arcanum.dat"));
        Assert.AreEqual(AreaBarterDataStatus.Ready, loaded.Status, loaded.Detail);
        var data = loaded.Data!;
        using var stack = ContentStack.Open(discovery.Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        using var icons = AreaItemIcons.Open(Path.Combine(root, "modules", "Arcanum.dat"), out var detail) ?? throw new AssertFailedException(detail);
        using var items = new AreaPrototypeItems(ContentStack.Open(discovery.Plan!).Stack!);
        // Per set: the worst-case weight and the first line (1-based) after which the grid has no place, per holder kind (-1: all fit).
        var perSet = new Dictionary<int, (int Weight, int NpcFull, int ContainerFull, int Lines, int Unread)>();
        (int Weight, int NpcFull, int ContainerFull, int Lines, int Unread) Of(int set)
        {
            if (perSet.TryGetValue(set, out var known)) return known;
            var read = InventorySourceRules.Read(data.Sources, data.Buy, set, data.Existing.Contains);
            var (weight, npcFull, containerFull, lines, unread) = (0, -1, -1, 0, 0);
            if (read.Set is { } parsed)
            {
                var npcList = new List<InventoryGridRules.HolderListItem>();
                var containerList = new List<InventoryGridRules.HolderListItem>();
                var carried = new List<CarriedItem>();
                foreach (var line in parsed.Items)
                {
                    lines++;
                    var prototype = line.BasicPrototype + AreaPrototypeItems.PrototypeOffset;
                    if (items.Item(prototype) is not { } item || items.Fields(prototype) is not { } fields) { unread++; continue; }
                    carried.Add(new((int)item.Kind.Type, item.Weight.Weight, item.Weight.MagicWeight, item.Weight.Complexity, item.Kind.Type == SessionItemType.Ammo ? fields.Ammo?.Quantity ?? 0 : 0));
                    var frame = icons.InventoryFrame(item.Kind, fields).Frame;
                    var (width, height) = InventoryGridRules.CellsOf(frame is null ? null : ((uint)frame.Width, (uint)frame.Height));
                    if (item.Kind.Type is SessionItemType.Gold) continue;
                    var npcSlot = InventoryGridRules.HolderFreeSlot(npcList, InventoryGridRules.CritterRows, width, height);
                    if (npcSlot < 0) { if (npcFull < 0) npcFull = lines; } else npcList.Add(new(npcSlot, width, height));
                    var containerSlot = InventoryGridRules.HolderFreeSlot(containerList, InventoryGridRules.ContainerRows, width, height);
                    if (containerSlot < 0) { if (containerFull < 0) containerFull = lines; } else containerList.Add(new(containerSlot, width, height));
                }
                weight = CarryRules.TotalWeight(carried, CarryHolder.Critter, 0);
            }
            return perSet[set] = (weight, npcFull, containerFull, lines, unread);
        }

        int holders = 0, npcSources = 0, containerSources = 0, npcRoomShort = 0, containerRoomShort = 0, weightShort = 0, unread = 0, maxLines = 0;
        int minMargin = int.MaxValue, maxWeight = 0, minCarry = int.MaxValue;
        foreach (var map in catalog.Maps)
        {
            if (map.SectorFiles.Count > AreaMapPlans.MaxSectorFiles) continue;
            var created = AreaMapPlans.Create(stack, catalog, map.Name);
            if (created.Status != AreaMapPlanStatus.Ready) continue;
            using var owner = created.Plan!.Open();
            var snapshot = owner.LoadStrict();
            var rows = snapshot.Objects.ToDictionary(row => row.Key);
            if (AreaInventoryReader.Read(snapshot).Inventory is not { } inventory) continue;
            foreach (var holder in inventory.Holders.Where(holder => holder.InventorySource != 0))
            {
                holders++;
                var set = Of(holder.InventorySource);
                maxLines = Math.Max(maxLines, set.Lines);
                unread += set.Unread;
                maxWeight = Math.Max(maxWeight, set.Weight);
                if (holder.Type == AreaInventoryHolderType.Npc)
                {
                    npcSources++;
                    if (set.NpcFull >= 0) npcRoomShort++;
                    var strength = CombatFieldReader.Read(rows[holder.Key]).Fields?.Critter?.BaseStats is { Count: > 0 } stats ? stats[0] : 8;
                    var carry = Math.Max(300, 500 * strength);
                    minCarry = Math.Min(minCarry, carry);
                    minMargin = Math.Min(minMargin, carry - set.Weight);
                    if (set.Weight > carry) weightShort++;
                }
                else
                {
                    containerSources++;
                    if (set.ContainerFull >= 0) containerRoomShort++;
                }
            }
        }
        Console.WriteLine($"ARC-UI-5163 census holders={holders} npcSources={npcSources} containerSources={containerSources} sets={perSet.Count} maxLines={maxLines} unreadLines={unread} maxSetWeight={maxWeight} minNpcCarry={minCarry} minMargin={minMargin} " +
            $"npcRoomShort={npcRoomShort} containerRoomShort={containerRoomShort} npcWeightShort={weightShort}");
        // Pinned (2026-12-21): 421 holders with a source (278 NPCs, 143 containers) read 30 distinct sets of at most 77 lines; with every line taken, no NPC list runs out of room or carry weight and no container runs out of room.
        Assert.IsTrue(holders > 0 && unread == 0, "every line's prototype reads");
        Assert.AreEqual((0, 0, 0), (npcRoomShort, containerRoomShort, weightShort), "the census changed: update ledger NT12");
        Assert.IsTrue(minMargin > 0, "the heaviest set stays under the weakest NPC's carry weight");
    }
}
