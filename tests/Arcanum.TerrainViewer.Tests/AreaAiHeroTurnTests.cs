using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// ARC-COMBAT-3665: the PC victim's response in turn-based combat (0x4A9AD0 → 0x4B6E70). A hero hit out of combat mode enters it, the entry starts a round and the turn goes to the attacker. Invented
/// sectors and NPCs (the rebind tests' fixture), no original data. The scan lists B, the attacker A and the hero, so a round starts at B unless the turn is set.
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
        Assert.AreEqual(2, Round(f).SubturnStarts, "the round's own first subturn, then the attacker's");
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

        Assert.AreEqual(SessionCombatant.Critter(taken ? f.A : f.B), Round(f).Actor, host.TraceOf(f.A)?.Reaction);
        Assert.AreEqual(taken ? 2 : 1, Round(f).SubturnStarts);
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

        Assert.AreEqual(SessionCombatant.Critter(f.B), Round(f).Actor);
        Assert.AreEqual(1, Round(f).SubturnStarts);
    }

    [TestMethod]
    public void A_hero_already_in_combat_mode_keeps_the_round_s_turn()
    {
        var (f, host, world) = Open();
        using var fixture = f;
        Assert.AreEqual(GameSessionFailure.None,
            f.Session.SetCombatMode(f.Session.Version, SessionCombatant.Hero, true, new SessionCombatModeContext { TurnBased = true, World = world }).Failure);

        host.SpellAttacked(f.A, AreaHeroRunsHost.Hero);

        Assert.AreEqual(SessionCombatant.Critter(f.B), Round(f).Actor);
        Assert.AreEqual(1, Round(f).SubturnStarts);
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
