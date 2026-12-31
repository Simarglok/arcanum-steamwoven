using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-MAGIC-5584 (ledger CPB1; 0x43FE00 over the tile list 0x4407C0): a living critter the session created holds its cell for the hero's, a companion's and an NPC's walk from its creation on, once whether or not it has walked;
/// a dead, switched-off or destroyed one holds none. Synthetic rows on invented cells.
/// </summary>
[TestClass]
public sealed class CreatedCritterOccupancy5584Tests
{
    private const int Map = 1, Off = 0x2;
    private static readonly CellCoord Spot = new(10, 13), Next = new(10, 14);

    private sealed class Live(CreatedCritterLine5547Tests.World world) : IPcOccupancyLive
    {
        public GameSessionOwner? Session => world.Session;
        public AreaGridSession? Grid => world.Grid;
        public int Map => CreatedCritterOccupancy5584Tests.Map;
        public AreaObjectTargets? ObjectTargets() => null;
        public AreaAiHost? Ai { get; set; } = world.Host;
        public AreaCompanionGroup? Companions { get; set; }
        public AreaCombatHost? Combat => world.Fixture.Combat;
    }

    /// <summary>The cells the created critters hold in the hero's overlay, in a companion's and in the way an NPC plans (the cells its step question refuses).</summary>
    private static void Holds(CreatedCritterLine5547Tests.World world, AreaPcOverlay overlay, string when, params CellCoord[] cells)
    {
        CellCoord[] World(AreaOccupancy? occupancy) => [.. (occupancy?.Occupied ?? new HashSet<CellCoord>()).Select(c => world.Grid.Chart.ToWorld(c)).Select(c => new CellCoord((int)c.X, (int)c.Y))];
        CollectionAssert.AreEquivalent(cells, World(overlay.Pc()), $"the hero {when}");
        CollectionAssert.AreEquivalent(cells, World(overlay.ForCompanion(AreaOccupancy.None)), $"a companion {when}");
        foreach (var cell in new[] { Spot, Next })
        {
            Stand(world, new(cell.X - 1, cell.Y));
            Assert.AreEqual(!cells.Contains(cell), world.Host.StepClear(world.Fixture.A, cell), $"a free NPC onto {cell} {when}");
        }
    }

    // The map's NPC beside the cell it is asked to step onto, then back on its own cell without a mover.
    private static void Stand(CreatedCritterLine5547Tests.World world, CellCoord at)
    {
        var npc = world.Host.Scene.Npcs.Single(n => n.Entity == world.Fixture.A);
        world.Host.Movers.Restore(npc.Entity, npc.Row.Key, npc.Origin, at, NeighborDirection.XPlus);
    }

    private static void Clear(CreatedCritterLine5547Tests.World world) => world.Host.Movers.Remove(world.Fixture.A);

