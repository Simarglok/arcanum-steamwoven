using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// ARC-COMBAT-4101 (ledger ATB32, ATB36): the level-5 interrupt of a concealment change (0x45EE90) over the hero and its follower tree, and the fidget of a PC or NPC whose
/// concealment is cleared in combat mode. Invented sectors and NPCs (the rebind tests' fixture), no original data.
/// </summary>
[TestClass]
public sealed class AreaConcealmentInterruptTests
{
    private static (AreaAiHostRebindTests.Fixture F, AreaAiHost Host) Setup()
    {
        var f = AreaAiHostRebindTests.Open();
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ForceJoinParty(f.Session.Version, f.B).Disposition);
        var scene = f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f), new AreaAiNpc(f.B, f.RowB, new(40, 10))])
            with { AnimationClip = (_, animation) => animation == 0 ? new(3, 10) : null };
        var host = f.Build(scene);
        host.Frame(0);
        return (f, host);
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

    [TestMethod]
    public void Clearing_in_combat_mode_starts_the_fidget_of_the_hero_and_of_its_follower()
    {
        var (f, host) = Setup();
        using var _ = f;
        Toggle(f, host);
        host.EnterCombatMode(f.B);
        Assert.AreEqual(0, Runs(f, f.B).Length, "setup: the crouching follower holds no fidget");

        Toggle(f, host);

        Assert.AreEqual(GoalType.Fidget, Runs(f, f.B).Single().Bottom.Goal);
        Assert.AreEqual(0, Runs(f, AiSchedulerRules.Pc).Length, "the hero is out of combat mode");
    }

    [TestMethod]
    public void An_npc_cleared_by_its_unconceal_in_combat_mode_gets_its_fidget_at_the_next_frame()
    {
        var (f, host) = Setup();
        using var _ = f;
        Toggle(f, host);
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.WaitParty(f.Session.Version, f.B).Disposition);
        Toggle(f, host);
        Assert.IsTrue(f.Session.IsConcealed(SessionCombatant.Critter(f.B)), "setup: a waiting NPC keeps its concealment");
        host.EnterCombatMode(f.B);
        Assert.AreEqual(0, Runs(f, f.B).Length, "setup: crouching, no fidget");

        host.Unconceal(f.B);
        host.Frame(2);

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

    [TestMethod]
    public void The_idle_restart_takes_a_toggle_the_host_has_not_seen()
    {
        var (f, host) = Setup();
        using var _ = f;
        Assert.IsTrue(host.StartPleaseMove(f.B, AiSchedulerRules.Pc), "setup: the follower has a run");
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ToggleHeroConcealment(f.Session.Version).Disposition);

        host.RestartHeroIdle();

        Assert.AreEqual(0, Runs(f, f.B).Length);
    }
}
