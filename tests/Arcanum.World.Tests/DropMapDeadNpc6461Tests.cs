using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// Ledger DC2 and DC7 (0x41F3C0, 0x4407C0; issue 6461): the drop map holds a dead critter of the map data on the tile its body lies on, not on its row's, and the path's gate lets it pass. Synthetic rows on invented cells.
/// </summary>
[TestClass]
public sealed class DropMapDeadNpc6461Tests
{
    private const int Map = AreaAiHostRebindTests.Map, Off = 0x2;
    private static readonly CellCoord Row = new(62, 10), Next = new(62, 11), Pulled = new(61, 12), Beside = new(60, 10);

    private sealed class Live(CreatedCritterLine5547Tests.World world) : IPcOccupancyLive
    {
        public HashSet<AreaObjectKey> Removed { get; } = [];
        public GameSessionOwner? Session => world.Session;
        public AreaGridSession? Grid => world.Grid;
        public int Map => DropMapDeadNpc6461Tests.Map;
        public AreaObjectTargets? ObjectTargets() => null;
        public AreaAiHost? Ai { get; set; } = world.Host;
        public AreaCompanionGroup? Companions { get; set; }
        public AreaCombatHost? Combat => world.Fixture.Combat;
    }

    private static AreaDropMap Drop(CreatedCritterLine5547Tests.World world, Live live)
    {
        var overlay = new AreaPcOverlay(live);
        return AreaDropMap.Now(world.Grid, [world.Fixture.RowA], overlay.Pc() ?? AreaOccupancy.None, live.Removed, row => world.Session.QueryNpcDead(AreaUseScriptHost.EntityId(row)),
            overlay.KnownTraps(), overlay.CreatedTiles(), overlay.MovedBodies());
    }

    private static void Holds(CreatedCritterLine5547Tests.World world, Live live, string when, CellCoord? living = null, CellCoord? body = null)
    {
        var map = Drop(world, live);
        foreach (var cell in new[] { Row, Next, Pulled })
        {
            Assert.AreEqual(cell == living || cell == body, map.HasCritter(cell), $"a critter on {cell} {when}");
            Assert.AreEqual(cell != living, map.Path(Beside, cell, DropOwner.Npc) != DropPath.None, $"the gate of {cell} {when}");
        }
    }

    private static void Record(CreatedCritterLine5547Tests.World world, CellCoord cell) =>
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.RecordNpcPlace(world.Session.Version, new(Map), world.Fixture.A, cell, NeighborDirection.XPlus).Disposition);

    [TestMethod]
    public void One_that_walked_and_died_is_a_body_on_the_tile_it_lies_on()
    {
        using var world = new CreatedCritterLine5547Tests.World();
        var live = new Live(world);
        Holds(world, live, "on its row", living: Row);
        world.Step(world.Fixture.A, Next);
        world.Host.Movers.Settle(1000);
        Holds(world, live, "after it walked", living: Next);
        world.Kill(world.Fixture.A);
        Holds(world, live, "dead", body: Next);
        Assert.IsTrue(world.Host.PlaceBody(world.Fixture.A, Pulled));
        Holds(world, live, "its body pulled", body: Pulled);
        Assert.IsTrue(world.Host.PlaceBody(world.Fixture.A, Row));
        Holds(world, live, "pulled back onto its row's tile", body: Row);
    }

    [TestMethod]
    public void One_that_died_on_its_rows_tile_stays_there()
    {
        using var world = new CreatedCritterLine5547Tests.World();
        world.Kill(world.Fixture.A);
        Holds(world, new Live(world), "dead", body: Row);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void One_that_is_gone_lies_on_no_tile(bool byItsRow)
    {
        using var world = new CreatedCritterLine5547Tests.World();
        var live = new Live(world);
        world.Step(world.Fixture.A, Next);
        world.Host.Movers.Settle(1000);
        world.Kill(world.Fixture.A);
        // The map's own removed set names the row (one its data stores off), or the session switched it off.
        if (byItsRow) live.Removed.Add(world.Fixture.RowA.Key);
        else Assert.AreNotEqual(GameSessionDisposition.Rejected, world.Session.WriteObjectFlag(world.Session.Version, world.Fixture.A, SessionObjectFlagField.Object, Off, true, false).Disposition);
        if (byItsRow) { Holds(world, live, "gone"); return; }
        Assert.IsFalse(Drop(world, live).HasCritter(Next), "switched off");
    }

    [TestMethod]
    public void Without_an_ai_host_the_session_says_where_the_body_lies()
    {
        using var world = new CreatedCritterLine5547Tests.World();
        var live = new Live(world) { Ai = null };
        world.Kill(world.Fixture.A);
        Record(world, Next);
        Holds(world, live, "by its recorded place", body: Next);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_companion_that_died_in_the_party_lies_where_it_was_recorded_and_later_where_it_was_pulled(bool hosted)
    {
        using var world = new CreatedCritterLine5547Tests.World();
        var live = new Live(world);
        if (!hosted) live.Ai = null;
        var entity = world.Fixture.A;
        Assert.AreNotEqual(GameSessionDisposition.Rejected, world.Session.ApplyChanges(world.Session.Version, null, [.. AreaCompanionPlacement.Edits(entity, new(Map), Row, new(Map), Next, NeighborDirection.XPlus)]).Disposition);
        Assert.IsFalse(Drop(world, live).HasCritter(Next), "a living one off the group is the AI host's to place");
        world.Kill(entity);
        Holds(world, live, "dead", body: Next);
        if (hosted) Assert.IsTrue(world.Host.PlaceBody(entity, Pulled)); else Record(world, Pulled);
        Holds(world, live, "pulled", body: Pulled);
    }

    [TestMethod]
    public void A_dead_companion_of_another_map_lies_on_the_shown_one_and_one_away_does_not()
    {
        using var world = new CreatedCritterLine5547Tests.World();
        var live = new Live(world);
        var visitor = "oid:" + new string('d', 64);
        world.Kill(visitor);
        void Stand(SessionMapId map) => Assert.AreEqual(GameSessionDisposition.Changed, world.Session.ApplyChanges(world.Session.Version, null,
            [new(new(Map + 1), AreaCompanionPlacement.MapKey(visitor), map.RuntimeMap == Map + 1 ? null : map.RuntimeMap), new(new(Map), AreaCompanionPlacement.Key(visitor), AreaCompanionPlacement.Encode(Next, NeighborDirection.XPlus))]).Disposition);
        Stand(new(Map));
        Assert.IsTrue(Drop(world, live).HasCritter(Next), "it lies here");
        Assert.AreNotEqual(DropPath.None, Drop(world, live).Path(Beside, Next, DropOwner.Npc));
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.SetMapChange(world.Session.Version, new(Map + 1), AreaCompanionPlacement.MapKey(visitor), Map + 2).Disposition);
        Assert.IsFalse(Drop(world, live).HasCritter(Next), "it lies on a third map");
    }

    [TestMethod]
    public void A_dead_member_the_group_still_holds_is_the_groups()
    {
        using var world = new CreatedCritterLine5547Tests.World();
        var live = new Live(world);
        var (group, _) = AreaAiHostLookupTests.Group(world.Fixture.RowA.Key, world.Session);
        live.Companions = group;
        Record(world, Next);
        world.Kill(world.Fixture.A);
        Assert.AreEqual(0, new AreaPcOverlay(live).MovedBodies().Count);
    }
}
