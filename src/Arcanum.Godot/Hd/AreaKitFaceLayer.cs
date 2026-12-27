using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-3341: the flat small controls a window draws whole from the kit (<see cref="SteamwovenKitTable.WindowFaces"/>: the sheet's schematics tab, the schematic window's page arrows): a child layer of the view, sampled linearly and with no
/// material of its own, because the faces are straight-alpha masters of about 3.6 texels to the unit while the views draw their arts premultiplied and nearest. A view collects what it would have drawn with the art's own frame in its <c>_Draw</c>
/// and gives the list to <see cref="Show"/> at its end; each face is stretched to the art's rectangle, so the control's place and pointer area are the original's.
/// </summary>
internal sealed partial class AreaKitFaceLayer : Control
{
    /// <summary>One face to draw: the art it stands for, its texture and its rectangle in the view's units; <paramref name="Part"/> is the part of the texture shown there in its own pixels (ARC-UI-5253: an icon a hotkey slot clips; null the whole).</summary>
    internal readonly record struct Item(int Art, Texture2D Texture, Rect2 Rect, Rect2? Part = null);

    /// <summary>The published kit face (<see cref="AreaKitSheets.Face"/>) of <paramref name="art"/> in the look of <paramref name="frame"/>, in the rectangle its own picture <paramref name="own"/> takes at <paramref name="place"/>; null: the art's own frame is drawn. (ARC-UI-5960)</summary>
    internal static Item? Of(int art, int frame, Texture2D? own, (int X, int Y) place) =>
        own is not null && AreaKitSheets.Face(art, frame) is { } face ? new Item(art, face, new Rect2(place.X, place.Y, own.GetSize())) : null;

    internal Item[] _items = [];

    internal AreaKitFaceLayer() : this(TextureFilterEnum.Linear) { }

    /// <summary>ARC-UI-3352: a layer of another filter: nearest for faces whose cells must keep their colours (<see cref="SteamwovenKitTable.IsPointSampled"/>).</summary>
    internal AreaKitFaceLayer(TextureFilterEnum filter)
    {
        Name = "KitFaces";
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = filter;
    }

    /// <summary>Shows exactly <paramref name="items"/> (none: the layer draws nothing).</summary>
    internal void Show(IReadOnlyList<Item> items)
    {
        if (_items.SequenceEqual(items)) return;
        _items = [.. items];
        Watch();
        QueueRedraw();
    }

    // The interface arts among the pictures: such a texture changes when a worker has made its copy for the window's scale, and only a control that hears it draws again.
    private readonly HashSet<HdInterfaceTexture> _watched = [];

    private void Watch()
    {
        var shown = _items.Select(item => item.Texture).OfType<HdInterfaceTexture>().ToHashSet();
        foreach (var gone in _watched.Where(texture => !shown.Contains(texture)).ToArray()) { gone.Changed -= QueueRedraw; _watched.Remove(gone); }
        foreach (var texture in shown) if (_watched.Add(texture)) texture.Changed += QueueRedraw;
    }

    public override void _EnterTree() => Watch();

    public override void _ExitTree()
    {
        foreach (var texture in _watched) texture.Changed -= QueueRedraw;
        _watched.Clear();
    }

    public override void _Draw()
    {
        foreach (var item in _items)
        {
            if (item.Part is { } part) DrawTextureRectRegion(item.Texture, item.Rect, part);
            else DrawTextureRect(item.Texture, item.Rect, false);
            if (AreaSourceProbe.On) AreaSourceProbe.Texture(this, item.Rect, item.Texture);
        }
    }
}

/// <summary>
/// ARC-UI-5216: the text of a window that stands over its kit faces. The original draws a page arrow before the page's text, so a letter that reaches into the arrow's rectangle stays over it; the faces of an <see cref="AreaKitFaceLayer"/> are a child
/// layer, drawn after everything the view draws itself, so the view moves its text into this layer, added after the face layer. Nearest and premultiplied as the view is; the view's <c>_Draw</c> gives it the drawing and asks it to redraw.
/// </summary>
internal sealed partial class AreaTextOverlay : Control
{
    private Action<CanvasItem>? _draw;

    internal AreaTextOverlay()
    {
        Name = "TextOverlay";
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.Nearest;
        AreaArtTextDraw.Prepare(this);
    }

    /// <summary>The drawing of the text on this layer (null: nothing); the layer redraws.</summary>
    internal void Show(Action<CanvasItem>? draw)
    {
        _draw = draw;
        QueueRedraw();
    }

    public override void _Draw() => _draw?.Invoke(this);
}
