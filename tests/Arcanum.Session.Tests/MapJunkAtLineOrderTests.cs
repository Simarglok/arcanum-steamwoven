using Arcanum.Data.Scripts;
using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Locks;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.InsertItemScriptTests;
using static Arcanum.Session.Tests.InventoryStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-SCRIPT-4530 (ledger IAT41; exe 0x463540 → 0x467860): over a host that applies at a line the remove-item script (28) of the one item a junk pile of the map's data releases (the loot window's close, an NPC's pickup from it) runs at its
// line while the pile still stands and the item is still in it, and only then is the pile destroyed and the item dropped on its cell. The map pile's items take their slot from a map row (the seed's container list). The host answers
// applies no effect group itself, so these pin the session's own state at the line; the effects applied at the line, which fail on a planned run, are in the viewer tests (AreaMapJunkAtLineTests). Synthetic seeds, invented script number.
[TestClass]
public sealed class MapJunkAtLineOrderTests
{
    private const int RemoveScript = 703;
    private static readonly CellCoord PileCell = new(120, 210);
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;

    // A host whose removal script prints one line, and the probe is called when that line is asked.
    private sealed class LineHost : ISessionItemScriptHost
    {
        private readonly RemoveItemScriptTests.Host _inner;
        public LineHost(GameSessionOwner owner, Action probe, params string[] scripted)
        {
            _inner = new(owner);
            foreach (var item in scripted) _inner.Slots[(item, SessionScriptPoint.RemoveItem)] = RemoveScript;
            _inner.Programs[RemoveScript] = Program(C(ScrCatalogue.Action.PrintLine, (Number, 1), (Number, 6)), C(ScrCatalogue.Action.ReturnRunDefault));
            Probe = probe;
        }
        public Action Probe { get; }
        public int Lines { get; private set; }
        public SessionPrintedLine PrintedLine(int script, int line) { Lines++; Probe(); return _inner.PrintedLine(script, line); }
        public SessionPrintedLine PrintedLineForNpc(int script, int line) { Lines++; Probe(); return _inner.PrintedLineForNpc(script, line); }
        public ScrSlot? Slot(ScrObjectRef attachee, int point) => _inner.Slot(attachee, point);
        public ScrScriptLookup Script(int number) => _inner.Script(number);
        public bool GlobalFlag(int index) => _inner.GlobalFlag(index);
        public int StoryState() => _inner.StoryState();
        public bool IsMonsterGenerator(ScrObjectRef attachee) => _inner.IsMonsterGenerator(attachee);
        public ScrDialogState DialogState(ScrObjectRef attachee) => _inner.DialogState(attachee);
        public ScrTrapCheck CheckTrapBeforeUse(ScrObjectRef triggerer, ScrObjectRef attachee) => _inner.CheckTrapBeforeUse(triggerer, attachee);
        public bool IsTrapObject(ScrObjectRef attachee) => _inner.IsTrapObject(attachee);
        public ScrObjectRef? Player() => _inner.Player();
        public ScrObjectRef? Leader(ScrObjectRef critter) => _inner.Leader(critter);
        public bool IsJilted(ScrObjectRef critter) => _inner.IsJilted(critter);
        public bool IsPc(ScrObjectRef critter) => _inner.IsPc(critter);
    }

