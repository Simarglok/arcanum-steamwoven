using Arcanum.Data.Traversal;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-AI-5879 scenario (<c>DAT_ROOT</c>, the game folder): how far behind the hero his companions fall on a long way by their own follow walk, in tiles and game time (frames of 50 ms). The hero goes the first
/// 96 cells of the window walk's route from the Crash Site and back, twice, clicking on ahead as a player does, so he turns back three times; the companions are Virgil and, in one case, a second one on the same path.
/// The follow walk is measured in peace: the beasts of the Crash Site are dead before the hero goes, and the talk Virgil opens as he joins stays open, for the next one he opens would stop his walk on the way (ARC-WORLD-045). A beast's blow on the
/// hero ends that talk (GT140), and a companion then fights instead of following, until the foe is more than 20 tiles from the hero or from him (S11). That is its own case here, with the NPCs' AI going on as in the game: the companions come
/// back to the hero, by their own walk or, more than 30 tiles behind, by the follow's jump.
/// </summary>
[TestClass]
public sealed class QuestScenarioCompanionWalkRealDataTests
{
    private const int Virgil = 1324, Stride = 12, Cells = 96, ClickAhead = 4, StallFrames = 600;

    // The last number is the largest distance allowed to Virgil: a step more than was measured. The second companion's Speed is 4, so its run is slower than the hero's and it falls back until it is stood beside him.
    [TestMethod, TestCategory("RealData")]
    [DataRow(MovementGait.Run, false, false, 16), DataRow(MovementGait.Walk, false, false, 7), DataRow(MovementGait.Run, true, false, 15), DataRow(MovementGait.Run, false, true, 11)]
    public void Companions_are_not_left_behind_on_a_long_way_in_Original(MovementGait gait, bool spreadOut, bool two, int largest) => Walk(RuleMode.Original, gait, spreadOut, two, largest);

