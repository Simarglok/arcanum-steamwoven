using Arcanum.Data.Area;
using Arcanum.Data.Characters;
using Arcanum.Data.Combat;
using Arcanum.Data.Content;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>Opt-in ARC-AI-4169 check (DAT_ROOT = the game folder) on the Shrouded Hills window of the owner's replay: the two townsmen behind locked room doors walk between their night
/// and day standpoints, and a follower walks through the shop door that is locked by night. Entities, cells and counts only.</summary>
[TestClass]
public sealed class AreaNpcDoorsOriginalTests
{
    private static (TerrainLoadResult Result, string Root) Town()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in door check; this is not a synthetic pass."); return default; }
        var arguments = TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", Path.Combine(root, "modules", "Arcanum.dat"),
            "--resource", Path.Combine(root, "arcanum2.dat"), "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"),
            "--game-root", root, "--area-map", "arcanum1-024-fixed", "--area-map-sector", "1410,1315"]);
        return (AreaLoadOperation.Execute(1, arguments, default), root);
    }

    // The townsmen of the map data are moved away, as the live game's walkers are not where the data stores them.
    private static RoutePlan Plan(AreaChart chart, AreaStepSnapshot steps, IReadOnlyDictionary<AreaObjectKey, AreaPortalPassage>? passages, (long X, long Y) from, (long X, long Y) to,
        IReadOnlySet<AreaObjectKey>? gone = null)
    {
        CellCoord Cell((long X, long Y) world) => chart.ToChart(new AreaStepCell(world.X, world.Y));
        var overlay = gone is null ? null : new AreaOccupancy(gone, []);
        return RoutePlanner.PlanApproach(new AreaRouteSource(steps, chart, () => overlay, () => passages, crittersPass: () => true), Cell(from), Cell(to));
    }

    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void TheTownsmenBehindLockedRoomDoorsReachTheirDayStandpoints(RuleMode mode)
    {
        var (result, root) = Town();
        var area = result.Area!;
        var portals = AreaPortals.From(area.Snapshot, area.Plan);
        var chart = AreaChart.For(area.Snapshot);
        using var session = ConversationSessionFixture.Create(area.Snapshot.RuntimeMap);
        session.SelectRules(mode);
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var table = AiParameterTable.Open(stack).Table!;
        // The night standpoint, the day standpoint and the NPC (the owner's save shows the first two still on the night one at 07:44).
        (string Npc, (long, long) Night, (long, long) Day)[] cases =
        [
            ("oid:0e9d1026feaff467ee2302bed9157915ae6bf3ac242b1ca33b3052edf53cfb43", (90226, 84147), (90227, 84154)),
            ("oid:21d87b8382a0039f2bc410a598011474fb5bc1c0cc78324510a0e5920b9e6dfb", (90239, 84146), (90243, 84156)),
        ];
        foreach (var (npc, night, day) in cases)
        {
            var row = area.Snapshot.Objects.Single(o => AreaUseScriptHost.EntityId(o) == npc);
            Assert.AreNotEqual(0, table.Lookup(CombatFieldReader.Read(row).Fields!.Npc!).Row!.OpensPortals, npc + " handles doors");
            var steps = result.AreaStepSnapshot!;
            var gone = area.Snapshot.Objects.Where(o => o.Type == CombatFieldReader.NpcType).Select(o => o.Key).ToHashSet();
            var asHero = Plan(chart, steps, portals.Passages(session), night, day, gone);
            var asFree = Plan(chart, steps, portals.Passages(session, npc), night, day, gone);
            var back = Plan(chart, steps, portals.Passages(session, npc), day, night, gone);
            Console.WriteLine($"ARC-AI-4169 npc={npc[..14]} asHero={asHero.Outcome} asFree={asFree.Outcome} cells={asFree.Cells.Count} back={back.Outcome}");
            Assert.AreEqual(RouteOutcome.Found, asFree.Outcome, npc);
            Assert.AreEqual(RouteOutcome.Found, back.Outcome, npc);
            Assert.IsTrue(asHero.Outcome != RouteOutcome.Found || asHero.Cells.Count > asFree.Cells.Count, "the room's door is locked to the hero");
        }
    }

    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void AFollowerWalksThroughTheShopDoorLockedByNight(RuleMode mode)
    {
        var (result, _) = Town();
        var area = result.Area!;
        var portals = AreaPortals.From(area.Snapshot, area.Plan);
        var chart = AreaChart.For(area.Snapshot);
        using var session = ConversationSessionFixture.Create(area.Snapshot.RuntimeMap);
        session.SelectRules(mode);
        // The pair of doors (flags 0x41: locked by night) the hero opened in the replay; Doc stayed at (90250,84179) outside them.
        var doors = portals.All.Where(p => p.Cell.Y == 84178 && p.Cell.X is 90248 or 90249).ToArray();
        Assert.AreEqual(2, doors.Length);
        Assert.IsTrue(doors.All(d => d.Baseline.Flags == 0x41));
        var steps = result.AreaStepSnapshot!;
        var outside = (90250L, 84179L);
        var inside = new[] { (90249L, 84175L), (90249L, 84176L), (90248L, 84176L), (90250L, 84176L) }
            .First(c => Plan(chart, steps, portals.Passages(session, "oid:x"), outside, c).Outcome == RouteOutcome.Found);
        var asBefore = Plan(chart, steps, null, outside, inside);
        Console.WriteLine($"ARC-AI-4169 shop inside={inside} withoutPassages={asBefore.Outcome}");
        // A follower: any speaker of the window, forced into the party and stood outside the doors.
        var templates = AreaConversationHost.FindSpeakers(area.Snapshot)
            .Select(s => AreaCompanionTemplate.From([s], area.Plan, area.Snapshot.Visuals, chart, new(area.Snapshot.RuntimeMap), _ => AreaCompanionRoster.Virgil))
            .First(t => t.Count == 1);
        var entity = templates.Single().Entity;
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, entity).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetMapChange(session.Version, new(area.Snapshot.RuntimeMap), AreaCompanionPlacement.Key(entity),
            AreaCompanionPlacement.Encode(new((int)outside.Item1, (int)outside.Item2), NeighborDirection.XPlus)).Disposition);
        var group = AreaCompanionGroup.Create(templates, steps, chart, session, new(area.Snapshot.RuntimeMap), SimulationTime.At(0));
        var follower = group.Companions.Single();
        var host = new AreaDoorHost(session, portals, () => [], (_, _) => { });
        var opened = new List<string>();
        group.Passages = who => portals.Passages(session, who);
        group.StepDoors = (who, step) =>
        {
            foreach (var door in portals.CrossedClosed(session, step, open: true)) { opened.Add(door.Entity); Assert.IsTrue(host.OpenNow(door)); }
            return true;
        };
        CellCoord Cell((long X, long Y) world) => chart.ToChart(new AreaStepCell(world.X, world.Y));
        var pc = Cell(inside with { Item2 = inside.Item2 - 1 });
        var grid = new AreaGridSession(steps, SimulationTime.At(0), StepDuration.Of(1, 4), chart: chart, start: pc) { Occupancy = group.OccupancyForPc, Portals = () => portals.Passages(session) };
        for (var i = 1; i <= 200; i++) { grid.Advance(SimulationTime.At(i, 4), []); group.Drive(session, grid.State, SimulationTime.At(i, 4)); }
        var cell = chart.ToWorld(follower.Grid.State.CommittedCell);
        Console.WriteLine($"ARC-AI-4169 follower ends {cell.X},{cell.Y} doorsOpened={string.Join(",", opened)}");
        Assert.IsTrue(cell.Y < 84178, group.Status());
        Assert.IsTrue(opened.Any(e => doors.Any(d => d.Entity == e)), "the follower opened one of the doors");
    }
}
