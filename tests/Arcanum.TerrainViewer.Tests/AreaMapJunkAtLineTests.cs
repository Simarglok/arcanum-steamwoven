using Arcanum.Data.Area;
using Arcanum.Data.Scripts;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Locks;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-4530 (ledger IAT41; exe 0x463540 → 0x467860): the remove-item run (28) of the one item a junk pile of the map's data releases (the loot window's close, an NPC's pickup from it) with the shown map's use host answering.
/// The item's script attachment is its map row's (script 950 adjusts the hero's alignment by -200 and then reads it, setting the flag when it reads 100): the adjust applies at its line (once, nothing collected), the later read sees it, and the
/// pile is destroyed and the item dropped only after the run. On main the run was planned: the adjust was collected and the read refused.</summary>
public sealed partial class AreaWorldObjectScriptTests
{
    private const string PileRag = "pile-rag", PileBone = "pile-bone";
    private static readonly CellCoord MapPileCell = new(120, 210);

    private static SessionObjectTarget MapPile() => new(new(1), "pile", new SessionObjectBaseline
    {
        Kind = DamageableObjectKind.Container, Points = 6, Material = ObjectMaterial.Cloth, JunkPile = true, Cell = MapPileCell,
        Openable = new SessionOpenableBaseline(OpenableKind.Container, 0, 0, 0, true),
    });

    // A junk pile of the map's data holding a rag (the row's remove-item script 950) and a bone, and an NPC; the shown map's use host over a session on map 1.
    private static (GameSessionOwner Session, AreaItemScriptHost Items) MapPileOfTwo(ScriptContent content)
    {
        var session = HeroAt(HeroAlignmentStart);
        var map = new AreaInventoryMap(1,
            new SessionMapInventorySeed([new SessionSeedHolder("pile", SessionHolderKind.Container, false, false, [], [PileRag, PileBone]), new SessionSeedHolder("npc", SessionHolderKind.Npc, false, false, [], [])],
                [new SessionSeedItem(PileRag, new SessionItemFacts(new SessionItemKind(SessionItemType.Generic, 5651, 7031, 35651), 1, 0, 0, null, [SessionScriptPoint.RemoveItem]), null),
                 new SessionSeedItem(PileBone, new SessionItemFacts(new SessionItemKind(SessionItemType.Generic, 5652, 7032, 35652), 1, 0, 0, null, []), null)]),
            new Dictionary<string, AreaObjectRecord> { ["pile"] = ItemRow(6, 4), ["npc"] = ItemRow(7, NpcType), [PileRag] = ItemRow(8, GenericType, (SessionScriptPoint.RemoveItem, 950)), [PileBone] = ItemRow(9, GenericType) });
        AreaUseScriptHost host = null!;
        var items = new AreaItemScriptHost(session, [map], content, shownScripts: () => host);
        host = new AreaUseScriptHost(session, 1, [], [], content, World()) { ItemScripts = items };
        Assert.AreEqual(GameSessionDisposition.Changed, session.AttachMapInventory(new(1), map.Seed).Disposition);
        session.StandingItemScripts = () => items;
        return (session, items);
    }

    private static void AssertMapPileGone(GameSessionOwner session)
    {
        Assert.AreEqual(SessionObjectCondition.Destroyed, session.QueryObject(MapPile()).Condition, "the pile went after the run");
        Assert.AreEqual(PileRag, session.QueryMapInventory(new(1))!.Ground.Single(ground => ground.Item.Entity == PileRag).Item.Entity, "the item is dropped after it");
    }

    [TestMethod]
    public void A_map_junk_pile_closed_with_one_item_left_runs_its_remove_item_at_its_lines_before_the_pile_is_destroyed()
    {
        WithContent(content =>
        {
            var (session, items) = MapPileOfTwo(content);
            using var _ = session;
            Assert.AreEqual(GameSessionDisposition.Changed, session.LootItem(session.Version, "pile", PileBone, AcceptInsert).Disposition);
            var closed = session.CloseMapJunkPile(session.Version, MapPile());
            AssertEmptiedAtLine(session, items, 1, closed.Disposition, closed.Failure, 0);
            AssertMapPileGone(session);
        });
    }

    [TestMethod]
    public void An_npcs_pickup_that_leaves_one_item_in_a_map_junk_pile_runs_its_remove_item_at_its_lines_before_the_pile_is_destroyed()
    {
        WithContent(content =>
        {
            var (session, items) = MapPileOfTwo(content);
            using var _ = session;
            var picked = session.PickUpItemByNpc(session.Version, "npc", PileBone, AcceptInsert, MapPile(), items);
            AssertEmptiedAtLine(session, items, 1, picked.Disposition, picked.Failure, picked.Scripts.Sum(run => run.Run.Effects.States.Count));
            AssertMapPileGone(session);
        });
    }
}
