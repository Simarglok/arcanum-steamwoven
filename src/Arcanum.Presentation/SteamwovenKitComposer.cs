using Arcanum.Data.Written;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Steamwoven;
using Arcanum.Simulation.Technology;
using Arcanum.World;

namespace Arcanum.Presentation;

/// <summary>One kit part to draw: the part, the device rectangle it fills, the part of that rectangle that lies inside the window (a part beyond the edge is clipped), and whether the draw is exact (the baked pixels
/// are the device pixels: sampled nearest, SWI-LAY-5) or scaled (sampled linear). <paramref name="Place"/> is set for a part that stands between device pixels (the rings of the bottom strip and its lamp's housing: a whole pixel would put them up to
/// 0.4 of an original unit off the original's place): where it is drawn, with <paramref name="Rect"/> as its whole-pixel bounds. (ARC-UI-5939)</summary>
public readonly record struct SteamwovenKitDraw(string PartId, PixelRect Rect, PixelRect Clip, bool Exact, SteamwovenKitPlace? Place = null);

/// <summary>A rectangle in device pixels with its fractions.</summary>
public readonly record struct SteamwovenKitPlace(double X, double Y, double Width, double Height);

/// <summary>What a composer returns: the plan, or null with the ids of the parts that were missing or the wrong size, so the caller falls back to the HD pack's frame (the Legacy art where the pack lacks it, SWI-RUN-3).</summary>
public sealed record SteamwovenKitResult<T>(T? Value, IReadOnlyList<string> Missing) where T : class
{
    public bool Complete => Value is not null;
}

/// <summary>A hardware layer of a strip: the part and where its top left lies, in master pixels from the strip's top left. A <c>Button</c> (the top left of the art of the round button (39 units; 23 for the top strip's two, ARC-UI-4390) the layer is the setting of,
/// original units from the strip's corner) anchors the layer to that button instead (ARC-UI-4226; ARC-UI-5407: a hotkey slot's frame to its slot): the layer keeps the size its grid position gives (so a baked step is laid 1:1) and is placed so that the centre of its opening
/// (<see cref="SteamwovenKitComposer.RingOpeningX"/>, <see cref="SteamwovenKitComposer.RingOpeningY"/> master px in the part) stands on the centre of the button as the viewer draws it, the button's top left rounded to whole pixels as the
/// engine snaps it: what is left of the centring is the opening's fraction of a device pixel, at most half a pixel. A <c>Disc</c> (ARC-UI-4391) is where the visible dome of the button stands against the centre of its art, original units (the menu strips'
/// two buttons are the pack's frames, whose dome is up and left of their art's middle): the opening is put on the dome instead of the art's middle.</summary>
public readonly record struct SteamwovenKitLayer(string Part, int MasterX, int MasterY, (double X, double Y)? Button = null, (double X, double Y)? Disc = null);

/// <summary>The parts one strip is composed of: the strip art and the hardware layers over it (SWI-LAY-12). A strip is drawn from the kit only when every one of them is in the set. ARC-UI-5347: <paramref name="ShadowLeft"/> and <paramref name="ShadowRight"/> are the end caps
/// whose soft shadow, and nothing of their brass, falls on the world outside the strip's ends (the owner's decision); they are optional: without them the strip is drawn without the shadow.</summary>
public sealed record SteamwovenKitStripSpec(string Board, string? ShadowLeft, string? ShadowRight, IReadOnlyList<SteamwovenKitLayer> Layers);

/// <summary>The kit window backgrounds a window mode is made of, left to right: part id and master width; the master height is the zone's, 1440 px. The widths add up to the composition's 2880 px (SWI-BDR-3, SWI-BDR-5).</summary>
public sealed record SteamwovenKitWindowSpec(IReadOnlyList<(string Part, int MasterWidth)> Pieces);

/// <summary>A doll cover of the loot window from the kit: its part and master size (the zone's master pixels).</summary>
public sealed record SteamwovenKitCover(string Part, int MasterWidth, int MasterHeight);

/// <summary>A document the kit lays over a window's background in place of an original panel art: its part and master size (the zone's master pixels, 3.6 per original unit).</summary>
public sealed record SteamwovenKitSheetSpec(string Part, int MasterWidth, int MasterHeight);

/// <summary>The windows whose kit background the viewer composes (ARC-UI-2461). Every other window keeps the HD pack's frame (the Legacy art where the pack lacks it) until its own integration issue lands (AC4).</summary>
public enum SteamwovenKitWindow
{
    Inventory,
    Loot,
    Character,
    Logbook,
    Reading,
    WorldMap,
    Schematic,
    /// <summary>The barter window (census G03, mode 1) with the merchant's plain background (art 235): <c>backdrop.barter</c> 1290 + <c>backdrop.inventor</c> 1590 (ARC-UI-3033).</summary>
    Barter,
    /// <summary>The barter window while the merchant is a follower with the cycle buttons (art 825): <c>backdrop.barter_follower</c> 1290 + <c>backdrop.inventor</c> 1590 (ARC-UI-3033).</summary>
    BarterFollower,
}

/// <summary>A part a window draws over its kit background where its content lies (the doll views, the doll covers), sized in master pixels: the window draws it at its unit position in the unit scale of its frame (ARC-UI-3033). The part is
/// used only when the set holds it at the table's size; else the window keeps its own art for that overlay.</summary>
public sealed record SteamwovenKitOverlay(string Part, int MasterWidth, int MasterHeight)
{
    /// <summary>The overlay's size in original UI units: a unit is 3.6 master pixels (<see cref="SteamwovenGrid"/>).</summary>
    public double UnitWidth => MasterWidth / 3.6;

    public double UnitHeight => MasterHeight / 3.6;
}

/// <summary>The two-strip screens whose kit parts the viewer composes (ARC-UI-3038, ARC-UI-3039, ARC-UI-3040, ARC-UI-3041).</summary>
public enum SteamwovenKitScreen
{
    /// <summary>The save and load windows (census M05, M06): <c>board.charcreatetopbar</c>, <c>backdrop.saveloadbackground</c> (art 745), <c>board.charcreatebottombar</c> (ARC-UI-3038).</summary>
    SaveLoad,
    /// <summary>The pre-made character browser (census M07, BD-G): <c>board.charcreatetopbar</c>, <c>backdrop.pregencharacterbase</c> (art 766), <c>board.charcreatebottombar</c> (ARC-UI-3039).</summary>
    PremadeBrowser,
    /// <summary>The new character screen (census M08, BD-G): <c>board.charcreatetopbar</c>, <c>backdrop.createcharacterbase</c> (art 765), <c>board.charcreatebottombar</c> (ARC-UI-3040).</summary>
    NewCharacter,
    /// <summary>The creation editor (census M09, BD-B): <c>board.charcreatetopbar</c>, the kit background of the character sheet window (<see cref="SteamwovenKitWindow.Character"/>, <c>backdrop.char_maint</c>, art 22), <c>board.charcreatebottombar</c> (ARC-UI-3041).</summary>
    CharacterEditor,
    /// <summary>The opening shop (census M10, BD-A): <c>board.charcreatetopbar</c>, the kit background of the barter window (<see cref="SteamwovenKitWindow.Barter"/>, or <see cref="SteamwovenKitWindow.BarterFollower"/> for a follower merchant: the merchant's side <c>backdrop.barter</c>
    /// and <c>backdrop.inventor</c>), <c>board.charcreatebottombar</c> (ARC-UI-3041).</summary>
    OpeningShop,
}

/// <summary>The kit parts a two-strip screen's 800 × 600 plate is made of, top to bottom: the top strip (the strip art, 2880 px wide), the body background (2880 × 1440, SWI-BDR-3) and the bottom strip. <paramref name="OwnArts"/> are the
/// original arts the screen draws itself for the same places (the two strips and the body): none of them is drawn while the kit has the whole screen (ARC-UI-3038 AC2).</summary>
/// <remarks>ARC-UI-3041 (census M09, M10): a screen whose body is a game window (the creation editor's sheet, the opening shop's barter window) names <paramref name="BodyWindow"/> and has no <paramref name="Body"/> part of its own: its body is that
/// window's kit background (<see cref="SteamwovenKitTable.Windows"/>, 2880 × 1440 over its pieces) laid in the plate's 800 × 400 body.</remarks>
/// <remarks>ARC-UI-3260 (slice 2 of the hardware batch): <paramref name="TopLayers"/> and <paramref name="BottomLayers"/> are the hardware parts laid over the two strips (master positions from the strip's top left, in its master height 150 or 570),
/// scaled with the strip into its rectangle; every one of them must be in the set or the whole screen is missing (a half-drawn strip never happens).</remarks>
public sealed record SteamwovenKitScreenSpec(string TopStrip, string? Body, string BottomStrip, IReadOnlyList<int> OwnArts, SteamwovenKitWindow? BodyWindow = null,
    IReadOnlyList<SteamwovenKitLayer>? TopLayers = null, IReadOnlyList<SteamwovenKitLayer>? BottomLayers = null);

/// <summary>The three kit parts of a two-strip screen in device pixels (the window's, from the plate's place): the strips scaled into the family's 41 and 159 units, the body exactly the 800 × 400 body.</summary>
/// <remarks>ARC-UI-3041: <paramref name="Body"/> is the body's (first) piece; a body that is a two-piece window background (the barter window) has its other pieces in <paramref name="MoreBody"/>, left to right, each the body's height.
/// ARC-UI-3260: <paramref name="Layers"/> are the hardware parts over the strips (the top strip's, then the bottom strip's, each in its draw order), drawn after the three parts and clipped to their strip.</remarks>
public sealed record SteamwovenKitScreenPlan(SteamwovenKitDraw Top, SteamwovenKitDraw Body, SteamwovenKitDraw Bottom, IReadOnlyList<SteamwovenKitDraw>? MoreBody = null, IReadOnlyList<SteamwovenKitDraw>? Layers = null)
{
    /// <summary>Every piece of the body, left to right.</summary>
    public IReadOnlyList<SteamwovenKitDraw> BodyPieces => [Body, .. MoreBody ?? []];

    /// <summary>The strips and the body (the backdrop), without the hardware layers.</summary>
    public IReadOnlyList<SteamwovenKitDraw> Draws => [Top, .. BodyPieces, Bottom];

    /// <summary>Everything the screen draws from the kit in draw order: <see cref="Draws"/>, then the hardware layers over the strips.</summary>
    public IReadOnlyList<SteamwovenKitDraw> AllDraws => [.. Draws, .. Layers ?? []];
}

/// <summary>
/// ARC-UI-2461: what the kit is made of at run time, keyed by the original's art numbers and the interface modes (the baked manifest names parts, the viewer knows arts and windows; the census rows are the source,
/// <c>tools/steamwoven_ui/kit.json</c> holds the same ids and art numbers). The hardware layers of the two HUD strips are the hardware batch's ([#2481](https://github.com/Simarglok/arcanum-steamwoven/issues/2481), ARC-UI-2481)
/// and fill <see cref="Strips"/>; the other strips of the interface have their art only until their own slice.
/// </summary>
public static class SteamwovenKitTable
{
    public const int CompositionMasterWidth = 2880, ZoneMasterHeight = 1440, FullScreenMasterHeight = 2160;

    /// <summary>The master width of an end cap (<c>tools/steamwoven_ui/kit/build_kit.py</c>, <c>CAP_WIDTH</c>) and of the soft shadow on its outer side; the rest, on the strip's side, is the brass bar the viewer does not draw (ARC-UI-5347).</summary>
    public const int CapMasterWidth = 72, CapShadowMasterWidth = 48;

    /// <summary>
    /// The four rivets of the top strips' iron ends, on the play screen's strip and on the menu screens' alike: each its own part, because the original's stand in different light (the left end's lower one in shade, the right end's lower one with a
    /// full glint), with its middle at the original's place in units from the strip's corner (<see cref="SteamwovenKitLayer.Button"/>). They are drawn between device pixels, at <see cref="SteamwovenKitDraw.Place"/>. (ARC-UI-5885, ARC-UI-6168)
    /// </summary>
    public static IReadOnlyList<SteamwovenKitLayer> TopRivets { get; } =
    [
        new("hardware.hud_top_rivet_left", 850, 2, (240.2, 4.0)), new("hardware.hud_top_rivet_shade", 784, 107, (222.0, 33.4)),
        new("hardware.hud_top_rivet_right", 1990, 2, (556.9, 4.2)), new("hardware.hud_top_rivet", 2053, 113, (574.3, 34.9))
    ];

    /// <summary>True for the parts of <see cref="TopRivets"/>.</summary>
    public static bool IsTopRivet(string part) => part.StartsWith("hardware.hud_top_rivet", StringComparison.Ordinal);

    /// <summary>The strip art and the hardware layers over it (kit.json: <c>board.inttop</c> art 185, <c>board.intbotom</c> art 184; ARC-UI-2481: the layers are the <c>hardware.hud_*</c> parts at the master positions of
    /// <c>tools/steamwoven_ui/strips/hardware_build.py</c>'s placements, in its draw order; a part that repeats is one baked file laid at several places). ARC-UI-4226: the four <c>hardware.hud_ring</c> layers are anchored to their buttons (the top left of each button's art in original units), see <see cref="SteamwovenKitLayer"/>.
    /// ARC-UI-5407: the ten <c>hardware.hud_slot</c> frames are anchored to their hotkey slots the same way. The bottom strip's rings and its lamp's housing are drawn between device pixels, at <see cref="SteamwovenKitDraw.Place"/>, by the layer of the round buttons.</summary>
    public static IReadOnlyDictionary<AreaBarStrip, SteamwovenKitStripSpec> Strips { get; } = new Dictionary<AreaBarStrip, SteamwovenKitStripSpec>
    {
        [AreaBarStrip.Top] = new("board.inttop", "cap.top_strip_left", "cap.top_strip_right",
        [
            new("hardware.hud_plate_left", 0, 0), new("hardware.hud_plate_right", 1938, 0), new("hardware.hud_top_ring", 552, 18, (157.0, 9.0)), new("hardware.hud_top_ring", 2160, 18, (605.0, 9.0)),
            new("hardware.hud_top_clock", 2322, 6), new("hardware.hud_top_infinity", 672, 12), new("hardware.hud_top_hourglass", 2076, 0), .. TopRivets
        ]),
        [AreaBarStrip.Bottom] = new("board.intbotom", "cap.bottom_strip_left", "cap.bottom_strip_right",
        [
            new("hardware.hud_vial", 0, 6), new("hardware.hud_vial_r", 2664, 6), new("hardware.hud_cylinder", 588, 204), new("hardware.hud_cylinder_r", 2190, 204), new("hardware.hud_wires", 1392, 0),
            new("hardware.hud_ring", 282, 30, (86.0, 16.0)), new("hardware.hud_ring", 2466, 30, (693.0, 15.0)), new("hardware.hud_ring", 2310, 168, (649.0, 53.0)), new("hardware.hud_ring", 2466, 324, (693.0, 98.0)), new("hardware.hud_dial", 576, 0),
            new("hardware.hud_gem", 2184, 6), new("hardware.hud_slot", 702, 0, HotkeySlot(0)), new("hardware.hud_slot", 840, 0, HotkeySlot(1)), new("hardware.hud_slot", 984, 0, HotkeySlot(2)), new("hardware.hud_slot", 1128, 0, HotkeySlot(3)),
            new("hardware.hud_slot", 1266, 0, HotkeySlot(4)), new("hardware.hud_slot", 1500, 0, HotkeySlot(5)), new("hardware.hud_slot", 1638, 0, HotkeySlot(6)), new("hardware.hud_slot", 1776, 0, HotkeySlot(7)), new("hardware.hud_slot", 1914, 0, HotkeySlot(8)),
            new("hardware.hud_slot", 2052, 0, HotkeySlot(9))
        ]),
    };

    /// <summary>The kit's sky of the clock window by the art each replaces: the day strip 207 and the eight nights 208 to 215, cuts of one landscape (<c>tools/steamwoven_ui/strips/clock_fresco.py</c>), with their size in master pixels. They are not of one scale with
    /// the window (3.594 and 3.609 px a unit across), so each is drawn over its art's own units. (ARC-UI-5885)</summary>
    public static IReadOnlyDictionary<int, (string Part, int MasterWidth, int MasterHeight)> ClockSky { get; } = Enumerable.Range(1, 8)
        .Select(moon => (Art: AreaClockLayout.StripArt + moon, Sky: ($"gauge.clk_moon{moon}", 462, 102))).Prepend((Art: AreaClockLayout.StripArt, Sky: ("gauge.clk_timestrip", 1380, 102)))
        .ToDictionary(entry => entry.Art, entry => entry.Sky);

    /// <summary>ARC-UI-5805: the lit sections of the experience strip (arts 773 to 782, in the order of <see cref="AreaExperienceStripLayout.Rows"/>): the part, where its top left lies in the bottom strip and its size, master pixels. A part is a clear
    /// layer over the strip's own unlit unit (in <c>hardware.hud_dial</c>): the burning tube and its light, no ground of its own (<c>tools/steamwoven_ui/strips/gauge_kit.py</c>, <c>lit_section</c>, which holds the same places).</summary>
    public static IReadOnlyDictionary<int, (string Part, int MasterX, int MasterY, int MasterWidth, int MasterHeight)> ExperienceSections { get; } = new Dictionary<int, (string, int, int, int, int)>
    {
        [773] = ("gauge.xp_pip1", 762, 132, 138, 36), [774] = ("gauge.xp_pip2", 894, 132, 138, 36), [775] = ("gauge.xp_pip3", 1032, 132, 144, 36), [776] = ("gauge.xp_pip4", 1176, 132, 138, 36), [777] = ("gauge.xp_pip5", 1314, 132, 138, 36),
        [778] = ("gauge.xp_pip6", 1452, 132, 132, 36), [779] = ("gauge.xp_pip7", 1578, 132, 138, 36), [780] = ("gauge.xp_pip8", 1722, 132, 138, 36), [781] = ("gauge.xp_pip9", 1860, 132, 138, 36), [782] = ("gauge.xp_pip10", 1998, 132, 138, 36),
    };

    /// <summary>ARC-UI-5407: where the 32-unit hotkey slot <paramref name="entry"/> stands in the bottom strip, original units: the anchor of its frame.</summary>
    private static (double X, double Y) HotkeySlot(int entry) => (HotkeyBarRules.SlotX[entry], HotkeyBarRules.SlotTop);

