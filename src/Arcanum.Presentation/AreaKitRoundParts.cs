using Arcanum.World;

namespace Arcanum.Presentation;

/// <summary>
/// ARC-UI-3101: the round parts a window draws as <i>separate arts</i> over the kit's background (the sixteen spell college rings, the four skill group buttons and the eight technology discipline buttons of the character sheet's pages), the part of the issue
/// that the baked window surfaces (<c>disc_boxes</c>, <c>halo_boxes</c> of the surface tool) cannot reach. Each original art was drawn against a known panel: its rim carries that panel's colour in its edge pixels (the old shadow and
/// the dark anti-aliasing stair as opaque pixels), invisible over the old panel, a ragged dark band over a new background. (The lens rings 231, 232, 233 and 198 are not here: the surfaces already carry the ring, see the method study.) The part is a circle (the gold of its ring), so the cut is exact:
/// everything outside the circle of the ring's gold plus <see cref="Trim"/> is left out (anti-aliased at the device's pixel, whatever the texture's scale: the shader works in the art's own units), and the part gets the generated soft shadow down and to the right that
/// the surface rule gave the baked round parts (owner request 2026-11-25: 13 px offset, sigma 16 px, strength 0.7 of a master 3.6 px to the unit; the first two in proportion to the part, ARC-UI-3348). Godot-free: the table, the constants and the two functions the shader mirrors.
/// </summary>
public static class AreaKitRoundParts
{
    /// <summary>One round part's art: its size in original units and the circle of its ring's gold: centre and outer radius, in units from the art's top-left corner (fitted to the gold pixels of all frames, the median).</summary>
    public readonly record struct Part(int Width, int Height, float Cx, float Cy, float Radius, bool Uncut = false, bool Shadowless = false)
    {
        /// <summary>The radius of the cut: the gold's outer radius and the half unit of its dark outline.</summary>
        public float CutRadius => Radius + Trim;

        /// <summary>ARC-UI-3348: the part's size against the one the shadow's numbers were accepted on (the cut's diameter over <see cref="ShadowDiameter"/>).</summary>
        private float ShadowScale => 2f * CutRadius / ShadowDiameter;

        /// <summary>The shadow measured on the original for this button alone (<see cref="OwnShadows"/>), or null: the shared one that grows with the part.</summary>
        public Shadow? Own { get; init; }

        /// <summary>How far this part's shadow is moved, down and to the right alike, in units.</summary>
        public float ShadowOffset => Own?.Offset ?? BaseShadowOffset * ShadowScale;

        /// <summary>The blur sigma of this part's shadow, in units.</summary>
        public float ShadowSigma => Own?.Sigma ?? BaseShadowSigma * ShadowScale;

        /// <summary>The opacity of this part's shadow where it is darkest.</summary>
        public float ShadowOpacity => Own?.Strength ?? ShadowStrength;

        /// <summary>How far the shadow reaches beyond the disc towards the lower right, in units: the offset and three sigma (the node of a shadow is the art's rectangle grown by this on every side).</summary>
        public float ShadowReach => ShadowOffset + 3f * ShadowSigma;
    }

    /// <summary>A shadow of a button's own: the offset down and right alike and the blur sigma, in units, and the opacity where it is darkest.</summary>
    public readonly record struct Shadow(float Offset, float Sigma, float Strength);

    /// <summary>The half unit of the old art's dark outline that the cut keeps outside the gold (the outline is the ring's own edge; the old shadow and the stair lie beyond it).</summary>
    public const float Trim = 0.4f;

    /// <summary>
    /// The shadow of a part whose cut is <see cref="ShadowDiameter"/> units across (the college tabs, on which the numbers were accepted): 13, 13 px of the 3.6 px unit of the master (a master pixel of the surface tool), the blur sigma 16 px and the
    /// strength 0.7 (the numbers of <c>cast_disc_shadows</c>). ARC-UI-3348 (owner 2026-11-26): the offset and the sigma grow with the part's diameter (<see cref="Part.ShadowOffset"/>, <see cref="Part.ShadowSigma"/>), the strength does not. The kit tools read
    /// these numbers from this line and the next (<c>school_kit.shadow_of</c>).
    /// </summary>
    public const float BaseShadowOffset = 13f / 3.6f, BaseShadowSigma = 16f / 3.6f, ShadowStrength = 0.7f;
    public const float ShadowDiameter = 23.5f;

