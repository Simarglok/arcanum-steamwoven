using Arcanum.Data.Content;
using Arcanum.Data.Fixes;
using Arcanum.Data.Maps;
using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Session;
using Arcanum.TerrainViewer.Core;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// ARC-SCRIPT-4165 opt-in (<c>DAT_ROOT</c>, the game folder; <c>ARC_DOC_ROBBERY_SAVE</c>, a session save taken after the Shrouded Hills bank robbery's payment talk, only read): the NPC the talk sent
/// to the clinic stands beyond the original request's reach of it, and the Steamwoven far walk, planned again after every segment as the walk goal does, has a route all the way there. A planner-level check: no AI host or goal runs, and such a save's own script walk has already ended, so the loaded game does not walk it (ledger DOC6). Numbers only.
/// </summary>
[TestClass]
public sealed class AreaFarWalkHomeRealDataTests
{
    // The clinic tile of the dialog script's walk (line 22) and day standpoint (line 23).
    private static readonly CellCoord Clinic = new(90218, 84155);

    [TestMethod, TestCategory("RealData")]
    public void The_far_walk_has_a_route_from_the_saves_sent_home_npc_to_the_clinic()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root || Environment.GetEnvironmentVariable("ARC_DOC_ROBBERY_SAVE") is not { Length: > 0 } file)
        { Assert.Inconclusive("DAT_ROOT and ARC_DOC_ROBBERY_SAVE are required for the opt-in check; this is not a synthetic pass."); return; }
        var decoded = GameSessionSnapshotCodec.TryDecode(File.ReadAllText(file));
        Assert.IsNotNull(decoded.Snapshot, $"{decoded.Failure} {decoded.Path}");
        var snapshot = decoded.Snapshot;
        var made = GameSessionOwner.Restore(snapshot, new(snapshot.Identity, snapshot.Clock.Profile, new OwnerEpoch(Guid.NewGuid())));
        Assert.IsNotNull(made.Owner, made.Failure.ToString());
        using var session = made.Owner;

        var map = new SessionMapId(1);
        var sent = session.QueryMapChanges(map).Where(change => change.Key.Property == "npc.standpoint.day" && change.Value == (((long)Clinic.Y << 32) | (uint)Clinic.X)).Select(change => change.Key.Entity!).Single();
        Assert.IsNull(session.QueryPcLeader(sent), "the heartbeat disbanded it");
        var stands = AreaCompanionPlacement.Decode(session.QueryMapChange(map, AreaCompanionPlacement.Key(sent))!.Value)!.Value.World;
        Assert.IsTrue(Math.Max(Math.Abs(stands.X - Clinic.X), Math.Abs(stands.Y - Clinic.Y)) >= OriginalPathRequest.DirectLimit, $"stands {stands}");

        var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var main = catalog.Maps.Single(candidate => candidate.Name.Equals("arcanum1-024-fixed", StringComparison.OrdinalIgnoreCase));
        using var owner = AreaMapPlans.CreateWindow(stack, catalog, main.Name, WorldSectorCoordinate.Containing(new(stands.X, stands.Y)), data: DataFixProfile.Steamwoven).Plan!.Open();
        var area = owner.LoadStrict();
        var chart = AreaChart.For(area);
        var source = new AreaRouteSource(AreaStepInspector.InspectWholeMap(area, stack, main.AggregatePath, 1), chart);

        var at = chart.ToChart(new AreaStepCell(stands.X, stands.Y));
        var to = chart.ToChart(new AreaStepCell(Clinic.X, Clinic.Y));
        Assert.AreEqual(RouteOutcome.NoRoute, RoutePlanner.Plan(source, at, to).Outcome, "the original's request (Original mode)");
        var far = 0;
        var segments = 0;
        for (; at != to && segments < 40; segments++)
        {
            var plan = RoutePlanner.Plan(source, at, to);
            if (plan.Outcome != RouteOutcome.Found) { plan = RouteCorridor.FarWalk(source, at, to) ?? plan; far++; }
            Assert.AreEqual(RouteOutcome.Found, plan.Outcome, $"segment {segments} from {chart.ToWorld(at)}: {plan.ReasonCode}");
            // The goal keeps one segment of the plan and asks again from its end.
            at = plan.Cells[Math.Min(RouteLimits.SegmentMaximum, plan.Cells.Count) - 1];
        }
        Assert.AreEqual(to, at);
        Console.WriteLine($"ARC-SCRIPT-4165 save stands={stands.X},{stands.Y} segments={segments} far-segments={far}");
    }
}
