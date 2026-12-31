using Arcanum.Data.Fixes;
using Arcanum.Data.Technology;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Data.Tests.Technology.TechTextsTests;

namespace Arcanum.Data.Tests.Fixes;

/// <summary>DF8: the product a schematic's line names wrongly, over synthetic tables (no game text).</summary>
[TestClass]
public sealed class SchematicProductFixTests
{
    private static SchematicRecord Read(int number, string product) => SchematicCatalog.Create(
        Mes($"{{{number}}}{{1}}{{{number + 1}}}{{2}}{{{number + 2}}}{{300}}{{{number + 3}}}{{15066}}{{{number + 4}}}{{4000}}{{{number + 5}}}{{{product}}}{{{number + 6}}}{{1}}\n"),
        Mes("{0}{a}{1}{b}{2}{c}")).Catalog!.Read(number).Record!;

    [TestMethod]
    public void The_arachnids_schematic_makes_the_working_one_only_while_the_table_names_the_twin()
    {
        var made = Read(5040, "15176");
        CollectionAssert.AreEqual(new[] { 15212, 15212, 15212 }, made.Product.Bases.ToArray());
        Assert.AreEqual((1, 1), (made.Product.Tokens, made.Quantity));
        CollectionAssert.AreEqual(new[] { 15066, 15066, 15066 }, made.Component1.Bases.ToArray());

        // Another table (a patch, a mod) is read as it stands.
        CollectionAssert.AreEqual(new[] { 15170, 15170, 15170 }, Read(5040, "15170").Product.Bases.ToArray());
        CollectionAssert.AreEqual(new[] { 15176, 15170, 15170 }, Read(5040, "15176 15170").Product.Bases.ToArray());
        Assert.IsTrue(Read(5040, "").Product.IsEmpty);
    }

    [TestMethod]
    public void The_decoys_schematic_makes_the_decoy_only_while_the_table_names_the_arachnid()
    {
        CollectionAssert.AreEqual(new[] { 15170, 15170, 15170 }, Read(5050, "15176").Product.Bases.ToArray());
        CollectionAssert.AreEqual(new[] { 15212, 15212, 15212 }, Read(5050, "15212").Product.Bases.ToArray());
        // A schematic without a row keeps the same number.
        CollectionAssert.AreEqual(new[] { 15176, 15176, 15176 }, Read(5060, "15176").Product.Bases.ToArray());
    }

    [TestMethod]
    public void Every_row_holds_in_both_modes_and_names_its_schematic_once()
    {
        Assert.IsTrue(SchematicProductFix.Table.All(fix => DataFixProfile.BothModesRows.Contains(fix.LedgerId) && !DataFixProfile.DialogRows.Contains(fix.LedgerId) && fix.Installed != fix.Corrected));
        Assert.AreEqual(SchematicProductFix.Table.Count, SchematicProductFix.Table.Select(fix => fix.Schematic).Distinct().Count());
    }
}