    [TestMethod, TestCategory("RealData")]
    [DataRow(MovementGait.Run, false, false, 8), DataRow(MovementGait.Walk, false, false, 7), DataRow(MovementGait.Run, true, false, 12), DataRow(MovementGait.Run, false, true, 7)]
    public void Companions_are_not_left_behind_on_a_long_way_in_Steamwoven(MovementGait gait, bool spreadOut, bool two, int largest) => Walk(RuleMode.Steamwoven, gait, spreadOut, two, largest);

    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Original), DataRow(RuleMode.Steamwoven)]
    public void Companions_that_fight_on_the_way_come_back_to_the_hero(RuleMode mode) => Walk(mode, MovementGait.Run, false, true, null);

    // allowed null: the beasts live and the NPCs act, so the companions fight on the way; no distance is asked for then.
    private static void Walk(RuleMode mode, MovementGait gait, bool spreadOut, bool two, int? allowed)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var from = QuestScenarioWindowWalkRealDataTests.Start;
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, new(checked((int)from.X), checked((int)from.Y)));
        world.UseRules(mode);
        var virgil = world.JoinSpeaker(Virgil);
        if (two) Assert.IsNotNull(world.JoinLedNpc(virgil), "a second companion");
        world.StartAi();
        world.Actions.UseGait(gait);
        if (allowed is not null)
        {
            world.NpcsAct = false;
            world.Group()!.HeldByAi = _ => false;
            KillTheBeasts(world);
        }
        if (spreadOut) Assert.AreEqual(GameSessionDisposition.Changed, world.Session.SetSpreadOut(world.Session.Version, virgil, true).Disposition);
        for (var wait = 0; wait < StallFrames && Farthest(world) > FollowDistanceRules.SpreadOutStartDistance; wait++) world.Frames(1);

        var route = AreaMapWalk.Plan(world.Launch, from, QuestScenarioWindowWalkRealDataTests.SampleGoal, CancellationToken.None);
        Assert.AreEqual(AreaWindowRouteStatus.Found, route.Status);
        var there = route.Cells.Take(Cells + 1).Where((_, i) => i % Stride == 0).Select(c => new CellCoord(checked((int)c.X), checked((int)c.Y))).ToArray();
        CellCoord[] back = [.. there.Reverse().Skip(1)];
        Measure(world, [.. there.Skip(1), .. back, .. there.Skip(1), .. back], $"{mode} {gait}{(spreadOut ? " spread out" : "")}{(two ? " two" : "")}", allowed);
    }

    // Every free NPC of the map that is no dialog speaker: none is left to strike the hero.
    private static void KillTheBeasts(QuestWorld world)
    {
        var speakers = AreaConversationHost.FindSpeakers(world.Area.Snapshot).Select(s => AreaConversationState.EntityId(s.Row)).ToHashSet(StringComparer.Ordinal);
        foreach (var beast in world.Session.QueryMapInventory(new(world.MapNumber))!.Holders
            .Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && !speakers.Contains(h.Entity) && world.Session.QueryCompanion(h.Entity).Standing == CompanionStanding.Free).Select(h => h.Entity).ToArray())
            if (world.Combat.Build(world.Session, world.MapNumber, beast).Combat?.Target is { } life) world.Session.Kill(world.Session.Version, life);
    }

    private static CellCoord At(QuestWorld world, AreaCompanion companion)
    {
        var cell = world.Chart.ToWorld(companion.Grid.State.CommittedCell);
        return new(checked((int)cell.X), checked((int)cell.Y));
    }

    private static long Farthest(QuestWorld world) => world.Group()!.Companions.Max(c => FollowDistanceRules.Distance(At(world, c), world.HeroCell));

    private static void Measure(QuestWorld world, IReadOnlyList<CellCoord> way, string label, int? allowed)
    {
        var sum = 0L; var each = world.Group()!.Companions.ToDictionary(c => c.Entity, _ => 0L); int frames = 0, stands = 0, gaitChanges = 0, fought = 0;
        var last = world.Group()!.Companions.ToDictionary(c => c.Entity, _ => (Moving: false, Gait: FollowAction.Hold));
        void Frame()
        {
            world.Frames(1); frames++;
            // The fires of the crash burn a companion that stands in them; a dead one follows nobody.
            foreach (var companion in world.Group()!.Companions)
                world.Session.Heal(world.Session.Version, world.Combat.Build(world.Session, world.MapNumber, companion.Entity).Combat!.Target, new LifeHeal { Full = true });
            sum += Farthest(world);
            if (world.Group()!.Companions.Any(c => world.Session.QueryDanger(c.Entity).State != DangerState.None)) fought++;
            foreach (var companion in world.Group()!.Companions)
            {
                each[companion.Entity] = Math.Max(each[companion.Entity], FollowDistanceRules.Distance(At(world, companion), world.HeroCell));
                var moving = companion.Grid.State.Phase != MovementPhase.Settled;
                var gait = moving ? companion.LastUpdate.Action : FollowAction.Hold;
                if (last[companion.Entity].Moving && !moving) stands++;
                if (last[companion.Entity].Moving && moving && gait != last[companion.Entity].Gait) gaitChanges++;
                last[companion.Entity] = (moving, gait);
            }
        }
        void Click(CellCoord tile)
        {
            var asked = world.Actions.Requests.Apply(new WalkRequest(world.Chart.ToChart(new(tile.X, tile.Y)), false));
            Assert.IsTrue(asked.Outcome is HeroRequestOutcome.Done or HeroRequestOutcome.Unchanged, $"{asked.Outcome} at {world.HeroCell} to {tile}");
        }
        foreach (var next in way)
        {
            Click(next);
            // A companion on the clicked tile refuses the click, and in Original one on the way may end the walk (LR5): the player clicks again after a second, then farther on.
            for (var (limit, clicks) = (frames + StallFrames, 0); FollowDistanceRules.Distance(world.HeroCell, next) > ClickAhead; Frame())
            {
                Assert.IsTrue(frames < limit, $"the hero stands at {world.HeroCell} on the way to {next}");
                if (world.Actions.Runs.WalkRun is not null) continue;
                if (++clicks > 3) break;
                for (var wait = 0; wait < 20; wait++) Frame();
                Click(next);
            }
        }
        while (world.Actions.Runs.WalkRun is not null) Frame();
        var hero = frames;
        while (frames < hero + StallFrames && (last.Values.Any(l => l.Moving) || Farthest(world) > FollowDistanceRules.SpreadOutStartDistance)) Frame();
        var virgil = world.Group()!.Companions.Single(c => world.ScriptOf(c.Entity) == Virgil.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Console.WriteLine(FormattableString.Invariant($"ARC-AI-5879 {label}: hero {hero * 0.05:F1} s, companions there {(frames - hero) * 0.05:F2} s later, largest distance {string.Join(" and ", each.Values)}, mean {(double)sum / frames:F2}, stops {stands}, gait changes {gaitChanges}, {fought * 0.05:F1} s in a fight"));
        Assert.IsTrue(frames < hero + StallFrames, $"left behind, {Farthest(world)} tiles away");
        if (allowed is null) { Assert.IsTrue(fought > 0, "nobody fought on the way: the case shows nothing"); return; }
        Assert.AreEqual(0, fought, "frames with a fighting companion: not the follow walk alone");
        Assert.IsTrue(each[virgil.Entity] <= allowed, $"{each[virgil.Entity]} tiles behind, more than {allowed}");
        Assert.AreEqual(0, virgil.Jumps, "Virgil was never so far that he had to be stood beside the hero");
    }
}
