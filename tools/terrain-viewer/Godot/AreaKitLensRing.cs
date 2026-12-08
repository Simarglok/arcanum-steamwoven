using Arcanum.TerrainViewer.Core;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-3296: the kit's lens ring parts of the open window. The bar panel publishes the ones the set holds exactly while it draws that window's kit background; a window's <see cref="AreaKitLensRingView"/> then draws the ring once over the
/// game view and the window draws no lens art. With nothing published (no kit background, a set without the part, the HD option off) the window draws the old lens art's ring.
/// </summary>
internal static class AreaKitLensRing
{
    private static readonly Dictionary<string, Texture2D> Held = [];

    internal static bool Same(IReadOnlyDictionary<string, Texture2D>? rings) =>
        Held.Count == (rings?.Count ?? 0) && (rings is null || rings.All(pair => Held.TryGetValue(pair.Key, out var held) && ReferenceEquals(held, pair.Value)));

    internal static void Publish(IReadOnlyDictionary<string, Texture2D>? rings)
    {
        Held.Clear();
        if (rings is not null) foreach (var pair in rings) Held[pair.Key] = pair.Value;
    }

    /// <summary>The published ring for the lens art <paramref name="art"/>, or null.</summary>
    internal static Texture2D? Of(int art) => Held.GetValueOrDefault(AreaKitLens.RingPartOf(art));

    /// <summary>The ring views in the tree, for the self-test.</summary>
    internal static readonly HashSet<AreaKitLensRingView> ViewsForSelfTest = [];

    private static IEnumerable<AreaKitLensRingView> OnScreen => ViewsForSelfTest.Where(view => view.GetParent() is CanvasItem window && window.IsVisibleInTree());

    /// <summary>The parts the windows on screen show as their lens ring now, for the self-test: a kit window with a lens has exactly one.</summary>
    internal static IReadOnlyList<string> ShownForSelfTest => [.. OnScreen.Where(view => view.Part is not null).Select(view => view.Part!)];

    /// <summary>The windows on screen whose last draw used the old lens art's ring, for the self-test.</summary>
    internal static int ArtRingsForSelfTest => OnScreen.Count(view => view.DrewArt);
}

/// <summary>
/// ARC-UI-3296: one window's lens ring, a child of the window's view (over the view's own draws, under its later child layers). The ring is drawn on whole device pixels, nearest where the baked pixels are the device pixels, else linear.
/// </summary>
internal sealed partial class AreaKitLensRingView : Control
{
    private Texture2D? _texture;
    private Rect2 _rect;

    public AreaKitLensRingView() { Name = "KitLensRing"; MouseFilter = MouseFilterEnum.Ignore; Visible = false; }

    /// <summary>The ring part shown, or null.</summary>
    internal string? Part { get; private set; }

    /// <summary>The window's last draw drew the old lens art's ring instead (<see cref="UseArt"/>).</summary>
    internal bool DrewArt { get; private set; }

    /// <summary>The window draws the lens art this time.</summary>
    internal void UseArt() => DrewArt = true;

    /// <summary>
    /// Shows the ring of the lens art <paramref name="art"/> over the lens whose square has its corner at (<paramref name="x"/>, <paramref name="y"/>) window units, <paramref name="scale"/> being the view's units of one window unit;
    /// false (and nothing shows) when no ring is published, so the caller draws the art. <paramref name="texture"/> replaces the published ring (the creation editor, whose kit body is not the bar panel's).
    /// </summary>
    internal bool Show(int art, float x, float y, float scale = 1f, Texture2D? texture = null)
    {
        texture ??= AreaKitLensRing.Of(art);
        if (texture is null) { Clear(); return false; }
        DrewArt = false;
        var (left, top, side) = AreaKitLens.RingRect(x, y);
        var rect = new Rect2((float)left * scale, (float)top * scale, (float)side * scale, (float)side * scale);
        Part = AreaKitLens.RingPartOf(art);
        (_texture, _rect) = (texture, rect);
        Visible = true;
        QueueRedraw();
        return true;
    }

    /// <summary>No ring: the view is hidden.</summary>
    internal void Clear()
    {
        DrewArt = false;
        if (Part is null) return;
        (Part, _texture, Visible) = (null, null, false);
    }

    public override void _EnterTree() => AreaKitLensRing.ViewsForSelfTest.Add(this);

    public override void _ExitTree() => AreaKitLensRing.ViewsForSelfTest.Remove(this);

    public override void _Draw()
    {
        if (_texture is null) return;
        var screen = GetScreenTransform();
        var from = (screen * _rect.Position).Round();
        var size = (_rect.Size.X * screen.Scale.X);
        var exact = Math.Abs(size - _texture.GetWidth()) <= 0.75f;
        var side = exact ? _texture.GetWidth() : MathF.Round(size);
        TextureFilter = exact ? TextureFilterEnum.Nearest : TextureFilterEnum.Linear;
        var inverse = screen.AffineInverse();
        var origin = inverse * from;
        DrawTextureRect(_texture, new Rect2(origin, inverse * (from + new Vector2(side, side)) - origin), false);
    }
}
