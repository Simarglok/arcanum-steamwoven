using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Session.Tests;

/// <summary>The rules of the hero's combat mode that walk the whole follower tree (0x441260 by 0x4B3D90 and 0x4AA580): who follows a companion counts like the companion.</summary>
[TestClass]
public sealed class FollowerTree6898Tests
{
    private const string Virgil = "oid:virgil", Imp = "oid:imp", Rat = "oid:rat";

    // The hero leads Virgil, Virgil the imp, the imp the rat.
    private static GameSessionOwner Owner()
    {
        var owner = CombatModeTests.Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, Virgil).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinLeader(owner.Version, Imp, Virgil).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinLeader(owner.Version, Rat, Imp).Disposition);
        return owner;
    }

    private static SessionCombatExit FoeOf(string entity) => new() { Threats = [new(SessionCombatant.Critter(entity), Active: true, Fighting: true)] };

    [TestMethod]
    public void A_foe_of_anybody_of_the_tree_holds_the_hero_in_combat_mode()
    {
        using var owner = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.SetCombatMode(owner.Version, SessionCombatant.Hero, true, new()).Disposition);
        foreach (var entity in new[] { Virgil, Imp, Rat }) Assert.IsFalse(owner.QueryCanExitCombatMode(FoeOf(entity)), entity);
        Assert.IsTrue(owner.QueryCanExitCombatMode(FoeOf("oid:stranger")));
        Assert.AreEqual(SessionCombatModeRefusal.UnderAttack, owner.LeaveHeroCombatMode(owner.Version, new(), FoeOf(Imp)).Refusal);
        // One that waits left the array of its leader, and who follows it left the tree with it.
        Assert.AreEqual(GameSessionDisposition.Changed, owner.WaitParty(owner.Version, Imp).Disposition);
        Assert.IsTrue(owner.QueryCanExitCombatMode(FoeOf(Imp)));
        Assert.IsTrue(owner.QueryCanExitCombatMode(FoeOf(Rat)));
    }

    [TestMethod]
    public void The_hero_entering_combat_mode_lets_the_whole_tree_attack()
    {
        using var owner = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.StopAttacking(owner.Version, new() { Combatant = SessionCombatant.Hero }).Disposition);
        foreach (var entity in new[] { Virgil, Imp, Rat }) Assert.IsTrue(owner.QueryDanger(entity).Flags.HasFlag(DangerFlags.NoAttack), entity);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.SetCombatMode(owner.Version, SessionCombatant.Hero, true, new()).Disposition);
        foreach (var entity in new[] { Virgil, Imp, Rat }) Assert.IsFalse(owner.QueryDanger(entity).Flags.HasFlag(DangerFlags.NoAttack), entity);
    }
}
