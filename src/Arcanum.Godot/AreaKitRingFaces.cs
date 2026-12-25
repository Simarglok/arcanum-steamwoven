using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-3347: the kit faces of the small brass-ringed buttons (<see cref="SteamwovenKitTable.RingFaces"/>) for the views that show them: the inventory, loot and barter frame, the dialog box, the new character screen and the strip's note
/// entry and quantity pane. Unlike the sheet pages' faces (<see cref="AreaKitSheets"/>) they need no kit background: a face is the kit's while the Steamwoven look is on and the set of the window's step holds the button's idle face (read
/// from the set at each draw, loaded once). Null otherwise, and the view draws the art's own frame as before.
/// </summary>
internal static class AreaKitRingFaces
{
    /// <summary>ARC-UI-5204: the arts a self-test draws from their own frames though the set holds their faces (the "now" look of a composite: the game before the kit's face was wired). Empty in the game.</summary>
    internal static readonly HashSet<int> SuppressedForSelfTest = [];

    /// <summary>The face of <paramref name="art"/> for the original's frame <paramref name="frame"/> (0 idle, 1 pressed, 2 hover; a state the set lacks is the idle face) in a window of <paramref name="viewport"/> pixels, or null.</summary>
    internal static Texture2D? Face(int art, int frame, Vector2 viewport)
    {
        if (SuppressedForSelfTest.Contains(art)) return null;
        if (!SteamwovenKitTable.RingFaces.ContainsKey(art) || AreaGameBarPanel.ColumnMenuPlan(viewport) is not { } plan || SteamwovenKitStore.SetFor(plan.Layout.Step) is not { } set
            || SteamwovenKitComposer.RoundFace(set, art) is not { } face || SteamwovenKitStore.Texture(set, face.Idle.Id) is not { } idle) return null;
        var state = frame switch { 1 => face.Pressed, 2 => face.Hover, _ => null };
        return state is { } held && SteamwovenKitStore.Texture(set, held.Id) is { } texture ? texture : idle;
    }

    /// <summary>
    /// ARC-UI-5666: the textures of the round button <paramref name="art"/> whose kit face is layers (<see cref="SteamwovenKitTable.LayeredFaces"/>: plate, symbol and the overlay of the look), bottom first, for the original's frame <paramref name="frame"/> as in
    /// <see cref="Face"/>; null when the set lacks the plate or the symbol or one does not load (the art's own frame is drawn).
    /// </summary>
    internal static IReadOnlyList<Texture2D>? Layers(int art, int frame, Vector2 viewport)
    {
        if (SuppressedForSelfTest.Contains(art) || !SteamwovenKitTable.LayeredFaces.ContainsKey(art) || AreaGameBarPanel.ColumnMenuPlan(viewport) is not { } plan || SteamwovenKitStore.SetFor(plan.Layout.Step) is not { } set) return null;
        var look = frame switch { 1 => AreaBarButtonLook.Down, 2 => AreaBarButtonLook.Hovered, _ => AreaBarButtonLook.Idle };
        var loaded = SteamwovenKitComposer.LayeredFace(set, art, look).Select(layer => SteamwovenKitStore.Texture(set, layer.Id)).ToList();
        return loaded.Count > 0 && loaded.All(texture => texture is not null) ? [.. loaded.Select(texture => texture!)] : null;
    }
}

