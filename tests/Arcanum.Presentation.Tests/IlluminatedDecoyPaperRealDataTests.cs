using Arcanum.Data.Area;
using Arcanum.Data.Characters;
using Arcanum.Data.Content;
using Arcanum.Data.Fixes;
using Arcanum.Data.Maps;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>DF10 on the installed data (opt-in <c>DAT_ROOT</c>): the two inventor lists end in the paper of schematic 5050 at the rate of its neighbour, no other list has it, and an inventor of the main map has it only from a restock on, now and then.</summary>
[TestClass]
public sealed class IlluminatedDecoyPaperRealDataTests
{
    private const int Paper = 14134, Beside = 14133, Restocks = 100;

    [TestMethod, TestCategory("RealData")]
    public void An_inventor_has_the_paper_now_and_then_from_a_restock_on()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var map = catalog.Maps.Single(m => string.Equals(m.Name, QuestScenarioWindowWalkRealDataTests.Map, StringComparison.OrdinalIgnoreCase));
        const int locationSlot = 1, sourceSlot = 57;
        var place = catalog.ReadMobiles(map).Objects.First(o => o.Type == 16 && o.Fields.GetValueOrDefault(sourceSlot)?.Number == 7 && o.Fields.GetValueOrDefault(locationSlot)?.Number is not null);
        var at = place.Fields[locationSlot].Number!.Value;
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, default, sector: new AreaSectorCoordinate((at & uint.MaxValue) >> 6, (at >> 32) >> 6));

        var lists = Enumerable.Range(1, world.Barter.Sources.Count).Where(set => InventorySourceRules.Read(world.Barter.Sources, world.Barter.Buy, set, world.Barter.Existing.Contains).Set?.Items.Any(line => line.BasicPrototype == Paper - 20) == true).ToArray();
        CollectionAssert.AreEqual(InventoryStockFix.Table.Select(fix => fix.Set).ToArray(), lists);
        foreach (var set in lists)
            Assert.AreEqual(new InventorySourceEntry(10, Paper - 20), InventorySourceRules.Read(world.Barter.Sources, world.Barter.Buy, set, world.Barter.Existing.Contains).Set!.Items[^1]);

        var session = world.Session;
        var restock = new AreaRestockHost(session, world.Inventory, world.Barter, new QuestScenarioNpcEncumbranceRealDataTests.Offscreen());
        var events = new AreaEventWorld(() => world.Combat, () => null, restock: () => restock, itemScripts: () => world.Inventory.ItemScripts(session));
        var holder = session.QueryMapInventory(session.QueryActor().Map)!.Holders.Single(h => h.Entity == "oid:" + place.OwnIdSha256).Entity;
        bool Has(int prototype) => session.QueryMapInventory(session.QueryActor().Map)!.Holders.Single(h => h.Entity == holder).Items.Any(item => item.Facts.Kind.Prototype == prototype);
        Assert.IsFalse(Has(Paper), "the stock that is made is left alone");
        int paper = 0, beside = 0;
        for (var i = 0; i < Restocks; i++)
        {
            Assert.AreEqual(GameSessionDisposition.Changed, session.RegenerateInventory(session.Version, holder, events).Disposition);
            if (Has(Paper)) paper++;
            if (Has(Beside)) beside++;
        }
        Console.WriteLine($"decoy-paper inventor={holder} restocks={Restocks} paper={paper} paper-of-5040={beside}");
        Assert.IsTrue(paper is > 1 and < 30, $"about one restock in ten: {paper} of {Restocks}");
    }
}
