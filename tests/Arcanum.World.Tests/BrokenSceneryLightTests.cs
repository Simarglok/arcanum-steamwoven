using Arcanum.Data.Area;
using Arcanum.Data.Lighting;
using Arcanum.Data.Terrain;
using Arcanum.Session;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Locks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>The light of a broken scenery (ledger R6293-1 to R6293-3, ARC-RENDER-6293): it goes with the break and comes back at the respawn. Invented rows, no original data; the session's clock starts at 15:00.</summary>
[TestClass]
public sealed class BrokenSceneryLightTests
{
    private const long Hour = 3_600_000;
    private static readonly string Digest = AreaCompositionFixture.Digest;

    private static AreaFieldValue Field(int slot, long value) => new(slot, AreaPresence.Value, AreaValueOrigin.Instance, value, [], null);

    private static AreaObjectRecord Row(int index, long objectFlags, long sceneryFlags, long respawn, int type = 3) =>
        new(new(Digest, 1, AreaSourceKind.Static, 86570436012, index, index * 100L, Digest, 100), 119, type, 4040, Digest, Digest, Digest, Digest, AreaScope.Core, null, 92929, 82560,
            Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [],
            [Field(0, 0x40200540), Field(18, objectFlags), Field(19, 0), Field(21, 1600), Field(22, 1600), Field(25, 0), Field(26, 5), Field(27, 0), Field(28, 0), Field(29, 2),
                new AreaFieldValue(30, AreaPresence.Array, AreaValueOrigin.Instance, null, [new(0, [0])], null), new AreaFieldValue(31, AreaPresence.Empty, AreaValueOrigin.Instance, null, [], null),
                Field(36, sceneryFlags), Field(38, respawn), Field(24, -1)], true, true, true);

    // A brazier that respawns after 80,000 ms (10 at the game rate), a night lamp that respawns after 36 hours, a statue without a respawn.
    private static readonly AreaObjectRecord Brazier = Row(0, 0, 0x20, 10), Lamp = Row(1, 0x2, 0x24, -(36 * 60)), Statue = Row(2, 0, 0, 0), Chest = Row(3, 0, 0, 0, type: 2);

    private static AreaObjectTargets Targets() => new(1, [Brazier, Lamp, Statue, Chest], new Dictionary<AreaObjectKey, (string, SessionOpenableBaseline)>(), null, new HashSet<AreaObjectKey> { Lamp.Key });

    private static AreaLocalLighting Lighting()
    {
        var tile = new AreaVisualKey(AreaSourceKind.Terrain, new(Digest, 1, 100), 0, "");
        ObjectLight Light(AreaObjectRecord row, bool night) => new(row.Key, row.Type, -1, 92929, 82560, 0, 0, StationaryLightFlags.None, 7u << 19, AmbientColor.Neutral, false, night, true);
        var mask = Enumerable.Range(0, 400).Select(i => (byte)(i % 4 is 0 or 3 ? 40 : 0)).ToArray();
        var frames = AreaStationaryLightSource.Create(1, [], [(7, 10, 10, 0, 0, mask)]).Frames;
        return AreaLocalLighting.Create([new AreaTerrainRecord(tile, 0, 0, 92929, 82560, 0x100, 0, AreaScope.Core, tile)], [], AreaChart.Exterior, AreaStationaryLightSource.Create(1, [], []),
            new AreaObjectLightSource(1, null, [Light(Brazier, false), Light(Lamp, true), Light(Statue, false), Light(Chest, false)], new Dictionary<int, StationaryLightFrame>(frames)));
    }

    private static AreaObjectKey[] Burning(AreaObjectTargets targets, GameSessionOwner session, AreaLocalLighting lighting) =>
        lighting.WithObjectsOff(targets.SceneryOffStates(session)).AtHour((int)(session.QueryClockSnapshot().GameTimestampMs / Hour % 24)).Field.Source.Lights
            .Where(l => l.Owner is not null && (l.Flags & StationaryLightFlags.Off) == 0).Select(l => l.Owner!.Value).ToArray();

    private static void Break(AreaObjectTargets targets, GameSessionOwner session, AreaObjectRecord row, ObjectBreak expected) =>
        Assert.AreEqual(expected, session.DamageObject(session.Version, targets.Target(session, row.Key)!.Object!, 5).Hit!.Break);

