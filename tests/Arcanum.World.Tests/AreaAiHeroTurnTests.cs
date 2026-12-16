using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// ARC-COMBAT-3665: the PC victim's response in turn-based combat (0x4A9AD0 → 0x4B6E70). A hero hit out of combat mode enters it, the entry starts a round and the turn goes to the attacker. Invented
/// sectors and NPCs (the rebind tests' fixture), no original data. The scan lists B, the attacker A and the hero, so B heads the round's order.
/// ARC-COMBAT-3833: the entry gives the new round's turn to the hero (0x4B3F80); the Original setting first plays B's truncated subturn.
/// </summary>
[TestClass]
public sealed class AreaAiHeroTurnTests
{
    private const int SpeedA = 7, SpeedB = 9;

    private static (AreaAiHostRebindTests.Fixture F, AreaAiHost Host, AreaCombatWorld World) Open(bool turnBased = true)
    {
        var f = AreaAiHostRebindTests.Open();
        var world = new AreaCombatWorld(AreaAiHostRebindTests.Map,
            () => [Candidate(SessionCombatant.Critter(f.B)), Candidate(SessionCombatant.Critter(f.A)), Candidate(SessionCombatant.Hero)],
            entity => new SessionCombatantFacts { Speed = entity == f.A ? SpeedA : SpeedB, Life = new LifeFacts() });
        var context = turnBased ? new SessionCombatModeContext { TurnBased = true, World = world } : SessionCombatModeContext.RealTime;
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f)]) with { HeroCombatMode = () => context });
        host.DrainNotices();
        return (f, host, world);
    }

    private static AreaScanCritter Candidate(SessionCombatant combatant) => new(combatant, AreaAiHostRebindTests.HeroCell, 0, null);

    private static SessionCombatRound Round(AreaAiHostRebindTests.Fixture f) => f.Session.QueryCombatRound() ?? throw new AssertFailedException("no round");

    [TestMethod]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void A_hero_hit_out_of_combat_mode_hands_the_turn_of_its_new_round_to_a_foreign_attacker(RuleMode mode)
    {
        var (f, host, _) = Open();
        using var fixture = f;
        f.Session.SelectRules(mode);

        host.SpellAttacked(f.A, AreaHeroRunsHost.Hero);

        Assert.IsTrue(f.Session.QueryCombatMode(SessionCombatant.Hero));
        Assert.AreEqual(SessionCombatant.Critter(f.A), Round(f).Actor, host.TraceOf(f.A)?.Reaction);
        Assert.AreEqual(SpeedA, Round(f).ActionPoints, "a fresh grant of max(5, speed)");
        Assert.AreEqual(mode == RuleMode.Original ? 3 : 2, Round(f).SubturnStarts, "the entry's subturns (the head's truncated one in the original, the hero's), then the attacker's");
    }

    [TestMethod]
    [DataRow(RuleMode.Steamwoven, false)]
    [DataRow(RuleMode.Original, true)]
    public void The_turn_goes_to_the_hero_s_own_follower_only_in_the_original(RuleMode mode, bool taken)
    {
        var (f, host, _) = Open();
        using var fixture = f;
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ForceJoinParty(f.Session.Version, f.A).Disposition, "setup: A follows the hero");
        f.Session.SelectRules(mode);

        host.SpellAttacked(f.A, AreaHeroRunsHost.Hero);

        Assert.AreEqual(taken ? SessionCombatant.Critter(f.A) : SessionCombatant.Hero, Round(f).Actor, host.TraceOf(f.A)?.Reaction);
        Assert.AreEqual(taken ? 3 : 1, Round(f).SubturnStarts);
    }

    // ARC-COMBAT-3666: the returning boomerang's response (0x4A9AD0 → 0x4B6E70) hands the new round's turn to what the shot was fired at; a round refuses the attack (0x4B8230).
    [TestMethod]
    public void A_boomerang_back_to_a_hero_out_of_combat_mode_hands_the_turn_to_its_critter_target()
    {
        var (f, host, _) = Open();
        using var fixture = f;

        Assert.IsFalse(host.HeroBoomerangBack(f.A));

        Assert.AreEqual(SessionCombatant.Critter(f.A), Round(f).Actor, host.TraceOf(f.A)?.Reaction);
    }

    [TestMethod]
    [DataRow(null, DisplayName = "no target")]
    [DataRow("sector:1:2", DisplayName = "an object that is no critter")]
    public void A_boomerang_back_without_a_critter_target_leaves_the_turn(string? target)
    {
        var (f, host, _) = Open();
        using var fixture = f;

        host.HeroBoomerangBack(target);

        Assert.AreEqual(SessionCombatant.Hero, Round(f).Actor);
        Assert.AreEqual(1, Round(f).SubturnStarts);
    }

    // ARC-COMBAT-3848 (NB6): an NPC whose boomerang is back and that was out of combat mode hands the running round's turn to its target, the hero too.
    [TestMethod]
    public void An_npcs_boomerang_back_from_the_hero_hands_the_round_s_turn_to_the_hero()
    {
        var (f, host, world) = Open();
        using var fixture = f;
        Assert.AreEqual(GameSessionDisposition.Changed,
            f.Session.SetCombatMode(f.Session.Version, SessionCombatant.Hero, true, new SessionCombatModeContext { TurnBased = true, World = world }).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.SetCombatTurn(f.Session.Version, SessionCombatant.Critter(f.B), world).Disposition, "setup: B holds the turn");

        Assert.IsFalse(host.NpcBoomerangBack(f.A, AiSchedulerRules.Pc), "no attack in a round");

        Assert.AreEqual(SessionCombatant.Hero, Round(f).Actor, host.TraceOf(f.A)?.Reaction);
    }

    [TestMethod]
    public void A_hero_already_in_combat_mode_keeps_the_round_s_turn()
    {
        var (f, host, world) = Open();
        using var fixture = f;
        Assert.AreEqual(GameSessionFailure.None,
            f.Session.SetCombatMode(f.Session.Version, SessionCombatant.Hero, true, new SessionCombatModeContext { TurnBased = true, World = world }).Failure);

        host.SpellAttacked(f.A, AreaHeroRunsHost.Hero);

        Assert.AreEqual(SessionCombatant.Hero, Round(f).Actor);
        Assert.AreEqual(1, Round(f).SubturnStarts);
    }

    // ARC-COMBAT-3833 (ledger ATB16): the head's truncated subturn of an entry, played by the AI host.
    [TestMethod]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void The_head_of_an_entry_s_round_gets_a_truncated_subturn_only_in_the_original(RuleMode mode)
    {
        var original = mode == RuleMode.Original;
        var (f, host, world) = Open();
        using var fixture = f;
        f.Session.SelectRules(mode);

        var entered = f.Session.SetCombatMode(f.Session.Version, SessionCombatant.Hero, true, new SessionCombatModeContext { TurnBased = true, World = world, Entry = host });

        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (entered.Disposition, entered.Failure));
        Assert.AreEqual((1, SessionCombatant.Hero), (Round(f).Turn, Round(f).Actor), "the head's pass ends no subturn: the turn is the hero's");
        Assert.AreEqual(original ? 2 : 1, Round(f).SubturnStarts);
        Assert.AreEqual(original ? Round(f).SubturnStarts - 1 : -1, host.HookedSubturn, "the head's hook ran");
        StringAssert.Contains(host.TraceOf(f.B)?.Reaction ?? "", original ? "truncated subturn" : "");
        Assert.AreEqual(0, f.Session.QueryGoals().RunsOf(f.B).Length, "nothing the head started goes on");
    }

    // The turn set's interrupt is level 3 (0x424070): a walk the head holds ends, the casting attempt's priority 4 goes on.
    [TestMethod]
    [DataRow(GoalType.MoveToTile, false)]
    [DataRow(GoalType.AttemptSpell, true)]
    public void The_cut_of_the_head_s_subturn_ends_what_a_level_3_interrupt_can_end(GoalType goal, bool survives)
    {
        var (f, host, world) = Open();
        using var fixture = f;
        f.Session.SelectRules(RuleMode.Original);
        Assert.AreEqual(GameSessionFailure.None, f.Session.StartCombatRound(f.Session.Version, world).Failure);
        ISessionCombatEntry entry = host;
        entry.PlayHeadSubturn();
        var started = f.Session.StartGoal(new(f.B, GoalStarters.NoInterrupt, new GoalFrame(goal)), new Ports());
        Assert.IsTrue(started.Started, $"{started.Failure} {started.Outcome}");

        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.SetCombatTurn(f.Session.Version, SessionCombatant.Hero, world).Disposition);
        entry.CutHeadSubturn();

        Assert.AreEqual(survives ? 1 : 0, f.Session.QueryGoals().RunsOf(f.B).Length);
        Assert.AreEqual(SessionCombatant.Hero, Round(f).Actor);
    }

    // An aggressive spell's notice enters the hero into combat mode from inside the spell run, where the goal table refuses every call; the busy flag is the session's own, set here by reflection.
    [TestMethod]
    public void A_round_start_met_with_a_busy_goal_table_is_followed_at_the_next_observation()
    {
        var (f, host, world) = Open();
        using var fixture = f;
        f.Session.SelectRules(RuleMode.Original);
        Assert.IsTrue(f.Session.StartGoal(new(f.A, GoalStarters.NoInterrupt, new GoalFrame(GoalType.MoveToTile)), new Ports()).Started);
        var busy = typeof(GameSessionOwner).GetField("_spellRunsBusy", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;

        busy.SetValue(f.Session, true);
        var entered = f.Session.SetCombatMode(f.Session.Version, SessionCombatant.Hero, true, new SessionCombatModeContext { TurnBased = true, World = world, Entry = host });
        busy.SetValue(f.Session, false);

        Assert.AreEqual((GameSessionFailure.None, SessionCombatant.Hero), (entered.Failure, Round(f).Actor));
        Assert.AreEqual(1, f.Session.QueryGoals().RunsOf(f.A).Length, "the table was busy");
        host.ObserveRound();
        Assert.AreEqual(0, f.Session.QueryGoals().RunsOf(f.A).Length, "the round's start interrupts the walk");
    }

    // ARC-COMBAT-3850: the round an attacked hero's entry starts stops the hero's walk and approaches with no call of the viewer's own: the AI host follows the round (0x4B71E0's sweep, 0x424310) and hands
    // each ended hero run to the hero runs host, whose end node stops the route (the viewer wires HeroEnds so). Original follows it inside the entry (the head's subturn; an entry from inside a spell run
    // finds the table busy and waits), Steamwoven at the next observation. A far approach is walked by the viewer's route follower, which the end node stops too.
    [TestMethod]
    [DataRow(RuleMode.Steamwoven, GoalType.MoveToTile, false)]
    [DataRow(RuleMode.Original, GoalType.MoveToTile, false)]
    [DataRow(RuleMode.Steamwoven, GoalType.Talk, false)]
    [DataRow(RuleMode.Original, GoalType.Talk, false)]
    [DataRow(RuleMode.Steamwoven, GoalType.UseObject, false)]
    [DataRow(RuleMode.Original, GoalType.UseObject, false)]
    [DataRow(RuleMode.Steamwoven, GoalType.PickupItem, false)]
    [DataRow(RuleMode.Original, GoalType.PickupItem, false)]
    [DataRow(RuleMode.Steamwoven, GoalType.UseItem, false)]
    [DataRow(RuleMode.Original, GoalType.UseItem, false)]
    [DataRow(RuleMode.Steamwoven, GoalType.Talk, true)]
    [DataRow(RuleMode.Steamwoven, GoalType.UseItem, true)]
    [DataRow(RuleMode.Original, GoalType.UseItem, true)]
    public void The_round_an_attacked_hero_s_entry_starts_stops_its_walk_and_approaches(RuleMode mode, GoalType goal, bool farRoute)
    {
        var (f, host, _) = Open();
        using var fixture = f;
        f.Session.SelectRules(mode);
        var feet = new AreaHeroRunsHostTests.Feet { Tile = AreaAiHostRebindTests.HeroCell, Far = farRoute };
        var far = new CellCoord(feet.Tile.X + 20, feet.Tile.Y);
        feet.Npc = far;
        var hero = new AreaHeroRunsHost(f.Session, feet);
        host.HeroEnds = end => hero.EndNodes(end);
        Assert.IsTrue(goal switch
        {
            GoalType.Talk => hero.Talk("npc:1", run: false),
            GoalType.UseObject => hero.Use("obj:1:2:3", container: false, run: false),
            GoalType.PickupItem => hero.Pickup("obj:1:2:3", run: false),
            GoalType.UseItem => hero.UseItem("item:key", "npc:1", run: false, noWalk: false),
            _ => hero.Walk(far, false) == HeroWalkRunResult.Started,
        });
        var step = new FrameStep(f.Session, AreaAiTestSteps.NoAi) { GoalSteps = new AreaGoalStepRouter(() => null, new AreaAiGoalSteps(() => null), null, null, null, null, null, () => hero) };
        step.AdvanceHost(20);
        step.AdvanceHost(20);
        var run = f.Session.QueryGoals().RunsOf(AreaHeroRunsHost.Hero).Single();
        var walking = run.Frames.First(frame => frame.Goal == GoalType.MoveToTile).Tile ?? throw new AssertFailedException("setup: the run has a walk");
        Assert.AreEqual(farRoute ? 0 : 1, feet.Steps.Count, "setup: a step is under way, or the route follows the far goal");
        if (!farRoute) feet.Following = walking; // the viewer's route follows the table's walk
        Assert.AreEqual(walking, feet.Following, "setup: the hero walks");
        Assert.IsNull(f.Session.QueryCombatRound(), "setup: no round before the attack");

        host.SpellAttacked(f.A, AreaHeroRunsHost.Hero);
        if (mode == RuleMode.Steamwoven) host.ObserveRound(); // the host's frame and every goal step observe the round

        Assert.IsNotNull(f.Session.QueryCombatRound());
        Assert.AreEqual(0, f.Session.QueryGoals().RunsOf(AreaHeroRunsHost.Hero).Length);
        Assert.IsNull(feet.Following, "the route stopped");
        Assert.AreEqual(walking, feet.Stops.Single().Destination);
        step.AdvanceHost(500);
        Assert.AreEqual(farRoute ? 0 : 1, feet.Steps.Count, "no further step");
    }

    private sealed class Ports : IGoalStartPorts
    {
        public bool GatePasses(GoalStartRequest request) => true;
        public bool Loading => false;
        public bool IsDestroyed(string owner) => false;
    }

    [TestMethod]
    public void Without_turn_based_combat_there_is_no_round_to_set()
    {
        var (f, host, _) = Open(turnBased: false);
        using var fixture = f;

        host.SpellAttacked(f.A, AreaHeroRunsHost.Hero);

        Assert.IsTrue(f.Session.QueryCombatMode(SessionCombatant.Hero));
        Assert.IsNull(f.Session.QueryCombatRound());
    }
}