    private static readonly Dictionary<int, Part> Parts = new()
    {
        // The sixteen college rings of the spells page (24 x 24).
        [11] = new(24, 24, 12.1f, 11.8f, 11.35f),
        [44] = new(24, 24, 12.1f, 11.85f, 11.45f),
        [38] = new(24, 24, 12.4f, 11.9f, 11.35f),
        [92] = new(24, 24, 11.85f, 11.75f, 11.3f),
        [50] = new(24, 24, 12.05f, 11.8f, 11.45f),
        [86] = new(24, 24, 11.75f, 11.85f, 11.4f),
        [56] = new(24, 24, 11.8f, 11.75f, 11.5f),
        [98] = new(24, 24, 11.5f, 11.8f, 11.4f),
        [62] = new(24, 24, 11.8f, 11.85f, 11.45f),
        [68] = new(24, 24, 12.45f, 11.85f, 11.35f),
        [74] = new(24, 24, 11.8f, 11.75f, 11.4f),
        [104] = new(24, 24, 12.0f, 11.85f, 11.45f),
        [110] = new(24, 24, 12.25f, 11.85f, 11.3f),
        [80] = new(24, 24, 11.75f, 11.75f, 11.5f),
        [116] = new(24, 24, 11.7f, 11.9f, 11.45f),
        [122] = new(24, 24, 11.85f, 11.8f, 11.45f),
        // The four skill group buttons (302 to 305, the hat is 304) and the eight technology disciplines (306 to 313).
        [302] = new(32, 32, 16.05f, 16.15f, 14.55f),
        [303] = new(33, 32, 16.45f, 16.0f, 14.5f),
        [304] = new(34, 32, 17.8f, 16.1f, 14.7f),
        [305] = new(32, 32, 15.65f, 16.2f, 14.6f),
        [306] = new(32, 31, 15.8f, 15.05f, 14.7f),
        [307] = new(32, 31, 15.4f, 14.95f, 14.8f),
        [308] = new(33, 31, 16.6f, 15.1f, 14.8f),
        [309] = new(32, 31, 15.8f, 14.95f, 14.9f),
        [310] = new(32, 31, 15.6f, 15.0f, 14.8f),
        [311] = new(32, 31, 16.05f, 14.9f, 14.8f),
        [312] = new(32, 31, 15.9f, 15.0f, 14.85f),
        [313] = new(32, 31, 15.55f, 14.9f, 14.8f),
        // ARC-UI-3347: the small brass-ringed buttons of the windows, boxes and strip panes (<c>ring_kit.RINGS</c>: the cut radius of the master less <see cref="Trim"/>): the note markers 145 to 148, the quantity pane's All 299, the cycle
        // buttons 757 and 758, the doll, bag and arrange buttons 338 to 340, the dialog box's accept and cancel 823 and 824. The character sheet's plus and minus (23, 24, 770, 771) are not here: they stand in the sheet's sockets.
        // The markers and the cycle buttons are socket domes (<see cref="IsSocketDome"/>): no ring of their own, as wide as the inside of the socket's ring.
        [145] = new(23, 23, 11.5f, 11.5f, 10.7f),
        [146] = new(23, 23, 11.5f, 11.5f, 10.7f),
        [147] = new(23, 23, 11.5f, 11.5f, 10.7f),
        [148] = new(23, 23, 11.5f, 11.5f, 10.7f),
        [299] = new Part(23, 23, 11.5f, 11.5f, 11.1f) with { Shadowless = true },   // a bare dome in the ring of the quantity pane
        [757] = new(23, 23, 11.5f, 11.5f, 10.7f),
        [758] = new(23, 23, 11.5f, 11.5f, 10.7f),
        [338] = new(28, 27, 13.4f, 12.1f, 12.8f),
        [339] = new(28, 27, 13.4f, 12.1f, 12.8f),
        [340] = new(28, 27, 13.4f, 12.1f, 12.8f),
        [823] = new(28, 29, 13.35f, 13.0f, 12.8f),
        [824] = new(28, 29, 13.35f, 13.0f, 12.8f),
        // ARC-UI-5204 (#3271, <c>big_button_kit.BUTTONS</c>): the big round buttons of the world map (Travel 813 and the compass 139), the weapon button of the bottom strip (563) and the loot window's Take all (808). 813: an olive dome, its face circle
        // measured on the original (26.63 units) plus the 1.5 black outline less Trim, as 321 and 323; 139 and 563: the ring's outer circle of the original less Trim (for 563 only its reference: its own row below). 808 is cut at its gold ring by the kit face itself, with its
        // own soft short shadow in the picture (<c>big_button_kit.TAKE_ALL</c>): its circle here is only the ring's reference, and the part is <see cref="Part.Uncut"/> (the face's own alpha is the edge). All four are <see cref="Part.Shadowless"/>: the original paints no drop shadow
        // beside 563 and 808 (measured on its rendered window: the lower right of the ring is as bright as the upper left), and the shadows of 813 and 139 are in the picture of the map window, the original's and the kit's alike.
        [813] = new Part(57, 57, 27.51f, 28.05f, 27.73f) with { Shadowless = true },
        [139] = new Part(45, 45, 21.45f, 21.60f, 21.1f) with { Shadowless = true },
        [563] = new(35, 36, 17.60f, 17.60f, 17.6f, true, true),   // its face carries the ring's dark foot at the lower right, outside the circle (ARC-UI-6256)
        [808] = new(51, 50, 24.30f, 24.00f, 17.9f, true, true),
        // ARC-UI-5203: NextBut 321 and BackBut 323 of the menu screens' bottom strip (one picture in the original; <c>big_button_kit.BUTTONS</c>: the dome's face circle measured on the original, 26.63 units, plus its 1.5 black outline less Trim). The face centre stands 2.00, 2.45 units up and left of the art's middle.
        [321] = new(61, 61, 28.50f, 28.05f, 27.73f),
        [323] = new(61, 61, 28.50f, 28.05f, 27.73f),
        // ARC-UI-5666 (#3323): the plus and minus of the skills page, whose kit face is layers (<c>SteamwovenKitTable.LayeredFaces</c>). The plate they share is a true circle of 28.4 units round this centre (<c>small_kit.DOME_CENTRE</c>, <c>DOME_OUTER</c>), which
        // is also the middle of the plus and minus. The plate's own alpha is the edge (<see cref="Part.Uncut"/>: no second cut).
        [624] = new(29, 30, 14.5f, 14.5f, 13.8f, true, true),
        [625] = new(29, 30, 14.5f, 14.5f, 13.8f, true, true),
        // ARC-UI-5671: the options arrows, the same plate, over the kit's option plates; no shadow (owner 2026-12-25, #3324).
        [AreaMenuArtLayout.LessArt] = new(29, 30, 14.5f, 14.5f, 13.8f, true, true),
        [AreaMenuArtLayout.MoreArt] = new(29, 30, 14.5f, 14.5f, 13.8f, true, true),
        // ARC-UI-3352 (#3269, <c>ring_button_kit.RINGED</c>, <c>DOME</c>): the schematic window's two list tabs (6), with the shadow of the rule, and the assemble button's dome (357), which stands in the brass cup of
        // `fixture.schem_channel`: no shadow of its own (owner 2026-12-25; the original paints none beside it).
        // The tab's ring is the original's, 18.4 units, which runs over the edge of its 37 x 36 art: the kit's face has a unit more on every side (`TAB` of `schem_rounds.py`; the view lays it a unit up and left). (ARC-UI-5956)
        [AreaSchematicWindowLayout.ListTabArt] = new(39, 38, 19.2f, 18.95f, 18.0f),
        [AreaSchematicWindowLayout.AssembleArt] = new Part(51, 51, 25.5f, 25.5f, 25.0f) with { Shadowless = true },
    };

