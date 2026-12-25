using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-DEV-073 (MIG10): the party side of the PC's change of place in the session (research FM1, FM2, FM6, RL22, RL23, RL28).
// Entities are invented; the session has no hero (the PC is the actor).
[TestClass]
public sealed class TransferParityStateTests
{
    private const string Virgil = "oid:virgil", Sogg = "oid:sogg", Rat = "oid:rat", Stranger = "oid:stranger";
    private static readonly SessionCombatant RatHandle = SessionCombatant.Critter(Rat);
    private static readonly ActorPlacement Inside = new(Cave, new(10, 20), NeighborDirection.XPlus);

    private static GameSessionOwner Party(params string[] followers)
    {
        var owner = Create();
        foreach (var entity in followers) Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, entity).Disposition);
        return owner;
    }

    private static void Link(GameSessionOwner owner, string entity)
    {
        Assert.AreEqual(GameSessionDisposition.Changed, owner.AttackAddsTeam(owner.Version, entity, RatHandle).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.AttackWritesHitBy(owner.Version, entity, RatHandle).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.SetDangerState(owner.Version, new()
        {
            Entity = entity, State = DangerState.Flee, Target = RatHandle,
        }).Disposition);
    }

    private static void Tick(GameSessionOwner owner, params string[] entities)
    {
        foreach (var entity in entities)
            Assert.AreEqual(GameSessionDisposition.Changed, owner.ScheduleAiTick(owner.Version, new() { Entity = entity, Start = SessionAiTickStart.Delayed }).Disposition);
    }

    [TestMethod]
    public void The_move_list_of_a_plain_party_carries_every_follower_and_writes_nothing()
    {
        using var owner = Party(Virgil, Sogg);
        var before = owner.Version;
        var list = owner.QueryTransferMoveList(new());
        Assert.AreEqual(0, list.Waiting.Count);
        CollectionAssert.AreEqual(new[] { Virgil, Sogg }, list.Travelling.ToArray());
        Assert.AreEqual(before, owner.Version);
    }

    [TestMethod]
    public void The_body_of_a_dead_follower_stays_where_it_died_ARC_WORLD_5729()
    {
        using var owner = Party(Virgil, Sogg);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.Kill(owner.Version, SessionLifeTarget.Critter(Sogg, new Arcanum.Simulation.Combat.LifeFacts(), default)).Disposition);
        // A dead critter has no fatigue left either: it is not ordered to wait.
        var list = owner.QueryTransferMoveList(new() { NoFatigue = entity => entity == Sogg });
        CollectionAssert.AreEqual(new[] { Virgil }, list.Travelling.ToArray());
        CollectionAssert.AreEqual(new[] { Sogg }, list.Left.ToArray());
        Assert.AreEqual(0, list.Waiting.Count);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ApplyChanges(owner.Version, Inside, [], list).Disposition);
    }

    // ARC-WORLD-2969 (ledger TQ30): a follower that carries the WAIT bit while it follows is skipped by the walk 0x4D3760 and stays on the closing map, in the hero's array.
    private static GameSessionOwner PartyWithFlagged(string flagged, params string[] others)
    {
        var owner = Create();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.WaitParty(owner.Version, flagged).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, flagged).Disposition);
        foreach (var entity in others) Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, entity).Disposition);
        Assert.IsTrue(owner.QueryCompanion(flagged).WaitFlag);
        return owner;
    }

    [TestMethod]
    public void A_following_follower_with_the_wait_bit_is_left_behind_and_stays_in_the_array()
    {
        using var owner = PartyWithFlagged(Sogg, Virgil);
        var before = owner.QueryCompanion(Sogg);
        var list = owner.QueryTransferMoveList(new());
        CollectionAssert.AreEqual(new[] { Sogg }, list.Left.ToArray());
        CollectionAssert.AreEqual(new[] { Virgil }, list.Travelling.ToArray());
        Assert.AreEqual(0, list.Waiting.Count);
        var result = owner.ApplyChanges(owner.Version, Inside, [], list);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure));
        Assert.AreEqual(before, owner.QueryCompanion(Sogg), "nothing is written for it: leader, standing and the bit stay");
        CollectionAssert.AreEqual(new[] { Sogg, Virgil }, owner.QueryParty().Followers.Select(f => f.Entity).ToArray(), "still in the array and counted");
    }

    [TestMethod]
    public void An_unconscious_follower_that_already_has_the_wait_bit_is_left_behind_not_ordered_to_wait()
    {
        // 0x4AA7A0 returns at once when the bit is set, so the wait order changes nothing for it and the walk skips it.
        using var owner = PartyWithFlagged(Sogg);
        var list = owner.QueryTransferMoveList(new() { NoFatigue = _ => true });
        Assert.AreEqual(0, list.Waiting.Count);
        CollectionAssert.AreEqual(new[] { Sogg }, list.Left.ToArray());
        Assert.AreEqual(0, list.Travelling.Count);
        Assert.AreEqual(CompanionStanding.Following, owner.QueryCompanion(Sogg).Standing);
    }

    [TestMethod]
    public void A_move_list_that_names_its_left_members_wrongly_is_refused_and_the_list_decides_not_the_bit_now()
    {
        using var owner = PartyWithFlagged(Sogg, Virgil);
        var revision = owner.Version.Revision;
        // Every direct follower must be waiting, travelling or left; a left one must be a member, once, and not also waiting or travelling.
        Assert.AreEqual(GameSessionFailure.InvalidCompanion, owner.ApplyChanges(owner.Version, Inside, [], new SessionMoveList([], [Virgil])).Failure, "Sogg is neither");
        Assert.AreEqual(GameSessionFailure.InvalidCompanion, owner.ApplyChanges(owner.Version, Inside, [], new SessionMoveList([], [Virgil]) { Left = [Sogg, Sogg] }).Failure, "twice");
        Assert.AreEqual(GameSessionFailure.InvalidCompanion, owner.ApplyChanges(owner.Version, Inside, [], new SessionMoveList([], [Sogg, Virgil]) { Left = [Sogg] }).Failure, "left and travelling");
        Assert.AreEqual(GameSessionFailure.InvalidCompanion,
            owner.ApplyChanges(owner.Version, Inside, [], new SessionMoveList([new SessionWaitOrder(Sogg, null)], [Virgil]) { Left = [Sogg] }).Failure, "left and waiting");
        Assert.AreEqual(GameSessionFailure.InvalidCompanion, owner.ApplyChanges(owner.Version, Inside, [], new SessionMoveList([], [Sogg, Virgil]) { Left = [Rat] }).Failure, "not a member");
        Assert.AreEqual(GameSessionFailure.InvalidCompanion, owner.ApplyChanges(owner.Version, Inside, [], new SessionMoveList([], [Virgil]) { Left = null! }).Failure);
        Assert.AreEqual(revision, owner.Version.Revision);
        // The list built before the bit changed still stands: Sogg is left behind though its bit went in between (a wait timer ran out).
        var list = owner.QueryTransferMoveList(new());
        Assert.AreEqual(GameSessionDisposition.Changed, owner.UnwaitParty(owner.Version, Sogg, PartyStateTests.Facts(), true).Disposition);
        Assert.IsFalse(owner.QueryCompanion(Sogg).WaitFlag);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (owner.ApplyChanges(owner.Version, Inside, [], list).Disposition, GameSessionFailure.None));
    }

    [TestMethod]
    public void A_left_behind_member_on_the_other_map_still_takes_a_slot_of_the_follower_limit()
    {
        // The original counts the dangling array element toward the limit (0x45E3F0, join check 0x4AD950); Steamwoven keeps the member in the array by entity, so the count is the same.
        using var owner = Create();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.WaitParty(owner.Version, Sogg).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.JoinParty(owner.Version, Sogg, PartyStateTests.Facts(maxFollowers: 1), false).Disposition);
        Assert.IsTrue(owner.QueryCompanion(Sogg).WaitFlag);
        Assert.AreEqual(1, owner.QueryParty().NonForcedFollowers);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ApplyChanges(owner.Version, Inside, [], owner.QueryTransferMoveList(new())).Disposition);
        Assert.AreEqual(Cave, owner.QueryActor().Map, "the hero is on the other map");
        Assert.AreEqual(1, owner.QueryParty().NonForcedFollowers, "the member left on the old map is still counted");
        var refused = owner.JoinParty(owner.Version, Virgil, PartyStateTests.Facts(maxFollowers: 1), false);
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ConsentRefused, FollowConsent.LimitReached), (refused.Disposition, refused.Failure, refused.Consent));
        Assert.AreEqual(1, owner.QueryParty().Followers.Count);
    }

    [TestMethod]
    public void A_move_to_another_map_clears_FM6_links_of_the_travellers_and_keeps_the_danger_word()
    {
        using var owner = Party(Virgil);
        Link(owner, Virgil);
        Link(owner, Stranger);
        var danger = owner.QueryDanger(Virgil);
        Assert.IsNotNull(danger.FleeingFrom);
        Assert.IsNotNull(danger.HitBy);
        Assert.AreEqual(1, danger.Enemies.Count);
        var list = owner.QueryTransferMoveList(new());
        var revision = owner.Version.Revision;
        var result = owner.ApplyChanges(owner.Version, Inside, [], list);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure));
        Assert.AreEqual(revision + 1, owner.Version.Revision, "one revision for the whole step");
        var cleared = owner.QueryDanger(Virgil);
        Assert.IsNull(cleared.Focus);
        Assert.IsNull(cleared.FleeingFrom);
        Assert.IsNull(cleared.HitBy);
        Assert.AreEqual(0, cleared.Enemies.Count);
        Assert.AreEqual(danger.Flags, cleared.Flags, "the state bits are the danger word, not links");
        Assert.IsNotNull(owner.QueryDanger(Stranger).HitBy, "an NPC that does not travel keeps its links");
        Assert.AreEqual(Cave, owner.QueryActor().Map);
    }

    [TestMethod]
    public void A_move_on_the_same_map_clears_the_links_too()
    {
        using var owner = Party(Virgil);
        Link(owner, Virgil);
        var list = owner.QueryTransferMoveList(new());
        var result = owner.ApplyChanges(owner.Version, new ActorPlacement(Exterior, new(5, 5), NeighborDirection.XPlus), [], list);
        Assert.AreEqual(GameSessionDisposition.Changed, result.Disposition);
        Assert.IsNull(owner.QueryDanger(Virgil).HitBy);
        Assert.AreEqual(0, owner.QueryDanger(Virgil).Enemies.Count);
    }

    [TestMethod]
    public void Only_the_parity_writes_make_a_step_that_changes_nothing_else_a_change()
    {
        using var owner = Party(Virgil);
        Link(owner, Virgil);
        var list = owner.QueryTransferMoveList(new());
        var result = owner.ApplyChanges(owner.Version, owner.QueryActor(), [], list);
        Assert.AreEqual(GameSessionDisposition.Changed, result.Disposition, "the cleared links are a change");
        Assert.AreEqual(GameSessionDisposition.NoChange, owner.ApplyChanges(owner.Version, owner.QueryActor(), [], owner.QueryTransferMoveList(new())).Disposition);
    }

    [TestMethod]
    public void A_wait_order_of_a_map_change_takes_the_tempus_fugit_flag_off_the_waiter_ARC_MAGIC_1190()
    {
        const int tempusFugit = 0x4000000;
        using var owner = Party(Virgil, Sogg);
        foreach (var who in new[] { SessionSpellCaster.Hero, Virgil, Sogg })
            Assert.AreEqual(GameSessionDisposition.Changed, owner.WriteObjectFlag(owner.Version, who, SessionObjectFlagField.Spell, tempusFugit, true).Disposition);
        var timer = new PartyWaitFacts(3, PersuasionTraining.None, 8, false);
        var list = owner.QueryTransferMoveList(new() { NoFatigue = entity => entity == Sogg, WaitFacts = _ => timer });
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ApplyChanges(owner.Version, Inside, [], list).Disposition);
        Assert.AreEqual(0, owner.QueryObjectFlags(Sogg).Spell(0) & tempusFugit, "the waiter left its leader (0x4AA7A0 -> 0x45DFC0): its flag is cleared");
        Assert.AreEqual(tempusFugit, owner.QueryObjectFlags(Virgil).Spell(0) & tempusFugit, "the traveller keeps it");
    }

    [TestMethod]
    public void An_unconscious_follower_is_ordered_to_wait_where_it_stands_and_does_not_travel()
    {
        using var owner = Party(Virgil, Sogg);
        Link(owner, Sogg);
        Tick(owner, Virgil, Sogg);
        var timer = new PartyWaitFacts(3, PersuasionTraining.None, 8, false);
        var list = owner.QueryTransferMoveList(new() { NoFatigue = entity => entity == Sogg, WaitFacts = _ => timer });
        Assert.AreEqual(Sogg, list.Waiting.Single().Entity);
        CollectionAssert.AreEqual(new[] { Virgil }, list.Travelling.ToArray());
        var result = owner.ApplyChanges(owner.Version, Inside, [], list);
        Assert.AreEqual(GameSessionDisposition.Changed, result.Disposition);
        Assert.AreEqual(CompanionStanding.Following, owner.QueryCompanion(Virgil).Standing);
        Assert.AreEqual(CompanionStanding.Waiting, owner.QueryCompanion(Sogg).Standing, "it keeps the PC as leader but leaves the follower array");
        CollectionAssert.AreEqual(new[] { Virgil }, owner.QueryParty().Followers.Select(f => f.Entity).ToArray());
        var wait = owner.QueryEvents().Single(e => e.Kind == SessionEventKinds.PartyWait);
        Assert.AreEqual((Exterior.RuntimeMap, Sogg), (wait.ScopeMap, wait.Payload.Entities[0].Code), "the wait timer stays on the map the PC left");
        Assert.IsNotNull(owner.QueryDanger(Sogg).HitBy, "a follower left behind is not moved, so FM6 does not touch it");
        Assert.IsNull(owner.QueryAiTick(Sogg), "the map left drops the ticks of whoever stays");
    }

    [TestMethod]
    public void The_no_wait_orders_flag_takes_an_unconscious_follower_along()
    {
        using var owner = Party(Virgil);
        var list = owner.QueryTransferMoveList(new() { NoFatigue = _ => true, NoWaitOrders = true });
        Assert.AreEqual(0, list.Waiting.Count);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ApplyChanges(owner.Version, Inside, [], list).Disposition);
        Assert.AreEqual(CompanionStanding.Following, owner.QueryCompanion(Virgil).Standing);
    }

    [TestMethod]
    public void A_travelling_followers_own_AI_tick_is_carried_to_the_destination_and_the_rest_are_dropped()
    {
        using var owner = Party(Virgil);
        Tick(owner, Virgil, Stranger);
        var deadline = owner.QueryAiTick(Virgil)!.Value;
        var list = owner.QueryTransferMoveList(new());
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ApplyChanges(owner.Version, Inside, [], list).Disposition);
        Assert.AreEqual(deadline, owner.QueryAiTick(Virgil), "carried with its deadline, one tick");
        Assert.AreEqual(Cave.RuntimeMap, owner.QueryEvents().Single(e => e.Kind == SessionEventKinds.AiTick).ScopeMap);
        Assert.IsNull(owner.QueryAiTick(Stranger), "the map left drops its NPCs' ticks");
    }

    [TestMethod]
    public void A_move_without_a_list_still_drops_every_tick_as_before()
    {
        using var owner = Party(Virgil);
        Tick(owner, Virgil);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ApplyChanges(owner.Version, Inside, []).Disposition);
        Assert.IsNull(owner.QueryAiTick(Virgil));
    }

    [TestMethod]
    public void A_follower_of_a_follower_in_the_list_travels_with_its_events()
    {
        using var owner = Party(Virgil);
        Tick(owner, Virgil, Rat);
        var list = owner.QueryTransferMoveList(new() { FollowersOf = npc => npc == Virgil ? [Rat] : [] });
        CollectionAssert.AreEqual(new[] { Rat, Virgil }, list.Travelling.ToArray());
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ApplyChanges(owner.Version, Inside, [], list).Disposition);
        Assert.IsNotNull(owner.QueryAiTick(Rat));
        Assert.AreEqual(2, owner.QueryEvents().Count(e => e.Kind == SessionEventKinds.AiTick && e.ScopeMap == Cave.RuntimeMap));
    }

    [TestMethod]
    public void A_list_that_does_not_match_the_party_is_refused_and_nothing_is_applied()
    {
        using var owner = Party(Virgil, Sogg);
        Link(owner, Virgil);
        var revision = owner.Version.Revision;
        SessionMoveList[] bad =
        [
            new([], [Virgil]),                                              // Sogg is neither waiting nor travelling
            new([new(Virgil, null)], [Virgil, Sogg]),                       // both waiting and travelling
            new([new(Stranger, null)], [Virgil, Sogg]),                     // waits though it does not follow
            new([new(Sogg, null), new(Sogg, null)], [Virgil]),              // listed twice
            new([], [Virgil, Sogg, Sogg]),                                  // travelling twice
            new([], [Virgil, Sogg, "bad id"]),
            new([], [Virgil, Sogg, SessionEventKinds.PlayerEntity]),        // the PC is the mover, not a traveller
            new([new(Sogg, new PartyWaitFacts(3, (PersuasionTraining)99, 8, false))], [Virgil]),
        ];
        foreach (var list in bad)
        {
            var result = owner.ApplyChanges(owner.Version, Inside, [], list);
            Assert.AreEqual(GameSessionDisposition.Rejected, result.Disposition);
            Assert.AreEqual(revision, owner.Version.Revision);
            Assert.AreEqual(Exterior, owner.QueryActor().Map);
            Assert.IsNotNull(owner.QueryDanger(Virgil).HitBy);
        }
    }

    [TestMethod]
    public void A_traveller_whose_record_held_only_links_leaves_no_danger_record_behind()
    {
        using var owner = Party(Virgil);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.AttackAddsTeam(owner.Version, Virgil, RatHandle).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.AttackWritesHitBy(owner.Version, Virgil, RatHandle).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ApplyChanges(owner.Version, Inside, [], owner.QueryTransferMoveList(new())).Disposition);
        Assert.AreEqual(0, owner.QueryDangerRecords().Records.Count, "a record with nothing left is not kept");
    }

    [TestMethod]
    public void A_stale_version_is_refused_before_the_list_is_read()
    {
        using var owner = Party(Virgil);
        var stale = owner.Version;
        Link(owner, Virgil);
        var result = owner.ApplyChanges(stale, Inside, [], new([], [Virgil]));
        Assert.AreEqual(GameSessionFailure.StaleVersion, result.Failure);
    }

    [TestMethod]
    public void The_result_survives_a_save_and_load()
    {
        using var owner = Party(Virgil, Sogg);
        Link(owner, Virgil);
        Tick(owner, Virgil);
        var list = owner.QueryTransferMoveList(new() { NoFatigue = entity => entity == Sogg });
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ApplyChanges(owner.Version, Inside, [], list).Disposition);
        using var restored = Restore(owner.Capture());
        Assert.AreEqual(CompanionStanding.Waiting, restored.QueryCompanion(Sogg).Standing);
        Assert.IsNull(restored.QueryDanger(Virgil).HitBy);
        Assert.AreEqual(Cave, restored.QueryActor().Map);
    }
}
