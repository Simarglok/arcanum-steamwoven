using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>The raise destroys the first pool of blood on the raised one's tile, whoever left it (0x4B5E90, ledger BP10, R6916-1). Synthetic rows.</summary>
[TestClass]
public sealed class RaisedPools6916Tests
{
    private const uint Pool = 0x4000C3C0;
    private const int Flat = 0x4, Off = 0x2;
    private static readonly SessionMapId Map = new(1);
    private static readonly CellCoord Tile = new(14, 20);

    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);
    private static string Entity(int index) => "oid:" + Key(index).ObjectIdSha256;
    private static AreaObjectRecord Row(int index, int type, uint art, int x = 14, int flags = Flat) =>
        new(Key(index), 0, type, 0, "p", "p", "r", "s", AreaScope.Core, null, x, 20, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally,
            [], [new(0, AreaPresence.Value, AreaValueOrigin.Instance, art, [], null), new(18, AreaPresence.Value, AreaValueOrigin.Instance, flags, [], null)], true, true, true);

    private static readonly string Npc = Entity(0);
    private static readonly AreaObjectRecord Body = Row(0, 16, 0, flags: 0);

    private static AreaUseScriptHost Link(GameSessionOwner session, params AreaObjectRecord[] rows)
    {
        var host = new AreaUseScriptHost(session, 1, [Body, .. rows], [], null);
        WorldAssembly.LinkRaisedPools(session, () => host);
        return host;
    }

    private static SessionLifeTarget Life(string npc, LifeFacts? facts = null) => SessionLifeTarget.Critter(npc, facts ?? new LifeFacts(), LifeState.Unharmed);
    private static void Kill(GameSessionOwner session, string npc) => Assert.AreEqual(GameSessionDisposition.Changed, session.Kill(session.Version, Life(npc)).Disposition);
    private static bool Raise(GameSessionOwner session, Func<bool>? script = null) =>
        session.Heal(session.Version, Life(Npc), new LifeHeal { Full = true, Resurrect = true }, script).Outcome!.Events.HasFlag(LifeEvents.Resurrected);
    private static string Leave(GameSessionOwner session, string npc, CellCoord cell) => session.LeaveBloodPool(session.Version, npc, Map, cell, 0, 0, default).Pool!.Entity;
    private static bool Gone(GameSessionOwner session, int index) => session.QueryObjectCondition(Map, Entity(index), DamageableObjectKind.Scenery) == SessionObjectCondition.Destroyed;
    private static string Pools(GameSessionOwner session) => string.Join(' ', session.QueryBloodPools(Map).Select(p => p.Entity));

    [TestMethod]
    public void Each_raise_takes_one_pool_the_maps_before_the_sessions_also_after_a_load()
    {
        using var session = ConversationSessionFixture.Create();
        AreaObjectRecord[] rows = [Row(1, 3, 0x40000000), Row(2, 3, Pool | 3u << 14), Row(3, 3, Pool), Row(4, 3, Pool, x: 15)];
        Link(session, rows);
        Kill(session, Entity(9)); Kill(session, Npc);
        Leave(session, Entity(9), Tile); Leave(session, Npc, Tile);
        Assert.IsTrue(Raise(session));
        Assert.AreEqual((true, false, "pool:1 pool:2"), (Gone(session, 2), Gone(session, 3), Pools(session)), "the first of the map's");
        using var loaded = RaisedBodyOfTheMap6909Tests.Loaded(session);
        Link(loaded, rows);
        Assert.IsTrue(Gone(loaded, 2), "it stays away after a load");
        Again(); Assert.AreEqual((true, "pool:1 pool:2"), (Gone(loaded, 3), Pools(loaded)), "the second of the map's");
        Again(); Assert.AreEqual("pool:2", Pools(loaded), "the first of the session's, another critter's");
        Again(); Assert.AreEqual("", Pools(loaded), "its own");
        Again();
        Assert.IsFalse(Gone(loaded, 1), "another scenery of the tile");
        Assert.IsFalse(Gone(loaded, 4), "the pool of the next tile");

        void Again() { Kill(loaded, Npc); Assert.IsTrue(Raise(loaded)); }
    }

    [TestMethod]
    public void A_refused_raise_and_a_heal_of_the_living_take_nothing()
    {
        using var session = ConversationSessionFixture.Create();
        Link(session, Row(1, 3, Pool));
        Kill(session, Npc);
        Leave(session, Npc, Tile);
        Assert.IsFalse(Raise(session, () => false));
        Assert.AreEqual((false, "pool:1"), (Gone(session, 1), Pools(session)));
        Assert.IsTrue(Raise(session));
        Assert.AreEqual((true, "pool:1"), (Gone(session, 1), Pools(session)));
        Raise(session);
        Assert.AreEqual("pool:1", Pools(session), "it lives");
    }

    [TestMethod]
    public void The_art_a_script_gave_the_scenery_counts()
    {
        using var session = ConversationSessionFixture.Create();
        Link(session, Row(1, 3, Pool), Row(2, 3, Pool | 1u << 19));
        Art(1, Pool | 1u << 19); Art(2, Pool);
        Kill(session, Npc);
        Assert.IsTrue(Raise(session));
        Assert.AreEqual((false, true), (Gone(session, 1), Gone(session, 2)));

        void Art(int index, uint art) => Assert.AreEqual(GameSessionDisposition.Changed,
            session.ApplyChanges(session.Version, null, [new(Map, SessionObjectArt.Key(Entity(index)), art)]).Disposition);
    }

    [TestMethod]
    public void A_pool_switched_off_is_not_of_the_tile_and_its_own_pool_elsewhere_stays()
    {
        using var session = ConversationSessionFixture.Create();
        Link(session, Row(1, 3, Pool, flags: Flat | Off));
        Kill(session, Npc);
        Leave(session, Npc, new(30, 20));
        Assert.IsTrue(Raise(session));
        Assert.AreEqual((false, "pool:1"), (Gone(session, 1), Pools(session)));
    }

    [TestMethod]
    [DataRow(0x4000C3C0u, true)]
    [DataRow(0x4000C3C0u | 0x1Fu << 14, true)]
    [DataRow(0x4000C380u, false)]
    [DataRow(0x4008C3C0u, false)]
    [DataRow(0x5000C3C0u, false)]
    public void The_pools_art_is_scenery_kind_15_number_0(uint art, bool pool) => Assert.AreEqual(pool, AreaUseScriptHost.IsPoolArt(art));
}
