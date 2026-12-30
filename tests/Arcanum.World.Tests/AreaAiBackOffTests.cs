using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-AI-1512 (VBG1): the host's back-off. The away path (0x41F3C0 with flag 0x800) gives the first clear line from the side opposite the target, and perform's back-off (0x4AC7B0) starts or retargets
/// the run to its end tile (0x433C80); BACKING_OFF ends when the range is reached or no line is clear. Invented sectors and NPCs (the rebind tests' fixture, hero at (58,12), the NPC at (62,10)).
/// </summary>
[TestClass]
public sealed class AreaAiBackOffTests
{
    private static readonly CellCoord Away = new(63, 9);
    // The reaction facts a fight on the hero needs (the setter's rule 8), as the session tests give them.
    private static readonly SessionDangerReaction Reaction = new(new(60, Arcanum.Simulation.Character.CharacterRace.Human, false, false), new(Arcanum.Simulation.Character.CharacterRace.HalfElf, 0, 0, [], [], [], false), 30);

    // Two sectors, so the line north-east of the NPC (x 62, sector edge 64) has cells to walk on.
    private static Arcanum.Data.Traversal.AreaStepSnapshot Open() => Arcanum.Data.Traversal.AreaStepSnapshot.Union([AreaAiHostRebindTests.Sector(0, 0), AreaAiHostRebindTests.Sector(1, 0)]);

    private static AreaAiHost Fighting(AreaAiHostRebindTests.Fixture f, Arcanum.Data.Traversal.AreaStepSnapshot? steps = null)
    {
        var host = f.Build(f.Scene(0, steps ?? Open(), [AreaAiHostRebindTests.NpcA(f)]));
        var focus = f.Session.SetDangerState(f.Session.Version, new SessionDangerRequest { Entity = f.A, State = DangerState.CombatFocus, Target = SessionCombatant.Hero, Reaction = Reaction });
        Assert.AreEqual(GameSessionDisposition.Changed, focus.Disposition, focus.Failure.ToString());
        return host;
    }

    [TestMethod]
    public void The_away_tile_is_the_first_clear_line_opposite_the_target_range_minus_distance_out()
    {
        using var f = AreaAiHostRebindTests.Open();
        var host = f.Build(f.Scene(0, Open(), [AreaAiHostRebindTests.NpcA(f)]));
        // The hero is 4 tiles away (distance 4); toward it is south-west, so away is north-east: range 6 puts it 2 tiles out, range 5 one tile out.
        Assert.AreEqual(new CellCoord(64, 8), host.AwayTile(f.A, AiSchedulerRules.Pc, 6));
        Assert.AreEqual(Away, host.AwayTile(f.A, AiSchedulerRules.Pc, 5));
        Assert.IsNull(host.AwayTile(f.A, AiSchedulerRules.Pc, 4), "the range is reached: no tile");
        Assert.IsNull(host.AwayTile(f.B, AiSchedulerRules.Pc, 5), "an NPC the host does not know");
    }

    [TestMethod]
    public void No_clear_line_gives_no_tile_so_the_back_off_ends_in_the_same_pass()
    {
        using var f = AreaAiHostRebindTests.Open();
        // The window's evidence admits no cell around the NPC, so no line is clear.
        var host = Fighting(f, AreaAiHostRebindTests.Sector(5, 5));
        Assert.IsNull(host.AwayTile(f.A, AiSchedulerRules.Pc, 5));
    }

    [TestMethod]
    public void A_back_off_runs_to_the_away_tile_and_a_second_pass_keeps_the_run()
    {
        using var f = AreaAiHostRebindTests.Open();
        var host = Fighting(f);
        Assert.IsTrue(f.Session.StartBackOff(f.Session.Version, f.A).Disposition == GameSessionDisposition.Changed);
        Assert.IsNull(host.RunOf(f.A));

        host.Perform(f.A);

        var run = host.RunOf(f.A) ?? throw new AssertFailedException("no run: " + host.TraceOf(f.A)?.Perform);
        Assert.AreEqual((GoalType.RunToTile, Away), (run.Bottom.Goal, run.Bottom.Tile), "the run to the away tile");
        Assert.IsTrue((f.Session.QueryDanger(f.A).Flags & DangerFlags.BackingOff) != 0, "BACKING_OFF stays while the range is short");

        // A second pass with the same away tile keeps the run (0x433C80 finds a run to the same tile: nothing changes).
        host.Perform(f.A);
        Assert.AreSame(run, host.RunOf(f.A), "the same run, not a new one");
    }

