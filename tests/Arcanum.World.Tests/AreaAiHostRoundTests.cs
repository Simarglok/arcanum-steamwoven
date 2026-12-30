using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-DEV-136 (MIG13 S5b, docs/architecture/goal-table.md §3.7, TL39, TL41): the round on the table. The round start's interrupts call nothing (TH10), a turn set's free of the last run
/// calls the animation callback for the new participant, the table's start gate refuses the gated starters for a critter that is not current, and the executor's duplicate tests read
/// every run of the NPC. Invented sectors and NPCs, no original data.
/// </summary>
[TestClass]
public sealed class AreaAiHostRoundTests
{
    private sealed class Ports : IGoalStartPorts
    {
        public bool GatePasses(GoalStartRequest request) => true;
        public bool Loading => false;
        public bool IsDestroyed(string owner) => false;
    }

    private static (AreaAiHostRebindTests.Fixture Fixture, AreaAiHost Host) Open()
    {
        var f = AreaAiHostRebindTests.Open();
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f), new AreaAiNpc(f.B, f.RowB, new CellCoord(130, 10))]));
        return (f, host);
    }

    // As Open, with A on its standpoint: a pass of it starts nothing.
    private static (AreaAiHostRebindTests.Fixture Fixture, AreaAiHost Host) OpenAtHome()
    {
        var f = AreaAiHostRebindTests.Open(standpointA: (62, 10));
        return (f, f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f), new AreaAiNpc(f.B, f.RowB, new CellCoord(130, 10))])));
    }

    private static GoalHandle Own(AreaAiHost host, string owner, GoalType goal, GoalStartPlan? plan = null)
    {
        var started = host.Session.StartGoal(new(owner, plan ?? GoalStarters.NoInterrupt, new GoalFrame(goal)), new Ports());
        Assert.IsTrue(started.Started, $"{goal}: {started.Failure} {started.Outcome}");
        return started.Handle!.Value;
    }

    private static bool Alive(AreaAiHost host, GoalHandle handle) => host.Session.QueryGoals().TryGet(handle, out var run) && !run.Done;

    // The hero and the two NPCs of the fixture in a round: the non-party critters act first in scan order, the hero last.
    private static AreaCombatWorld RoundWorld(AreaAiHostRebindTests.Fixture f) => new(1, () =>
        [new(SessionCombatant.Hero, new CellCoord(58, 12), 0, null), new(SessionCombatant.Critter(f.A), new CellCoord(62, 10), 0, null), new(SessionCombatant.Critter(f.B), new CellCoord(63, 10), 0, null)],
        entity => new SessionCombatantFacts { Speed = 7, Life = new LifeFacts() });

    private static AreaCombatWorld BeginRound(AreaAiHostRebindTests.Fixture f)
    {
        var world = RoundWorld(f);
        var begun = f.Session.StartCombatRound(f.Session.Version, world);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (begun.Disposition, begun.Failure));
        Assert.AreEqual(SessionCombatant.Critter(f.A), f.Session.QueryCombatRound()!.Actor);
        return world;
    }

    [TestMethod]
    public void A_rounds_start_calls_no_callback_and_a_turn_sets_free_of_the_last_run_calls_it_for_the_new_participant()
    {
        var (f, host) = Open();
        using var fixture = f;
        var startWalk = Own(host, f.A, GoalType.MoveToTile);
        var world = BeginRound(f);
        var callbacks = f.Session.AnimationCallbacks;

        host.ObserveRound();

        Assert.IsFalse(Alive(host, startWalk), "the round's start ended the walk");
        Assert.AreEqual(callbacks, f.Session.AnimationCallbacks, "the interrupts of a round's start come before the callback is registered and the round flag set (TH10)");
        Assert.IsNull(f.Session.QueryRealStep(SessionRealStep.TurnBasedStep));

        // A starts a walk in its subturn and the subturn ends from outside: B's turn set interrupts it, the free leaves no significant goal and calls the callback.
        var walk = Own(host, f.A, GoalType.MoveToTile);
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.EndCombatTurn(f.Session.Version, SessionCombatant.Critter(f.A), world).Disposition);
        Assert.AreEqual(SessionCombatant.Critter(f.B), f.Session.QueryCombatRound()!.Actor);

        host.ObserveRound();

        Assert.IsFalse(Alive(host, walk), "the turn set interrupted the previous critter's run");
        Assert.AreEqual(callbacks + 1, f.Session.AnimationCallbacks, "its free called the callback");
        Assert.IsNotNull(f.Session.QueryRealStep(SessionRealStep.TurnBasedStep), "the callback asked for the turn-based event");
        host.ObserveRound();
        Assert.AreEqual(callbacks + 1, f.Session.AnimationCallbacks, "once for the turn set");
    }

    [TestMethod]
    public void A_free_that_leaves_another_critters_significant_goal_calls_nothing()
    {
        var (f, host) = Open();
        using var fixture = f;
        var world = BeginRound(f);
        host.ObserveRound();
        var callbacks = f.Session.AnimationCallbacks;
        var walk = Own(host, f.A, GoalType.MoveToTile);
        var attack = Own(host, f.B, GoalType.Attack);

        Assert.IsTrue(host.Session.InterruptGoal(walk, GoalInterruptRules.MaxLevel).Succeeded);
        Assert.AreEqual(callbacks, f.Session.AnimationCallbacks, "B's attack still counts: the whole map's significant animations must end (TL39)");
        Assert.IsTrue(Alive(host, attack));
        Assert.IsTrue(host.Session.InterruptGoal(attack, GoalInterruptRules.MaxLevel).Succeeded);
        Assert.AreEqual(callbacks + 1, f.Session.AnimationCallbacks);
        Assert.IsNotNull(f.Session.QueryRealStep(SessionRealStep.TurnBasedStep));
        _ = world;
    }

    [TestMethod]
    public void The_tables_start_gate_refuses_the_gated_starters_the_fidget_get_up_and_wander_for_a_critter_that_is_not_current_and_not_the_rest()
    {
        var (f, host) = Open();
        using var fixture = f;
        var frame = new GoalFrame(GoalType.MoveToTile);
        GoalStartRequest Request(string owner, GoalStartPlan plan, GoalType? goal = null) => new(owner, plan, goal is { } g ? new GoalFrame(g) : frame);
        Assert.IsTrue(host.StartGatePasses(Request(f.B, GoalStarters.Attack)), "outside a round every start passes");
        BeginRound(f);
        foreach (var plan in new[] { GoalStarters.Walk, GoalStarters.Run, GoalStarters.Follow, GoalStarters.Attack, GoalStarters.Throw, GoalStarters.SpreadOut })
        {
            Assert.IsTrue(host.StartGatePasses(Request(f.A, plan)), $"{plan.Kind}: the current participant passes");
            Assert.IsFalse(host.StartGatePasses(Request(f.B, plan)), $"{plan.Kind}: another participant is refused (0x4339A0, 0x4348E0)");
            Assert.IsFalse(host.StartGatePasses(Request("npc:stranger", plan)), $"{plan.Kind}: so is a critter outside the round");
        }
        foreach (var goal in new[] { GoalType.Fidget, GoalType.GetUp, GoalType.Wander, GoalType.WanderSeekDarkness })
        {
            Assert.IsTrue(host.StartGatePasses(Request(f.A, GoalStarters.Generic, goal)), $"{goal}: the current participant passes");
            Assert.IsFalse(host.StartGatePasses(Request(f.B, GoalStarters.Generic, goal)), $"{goal}: the shared start gate (0x4348E0) refuses another participant even with the generic plan");
        }
        foreach (var plan in new[] { GoalStarters.Generic, GoalStarters.NoInterrupt, GoalStarters.Stun, GoalStarters.Projectile, GoalStarters.KnockDown })
            Assert.IsTrue(host.StartGatePasses(Request(f.B, plan)), $"{plan.Kind}: the hit reactions, dying and the goals pushed for a critter off its turn start (TL41)");
    }

    [TestMethod]
    public void A_gated_start_for_a_critter_off_its_turn_starts_no_run()
    {
        var (f, host) = Open();
        using var fixture = f;
        BeginRound(f);
        host.ObserveRound();

        host.PerformAttack(f.B, AiSchedulerRules.Pc);

        Assert.AreEqual(0, host.Session.QueryGoals().RunsOf(f.B).Length, host.TraceOf(f.B)?.Perform);
        StringAssert.Contains(host.TraceOf(f.B)!.Perform, "Gate");
    }

    [TestMethod]
    public void The_duplicate_tests_read_every_run_of_the_npc_not_only_its_first()
    {
        var (f, host) = Open();
        using var fixture = f;
        Own(host, f.A, GoalType.SpreadOut);
        host.PerformAttack(f.A, AiSchedulerRules.Pc);
        Assert.AreEqual(2, host.Session.QueryGoals().RunsOf(f.A).Length, "an overlay in the lower slot and the attack beside it");
        Assert.AreEqual(GoalType.SpreadOut, host.Session.QueryGoals().FirstRunOf(f.A)!.Bottom.Goal, "the first run is the overlay, which the old tests (the first run only) saw");
        Assert.AreEqual(GoalType.Attack, host.RunOf(f.A)!.Bottom.Goal, "the NPC's own run is the main run (0x423300)");
        var attack = host.Session.QueryGoals().RunsOf(f.A).Single(r => r.Bottom.Goal == GoalType.Attack).Handle;

        host.PerformAttack(f.A, AiSchedulerRules.Pc);

        StringAssert.Contains(host.TraceOf(f.A)!.Perform, "AlreadyQueued", "the attack on the same target is found among all the runs (0x44E710)");
        Assert.AreEqual(2, host.Session.QueryGoals().RunsOf(f.A).Length);
        Assert.IsTrue(Alive(host, attack), "the queued attack was kept, not interrupted and restarted");
    }

    // A's subturn with its hook already played and a walk playing: the round host's passes on an NPC whose own run goes on (GT23: the handler 0x4B7150 tests no animation).
    private static (AreaAiHostRebindTests.Fixture F, AreaAiHost Host, AreaCombatWorld World, GoalHandle Walk) PlayingTurn()
    {
        var (f, host) = Open();
        var world = BeginRound(f);
        host.ObserveRound();
        host.HookedSubturn = f.Session.QueryCombatSubturnStarts();
        var walk = Own(host, f.A, GoalType.MoveToTile);
        return (f, host, world, walk);
    }

    private static void SpendAll(GameSessionOwner session, SessionCombatant who, AreaCombatWorld world)
    {
        while (session.QueryCombatRound()!.ActionPoints > 0)
            Assert.AreNotEqual(GameSessionDisposition.Rejected, session.ConsumeActionPoints(session.Version, who, 1, world).Disposition);
        Assert.AreEqual(who, session.QueryCombatRound()!.Actor, "paying the last point does not pass the turn: the handler does");
    }

    [TestMethod]
    public void The_frame_only_follows_a_playing_npcs_turn_and_the_event_pass_with_points_left_changes_nothing()
    {
        var (f, host, world, walk) = PlayingTurn();
        using var fixture = f;
        var points = f.Session.QueryCombatRound()!.ActionPoints;

        Assert.AreEqual(0, AreaTurnBased.Frame(f.Session, world, heroIdle: true, host).Calls, "the frame leaves a playing turn alone");

        var pass = AreaTurnBased.Step(f.Session, world, heroIdle: true, host, maxSubturns: 1);

        Assert.AreEqual(1, pass.Calls, "the event's pass ran the handler");
        Assert.AreEqual((SessionCombatant.Critter(f.A), points), (f.Session.QueryCombatRound()!.Actor, f.Session.QueryCombatRound()!.ActionPoints), "points left and not stalled: nothing changes");
        Assert.IsTrue(Alive(host, walk));
    }

    [TestMethod]
    public void The_event_pass_passes_the_turn_of_an_npc_without_points_whatever_its_own_run_is_playing()
    {
        var (f, host, world, walk) = PlayingTurn();
        using var fixture = f;
        SpendAll(f.Session, SessionCombatant.Critter(f.A), world);

        Assert.AreEqual(0, AreaTurnBased.Frame(f.Session, world, heroIdle: true, host).Calls, "a frame passes nothing on, the run still plays");
        Assert.AreEqual(SessionCombatant.Critter(f.A), f.Session.QueryCombatRound()!.Actor);

        var pass = AreaTurnBased.Step(f.Session, world, heroIdle: true, host, maxSubturns: 1);

        Assert.AreEqual(1, pass.Calls);
        Assert.AreEqual(SessionCombatant.Critter(f.B), f.Session.QueryCombatRound()!.Actor, "the handler tests no animation (GT23): the turn passed with the walk still playing");
        Assert.IsTrue(Alive(host, walk), "the run is cut by the next turn set, not by the pass");
        var callbacks = f.Session.AnimationCallbacks;
        host.ObserveRound();
        Assert.IsFalse(Alive(host, walk));
        Assert.AreEqual(callbacks + 1, f.Session.AnimationCallbacks, "the turn set's free called the callback for B");
    }

    [TestMethod]
    public void A_stalled_npc_with_a_run_that_began_before_the_event_has_its_rest_spent_by_the_event_pass()
    {
        var (f, host, world, walk) = PlayingTurn();
        using var fixture = f;
        // Two callbacks that find the same participant with the same points mark it as stalled (the hook started a new run after the frees, before the event fell due).
        Assert.IsTrue(f.Session.AnimationsDone());
        Assert.IsTrue(f.Session.AnimationsDone());
        Assert.IsTrue(f.Session.QueryCombatRound()!.ActionPoints > 0);

        var pass = AreaTurnBased.Step(f.Session, world, heroIdle: true, host, maxSubturns: 1);

        Assert.AreEqual(1, pass.Calls);
        Assert.AreEqual(SessionCombatant.Critter(f.B), f.Session.QueryCombatRound()!.Actor, "the forced participant paid the rest and the turn passed, though its new run plays");
        Assert.IsTrue(Alive(host, walk));
    }

    [TestMethod]
    public void An_event_pass_for_an_npc_waits_while_the_heros_action_plays_and_asks_for_the_event_again()
    {
        var (f, host, world, walk) = PlayingTurn();
        using var fixture = f;
        SpendAll(f.Session, SessionCombatant.Critter(f.A), world);
        f.Session.CancelRealStep(SessionRealStep.TurnBasedStep);

        var busy = AreaTurnBased.Step(f.Session, world, heroIdle: false, host, maxSubturns: 1);

        Assert.AreEqual(0, busy.Calls);
        Assert.AreEqual(SessionCombatant.Critter(f.A), f.Session.QueryCombatRound()!.Actor, "the hero's action holds the round's significant animations (it stands for a slot until S10-S13)");
        Assert.IsNotNull(f.Session.QueryRealStep(SessionRealStep.TurnBasedStep), "the event is asked for again");
        Assert.IsTrue(Alive(host, walk));
    }

    // The end of an NPC's subturn asks 0x423300 (ledger TH3): a spread out run, which the round's start leaves (it has the no-interrupt flag), neither holds the subturn nor is ended by it.
    [TestMethod]
    public void A_spread_out_run_does_not_hold_the_subturn_of_its_npc()
    {
        var (f, host) = OpenAtHome();
        using var fixture = f;
        var spread = Own(host, f.A, GoalType.SpreadOut);
        var world = BeginRound(f);
        host.ObserveRound();
        Assert.IsTrue(Alive(host, spread), "the round's start interrupts below level 6");
        host.HookedSubturn = f.Session.QueryCombatSubturnStarts();

        AreaTurnBased.Step(f.Session, world, heroIdle: true, host, maxSubturns: 1, eventFired: false);

        Assert.AreNotEqual(SessionCombatant.Critter(f.A), f.Session.QueryCombatRound()!.Actor, host.TraceOf(f.A)?.Perform);
        Assert.IsTrue(Alive(host, spread));
    }

    // Goal 32 under an eye candy (the disintegration, ledger DZ2) has no no-interrupt flag: the original's subturn waits for it, and its end lets the round go on.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void An_eye_candy_with_the_destroy_under_it_holds_the_subturn_until_it_ends(bool destroyed)
    {
        var (f, host) = OpenAtHome();
        using var fixture = f;
        var world = BeginRound(f);
        host.ObserveRound();
        var eye = Own(host, f.A, GoalType.EyeCandy);
        Assert.AreEqual(SessionGoalFailure.None, f.Session.ReplaceGoalFrames(eye, [new GoalFrame(GoalType.DestroyObject), new GoalFrame(GoalType.EyeCandy)]));

        for (var i = 0; i < 5; i++) AreaTurnBased.Step(f.Session, world, heroIdle: true, host, maxSubturns: 1, eventFired: false);
        Assert.AreEqual(SessionCombatant.Critter(f.A), f.Session.QueryCombatRound()!.Actor, "the original waits for this run");

        // Its end frees the last significant goal, which asks for the turn-based event.
        Assert.IsTrue(f.Session.InterruptGoal(eye, GoalInterruptRules.MaxLevel).Succeeded);
        Assert.IsNotNull(f.Session.QueryRealStep(SessionRealStep.TurnBasedStep));
        if (destroyed) Assert.AreEqual(GameSessionDisposition.Changed, f.Session.DestroyMapNpc(f.Session.Version, new(1), f.A, new(62, 10)).Disposition);
        AreaTurnBased.Step(f.Session, world, heroIdle: true, host, maxSubturns: 1);
        Assert.AreNotEqual(SessionCombatant.Critter(f.A), f.Session.QueryCombatRound()!.Actor, "the round goes on, with the NPC and without it");
    }

    // A hold on the current participant ends its walk at the next step, so the round goes on to the next participant while the hold lasts (GT148, GT213; ARC-AI-5882).
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_hold_on_a_walking_npc_does_not_keep_its_subturn_open(bool stoned)
    {
        var (f, host) = Open();
        using var fixture = f;
        var world = BeginRound(f);
        host.ObserveRound();
        host.HookedSubturn = f.Session.QueryCombatSubturnStarts();
        var from = host.Tile(f.A)!.Value;
        var started = f.Session.StartGoal(new(f.A, GoalStarters.NoInterrupt, new GoalFrame(GoalType.MoveNearTile, tile: new(from.X, from.Y + 7))), new Ports());
        Assert.IsTrue(started.Started);
        var (field, flag) = stoned ? (SessionObjectFlagField.Spell, SessionSpellCaster.StonedSpellFlag) : (SessionObjectFlagField.Critter, SessionSpellCaster.ParalysedCritterFlag);
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.WriteObjectFlag(f.Session.Version, f.A, field, flag, true).Disposition);

        for (var i = 0; i < 20 && f.Session.QueryCombatRound()!.Actor == SessionCombatant.Critter(f.A); i++)
        {
            host.Frames().AdvanceHost(50);
            AreaTurnBased.Step(f.Session, world, heroIdle: true, host, maxSubturns: 1, eventFired: f.Session.QueryRealStep(SessionRealStep.TurnBasedStep) is not null);
        }

        Assert.IsFalse(Alive(host, started.Handle!.Value), host.TraceOf(f.A)?.Step);
        Assert.AreEqual(from, host.Tile(f.A), "no step was taken");
        Assert.AreNotEqual(SessionCombatant.Critter(f.A), f.Session.QueryCombatRound()!.Actor, "the turn passed with the hold still on");
        Assert.IsTrue(stoned ? host.Stoned(f.A) : host.Paralysed(f.A));
    }

    // The movement gate (0x4339A0 → 0x45D790) refuses a held NPC, so its ended walk is not started again before the hold ends; then the same order starts one (ARC-AI-5882).
    [TestMethod]
    public void A_held_npc_starts_no_walk_until_the_hold_ends()
    {
        var (f, host) = Open();
        using var fixture = f;
        var from = host.Tile(f.A)!.Value;
        var to = new CellCoord(from.X, from.Y + 7);
        void Hold(bool on) => f.Session.WriteObjectFlag(f.Session.Version, f.A, SessionObjectFlagField.Critter, SessionSpellCaster.ParalysedCritterFlag, on);
        Hold(true);
        Assert.AreEqual("refused by the movement gate", host.OrderWalk(f.A, to));
        Assert.AreEqual("refused by the movement gate", host.ScriptWalk(f.A, to, run: true));
        Assert.IsFalse(host.StartGatePasses(new(f.A, GoalStarters.Run, new GoalFrame(GoalType.RunToTile, tile: to))), "the back-off's run (0x433C80)");
        Assert.AreEqual(0, f.Session.QueryGoals().RunsOf(f.A).Length);
        Hold(false);
        Assert.AreEqual("started", host.OrderWalk(f.A, to));
    }

    // ARC-COMBAT-5628 (0x4B8040, GT230): who jumps without the option and with it.
    [TestMethod]
    public void The_current_participant_walks_fast_without_the_option_only_outside_combat_mode_attack_and_back_off()
    {
        var f = AreaAiHostRebindTests.Open();
        using var fixture = f;
        var option = false;
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f), new AreaAiNpc(f.B, f.RowB, new CellCoord(130, 10))]) with { FastTurnBased = () => option });
        Assert.IsFalse(host.FastWalk(f.A), "no round");
        BeginRound(f);
        host.ObserveRound();
        Assert.IsTrue(host.FastWalk(f.A), "the current participant");
        Assert.IsFalse(host.FastWalk(f.B) || host.FastWalk(AiSchedulerRules.Pc), "another one, and the hero, whose walk is its own host's");

        var attack = Own(host, f.A, GoalType.Attack);
        Assert.IsFalse(host.FastWalk(f.A), "an attack at a run's bottom");
        option = true;
        Assert.IsTrue(host.FastWalk(f.A), "the option asks nothing else");
        Assert.IsFalse(host.FastWalk(f.B));
        option = false;
        Assert.IsTrue(host.Session.InterruptGoal(attack, GoalInterruptRules.MaxLevel).Succeeded);

        Assert.AreEqual(GameSessionFailure.None, f.Session.SetCombatMode(f.Session.Version, SessionCombatant.Critter(f.A), true, new SessionCombatModeContext { TurnBased = true, World = RoundWorld(f), Facts = new SessionCombatantFacts { Speed = 7, Life = new LifeFacts() } }).Failure);
        Assert.IsTrue(host.InCombatMode(f.A));
        Assert.IsFalse(host.FastWalk(f.A), "combat mode");
    }

    // ARC-COMBAT-5628 (0x4B7690 → 0x4B7010, GT230): 7 points pay three tiles and refuse the fourth: in Original the next NPC's hook is played inside that payment with the mover on its old tile, then the mover is relocated and its run is over.
    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void A_failed_payment_plays_the_next_npcs_hook_before_the_relocation_in_Original_alone(RuleMode mode)
    {
        var f = AreaAiHostRebindTests.Open();
        using var fixture = f;
        Assert.AreNotEqual(GameSessionDisposition.Rejected, f.Session.SelectRules(mode));
        AreaAiHost host = null!;
        var world = RoundWorld(f);
        var seen = new List<(SessionCombatant Actor, CellCoord Mover)>();
        host = new AreaAiHost(f.Session, f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f), new AreaAiNpc(f.B, f.RowB, new CellCoord(50, 40))]) with
        {
            NextTurnDecides = () =>
            {
                seen.Add((f.Session.QueryCombatRound()!.Actor, host.Tile(f.A)!.Value));
                AreaTurnBased.Step(f.Session, world, true, host, AreaTurnBased.MaxSubturnsPerFrame, eventFired: false);
            },
        }, new AreaEventWorld(() => f.Combat, () => null, ai: () => host), world);
        var from = host.Tile(f.A)!.Value;
        BeginRound(f);
        host.ObserveRound();
        host.HookedSubturn = f.Session.QueryCombatSubturnStarts();
        var started = f.Session.StartGoal(new(f.A, GoalStarters.NoInterrupt, new GoalFrame(GoalType.MoveNearTile, tile: new(from.X, from.Y + 7))), new Ports());
        Assert.IsTrue(started.Started);

        for (var i = 0; i < 40 && Alive(host, started.Handle!.Value); i++) host.Frames().AdvanceHost(50);

        Assert.IsFalse(Alive(host, started.Handle!.Value), host.TraceOf(f.A)?.Step);
        Assert.AreEqual(new CellCoord(from.X, from.Y + 3), host.Tile(f.A), host.TraceOf(f.A)?.Step);
        if (mode == RuleMode.Original)
        {
            CollectionAssert.AreEqual(new[] { (SessionCombatant.Critter(f.B), from) }, seen);
            Assert.AreEqual(1, host.FastMoves);
            Assert.AreNotEqual(SessionCombatant.Critter(f.A), f.Session.QueryCombatRound()!.Actor);
        }
        else Assert.AreEqual((0, 3), (seen.Count, host.FastMoves));
        Assert.AreEqual(0, host.OffTurnSteps);
    }

    // ARC-COMBAT-5628 (0x43E770): the relocation tests no occupant, writes the last step's facing, plays no step and tells the entry of its tile.
    [TestMethod]
    public void A_jump_stands_the_npc_on_the_tile_at_once_and_two_may_share_one()
    {
        var (f, host) = Open();
        using var fixture = f;
        host.DrainNotices();
        var end = new CellCoord(60, 14);
        Assert.IsTrue(host.JumpTo(f.A, new(60, 13), end) && host.JumpTo(f.B, new(61, 14), end));
        Assert.AreEqual((end, end, 2), (host.Tile(f.A), host.Tile(f.B), host.FastMoves));
        var mover = host.Movers.Of(f.A)!;
        Assert.AreEqual((RoutePlanner.Toward(new(60, 13), end), false), (mover.Facing, mover.Stepping(host.NowMs)));
        Assert.AreEqual(end, f.Session.QueryNpcPlaces(new(1)).Single(p => p.Entity == f.A).World, "the session holds the place");
        CollectionAssert.AreEqual(new[] { f.A, f.B }, host.TakeEnteredNotices().Select(n => n.Npc).ToArray());
        Assert.IsFalse(host.JumpTo(AiSchedulerRules.Pc, new(60, 13), end), "the hero's jump is its own host's");
    }
}