    private static GameSessionOwner Owner(bool stone = false)
    {
        var owner = GameSessionOwner.Create(Descriptor() with { Hero = HeroStateTests.HalfElf() }).Owner!;
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, new(
            [new("npc", SessionHolderKind.Npc, false, false, [], []), new("pile", SessionHolderKind.Container, false, false, [], ["rag", "bone"])],
            [
                new SessionSeedItem("rag", Facts(SessionItemType.Generic, 5651, scripts: SessionScriptPoint.RemoveItem), null),
                new SessionSeedItem("bone", Facts(SessionItemType.Generic, 5652), null),
                .. stone ? [new SessionSeedItem("stone", Facts(SessionItemType.Generic, 5653), PileCell)] : Array.Empty<SessionSeedItem>(),
            ])).Failure);
        return owner;
    }

    private static SessionObjectTarget MapPile() => new(Exterior, "pile", new SessionObjectBaseline
    {
        Kind = DamageableObjectKind.Container, Points = 6, Material = ObjectMaterial.Cloth, JunkPile = true, Cell = PileCell,
        Openable = new SessionOpenableBaseline(OpenableKind.Container, 0, 0, 0, true),
    });

    private sealed record Seen(SessionObjectCondition Condition, int RagOnGround, int RagDecays);

    private static Seen Look(GameSessionOwner owner) => new(owner.QueryObject(MapPile()).Condition,
        owner.QueryMapInventory(Exterior)!.Ground.Count(ground => ground.Item.Entity == "rag"), owner.QueryItemDecays().Count(decay => decay.Entity == "rag"));

    private static void AssertAfter(GameSessionOwner owner)
    {
        Assert.AreEqual(SessionObjectCondition.Destroyed, owner.QueryObject(MapPile()).Condition);
        Assert.AreEqual(("rag", PileCell), owner.QueryMapInventory(Exterior)!.Ground.Select(ground => (ground.Item.Entity, ground.Cell)).Single(ground => ground.Item1 == "rag"), "dropped again on the pile's cell");
        Assert.AreEqual(1, owner.QueryItemDecays().Count(decay => decay.Entity == "rag"), "with a new decay");
    }

    [TestMethod]
    public void The_loot_windows_close_of_a_map_pile_runs_the_released_items_28_at_its_line_with_the_pile_standing_then_destroys_it_and_drops_the_item()
    {
        using var owner = Owner();
        Assert.AreEqual(GameSessionFailure.None, owner.LootItem(owner.Version, "pile", "bone", Accept).Failure);
        var seen = new List<Seen>();
        var host = new LineHost(owner, () => seen.Add(Look(owner)), "rag");
        owner.StandingItemScripts = () => host;
        var closed = owner.CloseMapJunkPile(owner.Version, MapPile());
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (closed.Disposition, closed.Failure));
        CollectionAssert.AreEqual(new[] { new Seen(SessionObjectCondition.Whole, 0, 0) }, seen, "at the line the pile stands and the item is not dropped yet");
        AssertAfter(owner);
    }

    [TestMethod]
    public void An_npcs_pickup_that_leaves_one_item_in_a_map_pile_runs_the_released_items_28_at_its_line_before_the_pile_is_destroyed()
    {
        using var owner = Owner();
        var seen = new List<Seen>();
        var host = new LineHost(owner, () => seen.Add(Look(owner)), "rag");
        var picked = owner.PickUpItemByNpc(owner.Version, "npc", "bone", Accept, MapPile(), host);
        Assert.AreEqual(GameSessionDisposition.Changed, picked.Disposition, picked.Failure.ToString());
        CollectionAssert.AreEqual(new[] { new Seen(SessionObjectCondition.Whole, 0, 0) }, seen, "at the line the pile stands and the item is not dropped yet");
        AssertAfter(owner);
    }

    [TestMethod]
    public void A_line_that_takes_the_released_item_leaves_it_with_the_hero_and_out_of_a_new_pile()
    {
        using var owner = Owner(stone: true);
        Assert.AreEqual(GameSessionFailure.None, owner.LootItem(owner.Version, "pile", "bone", Accept).Failure);
        var taken = false;
        LineHost? host = null;
        host = new(owner, () =>
        {
            if (taken) return;
            taken = true;
            Assert.AreEqual(GameSessionDisposition.Changed, owner.LootItem(owner.Version, "pile", "rag", Accept, host).Disposition);
        }, "rag");
        owner.StandingItemScripts = () => host;
        Assert.AreEqual(GameSessionDisposition.Changed, owner.CloseMapJunkPile(owner.Version, MapPile()).Disposition);
        Assert.IsTrue(taken);
        Assert.IsTrue(owner.QueryPcInventory().Any(item => item.Entity == "rag"));
        Assert.AreEqual(0, owner.QueryJunkPiles().Count, "the stone lies alone");
        Assert.AreEqual(0, owner.QueryItemDecays().Count);
    }
}