    [TestMethod]
    public void A_back_off_with_no_line_clears_the_bit_and_starts_no_run()
    {
        using var f = AreaAiHostRebindTests.Open();
        var host = Fighting(f, AreaAiHostRebindTests.Sector(5, 5));
        Assert.IsTrue(f.Session.StartBackOff(f.Session.Version, f.A).Disposition == GameSessionDisposition.Changed);

        host.Perform(f.A);

        Assert.IsNull(host.RunOf(f.A), "no run: no line");
        Assert.IsTrue((f.Session.QueryDanger(f.A).Flags & DangerFlags.BackingOff) == 0, "BACKING_OFF cleared (MR15)");
    }

    // The table's start gate as the owner's tests give it; the host's own gate is the one Perform asks.
    private sealed class OpenPorts : IGoalStartPorts
    {
        public bool GatePasses(GoalStartRequest request) => true;
        public bool Loading => false;
        public bool IsDestroyed(string owner) => false;
    }

    private static GoalHandle OwnRun(AreaAiHost host, string owner, CellCoord tile)
    {
        var started = host.Session.StartGoal(new(owner, GoalStarters.Run, new GoalFrame(GoalType.RunToTile, null, tile)), new OpenPorts());
        Assert.IsTrue(started.Started, $"{started.Failure} {started.Outcome}");
        return started.Handle!.Value;
    }

    private static AreaCombatWorld RoundWorld(AreaAiHostRebindTests.Fixture f) => new(1, () =>
        [new(SessionCombatant.Hero, new CellCoord(58, 12), 0, null), new(SessionCombatant.Critter(f.A), new CellCoord(62, 10), 0, null), new(SessionCombatant.Critter(f.B), new CellCoord(130, 10), 0, null)],
        entity => new SessionCombatantFacts { Speed = 7, Life = new LifeFacts() });

    [TestMethod]
    public void A_back_off_retargets_a_run_to_another_tile_in_place_and_marks_it_running()
    {
        using var f = AreaAiHostRebindTests.Open();
        var host = Fighting(f);
        var other = new CellCoord(60, 10);
        var handle = OwnRun(host, f.A, other);
        Assert.IsTrue(f.Session.StartBackOff(f.Session.Version, f.A).Disposition == GameSessionDisposition.Changed);
        Assert.AreEqual(1, f.Session.QueryGoals().InUseCount);

        host.Perform(f.A);

        Assert.AreEqual(1, f.Session.QueryGoals().InUseCount, "no second run");
        var run = host.RunOf(f.A) ?? throw new AssertFailedException("no run: " + host.TraceOf(f.A)?.Perform);
        Assert.AreEqual(handle, f.Session.QueryGoals().RunRunningGoal(f.A, GoalType.RunToTile, overlayHides: true)!.Handle, "the same handle");
        Assert.AreEqual(Away, run.Bottom.Tile, "the new destination");
        Assert.IsTrue((run.Flags & GoalRunFlags.Running) != 0, "flag running");
        StringAssert.Contains(host.TraceOf(f.A)!.Perform, "BackOffRun retarget");
        Assert.IsTrue((f.Session.QueryDanger(f.A).Flags & DangerFlags.BackingOff) != 0);
    }

    // The glow of a kept spell in a lower slot hides the run in Original (ledger R6731-3).
    [TestMethod]
    [DataRow(RuleMode.Steamwoven, true)]
    [DataRow(RuleMode.Original, false)]
    public void A_back_off_under_a_glow_retargets_the_run_in_Steamwoven_only(RuleMode rules, bool kept)
    {
        using var f = AreaAiHostRebindTests.Open();
        var host = Fighting(f);
        f.Session.SelectRules(rules);
        KeptSpellGlowTests.Glow(f.Session, f.A);
        var handle = OwnRun(host, f.A, new CellCoord(60, 10));
        Assert.IsTrue(f.Session.StartBackOff(f.Session.Version, f.A).Disposition == GameSessionDisposition.Changed);

        host.Perform(f.A);

        Assert.AreEqual((kept, (CellCoord?)Away), (host.RunOf(f.A)!.Handle == handle, host.RunOf(f.A)!.Bottom.Tile));
    }

