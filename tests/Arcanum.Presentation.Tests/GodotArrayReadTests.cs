using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>The client calls none of the engine's methods named here that give an array: in Godot 4.7.2 reading the array's count, which every walk does,
/// hands the engine a pointer to an object the garbage collector may move meanwhile (docs/workflow/mac-crash-forensics.md, "A crash in Array::size").
/// A method outside the list, or an array out of a Variant, is not seen.</summary>
[TestClass]
public sealed class GodotArrayReadTests
{
    // The reads that are left: they wait for #6845.
    private static readonly string[] Left =
        ["AreaHdFontRaster.cs: GetRids", "AreaHdFontRaster.cs: ShapedTextGetGlyphs", "LauncherStartHold.cs: GetConnectedJoypads", "ViewerPad.cs: GetConnectedJoypads"];

    [TestMethod]
    public void TheClientReadsNoEngineArrayButTheOnesLeft()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Arcanum.Steamwoven.sln"))) root = root.Parent;
        Assert.IsNotNull(root, "the repository root");
        var files = Directory.GetFiles(Path.Combine(root.FullName, "src", "Arcanum.Godot"), "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)).ToArray();
        Assert.IsTrue(files.Length > 100, $"{files.Length} client files");
        var reads = files.SelectMany(file => Reads(File.ReadAllText(file)).Select(name => $"{Path.GetFileName(file)}: {name}")).Order(StringComparer.Ordinal).ToArray();
        CollectionAssert.AreEqual(Left, reads, $"use ChildNodes for nodes: {string.Join("; ", reads)}");
    }

    [TestMethod]
    public void TheCheckSeesEachRead()
    {
        Assert.AreEqual("GetChildren", string.Join(',', Reads("foreach (var child in node.GetChildren(true)) Walk(child);")));
        Assert.AreEqual("FindChildren", string.Join(',', Reads("var found = root?.FindChildren(\"*\");")));
        Assert.AreEqual("GetChildren", string.Join(',', Reads("return GetChildren().Count;")));
        Assert.AreEqual("GetNodesInGroup", string.Join(',', Reads("GetTree().GetNodesInGroup(name)")));
        Assert.AreEqual("GetChildren", string.Join(',', Reads("nodes.SelectMany(node.GetChildren)")));
        Assert.AreEqual("", string.Join(',', Reads("/// what <c>GetChildren()</c> gives\n// GetChildren()\nnode.ChildList(); node.GetChild(0); node.GetChildCount(); // not GetChildren()")));
    }

    // Comments are cut first; the name counts without its bracket too, as a method handed on.
    private static IEnumerable<string> Reads(string source) =>
        Regex.Matches(Regex.Replace(source, @"(^|\s)//.*$", "", RegexOptions.Multiline),
                @"\b(GetChildren|FindChildren|GetNodesInGroup|GetGroups|GetConnectedJoypads|IntersectShape|SurfaceGetArrays|GetRids|ShapedTextGetGlyphs|GetSignalConnectionList|GetSignalList|GetMethodList|GetPropertyList|GetMetaList|ActionGetEvents)\b")
            .Select(match => match.Groups[1].Value);
}
