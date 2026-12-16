using Arcanum.Data.Area;
using Arcanum.Data.Maps;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.World;
using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core.Scenario;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// Opt-in ARC-DEV-4418 scenario (<c>DAT_ROOT</c>, the game folder): the hero's script teleport to another map and back, headless (the game-state half of the retired
/// smoke stage <c>talk-teleport</c>, ARC-WORLD-2261 ledger TT20): the installed script 2591 (the door script of K'na Tha) run as a deferred call of the hero queues a script transfer to
/// another map, the change of place applies it (the session's request and process through <c>AreaMapChange</c>, the same decisions as the viewer's) and the hero stands on the arrival cell
/// with no transfer left pending; script 2595 (a door script of that map) brings the hero back to the main map. Ids only; no game text is read or printed.
/// </summary>
[TestClass]
public sealed class QuestScenarioMapChangeRealDataTests
{
    private const int ToKnaTha = 2591, ToMain = 2595;
    private static readonly CellCoord TownArea = new(90226, 84176);

    [TestMethod, TestCategory("RealData")]
    public void A_script_teleport_takes_the_hero_to_another_map_and_back()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var main = QuestWorld.Open(root, "Arcanum1-024-fixed", TownArea);
        var mainMap = main.MapNumber;
        var there = Teleport(main, ToKnaTha);
        Assert.AreNotEqual(mainMap, there.MapNumber, "the hero is on another map");
        var back = Teleport(there, ToMain);
        Assert.AreEqual(mainMap, back.MapNumber, "the hero is on the main map again");
        Assert.AreEqual(back.Session.QueryActor().Map.RuntimeMap, mainMap, "the session has the hero on the main map");
    }

    /// <summary>
    /// The game-state half of the retired smoke stage <c>roundtrip</c> (ARC-RENDER-024): from the shown window, the use of an exit object to another map (from a cell the use rule accepts), then on that map the use of an
    /// exit back to this one; the session is the one carried and the hero stands on each arrival cell. (The window centre of the arrival and the drawing stay in the windowed stub.)
    /// </summary>
    [TestMethod, TestCategory("RealData")]
    public void An_exit_used_on_the_main_map_leads_out_and_an_exit_there_leads_back()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var main = QuestWorld.Open(root, "Arcanum1-024-fixed", TownArea);
        var session = main.Session; var home = main.MapNumber;
        var there = UseExit(main, site => site.DestinationRuntime != home) ?? throw new AssertFailedException("the town window has an exit to another map");
        Assert.AreNotEqual(home, there.MapNumber);
        Assert.AreSame(session, there.Session, "the session is carried out");
        var back = UseExit(there, site => site.DestinationRuntime == home) ?? throw new AssertFailedException("the other map has an exit back");
        Assert.AreEqual(home, back.MapNumber);
        Assert.AreSame(session, back.Session, "the session is carried back");
        // ARC-DEV-4446: the map with exits back to it is a whole map, and the arrival on the main map lies in the centre sector of the window it opens.
        Assert.IsNull(there.WindowCentre, "the other map is shown whole");
        Assert.IsNotNull(back.WindowCentre, "the main map is shown as a window");
        Assert.AreEqual(back.WindowCentre!.Value, new AreaSectorCoordinate(back.HeroCell.X >> 6, back.HeroCell.Y >> 6), "the arrival is inside the window centre");
    }

    /// <summary>
    /// The game-state half of the retired smoke stage <c>follower-home</c> (ARC-DEV-116, B09; ARC-DEV-351 TG9): a follower carried to another map by the hero's exit is a visitor there; its carry gave it the map it left as its teleport map; the hero
    /// releases it, the AI host's forced pass asks for its change of place to that map and the frame's ping carries it out: it stands on its home map again, the destination's group no longer holds it, the hero stays, the slot is empty and
    /// its teleported mark waits on the home map. (The visitor's barter window and the exit click stay in the windowed stub.)
    /// </summary>
    [TestMethod, TestCategory("RealData")]
    public void A_released_follower_carried_to_another_map_goes_home_by_the_frames_ping()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var main = QuestWorld.Open(root, "Arcanum1-024-fixed", TownArea);
        var home = main.MapNumber;
        var entity = main.AddCompanion(1324);
        var there = UseExit(main, site => site.DestinationRuntime != home) ?? throw new AssertFailedException("the town window has an exit to another map");
        var session = there.Session;
        var companion = there.Group()?.Companions.SingleOrDefault(c => c.Entity == entity) ?? throw new AssertFailedException("the follower is a visitor of the destination's group");
        var homeMap = companion.Template.Home;
        Assert.AreEqual(home, homeMap.RuntimeMap);
        Assert.AreEqual(home, session.QueryTeleportMap(entity), "the carry gave it the map it left as its teleport map");
        Assert.IsTrue(there.TeleportedNotices.Any(n => n.Entity == entity), "the open of the destination notified the carried follower");
        Assert.IsTrue(session.QueryTeleportedMarks(new SessionMapId(there.MapNumber)).All(mark => mark.Entity != entity), "no teleported mark of it waits on the destination");
        there.StartAi();
        Assert.AreNotEqual(GameSessionDisposition.Rejected, session.LeaveParty(session.Version, entity, new PartyLeave(Force: true)).Disposition, "the hero released the companion");
        there.Frames(1);
        Assert.IsTrue(there.Group()?.Companions.Any(c => c.Entity == entity) == true, "the released companion still stands here");
        var host = there.Ai;
        Assert.IsTrue(host.RunCompanions.Contains(entity), "the AI host runs the free companion");
        // The tick's forced pass: the standpoint step only when the waypoint step did nothing (RL17).
        if (!host.RunWaypoints(entity)) host.RunStandpoints(entity);
        var route = host.TraceOf(entity)?.Route;
        Assert.IsTrue(route is not null && route.Contains("RequestTeleport", StringComparison.Ordinal) && route.Contains($"to map {home}", StringComparison.Ordinal), $"the forced pass asked for the change of place to its teleport map: {route}");
        var change = there.PingNpcChange();
        Assert.AreEqual(AreaMapChange.NpcChangeKind.Homecoming, change.Kind, $"the frame's ping carried out the homecoming: {change.Kind} {change.Run?.Status} {change.Run?.Failure} {change.Run?.StoppedAt}");
        var where = AreaCompanionPlacement.Where(session, homeMap, entity);
        Assert.IsTrue(where.Error is null && where.Map == homeMap, $"the companion's place is its home map again: {where.Map.RuntimeMap} {where.Error}");
        Assert.IsFalse(there.Group()?.Companions.Any(c => c.Entity == entity) == true, "the destination's group no longer holds it");
        Assert.AreEqual(there.MapNumber, session.QueryActor().Map.RuntimeMap, "the hero stays on the destination");
        Assert.IsTrue(session.QueryChangeOfPlace() is null && !session.ChangeOfPlaceInProgress, "the slot is empty again");
        Assert.AreEqual(home, session.QueryTeleportMap(entity), "the tie to its map stays");
        var mark = session.QueryTeleportedMarks(homeMap).SingleOrDefault(m => m.Entity == entity);
        Assert.AreEqual(entity, mark.Entity, "the homecoming left its teleported mark on the home map");
        Assert.IsTrue(where.Placement is not { } placement || placement.World == mark.Cell, "the mark is on the cell the companion was placed on");
        // ARC-DEV-351 (TG9, RL27), the return trip: the hero goes back to the former follower's home map through an exit that leads there; the open of the home map takes its mark off and notifies it on the cell it was written on.
        var back = UseExit(there, site => site.DestinationRuntime == home) ?? throw new AssertFailedException("the destination has an exit back to the home map");
        Assert.AreSame(session, back.Session, "the hero stands on the home map in the same session");
        Assert.IsTrue(session.QueryTeleportedMarks(homeMap).All(m => m.Entity != entity), "the open took the former follower's mark off");
        Assert.IsTrue(back.TeleportedNotices.Any(n => n.Entity == entity && n.Cell == new CellCoord(checked((int)mark.Cell.X), checked((int)mark.Cell.Y))), "the open notified the former follower on the cell its mark was written on");
    }

    // Uses the first exit object of the shown window whose site matches, from a cell the use rule accepts (a ring around the object); null when the window has none.
    internal static QuestWorld? UseExit(QuestWorld world, Func<MapTransitionSite, bool> wanted)
    {
        var transfers = world.Transfers!;
        foreach (var key in transfers.Triggers)
        {
            if (transfers.Site(key) is not { } site || !wanted(site) || transfers.Refusal(site) is not null) continue;
            var row = transfers.Object(key);
            for (var dx = -2; dx <= 2; dx++)
                for (var dy = -2; dy <= 2; dy++)
                {
                    var actor = new AreaStepCell(row.WorldX!.Value + dx, row.WorldY!.Value + dy);
                    if (!transfers.Map.Chart.Contains(transfers.Map.Chart.ToChart(actor))) continue;
                    if (transfers.RequestUse(key, actor).Outcome != AreaUseOutcome.Accepted) continue;
                    var pending = world.PendingTransfer!;
                    var next = world.ApplyTransfer();
                    Assert.AreEqual(pending.To.Runtime, next.MapNumber, "the destination map is shown");
                    Assert.AreEqual(new CellCoord(checked((int)pending.Arrival.X), checked((int)pending.Arrival.Y)), next.HeroCell, "the hero stands on the arrival cell");
                    Assert.IsNull(next.PendingTransfer, "no transfer is left pending");
                    return next;
                }
        }
        return null;
    }

    private static QuestWorld Teleport(QuestWorld world, int script)
    {
        var pc = new SessionScriptRole(new SessionMapId(world.MapNumber), SessionEventKinds.PlayerEntity);
        Assert.IsNull(world.PendingTransfer, "no transfer is pending before the run");
        Assert.IsTrue(world.Talk.RunCall(new(script, 0, pc, pc), out var detail), $"script {script} ran as a deferred call: {detail}");
        var pending = world.PendingTransfer;
        Assert.IsTrue(pending is { ByTalkScript: true } && pending.To.Runtime != world.MapNumber, $"script {script}'s teleport queued as a script transfer to another map ({detail})");
        var next = world.ApplyTransfer();
        Assert.AreEqual(pending!.To.Runtime, next.MapNumber, "the destination map is shown");
        Assert.AreEqual(new CellCoord(checked((int)pending.Arrival.X), checked((int)pending.Arrival.Y)), next.HeroCell, "the hero stands on the arrival cell");
        Assert.IsNull(next.PendingTransfer, "no transfer is left pending");
        Assert.AreEqual(next.MapNumber, next.Session.QueryActor().Map.RuntimeMap, "the session writes the hero on the destination map");
        return next;
    }
}
