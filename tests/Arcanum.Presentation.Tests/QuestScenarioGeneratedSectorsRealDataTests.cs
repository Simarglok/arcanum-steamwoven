using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Traversal;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.ChangeOfPlace;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>Opt-in (<c>DAT_ROOT</c>, the game folder): the hero leaves the own sectors of a small map for the ones the original makes from terrain templates (ledger R3179-1), on K'na Tha from the way in, on T'sen-Ang from a sector
/// no player reaches on foot.</summary>
[TestClass]
public sealed class QuestScenarioGeneratedSectorsRealDataTests
{
    private const string KnaTha = "k'na tha", TsenAng = "t'sen-ang";
    // Where the inner exit of K'na Tha puts the hero, and his way from there through four locked doors to the north border of the map's own sectors.
    private static readonly CellCoord KnaThaArrival = new(1058, 892);
    private static readonly (int X, int Y)[] Doors = [(1056, 866), (1055, 826), (1019, 814), (1046, 792)];
    private static readonly (int X, int Y)[] WayOut = [(1054, 880), (1055, 862), (1055, 838), (1052, 820), (1034, 818), (1018, 812), (1022, 794), (1040, 794), (1048, 787), (1038, 769), (1030, 757), (1018, 745), (1010, 733), (1008, 721), (1020, 709), (1023, 690), (1026, 670), (1027, 650), (1027, 641), (1028, 633)];