    [TestMethod]
    public void It_holds_its_cell_once_from_its_creation_through_its_first_step_to_its_death()
    {
        using var world = new CreatedCritterLine5547Tests.World();
        var overlay = new AreaPcOverlay(new Live(world));
        Check("before", []);
        var critter = world.Make(Spot);
        Assert.IsNull(world.Host.Movers.Of(critter), "it has not moved");
        Check("at its creation", Spot);
        Assert.AreEqual(1, world.Host.StandingWithoutBlocker().Count);

        world.Step(critter, Next);
        Assert.AreEqual(0, world.Host.StandingWithoutBlocker().Count, "its mover holds the cells now");
        Check("during its first step", Spot, Next);
        world.Host.Movers.Settle(1000);
        Check("after its first step", Next);

        world.Kill(critter);
        Check("after its death", []);

        void Check(string when, params CellCoord[] cells) { Holds(world, overlay, when, cells); Clear(world); }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_dead_a_switched_off_and_a_destroyed_one_hold_no_cell(bool walked)
    {
        using var world = new CreatedCritterLine5547Tests.World();
        var overlay = new AreaPcOverlay(new Live(world));
        var at = walked ? Next : Spot;
        string Made()
        {
            var made = world.Make(Spot);
            if (walked) { world.Step(made, Next); world.Host.Movers.Settle(1000); }
            return made;
        }
        void Check(string when, params CellCoord[] cells) { Holds(world, overlay, when, cells); Clear(world); }

        var dead = Made();
        Check("alive", at);
        world.Kill(dead);
        Check("dead", []);

        var off = Made();
        Check("on", at);
        Flag(true);
        Check("off", []);
        Flag(false);
        Check("on again", at);
        Flag(true);
        void Flag(bool set) => Assert.AreNotEqual(GameSessionDisposition.Rejected,
            world.Session.WriteObjectFlag(world.Session.Version, off, SessionObjectFlagField.Object, Off, set, !set).Disposition);

        var summon = Made();
        Check("summoned", at);
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.DestroyCreatedObject(world.Session.Version, summon).Disposition);
        Assert.IsTrue(world.Host.Scene.Npcs.Any(n => n.Entity == summon), "the host still holds it");
        Check("at the end of the summon", []);
        world.Sync();
        Check("after the host's sync", []);
    }

    [TestMethod]
    public void Two_on_one_cell_hold_it_until_both_are_gone()
    {
        using var world = new CreatedCritterLine5547Tests.World();
        var overlay = new AreaPcOverlay(new Live(world));
        var first = world.Make(Spot);
        var second = world.Make(Spot);
        CollectionAssert.AreEqual(new[] { Spot }, world.Host.StandingWithoutBlocker().Select(n => n.Origin).Distinct().ToArray());
        world.Kill(first);
        Holds(world, overlay, "with one dead", Spot); Clear(world);
        world.Kill(second);
        Holds(world, overlay, "with both dead"); Clear(world);
    }

    [TestMethod]
    public void The_heros_step_is_refused_only_where_critters_block_and_the_route_goes_round_it()
    {
        using var world = new CreatedCritterLine5547Tests.World();
        var overlay = new AreaPcOverlay(new Live(world));
        var chart = world.Grid.Chart;
        var from = chart.ToChart(new(Spot.X, Spot.Y - 1));
        var spot = chart.ToChart(new(Spot.X, Spot.Y));
        var direction = RoutePlanner.Toward(from, spot);
        var steps = AreaAiHostRebindTests.Sector(0, 0);
        var fight = new AreaRouteSource(steps, chart, overlay.Pc);
        var peace = new AreaRouteSource(steps, chart, overlay.Pc, crittersPass: () => true);
        Assert.AreEqual(RouteStepVerdict.Open, fight.Assess(from, direction));
        world.Make(Spot);
        Assert.AreEqual(RouteStepVerdict.Blocked, fight.Assess(from, direction), "in combat mode");
        Assert.AreEqual(RouteStepVerdict.Open, peace.Assess(from, direction), "outside combat mode critters pass each other");
        Assert.IsTrue(peace.GoalHoldsCritter(spot), "nobody walks to end on it");
        var goal = chart.ToChart(new(Next.X, Next.Y));
        var plan = RoutePlanner.Plan(fight, from, goal);
        Assert.AreEqual(RouteOutcome.Found, plan.Outcome);
        CollectionAssert.DoesNotContain(plan.Cells.ToArray(), spot);
    }

