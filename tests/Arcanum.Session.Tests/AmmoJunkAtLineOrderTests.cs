using Arcanum.Data.Scripts;
using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.InsertItemScriptTests;
using static Arcanum.Session.Tests.InventoryStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-SCRIPT-4519 (ledger IAT41; exe 0x4658E0, 0x464830, 0x578EA0, 0x463540): over a host that applies at a line the remove-item script (28) of an ammunition stack a spend empties or the hero drops whole,
// and of the one item a junk pile releases, runs at its line while the stack still holds its units (or the pile still stands), and only then is the stack deleted and the new stack made (or the pile
// destroyed and the item dropped). The probe reads the session at the line; this host answers AppliesAtLine but applies no effect group itself (the real host does, in AreaAmmoJunkAtLineTests). Synthetic seeds, invented script numbers.
[TestClass]
public sealed class AmmoJunkAtLineOrderTests
{
    private const int RemoveScript = 701;
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;
    private static readonly SessionItemKind Bullets = new(SessionItemType.Ammo, 7059, 3301, 33301);
    private static readonly CellCoord There = new(120, 210);

    // A host that answers AppliesAtLine; its removal script prints one line, and the probe is called when that line is asked.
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
        public Action Probe { get; set; }
        public int Lines { get; private set; }
        public SessionPrintedLine PrintedLine(int script, int line) { Lines++; Probe(); return _inner.PrintedLine(script, line); }
        public SessionPrintedLine PrintedLineForNpc(int script, int line) { Lines++; Probe(); return _inner.PrintedLineForNpc(script, line); }
        public bool AppliesAtLine(int map) => true;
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