    [TestMethod, TestCategory("RealData")]
    public void The_hero_walks_from_the_way_in_of_knatha_into_the_forest_and_back()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var world = QuestWorld.Open(root, KnaTha, KnaThaArrival);
        world.UseResidency();
        world.StartRound(); world.StartAi();
        foreach (var (x, y) in Doors) Unlock(world, new(x, y));
        var session = world.Session; var windows = new HashSet<AreaSectorCoordinate>();
        foreach (var (x, y) in WayOut)
        {
            Assert.IsTrue(world.WalkTo(new(x, y), 400), $"the way to {x},{y} ends at {world.HeroCell}");
            world = Follow(world, KnaTha);
            windows.Add(world.WindowCentre!.Value);
        }
        Assert.IsTrue(windows.Count >= 4, $"windows {windows.Count}");
        Assert.AreSame(session, world.Session, "one session all the way");
        using var stack = ContentStack.OpenShared(ContentMountPlan.Discover(root).Plan!).Stack!;
        var map = WorldCatalog.Open(stack).Find(KnaTha)!;
        Assert.IsFalse(Own(map, new(world.HeroCell.X, world.HeroCell.Y)), $"the hero stands in the forest at {world.HeroCell}");
        Assert.AreEqual(world.HeroCell, world.Session.QueryActor().Cell);
        var sectors = world.Session.TouchSectors(world.Session.Version, new(world.MapNumber), AreaResidency.ViewCells(world.HeroCell));
        Assert.AreEqual(GameSessionFailure.None, sectors.Failure);
        Assert.AreEqual(true, world.Session.QuerySectorLoaded(new(world.MapNumber), ResidentSector.Of(world.HeroCell)), "the sector cache holds the forest's sector");
        Assert.IsTrue(world.WalkTo(new(1027, 650), 400), "and he walks back");
    }

    [TestMethod, TestCategory("RealData")]
    public void The_hero_walks_from_an_own_sector_of_tsenang_into_a_generated_one_and_back()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        // No player gets to the own sector (30,32) on foot: its open ground has no way to the rest of the map. The hero is put there.
        var (own, forest) = (new AreaStepCell(1940, 2080), new AreaStepCell(1800, 2080));
        var walk = QuestWindowWalk.Open(root, TsenAng, own);
        using var stack = ContentStack.OpenShared(ContentMountPlan.Discover(root).Plan!).Stack!;
        var map = WorldCatalog.Open(stack).Find(TsenAng)!; var blocks = SectorTileBlocks.Open(stack, TsenAng)!;
        Assert.IsTrue(Own(map, own) && !Own(map, forest));
        foreach (var goal in new[] { forest, own })
        {
            var route = walk.PlanRoute(goal);
            Assert.AreEqual(AreaWindowRouteStatus.Found, route.Status, route.Detail);
            var steer = new AreaWindowRouteSteer(route.Cells, goal);
            while (walk.Cell != goal && walk.Frames < 2000)
            {
                var grid = walk.Grid; var follower = walk.FollowerFor(grid);
                steer.Observe(walk.Cell, follower.Status == RouteFollowStatus.Arrived && follower.Target is { } arrived ? grid.Chart.ToWorld(arrived) : null, walk.Frames);
                if (steer.NextTarget(grid.Chart, walk.Cell, grid, follower.Status == RouteFollowStatus.Following) is { } target) follower.SetTarget(target, SimulationTime.At(walk.Frames));
                walk.Frame();
                Assert.IsFalse(blocks.Read(WorldSectorCoordinate.Containing(new(walk.Cell.X, walk.Cell.Y)))![(int)((walk.Cell.X & 63) + 64 * (walk.Cell.Y & 63))], $"the hero stands on a blocked tile {walk.Cell}");
            }
            Assert.AreEqual(goal, walk.Cell, $"frames {walk.Frames}");
            // The blocks of the generated sectors around him are the template's own.
            foreach (var (x, y) in walk.Grid.Snapshot.AdmittedSectors.Where(sector => !map.HasSectorFile(new((int)sector.X, (int)sector.Y))))
            {
                var expected = blocks.Read(new((int)x, (int)y))!;
                for (var i = 0; i < 4096; i++)
                    Assert.AreEqual(expected[i], walk.Grid.Snapshot.Terrain(new(x * 64 + (i & 63), y * 64 + (i >> 6)))!.Disposition == CardinalTraversalDisposition.Blocked, $"tile {i} of ({x},{y})");
            }
        }
        Assert.IsTrue(walk.Moves.Count >= 2 && walk.GivenUp == 0, $"moves {walk.Moves.Count}, given up {walk.GivenUp}");
    }

    /// <summary>The scripts of K'na Tha move people about the map, further than the shown window: the hero lands in the window around his arrival with who follows him, and an NPC stands where he was sent when that window opens.</summary>
    [TestMethod, TestCategory("RealData")]
    public void A_script_takes_the_hero_and_an_npc_to_a_place_of_knatha_outside_the_shown_window()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        const int ToTheHall = 2563; var (hall, far) = (new CellCoord(812, 368), new CellCoord(806, 380));
        var world = QuestWorld.Open(root, KnaTha, KnaThaArrival);
        world.StartRound(); world.StartAi(); world.Frames(5);
        var session = world.Session; var map = world.MapNumber;
        var people = world.Ai.Scene.Npcs.Select(n => n.Entity).Where(n => world.Ai.Tile(n) is not null && !session.QueryNpcDeadByLife(n)).Take(2).ToArray();
        Assert.AreEqual(2, people.Length, "two people near the way in");
        var (friend, sent) = (people[0], people[1]);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, friend).Disposition);
        Assert.IsNull(world.Ai.ScriptTeleportRefusal(sent, map, far));
        world.Ai.RequestScriptTeleport(sent, map, far, ChangeOfPlaceFlags.None, 0);
        Assert.AreEqual(AreaMapChange.NpcChangeKind.PlacedByScript, world.PingNpcChange().Kind);
        var beyondTheMap = new Arcanum.Scripting.Scr.ScrTeleport(new(map, SessionEventKinds.PlayerEntity), 4998, 1600, 800);
        Assert.AreEqual("ARRIVAL_NOT_ADMITTED", world.Transfers!.QueueScriptTeleport(beyondTheMap).Reason, "the map is 1600 cells wide: refused at once");
        Assert.AreEqual(far, session.QueryNpcPlace(sent)!.Value.World);

        var pc = new SessionScriptRole(new(map), SessionEventKinds.PlayerEntity);
        Assert.IsTrue(world.Talk.RunCall(new(ToTheHall, 0, pc, pc), out var detail), detail);
        Assert.IsTrue(world.PendingTransfer is { SameMap: true, BeyondWindow: true }, detail);
        world = world.ApplyTransfer();
        Assert.AreSame(session, world.Session);
        Assert.AreEqual((map, hall), (world.MapNumber, world.HeroCell));
        Assert.AreEqual(new AreaSectorCoordinate(hall.X >> 6, hall.Y >> 6), world.WindowCentre);
        Assert.AreEqual(hall, session.QueryActor().Cell);
        Assert.IsTrue(world.TeleportedNotices.Any(notice => notice.Entity == friend && notice.Cell == hall), "the follower's arrival is told, so the cell's script runs for it as for the hero");
        world.StartRound(); world.StartAi(); world.Frames(5);
        Assert.AreEqual(far, world.Ai.Tile(sent), "the one the script sent stands there");
        Assert.IsTrue(world.CellOf(friend) is { } beside && Math.Max(Math.Abs(beside.X - hall.X), Math.Abs(beside.Y - hall.Y)) <= 4, $"the follower came along: {world.CellOf(friend)}");
    }

    /// <summary>The same script takes a follower alone when he breaks its scenery: he stands on the cell in the window that holds it, still the hero's, and a follower who does not wait comes back to the hero as one left behind does.</summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void A_script_takes_a_follower_alone_to_a_place_of_knatha_outside_the_shown_window_and_he_comes_back(RuleMode mode)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        const int ToTheHall = 2563; var hall = new CellCoord(812, 368);
        var world = QuestWorld.Open(root, KnaTha, KnaThaArrival);
        world.UseResidency(); // as the viewer, so a sector out of the hero's view is not loaded
        world.StartRound(); world.StartAi(); world.Frames(5);
        world.UseRules(mode);
        var session = world.Session; var map = world.MapNumber;
        var friend = world.Ai.Scene.Npcs.Select(n => n.Entity).First(n => world.Ai.Tile(n) is not null && !session.QueryNpcDeadByLife(n));
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, friend).Disposition);
        world.Frames(5);
        Assert.IsNotNull(world.CellOf(friend), "he is with the hero");

        void Send()
        {
            var who = new SessionScriptRole(new(map), friend);
            Assert.IsTrue(world.Talk.RunCall(new(ToTheHall, 0, who, who), out var detail), detail);
            var change = world.PingNpcChange();
            Assert.AreEqual(AreaMapChange.NpcChangeKind.PlacedByScript, change.Kind);
            StringAssert.Contains(change.Placed, "->", change.Placed);
            Assert.AreEqual(hall, AreaCompanionPlacement.StandingCell(session, new(map), friend), "the session has him in the hall");
            Assert.AreEqual(SessionEventKinds.PlayerEntity, session.QueryPcLeader(friend), "still the hero's");
        }

        // In Steamwoven he comes back at once, in Original at his AI pass; the group has no body for him in between.
        Send();
        Assert.IsNull(world.Group()?.Companions.FirstOrDefault(c => c.Entity == friend), "no body of his is in the shown window");
        var frames = 0;
        while (world.Group()!.Companions.All(c => c.Entity != friend) && frames < 200) { world.Frames(1); frames++; }
        Assert.IsTrue(mode == RuleMode.Original ? frames is > 1 and <= 101 : frames == 1, $"back after {frames} frames of 50 ms");
        Assert.IsTrue(Near(world.CellOf(friend), world.HeroCell, 1), $"back beside the hero: {world.CellOf(friend)}");
        Assert.IsNotNull(world.Group()!.Companions.FirstOrDefault(c => c.Entity == friend), "with a body of the group again");

        // Ordered to wait he stays there, however long the hero stays away.
        Send();
        Assert.AreEqual(GameSessionDisposition.Changed, session.WaitParty(session.Version, friend, null).Disposition);
        world.Frames(200);
        // His map row is in the shown window: nobody stands there, for the round's scan and the AI host either.
        CollectionAssert.Contains(world.Group()!.Absent.Select(key => key.ObjectIdSha256).ToArray(), friend["oid:".Length..]);
        Assert.IsFalse(AreaRoundScan.Critters((AreaGridSession)world.Hero.Session!, world.Map, new HashSet<AreaObjectKey>(), world.Group(), world.Ai, new AreaSectorEntries()).Any(c => c.Combatant.Entity == friend), "no second body on his first cell");
        CollectionAssert.Contains(world.Ai.Scene.LedOut.ToArray(), friend);
        Assert.IsFalse(world.Ai.Scene.Npcs.Any(n => n.Entity == friend), "the AI host runs no NPC of him");
        Assert.AreEqual(hall, AreaCompanionPlacement.StandingCell(session, new(map), friend), "one who waits does not come");
        // His heartbeat ended there. Asked to follow again he comes back, and it goes on without a window move.
        Assert.IsNull(session.QueryAiTick(friend), "no heartbeat in a sector that is not loaded");
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, friend).Disposition);
        world.Frames(110);
        Assert.IsNotNull(world.Group()!.Companions.FirstOrDefault(c => c.Entity == friend), "back in the group");
        Assert.IsNotNull(session.QueryAiTick(friend), "with a heartbeat");
        Send();
        Assert.AreEqual(GameSessionDisposition.Changed, session.WaitParty(session.Version, friend, null).Disposition);
        var there = world.StreamWindow(KnaTha, new(hall.X >> 6, hall.Y >> 6));
        Assert.AreEqual(hall, there.CellOf(friend), "he stands on the script's cell in the window that holds it");
        Assert.IsTrue(session.QueryCompanion(friend).LedByPc, "still the hero's");
    }

    /// <summary>One who leaves the hero while he is away is an NPC of the map again, where he was sent.</summary>
    [TestMethod, TestCategory("RealData")]
    public void A_follower_sent_out_of_the_window_of_knatha_who_leaves_the_hero_there_is_the_maps_again()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var hall = new CellCoord(812, 368);
        var world = QuestWorld.Open(root, KnaTha, KnaThaArrival);
        world.StartRound(); world.StartAi(); world.Frames(5);
        var session = world.Session; var map = world.MapNumber;
        var friend = world.Ai.Scene.Npcs.Select(n => n.Entity).First(n => world.Ai.Tile(n) is not null && !session.QueryNpcDeadByLife(n));
        session.ForceJoinParty(session.Version, friend); world.Frames(5);
        var who = new SessionScriptRole(new(map), friend);
        Assert.IsTrue(world.Talk.RunCall(new(2563, 0, who, who), out var detail), detail);
        Assert.IsTrue(world.PingNpcChange().LeftWindow);
        Assert.AreEqual(GameSessionDisposition.Changed, session.WaitParty(session.Version, friend, null).Disposition);
        world.Frames(5);
        Assert.AreEqual(GameSessionDisposition.Changed, session.LeaveParty(session.Version, friend, new PartyLeave(Force: true)).Disposition);
        // The viewer's order: its AI host is asked over the old group, and only then the group is built again.
        var held = world.Group()!.HeldRows(session);
        Assert.AreEqual(1, world.Ai.Reroster(WorldAssembly.AiRoster(session, world.Map, held), AreaAiAssembly.LedOut(session, world.Map, new HashSet<string>(), held)), "he is the host's at once");
        world.Frames(1);
        Assert.IsTrue(world.Ai.Scene.Npcs.Any(n => n.Entity == friend) && !world.Group()!.Absent.Any(key => key.ObjectIdSha256 == friend["oid:".Length..]), "the AI host has him");
        Assert.AreEqual(hall, world.Ai.Tile(friend), "where he was sent, not on his first cell");
    }

    /// <summary>One sent in his own turn of a round stays there while the round goes on; a save made meanwhile keeps his place, and a hero who goes after him takes him along like any follower.</summary>
    [TestMethod, TestCategory("RealData")]
    public void A_follower_sent_out_of_the_window_of_knatha_in_his_turn_waits_for_the_round_and_is_saved_and_travels_with_the_hero()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        const int ToTheHall = 2563; var hall = new CellCoord(812, 368);
        var world = QuestWorld.Open(root, KnaTha, KnaThaArrival);
        var combat = world.StartRound(); world.StartAi(); world.Frames(5);
        world.UseRules(RuleMode.Original);
        var map = world.MapNumber;
        var friend = world.Ai.Scene.Npcs.Select(n => n.Entity).First(n => world.Ai.Tile(n) is not null && !world.Session.QueryNpcDeadByLife(n));
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.ForceJoinParty(world.Session.Version, friend).Disposition);
        for (var i = 0; !Near(world.CellOf(friend), world.HeroCell, 4); i++) { Assert.IsTrue(i < 1000, $"he walks up: {world.CellOf(friend)}"); world.Frames(1); }
        CellCoord? Stands() => AreaCompanionPlacement.StandingCell(world.Session, new(map), friend);
        void Send()
        {
            var who = new SessionScriptRole(new(map), friend);
            Assert.IsTrue(world.Talk.RunCall(new(ToTheHall, 0, who, who), out var detail), detail);
            Assert.IsTrue(world.PingNpcChange().LeftWindow);
        }

        combat.ToggleTurnBased(); combat.ToggleCombatMode();
        Assert.IsNotNull(world.Session.QueryCombatRound(), world.CombatModeNotice);
        for (var i = 0; world.Session.QueryCombatRound() is { } round && round.Actor.Entity != friend; i++)
        {
            Assert.IsTrue(i < 2000, $"his turn comes: actor {round.Actor.Entity ?? "hero"} ap {round.ActionPoints} idle {combat.HeroIdle} round {round.Turn} of {string.Join(",", round.Participants.Select(p => p.Entity ?? "hero"))}; he is {friend}; {world.TurnBasedNotice}");
            if (round.Actor.IsHero && combat.HeroIdle && round.ActionPoints > 0) combat.EndSubturn();
            world.Frames(1);
        }
        Send();
        for (var i = 0; world.Session.QueryCombatRound() is { Actor.IsHero: false }; i++) { Assert.IsTrue(i < 2000, "the round goes on without him"); world.Frames(1); }
        world.Frames(150);
        Assert.IsNotNull(world.Session.QueryCombatRound());
        Assert.AreEqual(hall, Stands(), "nobody is caught up in a round");
        combat.ToggleCombatMode();
        world.Frames(110);
        Assert.IsTrue(Near(world.CellOf(friend), world.HeroCell, 4), $"after it he is: {world.CellOf(friend)}");

        Send();
        var folder = Directory.CreateTempSubdirectory("arcanum-knatha-sent-");
        try { world = world.LoadInto(KnaTha, world.HeroCell, world.QuickSave(folder.FullName)); }
        finally { folder.Delete(true); }
        Assert.AreEqual(hall, Stands(), "the save has him where he was sent");
        world.StartRound(); world.StartAi();
        world.Frames(110);
        Assert.IsTrue(Near(world.CellOf(friend), world.HeroCell, 4), $"and he comes back after a load: {world.CellOf(friend)}");

        Send();
        var pc = new SessionScriptRole(new(map), SessionEventKinds.PlayerEntity);
        Assert.IsTrue(world.Talk.RunCall(new(ToTheHall, 0, pc, pc), out var said), said);
        world = world.ApplyTransfer();
        Assert.AreEqual(hall, world.HeroCell);
        Assert.IsNotNull(world.Group()!.Companions.FirstOrDefault(c => c.Entity == friend), "he is with the hero");
        Assert.AreEqual(hall, world.CellOf(friend));
    }

    private static bool Near(CellCoord? at, CellCoord to, int tiles) => at is { } cell && Math.Max(Math.Abs(cell.X - to.X), Math.Abs(cell.Y - to.Y)) <= tiles;

    [TestMethod, TestCategory("RealData")]
    public void The_forest_ends_at_the_border_of_the_map_where_a_held_stick_leaves_the_hero_standing()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        // The map is 25 sectors wide, the last six of them forest alone: its last column of cells is 1599.
        const int Last = 1599; const NeighborDirection Outwards = NeighborDirection.XPlus;
        var walk = QuestWindowWalk.Open(root, KnaTha, new(Last - 7, 800)); var grid = walk.Grid;
        Assert.IsFalse(grid.Snapshot.IsAdmitted(new(Last + 1, 800)), "no ground beyond the map");
        Assert.IsTrue(grid.Snapshot.AdmittedSectors.All(sector => sector.X <= Last >> 6), "no sector beyond the map");
        IRouteStepSource source = new AreaRouteSource(grid.Snapshot, grid.Chart);
        var edge = Enumerable.Range(768, 64).Select(y => grid.Chart.ToChart(new AreaStepCell(Last, y)))
            .First(cell => source.Assess(cell, NeighborDirection.XMinus) == RouteStepVerdict.Open);
        var stick = new HeldStickWalk(() => new(source, (_, _) => false));
        var asked = 0;
        for (var ms = 0; ms < 2000; ms += 16)
        {
            var answer = stick.Frame(new(Outwards, ms > 0, null, edge, false, false), ms);
            if (answer.Action != Arcanum.Simulation.Goals.HeroInputRules.HeldStickAction.Ask) continue;
            asked++;
            Assert.IsTrue(answer.Target is null, $"he is asked to {answer.Target} from {edge}");
        }
        Assert.IsTrue(asked <= 8, $"one ask every 250 ms, not one a frame: {asked}");
    }

    /// <summary>A save of K'na Tha names places anywhere on the map: one who fell, one who went two windows away and one a script made are where they were in the windows that show them after a load.</summary>
    [TestMethod, TestCategory("RealData")]
    public void A_save_of_knatha_opens_in_a_window_with_the_fallen_the_moved_and_the_made()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var world = QuestWorld.Open(root, KnaTha, KnaThaArrival);
        world.StartRound(); world.StartAi(); world.Frames(5);
        var session = world.Session; var hero = world.HeroCell; var far = new CellCoord(806, 380);
        var people = world.Ai.Scene.Npcs.Select(n => n.Entity).Where(n => world.Ai.Tile(n) is not null && !session.QueryNpcDeadByLife(n)).Take(2).ToArray();
        var (fallen, moved) = (people[0], people[1]); var grave = world.Ai.Tile(fallen)!.Value;
        Assert.AreEqual(GameSessionDisposition.Changed, session.Kill(session.Version, SessionLifeTarget.Critter(fallen, new LifeFacts(), LifeState.Unharmed)).Disposition);
        world.Ai.RequestScriptTeleport(moved, world.MapNumber, far, ChangeOfPlaceFlags.None, 0);
        Assert.AreEqual(AreaMapChange.NpcChangeKind.PlacedByScript, world.PingNpcChange().Kind);
        var made = world.WorldData.Encounters.Tables.SelectMany(rows => rows).SelectMany(row => row.Groups).Select(group => group.Prototype).Distinct()
            .Select(prototype => session.CreateObject(session.Version, SessionCreatedKind.Critter, prototype, new(world.MapNumber), new(hero.X + 2, hero.Y)).Object?.Entity).First(entity => entity is not null)!;
        world.SyncCreatedCritters();
        var folder = Directory.CreateTempSubdirectory("arcanum-knatha-save-");
        try
        {
            world = world.LoadInto(KnaTha, hero, world.QuickSave(folder.FullName));
        }
        finally { folder.Delete(true); }
        world.StartRound(); world.StartAi();
        Assert.AreEqual((hero, true), (world.HeroCell, world.WindowCentre is not null));
        Assert.IsTrue(world.Ai.Tile(made) is { } beside && Math.Max(Math.Abs(beside.X - hero.X), Math.Abs(beside.Y - hero.Y)) <= 4, $"the one a script made: {world.Ai.Tile(made)}");
        foreach (var (who, at, dead) in new[] { (fallen, grave, true), (moved, far, false) })
        {
            world = world.StreamWindow(KnaTha, new(at.X >> 6, at.Y >> 6));
            Assert.AreEqual((at, dead), (world.Ai.Tile(who), world.Session.QueryNpcDeadByLife(who)), who);
        }
    }

    private static bool Own(WorldMap map, AreaStepCell cell) => map.HasSectorFile(new((int)(cell.X >> 6), (int)(cell.Y >> 6)));

    // As a picked lock leaves the door: the hero opens it himself when he walks through.
    private static void Unlock(QuestWorld world, AreaStepCell cell)
    {
        var door = world.Portals!.All.Single(p => p.Cell == cell);
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.SetOpenableLocked(world.Session.Version, new SessionOpenable(new(world.MapNumber), door.Entity), door.Baseline, false).Disposition, $"the door at {cell} was locked");
    }

    private static QuestWorld Follow(QuestWorld world, string map)
    {
        var cell = world.HeroCell;
        if (AreaMapStreamPolicy.Decide(world.WindowCentre!.Value, null, new(cell.X, cell.Y)).Begin is not { } sector) return world;
        world = world.StreamWindow(map, sector);
        world.Actions.Place(cell);
        return world;
    }
}
