using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-COMBAT-4101 (ledger ATB32, ATB36): the level-5 interrupt of a concealment change (0x45EE90) over the hero and its follower tree, and the fidget of a PC or NPC whose
/// concealment is cleared in combat mode. ARC-COMBAT-4112 (ATB37): the unconceal, a dialog's partner, a join and a leave, each answered at the write. ARC-COMBAT-4116: the wait of a hero's follower. Invented sectors and NPCs (the rebind tests' fixture), no original data.
/// </summary>
[TestClass]
public sealed class AreaConcealmentInterruptTests
{
    private static (AreaAiHostRebindTests.Fixture F, AreaAiHost Host) Setup()
    {
        var f = AreaAiHostRebindTests.Open();
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ForceJoinParty(f.Session.Version, f.B).Disposition);
        return (f, Build(f));
    }

    private static AreaAiHost Build(AreaAiHostRebindTests.Fixture f)
    {
        var scene = f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f), new AreaAiNpc(f.B, f.RowB, new(40, 10))])
            with { AnimationClip = (_, animation) => animation == 0 ? new(3, 10) : null };
        var host = f.Build(scene);
        host.Frame(0);
        return host;
    }

    private static GoalRun[] Runs(AreaAiHostRebindTests.Fixture f, string who) => [.. f.Session.QueryGoals().RunsOf(who)];

    private static void Toggle(AreaAiHostRebindTests.Fixture f, AreaAiHost host)
    {
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ToggleHeroConcealment(f.Session.Version).Disposition);
        host.Frame(1);
    }

    [TestMethod]
    public void A_toggle_of_the_heros_concealment_ends_the_runs_of_the_hero_and_its_follower_either_way()
    {
        var (f, host) = Setup();
        using var _ = f;
        foreach (var on in new[] { true, false })
        {
            Assert.IsTrue(host.StartPleaseMove(f.B, AiSchedulerRules.Pc), "setup: the follower runs a level-5 interruptible goal");
            Assert.IsTrue(host.StartPleaseMove(f.A, AiSchedulerRules.Pc), "setup: so does an NPC outside the tree");
            Toggle(f, host);

            Assert.AreEqual(on, f.Session.IsConcealed(SessionCombatant.Hero));
            Assert.AreEqual(0, Runs(f, f.B).Length, $"concealed {on}: the follower's run ended");
            Assert.AreEqual(1, Runs(f, f.A).Length, "an NPC that is no follower keeps its run");
            Assert.AreEqual(on ? AiExecutorRules.ConcealedAnimation : 0, host.ShownAnimation(f.B));
            host.InterruptAnimations(f.A);
        }
    }

    // Ledger ST1, R6478-3 (0x45EE90, 0x45EFA0): without a crouch ART the call ends after its interrupt; the host answers for the body the critter has now.
    [TestMethod]
    [DataRow(RuleMode.Original, false)]
    [DataRow(RuleMode.Steamwoven, true)]
    public void A_follower_without_a_crouch_art_is_interrupted_and_sneaks_under_Steamwoven_only(RuleMode mode, bool sneaks)
    {
        var f = AreaAiHostRebindTests.Open();
        using var _ = f;
        f.Session.SelectRules(mode);
        f.Session.ForceJoinParty(f.Session.Version, f.B);
        var asked = new List<AreaAiAttackArtRequest>();
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f), new AreaAiNpc(f.B, f.RowB, new(40, 10))])
            with { AttackArt = (npc, wanted) => { asked.Add(wanted); return npc.Entity == f.B ? AreaAiAttackArt.NoFile(wanted) : null; } });
        host.Frame(0);
        Assert.IsTrue(host.StartPleaseMove(f.B, AiSchedulerRules.Pc), "setup: the follower has a run");

        Toggle(f, host);

        Assert.IsTrue(f.Session.IsConcealed(SessionCombatant.Hero));
        Assert.AreEqual(sneaks, f.Session.IsConcealed(SessionCombatant.Critter(f.B)));
        Assert.AreEqual(sneaks, host.Find(f.B)!.Concealed, "what its gait and an observer's check read");
        Assert.AreEqual(sneaks ? AiExecutorRules.ConcealedAnimation : 0, host.ShownAnimation(f.B));
        Assert.AreEqual(0, Runs(f, f.B).Length, "the interrupt comes first");
        if (!sneaks) Assert.AreEqual(new AreaAiAttackArtRequest(AiExecutorRules.ConcealedAnimation, 0, 0), asked.Single(wanted => wanted.Animation == AiExecutorRules.ConcealedAnimation));
    }

    [TestMethod]
    public void A_hero_whose_shape_has_no_crouch_art_does_not_sneak_under_Original()
    {
        var f = AreaAiHostRebindTests.Open();
        using var _ = f;
        f.Session.SelectRules(RuleMode.Original);
        var shaped = true;
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f)]) with { HeroHasCrouchArt = () => !shaped });
        host.Frame(0);

        Toggle(f, host);
        Assert.IsFalse(f.Session.IsConcealed(SessionCombatant.Hero));
        shaped = false;
        Toggle(f, host);
        Assert.IsTrue(f.Session.IsConcealed(SessionCombatant.Hero));
        Toggle(f, host);
        shaped = true;
        host.Retire();
        f.Session.ToggleHeroConcealment(f.Session.Version);
        Assert.IsTrue(f.Session.IsConcealed(SessionCombatant.Hero), "a retired host is not asked");
    }

    [TestMethod]
    public void Clearing_in_combat_mode_starts_the_fidget_of_the_hero_and_of_its_follower()
    {
        var (f, host) = Setup();
        using var _ = f;
        Assert.AreEqual(true, host.EnterCombatMode(f.B)?.InCombatMode, "setup: it enters standing, since a crouching one is refused");
        Toggle(f, host);
        Assert.AreEqual(0, Runs(f, f.B).Length, "setup: the crouching follower holds no fidget");

        Toggle(f, host);

        Assert.AreEqual(GoalType.Fidget, Runs(f, f.B).Single().Bottom.Goal);
        Assert.AreEqual(0, Runs(f, AiSchedulerRules.Pc).Length, "the hero is out of combat mode");
    }

    [TestMethod]
    public void An_npc_cleared_by_its_unconceal_in_combat_mode_gets_its_fidget_at_the_write()
    {
        var (f, host) = ConcealedWaiter();
        using var _ = f;
        Assert.AreEqual(AiExecutorRules.ConcealedAnimation, host.ShownAnimation(f.B), "setup: the loaded NPC crouches");
        host.ShowArt(f.B, 0, 0);
        Assert.AreEqual(true, host.EnterCombatMode(f.B)?.InCombatMode, "setup: it enters standing, since a crouching one is refused");
        host.InterruptAnimations(f.B);
        host.ShowArt(f.B, AiExecutorRules.ConcealedAnimation, 0);
        Assert.AreEqual(0, Runs(f, f.B).Length, "setup: crouching, no fidget");

        host.Unconceal(f.B);

        Assert.AreEqual(GoalType.Fidget, Runs(f, f.B).Single().Bottom.Goal);
    }

    [TestMethod]
    public void The_attack_events_clear_interrupts_at_once()
    {
        var (f, host) = Setup();
        using var _ = f;
        Toggle(f, host);
        Assert.IsTrue(host.StartPleaseMove(f.B, AiSchedulerRules.Pc), "setup: the sneaking follower has a run");

        host.SpellAttacked(f.A, AiSchedulerRules.Pc);

        Assert.IsFalse(f.Session.IsConcealed(SessionCombatant.Hero), "setup: the attack event cleared the group");
        Assert.AreEqual(0, Runs(f, f.B).Count(r => r.Bottom.Goal == GoalType.PleaseMove), "before the next frame");
    }

    // ARC-COMBAT-4112 (ledger ATB37): the change is answered at the write, so a run started after it, before the host's next frame, goes on.
    [TestMethod]
    public void A_toggle_is_answered_at_the_write_and_a_run_started_after_it_goes_on()
    {
        var (f, host) = Setup();
        using var _ = f;
        Assert.IsTrue(host.StartPleaseMove(f.B, AiSchedulerRules.Pc), "setup: the follower has a run");

        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ToggleHeroConcealment(f.Session.Version).Disposition);

        Assert.AreEqual(0, Runs(f, f.B).Length, "ended at the write");
        Assert.IsTrue(host.StartPleaseMove(f.B, AiSchedulerRules.Pc));
        host.Frame(1);
        Assert.AreEqual(1, Runs(f, f.B).Length, "the next frame ends nothing");
    }

    [TestMethod]
    public void The_unconceals_clear_ends_the_runs_of_the_npc_at_once()
    {
        var (f, host) = ConcealedWaiter();
        using var _ = f;
        Assert.IsTrue(host.StartPleaseMove(f.B, AiSchedulerRules.Pc), "setup: the NPC has a run");
        Assert.IsTrue(host.StartPleaseMove(f.A, AiSchedulerRules.Pc), "setup: so does another");

        host.Unconceal(f.B);

        Assert.AreEqual(0, Runs(f, f.B).Length);
        Assert.AreEqual(1, Runs(f, f.A).Length, "another NPC's run goes on");
    }

    // Goal 54 is pushed in the run it stands the NPC up for: its end node's level-5 interrupt marks that run, which ends whole once the step closes.
    [TestMethod]
    public void The_unconceal_inside_a_goal_step_ends_the_run_it_was_reached_in()
    {
        var (f, host) = ConcealedWaiter();
        using var _ = f;
        host.PerformAttack(f.B, f.A);
        var run = host.RunOf(f.B) ?? throw new AssertFailedException("setup: the concealed NPC runs an attack");

        for (var step = 0; step < 20 && f.Session.IsConcealed(SessionCombatant.Critter(f.B)); step++) host.Frames().StepDue();

        Assert.IsFalse(f.Session.IsConcealed(SessionCombatant.Critter(f.B)), "setup: a step reached the unconceal");
        Assert.IsFalse(f.Session.QueryGoals().TryGet(run.Handle, out var open) && !open.Done, "the run ended with the unconceal");
    }

    [TestMethod]
    public void A_dialog_start_ends_the_runs_of_a_concealed_partner_outside_the_heros_tree_before_the_next_frame()
    {
        var (f, host) = ConcealedWaiter();
        using var _ = f;
        Assert.IsTrue(host.StartPleaseMove(f.B, AiSchedulerRules.Pc), "setup: the partner has a run");

        var talk = f.Session.BeginReactionConversation(f.Session.Version, f.B, new Arcanum.Simulation.Reaction.ReactionNpcFacts(50, Arcanum.Simulation.Character.CharacterRace.Human, false, false));

        Assert.AreEqual(f.Session.Version, talk.Version, "the result holds the version after the host's writes");
        Assert.IsFalse(f.Session.IsConcealed(SessionCombatant.Critter(f.B)));
        Assert.AreEqual(0, Runs(f, f.B).Length);
        Assert.AreEqual(0, host.ShownAnimation(f.B));
    }

    // 0x45DE90 and 0x45E040: a join and a leave interrupt at level 5 with nobody concealed.
    [TestMethod]
    public void A_join_and_a_leave_end_the_runs_of_the_critter_at_the_write()
    {
        var (f, host) = Setup();
        using var _ = f;
        Assert.IsTrue(host.StartPleaseMove(f.A, AiSchedulerRules.Pc), "setup: a free NPC runs");
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ForceJoinParty(f.Session.Version, f.A).Disposition);
        Assert.AreEqual(0, Runs(f, f.A).Length, "the join");

        Assert.IsTrue(host.StartPleaseMove(f.B, AiSchedulerRules.Pc), "setup: the follower runs");
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.LeaveParty(f.Session.Version, f.B, new PartyLeave(Force: true)).Disposition);
        Assert.AreEqual(0, Runs(f, f.B).Length, "the leave");
        Assert.IsTrue(host.StartPleaseMove(f.B, AiSchedulerRules.Pc));
        host.Frame(1);
        Assert.AreEqual(1, Runs(f, f.B).Length, "the next frame's look at the leaves ends nothing the leave did not");
    }

    // The follower B waits under a calm hero and, as a save may hold it, is concealed.
    private static (AreaAiHostRebindTests.Fixture F, AreaAiHost Host) ConcealedWaiter()
    {
        using var before = AreaAiHostRebindTests.Open();
        Assert.AreEqual(GameSessionDisposition.Changed, before.Session.ForceJoinParty(before.Session.Version, before.B).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, before.Session.WaitParty(before.Session.Version, before.B).Disposition);
        var f = before.Reload(saved => AreaAiHostRebindTests.WithConcealedNpc(saved, before.B));
        var host = Build(f);
        Assert.IsTrue(f.Session.IsConcealed(SessionCombatant.Critter(f.B)), "setup: the waiting NPC is concealed");
        return (f, host);
    }

    // ARC-COMBAT-4116 (ledger ATB37): the wait of a hero's follower is a leave (0x4AA7A0 → 0x45E040), answered at the write.
    [TestMethod]
    public void A_wait_of_the_heros_follower_ends_its_run_and_its_concealment_at_the_write()
    {
        var (f, host) = Setup();
        using var _ = f;
        foreach (var concealed in new[] { false, true })
        {
            if (concealed) Toggle(f, host);
            Assert.IsTrue(host.StartPleaseMove(f.B, AiSchedulerRules.Pc), "setup: the follower has a run");

            Assert.AreEqual(GameSessionDisposition.Changed, f.Session.WaitParty(f.Session.Version, f.B).Disposition);

            Assert.AreEqual(0, Runs(f, f.B).Length, $"concealed {concealed}: ended at the write");
            Assert.IsFalse(f.Session.IsConcealed(SessionCombatant.Critter(f.B)));
            Assert.AreEqual(0, host.ShownAnimation(f.B));
            Assert.IsTrue(host.StartPleaseMove(f.B, AiSchedulerRules.Pc));
            host.Frame(2);
            Assert.AreEqual(1, Runs(f, f.B).Length, "the next frame's look at the leaves ends nothing the wait did not");
            host.InterruptAnimations(f.B);
            Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ForceJoinParty(f.Session.Version, f.B).Disposition);
        }
    }
}
