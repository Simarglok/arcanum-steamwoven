using Arcanum.Presentation;
using Arcanum.Presentation.Steamwoven;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// The kit's pictures of the gauges (<see cref="KitGauges"/>) and of the scroll arrows, for a window of any kind: they are the kit's while the Steamwoven look is on and the set of the window's step holds them; null otherwise, and the view
/// draws the art's own frame. (ARC-UI-6768)
/// </summary>
internal static class AreaKitGauges
{
    /// <summary>The arts a self-test draws from their own frames though the set holds their parts. Empty in the game.</summary>
    internal static readonly HashSet<int> SuppressedForSelfTest = [];

    private static SteamwovenKitSet? Set(Vector2 viewport) => AreaGameBarPanel.ColumnMenuPlan(viewport) is { } plan ? SteamwovenKitStore.SetFor(plan.Layout.Step) : null;

    internal static Texture2D? Texture(int art, Vector2 viewport)
    {
        if (SuppressedForSelfTest.Contains(art) || Set(viewport) is not { } set || KitGauges.Of(set, art) is not { } part) return null;
        // A part of a group that does not load leaves the whole group to its arts.
        foreach (var group in KitGauges.Groups)
            if (group.Contains(art) && group.Any(other => SteamwovenKitStore.Texture(set, KitGauges.Parts[other].Part) is null)) return null;
        return SteamwovenKitStore.Texture(set, part.Id);
    }

    /// <summary>The gauge whole in <paramref name="rect"/>, or with <paramref name="shown"/> the units of its width from the first to the second of <paramref name="width"/>.</summary>
    internal static AreaKitFaceLayer.Item? Item(int art, Rect2 rect, CanvasItem canvas, (float From, float To, float Width)? shown = null)
    {
        if (Texture(art, canvas.GetViewportRect().Size) is not { } texture) return null;
        if (shown is not { } part) return new(art, texture, rect);
        var unit = texture.GetWidth() / part.Width;
        return new(art, texture, rect, new Rect2(part.From * unit, 0, (part.To - part.From) * unit, texture.GetHeight()));
    }

    /// <summary>The scroll thumb of <paramref name="length"/> units at (<paramref name="x"/>, <paramref name="top"/>), <paramref name="width"/> wide: cap, middle and foot of the original's heights; none without the kit.</summary>
    internal static IReadOnlyList<AreaKitFaceLayer.Item> Thumb(CanvasItem canvas, int x, int top, int width, int length)
    {
        const int cap = AreaCharacterSheetSchemesLayout.ThumbTopHeight, foot = AreaCharacterSheetSchemesLayout.ThumbBottomHeight;
        var middle = Math.Max(0, length - cap - foot);
        if (Item(KitGauges.Thumb[0], new Rect2(x, top, width, cap), canvas) is not { } head || Item(KitGauges.Thumb[2], new Rect2(x, top + cap + middle, width, foot), canvas) is not { } tail) return [];
        return middle > 0 && Item(KitGauges.Thumb[1], new Rect2(x, top + cap, width, middle), canvas) is { } body ? [head, body, tail] : [head, tail];
    }

    /// <summary>A scroll arrow in the look of <paramref name="frame"/> (0 idle, 1 pressed, 2 hover): the idle plate, which alone has the shadow, and over it the plate of the state; none without the kit.</summary>
    internal static IReadOnlyList<AreaKitFaceLayer.Item> Arrow(int art, int frame, Rect2 place, CanvasItem canvas)
    {
        if (SuppressedForSelfTest.Contains(art) || Set(canvas.GetViewportRect().Size) is not { } set || SteamwovenKitComposer.WindowFace(set, art) is not { } face
            || SteamwovenKitStore.Texture(set, face.Idle.Id) is not { } idle) return [];
        var state = frame switch { 1 => face.Pressed, 2 => face.Hover, _ => null };
        return state is { } held && SteamwovenKitStore.Texture(set, held.Id) is { } over ? [new(art, idle, place), new(art, over, place)] : [new(art, idle, place)];
    }
}
