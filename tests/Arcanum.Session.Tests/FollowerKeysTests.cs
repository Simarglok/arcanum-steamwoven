using Arcanum.Simulation.Locks;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

/// <summary>
/// The open attempt of the hero and of a critter it leads searches the hero's keys, then the key items of the hero's whole follower tree, for a portal and a
/// container (0x463370, 0x463240, ledger LK9, R5755-1, ARC-WORLD-5755). Entities, prototypes and key numbers are invented.
/// </summary>
[TestClass]
public sealed class FollowerKeysTests
{
    private const string Follower = "oid:follower", Summon = "oid:followers-own", Stranger = "oid:stranger";
    private static readonly SessionOpenable Door = new(Exterior, "sector:1:7"), Chest = new(Exterior, "oid:chest");
    private static readonly SessionOpenableBaseline LockedDoor = new(OpenableKind.Portal, LockRules.LockedBit, 12, 0), LockedChest = new(OpenableKind.Container, LockRules.LockedBit, 12, 0);

    private static GameSessionOwner Party(RuleMode mode, params (string Holder, int Key)[] keys)
    {
        var owner = GameSessionOwner.Create(Descriptor() with { Hero = HeroStateTests.HalfElf() }).Owner!;
        owner.SelectRules(mode);
        var facts = new SessionItemFacts(new(SessionItemType.Key, 12000, 9100, 30000), 0, 0, 0, null, []);
        var seed = new SessionMapInventorySeed(
            [.. keys.Select(k => new SessionSeedHolder(k.Holder, SessionHolderKind.Npc, false, false, [], ["key-" + k.Holder]))],
            [.. keys.Select(k => new SessionSeedItem("key-" + k.Holder, facts with { KeyId = k.Key }, null))]);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.AttachMapInventory(Exterior, seed).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, Follower).Disposition);
        return owner;
    }

    private static (OpenAttempt Door, OpenAttempt Chest) Asked(GameSessionOwner owner) => (owner.AttemptOpen(Door, LockedDoor, false), owner.AttemptOpen(Chest, LockedChest, false));

    private static readonly (OpenAttempt, OpenAttempt) Opens = (OpenAttempt.Opens, OpenAttempt.Opens), Locked = (OpenAttempt.Locked, OpenAttempt.Locked);

    [TestMethod]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void A_followers_key_opens_a_door_and_a_container_for_the_hero_while_it_follows(RuleMode mode)
    {
        using var owner = Party(mode, (Follower, 12));
        var before = owner.Version;
        Assert.AreEqual(Opens, Asked(owner));
        Assert.AreEqual(before, owner.Version, "the question changes nothing");
        Assert.AreEqual(0, owner.QueryHeroKeys()!.Count, "the key stays the follower's");
        Assert.AreEqual(OpenAttempt.Opens, owner.AttemptOpen(Door, LockedDoor with { Flags = LockRules.LockedBit | LockRules.AlwaysLockedBit }, false));
        Assert.AreEqual(OpenAttempt.Jammed, owner.AttemptOpen(Door, LockedDoor with { Flags = LockRules.LockedBit | LockRules.JammedBit }, false), "a jam refuses before the keys");
        Assert.AreEqual(OpenAttempt.Locked, owner.AttemptOpen(Door, LockedDoor with { LockKey = 0 }, false), "a lock of 0 takes no key");
        Assert.AreEqual(GameSessionDisposition.Changed, owner.LeaveParty(owner.Version, Follower, new(Force: true)).Disposition);
        Assert.AreEqual(Locked, Asked(owner), "a key goes with the one who left");
    }

    [TestMethod]
    public void A_waiting_followers_key_opens_nothing()
    {
        using var owner = Party(RuleMode.Original, (Follower, 12));
        Assert.AreEqual(GameSessionDisposition.Changed, owner.WaitParty(owner.Version, Follower).Disposition);
        Assert.AreEqual(Locked, Asked(owner));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_dead_followers_key_and_those_of_its_own_followers_open_nothing(bool waited)
    {
        // The kill takes the follower out of the leader's array (0x45DA20, 0x45DFC0, ledger CW12); the session keeps it in the party order.
        using var owner = Party(RuleMode.Original, (Follower, 12), (Summon, 5));
        Assert.AreEqual(Opens, Asked(owner));
        if (waited) Assert.AreEqual(GameSessionDisposition.Changed, owner.WaitParty(owner.Version, Follower).Disposition);
        Kill(owner, Follower);
        Assert.AreEqual(Locked, Asked(owner));

        using var led = Party(RuleMode.Original, (Follower, 5), (Summon, 12));
        Assert.AreEqual(GameSessionDisposition.Changed, led.ForceJoinLeader(led.Version, Summon, Follower).Disposition);
        Assert.AreEqual(Opens, Asked(led));
        Kill(led, Follower);
        Assert.AreEqual(Locked, Asked(led), "the dead one leads no one of the party");
    }

    [TestMethod]
    public void A_free_NPC_does_not_use_the_key_of_a_dead_fellow()
    {
        using var owner = Party(RuleMode.Original, (Summon, 12), (Stranger, 5));
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinLeader(owner.Version, Summon, Stranger).Disposition);
        OpenAttempt Attempt() => owner.AttemptOpen(Door, LockedDoor with { Flags = LockRules.LockedBit | LockRules.AlwaysLockedBit }, false, walker: OpenAttemptWalker.FreeNpc, walkerEntity: Stranger);
        Assert.AreEqual(OpenAttempt.Opens, Attempt());
        Kill(owner, Summon);
        Assert.AreEqual(OpenAttempt.Locked, Attempt());
    }

    private static void Kill(GameSessionOwner owner, string npc) =>
        Assert.AreEqual(GameSessionDisposition.Changed, owner.Kill(owner.Version, SessionLifeTarget.Critter(npc, new Arcanum.Simulation.Combat.LifeFacts(), default)).Disposition);

    [TestMethod]
    public void The_whole_follower_tree_is_searched_and_no_one_outside_it()
    {
        using var owner = Party(RuleMode.Original, (Summon, 12), (Follower, 5));
        Assert.AreEqual(Locked, Asked(owner), "its holder does not follow yet, and the follower's own key is another");
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinLeader(owner.Version, Summon, Follower).Disposition);
        Assert.AreEqual(Opens, Asked(owner), "a follower of a follower");
        using var alone = Party(RuleMode.Original, (Stranger, 12));
        Assert.AreEqual(Locked, Asked(alone));
        // The hero's own list still answers beside a follower that holds another key.
        using var both = Party(RuleMode.Original, (Follower, 5));
        Assert.AreEqual(GameSessionDisposition.Changed, both.AddHeroKey(both.Version, 12).Disposition);
        Assert.AreEqual(Opens, Asked(both));
    }
}
