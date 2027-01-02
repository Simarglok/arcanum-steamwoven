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
    internal static readonly Dictionary<string, Texture2D> Held = [], HeldPremultiplied = [];
    // ARC-UI-3182: the fixtures the menu screens publish (the creation editor's sheet, the opening shop's barter frame; the bar panel is hidden there). A separate holder, so the bar panel's publish (which clears its own on every window change) never
    // clobbers it and nothing is written into the bar panel's.
    internal static readonly Dictionary<string, Texture2D> HeldMenu = [];

    private static bool TryGet(string id, out Texture2D texture) => Held.TryGetValue(id, out texture!) || HeldMenu.TryGetValue(id, out texture!);

    /// <summary>ARC-UI-3182: publishes the fixtures of the window a menu screen holds (the editor's character sheet, the shop's barter frame) while its kit body shows; null clears them. The bar panel's <see cref="Publish"/> does not touch these.</summary>
    internal static void PublishMenu(IReadOnlyDictionary<string, Texture2D>? fixtures)
    {
        if (HeldMenu.Count == (fixtures?.Count ?? 0) && (fixtures is null || fixtures.All(pair => HeldMenu.TryGetValue(pair.Key, out var held) && ReferenceEquals(held, pair.Value)))) return;
        HeldMenu.Clear();
        HeldPremultiplied.Clear();
        if (fixtures is not null) foreach (var pair in fixtures) HeldMenu[pair.Key] = pair.Value;
    }

    internal static readonly HashSet<string> Drawn = [];

    internal static readonly Dictionary<string, Rect2> DrawnAt = [];

    /// <summary>ARC-UI-4716: every place a part drawn more than once was laid. Distinct places only, so it stays small in play.</summary>
    internal static readonly Dictionary<string, HashSet<Rect2>> DrawnPlaces = [];

    private static void Keep(string id, Rect2 place)
    {
        Drawn.Add(id);
        DrawnAt[id] = place;
        if (!DrawnPlaces.TryGetValue(id, out var places)) DrawnPlaces[id] = places = [];
        places.Add(place);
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
        if (!Lay(canvas, scale, id, x, y, size, out var place)) return false;
        Keep(id, place);
        return true;
    }

    /// <summary>ARC-UI-3338: <see cref="Draw"/> at one unit a canvas unit for a part that moves with a scrolled picture (a map marker): its places are not kept, they would grow with every scroll.</summary>
    internal static bool DrawMoving(CanvasItem canvas, string id, Vector2 corner)
    {
        if (!Lay(canvas, 1f, id, corner.X, corner.Y, null, out _)) return false;
        Drawn.Add(id);
        return true;
    }

    private static bool Lay(CanvasItem canvas, float scale, string id, float x, float y, (float Width, float Height)? size, out Rect2 place)
    {
        place = default;
        if (!TryGet(id, out var texture) || SteamwovenKitTable.PartUnits(id) is not { } nominal) return false;
        // ARC-UI-4488: a part drawn a hair larger or smaller than its units (the sheet's tab rings, placed to a fraction of a device pixel) says its own size in units.
        (float Width, float Height) units = size ?? ((float)nominal.Width, (float)nominal.Height);
        // ARC-UI-3299: a canvas item with the premultiplied-alpha material (the sheet's, for its text, <see cref="AreaArtTextDraw"/>) blends every texture as premultiplied: a straight-alpha part with soft edges (the lettering) would come out bold and bright, so it is drawn from a premultiplied copy there.
        if (BlendsPremultiplied(canvas)) texture = Premultiplied(id, texture);
        canvas.DrawTextureRect(Sampled(canvas, texture, (units.Width * scale, units.Height * scale)), new Rect2(x * scale, y * scale, units.Width * scale, units.Height * scale), false);
        if (AreaSourceProbe.On) AreaSourceProbe.Kit(canvas, new Rect2(x * scale, y * scale, units.Width * scale, units.Height * scale), id);
        place = new Rect2(x, y, units.Width, units.Height);
        return true;
    }

    /// <summary>ARC-UI-5444: draws the face <paramref name="face"/> of the flat button part <paramref name="id"/> as a still picture of the window at <see cref="SteamwovenKitTable.PartnerDollScale"/> of its art's size, its corner at (<paramref name="x"/>, <paramref name="y"/>) units.</summary>
    internal static void DrawPicture(CanvasItem canvas, float scale, string id, Texture2D face, float x, float y)
    {
        const float unit = SteamwovenKitTable.PartnerDollScale / SteamwovenKitTable.FlatFaceMaster;
        var spec = SteamwovenKitTable.FlatFaces.Values.First(spec => spec.Part == id);
        float width = spec.MasterWidth * unit, height = spec.MasterHeight * unit;
        canvas.DrawTextureRect(Sampled(canvas, face, (width * scale, height * scale)), new Rect2(x * scale, y * scale, width * scale, height * scale), false);
        if (AreaSourceProbe.On) AreaSourceProbe.Kit(canvas, new Rect2(x * scale, y * scale, width * scale, height * scale), id);
        Keep(id, new Rect2(x, y, width, height));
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
        if (BlendsPremultiplied(canvas)) texture = Premultiplied(id, texture);
        float across = texture.GetWidth() / (float)units.Width, down = texture.GetHeight() / (float)units.Height;
        texture = Sampled(canvas, texture, (units.Width * scale, units.Height * scale));
        canvas.DrawTextureRectRegion(texture, new Rect2(x * scale, y * scale, width * scale, height * scale), new Rect2(fromX * across, fromY * down, width * across, height * down));
        if (AreaSourceProbe.On) AreaSourceProbe.Kit(canvas, new Rect2(x * scale, y * scale, width * scale, height * scale), id);
        Drawn.Add(id);
        return true;
    }

    /// <summary>ARC-UI-5414: <see cref="Draw"/> with the part cut to the columns from <paramref name="left"/> to <paramref name="right"/> (units); its whole place is what the self-test reads.</summary>
    internal static bool DrawBetween(CanvasItem canvas, float scale, string id, float x, float y, float left, float right)
    {
        if (SteamwovenKitTable.PartUnits(id) is not { } units) return false;
        if (x >= left && x + units.Width <= right) return Draw(canvas, scale, id, x, y);
        float from = MathF.Max(x, left), to = MathF.Min(x + units.Width, right);
        if (to <= from || !DrawRegion(canvas, scale, id, from, y, from - x, 0, to - from, units.Height)) return false;
        Keep(id, new Rect2(x, y, units.Width, units.Height));
        return true;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Texture2D, CanvasTexture> LinearCopies = new();

    /// <summary>ARC-UI-3146: the texture to draw on <paramref name="canvas"/>: itself when the draw is exact (the canvas's own filter, nearest, is then a copy), else a copy that samples linear, so a fixture on a nearest-filtered, node-scaled canvas (the sheet and the schematic) does not alias its ticks and teeth. SWI-LAY-5.</summary>
    internal static Texture2D Sampled(CanvasItem canvas, Texture2D texture, (float Width, float Height) drawn)
    {
        // The device scale as AreaDeviceScale.Current takes it: the node's canvas scale and the viewport's stretch.
        var global = canvas.GetGlobalTransformWithCanvas().Scale.X * (canvas.IsInsideTree() ? canvas.GetViewport().GetStretchTransform().Scale.X : 1f);
        if (Arcanum.Presentation.Steamwoven.SteamwovenGrid.IsExactDraw((texture.GetWidth(), texture.GetHeight()), drawn, global)) return texture;
        if (!LinearCopies.TryGetValue(texture, out var copy)) LinearCopies.Add(texture, copy = new CanvasTexture { DiffuseTexture = texture, TextureFilter = CanvasItem.TextureFilterEnum.Linear });
        return copy;
    }

    /// <summary>A premultiplied copy of the part's texture (made once per published set).</summary>
    private static Texture2D Premultiplied(string id, Texture2D texture)
    {
        if (HeldPremultiplied.TryGetValue(id, out var held)) return held;
        return PremultipliedCopy(texture) is { } copy ? HeldPremultiplied[id] = copy : texture;
    }

    /// <summary>True when <paramref name="canvas"/> blends every texture as premultiplied (the material of the art text, <see cref="AreaArtTextDraw.Prepare"/>).</summary>
    internal static bool BlendsPremultiplied(CanvasItem canvas) => canvas.Material is CanvasItemMaterial { BlendMode: CanvasItemMaterial.BlendModeEnum.PremultAlpha };

    /// <summary>A copy of a straight-alpha texture for such a canvas, or null when its picture cannot be read. The caller keeps it.</summary>
    internal static ImageTexture? PremultipliedCopy(Texture2D texture)
    {
        var image = texture.GetImage();
        if (image is null) return null;
        image.PremultiplyAlpha();
        return ImageTexture.CreateFromImage(image);
    }
}
