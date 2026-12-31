using System.Text.Json;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

/// <summary>Every link of a follower to an NPC leader that the session can write is one its restore reads (ledger R6902-1): made, saved as text, loaded, the same party text and the same arrays. Names and values are invented.</summary>
[TestClass]
public sealed class NpcLedSaveTests
{
    private const string Hero = SessionEventKinds.PlayerEntity, Boss = "oid:boss", Mage = "oid:mage", Imp = "oid:imp", Orc = "oid:orc", Virgil = "oid:virgil";

    private static readonly SessionMapId Elsewhere = new(Exterior.RuntimeMap + 1);
    private static readonly NpcLeaderUnwaitFacts Side = new(PersuasionTraining.None, 0, 5, 2, new(-1000, 2001, 2001, 30), 0, 1, false, false, 10);

    private static GameSessionOwner Create()
    {
        var result = GameSessionOwner.Create(Descriptor());
        Assert.AreEqual(GameSessionFailure.None, result.Failure);
        result.Owner!.RaisedFollowers.Bind(_ => new(null, PartyStateTests.Facts(), Side), null);
        return result.Owner;
    }

    private static void Changed(PartyMutationResult result) => Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure));
    private static void Changed(GameSessionMutationResult result) => Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure));

    private static void Join(GameSessionOwner owner, string leader, params string[] entities)
    {
        foreach (var entity in entities) Changed(owner.ForceJoinLeader(owner.Version, entity, leader));
    }

    private static void Wait(GameSessionOwner owner, string entity) => Changed(owner.WaitParty(owner.Version, entity, new PartyWaitFacts(2, PersuasionTraining.None, 10, false)));
    private static SessionLifeTarget Npc(string entity) => SessionLifeTarget.Critter(entity, new LifeFacts(), LifeState.Unharmed);
    private static void Kill(GameSessionOwner owner, string entity) => Assert.AreEqual(GameSessionDisposition.Changed, owner.Kill(owner.Version, Npc(entity)).Disposition);
    private static void Raise(GameSessionOwner owner, string entity) =>
        Assert.AreEqual(GameSessionDisposition.Changed, owner.Heal(owner.Version, Npc(entity), new LifeHeal { Full = true, Resurrect = true }).Disposition);

    private static string Made(GameSessionOwner owner)
    {
        var made = owner.CreateSummonedCritter(owner.Version, 28488, Exterior, new(5, 5), null, null);
        Assert.AreEqual(GameSessionDisposition.Changed, made.Disposition, made.Failure.ToString());
        return made.Object!.Entity;
    }

    private static string PartyOf(string text)
    {
        using var document = JsonDocument.Parse(text);
        return document.RootElement.GetProperty("party").GetRawText();
    }

    /// <summary>Through the text and back: the same party text, records and order, and the same arrays of every leader.</summary>
    private static GameSessionOwner SavedAndLoaded(GameSessionOwner owner)
    {
        var text = GameSessionSnapshotCodec.Encode(owner.Capture());
        var loaded = Restore(Decode(text));
        Assert.AreEqual(PartyOf(text), PartyOf(GameSessionSnapshotCodec.Encode(loaded.Capture())));
        var links = owner.QueryParty().NpcLed;
        CollectionAssert.AreEqual(links.ToArray(), loaded.QueryParty().NpcLed.ToArray());
        foreach (var leader in links.Select(link => link.Leader).Append(Hero).Distinct())
        {
            CollectionAssert.AreEqual(owner.QueryFollowers(leader).ToArray(), loaded.QueryFollowers(leader).ToArray(), leader);
            CollectionAssert.AreEqual(owner.QueryFollowerTreeWithDead(leader).ToArray(), loaded.QueryFollowerTreeWithDead(leader).ToArray(), leader);
        }
        return loaded;
    }

    [TestMethod]
    public void A_follower_called_again_after_a_wait_is_loaded_not_forced_and_last()
    {
        using var owner = Create();
        Join(owner, Boss, Imp, Orc);
        Wait(owner, Imp);
        Changed(owner.UnwaitNpcLed(owner.Version, Imp, Side));
        using var loaded = SavedAndLoaded(owner);
        Assert.AreEqual(new SessionNpcFollower(Imp, Boss, false), loaded.QueryNpcLink(Imp));
        Assert.AreEqual(new SessionNpcFollower(Orc, Boss, true), loaded.QueryNpcLink(Orc));
        CollectionAssert.AreEqual(new[] { Orc, Imp }, loaded.QueryFollowers(Boss).ToArray());
        // The loaded mark is the one the leader's limit reads: with room for one, the unforced Imp takes it.
        Wait(loaded, Orc);
        Assert.AreEqual(FollowConsent.LimitReached, loaded.UnwaitNpcLed(loaded.Version, Orc, Side with { MaxFollowers = 1 }).Consent);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_raised_follower_is_loaded_not_forced_and_last(bool waited)
    {
        using var owner = Create();
        Join(owner, Boss, Imp, Orc);
        if (waited) Wait(owner, Imp);
        Kill(owner, Imp);
        using (var dead = SavedAndLoaded(owner))
        {
            Assert.AreEqual(Boss, dead.QueryLeader(Imp), "the dead one keeps its leader");
            CollectionAssert.AreEqual(new[] { Orc }, dead.QueryFollowers(Boss).ToArray());
        }
        Raise(owner, Imp);
        using var loaded = SavedAndLoaded(owner);
        Assert.AreEqual(new SessionNpcFollower(Imp, Boss, false), loaded.QueryNpcLink(Imp));
        CollectionAssert.AreEqual(new[] { Orc, Imp }, loaded.QueryFollowers(Boss).ToArray());
    }

    [TestMethod]
    public void An_unforced_follower_is_loaded_through_its_own_wait_death_and_change_of_leader()
    {
        using var owner = Create();
        Join(owner, Boss, Imp);
        Kill(owner, Imp);
        Raise(owner, Imp);
        Wait(owner, Imp);
        using (var waits = SavedAndLoaded(owner))
        {
            Assert.AreEqual(new SessionNpcFollower(Imp, Boss, false), waits.QueryNpcLink(Imp), "the wait keeps the link as it was");
            Assert.IsNotNull(waits.QueryWaitTimer(Imp));
        }
        Changed(owner.UnwaitNpcLed(owner.Version, Imp, Side));
        Kill(owner, Imp);
        using (var dead = SavedAndLoaded(owner)) Assert.AreEqual(new SessionNpcFollower(Imp, Boss, false), dead.QueryNpcLink(Imp));
        Raise(owner, Imp);
        Join(owner, Mage, Imp);
        using var loaded = SavedAndLoaded(owner);
        Assert.AreEqual(new SessionNpcFollower(Imp, Mage, true), loaded.QueryNpcLink(Imp));
    }

    [TestMethod]
    public void A_chain_under_a_companion_is_loaded_with_a_dead_link_in_it()
    {
        using var owner = Create();
        Changed(owner.ForceJoinParty(owner.Version, Virgil));
        Join(owner, Virgil, Mage);
        Join(owner, Mage, Imp);
        foreach (var entity in new[] { Imp, Mage })
        {
            Kill(owner, entity);
            Raise(owner, entity);
        }
        using (var loaded = SavedAndLoaded(owner)) CollectionAssert.AreEqual(new[] { Virgil, Mage, Imp }, loaded.QueryFollowerTree(Hero).ToArray());
        Kill(owner, Mage);
        using (var loaded = SavedAndLoaded(owner))
        {
            CollectionAssert.AreEqual(new[] { Virgil }, loaded.QueryFollowerTree(Hero).ToArray());
            Assert.AreEqual(Hero, loaded.QueryPcLeader(Imp), "a dead leader still leads");
        }
        Kill(owner, Virgil);
        using (var loaded = SavedAndLoaded(owner)) Assert.AreEqual(Hero, loaded.QueryLeader(Virgil));
    }

    [TestMethod]
    public void Created_creatures_are_loaded_as_leader_and_as_follower_and_a_destroyed_leader_leaves_no_link()
    {
        using var owner = Create();
        var leader = Made(owner);
        var follower = Made(owner);
        Join(owner, leader, follower, Imp, Orc);
        Kill(owner, follower);
        Raise(owner, follower);
        Wait(owner, Imp);
        using (var loaded = SavedAndLoaded(owner))
        {
            Assert.AreEqual(new SessionNpcFollower(follower, leader, false), loaded.QueryNpcLink(follower));
            CollectionAssert.AreEqual(new[] { Orc, follower }, loaded.QueryFollowers(leader).ToArray());
        }
        Assert.AreEqual(GameSessionDisposition.Changed, owner.DestroyCreatedObject(owner.Version, leader).Disposition);
        using var after = SavedAndLoaded(owner);
        Assert.AreEqual(0, after.QueryParty().NpcLed.Count);
        Assert.IsTrue(after.QueryCompanion(Imp).WaitFlag, "a follower that waited keeps its flag");
        Assert.IsNotNull(after.QueryWaitTimer(Imp), "and its timer");
    }

    [TestMethod]
    public void A_leader_on_another_map_than_its_follower_is_loaded()
    {
        using var owner = Create();
        Changed(owner.ForceJoinParty(owner.Version, Virgil));
        Join(owner, Virgil, Imp, Orc);
        Kill(owner, Orc);
        Raise(owner, Orc);
        Wait(owner, Orc);
        // The waiting one is in no array, so it stays; its leader and the other one go with the hero.
        var list = owner.QueryTransferMoveList(new SessionTransferFacts { FollowersOf = entity => owner.QueryFollowers(entity) });
        CollectionAssert.AreEquivalent(new[] { Virgil, Imp }, list.Travelling.ToArray());
        Changed(owner.ApplyChanges(owner.Version, new ActorPlacement(Elsewhere, new(10, 20), NeighborDirection.XPlus), [], list));
        using var loaded = SavedAndLoaded(owner);
        Assert.AreEqual(new SessionNpcFollower(Orc, Virgil, false), loaded.QueryNpcLink(Orc));
        Assert.AreEqual(Elsewhere, loaded.Capture().Actor.Map);
        Assert.IsNotNull(loaded.QueryWaitTimer(Orc));
    }
}
