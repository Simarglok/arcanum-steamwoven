using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// ARC-COMBAT-3609: the PC victim's response (0x4A9AD0). An attacked hero attacks back outside a round with the auto attack option on when its goals allow it (no main run, or an idle one). Invented
/// sectors and NPCs (the rebind tests' fixture), no original data.
/// </summary>
[TestClass]
public sealed class AreaAiHeroAttackBackTests
{
    private static (AreaAiHostRebindTests.Fixture F, AreaAiHost Host) Open(bool autoAttack = true)
    {
        var f = AreaAiHostRebindTests.Open();
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f)]) with { HeroAutoAttack = () => autoAttack });
        host.DrainNotices();
        return (f, host);
    }

    private static string[] AttackBacks(AreaAiHost host) => host.DrainNotices().Where(n => n.Kind == AreaAiNoticeKind.HeroAttacksBack).Select(n => n.Npc).ToArray();

    private static void HeroRuns(AreaAiHostRebindTests.Fixture f, GoalType goal)
    {
        var started = f.Session.StartGoal(new GoalStartRequest(AreaHeroRunsHost.Hero, GoalStarters.Generic, new GoalFrame(goal)), new OpenPorts());
        Assert.IsTrue(started.Started, "setup: the hero's run started");
    }

    private sealed class OpenPorts : IGoalStartPorts
    {
        public bool GatePasses(GoalStartRequest request) => true;
        public bool Loading => false;
        public bool IsDestroyed(string owner) => false;
    }

    [TestMethod]
    public void An_attacked_hero_with_no_run_attacks_its_attacker_back_and_enters_combat_mode()
    {
        var (f, host) = Open();
        using var _ = f;

        host.SpellAttacked(f.A, AreaHeroRunsHost.Hero);

        CollectionAssert.AreEqual(new[] { f.A }, AttackBacks(host));
        Assert.IsTrue(f.Session.QueryCombatMode(SessionCombatant.Hero));
    }

    [TestMethod]
    public void With_auto_attack_off_the_hero_only_enters_combat_mode()
    {
        var (f, host) = Open(autoAttack: false);
        using var _ = f;

        host.SpellAttacked(f.A, AreaHeroRunsHost.Hero);

        Assert.AreEqual(0, AttackBacks(host).Length);
        Assert.IsTrue(f.Session.QueryCombatMode(SessionCombatant.Hero));
    }

    [TestMethod]
    public void A_hero_busy_with_a_run_that_is_not_idle_does_not_attack_back()
    {
        var (f, host) = Open();
        using var _ = f;
        HeroRuns(f, GoalType.MoveToTile);

        host.SpellAttacked(f.A, AreaHeroRunsHost.Hero);

        Assert.AreEqual(0, AttackBacks(host).Length);
    }

    [TestMethod]
    public void A_hero_with_an_idle_run_and_no_action_attacks_back()
    {
        var (f, host) = Open();
        using var _ = f;
        HeroRuns(f, GoalType.Fidget);

        host.SpellAttacked(f.A, AreaHeroRunsHost.Hero);

        CollectionAssert.AreEqual(new[] { f.A }, AttackBacks(host));
    }

    [TestMethod]
    public void A_hero_with_an_idle_run_whose_action_still_plays_does_not_attack_back()
    {
        var f = AreaAiHostRebindTests.Open();
        using var _ = f;
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f)]) with { HeroAutoAttack = () => true, HeroIdle = () => false });
        HeroRuns(f, GoalType.Fidget);

        host.SpellAttacked(f.A, AreaHeroRunsHost.Hero);

        Assert.AreEqual(0, AttackBacks(host).Length);
    }

    [TestMethod]
    [DataRow(RuleMode.Steamwoven, AttackEventFlags.Accidental, false, DisplayName = "Steamwoven, a stray shot")]
    [DataRow(RuleMode.Steamwoven, AttackEventFlags.None, false, DisplayName = "Steamwoven, an area spell")]
    [DataRow(RuleMode.Original, AttackEventFlags.Accidental, true, DisplayName = "Original, a stray shot")]
    [DataRow(RuleMode.Original, AttackEventFlags.None, true, DisplayName = "Original, an area spell")]
    public void The_hero_turns_on_its_own_follower_only_in_the_original(RuleMode mode, AttackEventFlags flags, bool answers)
    {
        var (f, host) = Open();
        using var _ = f;
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ForceJoinParty(f.Session.Version, f.A).Disposition, "setup: A follows the hero");
        f.Session.SelectRules(mode);
        host.DrainNotices();

        // A stray shot carries the accidental bit (AreaAiHost.LandShot); an area spell's notice carries none (SpellAttacked).
        if (flags == AttackEventFlags.None) host.SpellAttacked(f.A, AreaHeroRunsHost.Hero);
        else host.AttackEvent(f.A, AreaHeroRunsHost.Hero, flags);

        CollectionAssert.AreEqual(answers ? new[] { f.A } : [], AttackBacks(host));
    }

    [TestMethod]
    public void A_script_attack_with_no_fan_out_gets_no_response()
    {
        var (f, host) = Open();
        using var _ = f;

        host.ScriptAttack(f.A, AreaHeroRunsHost.Hero);

        Assert.AreEqual(0, AttackBacks(host).Length);
    }
}