    /// <summary>The covered windows (census G01 and G17, G05, G11, G12, G15): inventory 1290 + 1590 (the paper doll 223 and the inventory 221), the character sheet, the logbook 594 + 2286 (264 and 260), the map frame and the schematic base.</summary>
    public static IReadOnlyDictionary<SteamwovenKitWindow, SteamwovenKitWindowSpec> Windows { get; } = new Dictionary<SteamwovenKitWindow, SteamwovenKitWindowSpec>
    {
        [SteamwovenKitWindow.Inventory] = new([("backdrop.pdoll", 1290), ("backdrop.inventor", 1590)]),
        // ARC-UI-3032 (census G02, G04): the loot window with the body's doll, the steal window and See Contents share the left half 234 (the loot art) and the inventory's right half 221.
        [SteamwovenKitWindow.Loot] = new([("backdrop.loot", 1290), ("backdrop.inventor", 1590)]),
        [SteamwovenKitWindow.Character] = new([("backdrop.char_maint", 2880)]),
        [SteamwovenKitWindow.Logbook] = new([("backdrop.logbooks_side", 594), ("backdrop.book_main", 2286)]),
        [SteamwovenKitWindow.Reading] = new([("backdrop.writensidebar", 474), ("backdrop.readingdesk", 2406)]),
        [SteamwovenKitWindow.WorldMap] = new([("backdrop.mapmain", 2880)]),
        [SteamwovenKitWindow.Schematic] = new([("backdrop.schematic_base", 2880)]),
        // ARC-UI-3033 (G03): the barter window, the merchant's side 1290 (art 235, or 825 with the follower's cycle buttons) and the hero's inventory 1590 (art 221).
        [SteamwovenKitWindow.Barter] = new([("backdrop.barter", 1290), ("backdrop.inventor", 1590)]),
        [SteamwovenKitWindow.BarterFollower] = new([("backdrop.barter_follower", 1290), ("backdrop.inventor", 1590)]),
    };

    /// <summary>ARC-UI-3033: the merchant's doll view (art 337, 1290 × 876 master px: it replaces the merchant's grid from y 157 units to the zone's foot) and the hero's doll cover (art 341, 1230 × 1440, over the pack at x 361 units).</summary>
    public static SteamwovenKitOverlay BarterDoll { get; } = new("backdrop.barter_pd", 1290, 876);

    public static SteamwovenKitOverlay HeroDollCover { get; } = new("backdrop.pd_cover4inven", 1230, 1440);

    /// <summary>The overlays a kit window's content draws over its background; they stay resident with it (SWI-RUN-5).</summary>
    public static IReadOnlyList<SteamwovenKitOverlay> OverlaysOf(SteamwovenKitWindow window) =>
        window is SteamwovenKitWindow.Barter or SteamwovenKitWindow.BarterFollower ? BarterOverlays : [];

    private static readonly SteamwovenKitOverlay[] BarterOverlays = [BarterDoll, HeroDollCover];

    /// <summary>The doll covers the loot window lays over its background (census G02, G04; kit.json <c>backdrop.loot_pd</c> art 349 and <c>backdrop.pd_cover4inven</c> art 341): the art number it replaces, the part, the part's master size
    /// (the window draws it at the place of the art it replaces, <see cref="AreaLootArtLayout.DollView"/> and <see cref="AreaHeroDollToggle.Cover"/>). A cover the set lacks
    /// or holds at another size leaves the original art in its place; the background is not held back by it.</summary>
    public static IReadOnlyDictionary<int, SteamwovenKitCover> Covers { get; } = new Dictionary<int, SteamwovenKitCover>
    {
        [AreaLootArtLayout.DollViewArt] = new("backdrop.loot_pd", 1290, 960),
        [AreaHeroDollToggle.CoverArt] = new("backdrop.pd_cover4inven", 1230, 1440),
    };

    /// <summary>
    /// ARC-UI-3098 (owner decision 2026-11-24, option A): the required details the old window arts painted into themselves are kit parts of their own (<c>fixture.*</c> and the item grids' cell well, kit.json, <c>tools/steamwoven_ui/kit/fixtures.py</c>): part id to its size in original units. The master size is the unit size on the 6 px grid (<see cref="MasterOf"/>); the window draws the part at its place in its own units (the places are
    /// the old art's, TRD "Elements the old arts held"; a part cut from the HD pack includes its shadow, so its box is its own). A test pins the ids and sizes to kit.json.
    /// </summary>
    public static IReadOnlyDictionary<string, (int Width, int Height)> FixtureUnits { get; } = new Dictionary<string, (int, int)>
    {
        ["grid.inventory_cells"] = (32, 32), ["fixture.pack_pit"] = (332, 396), ["fixture.follower_plate"] = (140, 80), ["fixture.doll_pit"] = (350, 299), ["fixture.holder_pit_loot"] = (354, 270), ["fixture.holder_frame_loot"] = (68, 68), ["fixture.holder_dot_loot"] = (20, 20), ["fixture.panel_divider"] = (2, 400), ["fixture.panel_divider_shade"] = (1, 400), ["fixture.holder_pit_barter"] = (353, 236),
        ["fixture.name_pit"] = (245, 66), ["fixture.quote_field"] = (272, 43), ["fixture.count_pit"] = (64, 20), ["fixture.count_icons"] = (38, 118), ["fixture.weapon_frame"] = (101, 89),
        ["fixture.shield_frame"] = (101, 89), ["fixture.doll_small"] = (240, 205), ["fixture.arrange_legend"] = (68, 34), ["fixture.sheet_name_box"] = (390, 102), ["fixture.sheet_derived_box"] = (488, 128), ["fixture.align_needle"] = (245, 105), ["fixture.stat_oval"] = (80, 45),
        ["fixture.align_dial"] = (109, 111), ["fixture.health_disc"] = (87, 68), ["fixture.fatigue_disc"] = (87, 67), ["fixture.mt_ruler"] = (60, 335), ["fixture.sheet_stat_names_l"] = (50, 160), ["fixture.sheet_stat_names_r"] = (55, 160), ["fixture.sheet_dial_letters"] = (65, 25), ["fixture.schem_page"] = (533, 381),
        ["fixture.schem_channel"] = (137, 70), ["fixture.gear_hat"] = (94, 80), ["fixture.gear_scroll"] = (109, 82),
        // ARC-UI-2933, ARC-UI-4230: the schematic window's unruled sheet and its subtracting ruling, drawn by the window's layers; the old `fixture.schem_page` (the sheet with its ruling baked in) stays a manifest part (the source of the sheet's
        // cut and of the tabs' tone) but no window draws it any more.
        [SchematicPaper] = (533, 381), [SchematicGrid] = (533, 381),
    };

    /// <summary>ARC-UI-4230, layer 1 of the schematic record constructor: the window's parchment, one continuous sheet without ruling, at (193, 6) units.</summary>
    public const string SchematicPaper = "fixture.schem_paper";

    /// <summary>ARC-UI-4230, layer 3: the ruling alone as the subtracted layer (RGB the levels taken away, alpha the coverage), in the sheet's box at (193, 6) units.</summary>
    public const string SchematicGrid = "grid.schematic";

    /// <summary>ARC-UI-4230: where the sheet and its ruling are laid, in window units.</summary>
    public static (int X, int Y) SchematicSheetAt { get; } = (193, 6);

    /// <summary>ARC-UI-4230: the size of a record's picture, one of <see cref="SchematicRecords"/>, in original units (the window's record art is 295 x 225, kit.json size 1062 x 810 master px).</summary>
    public static (int Width, int Height) SchematicRecordUnits { get; } = (295, 225);

    /// <summary>
    /// ARC-UI-4230 (owner decision of 2026-12-09, option A): a record's art number to the kit part that holds its constructor layer, the record's ink as an opaque RGBA master (white = no darkening) that the window multiplies over the paper
    /// (kit.json <c>picture.*</c> rows of G15 at 1062 x 810, <c>SteamwovenKitTests</c> pins the table to them). A record whose part the set lacks is drawn from its original art as before.
    /// </summary>
    public static IReadOnlyDictionary<int, string> SchematicRecords { get; } = new Dictionary<int, string>
    {
        [366] = "picture.schm_mecharacnid", [510] = "picture.acid_scheme", [511] = "picture.animal_lure_scheme",
        [512] = "picture.animal_scent_scheme", [513] = "picture.boost_all_stats_scheme", [514] = "picture.boost_mental_faculties_scheme",
        [515] = "picture.clockwotk_decoy_scheme", [516] = "picture.cure_all_scheme", [517] = "picture.cure_poison_scheme",
        [518] = "picture.dwarven_gauntlet_scheme", [519] = "picture.electric_light_scheme", [520] = "picture.elephant_gun_scheme",
        [521] = "picture.eliteplate_schematic", [522] = "picture.energizer_scheme", [523] = "picture.explosive_grenade_scheme",
        [524] = "picture.fatigue_limiter_scheme", [525] = "picture.fatigue_restore_scheme", [526] = "picture.fine_pistol_scheme",
        [527] = "picture.fire_obstruction_scheme", [528] = "picture.flash_grenadescheme", [529] = "picture.folding_rifle_scheme",
        [530] = "picture.hallicinite_scheme", [531] = "picture.heal_accelerator_scheme", [532] = "picture.heal_lite_scheme",
        [533] = "picture.healing_jacket_scheme", [534] = "picture.hushed_pistol_scheme", [535] = "picture.intelligence_booster_scheme",
        [536] = "picture.inv_mag_hat_scheme", [537] = "picture.looking_glass_rifle_scheme", [538] = "picture.magic_detector_scheme",
        [539] = "picture.magic_detector02_scheme", [540] = "picture.mechanized_gun_scheme", [541] = "picture.perception_booster_scheme",
        [542] = "picture.poison_scheme", [543] = "picture.pure_ore_scheme", [544] = "picture.repeater_rifle_scheme",
        [545] = "picture.shocking_staff_scheme", [546] = "picture.smoke_grenade_scheme", [547] = "picture.strength_booster_scheme",
        [548] = "picture.stun_grenade_scheme", [549] = "picture.sword_of_balance_scheme", [550] = "picture.telsa_rod_scheme",
        [551] = "picture.ultralite_axe_scheme", [552] = "picture.ultralite_axe_scheme_2", [553] = "picture.ultralite_chain_mail_scheme",
        [554] = "picture.wonder_drug_scheme", [562] = "picture.blank_scheme", [569] = "picture.automaton_schem",
        [589] = "picture.bullets_scheme", [590] = "picture.charges_scheme", [591] = "picture.fuel_scheme",
        [592] = "picture.boost_all_stats_scheme", [593] = "picture.s_auto_skeleton_key", [594] = "picture.s_bear_trap",
        [595] = "picture.s_charged_ring", [596] = "picture.s_dex_booster", [597] = "picture.s_dynamite",
        [598] = "picture.s_eye_gear", [599] = "picture.s_spike_trap", [600] = "picture.s_trap_springer",
        [618] = "picture.hushed_revolver_schem", [619] = "picture.helmet_of_vision_schem", [621] = "picture.revolver_schem",
        [622] = "picture.crude_flintlock_schem", [657] = "picture.schemtitle_chemical", [658] = "picture.schemtitle_electric",
        [659] = "picture.schemtitle_explosive", [660] = "picture.schemtitle_gunsmith", [661] = "picture.schemtitle_herbal",
        [662] = "picture.schemtitle_mechanical", [663] = "picture.schemtitle_smithy", [664] = "picture.schemtitle_threu",
        [689] = "picture.s_wheel_clan_spectacles", [690] = "picture.s_invigorator", [691] = "picture.s_reanimator",
        [692] = "picture.s_clockwork_physician", [693] = "picture.s_miracle_cure", [694] = "picture.s_mental_inhibitor",
        [695] = "picture.s_necromizer", [696] = "picture.s_fortifier", [697] = "picture.s_sleep_aid",
        [698] = "picture.s_potion_of_paralysis", [699] = "picture.s_charged_sword", [700] = "picture.s_flow_disruptor",
        [701] = "picture.s_tesla_gun", [702] = "picture.s_bellringer", [703] = "picture.s_electro_armor",
        [704] = "picture.s_pyrotechnic_bow", [705] = "picture.s_knock_out_gas", [706] = "picture.s_hallucination_grenade",
        [707] = "picture.s_electrocution_grenade", [708] = "picture.s_grenade_launcher", [709] = "picture.s_time_bomb",
        [710] = "picture.s_concussion_grenade", [711] = "picture.s_paralysis_grenade", [712] = "picture.s_mustard_gas_grenade",
        [713] = "picture.s_plastique", [714] = "picture.s_detonator", [715] = "picture.s_acid_gun",
        [716] = "picture.s_charged_accelerator_gun", [717] = "picture.s_pyrotechnic_gun", [718] = "picture.s_blade_launcher",
        [719] = "picture.s_high_velocity_pistol", [720] = "picture.s_schrecks_pistol", [721] = "picture.s_bronwycks_gun",
        [722] = "picture.s_long_range_pistol", [723] = "picture.s_tranquilizer_gun", [724] = "picture.machinedplate_schematic",
        [725] = "picture.s_compound_bow", [726] = "picture.s_envenomed_bow", [727] = "picture.s_medical_arachnid",
        [728] = "picture.s_illuminated_decoy", [729] = "picture.s_explosive_decoy", [730] = "picture.s_automaton_gunner",
        [731] = "picture.s_goggled_helmet", [732] = "picture.s_envenomed_sword", [733] = "picture.s_envenomed_axe",
        [734] = "picture.s_miners_helmet", [735] = "picture.s_pyrotechnic_axe", [736] = "picture.s_rifled_cannon",
        [737] = "picture.s_mechanical_dagger", [738] = "picture.s_elixir_of_hypnotic_suggestion", [739] = "picture.s_brain_builder",
        [740] = "picture.s_muscle_maker", [741] = "picture.s_flame_thrower", [742] = "picture.s_charges",
        [743] = "picture.s_hand_cannon", [767] = "picture.s_drochs_warbringer", [768] = "picture.s_vivifier",
        [769] = "picture.s_vendigrothian_war_guantlets", [789] = "picture.s_charged_axe", [790] = "picture.s_noise_maker_decoy",
        [807] = "picture.iron_clan_key_schematic", [821] = "picture.molitov_schematic",
    };

    /// <summary>
    /// ARC-UI-4632: the device pixel columns (from the window's left edge) that the divider's dark column (art 221's column 0, one unit from x 358) covers at <paramref name="scale"/> device pixels a unit, each with the share of the shade it takes:
    /// its area of the pixel, so the outer columns are fainter as the original's are. At 1.5 to 2 (1920 x 1080) the original shows one full column and no faint one beside it, so there the one pixel that holds x 358.6 takes the whole shade.
    /// </summary>
    public static IReadOnlyList<(int Pixel, float Cover)> DividerShadeColumns(float scale)
    {
        if (scale is > 1.5f and < 2f) return [((int)MathF.Floor(358.6f * scale), 1f)];
        float from = 358f * scale, to = from + scale;
        List<(int, float)> columns = [];
        for (var pixel = (int)MathF.Floor(from); pixel < to; pixel++)
        {
            var cover = MathF.Min(to, pixel + 1) - MathF.Max(from, pixel);
            if (cover > 0.001f) columns.Add((pixel, cover));
        }
        return columns;
    }

    /// <summary>The master pixels of a length in original units: units x 3.6 on the 6 px grid, halves up (the census' rule, <c>kit_check.snap</c>).</summary>
    public static int MasterOf(int units) => 6 * ((6 * units + 5) / 10);

    /// <summary>ARC-UI-5414: the parts of the hero's doll that the original's doll cover (art 341) paints into itself; the kit's cover is plain wood.</summary>
    private static readonly string[] HeroDollIds = ["fixture.name_pit", "fixture.doll_pit", "fixture.weapon_frame", "fixture.shield_frame"];

    /// <summary>ARC-UI-5414: the left and right edge, in window units, between which the doll cover's parts are drawn: the original's art 341 starts at 361 and is 341 wide, and cuts the doll frame's left curl there.</summary>
    public const int HeroDollLeft = 361, HeroDollRight = 702;

    /// <summary>ARC-UI-5442: the window unit where the hero's doll cover ends: art 341 is opaque in every row up to column 697, and its last four columns (698 to 701) hold only the doll frame's right curl. The kit's cover is
    /// plain wood 341.7 units wide, so it is cut here and the counter signs and the arrange legend show the original's columns; the curl is the doll frame's own part (to <see cref="HeroDollRight"/>).</summary>
    public const int HeroDollCoverRight = 698;

    /// <summary>ARC-UI-5442: the width in units at which a kit cover laid for art <paramref name="art"/> at <paramref name="x"/> is drawn: the hero's doll cover ends at <see cref="HeroDollCoverRight"/>, every other one keeps its own width.</summary>
    public static double CoverWidth(int art, double x, double width) => art == AreaHeroDollToggle.CoverArt ? Math.Min(width, HeroDollCoverRight - x) : width;

    /// <summary>ARC-UI-5452: the window unit where the merchant's doll cover begins: the first six rows of art 337 (laid at y 157) are transparent, so the quote field's lower rim, which arts 235 and 825 paint there, stays in sight. The kit's cover is
    /// plain wood from its first row, so it is cut here; the merchant's pit (<c>fixture.holder_pit_barter</c>, from y 163) stays covered. Art 349, the loot and steal windows' cover, is opaque from its first row and is not cut.</summary>
    public const int BarterDollCoverTop = 163;

    /// <summary>ARC-UI-5452: how many units at the top of a kit cover laid for art <paramref name="art"/> at <paramref name="y"/> are left out: the merchant's doll cover begins at <see cref="BarterDollCoverTop"/>, every other one at its own top.</summary>
    public static double CoverSkip(int art, double y) => art == AreaBarterArtLayout.DollViewArt ? Math.Max(0, BarterDollCoverTop - y) : 0;

    /// <summary>
    /// ARC-UI-5414: the hero's doll parts of the loot, steal, See Contents and barter windows and their corners in window units, in draw order: with the hero's toggle on the doll the four parts of the own window at the places art 341 paints them
    /// (measured against art 223: the doll and its corner frames 348 units right, the weight plate 291 right and 3 down: 404, 24; 356, 101; 369, 311; 594, 311); with it on the bag none. The fractions of the weight
    /// plate take back how far that part's own brass rim stands from the original's inside its box; the other three stand on it by themselves (ARC-UI-5443, <c>doll_rim.py</c>).
    /// </summary>
    public static IReadOnlyList<(string Id, float X, float Y)> HeroDollParts(bool heroDoll) => heroDoll ? HeroDollPlaces : [];

    /// <summary>ARC-UI-5443: the top of the full-size doll's frame and of its corner frames in window units, in the own inventory too: the original's 101 and 311 and the hair (0.15 and 0.04 unit, about half a device pixel at most, at 3840 x 2160) by which the kit's windows, whose corner
    /// is rounded to a whole device pixel, would draw their rims off the original's rows at 2560 x 1440 and 1024 x 768.</summary>
    public const float DollFrameY = 101.15f, DollCornerY = 311.04f;

