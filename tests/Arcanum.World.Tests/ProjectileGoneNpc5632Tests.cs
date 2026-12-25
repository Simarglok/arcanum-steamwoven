using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-MAGIC-5632 (ledger PF6, DC7; 0x4407C0 skips the object flags 0x1 and 0x2): a missed shot or throw leaving a tile does not meet an NPC that is switched off, destroyed by a script or moved to another map,
/// by the one test the other targeting asks (<see cref="AreaObjectTargets.IsGone"/>). Synthetic rows on invented cells.
/// </summary>
[TestClass]
public sealed class ProjectileGoneNpc5632Tests
{
    private const int Map = 1, OtherMap = 9, FlagsSlot = 18, Off = 0x2;
    private static readonly CellCoord Spot = new(10, 13), Next = new(10, 14);

    private static AreaObjectRecord Npc(char id, long flags = 0, int home = Map)
    {
        var row = AreaAiHostRebindTests.NpcWith(new(new('c', 64), home, AreaSourceKind.Mobile, 1, 5, 500, new(id, 64), 100), Spot, (1, 1));
        return row with { EffectiveFields = [.. row.EffectiveFields.Select(f => f.Slot == FlagsSlot ? f with { Number = flags } : f)] };
    }

    private static CreatedCritterCrossing5585Tests.Shot Over(params AreaObjectRecord[] rows)
    {
        var shot = new CreatedCritterCrossing5585Tests.Shot();
        shot.Live.Rows = rows;
        shot.Live.Targets = new(Map, rows, new Dictionary<AreaObjectKey, (string, SessionOpenableBaseline)>(), null);
        return shot;
    }

    private static void Change(CreatedCritterCrossing5585Tests.Shot shot, int map, MapChangeKey key, long? value) =>
        Assert.AreEqual(GameSessionDisposition.Changed, shot.World.Session.ApplyChanges(shot.World.Session.Version, null, [new(new(map), key, value)]).Disposition);

    [TestMethod]
    [DataRow(AreaUseScriptHost.OffProperty, 1)]
    [DataRow(AreaUseScriptHost.DestroyedProperty, 1)]
    [DataRow(AreaCompanionPlacement.MapProperty, OtherMap)]
    public void A_map_npc_switched_off_destroyed_or_moved_to_another_map_is_not_met_and_its_neighbour_is(string property, int value)
    {
        var npc = Npc('d');
        using var shot = Over(npc, Npc('e'));
        Assert.AreEqual(2, shot.Met(Spot));
        var key = MapChangeKey.ForEntity(AreaUseScriptHost.EntityId(npc), property);
        Change(shot, Map, key, value);
        Assert.AreEqual(1, shot.Met(Spot));
        if (property == AreaUseScriptHost.DestroyedProperty) return;
        Change(shot, Map, key, null);
        Assert.AreEqual(2, shot.Met(Spot), "switched on or back on the map again");
    }

    [TestMethod]
    public void An_npc_the_map_data_stores_off_is_met_only_while_the_session_has_switched_it_on()
    {
        var npc = Npc('d', Off);
        using var shot = Over(npc);
        void Switch(bool off) => Assert.AreEqual(GameSessionDisposition.Changed, shot.World.Session.WriteObjectFlag(shot.World.Session.Version, AreaUseScriptHost.EntityId(npc),
            SessionObjectFlagField.Object, Off, off, dataHas: true).Disposition);
        Assert.AreEqual(0, shot.Met(Spot));
        Switch(false);
        Assert.AreEqual(1, shot.Met(Spot));
        Switch(true);
        Assert.AreEqual(0, shot.Met(Spot));
    }

    [TestMethod]
    public void An_npc_standing_elsewhere_on_the_map_is_met_there_and_not_at_its_map_datas_cell()
    {
        var npc = Npc('d');
        using var shot = Over(npc);
        shot.Live.Walked[npc.Key] = Next;
        Assert.AreEqual((0, 1), (shot.Met(Spot), shot.Met(Next)));
        Change(shot, Map, MapChangeKey.ForEntity(AreaUseScriptHost.EntityId(npc), AreaUseScriptHost.OffProperty), 1);
        Assert.AreEqual((0, 0), (shot.Met(Spot), shot.Met(Next)));
    }

    [TestMethod]
    public void A_created_critter_switched_off_is_not_met_until_it_is_on_again()
    {
        using var shot = Over();
        var critter = shot.World.Make(Spot);
        void Switch(bool off) => Assert.AreEqual(GameSessionDisposition.Changed,
            shot.World.Session.WriteObjectFlag(shot.World.Session.Version, critter, SessionObjectFlagField.Object, Off, off, dataHas: false).Disposition);
        Assert.AreEqual(1, shot.Met(Spot));
        Switch(true);
        Assert.AreEqual(0, shot.Met(Spot));
        Switch(false);
        Assert.AreEqual(1, shot.Met(Spot));
    }

    [TestMethod]
    [DataRow(Map)]
    [DataRow(OtherMap)]
    public void A_companion_is_met_where_it_stands_unless_its_home_maps_records_have_it_off_or_destroyed(int home)
    {
        var led = Npc('d', home: home);
        using var shot = Over(home == Map ? [led] : []);
        shot.Live.Follower = (led, Next);
        Assert.AreEqual((0, 1), (shot.Met(Spot), shot.Met(Next)));
        var off = MapChangeKey.ForEntity(AreaUseScriptHost.EntityId(led), AreaUseScriptHost.OffProperty);
        Change(shot, home, off, 1);
        Assert.AreEqual(0, shot.Met(Next));
        Change(shot, home, off, null);
        Assert.AreEqual(1, shot.Met(Next));
        Change(shot, home, MapChangeKey.ForEntity(AreaUseScriptHost.EntityId(led), AreaUseScriptHost.DestroyedProperty), 1);
        Assert.AreEqual(0, shot.Met(Next));
    }

    [TestMethod]
    public void A_follower_left_on_another_map_is_not_met_at_its_home_cell()
    {
        // In no group of the shown map, its map row still lies in the map's data.
        var follower = Npc('d');
        using var shot = Over(follower);
        Change(shot, Map, AreaCompanionPlacement.MapKey(AreaUseScriptHost.EntityId(follower)), OtherMap);
        Assert.AreEqual(0, shot.Met(Spot));
    }
}
