using System.Diagnostics;
using Arcanum.Data.Hd;
using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// The pictures of items (inventory cells, dolls, the held item, loot, barter, theft, quick slots, schematic slots, the quantity pane) as HD textures. The HD pack's picture is decoded and
/// area-resampled to the scale it is drawn at on a worker, never on the main thread; until it is there, and when the pack has none, the original's pixels draw in the same place and size.
/// <list type="bullet">
/// <item><b>Ahead of the window.</b> The game reads an item's picture to know its cells, before any window shows it (at a load, when an item is taken, when a container or a shop opens). The
/// HD picture is asked for at that moment (<see cref="Open"/>), so a window finds it ready.</item>
/// <item><b>Bounded.</b> The copies kept are at most <see cref="BudgetBytes"/>; past it the least recently used go, but never one a visible control draws.</item>
/// </list>
/// Main thread only. (ARC-UI-6180)
/// </summary>
internal static class ItemPictures
{
    /// <summary>The most bytes of resampled pictures kept, in memory and as textures together: about 230 pictures at 3840 x 2160, 900 at 1920 x 1080.</summary>
    internal const long BudgetBytes = 96L << 20;

    // One picture of the game: the frame all its textures are made of (two readers of the game's files give two equal frames), and when it was last wanted.
    private sealed class Held(AreaInterfaceFrame frame)
    {
        public readonly WeakReference<AreaInterfaceFrame> Frame = new(frame);
        public readonly List<WeakReference<Use>> Uses = [];
        public long Wanted;
    }

    // One texture and where it was drawn last.
    private sealed class Use
    {
        public readonly HdInterfaceTexture Texture;
        public readonly Place Drawn = new();
        public readonly Held Of;
        public long WaitingSince;

        public Use(HdInterfaceTexture texture, Held of)
        {
            (Texture, Of) = (texture, of);
            var place = Drawn;
            texture.ScaleSource = place.Scale;
            texture.DeviceSource = place.Device;
            // Godot keeps a connected handler alive with the texture, so it must not reach the texture (or this object): the two would never be collected.
            texture.Changed += place.Redraw;
        }
    }

    // The control that drew a texture last, how large, and in which frame.
    private sealed class Place
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<CanvasItem, System.Runtime.CompilerServices.StrongBox<ulong>> LastDraw = new();
        private CanvasItem? _canvas;
        private float _ratio = 1;
        private ulong _frame;

        private CanvasItem? Canvas => _canvas is not null && GodotObject.IsInstanceValid(_canvas) ? _canvas : null;

        // A control draws all its pictures anew at each draw, so one it left out of its last draw is off the screen.
        public bool Visible => Canvas is { } canvas && canvas.IsInsideTree() && canvas.IsVisibleInTree() && LastDraw.TryGetValue(canvas, out var last) && last.Value == _frame;

        public void By(CanvasItem canvas, float ratio)
        {
            (_canvas, _ratio, _frame) = (canvas, ratio, Engine.GetProcessFrames());
            LastDraw.GetOrCreateValue(canvas).Value = _frame;
        }

        public Transform2D? Device() => Canvas is { } canvas && canvas.IsInsideTree() ? canvas.GetViewport().GetStretchTransform() * canvas.GetGlobalTransformWithCanvas() : null;

        public void Redraw() => Canvas?.QueueRedraw();

