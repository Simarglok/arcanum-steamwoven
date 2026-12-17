using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-3098: the kit's fixtures, the required details the old window arts painted into themselves (pits, fields, count signs, dials, discs, the ruler, gears, cell wells; <c>SteamwovenKitTable.FixtureUnits</c>). The bar panel
/// publishes the fixtures of the open window that the set holds at the table's size, exactly while it draws that window's kit background; the windows draw a fixture at its place in their own units where it is here, and their plain
/// stand-in (<see cref="AreaKitStandIns"/>) where it is not. Nothing is published without a complete kit background, with the HD option off or after the window closes.
/// </summary>
internal static class AreaKitFixtures
{
    private static readonly Dictionary<string, Texture2D> Held = [], HeldPremultiplied = [];
    // ARC-UI-3182: the fixtures the menu screens publish (the creation editor's sheet, the opening shop's barter frame; the bar panel is hidden there). A separate holder, so the bar panel's publish (which clears its own on every window change) never
    // clobbers it and nothing is written into the bar panel's.
    private static readonly Dictionary<string, Texture2D> HeldMenu = [];

    /// <summary>The ids drawn from the kit now, for the self-test.</summary>
    internal static IReadOnlyCollection<string> ShownForSelfTest => [.. Held.Keys.Union(HeldMenu.Keys).Order()];

    /// <summary>ARC-UI-3182: the ids the bar panel publishes now (none while a menu screen is up), for the self-test.</summary>
    internal static IReadOnlyCollection<string> BarShownForSelfTest => [.. Held.Keys.Order()];

    /// <summary>ARC-UI-3182: the ids the menu screen publishes now, for the self-test.</summary>
    internal static IReadOnlyCollection<string> MenuShownForSelfTest => [.. HeldMenu.Keys.Order()];

    private static bool TryGet(string id, out Texture2D texture) => Held.TryGetValue(id, out texture!) || HeldMenu.TryGetValue(id, out texture!);

    /// <summary>ARC-UI-3182: publishes the fixtures of the window a menu screen holds (the editor's character sheet, the shop's barter frame) while its kit body shows; null clears them. The bar panel's <see cref="Publish"/> does not touch these.</summary>
    internal static void PublishMenu(IReadOnlyDictionary<string, Texture2D>? fixtures)
    {
        if (HeldMenu.Count == (fixtures?.Count ?? 0) && (fixtures is null || fixtures.All(pair => HeldMenu.TryGetValue(pair.Key, out var held) && ReferenceEquals(held, pair.Value)))) return;
        HeldMenu.Clear();
        HeldPremultiplied.Clear();
        if (fixtures is not null) foreach (var pair in fixtures) HeldMenu[pair.Key] = pair.Value;
    }

    /// <summary>The ids drawn from the kit, and the ids a stand-in took the place of, since <see cref="ResetForSelfTest"/>.</summary>
    internal static IReadOnlyCollection<string> DrawnForSelfTest => [.. Drawn.Order()];

    private static readonly HashSet<string> Drawn = [];

    private static readonly Dictionary<string, Rect2> DrawnAt = [];

    /// <summary>Where <see cref="Draw"/> last laid the fixture <paramref name="id"/> since <see cref="ResetForSelfTest"/>, in units; null when it did not.</summary>
    internal static Rect2? PlaceForSelfTest(string id) => DrawnAt.TryGetValue(id, out var place) ? place : null;

    // Distinct places only, so it stays small in play.
    private static readonly Dictionary<string, HashSet<Rect2>> DrawnPlaces = [];

    /// <summary>ARC-UI-4716: every place <see cref="Draw"/> laid the fixture <paramref name="id"/> since <see cref="ResetForSelfTest"/>, for a part drawn more than once.</summary>
    internal static IReadOnlyCollection<Rect2> PlacesForSelfTest(string id) => DrawnPlaces.TryGetValue(id, out var places) ? places : [];

    private static void Keep(string id, Rect2 place)
    {
        Drawn.Add(id);
        DrawnAt[id] = place;
        if (!DrawnPlaces.TryGetValue(id, out var places)) DrawnPlaces[id] = places = [];
        places.Add(place);
    }

    internal static void ResetForSelfTest()
    {
        Drawn.Clear();
        DrawnAt.Clear();
        DrawnPlaces.Clear();
    }

    internal static bool Has(string id) => Held.ContainsKey(id) || HeldMenu.ContainsKey(id);

    /// <summary>ARC-UI-4230: a layer of the window (not drawn by <see cref="Draw"/>) laid the part <paramref name="id"/>; the self-test counts it as drawn.</summary>
    internal static void MarkDrawn(string id) => Drawn.Add(id);

    internal static bool Same(IReadOnlyDictionary<string, Texture2D>? fixtures) =>
        Held.Count == (fixtures?.Count ?? 0) && (fixtures is null || fixtures.All(pair => Held.TryGetValue(pair.Key, out var held) && ReferenceEquals(held, pair.Value)));

    private static Func<int, (Texture2D Texture, string Part)?>? _records;

    /// <summary>ARC-UI-4230: the constructor layer of the schematic record with art <paramref name="art"/> (the record's ink, an opaque multiply master) while the schematic window's kit background shows and the set holds that record's part at the
    /// record's size; null: the record is drawn from its original art. One record's texture is resident at a time (<see cref="SteamwovenKitStore.Record"/>).</summary>
    internal static (Texture2D Texture, string Part)? Record(int art) => _records?.Invoke(art);

