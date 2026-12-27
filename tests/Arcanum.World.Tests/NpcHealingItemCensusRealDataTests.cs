using Arcanum.Data.Characters;
using Arcanum.Data.Combat;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Session;
using Arcanum.Simulation.Items;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// Opt-in census (<c>DAT_ROOT</c>, the game folder) of the healing tool of an installed NPC (0x4C91F0, ledger R5767): the healing item prototypes and what of them the AI's item entries can use, and the NPCs with a substitute container
/// (field 0x126) whose container holds a healing item at T0 or gets one from its inventory source. Counts only.
/// </summary>
[TestClass]
public sealed class NpcHealingItemCensusRealDataTests
{
    private const uint ValidAiAction = 0x200000;

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void The_installed_npcs_whose_substitute_container_holds_or_restocks_a_healing_item()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        var data = AreaBarterData.Load(Path.Combine(root, "modules", "Arcanum.dat")).Data!;
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        using var items = new AreaPrototypeItems(ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!);
        static bool Healing(CombatFields? fields) => fields is not null && AreaHealingItems.From("x", fields) is not null;
        var kinds = data.Existing.Select(basic => basic + AreaPrototypeItems.PrototypeOffset).Distinct().Order().Where(prototype => Healing(items.Fields(prototype))).ToArray();
        foreach (var kind in kinds)
        {
            var f = items.Fields(kind)!;
            Console.WriteLine($"healing prototype {kind}: item flags 0x{f.Item!.Flags:X} ai={f.Item.AiAction} charges={f.Item.SpellManaStore} uses={f.Generic!.UsageCountRemaining} bonus={f.Generic.UsageBonus} scripts={string.Join(",", f.Object.ScriptPoints)}");
        }
        bool Restocks(int set) => set != 0 && InventorySourceRules.Read(data.Sources, data.Buy, set, data.Existing.Contains).Set is { } parsed
            && parsed.Items.Any(line => kinds.Contains(line.BasicPrototype + AreaPrototypeItems.PrototypeOffset));
        int npcs = 0, near = 0, holding = 0, restocking = 0, refused = 0, own = 0, ownRestocking = 0, unplaced = 0;
        const int locationSlot = 1, critterFlagsSlot = 36, itemParentSlot = 37, containerSourceSlot = 41, critterSourceSlot = 57, npcSubstituteSlot = 83;
        var catalog = WorldCatalog.Open(stack);
        var prototypes = new Dictionary<int, WorldObject?>();
        long Value(WorldObject item, int slot)
        {
            if (item.Fields.TryGetValue(slot, out var stored)) return stored.Number ?? 0;
            if (item.PrototypeNumber is not { } number) return 0;
            if (!prototypes.TryGetValue(number, out var prototype)) prototypes[number] = prototype = catalog.ReadPrototype(number).Prototype;
            return prototype?.Fields.GetValueOrDefault(slot)?.Number ?? 0;
        }
        // The nearest world area of a main-map object (its location packs x in the low half, y in the high half).
        var areas = WorldAreaTable.Open(stack).Table!.Areas;
        string Town(long at) => areas.Where(area => area.Name.Length > 0 && area.Index != 0).MinBy(area => Math.Max(Math.Abs(area.Location.X - (at & uint.MaxValue)), Math.Abs(area.Location.Y - (at >> 32))))!.Name;
        foreach (var map in catalog.Maps.OrderBy(m => m.Name, StringComparer.Ordinal))
        {
            var objects = catalog.ReadMobiles(map).Objects;
            var held = objects.Where(o => o.Type is >= 5 and <= 14 && o.Fields.GetValueOrDefault(itemParentSlot)?.Fingerprint is not null).ToLookup(o => o.Fields[itemParentSlot].Fingerprint!);
            var containers = objects.Where(o => o.Type == 2).ToLookup(o => o.OwnIdSha256);
            bool Holds(WorldObject holder) => held[holder.OwnIdSha256].Any(item => item.PrototypeNumber is { } number && kinds.Contains(number));
            foreach (var npc in objects.Where(o => o.Type == 16))
            {
                var (ownHolds, ownRestocks) = (Holds(npc), Restocks((int)Value(npc, critterSourceSlot)));
                if (ownHolds) own++;
                if (ownRestocks) ownRestocking++;
                if (npc.Fields.GetValueOrDefault(npcSubstituteSlot)?.Fingerprint is not { } id) continue;
                npcs++;
                if (containers[id].FirstOrDefault() is not { } container) { unplaced++; continue; }
                long n = Value(npc, locationSlot), c = Value(container, locationSlot);
                var distance = Math.Max(Math.Abs((n & uint.MaxValue) - (c & uint.MaxValue)), Math.Abs((n >> 32) - (c >> 32)));
                if (distance <= AreaBarterMerchant.SubstituteRange) near++;
                var (holds, restocks) = (Holds(container), Restocks((int)Value(container, containerSourceSlot)));
                if (!holds && !restocks) continue;
                if (holds) holding++;
                if (restocks) restocking++;
                var usable = AreaAiHost.HealSkillUsable(unchecked((uint)Value(npc, critterFlagsSlot)));
                if (!usable) refused++;
                Console.WriteLine($"{(map.Name == "arcanum1-024-fixed" ? Town(n) : map.Name)}: npc {npc.PrototypeNumber} distance {distance} container source {Value(container, containerSourceSlot)} holds={holds} restocks={restocks} own={ownHolds} ownSource={ownRestocks} usable={usable}");
            }
        }
        var totals = $"substitutes={npcs} near={near} holding={holding} restocking={restocking} refused={refused} unplaced={unplaced} own={own} ownRestocking={ownRestocking}";
        Console.WriteLine(totals);
        // First observation 2026-12-27, ledger R5767-4: sixteen shopkeepers have a healing item among their goods, and none of the two healing prototypes is one of the AI's item entries (goal 40 is not reached with the heal skill).
        Assert.AreEqual("substitutes=55 near=55 holding=16 restocking=16 refused=0 unplaced=0 own=2 ownRestocking=0", totals);
        CollectionAssert.AreEqual(new[] { 15199, 15226 }, kinds);
        Assert.IsFalse(kinds.Any(kind => (items.Fields(kind)!.Item!.Flags & ValidAiAction) != 0));
    }

    [TestMethod, TestCategory("RealData")]
    public void The_shopkeeper_of_a_real_map_finds_the_healing_item_among_its_goods()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        var load = InteriorLoads.Load(root, "wheel clan")!;
        var map = AreaInventoryMap.Build(load.Snapshot, load.Steps!).Map!;
        var inventory = new AreaInventoryHost([map]);
        using var session = ConversationSessionFixture.Create();
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        var combat = new AreaCombatHost(inventory);
        var keepers = map.Seed.Holders.Where(holder => holder.Kind == SessionHolderKind.Npc && combat.SubstituteItems(session, map.RuntimeMap, holder.Entity).Any(item => AreaHealingItems.From(item.Entity, item.Fields) is not null)).ToArray();
        Assert.AreEqual(1, keepers.Length, "one of the map's shopkeepers");
        Assert.IsFalse(combat.NpcItems(session, keepers[0].Entity).Any(item => AreaHealingItems.From(item.Entity, item.Fields) is not null), "it holds none itself");
    }
}