        public float Scale() => Canvas is { } canvas && canvas.IsInsideTree() ? _ratio * canvas.GetGlobalTransformWithCanvas().Scale.X * canvas.GetViewport().GetStretchTransform().Scale.X : 0;
    }

    private static readonly Dictionary<HdSpriteQuery, Held> Known = [];
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<HdInterfaceTexture, Use> Uses = new();
    private static long _clock, _budget = BudgetBytes;
    private static bool _listening;

    /// <summary>How often an original picture was on screen until its HD one came, and the longest time, since the start (a smoke reads and resets them).</summary>
    internal static (int Count, double LongestMilliseconds) Swaps { get; set; }

    /// <summary>How many draws showed the original while the HD picture was being made, since the start (a smoke compares two readings).</summary>
    internal static long OriginalDraws { get; private set; }

    /// <summary>Bytes of the copies kept now, in memory and as textures.</summary>
    internal static long Bytes => Known.Values.Sum(BytesOf);

    /// <summary>Changes when a picture made for the cursor may be out of date: a copy was made, or HD was switched.</summary>
    internal static int Version { get; private set; }

    /// <summary>Opens the item pictures of a game; each picture read from it is asked for in HD at once.</summary>
    public static AreaItemIcons? Open(string modulePath, out string detail)
    {
        var icons = AreaItemIcons.Open(modulePath, out detail);
        if (icons is not null) icons.PictureRead = Want;
        return icons;
    }

    /// <summary>The texture of an item's picture; <paramref name="premultipliedAlpha"/> for a canvas with the art font's material.</summary>
    public static Texture2D Texture(AreaInterfaceFrame frame, bool premultipliedAlpha = false)
    {
        if (frame.Hd is null) return InterfaceHd.Texture(frame, premultipliedAlpha);
        var held = HeldOf(frame);
        if (!held.Frame.TryGetTarget(out var shared)) held.Frame.SetTarget(shared = frame);
        var texture = (HdInterfaceTexture)InterfaceHd.Texture(shared, premultipliedAlpha);
        texture.AreaFirst = texture.ItemPicture = true;
        var use = new Use(texture, held);
        Uses.Add(texture, use);
        held.Uses.RemoveAll(reference => !reference.TryGetTarget(out _));
        held.Uses.Add(new(use));
        return texture;
    }

    /// <summary>Said by a control that is about to draw <paramref name="texture"/> with <paramref name="ratio"/> of its own units per original pixel: the picture is made for that size, and the control
    /// draws again when it comes. Nothing for another texture.</summary>
    public static void DrawnBy(CanvasItem canvas, Texture2D? texture, float ratio = 1)
    {
        if (texture is not HdInterfaceTexture hd || !Uses.TryGetValue(hd, out var use) || !canvas.IsInsideTree()) return;
        use.Drawn.By(canvas, ratio);
        use.Of.Wanted = ++_clock;
        var shown = hd.IsHd;
        if (!shown && hd.CopyPending) OriginalDraws++;
        if (!shown) use.WaitingSince = !hd.CopyPending ? 0 : use.WaitingSince == 0 ? Stopwatch.GetTimestamp() : use.WaitingSince;
        else if (use.WaitingSince != 0)
        {
            Swaps = (Swaps.Count + 1, Math.Max(Swaps.LongestMilliseconds, Stopwatch.GetElapsedTime(use.WaitingSince).TotalMilliseconds));
            use.WaitingSince = 0;
        }
    }

    /// <summary>The picture at the original's size, for the system's cursor: the HD one made smaller when it is there, else the original's pixels.</summary>
    public static Image? CursorImage(Texture2D texture)
    {
        if (texture is not HdInterfaceTexture { ItemPicture: true, FrameForBoard: { } frame } || !InterfaceHd.Enabled || InterfaceHd.Pack is not { } pack
            || InterfaceHd.ReadyCopy(frame, pack) is not { Pixels: { } pixels } copy || copy.Width < frame.Width || copy.Height < frame.Height) return InterfaceHd.LegacyImage(texture);
        return Image.CreateFromData(frame.Width, frame.Height, false, Image.Format.Rgba8, InterfaceResample.ResampleStraight(pixels, copy.Width, copy.Height, frame.Width, frame.Height));
    }

    private static Held HeldOf(AreaInterfaceFrame frame)
    {
        if (!_listening)
        {
            _listening = true;
            InterfaceHd.Changed += WantAll;
            InterfaceHd.CopyMade += Trim;
            InterfaceHd.Changed += () => Version++;
            InterfaceHd.CopyMade += _ => Version++;
            if (Engine.GetMainLoop() is SceneTree tree) tree.Root.SizeChanged += WantAll;
        }
        if (!Known.TryGetValue(frame.Hd!, out var held)) Known[frame.Hd!] = held = new(frame) { Wanted = ++_clock };
        return held;
    }

    // Asks for the HD copy of a picture the game has just read.
    private static void Want(AreaInterfaceFrame frame)
    {
        if (frame.Hd is null) return;
        var held = HeldOf(frame);
        held.Wanted = ++_clock;
        if (!held.Frame.TryGetTarget(out var shared)) held.Frame.SetTarget(shared = frame);
        if (InterfaceHd.Enabled && InterfaceHd.Pack is { } pack && WindowScale(pack) is { } scale) InterfaceHd.DirectFor(shared, shared.Hd!, pack, scale, itemPicture: true);
    }

    // HD was switched on, the pack changed or the window got another size: the pictures known, the last wanted first, as many as fit.
    private static void WantAll()
    {
        if (!InterfaceHd.Enabled || InterfaceHd.Pack is not { } pack || WindowScale(pack) is not { } scale) return;
        long bytes = 0;
        foreach (var held in Known.Values.OrderByDescending(held => held.Wanted))
        {
            if (!held.Frame.TryGetTarget(out var frame)) continue;
            var (width, height) = InterfaceResample.PixelSize(frame.Width, frame.Height, scale);
            if ((bytes += 8L * width * height) > _budget) break;
            InterfaceHd.DirectFor(frame, frame.Hd!, pack, scale, itemPicture: true);
        }
    }

    /// <summary>Once a new size of the window is at rest: lets go the copies made for the sizes before it, those of hidden controls too; one that nothing at the new size replaces stays. A self-test names the window's scale. (ARC-UI-6513)</summary>
    internal static void DropEarlierSizes(double? windowScale = null)
    {
        if (!InterfaceHd.Enabled || InterfaceHd.Pack is not { } pack || (windowScale ?? WindowScale(pack)) is not { } window) return;
        foreach (var held in Known.Values)
        {
            if (!held.Frame.TryGetTarget(out var frame)) continue;
            var scales = new HashSet<double> { window };
            var hidden = new List<HdInterfaceTexture>();
            foreach (var reference in held.Uses)
            {
                if (!reference.TryGetTarget(out var use)) continue;
                if (!use.Drawn.Visible) hidden.Add(use.Texture);
                else if (InterfaceHd.DirectScaleFirst(use.Drawn.Scale(), pack.Scale) is { } scale) scales.Add(scale);
            }
            if (!InterfaceHd.KeepCopies(frame, scales)) continue;
            foreach (var texture in hidden) if (texture.AreaScale is { } made && !scales.Contains(made)) texture.DropCopy();
        }
    }

    // The scale the windows and bars draw an original pixel at now (SteamwovenWindowZone); the plain fit of 800 x 600 where that layout does not apply.
    private static double? WindowScale(HdPack pack)
    {
        if (Engine.GetMainLoop() is not SceneTree { Root: { } root }) return null;
        var size = root.GetVisibleRect().Size;
        var unit = AreaGameBarPanel.SteamwovenOn && SteamwovenWindowZone.Body((int)size.X, (int)size.Y, AreaInventoryArtLayout.Width, AreaInventoryArtLayout.Height) is { } place
            ? (float)place.Scale : Math.Min(size.X / 800, size.Y / 600);
        var device = unit * root.GetStretchTransform().Scale.X;
        return device < 0.5f ? null : InterfaceHd.DirectScaleFirst(device, pack.Scale); // a window folded away or not laid out yet shows no picture
    }

    private static long BytesOf(Held held)
    {
        var bytes = held.Frame.TryGetTarget(out var frame) ? InterfaceHd.CopyBytes(frame) : 0;
        foreach (var reference in held.Uses)
            if (reference.TryGetTarget(out var use)) { var size = use.Texture.AreaPixelSize; bytes += 4L * size.X * size.Y; }
        return bytes;
    }

    private static void Trim(AreaInterfaceFrame made)
    {
        if (made.Hd is null || !Known.ContainsKey(made.Hd)) return;
        var bytes = Bytes;
        if (bytes <= _budget) return;
        foreach (var held in Known.Values.OrderBy(held => held.Wanted).ToArray())
        {
            if (bytes <= _budget) break;
            var uses = held.Uses.Select(reference => reference.TryGetTarget(out var use) ? use : null).OfType<Use>().ToArray();
            if (held.Frame.TryGetTarget(out var frame) && ReferenceEquals(frame, made) || uses.Any(use => use.Drawn.Visible)) continue;
            bytes -= BytesOf(held);
            if (frame is not null) InterfaceHd.ForgetDirect(frame);
            foreach (var use in uses) use.Texture.DropCopy();
        }
        // The pictures of a game that is gone.
        foreach (var gone in Known.Where(pair => !pair.Value.Frame.TryGetTarget(out _)).Select(pair => pair.Key).ToArray()) Known.Remove(gone);
    }

    /// <summary>A self-test's smaller bound; null restores <see cref="BudgetBytes"/>.</summary>
    internal static void BudgetForSelfTest(long? bytes) => _budget = bytes ?? BudgetBytes;
}
