namespace Arcanum.Presentation;

/// <summary>A kit part that stands on the body of a two-strip menu screen: the part's id and its rectangle in units of the 800 × 600 screen.</summary>
public readonly record struct SteamwovenMenuPart(string Part, double X, double Y, double Width, double Height);

/// <summary>The socket of a round button in the body: the ring part round it, the side of the ring's master (its middle is the ring's) and the middle, in units of the 800 × 600 screen.</summary>
public readonly record struct SteamwovenMenuSocket(string Ring, int RingMaster, double X, double Y);

/// <summary>
/// What the save and load, pre-made character and new character screens lay on their kit background, which carries black sockets and plain wood only: the socket rings with the clean domes, the lens ring, the frame over the save's preview and the info
/// button. A ring and the dome in it share one middle, the original's socket. A set without a part of <see cref="Required"/> gives the screen its own arts whole. (ARC-UI-5888)
/// </summary>
public static class SteamwovenMenuParts
{
    public const string DeleteRing = "hardware.delete_ring", PortraitRing = "hardware.portrait_ring", BarRing = "hardware.bar_ring";
    public const string PreviewCover = "hardware.saveshotcover", ToggleUp = "hardware.texttoggle", ToggleDown = "hardware.texttoggle_down";

    /// <summary>The master sizes of the preview's frame (468 × 300 units), of the info button (33 × 33 units) and of a cycle button's face (23 × 23 units).</summary>
    public const int PreviewCoverWidth = 1686, PreviewCoverHeight = 1080, ToggleMaster = 120, CycleMaster = 84;

    private const int BodyTop = SteamwovenKitTable.TwoStripBodyTopUnits;

    /// <summary>The middle of the save window's lens on the screen, and the radius of the black under its ring: it reaches under the brass, so no wood shows inside the ring.</summary>
    public static (double X, double Y) LensCentre { get; } = (128.39, BodyTop + 53.45);

    public const double LensBlackRadius = 46;

    /// <summary>The sockets by the button's art and its corner on the screen; the middles are the original's rings (<c>RINGS</c> of <c>tools/steamwoven_ui/menus/menu_backdrop.py</c>).</summary>
    public static IReadOnlyDictionary<(int Art, int X, int Y), SteamwovenMenuSocket> Sockets { get; } = new Dictionary<(int, int, int), SteamwovenMenuSocket>
    {
        [(AreaSaveListArtLayout.DeleteArt, 115, 396)] = new(DeleteRing, 192, 131.61, BodyTop + 372.10),
        [(AreaPremadeBrowserArtLayout.PreviousArt, 43, 118)] = new(PortraitRing, 156, 57.27, BodyTop + 91.06),
        [(AreaPremadeBrowserArtLayout.NextArt, 244, 118)] = new(PortraitRing, 156, 259.27, BodyTop + 91.06),
        [(AreaNewCharacterArtLayout.CycleLeftArt, 42, 281)] = new(BarRing, 102, 52.42, BodyTop + 250.20),
        [(AreaNewCharacterArtLayout.CycleRightArt, 255, 282)] = new(BarRing, 102, 266.44, BodyTop + 251.22),
        [(AreaNewCharacterArtLayout.CycleLeftArt, 42, 331)] = new(BarRing, 102, 52.42, BodyTop + 300.20),
        [(AreaNewCharacterArtLayout.CycleRightArt, 255, 332)] = new(BarRing, 102, 266.44, BodyTop + 301.22),
        [(AreaNewCharacterArtLayout.CycleLeftArt, 42, 381)] = new(BarRing, 102, 52.42, BodyTop + 351.21),
        [(AreaNewCharacterArtLayout.CycleRightArt, 255, 382)] = new(BarRing, 102, 266.44, BodyTop + 351.22),
    };

    /// <summary>The domes drawn as layers (plate, sign, look) by art: the name of the parts, their canvas in units and in master px, and the dome's middle on it (<c>FAMILIES</c> of <c>tools/steamwoven_ui/controls/disc_kit.py</c>).</summary>
    public static IReadOnlyDictionary<int, (string Name, int Width, int Height, int MasterWidth, int MasterHeight, double Cx, double Cy)> Domes { get; } = new Dictionary<int, (string, int, int, int, int, double, double)>
    {
        [AreaSaveListArtLayout.DeleteArt] = ("cncl_big", 38, 37, 138, 132, 17.4, 17.7),
        [AreaPremadeBrowserArtLayout.PreviousArt] = ("big_grn_l", 34, 33, 120, 120, 15.9, 15.3),
        [AreaPremadeBrowserArtLayout.NextArt] = ("big_grn_r", 34, 33, 120, 120, 15.9, 15.3),
    };