    /// <summary>
    /// The buttons whose shadow in the original is not the shared one, fitted to the light beside them in the original's windows (2560x1440): the doll, bag and arrange buttons and the dialog box's two
    /// cast a short one, the schematic window's list tabs a long one with a sharper edge, the buttons of the character sheet's pages the original's crescent. Every other part keeps the
    /// shared shadow, which matches the original on the mean of its group. The kit tools read this table (<c>school_kit.own_shadows</c>). (ARC-UI-5924)
    /// </summary>
    private static readonly Dictionary<int, Shadow> OwnShadows = new()
    {
        [338] = new(1.5f, 1.5f, 0.6f),
        [339] = new(1.5f, 1.5f, 0.6f),
        [340] = new(1.5f, 1.5f, 0.6f),
        [823] = new(2.5f, 1.0f, 0.6f),
        [824] = new(2.5f, 1.0f, 0.6f),
        [AreaSchematicWindowLayout.ListTabArt] = new(5.5f, 1.5f, 0.7f),
        // The character sheet's pages: a clear dark crescent under the skill groups, a softer one under the technologies; the original has almost none under the colleges, only a thin dark line at the lower right. (ARC-UI-6107)
        [302] = new(3.6f, 0.65f, 0.5f),
        [303] = new(3.6f, 0.65f, 0.5f),
        [304] = new(3.6f, 0.65f, 0.5f),
        [305] = new(3.6f, 0.65f, 0.5f),
        [306] = new(3f, 1.5f, 0.58f),
        [307] = new(3f, 1.5f, 0.58f),
        [308] = new(3f, 1.5f, 0.58f),
        [309] = new(3f, 1.5f, 0.58f),
        [310] = new(3f, 1.5f, 0.58f),
        [311] = new(3f, 1.5f, 0.58f),
        [312] = new(3f, 1.5f, 0.58f),
        [313] = new(3f, 1.5f, 0.58f),
        [11] = new(0.8f, 0.5f, 0.25f),
        [38] = new(0.8f, 0.5f, 0.25f),
        [44] = new(0.8f, 0.5f, 0.25f),
        [50] = new(0.8f, 0.5f, 0.25f),
        [56] = new(0.8f, 0.5f, 0.25f),
        [62] = new(0.8f, 0.5f, 0.25f),
        [68] = new(0.8f, 0.5f, 0.25f),
        [74] = new(0.8f, 0.5f, 0.25f),
        [80] = new(0.8f, 0.5f, 0.25f),
        [86] = new(0.8f, 0.5f, 0.25f),
        [92] = new(0.8f, 0.5f, 0.25f),
        [98] = new(0.8f, 0.5f, 0.25f),
        [104] = new(0.8f, 0.5f, 0.25f),
        [110] = new(0.8f, 0.5f, 0.25f),
        [116] = new(0.8f, 0.5f, 0.25f),
        [122] = new(0.8f, 0.5f, 0.25f),
    };

