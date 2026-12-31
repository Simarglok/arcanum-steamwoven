using Arcanum.Data.Characters;
using Arcanum.Scripting.Dialog;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Party;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.InventoryStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

/// <summary>A dead companion is out of the follower array (0x45DA20 calls the forced leave 0x45DFC0; ledger CW12, R6887-9, R6887-17) until a raise puts it at the end again. Items and amounts are the synthetic seed's.</summary>
[TestClass]
public sealed class DeadFollower6896Tests
{
    private const string Hero = SessionEventKinds.PlayerEntity, Virgil = "virgil", Dog = "oid:dog", Imp = "oid:imp";
    private const int Ring = 2804;
    private static readonly DialogParticipantId Pc = new(1), Merchant = new(2);
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;
    private static readonly SessionItemKind GoldPile = new(SessionItemType.Gold, 9056, 3200, 33200);

    private static GameSessionOwner Party(params string[] followers)
    {
        var owner = HeroStateTests.CreateWith(HeroStateTests.HalfElf());
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, Seed()).Failure);
        foreach (var entity in followers) Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, entity).Disposition);
        return owner;
    }

    private static SessionLifeTarget Npc(string entity) => SessionLifeTarget.Critter(entity, new LifeFacts(), LifeState.Unharmed);
    private static void Kill(GameSessionOwner owner, string entity) => Assert.AreEqual(GameSessionDisposition.Changed, owner.Kill(owner.Version, Npc(entity)).Disposition);

    private static void Raise(GameSessionOwner owner, string entity)
    {
        owner.RaisedFollowers.Bind(_ => new(null, PartyStateTests.Facts(), null), null);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.Heal(owner.Version, Npc(entity), new LifeHeal { Full = true, Resurrect = true }).Disposition);
    }

    private static string? Participant(DialogParticipantId participant) => participant == Merchant ? "merchant" : null;
    private static string[] Living(GameSessionOwner owner) => [.. owner.QueryParty().Followers.Select(f => f.Entity)];
    private static string[] WithDead(GameSessionOwner owner) => [.. owner.QueryParty().FollowersWithDead.Select(f => f.Entity)];

    [TestMethod]
    public void The_array_and_the_tree_leave_the_dead_out_and_the_order_and_the_leader_stay()
    {
        using var owner = Party(Virgil, Dog);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinLeader(owner.Version, Imp, Virgil).Disposition);
        CollectionAssert.AreEqual(new[] { Virgil, Dog, Imp }, owner.QueryFollowerTree(Hero).ToArray());
        Kill(owner, Virgil);
        CollectionAssert.AreEqual(new[] { Dog }, Living(owner));
        CollectionAssert.AreEqual(new[] { Dog }, owner.QueryFollowers(Hero).ToArray());
        CollectionAssert.AreEqual(new[] { Dog }, owner.QueryFollowerTree(Hero).ToArray(), "who follows the dead one is out of the tree with it");
        CollectionAssert.AreEqual(new[] { Imp }, owner.QueryFollowers(Virgil).ToArray(), "and still in the dead one's own array");
        CollectionAssert.AreEqual(new[] { Virgil, Dog }, WithDead(owner));
        CollectionAssert.AreEqual(new[] { Virgil, Dog, Imp }, owner.QueryFollowerTreeWithDead(Hero).ToArray());
        Assert.AreEqual(Hero, owner.QueryLeader(Virgil));

        using var loaded = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));
        CollectionAssert.AreEqual(new[] { Dog }, Living(loaded));
        CollectionAssert.AreEqual(new[] { Virgil, Dog }, WithDead(loaded), "a save keeps the place");

        Raise(owner, Virgil);
        CollectionAssert.AreEqual(new[] { Dog, Virgil }, Living(owner), "the raise puts it at the end");
        CollectionAssert.AreEqual(new[] { Dog, Virgil, Imp }, owner.QueryFollowerTree(Hero).ToArray());
    }

    [TestMethod]
    public void A_dead_follower_of_an_npc_is_out_of_its_leaders_array()
    {
        using var owner = Party();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinLeader(owner.Version, Imp, Dog).Disposition);
        Kill(owner, Imp);
        Assert.AreEqual(0, owner.QueryFollowers(Dog).Count);
        CollectionAssert.AreEqual(new[] { Imp }, owner.QueryFollowerTreeWithDead(Dog).ToArray());
        Assert.AreEqual(Dog, owner.QueryLeader(Imp));
    }

    [TestMethod]
    public void A_death_the_dying_script_stops_leaves_it_in_the_array_and_the_script_finds_it_there()
    {
        using var owner = Party(Virgil, Dog);
        var goesOn = false;
        string[] during = [];
        owner.DyingScript = _ => { during = Living(owner); return goesOn; };
        Kill(owner, Virgil);
        CollectionAssert.AreEqual(new[] { Virgil, Dog }, during);
        CollectionAssert.AreEqual(new[] { Virgil, Dog }, Living(owner), "0x45DA20 ends before its forced leave");
        List<string> asked = [];
        owner.LeaderKillingScript = request => asked.Add(request.Follower);
        owner.RunLeaderKilling("oid:rat");
        CollectionAssert.AreEqual(new[] { Virgil, Dog }, asked);

        CollectionAssert.AreEqual(new[] { Virgil, Dog }, owner.QueryTransferMoveList(new()).Travelling.ToArray(), "the move list walks the array");

        goesOn = true;
        Kill(owner, Dog);
        CollectionAssert.AreEqual(new[] { Dog }, owner.QueryTransferMoveList(new()).Left.ToArray());
        CollectionAssert.AreEqual(new[] { Virgil, Dog }, during);
        CollectionAssert.AreEqual(new[] { Virgil }, Living(owner));
        asked.Clear();
        owner.RunLeaderKilling(Dog);
        CollectionAssert.AreEqual(new[] { Virgil, Dog }, asked, "the victim itself leaves after the loop");
    }

    [TestMethod]
    public void One_the_map_has_dead_is_in_the_array_when_it_joins_after_a_raise()
    {
        using var owner = Party();
        var body = SessionLifeTarget.Critter("corpse", new LifeFacts(), LifeState.Unharmed with { HitPointDamage = LifeLimits.DeathHitPointDamage });
        Assert.AreEqual(GameSessionDisposition.Changed, owner.Heal(owner.Version, body, new LifeHeal { Full = true, Resurrect = true }).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, "corpse").Disposition);
        CollectionAssert.AreEqual(new[] { "corpse" }, Living(owner));
    }

    [TestMethod]
    public void The_item_condition_and_the_hand_over_pass_the_corpse_by()
    {
        using var owner = Party(Virgil);
        var hold = new SessionDialogItemHoldPort(owner, Pc, Participant, _ => null);
        var take = new SessionDialogItemTakePort(owner, Pc, Participant, _ => Accept);
        Assert.IsTrue(hold.PartyHolds(new(Merchant, Pc, Ring)));
        Kill(owner, Virgil);
        Assert.IsFalse(hold.PartyHolds(new(Merchant, Pc, Ring)));
        var before = owner.QueryHolderItems(Virgil)!.Count;
        Assert.AreEqual(DialogCommandResult.Applied, take.Execute(new(Merchant, Pc, Ring)));
        Assert.IsNull(take.LastResult, "nobody of the party holds one");
        Assert.AreEqual(before, owner.QueryHolderItems(Virgil)!.Count);

        Raise(owner, Virgil);
        Assert.IsTrue(hold.PartyHolds(new(Merchant, Pc, Ring)));
        Assert.AreEqual(DialogCommandResult.Applied, take.Execute(new(Merchant, Pc, Ring)));
        Assert.AreEqual(before - 1, owner.QueryHolderItems(Virgil)!.Count);
    }

    [TestMethod]
    public void The_gold_of_the_corpse_neither_counts_nor_pays()
    {
        using var owner = Party(Virgil);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.GiveGoldToNpc(owner.Version, Virgil, 100, GoldPile, Accept).Disposition);
        var own = owner.QueryGold();
        var port = new SessionDialogGoldPort(owner, Pc, Participant, GoldPile, Accept, false);
        int Total() => port.Total(new(Pc));
        Assert.AreEqual(own + 100, Total());
        Kill(owner, Virgil);
        Assert.AreEqual(own, Total());
        Assert.AreEqual(DialogCommandResult.Applied, port.Execute(new(Pc, Merchant, -(own + 40))));
        Assert.AreEqual((0, 100), (owner.QueryGold(), owner.QueryNpcGold(Virgil)));

        Raise(owner, Virgil);
        Assert.AreEqual(100, Total());
        Assert.AreEqual(DialogCommandResult.Applied, port.Execute(new(Pc, Merchant, -40)));
        Assert.AreEqual(60, owner.QueryNpcGold(Virgil));
    }

    [TestMethod]
    public void An_enemy_of_the_dead_one_does_not_hold_the_hero_in_combat_mode()
    {
        using var owner = Party(Virgil);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.SetCombatMode(owner.Version, SessionCombatant.Hero, true, new()).Disposition);
        var exit = new SessionCombatExit { Threats = [new(SessionCombatant.Critter(Virgil), Active: true, Fighting: true)] };
        Assert.IsFalse(owner.QueryCanExitCombatMode(exit));
        Kill(owner, Virgil);
        Assert.IsTrue(owner.QueryCanExitCombatMode(exit));
    }

    [TestMethod]
    public void A_sneaking_companion_and_who_follows_it_are_hidden_no_more_at_its_death()
    {
        using var owner = Party(Virgil, Dog);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinLeader(owner.Version, Imp, Virgil).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ToggleHeroConcealment(owner.Version).Disposition);
        CollectionAssert.AreEquivalent(new[] { Virgil, Dog, Imp }, owner.QueryConcealment().Npcs.ToArray());
        Kill(owner, Virgil);
        CollectionAssert.AreEqual(new[] { Dog }, owner.QueryConcealment().Npcs.ToArray());
        Raise(owner, Virgil);
        CollectionAssert.AreEquivalent(new[] { Virgil, Dog, Imp }, owner.QueryConcealment().Npcs.ToArray(), "the join takes the leader's state");
    }

    [TestMethod]
    public void The_alignment_step_arms_the_living_only()
    {
        using var owner = Party(Virgil, Dog);
        Kill(owner, Virgil);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.RecordPcAlignmentChange(owner.Version, 0, 10).Disposition);
        Assert.AreEqual(CompanionLoyalty.None, owner.QueryCompanion(Virgil).Loyalty);
        Assert.AreNotEqual(CompanionLoyalty.None, owner.QueryCompanion(Dog).Loyalty);
    }
}
