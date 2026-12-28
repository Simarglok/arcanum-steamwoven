using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Objects;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Travel;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-DEV-4448 scenario (<c>DAT_ROOT</c>, the game folder; viewer rules slice S2e): the game-state half of the windowed smoke stage <c>encounters</c> (ARC-WORLD-1159), headless over the kit's world on the start map's
/// wilderness sector. The module's real tables are read, a critter prototype of one of their rows is taken and a synthetic table set (a 100 per cent chance everywhere, power "easy", one table with one row of three of
/// that critter) takes their place so that the draw cannot miss. Four forced rolls (the clock is jumped to the armed event's deadline; the frames fire it): plain, with the rest window open, with the world map open,
/// and a journey whose roll falls at the marker. The place of the roll is <see cref="AreaEncounterSites"/> and what a fired roll does to the windows is <see cref="AreaEncounterAftermath"/>: the viewer's own decisions.
/// What stays in the windowed stub: the world map panel closing with the roll and its opener refused (message 602) for 4,000 real milliseconds; the made critters' goods (the viewer's restock host) are not generated here.
/// </summary>
[TestClass]
public sealed class QuestScenarioEncountersRealDataTests
{
    private const string Map = QuestScenarioWindowWalkRealDataTests.Map;
    private static readonly AreaSectorCoordinate Wild = new(1384, 239);

    private static string Root() => Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root ? root : "";

