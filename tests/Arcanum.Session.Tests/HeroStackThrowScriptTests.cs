using Arcanum.Data.Scripts;
using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.InsertItemScriptTests;
using static Arcanum.Session.Tests.InventoryStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-COMBAT-2182 (ledger TW3, QW5): the hero's throw of an ammunition stack or gold pile whose prototype carries a throw script (point 6) runs that script for the stack the split makes; the answer skip default throws nothing and the units stay
// where they were. Setup as HeroAmmoThrowStateTests and HeroGoldThrowStateTests; the scripts, numbers and texts are invented.
[TestClass]
public sealed class HeroStackThrowScriptTests
{
    private const int ThrowScript = 720, RemoveScript = 721;
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;
    private static readonly SessionItemKind Bullets = new(SessionItemType.Ammo, 7059, 3301, 33301);
    private static readonly SessionItemKind GoldPile = new(SessionItemType.Gold, 9076, 3200, 33200);

    private sealed class Host : ISessionItemScriptHost
    {
        public Dictionary<int, ScrProgram> Programs { get; } = new() { [ThrowScript] = Program(C(ScrCatalogue.Action.ReturnRunDefault)), [RemoveScript] = Program(C(ScrCatalogue.Action.SetGlobalFlag, (Number, 3)), C(ScrCatalogue.Action.ReturnSkipDefault)) };
        public ScrSlot? Slot(ScrObjectRef attachee, int point) => null;
        public ScrScriptLookup Script(int number) => Programs.TryGetValue(number, out var program) ? ScrScriptLookup.Of(program) : ScrScriptLookup.Missing;
        public bool GlobalFlag(int index) => throw new InvalidOperationException("the session reads flags itself");
        public int StoryState() => throw new InvalidOperationException("not admitted");
        public bool IsMonsterGenerator(ScrObjectRef attachee) => false;
        public ScrDialogState DialogState(ScrObjectRef attachee) => ScrDialogState.Normal;
        public ScrTrapCheck CheckTrapBeforeUse(ScrObjectRef triggerer, ScrObjectRef attachee) => ScrTrapCheck.NoTrap;
        public bool IsTrapObject(ScrObjectRef attachee) => false;
        public ScrObjectRef? Player() => new ScrObjectRef(Exterior.RuntimeMap, SessionEventKinds.PlayerEntity);
        public ScrObjectRef? Leader(ScrObjectRef critter) => null;
        public bool IsJilted(ScrObjectRef critter) => false;
        public bool IsPc(ScrObjectRef critter) => critter.Code == SessionEventKinds.PlayerEntity;
        public SessionPrintedLine PrintedLine(int script, int line) => new(SessionPrintedLineStatus.Shown, "It hums for the hero.", "line 1");
    }

