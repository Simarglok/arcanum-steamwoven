using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-COMBAT-5628 (<c>DAT_ROOT</c>, the game folder; 0x42E9B0 with 0x4B8040, GT230): the walks of NPCs and a follower in a round over the real map, plain Turn Based: who covers its tiles at once without the option, a save in
/// the middle of the round, and combat mode left while an NPC has the turn. Counts only.
/// </summary>
[TestClass]
public sealed class QuestScenarioNpcFastWalkRealDataTests
{
    private const string Map = "Arcanum1-024-fixed";
    private static readonly CellCoord Start = new(90226, 84176); // Shrouded Hills

    private static string? Root() => Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root ? root : null;

    private static bool Outside(QuestWorld world) => world.Session.QueryCombatRound() is null;

    // Frames until the round passed that many turns; the hero passes its own at once. Per NPC that moved at once: the bottom goal of its walk.
    private static Dictionary<string, GoalType> Play(QuestWorld world, AreaHeroCombatHost combat, int turns)
    {
        var jumped = new Dictionary<string, GoalType>(StringComparer.Ordinal);
        var goals = new Dictionary<string, GoalType>(StringComparer.Ordinal);
        var until = world.Session.QueryCombatRound()!.Turn + turns;
        for (var frame = 0; frame < 6000; frame++)
        {
            if (world.Session.QueryCombatRound() is not { } round) Assert.Fail($"the round ended at frame {frame}");
            else
            {
                if (round.Turn >= until) return jumped;
                if (round.Actor.IsHero) { if (combat.HeroIdle) combat.EndSubturn(); }
                else if (world.Ai.RunOf(round.Actor.Entity!) is { } run) goals[round.Actor.Entity!] = run.Bottom.Goal;
                var places = world.Ai.FastMoves;
                world.Frames(1);
                if (world.Ai.FastMoves > places && round.Actor.Entity is { } npc && goals.TryGetValue(npc, out var goal)) jumped[npc] = goal;
            }
        }
        Assert.Fail($"{turns} rounds: {world.Session.QueryCombatRound()} {world.Ai.TraceOf(world.Session.QueryCombatRound()?.Actor.Entity ?? "")?.Step}");
        return jumped;
    }

    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void Without_the_option_the_bystanders_of_a_round_cover_their_tiles_at_once(RuleMode mode)
    {
        if (Root() is not { } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, Map, Start);
        var combat = world.StartRound();
        world.StartKnockdown();
        world.StartAi();
        world.UseRules(mode);
        world.Frames(5);
        combat.ToggleTurnBased();
        combat.ToggleCombatMode();
        Assert.IsFalse(Outside(world), world.CombatModeNotice);
        var participants = world.Session.QueryCombatRound()!.Participants.Count;
        var jumped = Play(world, combat, 6);
        Console.WriteLine($"ARC-COMBAT-5628 {mode}: participants {participants}, moved at once {jumped.Count}: {string.Join(", ", jumped.Values.GroupBy(g => g).Select(g => $"{g.Key} {g.Count()}"))}; relocations {world.Ai.FastMoves}");
        Assert.IsTrue(jumped.Count > 0, "a wanderer or a waypoint walker of the town moved");
        Assert.IsTrue(jumped.Keys.All(npc => !world.Session.QueryCombatMode(SessionCombatant.Critter(npc))), "each is outside combat mode");
        Assert.AreEqual(0, world.Ai.OffTurnSteps);

        // An interrupted round: a save in it loads, and leaving combat mode ends it with everybody where it stands.
        var directory = Directory.CreateTempSubdirectory("arc5628");
        try
        {
            var places = jumped.Keys.ToDictionary(npc => npc, npc => world.CellOf(npc));
            world.NpcsAct = false;
            var slot = world.QuickSave(directory.FullName);
            world.Load(slot);
            world.StartAi();
            foreach (var (npc, place) in places) Assert.AreEqual(place, world.CellOf(npc), npc);
            world.NpcsAct = true;
            Assert.IsNotNull(world.Session.QueryCombatRound());
            world.Frames(3);
            combat.ToggleCombatMode();
            world.Frames(5);
        }
        finally { directory.Delete(recursive: true); }
    }

