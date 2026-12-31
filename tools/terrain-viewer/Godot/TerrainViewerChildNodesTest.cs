using Godot;

namespace Arcanum.TerrainViewer;

public static partial class TerrainViewerSelfTest
{
    /// <summary>The client's own walks of the node tree give what the engine's lists give, in the same order, internal children included or left out alike.</summary>
    private static void AssertChildNodesGiveTheEnginesLists()
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("child nodes self-test: " + why); }
        var root = new Control();
        try
        {
            var row = new HBoxContainer(); var scroll = new ScrollContainer(); // a scroll container brings internal children of its own
            root.AddChild(row); root.AddChild(new TextureRect()); root.AddChild(scroll);
            root.AddChild(new TextureRect(), false, Node.InternalMode.Front); root.AddChild(new CanvasLayer(), false, Node.InternalMode.Back);
            row.AddChild(new TextureRect()); row.AddChild(new AreaRoundView()); row.AddChild(new TextureRect(), false, Node.InternalMode.Back);
            Require(root.GetChildCount(true) > root.GetChildCount() && scroll.GetChildCount(true) > 0, "the tree holds internal children");
            foreach (var node in new Node[] { root, row, scroll })
                foreach (var inside in new[] { false, true })
                    Require(node.ChildList(inside).SequenceEqual(node.GetChildren(inside)), $"children of {node.GetClass()} internal={inside}");
            SameBelow<TextureRect>("TextureRect", 4); SameBelow<CanvasLayer>("CanvasLayer", 2);
            foreach (var child in root.ChildList()) { root.RemoveChild(child); child.Free(); }
            Require(root.GetChildCount() == 0, "children removed during the walk");
        }
        finally { root.Free(); }

        void SameBelow<T>(string type, int least) where T : Node
        {
            var own = root.Descendants<T>(); var engine = root.FindChildren("*", type, true, false).ToArray();
            Require(own.Count >= least && own.SequenceEqual(engine), $"{type}: own {own.Count} [{string.Join(' ', own.Select(node => root.GetPathTo(node)))}], the engine {engine.Length} [{string.Join(' ', engine.Select(node => root.GetPathTo(node)))}]");
        }
    }
}
