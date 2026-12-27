using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>Which tiles burn for a route (ledger R5779-1) and who goes round them (R5779-6): the hero, a companion and an NPC by their fire resistance. Invented rows and cells.</summary>
[TestClass]
public sealed class AreaBurningTiles5779Tests
{
    private const int MapNumber = AreaAiRouteTests.Map, FireResistance = 1;
    private static readonly SessionMapId Map = new(MapNumber);
    private static readonly AreaChart Chart = new(0, 0, new(0, 0), "TEST");
    private static readonly CellCoord Start = AreaAiRouteTests.NpcCell;
    private static CellCoord East(int steps) => new(Start.X + steps, Start.Y);

    private sealed class Gate : IGoalStartPorts
    {
        public bool GatePasses(GoalStartRequest request) => true;
        public bool Loading => false;
        public bool IsDestroyed(string owner) => false;
    }

    private static string Made(GameSessionOwner session, CellCoord cell)
    {
        var made = session.CreateObject(session.Version, SessionCreatedKind.Scenery, 4051, Map, cell);
        Assert.AreEqual(GameSessionDisposition.Changed, made.Disposition);
        return made.Object!.Entity;
    }

    private static GoalHandle Run(GameSessionOwner session, string owner, GoalType goal)
    {
        var started = session.StartGoal(new(owner, GoalStarters.GenericStartsAnyway, new GoalFrame(goal)), new Gate());
        Assert.IsTrue(started.Started, $"{started.Failure} {started.Outcome}");
        return started.Handle!.Value;
    }

    // The overlay a scene reads its fires through, with no hero grid and no companion group.
    private sealed class Live(GameSessionOwner session, Func<AreaCombatHost?> combat) : IPcOccupancyLive
    {
        public GameSessionOwner? Session => session;
        public AreaGridSession? Grid => null;
        public int Map => MapNumber;
        public AreaObjectTargets? ObjectTargets() => null;
        public AreaAiHost? Ai => null;
        public AreaCompanionGroup? Companions => null;
        public AreaCombatHost? Combat => combat();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void An_NPC_and_a_companion_go_round_a_fire_unless_their_fire_resistance_is_45(bool companion)
    {
        AreaPcOverlay? overlay = null;
        AreaCombatHost? combat = null;
        var scene = AreaAiRouteTests.Open(AreaAiRouteTests.Npc(0, [], 0, (1, 1), (1, 1)), hero: () => new(30, 30), companion: companion, led: companion,
            adjust: (session, s) => { overlay = new(new Live(session, () => combat)); return s with { Shared = s.Shared with { Fires = walker => overlay.Fires(Chart, walker) } }; });
        using var session = scene.Session;
        combat = scene.Combat;
        bool Through(AiPathKind kind) => scene.Host.PlanPath(scene.Npc, new AiPathRequest(kind, null, East(6), 1, false, false))!.Steps.Contains(East(3));
        var kinds = new[] { AiPathKind.ToTile, AiPathKind.Near, AiPathKind.Attack, AiPathKind.Escape };
        var piece = Made(session, East(3));
        foreach (var kind in kinds) Assert.IsTrue(Through(kind), $"{kind}: the piece does not burn yet");
        var run = Run(session, piece, GoalType.AnimateLoopFireDamage);
        foreach (var kind in kinds) Assert.IsFalse(Through(kind), $"{kind}: round the fire");
        Assert.AreEqual(AiStepBlock.Clear, scene.Host.StepBlocked(scene.Npc, East(1), false), "a step planned already is not refused");
        foreach (var (resistance, through) in new[] { (45, true), (44, false), (95, true) })
        {
            Assert.AreEqual(GameSessionDisposition.Changed, session.WriteCritterResistance(session.Version, Map, scene.Npc, FireResistance, resistance).Disposition);
            foreach (var kind in kinds) Assert.AreEqual(through, Through(kind), $"{kind} at resistance {resistance}");
        }
        Assert.AreEqual(GameSessionDisposition.Changed, session.WriteCritterResistance(session.Version, Map, scene.Npc, FireResistance, 0).Disposition);
        session.InterruptGoal(run, GoalInterruptRules.MaxLevel);
        foreach (var kind in kinds) Assert.IsTrue(Through(kind), $"{kind}: the fire is out");
    }

