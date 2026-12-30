namespace Arcanum.Presentation.Hud;

/// <summary>
/// What the panes lay on their kit panel. The spell pane (art 8) has whole sockets, and a known college's button covers its own, middle on middle, ring on ring (ARC-UI-6404). The panels of the quantity pane (art 298) and the map note's pane (art 200) carry black wells only: under each big button one whole ring with the clean dome in it, and the small domes in the panel's own small rings. A ring shares
/// the well's middle; a big dome with its sign covers its art's own rectangle, where the original's stands 0.75 right of and 0.50 below the ring's middle. A set without one of the parts leaves the pane its own arts whole. Places are units of the 800 × 600 screen. (ARC-UI-5939)
/// </summary>
public static class StripPaneParts
{
    /// <summary>The middle of the big ring and of the small one from the button's corner: circles fitted to the original's brass (arts 200 and 298 hold the same rings pixel for pixel; <c>ROUNDS</c> of <c>tools/steamwoven_ui/strips/iron_panes.py</c>).</summary>
    public static (double X, double Y) BigRing { get; } = (16.65, 17.20);
    public static (double X, double Y) SmallRing { get; } = (11.55, 11.40);

    /// <summary>The ring round the big buttons, a part without a shadow: the shadow is the pane's.</summary>
    public const string Ring = "hardware.pane_ring";

    /// <summary>The master side of the big ring's part; its middle is the ring's.</summary>
    public const int RingMaster = 192;

    /// <summary>The big buttons' domes by art: the parts' name, their canvas in units and in master px, and the dome's middle on it (<c>FAMILIES</c> of <c>tools/steamwoven_ui/controls/disc_kit.py</c>). Arts 202 and 203 are the files of 32 and 33.</summary>
    private static readonly Dictionary<int, (string Name, int Width, int Height, int MasterWidth, int MasterHeight, double Cx, double Cy)> Domes = new()
    {
        [32] = ("cncl_big", 38, 37, 138, 132, 17.4, 17.7), [202] = ("cncl_big", 38, 37, 138, 132, 17.4, 17.7),
        [33] = ("done_big", 38, 37, 138, 132, 17.4, 17.7), [203] = ("done_big", 38, 37, 138, 132, 17.4, 17.7),
        [201] = ("cler_big", 38, 37, 138, 132, 17.4, 17.7),
    };

    /// <summary>The middle of the small dome on its 84 px face, units: the note markers' domes and the quantity pane's arrow (<c>pane_faces.py</c>, <c>SMALL_AT</c>).</summary>
    private static readonly Dictionary<int, (double Cx, double Cy)> Small = new() { [145] = (11.5, 11.5), [146] = (11.5, 11.5), [148] = (11.5, 11.5), [299] = (11.55, 11.40) };

    private const int SmallUnits = 23, SmallMaster = 84;

    /// <summary>
    /// The middle of the socket of <paramref name="college"/> from its button's corner: the socket's place in the pane (circles fitted to the original's sixteen rings, <c>domes</c> of <c>tools/steamwoven_ui/strips/strip_panes.py</c>), 24.87 units apart, while the original's buttons stand on whole
    /// units, about 1.1 above it and up to 0.8 beside. (ARC-UI-6404)
    /// </summary>
    public static (double X, double Y) CollegeSocket(int college) => (SpellPaneRules.BackgroundX + 17.6 + 24.87 * college - SpellPaneRules.CollegeButtonX[college], SpellPaneRules.BackgroundY + 17.9 - SpellPaneRules.CollegeButtonY);

    // The faces of the colleges' buttons are the character sheet's, with their ring in them.
    private const int CollegeMaster = 84;

    private static readonly Dictionary<int, int> Colleges = Enumerable.Range(0, SpellPaneRules.Colleges).ToDictionary(college => SpellPaneRules.CollegeButtonArt(college)!.Value);