    private static readonly (string Id, float X, float Y)[] HeroDollPlaces =
        [("fixture.name_pit", 403.8f, 24.2f), ("fixture.doll_pit", 356f, DollFrameY), ("fixture.weapon_frame", 369f, DollCornerY), ("fixture.shield_frame", 594f, DollCornerY)];

    /// <summary>ARC-UI-5443: the other party's doll as one part: the doll's frame with its grid and the two corner frames, with the thinner rims and the longer shadow the original's copies at 0.66 have against the hero's.</summary>
    public const string PartnerDoll = "fixture.doll_small";

    /// <summary>ARC-UI-5444: the scale at which arts 337 and 349 paint the other party's doll against the hero's.</summary>
    public const float PartnerDollScale = 0.66f;

    /// <summary>
    /// ARC-UI-5444, ARC-UI-5443: the part of the other party's doll view (the body's in the loot and steal windows, the merchant's or follower's in the barter window) and its box in window units: with that party's toggle on the doll
    /// <see cref="PartnerDoll"/>, whose frames stand where the original's covers (art 349 at y 134, art 337 at y 157) paint them, the same places in both; with it on the bag none.
    /// </summary>
    public static IReadOnlyList<(string Id, float X, float Y, float Width, float Height)> PartnerDollParts(bool partnerDoll) => partnerDoll ? PartnerDollPlaces : [];

    private static readonly (string Id, float X, float Y, float Width, float Height)[] PartnerDollPlaces = [(PartnerDoll, 60f, 176.1f, 240f, 205f)];

    /// <summary>
    /// ARC-UI-5444: the pictures art 337 paints into the corner frames, the sword on its red ground and the shield on its blue: the hover faces of the hero's stat buttons (arts 676 and 677, frame 2), which are the same pictures, at
    /// <see cref="PartnerDollScale"/>; corners in window units. Only the barter window has them (art 349's corners are black), only with the doll shown.
    /// </summary>
    public static IReadOnlyList<(int Art, float X, float Y)> PartnerDollPictures(bool partnerDoll, bool barter) => partnerDoll && barter ? PartnerDollPicturePlaces : [];

    private static readonly (int Art, float X, float Y)[] PartnerDollPicturePlaces = [(AreaStatHotSpots.WeaponArt, 75.57f, 321.55f), (AreaStatHotSpots.ArmourArt, 223.75f, 322f)];

    /// <summary>The master pixels of one original unit.</summary>
    public const float FlatFaceMaster = 3.6f;

    /// <summary>ARC-UI-5444: the frame of arts 676 and 677 whose ground is as bright as art 337's: the hover.</summary>
    public const int PartnerDollPictureFrame = 2;

    private static readonly string[] InventoryFixtures = ["grid.inventory_cells", "fixture.pack_pit", "fixture.doll_pit", "fixture.name_pit", "fixture.count_pit", "fixture.count_icons", "fixture.weapon_frame", "fixture.shield_frame", "fixture.arrange_legend", "fixture.panel_divider", "fixture.panel_divider_shade"],
        LootFixtures = ["grid.inventory_cells", "fixture.pack_pit", "fixture.holder_pit_loot", "fixture.holder_frame_loot", "fixture.holder_dot_loot", "fixture.panel_divider", "fixture.panel_divider_shade", "fixture.count_pit", "fixture.count_icons", "fixture.arrange_legend", .. HeroDollIds, PartnerDoll],
        BarterFixtures = ["grid.inventory_cells", "fixture.pack_pit", "fixture.holder_pit_barter", "fixture.holder_frame_loot", "fixture.holder_dot_loot", "fixture.quote_field", "fixture.count_pit", "fixture.count_icons", "fixture.arrange_legend", "fixture.panel_divider", "fixture.panel_divider_shade", .. HeroDollIds, PartnerDoll],
        CharacterFixtures = ["fixture.sheet_name_box", "fixture.sheet_derived_box", "fixture.stat_oval", "fixture.align_dial", "fixture.align_needle", "fixture.health_disc", "fixture.fatigue_disc", "fixture.mt_ruler", "fixture.sheet_stat_names_l", "fixture.sheet_stat_names_r", "fixture.sheet_dial_letters"],
        SchematicFixtures = [SchematicPaper, SchematicGrid, "fixture.schem_channel", "fixture.gear_hat", "fixture.gear_scroll"];

    /// <summary>
    /// ARC-UI-3321: the sheet's + and − buttons as the kit draws them (the art of <see cref="SteamwovenKitTable"/>'s manifest rows <c>plate.&lt;name&gt;</c>, made by <a href="https://github.com/Simarglok/arcanum-steamwoven/issues/3270">#3270</a>): the face
    /// (<c>plate.&lt;name&gt;</c>), the symbol over it (<c>glyph.&lt;name&gt;</c>, empty where the face carries it) and over both the overlay of the look (<c>plate.&lt;name&gt;_hover</c>, <c>_pressed</c>), each of the size in original units given here.
    /// The eight stat rows draw the 19 x 19 pair (arts 23, 24); the two discs, whose sockets are larger, the 21 x 21 pair (arts 770, 771) at the same button corner. The original art stays 23 and 24 on every row (the exe creates all twenty
    /// buttons with them).
    /// </summary>
    public static IReadOnlyDictionary<string, int> SheetButtonUnits { get; } = new Dictionary<string, int> { ["char_minus"] = 19, ["char_plus"] = 19, ["char_htftminus"] = 21, ["char_htftplus"] = 21 };

    /// <summary>The name of the sheet button a row draws from the kit.</summary>
    public static string SheetButtonName(int row, bool plus) => (row < 2 ? "char_htft" : "char_") + (plus ? "plus" : "minus");

    /// <summary>The ids of the layers of the sheet button <paramref name="name"/>: face, symbol, hover overlay, pressed overlay.</summary>
    public static (string Plate, string Glyph, string Hover, string Pressed) SheetButtonLayers(string name) => ($"plate.{name}", $"glyph.{name}", $"plate.{name}_hover", $"plate.{name}_pressed");

    /// <summary>The overlay a sheet button lays over its face and symbol in a frame of the three-frame bar button: the pressed or the hover part, or none at rest.</summary>
    public static string? SheetButtonOverlay(string name, int frame) =>
        frame == AreaGameBarLayout.Frame(AreaBarButtonLook.Down, 3) ? SheetButtonLayers(name).Pressed
        : frame == AreaGameBarLayout.Frame(AreaBarButtonLook.Hovered, 3) ? SheetButtonLayers(name).Hover : null;

    /// <summary>
    /// ARC-UI-4488 (owner decision 2026-12-11, option C of #2929): the three tabs of the character sheet (arts 34, 35 and 36, 39 x 39 units, three frames: idle 0, pressed 1, hover 2) as the kit draws them: a dome with no ring of its own
    /// (<c>plate.&lt;name&gt;</c>, its symbol <c>glyph.&lt;name&gt;</c>, the overlays <c>_hover</c> and <c>_pressed</c>, the layers of <see cref="SheetButtonLayers"/>) and, over them, the one ring of the tab, <see cref="SheetTabRing"/>, a separate hardware part
    /// like the strips' rings (#4226, #4390, #4391). The window's background carries no ring.
    /// </summary>
    public static IReadOnlyDictionary<int, string> SheetTabs { get; } = new Dictionary<int, string> { [34] = "char_common_skills", [35] = "char_tech_skills", [36] = "char_spells_skills" };

    /// <summary>The side of a tab's art in original units.</summary>
    public const int SheetTabUnits = 39;

    /// <summary>The ring part of the three tabs and its size in original units: 198 x 192 master px (<see cref="MasterOf"/> of 55 and 53), the ring and its shadow.</summary>
    public const string SheetTabRing = "hardware.sheet_tab_ring";

    /// <summary>The ring's size in original units.</summary>
    public const int SheetTabRingWidth = 55, SheetTabRingHeight = 53;

    /// <summary>The centre of the ring's opening in the part's master px: the circle fitted to the inner edge of its brass (<c>tools/steamwoven_ui/sheet/sheet_tab_kit.py measure</c>: the half rise of each ray's brightness, 73.9 px = 20.5 units in radius). The generated ring's inner shadow was thick at the lower right; <c>sheet_tab_kit.py ring</c> makes the brass edge and the opening concentric, so the circle stands within 0.2 px of the enclosed pocket's centre (98.75, 95.94).</summary>
    /// <summary>
    /// ARC-UI-4944 (option A): the plates are moved in their canvas so that the dome the eye sees (the dark disc with its lit rim, <c>centring_check.visible_dome</c>) stands on the middle of the canvas, where the socket is laid; the plate's alpha circle
    /// (the cut) is then this far from the middle, in original units (<c>sheet_tab_kit.py to-socket</c> prints the move).
    /// </summary>
    public const double SheetTabPlateMoveX = -0.16, SheetTabPlateMoveY = -0.25;

    /// <summary>
    /// The glyph's shift from the face's corner, in original units. The plates' alpha circle stands at the middle of the canvas (19.5 units) plus <see cref="SheetTabPlateMoveX"/>, the original's dome stands at 19.83 by 19.78 in its 39-unit art, and the glyph
    /// layers keep the art's own places: drawn with the plate they would lie where the original has them against the dome plus the plate's move. The shift puts the glyph where the original has it against the dome (the plate's alpha circle).
    /// </summary>
    public const double SheetTabGlyphShiftX = -0.49, SheetTabGlyphShiftY = -0.53;

    public const double SheetTabRingOpeningX = 98.62, SheetTabRingOpeningY = 96.41;

    /// <summary>
    /// The ring layers of the tabs, each anchored to its tab (<see cref="SteamwovenKitLayer.Button"/>: the top left of the tab's art in window units, <see cref="AreaCharacterSheetArtLayout.Tab"/>) and centred on the socket the original draws it in:
    /// <see cref="SteamwovenKitLayer.Disc"/> is the shift of the socket's centre (and so of the dome and the ring's opening) from the middle of the art, 0.5 unit right of it (the ring the original paints around each tab is fitted by its dark gap at
    /// 547.0, 615.0 and 683.0 by 30.5 in art 22, as for the bottom strip's rings, #4226; the art's middle is 546.5, 614.5 and 682.5 by 30.5); the art's middle is 546.5, 614.5 and 682.5 by 30.5). The three tabs are alike.
    /// </summary>
    public static IReadOnlyList<SteamwovenKitLayer> SheetTabRings { get; } =
    [
        SheetTabRingLayer(AreaSheetTab.Skills), SheetTabRingLayer(AreaSheetTab.Tech), SheetTabRingLayer(AreaSheetTab.Spells),
    ];

    private static SteamwovenKitLayer SheetTabRingLayer(AreaSheetTab tab) => new(SheetTabRing, 0, 0, (AreaCharacterSheetArtLayout.Tab(tab).X, AreaCharacterSheetArtLayout.Tab(tab).Y), (0.5, 0.0));

    /// <summary>The centre of a tab's dome in window units: the middle of its art plus the layer's shift; the face is laid with its middle there (the plate's dome is concentric with its canvas) and the ring's opening is centred on it.</summary>
    public static (double X, double Y) SheetTabDome(SteamwovenKitLayer ring) => (ring.Button!.Value.X + SheetTabUnits / 2.0 + ring.Disc!.Value.X, ring.Button!.Value.Y + SheetTabUnits / 2.0 + ring.Disc!.Value.Y);

    /// <summary>The top left of a tab's face (plate, symbol and overlay, 39 units) in window units on the layout's own grid: the dome's centre less half the face.</summary>
    public static (double X, double Y) SheetTabFaceCorner(SteamwovenKitLayer ring) => (SheetTabDome(ring).X - SheetTabUnits / 2.0, SheetTabDome(ring).Y - SheetTabUnits / 2.0);

    /// <summary>The top left of a tab's ring in window units on the layout's own grid: the opening's centre (<see cref="SheetTabRingOpeningX"/>, scaled by the drawn size over the master size) on the dome's centre.</summary>
    public static (double X, double Y) SheetTabRingCorner(SteamwovenKitLayer ring) =>
        (SheetTabDome(ring).X - SheetTabRingOpeningX / MasterOf(SheetTabRingWidth) * SheetTabRingWidth, SheetTabDome(ring).Y - SheetTabRingOpeningY / MasterOf(SheetTabRingHeight) * SheetTabRingHeight);

    /// <summary>
    /// Where a tab's two parts are drawn, in window units, so that the ring's opening and the dome stand on the socket's place to the last fraction of a device pixel, which a ring laid by its layout place alone does not (measured at 2560 x 1440: the engine puts the
    /// ring's corner on a whole pixel, so the ring stood 0.1, -0.1 and -0.3 px off in x and 0.3 in y, up to 0.17 unit). The ring's corner is the nearest whole pixel (<paramref name="origin"/>: the device position of the window's corner; <paramref name="scale"/>:
    /// device pixels a unit), and the ring is drawn a hair larger or smaller (at most about 1 % at 2560x1440 and 1920x1080 and up to about 1.4 % at 1024x768, half a device pixel over its distance from its band's edge) so that its opening's centre is exactly on the dome's centre; the face is laid with its middle there.
    /// </summary>
    public static (double RingX, double RingY, double RingWidth, double RingHeight, double FaceX, double FaceY) SheetTabPlace(SteamwovenKitLayer ring, double scale, (double X, double Y) origin)
    {
        var dome = SheetTabDome(ring);
        var (domeX, domeY) = (origin.X + dome.X * scale, origin.Y + dome.Y * scale);
        var (fractionX, fractionY) = (SheetTabRingOpeningX / MasterOf(SheetTabRingWidth), SheetTabRingOpeningY / MasterOf(SheetTabRingHeight));   // the opening's place in the part, as a share of its width and height
        var (leftX, topY) = (Math.Floor(domeX - fractionX * SheetTabRingWidth * scale + 0.5), Math.Floor(domeY - fractionY * SheetTabRingHeight * scale + 0.5));
        var (width, height) = ((domeX - leftX) / fractionX, (domeY - topY) / fractionY);
        return ((leftX - origin.X) / scale, (topY - origin.Y) / scale, width / scale, height / scale, (domeX - SheetTabUnits / 2.0 * scale - origin.X) / scale, (domeY - SheetTabUnits / 2.0 * scale - origin.Y) / scale);
    }

    /// <summary>The tab layer of the tab whose art is <paramref name="art"/> (34, 35, 36), or null.</summary>
    public static SteamwovenKitLayer? SheetTabRingOf(int art) =>
        SheetTabs.ContainsKey(art) ? SheetTabRings[art - 34] : null;

    private static readonly Dictionary<string, int> SheetButtonParts = SheetButtonUnits.Concat(SheetTabs.Values.Select(name => KeyValuePair.Create(name, SheetTabUnits)))
        .SelectMany(pair => { var layers = SheetButtonLayers(pair.Key); return new[] { layers.Plate, layers.Glyph, layers.Hover, layers.Pressed }.Select(id => (Id: id, Units: pair.Value)); })
        .ToDictionary(part => part.Id, part => part.Units);

    /// <summary>
    /// Every part a window draws over its kit background besides the sheets, covers and round faces: its fixtures and, for the character window, the sheet buttons' layers. The character window needs all of them (ARC-UI-3321):
    /// with one missing it keeps its old art whole.
    /// </summary>
    public static IReadOnlyList<string> PartsOf(SteamwovenKitWindow window) => window == SteamwovenKitWindow.Character ? [.. CharacterFixtures, .. SheetButtonParts.Keys, SheetTabRing]
        : window == SteamwovenKitWindow.BarterFollower ? [.. FixturesOf(window), CycleRing, .. SlotCoverUnits.Keys]
        : (window is SteamwovenKitWindow.Inventory or SteamwovenKitWindow.Loot or SteamwovenKitWindow.Barter) ? [.. FixturesOf(window), .. SlotCoverUnits.Keys]
        : window == SteamwovenKitWindow.WorldMap ? [.. FixturesOf(window), .. MapMarkerUnits.Keys, MapCover]
        : window == SteamwovenKitWindow.Schematic ? [.. FixturesOf(window), .. ComponentOverlays.Values] : FixturesOf(window);

    /// <summary>ARC-UI-5480: the kit's covers of the empty worn slots by the art each replaces (241 to 249, kit.json <c>glyph.cvr_*</c>, <c>tools/steamwoven_ui/maps/marker_kit.py</c>). A cover is the silhouette alone, translucent and with no grid and no ground, so the
    /// lines seen in the slot are the doll's own; the old HD pack's covers hold lines of their own, up to 2.5 device pixels off the doll's.</summary>
    public static IReadOnlyDictionary<int, string> SlotCovers { get; } = new Dictionary<int, string>
    {
        [241] = "glyph.cvr_helmet", [242] = "glyph.cvr_boot", [243] = "glyph.cvr_gauntlet", [244] = "glyph.cvr_armor", [245] = "glyph.cvr_medalion",
        [246] = "glyph.cvr_ring1", [247] = "glyph.cvr_ring2", [248] = "glyph.cvr_shield", [249] = "glyph.cvr_weapon",
    };

    /// <summary>ARC-UI-5480: the sizes of <see cref="SlotCovers"/> in original units, those of the arts.</summary>
    public static IReadOnlyDictionary<string, (int Width, int Height)> SlotCoverUnits { get; } = new Dictionary<string, (int, int)>
    {
        ["glyph.cvr_helmet"] = (62, 64), ["glyph.cvr_boot"] = (64, 63), ["glyph.cvr_gauntlet"] = (63, 64), ["glyph.cvr_armor"] = (128, 160), ["glyph.cvr_medalion"] = (64, 31),
        ["glyph.cvr_ring1"] = (32, 32), ["glyph.cvr_ring2"] = (32, 32), ["glyph.cvr_shield"] = (95, 127), ["glyph.cvr_weapon"] = (96, 129),
    };

    /// <summary>ARC-UI-3338: the kit's map markers by the art each replaces (kit.json <c>glyph.mm_*</c>, <c>tools/steamwoven_ui/maps/marker_kit.py</c>): the notes' four (141 to 144), the party's cross, the area, waypoint and newest-area markers. The second frames (<c>_lit</c>) have no place here: the original draws none.</summary>
    public static IReadOnlyDictionary<int, string> MapMarkers { get; } = new Dictionary<int, string>
    {
        [141] = "glyph.mm_chest", [142] = "glyph.mm_note", [143] = "glyph.mm_ques", [144] = "glyph.mm_skull",
        [AreaWorldMapArtLayout.PartyArt] = "glyph.mm_cross", [AreaWorldMapArtLayout.AreaArt] = "glyph.mm_loc", [AreaWorldMapArtLayout.WaypointArt] = "glyph.mm_wayp", [AreaWorldMapArtLayout.NewAreaArt] = "glyph.mm_locnew",
    };

