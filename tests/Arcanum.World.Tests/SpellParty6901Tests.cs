using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// Two questions a spell asks about the hero's companions (ledger ARC-MAGIC-6901): the collection (0x4F40B0) and the cursor's pick (0x4F28A0) take the follower tree, the area test (0x4F2D20) reads
/// the chain of leaders. Invented map, no original data: the hero leads a waiting, a following and a dead companion in this order of joining, and the following one leads a follower and a dead one.
/// </summary>
[TestClass]
public sealed class SpellParty6901Tests
{
    private const string Hero = SessionSpellCaster.Hero;
    private const ulong Self = 0x1, AllParty = 0x400000000000044, NonPartyCritter = 0x1000000000000044, NotDead = 0x80000000;
    private static readonly string Waiting = Entity(0), Virgil = Entity(1), Dead = Entity(2), Imp = Entity(3), Stranger = Entity(4), DogOfDead = Entity(5), Second = Entity(6);

    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, (256 + index).ToString("x").PadLeft(64, '0'), 100);
    private static string Entity(int index) => "oid:" + Key(index).ObjectIdSha256;
    private static AreaFieldValue Field(int slot, long value) => new(slot, AreaPresence.Value, AreaValueOrigin.Instance, value, [], null);
    private static AreaFieldValue Array(int slot, params long[] values) =>
        new(slot, AreaPresence.Array, AreaValueOrigin.Instance, null, [.. values.Select((value, key) => new AreaSparseElement(key, [value]))], null);
    private static AreaFieldValue Empty(int slot) => new(slot, AreaPresence.Empty, AreaValueOrigin.Instance, null, [], null);

    private static AreaObjectRecord Npc(int index) => new(Key(index), 0, 16, 28359, "p", "p", "r", "s", AreaScope.Core, null, 2 + index, 4,
        Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [],
        [
            Field(0, 0x60000000), Field(18, 0), Field(19, 0), Field(21, 1), Field(22, 2), Field(25, 0), Field(26, 20), Field(27, 0), Field(28, 0), Field(29, 4),
            Array(30), Empty(31),
            Field(36, 0), Field(37, 0), Array(38, 20, 20, 20, 20, 20, 20, 20, 20, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 20, 1, 0),
            Array(39, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0), Array(40), Array(41), Field(42, 10), Field(43, 0), Field(44, 0), Field(45, 0), Empty(46), Empty(47),
            Field(57, 0), Field(63, 0), Field(69, 0), Field(71, 0), Field(74, 10), Field(75, 10), Field(81, 0), Field(82, 0), Field(84, 0), Field(85, 0), Field(89, 0),
            Array(92),
        ], true, true, true);

    private sealed class NoEvents : ISessionEventWorld
    {
        public LifeFacts? CritterFacts(SessionMapId map, string entity) => null;
    }

    private static (GameSessionOwner Session, AreaSpellCastMap Map, SessionSpellCaster Caster) Scene()
    {
        AreaObjectRecord[] rows = [.. Enumerable.Range(0, 7).Select(Npc)];
        var inventory = new AreaInventoryHost([new AreaInventoryMap(1,
            new([.. rows.Select(row => new SessionSeedHolder(Entity(row.Key.SourceIndex), SessionHolderKind.Npc, false, false, [], []))], []),
            rows.ToDictionary(row => Entity(row.Key.SourceIndex)))]);
        var identity = new GlobalFlagIdentity(new WorldId(Guid.NewGuid()), new ModuleId(Guid.NewGuid()));
        var hero = new SessionHeroDefinition(16089, CharacterRace.Human, CharacterGender.Male, [8, 8, 8, 8, 8, 8, 8, 8, 0, 0], 1, 5, 0, null, null, 0, []);
        var session = GameSessionOwner.Create(new(ConversationSessionFixture.Clock, AreaStartingHero.NewGameFlags(identity, new OwnerEpoch(Guid.NewGuid()), null),
            new(new(1), new(1, 1), NeighborDirection.XPlus), Hero: hero)).Owner!;
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        var combat = new AreaCombatHost(inventory, session: () => session);

        foreach (var entity in new[] { Waiting, Virgil, Dead, Second }) Changed(session.ForceJoinParty(session.Version, entity).Disposition);
        foreach (var (entity, leader) in new[] { (Imp, Virgil), (DogOfDead, Dead) }) Changed(session.ForceJoinLeader(session.Version, entity, leader).Disposition);
        Changed(session.WaitParty(session.Version, Waiting).Disposition);
        Changed(session.Kill(session.Version, combat.Critter(Dead)!.Target).Disposition);

        var terrain = new Dictionary<AreaStepCell, AreaStepTerrainEvidence>();
        for (var x = 0; x < 16; x++) for (var y = 0; y < 16; y++)
            terrain[new(x, y)] = new(new(x, y), 0, CardinalTraversalCoverage.Supported, CardinalTraversalDisposition.Open, AreaStepTerrainSource.TileName, "TEST");
        var steps = new AreaStepSnapshot(new(AreaStepInputKind.Structural, "arc-data-019-whole-map-original-rules-v1", [], "d"), 1, [(0, 0)], terrain,
            new Dictionary<AreaStepCell, AreaStepObjectEvaluation[]>(), new Dictionary<AreaStepCell, AreaStepWallEdge[]>());
        var map = new AreaSpellCastMap(session, 1, steps, rows, combat, () => new CellCoord(1, 1), () => null);
        return (session, map, new SessionSpellCaster(session, _ => null, map, new NoEvents()));
    }

    private static void Changed(GameSessionDisposition disposition) => Assert.AreEqual(GameSessionDisposition.Changed, disposition);

    private static string[] Collected(AreaSpellCastMap map, string caster, ulong targets)
    {
        var self = map.Object(caster)!;
        return [.. SpellTargetRules.Collect(new(new(targets), self, self, self.Location), map, MagicAnomalyProfile.Steamwoven).Entries.Select(e => e.Object!.Id)];
    }

    [TestMethod]
    public void A_party_spell_takes_the_caster_and_the_follower_tree_and_nobody_who_waits_or_is_dead()
    {
        var (session, map, _) = Scene();
        using var owner = session;
        CollectionAssert.AreEqual(new[] { Hero, Virgil, Second, Imp }, Collected(map, Hero, Self | AllParty), "the direct followers first, then the tree of each");
        CollectionAssert.AreEqual(new[] { Hero, Virgil, Second, Imp }, Collected(map, Hero, AllParty), "the team begins with the hero");
        CollectionAssert.AreEqual(new[] { Virgil }, Collected(map, Virgil, AllParty), "an NPC is its own team, whoever follows it");
    }

    [TestMethod]
    public void The_cursor_sees_through_the_follower_tree_alone_and_the_dead_have_their_own_bit()
    {
        var (session, map, caster) = Scene();
        using var owner = session;
        string[] all = [Waiting, Virgil, Dead, Imp, Stranger, DogOfDead, Second];
        string[] Spared(ulong mask) => [.. all.Where(caster.PickSpared(Hero, mask))];
        CollectionAssert.AreEqual(new[] { Virgil, Imp, Second }, Spared(NonPartyCritter));
        CollectionAssert.AreEqual(new[] { Virgil, Dead, Imp, Second }, Spared(NonPartyCritter | NotDead));

        // The cursor of an item with no spell passes any object its mask does not see through.
        var live = System.Reflection.DispatchProxy.Create<IItemAimLive, AreaItemUseTests.LiveProxy>();
        var set = ((AreaItemUseTests.LiveProxy)(object)live).Set;
        (set["Session"], set["Caster"], set["CastMap"]) = (session, caster, map);
        var aim = new AreaItemAim("thing", new AreaItemUseFacts("thing", AreaItemUseFacts.GenericType, 0, 0, false, false), NonPartyCritter, null, false);
        string[] picked = [.. all.Where(id => new AreaItemAimHost(live).PickAt(aim, id, null)!.Value.Found)];
        CollectionAssert.AreEqual(new[] { Waiting, Dead, Stranger, DogOfDead }, picked);
    }

    [TestMethod]
    public void The_area_test_still_reads_the_chain_of_leaders()
    {
        var (session, map, _) = Scene();
        using var owner = session;
        var self = map.Object(Hero)!;
        bool Passes(ulong mask, string id) => SpellTargetRules.Test(new(new(mask), self, self, self.Location, map.Object(id)), map, MagicAnomalyProfile.Steamwoven).Passes;
        foreach (var led in new[] { Waiting, Virgil, Dead, Imp, DogOfDead, Second })
            Assert.AreEqual((true, false), (Passes(AllParty, led), Passes(NonPartyCritter, led)), led);
        Assert.AreEqual((false, true), (Passes(AllParty, Stranger), Passes(NonPartyCritter, Stranger)));
    }
}
