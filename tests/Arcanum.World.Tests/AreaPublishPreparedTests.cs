using Arcanum.Data.Area;
using Arcanum.Data.Maps;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-RENDER-3458: the parts of a map's publication the load worker makes ahead equal the ones the publication makes itself.</summary>
[TestClass]
public sealed class AreaPublishPreparedTests
{
    // The body lookups answer as the scans of the plan they replace: every command of an object in plan order, the first as its body, every visual by key.
    [TestMethod]
    public void The_body_lookups_answer_as_the_scans_of_the_plan()
    {
        foreach (var item in AreaCompositionFixture.Cases)
        {
            var (plan, _, _, av, bv) = AreaCompositionFixture.Create(item);
            AreaVisualRecord[] visuals = [av, bv];
            var lookups = AreaBodyLookups.Build(plan, visuals);
            var drawn = plan.Commands.Where(c => c.Identity is not null).Select(c => c.Identity!.Value).Distinct().ToArray();
            CollectionAssert.AreEquivalent(drawn, lookups.Bodies.Keys.ToArray());
            foreach (var key in drawn)
            {
                CollectionAssert.AreEqual(plan.Commands.Where(c => c.Identity == key).ToArray(), lookups.Commands[key].ToArray());
                Assert.AreSame(plan.Commands.First(c => c.Identity == key), lookups.Bodies[key]);
            }
            CollectionAssert.AreEquivalent(visuals.Select(v => v.Key).ToArray(), lookups.Visuals.Keys.ToArray());
        }
    }

    // Tables made ahead are taken over; tables made for another transition set are not, so a stale one never answers.
    [TestMethod]
    public void Transfers_take_tables_made_for_their_inputs_and_build_their_own_for_others()
    {
        var (map, row) = AreaMapTransfersTests.Load();
        var set = AreaMapTransfersTests.Set(map, AreaMapTransfersTests.Use(row, 77, new(5, 6)));
        var destinations = AreaMapTransfersTests.Destinations(map);
        IReadOnlyList<MapPlacedScript> scripts = [];
        var tables = AreaMapTransferTables.Build(map.Snapshot, set, scripts);
        Assert.IsTrue(tables.MadeFor(map.Snapshot, set, scripts));
        var own = new AreaMapTransfers(map, set, destinations, scripts);
        var taken = new AreaMapTransfers(map, set, destinations, scripts, tables);
        Assert.AreSame(tables.Uses.Keys, taken.Triggers);
        Assert.AreNotSame(tables.Uses.Keys, own.Triggers);
        CollectionAssert.AreEqual(own.Triggers.ToArray(), taken.Triggers.ToArray());
        CollectionAssert.AreEqual(own.Beds.ToArray(), taken.Beds.ToArray());
        Assert.AreEqual((own.Exits, own.Unmatched), (taken.Exits, taken.Unmatched));
        Assert.AreEqual(own.Site(row.Key), taken.Site(row.Key));

        var empty = AreaMapTransfersTests.Set(map);
        Assert.IsFalse(tables.MadeFor(map.Snapshot, empty, scripts));
        Assert.AreEqual(0, new AreaMapTransfers(map, empty, destinations, scripts, tables).Triggers.Count);
    }

    // The inventory map and the portals become the published scene's own mutable state: each is handed out once, so a second publication cannot share them.
    [TestMethod]
    public void The_mutable_parts_are_handed_out_once_and_the_parts_belong_to_their_snapshot()
    {
        var (map, _) = AreaMapTransfersTests.Load();
        var plan = AreaScenePlan.Create(map.Snapshot);
        var prepared = AreaPublishPrepared.Build(map.Snapshot, plan, map.Steps, null, null);
        Assert.IsTrue(prepared.Of(map.Snapshot));
        Assert.IsFalse(prepared.Of(AreaMapTransfersTests.Load().Map.Snapshot));
        var own = AreaInventoryMap.Build(map.Snapshot, map.Steps);
        var taken = prepared.TakeInventory();
        Assert.AreEqual((own.Status, own.Detail), (taken!.Status, taken.Detail));
        Assert.IsNull(prepared.TakeInventory());
        CollectionAssert.AreEqual(AreaPortals.From(map.Snapshot, plan).All.Select(p => p.Key).ToArray(), prepared.TakePortals()!.All.Select(p => p.Key).ToArray());
        Assert.IsNull(prepared.TakePortals());
        CollectionAssert.AreEqual(AreaConversationHost.FindSpeakers(map.Snapshot).ToArray(), prepared.Speakers.ToArray());
        Assert.IsNull(prepared.Transfers);
        Assert.IsNull(AreaPublishPrepared.Build(map.Snapshot, plan, null, null, null).TakeInventory(), "no step evidence, no seed");
    }

