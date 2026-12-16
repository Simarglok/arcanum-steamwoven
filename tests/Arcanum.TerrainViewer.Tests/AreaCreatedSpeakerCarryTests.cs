using Arcanum.Scripting.Dialog;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// ARC-SCRIPT-4634: a created critter that speaks (ARC-SCRIPT-4626) and follows the PC to another map keeps its dialog state there. The original keeps the local flags,
/// the counters and the script of each attachment in the object's own script field and moves the object whole on a change of map (OM9, OM10, SA1–SA7, FM1), so the
/// conversation state the destination's host opens for the critter is the one written at the source, and a save and load on the destination keeps it.
/// Invented prototype, maps and cells only.
/// </summary>
[TestClass]
public sealed class AreaCreatedSpeakerCarryTests
{
    private const int Prototype = 28359;
    private static readonly SessionMapId Source = new(1), Destination = new(2);
    private static readonly DialogParticipantId Npc = AreaConversationState.Npc(0);

    private static (GameSessionOwner Session, string Entity) Carried(Action<GameSessionOwner, string>? atSource = null)
    {
        var session = ConversationSessionFixture.CreateWithHero(Source.RuntimeMap);
        var made = session.CreateObject(session.Version, SessionCreatedKind.Critter, Prototype, Source, new(66, 12));
        Assert.AreEqual(GameSessionFailure.None, made.Failure);
        var entity = made.Object!.Entity;
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, entity).Disposition);
        // A talk on the source map: flag 2, counter 1 and the dialog point's script slot are written there.
        var talk = new AreaConversationState(session, Source, [entity], 50);
        Assert.AreEqual(DialogCommandResult.Applied, talk.Execute(new LocalFlagWriteCommand(new DialogId(777), Npc, 2, 1)));
        Assert.AreEqual(DialogCommandResult.Applied, talk.Execute(new CounterWriteCommand(Npc, 1, 9)));
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetMapChange(session.Version, Source, MapChangeKey.ForEntity(entity, AreaScriptHost.ScriptProperty), 778).Disposition);
        atSource?.Invoke(session, entity);
        var list = session.QueryTransferMoveList(new());
        CollectionAssert.Contains(list.Travelling.ToArray(), entity);
        var moved = session.ApplyChanges(session.Version, new ActorPlacement(Destination, new(10, 20), NeighborDirection.XPlus), [], list);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (moved.Disposition, moved.Failure));
        Assert.AreEqual(Destination, session.QueryCreatedObject(entity)!.Map);
        return (session, entity);
    }

    private static void AssertStateOnDestination(GameSessionOwner session, string entity)
    {
        var talk = new AreaConversationState(session, Destination, [entity], 50);
        Assert.IsTrue(talk.LocalFlag(0, 2), "the flag written on the source map is read on the destination");
        Assert.AreEqual(9, talk.Read(new DialogCounterQuery(Npc, 1)), "the counter too");
        foreach (var property in new[] { AreaConversationState.LocalFlagsProperty, AreaScriptHost.CountersProperty, AreaScriptHost.ScriptProperty })
        {
            var key = MapChangeKey.ForEntity(entity, property);
            Assert.AreEqual(Destination, session.QueryObjectRecordMap(key), $"{property}: the record moved with the object");
            Assert.IsNotNull(session.QueryMapChange(Destination, key), property);
            Assert.IsNull(session.QueryMapChange(Source, key), $"{property}: nothing is left on the source map");
        }
        Assert.AreEqual(778, session.QueryMapChange(Destination, MapChangeKey.ForEntity(entity, AreaScriptHost.ScriptProperty)));
    }

    [TestMethod]
    public void A_created_speakers_dialog_state_written_on_one_map_is_read_on_the_map_it_follows_the_party_to()
    {
        var (session, entity) = Carried();
        using (session) AssertStateOnDestination(session, entity);
    }

    [TestMethod]
    public void The_carried_state_holds_after_a_save_and_load_on_the_destination()
    {
        var (session, entity) = Carried();
        using (session)
        {
            using var restored = ConversationSessionFixture.SaveAndLoad(session);
            AssertStateOnDestination(restored, entity);
        }
    }

    [TestMethod]
    public void The_follow_mark_a_per_map_key_and_the_steps_own_teleport_record_go_with_the_critter()
    {
        const string PerMap = "test.mark";
        var (session, entity) = Carried((s, e) =>
        {
            Assert.AreEqual(GameSessionDisposition.Changed, s.SetMapChange(s.Version, Source, MapChangeKey.ForEntity(e, AreaConversationState.FollowProperty), 1).Disposition);
            Assert.AreEqual(GameSessionDisposition.Changed, s.SetMapChange(s.Version, Source, MapChangeKey.ForEntity(e, PerMap), 5).Disposition);
        });
        using (session)
        {
            var follow = MapChangeKey.ForEntity(entity, AreaConversationState.FollowProperty);
            Assert.AreEqual(1, session.QueryMapChange(Destination, follow), "the follow mark is the object's");
            Assert.IsNull(session.QueryMapChange(Source, follow));
            var mark = MapChangeKey.ForEntity(entity, PerMap);
            Assert.AreEqual(5, session.QueryMapChange(Destination, mark), "a per-map change under the entity moves to the destination");
            Assert.IsNull(session.QueryMapChange(Source, mark));
            // The step's teleport map (FM6, FM10: the map it left) is a field of the object now on the destination.
            Assert.AreEqual(Source.RuntimeMap, session.QueryTeleportMap(entity));
            Assert.AreEqual(Destination, session.QueryObjectRecordMap(SessionTeleportMap.Key(entity)));
            Assert.IsFalse(session.QueryMapChanges(Source).Any(change => change.Key.Entity == entity), "the source map keeps nothing of the critter");
        }
    }

    [TestMethod]
    public void A_created_critter_that_stays_keeps_its_records_on_its_map()
    {
        var session = ConversationSessionFixture.CreateWithHero(Source.RuntimeMap);
        using (session)
        {
            var made = session.CreateObject(session.Version, SessionCreatedKind.Critter, Prototype, Source, new(66, 12)).Object!;
            var talk = new AreaConversationState(session, Source, [made.Entity], 50);
            Assert.AreEqual(DialogCommandResult.Applied, talk.Execute(new LocalFlagWriteCommand(new DialogId(777), Npc, 2, 1)));
            var moved = session.ApplyChanges(session.Version, new ActorPlacement(Destination, new(10, 20), NeighborDirection.XPlus), [], session.QueryTransferMoveList(new()));
            Assert.AreEqual(GameSessionDisposition.Changed, moved.Disposition);
            Assert.AreEqual(Source, session.QueryObjectRecordMap(MapChangeKey.ForEntity(made.Entity, AreaConversationState.LocalFlagsProperty)), "a critter that does not follow is not carried");
        }
    }
}
