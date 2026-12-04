using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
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

    // ARC-COMBAT-3666: the second end of a returning boomerang (0x4B2690 → 0x4A9AD0) asks the same gates for the hero as the thrower.
    [TestMethod]
    [DataRow(true, null, true, DisplayName = "auto attack, no run")]
    [DataRow(true, GoalType.Fidget, true, DisplayName = "an idle run")]
    [DataRow(true, GoalType.MoveToTile, false, DisplayName = "a run that is not idle")]
    [DataRow(false, null, false, DisplayName = "auto attack off")]
    public void A_hero_whose_boomerang_is_back_attacks_its_target_under_the_attack_back_gates(bool autoAttack, GoalType? busy, bool attacks)
    {
        var (f, host) = Open(autoAttack);
        using var _ = f;
        if (busy is { } goal) HeroRuns(f, goal);

        Assert.AreEqual(attacks, host.HeroBoomerangBack(f.A));
        Assert.IsTrue(f.Session.QueryCombatMode(SessionCombatant.Hero));
    }

    [TestMethod]
    public void A_boomerang_back_from_a_flight_with_no_target_only_enters_combat_mode()
    {
        var (f, host) = Open();
        using var _ = f;

        Assert.IsFalse(host.HeroBoomerangBack(null));
        Assert.IsTrue(f.Session.QueryCombatMode(SessionCombatant.Hero));
    }

    [TestMethod]
    [DataRow(RuleMode.Steamwoven, false)]
    [DataRow(RuleMode.Original, true)]
    public void A_boomerang_thrown_at_an_own_follower_repeats_only_in_the_original(RuleMode mode, bool attacks)
    {
        var (f, host) = Open();
        using var _ = f;
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ForceJoinParty(f.Session.Version, f.A).Disposition, "setup: A follows the hero");
        f.Session.SelectRules(mode);

        Assert.AreEqual(attacks, host.HeroBoomerangBack(f.A));
    }

    [TestMethod]
    public void A_script_attack_with_no_fan_out_gets_no_response()
    {
        var (f, host) = Open();
        using var _ = f;

        host.ScriptAttack(f.A, AreaHeroRunsHost.Hero);

        Assert.AreEqual(0, AttackBacks(host).Length);
    }

    // ARC-COMBAT-3667: the attack starter behind the response (0x434B00) over NPCs standing on the hero's tile.
    private static (AreaAiHostRebindTests.Fixture F, AreaAiHost Host) Stacked(bool both, bool heroInCombat, bool turnBased = false)
    {
        var f = AreaAiHostRebindTests.Open();
        var hero = AreaAiHostRebindTests.HeroCell;
        AreaAiNpc[] npcs = both ? [new(f.A, f.RowA, hero), new(f.B, f.RowB, hero)] : [new(f.A, f.RowA, hero)];
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), npcs) with { HeroTurnBased = () => turnBased });
        // The host's first frame sees the hero out of combat mode; the next one sees the entry and, with the turn-based option off, starts the fidget (ARC-COMBAT-4061).
        host.Frame(0);
        if (heroInCombat) f.Session.SetCombatMode(f.Session.Version, SessionCombatant.Hero, true, SessionCombatModeContext.RealTime);
        host.Frame(1);
        Assert.AreEqual(heroInCombat && !turnBased, HeroFidgets(f), "the hero holds its fidget run");
        return (f, host);
    }

    private static bool HeroFidgets(AreaAiHostRebindTests.Fixture f) => f.Session.QueryGoals().RunsOf(AiSchedulerRules.Pc).Any(r => r.Bottom.Goal == GoalType.Fidget);

    private static GoalType? Goal(AreaAiHost host, string npc) => host.RunOf(npc)?.Bottom.Goal;

    [TestMethod]
    [DataRow(false, false, DisplayName = "out of combat mode")]
    [DataRow(true, true, DisplayName = "in combat mode with the turn-based option on and no round")]
    public void A_hero_with_no_fidget_asks_its_tile_sharer_to_move_and_does_not_attack(bool inCombat, bool turnBased)
    {
        var (f, host) = Stacked(both: false, heroInCombat: inCombat, turnBased);
        using var _ = f;
        var started = 0;

        Assert.AreEqual(HeroAttackStart.TileSharer, host.HeroStartsAttack(true, false, false, () => ++started > 0));

        Assert.AreEqual(0, started);
        Assert.AreEqual(GoalType.PleaseMove, Goal(host, f.A));
        Assert.AreEqual(AiSchedulerRules.Pc, host.RunOf(f.A)!.Bottom.Target, "it moves away from the hero");
    }

    [TestMethod]
    public void A_hero_holding_its_combat_mode_fidget_attacks_from_a_shared_tile()
    {
        var (f, host) = Stacked(both: true, heroInCombat: true);
        using var _ = f;
        var started = 0;

        Assert.AreEqual(HeroAttackStart.Started, host.HeroStartsAttack(true, false, false, () => ++started > 0));

        Assert.AreEqual(1, started);
        Assert.IsNull(Goal(host, f.A));
        Assert.IsNull(Goal(host, f.B));
    }

    [TestMethod]
    [DataRow(true, false, DisplayName = "Body of Air")]
    [DataRow(false, true, DisplayName = "an equal attack queued")]
    public void A_start_refused_before_the_run_steps_the_others_apart_and_leaves_the_fidgeting_hero_out(bool bodyOfAir, bool equal)
    {
        var (f, host) = Stacked(both: true, heroInCombat: true);
        using var _ = f;
        var asked = 0;

        Assert.AreEqual(HeroAttackStart.Refused, host.HeroStartsAttack(true, bodyOfAir, equal, () => { asked++; return false; }));

        Assert.AreEqual(0, asked);
        Assert.IsNull(Goal(host, f.A), "the smaller handle stays");
        Assert.AreEqual(GoalType.PleaseMove, Goal(host, f.B));
        Assert.AreEqual(f.A, host.RunOf(f.B)!.Bottom.Target);
    }

    [TestMethod]
    public void A_refused_run_start_has_ended_the_heros_fidget_so_the_others_step_away_from_it()
    {
        var (f, host) = Stacked(both: true, heroInCombat: true);
        using var _ = f;

        // The refused run start has made its level-3 interrupt.
        Assert.AreEqual(HeroAttackStart.Refused, host.HeroStartsAttack(true, false, false, () => { f.Session.InterruptGoals(AiSchedulerRules.Pc, 3); return false; }));

        Assert.AreEqual(AiSchedulerRules.Pc, host.RunOf(f.A)!.Bottom.Target);
        Assert.AreEqual(AiSchedulerRules.Pc, host.RunOf(f.B)!.Bottom.Target);
    }

    private static void EntersCombat(AreaAiHost host, string npc) =>
        Assert.AreEqual(GameSessionDisposition.Changed, host.EnterCombatMode(npc)?.Disposition);

    [TestMethod]
    [DataRow(false, DisplayName = "turn-based option off: the entry starts the fidget")]
    [DataRow(true, DisplayName = "turn-based option on: the entry starts none, a done run does")]
    public void An_idle_npc_in_combat_mode_holds_its_fidget_and_is_busy_for_the_tile_sharer_rules(bool turnBased)
    {
        var (f, host) = Stacked(both: true, heroInCombat: false, turnBased);
        using var _ = f;
        EntersCombat(host, f.A);
        Assert.AreEqual(turnBased ? null : GoalType.Fidget, Goal(host, f.A));
        if (turnBased) host.IdleRestart(f.A, default);

        Assert.AreEqual(GoalType.Fidget, Goal(host, f.A));
        CollectionAssert.AreEqual(new[] { f.A }, host.TileCritters(f.B).Where(c => c.Busy).Select(c => c.Id).ToArray());
        Assert.IsFalse(AiTileSharerRules.AskBlocker(host, f.A), "as the source it finds nobody");
        Assert.AreEqual(1, AiTileSharerRules.StepApart(host, f.B), "the step apart does not count it: only B is asked to leave the hero");
        Assert.AreEqual(GoalType.Fidget, Goal(host, f.A));
        Assert.AreEqual(GoalType.PleaseMove, Goal(host, f.B));
    }

    [TestMethod]
    public void An_idle_npc_in_combat_mode_is_neither_named_as_blocker_nor_asked_to_move()
    {
        var (f, host) = Stacked(both: false, heroInCombat: false);
        using var _ = f;
        EntersCombat(host, f.A);
        var tile = host.TileCritters(f.A);

        Assert.IsFalse(AiTileSharerRules.AskBlocker(host, AiSchedulerRules.Pc));
        Assert.IsFalse(AiTileSharerRules.PleaseMove(host, tile.Single(c => c.Pc), tile.Single(c => c.Id == f.A)));
        Assert.AreEqual(GoalType.Fidget, Goal(host, f.A));

        host.LeaveCombatMode(f.A);

        Assert.IsNull(Goal(host, f.A), "leaving combat mode ends the fidget");
    }

    [TestMethod]
    public void A_refused_start_gate_asks_nobody()
    {
        var (f, host) = Stacked(both: true, heroInCombat: false);
        using var _ = f;

        Assert.AreEqual(HeroAttackStart.GateRefused, host.HeroStartsAttack(false, true, true, () => true));

        Assert.IsNull(Goal(host, f.A));
        Assert.IsNull(Goal(host, f.B));
    }

    private static AreaObjectRecord AutoAnimating(AreaObjectRecord row) =>
        row with { EffectiveFields = [.. row.EffectiveFields.Select(f => f.Slot == 37 ? f with { Number = 0x2 } : f)] };

    private static (AreaAiHostRebindTests.Fixture F, AreaAiHost Host) StackedWithAutoAnimator()
    {
        var f = AreaAiHostRebindTests.Open(changeB: AutoAnimating);
        var hero = AreaAiHostRebindTests.HeroCell;
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [new(f.A, f.RowA, hero), new(f.B, f.RowB, hero)]));
        // The first frame is the load's insert of the auto-animator into its sector.
        host.Frame(0);
        return (f, host);
    }

    [TestMethod]
    public void An_auto_animating_npc_out_of_combat_is_busy_for_the_tile_sharer_rules()
    {
        var (f, host) = StackedWithAutoAnimator();
        using var _ = f;
        var tile = host.TileCritters(f.A);

        Assert.AreEqual(GoalType.Fidget, Goal(host, f.B), "the auto-animator holds its fidget run");
        CollectionAssert.AreEqual(new[] { f.B }, tile.Where(c => c.Busy).Select(c => c.Id).ToArray());
        Assert.IsFalse(AiTileSharerRules.AskBlocker(host, f.B), "as the source it finds nobody");
        Assert.IsFalse(AiTileSharerRules.PleaseMove(host, tile.Single(c => c.Pc), tile.Single(c => c.Id == f.B)), "it is not asked to move");
        Assert.AreEqual(1, AiTileSharerRules.StepApart(host, f.A), "the step apart does not count it: only A is asked to leave the hero");
        Assert.AreEqual(GoalType.Fidget, Goal(host, f.B));
        Assert.AreEqual(GoalType.PleaseMove, Goal(host, f.A));
    }

    [TestMethod]
    public void An_elemental_bodys_write_of_the_bit_makes_the_npc_busy()
    {
        var (f, host) = Stacked(both: true, heroInCombat: false);
        using var _ = f;
        Assert.IsFalse(host.TileCritters(f.A).Any(c => c.Busy), "setup: nobody is busy");

        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.WriteObjectFlag(f.Session.Version, f.A, SessionObjectFlagField.Critter2, 0x2, true, false).Disposition);
        host.Frame(2);

        CollectionAssert.AreEqual(new[] { f.A }, host.TileCritters(f.B).Where(c => c.Busy).Select(c => c.Id).ToArray());
    }
}