    /// <summary>ARC-UI-4230: the kit holds both layers of the sheet, the paper and the ruling; without one of them the window draws its old stand-in sheet (a ruled field) and every record from its original art.</summary>
    internal static bool HasSheetLayers => Has(SteamwovenKitTable.SchematicPaper) && Has(SteamwovenKitTable.SchematicGrid);

    /// <summary>ARC-UI-4230: the held part <paramref name="id"/> with its id, or null.</summary>
    internal static (Texture2D Texture, string Part)? Layer(string id) => TryGet(id, out var texture) ? (texture, id) : null;

    internal static void Publish(IReadOnlyDictionary<string, Texture2D>? fixtures, Func<int, (Texture2D Texture, string Part)?>? records = null)
    {
        _records = records;
        Held.Clear();
        HeldPremultiplied.Clear();
        if (fixtures is not null) foreach (var pair in fixtures) Held[pair.Key] = pair.Value;
    }

    /// <summary>Draws the fixture <paramref name="id"/> with its corner at (<paramref name="x"/>, <paramref name="y"/>) units; false when the kit has none (the caller draws the stand-in). <paramref name="scale"/> is the device pixels of one unit.</summary>
    internal static bool Draw(CanvasItem canvas, float scale, string id, float x, float y, (float Width, float Height)? size = null)
    {
        if (!TryGet(id, out var texture) || SteamwovenKitTable.PartUnits(id) is not { } nominal) return false;
        // ARC-UI-4488: a part drawn a hair larger or smaller than its units (the sheet's tab rings, placed to a fraction of a device pixel) says its own size in units.
        (float Width, float Height) units = size ?? ((float)nominal.Width, (float)nominal.Height);
        // ARC-UI-3299: a canvas item with the premultiplied-alpha material (the sheet's, for its text, <see cref="AreaArtTextDraw"/>) blends every texture as premultiplied: a straight-alpha part with soft edges (the lettering) would come out bold and bright, so it is drawn from a premultiplied copy there.
        if (canvas.Material is CanvasItemMaterial { BlendMode: CanvasItemMaterial.BlendModeEnum.PremultAlpha }) texture = Premultiplied(id, texture);
        canvas.DrawTextureRect(texture, new Rect2(x * scale, y * scale, units.Width * scale, units.Height * scale), false);
        if (AreaSourceProbe.On) AreaSourceProbe.Kit(canvas, new Rect2(x * scale, y * scale, units.Width * scale, units.Height * scale), id);
        Keep(id, new Rect2(x, y, units.Width, units.Height));
        return true;
    }

    /// <summary>ARC-UI-4632: draws the fixture <paramref name="id"/>, an even shade one unit wide, as the divider's dark column: pixel column by pixel column (<see cref="SteamwovenKitTable.DividerShadeColumns"/>), its corner at (358, <paramref name="y"/>) units; false when the kit has none.</summary>
    internal static bool DrawDividerShade(CanvasItem canvas, float scale, string id, float x, float y)
    {
        if (!TryGet(id, out var texture) || SteamwovenKitTable.PartUnits(id) is not { } units) return false;
        foreach (var (pixel, cover) in SteamwovenKitTable.DividerShadeColumns(scale))
            canvas.DrawTextureRect(texture, new Rect2(pixel, y * scale, 1, units.Height * scale), false, new Color(1, 1, 1, cover));
        var place = new Rect2(x, y, units.Width, units.Height);
        if (AreaSourceProbe.On) AreaSourceProbe.Kit(canvas, new Rect2(x * scale, y * scale, units.Width * scale, units.Height * scale), id);
        Keep(id, place);
        return true;
    }

    /// <summary>
    /// ARC-UI-3321: draws the region of the fixture <paramref name="id"/> that starts at (<paramref name="fromX"/>, <paramref name="fromY"/>) and is <paramref name="width"/> x <paramref name="height"/> units, with its corner at
    /// (<paramref name="x"/>, <paramref name="y"/>) units; false when the kit has none.
    /// </summary>
    internal static bool DrawRegion(CanvasItem canvas, float scale, string id, float x, float y, float fromX, float fromY, float width, float height)
    {
        if (!TryGet(id, out var texture) || SteamwovenKitTable.PartUnits(id) is not { } units) return false;
        if (canvas.Material is CanvasItemMaterial { BlendMode: CanvasItemMaterial.BlendModeEnum.PremultAlpha }) texture = Premultiplied(id, texture);
        float across = texture.GetWidth() / (float)units.Width, down = texture.GetHeight() / (float)units.Height;
        canvas.DrawTextureRectRegion(texture, new Rect2(x * scale, y * scale, width * scale, height * scale), new Rect2(fromX * across, fromY * down, width * across, height * down));
        if (AreaSourceProbe.On) AreaSourceProbe.Kit(canvas, new Rect2(x * scale, y * scale, width * scale, height * scale), id);
        Drawn.Add(id);
        return true;
    }

    /// <summary>A premultiplied copy of the part's texture (made once per published set).</summary>
    private static Texture2D Premultiplied(string id, Texture2D texture)
    {
        if (HeldPremultiplied.TryGetValue(id, out var held)) return held;
        var image = texture.GetImage();
        if (image is null) return texture;
        image.PremultiplyAlpha();
        return HeldPremultiplied[id] = ImageTexture.CreateFromImage(image);
    }
}
