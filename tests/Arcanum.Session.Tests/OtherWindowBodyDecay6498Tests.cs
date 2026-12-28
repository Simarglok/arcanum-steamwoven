using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

/// <summary>
/// The body of a companion that died in another window of its home map's number (0x45EB50, 0x463860; ledger CW17, BD9, R6498-1): the host does not hold it, so it goes one game day after its death from the cell the session recorded it on
/// (ARC-COMBAT-6498). Entities and numbers are invented.
/// </summary>
[TestClass]
public sealed class OtherWindowBodyDecay6498Tests
{
    private const string Pal = "pal", Sword = "pal-sword", Purse = "pal-gold", Ghost = "pal-ghost";
    private const int Coins = 120;
    private static readonly CellCoord Spot = new(104, 200), Held = new(90, 90);
    private static readonly LifeFacts Plain = new() { HitPointPoints = 10, FatiguePoints = 10 };

    private sealed class World(CellCoord? cell = null) : ISessionBodyWorld
    {
        public LifeFacts? CritterFacts(SessionMapId map, string entity) => Plain;
        public CellCoord? BodyCell(SessionMapId map, string entity) => cell;
    }

    // The shown window's own list, which has no row of the companion, and the window its row is in.
    private static readonly SessionMapInventorySeed Shown = new([], []) { Window = true };

    private static SessionMapInventorySeed Home(params int[] points) => new([new(Pal, SessionHolderKind.Npc, false, false, points, [Sword, Purse, Ghost])],
    [
        new(Sword, InventoryStateTests.Facts(SessionItemType.Weapon, 2901) with { Weight = 15 }, null),
        new(Purse, InventoryStateTests.Facts(SessionItemType.Gold, 3200, quantity: Coins), null),
        new(Ghost, InventoryStateTests.Facts(SessionItemType.Food, 3601) with { Summoned = true }, null),
    ]) { Window = true };

    private static void Attach(GameSessionOwner owner, SessionMapInventorySeed? home)
    {
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, Shown).Failure);
        if (home is not null) Assert.AreEqual(GameSessionFailure.None, owner.AttachWindowHolder(Exterior, home, Pal).Failure);
    }

    private static GameSessionOwner Dead(SessionMapInventorySeed? home, bool recorded = true, bool joined = false)
    {
        var owner = GameSessionOwner.Create(Descriptor() with { Hero = HalfElf() }).Owner!;
        Attach(owner, home);
        if (joined) Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, Pal).Disposition);
        if (recorded)
            Assert.AreEqual(GameSessionDisposition.Changed, owner.ApplyChanges(owner.Version, null,
                [new(Exterior, MapChangeKey.ForEntity(Pal, "npc.cell"), SessionNpcPlacement.Encode(Spot, NeighborDirection.XPlus))]).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.Kill(owner.Version, SessionLifeTarget.Critter(Pal, Plain, LifeState.Unharmed)).Disposition);
        return owner;
    }

    private static SessionBodyDecayFiring? After(GameSessionOwner owner, long ms, World? world = null)
    {
        Assert.AreEqual(ClockMutationDisposition.Changed, owner.AdvanceGameTime(owner.QueryClockSnapshot().Token, ms, ClockAdvanceReason.OrdinaryAdvance).Disposition);
        return owner.ProcessEvents(world ?? new World()).BodyDecays.SingleOrDefault();
    }

    private static bool Destroyed(GameSessionOwner owner) => owner.QueryMapChange(Exterior, MapChangeKey.ForEntity(Pal, GameSessionOwner.ObjectDestroyedProperty)) == 1;

    private static void CheckGone(GameSessionOwner owner, CellCoord where)
    {
        Assert.IsTrue(Destroyed(owner));
        Assert.AreEqual(0, owner.QueryBodyDecays().Count);
        var view = owner.QueryMapInventory(Exterior)!;
        var lying = view.Ground.Select(ground => (ground.Item.Entity, ground.Cell)).Concat(view.JunkPiles.SelectMany(pile => pile.Items.Select(item => (item.Entity, pile.Cell)))).ToArray();
        CollectionAssert.AreEquivalent(new[] { (Sword, where), (Purse, where) }, lying);
        Assert.IsTrue(owner.IsItemDestroyed(Ghost));
        Assert.AreEqual(0, owner.QueryHolderItems(Pal)!.Count);
    }

    [TestMethod]
    public void It_goes_one_game_day_after_the_death_and_its_items_lie_on_the_recorded_cell()
    {
        using var owner = Dead(Home());
        Assert.IsNull(After(owner, BloodPoolRules.CritterDecayDelayMs - 1), "not a millisecond early");
        var fired = After(owner, 1)!;
        Assert.AreEqual((Exterior, Pal, SessionBodyDecayOutcome.Removed, 2, 1), (fired.Map, fired.Entity, fired.Outcome, fired.Dropped, fired.Destroyed));
        CheckGone(owner, Spot);
        using var loaded = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));
        Attach(loaded, Home());
        CheckGone(loaded, Spot);
    }

    [TestMethod]
    public void The_hosts_cell_comes_first_when_it_holds_the_body()
    {
        using var owner = Dead(Home());
        Assert.AreEqual(SessionBodyDecayOutcome.Removed, After(owner, BloodPoolRules.CritterDecayDelayMs, new World(Held))!.Outcome);
        CheckGone(owner, Held);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void The_hosts_place_of_an_older_save_counts_only_for_one_that_had_left_the_party(bool follower)
    {
        using var owner = Dead(Home(), joined: follower);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ApplyChanges(owner.Version, null, [new(Exterior, MapChangeKey.ForEntity(Pal, "npc.pos"), SessionNpcPlacement.Encode(Held, NeighborDirection.XPlus))]).Disposition);
        Assert.AreEqual(SessionBodyDecayOutcome.Removed, After(owner, BloodPoolRules.CritterDecayDelayMs)!.Outcome);
        CheckGone(owner, follower ? Spot : Held);
    }

    [TestMethod]
    public void It_waits_with_everything_in_it_until_its_list_is_attached()
    {
        using var owner = Dead(home: null);
        Assert.AreEqual(SessionBodyDecayOutcome.Postponed, After(owner, BloodPoolRules.CritterDecayDelayMs)!.Outcome);
        Assert.AreEqual((false, 1), (Destroyed(owner), owner.QueryBodyDecays().Count));
        Assert.AreEqual(GameSessionFailure.None, owner.AttachWindowHolder(Exterior, Home(), Pal).Failure);
        Assert.AreEqual(3, owner.QueryHolderItems(Pal)!.Count);
        Assert.AreEqual(SessionBodyDecayOutcome.Removed, After(owner, 60_000)!.Outcome);
        CheckGone(owner, Spot);
    }

    [TestMethod]
    public void One_with_a_destroy_script_and_an_npc_without_a_companion_cell_wait_for_the_host()
    {
        foreach (var make in new Func<GameSessionOwner>[] { () => Dead(Home(SessionScriptPoint.Destroy)), () => Dead(Home(), recorded: false) })
        {
            using var owner = make();
            Assert.AreEqual(SessionBodyDecayOutcome.Postponed, After(owner, BloodPoolRules.CritterDecayDelayMs)!.Outcome);
            Assert.AreEqual((false, 3), (Destroyed(owner), owner.QueryHolderItems(Pal)!.Count));
            Assert.AreEqual(SessionBodyDecayOutcome.Removed, After(owner, 60_000, new World(Held))!.Outcome);
            CheckGone(owner, Held);
        }
    }
}