    /// <summary>ARC-UI-3338: the sizes of <see cref="MapMarkers"/> in original units, those of the arts.</summary>
    public static IReadOnlyDictionary<string, (int Width, int Height)> MapMarkerUnits { get; } = new Dictionary<string, (int, int)>
    {
        ["glyph.mm_chest"] = (16, 18), ["glyph.mm_note"] = (13, 17), ["glyph.mm_ques"] = (11, 14), ["glyph.mm_skull"] = (19, 18),
        ["glyph.mm_loc"] = (9, 9), ["glyph.mm_wayp"] = (9, 9), ["glyph.mm_locnew"] = (11, 11), ["glyph.mm_cross"] = (11, 11),
    };

    /// <summary>The live upper half of the brass bracket over the map view's lower edge (art 217), whose lower half is in the window's background; it is drawn last in all three views, <see cref="MapCoverPlace"/>.</summary>
    public const string MapCover = "hardware.nav_cvr";

    /// <summary>The place and size of <see cref="MapCover"/> in window units: the art's corner and the master's exact size, so its last row ends on the view's lower edge.</summary>
    public static (float X, float Y, float Width, float Height) MapCoverPlace { get; } = (AreaWorldMapArtLayout.CoverAt.X, AreaWorldMapArtLayout.CoverAt.Y, (float)(MasterOf(207) / MasterPerUnit), (float)(MasterOf(35) / MasterPerUnit));

    /// <summary>The red and the green sheet of a component box of the schematic window (missing, found) by the art each replaces. They come from the kit together or not at all, so the two boxes never mix two looks.</summary>
    public static IReadOnlyDictionary<int, string> ComponentOverlays { get; } = new Dictionary<int, string>
    {
        [AreaSchematicWindowLayout.MissingOverlayArt] = "hardware.schem_no_item", [AreaSchematicWindowLayout.FoundOverlayArt] = "hardware.schem_have_item",
    };

    /// <summary>The paper of a drawn component box from its slot's corner to the inner lines, in units of the paper's master (<c>DRAWN</c> of <c>tools/steamwoven_ui/schematics/slot_overlay.py</c>): the lines stand 0.4 unit farther out at the right and the bottom than the art's.</summary>
    public static (double Left, double Top, double Right, double Bottom) ComponentBoxInside { get; } = (0.0, 0.11, 99.41, 67.40);

    /// <summary>
    /// Where the red or green sheet of the component box whose slot starts at (<paramref name="slotX"/>, <paramref name="slotY"/>) lies, in window units. The window lays the paper's master (<see cref="SchematicPaper"/>) into whole units, a hair
    /// smaller than the master's own size, so a line far from the paper's corner stands up to 0.6 unit nearer to it than on the master; the sheet is laid with the same squeeze, or it would cover the box's lower line.
    /// </summary>
    public static (float X, float Y, float Width, float Height) ComponentOverlayPlace(int slotX, int slotY)
    {
        var (width, height) = PartUnits(SchematicPaper)!.Value;
        var (acrossScale, downScale) = (width * MasterPerUnit / MasterOf(width), height * MasterPerUnit / MasterOf(height));
        double X(double x) => SchematicSheetAt.X + (x - SchematicSheetAt.X) * acrossScale;
        double Y(double y) => SchematicSheetAt.Y + (y - SchematicSheetAt.Y) * downScale;
        var (left, top) = (X(slotX + ComponentBoxInside.Left), Y(slotY + ComponentBoxInside.Top));
        return ((float)left, (float)top, (float)(X(slotX + ComponentBoxInside.Right) - left), (float)(Y(slotY + ComponentBoxInside.Bottom) - top));
    }

    /// <summary>Whether the part is one of the hardware pieces a single window lays over its background at a place of their own (<see cref="MapCover"/>, <see cref="ComponentOverlays"/>); it stays loaded only with that window, while the strips' hardware stays.</summary>
    public static bool IsWindowHardware(string id) => PlacedPartUnits.ContainsKey(id) || id == SteamwovenMenuParts.PreviewCover;

    // Parts whose nominal art size gives the master's size, but which are drawn at a place of their own.
    private static readonly Dictionary<string, (int Width, int Height)> PlacedPartUnits = new()
    {
        [MapCover] = (207, 35), ["hardware.schem_no_item"] = (99, 67), ["hardware.schem_have_item"] = (99, 67),
    };

    /// <summary>Whether a window keeps its old art whole when one of <see cref="PartsOf"/> is missing (the others draw a plain stand-in for a missing fixture).</summary>
    public static bool NeedsEveryPart(SteamwovenKitWindow window) => window == SteamwovenKitWindow.Character;

    /// <summary>The size in original units of a part of <see cref="PartsOf"/>, or null for an unknown id.</summary>
    public static (int Width, int Height)? PartUnits(string id) =>
        FixtureUnits.TryGetValue(id, out var units) ? units : SlotCoverUnits.TryGetValue(id, out var slot) ? slot : MapMarkerUnits.TryGetValue(id, out var marker) ? marker : PlacedPartUnits.TryGetValue(id, out var placed) ? placed : SheetButtonParts.TryGetValue(id, out var side) ? (side, side) : id == SheetTabRing ? (SheetTabRingWidth, SheetTabRingHeight) : id == CycleRing ? (CycleRingUnits, CycleRingUnits) : SchematicRecordIds.Contains(id) ? SchematicRecordUnits : null;

    private static readonly HashSet<string> SchematicRecordIds = [.. SchematicRecords.Values];

    /// <summary>The fixtures a covered window draws over its kit background (they stay resident with it, SWI-RUN-5); the logbook and the world map have none here (the map's are <a href="https://github.com/Simarglok/arcanum-steamwoven/issues/3112">#3112</a>).</summary>
    public static IReadOnlyList<string> FixturesOf(SteamwovenKitWindow window) => window switch
    {
        SteamwovenKitWindow.Inventory => InventoryFixtures,
        SteamwovenKitWindow.Loot => LootFixtures,
        SteamwovenKitWindow.Barter => BarterFixtures,
        SteamwovenKitWindow.BarterFollower => [.. BarterFixtures, FollowerPlate],
        SteamwovenKitWindow.Character => CharacterFixtures,
        SteamwovenKitWindow.Schematic => SchematicFixtures,
        _ => [],
    };

    /// <summary>ARC-UI-4716: the follower barter's brass plate (art 825), at its corner in the window's units, and the one ring of each of its two cycle-button sockets, a hardware part of its own (owner rule 2026-12-11) centred on the button's socket.</summary>
    public const string FollowerPlate = "fixture.follower_plate", CycleRing = "hardware.cycle_ring";

    public const int FollowerPlateX = 145, FollowerPlateY = 26, CycleRingUnits = 30;

    /// <summary>The master pixels of one original unit in the window zone (2880 over the 800-unit frame, SWI-BDR-2).</summary>
    public const double MasterPerUnit = CompositionMasterWidth / 800.0;

    /// <summary>The pages of the character sheet (census G06 to G09, also the NPC sheet G10 and the editor's pages): the art number of the page's own panel (29 skills, 30 tech, 31 spells, 567 auto-level schemes, each 235 x 325 units at the
    /// sheet's (503, 63)) and the kit sheet that replaces it over the kit's <c>backdrop.char_maint</c> (846 x 1170 master px). A sheet the set lacks or holds at another size leaves the page's own art in its place.</summary>
    public static IReadOnlyDictionary<int, SteamwovenKitSheetSpec> Sheets { get; } = new Dictionary<int, SteamwovenKitSheetSpec>
    {
        [29] = new("sheet.skills_window", 846, 1170),
        [30] = new("sheet.disciplines_window", 846, 1170),
        [31] = new("sheet.char_spells", 846, 1170),
        [567] = new("sheet.scheme_rot", 846, 1170),
    };

    /// <summary>ARC-UI-2930: the page frame every tab of the logbook lays round the book's pages (art 261 `Book_Quests`, 561 × 355 units) and the kit sheet that replaces it over the kit's logbook background.</summary>
    public static IReadOnlyDictionary<int, SteamwovenKitSheetSpec> LogbookSheets { get; } = new Dictionary<int, SteamwovenKitSheetSpec>
    {
        [AreaLogbookArtLayout.PageArt] = new("sheet.book_quests", 2022, 1278),
    };

    /// <summary>
    /// ARC-UI-3034 (census G16): the kit sheets of the reading window by the background art, the six papers and the nine pictures the game opens: each is the whole right part of the window (668 x 400 units from unit 132, clear outside the paper and its shadow) and exactly one
    /// lies on <c>backdrop.readingdesk</c>. A picture without a sheet (627, 687 and 749, which nothing opens) carries the original's wood over the whole right part, so under it the window keeps its own art whole.
    /// </summary>
    public static IReadOnlyDictionary<int, SteamwovenKitSheetSpec> ReadingSheets { get; } = new Dictionary<int, SteamwovenKitSheetSpec>
    {
        [477] = new("sheet.bookbackground", 2406, 1440),
        [487] = new("sheet.newsbackground", 2406, 1440),
        [489] = new("sheet.notebackground", 2406, 1440),
        [491] = new("sheet.telebackground", 2406, 1440),
        [633] = new("sheet.stone_plaque", 2406, 1440),
        [WrittenTexts.NewspaperAlternateArt] = new("sheet.vendnewsback", 2406, 1440),
        [566] = new("sheet.tarantsewer", 2406, 1440),
        [626] = new("sheet.tarantmap", 2406, 1440),
        [763] = new("sheet.saltysmap", 2406, 1440),
        [764] = new("sheet.tollosmap", 2406, 1440),
        [788] = new("sheet.tullamural", 2406, 1440),
        [803] = new("sheet.mazzerinsmystery", 2406, 1440),
        [806] = new("sheet.musicboxmap", 2406, 1440),
        [816] = new("sheet.bloodstone", 2406, 1440),
        [829] = new("sheet.vorman", 2406, 1440),
    };

    /// <summary>Where a sheet of the reading window is laid, window units: from the desk's own first pixel (master px 474, a third of a unit left of the arts' 132) to the window's right edge, its master at 3.6 px a unit. (ARC-UI-3034, ARC-UI-5991)</summary>
    public static (double X, double Y, double Width, double Height) ReadingSheetPlace { get; } = (474 / MasterPerUnit, 0, 2406 / MasterPerUnit, 1440 / MasterPerUnit);

    /// <summary>The kit sheets a covered window lays over its background by the art each replaces: the character window's pages (<see cref="Sheets"/>), the logbook's page frame (<see cref="LogbookSheets"/>), the reading window's papers (<see cref="ReadingSheets"/>); empty for the others.</summary>
    public static IReadOnlyDictionary<int, SteamwovenKitSheetSpec> SheetsOf(SteamwovenKitWindow window) => window switch
    {
        SteamwovenKitWindow.Character => Sheets,
        SteamwovenKitWindow.Logbook => LogbookSheets,
        SteamwovenKitWindow.Reading => ReadingSheets,
        _ => new Dictionary<int, SteamwovenKitSheetSpec>(),
    };

    /// <summary>The full-screen plates (census BD-H, M01 to M04): the art number of the menu's background and the plate's part id.</summary>
    public static IReadOnlyDictionary<int, string> Plates { get; } = new Dictionary<int, string>
    {
        [329] = "backdrop.mainmenuback",
        [331] = "backdrop.singleplayerback",
        [556] = "backdrop.optionsmenuback",
        [330] = "backdrop.multiplayerback",
    };

    /// <summary>ARC-UI-4391: the two round buttons of the bottom strip of the two-strip screens, art 323 (Back) and 321 (Next), 61 x 61 units, their top left in units from the strip's corner (the strip starts at <see cref="TwoStripBodyBottomUnits"/>), and where
    /// the dome of each stands against the middle of its art (units). ARC-UI-5203: the buttons are the kit's <c>plate.backbut</c> and <c>plate.nextbut</c> (<see cref="RingFaces"/>), cut on the original's face circle (centre 28.50, 28.05 of 61, <c>big_button_kit.py</c>), so
    /// both domes stand at -2.00, -2.45 units from the art's middle (they were -1.98, -2.49 and -2.24, -2.86 on the pack's two redraws, whose frames the viewer still draws where the set lacks the plates).</summary>
    public static readonly (double X, double Y) MenuBackButton = (69.0, 55.0), MenuNextButton = (675.0, 55.0), MenuBackDisc = (-2.00, -2.45), MenuNextDisc = (-2.00, -2.45);

    /// <summary>ARC-UI-3260 (slice 2 of the hardware batch, kit.json: <c>board.charcreatetopbar</c> art 336, <c>board.charcreatebottombar</c> art 335): the hardware parts of the two strips of every two-strip screen, at the master positions of
    /// <c>tools/steamwoven_ui/strips/hardware_build.py</c>'s placements in its draw order (the top strip's rivets are the HUD top strip's own part). A screen is drawn from the kit only with every one of them in the set.</summary>
    public static IReadOnlyList<SteamwovenKitLayer> MenuTopLayers { get; } =
    [
        new("hardware.menu_plate_left", 0, 0), new("hardware.menu_plate_right", 1914, 0), .. TopRivets
    ];

    /// <summary>The bottom strip's hardware parts of the two-strip screens (<see cref="MenuTopLayers"/>): the message window's frame and the two round socket settings.</summary>
    public static IReadOnlyList<SteamwovenKitLayer> MenuBottomLayers { get; } =
    [
        new("hardware.menu_window", 702, 180), new("hardware.menu_ring", 222, 174, MenuBackButton, MenuBackDisc), new("hardware.menu_ring", 2406, 174, MenuNextButton, MenuNextDisc)
    ];

    /// <summary>
    /// ARC-UI-3038 (census M05, M06, BD-G): the two-strip screens' kit parts. The screen is the original's 800 × 600 plate (the column menu's fitted plate, <see cref="SteamwovenColumnMenu"/>): the top strip over the first 41 units, the body
    /// over the 400 units of its own 800 × 400 window and the bottom strip over the last 159 (the family's geometry, <see cref="TwoStripBodyTopUnits"/> and <see cref="TwoStripBodyBottomUnits"/>); the master heights 150 + 1440 + 570
    /// make the plate's 2160. The strips are drawn scaled into their 41 and 159 units like the HUD strips (their master heights are the decided 150 and 570, SWI-LAY-10), so the window's own content keeps the
    /// positions of the original's body.
    /// </summary>
    public static IReadOnlyDictionary<SteamwovenKitScreen, SteamwovenKitScreenSpec> Screens { get; } = new Dictionary<SteamwovenKitScreen, SteamwovenKitScreenSpec>
    {
        [SteamwovenKitScreen.SaveLoad] = new("board.charcreatetopbar", "backdrop.saveloadbackground", "board.charcreatebottombar",
            [AreaSaveListArtLayout.TopStripArt, AreaSaveListArtLayout.BottomStripArt, AreaSaveListArtLayout.BackgroundArt], null, MenuTopLayers, MenuBottomLayers),
        [SteamwovenKitScreen.PremadeBrowser] = new("board.charcreatetopbar", "backdrop.pregencharacterbase", "board.charcreatebottombar",
            [AreaPremadeBrowserArtLayout.TopStripArt, AreaPremadeBrowserArtLayout.BottomStripArt, AreaPremadeBrowserArtLayout.BackgroundArt], null, MenuTopLayers, MenuBottomLayers),
        [SteamwovenKitScreen.NewCharacter] = new("board.charcreatetopbar", "backdrop.createcharacterbase", "board.charcreatebottombar",
            [AreaPremadeBrowserArtLayout.TopStripArt, AreaPremadeBrowserArtLayout.BottomStripArt, AreaNewCharacterArtLayout.BackgroundArt], null, MenuTopLayers, MenuBottomLayers),
        // ARC-UI-3041 (census M09, M10): the creation editor and the opening shop take their strips from the same pair and their body from the kit background of the window they hold: the sheet's, the barter window's. The own arts are the strips
        // the shop view draws and the window's own backdrop (the sheet's art 22; the barter frame's art 235 and the pack art 221).
        [SteamwovenKitScreen.CharacterEditor] = new("board.charcreatetopbar", null, "board.charcreatebottombar",
            [AreaPremadeBrowserArtLayout.TopStripArt, AreaPremadeBrowserArtLayout.BottomStripArt, AreaCharacterSheetArtLayout.BackgroundArt], SteamwovenKitWindow.Character, MenuTopLayers, MenuBottomLayers),
        [SteamwovenKitScreen.OpeningShop] = new("board.charcreatetopbar", null, "board.charcreatebottombar",
            [AreaPremadeBrowserArtLayout.TopStripArt, AreaPremadeBrowserArtLayout.BottomStripArt, AreaBarterArtLayout.BarterArt, AreaInventoryArtLayout.PackArt], SteamwovenKitWindow.Barter, MenuTopLayers, MenuBottomLayers),
    };

    /// <summary>The top and the bottom of the body of a two-strip screen, in the 800 × 600 plate's units (the strips are 41 and 159 units high).</summary>
    public const int TwoStripBodyTopUnits = 41, TwoStripBodyBottomUnits = 441;

    /// <summary>The faces of the bar buttons by the art the bar shows: the plates (idle faces) and the lit faces of the light buttons (census H01, H02).</summary>
    public static IReadOnlyDictionary<int, string> ButtonFaces { get; } = new Dictionary<int, string>
    {
        [472] = "plate.skills_button", [473] = "plate.spells_button", [470] = "plate.combat_button", [471] = "plate.schematics_button",
        [187] = "plate.log_but", [169] = "plate.char_but", [186] = "plate.invn_but", [193] = "plate.tmap_but", [194] = "plate.wmap_but", [137] = "plate.lilgrnbut",
        [561] = "state.char_on", [560] = "state.log_on", [558] = "state.tmap_on", [195] = "state.wmap_on", [559] = "state.invn_on",
    };

    /// <summary>
    /// ARC-UI-3096 (SWI-KIT-5): the glyph of a bar button by the art it shows, one part per button, drawn over the face at the face's size (a symbol on a transparent background); the lit face of a light button takes the lit glyph
    /// of its idle face, <c>glyph.&lt;plate name&gt;_lit</c> (the lit art's own symbol, red with its glow; the lit face itself is the plate again; ARC-UI-2482). The names are the manifest's rows of the buttons' batch
    /// ([#2482](https://github.com/Simarglok/arcanum-steamwoven/issues/2482)): <c>glyph.&lt;plate name&gt;</c>. Art 137 is shared by two
    /// buttons with two symbols, so it has none here: <see cref="SharedArtGlyphs"/> names theirs by button.
    /// </summary>
    public static IReadOnlyDictionary<int, string> ButtonGlyphs { get; } = new Dictionary<int, string>
    {
        [472] = "glyph.skills_button", [473] = "glyph.spells_button", [470] = "glyph.combat_button", [471] = "glyph.schematics_button",
        [187] = "glyph.log_but", [169] = "glyph.char_but", [186] = "glyph.invn_but", [193] = "glyph.tmap_but", [194] = "glyph.wmap_but",
        [561] = "glyph.char_but_lit", [560] = "glyph.log_but_lit", [558] = "glyph.tmap_but_lit", [195] = "glyph.wmap_but_lit", [559] = "glyph.invn_but_lit",
    };

