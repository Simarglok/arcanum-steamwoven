using Arcanum.Data.Area;
using Arcanum.Data.Characters;
using Arcanum.Data.Combat;
using Arcanum.Data.Content;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

[TestClass]
public sealed class DernholmGuardTests
{
    private static TerrainLoadResult Town()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in guard check; this is not a synthetic pass."); return null!; }
        var arguments = TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", Path.Combine(root, "modules", "Arcanum.dat"),
            "--resource", Path.Combine(root, "arcanum2.dat"), "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"),
            "--game-root", root, "--area-map", "arcanum1-024-fixed", "--area-map-sector", "1235,1649"]);
        return AreaLoadOperation.Execute(1, arguments, default);
    }

    // ARC-AI-4587. Report positions and goal 7 destinations relative to (79000,105500).
    // Join on the NPC's placement, not the bed nearest to the saved position.
    private record Guard(int HomeX, int HomeY, int X, int Y, int Index, int ToX, int ToY, bool Night);

    [TestMethod, TestCategory("RealData")]
    public void Barracks_walks_at_nine_distinguish_a_blocked_bed_from_a_closed_door()
    {
        Guard[] guards =
        [
            new(57,87, 62,89, 1, 57,87, true),
            new(51,87, 57,89, 1, 51,87, true),
            new(51,91, 55,89, 1, 51,91, true),
            new(57,92, 59,89, 1, 57,92, true),
            new(60,92, 61,93, 1, 59,89, false),
            new(63,87, 70,90, 0, 63,87, false),
        ];
        var result = Town();
        var area = result.Area!;
        var chart = AreaChart.For(area.Snapshot);
        var portals = AreaPortals.From(area.Snapshot, area.Plan);
        using var session = ConversationSessionFixture.Create(area.Snapshot.RuntimeMap);
        session.SelectRules(RuleMode.Steamwoven);
        using var stack = ContentStack.Open(ContentMountPlan.Discover(Environment.GetEnvironmentVariable("DAT_ROOT")!).Plan!).Stack!;
        var table = AiParameterTable.Open(stack).Table!;
        var rows = area.Snapshot.Objects;
        var beds = AreaBeds.Beds(rows).ToArray();
        var npcs = rows.Where(o => o.Type == AreaNpcRouteReader.NpcType).ToArray();
        // Static spawns are stale. Isolate the terrain, portals and scenery from moving actors.
        var moved = npcs.Select(o => o.Key).ToHashSet();
        static RouteLocation World(int x, int y) => new((uint)(79000 + x), (uint)(105500 + y));
        CellCoord Cell(RouteLocation p) => chart.ToChart(new AreaStepCell(p.X, p.Y));
        foreach (var g in guards)
        {
            var home = World(g.HomeX, g.HomeY);
            var row = npcs.Single(o => o.WorldX == home.X && o.WorldY == home.Y);
            var route = AreaNpcRouteReader.Read(row).Route!;
            var bed = beds.Single(o => o.WorldX == home.X && o.WorldY == home.Y);
            Assert.AreEqual(new AreaRouteLocation(home.X, home.Y), route.StandpointDay);
            Assert.AreEqual(route.StandpointDay, route.StandpointNight);
            Assert.AreEqual(g.Night ? 0x44u : 0x42u, route.NpcFlags);
            var from = World(g.X, g.Y);
            var to = World(g.ToX, g.ToY);
            var facts = new NpcRouteFacts(false, false, false, 9, route.NpcFlags, 1, 1, from,
                route.Waypoints.Select(p => new RouteLocation(p.X, p.Y)).ToArray(), g.Index, home, home);
            var patrol = NpcRouteRules.UnforcedWaypoints(facts);
            Assert.AreEqual(!g.Night, patrol.Answer);
            var step = patrol.Answer ? patrol : NpcRouteRules.UnforcedStandpoint(facts, () => false);
            Assert.AreEqual(NpcRouteOutcome.StartWalk, step.Outcome);
            Assert.AreEqual(to, step.Target, g.ToString());

            // WS2, WS14: only the standpoint is gated at 21. Hold the position fixed to isolate the clock.
            var night = facts with { Hour = 21 };
            var duty = NpcRouteRules.UnforcedWaypoints(night);
            Assert.AreEqual(g.Night, duty.Answer);
            if (g.Night)
            {
                Assert.AreEqual(NpcRouteOutcome.StartWalk, duty.Outcome);
                Assert.AreNotEqual(home, duty.Target);
            }
            else
            {
                Assert.AreEqual(NpcRouteOutcome.NoStep, NpcRouteRules.UnforcedStandpoint(night, () => false).Outcome);
                var rest = NpcRouteRules.UnforcedStandpoint(night, () => true);
                // The walker at (61,93) is already beside its own bed, despite its daytime patrol.
                Assert.AreEqual(g.HomeX == 60 ? NpcRouteOutcome.AtStandpoint : NpcRouteOutcome.StartWalk, rest.Outcome);
                Assert.AreEqual(home, rest.Standpoint ?? rest.Target);
            }

            Assert.AreNotEqual(0, table.Lookup(CombatFieldReader.Read(row).Fields!.Npc!).Row!.OpensPortals);
            var blocked = portals.All.ToDictionary(p => p.Key, _ => AreaPortalPassage.Blocked);
            var open = portals.All.ToDictionary(p => p.Key, _ => AreaPortalPassage.Open);
            foreach (var doors in new[] { portals.Passages(session, AreaUseScriptHost.EntityId(row)), open, blocked })
            {
                AreaRouteSource Source(HashSet<AreaObjectKey> gone) =>
                    new(result.AreaStepSnapshot!, chart, () => new AreaOccupancy(gone, []), () => doors, crittersPass: () => true);
                var source = Source(moved);
                var exact = RoutePlanner.Plan(source, Cell(from), Cell(to));
                Assert.AreEqual(to == home ? RouteOutcome.NoRoute : RouteOutcome.Found, exact.Outcome, g.ToString());
                if (to != home) continue;
                // ARC-WORLD-4161: the exact request fails on the bed, so goal 7 asks the second one, which walks to the cell beside it.
                var approach = RoutePlanner.PlanApproach(source, Cell(from), Cell(to));
                if (doors == blocked && g.X == 70)
                {
                    // The eastern day patrol is outside. Denying every portal cuts it off even from the adjacent cell.
                    Assert.AreEqual(RouteOutcome.NoRoute, approach.Outcome);
                    continue;
                }
                Assert.AreEqual(RouteOutcome.Found, approach.Outcome, g.ToString());
                var end = chart.ToWorld(approach.Target);
                Assert.AreEqual(1L, Math.Max(Math.Abs(end.X - home.X), Math.Abs(end.Y - home.Y)));
                var withoutBed = Source([.. moved, bed.Key]);
                Assert.AreEqual(RouteOutcome.Found, RoutePlanner.Plan(withoutBed, Cell(from), Cell(to)).Outcome);
            }
        }
    }

    // Synthetic control. The same bed serves both periods. Start beside it or outside WS9's radius.
    [TestMethod]
    [DataRow(true, true)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    public void Night_patrol_takes_over_at_21_after_daytime_rest_or_a_pending_walk(bool adjacent, bool skip)
    {
        var home = (adjacent ? 11 : 15, 20);
        var bed = new AreaObjectKey(new string('b', 64), 1, AreaSourceKind.Static, 0, 7, 700L, new string('c', 64), 100);
        var seats = new AreaBedOccupancy();
        var scene = AreaAiRouteTests.Open(AreaAiRouteTests.Npc(0x44, [(23, 21)], 0, home, home),
            beds: new AreaAiBeds(seats, () => [(bed, new CellCoord(home.Item1, home.Item2))]));
        using var session = scene.Session;
        var host = scene.Host;
        var npc = scene.Npc;
        void Jump(long ms) => Assert.AreEqual(ClockMutationDisposition.Changed,
            session.JumpClocks(session.QueryClockSnapshot().Token, ms).Disposition);
        const long hour = 3_600_000;
        Jump(18 * hour); // fixture starts at 15
        Assert.AreEqual(9, session.QueryClockSnapshot().Hour);
        host.RunRoutine(npc);
        Assert.AreEqual(adjacent, host.Sleeping(npc));
        Assert.AreEqual(adjacent, seats.Occupant(bed) == npc);
        if (!adjacent)
        {
            Assert.AreEqual(GoalType.MoveNearTile, host.RunOf(npc)!.Bottom.Goal);
            Assert.AreEqual(new CellCoord(15, 20), host.RunOf(npc)!.Bottom.Tile);
        }
        if (skip) Jump(12 * hour);
        else
        {
            Jump(12 * hour - 800);
            Assert.AreEqual(20, session.QueryClockSnapshot().Hour);
            host.RunRoutine(npc);
            Assert.AreEqual(adjacent, host.Sleeping(npc));
            session.BeginFrame(0).Frame!.End();
            var frame = session.BeginFrame(100).Frame!;
            Assert.AreEqual(800L, frame.Step(800).GameMs);
            frame.End();
        }
        Assert.AreEqual(21, session.QueryClockSnapshot().Hour);
        host.RunRoutine(npc);
        Assert.IsFalse(host.Sleeping(npc));
        Assert.IsNull(seats.Occupant(bed));
        if (adjacent) host.RunRoutine(npc); // the first pass woke the sleeper
        Assert.AreEqual(GoalType.MoveNearTile, host.RunOf(npc)!.Bottom.Goal);
        Assert.AreEqual(new CellCoord(23, 21), host.RunOf(npc)!.Bottom.Tile);
    }
}