    // The hero holds a scripted ammunition stack of 30 (made by a take from the NPC's list: the prototype's script attaches to the made stack).
    private static GameSessionOwner AmmoHero()
    {
        var owner = GameSessionOwner.Create(Descriptor() with { Hero = HeroStateTests.HalfElf() }).Owner!;
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, Seed()).Failure);
        var npcStack = owner.AddItemToNpc(owner.Version, "virgil", Bullets, Accept, (1, 30)).Item!;
        Assert.AreEqual("made:2", owner.TakeAmmoFromNpc(owner.Version, "virgil", npcStack, 30, Bullets, Accept).Item);
        owner.AttachItemScripts(prototype => prototype == Bullets.Prototype ? new SessionPrototypeScript[] { new(SessionScriptPoint.RemoveItem, RemoveScript, 0, 0) } : null);
        return owner;
    }

    private sealed record Seen(bool Destroyed, int? Units, int PlacedStacks);

    private static Seen Look(GameSessionOwner owner, string stack) =>
        new(owner.IsItemDestroyed(stack), owner.QueryAmmo(stack)?.Units, owner.QueryPlacedItems().Count(placed => placed.Kind == Bullets));

    [TestMethod]
    public void A_spend_that_empties_the_heros_scripted_stack_runs_28_while_the_stack_holds_its_units_and_deletes_it_after()
    {
        using var owner = AmmoHero();
        var seen = new List<Seen>();
        var host = new LineHost(owner, () => seen.Add(Look(owner, "made:2")), "made:2");
        var part = owner.SpendAmmo(owner.Version, SessionAmmoHolder.Hero, 1, 10, host);
        Assert.AreEqual((GameSessionDisposition.Changed, false, 0), (part.Disposition, part.Removed, host.Lines), "a part empties nothing: no 28");
        Assert.AreEqual(20, owner.QueryAmmo("made:2")!.Value.Units);
        var spent = owner.SpendAmmo(owner.Version, SessionAmmoHolder.Hero, 1, 20, host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, true),(spent.Disposition, spent.Failure, spent.Removed));
        CollectionAssert.AreEqual(new[] { new Seen(false, 20, 0) }, seen, "at the line the stack still stands with its full count and nothing was made");
        Assert.IsTrue(owner.IsItemDestroyed("made:2"), "deleted after the run");
        Assert.AreEqual(0, owner.QueryPlacedItems().Count(placed => placed.Kind == Bullets), "a spend makes no stack");
    }

    [TestMethod]
    public void A_spend_that_empties_an_npcs_scripted_stack_runs_28_at_its_line_before_the_stack_is_deleted()
    {
        using var owner = GameSessionOwner.Create(Descriptor() with { Hero = HeroStateTests.HalfElf() }).Owner!;
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, new(
            [new("merchant", SessionHolderKind.Npc, false, true, [], ["darts"])],
            [new("darts", Facts(SessionItemType.Ammo, 3301, quantity: 8, scripts: SessionScriptPoint.RemoveItem) with { AmmoType = 1 }, null)])).Failure);
        var seen = new List<bool>();
        var host = new LineHost(owner, () => seen.Add(owner.IsItemDestroyed("darts")), "darts");
        var spent = owner.SpendAmmo(owner.Version, new("merchant"), 1, 8, host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, true),(spent.Disposition, spent.Failure, spent.Removed));
        CollectionAssert.AreEqual(new[] { false }, seen, "the line ran while the stack was still there");
        Assert.IsTrue(owner.IsItemDestroyed("darts"));
        Assert.AreEqual(1, spent.Scripts.Count(run => run.Point == SessionScriptPoint.RemoveItem));
    }

    [TestMethod]
    public void A_whole_stack_drop_runs_28_at_its_line_before_the_stack_is_deleted_and_the_new_stack_is_made_after_it()
    {
        using var owner = AmmoHero();
        var seen = new List<Seen>();
        var host = new LineHost(owner, () => seen.Add(Look(owner, "made:2")), "made:2");
        var part = owner.DropHeroAmmo(owner.Version, "made:2", 10, Bullets, host);
        Assert.AreEqual((GameSessionDisposition.Changed, 0), (part.Disposition, host.Lines), "a part drop runs no 28");
        var dropped = owner.DropHeroAmmo(owner.Version, "made:2", 20, Bullets, host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (dropped.Disposition, dropped.Failure));
        CollectionAssert.AreEqual(new[] { new Seen(false, 20, 1) }, seen, "at the line the source still holds its units; the only placed stack is the part dropped before");
        Assert.IsTrue(owner.IsItemDestroyed("made:2"), "the source is deleted after the run");
        var placed = owner.QueryPlacedItems().Where(item => item.Kind == Bullets).ToArray();
        Assert.AreEqual(2, placed.Length, "the new stack of the whole drop is made after the run");
        Assert.AreEqual(20, owner.QueryAmmo(dropped.Item!)!.Value.Units, "the new stack holds the dropped count");
    }

    // Two seed items the hero picks up and drops on one cell (a pile of two): the apple (scripted) and the cup; the cup is taken out, so the close releases the apple.
    private static GameSessionOwner PileOwner()
    {
        var owner = GameSessionOwner.Create(Descriptor() with { Hero = HeroStateTests.HalfElf() }).Owner!;
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, new(
            [new("npc", SessionHolderKind.Npc, false, false, [], [])],
            [
                new SessionSeedItem("apple", Facts(SessionItemType.Food, 3600, scripts: SessionScriptPoint.RemoveItem), new CellCoord(90, 200)),
                new SessionSeedItem("cup", Facts(SessionItemType.Generic, 5650), new CellCoord(91, 200)),
            ])).Failure);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PickUpItem(owner.Version, "apple", Accept).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PickUpItem(owner.Version, "cup", Accept).Disposition);
        owner.PlaceHeroItem("cup", There);
        owner.PlaceHeroItem("apple", There);
        Assert.AreEqual(2, owner.QueryJunkPiles().Single().Items.Count);
        return owner;
    }

    private sealed record PileSeen(int Piles, int PileItems, int OnGround, int Decays);

    private static PileSeen LookPile(GameSessionOwner owner) => new(owner.QueryJunkPiles().Count, owner.QueryJunkPiles().Sum(pile => pile.Items.Count),
        owner.QueryMapInventory(Exterior)!.Ground.Count(ground => ground.Item.Entity == "apple"), owner.QueryItemDecays().Count(decay => decay.Entity == "apple"));

    [TestMethod]
    public void The_loot_windows_close_runs_the_released_items_28_at_its_line_with_the_pile_standing_then_destroys_it_and_drops_the_item()
    {
        using var owner = PileOwner();
        var seen = new List<PileSeen>();
        var host = new LineHost(owner, () => seen.Add(LookPile(owner)), "apple");
        owner.StandingItemScripts = () => host;
        Assert.AreEqual(GameSessionDisposition.Changed, owner.LootItem(owner.Version, "junk:1", "cup", Accept).Disposition);
        var closed = owner.CloseJunkPile(owner.Version, "junk:1");
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (closed.Disposition, closed.Failure));
        Assert.AreEqual(1, seen.Count);
        Assert.AreEqual(1, seen[0].Piles, "the pile is not gone before 28");
        Assert.AreEqual(1, seen[0].PileItems, "the item is still in the pile's list: nothing is dropped yet");
        Assert.AreEqual(0, seen[0].OnGround, "the item is dropped after the run");
        Assert.AreEqual(0, owner.QueryJunkPiles().Count);
        Assert.AreEqual(("apple", There), owner.QueryMapInventory(Exterior)!.Ground.Select(ground => (ground.Item.Entity, ground.Cell)).Single(), "dropped again on the pile's cell");
        Assert.AreEqual(1, owner.QueryItemDecays().Count(decay => decay.Entity == "apple"), "with a new decay");
    }

    [TestMethod]
    public void A_decay_that_dissolves_a_pile_runs_the_released_items_28_at_its_line_before_the_pile_is_destroyed_through_the_passs_host()
    {
        using var owner = PileOwner();
        var seen = new List<PileSeen>();
        var host = new LineHost(owner, () => seen.Add(LookPile(owner)), "apple");
        Assert.AreEqual(ClockMutationDisposition.Changed, owner.AdvanceGameTime(owner.QueryClockSnapshot().Token, ItemDecayRules.DelayMs, ClockAdvanceReason.OrdinaryAdvance).Disposition);
        owner.ProcessEvents(new World(host));
        Assert.AreEqual(1, seen.Count, "the line ran once");
        Assert.AreEqual(1, seen[0].Piles, "the pile is not gone before 28");
        Assert.AreEqual(0, seen[0].OnGround, "the item is dropped after the run");
        Assert.AreEqual(0, owner.QueryJunkPiles().Count);
        Assert.AreEqual("apple", owner.QueryMapInventory(Exterior)!.Ground.Single().Item.Entity);
    }

    private sealed class World(ISessionItemScriptHost host) : ISessionLootWindowWorld
    {
        public bool LootWindowShowsContainer => false;
        public LifeFacts? CritterFacts(SessionMapId map, string entity) => null;
        public ISessionItemScriptHost? ItemScriptHost => host;
    }
}