    // ARC-COMBAT-5726 (0x433C80): on a run found the original turns the run flag on whatever the load (its test is dead code); Steamwoven tests the load.
    [TestMethod]
    [DataRow(RuleMode.Original, true)]
    [DataRow(RuleMode.Steamwoven, false)]
    public void An_overloaded_back_off_turns_a_walk_into_a_run_in_the_original_only(RuleMode rules, bool runs)
    {
        using var f = AreaAiHostRebindTests.Open();
        var host = Fighting(f);
        f.Session.SelectRules(rules);
        WorldAssembly.LinkNpcLives(f.Session, () => f.Combat);
        f.Session.AttachItemWeights(prototype => new(prototype));
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.AddItemToNpc(f.Session.Version, f.A, new(SessionItemType.Generic, 6000, 5, 6), _ => SessionInsertVerdict.Accepted).Disposition);
        Assert.AreEqual(4, host.Mover(f.A).Encumbrance);
        OwnRun(host, f.A, new CellCoord(60, 10));
        Assert.IsTrue(f.Session.StartBackOff(f.Session.Version, f.A).Disposition == GameSessionDisposition.Changed);
        host.Perform(f.A);
        StringAssert.Contains(host.TraceOf(f.A)!.Perform, "BackOffRun retarget");
        Assert.AreEqual(runs, (host.RunOf(f.A)!.Flags & GoalRunFlags.Running) != 0);
    }

    [TestMethod]
    public void The_pass_that_finds_the_range_reached_clears_the_bit_and_starts_no_run()
    {
        using var f = AreaAiHostRebindTests.Open();
        // The NPC already stands at the range from the hero (distance 5): nothing to back off to.
        var host = f.Build(f.Scene(0, Open(), [new AreaAiNpc(f.A, f.RowA, Away)]));
        var focus = f.Session.SetDangerState(f.Session.Version, new SessionDangerRequest { Entity = f.A, State = DangerState.CombatFocus, Target = SessionCombatant.Hero, Reaction = Reaction });
        Assert.AreEqual(GameSessionDisposition.Changed, focus.Disposition, focus.Failure.ToString());
        Assert.IsTrue(f.Session.StartBackOff(f.Session.Version, f.A).Disposition == GameSessionDisposition.Changed);
        Assert.IsTrue((f.Session.QueryDanger(f.A).Flags & DangerFlags.BackingOff) != 0);

        host.Perform(f.A);

        Assert.IsNull(host.RunOf(f.A), "no run: the range is reached");
        Assert.IsTrue((f.Session.QueryDanger(f.A).Flags & DangerFlags.BackingOff) == 0, "BACKING_OFF cleared on the pass that reaches the range");
        StringAssert.Contains(host.TraceOf(f.A)!.Perform, "BackOffEnded");
    }

    [TestMethod]
    public void The_round_gate_keeps_the_back_off_of_an_npc_that_is_not_the_rounds_actor_from_running()
    {
        using var f = AreaAiHostRebindTests.Open();
        var host = f.Build(f.Scene(0, Open(), [AreaAiHostRebindTests.NpcA(f), new AreaAiNpc(f.B, f.RowB, new CellCoord(130, 10))]));
        var focus = f.Session.SetDangerState(f.Session.Version, new SessionDangerRequest { Entity = f.A, State = DangerState.CombatFocus, Target = SessionCombatant.Hero, Reaction = Reaction });
        Assert.AreEqual(GameSessionDisposition.Changed, focus.Disposition, focus.Failure.ToString());
        Assert.IsTrue(f.Session.StartBackOff(f.Session.Version, f.A).Disposition == GameSessionDisposition.Changed);
        var world = RoundWorld(f);
        Assert.AreEqual(GameSessionFailure.None, f.Session.StartCombatRound(f.Session.Version, world).Failure);
        host.ObserveRound();
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.EndCombatTurn(f.Session.Version, SessionCombatant.Critter(f.A), world).Disposition);
        Assert.AreNotEqual(SessionCombatant.Critter(f.A), f.Session.QueryCombatRound()!.Actor, "A is not the actor");

        // The round's gate (TL41) keeps a non-actor's back-off from starting a run: perform answers NotActor, the bit stays set (the gate inside RetargetRunToTile cannot refuse after this
        // check: it passes outside a round and for the round's actor, which are the only NPCs perform reaches it for).
        host.Perform(f.A);
        Assert.IsNull(host.RunOf(f.A), "no run: " + host.TraceOf(f.A)?.Perform);
        Assert.AreEqual("NotActor", host.TraceOf(f.A)!.Perform);
        Assert.IsTrue((f.Session.QueryDanger(f.A).Flags & DangerFlags.BackingOff) != 0, "BACKING_OFF stays set");

        // A run to another tile (started outside the gate) is left alone as well: the destination is kept, not overwritten.
        var other = new CellCoord(60, 10);
        var handle = OwnRun(host, f.A, other);
        host.Perform(f.A);
        Assert.AreEqual(1, f.Session.QueryGoals().InUseCount);
        Assert.AreEqual(handle, f.Session.QueryGoals().RunRunningGoal(f.A, GoalType.RunToTile, overlayHides: true)!.Handle);
        Assert.AreEqual(other, host.RunOf(f.A)!.Bottom.Tile, "the destination is not overwritten");
        Assert.IsTrue((f.Session.QueryDanger(f.A).Flags & DangerFlags.BackingOff) != 0);
    }
}
