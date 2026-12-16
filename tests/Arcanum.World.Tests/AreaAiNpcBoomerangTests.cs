using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// ARC-COMBAT-3848 (0x4A9AD0, ledger BR8–BR10 and NB rows): an NPC whose boomerang is back responds to what it was thrown at: combat mode, the player's "auto attack" option, the goal tests and
/// the attack starter; the player's dialog ends only in the Original setting. Invented sectors and NPCs (the rebind tests' fixture), no original data.
/// </summary>
[TestClass]
public sealed class AreaAiNpcBoomerangTests
{
    private static (AreaAiHostRebindTests.Fixture F, AreaAiHost Host, List<string> Ended) Open(bool autoAttack = true)
    {
        var f = AreaAiHostRebindTests.Open();
        var ended = new List<string>();
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f)]) with
        {
            HeroAutoAttack = () => autoAttack, ConversationPartner = () => f.B, ConversationEnded = ended.Add,
        });
        host.DrainNotices();
        return (f, host, ended);
    }

    [TestMethod]
    [DataRow(true, true)]
    [DataRow(false, false)]
    public void The_thrower_enters_combat_mode_and_attacks_the_target_again_only_with_the_players_auto_attack(bool autoAttack, bool attacks)
    {
        var (f, host, _) = Open(autoAttack);
        using var __ = f;

        Assert.AreEqual(attacks, host.NpcBoomerangBack(f.A, AiSchedulerRules.Pc), host.TraceOf(f.A)?.Perform);

        Assert.IsTrue(f.Session.QueryCombatMode(SessionCombatant.Critter(f.A)));
        // Without the attack the entry's fidget is what the thrower holds (ARC-COMBAT-4061).
        Assert.AreEqual(attacks ? Arcanum.Simulation.Goals.GoalType.Attack : Arcanum.Simulation.Goals.GoalType.Fidget, host.RunOf(f.A)?.Bottom.Goal);
    }

    [TestMethod]
    public void A_flight_with_no_target_only_enters_combat_mode()
    {
        var (f, host, _) = Open();
        using var __ = f;

        Assert.IsFalse(host.NpcBoomerangBack(f.A, null));

        Assert.IsTrue(f.Session.QueryCombatMode(SessionCombatant.Critter(f.A)));
        Assert.AreEqual(Arcanum.Simulation.Goals.GoalType.Fidget, host.RunOf(f.A)?.Bottom.Goal);
    }

    [TestMethod]
    public void A_thrower_that_is_its_own_target_does_nothing()
    {
        var (f, host, ended) = Open();
        using var __ = f;

        Assert.IsFalse(host.NpcBoomerangBack(f.A, f.A));

        Assert.IsFalse(f.Session.QueryCombatMode(SessionCombatant.Critter(f.A)));
        Assert.AreEqual(0, ended.Count);
    }

    [TestMethod]
    [DataRow(RuleMode.Steamwoven, false)]
    [DataRow(RuleMode.Original, true)]
    public void The_players_dialog_ends_only_in_the_original(RuleMode mode, bool ends)
    {
        var (f, host, ended) = Open();
        using var __ = f;
        f.Session.SelectRules(mode);

        host.NpcBoomerangBack(f.A, AiSchedulerRules.Pc);

        Assert.AreEqual(ends, ended.Count == 1);
    }
}