    /// <summary>
    /// Every part the screen lays on its kit background, each with its master size: the rings and the buttons in all their states and, on the save window, the lens ring, the preview's frame and both looks of the info button. With one missing the screen keeps
    /// its own arts whole: a button would stand in a bare black hole, and the old frames bring pieces of their own ring and wood.
    /// </summary>
    public static IReadOnlyList<SteamwovenKitOverlay> Required(SteamwovenKitScreen screen) => screen switch
    {
        SteamwovenKitScreen.SaveLoad => [.. Rings(DeleteRing), .. Layers(AreaSaveListArtLayout.DeleteArt), new(AreaKitLens.RingPart, AreaKitLens.RingMaster, AreaKitLens.RingMaster), new(PreviewCover, PreviewCoverWidth, PreviewCoverHeight),
            new(ToggleUp, ToggleMaster, ToggleMaster), new(ToggleDown, ToggleMaster, ToggleMaster)],
        SteamwovenKitScreen.PremadeBrowser => [.. Rings(PortraitRing), .. Layers(AreaPremadeBrowserArtLayout.PreviousArt), .. Layers(AreaPremadeBrowserArtLayout.NextArt)],
        SteamwovenKitScreen.NewCharacter => [.. Rings(PortraitRing), .. Rings(BarRing), .. Layers(AreaPremadeBrowserArtLayout.PreviousArt), .. Layers(AreaPremadeBrowserArtLayout.NextArt),
            .. Cycle(AreaNewCharacterArtLayout.CycleLeftArt), .. Cycle(AreaNewCharacterArtLayout.CycleRightArt)],
        _ => [],
    };

    /// <summary>The first part of <see cref="Required"/> the set does not hold at its size, or null.</summary>
    public static string? Missing(SteamwovenKitSet set, SteamwovenKitScreen screen)
    {
        foreach (var part in Required(screen))
            if (SteamwovenKitComposer.Overlay(set, part) is null) return part.Part;
        return null;
    }

    /// <summary>The ring and the clean button <paramref name="art"/> in it, bottom first, for the button whose corner is at (<paramref name="x"/>, <paramref name="y"/>) and the original's frame <paramref name="frame"/> (0 idle, 1 pressed, 2 hover); empty for a button that has no socket in the body.</summary>
    public static IReadOnlyList<SteamwovenMenuPart> Button(int art, int x, int y, int frame)
    {
        if (!Sockets.TryGetValue((art, x, y), out var socket)) return [];
        var side = socket.RingMaster / SteamwovenKitTable.MasterPerUnit;
        var ring = new SteamwovenMenuPart(socket.Ring, socket.X - side / 2, socket.Y - side / 2, side, side);
        if (Domes.TryGetValue(art, out var dome)) return [ring, .. Dome(dome, socket.X, socket.Y, frame)];
        var part = AreaKitRoundParts.Of(art)!.Value;
        var suffix = frame switch { 1 => "_pressed", 2 => "_hover", _ => "" };
        return [ring, new(SteamwovenKitTable.RingFaces[art] + suffix, socket.X - part.Cx, socket.Y - part.Cy, part.Width, part.Height)];
    }

    /// <summary>The layers of a dome (plate, sign, the look of the original's frame <paramref name="frame"/>), bottom first, with the dome's middle at (<paramref name="x"/>, <paramref name="y"/>).</summary>
    internal static IReadOnlyList<SteamwovenMenuPart> Dome((string Name, int Width, int Height, int MasterWidth, int MasterHeight, double Cx, double Cy) dome, double x, double y, int frame)
    {
        SteamwovenMenuPart Laid(string id) => new(id, x - dome.Cx, y - dome.Cy, dome.Width, dome.Height);
        var names = SteamwovenKitTable.SheetButtonLayers(dome.Name);
        return frame switch
        {
            1 => [Laid(names.Plate), Laid(names.Glyph), Laid(names.Pressed)],
            2 => [Laid(names.Plate), Laid(names.Glyph), Laid(names.Hover)],
            _ => [Laid(names.Plate), Laid(names.Glyph)],
        };
    }

    /// <summary>The ring of the save window's lens.</summary>
    public static SteamwovenMenuPart Lens { get; } =
        new(AreaKitLens.RingPart, LensCentre.X - AreaKitLens.RingSide / 2, LensCentre.Y - AreaKitLens.RingSide / 2, AreaKitLens.RingSide, AreaKitLens.RingSide);

    /// <summary>The frame over the save's preview, at the preview's own rectangle.</summary>
    public static SteamwovenMenuPart Cover { get; } =
        new(PreviewCover, AreaSaveListArtLayout.Preview.X, AreaSaveListArtLayout.Preview.Y, AreaSaveListArtLayout.Preview.Width, AreaSaveListArtLayout.Preview.Height);

    /// <summary>The info button for the frame <paramref name="frame"/> of art 747 (0 up, 1 down), at the art's own rectangle.</summary>
    public static SteamwovenMenuPart Toggle(int frame) => new(frame == 1 ? ToggleDown : ToggleUp, AreaSaveListArtLayout.Toggle.X, AreaSaveListArtLayout.Toggle.Y, 33, 33);

    private static IEnumerable<SteamwovenKitOverlay> Rings(string part) => Sockets.Values.Where(socket => socket.Ring == part).Take(1).Select(socket => new SteamwovenKitOverlay(part, socket.RingMaster, socket.RingMaster));

    private static IEnumerable<SteamwovenKitOverlay> Layers(int art)
    {
        var dome = Domes[art];
        var names = SteamwovenKitTable.SheetButtonLayers(dome.Name);
        return new[] { names.Plate, names.Glyph, names.Hover, names.Pressed }.Select(id => new SteamwovenKitOverlay(id, dome.MasterWidth, dome.MasterHeight));
    }

    private static IEnumerable<SteamwovenKitOverlay> Cycle(int art) => new[] { "", "_pressed", "_hover" }.Select(suffix => new SteamwovenKitOverlay(SteamwovenKitTable.RingFaces[art] + suffix, CycleMaster, CycleMaster));
}