    /// <summary>ARC-UI-3096: the glyphs of the two buttons that stand on art 137 (the Fate Points and Sleep balls), by button.</summary>
    public static IReadOnlyDictionary<AreaBarButton, string> SharedArtGlyphs { get; } = new Dictionary<AreaBarButton, string>
    {
        [AreaBarButton.FatePoints] = "glyph.fate_but", [AreaBarButton.Sleep] = "glyph.sleep_but",
    };

    /// <summary>
    /// ARC-UI-3320 (#3204, <c>tools/steamwoven_ui/sheet/school_kit.py</c>): the round buttons of the character sheet's pages by the art they show (the sixteen spell college rings, the four skill group buttons, the eight technology disciplines;
    /// the same arts <see cref="AreaKitRoundParts"/> holds) and the plate part of each: <c>plate.&lt;name&gt;</c> the idle face, <c>plate.&lt;name&gt;_pressed</c> and <c>plate.&lt;name&gt;_hover</c> the pack's other two frames, each cut to the ring's
    /// circle. The symbol is in the plate (the part's <c>glyph.&lt;name&gt;</c> is an empty layer, so no glyph is read here); the soft shadow is the round-part layer's, at run time.
    /// </summary>
    public static IReadOnlyDictionary<int, string> RoundFaces { get; } = new Dictionary<int, string>
    {
        [11] = "plate.s_conveyance", [38] = "plate.s_air", [44] = "plate.s_divination", [50] = "plate.s_fire", [56] = "plate.s_forc", [62] = "plate.s_meta", [68] = "plate.s_morph", [74] = "plate.s_nature",
        [80] = "plate.s_phantasm", [86] = "plate.s_water", [92] = "plate.s_earth", [98] = "plate.s_mental", [104] = "plate.s_evilnecro", [110] = "plate.s_goodnecro", [116] = "plate.s_summoning", [122] = "plate.s_temporal",
        [302] = "plate.combat_but", [303] = "plate.thieving_but", [304] = "plate.social_but", [305] = "plate.technological_but",
        [306] = "plate.anatomical_but", [307] = "plate.chemistry_but", [308] = "plate.electrical_but", [309] = "plate.explosives_but",
        [310] = "plate.gunsmithy_but", [311] = "plate.mechanical_but", [312] = "plate.smithy_but", [313] = "plate.therapeutics_but",
    };

    /// <summary>
    /// ARC-UI-3347 (#3270, <c>tools/steamwoven_ui/controls/ring_kit.py</c>): the small brass-ringed buttons outside the character sheet by the art they show and the plate part of each: <c>plate.&lt;name&gt;</c> the idle face, <c>_pressed</c> and, for the arts of
    /// three or more frames, <c>_hover</c>. They draw through the round-part layer (<see cref="AreaKitRoundParts"/>) wherever the Steamwoven look shows them, with or without a kit background under them. 147 is read by no view of the viewer.
    /// </summary>
    public static IReadOnlyDictionary<int, string> RingFaces { get; } = new Dictionary<int, string>
    {
        [145] = "plate.mmb_chest", [146] = "plate.mmb_note", [147] = "plate.mmb_ques", [148] = "plate.mmb_skull",
        [299] = "plate.sm_rightarrow", [757] = "plate.mpcycleleftbutton", [758] = "plate.mpcyclerightbutton",
        [338] = "plate.pd_lil_butt", [339] = "plate.inven_lil_butt", [340] = "plate.tiny_butt",
        [823] = "plate.lil_accept", [824] = "plate.lil_cancel",
        // ARC-UI-5204 (#3271, big_button_kit.py): the world map's Travel and compass buttons, the bottom strip's magick weapon button and the loot window's Take all; no socket domes (their rings are their own, or the background's), the round-part shadow.
        [813] = "plate.maptravelbut", [139] = "plate.navbutton", [563] = "plate.magickweapon_butt", [808] = "plate.takeallbutt",
        // ARC-UI-5203 (#3271, big_button_kit.py): the two round buttons of the menu screens' bottom strip, drawn over their rings (they are no socket domes: the face carries its own black outline and the round-part shadow).
        [321] = "plate.nextbut", [323] = "plate.backbut",
        // ARC-UI-3352 (#3269, ring_button_kit.py): the schematic window's list tabs and the dome of its assemble button; only together with the wells (SteamwovenKitComposer.SchematicControls).
        [AreaSchematicWindowLayout.ListTabArt] = "plate.bgrn_but", [AreaSchematicWindowLayout.AssembleArt] = "plate.combinebutt",
    };

    /// <summary>ARC-UI-3352: the round buttons of the schematic window (<see cref="RingFaces"/>) that come from the kit together with <see cref="SchematicWellArts"/> or not at all.</summary>
    public static IReadOnlyList<int> SchematicButtonArts { get; } = [AreaSchematicWindowLayout.ListTabArt, AreaSchematicWindowLayout.AssembleArt];

    /// <summary>ARC-UI-3352: the assemble button's faces (<see cref="FlatFaces"/>), two wells in one picture: the red lamps 358, the yellow arrows 359, the green arrows 360.</summary>
    public static IReadOnlyList<int> SchematicWellArts { get; } = [.. Enum.GetValues<AssemblyButton>().Select(AreaSchematicWindowLayout.FaceArt).Distinct().Order()];

    /// <summary>
    /// ARC-UI-3352 (owner 2026-11-26, #3269): true for the wells whose sign is the original's cells (359 and 360), drawn point-sampled: a linear filter blends the two colours of neighbouring cells and dulls the sign. The lamp 358 is sampled linearly.
    /// </summary>
    public static bool IsPointSampled(int art) => art == AreaSchematicWindowLayout.FaceArt(AssemblyButton.ItemMissing) || art == AreaSchematicWindowLayout.FaceArt(AssemblyButton.CanAssemble);

    /// <summary>
    /// ARC-UI-5666 (#3323, the <c>dome</c> family of <c>tools/steamwoven_ui/controls/small_kit.py</c>): the round buttons whose kit part is layers, not one full face per state, by the art they show: the plus and minus of the skills page (624, 625) and the
    /// options arrows (667, 668, ARC-UI-5671: only together with the option plates, <see cref="SteamwovenKitComposer.OptionControls"/>). The name stands for the layers of <see cref="SheetButtonLayers"/>: the plate, the symbol over it and over both the overlay of the look, laid as the bar buttons' and the sheet buttons' are
    /// (<see cref="SteamwovenKitComposer.LayeredFace"/>), here through the round-part layer (<see cref="AreaKitRoundParts"/>).
    /// </summary>
    public static IReadOnlyDictionary<int, string> LayeredFaces { get; } = new Dictionary<int, string>
    {
        [624] = "skiladdbut", [625] = "skilminusbut", [AreaMenuArtLayout.LessArt] = "sldrbutt_l_arrow", [AreaMenuArtLayout.MoreArt] = "sldrbutt_r_arrow",
    };

    /// <summary>ARC-UI-5671: the arts of the options controls that come from the kit together or not at all: the two plates (<see cref="FlatFaces"/>) and the two arrows (<see cref="LayeredFaces"/>). The kit's plate has no ring painted
    /// under the arrow, so the old arrow would show its ragged edge on it; on the old plate its painted ring would show round the kit's arrow.</summary>
    public static IReadOnlyList<int> OptionPlateArts { get; } = [AreaMenuArtLayout.ListArt, AreaMenuArtLayout.SliderArt];

    /// <summary>ARC-UI-5671: the arrows of <see cref="OptionPlateArts"/>, less and more.</summary>
    public static IReadOnlyList<int> OptionArrowArts { get; } = [AreaMenuArtLayout.LessArt, AreaMenuArtLayout.MoreArt];

    /// <summary>
    /// ARC-UI-3341 (#3272, <c>tools/steamwoven_ui/controls/small_kit.py</c>): the flat small controls a window draws whole from the kit, by the art the window shows: the window, the plate part and its master size. <c>plate.&lt;name&gt;</c> is the idle face,
    /// <c>plate.&lt;name&gt;_pressed</c> and <c>plate.&lt;name&gt;_hover</c> the other two; each face takes the art's place alone (never over the idle face: the ink of the schematic arrows has a soft edge that would double). The arts are the schematics
    /// tab of the character sheet (568), the NPC sheet's follower arrows (827, 828, ARC-UI-3364), the schematic window's page arrows (372, 373) and its eight discipline tabs (ARC-UI-4331), and the logbook's page arrows (272, 273) and note tabs (265 to 271, ARC-UI-5209).
    /// </summary>
    public static IReadOnlyDictionary<int, SteamwovenKitFaceSpec> WindowFaces { get; } = new Dictionary<int, SteamwovenKitFaceSpec>
    {
        [568] = new(SteamwovenKitWindow.Character, "plate.char_schem_skills", 114, 114),
        // ARC-UI-3364 (#3272): the follower cycle arrows of the NPC sheet, 12 x 19 units (idle, pressed and hover).
        [AreaCharacterSheetArtLayout.CycleLeftArt] = new(SteamwovenKitWindow.Character, "plate.followercycleleft", 42, 66),
        [AreaCharacterSheetArtLayout.CycleRightArt] = new(SteamwovenKitWindow.Character, "plate.followercycleright", 42, 66),
        // The scroll arrows of the schemes page, 11 x 15 and 11 x 14 units: the idle plate holds the arrow's own shadow, so a state lies over it (AreaCharacterSheetSchemesView). (ARC-UI-5984)
        [AreaCharacterSheetSchemesLayout.UpArrowArt] = new(SteamwovenKitWindow.Character, "plate.scrllup", 42, 54),
        [AreaCharacterSheetSchemesLayout.DownArrowArt] = new(SteamwovenKitWindow.Character, "plate.scrlldwn", 42, 48),
        // The stone Add and Remove of the technology and spells pages, 32 x 32 units (idle, pressed and hover). (ARC-UI-5960)
        [AreaCharacterSheetPagesLayout.TechPlusArt] = new(SteamwovenKitWindow.Character, "plate.spelltech_add", 114, 114),
        [AreaCharacterSheetPagesLayout.TechMinusArt] = new(SteamwovenKitWindow.Character, "plate.spelltech_minus", 114, 114),
        [AreaSchematicWindowLayout.PreviousArt] = new(SteamwovenKitWindow.Schematic, "plate.schm_larrow", 66, 78),
        [AreaSchematicWindowLayout.NextArt] = new(SteamwovenKitWindow.Schematic, "plate.schm_rarrow", 66, 78),
        // ARC-UI-5216 (#3310): the logbook's page arrows (18 x 22 units, the pack's frames cut as opaque patches of the page; idle, pressed and hover).
        [AreaLogbookArtLayout.PreviousArt] = new(SteamwovenKitWindow.Logbook, "plate.pageturn_l", 66, 78),
        [AreaLogbookArtLayout.NextArt] = new(SteamwovenKitWindow.Logbook, "plate.pageturn_r", 66, 78),
        // ARC-UI-5209 (#3309, note_tab_kit.py): the logbook's seven note tabs (46 x 41 units; frame 0 idle, frame 1 the shown or pressed one, no hover frame), each the paper flag alone. Only together (SteamwovenKitComposer.LogbookTabs).
        [265] = new(SteamwovenKitWindow.Logbook, "plate.tab_note", 168, 150),
        [267] = new(SteamwovenKitWindow.Logbook, "plate.tab_quest", 168, 150),
        [271] = new(SteamwovenKitWindow.Logbook, "plate.tab_rep", 168, 150),
        [266] = new(SteamwovenKitWindow.Logbook, "plate.tab_blesscurse", 168, 150),
        [270] = new(SteamwovenKitWindow.Logbook, "plate.tab_egoinjure", 168, 150),
        [268] = new(SteamwovenKitWindow.Logbook, "plate.tab_backgrnd", 168, 150),
        [269] = new(SteamwovenKitWindow.Logbook, "plate.tab_keys", 168, 150),
        // ARC-UI-4331: the eight discipline tabs of the schematic window (frame 0 idle, frame 1 the selected or pressed one; no hover frame).
        [355] = new(SteamwovenKitWindow.Schematic, "plate.anatomical_tab", 96, 144),
        [356] = new(SteamwovenKitWindow.Schematic, "plate.chemistry_tab", 96, 144),
        [361] = new(SteamwovenKitWindow.Schematic, "plate.electrical_tab", 96, 144),
        [362] = new(SteamwovenKitWindow.Schematic, "plate.explosives_tab", 96, 144),
        [363] = new(SteamwovenKitWindow.Schematic, "plate.gunsmithy_tab", 96, 144),
        [364] = new(SteamwovenKitWindow.Schematic, "plate.mechanical_tab", 96, 144),
        [368] = new(SteamwovenKitWindow.Schematic, "plate.smithy_tab", 96, 144),
        [369] = new(SteamwovenKitWindow.Schematic, "plate.theraputics_tab", 96, 144),
    };

    /// <summary>
    /// ARC-UI-5230 (#3311, <c>tools/steamwoven_ui/controls/flat_button_kit.py</c>): the two flat dark buttons that stand in no kit window, by the art they show: the Fate button 293 (the toggles of the Fate window and of the Sleep window, 18 x 13 units; idle and pressed, no hover
    /// frame: the original's two-frame art shows frame 0 when hovered) and the End Turn button 297 (the combat lamp panel's, 31 x 15 units; idle, pressed, hover), each the plate part and its master size. Like <see cref="RingFaces"/> they need no kit background: they are the
    /// kit's while the Steamwoven look is on and the set holds the idle face at that size. The choose scrolls 320, 324 and 325 are not here: no window of the game draws them (the census has no row and no function reads the arts).
    /// </summary>
    public static IReadOnlyDictionary<int, SteamwovenKitFlatSpec> FlatFaces { get; } = new Dictionary<int, SteamwovenKitFlatSpec>
    {
        [293] = new("plate.fatebut", 66, 48),
        [297] = new("plate.endturn_but", 114, 54),
        // The world map's Zoom and Whole map buttons, 111 and 106 x 56 units: the dome with its lamp and the map beside it in one picture; idle and pressed. (ARC-UI-6769)
        [AreaWorldMapArtLayout.ZoomArt] = new("plate.mapzoombut", 402, 204),
        [AreaWorldMapArtLayout.WholeArt] = new("plate.mapwholebut", 384, 204),
        // ARC-UI-5216 (#3310): the reading window's book arrows (art 495, 496; 18 x 22 units, idle, pressed and hover). The window's kit background (#2931) is not built, so they stand over the pack's frame like the Fate toggles.
        [AreaReadingArtLayout.PreviousArt] = new("plate.wrtnbooklarro", 66, 78),
        [AreaReadingArtLayout.NextArt] = new("plate.wrtnbookrarro", 66, 78),
        // ARC-UI-5253 (#3306, small_kit.py): the hexed items' type icons (one look; the message window draws the 64 x 64 units whole, a hotkey slot their top-left 32 x 32) and the inventory window's two stat buttons
        // (idle, pressed, hover). Art 289 (Trap_Button) has a master too, but the original draws it nowhere.
        // ARC-UI-5389: the plain hexed icon 440, of the other hexed items and of a curse's message (0x5C7094).
        [Hud.HotkeyBarRules.HexedIcon] = new("picture.hexedicon", 228, 228),
        [Hud.HotkeyBarRules.HexedMeleeIcon] = new("plate.hexedmeleeicon", 228, 228),
        [Hud.HotkeyBarRules.HexedBowIcon] = new("plate.hexedbowicon", 228, 228),
        [Hud.HotkeyBarRules.HexedShieldIcon] = new("plate.hexedshieldicon", 228, 228),
        [Hud.HotkeyBarRules.HexedClothesIcon] = new("plate.hexedclothesicon", 228, 228),
        [Hud.HotkeyBarRules.HexedMedallionIcon] = new("plate.hexedmedalionicon", 228, 228),
        [Hud.HotkeyBarRules.HexedRingIcon] = new("plate.hexedringicon", 228, 228),
        [Hud.HotkeyBarRules.HexedRobesIcon] = new("plate.hexedrobesicon", 228, 228),
        // The frame of a follower's portrait, 40 x 49 units, one look; it is drawn in pieces on whole device pixels (FollowerFramePixels). (ARC-UI-5940)
        [AreaFollowerFrameLayout.FrameArt] = new("hardware.followerframe", 144, 174),
        // The stone buttons under the followers' portraits: show and hide, 67 x 13 units, one look; scroll up and down, 33 and 34 x 13 units, idle and pressed, and their dim faces at the end of the list. (ARC-UI-5960)
        [AreaFollowerPanelRules.ShownArt] = new("plate.followerarrow_dwn", 240, 48),
        [AreaFollowerPanelRules.HiddenArt] = new("plate.followerarrow_up", 240, 48),
        [AreaFollowerPanelRules.UpArt] = new("plate.follow_scroll_up", 120, 48),
        [AreaFollowerPanelRules.UpEndArt] = new("plate.follow_scroll_up_off", 120, 48),
        [AreaFollowerPanelRules.DownArt] = new("plate.follow_scroll_dwn", 120, 48),
        [AreaFollowerPanelRules.DownEndArt] = new("plate.follow_scroll_dwn_off", 120, 48),
        // The quantity pane's minus and plus (small faces of its panel, 13 x 10 units; idle, pressed and hover), only together (AreaKitPane.LayFlat). (ARC-UI-5986)
        [804] = new("plate.oldchar_minus", 48, 36, EveryState: true),
        [805] = new("plate.oldchar_plus", 48, 36, EveryState: true),
        [676] = new("plate.totalattack", 192, 258, EveryState: true),
        [677] = new("plate.totaldefens", 300, 258, EveryState: true),
        // ARC-UI-5368 (#3205, parchment_kit.py): the parchment oval boxes of the inventory, loot and barter windows, 80 x 43 units: Use, Drop and Gamble at rest, lit under an item the box takes and refused. Each state is an art of
        // its own, with one look. Outside the ring and the four corner lamps they are clear, so the window's own wood shows there; the art's frames are opaque and carry the old wood.
        [AreaInventoryArtLayout.UseOffArt] = new("plate.use_box_off", 288, 156),
        [AreaInventoryArtLayout.UseOnArt] = new("state.use_box_on", 288, 156),
        [AreaLootArtLayout.UseRefusedArt] = new("state.use_box_ill", 288, 156),
        [AreaInventoryArtLayout.DropOffArt] = new("plate.drop_off", 288, 156),
        [AreaInventoryArtLayout.DropOnArt] = new("state.drop_on", 288, 156),
        [AreaLootArtLayout.DropRefusedArt] = new("state.drop_ill", 288, 156),
        [AreaBarterArtLayout.GambleOffArt] = new("plate.gamble_box_off", 288, 156),
        [AreaBarterArtLayout.GambleOnArt] = new("state.gamble_box_on", 288, 156),
        [AreaBarterArtLayout.GambleRefusedArt] = new("state.gamble_box_ill", 288, 156),
        // ARC-UI-5671 (#3279, popup_kit.py): the plates of the options controls, 213 x 56 units, a list's and a slider's, one look each; only together with the kit's arrows (SteamwovenKitComposer.OptionControls).
        [AreaMenuArtLayout.ListArt] = new("hardware.optionmultichoice", 768, 204),
        [AreaMenuArtLayout.SliderArt] = new("hardware.optionslider", 768, 204),
        // The pictures of the bottom strip's counter, 37 x 24 units on black (bar_icons.py, ARC-UI-5928). The mana store (469) keeps its art's frame.
        [Hud.BarCounterRules.GoldIcon] = new("picture.ammo_icon_gold", 132, 84),
        [250] = new("picture.ammo_icon_arrows", 132, 84),
        [251] = new("picture.ammo_icon_bullets", 132, 84),
        [252] = new("picture.ammo_icon_charges", 132, 84),
        [253] = new("picture.ammo_icon_fuel", 132, 84),
        // ARC-UI-3352 (#3269, ring_button_kit.py): the wells of the schematic window's assemble button, 117 x 22 units, one look each; only together with its dome and the list tabs (SteamwovenKitComposer.SchematicControls).
        [358] = new("picture.combineindicator1", 420, 78),
        [359] = new("picture.combineindicator2", 420, 78),
        [360] = new("picture.combineindicator3", 420, 78),
        // ARC-UI-3189 (top_strip_build.py): the maintain bar's five slots, 32 x 32 units, and the plugs of its closed slots, 35 x 35, one look each. They are cuts of the picture board.inttop is made of, so the strip's plank runs on through them.
        [188] = new("hardware.splslt1", 114, 114),
        [189] = new("hardware.splslt2", 114, 114),
        [190] = new("hardware.splslt3", 114, 114),
        [191] = new("hardware.splslt4", 114, 114),
        [192] = new("hardware.splslt5", 114, 114),
        [628] = new("hardware.sp_plugged1", 126, 126),
        [629] = new("hardware.sp_plugged2", 126, 126),
        [630] = new("hardware.sp_plugged3", 126, 126),
        [631] = new("hardware.sp_plugged4", 126, 126),
        [632] = new("hardware.sp_plugged5", 126, 126),
    };

