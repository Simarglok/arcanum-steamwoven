using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>An NPC, a companion and the hero in another body at a window (ledger R5777-1 to R5777-4), over invented rows and cells.</summary>
[TestClass]
public sealed class AreaNpcWindows5777Tests
{
    private const uint Townsman = 0x20000000, Unique = 0xD0000000, Wolf = 0xC2800000, Orc = 0xC1000000;
    private static readonly CellCoord Start = AreaAiRouteTests.NpcCell;
    private static CellCoord At(int east, int south = 0) => new(Start.X + east, Start.Y + south);

    private static AreaObjectRecord Row(uint art)
    {
        var npc = AreaAiRouteTests.Npc(0, [], 0, (1, 1), (1, 1));
        return npc with { EffectiveFields = [.. npc.EffectiveFields.Where(f => f.Slot != 0), new AreaFieldValue(0, AreaPresence.Value, AreaValueOrigin.Instance, art, [], null)] };
    }

    // A wall along the east edge of the column one tile east of the NPC, over the whole map but for the door (none: no gap), with the window on the NPC's own row; another NPC stands on the window's far tile in the map data.
    private static AreaAiRouteTests.Scene Open(uint art, RuleMode rules, int? door, bool companion = false, Func<CellCoord?>? hero = null, Func<string, IReadOnlySet<CellCoord>?>? fires = null, bool landing = false, int column = 1, AreaObjectRecord? row = null, Func<CellCoord, bool>? wall = null, (string Id, CellCoord Cell)? target = null)
    {
        var other = landing ? Row(Townsman) with { Key = AreaAiRouteTests.Key(1) } : null;
        var objects = landing ? new Dictionary<AreaStepCell, AreaStepObjectEvaluation[]> { [new(At(2).X, At(2).Y)] = [new(AreaAiRouteTests.Key(1), new(At(2).X, At(2).Y), 16,
            CardinalTraversalCoverage.Supported, CardinalTraversalApplicability.Applicable, CardinalTraversalDisposition.Blocked, "TEST")] } : null;
        var walls = Enumerable.Range(0, 64).Where(y => door is not { } gap || y != Start.Y + gap).ToDictionary(y => new AreaStepCell(At(column).X, y),
            y => new[] { new AreaStepWallEdge(AreaAiRouteTests.Key(500 + y), new(At(column).X, y), 5, y == Start.Y, y == Start.Y ? AreaStepEdgeRule.WindowJump : AreaStepEdgeRule.Block, "TEST") });
        return AreaAiRouteTests.Open(row ?? Row(art), hero: hero ?? (() => new(1, 1)), wall: wall, objects: objects, second: other, rules: rules, walls: walls, companion: companion, led: companion, size: 64,
            adjust: (_, scene) => scene with { Npcs = other is null ? scene.Npcs : [.. scene.Npcs, new(AreaAiRouteTests.Entity(1), other, At(2))], ObjectFacts = target is { } thing ? id => id == thing.Id ? new(2, thing.Cell) : null : scene.ObjectFacts, Shared = scene.Shared with { Timing = GaitTiming.HumanFixed, Fires = fires ?? scene.Shared.Fires } });
    }

    private static bool? ThroughTheWindow(AreaAiRouteTests.Scene scene, AiPathKind kind = AiPathKind.ToTile, bool scripted = false)
    {
        var path = scene.Host.PlanPath(scene.Npc, new AiPathRequest(kind, null, At(3), 0, false, false) { Scripted = scripted });
        if (path is null) return null;
        var steps = path.Steps.Insert(0, Start);
        return Enumerable.Range(1, steps.Length - 1).Any(i => steps[i - 1] == At(1) && steps[i] == At(2));
    }

    // The door eight tiles away is dearer than the window's 50, the one two tiles away is cheaper.
    [TestMethod]
    [DataRow(Townsman, RuleMode.Original, 8, true)]
    [DataRow(Townsman, RuleMode.Original, 2, false)]
    [DataRow(Orc, RuleMode.Original, 8, true)]
    [DataRow(Unique, RuleMode.Original, 8, false)]
    [DataRow(Wolf, RuleMode.Original, 8, false)]
    [DataRow(Townsman, RuleMode.Steamwoven, 8, false)]
    [DataRow(Unique, RuleMode.Steamwoven, 8, false)]
    public void A_calm_walk_takes_the_window_by_its_price_in_Original_and_the_door_in_Steamwoven(uint art, RuleMode rules, int door, bool window)
    {
        var scene = Open(art, rules, door);
        using var session = scene.Session;
        Assert.AreEqual(window, ThroughTheWindow(scene));
    }

    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void With_no_door_a_body_that_jumps_takes_the_window_and_another_finds_no_way(RuleMode rules)
    {
        foreach (var (art, way) in new[] { (Townsman, (bool?)true), (Orc, true), (Unique, null), (Wolf, null) })
        {
            var scene = Open(art, rules, door: null);
            using var session = scene.Session;
            Assert.AreEqual(way, ThroughTheWindow(scene), $"{art:X8}");
        }
    }

