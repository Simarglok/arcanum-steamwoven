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
        // One line's item as the check sees it: its carried weight, its rectangle in cells and whether it joins a pile instead of taking a place (gold).
        (CarriedItem Carried, int Width, int Height, bool NeedsPlace)? Describe(SessionItemKind kind, int prototype, CombatFields? rowFields)
        {
            if (items.Item(prototype) is not { } item || items.Fields(prototype) is not { } fields) return null;
            var frame = icons.InventoryFrame(kind, rowFields ?? fields).Frame;
            var (width, height) = InventoryGridRules.CellsOf(frame is null ? null : ((uint)frame.Width, (uint)frame.Height));
            var carried = new CarriedItem((int)item.Kind.Type, item.Weight.Weight, item.Weight.MagicWeight, item.Weight.Complexity, item.Kind.Type == SessionItemType.Ammo ? fields.Ammo?.Quantity ?? 0 : 0);
            return (carried, width, height, item.Kind.Type != SessionItemType.Gold);
        }
        var perSet = new Dictionary<int, List<(CarriedItem Carried, int Width, int Height, bool NeedsPlace)>>();
        var unread = 0;
        List<(CarriedItem Carried, int Width, int Height, bool NeedsPlace)> LinesOf(int set)
        {
            if (perSet.TryGetValue(set, out var known)) return known;
            var lines = new List<(CarriedItem, int, int, bool)>();
            if (InventorySourceRules.Read(data.Sources, data.Buy, set, data.Existing.Contains).Set is { } parsed)
                foreach (var line in parsed.Items)
                {
                    var prototype = line.BasicPrototype + AreaPrototypeItems.PrototypeOffset;
                    if (items.Item(prototype) is { } item && Describe(item.Kind, prototype, null) is { } described) lines.Add(described); else unread++;
                }
            return perSet[set] = lines;
        }

        int holders = 0, npcSources = 0, containerSources = 0, npcRoomShort = 0, containerRoomShort = 0, weightShort = 0, kept = 0, maxLines = 0;
        int minMargin = int.MaxValue, maxWeight = 0, minCarry = int.MaxValue;
        foreach (var map in catalog.Maps)
        {
            if (map.SectorFiles.Count > AreaMapPlans.MaxSectorFiles) continue;
            var created = AreaMapPlans.Create(stack, catalog, map.Name, data: null);
            if (created.Status != AreaMapPlanStatus.Ready) continue;
            using var owner = created.Plan!.Open();
            var snapshot = owner.LoadStrict();
            var rows = snapshot.Objects.ToDictionary(row => row.Key);
            if (AreaInventoryReader.Read(snapshot).Inventory is not { } inventory) continue;
            foreach (var holder in inventory.Holders.Where(holder => holder.InventorySource != 0))
            {
                holders++;
                var isNpc = holder.Type == AreaInventoryHolderType.Npc;
                var rowsOfGrid = isNpc ? InventoryGridRules.CritterRows : InventoryGridRules.ContainerRows;
                // What the clear (RK5) leaves in the list: the persistent items (item flag 0x2000) keep their place and weight; the lines then meet them.
                var list = new List<InventoryGridRules.HolderListItem>();
                var carried = new List<CarriedItem>();
                foreach (var keptItem in inventory.ListOf(holder.SourceIndex).Where(item => RestockRules.Keeps(item.ItemFlags)))
                {
                    kept++;
                    var fieldsOf = CombatFieldReader.Read(rows[keptItem.Key]).Fields;
                    if (Describe(new SessionItemKind((SessionItemType)keptItem.Type, keptItem.Prototype, keptItem.Name, 0), keptItem.Prototype, fieldsOf) is not { } described) { unread++; continue; }
                    carried.Add(described.Carried);
                    list.Add(new(keptItem.InventoryLocation, described.Width, described.Height));
                }
                var short1 = false;
                foreach (var line in LinesOf(holder.InventorySource))
                {
                    carried.Add(line.Carried);
                    if (!line.NeedsPlace) continue;
                    var slot = InventoryGridRules.HolderFreeSlot(list, rowsOfGrid, line.Width, line.Height);
                    if (slot < 0) short1 = true; else list.Add(new(slot, line.Width, line.Height));
                }
                var weight = CarryRules.TotalWeight(carried, CarryHolder.Critter, 0);
                maxLines = Math.Max(maxLines, LinesOf(holder.InventorySource).Count);
                maxWeight = Math.Max(maxWeight, weight);
                if (isNpc)
                {
                    npcSources++;
                    if (short1) npcRoomShort++;
                    var strength = CombatFieldReader.Read(rows[holder.Key]).Fields?.Critter?.BaseStats is { Count: > 0 } stats ? stats[0] : 8;
                    var carry = Math.Clamp(500 * strength, 300, 10_000);
                    minCarry = Math.Min(minCarry, carry);
                    minMargin = Math.Min(minMargin, carry - weight);
                    if (weight > carry) weightShort++;
                }
                else
                {
                    containerSources++;
                    if (short1) containerRoomShort++;
                }
            }
        }
        Console.WriteLine($"ARC-UI-5163 census holders={holders} npcSources={npcSources} containerSources={containerSources} sets={perSet.Count} keptItems={kept} maxLines={maxLines} unread={unread} maxSetWeight={maxWeight} minNpcCarry={minCarry} minMargin={minMargin} " +
            $"npcRoomShort={npcRoomShort} containerRoomShort={containerRoomShort} npcWeightShort={weightShort}");
        // Pinned (2026-12-21): 421 holders with a source (278 NPCs, 143 containers) read 30 distinct sets of at most 77 lines; with every line taken, no NPC list runs out of room or carry weight and no container runs out of room.
        Assert.IsTrue(holders > 0 && unread == 0, "every line's prototype reads");
        Assert.AreEqual((0, 0, 0), (npcRoomShort, containerRoomShort, weightShort), "the census changed: update ledger NT12");
        Assert.IsTrue(minMargin > 0, "the heaviest set stays under the weakest NPC's carry weight");
    }
}
