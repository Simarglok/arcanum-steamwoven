using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-MAGIC-5460 (ledger CPB1, CPB2): scenery the session created blocks walks as a map object does, by its prototype's flags: the plans and steps of the hero, a companion and an NPC, the drop map, a walk under way
/// when a piece comes in both rule modes, the way free again when the piece goes, and a save and a load. Invented prototypes and cells.
/// </summary>
[TestClass]
public sealed class CreatedPieces5460Tests
{
    private const int Wall = 4052, Cloud = 4051;
    private static readonly SessionMapId Map = new(AreaAiRouteTests.Map);
    private static readonly AreaChart Chart = new(0, 0, new(0, 0), "TEST");
    private static readonly CellCoord Start = AreaAiRouteTests.NpcCell;

    private static SessionSummonPrototype? Prototype(int file) => file switch { Wall => new(3, 0x4830), Cloud => new(3, 0x404C30), _ => null };

    private sealed class Live(GameSessionOwner session, AreaGridSession grid) : IPcOccupancyLive
    {
        public GameSessionOwner? Session { get; set; } = session;
        public AreaGridSession? Grid => grid;
        public int Map => AreaAiRouteTests.Map;
        public AreaObjectTargets? ObjectTargets() => null;
        public AreaAiHost? Ai => null;
        public AreaCompanionGroup? Companions => null;
        public AreaCombatHost? Combat => null;
        public bool Unread;
        public Func<int, SessionSummonPrototype?>? CreatedPrototypes => Unread ? null : Prototype;
    }

    private static AreaAiRouteTests.Scene Open(RuleMode rules, AreaCreatedPieces pieces, bool companion = false, bool corridor = false, int size = 32) =>
        AreaAiRouteTests.Open(AreaAiRouteTests.Npc(0, [], 0, (1, 1), (1, 1)), hero: () => new(30, 30), rules: rules, companion: companion, corridor: corridor, size: size,
            adjust: (session, scene) => scene with { Shared = scene.Shared with { Pieces = () => pieces.Cells(session, AreaAiRouteTests.Map, Prototype) } });

    private static string Put(GameSessionOwner session, int prototype, CellCoord cell)
    {
        var made = session.CreateObject(session.Version, SessionCreatedKind.Scenery, prototype, Map, cell);
        Assert.AreEqual(GameSessionDisposition.Changed, made.Disposition);
        return made.Object!.Entity;
    }

    private static void Remove(GameSessionOwner session, string entity) => Assert.AreEqual(GameSessionDisposition.Changed, session.DestroyCreatedObject(session.Version, entity).Disposition);

    private static CellCoord East(int steps) => new(Start.X + steps, Start.Y);