    [TestMethod]
    public void The_overlays_keep_their_instance_while_nothing_a_cell_depends_on_changes()
    {
        using var world = new CreatedCritterLine5547Tests.World();
        var overlay = new AreaPcOverlay(new Live(world));
        var without = AllocationProbe.BytesAllocatedBy(() => overlay.Pc());
        world.Make(Spot);
        var standing = world.Host.StandingWithoutBlocker();
        var pc = overlay.Pc();
        Assert.AreSame(pc, overlay.Pc());
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.CreateObject(world.Session.Version, SessionCreatedKind.Critter, 28359, new(2), Spot).Disposition, "another revision");
        world.Sync();
        Assert.AreSame(standing, world.Host.StandingWithoutBlocker(), "a critter of another map is not here");
        Assert.AreSame(pc, overlay.Pc());
        Assert.AreEqual(without, AllocationProbe.BytesAllocatedBy(() => overlay.Pc()), "a kept answer costs what it does without a created critter");
    }

    [TestMethod]
    public void A_window_move_a_wait_and_a_load_keep_the_cell_and_another_map_has_none()
    {
        using var world = new CreatedCritterLine5547Tests.World();
        var overlay = new AreaPcOverlay(new Live(world));
        var critter = world.Make(Spot);

        world.Host.Reroster([], [critter]);
        Holds(world, overlay, "as a follower that waits", Spot); Clear(world);
        world.Host.Reroster([], []);

        world.Host.Rebind(world.Fixture.Scene(64, AreaAiHostRebindTests.Sector(0, 0), []));
        Assert.AreEqual(critter, world.Host.StandingWithoutBlocker().Single().Entity, "a window without it");
        world.Sync();
        Assert.AreEqual(critter, world.Host.StandingWithoutBlocker().Single().Entity, "and the next sync");

        using var loaded = world.Fixture.Reload();
        var row = world.Host.StandingWithoutBlocker().Single();
        var host = loaded.Build(loaded.Scene(0, AreaAiHostRebindTests.Sector(0, 0), []));
        Assert.AreEqual(0, host.StandingWithoutBlocker().Count, "before the first sync after a load");
        host.SyncCreated([row]);
        Assert.AreEqual(Spot, host.StandingWithoutBlocker().Single().Origin, "after a load");

        var elsewhere = world.Fixture.Build(world.Fixture.Scene(0, AreaAiHostRebindTests.Sector(0, 0), []) with { RuntimeMap = 2 });
        elsewhere.SyncCreated([row]);
        Assert.AreEqual(0, elsewhere.StandingWithoutBlocker().Count, "another map");
    }

    [TestMethod]
    public void One_that_leaves_the_party_holds_its_cell_from_the_next_sync_at_the_same_revision()
    {
        using var world = new CreatedCritterLine5547Tests.World();
        world.Make(Next);
        var joined = world.Make(Spot);
        var npc = world.Host.Scene.Npcs.Single(n => n.Entity == joined);
        var alone = world.Host.Scene;
        world.Host.Regroup(alone with { Shared = alone.Shared with { Followers = new AreaAiRouteTests.Walks(npc) } });
        world.Sync();
        CollectionAssert.AreEqual(new[] { Next }, world.Host.StandingWithoutBlocker().Select(n => n.Origin).ToArray(), "it is the group's");
        world.Host.Regroup(alone);
        Assert.AreEqual(1, world.Host.StandingWithoutBlocker().Count, "asked between the leave and the sync");
        world.Sync();
        CollectionAssert.AreEquivalent(new[] { Next, Spot }, world.Host.StandingWithoutBlocker().Select(n => n.Origin).ToArray());
    }

    [TestMethod]
    public void One_in_the_party_holds_the_groups_cell_alone()
    {
        using var world = new CreatedCritterLine5547Tests.World();
        var (group, session) = AreaAiHostLookupTests.Group();
        using var _ = session;
        var companion = group.Companions.Single();
        var live = new Live(world);
        var overlay = new AreaPcOverlay(live);
        // The host still holds it on its creation cell (its next sync drops it).
        world.Host.SyncCreated([new(companion.Entity, companion.Speaker.Row with { Key = companion.Key with { RuntimeMap = Map } }, Spot)]);
        Assert.IsTrue(overlay.Pc()!.Occupied.Contains(world.Grid.Chart.ToChart(new(Spot.X, Spot.Y))));
        live.Companions = group;
        Assert.IsTrue(group.OccupancyForPc().Occupied.SetEquals(overlay.Pc()!.Occupied));
    }
}
