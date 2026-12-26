using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Reaction;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-AI-5401 (ledger VH7, the rotate starter 0x433440): an NPC turns to its attacker, to a concealed hero its scan perceived and to its listener only when it can act, is the round's current participant in a round and has no
/// main run. Invented sectors and NPCs (the rebind tests' fixture), no original data.
/// </summary>
[TestClass]
public sealed class AreaAiNpcTurnTests
{
    private static readonly string Pc = AiSchedulerRules.Pc;

    private sealed class Ports : IGoalStartPorts
    {
        public bool GatePasses(GoalStartRequest request) => true;
        public bool Loading => false;
        public bool IsDestroyed(string owner) => false;
    }

    // A stands at (62, 10), the hero at (58, 12), B at (63, 10): A and B get a known facing away from the hero.
    private static (AreaAiHostRebindTests.Fixture F, AreaAiHost Host) Open(CellCoord? hero = null)
    {
        var f = AreaAiHostRebindTests.Open();
        var b = new AreaAiNpc(f.B, f.RowB, new CellCoord(63, 10));
        var scene = f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f), b]);
        var host = f.Build(hero is { } cell ? scene with { HeroCell = () => cell, LineOfFire = () => new AreaAiHostSneakTests.OpenMap(), Shared = scene.Shared with { Parameters = AreaAiFollowerTests.CalmTable() } } : scene);
        foreach (var npc in new[] { AreaAiHostRebindTests.NpcA(f), b }) host.Movers.Face(npc.Entity, npc.Row.Key, npc.Origin, new(npc.Origin.X, npc.Origin.Y - 5));
        return (f, host);
    }

    private const NeighborDirection Away = NeighborDirection.YMinus;

    private static NeighborDirection Facing(AreaAiHost host, string npc) => host.Movers.FacingOf(npc, NeighborDirection.XPlus);

    private static NeighborDirection Toward(AreaAiHost host, string npc, string target) => AreaCombatHost.Facing(host.Tile(npc)!.Value, host.Tile(target)!.Value)!.Value;

    private static GoalHandle Own(AreaAiHost host, string owner, GoalType goal)
    {
        var started = host.Session.StartGoal(new(owner, GoalStarters.NoInterrupt, new GoalFrame(goal)), new Ports());
        Assert.IsTrue(started.Started, $"{goal}: {started.Failure} {started.Outcome}");
        return started.Handle!.Value;
    }

    private static void BeginRound(AreaAiHostRebindTests.Fixture f, string first)
    {
        var world = new AreaCombatWorld(1, () =>
            [new(SessionCombatant.Hero, new CellCoord(58, 12), 0, null), new(SessionCombatant.Critter(f.A), new CellCoord(62, 10), 0, null), new(SessionCombatant.Critter(f.B), new CellCoord(63, 10), 0, null)],
            _ => new SessionCombatantFacts { Speed = 7, Life = new LifeFacts() });
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.StartCombatRound(f.Session.Version, world).Disposition);
        if (first == f.B) Assert.AreEqual(GameSessionDisposition.Changed, f.Session.EndCombatTurn(f.Session.Version, SessionCombatant.Critter(f.A), world).Disposition);
        Assert.AreEqual(SessionCombatant.Critter(first), f.Session.QueryCombatRound()!.Actor);
    }

    [TestMethod]
    public void An_idle_victim_outside_a_round_turns_to_its_attacker()
    {
        var (f, host) = Open();
        using var _ = f;
        host.AttackEvent(Pc, f.A);
        Assert.AreEqual(Toward(host, f.A, Pc), Facing(host, f.A));
        Assert.AreNotEqual(Away, Facing(host, f.A));
    }

    [TestMethod]
    [DataRow(true, DisplayName = "attack event")]
    [DataRow(false, DisplayName = "speech display")]
    public void In_a_round_only_the_current_participant_turns(bool attacked)
    {
        var (f, host) = Open();
        using var _ = f;
        BeginRound(f, first: f.B);
        if (attacked) host.AttackEvent(f.B, f.A); else Assert.IsFalse(host.FaceListener(f.A, Pc));
        Assert.AreEqual(Away, Facing(host, f.A), "it keeps its facing in another participant's subturn");
        if (attacked) host.AttackEvent(Pc, f.B); else Assert.IsTrue(host.FaceListener(f.B, Pc));
        Assert.AreEqual(Toward(host, f.B, Pc), Facing(host, f.B), "the current participant turns");
    }

    [TestMethod]
    [DataRow(GoalType.Attack, true, DisplayName = "an attack, attack event")]
    [DataRow(GoalType.Fidget, true, DisplayName = "a held fidget, attack event")]
    [DataRow(GoalType.Attack, false, DisplayName = "an attack, speech display")]
    [DataRow(GoalType.Fidget, false, DisplayName = "a held fidget, speech display")]
    public void An_npc_with_a_main_run_does_not_turn(GoalType goal, bool attacked)
    {
        var (f, host) = Open();
        using var _ = f;
        Own(host, f.A, goal);
        if (attacked) host.AttackEvent(Pc, f.A); else Assert.IsFalse(host.FaceListener(f.A, Pc));
        Assert.AreEqual(Away, Facing(host, f.A));
    }

    [TestMethod]
    public void An_npc_that_still_slides_through_its_last_step_keeps_the_step_and_its_facing()
    {
        var (f, host) = Open();
        using var _ = f;
        host.Movers.Step(f.A, f.RowA.Key, new(62, 10), new(62, 9), host.NowMs, 500);
        host.AttackEvent(Pc, f.A);
        Assert.AreEqual(Away, Facing(host, f.A));
        Assert.IsTrue(host.Movers.Of(f.A)!.Stepping(host.NowMs), "the step is not cut");
    }

    [TestMethod]
    public void An_overlay_run_does_not_hold_the_turn()
    {
        var (f, host) = Open();
        using var _ = f;
        Own(host, f.A, GoalType.EyeCandy);
        host.AttackEvent(Pc, f.A);
        Assert.AreEqual(Toward(host, f.A, Pc), Facing(host, f.A));
    }

    [TestMethod]
    public void An_unconscious_npc_does_not_turn()
    {
        var (f, host) = Open();
        using var _ = f;
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ApplyDamage(f.Session.Version, f.Combat.Critter(f.A)!.Target, new LifeDamage { Fatigue = 5000 }).Disposition);
        host.Session.InterruptGoals(f.A, GoalInterruptRules.MaxLevel);
        Assert.IsNull(host.RunOf(f.A), "setup: only the unconsciousness holds it");
        host.AttackEvent(Pc, f.A);
        Assert.AreEqual(Away, Facing(host, f.A));
        Assert.IsFalse(host.FaceListener(f.A, Pc));
    }

    [TestMethod]
    [DataRow(false, DisplayName = "idle")]
    [DataRow(true, DisplayName = "a held fidget")]
    public void A_scanner_turns_to_a_concealed_hero_it_perceived_when_nothing_holds_it(bool fidget)
    {
        // Beside its line of sight: seen although concealed (it does not prowl well), not faced.
        var (f, host) = Open(hero: new CellCoord(61, 9));
        using var _ = f;
        // The fixture's NPC is hostile by its reaction: one that likes the hero picks no target.
        var liked = f.Session.SetReaction(f.Session.Version, f.A, new ReactionNpcFacts(0, CharacterRace.Human, false, false), f.Session.QueryHeroReactionFacts()!, 100);
        Assert.AreEqual(GameSessionDisposition.Changed, liked.Disposition);
        f.Session.ToggleHeroConcealment(f.Session.Version);
        var scan = HostilityRules.FindTarget(host, f.A, f.Session.Rules.Combat);
        Assert.AreEqual((null, Pc), (scan.Target, scan.TurnToward), $"setup: perceived and no target: {scan}");
        if (fidget) Own(host, f.A, GoalType.Fidget);
        host.UpdateDanger(f.A);
        Assert.AreEqual(fidget ? Away : Toward(host, f.A, Pc), Facing(host, f.A));
    }
}
