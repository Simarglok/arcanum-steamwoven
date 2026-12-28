using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// Ledger DC2 and DC7 (0x41F3C0, 0x4407C0; issue 6443): the drop map holds a critter the session created on the tile it stands on now, a dead one as a body the gate lets pass, and none that is switched off, destroyed or led by the
/// companion group. Synthetic rows on invented cells.
/// </summary>
[TestClass]
public sealed class DropMapCreatedCritter6443Tests
{
    private const int Map = 1, Off = 0x2;
    private static readonly CellCoord Spot = new(10, 13), Next = new(10, 14), Beside = new(12, 13);

    private sealed class Live(CreatedCritterLine5547Tests.World world) : IPcOccupancyLive
    {
        public GameSessionOwner? Session => world.Session;
        public AreaGridSession? Grid => world.Grid;
        public int Map => DropMapCreatedCritter6443Tests.Map;
        public AreaObjectTargets? ObjectTargets() => null;
        public AreaAiHost? Ai { get; set; } = world.Host;
        public AreaCompanionGroup? Companions { get; set; }
        public AreaCombatHost? Combat => world.Fixture.Combat;
    }

    private static AreaDropMap Drop(CreatedCritterLine5547Tests.World world, AreaPcOverlay overlay) =>
        AreaDropMap.Now(world.Grid, [], overlay.Pc() ?? AreaOccupancy.None, new HashSet<AreaObjectKey>(), _ => false, overlay.KnownTraps(), overlay.CreatedTiles(), overlay.MovedBodies());

    private static void Holds(CreatedCritterLine5547Tests.World world, AreaPcOverlay overlay, string when, CellCoord? living = null, CellCoord? body = null)
    {
        var map = Drop(world, overlay);
        foreach (var cell in new[] { Spot, Next })
        {
            Assert.AreEqual(cell == living || cell == body, map.HasCritter(cell), $"a critter on {cell} {when}");
            Assert.AreEqual(cell != living, map.Path(Beside, cell, DropOwner.Npc) != DropPath.None, $"the gate of {cell} {when}");
        }
    }

    private static string Walked(CreatedCritterLine5547Tests.World world)
    {
        var made = world.Make(Spot);
        world.Step(made, Next);
        world.Host.Movers.Settle(1000);
        return made;
    }

    [TestMethod]
    public void One_that_walked_is_on_its_present_tile_only()
    {
        using var world = new CreatedCritterLine5547Tests.World();
        var overlay = new AreaPcOverlay(new Live(world));
        Holds(world, overlay, "before");
        var critter = world.Make(Spot);
        Holds(world, overlay, "at its creation", living: Spot);
        world.Step(critter, Next);
        world.Host.Movers.Settle(1000);
        var next = world.Grid.Chart.ToChart(new(Next.X, Next.Y));
        CollectionAssert.AreEqual(new[] { next }, overlay.Pc()!.Occupied.ToArray(), "the occupancy already gives its live tile");
        Holds(world, overlay, "after it walked", living: Next);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_dead_one_is_a_body_on_its_tile_that_the_gate_lets_pass(bool walked)
    {
        using var world = new CreatedCritterLine5547Tests.World();
        var overlay = new AreaPcOverlay(new Live(world));
        world.Kill(walked ? Walked(world) : world.Make(Spot));
        Holds(world, overlay, "dead", body: walked ? Next : Spot);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void One_switched_off_or_destroyed_is_on_no_tile(bool walked)
    {
        using var world = new CreatedCritterLine5547Tests.World();
        var overlay = new AreaPcOverlay(new Live(world));
        var at = walked ? Next : Spot;
        var made = walked ? Walked(world) : world.Make(Spot);
        void Flag(bool set) => Assert.AreNotEqual(GameSessionDisposition.Rejected,
            world.Session.WriteObjectFlag(world.Session.Version, made, SessionObjectFlagField.Object, Off, set, !set).Disposition);
        Flag(true);
        Holds(world, overlay, "off");
        Flag(false);
        Holds(world, overlay, "on again", living: at);
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.DestroyCreatedObject(world.Session.Version, made).Disposition);
        Holds(world, overlay, "destroyed, before the host's sync");
        world.Sync();
        Holds(world, overlay, "destroyed");
    }

    [TestMethod]
    public void One_the_host_does_not_hold_yet_stands_where_the_session_has_it()
    {
        using var world = new CreatedCritterLine5547Tests.World();
        var overlay = new AreaPcOverlay(new Live(world));
        var made = world.Session.CreateObject(world.Session.Version, SessionCreatedKind.Critter, 28359, new(Map), Spot).Object!.Entity;
        Holds(world, overlay, "before the host's sync", living: Spot);
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.RecordNpcPlace(world.Session.Version, new(Map), made, Next, NeighborDirection.XPlus).Disposition);
        Holds(world, overlay, "by its recorded place", living: Next);
    }