    [TestMethod, TestCategory("RealData")]
    public void Four_forced_rolls_make_critters_close_the_windows_and_a_journey_roll_lands_at_the_marker()
    {
        if (Root() is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var world = QuestWorld.Open(root, Map, default, sector: Wild);
        var session = world.Session;
        world.StartAi();
        var data = world.WorldData;
        Assert.AreEqual(world.MapNumber, data.StartRuntime, "the wilderness is on the start map");
        Assert.AreEqual(EncounterTablesStatus.Loaded, data.Encounters.Status, "the module's tables: " + data.Encounters.Detail);
        Assert.IsNotNull(world.EncounterSite(), "the hero stands in no named area of the start map");
        var hero = world.HeroCell;
        var map = new SessionMapId(world.MapNumber);
        // Probe the file ID, then feed the original basic number to the synthetic table.
        var read = ContentPrototypes.Open(world.Stack).Read;
        var slot = data.Encounters.Tables.SelectMany(rows => rows).SelectMany(row => row.Groups)
            .FirstOrDefault(group => CreatedObjectRows.Critter(read, group.Prototype, SessionCreatedObject.CritterPrefix + "1", world.MapNumber, 0, 0).Row is not null);
        var prototype = slot.Prototype;
        Assert.AreNotEqual(0, prototype, "a row of the module's tables names a critter prototype that reads");
        // The synthetic tables: every chart is one circle round the hero that covers the whole map window; table 0 holds one row.
        var circle = $"{hero.X}, {hero.Y}, 4000, ";
        var tables = EncounterTables.Parse([(EncounterTables.FrequencyBase, circle + "100"), (EncounterTables.PowerBase, circle + "easy"), (EncounterTables.OverrideBase, circle + "0"),
            (EncounterTables.TableCountLine, "0"), (EncounterTables.TableBase, $"100, First:{slot.BasicNumber}, 3-3")]);
        Assert.AreEqual(EncounterTablesStatus.Loaded, tables.Status, "the synthetic tables read: " + tables.Detail);
        world.EnableEncounters(tables);

        long Now() => session.QueryClockSnapshot().GameTimestampMs;
        long Deadline()
        {
            var deadlines = session.QueryRandomEncounterDeadlines();
            Assert.AreEqual(1, deadlines.Count, "one Random Encounters event is pending: " + string.Join(",", deadlines));
            return deadlines[0];
        }
        void JumpToDeadline(QuestWorld w, long leadMs)
        {
            var jump = Deadline() - leadMs - Now();
            if (jump <= 0) return;
            Assert.AreNotEqual(Arcanum.Simulation.Clock.ClockMutationDisposition.Rejected, session.JumpClocks(session.QueryClockSnapshot().Token, jump).Disposition, "the clock jumped to the deadline");
        }
        SessionEncounterNotice Fire(QuestWorld w, string label, long leadMs = 0)
        {
            var before = w.Aftermath.Fired;
            JumpToDeadline(w, leadMs);
            for (var i = 0; i < 60 && w.Aftermath.Fired == before; i++) w.Frames(1);
            Assert.IsTrue(w.Aftermath.Fired == before + 1 && w.Aftermath.Last is { Outcome: SessionEncounterOutcome.Fired }, $"{label}: a forced roll fired (outcome {w.Aftermath.Last?.Outcome} roll {w.Aftermath.Last?.Roll})");
            return w.Aftermath.Last!;
        }
        var made = new List<SessionCreatedObject>();
        void DestroyMade(QuestWorld w)
        {
            foreach (var critter in made)
                if (session.QueryCreatedObject(critter.Entity) is not null)
                    Assert.AreEqual(GameSessionDisposition.Changed, session.DestroyCreatedObject(session.Version, critter.Entity).Disposition, "a made critter is destroyed");
            made.Clear();
            w.Frames(2);
        }

        world.Frames(2);
        Assert.AreEqual(1, session.QueryRandomEncounterDeadlines().Count, "the first event pass armed the event");
        var armed = Deadline() - Now();
        Assert.IsTrue(armed is >= 300 * EncounterRules.MinuteMs and <= 700 * EncounterRules.MinuteMs, $"armed 300 to 700 game minutes ahead: {armed / EncounterRules.MinuteMs} min");
        var existing = session.QueryCreatedObjects(map).Select(o => o.Entity).ToHashSet(StringComparer.Ordinal);

        // ---- (1) plain: the critters on the ring spots ----
        var first = Fire(world, "plain");
        Assert.IsTrue(first.Table == 0 && first.Row == EncounterTables.TableBase && first.Made.Count + first.Lost == 3 && first.Made.Count >= 1, $"table 0, row 50000, three creatures rolled: made {first.Made.Count} lost {first.Lost} table {first.Table} row {first.Row}");
        Assert.IsTrue(first.Rearmed && session.QueryRandomEncounterDeadlines().Count == 1 && Deadline() > Now(), "the event re-armed itself");
        made.AddRange(first.Made);
        var location = first.Place!.Value.Location;
        Assert.IsTrue(location.X == hero.X && location.Y == hero.Y, $"the roll's place is the hero's tile (the map is closed): {location}");
        var now = session.QueryCreatedObjects(map).Where(o => !existing.Contains(o.Entity)).ToArray();
        Assert.IsTrue(now.Length == first.Made.Count && now.All(o => o.Kind == SessionCreatedKind.Critter && o.Prototype == prototype), "the session holds exactly the made critters of the prototype");
        Assert.IsTrue(first.Made.All(o => Math.Abs(o.Cell.X - hero.X) <= 2 * EncounterRules.Ring && Math.Abs(o.Cell.Y - hero.Y) <= 2 * EncounterRules.Ring), $"each stands near the ring spots: {string.Join(";", first.Made.Select(o => $"{o.Cell.X},{o.Cell.Y}"))}");
        Assert.IsTrue(session.QueryEncounterUses().Any(u => u.Line == EncounterTables.TableBase && u.Count == 1), "the row's use count rose");
        // Asked in the frame of the roll, before the AI moves one.
        foreach (var o in first.Made)
            Assert.AreEqual((NeighborDirection)Arcanum.Simulation.Combat.LineOfFireRules.Rotation(o.Cell, hero), world.Ai.FacingOf(o.Entity), $"{o.Entity} at {o.Cell} faces the hero");
        world.Frames(6);
        Assert.IsTrue(first.Made.All(o => world.Ai.Scene.Npcs.Any(n => n.Entity == o.Entity)), "the AI host holds each made critter");
        Assert.IsTrue(first.Made.All(o => world.QueuedInventories.Contains(o.Entity)), "each made critter's goods were queued (RK16)");
        DestroyMade(world);

        // ---- (2) the rest window open: the roll takes the rest chance and the window closes ----
        world.RestWindowOpen = true;
        var second = Fire(world, "rest");
        Assert.IsTrue(second.Place!.Value.RestWindowOpen && !world.RestWindowOpen, $"the rest window was open at the roll and is closed after it: open={world.RestWindowOpen}");
        made.AddRange(second.Made);
        DestroyMade(world);

        // ---- (3) the world map open: it closes with the roll and its opener is refused for 4 s ----
        world.OpenWorldMap();
        Assert.IsTrue(world.WorldMap is { Travelling: false }, "the world map opened");
        var third = Fire(world, "map");
        Assert.IsNull(world.WorldMap, "the world map closed with the roll");
        Assert.IsTrue(world.Aftermath.Locked(world.HostMs) && world.Aftermath.LockedUntilMs == world.HostMs + AreaEncounterAftermath.WorldMapLockMs, "the opener is locked for the 4,000 ms of 0x560720");
        // Two of its critters stay for the journey below: one joins the hero, the other is what it fights.
        Assert.IsTrue(third.Made.Count >= 2, $"two critters for the journey: {third.Made.Count}");
        var (follower, foe) = (third.Made[0].Entity, third.Made[1].Entity);
        made.AddRange(third.Made.Skip(2));
        DestroyMade(world);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, follower).Disposition, "a made critter follows the hero");
        world.Frames(2);
        SessionDangerResult Fight(QuestWorld w, string target) => session.SetDangerState(session.Version, new SessionDangerRequest
            { Entity = follower, State = DangerState.CombatFocus, Target = SessionCombatant.Critter(target), Facts = w.Ai.OrderFacts(follower).Setter });
        bool NoAttack() => session.QueryDanger(follower).Flags.HasFlag(DangerFlags.NoAttack);
        for (var frame = 0; frame < 200 && world.Aftermath.Locked(world.HostMs); frame++) world.Frames(1);
        Assert.IsFalse(world.Aftermath.Locked(world.HostMs), "the lock ran out");

