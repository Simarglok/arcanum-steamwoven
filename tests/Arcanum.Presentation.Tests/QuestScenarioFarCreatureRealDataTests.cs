using Arcanum.Data.Area;
using Arcanum.Data.Maps;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in scenario (<c>DAT_ROOT</c>, the game folder): creatures of the main map that have gone so far that a window around the hero holds neither their first cells nor the sectors next to it (ledger R6804-1). They are in
/// the window once, where the session recorded them, after a map change, a load and window moves, with their things; and an animal that follows the hero by itself gets that far. (The drawing is the smoke stage <c>fallen-place</c>.)
/// </summary>
[TestClass]
public sealed class QuestScenarioFarCreatureRealDataTests
{
    private const string Map = "Arcanum1-024-fixed";
    private static readonly CellCoord CrashSite = new(92958, 82592);

    private static long Sectors(AreaObjectRecord row, AreaSectorCoordinate centre) => Math.Max(Math.Abs((row.WorldX!.Value >> 6) - centre.X), Math.Abs((row.WorldY!.Value >> 6) - centre.Y));

    // The creature is held by the AI host, met and searched on the cell, and its row is in the window once: a body of its own when the plan draws none for it.
    private static void There(QuestWorld shown, string npc, CellCoord at, bool dead, bool far, string when)
    {
        var row = shown.Area.Snapshot.Objects.Single(o => o.Type == 16 && AreaUseScriptHost.EntityId(o) == npc);
        Assert.AreEqual(far, Sectors(row, shown.WindowCentre!.Value) > 2, $"{when}: the first cell {row.WorldX},{row.WorldY} lies beyond the sectors around {shown.WindowCentre}");
        Assert.AreEqual(1, shown.Ai.Scene.Npcs.Count(n => n.Entity == npc), when + ": the AI host has it once");
        Assert.AreEqual(at, shown.Ai.Tile(npc), when + ": the host's cell");
        Assert.AreEqual(at, shown.CellOf(npc), when + ": the cell it is searched and hovered on");
        Assert.AreEqual(dead, shown.Session.QueryNpcDeadByLife(npc), when);
        Assert.IsTrue(shown.Map.TryGetRow(npc, out _), when + ": its record is the window's own");
        var bodies = shown.Area.Plan.Commands.Count(c => c.Identity == row.Key) + new AreaOutsideBodies(shown.Area.Snapshot).Here(shown.Session).Count(body => body.Entity == npc);
        Assert.AreEqual(1, bodies, when + ": one body");
        Assert.IsNotNull(shown.CreatedBody(row), when + ": its art reads");
    }

