using Arcanum.Data.Characters;
using Arcanum.Data.Combat;
using Arcanum.Data.Content;
using Arcanum.Data.Messages;
using Arcanum.Data.Maps;
using Arcanum.Simulation.Items;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

[TestClass]
public sealed class BarterLinesRealDataTests
{
    // Every range the barter window asks for has lines in all four gender files, with as many %d as the rules give numbers.
    [TestMethod, TestCategory("RealData")]
    public void Every_barter_line_of_the_installed_files_takes_the_numbers_of_its_rule()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var files = GeneratedDialogFiles.Load(stack).Files!;
        TradeLine[] asked = [.. TradeLineRules.Buy(5, 0, worn: true), .. TradeLineRules.Buy(0, 0, false), TradeLineRules.Sale(5, 0, 5), TradeLineRules.Sale(5, 0, 4),
            TradeLineRules.Sale(0, 0, 0), TradeLineRules.Sale(0, TradeRules.StolenFlag, 0)];
        foreach (var npcMale in new[] { true, false })
            foreach (var pcMale in new[] { true, false })
                foreach (var line in asked)
                {
                    var file = GeneratedDialogFiles.NpcLineFile(GeneratedLineGroup.Npc, npcMale, pcMale, npcDumb: false);
                    var count = files.RunLength(file, line.First, line.Last);
                    Assert.IsTrue(count > 0, $"{file} {line.First}");
                    for (var at = 0; at < count; at++)
                    {
                        var text = System.Text.Encoding.Latin1.GetString(files.Line(file, line.First + at).Message!.Bytes.Span);
                        Assert.AreEqual(line.Numbers.Length, text.Split("%d").Length - 1, $"{file} {line.First + at}");
                        Assert.AreEqual(text.Trim(), text, "no space at the ends: the original's joined parts run together");
                    }
                }
    }

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void Stolen_goods_and_fences_of_the_installed_data()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        var data = AreaBarterData.Load(Path.Combine(root, "modules", "Arcanum.dat")).Data!;
        var prototypes = Enumerable.Range(6000, 9300).Where(n => data.Prototype(n)?.Item is { } item && (item.Flags & TradeRules.StolenFlag) != 0).ToArray();
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        int stolen = 0, wontSell = 0, fences = 0;
        var where = new SortedSet<string>();
        foreach (var map in WorldCatalog.Open(stack).Maps.Where(m => m.Name != "arcanum1-024-fixed"))
        {
            Arcanum.Data.Area.AreaSnapshot snapshot;
            try { snapshot = InteriorLoads.Load(root, map.Name)!.Snapshot; }
            catch (Exception error) when (error is InvalidOperationException or Arcanum.Data.Area.AreaException) { continue; }
            foreach (var row in snapshot.Objects)
            {
                if (CombatFieldReader.Read(row).Fields is not { } fields) continue;
                if (fields.Item is { } item) { if ((item.Flags & TradeRules.StolenFlag) != 0) { stolen++; where.Add("stolen@" + map.Name); } if ((item.Flags & TradeRules.WontSellFlag) != 0) wontSell++; }
                if (fields.Npc is { } npc && (npc.Flags & TradeRules.FenceFlag) != 0) { fences++; where.Add("fence@" + map.Name); }
            }
        }
        // First observation 2026-12-27: no fence, so a stolen item never has another refusal than its own; the two stolen items are in the Thieves' cave and the Caladon Sanders basement.
        Assert.AreEqual((0, 2, 2, 0), (prototypes.Length, stolen, wontSell, fences), string.Join(" ", where));
        Console.WriteLine($"stolen prototypes {string.Join(",", prototypes)}; stolen items {stolen}; won't-sell items {wontSell}; fences {fences}; {string.Join(" ", where)}");
    }
}