/// <summary>
/// ARC-UI-5671: the kit's faces of the options controls (<see cref="SteamwovenKitTable.OptionPlateArts"/>, <see cref="SteamwovenKitTable.OptionArrowArts"/>): the plates' textures by art and the arrows' layers by art and original frame
/// (0 idle, 1 pressed, 2 hover). All of them or none (<see cref="All"/>), so no control mixes a new plate with an old arrow, whatever state it is in.
/// </summary>
internal sealed record AreaKitOptionFaces(IReadOnlyDictionary<int, Texture2D> Plates, IReadOnlyDictionary<(int Art, int Frame), IReadOnlyList<Texture2D>> Arrows)
{
    /// <summary>The faces for a window of <paramref name="viewport"/> pixels, or null when the Steamwoven look is off, or the set lacks a part or one does not load (the page then draws its old plates and arrows).</summary>
    internal static AreaKitOptionFaces? All(Vector2 viewport)
    {
        if (AreaGameBarPanel.ColumnMenuPlan(viewport) is not { } plan || SteamwovenKitStore.SetFor(plan.Layout.Step) is not { } set || !SteamwovenKitComposer.OptionControls(set)) return null;
        var plates = new Dictionary<int, Texture2D>();
        foreach (var art in SteamwovenKitTable.OptionPlateArts)
        {
            if (AreaKitFlatFaces.Face(art, 0, viewport) is not { } plate) return null;
            plates[art] = plate;
        }
        var arrows = new Dictionary<(int, int), IReadOnlyList<Texture2D>>();
        foreach (var art in SteamwovenKitTable.OptionArrowArts)
            for (var frame = 0; frame < 3; frame++)
            {
                if (AreaKitRingFaces.Layers(art, frame, viewport) is not { } layers) return null;
                arrows[(art, frame)] = layers;
            }
        return new(plates, arrows);
    }
}

/// <summary>
/// ARC-UI-3352: the kit's faces of the schematic window's list tabs, assemble dome and wells (<see cref="SteamwovenKitTable.SchematicButtonArts"/>, <see cref="SteamwovenKitTable.SchematicWellArts"/>): the buttons' textures by art and frame
/// (0 idle, 1 pressed; the arts have no hover frame) and the wells' by art. All of them or none (<see cref="All"/>).
/// </summary>
internal sealed record AreaKitSchematicFaces(IReadOnlyDictionary<(int Art, int Frame), Texture2D> Buttons, IReadOnlyDictionary<int, Texture2D> Wells)
{
    /// <summary>The faces for a window of <paramref name="viewport"/> pixels, or null when the Steamwoven look is off, or the set lacks a part or one does not load.</summary>
    internal static AreaKitSchematicFaces? All(Vector2 viewport)
    {
        if (AreaGameBarPanel.ColumnMenuPlan(viewport) is not { } plan || SteamwovenKitStore.SetFor(plan.Layout.Step) is not { } set || !SteamwovenKitComposer.SchematicControls(set)) return null;
        var buttons = new Dictionary<(int, int), Texture2D>();
        foreach (var art in SteamwovenKitTable.SchematicButtonArts)
        {
            // A pressed face that does not load would be the idle one: the group is then not whole.
            if (AreaKitRingFaces.Face(art, 0, viewport) is not { } idle || AreaKitRingFaces.Face(art, 1, viewport) is not { } pressed || ReferenceEquals(idle, pressed)) return null;
            (buttons[(art, 0)], buttons[(art, 1)]) = (idle, pressed);
        }
        var wells = new Dictionary<int, Texture2D>();
        foreach (var art in SteamwovenKitTable.SchematicWellArts)
        {
            if (AreaKitFlatFaces.Face(art, 0, viewport) is not { } well) return null;
            wells[art] = well;
        }
        return new(buttons, wells);
    }
}

/// <summary>
/// ARC-UI-3347: a button that is a <see cref="TextureRect"/> of its own (the strip's panes) with its kit face over it: the face goes to the view's round-part layer and the rect keeps its texture (the hit area is its size) but draws nothing.
/// </summary>
internal static class AreaKitRingButtonRect
{
    /// <summary>Gives <paramref name="rect"/>, which shows frame <paramref name="frame"/> of <paramref name="art"/>, the kit face when there is one (an item added to <paramref name="items"/>), else its own drawing back.</summary>
    internal static void Apply(TextureRect rect, int art, int frame, List<AreaKitRoundPartsLayer.Item> items)
    {
        var face = rect.Visible && rect.IsInsideTree() ? AreaKitRingFaces.Face(art, frame, rect.GetViewportRect().Size) : null;
        var item = face is null ? null : AreaKitRoundPartsLayer.KitItem(art, face, (rect.Position.X, rect.Position.Y), 1f);
        rect.SelfModulate = item is null ? Colors.White : new Color(1, 1, 1, 0);
        if (item is { } shown) items.Add(shown);
    }
}