    private static void Advance(GameSessionOwner session, long ms)
    {
        Assert.AreEqual(ClockMutationDisposition.Changed, session.AdvanceGameTime(session.QueryClockSnapshot().Token, ms, ClockAdvanceReason.ExplicitWait).Disposition);
        session.ProcessEvents(new NoWorld());
    }

    private sealed class NoWorld : ISessionEventWorld
    {
        public LifeFacts? CritterFacts(SessionMapId map, string entity) => null;
    }

    [TestMethod]
    public void A_broken_respawning_scenery_takes_its_light_with_it_and_the_respawn_brings_it_back()
    {
        var session = ConversationSessionFixture.Create();
        var (targets, lighting) = (Targets(), Lighting());
        CollectionAssert.AreEqual(new[] { Brazier.Key, Statue.Key, Chest.Key }, Burning(targets, session, lighting), "15:00: the night lamp does not burn");
        Break(targets, session, Brazier, ObjectBreak.SceneryRespawns);
        CollectionAssert.AreEqual(new[] { Statue.Key, Chest.Key }, Burning(targets, session, lighting), "broken: its light is off with it");
        var states = targets.SceneryOffStates(session);
        Advance(session, 79_000);
        Assert.AreSame(states, targets.SceneryOffStates(session), "one relight for the break, not one per frame");

        // The record and the event are in the save, so the light stays off after a load too.
        session = ConversationSessionFixture.SaveAndLoad(session);
        targets = Targets();
        CollectionAssert.AreEqual(new[] { Statue.Key, Chest.Key }, Burning(targets, session, lighting), "loaded");
        Advance(session, 1_000);
        Assert.IsFalse(targets.IsGone(session, Brazier.Key));
        CollectionAssert.AreEqual(new[] { Brazier.Key, Statue.Key, Chest.Key }, Burning(targets, session, lighting), "respawned");
        Assert.AreEqual(0, targets.SceneryOffStates(session).Count, "nothing is left of the break");
    }

    [TestMethod]
    public void A_broken_night_lamp_gives_no_light_at_the_next_evening_and_burns_again_after_its_respawn()
    {
        var session = ConversationSessionFixture.Create();
        var (targets, lighting) = (Targets(), Lighting());
        Advance(session, 5 * Hour);
        CollectionAssert.Contains(Burning(targets, session, lighting), Lamp.Key, "20:00");
        Break(targets, session, Lamp, ObjectBreak.SceneryRespawns);
        CollectionAssert.DoesNotContain(Burning(targets, session, lighting), Lamp.Key, "broken at 20:00");
        Advance(session, 12 * Hour);
        CollectionAssert.DoesNotContain(Burning(targets, session, lighting), Lamp.Key, "8:00, by day");
        Advance(session, 12 * Hour);
        CollectionAssert.DoesNotContain(Burning(targets, session, lighting), Lamp.Key, "20:00, still broken");
        Advance(session, 12 * Hour);
        Assert.AreEqual(0, targets.SceneryOffStates(session).Count, "respawned at 8:00");
        CollectionAssert.DoesNotContain(Burning(targets, session, lighting), Lamp.Key, "and dark by day");
        Advance(session, 12 * Hour);
        CollectionAssert.Contains(Burning(targets, session, lighting), Lamp.Key, "20:00 after the respawn");
    }

    [TestMethod]
    public void A_busted_scenery_keeps_its_light_and_a_destroyed_one_loses_it()
    {
        var session = ConversationSessionFixture.Create();
        var (targets, lighting) = (Targets(), Lighting());
        Break(targets, session, Statue, ObjectBreak.SceneryBusted);
        CollectionAssert.Contains(Burning(targets, session, lighting), Statue.Key, "busted: it still stands, with its light");
        // As the destroy of a script writes it.
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyChanges(session.Version, null,
            [new(new(1), MapChangeKey.ForEntity(AreaUseScriptHost.EntityId(Statue), GameSessionOwner.ObjectConditionProperty), (long)SessionObjectCondition.Destroyed)]).Disposition);
        CollectionAssert.DoesNotContain(Burning(targets, session, lighting), Statue.Key, "destroyed");
        Break(targets, session, Chest, ObjectBreak.ContainerSpilled);
        CollectionAssert.DoesNotContain(Burning(targets, session, lighting), Chest.Key, "a destroyed container too");
    }
}
