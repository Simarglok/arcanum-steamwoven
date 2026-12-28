using Arcanum.Data.Area;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Data.Traversal;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-MAGIC-5586 scenario (<c>DAT_ROOT</c>, the game folder; ledger TB2, TB3, TB13): a turn-based fight in the wilderness with a hostile creature of the module's own encounter tables that the session created beside
/// the hero. The hero only ends its turns and attacks nobody, so nothing but the round's scan can give the creature its subturn.
/// </summary>
[TestClass]
public sealed class QuestScenarioCreatedRoundRealDataTests
{
    private const string Map = QuestScenarioWindowWalkRealDataTests.Map;
    private static readonly AreaSectorCoordinate Wild = new(1384, 239);

    [TestMethod, TestCategory("RealData")]
    public void A_hostile_encounter_creature_the_hero_never_attacked_takes_its_turns_and_strikes()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, Map, default, sector: Wild);
        var combat = world.StartRound();
        world.StartKnockdown();
        world.StartAi();
        world.Frames(2);
        var (session, hero) = (world.Session, world.HeroCell);
        var cell = new[] { new CellCoord(hero.X + 2, hero.Y), new(hero.X - 2, hero.Y), new(hero.X, hero.Y + 2), new(hero.X, hero.Y - 2) }
            .First(c => world.Steps.Terrain(new(c.X, c.Y))?.Disposition == CardinalTraversalDisposition.Open);
        string? creature = null;
        foreach (var prototype in world.WorldData.Encounters.Tables.SelectMany(rows => rows).SelectMany(row => row.Groups).Select(group => group.Prototype).Distinct())
        {
            if (session.CreateObject(session.Version, SessionCreatedKind.Critter, prototype, new(world.MapNumber), cell).Object is not { } made) continue;
            world.SyncCreatedCritters();
            if (world.Ai.HostileToHero(made.Entity)) { creature = made.Entity; break; }
            session.DestroyCreatedObject(session.Version, made.Entity);
        }
        Assert.IsNotNull(creature, "a creature of the encounter tables that attacks the hero on sight");

        combat.ToggleTurnBased();
        combat.ToggleCombatMode();
        Assert.IsNotNull(session.QueryCombatRound(), $"the round began: {world.TurnBasedNotice} {world.CombatModeNotice}");
        for (var frame = 0; frame < 4000 && session.QueryCombatRound() is { Turn: < 8 } && world.Ai.TraceOf(creature)?.Hit is null; frame++)
        {
            session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
            if (session.QueryCombatRound() is { Actor.IsHero: true } && combat.HeroIdle) combat.EndSubturn();
            world.Frames(1);
        }
        var round = session.QueryCombatRound();
        var subturns = world.RoundEvents.Count(e => e.Kind == SessionCombatEventKind.SubturnStarted && e.Combatant?.Entity == creature);
        Console.WriteLine($"creature={creature} round={round?.Turn} participants={round?.Participants.Count} subturns={subturns} hit={world.Ai.TraceOf(creature)?.Hit} cell={world.Ai.Tile(creature)}");
        Assert.IsTrue(subturns > 0, "the creature got a subturn");
        Assert.IsNotNull(world.Ai.TraceOf(creature)?.Hit, "and struck the hero");
        Assert.AreEqual(1, round!.Participants.Count(p => p.Entity == creature));
        // Issue 6443: the drop map has it on the tile it walked to and no more on the one it was made on.
        var stands = world.Ai.Tile(creature)!.Value;
        Assert.AreNotEqual(cell, stands, "it walked to the hero");
        Assert.IsTrue(world.DropMap().HasCritter(stands), "on its present tile");
        Assert.IsFalse(world.DropMap().HasCritter(cell), "not on its creation tile");
    }
}