    [TestMethod]
    public void The_object_flags_decide_and_the_set_is_read_only_when_an_object_came_or_went()
    {
        var pieces = new AreaCreatedPieces();
        var scene = Open(RuleMode.Steamwoven, pieces);
        using var session = scene.Session;
        IReadOnlySet<CellCoord> Cells() => pieces.Cells(session, AreaAiRouteTests.Map, Prototype);
        Put(session, Cloud, East(1));
        Assert.AreEqual(0, Cells().Count, "OF_NO_BLOCK: a cloud or a fire holds no cell");
        var wall = Put(session, Wall, East(2));
        var held = Cells();
        CollectionAssert.AreEqual(new[] { East(2) }, held.ToArray());
        var reads = pieces.Reads;
        session.SetCombatMode(session.Version, SessionCombatant.Critter(scene.Npc), true, new SessionCombatModeContext { Facts = new() { Speed = 7, Life = new LifeFacts() } });
        Assert.AreSame(held, Cells(), "another change of the session reads nothing again");
        Assert.AreEqual(reads, pieces.Reads);
        Put(session, Cloud, East(5));
        Assert.AreSame(held, Cells(), "an unchanged set keeps its instance, and with it the overlays over it");
        Assert.AreEqual(0, pieces.Cells(session, AreaAiRouteTests.Map + 1, Prototype).Count, "another map");
        Remove(session, wall);
        Assert.AreEqual(0, Cells().Count, "the piece is gone");
        Assert.IsFalse(AreaCreatedPieces.Blocks(new(3, 0x2)) || AreaCreatedPieces.Blocks(new(3, 0x1)) || AreaCreatedPieces.Blocks(new(16, 0)), "off, destroyed and other types");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void The_heros_plan_and_steps_go_around_a_wall_and_straight_again_when_it_is_gone(bool passesCritters)
    {
        var scene = Open(RuleMode.Steamwoven, new());
        using var session = scene.Session;
        AreaGridSession Grid(CellCoord at) => new(scene.Steps!, SimulationTime.At(0), StepDuration.Of(1), chart: Chart, start: at) { CrittersPass = () => passesCritters };
        var grid = Grid(Start);
        var live = new Live(session, grid);
        var overlay = new AreaPcOverlay(live);
        grid.Occupancy = overlay.Pc;
        var source = new AreaRouteSource(scene.Steps!, Chart, overlay.Pc, crittersPass: () => passesCritters);
        bool Clear(NeighborDirection direction) => source.Assess(Start, direction) == RouteStepVerdict.Open;
        var pieces = new[] { -2, -1, 0, 1, 2 }.Select(dy => Put(session, Wall, new(Start.X + 1, Start.Y + dy))).ToArray();
        Assert.IsFalse(Clear(NeighborDirection.XPlus), "the tile stepped onto");
        Assert.IsFalse(Clear(NeighborDirection.XPlusYPlus), "and no squeeze past a corner");
        Assert.IsTrue(source.StepRefusedByObject(Start, NeighborDirection.XPlus), "it refuses as an object of the map");
        var around = RoutePlanner.Plan(source, Start, East(4));
        Assert.AreEqual(RouteOutcome.Found, around.Outcome);
        Assert.IsTrue(around.Cells.Count > 4 && !around.Cells.Any(c => c.X == Start.X + 1 && Math.Abs(c.Y - Start.Y) <= 2), string.Join(" ", around.Cells));
        var follower = new RouteFollower(source);
        follower.SetTarget(East(4), grid.State.Time);
        for (var t = 1; t <= 30 && follower.Status == RouteFollowStatus.Following; t++)
            follower.Drive(grid.State, SimulationTime.At(t), (until, batches) => grid.Advance(until, batches.ToArray()).Movement);
        Assert.AreEqual(East(4), grid.State.CommittedCell, "the hero walked around");
        foreach (var piece in pieces) Remove(session, piece);
        Assert.AreEqual(4, RoutePlanner.Plan(source, Start, East(4)).Cells.Count, "no plan and no verdict of the wall outlives it");
        live.Unread = true;
        Put(session, Wall, East(1));
        Assert.IsTrue(Clear(NeighborDirection.XPlus), "prototypes not read yet: nothing is kept");
        live.Unread = false;
        Assert.IsFalse(Clear(NeighborDirection.XPlus));
        Assert.AreEqual(RouteStepVerdict.Open, source.Assess(East(1), NeighborDirection.XPlus), "a body on a piece's cell can leave it");
    }

    [TestMethod]
    [DataRow(RuleMode.Original, true)]
    [DataRow(RuleMode.Steamwoven, false)]
    public void A_planned_step_onto_a_new_piece_follows_the_rule_mode(RuleMode rules, bool passes)
    {
        foreach (var companion in new[] { false, true })
        {
            var scene = Open(rules, new(), companion);
            using var session = scene.Session;
            Put(session, Wall, East(1));
            var next = East(1);
            foreach (var last in new[] { false, true })
                Assert.AreEqual(passes ? AiStepBlock.Clear : AiStepBlock.Replan, scene.Host.StepBlocked(scene.Npc, next, false, lastOfPath: last), $"companion {companion}, last {last}");
            Assert.AreEqual(AiStepBlock.Occupied, scene.Host.StepBlocked(scene.Npc, next, true, lastOfPath: false), "a flight tests every step in both modes");
            Assert.IsFalse(scene.Host.StepClear(scene.Npc, next), "a choice of a tile sees it in both modes");
            Assert.AreEqual(KnockbackBlock.Terrain, scene.Host.PushBlock(scene.Npc, Start, next), "a push stops at it in both modes");
            if (companion && passes) { scene.Host.BeginStep(scene.Npc, next, false); Assert.IsTrue(scene.Walks.LastPassed, "the follower's own walk takes the step as given"); }
        }
    }

    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void An_NPC_under_way_when_a_wall_appears_walks_through_it_in_Original_and_around_it_in_Steamwoven(RuleMode rules)
    {
        var scene = Open(rules, new());
        using var session = scene.Session;
        var goal = East(6);
        Assert.AreEqual("started", scene.Host.OrderWalk(scene.Npc, goal));
        AreaAiRouteTests.Walk(scene, () => scene.Host.Tile(scene.Npc) == East(1));
        foreach (var dy in new[] { -1, 0, 1 }) Put(session, Wall, new(Start.X + 4, Start.Y + dy));
        var seen = new HashSet<CellCoord>();
        var frames = AreaAiRouteTests.Walk(scene, () => { seen.Add(scene.Host.Tile(scene.Npc)!.Value); return scene.Host.RunOf(scene.Npc) is null; });
        Assert.IsTrue(frames < 2000, "the walk ended");
        Assert.AreEqual(goal, scene.Host.Tile(scene.Npc));
        Assert.AreEqual(rules == RuleMode.Original, seen.Contains(East(4)), string.Join(" ", seen));
    }

    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void An_NPC_with_no_way_around_ends_its_walk_and_walks_when_the_wall_is_gone(RuleMode rules)
    {
        var scene = Open(rules, new(), corridor: true);
        using var session = scene.Session;
        var wall = Put(session, Wall, East(3));
        Assert.AreEqual("started", scene.Host.OrderWalk(scene.Npc, East(6)));
        Assert.IsTrue(AreaAiRouteTests.Walk(scene, () => scene.Host.RunOf(scene.Npc) is null, limit: 200) < 200, "the walk ends, it does not stall");
        Assert.AreEqual(Start, scene.Host.Tile(scene.Npc));
        Remove(session, wall);
        Assert.AreEqual("started", scene.Host.OrderWalk(scene.Npc, East(6)));
        AreaAiRouteTests.Walk(scene, () => scene.Host.RunOf(scene.Npc) is null);
        Assert.AreEqual(East(6), scene.Host.Tile(scene.Npc), "the way is free again");
    }

    [TestMethod]
    public void The_follower_passes_a_new_piece_only_on_a_step_planned_before_and_not_on_a_tested_one()
    {
        var scene = Open(RuleMode.Original, new());
        using var session = scene.Session;
        foreach (var (tested, original) in new[] { (false, true), (true, true), (false, false) })
        {
            var grid = new AreaGridSession(scene.Steps!, SimulationTime.At(0), StepDuration.Of(1), chart: Chart, start: Start);
            var overlay = new AreaPcOverlay(new Live(session, grid));
            grid.Occupancy = overlay.Pc;
            var route = new RouteFollower(new AreaRouteSource(scene.Steps!, Chart, overlay.Pc));
            grid.StepPassesPieces = (from, to) => original && route.StepPlanned(from, to);
            Assert.IsTrue(route.GiveStep(Start, East(1), grid.State.Time, tested: tested));
            var wall = Put(session, Wall, East(1));
            for (var t = 1; t <= 3 && route.Status == RouteFollowStatus.Following; t++)
                route.Drive(grid.State, SimulationTime.At(t), (until, batches) => grid.Advance(until, batches.ToArray()).Movement);
            Assert.AreEqual(!tested && original ? East(1) : Start, grid.State.CommittedCell, $"tested {tested}, original {original}");
            Remove(session, wall);
        }
    }

    // A companion's follow walk and Steamwoven's far click are walked by the follower itself, over its own segments.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void The_followers_own_segment_goes_through_a_new_wall_in_Original_and_around_it_in_Steamwoven(bool original)
    {
        var scene = Open(RuleMode.Steamwoven, new());
        using var session = scene.Session;
        var grid = new AreaGridSession(scene.Steps!, SimulationTime.At(0), StepDuration.Of(1), chart: Chart, start: Start);
        var overlay = new AreaPcOverlay(new Live(session, grid));
        grid.Occupancy = overlay.Pc;
        var follow = new Arcanum.Simulation.Party.CompanionFollower(new AreaRouteSource(scene.Steps!, Chart, overlay.Pc));
        grid.StepPassesPieces = (from, to) => original && follow.Route.StepPlanned(from, to);
        follow.Obstacles = () => overlay.Pc()?.Pieces;
        follow.Route.NewPieceOn = (from, direction) => AreaOccupancyRules.PieceHolds(overlay.Pc()?.Pieces, from, direction);
        var seen = new HashSet<CellCoord>();
        for (var t = 1; t <= 40; t++)
        {
            if (grid.State.CommittedCell == East(1) && session.QueryCreatedObjects(Map).Count == 0) foreach (var dy in new[] { -1, 0, 1 }) Put(session, Wall, new(Start.X + 4, Start.Y + dy));
            follow.Update(grid.State, East(14), spreadOut: false, following: true, SimulationTime.At(t), new(Arcanum.Simulation.Navigation.NavigationRuleProfile.Steamwoven));
            Assert.IsTrue(follow.Drive(grid.State, SimulationTime.At(t), (until, batches) => grid.Advance(until, batches.ToArray()).Movement).Completed);
            seen.Add(grid.State.CommittedCell);
        }
        Assert.IsTrue(FollowDistance(grid.State.CommittedCell, East(14)) <= 2, $"it reached its leader: {grid.State.CommittedCell} {follow.Route.Status} {follow.Route.StopReason}");
        Assert.AreEqual(original, seen.Contains(East(4)), string.Join(" ", seen));
    }

    [TestMethod]
    public void A_companion_shut_off_by_a_wall_follows_again_when_it_is_gone_though_its_leader_stands_still()
    {
        var scene = Open(RuleMode.Steamwoven, new(), corridor: true);
        using var session = scene.Session;
        var wall = Put(session, Wall, East(3));
        var grid = new AreaGridSession(scene.Steps!, SimulationTime.At(0), StepDuration.Of(1), chart: Chart, start: Start);
        var overlay = new AreaPcOverlay(new Live(session, grid));
        grid.Occupancy = overlay.Pc;
        var follow = new Arcanum.Simulation.Party.CompanionFollower(new AreaRouteSource(scene.Steps!, Chart, overlay.Pc)) { Obstacles = () => overlay.Pc()?.Pieces };
        var t = 0;
        void Frames(int count)
        {
            for (var i = 0; i < count; i++)
            {
                follow.Update(grid.State, East(14), spreadOut: false, following: true, SimulationTime.At(++t), new(Arcanum.Simulation.Navigation.NavigationRuleProfile.Steamwoven, Pass: false));
                follow.Drive(grid.State, SimulationTime.At(t), (until, batches) => grid.Advance(until, batches.ToArray()).Movement);
            }
        }
        Frames(10);
        Assert.AreEqual(Start, grid.State.CommittedCell);
        Assert.IsNotNull(follow.Unreachable, "held: no new plan each frame");
        Remove(session, wall);
        Frames(30);
        Assert.IsTrue(FollowDistance(grid.State.CommittedCell, East(14)) <= 2);
    }

    // The far search's memory of a failure (30 s) does not outlive the wall that caused it.
    [TestMethod]
    public void A_far_walk_shut_off_by_a_wall_is_planned_as_soon_as_the_wall_is_gone()
    {
        var scene = Open(RuleMode.Steamwoven, new(), corridor: true, size: 64);
        using var session = scene.Session;
        var request = new AiPathRequest(AiPathKind.ToTile, null, East(40), 0, false, false) { Scripted = true };
        var wall = Put(session, Wall, East(20));
        Assert.IsNull(scene.Host.PlanPath(scene.Npc, request));
        var searches = scene.Host.FarWalkSearches;
        Assert.IsTrue(searches > 0, "the far search ran");
        Assert.IsNull(scene.Host.PlanPath(scene.Npc, request));
        Assert.AreEqual(searches, scene.Host.FarWalkSearches, "the failure is kept while the wall stands");
        Remove(session, wall);
        Assert.IsNotNull(scene.Host.PlanPath(scene.Npc, request));
    }

    private static int FollowDistance(CellCoord a, CellCoord b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    [TestMethod]
    public void A_drop_does_not_land_on_a_piece_nor_path_through_it()
    {
        var scene = Open(RuleMode.Steamwoven, new());
        AreaDropMap Drop(params CellCoord[] cells) => new(scene.Steps!, [], new HashSet<AreaObjectKey>(), new HashSet<CellCoord>(), _ => false, _ => false) { Pieces = cells.ToHashSet() };
        using var session = scene.Session;
        Assert.AreEqual(0, Drop(East(2)).Path(Start, East(2), DropOwner.Object).Result, "the gate: a scenery on the goal");
        Assert.AreEqual(4, Drop().Path(Start, East(4), DropOwner.Object).Result);
        Assert.IsTrue(Drop([.. new[] { -1, 0, 1 }.Select(dy => new CellCoord(Start.X + 2, Start.Y + dy))]).Path(Start, East(4), DropOwner.Object).Result > 4, "around the pieces");
    }

    [TestMethod]
    public void A_standing_wall_blocks_after_a_save_and_a_load()
    {
        var scene = Open(RuleMode.Steamwoven, new());
        using var session = scene.Session;
        Put(session, Wall, East(1));
        var decoded = GameSessionSnapshotCodec.TryDecode(GameSessionSnapshotCodec.Encode(session.Capture())).Snapshot ?? throw new AssertFailedException("the save decodes");
        var restored = GameSessionOwner.Restore(decoded, new(decoded.Identity, decoded.Clock.Profile, new OwnerEpoch(Guid.NewGuid())));
        using var back = restored.Owner ?? throw new AssertFailedException($"{restored.Failure}");
        // The overlay that served the old session answers for the loaded one, whose stamp may be the same number.
        var pieces = new AreaCreatedPieces();
        Assert.AreEqual(1, pieces.Cells(session, AreaAiRouteTests.Map, Prototype).Count);
        Remove(session, session.QueryCreatedObjects(Map).Single().Entity);
        Assert.AreEqual(0, pieces.Cells(session, AreaAiRouteTests.Map, Prototype).Count);
        CollectionAssert.AreEqual(new[] { East(1) }, pieces.Cells(back, AreaAiRouteTests.Map, Prototype).ToArray());
    }
}