    // The hero holds a stack of 30 bullets (made:2); both prototypes carry the throw script (the made item inherits it from its prototype).
    private static GameSessionOwner Hero(bool removal = false)
    {
        var owner = HeroStateTests.CreateWith(HeroStateTests.HalfElf(), null);
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, Seed()).Failure);
        var npcStack = owner.AddItemToNpc(owner.Version, "virgil", Bullets, Accept, (1, 30)).Item!;
        Assert.AreEqual("made:2", owner.TakeAmmoFromNpc(owner.Version, "virgil", npcStack, 30, Bullets, Accept).Item);
        // ARC-SCRIPT-2900: with removal the source stack and the hero's gold pile (the prototype of the counter's pile) carry a remove-item script too.
        owner.AttachItemScripts(prototype =>
        {
            var array = new List<SessionPrototypeScript>();
            if (prototype is 7059 or 9076) array.Add(new(SessionScriptPoint.Throw, ThrowScript, 0, 0));
            if (removal && prototype is 7059 || removal && prototype == SessionHeroGrid.GoldPrototype) array.Add(new(SessionScriptPoint.RemoveItem, RemoveScript, 0, 0));
            return array.Count == 0 ? null : array;
        });
        return owner;
    }

    private static CellCoord At(GameSessionOwner owner, int dx) => new(owner.QueryActor().Cell.X + dx, owner.QueryActor().Cell.Y);

    private static SessionHeroThrow Ammo(GameSessionOwner owner, Host? host, int count, params int[] points) =>
        new("made:2", new(Bullets, false, points.Length == 0 ? [SessionScriptPoint.Throw] : points), At(owner, 3)) { Count = count, SplitKind = Bullets, Scripts = host };

    private static SessionHeroThrow Gold(GameSessionOwner owner, Host? host, int count) =>
        new(SessionHeroGrid.GoldEntity, new(SessionHeroGrid.GoldKind, false, [SessionScriptPoint.Throw]), At(owner, 3)) { Count = count, SplitKind = GoldPile, Scripts = host };

    // ARC-SCRIPT-2900 (exe read 0x578EA0 → 0x4658E0/0x464830 → 0x43CCA0 → 0x466E00 → 0x467860): the lift of the whole stack destroys the source and so runs its remove-item script (28) with the hero as the triggerer, before the throw script of the new object; a part runs none.
    [TestMethod]
    public void TheWholeAmmunitionStacksLiftRunsItsRemoveItemScriptBeforeTheThrowScriptOfTheNewStackAndAPartRunsNone()
    {
        using var owner = Hero(removal: true);
        var host = new Host();
        var part = owner.ThrowHeroItem(owner.Version, Ammo(owner, host, 12, SessionScriptPoint.Throw, SessionScriptPoint.RemoveItem));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (part.Disposition, part.Failure), part.Failure.ToString());
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.Throw, "made:3") }, part.Scripts.Select(run => (run.Point, run.Attachee)).ToArray(), "a part of the stack runs no removal");
        Assert.AreNotEqual(true, ReadFlag(owner, 3));
        var whole = owner.ThrowHeroItem(owner.Version, Ammo(owner, host, 18, SessionScriptPoint.Throw, SessionScriptPoint.RemoveItem));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (whole.Disposition, whole.Failure), whole.Failure.ToString());
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.RemoveItem, "made:2"), (SessionScriptPoint.Throw, "made:4") }, whole.Scripts.Select(run => (run.Point, run.Attachee)).ToArray());
        Assert.AreEqual(true, ReadFlag(owner, 3), "the removal's flag write applied");
    }

    [TestMethod]
    public void TheWholeGoldPilesLiftRunsItsRemoveItemScriptWithTheHeroAsTheTriggerer()
    {
        using var owner = Hero(removal: true);
        var host = new Host();
        var all = owner.QueryGold();
        var part = owner.ThrowHeroItem(owner.Version, Gold(owner, host, 3));
        Assert.AreEqual(GameSessionFailure.None, part.Failure, part.Failure.ToString());
        CollectionAssert.AreEqual(new[] { SessionScriptPoint.Throw }, part.Scripts.Select(run => run.Point).ToArray());
        var whole = owner.ThrowHeroItem(owner.Version, Gold(owner, host, all - 3));
        Assert.AreEqual(GameSessionFailure.None, whole.Failure, whole.Failure.ToString());
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.RemoveItem, SessionHeroGrid.GoldEntity), (SessionScriptPoint.Throw, whole.Scripts[1].Attachee) }, whole.Scripts.Select(run => (run.Point, run.Attachee)).ToArray(), "the pile's facts carry no points: its prototype's array does");
        Assert.AreEqual((0, true), (owner.QueryGold(), ReadFlag(owner, 3) == true));
    }

    [TestMethod]
    public void TheWholeGoldPilesRemovalLeavesNoSlotForTheCounterAndADeclinedThrowKeepsTheCoins()
    {
        using var owner = Hero(removal: true);
        var host = new Host();
        host.Programs[RemoveScript] = Program(C(ScrCatalogue.Action.SetLocalFlag, (Number, 1)), C(ScrCatalogue.Action.ReturnSkipDefault));
        var all = owner.QueryGold();
        var thrown = owner.ThrowHeroItem(owner.Version, Gold(owner, host, all));
        Assert.AreEqual(GameSessionFailure.None, thrown.Failure, thrown.Failure.ToString());
        Assert.IsFalse(owner.QueryItemScriptSlots().Any(slot => slot.Entity == SessionHeroGrid.GoldEntity), "the counter's pile keeps no slot a run wrote");
        using var declined = Hero(removal: true);
        var refusing = new Host();
        refusing.Programs[RemoveScript] = host.Programs[RemoveScript];
        refusing.Programs[ThrowScript] = Program(C(ScrCatalogue.Action.ReturnSkipDefault));
        var total = declined.QueryGold();
        var result = declined.ThrowHeroItem(declined.Version, Gold(declined, refusing, total));
        Assert.AreEqual((GameSessionDisposition.Changed, true, total), (result.Disposition, result.ScriptDeclined, declined.QueryGold()));
        Assert.IsFalse(declined.QueryItemScriptSlots().Any(slot => slot.Entity == SessionHeroGrid.GoldEntity));
        Assert.AreEqual(SessionScriptPoint.RemoveItem, result.Scripts[0].Point, "the lift's removal ran before the refused throw script");
    }

    [TestMethod]
    public void TheHeroDroppingAWholeScriptedAmmunitionStackRunsItsRemoveItemScriptAndAPartRunsNone()
    {
        using var owner = Hero(removal: true);
        var host = new Host();
        var part = owner.DropHeroAmmo(owner.Version, "made:2", 10, Bullets, host);
        Assert.AreEqual((GameSessionDisposition.Changed, 0), (part.Disposition, part.Scripts.Count));
        var whole = owner.DropHeroAmmo(owner.Version, "made:2", 20, Bullets, host);
        Assert.AreEqual(GameSessionDisposition.Changed, whole.Disposition, whole.Failure.ToString());
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.RemoveItem, "made:2") }, whole.Scripts.Select(run => (run.Point, run.Attachee)).ToArray());
        Assert.IsTrue(owner.IsItemDestroyed("made:2"));
        using var other = Hero(removal: true);
        var refused = other.DropHeroAmmo(other.Version, "made:2", 30, Bullets);
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, 30), (refused.Disposition, refused.Failure, other.QueryAmmo("made:2")!.Value.Units));
    }

    [TestMethod]
    public void TheThrowScriptRunsForTheStackTheSplitMakesAndTheThrowGoesOn()
    {
        using var owner = Hero();
        var host = new Host();
        host.Programs[ThrowScript] = Program(C(ScrCatalogue.Action.SetGlobalFlag, (Number, 3)), C(ScrCatalogue.Action.SetLocalFlag, (Number, 1)),
            C(ScrCatalogue.Action.PrintLine, (Number, 1), (Number, 6)), C(ScrCatalogue.Action.ReturnRunDefault));
        var result = owner.ThrowHeroItem(owner.Version, Ammo(owner, host, 12));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, false), (result.Disposition, result.Failure, result.ScriptDeclined), result.Failure.ToString());
        var run = result.Scripts.Single();
        Assert.AreEqual((SessionScriptPoint.Throw, "made:3"), (run.Point, run.Attachee), "the script's object is the made stack, not the source");
        Assert.AreEqual(1, result.Messages.Count);
        Assert.AreEqual(true, ReadFlag(owner, 3));
        var shot = result.Shots.Single();
        Assert.AreEqual(("made:3", 18, 12), (owner.QueryThrownShot(shot)!.Value.Item, owner.QueryAmmo("made:2")!.Value.Units, owner.QueryAmmo("made:3")!.Value.Units));
        // The run's own change stays on the thrown stack's slot, copied from its prototype's array.
        Assert.AreEqual(new SessionItemScriptSlot("made:3", SessionScriptPoint.Throw, ThrowScript, 1u << 1, 0), owner.QueryItemScriptSlots().Single());
    }

    [TestMethod]
    public void ASkippedThrowThrowsNothingAndTheUnitsStayInTheStack()
    {
        using var owner = Hero();
        var host = new Host();
        host.Programs[ThrowScript] = Program(C(ScrCatalogue.Action.SetGlobalFlag, (Number, 3)), C(ScrCatalogue.Action.SetLocalFlag, (Number, 1)), C(ScrCatalogue.Action.ReturnSkipDefault));
        var (draws, revision) = (owner.QueryRandom().Draws, owner.Version.Revision);
        var result = owner.ThrowHeroItem(owner.Version, Ammo(owner, host, 12));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, true), (result.Disposition, result.Failure, result.ScriptDeclined));
        Assert.AreEqual(0, result.Shots.Count, "nothing flies");
        Assert.AreEqual(30, owner.QueryAmmo("made:2")!.Value.Units, "the stack is whole");
        Assert.IsNull(owner.QueryAmmo("made:3"), "no new stack was made");
        Assert.AreEqual(0, owner.QueryItemScriptSlots().Count, "the slot the run wrote for the never-made stack is dropped");
        Assert.AreEqual(true, ReadFlag(owner, 3), "the run's global change stays");
        Assert.AreEqual(draws, owner.QueryRandom().Draws, "no roll was made");
        Assert.AreEqual(revision + 3, owner.Version.Revision, "the lift, the units given back, the run's commit (ARC-SCRIPT-4611: the lift is made before the script runs)");
        Assert.AreEqual(0, owner.QueryPlacedItems().Count);
    }

    // ARC-COMBAT-2413 (TW3, QW5; exe 0x578EA0, 0x4658E0, 0x466640): the lift of the whole stack destroys the source and makes a new object, which the give-back finds no stack to merge into, so the list's stack has a new entity.
    [TestMethod]
    public void ASkippedThrowOfTheWholeStackLeavesTheMadeStackWithItsSlotInThePlaceOfTheSource()
    {
        using var owner = Hero();
        var host = new Host();
        host.Programs[ThrowScript] = Program(C(ScrCatalogue.Action.SetLocalFlag, (Number, 1)), C(ScrCatalogue.Action.ReturnSkipDefault));
        var (draws, revision) = (owner.QueryRandom().Draws, owner.Version.Revision);
        var sourceCell = owner.QueryHeroGrid().Items.Single(item => item.Entity == "made:2");
        var result = owner.ThrowHeroItem(owner.Version, Ammo(owner, host, 30));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, true, 0), (result.Disposition, result.Failure, result.ScriptDeclined, result.Shots.Count));
        Assert.IsTrue(owner.IsItemDestroyed("made:2"), "the lift destroyed the source");
        Assert.IsNull(owner.QueryAmmo("made:2"));
        Assert.AreEqual(30, owner.QueryAmmo("made:3")!.Value.Units, "the units are in the made stack");
        Assert.AreEqual("made:3", owner.QueryMadeItems().Last().Entity, "appended to the list's end");
        Assert.AreEqual(sourceCell.Slot, owner.QueryHeroGrid().Items.Single(item => item.Entity == "made:3").Slot, "and takes the first free cell, the one the source frees (it lay on the first-fit cell)");
        Assert.IsFalse(owner.QueryHeroGrid().Items.Any(item => item.Entity == "made:2"));
        Assert.AreEqual(new SessionItemScriptSlot("made:3", SessionScriptPoint.Throw, ThrowScript, 1u << 1, 0), owner.QueryItemScriptSlots().Single(), "the slot the run wrote stays with the made stack and the source's is gone");
        Assert.AreEqual(draws, owner.QueryRandom().Draws);
        Assert.IsTrue(owner.Version.Revision > revision);
    }

    [TestMethod]
    public void ACallTheScriptSchedulesStaysWithTheMadeStackOfAWholeStackSkip()
    {
        using var owner = Hero();
        var host = new Host();
        host.Programs[ThrowScript] = Schedule(ScrCatalogue.Action.ReturnSkipDefault);
        Assert.IsTrue(owner.ThrowHeroItem(owner.Version, Ammo(owner, host, 30)).ScriptDeclined);
        Assert.AreEqual("made:3", owner.QueryScriptCalls().Single().Call.Attachee?.Entity);
    }

    [TestMethod]
    public void AWholeStackSkipLeavesNothingForTheNextMadeItemAndKeepsTheStackInTheList()
    {
        using var owner = Hero();
        var host = new Host();
        host.Programs[ThrowScript] = Program(C(ScrCatalogue.Action.ReturnSkipDefault));
        Assert.IsTrue(owner.ThrowHeroItem(owner.Version, Ammo(owner, host, 30)).ScriptDeclined);
        // The made stack is the one stack now: throwing it again (a new entity for the units' flying stack) works from it.
        host.Programs[ThrowScript] = Program(C(ScrCatalogue.Action.ReturnRunDefault));
        var again = owner.ThrowHeroItem(owner.Version, new("made:3", new(Bullets, false, [SessionScriptPoint.Throw]), At(owner, 3)) { Count = 10, SplitKind = Bullets, Scripts = host });
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, 20), (again.Disposition, again.Failure, owner.QueryAmmo("made:3")!.Value.Units));
        Assert.AreEqual("made:4", again.Scripts.Single().Attachee);
    }

    [TestMethod]
    public void TheGoldPilesThrowScriptRunsForTheCoinsItemAndASkipKeepsTheCoins()
    {
        using var owner = Hero();
        var host = new Host();
        var thrown = owner.ThrowHeroItem(owner.Version, Gold(owner, host, 100));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (thrown.Disposition, thrown.Failure));
        Assert.AreEqual(("made:3", 285), (thrown.Scripts.Single().Attachee, owner.QueryGold()), "the coins are an item of their own for the script");
        Assert.AreEqual(1, thrown.Shots.Count);

        using var kept = Hero();
        var skipping = new Host();
        skipping.Programs[ThrowScript] = Program(C(ScrCatalogue.Action.ReturnSkipDefault));
        var result = kept.ThrowHeroItem(kept.Version, Gold(kept, skipping, 100));
        Assert.AreEqual((GameSessionDisposition.Changed, true, 385, 0), (result.Disposition, result.ScriptDeclined, kept.QueryGold(), result.Shots.Count));
        Assert.IsNull(kept.QueryAmmo("made:3"));
        Assert.IsFalse(kept.QueryHeroKit().Any(item => item.Entity == "made:3"));
    }

    // ARC-COMBAT-2424 (TW3, QW5; exe 0x464830, 0x464970, 0x4617F0, 0x466640): the lift of the whole gold pile destroys it and makes a new gold object that merges into no pile, so the give-back takes the first cell it fits.
    // The pile keeps its one counter entity (Steamwoven difference, no installed gold carries a throw script, TW7).
    [TestMethod]
    public void ASkippedThrowOfTheWholeGoldPileRefitsThePileAtTheFirstFreeCellAndKeepsTheCoins()
    {
        using var owner = Hero();
        var host = new Host();
        host.Programs[ThrowScript] = Program(C(ScrCatalogue.Action.SetLocalFlag, (Number, 1)), C(ScrCatalogue.Action.ReturnSkipDefault));
        var firstFit = owner.QueryHeroGrid().Items.Single(item => item.Entity == SessionHeroGrid.GoldEntity).Slot;
        Assert.AreEqual(GameSessionDisposition.Changed, owner.MoveHeroItem(owner.Version, SessionHeroGrid.GoldEntity, 100, new(SessionHeroGrid.GoldKind, false, []), Accept).Disposition);
        Assert.AreNotEqual(firstFit, owner.QueryHeroGrid().Items.Single(item => item.Entity == SessionHeroGrid.GoldEntity).Slot, "the pile lies away from the first fit");
        var (draws, revision, coins) = (owner.QueryRandom().Draws, owner.Version.Revision, owner.QueryGold());
        var result = owner.ThrowHeroItem(owner.Version, Gold(owner, host, coins));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, true, 0), (result.Disposition, result.Failure, result.ScriptDeclined, result.Shots.Count));
        Assert.AreEqual(coins, owner.QueryGold(), "every coin is back");
        Assert.AreEqual(firstFit, owner.QueryHeroGrid().Items.Single(item => item.Entity == SessionHeroGrid.GoldEntity).Slot, "the new gold object takes the first cell it fits");
        Assert.AreEqual(0, owner.QueryItemScriptSlots().Count, "the slot written for the never-made object is dropped (the pile keeps no slots)");
        Assert.AreEqual(draws, owner.QueryRandom().Draws);
        Assert.IsTrue(owner.Version.Revision > revision);
    }

    [TestMethod]
    public void ASkippedThrowOfPartOfTheGoldPileLeavesThePilesCell()
    {
        using var owner = Hero();
        var host = new Host();
        host.Programs[ThrowScript] = Program(C(ScrCatalogue.Action.ReturnSkipDefault));
        Assert.AreEqual(GameSessionDisposition.Changed, owner.MoveHeroItem(owner.Version, SessionHeroGrid.GoldEntity, 100, new(SessionHeroGrid.GoldKind, false, []), Accept).Disposition);
        Assert.IsTrue(owner.ThrowHeroItem(owner.Version, Gold(owner, host, owner.QueryGold() - 1)).ScriptDeclined);
        Assert.AreEqual(100, owner.QueryHeroGrid().Items.Single(item => item.Entity == SessionHeroGrid.GoldEntity).Slot, "the units merge back into the pile that remains");
    }

    [TestMethod]
    public void ARunTheSessionCannotApplyEndsTheThrowAfterTheLift()
    {
        using var owner = Hero();
        var host = new Host();
        // An effect the session has no rule for: the run cannot be applied, so nothing of the move is (ARC-SCRIPT-3527: a command outside the set would only fail its line).
        host.Programs[ThrowScript] = Program(C(ScrCatalogue.Action.SetGlobalFlag, (Number, 3)), C(ScrCatalogue.Action.AddEffect, ((byte)0, 0), (Number, 50), (Number, 5)), C(ScrCatalogue.Action.ReturnRunDefault));
        var revision = owner.Version.Revision;
        var result = owner.ThrowHeroItem(owner.Version, Ammo(owner, host, 12));
        // ARC-SCRIPT-4611 (IAD4): the units were lifted before the script ran; the failing run ends the throw and what it collected is not applied.
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.ItemScriptUnsupported), (result.Disposition, result.Failure));
        Assert.AreEqual(false, ReadFlag(owner, 3) == true);
        Assert.IsTrue(owner.Version.Revision > revision);
    }

    [TestMethod]
    public void AStackThrowRefusesWithoutAHost()
    {
        using var owner = Hero();
        Assert.AreEqual(GameSessionFailure.ItemScriptUnsupported, owner.ThrowHeroItem(owner.Version, Ammo(owner, null, 5)).Failure, "no host: as before");
        Assert.AreEqual(30, owner.QueryAmmo("made:2")!.Value.Units);
    }

    // ARC-SCRIPT-2855 (TQ19, 0x466640): a split stack whose throw script refuses is given back by a merge, which runs the insert-item script (21) on the incoming stack, the hero as the triggerer, before it is destroyed.
    private const int InsertScript = 721;

    [TestMethod]
    public void ADeclinedStackThrowRunsTheInsertItemScriptOnTheIncomingSplitStack()
    {
        using var owner = Hero();
        owner.AttachItemScripts(prototype => prototype is 7059 ? [new(SessionScriptPoint.Throw, ThrowScript, 0, 0), new(SessionScriptPoint.InsertItem, InsertScript, 0, 0)] : null);
        var host = new Host();
        host.Programs[ThrowScript] = Program(C(ScrCatalogue.Action.ReturnSkipDefault));
        host.Programs[InsertScript] = Program(C(ScrCatalogue.Action.SetGlobalFlag, (Number, 3)), C(ScrCatalogue.Action.ReturnRunDefault));
        var declined = owner.ThrowHeroItem(owner.Version, Ammo(owner, host, 12, SessionScriptPoint.Throw, SessionScriptPoint.InsertItem));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, true), (declined.Disposition, declined.Failure, declined.ScriptDeclined));
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.Throw, "made:3"), (SessionScriptPoint.InsertItem, "made:3") }, declined.Scripts.Select(run => (run.Point, run.Attachee)).ToArray());
        Assert.AreEqual((30, true), (owner.QueryAmmo("made:2")!.Value.Units, ReadFlag(owner, 3) == true), "the units merged back and the insert script's flag applied");
        Assert.IsNull(owner.QueryAmmo("made:3"));
    }

    // A call the throw script schedules on its own item (call script in, the triggerer the hero, the attachee the item).
    private static ScrProgram Schedule(int outcome) => Program(C(ScrCatalogue.Action.CallScriptIn, (Number, ThrowScript), (Number, 3), (0, 0), (1, 0), (Number, 15)), C(outcome));

    [TestMethod]
    public void ACallTheScriptSchedulesOnTheLiftedStackStaysAndTheStackThatFliesKeepsIt()
    {
        using var skipped = Hero();
        var host = new Host();
        host.Programs[ThrowScript] = Schedule(ScrCatalogue.Action.ReturnSkipDefault);
        Assert.IsTrue(skipped.ThrowHeroItem(skipped.Version, Ammo(skipped, host, 12)).ScriptDeclined);
        Assert.AreEqual(1, skipped.QueryScriptCalls().Count, "the lifted stack exists when its script runs (ARC-SCRIPT-4611: the lift is made first), so its call stands");
        // The give-back merges the lifted stack away: the call names a destroyed object (dropped when due), and no later item takes its entity.
        Assert.IsTrue(skipped.IsItemDestroyed("made:3"));

        using var thrown = Hero();
        host.Programs[ThrowScript] = Schedule(ScrCatalogue.Action.ReturnRunDefault);
        Assert.AreEqual(1, thrown.ThrowHeroItem(thrown.Version, Ammo(thrown, host, 12)).Shots.Count);
        Assert.AreEqual("made:3", thrown.QueryScriptCalls().Single().Call.Attachee?.Entity, "the thrown stack keeps its call");
    }
}