    [TestMethod]
    public void One_that_joined_the_party_is_on_the_groups_tile_alone()
    {
        using var world = new CreatedCritterLine5547Tests.World();
        var live = new Live(world);
        var overlay = new AreaPcOverlay(live);
        var made = world.Make(Spot);
        Holds(world, overlay, "beside the party", living: Spot);
        var (group, _) = AreaAiHostLookupTests.Group(world.Row(made).Key, world.Session);
        Assert.AreEqual(made, group.Companions.Single().Entity);
        live.Companions = group;
        Assert.AreEqual(0, overlay.CreatedTiles().Living.Count);
        Holds(world, overlay, "in the party");
        var cell = world.Grid.Chart.ToWorld(group.OccupancyForPc().Occupied.Single());
        Assert.IsTrue(Drop(world, overlay).HasCritter(new((int)cell.X, (int)cell.Y)), "the group's tile");
    }

    [TestMethod]
    public void Without_an_ai_host_the_session_says_where_it_stands_and_whether_it_is_dead()
    {
        using var world = new CreatedCritterLine5547Tests.World();
        var overlay = new AreaPcOverlay(new Live(world) { Ai = null });
        var made = world.Make(Spot);
        Holds(world, overlay, "at its creation", living: Spot);
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.RecordNpcPlace(world.Session.Version, new(Map), made, Next, NeighborDirection.XPlus).Disposition);
        Holds(world, overlay, "after it walked", living: Next);
        world.Kill(made);
        Holds(world, overlay, "dead", body: Next);
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void One_that_leaves_the_party_or_dies_in_it_stays_on_the_tile_it_walked_to_there(bool dies, bool walkedBefore)
    {
        using var world = new CreatedCritterLine5547Tests.World();
        var live = new Live(world);
        var overlay = new AreaPcOverlay(live);
        var made = world.Make(Spot);
        if (walkedBefore)
        {
            world.Step(made, Beside);
            world.Host.Movers.Settle(1000);
            Assert.AreEqual(GameSessionDisposition.Changed, world.Session.RecordNpcPlace(world.Session.Version, new(Map), made, Beside, NeighborDirection.XPlus).Disposition);
        }
        var npc = world.Host.Scene.Npcs.Single(n => n.Entity == made);
        var alone = world.Host.Scene;
        var chart = world.Grid.Chart;
        var (other, _) = AreaAiHostLookupTests.Group(npc.Row.Key, world.Session);
        var template = other.Companions.Single().Template with { Created = true, HomeWorld = Spot, HomeOrigin = chart.ToChart(new(Spot.X, Spot.Y)) };
        var group = AreaCompanionGroup.Create([template], AreaAiHostRebindTests.Sector(0, 0), chart, world.Session, new(Map), SimulationTime.At(0));
        world.Host.Regroup(alone with { Shared = alone.Shared with { Followers = new AreaAiRouteTests.Walks(npc) } });
        world.Sync();
        live.Companions = group;
        Assert.IsTrue(group.Companions.Single().Grid.Relocate(chart.ToChart(new(Next.X, Next.Y))), "it follows to the next tile");

        if (dies) { world.Kill(made); Assert.AreEqual(GameSessionFailure.None, group.RecordFallen(world.Session, _ => true)); }
        else Assert.AreEqual(GameSessionFailure.None, group.Record(world.Session));
        live.Companions = null;
        world.Host.Regroup(alone);
        world.Sync();
        Assert.AreEqual(Next, world.Host.Tile(made), "the AI host");
        Holds(world, overlay, "out of the party", living: dies ? null : Next, body: dies ? Next : null);
        Assert.IsFalse(Drop(world, overlay).HasCritter(Beside), "nor where it was before it joined");
    }

    [TestMethod]
    public void One_switched_off_before_the_hosts_sync_is_on_no_tile()
    {
        using var world = new CreatedCritterLine5547Tests.World();
        var overlay = new AreaPcOverlay(new Live(world));
        var made = world.Session.CreateObject(world.Session.Version, SessionCreatedKind.Critter, 28359, new(Map), Spot).Object!.Entity;
        Holds(world, overlay, "on", living: Spot);
        Assert.AreNotEqual(GameSessionDisposition.Rejected, world.Session.WriteObjectFlag(world.Session.Version, made, SessionObjectFlagField.Object, Off, true, false).Disposition);
        Holds(world, overlay, "off");
    }
}
