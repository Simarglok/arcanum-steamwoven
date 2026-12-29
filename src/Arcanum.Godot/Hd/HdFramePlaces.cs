using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// Where the controls of a window or strip lie on the device, for the pack frames they draw: a frame at rest gets a copy made for its place (<see cref="HdInterfaceTexture"/>), a moving one does not. A texture's draw
/// names only the canvas item, so the controls are found among those under the watched roots. Once a frame the places are compared: a control that moved draws anew the ordinary way, and again when it has stood
/// <see cref="RestFrames"/> frames. Main thread only. (ARC-RENDER-3085)
/// </summary>
internal static class HdFramePlaces
{
    /// <summary>Frames a control must stand still before copies are made for its place.</summary>
    internal const int RestFrames = 3;
    // Frames after a new window size in which the controls come to rest and get their copies, before those of the earlier size go.
    private const int SweepFrames = 30;

    private sealed class Known(CanvasItem canvas)
    {
        public readonly CanvasItem Canvas = canvas;
        public Transform2D Device;
        public int Stood;
        // What its last draw shows. The engine keeps only the textures' numbers, and a control at rest does not draw again: a picture let go here would turn white on the screen.
        public readonly List<Texture2D> Shown = [];
        public ulong ShownIn;
    }

    private static readonly List<Node> Roots = [];
    private static readonly Dictionary<Rid, Known> Items = [];
    // Drew a pack frame and is not looked up yet; under no watched root.
    private static readonly HashSet<Rid> Unknown = [], Foreign = [];
    private static readonly List<Rid> Gone = [];
    // Left the tree: they draw anew when they come back.
    private static readonly HashSet<Rid> Left = [];
    private static bool _listening;
    private static int _sweepIn;

    /// <summary>Counts the sizes the window has had; a copy knows the last one it was drawn in.</summary>
    internal static int WindowSizes { get; private set; }

    /// <summary>The controls under <paramref name="root"/> may draw copies made for their place, until it leaves the tree.</summary>
    internal static void Watch(Node root)
    {
        if (!_listening && Engine.GetMainLoop() is SceneTree tree) { _listening = true; tree.ProcessFrame += Tick; tree.Root.SizeChanged += Resized; }
        Roots.RemoveAll(known => !GodotObject.IsInstanceValid(known));
        if (!Roots.Contains(root)) Roots.Add(root);
        Foreign.Clear();
    }

    /// <summary>The way from the control's units to device pixels, or null while it moves, is not known yet or is not watched.</summary>
    internal static Transform2D? Resting(Rid item)
    {
        if (!Items.TryGetValue(item, out var known))
        {
            Left.Remove(item); // it draws again
            if (Roots.Count > 0 && !Foreign.Contains(item)) Unknown.Add(item);
            return null;
        }
        return known.Stood >= RestFrames && GodotObject.IsInstanceValid(known.Canvas) && known.Canvas.IsInsideTree() && Device(known.Canvas) == known.Device ? known.Device : null;
    }

    /// <summary>Is the control under a watched root, so that what it draws is kept (<see cref="Show"/>)? One not looked up yet is looked up now.</summary>
    internal static bool Watches(Rid item)
    {
        if (Unknown.Contains(item)) FindUnknown();
        return Items.ContainsKey(item);
    }

    /// <summary>What the control's last draw shows. A self-test reads it.</summary>
    internal static IReadOnlyList<Texture2D> ShownBy(Rid item) => Items.TryGetValue(item, out var known) ? known.Shown : [];

    /// <summary>Keeps what the control draws now until its next draw.</summary>
    internal static void Show(Rid item, Texture2D drawn)
    {
        if (!Items.TryGetValue(item, out var known)) return;
        var now = Engine.GetProcessFrames();
        if (known.ShownIn != now) known.Shown.Clear();
        known.ShownIn = now;
        if (!known.Shown.Contains(drawn)) known.Shown.Add(drawn);
    }

    /// <summary>What the control's last draw shows is kept for it (<see cref="Show"/>), or it is off the screen for good or until its next draw.</summary>
    internal static bool Keeps(Rid item) => Items.TryGetValue(item, out var known) ? known.Shown.Count > 0 : Left.Contains(item);

    /// <summary>Has the control draw again.</summary>
    internal static void Redraw(Rid item)
    {
        if (!Items.TryGetValue(item, out var known) || !GodotObject.IsInstanceValid(known.Canvas)) return;
        known.ShownIn = 0; // also a second draw in one frame starts anew
        known.Canvas.QueueRedraw();
    }

    private static Transform2D Device(CanvasItem canvas) => canvas.GetViewport().GetStretchTransform() * canvas.GetGlobalTransformWithCanvas();

    // A control whose place did not change with the window draws again too, so that its copies count as used at the new size.
    private static void Resized()
    {
        WindowSizes++;
        _sweepIn = SweepFrames;
        foreach (var known in Items.Values) known.Device = default;
    }

    private static void Sweep()
    {
        // A hidden control draws again when it is shown.
        foreach (var known in Items.Values) if (GodotObject.IsInstanceValid(known.Canvas) && !known.Canvas.IsVisibleInTree()) known.Shown.Clear();
        InterfaceHd.DropPlacedOfEarlierSizes();
        ItemPictures.DropEarlierSizes();
    }

    /// <summary>One frame: at rest it compares places only, and allocates nothing.</summary>
    internal static void Tick()
    {
        if (Unknown.Count > 0) FindUnknown();
        if (!InterfaceHd.Enabled) return;
        if (_sweepIn > 0 && InterfaceHd.DirectPending == 0 && --_sweepIn == 0) Sweep();
        foreach (var (item, known) in Items)
        {
            if (!GodotObject.IsInstanceValid(known.Canvas) || !known.Canvas.IsInsideTree()) { Gone.Add(item); continue; }
            if (!known.Canvas.IsVisibleInTree()) continue;
            var device = Device(known.Canvas);
            if (device != known.Device)
            {
                if (known.Stood >= RestFrames) known.Canvas.QueueRedraw();
                (known.Device, known.Stood) = (device, 0);
            }
            else if (known.Stood < RestFrames && ++known.Stood == RestFrames) known.Canvas.QueueRedraw();
        }
        if (Left.Count > 4096) Left.Clear();
        foreach (var item in Gone) { Items.Remove(item); Left.Add(item); }
        Gone.Clear();
    }

    private static void FindUnknown()
    {
        void Walk(Node node)
        {
            if (node is CanvasItem canvas && Unknown.Remove(canvas.GetCanvasItem())) { Items[canvas.GetCanvasItem()] = new(canvas) { Device = Device(canvas) }; Left.Remove(canvas.GetCanvasItem()); }
            if (Unknown.Count > 0) foreach (var child in node.GetChildren(true)) Walk(child);
        }
        foreach (var root in Roots) if (GodotObject.IsInstanceValid(root) && root.IsInsideTree()) Walk(root);
        if (Foreign.Count > 4096) Foreign.Clear();
        Foreign.UnionWith(Unknown);
        Unknown.Clear();
    }
}
