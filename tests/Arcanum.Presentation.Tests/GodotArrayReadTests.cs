using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>The client reads no array the engine makes for it where a plain read exists: in Godot 4.7.2 the array's count hands the engine a pointer
/// the garbage collector may move meanwhile (docs/workflow/mac-crash-forensics.md, "A crash in Array::size").</summary>
[TestClass]
public sealed class GodotArrayReadTests
{
    // The list of connected pads has no plain read yet: these two wait for #6845.
    private static readonly string[] PadLists = ["LauncherStartHold.cs", "ViewerPad.cs"];

    [TestMethod]
    public void TheClientWalksNoNodesThroughAnEngineArray()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Arcanum.Steamwoven.sln"))) root = root.Parent;
        Assert.IsNotNull(root, "the repository root");
        var files = Directory.GetFiles(Path.Combine(root.FullName, "src", "Arcanum.Godot"), "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)).ToArray();
        Assert.IsTrue(files.Length > 100, $"{files.Length} client files");
        var reads = files.SelectMany(file => Reads(File.ReadAllText(file)).Select(name => $"{Path.GetFileName(file)}: {name}")).Order(StringComparer.Ordinal).ToArray();
        CollectionAssert.AreEqual(PadLists.Select(file => $"{file}: GetConnectedJoypads").ToArray(), reads, $"use ChildNodes instead: {string.Join("; ", reads)}");
    }

    [TestMethod]
    public void TheCheckSeesEachRead()
    {
        Assert.AreEqual("GetChildren", string.Join(',', Reads("foreach (var child in node.GetChildren(true)) Walk(child);")));
        Assert.AreEqual("FindChildren", string.Join(',', Reads("var found = root?.FindChildren(\"*\");")));
        Assert.AreEqual("GetChildren", string.Join(',', Reads("return GetChildren().Count;")));
        Assert.AreEqual("GetNodesInGroup", string.Join(',', Reads("GetTree().GetNodesInGroup(name)")));
        Assert.AreEqual("", string.Join(',', Reads("/// what <c>GetChildren()</c> gives\n// GetChildren()\nnode.ChildList(); node.GetChild(0); node.GetChildCount();")));
    }

    private static IEnumerable<string> Reads(string source) =>
        Regex.Matches(Regex.Replace(source, @"^\s*//.*$", "", RegexOptions.Multiline), @"\b(GetChildren|FindChildren|GetNodesInGroup|GetConnectedJoypads|IntersectShape|GetSignalConnectionList)\(")
            .Select(match => match.Groups[1].Value);
}