    /// <summary>The buttons the pane of <paramref name="paneArt"/> lays on wells, by art; none for a pane whose panel is laid alone.</summary>
    private static IEnumerable<int> ButtonArts(int paneArt) => paneArt switch
    {
        QuantityPaneRules.BackgroundArt => QuantityPaneRules.Buttons.Select(button => button.Art).Where(art => Domes.ContainsKey(art) || Small.ContainsKey(art)),
        MapNoteEntry.BackgroundArt => MapNoteEntry.Buttons.Select(button => button.Art).Concat(MapNoteEntry.Markers.Select(marker => marker.Art)),
        SpellPaneRules.BackgroundArt => Colleges.Keys,
        _ => [],
    };

    /// <summary>Every part the pane of <paramref name="paneArt"/> is laid of, with its master size: the panel, the ring and every state of the buttons in its wells.</summary>
    public static IReadOnlyList<SteamwovenKitOverlay> Required(int paneArt)
    {
        if (!AreaKitPanels.Panes.TryGetValue(paneArt, out var panel)) return [];
        var parts = new List<SteamwovenKitOverlay> { new(panel.Part, panel.MasterWidth, panel.MasterHeight) };
        foreach (var art in ButtonArts(paneArt))
        {
            if (Domes.TryGetValue(art, out var dome))
            {
                var names = SteamwovenKitTable.SheetButtonLayers(dome.Name);
                parts.Add(new(Ring, RingMaster, RingMaster));
                parts.AddRange(new[] { names.Plate, names.Glyph, names.Hover, names.Pressed }.Select(id => new SteamwovenKitOverlay(id, dome.MasterWidth, dome.MasterHeight)));
            }
            else if (Colleges.ContainsKey(art)) parts.AddRange(Enumerable.Range(0, 3).Select(frame => new SteamwovenKitOverlay(CollegeFace(art, frame), CollegeMaster, CollegeMaster)));
            else parts.AddRange(Enumerable.Range(0, SmallFrames(art)).Select(frame => new SteamwovenKitOverlay(SmallFace(art, frame), SmallMaster, SmallMaster)));
        }
        return [.. parts.Distinct()];
    }

    /// <summary>
    /// The parts of the button <paramref name="art"/> whose corner is at (<paramref name="x"/>, <paramref name="y"/>), bottom first, showing the original's frame <paramref name="frame"/> (0 idle, 1 pressed, 2 hover); empty for a button that stands in no
    /// well (the quantity pane's plus and minus).
    /// </summary>
    public static IReadOnlyList<SteamwovenMenuPart> Button(int art, double x, double y, int frame)
    {
        if (Domes.TryGetValue(art, out var dome))
        {
            var (middleX, middleY) = (x + BigRing.X, y + BigRing.Y);
            var side = RingMaster / SteamwovenKitTable.MasterPerUnit;
            return [new(Ring, middleX - side / 2, middleY - side / 2, side, side), .. SteamwovenMenuParts.Dome(dome, x + dome.Cx, y + dome.Cy, frame)];
        }
        if (Colleges.TryGetValue(art, out var college) && AreaKitRoundParts.Of(art) is { } round)
        {
            var (middleX, middleY) = CollegeSocket(college);
            return [new(CollegeFace(art, frame), x + middleX - round.Cx, y + middleY - round.Cy, round.Width, round.Height)];
        }
        return Small.TryGetValue(art, out var small) ? [new(SmallFace(art, frame), x + SmallRing.X - small.Cx, y + SmallRing.Y - small.Cy, SmallUnits, SmallUnits)] : [];
    }

    // The note markers' arts have two frames, idle and pressed: the original shows the idle one under the pointer.
    private static int SmallFrames(int art) => art is >= 145 and <= 148 ? 2 : 3;

    private static string SmallFace(int art, int frame) => SteamwovenKitTable.RingFaces[art] + State(frame);

    private static string CollegeFace(int art, int frame) => SteamwovenKitTable.RoundFaces[art] + State(frame);

    private static string State(int frame) => frame switch { 1 => "_pressed", 2 => "_hover", _ => "" };
}