    [TestMethod]
    public void In_Steamwoven_a_fight_a_script_and_a_follower_take_the_shorter_way()
    {
        var fighter = Open(Townsman, RuleMode.Steamwoven, 8);
        using (fighter.Session)
        {
            Assert.AreEqual(false, ThroughTheWindow(fighter), "calm");
            Assert.AreEqual(true, ThroughTheWindow(fighter, scripted: true), "a script's walk");
            Assert.AreEqual(GameSessionDisposition.Changed, fighter.Session.SetCombatMode(fighter.Session.Version, SessionCombatant.Critter(fighter.Npc), true,
                new SessionCombatModeContext { Facts = new() { Speed = 7, Life = new LifeFacts() } }).Disposition);
            Assert.AreEqual(true, ThroughTheWindow(fighter), "in combat mode");
        }
        var follower = Open(Townsman, RuleMode.Steamwoven, 8, companion: true);
        using (follower.Session) Assert.AreEqual(true, ThroughTheWindow(follower), "a follower");
        var unique = Open(Unique, RuleMode.Steamwoven, 8, companion: true);
        using (unique.Session) Assert.AreEqual(false, ThroughTheWindow(unique), "a follower with a unique body goes by the door");
    }

    [TestMethod]
    public void A_step_onto_the_window_is_refused_to_a_body_that_jumps_none_and_a_spells_body_decides()
    {
        foreach (var (art, first, inWolfsBody) in new[] { (Townsman, AiStepBlock.Clear, AiStepBlock.CannotStart), (Unique, AiStepBlock.CannotStart, AiStepBlock.CannotStart) })
        {
            var scene = Open(art, RuleMode.Original, null);
            using var session = scene.Session;
            scene.Host.BeginStep(scene.Npc, At(1), false);
            Assert.AreEqual(first, scene.Host.StepBlocked(scene.Npc, At(2), false), $"{art:X8}");
            Assert.AreEqual(AiStepBlock.Clear, scene.Host.StepBlocked(scene.Npc, At(1, 1), false), "a step along the wall is open to every body");
            Assert.AreEqual(GameSessionDisposition.Changed, session.WriteTraitArt(session.Version, scene.Npc, new(5, 0)).Disposition);
            Assert.AreEqual(inWolfsBody, scene.Host.StepBlocked(scene.Npc, At(2), false), "in a wolf's body");
            Assert.AreEqual(GameSessionDisposition.Changed, session.WriteTraitArt(session.Version, scene.Npc, new(2, 0)).Disposition);
            Assert.AreEqual(AiStepBlock.Clear, scene.Host.StepBlocked(scene.Npc, At(2), false), "in the body of species 2");
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void The_jump_takes_the_clips_time_and_changes_the_tile_after_its_first_frame(bool running)
    {
        var scene = Open(Townsman, RuleMode.Original, null);
        using var session = scene.Session;
        var walked = scene.Host.BeginStep(scene.Npc, At(1), running);
        var plain = scene.Host.Movers.Of(scene.Npc)!;
        Assert.IsFalse(plain.Jumping);
        Assert.AreEqual((Start, At(1)), (plain.CellAt(plain.StepStartMs + walked / 2 - 2), plain.CellAt(plain.StepStartMs + walked / 2 + 2)), "a walked step changes the tile half way");
        Assert.AreEqual(9 * 125, scene.Host.BeginStep(scene.Npc, At(2), running));
        var jump = scene.Host.Movers.Of(scene.Npc)!;
        Assert.AreEqual((true, 125, 125), (jump.Jumping, jump.ShiftMs, jump.FrameMs));
        Assert.AreEqual((At(1), At(2)), (jump.CellAt(jump.StepStartMs + 124), jump.CellAt(jump.StepStartMs + 125)));
        CollectionAssert.AreEqual(new int?[] { 0, 0, 1, 8, null }, new[] { 0, 124, 125, 1124, 1125 }.Select(ms => jump.JumpFrame(jump.StepStartMs + ms)).ToArray(), "the clip's frames");
        Assert.IsNull(plain.JumpFrame(plain.StepStartMs));
        scene.Host.BeginStep(scene.Npc, At(3), running);
        Assert.IsFalse(scene.Host.Movers.Of(scene.Npc)!.Jumping, "the step after it is walked again");
    }

    // Who stood on the far tile in the map data, walked away or died, leaves the jump a jump: for an NPC, a companion and a round's row.
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void A_far_tile_its_npc_left_or_died_on_is_jumped_to(bool dies, bool companion)
    {
        var scene = Open(Townsman, RuleMode.Original, null, companion, landing: true);
        using var session = scene.Session;
        var other = AreaAiRouteTests.Entity(1);
        scene.Host.BeginStep(scene.Npc, At(1), false);
        Assert.AreNotEqual(AiStepBlock.Clear, scene.Host.StepBlocked(scene.Npc, At(2), false), "somebody stands there");
        if (dies)
        {
            var target = scene.Combat!.Build(session, other).Combat?.Target ?? throw new AssertFailedException("the other NPC has no combat build");
            Assert.AreEqual(GameSessionDisposition.Changed, session.Kill(session.Version, target).Disposition);
        }
        else foreach (var cell in new[] { At(3), At(4) }) scene.Host.BeginStep(other, cell, false);
        Assert.AreEqual(AiStepBlock.Clear, scene.Host.StepBlocked(scene.Npc, At(2), false));
        Assert.IsTrue(scene.Host.WindowOn(scene.Npc, At(2)));
        Assert.IsTrue(scene.Host.WindowBetween(At(1), At(2)), "the hero's too");
        Assert.IsFalse(scene.Host.JumpStepOpen(scene.Npc, At(1), At(2)), "no plain step");
        Assert.AreEqual(9 * 125, scene.Host.BeginStep(scene.Npc, At(2), false));
        if (!companion) Assert.IsTrue(scene.Host.Movers.Of(scene.Npc)!.Jumping);
    }

    // Steamwoven: the hero in the only doorway is passed, as on a way with no window; the original's price takes the window.
    [TestMethod]
    public void A_critter_in_the_doorway_sends_no_calm_npc_out_of_the_window()
    {
        var scene = Open(Townsman, RuleMode.Steamwoven, 2, hero: () => At(2, 2));
        using var session = scene.Session;
        Assert.AreEqual(false, ThroughTheWindow(scene));
        Assert.IsNotNull(scene.Host.OrderWalk(scene.Npc, At(3)));
        for (var frame = 0; frame < 600 && scene.Host.RunOf(scene.Npc) is not null; frame++) scene.Host.Frames().AdvanceHost(50);
        Assert.AreEqual(At(3), scene.Host.Tile(scene.Npc), "and it does walk past");
    }

    // A walker the fire does not hurt is given no fires (ledger R5779-6) and goes by the door; a body that jumps nothing walks through the fire.
    [TestMethod]
    [DataRow(Townsman, RuleMode.Steamwoven, 8, true, true)]
    [DataRow(Townsman, RuleMode.Steamwoven, 2, true, true)]
    [DataRow(Townsman, RuleMode.Steamwoven, 8, false, false)]
    [DataRow(Townsman, RuleMode.Steamwoven, 2, false, false)]
    [DataRow(Unique, RuleMode.Steamwoven, 2, true, false)]
    [DataRow(Townsman, RuleMode.Original, 2, true, true)]
    [DataRow(Townsman, RuleMode.Original, 2, false, false)]
    public void A_burning_doorway_sends_a_calm_npc_through_the_window(uint art, RuleMode rules, int door, bool minds, bool window)
    {
        var fire = new HashSet<CellCoord> { At(2, door) };
        var scene = Open(art, rules, door, fires: id => minds && id == AreaAiRouteTests.Entity(0) ? fire : null);
        using var session = scene.Session;
        foreach (var kind in new[] { AiPathKind.ToTile, AiPathKind.Near }) Assert.AreEqual(window, ThroughTheWindow(scene, kind), $"{kind}");
        if (!window) return;
        Assert.IsNotNull(scene.Host.OrderWalk(scene.Npc, At(3)));
        for (var frame = 0; frame < 600 && scene.Host.RunOf(scene.Npc) is not null; frame++)
        {
            scene.Host.Frames().AdvanceHost(50);
            Assert.AreNotEqual(At(2, door), scene.Host.Tile(scene.Npc));
        }
        Assert.AreEqual(At(3), scene.Host.Tile(scene.Npc), "and it arrives");
    }

    // The window is farther from the way than the fire's price of eight steps: Original's one price walks through the fire, a calm townsman does not.
    [TestMethod]
    [DataRow(RuleMode.Original, true)]
    [DataRow(RuleMode.Steamwoven, false)]
    public void A_window_farther_than_the_price_of_the_fire_is_still_taken_in_Steamwoven(RuleMode rules, bool burnt)
    {
        var fire = new HashSet<CellCoord> { At(2, 9) };
        var scene = Open(Townsman, rules, 9, fires: _ => fire);
        using var session = scene.Session;
        scene.Host.BeginStep(scene.Npc, At(0, 1), false);
        for (var south = 2; south <= 9; south++) scene.Host.BeginStep(scene.Npc, At(0, south), false);
        var steps = scene.Host.PlanPath(scene.Npc, new AiPathRequest(AiPathKind.ToTile, null, At(4, 9), 0, false, false))!.Steps;
        Assert.AreEqual((burnt, !burnt), (steps.Contains(At(2, 9)), steps.Contains(At(2))));
    }

    // A walk home beyond one request's reach is planned along a corridor, which goes round the fire by the window as well.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_far_way_home_takes_the_window_when_the_doorway_burns(bool burns)
    {
        var home = At(34);
        var npc = AreaAiRouteTests.Npc(0, [], 0, (home.X, home.Y), (home.X, home.Y));
        var fire = new HashSet<CellCoord> { At(2, 3) };
        var scene = Open(Townsman, RuleMode.Steamwoven, 3, fires: _ => burns ? fire : null,
            row: npc with { EffectiveFields = [.. npc.EffectiveFields.Where(f => f.Slot != 0), new AreaFieldValue(0, AreaPresence.Value, AreaValueOrigin.Instance, Townsman, [], null)] });
        using var session = scene.Session;
        var steps = scene.Host.PlanPath(scene.Npc, new AiPathRequest(AiPathKind.ToTile, null, home, 0, false, false))!.Steps;
        Assert.AreEqual((burns, !burns), (steps.Contains(At(2)), steps.Contains(At(2, 3))));
    }

    // Segment after segment to every target inside: the way is planned anew nearer to the target and still leads in, by the window when the doorway burns and there is no other, never outside the wall and never back.
    [TestMethod]
    [DataRow(5, true, 5)]
    [DataRow(8, true, 8)]
    [DataRow(12, true, 12)]
    [DataRow(30, true, 26)]
    [DataRow(8, true, 0)]
    [DataRow(5, false, 0)]
    [DataRow(8, false, 0)]
    [DataRow(12, false, 0)]
    [DataRow(12, false, 3)]
    [DataRow(30, false, 0)]
    [DataRow(34, false, 0)]
    [DataRow(34, false, 3)]
    public void A_walk_near_a_target_gets_in_segment_after_segment(int door, bool burns, int start)
    {
        const string Target = "object";
        var fire = new HashSet<CellCoord> { At(2, door) };
        foreach (var south in Enumerable.Range(0, Math.Min(door, 26) + 1))
        {
            var cell = At(3, south);
            var scene = Open(Townsman, RuleMode.Steamwoven, door, fires: _ => burns ? fire : null, target: (Target, cell));
            using var session = scene.Session;
            var at = At(0, start);
            Place(scene, at);
            for (var segment = 0; segment < 12 && !(at.X >= At(2).X && Math.Max(Math.Abs(cell.X - at.X), Math.Abs(cell.Y - at.Y)) <= 1); segment++)
            {
                var steps = scene.Host.PlanPath(scene.Npc, new AiPathRequest(AiPathKind.Near, Target, null, 1, false, false) { NearOccupied = true })?.Steps ?? [];
                Assert.IsFalse(burns && steps.Contains(At(2, door)), $"target {south}, segment {segment}: no step into the fire");
                foreach (var step in steps.Take(8)) scene.Host.BeginStep(scene.Npc, at = step, false);
            }
            Assert.IsTrue(at.X >= At(2).X && Math.Abs(cell.Y - at.Y) <= 1, $"target {south}: ends at {at.X - Start.X},{at.Y - Start.Y}");
        }
    }

    private static void Place(AreaAiRouteTests.Scene scene, CellCoord cell)
    {
        for (var at = Start; at != cell;) scene.Host.BeginStep(scene.Npc, at = RoutePlanner.Neighbor(at, RoutePlanner.Toward(at, cell)), false);
    }

    // Somebody stands behind the window and the doorway burns: he is passed as in a doorway, for the burning way is no way round him.
    [TestMethod]
    [DataRow(4)]
    [DataRow(8)]
    public void A_critter_behind_the_window_holds_no_walk_when_the_doorway_burns(int door)
    {
        var fire = new HashSet<CellCoord> { At(2, door) };
        var scene = Open(Townsman, RuleMode.Steamwoven, door, fires: _ => fire, landing: true);
        using var session = scene.Session;
        Assert.IsNotNull(scene.Host.OrderWalk(scene.Npc, At(4)));
        for (var frame = 0; frame < 600 && scene.Host.RunOf(scene.Npc) is not null; frame++) scene.Host.Frames().AdvanceHost(50);
        Assert.AreEqual(At(4), scene.Host.Tile(scene.Npc));
    }

    // No fire: a critter in the near gap is passed, though a far gap no plan of this walk finds (its search ends nearer) is open.
    [TestMethod]
    public void A_gap_the_walk_never_plans_to_is_no_way_round_a_critter()
    {
        var scene = Open(Unique, RuleMode.Steamwoven, null, hero: () => At(2), column: 40, wall: cell => cell.X == At(2).X && cell.Y != Start.Y && cell.Y != 62, row: Row(Townsman));
        using var session = scene.Session;
        Assert.IsNotNull(scene.Host.OrderWalk(scene.Npc, At(5)));
        for (var frame = 0; frame < 600 && scene.Host.RunOf(scene.Npc) is not null; frame++) scene.Host.Frames().AdvanceHost(50);
        Assert.AreEqual(At(5), scene.Host.Tile(scene.Npc));
    }

    // A walk that may use no corridor goes round the fire only by a way it finds again on every segment; else through the fire, and it arrives.
    [TestMethod]
    [DataRow(40, 0, false)]
    [DataRow(50, 0, false)]
    [DataRow(51, 0, false)]
    [DataRow(52, 0, true)]
    [DataRow(62, 0, true)]
    [DataRow(50, 12, false)]
    [DataRow(56, 12, true)]
    public void A_walk_round_a_fire_is_never_stranded_half_way(int gap, int start, bool burnt)
    {
        var fire = new HashSet<CellCoord> { At(2) };
        var scene = Open(Townsman, RuleMode.Steamwoven, null, column: 40, fires: _ => fire, wall: cell => cell.X == At(2).X && cell.Y != Start.Y && cell.Y != gap);
        using var session = scene.Session;
        var (at, through) = (At(0, start), false);
        Place(scene, at);
        for (var segment = 0; segment < 20 && at != At(5); segment++)
            foreach (var step in scene.Host.PlanPath(scene.Npc, new AiPathRequest(AiPathKind.ToTile, null, At(5), 0, false, false))!.Steps.Take(8))
            {
                scene.Host.BeginStep(scene.Npc, at = step, false);
                through |= fire.Contains(at);
            }
        Assert.AreEqual((At(5), burnt), (at, through));
    }

    // The way without fire is a corridor longer than the local search: it is found again on both sides of its reach of 32 tiles, not given up for the fire.
    [TestMethod]
    [DataRow(33)]
    [DataRow(31)]
    [DataRow(20)]
    public void A_long_way_without_fire_is_kept_nearer_than_the_local_searchs_reach(int distance)
    {
        var home = At(distance);
        var npc = AreaAiRouteTests.Npc(0, [], 0, (home.X, home.Y), (home.X, home.Y));
        // Four walls of tiles with their gaps at the far ends, and in each a burning gap on the straight way.
        var fire = new HashSet<CellCoord>(new[] { 2, 6, 10, 14 }.Select(x => At(x)));
        var scene = Open(Townsman, RuleMode.Steamwoven, 0, fires: _ => fire, column: 18,
            wall: cell => fire.Contains(new(cell.X, Start.Y)) && cell.Y != Start.Y && cell.Y != ((cell.X - Start.X) % 8 == 2 ? 62 : 1),
            row: npc with { EffectiveFields = [.. npc.EffectiveFields.Where(f => f.Slot != 0), new AreaFieldValue(0, AreaPresence.Value, AreaValueOrigin.Instance, Townsman, [], null)] });
        using var session = scene.Session;
        var steps = scene.Host.PlanPath(scene.Npc, new AiPathRequest(AiPathKind.ToTile, null, home, 0, false, false))!.Steps;
        Assert.IsFalse(steps.Any(fire.Contains));
        Assert.IsTrue(steps.Length > 100, $"{steps.Length} steps");
    }

    // Off the tile's centre and facing the burning doorway: the walk is not forced a step into it.
    [TestMethod]
    [DataRow(RuleMode.Original, true)]
    [DataRow(RuleMode.Steamwoven, false)]
    public void The_step_along_the_facing_is_no_fire_for_a_calm_npc_in_Steamwoven(RuleMode rules, bool burnt)
    {
        var row = Row(Townsman | 5 << 11);
        row = row with { EffectiveFields = [.. row.EffectiveFields, new AreaFieldValue(2, AreaPresence.Value, AreaValueOrigin.Instance, 8, [], null), new AreaFieldValue(3, AreaPresence.Value, AreaValueOrigin.Instance, -5, [], null)] };
        var fire = new HashSet<CellCoord> { At(1) };
        var scene = Open(Townsman, rules, 0, column: 4, row: row, fires: _ => fire);
        using var session = scene.Session;
        var steps = scene.Host.PlanPath(scene.Npc, new AiPathRequest(AiPathKind.ToTile, null, At(3), 0, false, false) { FacingFirst = true })!.Steps;
        Assert.AreEqual(burnt, steps[0] == At(1));
    }

    [TestMethod]
    public void A_fire_no_window_leads_round_is_walked_through()
    {
        var fire = new HashSet<CellCoord>(Enumerable.Range(0, 64).Select(y => new CellCoord(At(2).X, y)));
        var scene = Open(Townsman, RuleMode.Steamwoven, 2, fires: _ => fire);
        using var session = scene.Session;
        Assert.AreEqual(false, ThroughTheWindow(scene), "it burns behind the window too");
    }

    // The target stands behind the wall that has a window and no door: the way beside it ends on this side. With a door it is no window, though a critter stands in the doorway.
    [TestMethod]
    [DataRow(RuleMode.Original, null, false, true)]
    [DataRow(RuleMode.Steamwoven, null, false, true)]
    [DataRow(RuleMode.Steamwoven, 5, false, false)]
    [DataRow(RuleMode.Steamwoven, 5, true, false)]
    public void A_walk_near_a_target_behind_the_wall_takes_the_window_that_leads_in(RuleMode rules, int? door, bool held, bool window)
    {
        const string Target = "object";
        var scene = Open(Townsman, rules, door, hero: () => held ? At(2, 5) : new(1, 1), target: (Target, At(2, 3)));
        using var session = scene.Session;
        var steps = scene.Host.PlanPath(scene.Npc, new AiPathRequest(AiPathKind.Near, Target, null, 1, false, false) { NearOccupied = true })!.Steps;
        Assert.AreEqual(window, steps.Contains(At(2)));
        Assert.IsTrue(window || held || steps[^1].X >= At(2).X, "by the door");
    }

    // A way that leads through the only window goes round the critter that came onto it, not through it.
    [TestMethod]
    public void A_critter_before_the_only_window_holds_the_step_while_there_is_a_way_round_it()
    {
        CellCoord hero = new(1, 1);
        var scene = Open(Townsman, RuleMode.Steamwoven, null, hero: () => hero, column: 3);
        using var session = scene.Session;
        scene.Host.OrderWalk(scene.Npc, At(5));
        for (var frame = 0; frame < 40 && scene.Host.RunOf(scene.Npc)?.Top.Path.IsDefaultOrEmpty != false; frame++) scene.Host.Frames().AdvanceHost(10);
        var path = scene.Host.RunOf(scene.Npc)!.Top.Path;
        var at = scene.Host.Tile(scene.Npc)!.Value;
        var next = path[path.IndexOf(at) + 1];
        Assert.IsTrue(next.X < At(3).X && path.Contains(At(4)), "in the open room, on the way through the window");
        Assert.AreEqual(AiStepBlock.Clear, scene.Host.StepBlocked(scene.Npc, next, false, lastOfPath: false));
        hero = next;
        Assert.AreEqual(AiStepBlock.Occupied, scene.Host.StepBlocked(scene.Npc, next, false, lastOfPath: false));
    }

    // The window is met only past the critter in the inner room's doorway: the way leads by both.
    [TestMethod]
    public void A_window_behind_a_held_doorway_is_still_a_way()
    {
        var scene = Open(Townsman, RuleMode.Steamwoven, null, hero: () => At(1), column: 2, wall: cell => cell.X == At(1).X && cell != At(1));
        using var session = scene.Session;
        var path = scene.Host.PlanPath(scene.Npc, new AiPathRequest(AiPathKind.ToTile, null, At(4), 0, false, false));
        CollectionAssert.AreEqual(new[] { At(1), At(2), At(3), At(4) }, path?.Steps.ToArray());
    }

    // A walk home beyond one request's reach whose only way is the window: the kept failure of the search round the windows still leads to it.
    [TestMethod]
    public void A_far_way_home_through_the_only_window_is_found_again_at_once()
    {
        var home = At(34);
        var scene = Open(Townsman, RuleMode.Steamwoven, null, row: AreaAiRouteTests.Npc(0, [], 0, (home.X, home.Y), (home.X, home.Y)) is var npc
            ? npc with { EffectiveFields = [.. npc.EffectiveFields.Where(f => f.Slot != 0), new AreaFieldValue(0, AreaPresence.Value, AreaValueOrigin.Instance, Townsman, [], null)] } : null);
        using var session = scene.Session;
        var searches = new List<int>();
        for (var ask = 0; ask < 3; ask++)
        {
            var steps = scene.Host.PlanPath(scene.Npc, new AiPathRequest(AiPathKind.ToTile, null, home, 0, false, false))?.Steps;
            Assert.IsTrue(steps is { } found && found.IndexOf(At(1)) is >= 0 and var i && found[i + 1] == At(2), $"ask {ask}: through the window");
            searches.Add(scene.Host.FarWalkSearches);
        }
        Assert.AreEqual((searches[0] + 1, searches[1] + 1), (searches[1], searches[2]), "only the search through the window is made again");
    }

    // A walk that steps along the facing first, off the tile's centre and facing the window.
    [TestMethod]
    [DataRow(RuleMode.Original, true)]
    [DataRow(RuleMode.Steamwoven, false)]
    public void The_step_along_the_facing_is_no_window_for_a_calm_npc_in_Steamwoven(RuleMode rules, bool window)
    {
        var row = Row(Townsman | 5 << 11);
        row = row with { EffectiveFields = [.. row.EffectiveFields, new AreaFieldValue(2, AreaPresence.Value, AreaValueOrigin.Instance, 8, [], null), new AreaFieldValue(3, AreaPresence.Value, AreaValueOrigin.Instance, -5, [], null)] };
        var scene = Open(Townsman, rules, 2, column: 0, row: row);
        using var session = scene.Session;
        var steps = scene.Host.PlanPath(scene.Npc, new AiPathRequest(AiPathKind.ToTile, null, At(4), 0, false, false) { FacingFirst = true })!.Steps;
        Assert.AreEqual(window, steps[0] == At(1));
    }

    // Ledger R6352-4 (0x42D910): a jumper that is paralysed or stoned stands on the tile it is on, the near one before the clip's action frame, and its run is over.
    [TestMethod]
    [DataRow(false, 60, 1)]
    [DataRow(false, 400, 2)]
    [DataRow(true, 60, 1)]
    [DataRow(true, 400, 2)]
    public void A_hold_in_the_middle_of_a_jump_breaks_it_off_on_the_tile_it_is_on(bool stoned, int after, int at)
    {
        var scene = Open(Townsman, RuleMode.Steamwoven, null);
        using var session = scene.Session;
        var frames = scene.Host.Frames();
        Assert.IsNotNull(scene.Host.OrderWalk(scene.Npc, At(4)));
        for (var i = 0; i < 400 && scene.Host.Movers.Of(scene.Npc)?.Jumping != true; i++) frames.AdvanceHost(10);
        Assert.IsTrue(scene.Host.Movers.Of(scene.Npc)!.Jumping, "the jump began");
        for (var ms = 0; ms < after; ms += 10) frames.AdvanceHost(10);
        var (field, flag) = stoned ? (SessionObjectFlagField.Spell, SessionSpellCaster.StonedSpellFlag) : (SessionObjectFlagField.Critter, SessionSpellCaster.ParalysedCritterFlag);
        Assert.AreEqual(GameSessionDisposition.Changed, session.WriteObjectFlag(session.Version, scene.Npc, field, flag, true).Disposition);
        frames.AdvanceHost(10);
        var mover = scene.Host.Movers.Of(scene.Npc)!;
        Assert.AreEqual((At(at), false, false), (mover.Cell, mover.Jumping, mover.Stepping(0)));
        Assert.IsNull(scene.Host.RunOf(scene.Npc), "the run is over");
        Assert.AreEqual(At(at), session.QueryNpcPlaces(new(AreaAiRouteTests.Map)).Single(p => p.Entity == scene.Npc).World, "the session knows the tile");
        for (var i = 0; i < 300; i++) frames.AdvanceHost(10);
        Assert.AreEqual(At(at), scene.Host.Tile(scene.Npc));
    }

    [TestMethod]
    public void A_hold_leaves_a_walked_step_to_its_end()
    {
        var scene = Open(Townsman, RuleMode.Steamwoven, null);
        using var session = scene.Session;
        var frames = scene.Host.Frames();
        frames.AdvanceHost(10);
        scene.Host.BeginStep(scene.Npc, At(1), false);
        session.WriteObjectFlag(session.Version, scene.Npc, SessionObjectFlagField.Critter, SessionSpellCaster.ParalysedCritterFlag, true);
        frames.AdvanceHost(10);
        Assert.AreEqual((At(1), Start), (scene.Host.Movers.Of(scene.Npc)!.Cell, scene.Host.Movers.Of(scene.Npc)!.From!.Value));
    }

    // The grid of the hero and of a companion: the step under way knows it is a jump, and the cut leaves its actor on the committed cell.
    [TestMethod]
    [DataRow(60, 1)]
    [DataRow(400, 2)]
    public void A_grid_actors_jump_is_cut_on_the_tile_it_is_on(int after, int at)
    {
        var scene = Open(Townsman, RuleMode.Original, null);
        using var session = scene.Session;
        var grid = new AreaGridSession(scene.Steps!, SimulationTime.At(0), chart: new AreaChart(0, 0, new(0, 0), "TEST"), start: At(1)) { Timing = GaitTiming.HumanFixed };
        Assert.IsTrue(grid.JumpsWindow(At(1), At(2), NeighborDirection.XPlus) || grid.JumpsWindow(At(1), At(2), RoutePlanner.Toward(At(1), At(2))));
        Assert.IsFalse(grid.Jumping);
        grid.Advance(new SimulationTime(ExactScalar.Create(after, 1000)), [new InputBatch(SimulationTime.At(0), [MovementInput.Set(0, ActorIntent.Toward(RoutePlanner.Toward(At(1), At(2))))])]);
        Assert.IsTrue(grid.Jumping);
        Assert.IsTrue(grid.Relocate(grid.State.CommittedCell));
        Assert.AreEqual((At(at), MovementPhase.Settled, false), (grid.State.CommittedCell, grid.State.Phase, grid.Jumping));
    }

    private sealed class Live(GameSessionOwner session) : IPcOccupancyLive
    {
        public GameSessionOwner? Session => session;
        public AreaGridSession? Grid => null;
        public int Map => AreaAiRouteTests.Map;
        public AreaObjectTargets? ObjectTargets() => null;
        public AreaAiHost? Ai => null;
        public AreaCompanionGroup? Companions => null;
        public AreaCombatHost? Combat => null;
    }

    [TestMethod]
    public void The_hero_jumps_in_its_own_body_and_in_a_monsters_as_that_one_does()
    {
        var scene = Open(Townsman, RuleMode.Steamwoven, null);
        using var session = scene.Session;
        var overlay = new AreaPcOverlay(new Live(session));
        Assert.IsFalse(overlay.Pc()?.WindowsBlock ?? false);
        Assert.AreEqual(GameSessionDisposition.Changed, session.WriteTraitArt(session.Version, AiSchedulerRules.Pc, new(5, 0)).Disposition);
        Assert.IsTrue(overlay.Pc()!.WindowsBlock);
        Assert.AreEqual(GameSessionDisposition.Changed, session.WriteTraitArt(session.Version, AiSchedulerRules.Pc, new(2, 0)).Disposition);
        Assert.IsFalse(overlay.Pc()?.WindowsBlock ?? false);
    }

    [TestMethod]
    public void The_mark_stays_through_every_change_of_the_overlay()
    {
        var overlay = new AreaOccupancy([], [new(3, 3)]).WithWindowsBlocked();
        Assert.IsFalse(AreaOccupancy.None.WithWindowsBlocked().IsEmpty);
        Assert.IsFalse(AreaOccupancy.None.WindowsBlock);
        Assert.AreSame(overlay, overlay.WithWindowsBlocked());
        Assert.IsTrue(overlay.WithPieces(new HashSet<CellCoord> { new(1, 1) }).WindowsBlock);
        Assert.IsTrue(overlay.WithHeld([new(2, 2)]).WindowsBlock);
        Assert.IsTrue(overlay.WithRemoved(new HashSet<AreaObjectKey> { AreaAiRouteTests.Key(9) }).WindowsBlock);
    }

    // The grid that walks the hero and the companions: the cell commits at the vault's first frame, a walked step half way.
    [TestMethod]
    public void The_grids_window_step_commits_an_eighth_of_a_second_after_its_start()
    {
        var steps = Open(Townsman, RuleMode.Steamwoven, null).Steps!;
        var chart = new AreaChart(0, 0, At(1), "TEST");
        AreaGridSession Grid(bool blocked) => new(steps, SimulationTime.At(0), chart: chart) { Timing = GaitTiming.HumanFixed, Occupancy = () => blocked ? AreaOccupancy.None.WithWindowsBlocked() : AreaOccupancy.None };
        InputBatch[] east = [new(SimulationTime.At(0), [MovementInput.Set(0, ActorIntent.Toward(NeighborDirection.XPlus))])];
        var grid = Grid(false);
        grid.Advance(SimulationTime.At(124, 1000), east);
        Assert.AreEqual(At(1), grid.State.CommittedCell);
        grid.Advance(SimulationTime.At(125, 1000), []);
        Assert.AreEqual(At(2), grid.State.CommittedCell);
        Assert.AreEqual(125, grid.Timing!.FrameMs(grid.State.Segment!.Assessment), "the clip's own rate");
        grid.Advance(SimulationTime.At(1126, 1000), []);
        Assert.AreEqual(At(3), grid.State.Segment!.To, "the walk goes on when the clip is over");
        grid.Advance(new SimulationTime(ExactScalar.Create(9, 8) + GaitTiming.HumanFixed.For(MovementGait.Walk, NeighborDirection.XPlus).Value * ExactScalar.Create(49, 100)), []);
        Assert.AreEqual(At(2), grid.State.CommittedCell, "a walked step commits half way");
        var barred = Grid(true);
        barred.Advance(SimulationTime.At(1), east);
        Assert.AreEqual(At(1), barred.State.CommittedCell);
    }

    [TestMethod]
    public void The_one_installed_body_with_a_late_action_frame_changes_its_tile_late()
    {
        var human = GaitTiming.HumanFixed;
        Assert.AreEqual(StepDuration.Of(1, 8), human.VaultEntry);
        var late = new GaitTiming(human.Walk, human.Run, 8, 9, 8, vaultActionFrame: 8);
        Assert.AreEqual((StepDuration.Of(7, 8), StepDuration.Of(9, 8)), (late.VaultEntry!.Value, late.Vault!.Value));
        Assert.AreEqual(StepDuration.Of(7, 8), late.Paced(new(20)).VaultEntry, "no Speed in it");
    }
}
