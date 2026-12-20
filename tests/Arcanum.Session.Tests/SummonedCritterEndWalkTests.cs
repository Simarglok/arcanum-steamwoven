using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.DestroyRemoveScriptTests;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.InsertItemScriptTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-SCRIPT-2948 (ledger DD12, DD13; exe 0x43CCA0 at 0x43CE11 and the kill 0x45DA20 at 0x45DA96 → 0x459740 → 0x463860 with mode 1): a created critter with spell flag 0x4000 (a summoned one) runs the whole body walk at its end and at its death:
// the items its summon marked (spell flag 0x4000) are destroyed, every other one lies on the critter's cell with its decay, each through the removal (25, 28). A critter without the flag takes only the 0x4639E0 walk. Invented numbers.
[TestClass]
public sealed class SummonedCritterEndWalkTests
{
    private const int Prototype = 28359;
    private static readonly CellCoord Body = new(101, 202);
    private static readonly LifeFacts Plain = new() { HitPointPoints = 10, FatiguePoints = 10 };

    private static string MadeFor(GameSessionOwner owner, string holder, bool marked)
    {
        var entity = owner.NextObjectEntity(SessionObjectOrigin.Made)!;
        owner.CreateMadeItem(new(entity, new(SessionItemType.Food, 1000, 1, 30001), SessionCreatePlace.NpcList,
            marked ? new SessionItemWeight(5, 0, 0, SpellFlags: SessionItemWeight.SummonedSpellFlag, ItemFlags: SessionItemWeight.NoDropItemFlag) : new SessionItemWeight(5, 0, 0), 0, holder));
        return entity;
    }

    private static string Summoned(GameSessionOwner owner) => owner.CreateSummonedCritter(owner.Version, Prototype, Exterior, Body, null, null).Object!.Entity;

