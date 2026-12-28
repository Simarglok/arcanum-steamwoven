using Arcanum.Data.Area;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>Opt-in (<c>DAT_ROOT</c>): the hero's walk through an installed window (ledger R6352): its end behind the window and a paralysis in the middle of the jump. Ids and cells only.</summary>
[TestClass]
public sealed class QuestScenarioWindowJump6352RealDataTests
{
    private static readonly AreaSectorCoordinate Town = new(1096, 1438);
    // The window is the step from the outer tile to the inner one.
    private static readonly CellCoord Outer = new(70214, 92073), Inner = new(70214, 92074);

    private static AreaGridSession Grid(QuestWorld world) => (AreaGridSession)world.Hero.Session!;

    private static QuestWorld? Open(RuleMode rules, CellCoord stand)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return null; }
        var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, default, sector: Town);
        world.UseRules(rules);
        world.StartAi();
        world.Frames(10);
        Assert.IsTrue(world.Actions.Place(stand), "the hero's cell");
        world.Frames(2);
        return world;
    }

    // The window is the eighth and last step of the first stored path when the hero starts seven tiles before it, and the seventh one tile nearer.
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Original, 7, false)]
    [DataRow(RuleMode.Original, 6, true)]
    [DataRow(RuleMode.Steamwoven, 7, true)]
    public void A_walk_whose_stored_path_ends_with_the_window_stops_behind_it_under_Original(RuleMode rules, int before, bool arrives)
    {
        using var world = Open(rules, new(Outer.X, Outer.Y - before));
        if (world is null) return;
        var goal = new CellCoord(Inner.X, Inner.Y + 1);
        world.WalkTo(goal, 600);
        world.Frames(100);
        Assert.AreEqual(arrives ? goal : Inner, world.HeroCell);
    }

    [TestMethod, TestCategory("RealData")]
    [DataRow(1, false)]
    [DataRow(10, true)]
    public void A_paralysis_in_the_middle_of_the_jump_leaves_the_hero_on_the_tile_it_is_on(int frames, bool over)
    {
        using var world = Open(RuleMode.Steamwoven, Outer);
        if (world is null) return;
        Grid(world).BodyTiming = () => GaitTiming.HumanFixed; // the kit's hero has no clips of its own
        world.Actions.Requests.Apply(new WalkRequest(world.Chart.ToChart(new(Inner.X, Inner.Y + 1)), false));
        for (var i = 0; i < 100 && !Grid(world).Jumping; i++) world.Frames(1);
        Assert.IsTrue(Grid(world).Jumping, "the jump began");
        world.Frames(frames);
        Assert.IsTrue(Grid(world).Jumping, "and is under way");
        world.Session.WriteObjectFlag(world.Session.Version, SessionSpellCaster.Hero, SessionObjectFlagField.Critter, SessionSpellCaster.ParalysedCritterFlag, true);
        world.Frames(2);
        Assert.AreEqual((over ? Inner : Outer, false, MovementPhase.Settled), (world.HeroCell, Grid(world).Jumping, Grid(world).State.Phase));
        Assert.IsNull(world.Session.QueryGoals().MainRunOf(AiSchedulerRules.Pc), "the walk is over");
        world.Frames(100);
        Assert.AreEqual(over ? Inner : Outer, world.HeroCell);
    }
}