    // A follower out of danger runs to its leader (goal 24, then 56) and stops short of it: it neither passes the hero nor takes its tile.
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven, false)]
    [DataRow(RuleMode.Original, false)]
    [DataRow(RuleMode.Original, true)]
    public void A_follower_left_behind_reaches_the_hero_at_once(RuleMode mode, bool option)
    {
        if (Root() is not { } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, Map, Start);
        var combat = world.StartRound();
        world.StartKnockdown();
        var follower = world.JoinLedNpc("") ?? throw new AssertFailedException("no NPC to lead");
        world.StartAi();
        world.UseRules(mode);
        world.Actions.FastTurnBased = option;
        var beside = world.CellOf(follower)!.Value;
        Assert.IsTrue(Enumerable.Range(0, 8).Any(d => world.Actions.Place(RoutePlanner.Neighbor(beside, (NeighborDirection)d))), "the hero beside the follower");
        world.Frames(5);
        beside = world.CellOf(follower)!.Value;
        combat.ToggleTurnBased();
        combat.ToggleCombatMode();
        for (var i = 0; i < 400 && world.Session.QueryCombatRound() is { Actor.IsHero: false }; i++) world.Frames(1);
        // With the hero on a tile of the room the follower can enter, a segment ends beside him under Original and at the follower's range under Steamwoven (ledger R6276-1).
        AiPath? Near(int range) => world.Ai.PlanPath(follower, new AiPathRequest(AiPathKind.Near, AiSchedulerRules.Pc, null, range, false, true));
        var segments = 0;
        foreach (var tile in from x in Enumerable.Range(-5, 11) from y in Enumerable.Range(-5, 11) let c = new CellCoord(beside.X + x, beside.Y + y) where AiExecutorRules.Distance(c, beside) is 4 or 5 select c)
        {
            if (!world.Actions.Place(tile) || Near(0) is null) continue;
            segments++;
            Assert.AreEqual(mode == RuleMode.Original ? 1 : 2, AiExecutorRules.Distance(Near(2)!.Steps[^1], tile), $"{tile}");
        }
        Assert.IsTrue(segments > 10, $"{segments} tiles");
        // A tile five to nine steps from the follower that it has a way to.
        var away = (from x in Enumerable.Range(-9, 19) from y in Enumerable.Range(-9, 19) let c = new CellCoord(beside.X + x, beside.Y + y) where AiExecutorRules.Distance(c, beside) >= 6 select c)
            .First(c => world.Actions.Place(c) && world.Ai.PlanPath(follower, new AiPathRequest(AiPathKind.Near, AiSchedulerRules.Pc, null, 2, false, true)) is { Steps.Length: >= 3 and <= 12 });
        world.Frames(1);
        var before = world.Ai.FastMoves;
        var jumped = Play(world, combat, 2);
        var distance = AiExecutorRules.Distance(world.CellOf(follower)!.Value, world.HeroCell);
        Console.WriteLine($"ARC-COMBAT-5628 follower {mode} option={option}: hero {away}, distance now {distance}, goal {(jumped.TryGetValue(follower, out var goal) ? goal : null)}, relocations {world.Ai.FastMoves - before}, participant {world.Session.QueryCombatRound()!.Participants.Contains(SessionCombatant.Critter(follower))}, perform {world.Ai.TraceOf(follower)?.Perform}, step {world.Ai.TraceOf(follower)?.Step}, danger {world.Session.QueryDanger(follower).State}, leader {world.Ai.Leader(follower)}, run by the host {world.Ai.RunCompanions.Contains(follower)}, at {world.Ai.Tile(follower)}");
        Assert.IsTrue(jumped.ContainsKey(follower), world.Ai.TraceOf(follower)?.Step);
        Assert.IsTrue(distance is >= 1 and <= 4, $"{distance}");
        Assert.AreEqual(0, world.Ai.OffTurnSteps);
    }
}