    // Opt-in (DAT_ROOT = the game folder): over the player's main map window, the parts made ahead are the ones the publication made, templates included.
    [TestMethod, TestCategory("RealData")]
    public void Over_a_main_map_window_the_prepared_parts_equal_the_ones_made_at_the_publication()
    {
        var result = AreaLoadOperation.Execute(1, AreaMapTransfersOriginalTests.Arguments(AreaMapTransfersOriginalTests.Root(), "Arcanum1-024-fixed"), default);
        var area = result.Area!; var steps = result.AreaStepSnapshot!;
        var prepared = AreaPublishPrepared.TryBuild(result)!;
        var chart = area.Plan.Chart;

        var speakers = AreaConversationHost.FindSpeakers(area.Snapshot);
        CollectionAssert.AreEqual(speakers.ToArray(), prepared.Speakers.ToArray());
        AreaCompanionFacts Facts(AreaSpeaker speaker) => new(0, speaker.ScriptId, default, 1, 0, 0);
        var own = AreaCompanionTemplate.From(speakers, area.Plan, area.Snapshot.Visuals, chart, new(area.Snapshot.RuntimeMap), Facts);
        var made = AreaCompanionTemplate.From(prepared.Speakers, area.Plan, area.Snapshot.Visuals, chart, new(area.Snapshot.RuntimeMap), Facts, lookups: prepared.Bodies);
        Assert.IsTrue(own.Count > 0);
        CollectionAssert.AreEqual(own.Select(t => t.Entity).ToArray(), made.Select(t => t.Entity).ToArray());
        foreach (var (a, b) in own.Zip(made))
        {
            CollectionAssert.AreEqual(a.Commands.ToArray(), b.Commands.ToArray(), a.Entity);
            CollectionAssert.AreEquivalent(a.Visuals.ToArray(), b.Visuals.ToArray(), a.Entity);
        }

        var map = new AreaMapRuntime(area.Snapshot, steps, chart);
        var transfers = new AreaMapTransfers(map, result.MapTransitions!, result.MapDestinations!, result.MapTemplateScripts);
        var taken = new AreaMapTransfers(map, result.MapTransitions!, result.MapDestinations!, result.MapTemplateScripts, prepared.Transfers);
        Assert.IsTrue(prepared.Transfers!.MadeFor(area.Snapshot, result.MapTransitions!, result.MapTemplateScripts));
        CollectionAssert.AreEqual(transfers.Triggers.ToArray(), taken.Triggers.ToArray());
        CollectionAssert.AreEqual(transfers.TriggerCells.ToArray(), taken.TriggerCells.ToArray());
        CollectionAssert.AreEqual(transfers.ScriptedTriggers.ToArray(), taken.ScriptedTriggers.ToArray());
        CollectionAssert.AreEqual(transfers.ScriptTiles.ToArray(), taken.ScriptTiles.ToArray());
        CollectionAssert.AreEqual(transfers.ScriptSectors.ToArray(), taken.ScriptSectors.ToArray());
        CollectionAssert.AreEqual(transfers.Beds.ToArray(), taken.Beds.ToArray());

        Assert.AreEqual(AreaInventoryMap.Build(area.Snapshot, steps).Detail, prepared.TakeInventory()!.Detail);
        CollectionAssert.AreEqual(AreaPortals.From(area.Snapshot, area.Plan).All.Select(p => (p.Key, p.Entity, p.Art)).ToArray(),
            prepared.TakePortals()!.All.Select(p => (p.Key, p.Entity, p.Art)).ToArray());
    }
}