    /// <summary>
    /// ARC-UI-5240 (#3305): the hot key bar's lamp, unlit (182) and lit (183): the plate part and its master size. A lamp has no pressed or hover look.
    /// The lens stands on the centre of the socket of the round housing <see cref="LampHousing"/> (<see cref="SteamwovenKitComposer.LampSocketCentre"/>).
    /// </summary>
    public static IReadOnlyDictionary<int, SteamwovenKitFlatSpec> LampFaces { get; } = new Dictionary<int, SteamwovenKitFlatSpec>
    {
        [182] = new("plate.hktshoff", 48, 48),
        [183] = new("plate.hktshon", 48, 48),
    };

    /// <summary>The lamp's housing, a layer of the bottom strip, its master size and the place of the lens in it in master px: the centre of the original's lamp, (623, 21) units of the strip (ARC-UI-5941; <c>LAMP_SOCKET</c> of
    /// <c>tools/steamwoven_ui/strips/strip_details.py</c>).</summary>
    public const string LampHousing = "hardware.hud_gem";
    public const double LampHousingWidth = 138, LampHousingHeight = 144, LampSocketX = 58.80, LampSocketY = 69.60;

    /// <summary>The glyph part of the bar button <paramref name="button"/> showing <paramref name="art"/>, or null when the art has none.</summary>
    public static string? GlyphOf(AreaBarButton? button, int art) =>
        ButtonGlyphs.TryGetValue(art, out var glyph) ? glyph : button is { } b && SharedArtGlyphs.TryGetValue(b, out glyph) ? glyph : null;
}

/// <summary>
/// ARC-UI-2461 (SWI-RUN-2, SWI-RUN-3): the Godot-free composer of the kit. From the layout plan and a baked set it says which parts are drawn where, in device pixels, with their edges rounded one by one from the master
/// position (SWI-LAY-7), and for each draw whether it is exact. A composition that needs a part the set lacks (or holds at a size the table does not allow) returns no plan and names the part, so the viewer draws the
/// HD pack's frame (the Legacy art where the pack lacks it) for it instead; one missing part never leaves a half-drawn strip or window.
/// </summary>
public static class SteamwovenKitComposer
{
    /// <summary>A master length or position as device pixels at the plan's <c>f</c>: the nearest whole pixel of <c>master · f</c>, halves up.</summary>
    public static int Device(SteamwovenHudPlan plan, int master) => (new Ratio(master) * plan.Layout.Scale).RoundHalfUp();

    /// <summary>ARC-UI-4226: the centre of the opening of <c>hardware.hud_ring</c> in the part's master pixels (measured on the master: the enclosed transparent pocket), and the side of the round buttons' art in original units.</summary>
    public const double RingOpeningX = 98.708, RingOpeningY = 95.936, RingButtonUnits = 39, RingMasterWidth = 198, RingMasterHeight = 192;

    /// <summary>How far (original units) the middle of the original's ring stands from the middle of the 39-unit art, right and down (circles fitted to the inner and outer edge of its brass: 20.18, 19.79 from the art's corner,
    /// <c>tools/steamwoven_ui/strips/hud_ring_build.py</c>); the kit's dome goes with the ring. (ARC-UI-5939)</summary>
    public const double RingDiscShiftX = 0.68, RingDiscShiftY = 0.29;

    /// <summary>ARC-UI-5869: the same for <c>hardware.hud_top_ring</c> (108 x 108 master px, <c>tools/steamwoven_ui/strips/top_round_build.py</c>: the ring is round about the middle of its canvas) over the 23-unit art 137 of the top strip's Fate Points and Sleep buttons.</summary>
    public const double TopRingOpeningX = 54, TopRingOpeningY = 54, TopRingButtonUnits = 23, TopRingMaster = 108, TopRoundMaster = 84;

    /// <summary>ARC-UI-5869: how far (original units) the middle of the original's dome and ring stands from the middle of the 23-unit art: the circles of the brass's inner and outer edge are fitted at 10.55, 10.37 from the art's corner.</summary>
    public const double TopRingDiscShiftX = -0.95, TopRingDiscShiftY = -1.13;

    /// <summary>ARC-UI-4391: the same for <c>hardware.menu_ring</c> (258 x 258 master px; the opening centre is the circle fitted to the inner edge of its brass, 103.7 px in radius, which stands 0.25 unit left and 0.8 up of the transparent pocket's centroid: the inner shadow is
    /// thick at the bottom) over the 61-unit arts 321 and 323 of the bottom strip of the two-strip screens.</summary>
    public const double MenuRingOpeningX = 127.91, MenuRingOpeningY = 126.09, MenuRingButtonUnits = 61, MenuRingMaster = 258;

    /// <summary>ARC-UI-5407: the same for <c>hardware.hud_slot</c> (138 x 144 master px; the transparent opening is 111.6 x 110.6 px from 11.4, 15.2 since ARC-UI-5836; the centre below is the one that puts the frame on the original's place) over the 32-unit hotkey slot. The opening is smaller than the slot (115.2 px), so when it
    /// stands on the slot's centre the icon covers its edge and no dark strip of the well shows beside the icon.</summary>
    public const double SlotOpeningX = 69, SlotOpeningY = 73, SlotOpeningWidth = 111.6, SlotOpeningHeight = 110.6;

    /// <summary>The middle of a rivet's dome in the master px of its part, 30 x 30 (<c>tools/steamwoven_ui/strips/top_strip_parts.py</c>, <c>rivet</c>).</summary>
    public const double TopRivetX = 15, TopRivetY = 12.77;

    /// <summary>The opening centre in master px and the button's side in units of an anchored ring part; a rivet is anchored by its own middle.</summary>
    private static (double X, double Y, double Units, double ShiftX, double ShiftY) RingOf(string part) =>
        part == "hardware.hud_top_ring" ? (TopRingOpeningX, TopRingOpeningY, TopRingButtonUnits, TopRingDiscShiftX, TopRingDiscShiftY)
        : part == "hardware.menu_ring" ? (MenuRingOpeningX, MenuRingOpeningY, MenuRingButtonUnits, 0, 0)
        : SteamwovenKitTable.IsTopRivet(part) ? (TopRivetX, TopRivetY, 0, 0, 0)
        : part == "hardware.hud_slot" ? (SlotOpeningX, SlotOpeningY, HotkeyBarRules.IconSize, 0, 0) : (RingOpeningX, RingOpeningY, RingButtonUnits, RingDiscShiftX, RingDiscShiftY);

    /// <summary>The top left of an anchored ring: the centre of its opening (<paramref name="ring"/>'s master px, scaled by the drawn size over the master size) on the centre of the button (its top left snapped to whole pixels,
    /// <paramref name="unit"/> device px a unit) plus the shift of the dome (the layer's <paramref name="disc"/>, else the ring's own), rounded to whole device pixels (halves up).</summary>
    private static (int Left, int Top) AnchoredAt(double buttonX, double buttonY, double unit, (double X, double Y, double Units, double ShiftX, double ShiftY) ring, (double X, double Y)? disc, int masterW, int masterH, int width, int height)
    {
        var (shiftX, shiftY) = disc ?? (ring.ShiftX, ring.ShiftY);
        var half = ring.Units * unit / 2;
        return ((int)Math.Floor(buttonX + half + shiftX * unit - ring.X / masterW * width + 0.5), (int)Math.Floor(buttonY + half + shiftY * unit - ring.Y / masterH * height + 0.5));
    }

    /// <summary>The side of the face a bar's ring stands round, in the ring's master px: the top strip's plate is 84 px about its middle at the ring's scale, the bottom strip's 39-unit faces 3.6 px a unit.</summary>
    private static double FaceMaster(string ring) => ring == "hardware.hud_top_ring" ? TopRoundMaster : RingButtonUnits * 3.6;

    /// <summary>
    /// ARC-UI-5869: where the face of the round bar button <paramref name="button"/> is drawn, in device pixels: its middle on the opening of its ring as <paramref name="strip"/> (the button's strip as the kit draws it) has it, at the ring's own scale.
    /// The top strip's ring is whole pixels (the bottom strip's stands between them, <see cref="SteamwovenKitDraw.Place"/>); the face takes the fraction, so the two are concentric at every window size (rounded each by itself they stood up to half a pixel apart: 0.2 unit at 2560 x 1440, 0.4 at 1024 x 768). Null when the
    /// strip is not the kit's or the button has no ring: the face then stands on the button's rectangle.
    /// </summary>
    public static (double X, double Y, double Side)? RingedFace(SteamwovenKitStripPlan? strip, AreaBarButton button)
    {
        if (strip is null) return null;
        var place = AreaGameBarLayout.Spec(button);
        var layers = SteamwovenKitTable.Strips[place.Strip].Layers;
        var (left, top, _, _) = AreaGameBarLayout.StripRect(place.Strip);
        for (var i = 0; i < layers.Count; i++)
        {
            if (layers[i].Part is not ("hardware.hud_top_ring" or "hardware.hud_ring") || layers[i].Button != (place.X - left, place.Y - top)) continue;
            var (drawn, (openX, openY, _, _, _)) = (strip.Layers[i], RingOf(layers[i].Part));
            var ring = drawn.Place ?? new(drawn.Rect.X, drawn.Rect.Y, drawn.Rect.Width, drawn.Rect.Height);
            var (masterW, masterH) = layers[i].Part == "hardware.hud_top_ring" ? (TopRingMaster, TopRingMaster) : (RingMasterWidth, RingMasterHeight);
            var side = FaceMaster(layers[i].Part) * ring.Width / masterW;
            return (ring.X + openX / masterW * ring.Width - side / 2, ring.Y + openY / masterH * ring.Height - side / 2, side);
        }
        return null;
    }

    /// <summary>The master length of a part of the set: its baked length over the step, exact.</summary>
    public static int Master(SteamwovenKitSet set, int bakedLength)
    {
        var step = SteamwovenGrid.StepScale(set.Step);
        return checked((int)(bakedLength * step.Denominator / step.Numerator));
    }

    private static SteamwovenKitDraw Draw(SteamwovenKitPart part, PixelRect rect, PixelRect clip) =>
        new(part.Id, rect, Intersect(rect, clip), part.Width == rect.Width && part.Height == rect.Height);