    [TestMethod]
    public void The_hero_goes_round_by_its_own_fire_resistance()
    {
        var scene = AreaAiRouteTests.Open(AreaAiRouteTests.Npc(0, [], 0, (1, 1), (1, 1)));
        using var session = scene.Session;
        var overlay = new AreaPcOverlay(new Live(session, () => scene.Combat));
        Assert.IsNull(overlay.Fires(Chart, AiSchedulerRules.Pc), "nothing burns");
        Run(session, Made(session, East(3)), GoalType.AnimateLoopFireDamage);
        void Way(bool round)
        {
            var source = new AreaRouteSource(scene.Steps!, Chart, fires: () => overlay.Fires(Chart, AiSchedulerRules.Pc));
            Assert.AreEqual(!round, RoutePlanner.Plan(source, Start, East(6)).Cells.Contains(East(3)));
        }
        Way(round: true);
        Assert.AreEqual(GameSessionDisposition.Changed, session.WriteHeroResistance(session.Version, FireResistance, 45).Disposition);
        Way(round: false);
        Assert.AreEqual(GameSessionDisposition.Changed, session.WriteHeroResistance(session.Version, FireResistance, 44).Disposition);
        Way(round: true);
    }

    [TestMethod]
    public void Only_a_scenery_with_a_running_fire_goal_burns_and_an_unchanged_set_is_kept()
    {
        var scene = AreaAiRouteTests.Open(AreaAiRouteTests.Npc(0, [], 0, (1, 1), (1, 1)));
        using var session = scene.Session;
        var tiles = new AreaBurningTiles();
        IReadOnlySet<CellCoord> Cells(int map = MapNumber) => tiles.World(session, map, null);
        var pieces = Enumerable.Range(1, 5).Select(n => Made(session, East(n))).ToArray();
        Run(session, pieces[0], GoalType.AnimateLoop);
        Run(session, pieces[1], GoalType.EyeCandyReverseFireDamage);
        Run(session, scene.Npc, GoalType.EyeCandyFireDamage);
        Assert.AreEqual(0, Cells().Count, "a plain loop, the backward eye candy and a burning critter are no fire for a route");
        Run(session, pieces[2], GoalType.EyeCandyFireDamage);
        var loop = Run(session, pieces[3], GoalType.AnimateLoopFireDamage);
        var burning = Cells();
        CollectionAssert.AreEquivalent(new[] { East(3), East(4) }, burning.ToArray());
        Assert.AreEqual(0, tiles.On(Chart, session, MapNumber + 1, null).Count, "another map");
        burning = Cells();
        var reads = tiles.Reads;
        Run(session, pieces[4], GoalType.AnimateLoop);
        Assert.AreSame(burning, Cells());
        Assert.AreEqual(reads, tiles.Reads, "another run of the table looks up no cell");
        session.InterruptGoal(loop, GoalInterruptRules.MaxLevel);
        CollectionAssert.AreEquivalent(new[] { East(3) }, Cells().ToArray(), "its run ended");
        Assert.AreEqual(GameSessionDisposition.Changed, session.DestroyCreatedObject(session.Version, pieces[2]).Disposition);
        Assert.AreEqual(0, Cells().Count, "destroyed");
        Assert.AreEqual(0, tiles.World(null, MapNumber, null).Count, "no session");
    }

    [TestMethod]
    public void A_burning_scenery_of_the_map_counts_until_it_is_switched_off()
    {
        var scene = AreaAiRouteTests.Open(AreaAiRouteTests.Npc(0, [], 0, (1, 1), (1, 1)));
        using var session = scene.Session;
        var row = AreaCompositionFixture.Body(0, scenery: AreaSceneryAnimation.BurningFlag);
        var targets = new AreaObjectTargets(MapNumber, [row], new Dictionary<AreaObjectKey, (string, SessionOpenableBaseline)>(), null);
        var entity = AreaUseScriptHost.EntityId(row);
        var tiles = new AreaBurningTiles();
        Run(session, entity, GoalType.AnimateLoopFireDamage);
        var cell = new CellCoord((int)row.WorldX!.Value, (int)row.WorldY!.Value);
        CollectionAssert.AreEqual(new[] { cell }, tiles.World(session, MapNumber, targets).ToArray());
        var chart = new AreaChart(0, 0, new(5, 5), "TEST");
        var charted = tiles.On(chart, session, MapNumber, targets);
        CollectionAssert.AreEqual(new[] { chart.ToChart(new(cell.X, cell.Y)) }, charted.ToArray());
        Assert.AreSame(charted, tiles.On(chart, session, MapNumber, targets));
        Assert.AreEqual(0, tiles.World(session, MapNumber, null).Count, "a map without its objects bound knows none");
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyChanges(session.Version, null, [new(Map, SessionItemOff.Key(entity), 1)]).Disposition);
        Assert.AreEqual(0, tiles.World(session, MapNumber, targets).Count, "an object that is off is not on the tile's list");
    }
}
