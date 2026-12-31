using Arcanum.Data.Characters;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Party;
using Arcanum.Simulation.Reaction;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.HeroStateTests;

namespace Arcanum.Session.Tests;

/// <summary>A raised NPC joins its leader again by the follow check or loses it (0x4B58C0, ARC-COMBAT-6500, ledger R6500-1). Heroes, thresholds and values are invented.</summary>
[TestClass]
public sealed class RaisedFollower6500Tests
{
    private const string Virgil = "oid:virgil", Sogg = "oid:sogg", Dog = "oid:dog", Boss = "oid:boss";

    private static readonly ReactionPcFacts Pc = new(CharacterRace.Human, 0, 0, [], [], [], false);

    // Charisma 8: two followers.
    private static GameSessionOwner Hero(int alignment = 0) => CreateWith(HalfElf(Defaults()) with { Alignment = alignment });

    private static SessionLifeTarget Npc(string entity) => SessionLifeTarget.Critter(entity, new LifeFacts(), LifeState.Unharmed);

    private static RaisedFollowerFacts Facts(int baseReaction = 50, int npcLevel = 1, NpcLeaderUnwaitFacts? leader = null) =>
        new((new(baseReaction, CharacterRace.Human, false, false), Pc), PartyStateTests.Facts() with { NpcLevel = npcLevel }, leader);

    private static void Changed(GameSessionDisposition disposition) => Assert.AreEqual(GameSessionDisposition.Changed, disposition);

    private static void Join(GameSessionOwner owner, params string[] entities)
    {
        foreach (var entity in entities) Changed(owner.JoinParty(owner.Version, entity, PartyStateTests.Facts(), false).Disposition);
    }

    private static void Kill(GameSessionOwner owner, string entity) => Changed(owner.Kill(owner.Version, Npc(entity)).Disposition);

    private static void Raise(GameSessionOwner owner, string entity, string? healer = SessionSpellCaster.Hero)
    {
        var raised = owner.Heal(owner.Version, Npc(entity), new LifeHeal { Full = true, Resurrect = true }, healer: healer);
        Changed(raised.Disposition);
        Assert.AreEqual(owner.Version, raised.Version, "the answer names the session as the join left it");
        Assert.IsFalse(owner.QueryNpcKilled(entity));
    }

    private static List<(string, FollowConsent)> Bind(GameSessionOwner owner, Func<RaisedFollowerFacts?> facts)
    {
        var said = new List<(string, FollowConsent)>();
        owner.RaisedFollowers.Bind(_ => facts(), (entity, reason) => said.Add((entity, reason)));
        return said;
    }

    private static string[] Order(GameSessionOwner owner) => [.. owner.QueryParty().Followers.Select(f => f.Entity)];

    [TestMethod]
    public void Accepted_it_is_the_last_of_the_party_with_its_marks_cleared()
    {
        using var owner = Hero();
        var refusals = Bind(owner, () => Facts());
        Changed(owner.ForceJoinParty(owner.Version, Virgil).Disposition);
        Join(owner, Sogg);
        Changed(owner.WaitParty(owner.Version, Virgil).Disposition);
        Kill(owner, Virgil);
        Assert.IsTrue(owner.QueryCompanion(Virgil).Forced, "the death's forced unwait leaves the mark on the record");
        Join(owner, Dog);
        CollectionAssert.AreEqual(new[] { Sogg, Dog }, Order(owner));
        CollectionAssert.AreEqual(new[] { Sogg, Virgil, Dog }, owner.QueryParty().FollowersWithDead.Select(f => f.Entity).ToArray());

        Kill(owner, Dog);
        Raise(owner, Virgil);
        CollectionAssert.AreEqual(new[] { Sogg, Virgil }, Order(owner));
        CollectionAssert.AreEqual(new[] { Sogg, Dog, Virgil }, owner.QueryParty().FollowersWithDead.Select(f => f.Entity).ToArray());
        Assert.AreEqual(new SessionCompanion(Virgil, CompanionStanding.Following, false, false, false), owner.QueryCompanion(Virgil));
        Assert.AreEqual(0, refusals.Count);
    }

    [TestMethod]
    public void The_party_filled_meanwhile_refuses_it()
    {
        using var owner = Hero();
        var refusals = Bind(owner, () => Facts());
        Join(owner, Virgil, Sogg);
        Assert.AreEqual(FollowConsent.LimitReached, owner.JoinParty(owner.Version, Dog, PartyStateTests.Facts(), false).Consent);
        Kill(owner, Virgil);
        Assert.AreEqual(1, owner.QueryCountedFollowers(), "a dead one is out of the array");
        Join(owner, Dog);

        Raise(owner, Virgil);
        CollectionAssert.AreEqual(new[] { Sogg, Dog }, Order(owner));
        Assert.AreEqual(CompanionStanding.Free, owner.QueryCompanion(Virgil).Standing);
        CollectionAssert.AreEqual(new[] { (Virgil, FollowConsent.LimitReached) }, refusals);
    }

    [TestMethod]
    [DataRow(301, FollowConsent.TooGood)]
    [DataRow(-201, FollowConsent.TooBad)]
    [DataRow(300, FollowConsent.Accepted)]
    public void The_heros_alignment_now_refuses_it(int alignment, FollowConsent expected)
    {
        using var owner = Hero();
        var refusals = Bind(owner, () => Facts());
        Join(owner, Virgil);
        Kill(owner, Virgil);
        Changed(owner.ChangeHeroAlignment(owner.Version, alignment).Disposition);
        Raise(owner, Virgil);
        Assert.AreEqual(expected == FollowConsent.Accepted, owner.QueryCompanion(Virgil).LedByPc);
        CollectionAssert.AreEqual(expected == FollowConsent.Accepted ? [] : new[] { (Virgil, expected) }, refusals);
    }