        // ---- (4) a journey: the roll falls at the first step, at the marker, and the landing is there ----
        var worldMap = world.OpenWorldMap();
        var here = WorldTravelGeometry.Location(worldMap.Position, data.Width);
        var target = 0;
        foreach (var candidate in Enumerable.Range(1, data.TravelAreas.Count - 1).Where(a => data.TravelAreas[a].Radius > 0 && data.TravelAreas[a].Location != default
            && WorldTravelGeometry.Distance(data.TravelAreas[a].Location, here) > data.TravelAreas[a].Radius).OrderBy(a => WorldTravelGeometry.Distance(data.TravelAreas[a].Location, here)))
        {
            if (worldMap.AddArea(candidate) != AreaWorldMapRefusal.None) continue;
            target = candidate; break;
        }
        Assert.IsTrue(target > 0, "an area plans from here");
        var (steps, _) = worldMap.Estimate();
        Assert.IsTrue(steps >= 2, $"the journey has at least two steps: {steps}");
        // The deadline falls inside the first step's hour.
        JumpToDeadline(world, WorldJourney.MsPerSector / 2);
        // The start of the journey ends the follower's fight (0x4AA4A0); the encounter's end of it lifts NO_ATTACK (0x4AA580).
        Fight(world, foe);
        Assert.AreEqual(SessionCombatant.Critter(foe), session.QueryDanger(follower).Focus, "the follower fights as the journey starts");
        var firedBefore = world.Aftermath.Fired;
        Assert.IsFalse(world.Ai.Scene.HeroSwitchedOff(), "an open map without a journey leaves the hero on");
        Assert.AreEqual(AreaWorldMapRefusal.None, worldMap.Start(), "the journey started");
        Assert.IsTrue(worldMap.Travelling, "the map is travelling");
        Assert.IsTrue(NoAttack() && session.QueryDanger(follower).Focus is null, "the start of the journey stopped the follower's fight");
        // The hero is off while the journey runs, so the gate 0x4A8570 ends every NPC's pass (R5757-6).
        Assert.IsTrue(world.Ai.Scene.HeroSwitchedOff(), "the journey switches the hero off");
        Assert.AreEqual(AiGateStop.PcHidden, session.RunAiPass(session.Version, foe, world.Ai).Pass?.Gate?.Stop, "the critter that fights the hero does not pass the gate during the journey");
        for (var i = 0; i < 200 && world.Aftermath.Fired == firedBefore && worldMap.Travelling; i++) { world.JourneyStep(); world.Frames(1); }
        Assert.IsTrue(world.Aftermath.Fired == firedBefore + 1 && world.Aftermath.Last is { Outcome: SessionEncounterOutcome.Fired }, $"the roll fell during the journey: {world.Aftermath.Last?.Outcome} {world.Aftermath.Last?.Roll}");
        var fourth = world.Aftermath.Last!;
        made.AddRange(fourth.Made);
        var marker = fourth.Place!.Value.Location;
        Assert.IsTrue(marker.X != hero.X || marker.Y != hero.Y, $"the roll's place is the marker, not the hero's tile: {marker}");
        Assert.IsNull(world.WorldMap, "the map closed with the roll");
        Assert.IsFalse(world.Ai.Scene.HeroSwitchedOff(), "the end of the journey switches the hero on again");
        Assert.IsNull(session.QueryRealStep(SessionRealStep.WorldMapStep), "no travel step is left pending");
        Assert.IsTrue(world.Landing is { } landing && landing.X == marker.X && landing.Y == marker.Y, $"the journey ended in a landing where the marker stood: {world.Landing}");
        Assert.IsTrue(world.Aftermath.LockedUntilMs > 0, "the opener is locked after the roll");

