using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>The children of a node as a plain .NET array. Use these in place of <c>Node.GetChildren</c> and <c>Node.FindChildren</c>: Godot 4.7.2
/// gives those as a <c>Godot.Collections.Array</c>, whose <c>Count</c> (read by every <c>foreach</c> and LINQ call) hands the engine an unpinned
/// pointer to a field of the managed wrapper. A collection that moves the wrapper during that call leaves the engine reading freed memory, and the
/// process dies in <c>Array::size</c> (ARC-DEV-6801, godotengine/godot#124016). A count and a child by its index pass nothing that can move.</summary>
internal static class ChildNodes
{
    /// <summary>What <c>GetChildren</c> gives: a snapshot, so the caller may remove or free the children while it walks them.</summary>
    public static Node[] ChildList(this Node node, bool includeInternal = false)
    {
        var children = new Node[node.GetChildCount(includeInternal)];
        for (var index = 0; index < children.Length; index++) children[index] = node.GetChild(index, includeInternal);
        return children;
    }

    /// <summary>What <c>FindChildren("*", type, recursive: true, owned: false)</c> gives: every node of the type below this one, internal ones too,
    /// each before its own children.</summary>
    public static List<T> Descendants<T>(this Node node) where T : Node
    {
        var found = new List<T>();
        Collect(node, found);
        return found;
    }

    private static void Collect<T>(Node node, List<T> found) where T : Node
    {
        foreach (var child in node.ChildList(includeInternal: true))
        {
            if (child is T match) found.Add(match);
            Collect(child, found);
        }
    }
}
