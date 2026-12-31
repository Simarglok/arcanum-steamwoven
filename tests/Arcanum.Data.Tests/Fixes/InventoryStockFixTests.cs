using Arcanum.Data.Characters;
using Arcanum.Data.Fixes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Data.Tests.Technology.TechTextsTests;

namespace Arcanum.Data.Tests.Fixes;

/// <summary>DF10: the paper of the Illuminated Decoy in the inventors' stock lists, over synthetic lists (no game text).</summary>
[TestClass]
public sealed class InventoryStockFixTests
{
    private const int Beside = 14113, Paper = 14114;

    private static InventorySourceEntry[] Lines(int set, string lines, Func<int, bool>? exists = null)
    {
        var text = string.Concat(Enumerable.Range(1, set).Select(n => $"{{{n}}}{{set: 1,2 {(n == set ? lines : "10,14113")}}}\n"));
        var read = InventorySourceRules.Read(Mes(text), null, set, exists ?? (_ => true));
        Assert.AreEqual(InventorySourceStatus.Parsed, read.Status);
        return [.. read.Set!.Items];
    }

    [TestMethod]
    [DataRow(7), DataRow(115)]
    public void The_inventors_have_the_paper_last_at_the_rate_of_its_neighbour(int set)
    {
        CollectionAssert.AreEqual(new InventorySourceEntry[] { new(10, Beside), new(10, 14117), new(10, Paper) }, Lines(set, "10,14113 10,14117"));
        CollectionAssert.AreEqual(new InventorySourceEntry[] { new(25, Beside), new(25, Paper) }, Lines(set, "25,14113"));
    }

    [TestMethod]
    public void Any_other_list_is_read_as_it_stands()
    {
        CollectionAssert.AreEqual(new InventorySourceEntry[] { new(10, Beside) }, Lines(8, "10,14113"), "another list");
        CollectionAssert.AreEqual(new InventorySourceEntry[] { new(10, 14117) }, Lines(7, "10,14117"), "a list without the paper beside");
        CollectionAssert.AreEqual(new InventorySourceEntry[] { new(5, Paper), new(10, Beside) }, Lines(7, "5,14114 10,14113"), "a list that has it (a patched installation)");
        CollectionAssert.AreEqual(new InventorySourceEntry[] { new(10, Beside) }, Lines(7, "10,14113", basic => basic != Paper), "no such prototype");
        var full = Enumerable.Repeat(new InventorySourceEntry(10, Beside), InventorySourceRules.MaxItems).ToArray();
        Assert.AreSame(full, InventoryStockFix.Apply(7, full, _ => true), "a full list");
    }

    [TestMethod]
    public void Every_row_holds_in_both_modes_and_names_its_list_once()
    {
        Assert.IsTrue(InventoryStockFix.Table.All(fix => DataFixProfile.All.All(profile => profile.Applies(fix.LedgerId))));
        Assert.AreEqual(InventoryStockFix.Table.Count, InventoryStockFix.Table.Select(fix => fix.Set).Distinct().Count());
    }
}
