using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-WORLD-6249 scenarios (<c>DAT_ROOT</c>, the game folder, ledger R6249-2, R6249-7): the two placed key rings, and the two keys of the one NPC with keys that a dialog can join, in the hero's bag. Ids and counts only; no game text is read or printed.
/// </summary>
[TestClass]
public sealed class QuestScenarioKeyRingRealDataTests
{
    private const string Map = "Arcanum1-024-fixed";
    private const int KeyHolder = 1066, DoorKey = 29, ChestKey = 39;

    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;

    [TestMethod, TestCategory("RealData")]
    [DataRow(70154, 92090)]
    [DataRow(62154, 65646)]
    public void The_placed_ring_comes_out_of_its_merchants_chest_with_its_name_and_the_picture_of_an_empty_ring(int x, int y)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var world = QuestWorld.Open(root, Map, new CellCoord(x, y));
        var chest = world.MapInventory()!.Holders.Single(holder => holder.Kind == SessionHolderKind.Container && holder.Items.Any(item => item.Facts.Kind.Type == SessionItemType.KeyRing));
        var ring = chest.Items.Single(item => item.Facts.Kind.Type == SessionItemType.KeyRing);
        Assert.AreEqual((13081, 0), (ring.Facts.Kind.Prototype, ring.Facts.RingKeys.Count));
        Assert.IsTrue(AreaInventoryHost.Moved(world.Inventory.Loot(world.Session, chest.Entity, ring.Entity)));
        Assert.IsTrue(world.Session.HoldsKeyRing(SessionEventKinds.PlayerEntity));
        Assert.IsTrue(world.Session.QueryHeroGrid().Items.Any(item => item.Entity == ring.Entity), "it has a place in the bag");
    }

    [TestMethod, TestCategory("RealData")]
    public void Three_keys_of_a_town_are_loose_in_the_heros_bag_until_the_stores_ring_takes_them_the_last_first()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var world = QuestWorld.Open(root, Map, new CellCoord(62154, 65646));
        var session = world.Session;
        var keys = world.MapInventory()!.Holders.Where(holder => holder.Kind == SessionHolderKind.Npc)
            .SelectMany(holder => holder.Items.Where(item => item.Facts is { KeyId: not null, NoDrop: false }).Select(item => (Holder: holder.Entity, item.Entity, Number: item.Facts.KeyId!.Value))).DistinctBy(key => key.Number).Take(3).ToArray();
        Assert.AreEqual(3, keys.Length);
        foreach (var key in keys) Assert.AreEqual(GameSessionFailure.None, session.TakeItemFromNpc(session.Version, key.Holder, key.Entity, Accept, world.Inventory.ItemScripts(session)).Failure);
        Assert.AreEqual((0, 3), (session.QueryHeroKeys()!.Count, session.QueryHeroGrid().Items.Count(item => keys.Any(key => key.Entity == item.Entity))));
        var chest = world.MapInventory()!.Holders.Single(holder => holder.Items.Any(item => item.Facts.Kind.Type == SessionItemType.KeyRing));
        var ring = chest.Items.Single(item => item.Facts.Kind.Type == SessionItemType.KeyRing).Entity;
        Assert.IsTrue(AreaInventoryHost.Moved(world.Inventory.Loot(session, chest.Entity, ring)));
        CollectionAssert.AreEqual(keys.Reverse().Select(key => key.Number).ToArray(), session.QueryHeroKeys()!.ToArray());
        Assert.IsTrue(keys.All(key => session.IsItemDestroyed(key.Entity)));
    }

    [TestMethod, TestCategory("RealData")]
    public void The_two_keys_of_the_companion_are_loose_in_the_heros_bag_until_a_ring_comes()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var world = QuestWorld.Open(root, Map, new CellCoord(20704, 55934));
        var session = world.Session;
        var doors = world.Portals.All.Where(portal => portal.Baseline.LockKey == DoorKey).ToArray();
        bool Shut() => doors.All(door => world.Portals.OpenRefusal(session, door) == AreaPortalUse.Locked);
        bool Open() => doors.All(door => world.Portals.OpenRefusal(session, door) is null);
        Assert.IsTrue(doors.Length == 4 && Shut());
        var companion = world.AddCompanion(KeyHolder);
        Assert.AreEqual(GameSessionDisposition.Changed, session.LeaveParty(session.Version, companion, new(Force: true)).Disposition);
        var keys = session.QueryNpcHolder(companion)!.Value.Holder.Items.Where(item => item.Facts.KeyId is DoorKey or ChestKey).Select(item => item.Entity).ToArray();
        Assert.AreEqual(2, keys.Length);
        foreach (var key in keys) Assert.AreEqual(GameSessionFailure.None, session.TakeItemFromNpc(session.Version, companion, key, Accept, world.Inventory.ItemScripts(session)).Failure);
        Assert.IsTrue(Open(), "a loose key opens: " + string.Join(",", doors.Select(door => world.Portals.OpenRefusal(session, door))));
        Assert.AreEqual((0, 2), (session.QueryHeroKeys()!.Count, session.QueryHeroGrid().Items.Count(item => keys.Contains(item.Entity))));
        Assert.AreEqual(GameSessionDisposition.Changed, session.CreateItemForHero(session.Version, new(SessionItemType.KeyRing, 13081, 4800, 13061), Accept).Disposition);
        CollectionAssert.AreEquivalent(new[] { DoorKey, ChestKey }, session.QueryHeroKeys()!.ToArray());
        Assert.IsTrue(Open() && keys.All(session.IsItemDestroyed));
    }
}
