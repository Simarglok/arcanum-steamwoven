using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.InventoryStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// The item of a follower that an NPC did not take in a dialog (ledger TK2, TK5): the removal 0x467860 comes before the item is destroyed or laid down.
[TestClass]
public sealed class RefusedHandOverRemovalTests
{
    private const string Friend = "friend", Band = "band";

    private static GameSessionOwner Holding(bool worn, params int[] scripts)
    {
        var owner = CreateWith(HalfElf());
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, new([new(Friend, SessionHolderKind.Npc, false, false, [], [Band])],
            [new(Band, Facts(SessionItemType.Armor, 2900, location: worn ? 1001 : 0, scripts: scripts), null)])).Failure);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, Friend).Disposition);
        return owner;
    }

    [TestMethod]
    [DataRow(true, false)]
    [DataRow(true, true)]
    [DataRow(false, false)]
    [DataRow(false, true)]
    public void The_steps_of_the_removal_run_in_the_originals_order_on_the_follower(bool worn, bool laid)
    {
        using var owner = Holding(worn, SessionScriptPoint.InsertItem, SessionScriptPoint.WieldOff, SessionScriptPoint.RemoveItem);
        CellCoord? at = laid ? new(12, 34) : null;
        var log = new List<string>();
        var host = new BreakTakeOffTests.Host(log);
        owner.StandingItemTriggers = () => host;
        Assert.AreEqual(GameSessionFailure.ItemScriptUnsupported, owner.SettleRefusedHandoverOf(owner.Version, Friend, Band, at, null).Failure, "no script host");
        Assert.AreEqual(GameSessionFailure.DropTileUnfit, owner.SettleRefusedHandoverOf(owner.Version, Friend, Band, new(-1, 5), host).Failure);
        Assert.AreEqual(0, log.Count, "a refused settling runs no step");
        var settled = owner.SettleRefusedHandoverOf(owner.Version, Friend, Band, at, host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, owner.Version), (settled.Disposition, settled.Failure, settled.Version));
        string[] expected = worn ? ["end runs band", "unwear band friend True", "point 25", "drop spells band friend", "point 28"] : ["end runs band", "drop spells band friend", "point 28"];
        CollectionAssert.AreEqual(expected, log, string.Join(", ", log));
        Assert.AreEqual((0, !laid, laid ? 1 : 0), (owner.QueryHolderItems(Friend)!.Count, owner.IsItemDestroyed(Band), owner.QueryPlacedItems().Count));
        Assert.AreEqual(0, owner.TakeItemRefusalReceipts().Count);
        using var restored = Restore(owner.Capture());
        Assert.AreEqual(laid ? 1 : 0, restored.QueryPlacedItems().Count);
    }

    [TestMethod]
    public void A_step_that_takes_the_item_away_leaves_nothing_to_settle()
    {
        using var owner = Holding(true);
        var steps = new Taking(owner);
        owner.StandingItemTriggers = () => steps;
        var settled = owner.SettleRefusedHandoverOf(owner.Version, Friend, Band, new(12, 34), null);
        Assert.AreEqual(GameSessionDisposition.Changed, settled.Disposition, $"{settled.Failure}");
        Assert.AreEqual((true, 0), (owner.IsItemDestroyed(Band), owner.QueryPlacedItems().Count));
    }

    private sealed class Taking(GameSessionOwner owner) : ISessionItemTriggers
    {
        public bool Supports(string item) => true;
        public SessionItemTriggerResult Fire(uint eventMask, string item, string holder, string? other = null, Arcanum.Simulation.Magic.SpellLocation tile = default, string? runOther = null) => SessionItemTriggerResult.None;
        public SessionItemTriggerResult Withdraw(uint eventMask, string item, string holder) { owner.DestroyObject(item); return SessionItemTriggerResult.None; }
        public SessionItemTriggerResult Remove(string item, string holder) => SessionItemTriggerResult.None;
    }
}
