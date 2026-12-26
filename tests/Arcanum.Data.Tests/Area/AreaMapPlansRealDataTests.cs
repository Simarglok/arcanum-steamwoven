using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Tests.Shared;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Data.Tests.Area;

/// <summary>Opt-in (DAT_ROOT = the game folder): every interior gets a whole-map plan, opens and publishes a complete
/// snapshot (docs/world/whole-map-plans.md; all 80 since ARC-DATA-024): one that stops is a regression. The counts of each
/// interior are pinned in <c>AreaMapPlansRealDataTests.pins.txt</c>, which this test writes (<see cref="RealDataPins"/>,
/// ARC-DATA-1435).</summary>
[TestClass]
public sealed class AreaMapPlansRealDataTests
{
    private static readonly string[] Source =
    [
        "Written by AreaMapPlansRealDataTests with ARC_PINS_WRITE=1 from the installed retail game 1.0.7.4 (DAT_ROOT); do not edit by hand.",
        "One line per interior of the map catalogue, from a cold strict whole-map build: the catalogue and runtime map numbers; core terrain cells,",
        "static and aggregate objects; visuals, split into bodies, other frames of door and window ARTs (portal) and other frames of scenery ARTs",
        "(scenery); the scenery those belong to, split into the looping ones (ARC-RENDER-035) and beds (the occupied frame, ARC-WORLD-1162 SWB15);",
        "frame requests (each distinct selection once, ARC-DATA-024; NPC bodies stored off included, ARC-SCRIPT-1360); roof blocks (ARC-RENDER-021).",
    ];

    [TestMethod, TestCategory("RealData")]
    public void Every_interior_opens_and_publishes_a_complete_snapshot_with_the_pinned_counts()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in whole-map check; this is not a synthetic pass.");
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        var opened = ContentStack.Open(discovery.Plan!);
        Assert.AreEqual(ContentStackStatus.Ready, opened.Status, opened.Detail);
        using var stack = opened.Stack!;
        var catalog = WorldCatalog.Open(stack);

        var pins = new List<string>();
        foreach (var map in catalog.Maps.Where(m => m.Name != "arcanum1-024-fixed"))
        {
            // ARC-DEV-375: the pinned request counts are of a cold strict build; the process-wide resident memo would serve earlier maps' selections.
            AreaResidentVisuals.Shared.Clear();
            var plan = AreaMapPlans.Create(stack, catalog, map.Name, data: null);
            Assert.AreEqual(AreaMapPlanStatus.Ready, plan.Status, $"{map.Name}: {plan.Detail}");
            Assert.AreEqual(AreaSectorSelection.AllSectors, plan.Plan!.Plan.Selection);
            using var owner = plan.Plan.Open();
            var inspection = owner.Inspect();
            Assert.IsNotNull(inspection.Snapshot, map.Name);
            Assert.IsTrue(inspection.IsComplete, map.Name);
            var snapshot = inspection.Snapshot!;
            // ARC-RENDER-021: the roof blocks of the core sectors, every one admitted, with the installed shades.
            if (snapshot.Roofs.Count > 0) Assert.AreEqual(new AreaRoofShades(255, 200, 80), snapshot.RoofShades);
            // ARC-RENDER-035: every other frame of each animated scenery is decoded for its animation loop (a bed's for its
            // occupied look, ARC-WORLD-1162); no installed frame of them has a delta (ledger AS6) and every one has a positive
            // frame rate (AS3).
            var sceneryFrames = snapshot.Visuals.Where(v => v.Key.Layer == AreaLayerKind.SceneryFrame).ToArray();
            var owners = sceneryFrames.GroupBy(v => v.Key.Object!.Value).ToDictionary(g => g.Key, g => g.Count());
            var bodies = snapshot.Visuals.Where(v => v.Key.Layer == AreaLayerKind.Body && v.Key.Object is { } o && owners.ContainsKey(o)).ToArray();
            Assert.AreEqual(owners.Count, bodies.Length, map.Name);
            Assert.IsTrue(bodies.All(b => b.FramesPerSecond > 0 && owners[b.Key.Object!.Value] == b.FrameCount - 1), map.Name);
            Assert.IsFalse(sceneryFrames.Concat(bodies).Any(v => v.ArtOffsetX != 0 || v.ArtOffsetY != 0), map.Name);
            Assert.IsFalse(inspection.Issues.Any(i => i.SourceIndex >= 4096 && i.Stage is AreaStage.Appearance or AreaStage.Mapping or AreaStage.Frame), map.Name);
            // ARC-DATA-023: every installed name resolves; no complete interior draws bad art.
            Assert.IsFalse(snapshot.Visuals.Any(v => v.Policy == "original-badart-v1"), map.Name);
            var beds = bodies.Count(b => AreaBedArt.IsBed(b.RawArt));
            var counts = snapshot.Reconciliation;
            pins.Add($"{map.Name}|map={snapshot.CatalogueMap}/{snapshot.RuntimeMap} terrain={counts.CoreTerrain} statics={counts.Statics} aggregate={counts.Aggregate} " +
                $"visuals={counts.Visuals} bodies={Layer(AreaLayerKind.Body)} portal={Layer(AreaLayerKind.PortalFrame)} scenery={sceneryFrames.Length} " +
                $"animated={bodies.Length - beds} beds={beds} requests={inspection.Usage.FrameRequests} roofs={snapshot.Roofs.Count}");

            int Layer(AreaLayerKind layer) => snapshot.Visuals.Count(v => v.Key.Layer == layer);
        }
        Assert.AreEqual(80, pins.Count);
        RealDataPins.Verify("tests/Arcanum.Data.Tests/Area/AreaMapPlansRealDataTests.pins.txt", Source, pins);
    }
}
