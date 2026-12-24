using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Map1 = Arcanum.World.Tests.CreatedCritterRound5586Tests.World;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-MAGIC-5646 (ledger TB13, VL3, VL10; 0x4058E0, 0x4E3980, 0x4E3A70, 0x4E3D30): inside a sector the critter attached last comes first, whether a creation or a crossing attached it, in the round's scan and in a script's critters in
/// vicinity alike, over the one record of sector entries. Synthetic rows on invented cells.
/// </summary>
[TestClass]
public sealed class SectorEntryOrder5646Tests
{
    private const string Hero = "hero";

    // East of the 64-tile sector the hero and the map NPC stand in.
    private static readonly CellCoord Outside = Map1.Near(10);

    /// <summary>Both lists of the hero's sector, which have to agree: the round's scan and the vicinity of the map NPC.</summary>
    private static string[] Listed(Map1 world)
    {
        string[] vicinity = [];
        AreaHeartbeatScriptTests.WithContent(content =>
        {
            var row = world.MapRow;
            var host = new AreaUseScriptHost(world.Session, row.Key.RuntimeMap, [row], [], content, new AreaScriptWorld(() => world.Hero, _ => false, _ => null, () => null, CreatedRow: world.Row,
                CritterCell: critter => world.Host.Movers.Of(critter.Code)?.Cell, SectorEntries: () => world.Observe()));
            vicinity = [.. host.CrittersInVicinity(new(row.Key.RuntimeMap, world.MapNpc)).Where(o => host.CellOf(o) is { X: < 64 }).Select(o => o == host.Pc ? Hero : o.Code)];
        });
        string[] scanned = [.. world.Scan().Where(c => c.World.X < 64).Select(c => c.Combatant.Entity ?? Hero)];
        CollectionAssert.AreEqual(scanned, vicinity, $"the scan {string.Join(",", scanned)}; the vicinity {string.Join(",", vicinity)}");
        return scanned;
    }

    private static void HeroTo(Map1 world, CellCoord cell) { world.Hero = cell; world.Observe(); }

    private static void StepTo(Map1 world, string entity, CellCoord cell) { world.Step(entity, cell); world.Observe(); }

    [TestMethod]
    public void A_critter_made_after_the_hero_entered_the_sector_is_before_the_hero_and_one_made_before_is_after()
    {
        using var world = new Map1();
        HeroTo(world, Outside);
        var before = world.Make(Map1.Near(3));
        world.Observe();
        HeroTo(world, Map1.Near(0));
        var after = world.Make(Map1.Near(4));
        CollectionAssert.AreEqual(new[] { after, Hero, before, world.MapNpc }, Listed(world));
    }

    [TestMethod]
    public void A_critter_made_in_the_frame_the_hero_crossed_in_comes_after_the_step()
    {
        using var world = new Map1();
        HeroTo(world, Outside);
        world.Hero = Map1.Near(0);
        var made = world.Make(Map1.Near(3));
        CollectionAssert.AreEqual(new[] { made, Hero, world.MapNpc }, Listed(world));
    }

    [TestMethod]
    public void A_map_npc_that_crosses_in_after_a_creation_is_before_the_created_one()
    {
        using var world = new Map1();
        StepTo(world, world.MapNpc, Outside);
        var made = world.Make(Map1.Near(3));
        CollectionAssert.AreEqual(new[] { made, Hero }, Listed(world));
        StepTo(world, world.MapNpc, Map1.Near(5));
        CollectionAssert.AreEqual(new[] { world.MapNpc, made, Hero }, Listed(world));
    }

    [TestMethod]
    public void A_created_critter_that_crosses_takes_its_new_place_and_one_that_walks_inside_the_sector_keeps_its_own()
    {
        using var world = new Map1();
        string first = world.Make(Map1.Near(3)), second = world.Make(Map1.Near(4));
        world.Observe();
        StepTo(world, first, Map1.Near(5));
        CollectionAssert.AreEqual(new[] { second, first, Hero, world.MapNpc }, Listed(world), "a walk inside the sector");
        StepTo(world, first, Outside);
        CollectionAssert.AreEqual(new[] { second, Hero, world.MapNpc }, Listed(world));
        StepTo(world, first, Map1.Near(5));
        CollectionAssert.AreEqual(new[] { first, second, Hero, world.MapNpc }, Listed(world), "back in the sector");
    }

    [TestMethod]
    public void A_load_and_a_return_to_the_map_give_the_arrival_order_with_the_created_critters_newest_first_each_time()
    {
        using var world = new Map1();
        string first = world.Make(Map1.Near(3)), second = world.Make(Map1.Near(4));
        CollectionAssert.AreEqual(new[] { second, first, Hero, world.MapNpc }, Listed(world));
        var arrival = new[] { Hero, second, first, world.MapNpc };

        world.Observe(map: 2);
        CollectionAssert.AreEqual(arrival, Listed(world), "back from another map");
        using var loaded = world.Reload();
        CollectionAssert.AreEqual(arrival, Listed(loaded), "a load");
        using var again = loaded.Reload();
        CollectionAssert.AreEqual(arrival, Listed(again), "a second load does not turn them round");
    }

    [TestMethod]
    public void A_map_npc_the_ai_hosts_list_does_not_hold_has_the_entry_of_the_maps_opening_in_the_scan_too()
    {
        using var world = new Map1();
        var entries = new AreaSectorEntries();
        world.Step(world.MapNpc, Outside);
        Assert.AreEqual(AreaSectorEntries.LoadedElsewhere, world.ScanWith(entries).Single(c => c.Combatant.Entity == world.MapNpc).Entered);
        Assert.AreEqual(AreaSectorEntries.Loaded, entries.Of(world.MapNpc), "a reading records nothing");
    }

    [TestMethod]
    public void The_followers_arrive_before_the_hero_the_first_of_them_first_and_a_saved_crossing_before_the_maps_own()
    {
        var entries = new AreaSectorEntries();
        using var session = ConversationSessionFixture.Create();
        entries.Sync(session, 1, new(5, 5), [("oid:one", new(6, 5)), ("oid:two", new(7, 5))], null);
        Assert.IsTrue(entries.Of("oid:one") > entries.Of("oid:two") && entries.Of("oid:two") > entries.Of(null));
        // A window the hero nears later gives rows of its own: they came with the map, so they are not the newest.
        entries.ObserveLoaded("oid:crossed", new(8, 5), new(70, 5));
        entries.ObserveLoaded("oid:own", new(9, 5), new(9, 6));
        Assert.AreEqual((AreaSectorEntries.LoadedElsewhere, AreaSectorEntries.Loaded), (entries.Of("oid:crossed"), entries.Of("oid:own")));
        Assert.IsTrue(entries.Of(null) > AreaSectorEntries.LoadedElsewhere);
        entries.ObserveLoaded("oid:own", new(64, 5), new(9, 6));
        Assert.IsTrue(entries.Of("oid:own") > entries.Of("oid:one"), "a crossing after the arrival");
    }
}
