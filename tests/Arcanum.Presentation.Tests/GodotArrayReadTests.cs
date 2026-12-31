using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>The client and its smoke and test code call none of the engine's methods named here that give an array: in Godot 4.7.2 reading the array's count, which every walk does,
/// hands the engine a pointer to an object the garbage collector may move meanwhile (docs/workflow/mac-crash-forensics.md, "A crash in Array::size").
/// A method outside the list, or an array out of a Variant, is not seen.</summary>
[TestClass]
public sealed class GodotArrayReadTests
{
    // The reads that are left in the client. AreaHdFontRaster takes the one glyph out of its array without the count; no other call of the engine names a glyph with its
    // OpenType features. ConnectedPads asks once, at the start; from then on the engine's signal tells it.
    private static readonly string[] Left = ["AreaHdFontRaster.cs: ShapedTextGetGlyphs", "ConnectedPads.cs: GetConnectedJoypads"];

    // In the self-test: the engine's own answers that the client's are held against, and the number of a signal's connections, which the engine gives in no other way.
    private static readonly string[] LeftInTools =
    [
        "TerrainViewerChildNodesTest.cs: FindChildren", "TerrainViewerChildNodesTest.cs: GetChildren",
        "TerrainViewerEngineArraysTest.cs: GetConnectedJoypads", "TerrainViewerEngineArraysTest.cs: GetRids", "TerrainViewerEngineArraysTest.cs: GetRids", "TerrainViewerEngineArraysTest.cs: ShapedTextGetGlyphs",
        "TerrainViewerWorldRetirementTest.cs: GetSignalConnectionList", "TerrainViewerWorldRetirementTest.cs: GetSignalConnectionList", "TerrainViewerWorldRetirementTest.cs: GetSignalConnectionList",
    ];

    [TestMethod]
    public void TheClientReadsNoEngineArrayButTheOnesLeft() => AssertReads(Left, 100, "src", "Arcanum.Godot");

    [TestMethod]
    public void TheSmokeAndTestCodeReadsNoEngineArrayButTheOnesLeft() => AssertReads(LeftInTools, 100, "tools", "terrain-viewer");

    private static void AssertReads(string[] left, int least, params string[] folder)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Arcanum.Steamwoven.sln"))) root = root.Parent;
        Assert.IsNotNull(root, "the repository root");
        var files = Directory.GetFiles(Path.Combine([root.FullName, .. folder]), "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)).ToArray();
        Assert.IsTrue(files.Length > least, $"{files.Length} files");
        var reads = files.SelectMany(file => Reads(File.ReadAllText(file)).Select(name => $"{Path.GetFileName(file)}: {name}")).Order(StringComparer.Ordinal).ToArray();
        CollectionAssert.AreEqual(left, reads, $"use ChildNodes for nodes, ConnectedPads for pads: {string.Join("; ", reads)}");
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