    /// <summary>ARC-UI-3182: the art is a round button of a sheet page whose kit face stands in the page master's socket (<see cref="PageSockets"/>).</summary>
    public static bool IsPageSocket(int art) => PageSockets.ContainsKey(art);

    /// <summary>
    /// ARC-UI-3347 (owner 2026-11-26): true for the note markers 145 to 148 and the cycle buttons 757 and 758, whose original art is a bare dome standing in a socket the screen paints. The kit's face stands at the socket's centre
    /// (<see cref="SocketShift"/>) and casts no shadow: the socket's ring lies around it.
    /// </summary>
    public static bool IsSocketDome(int art) => art is >= 145 and <= 148 or 757 or 758;

    // The centres of the sockets' gold rings (about 22 units inside, 26 outside) as the screens draw them, in units from the button's table position: fitted on the HD pack's arts 200, 765 and 825 at 4 px to the unit. The original arts' sockets
    // lie up to 1.4 units elsewhere; over the kit's background of the new character screen its six stand in the original's sockets (<see cref="SteamwovenMenuParts.Sockets"/>).
    private static readonly (float X, float Y) MarkerSocket = (11.61f, 11.18f);

    /// <summary>The sockets of the cycle buttons by table position: the new character screen's gender, race and background (art 765), then the follower barter's (art 825, the original art's places), left and right.</summary>
    private static readonly Dictionary<(int X, int Y), (float X, float Y)> CycleSockets = new()
    {
        [(42, 281)] = (10.97f, 10.04f), [(255, 282)] = (10.96f, 9.2f),
        [(42, 331)] = (10.97f, 10.29f), [(255, 332)] = (10.96f, 9.53f),
        [(42, 381)] = (10.95f, 10.74f), [(255, 382)] = (10.93f, 9.75f),
        // ARC-UI-4716: the kit's own follower plate (fixture.follower_plate) puts the sockets where the original art has them (the dome's centre in art 825, ring_kit.ORIGINAL_DOME), not where the HD pack's frame did.
        [(155, 55)] = (11.42f, 11.17f), [(253, 55)] = (11.42f, 11.17f),
    };