        // The landing opens the window around the marker over the same session; the window holds the made critters and its AI host hosts them.
        var landed = world.MoveWindow(Map, new CellCoord(checked((int)marker.X), checked((int)marker.Y)));
        landed.StartAi();
        landed.EnableEncounters(tables);
        Assert.AreSame(session, landed.Session, "the session is carried");
        var actor = session.QueryActor();
        var off = Math.Max(Math.Abs(actor.Cell.X - marker.X), Math.Abs(actor.Cell.Y - marker.Y));
        Assert.IsTrue(actor.Map.RuntimeMap == data.StartRuntime && off <= 64, $"the actor stands {off} tiles from the marker (landing where the marker stood)");
        Assert.IsTrue(fourth.Made.All(o => Math.Abs(o.Cell.X - marker.X) <= 2 * EncounterRules.Ring && Math.Abs(o.Cell.Y - marker.Y) <= 2 * EncounterRules.Ring), $"the critters stand round the marker: {string.Join(";", fourth.Made.Select(o => $"{o.Cell.X},{o.Cell.Y}"))}");
        Assert.IsFalse(NoAttack(), "the encounter lifted the stop");
        // The route is still there at the next open, from the hero's new place.
        var reopened = landed.OpenWorldMap();
        Assert.IsTrue(reopened.Waypoints.Count == 1 && !reopened.Travelling && reopened.Waypoints[0].End == worldMap.Waypoints[0].End, $"the encounter kept the route: {reopened.Waypoints.Count}");
        landed.CloseWorldMap();
        Fight(landed, fourth.Made[0].Entity);
        Assert.AreEqual(SessionCombatant.Critter(fourth.Made[0].Entity), session.QueryDanger(follower).Focus, "the follower fights the encounter's critters at once");
        landed.Frames(12);
        Assert.IsTrue(fourth.Made.All(o => session.QueryCreatedObject(o.Entity) is not null), "the made critters are still the session's");
        var hosted = fourth.Made.Count(o => landed.Ai.Scene.Npcs.Any(n => n.Entity == o.Entity));
        foreach (var made4 in fourth.Made)
            Assert.AreEqual((NeighborDirection)Arcanum.Simulation.Combat.LineOfFireRules.Rotation(made4.Cell, new(checked((int)marker.X), checked((int)marker.Y))), landed.Ai.FacingOf(made4.Entity), $"{made4.Entity} at {made4.Cell} faces the marker");
        Assert.AreEqual(fourth.Made.Count, hosted, $"the AI host of the landing's window holds the made critters: {hosted} of {fourth.Made.Count}");
    }
}