    [TestMethod]
    public void TheEndOfASummonDestroysItsMarkedItemsAndDropsTheOnesItGainedLater()
    {
        using var owner = Create();
        var critter = Summoned(owner);
        var marked = MadeFor(owner, critter, true);
        var later = MadeFor(owner, critter, false);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.DestroyCreatedObject(owner.Version, critter).Disposition);
        Assert.IsNull(owner.QueryCreatedObject(critter));
        Assert.IsTrue(owner.IsItemDestroyed(marked), "the marked item is destroyed");
        CollectionAssert.AreEqual(new[] { later }, owner.QueryPlacedItems().Select(item => item.Entity).ToArray(), "the later item lies on the critter's cell");
        Assert.AreEqual(Body, owner.QueryPlacedItems().Single().Cell);
        CollectionAssert.AreEqual(new[] { later }, owner.QueryItemDecays().Select(decay => decay.Entity).ToArray(), "a drop schedules its decay");
    }

    [TestMethod]
    public void TheDispelOfSeveralSummonsWalksEachOne()
    {
        using var owner = Create();
        var first = Summoned(owner);
        var second = owner.CreateSummonedCritter(owner.Version, Prototype, Exterior, new(103, 202), null, null).Object!.Entity;
        var a = MadeFor(owner, first, true);
        var b = MadeFor(owner, second, false);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.DestroyCreatedObjects(owner.Version, [first, second]).Disposition);
        Assert.IsTrue(owner.IsItemDestroyed(a));
        CollectionAssert.AreEqual(new[] { b }, owner.QueryPlacedItems().Select(item => item.Entity).ToArray());
    }

    [TestMethod]
    public void ACreatedCritterWithoutTheSummonedFlagTakesOnlyTheInvulnerableWalk()
    {
        using var owner = Create();
        var critter = owner.CreateObject(owner.Version, SessionCreatedKind.Critter, Prototype, Exterior, Body).Object!.Entity;
        var item = MadeFor(owner, critter, false);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.DestroyCreatedObject(owner.Version, critter).Disposition);
        Assert.AreEqual(0, owner.QueryPlacedItems().Count, "a made item with no invulnerable flag is not laid down");
        Assert.IsFalse(owner.IsItemDestroyed(item), "and it is not destroyed by a walk either (the critter's records go with it)");
    }

    // Inside an event pass (the field a ProcessEvents sets) the host knows the body's cell; the test sets it by hand for the one kill.
    private sealed class PassWorld(CellCoord cell) : ISessionBodyWorld
    {
        public LifeFacts? CritterFacts(SessionMapId map, string entity) => Plain;
        public CellCoord? BodyCell(SessionMapId map, string entity) => cell;
        public bool BodyMayDestroy(SessionMapId map, string entity) => true;
    }

    private static void KillInPass(GameSessionOwner owner, string critter, CellCoord cell)
    {
        var field = typeof(GameSessionOwner).GetField("_passWorld", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        field.SetValue(owner, new PassWorld(cell));
        try { Assert.AreEqual(GameSessionDisposition.Changed, owner.Kill(owner.Version, SessionLifeTarget.Critter(critter, Plain, LifeState.Unharmed)).Disposition); }
        finally { field.SetValue(owner, null); }
    }

    [TestMethod]
    public void TheDeathOfASummonInAPassEmptiesItsInventoryOnTheBodyAndItsLaterDestroyFindsNothing()
    {
        using var owner = Create();
        var critter = Summoned(owner);
        var marked = MadeFor(owner, critter, true);
        var later = MadeFor(owner, critter, false);
        var moved = new CellCoord(104, 205);
        KillInPass(owner, critter, moved);
        Assert.IsTrue(owner.IsItemDestroyed(marked));
        CollectionAssert.AreEqual(new[] { later }, owner.QueryPlacedItems().Select(item => item.Entity).ToArray(), "dead, the critter's list is already empty");
        Assert.AreEqual(moved, owner.QueryPlacedItems().Single().Cell, "on the body's cell, not the creation cell");
        Assert.IsNotNull(owner.QueryCreatedObject(critter), "the corpse stays until its destroy");
        Assert.AreEqual(GameSessionDisposition.Changed, owner.DestroyCreatedObject(owner.Version, critter).Disposition);
        Assert.AreEqual(1, owner.QueryPlacedItems().Count, "the destroy walks an empty list");
    }

    [TestMethod]
    public void TheDeathOfASummonOutsideAPassLeavesItsItemsForTheDestroyWalk()
    {
        using var owner = Create();
        var critter = Summoned(owner);
        var marked = MadeFor(owner, critter, true);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.Kill(owner.Version, SessionLifeTarget.Critter(critter, Plain, LifeState.Unharmed)).Disposition);
        Assert.IsFalse(owner.IsItemDestroyed(marked), "no live cell here: the destroy's walk takes it");
        Assert.AreEqual(GameSessionDisposition.Changed, owner.DestroyCreatedObject(owner.Version, critter, new CellCoord(104, 205)).Disposition);
        Assert.IsTrue(owner.IsItemDestroyed(marked));
    }

    [TestMethod]
    public void TheDeathOfACreatedCritterWithoutTheFlagKeepsItsInventoryForTheBodyDecay()
    {
        using var owner = Create();
        var critter = owner.CreateObject(owner.Version, SessionCreatedKind.Critter, Prototype, Exterior, Body).Object!.Entity;
        MadeFor(owner, critter, false);
        owner.Kill(owner.Version, SessionLifeTarget.Critter(critter, Plain, LifeState.Unharmed));
        Assert.AreEqual(0, owner.QueryPlacedItems().Count);
    }

    [TestMethod]
    public void EachItemTheEndOfASummonTakesOutRunsItsRemoveItemScriptDestroyedOnesToo()
    {
        using var owner = GameSessionOwner.Create(Descriptor() with { Hero = HalfElf() }).Owner!;
        var plain = InventoryStateTests.Facts(SessionItemType.Generic, 5600);
        var scripted = plain with { ScriptPoints = [SessionScriptPoint.RemoveItem] };
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, new([], [
            new SessionSeedItem("bread", scripted, Body), new SessionSeedItem("ghost", scripted with { Summoned = true }, Body)])).Failure);
        var critter = Summoned(owner);
        var host = new Host(owner, "bread", "ghost");
        host.Programs[705] = Program(C(ScrCatalogue.Action.ReturnSkipDefault));
        foreach (var entity in new[] { "bread", "ghost" })
        {
            Assert.AreEqual(GameSessionDisposition.Changed, owner.PickUpItem(owner.Version, entity, _ => SessionInsertVerdict.Accepted).Disposition, entity);
            Assert.AreEqual(GameSessionDisposition.Changed, owner.GiveItemToNpc(owner.Version, critter, entity, _ => SessionInsertVerdict.Accepted, scripts: host).Disposition, entity);
        }

        host.Asked.Clear();
        var result = owner.DestroyCreatedObject(owner.Version, critter, scripts: host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure));
        CollectionAssert.AreEqual(new[] { "ghost", "bread" }, host.RemoveAsks.Distinct().ToArray(), "last item first, the destroyed one included");
        Assert.IsTrue(owner.IsItemDestroyed("ghost"));
        CollectionAssert.AreEqual(new[] { "bread" }, owner.QueryPlacedItems().Select(item => item.Entity).ToArray());
    }
}