    /// <summary>
    /// ARC-UI-3182: the centre of the black socket the character sheet's page master (skills, disciplines, spells) carries for each round button, in the page's units (<c>tools/steamwoven_ui/sheet/page_sockets.py</c> fits a disc to each and checks this table; it
    /// is the page masters of ARC-UI-2929, the skill groups and technologies 302 to 313 the original's own places, ARC-UI-6095, ARC-UI-6096). The kit's face stands in that socket, not where the old art's dome stood: the table's dome centres (<see cref="Parts"/>) lie up to 0.5 units from it on the colleges. Without it a face
    /// sat off its socket by that rest plus the pixel snap of its node.
    /// </summary>
    private static readonly Dictionary<int, (float X, float Y)> PageSockets = new()
    {
        [11] = (25.03f, 26.87f),
        [38] = (74.96f, 26.82f),
        [44] = (49.97f, 26.83f),
        [50] = (124.95f, 26.84f),
        [56] = (173.94f, 26.85f),
        [62] = (37.03f, 51.83f),
        [68] = (61.99f, 51.82f),
        [74] = (86.98f, 51.83f),
        [80] = (160.94f, 51.79f),
        [86] = (149.98f, 26.85f),
        [92] = (99.96f, 26.82f),
        [98] = (198.99f, 26.85f),
        [104] = (111.98f, 51.83f),
        [110] = (135.94f, 51.81f),
        [116] = (185.96f, 51.82f),
        [122] = (210.97f, 51.82f),
        [302] = (37.09f, 33.18f),
        [303] = (91.45f, 33.00f),
        [304] = (146.80f, 33.09f),
        [305] = (200.65f, 33.20f),
        [306] = (23.85f, 22.08f),
        [307] = (49.41f, 43.95f),
        [308] = (77.62f, 22.12f),
        [309] = (103.79f, 42.96f),
        [310] = (131.61f, 21.99f),
        [311] = (158.05f, 43.93f),
        [312] = (186.90f, 21.99f),
        [313] = (213.55f, 43.90f),
    };

    /// <summary>
    /// How far, in units, the kit's face of <paramref name="art"/> at the table position (<paramref name="x"/>, <paramref name="y"/>) moves so that its centre is the centre of the socket it stands in: nothing for a part that stands in no socket,
    /// and nothing for a cycle button at a position with no socket here. A sheet page's button moves to its socket of the page master, and so do the skills page's plus and minus (624, 625; ARC-UI-5666), row by row.
    /// </summary>
    public static (float X, float Y) SocketShift(int art, float x, float y)
    {
        if (PageSockets.TryGetValue(art, out var page) && Of(art) is { } pagePart) return (page.X - x - pagePart.Cx, page.Y - y - pagePart.Cy);
        if (art is AreaCharacterSheetPagesLayout.SkillPlusArt or AreaCharacterSheetPagesLayout.SkillMinusArt && Of(art) is { } sign)
        {
            // ARC-UI-5666: the skills page's plus and minus stand in the sockets of the page master, one of each to a row.
            var row = (int)MathF.Round((y - AreaCharacterSheetPagesLayout.SkillPlus(0).Y) / (AreaCharacterSheetPagesLayout.SkillPlus(1).Y - AreaCharacterSheetPagesLayout.SkillPlus(0).Y));
            var hole = AreaSheetPlainDomes.Socket(row, art == AreaCharacterSheetPagesLayout.SkillPlusArt);
            return (hole.X - x - sign.Cx, hole.Y - y - sign.Cy);
        }
        if (!IsSocketDome(art) || Of(art) is not { } part) return (0f, 0f);
        if (art < 757) return (MarkerSocket.X - part.Cx, MarkerSocket.Y - part.Cy);
        return CycleSockets.TryGetValue(((int)MathF.Round(x), (int)MathF.Round(y)), out var socket) ? (socket.X - part.Cx, socket.Y - part.Cy) : (0f, 0f);
    }

    /// <summary>The arts that have a round part, in order.</summary>
    public static IReadOnlyList<int> ArtNumbers { get; } = [.. Parts.Keys.Order()];

    /// <summary>The round part of <paramref name="art"/>, or null (not a round part: the art is drawn as it is).</summary>
    public static Part? Of(int art) => Parts.TryGetValue(art, out var part) ? OwnShadows.TryGetValue(art, out var own) ? part with { Own = own } : part : null;