    [TestMethod]
    public void The_level_refuses_it()
    {
        using var owner = Hero();
        var refusals = Bind(owner, () => Facts(npcLevel: 6));
        Join(owner, Virgil);
        Kill(owner, Virgil);
        Raise(owner, Virgil);
        CollectionAssert.AreEqual(new[] { (Virgil, FollowConsent.LowLevel) }, refusals);
    }

    // The row's dislike threshold is 30 here: the lift to 70 comes before the check, and only for the hero's healing and a reaction above 0.
    [TestMethod]
    [DataRow(30, true, 70, true)]
    [DataRow(1, true, 70, true)]
    [DataRow(69, true, 70, true)]
    [DataRow(70, true, 70, true)]
    [DataRow(90, true, 90, true)]
    [DataRow(0, true, 0, false)]
    [DataRow(30, false, 30, false)]
    [DataRow(31, false, 31, true)]
    public void The_heros_healing_lifts_the_reaction_before_the_check(int reaction, bool byHero, int after, bool stays)
    {
        using var owner = Hero();
        var facts = Facts(baseReaction: reaction);
        Bind(owner, () => facts with { Hero = facts.Hero! with { Thresholds = new(30, 300, 200, 5) } });
        Changed(owner.ForceJoinParty(owner.Version, Virgil).Disposition);
        Kill(owner, Virgil);
        Raise(owner, Virgil, byHero ? SessionSpellCaster.Hero : Boss);
        Assert.AreEqual(after, owner.QueryReaction(Virgil, facts.Reaction!.Value.Npc, Pc).View!.Effective);
        Assert.AreEqual(stays, owner.QueryCompanion(Virgil).LedByPc);
    }

    [TestMethod]
    public void A_free_npc_is_lifted_and_joins_nobody()
    {
        using var owner = Hero();
        var facts = Facts(baseReaction: 20);
        Bind(owner, () => facts);
        Kill(owner, Virgil);
        Raise(owner, Virgil);
        Assert.AreEqual(70, owner.QueryReaction(Virgil, facts.Reaction!.Value.Npc, Pc).View!.Effective);
        Assert.IsFalse(owner.QueryCompanion(Virgil).LedByPc);
    }

    [TestMethod]
    [DataRow(2, true)]
    [DataRow(1, false)]
    public void An_npc_leader_takes_it_back_by_its_own_limit(int maxFollowers, bool stays)
    {
        using var owner = Hero();
        Bind(owner, () => Facts(leader: new(PersuasionTraining.None, 0, 5, maxFollowers, new(-1000, 2001, 2001, 30), 0, 1, false, false, 5)));
        Changed(owner.ForceJoinLeader(owner.Version, Virgil, Boss).Disposition);
        Kill(owner, Virgil);
        Changed(owner.ForceJoinLeader(owner.Version, Sogg, Boss).Disposition);
        // A forced follower does not count: the raise of the second one leaves it unforced.
        Kill(owner, Sogg);
        Raise(owner, Sogg);
        Assert.IsFalse(owner.QueryNpcLink(Sogg)!.Value.Forced);
        Raise(owner, Virgil);
        CollectionAssert.AreEqual(stays ? new[] { Sogg, Virgil } : [Sogg], owner.QueryFollowers(Boss).ToArray());
        Assert.AreEqual(stays ? Boss : null, owner.QueryLeader(Virgil));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Without_the_hosts_facts_it_stays_as_it_was(bool throws)
    {
        using var owner = Hero();
        if (throws) Bind(owner, () => throw new InvalidOperationException("the host failed"));
        Join(owner, Virgil, Sogg);
        Kill(owner, Virgil);
        Raise(owner, Virgil);
        CollectionAssert.AreEqual(new[] { Virgil, Sogg }, Order(owner));
    }

    // The original clears the leader's handle alone (0x45DE50): no leave, so no interrupt of what the NPC does.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_refusal_tells_the_host_of_no_leave(bool underNpc)
    {
        using var owner = Hero();
        Bind(owner, () => Facts(npcLevel: 6, leader: new(PersuasionTraining.None, 0, 5, 0, new(-1000, 2001, 2001, 30), 0, 1, false, false, 5)));
        if (underNpc) Changed(owner.ForceJoinLeader(owner.Version, Virgil, Boss).Disposition);
        else Join(owner, Virgil);
        Kill(owner, Virgil);
        var told = new List<SessionConcealmentCall>();
        owner.ConcealmentNotice = told.AddRange;
        Raise(owner, Virgil);
        Assert.IsNull(owner.QueryLeader(Virgil));
        CollectionAssert.AreEqual(new[] { new SessionConcealmentCall(Virgil, null, LeaderCleared: true) }, told);
    }

    [TestMethod]
    public void A_heal_of_a_living_companion_asks_nothing()
    {
        using var owner = Hero();
        Bind(owner, () => throw new AssertFailedException("asked"));
        Join(owner, Virgil);
        Changed(owner.ApplyDamage(owner.Version, Npc(Virgil), new LifeDamage { HitPoints = 1 }).Disposition);
        Changed(owner.Heal(owner.Version, Npc(Virgil), new LifeHeal { HitPoints = 1, Resurrect = true }, healer: SessionSpellCaster.Hero).Disposition);
        CollectionAssert.AreEqual(new[] { Virgil }, Order(owner));
    }
}
