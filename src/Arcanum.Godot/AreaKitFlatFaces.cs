using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-5230: the kit faces of the flat pictures that need no kit window (<see cref="SteamwovenKitTable.FlatFaces"/>: the Fate toggles of the Fate and Sleep windows, art 293, the End Turn button of the combat lamp panel, art 297, and since ARC-UI-5253 the hexed items' icons 791 to 797 (ARC-UI-5389: and 440) and the inventory window's stat buttons 676 and 677; since ARC-UI-5368 the parchment boxes Use, Drop and Gamble of the inventory, loot and barter windows). The reading window's book arrows 495 and 496 are in the table too.
/// Like <see cref="AreaKitRingFaces"/> they need no kit background: a face is the kit's while the Steamwoven look is on and the set of the window's step holds the button's idle face at the table's size (read from the set at each draw, loaded
/// once). Null otherwise, and the view draws the art's own frame as before. The face goes through an <see cref="AreaKitFaceLayer"/> (linear, straight alpha) stretched over the art's rectangle, so the button's place and its pointer area are the original's.
/// </summary>
internal static class AreaKitFlatFaces
{
    /// <summary>ARC-UI-5253 (as <see cref="AreaKitRingFaces.SuppressedForSelfTest"/>): the arts a self-test draws from their own frames though the set holds their faces (the "now" look of a composite). Empty in the game.</summary>
    internal static readonly HashSet<int> SuppressedForSelfTest = [];

    /// <summary>
    /// The face of <paramref name="art"/> for the original's frame <paramref name="frame"/> (0 idle, 1 pressed, 2 hover; a state the set lacks is the idle face) in a window of <paramref name="viewport"/> pixels, or null. The set is the one of the strips' step
    /// (the kit holds one step in memory, SWI-RUN-5), as for <see cref="AreaKitRingFaces"/>, whatever the whole scale the view draws at.
    /// </summary>
    internal static Texture2D? Face(int art, int frame, Vector2 viewport)
    {
        if (SuppressedForSelfTest.Contains(art) || !SteamwovenKitTable.FlatFaces.ContainsKey(art) || AreaGameBarPanel.ColumnMenuPlan(viewport) is not { } plan || SteamwovenKitStore.SetFor(plan.Layout.Step) is not { } set
            || SteamwovenKitComposer.FlatFace(set, art) is not { } face || SteamwovenKitStore.Texture(set, face.Idle.Id) is not { } idle) return null;
        var state = frame switch { 1 => face.Pressed, 2 => face.Hover, _ => null };
        return state is { } held && SteamwovenKitStore.Texture(set, held.Id) is { } texture ? texture
            : state is not null && SteamwovenKitTable.FlatFaces[art].EveryState ? null : idle; // ARC-UI-5253: a state that did not load is the art's own frame
    }

    /// <summary>The item to draw for a button showing frame <paramref name="frame"/> of <paramref name="art"/> in <paramref name="rect"/> (the art's rectangle in <paramref name="canvas"/>'s own units), or null when the art's own frame stays.</summary>
    internal static AreaKitFaceLayer.Item? Item(int art, int frame, Rect2 rect, CanvasItem canvas) =>
        Face(art, frame, canvas.GetViewportRect().Size) is { } face ? new AreaKitFaceLayer.Item(art, face, rect) : null;

    /// <summary>ARC-UI-5240: the kit's lens of the hot key bar's lamp for <paramref name="art"/> (182 unlit, 183 lit) in a window of <paramref name="viewport"/> pixels, or null when the art's own frame stays: also when either lens did not load, so
    /// the lamp never moves between the socket and the original's place as it lights.</summary>
    internal static Texture2D? Lamp(int art, Vector2 viewport)
    {
        if (AreaGameBarPanel.ColumnMenuPlan(viewport) is not { } plan || SteamwovenKitStore.SetFor(plan.Layout.Step) is not { } set) return null;
        Texture2D? shown = null;
        foreach (var lamp in SteamwovenKitTable.LampFaces.Keys)
        {
            if (SteamwovenKitComposer.LampFace(set, lamp) is not { } face || SteamwovenKitStore.Texture(set, face.Id) is not { } texture) return null;
            if (lamp == art) shown = texture;
        }
        return shown;
    }
}