    /// <summary>
    /// The share of the point (<paramref name="x"/>, <paramref name="y"/>) of the art, in units from its top-left corner, that the cut keeps (0 outside the circle, 1 inside), the edge one device pixel wide centred on the circle
    /// (<paramref name="pixel"/> is the size of a device pixel in units). The shader <see cref="Shader"/> computes the same.
    /// </summary>
    public static float Coverage(Part part, float x, float y, float pixel)
    {
        return part.Uncut ? 1f : CutCoverage(part, x, y, pixel);
    }

    // The circle's own share, the shadow's complement even for an uncut part (its shadow lies where the circle is not).
    private static float CutCoverage(Part part, float x, float y, float pixel)
    {
        var d = MathF.Sqrt((x - part.Cx) * (x - part.Cx) + (y - part.Cy) * (y - part.Cy)) - part.CutRadius;
        return Math.Clamp(.5f - d / Math.Max(pixel, 1e-4f), 0f, 1f);
    }

    /// <summary>
    /// The opacity of the shadow's black at the point (<paramref name="x"/>, <paramref name="y"/>) of the art's units: the disc moved by <see cref="Part.ShadowOffset"/> down and right, blurred (the edge a logistic of the distance with the slope of a
    /// Gaussian of sigma <see cref="Part.ShadowSigma"/>), times <see cref="Part.ShadowOpacity"/>, and nothing where the part itself is (a button covers it): the cut's complement.
    /// </summary>
    public static float ShadowAt(Part part, float x, float y, float pixel)
    {
        if (part.Shadowless) return 0f;
        var moved = MathF.Sqrt((x - part.Cx - part.ShadowOffset) * (x - part.Cx - part.ShadowOffset) + (y - part.Cy - part.ShadowOffset) * (y - part.Cy - part.ShadowOffset)) - part.CutRadius;
        var edge = 1f / (1f + MathF.Exp(1.702f * moved / part.ShadowSigma));
        return part.ShadowOpacity * edge * (1f - CutCoverage(part, x, y, pixel));
    }

    /// <summary>
    /// The canvas shader of a round part: <c>mode</c> 0 cuts the texture drawn over the node (the node is the art's rectangle, <c>unit_size</c> its size in units), <c>mode</c> 1 draws the shadow on a node of the art's rectangle grown by
    /// <see cref="Part.ShadowReach"/> on every side (<c>origin</c> the art's corner inside it). The numbers are those of <see cref="Coverage"/> and <see cref="ShadowAt"/>. The blend is premultiplied alpha, as the character sheet's views are (<c>AreaArtTextDraw.Prepare</c>) and as the textures of their arts are made (<c>InterfaceHd.Texture(..., premultipliedAlpha: true)</c>): the cut scales the colour with the alpha, and the shadow's black is the colour 0 with its opacity. <c>straight</c> 1 (ARC-UI-3320: a kit face, a straight-alpha PNG) premultiplies the sampled colour first, so the face's own one-pixel edge blends as an art's does.
    /// </summary>
    public const string Shader = """
        shader_type canvas_item;
        render_mode blend_premul_alpha;
        uniform float mode = 0.0;
        uniform float straight = 0.0;
        uniform vec2 unit_size = vec2(1.0);
        uniform vec2 origin = vec2(0.0);
        uniform vec3 disc = vec3(0.0, 0.0, 1.0);
        uniform vec2 shadow = vec2(0.0);
        uniform vec2 shadow_shape = vec2(1.0, 0.0);
        void fragment() {
            vec2 p = UV * unit_size - origin;
            vec2 w = fwidth(p);
            float pixel = max(max(w.x, w.y), 0.0001);
            float d = length(p - disc.xy) - disc.z;
            float keep = clamp(0.5 - d / pixel, 0.0, 1.0);
            if (mode < 0.5) {
                if (straight > 0.5) COLOR.rgb *= COLOR.a;
                COLOR *= keep;
            } else {
                float moved = length(p - disc.xy - shadow) - disc.z;
                float edge = 1.0 / (1.0 + exp(1.702 * moved / shadow_shape.x));
                COLOR = vec4(0.0, 0.0, 0.0, shadow_shape.y * edge * (1.0 - keep));
            }
        }
        """;
}
