using System.Diagnostics;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in (<c>DAT_ROOT</c>, the game folder): a turn-based fight in Shrouded Hills begun by a townsman in sight who goes over to attack the hero (<see cref="CombatAnomalyProfile.TurnBasedFightWaitsForBlow"/>), the hero on a click
/// walk; and what the look for foes costs with every townsman a foe. Counts only.
/// </summary>
[TestClass]
public sealed class QuestScenarioFoeBeginsRealDataTests
{
    private const string Map = "Arcanum1-024-fixed";
    private static readonly CellCoord Start = new(90226, 84176); // Shrouded Hills

    private static string? Root() => Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root ? root : null;

    private static QuestWorld Open(string root, RuleMode mode)
    {
        var world = QuestWorld.Open(root, Map, Start);
        world.StartRound();
        world.StartKnockdown();
        world.StartAi();
        world.UseRules(mode);
        world.Frames(5);
        world.RoundHost!.ToggleTurnBased();
        Assert.IsTrue(world.TurnBasedSetting, world.TurnBasedNotice);
        return world;
    }

    private static bool Attacks(QuestWorld world, string npc)
    {
        var request = new SessionDangerRequest
        {
            Entity = npc, State = DangerState.CombatFocus, Target = SessionCombatant.Hero,
            Reaction = new(new(50, Arcanum.Simulation.Character.CharacterRace.Human, false, false), new(Arcanum.Simulation.Character.CharacterRace.Human, 0, 0, [], [], [], false), 0),
        };
        world.Session.SetDangerState(world.Session.Version, request);
        return world.Session.QueryDanger(npc).State == DangerState.CombatFocus;
    }

    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void A_townsman_in_sight_who_goes_over_begins_the_fight_during_the_heros_walk(RuleMode mode)
    {
        if (Root() is not { } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = Open(root, mode);
        var ai = world.Ai;
        var foe = ai.Scene.Npcs.Select(n => n.Entity).FirstOrDefault(npc => ai.Active(npc) && ai.Tile(npc) is { } at
            && Enumerable.Range(0, 8).Any(d => world.Actions.Place(Enumerable.Range(0, 4).Aggregate(at, (cell, _) => RoutePlanner.Neighbor(cell, (NeighborDirection)d)))) && ai.SeeToward(AiSchedulerRules.Pc, npc).Excess == 0)
            ?? throw new AssertFailedException("no townsman the hero sees from four cells");
        world.Frames(2);
        var from = world.HeroCell;
        world.PressCell(RoutePlanner.Neighbor(RoutePlanner.Neighbor(from, NeighborDirection.YPlus), NeighborDirection.YPlus));
        world.Frames(1);
        Assert.IsTrue(Attacks(world, foe), "setup: it means to attack");
        var stood = ai.Tile(foe);
        world.Frames(20);
        if (mode == RuleMode.Original) { Assert.IsNull(world.Session.QueryCombatRound(), "no blow yet"); return; }
        var round = world.Session.QueryCombatRound();
        Assert.IsNotNull(round, ai.TraceOf(foe)?.Perform);
        Assert.AreEqual(SessionCombatant.Critter(foe), world.RoundEvents.Concat(ai.DrainRoundEvents()).FirstOrDefault(e => e.Kind == SessionCombatEventKind.SubturnEnded).Combatant ?? round.Actor, "it is the first actor");
        Assert.IsTrue(round.Participants.Contains(SessionCombatant.Hero));
        Assert.AreEqual(0, ai.OffTurnSteps);
        Console.WriteLine($"foe begins: participants {round.Participants.Count}, stood {stood}, now {ai.Tile(foe)}, hero {from} -> {world.HeroCell}");
    }

    [TestMethod, TestCategory("RealData")]
    public void The_look_for_foes_is_cheap_with_every_townsman_a_foe()
    {
        if (Root() is not { } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = Open(root, RuleMode.Steamwoven);
        var ai = world.Ai;
        // Those the hero sees now would begin the fight: they are left out.
        var foes = ai.Scene.Npcs.Select(n => n.Entity).Where(npc => ai.SeeToward(AiSchedulerRules.Pc, npc).Excess > 0 && Attacks(world, npc)).Count();
        double Time(RuleMode mode)
        {
            world.UseRules(mode);
            var now = ai.NowMs;
            for (var i = 0; i < 100; i++) ai.Frame(now += 6);
            var watch = Stopwatch.StartNew();
            for (var i = 0; i < 2000; i++) ai.Frame(now += 6);
            return watch.Elapsed.TotalMilliseconds / 2000;
        }
        var (without, with) = (Time(RuleMode.Original), Time(RuleMode.Steamwoven));
        Assert.IsNull(world.Session.QueryCombatRound(), "nobody sees them");
        Console.WriteLine($"look for foes: {foes} foes of {ai.Scene.Npcs.Count} NPCs, host frame {without:F4} ms without, {with:F4} ms with");
        Assert.IsTrue(foes > 0);
    }
}
