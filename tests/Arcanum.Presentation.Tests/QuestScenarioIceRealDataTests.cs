using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>Opt-in: the hero and a follower walk over the installed ice beside Hardin's Pass.</summary>
[TestClass]
public sealed class QuestScenarioIceRealDataTests
{
    private const string Map = QuestScenarioWindowWalkRealDataTests.Map;
    // Beside Hardin's Pass, and The Cold Place, where the nearest creature that can follow is clumsy enough to slip.
    private static readonly CellCoord Pass = new(82526, 45624), ColdPlace = new(103067, 90337);

    private static QuestWorld? Open(RuleMode mode, CellCoord ice)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return null; }
        var world = QuestWorld.Open(root, Map, ice, premade: "human-male");
        world.UseRules(mode);
        return world;
    }

    // Two icy tiles six apart with only ice between them.
    private static (CellCoord A, CellCoord B) Lane(QuestWorld world, CellCoord ice)
    {
        foreach (var y in Enumerable.Range(ice.Y - 30, 60))
            foreach (var x in Enumerable.Range(ice.X - 30, 60))
                if (Enumerable.Range(0, 7).All(i => world.Icy(new(x + i, y))) && world.Actions.Place(new(x + 6, y)) && world.Actions.Place(new(x, y))) return (new(x, y), new(x + 6, y));
        throw new AssertFailedException("no way over the ice");
    }

    private static int Dexterity(SessionCritterCombat build) => build.EffectiveStat(CharacterStat.Dexterity, LifeState.Unharmed);

    // The creatures of the field would kill the hero.
    private static void Clear(QuestWorld world, Func<SessionCritterCombat, bool> which)
    {
        foreach (var row in world.Area.Snapshot.Objects.Where(row => row.Type == 16))
            if (world.Combat.Build(world.Session, AreaUseScriptHost.EntityId(row)).Combat is { } build && which(build)) world.Session.Kill(world.Session.Version, build.Target);
    }

    private static HeroRequestOutcome Walk(QuestWorld world, CellCoord to, bool held = false) => world.Actions.Requests.Apply(new WalkRequest(world.Chart.ToChart(new(to.X, to.Y)), held)).Outcome;

    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Original), DataRow(RuleMode.Steamwoven)]
    public void The_hero_slips_on_the_ice_falls_gets_up_and_walks_again(RuleMode mode)
    {
        if (Open(mode, Pass) is not { } opened) return;
        using var world = opened;
        var hero = world.StartKnockdown();
        Clear(world, _ => true);
        world.StartAi();
        world.NpcsAct = false;
        world.Frames(5);
        var (a, b) = Lane(world, Pass);
        var (tiles, falls) = (0, 0);
        for (var way = 0; way < 24; way++)
        {
            var to = world.HeroCell == a ? b : a;
            Assert.AreEqual(HeroRequestOutcome.Done, Walk(world, to), $"way {way} at {world.HeroCell} to {to}");
            var at = world.HeroCell;
            for (var i = 0; i < 400 && world.HeroCell != to && world.Actions.Runs.DownRun is null; i++)
            {
                world.Frames(1);
                if (world.HeroCell != at) { tiles++; at = world.HeroCell; }
            }
            for (var i = 0; i < 20 && world.Actions.Runs.DownRun is null && world.Actions.Runs.WalkRun is not null; i++) world.Frames(1);
            if (world.Actions.Runs.DownRun is not { Bottom.Goal: GoalType.KnockDown }) continue;
            falls++;
            var fell = world.HeroCell;
            Assert.IsNull(world.Actions.Runs.WalkRun, "the walk is over");
            Assert.IsTrue(world.Icy(fell) && hero.LyingDown, $"{fell}");
            Walk(world, to, held: true);
            for (var i = 0; i < 400 && !(hero.StandsUp && world.Actions.Runs.DownRun is null && !hero.LyingDown); i++) world.Frames(1);
            Assert.IsTrue(hero.StandsUp && !hero.LyingDown, $"the hero stands again: {hero.Stage}");
            Assert.AreEqual(fell, world.HeroCell, "where he fell, whatever was pressed meanwhile");
        }
        Console.WriteLine($"{mode}: {a} to {b}, tiles {tiles}, falls {falls}");
        Assert.IsTrue(falls > 5 && tiles > falls, $"with Dexterity 8 three tiles of ten are a fall: {falls} of {tiles}");
    }

    [TestMethod, TestCategory("RealData")]
    public void A_follower_slips_on_its_own_walk_and_follows_again()
    {
        if (Open(RuleMode.Steamwoven, ColdPlace) is not { } opened) return;
        using var world = opened;
        world.StartKnockdown();
        var follower = world.JoinLedNpc("") ?? throw new AssertFailedException("nobody near the ice to lead");
        Assert.IsTrue(Dexterity(world.Combat.Build(world.Session, follower).Combat!) < 14, "the follower can slip");
        Clear(world, build => build.Target.Entity != follower);
        world.StartAi();
        world.NpcsAct = false;
        var (a, b) = Lane(world, ColdPlace);
        Assert.IsTrue(world.Actions.Place(b));
        bool Falls() => world.Session.QueryGoals().RunsOf(follower).Any(run => run.Bottom.Goal == GoalType.KnockDown);
        var (falls, moved) = (0, 0);
        for (var way = 0; way < 30; way++)
        {
            Assert.IsTrue(world.Group()!.JumpTo(follower, world.Chart.ToChart(new(a.X, a.Y))));
            var (at, fell) = (world.CellOf(follower), false);
            for (var i = 0; i < 120 || Falls(); i++)
            {
                Assert.IsTrue(i < 600, "the fall ends");
                world.Frames(1);
                if (Falls() && !fell) { falls++; Assert.IsTrue(world.Icy(world.CellOf(follower)!.Value)); }
                fell = Falls();
                if (world.CellOf(follower) == at) continue;
                Assert.IsFalse(fell, "one that lies does not move");
                moved++; at = world.CellOf(follower);
            }
        }
        Console.WriteLine($"{follower}: tiles {moved}, falls {falls}");
        Assert.IsTrue(falls > 3 && moved > falls, $"{falls} of {moved}");
    }

    private sealed class OpenGate : IGoalStartPorts
    {
        public bool GatePasses(GoalStartRequest request) => true;
        public bool Loading => false;
        public bool IsDestroyed(string owner) => false;
    }

    // The host's timer and the follower's grid do not end a step together: each tile asks once all the same, whoever walks it.
    [TestMethod, TestCategory("RealData")]
    public void A_follower_the_host_walks_is_asked_once_on_each_tile()
    {
        if (Open(RuleMode.Steamwoven, ColdPlace) is not { } opened) return;
        using var world = opened;
        world.StartKnockdown();
        var follower = world.JoinLedNpc("") ?? throw new AssertFailedException("nobody near the ice to lead");
        world.StartAi();
        world.NpcsAct = false;
        Clear(world, build => build.Target.Entity != follower);
        var (a, b) = Lane(world, ColdPlace);
        Assert.IsTrue(world.Actions.Place(b));
        List<CellCoord> asked = [], walked = [];
        bool Walks() => world.Session.QueryGoals().RunsOf(follower).Any(run => run.Bottom.Goal == GoalType.RunToTile);
        var (slips, hostWalks) = (0, 0);
        for (var way = 0; way < 16; way++)
        {
            Assert.IsTrue(world.Group()!.JumpTo(follower, world.Chart.ToChart(new(a.X, a.Y))));
            var ask = world.Group()!.StepSlips!;
            world.Group()!.StepSlips = (who, cell) => { asked.Add(cell); var slipped = ask(who, cell); if (slipped) slips++; return slipped; };
            asked.Clear(); walked.Clear();
            var (at, before) = (world.CellOf(follower)!.Value, slips);
            for (var i = 0; i < 160; i++)
            {
                // The host takes over after another number of frames each time, also in the middle of a step of the follower's own.
                if (i == way) Assert.AreEqual(slips == before, world.Session.StartGoal(new(follower, GoalStarters.Generic, new GoalFrame(GoalType.RunToTile, tile: b with { X = b.X - 1 })), new OpenGate()).Started, "only its fall refuses it");
                world.Frames(1);
                if (Walks()) hostWalks++;
                if (world.CellOf(follower) is { } now && now != at) { walked.Add(now); at = now; }
            }
            CollectionAssert.AreEqual(walked, asked, $"way {way}: walked {string.Join(" ", walked)}, asked {string.Join(" ", asked)}");
            if (slips > before) Assert.AreEqual(asked[^1], world.CellOf(follower), "it fell where it slipped");
            world.Group()!.StepSlips = ask;
        }
        Console.WriteLine($"{follower}: frames of the host's walk {hostWalks}, slips {slips}");
        Assert.IsTrue(hostWalks > 20 && slips > 2, $"{hostWalks}, {slips}");
    }
}