    [TestMethod, TestCategory("RealData")]
    public void A_creature_from_beyond_the_sectors_around_the_window_is_in_it_once_after_the_cave_a_load_and_window_moves()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        // The creatures come from three sectors to the south of the start's, seen from the window one to the south; the way out of the cave opens the window around the sector west of the start's.
        var world = QuestWorld.Open(root, Map, CrashSite);
        world.StartRound(); world.StartAi();
        var main = world.MapNumber; const int West = 1451, StartY = 1290, First = StartY + 3, Inner = (StartY + 2) * 64 - 8;
        world = world.StreamWindow(Map, new(West + 1, StartY + 1));
        var guests = world.Ai.Scene.Npcs.Where(n => n.Origin.Y >> 6 == First && Math.Abs((n.Origin.X >> 6) - West) <= 1 && !world.Session.QueryNpcDeadByLife(n.Entity)).OrderBy(n => n.Origin.Y).ThenBy(n => n.Entity, StringComparer.Ordinal).Take(2).Select(n => n.Entity).ToArray();
        Assert.AreEqual(2, guests.Length);
        foreach (var npc in guests)
            while (world.Ai.Tile(npc) is { } at && at.Y > Inner) world.Ai.BeginCritterUntestedStep(npc, new(at.X, at.Y - 1), true);
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.Kill(world.Session.Version, SessionLifeTarget.Critter(guests[0], new LifeFacts(), LifeState.Unharmed)).Disposition);
        world = world.StreamWindow(Map, new(West + 1, StartY));
        All(world, far: true, "after the window moved to the start again");
        var things = Things(world);

        var there = QuestScenarioMapChangeRealDataTests.UseExit(world, site => site.DestinationRuntime != main) ?? throw new AssertFailedException("the Crash Site has the way into the cave");
        there.StartRound(); there.StartAi(); there.Frames(20);
        var back = QuestScenarioMapChangeRealDataTests.UseExit(there, site => site.DestinationRuntime == main) ?? throw new AssertFailedException("the cave has the way out");
        back.StartRound(); back.StartAi();
        Assert.AreEqual(new AreaSectorCoordinate(West, StartY), back.WindowCentre!.Value);
        All(back, far: true, "after the cave");
        CollectionAssert.AreEqual(things, Things(back), "the body has what it had");

        var saves = Directory.CreateTempSubdirectory("arc-6804-");
        try
        {
            var slot = back.QuickSave(saves.FullName);
            // The window a menu opens for the save, before there is a session, and one opened without its places, which the load then opens again.
            var here = back.Launch with { AreaMapArrival = new(back.HeroCell.X, back.HeroCell.Y) };
            Assert.IsTrue(AreaRecordedPlaces.Missing(AreaLoadOperation.Execute(1, here, default).Area!.Snapshot, back.Session), "a window opened for another game lacks them");
            Assert.IsFalse(AreaRecordedPlaces.Missing(back.Area.Snapshot, back.Session));
            var resolved = AreaSaveLaunch.Resolve(back.Launch, slot);
            Assert.IsNotNull(resolved.Arguments, resolved.Refusal);
            Assert.IsFalse(AreaRecordedPlaces.Missing(AreaLoadOperation.Execute(1, AreaRecordedPlaces.For(resolved.Arguments, null, resolved.Places), default).Area!.Snapshot, back.Session), "the window the menu opens for the save has them");
            var loaded = back.LoadInto(Map, back.HeroCell, slot);
            loaded.StartRound(); loaded.StartAi();
            All(loaded, far: true, "after a load");
            var near = loaded.StreamWindow(Map, new(West, StartY + 1));
            All(near, far: false, "in the window whose sectors around it hold the first cells");
            var again = near.StreamWindow(Map, new(West, StartY));
            All(again, far: true, "after the window moved back");
        }
        finally { saves.Delete(recursive: true); }

        string[] Things(QuestWorld shown) => [.. shown.Session.QueryMapInventory(new(main))!.Holders.Single(h => h.Entity == guests[0]).Items.Select(item => item.Entity).Order(StringComparer.Ordinal)];
        void All(QuestWorld shown, bool far, string when) { foreach (var npc in guests) There(shown, npc, shown.Session.QueryNpcPlace(npc)!.Value.World, npc == guests[0], far, $"{when}: {npc}"); }
    }

    /// <summary>The hero walks from the Crash Site towards Shrouded Hills and an animal follows him by itself, over two sector borders. The next window but one has it beside the hero; before, it held no record of it there and the next look
    /// around of a creature near it failed.</summary>
    [TestMethod, TestCategory("RealData")]
    public void An_animal_that_follows_the_hero_over_two_sectors_stays_in_the_windows_after()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var world = QuestWorld.Open(root, Map, CrashSite);
        world.StartRound(); world.StartAi(); world.Frames(20);
        var route = AreaMapWalk.Plan(world.Launch, new(CrashSite.X, CrashSite.Y), QuestScenarioWindowWalkRealDataTests.FullGoal, default);
        var followed = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 5; i <= 260; i += 5)
        {
            var to = new CellCoord((int)route.Cells[i].X, (int)route.Cells[i].Y);
            world.Session.Heal(world.Session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
            if (!world.WalkTo(to, 80)) world.Actions.Place(to);
            var sector = new AreaSectorCoordinate(world.HeroCell.X >> 6, world.HeroCell.Y >> 6);
            if (world.WindowCentre is { } centre && !centre.Equals(sector)) { var at = world.HeroCell; world = world.StreamWindow(Map, sector); world.Actions.Place(at); }
            // Every creature the session has in the shown sectors has a row in the window.
            foreach (var place in world.Session.QueryNpcPlaces(new(world.MapNumber)))
            {
                if (Math.Max(Math.Abs((place.World.X >> 6) - world.WindowCentre!.Value.X), Math.Abs((place.World.Y >> 6) - world.WindowCentre.Value.Y)) > 1) continue;
                Assert.IsTrue(world.Map.TryGetRow(place.Entity, out var row), $"{place.Entity} at {place.World} has a record in the window {world.WindowCentre}, step {i}");
                if (Sectors(row!, world.WindowCentre.Value) > 2) followed.Add(place.Entity);
            }
        }
        Assert.IsTrue(followed.Count > 0, "an animal followed by itself from beyond the sectors around the window");
    }

    /// <summary>What the places cost a window's load: a place for every NPC of the main map, 40 of them from far away in the window with what they hold, against none. Numbers only.</summary>
    [TestMethod, TestCategory("RealData")]
    public void The_recorded_places_add_little_to_a_windows_load()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        const int LeastTurns = 5, MostTurns = 20;
        var launch = QuestWorld.Open(root, Map, CrashSite).Launch with { AreaMapArrival = new(CrashSite.X, CrashSite.Y) };
        using var stack = Arcanum.Data.Content.ContentStack.Open(Arcanum.Data.Content.ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var npcs = WholeMapMobileRows.Read(catalog, catalog.Find(Map)!).Facts.Where(f => f.Type == 16 && f.Location is not null).Select(f => (f.Entity, Cell: new CellCoord((int)f.Location!.Value, (int)(f.Location.Value >> 32)))).ToArray();
        using var session = QuestSession.Create(1, new(CrashSite.X, CrashSite.Y), 8);
        var guests = npcs.Where(npc => Math.Abs(npc.Cell.X - CrashSite.X) > 1000).Take(40).Select(npc => npc.Entity).ToHashSet(StringComparer.Ordinal);
        foreach (var (entity, cell) in npcs)
            Assert.AreEqual(GameSessionDisposition.Changed, session.RecordNpcPlace(session.Version, new(1), entity, guests.Contains(entity) ? CrashSite : cell, NeighborDirection.XPlus).Disposition);
        var clock = new System.Diagnostics.Stopwatch();
        var ask = double.MaxValue; var with = launch;
        for (var i = 0; i < 100; i++) { clock.Restart(); with = AreaRecordedPlaces.For(launch, session); ask = Math.Min(ask, clock.Elapsed.TotalMilliseconds); }
        // The two loads take turns, so other work on the machine meets both, and the best of each counts. Each further turn only brings the two nearer to their own cost, so a busy machine gets more of them.
        // The plain load comes last: a machine that falls quiet during a turn would else show the places' load quiet, the plain one still busy, and end the turns there.
        (double Ms, AreaSnapshot Shown) plain = (double.MaxValue, null!), told = plain;
        var turns = 0;
        do { told = Load(with, told.Ms); plain = Load(launch, plain.Ms); } while (++turns < LeastTurns || turns < MostTurns && !Little());
        Assert.AreEqual(40, told.Shown.Objects.Count(o => guests.Contains(AreaUseScriptHost.EntityId(o))), "the far ones are in the window");
        Console.WriteLine($"window load without places {plain.Ms:F0} ms, with {npcs.Length} places and 40 guests {told.Ms:F0} ms, rows {plain.Shown.Objects.Count}/{told.Shown.Objects.Count}, {turns} turns; asking the session {ask:F2} ms");
        Assert.IsTrue(ask < 20 && Little(), $"{plain.Ms} {told.Ms} {ask}, {turns} turns");

        bool Little() => told.Ms < plain.Ms * 1.5 + 50;
        (double Ms, AreaSnapshot Shown) Load(TerrainViewerArguments of, double best)
        {
            clock.Restart();
            var shown = AreaLoadOperation.Execute(1, of, default).Area!.Snapshot;
            return (Math.Min(best, clock.Elapsed.TotalMilliseconds), shown);
        }
    }
}
