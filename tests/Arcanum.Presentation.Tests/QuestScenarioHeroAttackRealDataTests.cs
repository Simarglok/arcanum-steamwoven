using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-DEV-4761 scenarios (<c>DAT_ROOT</c>, the game folder; viewer rules slice S3): the object, Shift+Alt and wall attack parts of the windowed smoke stage <c>ranged</c> (ARC-COMBAT-008, ARC-COMBAT-1941, ARC-WORLD-065),
/// headless in the quest kit's world on the town sector. The click, the goal's steps and the hit are the viewer's own (<see cref="AreaHeroObjectClick"/>, <see cref="AreaHeroAttackSteps"/>, <see cref="AreaHeroBlows"/>).
/// What stays out: the pointer's pick of the object, the swing's animation and the destroyed object leaving the drawing (the windowed freed-cell leg of the map stage asserts that).
/// </summary>
[TestClass]
public sealed class QuestScenarioHeroAttackRealDataTests
{
    private const string Map = QuestScenarioWindowWalkRealDataTests.Map;
    private static readonly AreaSectorCoordinate Town = new(1409, 1314);

    private static QuestWorld? Open()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return null; }
        var world = QuestWorld.Open(root, Map, default, sector: Town);
        world.StartAi();
        world.Frames(3);
        return world;
    }

    private static AreaGridSession Grid(QuestWorld world) => (AreaGridSession)world.Hero.Session!;

    private static CellCoord World(AreaObjectRecord row) => new(checked((int)row.WorldX!.Value), checked((int)row.WorldY!.Value));

    private static long Chebyshev(CellCoord a, CellCoord b) => Math.Max(Math.Abs((long)a.X - b.X), Math.Abs((long)a.Y - b.Y));

    // A start cell from which the attack's approach finds a cell with a clear swing (ARC-BUG-1536); the hero is left standing on it.
    private static bool PlaceWithin(QuestWorld world, AreaObjectRecord row, int distance)
    {
        var at = World(row);
        foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1) })
        {
            if (!world.Actions.Place(new(at.X + dx * distance, at.Y + dy * distance))) continue;
            if (AreaHeroAttackSteps.ApproachCell(Grid(world), at.X, at.Y) is not { } approach) continue;
            var cell = Grid(world).Chart.ToWorld(approach);
            if (world.HeroReaches(row, new(checked((int)cell.X), checked((int)cell.Y)))) return true;
        }
        return false;
    }

    // A cell next to the wall (or thing) with a clear swing; the hero is left standing on it (no approach route is asked, the wall's tile takes none).
    private static bool StandBy(QuestWorld world, AreaObjectRecord wall)
    {
        var at = World(wall);
        foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1) })
            if (world.Actions.Place(new(at.X + dx, at.Y + dy)) && world.HeroReaches(wall, world.HeroCell)) return true;
        return false;
    }

    // ARC-WORLD-065: the steps onto an object's tile that its T0 record alone blocks (no terrain, wall, other object or gap).
    private static (NeighborDirection Direction, CellCoord From, AreaStepAssessment Raw)[] BlockedSteps(AreaGridSession grid, AreaObjectKey key, CellCoord cell) =>
        Enum.GetValues<NeighborDirection>()
            .Select(d => (Direction: d, From: Arcanum.Simulation.Navigation.RoutePlanner.Neighbor(cell, (NeighborDirection)(((int)d + 4) % 8))))
            .Where(step => grid.Chart.Contains(step.From) && grid.Chart.Contains(cell))
            .Select(step => (step.Direction, step.From, Raw: grid.Assess(step.From, cell, step.Direction)))
            .Where(step => step.Raw.ReasonCode is "DESTINATION_OBJECT_BLOCKER" or "SHOULDER_OBJECT_BLOCKER"
                && step.Raw.Objects.Where(o => o.Disposition == CardinalTraversalDisposition.Blocked).All(o => o.Key == key)
                && step.Raw.Gaps.Count == 0).ToArray();

    // The attackable doors, containers and scenery of the sector that a hit can damage, weakest first (scenery, and those whose material subtracts nothing, first).
    private static AreaObjectAttackTarget[] Candidates(QuestWorld world)
    {
        var targets = world.ObjectTargetsNow()!;
        return world.Area.Snapshot.Objects.Where(row => row.Scope == AreaScope.Core && row.WorldX is not null && row.WorldY is not null)
            .Select(row => targets.Target(world.Session, row.Key))
            .Where(t => t is { Refusal: null, Object: { } o } && t.Kind is DamageableObjectKind.Portal or DamageableObjectKind.Container or DamageableObjectKind.Scenery
                && !o.Baseline.Invulnerable && !o.Baseline.Busted && !o.Baseline.JunkPile && world.Session.QueryObject(o).HitPoints > 0)
            .Select(t => t!)
            .OrderBy(t => t.Kind != DamageableObjectKind.Scenery && AttackRules.MaterialDamageReduction(t.Object!.Baseline.Material) > 0)
            .ThenBy(t => world.Session.QueryObject(t.Object!).HitPoints).ThenBy(t => t.Entity, StringComparer.Ordinal).ToArray();
    }

    // ARC-COMBAT-008 and ARC-COMBAT-1941 (VC62): the Shift+Alt click from out of reach is the attempt attack without a walk; the Alt click walks to the object and attacks until it breaks or a bounded number of attacks ran.
    [TestMethod, TestCategory("RealData")]
    public void The_hero_attacks_an_object_with_alt_and_stands_still_with_shift()
    {
        if (Open() is not { } world) return;
        var session = world.Session;
        var reach = AreaHeroBlows.Reach(session.QueryHeroAttack());
        var target = Candidates(world).Take(8).FirstOrDefault(t => PlaceWithin(world, t.Row, reach + 2) && Chebyshev(World(t.Row), world.HeroCell) > reach);
        Assert.IsNotNull(target, "an attackable object with a start out of reach");
        world.Frames(3);
        var key = target.Row.Key;
        var before = session.QueryObject(target.Object!);
        var cell = Grid(world).Chart.ToChart(new(target.Row.WorldX!.Value, target.Row.WorldY!.Value));
        var blocked = BlockedSteps(Grid(world), key, cell);

        var stood = world.HeroCell;
        var toward = LineOfFireRules.Rotation(stood, World(target.Row));
        world.Hero.TurnInPlace((toward + 4) % 8);
        Assert.AreEqual(AreaHeroObjectClickKind.Attack, world.AttackClick(key, shift: true).Kind);
        Assert.IsTrue(world.HeroAttack is { Object: not null, NoWalk: true }, "the Shift+Alt-click started an object attack with the no-walk flag");
        var run = world.Actions.Runs.AttackRun;
        Assert.IsTrue(run is not null && run.Frames.Any(f => f.Goal == GoalType.AttemptAttack) && run.Frames.All(f => f.Goal != GoalType.Attack)
            && (run.Flags & GoalRunFlags.NoWalk) != 0, "the run is the attempt attack 19 with run flag 0x100");
        world.Frames(40);
        Assert.IsNull(world.HeroAttack, "the attack ends without a walk");
        Assert.AreEqual((stood, toward), (world.HeroCell, world.Hero.StandingFacing), "the hero stays where it stood, turned to the object before its reach was asked");

        var revision = session.Version.Revision;
        Assert.AreEqual(AreaHeroObjectClickKind.Attack, world.AttackClick(key).Kind);
        var goal = world.HeroAttack;
        Assert.IsTrue(goal is { Object: not null, NoWalk: false }, "the Alt-click started an object attack");
        for (var frames = 0; frames < 4000 && world.HeroAttack is not null && goal.Attacks < 40; frames++) world.Frames(1);
        world.Frames(1);
        Assert.AreNotEqual(stood, world.HeroCell, "the Alt-click walked to the object");
        Assert.AreEqual(LineOfFireRules.Rotation(world.HeroCell, World(target.Row)), world.Hero.StandingFacing, "the hero goes on facing what he struck");
        var after = session.QueryObject(target.Object!);
        Assert.IsTrue(goal.Attacks > 0 && session.Version.Revision > revision, $"the attack hit through the session (attacks {goal.Attacks})");
        Assert.IsTrue(after.Damage > before.Damage || after.Condition != before.Condition, "the hits changed the object's damage or condition");

        var gone = after.Condition is SessionObjectCondition.Destroyed or SessionObjectCondition.Off;
        // The PC's overlay moves the removed record; the steps are checked against the removed objects alone (a companion's live cell next to the target would block for its own reason).
        Assert.IsTrue(!gone || world.PcOverlay.Pc()?.Moved.Contains(key) == true, "the PC's overlay moves the removed object's record");
        var overlay = AreaOccupancy.None.WithRemoved(world.PcOverlay.Removed());
        var freed = blocked.Count(step => AreaOccupancyRules.Apply(step.Raw, step.From, step.Direction, overlay) is
            { Coverage: CardinalTraversalCoverage.Supported, Disposition: CardinalTraversalDisposition.Open });
        Assert.AreEqual(gone ? blocked.Length : 0, freed, $"a removed object blocks no step onto its tile, a standing one still does ({target.Entity} {after.Condition})");
    }

    // ARC-COMBAT-1941: the Alt click on a wall is the attack goal (0x54ED30, the combat table); the hero swings from a cell next to it and the wall takes nothing (OD1), so the hit is the session's wall attack.
    [TestMethod, TestCategory("RealData")]
    public void The_alt_click_on_a_wall_attacks_it()
    {
        if (Open() is not { } world) return;
        var walls = world.Area.Snapshot.Objects.Where(row => row.Type == 0 && row.Scope == AreaScope.Core && row.WorldX is not null && row.WorldY is not null)
            .OrderBy(row => Chebyshev(World(row), world.HeroCell)).ThenBy(row => row.Key.SourceIndex).Take(40).ToArray();
        var wall = walls.FirstOrDefault(row => StandBy(world, row));
        Assert.IsNotNull(wall, $"a wall of {walls.Length} with a cell to swing from");
        world.Frames(3);
        Assert.AreEqual(AreaHeroObjectClickKind.Attack, world.AttackClick(wall.Key).Kind);
        var goal = world.HeroAttack;
        Assert.IsTrue(goal is { Wall: true, NoWalk: false }, "the Alt-click on a wall started the attack goal");
        var run = world.Actions.Runs.AttackRun;
        Assert.IsTrue(run is not null && run.Frames.Any(f => f.Goal is GoalType.Attack or GoalType.AttemptAttack), "the wall's attack is a run of the attack goal");
        for (var frames = 0; frames < 4000 && world.HeroAttack is not null && goal.Attacks == 0; frames++) world.Frames(1);
        Assert.IsTrue(goal.Attacks > 0, "the hero's swing reached the wall");
    }

    // The hero looks away, strikes from where he stands, and goes on looking at what he struck; a save and a load keep it.
    [TestMethod, TestCategory("RealData")]
    public void The_hero_goes_on_facing_what_he_struck_and_a_save_keeps_it()
    {
        if (Open() is not { } world) return;
        var target = Candidates(world).Take(8).FirstOrDefault(t => StandBy(world, t.Row));
        Assert.IsNotNull(target, "an attackable object within reach");
        world.Frames(3);
        var stood = world.HeroCell;
        var toward = LineOfFireRules.Rotation(stood, World(target.Row));
        world.Hero.TurnInPlace((toward + 4) % 8);
        Assert.AreEqual(AreaHeroObjectClickKind.Attack, world.AttackClick(target.Row.Key).Kind);
        for (var frames = 0; frames < 4000 && world.HeroAttack is not null; frames++) world.Frames(1);
        world.Frames(1);
        Assert.AreEqual((stood, toward), (world.HeroCell, world.Hero.StandingFacing), "he struck without a step and did not turn back");
        world.SaveAndLoad();
        Assert.AreEqual((toward, (NeighborDirection)toward), (world.Hero.StandingFacing, world.Session.QueryActor().Facing), "the loaded hero looks the same way");
    }
}
