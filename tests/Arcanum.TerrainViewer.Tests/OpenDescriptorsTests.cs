using Arcanum.TerrainViewer.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>An open file is listed by its name, a left one is a leak, and only the pair of a late loaded assembly is not judged.</summary>
[TestClass]
public sealed class OpenDescriptorsTests
{
    private static readonly string[] s_assemblies = ["/sdk/System.Late.dll"];
    private static readonly OpenDescriptor[] s_before = [new(3, "file", "/games/arcanum1.dat"), new(4, "pipe", "")];

    private static OpenDescriptor Late(int number) => new(number, "file", "/sdk/System.Late.dll");

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public void An_opened_file_is_in_the_list_until_it_is_closed()
    {
        var path = Path.Combine(Path.GetTempPath(), $"open-descriptors-{Guid.NewGuid():N}");
        try
        {
            using (File.Create(path)) Assert.AreEqual(1, Named(path));
            Assert.AreEqual(0, Named(path));
        }
        finally { File.Delete(path); }

        static int Named(string path) => OpenDescriptors.List().Count(descriptor => Path.GetFileName(descriptor.Path) == Path.GetFileName(path));
    }

    [TestMethod]
    public void Nothing_new_is_no_leak() => Assert.IsFalse(OpenDescriptors.Compare(s_before, s_before, s_assemblies).Leaks);

    [TestMethod]
    [DataRow("file", "/games/arcanum1.dat")]
    [DataRow("file", "/sdk/System.Other.dll")]
    [DataRow("socket", "")]
    public void One_more_descriptor_is_a_leak(string kind, string path)
    {
        var growth = OpenDescriptors.Compare(s_before, [.. s_before, new(5, kind, path)], s_assemblies);
        Assert.IsTrue(growth.Leaks);
        Assert.AreEqual(1, growth.Others.Count);
    }

    [TestMethod]
    public void The_pair_of_a_late_assembly_is_named_and_not_judged()
    {
        var growth = OpenDescriptors.Compare(s_before, [.. s_before, Late(5), Late(6)], s_assemblies);
        Assert.IsFalse(growth.Leaks);
        Assert.AreEqual("opened=[] closed=[] lateAssemblies=[5:file:System.Late.dll, 6:file:System.Late.dll]", growth.ToString());
    }

    [TestMethod]
    public void A_late_assembly_hides_no_leak_beside_it() =>
        Assert.IsTrue(OpenDescriptors.Compare(s_before, [.. s_before, Late(5), Late(6), new(7, "pipe", "")], s_assemblies).Leaks);

    [TestMethod]
    public void A_third_descriptor_of_one_assembly_is_a_leak()
    {
        Assert.IsTrue(OpenDescriptors.Compare(s_before, [.. s_before, Late(5), Late(6), Late(7)], s_assemblies).Leaks);
        Assert.IsTrue(OpenDescriptors.Compare([.. s_before, Late(5), Late(6)], [.. s_before, Late(5), Late(6), Late(7)], s_assemblies).Leaks);
    }

    [TestMethod]
    public void A_descriptor_that_replaced_a_closed_one_is_named_and_no_growth()
    {
        var growth = OpenDescriptors.Compare(s_before, [s_before[0], new(4, "socket", "")], s_assemblies);
        Assert.IsFalse(growth.Leaks);
        Assert.AreEqual("opened=[4:socket] closed=[4:pipe] lateAssemblies=[]", growth.ToString());
    }

    [TestMethod]
    public void The_log_shows_no_folder() => Assert.AreEqual("3:file:arcanum1.dat", s_before[0].ToString());
}
