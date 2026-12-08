using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-4215: what the interface's draw paths drew, noted per canvas item while the source overlay is on. Every caller checks <see cref="On"/> first, so with the overlay off a draw costs that one flag test.
/// The rectangles are in the canvas item's own coordinates; <see cref="AreaSourceOverlayLayer"/> clears the notes, asks every item to draw again and reads them back. Art-font text draws from its own textures
/// and is not noted: the overlay marks elements, not glyphs.
/// </summary>
internal static class AreaSourceProbe
{
    /// <summary>True while the overlay is on.</summary>
    internal static bool On;

    internal readonly record struct Note(UiElementSource Source, string Label, Rect2 Rect);

    private static readonly Dictionary<Rid, List<Note>> Notes = [];
    private static readonly Dictionary<Rid, (string Name, bool Present, string? Reason)> Screens = [];

    internal static void Clear() { Notes.Clear(); Screens.Clear(); Sockets.Clear(); }

    // ARC-DEV-4216: how far, in original units, the socket a part drawn by this canvas item stands in lies from the art's own circle (AreaKitRoundParts.SocketShift); the centring capture reads it.
    private static readonly Dictionary<Rid, Vector2> Sockets = [];

    internal static void Socket(CanvasItem canvas, Vector2 shift) => Sockets[canvas.GetCanvasItem()] = shift;

    internal static Vector2 SocketOf(Rid canvasItem) => Sockets.GetValueOrDefault(canvasItem);

    internal static IReadOnlyList<Note>? Of(Rid canvasItem) => Notes.GetValueOrDefault(canvasItem);

    internal static (string Name, bool Present, string? Reason)? ScreenOf(Rid canvasItem) => Screens.TryGetValue(canvasItem, out var screen) ? screen : null;

    private static void Add(Rid canvasItem, string? kitPart, string? standIn, bool packDraws, string label, Rect2 rect)
    {
        if (!Notes.TryGetValue(canvasItem, out var list)) Notes[canvasItem] = list = [];
        list.Add(new(UiSourceReport.Source(kitPart, standIn, packDraws), label, rect.Abs()));
    }

    /// <summary>An original art's frame drawn through <see cref="HdInterfaceTexture"/>: the HD pack's redraw or the Legacy pixels.</summary>
    internal static void Art(Rid canvasItem, Rect2 rect, AreaInterfaceFrame frame, bool packDraws, Color modulate)
    {
        if (modulate.A > 0) Add(canvasItem, null, null, packDraws, UiSourceArtNames.Of(frame), rect);
    }

    /// <summary>A part of the kit drawn by its id.</summary>
    internal static void Kit(CanvasItem canvas, Rect2 rect, string part) => Add(canvas.GetCanvasItem(), part, null, false, part, rect);

    /// <summary>A texture a view drew: noted when the kit store loaded it, or when it is a frame with no HD question (an item's picture); an <see cref="HdInterfaceTexture"/> notes itself.</summary>
    internal static void Texture(CanvasItem canvas, Rect2 rect, Texture2D texture)
    {
        if (SteamwovenKitStore.PartOf(texture) is { } part) Kit(canvas, rect, part);
        else if (InterfaceHd.PlainArtOf(texture) is { } name) Add(canvas.GetCanvasItem(), null, null, false, name, rect);
    }

    /// <summary>A picture of the HD pack a view draws by itself (the 16:9 menu plate).</summary>
    internal static void Pack(CanvasItem canvas, Rect2 rect, string name) => Add(canvas.GetCanvasItem(), null, null, true, name, rect);

    /// <summary>A plain stand-in drawn where the kit's part is missing.</summary>
    internal static void StandIn(CanvasItem canvas, Rect2 rect, string name) => Add(canvas.GetCanvasItem(), null, name, false, name, rect);

    /// <summary>A full screen (a two-strip screen, a menu's plate) says whether the kit is its background.</summary>
    internal static void Screen(CanvasItem canvas, string name, bool present, string? reason) => Screens[canvas.GetCanvasItem()] = (name, present, reason);
}