    private static PixelRect Intersect(PixelRect a, PixelRect b)
    {
        var (left, top) = (Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
        var (right, bottom) = (Math.Min(a.Right, b.Right), Math.Min(a.Bottom, b.Bottom));
        return right <= left || bottom <= top ? new PixelRect(left, top, 0, 0) : PixelRect.FromEdges(left, top, right, bottom);
    }

    /// <summary>The strip's art and layers from the kit, or the missing parts. The art must be the composition's 2880 px wide at the set's step.</summary>
    public static SteamwovenKitResult<SteamwovenKitStripPlan> Strip(SteamwovenHudPlan plan, SteamwovenKitSet set, AreaBarStrip strip, IReadOnlyDictionary<AreaBarStrip, SteamwovenKitStripSpec>? table = null)
    {
        var column = plan.Column;
        var spec = (table ?? SteamwovenKitTable.Strips)[strip];
        var missing = new List<string>();
        var board = Need(set, spec.Board, missing);
        if (board is { } b && b.Width != SteamwovenGrid.BakedLength(SteamwovenKitTable.CompositionMasterWidth, set.Step)) { missing.Add(spec.Board + " (not 2880 px wide at the step)"); board = null; }
        var layers = spec.Layers.Select(layer => (layer, part: Need(set, layer.Part, missing))).ToList();
        if (missing.Count > 0 || board is not { } boardPart) return new(null, Skipped(set, missing));
        var rect = strip == AreaBarStrip.Top ? column.TopStrip : column.BottomStrip;
        var placed = new List<SteamwovenKitDraw>(layers.Count);
        foreach (var (layer, part) in layers)
        {
            var p = part!.Value;
            var (masterW, masterH) = (Master(set, p.Width), Master(set, p.Height));
            var (width, height) = (Device(plan, layer.MasterX + masterW) - Device(plan, layer.MasterX), Device(plan, layer.MasterY + masterH) - Device(plan, layer.MasterY));
            var (laidLeft, laidTop) = (rect.X + Device(plan, layer.MasterX), rect.Y + Device(plan, layer.MasterY));
            if (layer.Button is { } button)
            {
                // ARC-UI-5869: a ring's size is its master's alone: with the edges rounded one by one (SWI-LAY-7) the Sleep ring was 38 x 39 px at 1024 x 768, no circle.
                (width, height) = (Device(plan, masterW), Device(plan, masterH));
                // The button stands at the strip's corner plus its place in units at the strip's own scale (rect.Width / 800 px a unit), and the engine snaps its top left to whole pixels; the layer's opening is put on its centre.
                var unit = (double)rect.Width / AreaGameBarLayout.ScreenWidth;
                // ARC-UI-5869: a round button's face goes with its ring (RingedFace), so the ring is rounded once, from the original's own place; a hotkey slot's icon stands on its snapped corner, and its frame with it.
                var (placeX, placeY) = (rect.X + button.X * unit, rect.Y + button.Y * unit);
                var (buttonX, buttonY) = layer.Part == "hardware.hud_slot" ? (Math.Floor(placeX + 0.5), Math.Floor(placeY + 0.5)) : (placeX, placeY);
                var ring = RingOf(layer.Part);
                (laidLeft, laidTop) = AnchoredAt(buttonX, buttonY, unit, ring, layer.Disc, masterW, masterH, width, height);
            }
            var edges = PixelRect.FromEdges(laidLeft, laidTop, laidLeft + width, laidTop + height);
            placed.Add(Draw(p, edges, rect) with { Place = PlaceOf(plan, rect, layer, masterW, masterH) });
        }
        var frame = new PixelRect(0, 0, plan.Layout.WindowWidth, plan.Layout.WindowHeight);
        SteamwovenKitDraw?[] shadows = [EndShadow(set, spec.ShadowLeft, rect, frame, true), EndShadow(set, spec.ShadowRight, rect, frame, false)];
        return new(new SteamwovenKitStripPlan(Draw(boardPart, rect, rect), placed, [.. shadows.OfType<SteamwovenKitDraw>()]), []);
    }

    /// <summary>The place of a part that is not rounded to whole pixels: a big ring of the bottom strip with its opening on the original's ring, the lamp's housing at its table place, a rivet of the top strip on the original's. Null for every other layer.</summary>
    private static SteamwovenKitPlace? PlaceOf(SteamwovenHudPlan plan, PixelRect strip, SteamwovenKitLayer layer, int masterW, int masterH)
    {
        var scale = (double)plan.Layout.Scale.Numerator / plan.Layout.Scale.Denominator;
        var (width, height) = (masterW * scale, masterH * scale);
        if (layer.Part == SteamwovenKitTable.LampHousing) return new(strip.X + layer.MasterX * scale, strip.Y + layer.MasterY * scale, width, height);
        if (SteamwovenKitTable.IsTopRivet(layer.Part)) return RivetPlace(layer, strip.X, strip.Y, (double)strip.Width / AreaGameBarLayout.ScreenWidth, masterW, masterH);
        if (layer.Part != "hardware.hud_ring" || layer.Button is not { } button) return null;
        var unit = (double)strip.Width / AreaGameBarLayout.ScreenWidth;
        return new(strip.X + (button.X + RingButtonUnits / 2 + RingDiscShiftX) * unit - RingOpeningX * scale, strip.Y + (button.Y + RingButtonUnits / 2 + RingDiscShiftY) * unit - RingOpeningY * scale, width, height);
    }

    /// <summary>Where a rivet is drawn on a strip whose corner is at (<paramref name="x"/>, <paramref name="y"/>) and whose unit is <paramref name="unit"/> device px: its middle on the original's, its size the master's at that scale.</summary>
    private static SteamwovenKitPlace? RivetPlace(SteamwovenKitLayer layer, double x, double y, double unit, int masterW, int masterH)
    {
        var (scale, (centreX, centreY)) = (unit * AreaGameBarLayout.ScreenWidth / SteamwovenKitTable.CompositionMasterWidth, layer.Button!.Value);
        return new(x + centreX * unit - TopRivetX * scale, y + centreY * unit - TopRivetY * scale, masterW * scale, masterH * scale);
    }

    /// <summary>
    /// ARC-UI-5805: the lit sections of the experience strip over the kit's bottom strip, by art number: each laid by the same rounding as the strip's layers, so its tube stands on the tube of the unit under it. All ten or none (a strip of two
    /// kinds of lamp is worse than the pack's own): null with the parts that are missing or have another size than the table's.
    /// </summary>
    public static SteamwovenKitResult<IReadOnlyDictionary<int, SteamwovenKitDraw>> ExperienceSections(SteamwovenHudPlan plan, SteamwovenKitSet set)
    {
        var strip = plan.Column.BottomStrip;
        var (missing, draws) = (new List<string>(), new Dictionary<int, SteamwovenKitDraw>());
        foreach (var (art, section) in SteamwovenKitTable.ExperienceSections)
        {
            if (Held(set, section.Part, section.MasterWidth, section.MasterHeight) is not { } part) { missing.Add(section.Part); continue; }
            draws[art] = Draw(part, PixelRect.FromEdges(strip.X + Device(plan, section.MasterX), strip.Y + Device(plan, section.MasterY),
                strip.X + Device(plan, section.MasterX + section.MasterWidth), strip.Y + Device(plan, section.MasterY + section.MasterHeight)), strip);
        }
        return missing.Count > 0 ? new(null, missing) : new(draws, []);
    }

    /// <summary>
    /// ARC-UI-5347 (SWI-LAY-12): the soft shadow outside one end of a strip: the end cap's outer columns, laid so that the shadow's darkest column touches the strip. The draw's rectangle is the whole cap, as high as the strip and as wide as its own
    /// proportion says, moved over the strip by its brass bar; the clip keeps only what lies outside the strip and inside the window, so no brass is drawn (none at 4:3, which has no side). The clip ends at the last device column whose centre
    /// samples shadow pixels only, with linear filtering too. Null without the part, or when it is not a cap of the known width (its shadow could not be told from its brass).
    /// </summary>
    private static SteamwovenKitDraw? EndShadow(SteamwovenKitSet set, string? id, PixelRect strip, PixelRect window, bool left)
    {
        if (id is null || !set.TryGet(id, out var cap) || cap.Height <= 0 || cap.Width != SteamwovenGrid.BakedLength(SteamwovenKitTable.CapMasterWidth, set.Step)) return null;
        var width = Math.Max(1, (int)Math.Round((double)cap.Width * strip.Height / cap.Height, MidpointRounding.AwayFromZero));
        var baked = SteamwovenGrid.BakedLength(SteamwovenKitTable.CapShadowMasterWidth, set.Step);
        var shadow = (int)Math.Floor((baked - 0.5) * width / cap.Width + 0.5);
        if (shadow <= 0) return null;
        var rect = new PixelRect(left ? strip.X - shadow : strip.Right - (width - shadow), strip.Y, width, strip.Height);
        var clip = Intersect(new PixelRect(left ? strip.X - shadow : strip.Right, strip.Y, shadow, strip.Height), window);
        return clip.Width == 0 ? null : new SteamwovenKitDraw(cap.Id, rect, clip, cap.Width == rect.Width && cap.Height == rect.Height);
    }

    /// <summary>ARC-DEV-3475: logs each entry of a plan's missing list (<c>id</c> or <c>id (reason)</c>) once per part and returns the list.</summary>
    private static IReadOnlyList<string> Skipped(SteamwovenKitSet set, IReadOnlyList<string> missing)
    {
        foreach (var entry in missing)
        {
            var note = entry.IndexOf(" (", StringComparison.Ordinal);
            set.Skips?.Report(note < 0 ? entry : entry[..note], set.Step, note < 0 ? "not in the set" : entry[(note + 2)..^1]);
        }
        return missing;
    }

    /// <summary>ARC-DEV-3475: the part <paramref name="id"/> of the set, or null with the skip logged.</summary>
    private static SteamwovenKitPart? Held(SteamwovenKitSet set, string id)
    {
        if (set.TryGet(id, out var part)) return part;
        set.Skips?.Report(id, set.Step, "not in the set");
        return null;
    }

    /// <summary>ARC-DEV-3475: <see cref="Held(SteamwovenKitSet, string)"/> for a part that counts only at <paramref name="masterWidth"/> by <paramref name="masterHeight"/> master px at the set's step.</summary>
    private static SteamwovenKitPart? Held(SteamwovenKitSet set, string id, int masterWidth, int masterHeight)
    {
        if (Held(set, id) is not { } part) return null;
        if (part.Width == SteamwovenGrid.BakedLength(masterWidth, set.Step) && part.Height == SteamwovenGrid.BakedLength(masterHeight, set.Step)) return part;
        set.Skips?.Report(id, set.Step, "wrong size");
        return null;
    }

    private static SteamwovenKitPart? Need(SteamwovenKitSet set, string id, List<string> missing)
    {
        if (set.TryGet(id, out var part)) return part;
        missing.Add(id);
        return null;
    }

    /// <summary>
    /// The kit background of a window in the window zone: its pieces left to right, each the zone's height, meeting at edges rounded from their master position (the two-part window's split at 1290 px, SWI-BDR-5) and together
    /// exactly the zone (SWI-BDR-2, no gap). A piece the set lacks or holds at a size other than the table's makes the whole background missing.
    /// </summary>
    public static SteamwovenKitResult<IReadOnlyList<SteamwovenKitDraw>> Background(SteamwovenHudPlan plan, SteamwovenKitSet set, SteamwovenKitWindow window, IReadOnlyDictionary<SteamwovenKitWindow, SteamwovenKitWindowSpec>? table = null)
    {
        var spec = (table ?? SteamwovenKitTable.Windows)[window];
        var zone = SteamwovenWindowZone.ZoneOf(plan);
        var missing = new List<string>();
        var parts = new List<SteamwovenKitPart>();
        foreach (var (id, width) in spec.Pieces)
        {
            if (!set.TryGet(id, out var part)) { missing.Add(id); continue; }
            if (part.Width != SteamwovenGrid.BakedLength(width, set.Step) || part.Height != SteamwovenGrid.BakedLength(SteamwovenKitTable.ZoneMasterHeight, set.Step)) { missing.Add(id + " (wrong size)"); continue; }
            parts.Add(part);
        }
        if (missing.Count > 0) return new(null, Skipped(set, missing));
        var draws = new List<SteamwovenKitDraw>(parts.Count);
        var (cursor, left) = (0, zone.X);
        for (var i = 0; i < parts.Count; i++)
        {
            cursor += spec.Pieces[i].MasterWidth;
            var right = i == parts.Count - 1 ? zone.Right : zone.X + Device(plan, cursor);
            var rect = PixelRect.FromEdges(left, zone.Y, right, zone.Bottom);
            draws.Add(Draw(parts[i], rect, rect));
            left = right;
        }
        return new(draws, []);
    }

    /// <summary>
    /// ARC-UI-3038 (census M05, M06): the kit parts of a two-strip screen on its plate in the window: the top strip, the body background and the bottom strip, each with its rectangle in device pixels. The plate is the column menu's fitted
    /// 800 × 600 (<paramref name="plan"/>: its zone and its device pixels per unit); the strips and the body meet at edges rounded from their unit positions (41 and 441, halves up) and together are exactly the plate (no gap), the strips scaled into
    /// their rows, the body exactly its own 800 × 400. The strip arts must be the composition's 2880 px wide at the step (their heights are the decided 150 and 570 master px and are not checked, as the HUD strips'); the body must be
    /// 2880 × 1440. A part the set lacks or holds at another size makes the whole screen missing and names it, so the viewer draws the screen's own art whole (SWI-RUN-3): a half kit, half original screen never happens.
    /// </summary>
    /// <summary>ARC-UI-3041: the device offset of a body joint at <paramref name="masterX"/> master px (3.6 an original unit) on a plate <paramref name="plateHeight"/> device px high (600 units), halves up, in exact integer arithmetic.</summary>
    internal static int JointDevice(int masterX, int plateHeight) => (int)((2L * masterX * plateHeight + 2160) / 4320);

    /// <remarks>ARC-UI-3041: a screen whose body is a game window (<see cref="SteamwovenKitScreenSpec.BodyWindow"/>) lays that window's kit background in the body: its pieces left to right across the plate, meeting at edges rounded from their master
    /// position (3.6 master px an original unit) and together exactly the body (SWI-BDR-5); <paramref name="bodyWindow"/> picks the window's variant (the barter window of a follower merchant, <see cref="SteamwovenKitWindow.BarterFollower"/>) and is ignored by
    /// a screen with a body part of its own. A piece the set lacks or holds at another size makes the whole screen missing, as any other part.</remarks>
    public static SteamwovenKitResult<SteamwovenKitScreenPlan> Screen(SteamwovenFullScreenPlan plan, SteamwovenKitSet set, SteamwovenKitScreen screen, IReadOnlyDictionary<SteamwovenKitScreen, SteamwovenKitScreenSpec>? table = null,
        SteamwovenKitWindow? bodyWindow = null)
    {
        var spec = (table ?? SteamwovenKitTable.Screens)[screen];
        var missing = new List<string>();
        var width = SteamwovenGrid.BakedLength(SteamwovenKitTable.CompositionMasterWidth, set.Step);
        var bodyHeight = SteamwovenGrid.BakedLength(SteamwovenKitTable.ZoneMasterHeight, set.Step);
        SteamwovenKitPart? Strip(string id)
        {
            if (!set.TryGet(id, out var part)) { missing.Add(id); return null; }
            if (part.Width != width) { missing.Add(id + " (not 2880 px wide at the step)"); return null; }
            return part;
        }
        var top = Strip(spec.TopStrip);
        var bottom = Strip(spec.BottomStrip);
        // The body: a part of its own (2880 × 1440), or the pieces of the kit background of its window (each its own master width, 1440 high).
        var window = spec.BodyWindow is { } own ? bodyWindow ?? own : (SteamwovenKitWindow?)null;
        var bodyPieces = new List<(SteamwovenKitPart Part, int MasterEnd)>();
        if (window is { } held)
        {
            var cursor = 0;
            foreach (var (id, pieceWidth) in SteamwovenKitTable.Windows[held].Pieces)
            {
                cursor += pieceWidth;
                if (!set.TryGet(id, out var piece)) missing.Add(id);
                else if (piece.Width != SteamwovenGrid.BakedLength(pieceWidth, set.Step) || piece.Height != bodyHeight) missing.Add(id + " (wrong size)");
                else bodyPieces.Add((piece, cursor));
            }
        }
        else if (spec.Body is not { } bodyId) throw new InvalidOperationException($"ARC-UI-3041: the {screen} screen names neither a body part nor a body window");
        else if (!set.TryGet(bodyId, out var bodyPart)) missing.Add(bodyId);
        else if (bodyPart.Width != width || bodyPart.Height != bodyHeight) missing.Add(bodyId + " (wrong size)");
        else bodyPieces.Add((bodyPart, SteamwovenKitTable.CompositionMasterWidth));
        // ARC-UI-3260: the hardware layers of the two strips; each part must be in the set.
        SteamwovenKitPart?[] NeedLayers(IReadOnlyList<SteamwovenKitLayer>? layers) => (layers ?? []).Select(layer => Need(set, layer.Part, missing)).ToArray();
        var (topLayerParts, bottomLayerParts) = (NeedLayers(spec.TopLayers), NeedLayers(spec.BottomLayers));
        if (missing.Count > 0 || top is not { } topPart || bottom is not { } bottomPart || bodyPieces.Count == 0) return new(null, Skipped(set, missing));
        var zone = plan.Zone;
        int Edge(int units) => zone.Y + (int)Math.Round(units * plan.Factor, MidpointRounding.AwayFromZero);
        var (bodyTop, bodyBottom) = (Edge(SteamwovenKitTable.TwoStripBodyTopUnits), Edge(SteamwovenKitTable.TwoStripBodyBottomUnits));
        var topRect = PixelRect.FromEdges(zone.X, zone.Y, zone.Right, bodyTop);
        var bottomRect = PixelRect.FromEdges(zone.X, bodyBottom, zone.Right, zone.Bottom);
        var bodyDraws = new List<SteamwovenKitDraw>(bodyPieces.Count);
        var left = zone.X;
        for (var i = 0; i < bodyPieces.Count; i++)
        {
            // The pieces meet at the master position of their joint (3.6 master px an original unit); the last one ends at the plate's right edge.
            var right = i == bodyPieces.Count - 1 ? zone.Right : zone.X + JointDevice(bodyPieces[i].MasterEnd, zone.Bottom - zone.Y);
            var rect = PixelRect.FromEdges(left, bodyTop, right, bodyBottom);
            bodyDraws.Add(Draw(bodyPieces[i].Part, rect, rect));
            left = right;
        }
        var layerDraws = new List<SteamwovenKitDraw>();
        void Lay(IReadOnlyList<SteamwovenKitLayer>? layers, SteamwovenKitPart?[] parts, SteamwovenKitPart strip, PixelRect rect, int stripUnitsY)
        {
            // The strip is drawn stretched to its rectangle, so its hardware is: a layer's master position and size scale by the strip's own ratio on each axis, the edges rounded one by one (halves up).
            long masterWidth = SteamwovenKitTable.CompositionMasterWidth, masterHeight = Master(set, strip.Height);
            for (var i = 0; i < (layers?.Count ?? 0); i++)
            {
                var (layer, part) = (layers![i], parts[i]!.Value);
                int X(int master) => rect.X + (int)((2 * master * rect.Width + masterWidth) / (2 * masterWidth));   // exact integer arithmetic, halves up
                int Y(int master) => rect.Y + (int)((2 * master * rect.Height + masterHeight) / (2 * masterHeight));
                var edges = PixelRect.FromEdges(X(layer.MasterX), Y(layer.MasterY), X(layer.MasterX + Master(set, part.Width)), Y(layer.MasterY + Master(set, part.Height)));
                if (layer.Button is { } button)
                {
                    // ARC-UI-4391: a ring anchored to its button. The button's art stands at the plate's corner plus its place in units (the strip starts at stripUnitsY) at the plate's own scale; unlike a strip button's it is not snapped
                    // to whole pixels (the screen's view draws it at the fraction, measured on the render: the dome stands within 0.1 px of the unsnapped place). The ring keeps the size its grid position gives, and its opening goes on the dome.
                    var (buttonX, buttonY) = (zone.X + button.X * plan.Factor, zone.Y + (stripUnitsY + button.Y) * plan.Factor);
                    var (left, top) = AnchoredAt(buttonX, buttonY, plan.Factor, RingOf(layer.Part), layer.Disc, Master(set, part.Width), Master(set, part.Height), edges.Width, edges.Height);
                    edges = PixelRect.FromEdges(left, top, left + edges.Width, top + edges.Height);
                }
                var place = SteamwovenKitTable.IsTopRivet(layer.Part) ? RivetPlace(layer, zone.X, zone.Y + stripUnitsY * plan.Factor, plan.Factor, Master(set, part.Width), Master(set, part.Height)) : null;
                var laid = Draw(part, edges, rect);
                layerDraws.Add(place is null ? laid : laid with { Place = place, Exact = false });
            }
        }
        Lay(spec.TopLayers, topLayerParts, topPart, topRect, 0);
        Lay(spec.BottomLayers, bottomLayerParts, bottomPart, bottomRect, SteamwovenKitTable.TwoStripBodyBottomUnits);
        return new(new SteamwovenKitScreenPlan(Draw(topPart, topRect, topRect), bodyDraws[0], Draw(bottomPart, bottomRect, bottomRect), bodyDraws.Count > 1 ? bodyDraws.Skip(1).ToList() : null, layerDraws.Count > 0 ? layerDraws : null), []);
    }

    /// <summary>ARC-UI-3038 (AC2): the original arts a two-strip screen draws itself as its backdrop: its two strips and its body background, or none while the kit has the whole screen (the screen's own content, the preview, the list,
    /// the buttons, stays as before).</summary>
    public static IReadOnlyList<int> OwnBackdropArts(SteamwovenKitScreen screen, bool kitScreen) => kitScreen ? [] : SteamwovenKitTable.Screens[screen].OwnArts;

    /// <summary>The window of an interface mode stack (bottom first) that has a kit background: the mode nearest the top that is one of the covered windows; a dialog or sleep view on top, or another window (the loot window) on top, has none (the pack's frame stays until its integration issue; the barter window has its own, ARC-UI-3033).</summary>
    public static SteamwovenKitWindow? WindowOf(IReadOnlyList<InterfaceMode> stack) => WindowOf(stack, null);

    /// <summary>ARC-UI-3033: as <see cref="WindowOf(IReadOnlyList{InterfaceMode})"/>, told how the barter window stands: the merchant's background art (825 picks the follower's variant) and whether its frame lies in the window zone (the frame
    /// docked in the opening shop's screen, or the diagnostic look, is not in it, so it keeps the pack's look (the Legacy art where the pack lacks it) and has no kit background). Without <paramref name="barter"/> the barter window is the plain one.</summary>
    /// <remarks>ARC-UI-3034: <paramref name="reading"/> tells the background art the reading window shows in the original's look (null: the diagnostic look); an art without a sheet in <see cref="SteamwovenKitTable.ReadingSheets"/> has no
    /// kit background, so the window keeps its own art whole.</remarks>
    public static SteamwovenKitWindow? WindowOf(IReadOnlyList<InterfaceMode> stack, SteamwovenKitBarterState? barter, int? reading = null)
    {
        for (var i = stack.Count - 1; i >= 0; i--)
        {
            if (WindowOf(stack[i]) is { } window)
            {
                if (window == SteamwovenKitWindow.Barter && barter is { } state)
                    return !state.InZone ? null : AreaBarterArtLayout.CycleShown(state.Background) ? SteamwovenKitWindow.BarterFollower : SteamwovenKitWindow.Barter;
                if (window == SteamwovenKitWindow.Reading && !(reading is { } art && SteamwovenKitTable.ReadingSheets.ContainsKey(art))) return null;
                return window;
            }
            if (SteamwovenBackdrops.FamilyOf(stack[i]) is not null || stack[i] is InterfaceMode.Dialog or InterfaceMode.Sleep) return null;
        }
        return null;
    }

    public static SteamwovenKitWindow? WindowOf(InterfaceMode mode) => mode switch
    {
        // ARC-UI-3032: the loot window (with the body's doll), the steal window and See Contents (census G02, G04).
        InterfaceMode.Loot or InterfaceMode.Steal => SteamwovenKitWindow.Loot,
        // The identify and repair windows (modes 5 and 6, census G17) stand on the inventory's two arts (221 and 223).
        InterfaceMode.Inventory or InterfaceMode.InventoryKind5 or InterfaceMode.InventoryKind6 => SteamwovenKitWindow.Inventory,
        InterfaceMode.Character => SteamwovenKitWindow.Character,
        InterfaceMode.Logbook => SteamwovenKitWindow.Logbook,
        InterfaceMode.Book => SteamwovenKitWindow.Reading,
        InterfaceMode.WorldMap => SteamwovenKitWindow.WorldMap,
        InterfaceMode.Schematic => SteamwovenKitWindow.Schematic,
        InterfaceMode.Barter => SteamwovenKitWindow.Barter,
        _ => null,
    };

    /// <summary>ARC-UI-3033: the part of an overlay when the set holds it at the overlay's size at the step, else null (the window keeps its own art for it).</summary>
    public static SteamwovenKitPart? Overlay(SteamwovenKitSet set, SteamwovenKitOverlay overlay) =>
        Held(set, overlay.Part, overlay.MasterWidth, overlay.MasterHeight);

    /// <summary>
    /// ARC-UI-3032: the kit part that replaces the original doll cover <paramref name="art"/> (349, 341) of the loot window: the part of the set when it is the table's size at the step, else null (the original art stays; the
    /// background still shows from the kit). The part's drawn size in original units is <see cref="CoverUnits"/>.
    /// </summary>
    public static SteamwovenKitPart? Cover(SteamwovenKitSet set, int art) =>
        SteamwovenKitTable.Covers.TryGetValue(art, out var cover) ? Held(set, cover.Part, cover.MasterWidth, cover.MasterHeight) : null;

    /// <summary>ARC-UI-3098: the kit part of a fixture when the set holds it at the table's size at the step, else null (the window draws its plain stand-in for that detail, <c>AreaKitStandIns</c>).</summary>
    public static SteamwovenKitPart? Fixture(SteamwovenKitSet set, string id) =>
        SteamwovenKitTable.PartUnits(id) is { } units ? Held(set, id, SteamwovenKitTable.MasterOf(units.Width), SteamwovenKitTable.MasterOf(units.Height)) : null;

    /// <summary>ARC-UI-4230: the kit part of the record with art <paramref name="art"/> when the set holds it at the record's size at the step, else null (the window draws the record's original art, as before).</summary>
    public static SteamwovenKitPart? Record(SteamwovenKitSet set, int art) =>
        SteamwovenKitTable.SchematicRecords.TryGetValue(art, out var id) ? Held(set, id, SteamwovenKitTable.MasterOf(SteamwovenKitTable.SchematicRecordUnits.Width), SteamwovenKitTable.MasterOf(SteamwovenKitTable.SchematicRecordUnits.Height)) : null;

    /// <summary>ARC-UI-3296: the lens ring part <paramref name="id"/> (<see cref="AreaKitLens"/>) when the set holds it at the ring's size at the step, else null (the window draws the old lens art).</summary>
    public static SteamwovenKitPart? LensRing(SteamwovenKitSet set, string id) => Held(set, id, AreaKitLens.RingMaster, AreaKitLens.RingMaster);

    /// <summary>The size of a cover in original units: its master size over 3.6 master px per unit.</summary>
    public static (double Width, double Height) CoverUnits(SteamwovenKitCover cover) => (cover.MasterWidth / SteamwovenKitTable.MasterPerUnit, cover.MasterHeight / SteamwovenKitTable.MasterPerUnit);

    /// <summary>
    /// ARC-UI-3032 (AC2): the background arts the loot window draws itself in the loot, steal and See Contents modes: the loot art 234 and the pack art 221 over the whole frame, or none while the kit background shows under
    /// the window (the window is then drawn over it; the view-window art over the round view and every item layer stay as before).
    /// </summary>
    public static IReadOnlyList<int> LootBackgroundArts(bool kitBackground) => kitBackground ? [] : [AreaLootArtLayout.LootArt, AreaInventoryArtLayout.PackArt];

    /// <summary>
    /// ARC-UI-3035 (AC2): the kit sheet that replaces the character sheet page's own panel art <paramref name="art"/> (29, 30, 31, 567) or the logbook's page frame (261, ARC-UI-2930) or the reading window's paper (ARC-UI-3034): the part of the set when it is the table's size at the step, else null (the page keeps its art).
    /// It is asked for only while the kit background of the character window shows under the sheet (<see cref="WindowOf(InterfaceMode)"/>, the same for the hero's sheet and the NPC sheet of a dialog).
    /// </summary>
    public static SteamwovenKitPart? Sheet(SteamwovenKitSet set, int art) =>
        SteamwovenKitTable.Sheets.TryGetValue(art, out var sheet) || SteamwovenKitTable.LogbookSheets.TryGetValue(art, out sheet) || SteamwovenKitTable.ReadingSheets.TryGetValue(art, out sheet) ? Held(set, sheet.Part, sheet.MasterWidth, sheet.MasterHeight) : null;

    /// <summary>The kit plate of a full-screen menu's background art: the part of the set when it is the composition's size (2880 × 2160 at the step), else null (the pack's or the original's plate stays).</summary>
    public static SteamwovenKitPart? Plate(SteamwovenKitSet set, int art) =>
        SteamwovenKitTable.Plates.TryGetValue(art, out var id) ? Held(set, id, SteamwovenKitTable.CompositionMasterWidth, SteamwovenKitTable.FullScreenMasterHeight) : null;

    /// <summary>
    /// ARC-UI-3320: the kit faces of the round button shown with <paramref name="art"/> (<see cref="SteamwovenKitTable.RoundFaces"/>; ARC-UI-3347: <see cref="SteamwovenKitTable.RingFaces"/>), or null when the set has no idle face for it (a sheet
    /// page keeps the art's own frame through the round-part layer, ARC-UI-3101; a ringed button keeps the art's own frame as before). The pressed and hover faces count only at the idle face's size (a state that does not fit shows the idle face); the symbol is in the plate, so no glyph is asked for.
    /// </summary>
    public static SteamwovenKitFace? RoundFace(SteamwovenKitSet set, int art) =>
        (SteamwovenKitTable.RoundFaces.TryGetValue(art, out var face) || SteamwovenKitTable.RingFaces.TryGetValue(art, out face)) && Held(set, face) is { } idle ? Faces(set, face, idle) : null;

    /// <summary>
    /// ARC-UI-3341: the kit faces of the flat control the window shows with <paramref name="art"/> (<see cref="SteamwovenKitTable.WindowFaces"/>), or null when the set has no idle face at the table's size at the step (the window keeps the art's own
    /// frame). The pressed and hover faces count only at that size (a state that does not fit shows the idle face). ARC-UI-5209: a note tab of the logbook has a face only while <see cref="LogbookTabs"/> holds.
    /// </summary>
    public static SteamwovenKitFace? WindowFace(SteamwovenKitSet set, int art) =>
        AreaLogbookArtLayout.Tabs.Any(tab => tab.Art == art) && !LogbookTabs(set) ? null : HeldWindowFace(set, art);

    private static SteamwovenKitFace? HeldWindowFace(SteamwovenKitSet set, int art) =>
        SteamwovenKitTable.WindowFaces.TryGetValue(art, out var spec) && Held(set, spec.Part, spec.MasterWidth, spec.MasterHeight) is { } idle ? Faces(set, spec.Part, idle) : null;

    /// <summary>ARC-UI-5209: whether the set holds the logbook's seven note tabs, idle and pressed, at the table's size: they come from the kit together or not at all, because an art's own frame carries its old ground (page edge, cover and
    /// wood) and would stand beside the kit's bare flags.</summary>
    public static bool LogbookTabs(SteamwovenKitSet set) => AreaLogbookArtLayout.Tabs.All(tab => HeldWindowFace(set, tab.Art) is { Pressed: not null });

    /// <summary>
    /// ARC-UI-5230: the kit faces of the flat button shown with <paramref name="art"/> (<see cref="SteamwovenKitTable.FlatFaces"/>), or null when the set has no idle face at the table's size at the step (the view keeps the art's own frame). The pressed and hover
    /// faces count only at that size (a state that does not fit, or that the part does not have, shows the idle face; with <see cref="SteamwovenKitFlatSpec.EveryState"/> the button then has no kit face at all).
    /// </summary>
    public static SteamwovenKitFace? FlatFace(SteamwovenKitSet set, int art) =>
        SteamwovenKitTable.FlatFaces.TryGetValue(art, out var spec) && Held(set, spec.Part, spec.MasterWidth, spec.MasterHeight) is { } idle && Faces(set, spec.Part, idle) is var faces
        && (!spec.EveryState || faces is { Pressed: not null, Hover: not null }) ? faces : null;

    /// <summary>The kit's day strip and the night <paramref name="moonArt"/> of the clock window, or null when the set lacks any of the nine: day and night are cuts of one landscape, so the window never shows the kit's beside the pack's.</summary>
    public static (SteamwovenKitPart Day, SteamwovenKitPart Night)? ClockSky(SteamwovenKitSet set, int moonArt)
    {
        if (moonArt == AreaClockLayout.StripArt || !SteamwovenKitTable.ClockSky.ContainsKey(moonArt)) return null;
        var parts = new Dictionary<int, SteamwovenKitPart>();
        foreach (var (art, (id, width, height)) in SteamwovenKitTable.ClockSky)
        {
            if (Held(set, id, width, height) is not { } part) return null;
            parts[art] = part;
        }
        return (parts[AreaClockLayout.StripArt], parts[moonArt]);
    }

    /// <summary>ARC-UI-3335: the kit's panel of the pop-up art <paramref name="art"/> (<see cref="AreaKitPanels.Table"/>), or null when the set lacks it at the table's size.</summary>
    public static SteamwovenKitPart? Panel(SteamwovenKitSet set, int art) =>
        AreaKitPanels.Table.TryGetValue(art, out var spec) ? Held(set, spec.Part, spec.MasterWidth, spec.MasterHeight) : null;

    /// <summary>The centre of the lamp's socket in window pixels, in the housing as the kit's bottom strip draws it (<see cref="SteamwovenKitDraw.Place"/>), or null without a housing in <paramref name="strip"/>. (ARC-UI-5240, ARC-UI-5941)</summary>
    public static (double X, double Y)? LampSocketCentre(SteamwovenKitStripPlan? strip)
    {
        foreach (var layer in strip?.Layers ?? [])
            if (layer.PartId == SteamwovenKitTable.LampHousing && layer.Place is { } at)
                return (at.X + SteamwovenKitTable.LampSocketX / SteamwovenKitTable.LampHousingWidth * at.Width, at.Y + SteamwovenKitTable.LampSocketY / SteamwovenKitTable.LampHousingHeight * at.Height);
        return null;
    }

    /// <summary>ARC-UI-5240: the lamp's face for <paramref name="art"/> (<see cref="SteamwovenKitTable.LampFaces"/>), or null when the set lacks either lens at its size: the two stand at one place, so they are the kit's together or not at all.</summary>
    public static SteamwovenKitPart? LampFace(SteamwovenKitSet set, int art)
    {
        if (!SteamwovenKitTable.LampFaces.TryGetValue(art, out var wanted)) return null;
        SteamwovenKitPart? shown = null;
        foreach (var spec in SteamwovenKitTable.LampFaces.Values)
        {
            if (Held(set, spec.Part, spec.MasterWidth, spec.MasterHeight) is not { } part) return null;
            if (spec == wanted) shown = part;
        }
        return shown;
    }

    /// <summary>ARC-DEV-3475: the pressed or hover part <paramref name="id"/> at <paramref name="idle"/>'s size, else null. An absent one is no skip (not every face has both states; the idle face is the design), one of another size is logged.</summary>
    private static SteamwovenKitPart? StateOf(SteamwovenKitSet set, string id, SteamwovenKitPart idle)
    {
        if (!set.TryGet(id, out var part)) return null;
        if (part.Width == idle.Width && part.Height == idle.Height) return part;
        set.Skips?.Report(id, set.Step, "not the idle face's size");
        return null;
    }

    private static SteamwovenKitFace Faces(SteamwovenKitSet set, string plate, SteamwovenKitPart idle)
    {
        SteamwovenKitPart? State(string suffix) => StateOf(set, plate + suffix, idle);
        return new SteamwovenKitFace(idle, State("_pressed"), State("_hover"));
    }

    /// <summary>
    /// The layers of a bar button the bar shows with <paramref name="art"/>, bottom first: its face (the plate, or the lit face of a light button), its glyph (the symbol on a transparent background at the face's size, ARC-UI-3096)
    /// and, over them, the overlay of the look when the set has one (<c>&lt;face&gt;_hover</c> for a hovered button, <c>&lt;face&gt;_pressed</c> for a pressed one; the original has no disabled frame, SWI-KIT-5). All or nothing: empty
    /// when the set has no face, or no glyph at the face's size, because a plate alone is a button without its symbol; the button then keeps the pack's or the Legacy art. The ring round a button is the strip's hardware layer
    /// (SWI-LAY-12), not a layer of the button. The glyph and overlay names are the convention of this runtime until the buttons' batch ([#2482](https://github.com/Simarglok/arcanum-steamwoven/issues/2482)) fixes the sheets.
    /// <paramref name="button"/> tells the two buttons that share art 137 apart.
    /// </summary>
    public static IReadOnlyList<SteamwovenKitPart> ButtonLayers(SteamwovenKitSet set, int art, AreaBarButtonLook look, AreaBarButton? button = null)
    {
        if (!SteamwovenKitTable.ButtonFaces.TryGetValue(art, out var face) || Held(set, face) is not { } plate) return [];
        return SteamwovenKitTable.GlyphOf(button, art) is { } glyph ? Layers(set, face, plate, glyph, look) : [];
    }

    /// <summary>
    /// ARC-UI-5666: the layers of the round button shown with <paramref name="art"/> (<see cref="SteamwovenKitTable.LayeredFaces"/>), bottom first, by the rules of <see cref="ButtonLayers"/>: the plate, the symbol and the overlay of
    /// <paramref name="look"/> when the set has one; empty when the set has no plate or no symbol of its size (the view draws the art's own frame).
    /// </summary>
    public static IReadOnlyList<SteamwovenKitPart> LayeredFace(SteamwovenKitSet set, int art, AreaBarButtonLook look)
    {
        if (!SteamwovenKitTable.LayeredFaces.TryGetValue(art, out var name)) return [];
        var ids = SteamwovenKitTable.SheetButtonLayers(name);
        return Held(set, ids.Plate) is { } plate ? Layers(set, ids.Plate, plate, ids.Glyph, look) : [];
    }

    /// <summary>
    /// ARC-UI-5671: true when the set holds every part of the options controls at its size: both plates and, for both arrows, the plate, the symbol and the overlays of the hover and pressed looks. With one of them missing the
    /// options page keeps its old plates and its old arrows (<see cref="SteamwovenKitTable.OptionPlateArts"/>).
    /// </summary>
    public static bool OptionControls(SteamwovenKitSet set) =>
        SteamwovenKitTable.OptionPlateArts.All(art => FlatFace(set, art) is not null)
        && SteamwovenKitTable.OptionArrowArts.All(art => LayeredFace(set, art, AreaBarButtonLook.Hovered).Count == 3 && LayeredFace(set, art, AreaBarButtonLook.Down).Count == 3);

    /// <summary>
    /// ARC-UI-3352: true when the set holds every part of the schematic window's controls: the idle and pressed faces of the list tabs and of the assemble button's dome and all three pictures of its wells. With one missing the window keeps the arts'
    /// own frames for all of them.
    /// </summary>
    public static bool SchematicControls(SteamwovenKitSet set) =>
        SteamwovenKitTable.SchematicButtonArts.All(art => RoundFace(set, art) is { Pressed: not null })
        && SteamwovenKitTable.SchematicWellArts.All(art => FlatFace(set, art) is not null);

    private static IReadOnlyList<SteamwovenKitPart> Layers(SteamwovenKitSet set, string face, SteamwovenKitPart plate, string glyphId, AreaBarButtonLook look)
    {
        if (Held(set, glyphId) is not { } glyph) return [];
        if (glyph.Width != plate.Width || glyph.Height != plate.Height) { set.Skips?.Report(glyphId, set.Step, "not the face's size"); return []; }
        var layers = new List<SteamwovenKitPart> { plate, glyph };
        var suffix = look switch { AreaBarButtonLook.Hovered => "_hover", AreaBarButtonLook.Down => "_pressed", _ => null };
        if (suffix is not null && StateOf(set, face + suffix, plate) is { } overlay) layers.Add(overlay);
        return layers;
    }
}

/// <summary>ARC-UI-3341: the window, the plate part and the master size of a flat control drawn whole from the kit (<see cref="SteamwovenKitTable.WindowFaces"/>).</summary>
public sealed record SteamwovenKitFaceSpec(SteamwovenKitWindow Window, string Part, int MasterWidth, int MasterHeight);

/// <summary>ARC-UI-5230: the plate part and the master size of a flat button drawn whole from the kit in no kit window (<see cref="SteamwovenKitTable.FlatFaces"/>). ARC-UI-5253: with
/// <paramref name="EveryState"/> the button is the kit's only when the set holds its pressed and hover faces too, else the art's own frames stay for every state.</summary>
public sealed record SteamwovenKitFlatSpec(string Part, int MasterWidth, int MasterHeight, bool EveryState = false);

/// <summary>ARC-UI-3320: the parts of a button's three states in the set: the idle face and, where the set holds them at its size, the pressed and the hover face (a missing state shows the idle face).</summary>
public sealed record SteamwovenKitFace(SteamwovenKitPart Idle, SteamwovenKitPart? Pressed, SteamwovenKitPart? Hover)
{
    /// <summary>The part ids, idle first, for the holder that keeps them resident.</summary>
    public IEnumerable<SteamwovenKitPart> Parts => new[] { Idle, Pressed, Hover }.OfType<SteamwovenKitPart>();
}

/// <summary>How the barter window stands for the kit: the merchant's background art (235, or 825 with the follower's cycle buttons) and whether its frame lies in the window zone (the original look, not docked in the opening shop's screen; ARC-UI-3033).</summary>
public readonly record struct SteamwovenKitBarterState(int Background, bool InZone);

/// <summary>The parts of one strip from the kit: the strip art and its hardware layers, each a draw in device pixels inside the strip's rectangle, and the soft shadows outside its ends (ARC-UI-5347: none at 4:3 or without the caps in the set).</summary>
public sealed record SteamwovenKitStripPlan(SteamwovenKitDraw Board, IReadOnlyList<SteamwovenKitDraw> Layers, IReadOnlyList<SteamwovenKitDraw> Shadows);
