using Arcanum.Data.Written;
using System.Text.Json;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Steamwoven;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Items;
using Arcanum.World;
using Arcanum.TerrainViewer.Core;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-UI-2461 (SWI-RUN-2, SWI-RUN-3, SWI-RUN-5, SWI-VER-6): the variant "kit" of the Steamwoven bar smoke (ARC_STEAMWOVEN_VARIANTS=kit, ARC_AREA_BAR_STEAMWOVEN=1 with ARC_HD_PACK). No baked kit exists yet (the production batches
    // have not run), so the smoke writes a synthetic one: every part the runtime composes, flat colours, baked at the step of each size (a manifest and the PNGs, as bake.py writes them), into a temporary folder it points the kit store at.
    // For each size of ARC_STEAMWOVEN_SIZES (the TRD's verification sizes) it checks that the strips are the kit's parts in the plan's rectangles (read back by pixel) and end with their own art, with the end caps' soft shadow and none of their brass beyond (ARC-UI-5347), that a window's kit background (shown with no window
    // over it, by the host's smoke override) tiles the zone and is the right pieces, that only that background is resident and it goes with the window, and the bar button's layers. At the first size it also removes a hardware layer and checks the
    // fallback (that strip is the pack's, the other the kit's), and at the end the HD option off leaves no trace of the kit. Captures: PREFIX-hud-steamwoven-kit-WxH[-window].png (local, never in git).

    private static readonly Color KitTop = new(0.85f, 0.15f, 0.15f), KitBottom = new(0.15f, 0.15f, 0.85f), KitCapShadow = new(0.1f, 0.8f, 0.95f), KitCapBrass = new(0.95f, 0.8f, 0.1f),
        KitDoll = new(0.15f, 0.6f, 0.15f), KitInventory = new(0.6f, 0.15f, 0.6f), KitPlate = new(0.9f, 0.5f, 0.1f), KitOptionsPlate = new(0.1f, 0.5f, 0.5f), KitHover = new(0.9f, 0.9f, 0.9f), KitGlyph = new(0.05f, 0.05f, 0.05f), KitMap = new(0.8f, 0.75f, 0.1f),
        KitBarter = new(0.55f, 0.35f, 0.15f), KitBarterFollower = new(0.15f, 0.55f, 0.55f),
        KitLoot = new(0.45f, 0.35f, 0.1f), KitLootDoll = new(0.1f, 0.3f, 0.75f), KitDollCover = new(0.75f, 0.1f, 0.4f),
        KitCharacter = new(0.3f, 0.3f, 0.3f), KitSkillsSheet = new(0.8f, 0.2f, 0.2f), KitTechSheet = new(0.2f, 0.8f, 0.2f), KitSpellsSheet = new(0.2f, 0.2f, 0.8f), KitSchemesSheet = new(0.8f, 0.8f, 0.2f),
        KitLogSide = new(0.1f, 0.3f, 0.7f), KitLogBook = new(0.7f, 0.4f, 0.1f), KitLogFrame = new(0.55f, 0.1f, 0.35f), KitSchematic = new(0.1f, 0.5f, 0.3f),
        KitReadSide = new(0.15f, 0.7f, 0.75f), KitReadDesk = new(0.75f, 0.15f, 0.6f), KitReadPaper = new(0.35f, 0.75f, 0.15f),
        // ARC-UI-4230: the schematic sheet's synthetic layers: the paper, a record's ink (the left half multiplies the paper by 0.5, the right half is white: no darkening) and the ruling's drop (the levels the lines take away).
        KitPaper = new(0.8f, 0.7f, 0.5f), KitInk = new(0.5f, 0.5f, 0.5f), KitRuleDrop = new(0.2f, 0.2f, 0.2f),
        KitSaveTop = new(0.85f, 0.45f, 0.65f), KitSaveBody = new(0.35f, 0.65f, 0.25f), KitSaveBottom = new(0.25f, 0.35f, 0.75f), KitPremadeBody = new(0.6f, 0.25f, 0.55f), KitNewCharBody = new(0.25f, 0.6f, 0.6f),
        KitFixture = new(0.95f, 0.95f, 0.2f), KitSheetButton = new(0.1f, 0.85f, 0.9f), KitHardware = new(0.5f, 0.45f, 0.3f),
        KitRound = new(0.1f, 0.9f, 0.6f), KitRoundPressed = new(0.9f, 0.1f, 0.9f), KitRoundHover = new(0.6f, 0.95f, 0.9f),
        KitFace = new(0.05f, 0.55f, 0.95f), KitFacePressed = new(0.95f, 0.35f, 0.05f), KitFaceHover = new(0.55f, 0.05f, 0.65f),
        KitLensRingColour = new(0.95f, 0.6f, 0.75f),
        KitRing = new(0.4f, 0.95f, 0.05f), KitRingPressed = new(0.95f, 0.05f, 0.2f), KitRingHover = new(0.05f, 0.95f, 0.3f);

    /// <summary>The synthetic kit: part, master size and colour. The strips are the decided 150 and 570 px (SWI-LAY-10); an end cap is 72 px wide, its outer 48 px the shadow and the rest the brass (ARC-UI-5347: only the shadow is drawn).</summary>
    private static IReadOnlyList<(string Id, int Width, int Height, Color Colour)> SyntheticKitParts { get; } =
    [
        ("board.inttop", 2880, 150, KitTop), ("board.intbotom", 2880, 570, KitBottom),
        ("cap.top_strip_left", SteamwovenKitTable.CapMasterWidth, 150, KitCapShadow), ("cap.top_strip_right", SteamwovenKitTable.CapMasterWidth, 150, KitCapShadow),
        ("cap.bottom_strip_left", SteamwovenKitTable.CapMasterWidth, 570, KitCapShadow), ("cap.bottom_strip_right", SteamwovenKitTable.CapMasterWidth, 570, KitCapShadow),
        (AreaKitLens.RingPart, AreaKitLens.RingMaster, AreaKitLens.RingMaster, KitLensRingColour), (AreaKitLens.FilledRingPart, AreaKitLens.RingMaster, AreaKitLens.RingMaster, KitLensRingColour),
        // ARC-UI-2481: the hardware layers of the two HUD strips (master sizes of tools/steamwoven_ui/strips/hardware_build.py; the smoke lays them at the table's places and checks they stay inside the strip).
        ("hardware.hud_plate_left", 948, 150, KitHardware), ("hardware.hud_plate_right", 948, 150, KitHardware), .. SteamwovenKitTable.TopRivets.Where(rivet => rivet.Part != "hardware.hud_top_rivet").Select(rivet => (rivet.Part, 30, 30, KitHardware)),
        ("hardware.hud_top_ring", 108, 108, KitHardware), ("hardware.hud_top_clock", 486, 132, KitHardware), ("hardware.hud_top_infinity", 108, 108, KitHardware),
        ("hardware.hud_top_hourglass", 78, 132, KitHardware), ("hardware.hud_top_rivet", 30, 30, KitHardware), ("hardware.hud_vial", 204, 558, KitHardware),
        ("hardware.hud_vial_r", 204, 558, KitHardware), ("hardware.hud_cylinder", 108, 330, KitHardware), ("hardware.hud_cylinder_r", 108, 330, KitHardware),
        ("hardware.hud_wires", 114, 144, KitHardware), ("hardware.hud_ring", 198, 192, KitHardware), ("hardware.hud_dial", 1566, 180, KitHardware), ("hardware.hud_gem", 138, 144, KitHardware),
        ("hardware.hud_slot", 138, 144, KitHardware),
        // The clock window's sky: the day strip and the eight nights, two colours, so a seam shows.
        .. SteamwovenKitTable.ClockSky.Select(sky => (sky.Value.Part, sky.Value.MasterWidth, sky.Value.MasterHeight, sky.Key == AreaClockLayout.StripArt ? KitTop : KitBottom)),
        // ARC-UI-3335: the pop-up panels over the world.
        ("hardware.fate_base", 900, 852, KitHardware), ("hardware.sleep_base", 816, 546, KitHardware), ("hardware.dialoguebox", 1170, 492, KitHardware),
        ("hardware.follwercomandmenu", 492, 534, KitHardware),
        // The panes of the bottom strip's message window, and the ring and the domes of their buttons.
        .. AreaKitPanels.Panes.Keys.SelectMany(StripPaneParts.Required).Distinct().Where(part => !part.Part.StartsWith("plate.sm_", StringComparison.Ordinal) && !part.Part.StartsWith("plate.mmb_", StringComparison.Ordinal))
            .Select(part => (part.Part, part.MasterWidth, part.MasterHeight, KitHardware)),
        // ARC-UI-3260: the hardware layers of the two-strip menu screens' strips (the top strip's rivets are the HUD's own part).
        ("hardware.menu_plate_left", 966, 150, KitHardware), ("hardware.menu_plate_right", 966, 150, KitHardware), ("hardware.menu_window", 1476, 384, KitHardware), ("hardware.menu_ring", 258, 258, KitHardware),
        ("backdrop.pdoll", 1290, 1440, KitDoll), ("backdrop.inventor", 1590, 1440, KitInventory),
        // ARC-UI-3033: the barter window's merchant side (plain and with the follower's cycle buttons) and its two overlays, the merchant's doll view and the hero's doll cover.
        ("backdrop.barter", 1290, 1440, KitBarter), ("backdrop.barter_follower", 1290, 1440, KitBarterFollower), ("backdrop.barter_pd", 1290, 876, KitDoll),
        ("backdrop.loot", 1290, 1440, KitLoot), ("backdrop.loot_pd", 1290, 960, KitLootDoll), ("backdrop.pd_cover4inven", 1230, 1440, KitDollCover),
        ("backdrop.mainmenuback", 2880, 2160, KitPlate), ("backdrop.optionsmenuback", 2880, 2160, KitOptionsPlate),
        ("backdrop.mapmain", 2880, 1440, KitMap),
        // ARC-UI-3096, ARC-DEV-6159: the faces and glyphs of the four bottom buttons and of the light buttons, idle and lit; a glyph is a symbol (the middle half of the part) on a transparent background at the face's size.
        .. SteamwovenKitTable.ButtonFaces.Where(pair => pair.Key != 137).SelectMany(pair => BarButtonParts(pair.Key, pair.Value)),
        // ARC-UI-5869: the ball of the Fate Points and Sleep buttons, its pressed part and its two (here not empty) glyphs. Without them a look capture (ARC_STEAMWOVEN_KIT_LOOK) laid the HD pack's button into the kit's ring and showed a defect the game does not have.
        ("plate.lilgrnbut", 84, 84, KitPlate), ("plate.lilgrnbut_pressed", 84, 84, KitRingPressed), ("glyph.fate_but", 84, 84, KitGlyph), ("glyph.sleep_but", 84, 84, KitGlyph),
        // ARC-UI-3035: the character window's backdrop and the sheets of its four pages (846 x 1170 master px each).
        ("backdrop.char_maint", 2880, 1440, KitCharacter), ("sheet.skills_window", 846, 1170, KitSkillsSheet), ("sheet.disciplines_window", 846, 1170, KitTechSheet),
        ("sheet.char_spells", 846, 1170, KitSpellsSheet), ("sheet.scheme_rot", 846, 1170, KitSchemesSheet),
        // ARC-UI-3037: the logbook's two pieces and the schematic window's backdrop.
        ("backdrop.logbooks_side", 594, 1440, KitLogSide), ("backdrop.book_main", 2286, 1440, KitLogBook), ("sheet.book_quests", 2022, 1278, KitLogFrame), ("backdrop.schematic_base", 2880, 1440, KitSchematic),
        // ARC-UI-3034: the reading window's side bar, desk and six papers.
        ("backdrop.writensidebar", 474, 1440, KitReadSide), ("backdrop.readingdesk", 2406, 1440, KitReadDesk),
        .. SteamwovenKitTable.ReadingSheets.Values.Select(sheet => (sheet.Part, sheet.MasterWidth, sheet.MasterHeight, KitReadPaper)),
        // ARC-UI-3038: the save and load screen's two strips (the decided 150 and 570 px) and its body.
        ("board.charcreatetopbar", 2880, 150, KitSaveTop), ("backdrop.saveloadbackground", 2880, 1440, KitSaveBody), ("board.charcreatebottombar", 2880, 570, KitSaveBottom),
        // ARC-UI-3039: the pre-made browser's body (its strips are the save screen's).
        ("backdrop.pregencharacterbase", 2880, 1440, KitPremadeBody),
        // ARC-UI-3040: the new character screen's body (its strips are the save screen's).
        ("backdrop.createcharacterbase", 2880, 1440, KitNewCharBody),
        // ARC-UI-3098: the fixtures, flat (a part the windows draw at its place is the one colour; ARC_STEAMWOVEN_KIT_FIXTURES=DIR takes the real ones of tools/steamwoven_ui/kit/fixtures.py from a baked root for a look capture).
        .. SteamwovenKitTable.FixtureUnits.Select(pair => (pair.Key, SteamwovenKitTable.MasterOf(pair.Value.Width), SteamwovenKitTable.MasterOf(pair.Value.Height), KitFixture)),
        // ARC-UI-5480: the covers of the empty worn slots.
        .. SteamwovenKitTable.SlotCoverUnits.Select(pair => (pair.Key, SteamwovenKitTable.MasterOf(pair.Value.Width), SteamwovenKitTable.MasterOf(pair.Value.Height), KitGlyph)),
        // ARC-UI-3338: the world map's markers.
        .. SteamwovenKitTable.MapMarkerUnits.Select(pair => (pair.Key, SteamwovenKitTable.MasterOf(pair.Value.Width), SteamwovenKitTable.MasterOf(pair.Value.Height), KitGlyph)),
        // The map's brass cover and the two sheets of the schematic window's component boxes.
        .. PlacedKitParts.Select(id => (id, SteamwovenKitTable.MasterOf(SteamwovenKitTable.PartUnits(id)!.Value.Width), SteamwovenKitTable.MasterOf(SteamwovenKitTable.PartUnits(id)!.Value.Height), KitHardware)),
        // ARC-UI-4716: the follower barter's socket ring (the plate is one of the fixtures).
        (SteamwovenKitTable.CycleRing, SteamwovenKitTable.MasterOf(SteamwovenKitTable.CycleRingUnits), SteamwovenKitTable.MasterOf(SteamwovenKitTable.CycleRingUnits), KitFixture),
        // ARC-UI-4230: a record's picture (art 514's), 295 x 225 units; with ARC_STEAMWOVEN_KIT_LOOK every record part the look folder holds.
        .. SteamwovenKitTable.SchematicRecords.Where(pair => pair.Key == 514 || KitLookCapture).Select(pair => pair.Value).Distinct()
            .Select(id => (id, SteamwovenKitTable.MasterOf(SteamwovenKitTable.SchematicRecordUnits.Width), SteamwovenKitTable.MasterOf(SteamwovenKitTable.SchematicRecordUnits.Height), KitInk)),
        // ARC-UI-3321: the layers of the sheet's + and − buttons, flat in their own colour, so a probe on a button tells it from the fixture under it. ARC-UI-4560: the parts of the three sheet tabs, a colour for each kind of layer.
        .. SteamwovenKitTable.PartsOf(SteamwovenKitWindow.Character).Except(SteamwovenKitTable.FixtureUnits.Keys)
            .Select(id => (id, SteamwovenKitTable.MasterOf(SteamwovenKitTable.PartUnits(id)!.Value.Width), SteamwovenKitTable.MasterOf(SteamwovenKitTable.PartUnits(id)!.Value.Height), SheetTabPartColour(id) ?? KitSheetButton)),
        // ARC-UI-3320: the 28 round buttons of the sheet's pages (#3204): idle, pressed and hover face, flat (the layer cuts them to the ring's circle) at their master size (ARC-DEV-6111: the kit's own rule, 3.6 px to the unit on the 6 px grid), and the empty glyph.
        .. SteamwovenKitTable.RoundFaces.SelectMany(pair =>
        {
            var part = AreaKitRoundParts.Of(pair.Key)!.Value;
            var (width, height) = (SteamwovenKitTable.MasterOf(part.Width), SteamwovenKitTable.MasterOf(part.Height));
            return new (string Id, int Width, int Height, Color Colour)[] { (pair.Value, width, height, KitRound), (pair.Value + "_pressed", width, height, KitRoundPressed), (pair.Value + "_hover", width, height, KitRoundHover), ("glyph." + pair.Value["plate.".Length..], width, height, KitGlyph) };
        }),
        // What stands on the bodies of the save, pre-made and new character screens.
        .. SyntheticMenuParts(),
        // ARC-UI-3347: the twelve ringed buttons outside the character sheet (#3270), the three states (a two-frame art's hover plate is never asked for), as the round buttons.
        .. SteamwovenKitTable.RingFaces.Where(pair => pair.Key is not (AreaNewCharacterArtLayout.CycleLeftArt or AreaNewCharacterArtLayout.CycleRightArt)).SelectMany(pair =>
        {
            var part = AreaKitRoundParts.Of(pair.Key)!.Value;
            var (width, height) = (SteamwovenKitTable.MasterOf(part.Width), SteamwovenKitTable.MasterOf(part.Height));
            return new (string Id, int Width, int Height, Color Colour)[] { (pair.Value, width, height, KitRing), (pair.Value + "_pressed", width, height, KitRingPressed), (pair.Value + "_hover", width, height, KitRingHover) };
        }),
        // ARC-UI-5666: the round buttons whose face is layers (#3323): the plate, the symbol and the two overlays, flat and whole, so the top layer's colour tells the look, at their master size.
        .. SteamwovenKitTable.LayeredFaces.Values.SelectMany(name =>
        {
            var layers = SteamwovenKitTable.SheetButtonLayers(name);
            return new (string Id, int Width, int Height, Color Colour)[] { (layers.Plate, 102, 108, KitRing), (layers.Glyph, 102, 108, KitGlyph), (layers.Pressed, 102, 108, KitRingPressed), (layers.Hover, 102, 108, KitRingHover) };
        }),
        // ARC-UI-3341: the schematics tab and the schematic window's page arrows: idle, pressed and hover face, flat, at the table's master sizes.
        .. SteamwovenKitTable.WindowFaces.Values.SelectMany(spec => new (string Id, int Width, int Height, Color Colour)[]
            { (spec.Part, spec.MasterWidth, spec.MasterHeight, KitFace), (spec.Part + "_pressed", spec.MasterWidth, spec.MasterHeight, KitFacePressed), (spec.Part + "_hover", spec.MasterWidth, spec.MasterHeight, KitFaceHover) }),
        // ARC-UI-5230: the Fate toggle and the End Turn button (no window: they take their faces from the set at the step of the window's size).
        .. SteamwovenKitTable.FlatFaces.Values.SelectMany(spec => new (string Id, int Width, int Height, Color Colour)[]
            { (spec.Part, spec.MasterWidth, spec.MasterHeight, KitFace), (spec.Part + "_pressed", spec.MasterWidth, spec.MasterHeight, KitFacePressed), (spec.Part + "_hover", spec.MasterWidth, spec.MasterHeight, KitFaceHover) }),
        // The gauges, each a flat colour. (ARC-UI-6768)
        .. KitGauges.Parts.Values.Select(spec => (spec.Part, spec.MasterWidth, spec.MasterHeight, KitFace)),
        // ARC-UI-5240: the hot key bar's lamp, unlit and lit.
        .. SteamwovenKitTable.LampFaces.Select(pair => (pair.Value.Part, pair.Value.MasterWidth, pair.Value.MasterHeight, pair.Key == HotkeyBarRules.LitLightArt ? KitRingPressed : KitRing)),
    ];

    /// <summary>The parts of a bar button's face by its art: the face, its pressed overlay, for an idle face (plate) the hover overlay, which a lit face (state) lacks in the kit, and the glyph. The Character button's lit art 561 has one frame, so no pressed overlay either. The bottom strip's arts
    /// are 39 units, the light buttons' 33.</summary>
    private static IEnumerable<(string Id, int Width, int Height, Color Colour)> BarButtonParts(int art, string face)
    {
        var side = SteamwovenKitTable.MasterOf(art is >= 470 and <= 473 ? (int)SteamwovenKitComposer.RingButtonUnits : 33);
        yield return (face, side, side, KitPlate);
        if (art != 561) yield return (face + "_pressed", side, side, KitRingPressed);
        if (face.StartsWith("plate.", StringComparison.Ordinal)) yield return (face + "_hover", side, side, KitHover);
        yield return (SteamwovenKitTable.ButtonGlyphs[art], side, side, KitGlyph);
    }

    private static bool _lookWithoutRowsNamed;

    /// <summary>Names, once a run, the look folder's pictures called like a kit part (<c>kind.name.png</c>) that have no row in <see cref="SyntheticKitParts"/>: they are not read, and the capture shows the art or the HD pack in their place.</summary>
    private static void NameLookPicturesWithoutRows()
    {
        if (_lookWithoutRowsNamed || !KitLookCapture || System.Environment.GetEnvironmentVariable("ARC_STEAMWOVEN_KIT_LOOK") is not { } folder || !System.IO.Directory.Exists(folder)) return;
        _lookWithoutRowsNamed = true;
        var rows = SyntheticKitParts.Select(part => part.Id).ToHashSet();
        var unread = System.IO.Directory.EnumerateFiles(folder, "*.png").Select(file => System.IO.Path.GetFileNameWithoutExtension(file)).Where(id => id.Contains('.') && !rows.Contains(id)).Order(StringComparer.Ordinal).ToArray();
        if (unread.Length > 0) GD.Print($"ARC-DEV-6159 look capture: {unread.Length} pictures without a row in SyntheticKitParts are not read: {string.Join(", ", unread)}");
    }

    // ARC-DEV-5688: only a schematic record's picture is written as ink (half colour, half white); another "picture." part, the hexed icon 440, is flat as its colour check reads it.
    private static bool SyntheticRecordInk(string id) => SteamwovenKitTable.SchematicRecords.Values.Contains(id);

    /// <summary>Writes the synthetic set of <paramref name="step"/> under <paramref name="root"/> (parts named in <paramref name="without"/> left out, their records too).</summary>
    private static void WriteSyntheticKitSet(string root, SteamwovenStep step, params string[] without)
    {
        NameLookPicturesWithoutRows();
        var directory = System.IO.Path.Combine(root, SteamwovenKitSet.FolderName(step));
        System.IO.Directory.CreateDirectory(directory);
        var scale = SteamwovenGrid.StepScale(step);
        var records = new List<object>();
        var wrongSizes = new List<string>();
        foreach (var (id, width, height, colour) in SyntheticKitParts)
        {
            if (without.Contains(id)) continue;
            var (baked, bakedHeight) = (SteamwovenGrid.BakedLength(width, step), SteamwovenGrid.BakedLength(height, step));
            var real = System.Environment.GetEnvironmentVariable("ARC_STEAMWOVEN_KIT_FIXTURES") is { Length: > 0 } fixtureRoot && SteamwovenKitTable.PartUnits(id) is not null ? System.IO.Path.Combine(fixtureRoot, SteamwovenKitSet.FolderName(step), id + ".png") : null;
            // ARC-UI-3165: ARC_STEAMWOVEN_KIT_LOOK=DIR puts a composed window surface (DIR/<part id>.png, the master of the part, e.g. backdrop.char_maint.png) in place of the part's flat colour, resized to the step's baked size, for a look capture of the real window text over it.
            var look = System.Environment.GetEnvironmentVariable("ARC_STEAMWOVEN_KIT_LOOK") is { Length: > 0 } lookRoot ? System.IO.Path.Combine(lookRoot, id + ".png") : null;
            // ARC-UI-4230, ARC-UI-5480, ARC-UI-3338: a look capture lays only the record parts, slot covers, map markers and placed parts the look folder holds (one without is drawn from its original art).
            if ((SyntheticRecordInk(id) || LeavesItsArt(id)) && KitLookCapture && (look is null || !System.IO.File.Exists(look))) continue;
            if (real is not null && System.IO.File.Exists(real)) System.IO.File.Copy(real, System.IO.Path.Combine(directory, id + ".png"), true);
            else if (look is not null && System.IO.File.Exists(look))
            {
                using var surface = Image.LoadFromFile(look);
                surface.Convert(Image.Format.Rgba8);
                // The folder holds masters or this step's baked parts; a picture of any other size means the part changed and its row above did not, and is never squeezed into the old size (ARC-DEV-6111).
                var (lookWidth, lookHeight) = (surface.GetWidth(), surface.GetHeight());
                if ((lookWidth, lookHeight) != (width, height) && (lookWidth, lookHeight) != (baked, bakedHeight))
                {
                    wrongSizes.Add($"{id} is {lookWidth} x {lookHeight}, its row {width} x {height} ({baked} x {bakedHeight} at {SteamwovenKitSet.FolderName(step)})");
                    continue;
                }
                surface.Resize(baked, bakedHeight, Image.Interpolation.Lanczos);
                if (surface.SavePng(System.IO.Path.Combine(directory, id + ".png")) != Error.Ok) throw new InvalidOperationException("ARC-UI-3165 look surface not saved: " + id);
            }
            else
            {
                using var image = Image.CreateEmpty(baked, bakedHeight, false, Image.Format.Rgba8);
                if (FillMenuPart(image, id, colour)) { }
                else if (id.StartsWith("glyph.", StringComparison.Ordinal) || id.StartsWith("fixture.sheet_stat_names_", StringComparison.Ordinal) || id == "fixture.sheet_dial_letters")  // ARC-UI-3299: a label part is lettering on nothing: transparent round a small mark
                {
                    image.Fill(new Color(0, 0, 0, 0));
                    image.FillRect(new Rect2I(baked / 4, bakedHeight / 4, baked / 2, bakedHeight / 2), colour);
                }
                else if (id == SteamwovenKitTable.SchematicGrid)  // ARC-UI-4230: the ruling alone: the levels taken away in the lines (1 unit wide every 32 from the window's x 227 and y 22, at the sheet's 193, 6), nothing between
                {
                    image.Fill(new Color(KitRuleDrop.R, KitRuleDrop.G, KitRuleDrop.B, 0));
                    var (units, unitsHigh) = SteamwovenKitTable.FixtureUnits[SteamwovenKitTable.SchematicGrid];
                    for (var py = 0; py < bakedHeight; py++)
                        for (var px = 0; px < baked; px++)
                        {
                            int ux = px * units / baked - (227 - 193), uy = py * unitsHigh / bakedHeight - (22 - 6);
                            if (ux >= 0 && ux % 32 == 0 || uy >= 0 && uy % 32 == 0) image.SetPixel(px, py, KitRuleDrop);
                        }
                }
                else if (SyntheticRecordInk(id))  // ARC-UI-4230: a record's ink: the left half darkens (multiply by the colour), the right half is white
                {
                    image.Fill(Colors.White);
                    image.FillRect(new Rect2I(0, 0, baked / 2, bakedHeight), colour);
                }
                else if (SheetTabPartColour(id) is not null && FillSheetTabPart(image, id, colour)) { }  // ARC-UI-4560: a tab's overlay leaves its symbol free, its ring is open
                else if (id == SteamwovenKitTable.SchematicPaper) image.Fill(KitPaper);
                else if (id == AreaKitLens.RingPart || id == AreaKitLens.FilledRingPart)  // ARC-UI-3296: a ring of the part's shape (radii 159 to 177 of 378 px), open inside and outside
                {
                    image.Fill(new Color(0, 0, 0, 0));
                    for (var py = 0; py < bakedHeight; py++)
                        for (var px = 0; px < baked; px++)
                        {
                            var distance = new Vector2(px + 0.5f - baked / 2f, py + 0.5f - bakedHeight / 2f).Length() * AreaKitLens.RingMaster / baked;
                            if (distance is >= 159f and <= 177f) image.SetPixel(px, py, colour);
                        }
                }
                else if (id.StartsWith("cap.", StringComparison.Ordinal))  // ARC-UI-5347: the brass on the strip's side, the shadow outside it (opaque here, so its pixels can be read back)
                {
                    image.Fill(KitCapBrass);
                    var shadow = SteamwovenGrid.BakedLength(SteamwovenKitTable.CapShadowMasterWidth, step);
                    image.FillRect(new Rect2I(id.EndsWith("_left", StringComparison.Ordinal) ? 0 : baked - shadow, 0, shadow, bakedHeight), KitCapShadow);
                }
                else image.Fill(colour);
                if (image.SavePng(System.IO.Path.Combine(directory, id + ".png")) != Error.Ok) throw new InvalidOperationException("ARC-UI-2461 synthetic kit part not saved: " + id);
            }
            records.Add(new Dictionary<string, object> { ["id"] = id, ["bake_version"] = 1, ["master"] = new Dictionary<string, object> { ["size"] = new[] { width, height }, ["sha256"] = "synthetic" },
                ["size"] = new[] { baked, bakedHeight }, ["bytes"] = 0, ["sha256"] = "synthetic", ["pixels_sha256"] = "synthetic" });
        }
        if (wrongSizes.Count > 0)
        {
            var why = "ARC-DEV-6111 look pictures of another size than their rows in SyntheticKitParts: " + string.Join("; ", wrongSizes);
            GD.Print("ARC-DEV-6111 look capture FAIL " + why);
            throw new InvalidOperationException(why);
        }
        System.IO.File.WriteAllText(System.IO.Path.Combine(directory, "manifest.json"), JsonSerializer.Serialize(new Dictionary<string, object>
        { ["schema"] = 1, ["bake_version"] = 1, ["step"] = SteamwovenKitSet.FolderName(step), ["ratio"] = new[] { scale.Numerator, scale.Denominator }, ["parts"] = records }));
    }

    /// <summary>
    /// ARC-UI-3038 (census M05, M06; ARC_STEAMWOVEN_KIT_SYNTHETIC=1 on the save window's column pass, <c>SaveListColumnForSmoke</c>): the real save or load window over the synthetic kit's three parts. At each size the view draws the composer's
    /// plan (the top strip, the body and the bottom strip tiling the plate, the body sampled nearest exactly where its draw is exact), none of the original's arts 336, 335 and 745, the preview's black stand-in, and the pixels read back are the kit's
    /// colours in each of the three rows and across both seams. With <paramref name="firstSize"/> it also checks the fallback (a set whose bottom strip does not load, after the body did, gives the screen's own three arts whole and no resident backdrop; the kit is back when the set is)
    /// and the HD option off (no kit at all); the body part goes with the screen (SWI-RUN-5) at the caller's close.
    /// </summary>
    private async Task CheckKitSaveScreenAsync(string tag, SteamwovenFullScreenPlan plan, AreaSaveListArtView art, bool firstSize, string kitRoot, Func<int, Task> frames, Action<bool, string> require)
    {
        AreaKitStandInsProbes.ResetForSelfTest();
        art.Place(); art.QueueRedraw();
        await frames(3);
        var set = SteamwovenKitStore.SetFor(plan.Layout.Step);
        var composed = set is null ? null : SteamwovenKitComposer.Screen(plan, set, SteamwovenKitScreen.SaveLoad).Value;
        require(composed is not null, $"[{tag}] the synthetic set composes the save screen");
        var drawn = art.KitScreenForSelfTest();
        require(drawn is not null && composed is not null && drawn.SequenceEqual(composed.AllDraws), $"[{tag}] the save window draws the composer's plan (got {(drawn is null ? "none" : string.Join(" ", drawn.Select(draw => draw.PartId + draw.Rect)))})");
        require(art._ownBackdropDrawn.Count == 0, $"[{tag}] over the kit the screen draws none of its own arts 336, 335 and 745 (drew {string.Join(",", art._ownBackdropDrawn)})");
        require(AreaKitStandInsProbes.DrawnScreensForSelfTest().Contains(SteamwovenKitScreen.SaveLoad), $"[{tag}] the preview's stand-in field is drawn over the kit");
        if (composed is null || drawn is null) return;
        RequireSoftEdgeBlended(tag, plan, require);
        require(art.KitSampledNearestForSelfTest(1) == composed.Body.Exact, $"[{tag}] the body is sampled {(composed.Body.Exact ? "nearest" : "linear")} as its draw is {(composed.Body.Exact ? "exact" : "scaled")}");
        require(SteamwovenKitStoreProbes.ResidentForSelfTest().Count(path => System.IO.Path.GetFileName(path).StartsWith("backdrop.", StringComparison.Ordinal)) == 1, $"[{tag}] only the screen's body is resident");
        using (var image = GetViewport().GetTexture().GetImage())
        {
            var ratio = new Vector2(image.GetWidth(), image.GetHeight()) / GetViewport().GetVisibleRect().Size;
            Color Pixel(int x, int y) => image.GetPixel(Math.Clamp((int)(x * ratio.X), 0, image.GetWidth() - 1), Math.Clamp((int)(y * ratio.Y), 0, image.GetHeight() - 1));
            Color AtUnit(double x, double y) { var (dx, dy) = plan.ToDevice(x, y); return Pixel((int)Math.Round(dx), (int)Math.Round(dy)); }
            var (top, body, bottom) = (AtUnit(400, 20), AtUnit(250, 41 + 30), AtUnit(400, 465));
            require(KitLookCapture || Near(top, KitSaveTop), $"[{tag}] the top strip row is the kit's top strip (got {top})");
            require(KitLookCapture || Near(body, KitSaveBody), $"[{tag}] the body between the lens and the preview is the kit's body (got {body})");
            require(KitLookCapture || Near(bottom, KitSaveBottom), $"[{tag}] the bottom strip row is the kit's bottom strip (got {bottom})");
            // The seams: two device rows either side of the body's top and bottom edges, clear of the buttons, the lens and the list.
            var x = (int)Math.Round(plan.ToDevice(250, 0).X);
            var xTop = (int)Math.Round(plan.ToDevice(400, 0).X);   // ARC-UI-3260: the top strip's iron sections stand over its two ends, so the row above the seam is read in the middle, between them
            var (aboveTop, belowTop) = (Pixel(xTop, composed.Body.Rect.Y - 2), Pixel(x, composed.Body.Rect.Y + 2));
            var (aboveBottom, belowBottom) = (Pixel(x, composed.Body.Rect.Bottom - 3), Pixel(x, composed.Bottom.Rect.Y + 2));
            require(KitLookCapture || Near(aboveTop, KitSaveTop) && Near(belowTop, KitSaveBody), $"[{tag}] the top strip meets the body with no gap (above {aboveTop}, below {belowTop})");
            require(KitLookCapture || Near(aboveBottom, KitSaveBody) && Near(belowBottom, KitSaveBottom), $"[{tag}] the body meets the bottom strip with no gap (above {aboveBottom}, below {belowBottom})");
            var preview = AtUnit(AreaSaveListArtLayout.Preview.X + 4, AreaSaveListArtLayout.Preview.Y + 4);
            require(!Near(preview, KitSaveBody), $"[{tag}] the preview's field is not the kit's body (got {preview})");
            // The message box of the bottom strip's middle is a black stand-in (the details and the questions are written on it), clear of the kit's bottom strip colour.
            var message = AtUnit(AreaKitStandIns.MessageField.X + AreaKitStandIns.MessageField.Width - 10, AreaKitStandIns.MessageField.Y + AreaKitStandIns.MessageField.Height - 10);
            require(message.R8 + message.G8 + message.B8 < 24, $"[{tag}] the bottom strip's message box is a black field (got {message})");
        }
        await CheckKitSavePartsAsync(tag, plan, art, firstSize, kitRoot, frames, require);
        if (!firstSize) return;
        // Fallback: a set whose bottom strip file is another size than its manifest says (the body loads first, then the strip does not) gives the screen's own arts whole, and the body stays resident with no owner (SWI-RUN-5);
        // the same set whole is the kit again.
        var broken = ViewerAutomatedStorage.TempFolder("arc-steamwoven-kit-save-broken-");
        try
        {
            WriteSyntheticKitSet(broken, plan.Layout.Step);
            using (var wrong = Image.CreateEmpty(10, 10, false, Image.Format.Rgba8))
                require(wrong.SavePng(System.IO.Path.Combine(broken, SteamwovenKitSet.FolderName(plan.Layout.Step), "board.charcreatebottombar.png")) == Error.Ok, $"[{tag}] the broken strip file written");
            SteamwovenKitStore.UseRoot(broken);
            art.QueueRedraw();
            await frames(3);
            var ownArts = new[] { AreaSaveListArtLayout.TopStripArt, AreaSaveListArtLayout.BottomStripArt, AreaSaveListArtLayout.BackgroundArt }.Where(number => art._art.ContainsKey(number)).ToArray();
            require(art.KitScreenForSelfTest() is null && art._ownBackdropDrawn.SequenceEqual(ownArts) && ownArts.Length > 0,
                $"[{tag}] a strip that does not load: the screen draws its own arts whole (kit {(art.KitScreenForSelfTest() is null ? "none" : "drawn")}, own {string.Join(",", art._ownBackdropDrawn)} of {string.Join(",", ownArts)})");
            require(!SteamwovenKitStoreProbes.ResidentForSelfTest().Any(path => System.IO.Path.GetFileName(path).StartsWith("backdrop.", StringComparison.Ordinal)), $"[{tag}] a strip that does not load leaves no kit backdrop resident (the body was loaded first)");
        }
        finally
        {
            SteamwovenKitStore.UseRoot(kitRoot);
            try { System.IO.Directory.Delete(broken, true); } catch (Exception exception) when (exception is System.IO.IOException or UnauthorizedAccessException) { GD.Print("ARC-UI-3038 kit smoke: temporary folder not removed: " + exception.Message); }
        }
        art.QueueRedraw();
        await frames(3);
        require(art.KitScreenForSelfTest() is not null && art._ownBackdropDrawn.Count == 0, $"[{tag}] the kit is back with a whole set");
        // The HD option off (the Original look): nothing of the kit is read or drawn, the screen's own arts are the original's.
        var savedHd = _gameSettings.HdInterface;
        _gameSettings = _gameSettings with { HdInterface = false };
        SyncInterfaceHd();
        await frames(4);
        require(art.KitScreenForSelfTest() is null && !SteamwovenKitStoreProbes.ResidentForSelfTest().Any(path => System.IO.Path.GetFileName(path).StartsWith("backdrop.", StringComparison.Ordinal)), $"[{tag}] with the HD option off nothing of the kit is drawn or resident");
        _gameSettings = _gameSettings with { HdInterface = savedHd };
        SyncInterfaceHd();
        await frames(4);
        require(art.KitScreenForSelfTest() is not null, $"[{tag}] the kit screen is back with the HD option on");
    }

    /// <summary>The view of a character-family two-strip screen the kit smoke probes: the pre-made browser (ARC-UI-3039) and the new character screen (ARC-UI-3040) expose the same self-test surface.</summary>
    private sealed record KitCharacterView(string Name, SteamwovenKitScreen Screen, string Body, Color BodyColor, int[] OwnArts, Action Place, Action QueueRedraw, Func<IReadOnlyList<SteamwovenKitDraw>?> Kit,
        Func<IReadOnlyList<int>> OwnDrawn, Func<int, bool> Nearest, Func<IReadOnlyDictionary<int, Texture2D[]>> Textures, int[] RingArts, Func<IReadOnlyList<int>> Rings);

    private static KitCharacterView KitPremadeView(AreaPremadeBrowserArtView art) => new("premade", SteamwovenKitScreen.PremadeBrowser, "backdrop.pregencharacterbase", KitPremadeBody,
        [AreaPremadeBrowserArtLayout.TopStripArt, AreaPremadeBrowserArtLayout.BottomStripArt, AreaPremadeBrowserArtLayout.BackgroundArt], art.Place, art.QueueRedraw, () => art.KitScreenForSelfTest(),
        () => art._ownBackdropDrawn, art.KitSampledNearestForSelfTest, () => art._art, [AreaPremadeBrowserArtLayout.PreviousArt, AreaPremadeBrowserArtLayout.NextArt], () => art.RingsShownForSelfTest());

    private static KitCharacterView KitNewCharacterView(AreaNewCharacterArtView art) => new("newcharacter", SteamwovenKitScreen.NewCharacter, "backdrop.createcharacterbase", KitNewCharBody,
        [AreaPremadeBrowserArtLayout.TopStripArt, AreaPremadeBrowserArtLayout.BottomStripArt, AreaNewCharacterArtLayout.BackgroundArt], art.Place, art.QueueRedraw, () => art.KitScreenForSelfTest(),
        () => art._ownBackdropDrawn, art.KitSampledNearestForSelfTest, () => art._art, [AreaBarterArtLayout.CycleLeftArt, AreaBarterArtLayout.CycleRightArt, AreaPremadeBrowserArtLayout.PreviousArt, AreaPremadeBrowserArtLayout.NextArt], () => art.RingsShownForSelfTest());

    /// <summary>
    /// ARC-UI-3039, ARC-UI-3040 (census M07 and M08; ARC_STEAMWOVEN_KIT_SYNTHETIC=1 on the menu column pass, the "premade" and "newcharacter" screens): the real screen over the synthetic kit's three parts. At each size the view draws the composer's plan (the strips and the
    /// screen's own body tiling the plate, the body sampled nearest exactly where its draw is exact), none of the original's own arts, and the pixels read back are the kit's colours in each of the three rows and across both seams, with the
    /// portrait's and the story's fields black (the character draw fills them). With <paramref name="firstSize"/> it also checks the fallback (a bottom strip that does not load after the body did gives the screen's own three arts whole and
    /// no resident body of its own; the kit is back when the set is) and the HD option off (no kit at all); the body part goes with the screen (SWI-RUN-5) at the caller's close.
    /// </summary>
    private async Task CheckKitCharacterScreenAsync(string tag, SteamwovenFullScreenPlan plan, KitCharacterView art, bool firstSize, string kitRoot, Func<int, Task> frames, Action<bool, string> require)
    {
        var bodyId = art.Body;
        bool BodyResident() => SteamwovenKitStoreProbes.ResidentForSelfTest().Any(path => System.IO.Path.GetFileName(path).StartsWith(bodyId, StringComparison.Ordinal));
        art.Place(); art.QueueRedraw();
        await frames(3);
        var set = SteamwovenKitStore.SetFor(plan.Layout.Step);
        var composed = set is null ? null : SteamwovenKitComposer.Screen(plan, set, art.Screen).Value;
        require(composed is not null, $"[{tag}] the synthetic set composes the {art.Name} screen");
        var drawn = art.Kit();
        require(drawn is not null && composed is not null && drawn.SequenceEqual(composed.AllDraws), $"[{tag}] the {art.Name} screen draws the composer's plan (got {(drawn is null ? "none" : string.Join(" ", drawn.Select(draw => draw.PartId + draw.Rect)))})");
        require(art.OwnDrawn().Count == 0, $"[{tag}] over the kit the screen draws none of its own arts (drew {string.Join(",", art.OwnDrawn())})");
        if (composed is null || drawn is null) return;
        RequireSoftEdgeBlended(tag, plan, require);
        require(art.Nearest(1) == composed.Body.Exact, $"[{tag}] the body is sampled {(composed.Body.Exact ? "nearest" : "linear")} as its draw is {(composed.Body.Exact ? "exact" : "scaled")}");
        require(BodyResident(), $"[{tag}] the screen's own body is resident while it is open");
        // ARC-UI-3347: the screen's ringed buttons (the new character screen's cycle arrows) are the kit's.
        require(art.RingArts.All(number => art.Rings().Contains(number)), $"[{tag}] the {art.Name} screen's ringed buttons are the kit's (from the kit {string.Join(",", art.Rings())})");
        if (art.Rings().Contains(AreaPremadeBrowserArtLayout.BackArt)) RequireRoundPartShadows(tag, art.Name + " screen", GetTree().Root, require, AreaPremadeBrowserArtLayout.BackArt);
        foreach (var other in SteamwovenKitTable.Screens.Values.Select(screen => screen.Body).OfType<string>().Where(other => other != bodyId))
            require(!SteamwovenKitStoreProbes.ResidentForSelfTest().Any(path => System.IO.Path.GetFileName(path).StartsWith(other, StringComparison.Ordinal)), $"[{tag}] the body {other} of another screen is not resident");
        using (var image = GetViewport().GetTexture().GetImage())
        {
            var ratio = new Vector2(image.GetWidth(), image.GetHeight()) / GetViewport().GetVisibleRect().Size;
            Color Pixel(int x, int y) => image.GetPixel(Math.Clamp((int)(x * ratio.X), 0, image.GetWidth() - 1), Math.Clamp((int)(y * ratio.Y), 0, image.GetHeight() - 1));
            Color AtUnit(double x, double y) { var (dx, dy) = plan.ToDevice(x, y); return Pixel((int)Math.Round(dx), (int)Math.Round(dy)); }
            // Clear of every field and button: the left margin of the body, the right margin below the story, the top strip row, the bottom strip row at its right end.
            var (top, body, bodyRight, bottom) = (AtUnit(400, 20), AtUnit(20, 60), AtUnit(775, 420), AtUnit(790, 465));
            require(KitLookCapture || Near(top, KitSaveTop), $"[{tag}] the top strip row is the kit's top strip (got {top})");
            require(KitLookCapture || Near(body, art.BodyColor) && Near(bodyRight, art.BodyColor), $"[{tag}] the body's margins are the kit's {art.Name} body (got {body} and {bodyRight})");
            require(KitLookCapture || Near(bottom, KitSaveBottom), $"[{tag}] the bottom strip row is the kit's bottom strip (got {bottom})");
            var x = (int)Math.Round(plan.ToDevice(20, 0).X);
            var xTop = (int)Math.Round(plan.ToDevice(400, 0).X);   // ARC-UI-3260: the top strip's iron sections stand over its two ends, so the row above the seam is read in the middle, between them
            var (aboveTop, belowTop) = (Pixel(xTop, composed.Body.Rect.Y - 2), Pixel(x, composed.Body.Rect.Y + 2));
            var (aboveBottom, belowBottom) = (Pixel(x, composed.Body.Rect.Bottom - 3), Pixel(x, composed.Bottom.Rect.Y + 2));
            require(KitLookCapture || Near(aboveTop, KitSaveTop) && Near(belowTop, art.BodyColor), $"[{tag}] the top strip meets the body with no gap (above {aboveTop}, below {belowTop})");
            require(KitLookCapture || Near(aboveBottom, art.BodyColor) && Near(belowBottom, KitSaveBottom), $"[{tag}] the body meets the bottom strip with no gap (above {aboveBottom}, below {belowBottom})");
            // The character draw fills its fields black itself, so nothing of the kit's body shows in the story's field.
            var story = AtUnit(AreaPremadeBrowserArtLayout.Description.X + AreaPremadeBrowserArtLayout.Description.Width - 6, AreaPremadeBrowserArtLayout.Description.Y + AreaPremadeBrowserArtLayout.Description.Height - 6);
            require(story.R8 + story.G8 + story.B8 < 12, $"[{tag}] the story's field is black (got {story})");
            // The middle of the bottom strip shows the kit's message window frame whole: nothing is filled over it (#6008).
            var box = AreaSaveListArtLayout.MessageBox;
            foreach (var (bx, by) in new[] { (box.X + 1.5, box.Y + 50.0), (box.X + box.Width - 1.5, box.Y + 50.0), (400.0, box.Y + 5.0), (300.0, box.Y + box.Height - 5.0) })
            {
                var frame = AtUnit(bx, by);
                require(KitLookCapture || Near(frame, KitHardware), $"[{tag}] the message window's frame shows in the bottom strip at {bx}, {by} (got {frame})");
            }
        }
        if (!firstSize) return;
        // Fallback: a set whose bottom strip file is another size than its manifest says (the body loads first, then the strip does not) gives the screen's own arts whole and no resident body (SWI-RUN-5); the same set whole is the kit again.
        var broken = ViewerAutomatedStorage.TempFolder($"arc-steamwoven-kit-{art.Name}-broken-");
        try
        {
            WriteSyntheticKitSet(broken, plan.Layout.Step);
            using (var wrong = Image.CreateEmpty(10, 10, false, Image.Format.Rgba8))
                require(wrong.SavePng(System.IO.Path.Combine(broken, SteamwovenKitSet.FolderName(plan.Layout.Step), "board.charcreatebottombar.png")) == Error.Ok, $"[{tag}] the broken strip file written");
            SteamwovenKitStore.UseRoot(broken);
            art.QueueRedraw();
            await frames(3);
            var ownArts = art.OwnArts.Where(number => art.Textures().ContainsKey(number)).ToArray();
            require(art.Kit() is null && art.OwnDrawn().SequenceEqual(ownArts) && ownArts.Length > 0,
                $"[{tag}] a strip that does not load: the screen draws its own arts whole (kit {(art.Kit() is null ? "none" : "drawn")}, own {string.Join(",", art.OwnDrawn())} of {string.Join(",", ownArts)})");
            require(!BodyResident(), $"[{tag}] a strip that does not load leaves no kit body resident (the body was loaded first)");
        }
        finally
        {
            SteamwovenKitStore.UseRoot(kitRoot);
            try { System.IO.Directory.Delete(broken, true); } catch (Exception exception) when (exception is System.IO.IOException or UnauthorizedAccessException) { GD.Print("ARC-UI-3040 kit smoke: temporary folder not removed: " + exception.Message); }
        }
        art.QueueRedraw();
        await frames(3);
        require(art.Kit() is not null && art.OwnDrawn().Count == 0, $"[{tag}] the kit is back with a whole set");
        // The HD option off (the Original look): nothing of the kit is drawn or resident, the screen's own arts are the original's.
        var savedHd = _gameSettings.HdInterface;
        _gameSettings = _gameSettings with { HdInterface = false };
        SyncInterfaceHd();
        await frames(4);
        require(art.Kit() is null && !BodyResident() && art.Rings().Count == 0, $"[{tag}] with the HD option off nothing of the kit is drawn or resident (ringed buttons from the kit {string.Join(",", art.Rings())})");
        _gameSettings = _gameSettings with { HdInterface = savedHd };
        SyncInterfaceHd();
        await frames(4);
        require(art.Kit() is not null, $"[{tag}] the kit screen is back with the HD option on");
    }

    /// <summary>The view of a window-bodied two-strip screen the kit smoke probes (ARC-UI-3041): the creation editor and the opening shop draw their strips and their window's kit background through the shop's view; the window frame over it is probed by
    /// <paramref name="FrameOwnArt"/> (true while that frame draws its own backdrop art).</summary>
    private sealed record KitWindowScreenView(string Name, SteamwovenKitScreen Screen, IReadOnlyList<string> BodyParts, IReadOnlyList<string> Overlays, Func<IReadOnlyList<Color>> BodyColors, IReadOnlyList<(double X, double Y)> BodyPoints,
        Action Place, Action QueueRedraw, Func<IReadOnlyList<SteamwovenKitDraw>?> Kit, Func<IReadOnlyList<int>> OwnDrawn, Func<int, bool> Nearest, Func<IReadOnlyDictionary<int, Texture2D[]>> Textures, Func<bool> FrameOwnArt, Action ResetFrame);

    private KitWindowScreenView KitEditorView() => new("editor", SteamwovenKitScreen.CharacterEditor, ["backdrop.char_maint"], [], () => [KitCharacter], [(4, 41 + 395)],
        _mainMenuPanel!._shopArt.Place, _mainMenuPanel._shopArt.QueueRedraw, () => _mainMenuPanel._shopArt.KitScreenForSelfTest(), () => _mainMenuPanel._shopArt._ownBackdropDrawn,
        _mainMenuPanel._shopArt.KitSampledNearestForSelfTest, () => _mainMenuPanel._shopArt._art,
        () => _editorPanel!._artView!.OwnBackgroundDrawnForSelfTest,
        () => { AreaKitStandInsProbes.ResetForSelfTest(); _editorPanel!._artView!.QueueRedraw(); });

    private KitWindowScreenView KitShopView() => new("shop", SteamwovenKitScreen.OpeningShop, ["backdrop.barter", "backdrop.inventor"], [SteamwovenKitTable.BarterDoll.Part, SteamwovenKitTable.HeroDollCover.Part], () => [KitBarter, KitInventory],
        [(1.5, 41 + 200), (796, 41 + 395)], _mainMenuPanel!._shopArt.Place, _mainMenuPanel._shopArt.QueueRedraw, () => _mainMenuPanel._shopArt.KitScreenForSelfTest(), () => _mainMenuPanel._shopArt._ownBackdropDrawn,
        _mainMenuPanel._shopArt.KitSampledNearestForSelfTest, () => _mainMenuPanel._shopArt._art,
        () => _barterPanel!._area._kitDraw is { Background: true } or { Pack: true },
        () => _barterPanel!._area.QueueRedraw());

    /// <summary>
    /// ARC-UI-3041 (census M09 and M10; ARC_STEAMWOVEN_KIT_SYNTHETIC=1 on the editor's and the shop's column pass): the real creation editor and the real opening shop over the synthetic kit. At each size the strips view draws the composer's plan (the top
    /// strip, the window's kit background pieces tiling the body, the bottom strip, each sampled nearest exactly where its draw is exact), none of the original's strip arts 336 and 335, the window over it skips only its own backdrop (the sheet's art 22; the barter frame's
    /// background and pack art) and the pixels read back are the kit's colours in the three rows, in the body's margins and across the seams (and across the barter window's two pieces). The kit's body, and its overlays for the barter window, are resident only while the
    /// screen is open and no other screen's body is. With <paramref name="firstSize"/> it also checks the fallback (a bottom strip that does not load after the body did gives the screen's own strips whole, the window over it draws its own backdrop again and no body of
    /// the screen stays resident; the kit is back when the set is) and the HD option off (no kit at all).
    /// </summary>
    private async Task CheckKitWindowScreenAsync(string tag, SteamwovenFullScreenPlan plan, KitWindowScreenView art, bool firstSize, string kitRoot, Func<int, Task> frames, Action<bool, string> require)
    {
        IEnumerable<string> ResidentBackdrops() => SteamwovenKitStoreProbes.ResidentForSelfTest().Select(System.IO.Path.GetFileName).OfType<string>().Where(name => name.StartsWith("backdrop.", StringComparison.Ordinal)).Select(name => name[..^4]);
        var expected = art.BodyParts.Concat(art.Overlays).Order().ToList();
        art.Place(); art.QueueRedraw(); art.ResetFrame();
        await frames(3);
        var set = SteamwovenKitStore.SetFor(plan.Layout.Step);
        var composed = set is null ? null : SteamwovenKitComposer.Screen(plan, set, art.Screen).Value;
        require(composed is not null, $"[{tag}] the synthetic set composes the {art.Name} screen");
        var drawn = art.Kit();
        require(drawn is not null && composed is not null && drawn.SequenceEqual(composed.AllDraws), $"[{tag}] the {art.Name} screen draws the composer's plan (got {(drawn is null ? "none" : string.Join(" ", drawn.Select(draw => draw.PartId + draw.Rect)))})");
        require(art.OwnDrawn().Count == 0, $"[{tag}] over the kit the screen draws none of its own strip arts (drew {string.Join(",", art.OwnDrawn())})");
        require(!art.FrameOwnArt(), $"[{tag}] the window over the {art.Name} body draws none of its own backdrop art");
        // ARC-UI-3296: the creation editor's body is the character surface, which carries no ring: the sheet over it shows the kit's ring part once.
        if (SteamwovenKitTable.Screens[art.Screen].BodyWindow == SteamwovenKitWindow.Character)
            require(AreaKitLensRingProbes.ShownForSelfTest().SequenceEqual([AreaKitLens.RingPart]), $"[{tag}] the creation editor's sheet shows the kit's ring once (got {string.Join(",", AreaKitLensRingProbes.ShownForSelfTest())})");
        if (composed is null || drawn is null) return;
        RequireSoftEdgeBlended(tag, plan, require);
        // ARC-UI-4401: the editor has no round view and nothing in the frame marks its lens: its ring against the lens centre computed from the body piece's rectangle.
        if (SteamwovenKitTable.Screens[art.Screen].BodyWindow == SteamwovenKitWindow.Character && !KitLookCapture)
        {
            var body = composed.BodyPieces[0].Rect;
            var (cornerX, cornerY) = AreaKitLens.CornerOf(SteamwovenKitWindow.Character)!.Value;
            var half = AreaLensPlace.Side / 2f;
            var lens = new Vector2(body.X + (cornerX + half) * body.Width / (float)AreaShopArtLayout.Window.Width, body.Y + (cornerY + half) * body.Height / (float)AreaShopArtLayout.Window.Height);
            _lensRingFailures.Clear();
            await MeasureLensRingAsync(tag, "creation-editor", (lens, body.Width / (double)AreaShopArtLayout.Window.Width), frames, require);
            require(_lensRingFailures.Count == 0, $"[{tag}] the editor's ring is on its computed lens: {string.Join("; ", _lensRingFailures)}");
        }
        for (var i = 0; i < drawn.Count; i++)
            require(art.Nearest(i) == drawn[i].Exact, $"[{tag}] part {drawn[i].PartId} is sampled {(drawn[i].Exact ? "nearest" : "linear")} as its draw is {(drawn[i].Exact ? "exact" : "scaled")}");
        require(ResidentBackdrops().Order().SequenceEqual(expected), $"[{tag}] only the {art.Name} body and its overlays are resident (got {string.Join(",", ResidentBackdrops().Order())}, expected {string.Join(",", expected)})");
        using (var image = GetViewport().GetTexture().GetImage())
        {
            var ratio = new Vector2(image.GetWidth(), image.GetHeight()) / GetViewport().GetVisibleRect().Size;
            Color Pixel(int x, int y) => image.GetPixel(Math.Clamp((int)(x * ratio.X), 0, image.GetWidth() - 1), Math.Clamp((int)(y * ratio.Y), 0, image.GetHeight() - 1));
            Color AtUnit(double x, double y) { var (dx, dy) = plan.ToDevice(x, y); return Pixel((int)Math.Round(dx), (int)Math.Round(dy)); }
            var (top, bottom) = (AtUnit(400, 20), AtUnit(400, 465));
            require(KitLookCapture || Near(top, KitSaveTop), $"[{tag}] the top strip row is the kit's top strip (got {top})");
            require(KitLookCapture || Near(bottom, KitSaveBottom), $"[{tag}] the bottom strip row is the kit's bottom strip (got {bottom})");
            var colours = art.BodyColors();
            for (var i = 0; i < art.BodyPoints.Count; i++)
            {
                var point = AtUnit(art.BodyPoints[i].X, art.BodyPoints[i].Y);
                require(KitLookCapture || Near(point, colours[Math.Min(i, colours.Count - 1)]), $"[{tag}] the body's margin at {art.BodyPoints[i]} is the kit's {art.Name} body (got {point})");
            }
            // The seams of the strips with the body: two device rows either side of its top and bottom edges, at the body's left margin.
            var x = (int)Math.Round(plan.ToDevice(art.BodyPoints[0].X, 0).X);
            var xTop = (int)Math.Round(plan.ToDevice(400, 0).X);   // ARC-UI-3260: the top strip's iron sections stand over its two ends, so the row above the seam is read in the middle, between them
            var (aboveTop, belowTop) = (Pixel(xTop, composed.Body.Rect.Y - 2), Pixel(x, composed.Body.Rect.Y + 2));
            var (aboveBottom, belowBottom) = (Pixel(x, composed.Body.Rect.Bottom - 3), Pixel(x, composed.Bottom.Rect.Y + 2));
            require(KitLookCapture || Near(aboveTop, KitSaveTop) && Near(belowTop, colours[0]), $"[{tag}] the top strip meets the body with no gap (above {aboveTop}, below {belowTop})");
            require(KitLookCapture || Near(aboveBottom, colours[0]) && Near(belowBottom, KitSaveBottom), $"[{tag}] the body meets the bottom strip with no gap (above {aboveBottom}, below {belowBottom})");
            if (composed.BodyPieces.Count > 1)
            {
                // The barter window's two pieces meet at their joint: the pixel row just below the strip's seam, either side of the divider's line and dark column (ARC-UI-4701: units 356 to 359 of the 800, drawn over the joint).
                var joint = composed.BodyPieces[0].Rect.Right;
                var unit = (joint - composed.Body.Rect.X) / 358.0;   // the merchant's piece is 358 units wide
                var y = composed.Body.Rect.Y + 3;
                var (leftOfJoint, rightOfJoint) = (Pixel(joint - (int)Math.Ceiling(2.5 * unit) - 1, y), Pixel(joint + (int)Math.Ceiling(1.5 * unit) + 1, y));
                require(KitLookCapture || Near(leftOfJoint, colours[0]) && Near(rightOfJoint, colours[1]), $"[{tag}] the merchant's side meets the inventory's piece with no gap (left {leftOfJoint}, right {rightOfJoint})");
            }
        }
        await CheckKitMenuPartsAsync(tag, plan, art, true, true, null, frames, require);
        if (!firstSize) return;
        // ARC-UI-3182: a set that lacks the four page sheets leaves the editor's pages their own art, and a set that lacks one fixture leaves its stand-in in the editor's sheet and the shop's barter frame; the screen's kit body stays.
        var lacking = ViewerAutomatedStorage.TempFolder($"arc-steamwoven-kit-{art.Name}-lacking-");
        try
        {
            var bodyWindow = SteamwovenKitTable.Screens[art.Screen].BodyWindow;
            var oneFixture = bodyWindow == SteamwovenKitWindow.Character ? "fixture.health_disc" : "fixture.pack_pit";
            WriteSyntheticKitSet(lacking, plan.Layout.Step, [.. SteamwovenKitTable.Sheets.Values.Select(sheet => sheet.Part), oneFixture]);
            SteamwovenKitStore.UseRoot(lacking);
            art.QueueRedraw(); art.ResetFrame();
            await frames(3);
            require(art.Kit() is not null, $"[{tag}] a set lacking sheets and one fixture still draws the {art.Name} kit body");
            await CheckKitMenuPartsAsync(tag + "-lacking", plan, art, false, true, oneFixture, frames, require);
        }
        finally
        {
            SteamwovenKitStore.UseRoot(kitRoot);
            try { System.IO.Directory.Delete(lacking, true); } catch (Exception exception) when (exception is System.IO.IOException or UnauthorizedAccessException) { GD.Print("ARC-UI-3182 kit smoke: temporary folder not removed: " + exception.Message); }
        }
        art.QueueRedraw(); art.ResetFrame();
        await frames(3);
        // Fallback: a set whose bottom strip file is another size than its manifest says (the body loads first, then the strip does not) gives the screen's own strips whole, the window over it its own backdrop and no resident body (SWI-RUN-5); the same
        // set whole is the kit again.
        var broken = ViewerAutomatedStorage.TempFolder($"arc-steamwoven-kit-{art.Name}-broken-");
        try
        {
            WriteSyntheticKitSet(broken, plan.Layout.Step);
            using (var wrong = Image.CreateEmpty(10, 10, false, Image.Format.Rgba8))
                require(wrong.SavePng(System.IO.Path.Combine(broken, SteamwovenKitSet.FolderName(plan.Layout.Step), "board.charcreatebottombar.png")) == Error.Ok, $"[{tag}] the broken strip file written");
            SteamwovenKitStore.UseRoot(broken);
            art.QueueRedraw(); art.ResetFrame();
            await frames(3);
            var ownArts = new[] { AreaPremadeBrowserArtLayout.TopStripArt, AreaPremadeBrowserArtLayout.BottomStripArt }.Where(number => art.Textures().ContainsKey(number)).ToArray();
            require(art.Kit() is null && art.OwnDrawn().SequenceEqual(ownArts) && ownArts.Length > 0,
                $"[{tag}] a strip that does not load: the screen draws its own strips whole (kit {(art.Kit() is null ? "none" : "drawn")}, own {string.Join(",", art.OwnDrawn())} of {string.Join(",", ownArts)})");
            require(art.FrameOwnArt(), $"[{tag}] a strip that does not load: the window over the body draws its own backdrop art again");
            require(!ResidentBackdrops().Any(), $"[{tag}] a strip that does not load leaves no kit body resident (the body was loaded first): {string.Join(",", ResidentBackdrops())}");
        }
        finally
        {
            SteamwovenKitStore.UseRoot(kitRoot);
            try { System.IO.Directory.Delete(broken, true); } catch (Exception exception) when (exception is System.IO.IOException or UnauthorizedAccessException) { GD.Print("ARC-UI-3041 kit smoke: temporary folder not removed: " + exception.Message); }
        }
        art.QueueRedraw(); art.ResetFrame();
        await frames(3);
        require(art.Kit() is not null && art.OwnDrawn().Count == 0 && !art.FrameOwnArt(), $"[{tag}] the kit is back with a whole set");
        // The HD option off (the Original look): nothing of the kit is drawn or resident, the screen's own arts are the original's.
        var savedHd = _gameSettings.HdInterface;
        _gameSettings = _gameSettings with { HdInterface = false };
        SyncInterfaceHd();
        art.ResetFrame();
        await frames(4);
        require(art.Kit() is null && !ResidentBackdrops().Any(), $"[{tag}] with the HD option off nothing of the kit is drawn or resident");
        _gameSettings = _gameSettings with { HdInterface = savedHd };
        SyncInterfaceHd();
        art.ResetFrame();
        await frames(4);
        require(art.Kit() is not null, $"[{tag}] the kit screen is back with the HD option on");
    }

    /// <summary>
    /// ARC-UI-3182: the creation editor's sheet and the opening shop's barter frame over the kit body draw what the window takes from the kit besides its background, though the bar panel is hidden in the menu screens and publishes nothing:
    /// the menu screen's own publish (<see cref="AreaKitSheets.PublishMenu"/>, <see cref="AreaKitFixtures.PublishMenu"/>) holds the body window's parts, and the bar panel's statics hold none. Editor: the four pages lay their kit sheets (pixel readback at
    /// each page's corner), the round buttons go through the round-part layer with the kit's faces, the schematics tab draws its kit face, the sheet's fixtures and two buttons are the kit's parts (pixel readback). Shop: the barter frame's pits, cells and
    /// fields are the kit's parts (pixel readback). With <paramref name="kitSheets"/> false (the set lacks the four sheets) the pages keep their own art; <paramref name="lackingFixture"/> names a fixture the set lacks, which is then no kit part but its stand-in.
    /// </summary>
    private async Task CheckKitMenuPartsAsync(string tag, SteamwovenFullScreenPlan plan, KitWindowScreenView art, bool kitSheets, bool kitRounds, string? lackingFixture, Func<int, Task> frames, Action<bool, string> require)
    {
        var body = SteamwovenKitTable.Screens[art.Screen].BodyWindow!.Value;
        var editor = body == SteamwovenKitWindow.Character;
        AreaKitFixturesProbes.ResetForSelfTest();
        art.QueueRedraw(); art.ResetFrame();
        await frames(4);
        var expected = SteamwovenKitTable.PartsOf(body).Where(id => id != lackingFixture && LookHolds(id)).Order().ToArray();
        require(AreaKitFixturesProbes.MenuShownForSelfTest().SequenceEqual(expected), $"[{tag}] the {art.Name} screen publishes the {body} window's fixtures the set holds (got {string.Join(", ", AreaKitFixturesProbes.MenuShownForSelfTest())}, expected {expected.Length})");
        var bar = AreaKitSheetsProbes.BarShownForSelfTest();
        require(AreaKitFixturesProbes.BarShownForSelfTest().Count == 0 && bar.Sheets.Count == 0 && bar.Rounds.Count == 0 && bar.Faces.Count == 0, $"[{tag}] nothing is published into the bar panel's statics from the {art.Name} screen");
        int[] sheetArts = editor && kitSheets ? [.. SteamwovenKitTable.Sheets.Keys.Order()] : [];
        int[] faceArts = editor ? [.. SteamwovenKitTable.WindowFaces.Where(pair => pair.Value.Window == body).Select(pair => pair.Key).Order()] : [];
        require(AreaKitSheetsProbes.MenuShownForSelfTest().SequenceEqual(sheetArts), $"[{tag}] the {art.Name} screen publishes {(sheetArts.Length > 0 ? "the four page sheets" : "no page sheet")} (got {string.Join(",", AreaKitSheetsProbes.MenuShownForSelfTest())})");
        require(AreaKitSheetsProbes.MenuFacesShownForSelfTest().SequenceEqual(faceArts), $"[{tag}] the {art.Name} screen publishes {(faceArts.Length > 0 ? "the schematics tab's kit face" : "no kit face")} (got {string.Join(",", AreaKitSheetsProbes.MenuFacesShownForSelfTest())})");
        require(editor && kitRounds ? AreaKitSheetsProbes.MenuRoundShownForSelfTest().SequenceEqual(SteamwovenKitTable.RoundFaces.Keys.Order()) : AreaKitSheetsProbes.MenuRoundShownForSelfTest().Count == 0, $"[{tag}] the {art.Name} screen publishes the round buttons' faces only for the editor's sheet (got {AreaKitSheetsProbes.MenuRoundShownForSelfTest().Count})");
        // The part files that came with the screen stay resident only while it is open (SWI-RUN-5): the sheets are the editor's alone.
        require(SteamwovenKitStoreProbes.ResidentForSelfTest().Count(path => System.IO.Path.GetFileName(path).StartsWith("sheet.", StringComparison.Ordinal)) == sheetArts.Length, $"[{tag}] the {art.Name} screen holds {sheetArts.Length} kit sheet(s) in memory");
        using var shot = GetViewport().GetTexture().GetImage();
        var ratio = new Vector2(shot.GetWidth(), shot.GetHeight()) / GetViewport().GetVisibleRect().Size;
        Color PixelAt(Vector2 point) => shot.GetPixel(Math.Clamp((int)(point.X * ratio.X), 0, shot.GetWidth() - 1), Math.Clamp((int)(point.Y * ratio.Y), 0, shot.GetHeight() - 1));
        bool IsKit(Vector2 at, Color colour) => KitLookCapture || Near(PixelAt(at), colour);
        if (editor)
        {
            var view = _editorPanel!._artView!;
            // Fixtures: the place of each in the sheet's own units, a point inside the part's own area that the content draws nothing over.
            var probes = new (string What, string Id, float X, float Y, Color Colour)[] { ("health disc", "fixture.health_disc", 449, 164, KitFixture), ("fatigue disc", "fixture.fatigue_disc", 449, 236, KitFixture), ("alignment dial", "fixture.align_dial", 30, 170, KitFixture), ("magic-technology ruler", "fixture.mt_ruler", 783, 300, KitFixture) };
            foreach (var (what, id, wx, wy, colour) in probes)
            {
                var kit = id != lackingFixture;
                var at = view.GetGlobalTransform() * new Vector2(wx, wy);
                require(KitLookCapture || Near(PixelAt(at), colour) == kit, $"[{tag}] the editor sheet's {what} is {(kit ? "the kit part" : "its stand-in, not the kit part")} at ({wx}, {wy}) (got {PixelAt(at)})");
            }
            require(AreaKitFixturesProbes.DrawnForSelfTest().Contains("fixture.stat_oval") == (lackingFixture != "fixture.stat_oval"), $"[{tag}] the editor sheet drew the kit's stat ovals");
            // The schematics tab: the kit's face in the art's place, in every look.
            var tab = AreaCharacterSheetArtLayout.Tab(AreaSheetTab.Schemes);
            var tabMiddle = view.GetGlobalTransform() * new Vector2(tab.X + 16, tab.Y + 16);
            require(view.KitFacesForSelfTest().Count(face => face.Art == tab.Art) == 1 && !view.OwnFaceArtsForSelfTest().Contains(tab.Art) && IsKit(tabMiddle, KitFace), $"[{tag}] the editor's schematics tab draws the kit's face (own {string.Join(",", view.OwnFaceArtsForSelfTest())}, pixel {PixelAt(tabMiddle)})");
            // The pages: the kit's sheet behind each one's own controls and text, or its own panel art with no sheet.
            var pages = new (AreaSheetTab Tab, string Name, Func<bool> Visible, Func<bool> Shown, Func<double, double, Vector2> Point, Color Colour)[]
            {
                (AreaSheetTab.Skills, "skills", () => view.Pages.Visible, () => view.Pages.KitSheetShownForSelfTest(), view.Pages.PointForSelfTest, KitSkillsSheet),
                (AreaSheetTab.Tech, "tech", () => view.Pages.Visible, () => view.Pages.KitSheetShownForSelfTest(), view.Pages.PointForSelfTest, KitTechSheet),
                (AreaSheetTab.Spells, "spells", () => view.Spells.Visible, () => view.Spells.KitSheetShownForSelfTest(), view.Spells.PointForSelfTest, KitSpellsSheet),
                (AreaSheetTab.Schemes, "schemes", () => view.Schemes.Visible, () => view.Schemes.KitSheetShownForSelfTest(), view.Schemes.PointForSelfTest, KitSchemesSheet),
            };
            foreach (var page in pages)
            {
                _editorPanel.SelectTabForSelfTest(page.Tab);
                await frames(4);
                require(page.Visible() && page.Shown() == kitSheets, $"[{tag}] the editor's {page.Name} page shows and draws {(kitSheets ? "its kit sheet" : "its own panel art (no kit sheet)")}");
                using var pageShot = GetViewport().GetTexture().GetImage();
                var pageRatio = new Vector2(pageShot.GetWidth(), pageShot.GetHeight()) / GetViewport().GetVisibleRect().Size;
                var point = page.Point(3, 321);
                var probe = pageShot.GetPixel(Math.Clamp((int)(point.X * pageRatio.X), 0, pageShot.GetWidth() - 1), Math.Clamp((int)(point.Y * pageRatio.Y), 0, pageShot.GetHeight() - 1));
                require(KitLookCapture || Near(probe, page.Colour) == kitSheets, $"[{tag}] the editor's {page.Name} page's pixels are {(kitSheets ? "" : "not ")}its kit sheet's colour (got {probe})");
                if (page.Name == "skills")
                    require(view.Pages._round._shown.SequenceEqual(kitSheets ? [.. Enumerable.Range(AreaCharacterSheetPagesLayout.GroupTabArtBase, AreaCharacterSheetPagesLayout.Groups), .. SkillSigns(kitRounds)] : []), $"[{tag}] the editor's skills page draws its round buttons {(kitSheets ? "through the round-part layer" : "as they are")}");
            }
            _editorPanel.SelectTabForSelfTest(AreaSheetTab.Skills);
            await frames(3);
        }
        else
        {
            // The barter frame: the pack's pit and the holder's pit, in the window's units (the frame stands at the screen's (0, 41)); a point of each outside the cells the frame draws over them.
            var probes = new (string What, string Id, float X, float Y)[] { ("pack pit", "fixture.pack_pit", 365, 5), ("holder pit", "fixture.holder_pit_barter", 5, 165) };
            foreach (var (what, id, wx, wy) in probes)
            {
                var kit = id != lackingFixture;
                var (dx, dy) = plan.ToDevice(wx, AreaShopArtLayout.Window.Y + wy);
                var at = new Vector2((float)dx, (float)dy);
                require(KitLookCapture || Near(PixelAt(at), KitFixture) == kit, $"[{tag}] the barter frame's {what} is {(kit ? "the kit part" : "its stand-in, not the kit part")} at ({wx}, {wy}) (got {PixelAt(at)})");
            }
            RequireBarterHolderPlaces(tag, "barter frame", follower: false, require);
            var barterDrawn = new[] { "grid.inventory_cells", "fixture.holder_frame_loot", "fixture.holder_dot_loot", "fixture.count_pit", "fixture.count_icons", "fixture.quote_field", "fixture.panel_divider", "fixture.panel_divider_shade" };
            RequireDividerPlaces(tag, "barter frame", require);
            require(barterDrawn.All(id => AreaKitFixturesProbes.DrawnForSelfTest().Contains(id)), $"[{tag}] the barter frame drew the kit's cell wells, count pits and signs, quote field and divider (drew {string.Join(", ", AreaKitFixturesProbes.DrawnForSelfTest())})");
            require(ResidentFixtureOrGrid().Count > 0, $"[{tag}] the open barter frame holds its fixture and grid parts resident"); // ARC-UI-3147
        }
    }

    /// <summary>ARC-UI-2461 (SWI-BDR-6): the full-screen plates of the column menu pass (ARC_STEAMWOVEN_KIT_SYNTHETIC=1 on the menu smoke): the synthetic kit's main and options plates are the ones drawn, at the plate's corners, and
    /// the plate is nearest-sampled exactly where its baked pixels are the device pixels.</summary>
    private async Task CheckKitPlateAsync(string tag, SteamwovenFullScreenPlan layout, string screen, AreaMenuArtView art, Func<int, Task> frames, Action<bool, string> require)
    {
        var (expectedId, colour) = screen == "main" ? ("backdrop.mainmenuback", KitPlate) : ("backdrop.optionsmenuback", KitOptionsPlate);
        art.Place(); art.QueueRedraw();
        await frames(3);
        require(art.KitPlateForSelfTest() == expectedId, $"[{tag}] the {screen} window draws the kit plate {expectedId}, got {art.KitPlateForSelfTest()}");
        var exact = SteamwovenKitStore.SetFor(layout.Layout.Step) is { } set && set.TryGet(expectedId, out var part) && part.Width == layout.Zone.Width && part.Height == layout.Zone.Height;
        require(art.KitPlateExactForSelfTest() == exact && art.TextureFilter == CanvasItem.TextureFilterEnum.Linear, $"[{tag}] the plate's own sampling is {(exact ? "nearest" : "linear")} as its draw is {(exact ? "exact" : "scaled")} and the labels keep the view's linear filter");
        using var image = GetViewport().GetTexture().GetImage();
        var ratio = new Vector2(image.GetWidth(), image.GetHeight()) / GetViewport().GetVisibleRect().Size;
        Color Pixel(int x, int y) => image.GetPixel(Math.Clamp((int)(x * ratio.X), 0, image.GetWidth() - 1), Math.Clamp((int)(y * ratio.Y), 0, image.GetHeight() - 1));
        var (topLeft, bottomRight) = (Pixel(layout.Zone.X + 8, layout.Zone.Y + 8), Pixel(layout.Zone.Right - 8, layout.Zone.Bottom - 8));
        require(KitLookCapture || Near(topLeft, colour) && Near(bottomRight, colour), $"[{tag}] the plate's corners are the kit plate's colour (got {topLeft} and {bottomRight})");
    }

    /// <summary>
    /// ARC-UI-3036 (census G12 to G14, AC2, AC3): the real world map window over the synthetic kit's <c>backdrop.mapmain</c> (a map view, a continent view and, when the data has one, a town map are one window, interface mode 5). The kit background shows
    /// under it, the window draws no frame art of its own (art 138), and the frame, the map view's hole and the lens read back by pixel: a bare piece of the frame is the kit's colour, the view's and the lens's squares are not. With the part missing
    /// (<paramref name="withoutMap"/>, at the first size) the window keeps its own art and no kit piece is resident; the window closed leaves no trace of the part (SWI-RUN-5).
    /// </summary>
    private async Task CheckKitWorldMapAsync(string tag, SteamwovenHudPlan plan, AreaGameBarPanel panel, Func<int, Task> frames, Action<bool, string> require, Action? withoutMap, Action restore, Vector2I size = default, Action? withoutMarkers = null)
    {
        OpenWorldMap(); await frames(4);
        if (!WorldMapOpen || _worldMapPanel?._artView is not { } view) { GD.Print($"ARC-UI-3036 steamwoven {tag} the world map did not open here (not checked)"); if (WorldMapOpen) CloseWorldMapByPlayer(); return; }
        for (long until = 0; !view.KitBackgroundShown && SmokeWaiting(ref until);) await frames(1);
        await frames(2);
        var zone = SteamwovenWindowZone.ZoneOf(plan);
        require(AreaGameBarPanel.KitBackgroundWindow == SteamwovenKitWindow.WorldMap && panel.KitForSelfTest().Background.Count == 1 && view.KitBackgroundShown, $"[{tag}] the open world map takes the kit's map background (window {AreaGameBarPanel.KitBackgroundWindow}, pieces {panel.KitForSelfTest().Background.Count})");
        require(AreaLensPlace.Surface == AreaKitLens.CornerOf(SteamwovenKitWindow.WorldMap) && AreaWorldMapArtLayout.Lens is (25, 24, _), $"[{tag}] with the kit's map background published the lens stands at the original's ring (ARC-UI-2932; got {AreaWorldMapArtLayout.Lens})");
        RequireOneLensRing(tag, "world map", true, require);
        var piece = panel.KitForSelfTest().Background.Single();
        require(piece.Rect.X == zone.X && piece.Rect.Right == zone.Right && piece.Rect.Y == zone.Y && piece.Rect.Bottom == zone.Bottom, $"[{tag}] the map background tiles the zone {zone}, got {piece.Rect}");
        // Where each probe stands: a bare piece of the frame (left of the zoom button, clear of the buttons and the lens) is the kit's colour; the centre of the map view and of the lens are not (the view draws its own black and picture, the lens the game's view).
        foreach (var (kind, name) in new[] { (AreaWorldMapKind.Map, "map view"), (AreaWorldMapKind.Continent, "continent view"), (AreaWorldMapKind.Town, "town map") })
        {
            if (kind == AreaWorldMapKind.Town && !view.HasTown) continue;
            view.SetKind(kind);
            await frames(3);
            require(view.Kind == kind && view.KitBackgroundShown, $"[{tag}] the {name} is shown over the kit's background");
            using var image = GetViewport().GetTexture().GetImage();
            Color Pixel(Vector2 point) => image.GetPixel(Math.Clamp((int)point.X, 0, image.GetWidth() - 1), Math.Clamp((int)point.Y, 0, image.GetHeight() - 1));
            var frame = Pixel(view.WindowPointForSelfTest(12, 215));
            var inView = Pixel(view.WindowPointForSelfTest(AreaWorldMapArtLayout.View.X + AreaWorldMapArtLayout.View.Width / 2.0, AreaWorldMapArtLayout.View.Y + AreaWorldMapArtLayout.View.Height / 2.0));
            var inLens = Pixel(view.WindowPointForSelfTest(AreaWorldMapArtLayout.Lens.X + AreaWorldMapArtLayout.Lens.Side / 2.0, AreaWorldMapArtLayout.Lens.Y + AreaWorldMapArtLayout.Lens.Side / 2.0));
            require(KitLookCapture || Near(frame, KitMap), $"[{tag}] the {name}'s frame is the kit's colour (got {frame})");
            require(!Near(inView, KitMap), $"[{tag}] the {name}'s hole is clear of the kit's colour (got {inView})");
            require(!Near(inLens, KitMap), $"[{tag}] the lens's hole is clear of the kit's colour (got {inLens})");
            // The letters N E S W are in the frame's picture (ARC-UI-2932): the window writes nothing over it, so the synthetic frame keeps its colour there.
            foreach (var (x, y) in new[] { (724.5, 36.5), (693.6, 73.0), (759.5, 74.5), (728.2, 109.4) })
                for (var dy = -6.0; dy <= 6; dy += 0.5)
                    for (var dx = -6.0; dx <= 6; dx += 0.5)
                        require(KitLookCapture || Near(Pixel(view.WindowPointForSelfTest(x + dx, y + dy)), KitMap), $"[{tag}] the {name} writes no compass letter over the kit's frame at ({x + dx}, {y + dy})");
            // ARC-UI-5204: the compass (not in the continent view) and the Travel button (the walkable map and the town map) are the kit's faces where the window shows them.
            require(view._rings._shown.Contains(AreaWorldMapArtLayout.CompassArt) == view.Shown(AreaWorldMapArtButton.Compass) && view._rings._shown.Contains(AreaWorldMapArtLayout.TravelArt) == view.Shown(AreaWorldMapArtButton.Travel),
                $"[{tag}] the {name}'s compass and Travel buttons are the kit's faces where shown (the layer shows {string.Join(",", view._rings._shown)}, Travel shown {view.Shown(AreaWorldMapArtButton.Travel)})");
            require(view._faces._items.Select(item => item.Art).Order().SequenceEqual([AreaWorldMapArtLayout.ZoomArt, AreaWorldMapArtLayout.WholeArt]),
                $"[{tag}] the {name}'s Zoom and Whole map buttons are the kit's faces (the layer shows {string.Join(",", view._faces._items.Select(item => item.Art))})");
            RequireMapButtonsLit(tag, view, require);
            RequireRoundPartShadows(tag, name, view, require, [.. view._rings._shown.Where(art => AreaKitRoundParts.Of(art) is { Shadowless: false })]);
            if (kind == AreaWorldMapKind.Map) { await CaptureHudAsync("steamwoven-" + tag + "-kit-map", frames); if (BigButtonsOn && size != default) await CheckKitWorldMapBigButtonsAsync(tag, size, panel, view, frames, require); }
            else if (kind == AreaWorldMapKind.Continent) await CaptureHudAsync("steamwoven-" + tag + "-kit-continent", frames);
            else await CaptureHudAsync("steamwoven-" + tag + "-kit-town", frames);
        }
        await CheckKitMapMarkersAsync(tag, size, panel, view, frames, require, withoutMarkers, restore); // ARC-UI-3338
        view.ShowMapOrTown();
        require(SteamwovenKitStoreProbes.ResidentForSelfTest().Count(path => System.IO.Path.GetFileName(path).StartsWith("backdrop.", StringComparison.Ordinal)) == 1, $"[{tag}] only the map's piece is resident while the map is open");
        CloseWorldMapByPlayer(); await frames(4);
        require(!WorldMapOpen && AreaGameBarPanel.KitBackgroundWindow is null && !SteamwovenKitStoreProbes.ResidentForSelfTest().Any(path => System.IO.Path.GetFileName(path).StartsWith("backdrop.", StringComparison.Ordinal)), $"[{tag}] the map closed leaves no kit background resident");
        require(!AreaLensPlace.Unified, $"[{tag}] the map closed leaves the lenses at the windows' own places");
        require(!SteamwovenKitStoreProbes.ResidentForSelfTest().Any(path => System.IO.Path.GetFileNameWithoutExtension(path) == SteamwovenKitTable.MapCover), $"[{tag}] the map closed releases its brass cover");
        if (withoutMap is null) return;
        // SWI-BDR-3: a set without the piece leaves the window's own (pack) art.
        withoutMap();
        panel.Relayout(); OpenWorldMap(); await frames(6);
        require(WorldMapOpen && AreaGameBarPanel.KitBackgroundWindow is null && panel.KitForSelfTest().Background.Count == 0 && !view.KitBackgroundShown, $"[{tag}] with the map piece missing the window keeps its own art");
        require(!AreaLensPlace.Unified, $"[{tag}] with the map piece missing the lens stays at the window's own place");
        CloseWorldMapByPlayer(); await frames(3);
        restore();
        panel.Relayout(); await frames(4);
    }

    /// <summary>
    /// ARC-UI-3296 (AC1): the open window shows its lens ring exactly once. With <paramref name="kitRing"/> one view draws the kit's part (read back by pixel on its band, nothing of it inside the lens) and no lens art is drawn;
    /// without, no ring view shows and the old lens art's ring is drawn.
    /// </summary>
    private void RequireOneLensRing(string tag, string name, bool kitRing, Action<bool, string> require)
    {
        var shown = AreaKitLensRingProbes.ShownForSelfTest();
        if (!kitRing)
        {
            require(shown.Count == 0 && AreaKitLensRingProbes.ArtRingsForSelfTest() > 0, $"[{tag}] the {name} window draws the old lens art's ring and no kit ring (kit rings {shown.Count}, art draws {AreaKitLensRingProbes.ArtRingsForSelfTest()})");
            return;
        }
        require(shown.SequenceEqual([AreaKitLens.RingPart]) && AreaKitLensRingProbes.ArtRingsForSelfTest() == 0, $"[{tag}] the {name} window shows one ring, the kit's part (kit rings {string.Join(",", shown)}, art draws {AreaKitLensRingProbes.ArtRingsForSelfTest()})");
        var lenses = AreaRoundView.VisibleRects();
        if (KitLookCapture || lenses.Count != 1) return;
        using var image = GetViewport().GetTexture().GetImage();
        var ratio = new Vector2(image.GetWidth(), image.GetHeight()) / GetViewport().GetVisibleRect().Size;
        var centre = lenses[0].GetCenter();
        Color At(float radius, Vector2 direction) { var point = (centre + direction * radius) * ratio; return image.GetPixel(Math.Clamp((int)point.X, 0, image.GetWidth() - 1), Math.Clamp((int)point.Y, 0, image.GetHeight() - 1)); }
        var unit = lenses[0].Size.X / AreaLensPlace.Side;
        foreach (var direction in new[] { Vector2.Up, Vector2.Down, Vector2.Left, Vector2.Right })
        {
            var (band, inside) = (At(46.7f * unit, direction), At(40f * unit, direction));
            require(Near(band, KitLensRingColour) && !Near(inside, KitLensRingColour), $"[{tag}] the {name} window's ring lies round the lens circle at {direction} (band {band}, inside {inside})");
        }
    }

    /// <summary>ARC-UI-3147: the resident fixture and grid parts (their textures are held only while their window is open).</summary>
    private static IReadOnlyList<string> ResidentFixtureOrGrid() => [.. SteamwovenKitStoreProbes.ResidentForSelfTest().Select(System.IO.Path.GetFileName).OfType<string>().Where(name => name.StartsWith("fixture.", StringComparison.Ordinal) || name.StartsWith("grid.", StringComparison.Ordinal))];

    private static bool Near(Color a, Color b) => Math.Abs(a.R - b.R) < 0.02f && Math.Abs(a.G - b.G) < 0.02f && Math.Abs(a.B - b.B) < 0.02f;

    /// <summary>ARC-DEV-3300: a look capture (ARC_STEAMWOVEN_KIT_LOOK) may put a real master in place of any part's flat colour, so under it no check asks a pixel for a synthetic kit colour; the draws, places, residency and black fields are still asked.</summary>
    private static bool KitLookCapture => System.Environment.GetEnvironmentVariable("ARC_STEAMWOVEN_KIT_LOOK") is { Length: > 0 };

    /// <summary>The kit's hardware parts drawn at a place of their own over a window's background, each in place of one art.</summary>
    private static string[] PlacedKitParts => [SteamwovenKitTable.MapCover, .. SteamwovenKitTable.ComponentOverlays.Values];

    // A part whose absence leaves its art over the kit's background.
    private static bool LeavesItsArt(string id) => SteamwovenKitTable.SlotCoverUnits.ContainsKey(id) || SteamwovenKitTable.MapMarkerUnits.ContainsKey(id) || PlacedKitParts.Contains(id);

    /// <summary>ARC-UI-5480: false for a slot cover, map marker or placed part the look capture's folder lacks: the written set has none and the art is drawn (<see cref="WriteSyntheticKitSet"/>).</summary>
    private static bool LookHolds(string id) => !KitLookCapture || !LeavesItsArt(id)
        || System.IO.File.Exists(System.IO.Path.Combine(System.Environment.GetEnvironmentVariable("ARC_STEAMWOVEN_KIT_LOOK")!, id + ".png"));

    /// <summary>The smoke's junk pile of the hero's dropped coin (two coins dropped one after the other lie on the hero's tile as a pile, the second under a prototype of its own, so they stay two stacks and the pile outlives a closed window (R5774-1); a single dropped item stays a plain ground item): the pile, the hero's gold before, and why there is none (null when there is one).</summary>
    private (string? Pile, int GoldBefore, string? Skip) DropGoldPile()
    {
        var session = _areaSession;
        var goldBefore = session?.QueryGold() ?? 0;
        if (session is null || !InventoryActive || InventoryOpen) return (null, goldBefore, "no session or the inventory is already open");
        if (session.QueryGold() < 2) return (null, goldBefore, "the hero has fewer than two coins");
        if (!HeroLocationKnown()) return (null, goldBefore, "the hero's tile is not known");
        var dropped = session.DropHeroGold(session.Version, 1, GoldPileKind());
        var second = session.DropHeroGold(session.Version, 1, GoldPileKind() with { Prototype = GoldPileKind().Prototype + 1 });
        var pile = dropped.Disposition == GameSessionDisposition.Changed && second.Disposition == GameSessionDisposition.Changed
            ? session.QueryJunkPiles().FirstOrDefault(p => p.Items.Any(item => item.Entity == dropped.Item || item.Entity == second.Item))?.Entity : null;
        return (pile, goldBefore, pile is null ? $"the drop makes no junk pile (dispositions {dropped.Disposition}, {second.Disposition}, piles {session.QueryJunkPiles().Count})" : null);
    }

    /// <summary>The coins come back out of the pile one by one (a pile's items are looted, not picked up from the ground).</summary>
    private void ReturnGoldPile(string? pile)
    {
        if (pile is not null && _areaSession is { } cleanup)
            foreach (var item in cleanup.QueryJunkPiles().Where(p => p.Entity == pile).SelectMany(p => p.Items).ToList()) _inventoryHost?.Loot(cleanup, pile, item.Entity);
    }

    /// <summary>ARC-UI-3358: the Original look's loot window of the same pile (the HD option off), saved as steamwoven-TAG-loot-pile for the composite's first column.</summary>
    private async Task CaptureLegacyLootPileAsync(string tag, Func<int, Task> frames)
    {
        var (pile, _, skip) = DropGoldPile();
        if (pile is null) { GD.Print($"ARC-UI-3358 legacy loot pile {tag} SKIP {skip}"); return; }
        OpenInventory(pile);
        await frames(4);
        if (_inventoryPanel?._area is { LootLook: true } area) { area.SetBodyDoll(false); area.SetHeroDoll(false); area.QueueRedraw(); await frames(2); await CaptureHudAsync("steamwoven-" + tag + "-loot-pile", frames); }
        EndInventory();
        await frames(3);
        ReturnGoldPile(pile);
    }

    /// <summary>
    /// ARC-UI-3032 (AC2): the real loot window over the kit background: a junk pile of the hero's dropped coin is opened in the loot window and the window draws neither of its background arts (234 and 221) and takes both doll covers
    /// from the kit; with the kit background gone it draws the arts again and no cover. The step is skipped, and says so, when the smoke's hero has no coin to drop, no known tile or the original arts do not read (the loot look).
    /// </summary>
    private async Task CheckKitLootWindowAsync(string tag, AreaGameBarPanel panel, string root, Func<int, Task> frames, Action<bool, string> require, Vector2I size = default)
    {
        var (pile, goldBefore, skip) = DropGoldPile();
        if (skip is null)
        {
            // The real host names the kit window from the interface stack: the smoke override stands down while the loot window is open.
            var override_ = _smokeKitBackdrop;
            _smokeKitBackdrop = null;
            // The same window with no kit (the "before" of the owner's composite): the window draws its own arts 234 and 221 and no kit cover.
            SteamwovenKitStore.UseRoot(null);
            panel.Relayout();
            await frames(4);
            OpenInventory(pile);
            await frames(4);
            if (_inventoryPanel?._area is { LootLook: true } plain)
            {
                plain.QueueRedraw();
                await frames(2);
                var (plainBackgrounds, plainCovers) = plain.LootDrawForSelfTest;
                require(AreaGameBarPanel.KitBackgroundWindow is null && !plain.KitBackgroundShown && plainBackgrounds.SequenceEqual([234, 221]) && plainCovers.Count == 0,
                    $"[{tag}] with no kit the loot window draws its own arts 234 and 221 and no kit cover (drew {string.Join(",", plainBackgrounds)}, kit covers {string.Join(",", plainCovers)})");
                require(plain.RingsShownForSelfTest().Count == 0, $"[{tag}] with no kit the loot window draws its own buttons (from the kit {string.Join(",", plain.RingsShownForSelfTest())})");
                await WaitFramesResampledAsync(frames); // else the picture may hold the pack's art before it is sharp
                await CaptureHudAsync("steamwoven-" + tag + "-loot-before", frames);
            }
            EndInventory();
            await frames(3);
            SteamwovenKitStore.UseRoot(root);
            panel.Relayout();
            await frames(4);
            OpenInventory(pile);
            await frames(4);
            var area = _inventoryPanel?._area;
            if (!InventoryOpen || area is null || !area.LootLook) skip = "the loot window did not open in its original look";
            else
            {
                require(AreaGameBarPanel.KitBackgroundWindow == SteamwovenKitWindow.Loot, $"[{tag}] the open loot window takes the kit's loot background");
                // ARC-UI-3358 (AC2): with both doll views off (the window as the player opens it) the real loot window draws the pack and holder pits, the two cell grids, the five count pits with their signs and the arrange legend:
                // the kit's parts where the set has them, else their stand-ins; never bare background.
                area.SetBodyDoll(false); area.SetHeroDoll(false);
                AreaKitFixturesProbes.ResetForSelfTest();
                area.QueueRedraw();
                await frames(2);
                string[] lootFields = ["grid.inventory_cells", "fixture.pack_pit", "fixture.holder_pit_loot", "fixture.holder_frame_loot", "fixture.holder_dot_loot", "fixture.panel_divider", "fixture.panel_divider_shade", "fixture.count_pit", "fixture.count_icons", "fixture.arrange_legend"];
                var lootDrawn = AreaKitFixturesProbes.DrawnForSelfTest();
                await CaptureHudAsync("steamwoven-" + tag + "-loot-open-dolls-off", frames);
                require(!area.BodyDoll && !area.HeroDoll && area.KitBackgroundShown && lootFields.All(lootDrawn.Contains),
                    $"[{tag}] over the kit background the real loot window, doll views off, draws the pits, grids, count pits and signs and the arrange legend (drew {string.Join(",", lootDrawn)})");
                RequireDividerPlaces(tag, "loot window", require);
                await CheckKitHeroDollAsync("loot", tag, area, frames, require); // ARC-UI-5414
                // Both doll views on (a pile has no body doll, so these show only where the object allows them): the covers drawn are the kit's.
                area.SetBodyDoll(true); area.SetHeroDoll(true);
                area.QueueRedraw();
                await frames(2);
                var (backgrounds, covers) = area.LootDrawForSelfTest;
                require(area.KitBackgroundShown && backgrounds.Count == 0, $"[{tag}] over the kit background the loot window draws no background art of its own (drew {string.Join(",", backgrounds)})");
                // ARC-UI-3347: the arrange button is the kit's in every loot window, the hero's doll and bag buttons where the window shows them.
                require(area.RingsShownForSelfTest().Contains(340) && (!area.HeroTogglesShown || (area.RingsShownForSelfTest().Contains(338) && area.RingsShownForSelfTest().Contains(339))),
                    $"[{tag}] the loot window's ringed buttons are the kit's (from the kit {string.Join(",", area.RingsShownForSelfTest())}, hero toggles {area.HeroTogglesShown})");
                RequireRoundPartShadows(tag, "loot window", area, require, [.. area.HeroTogglesShown ? new[] { 338, 339, 340 } : [340]]);
                // ARC-UI-5204: Take all is the kit's face wherever the window shows it (the steal window has none).
                require(area.RingsShownForSelfTest().Contains(AreaLootArtLayout.TakeAllArt) == AreaLootArtLayout.TakeAllShown(area.Mode), $"[{tag}] the loot window's Take all is the kit's face (from the kit {string.Join(",", area.RingsShownForSelfTest())})");
                // The hero's doll cover shows on a pile too (only the body's doll view needs a body), so it is asserted positively.
                require(!area.HeroDoll || covers.Contains(341), $"[{tag}] the hero's doll cover is the kit's when its view is on (kit covers {string.Join(",", covers)})");
                require(covers.Contains(349) == area.BodyDoll && covers.Contains(341) == area.HeroDoll, $"[{tag}] the doll covers it draws are the kit's (kit covers {string.Join(",", covers)}, body doll {area.BodyDoll}, hero doll {area.HeroDoll})");
                RequireOneLensRing(tag, "loot", true, require);
                await CaptureHudAsync("steamwoven-" + tag + "-loot-open", frames);
                if (BigButtonsOn && size != default) await CheckKitLootTakeAllAsync(tag, size, panel, area, frames, require);
                if (AreaStatHotSpots.HeroShown(area.LookMode, area.HeroDoll)) await CheckKitStatButtonsAsync("loot", tag, size, panel, area, frames, require, kitFaces: true);
                await CheckKitOvalBoxesAsync("loot", tag, size, panel, area, frames, require, kitFaces: true);
                // ARC-UI-3147: the fixture and grid parts are resident while the loot window is open and gone with it.
                require(ResidentFixtureOrGrid().Count > 0, $"[{tag}] the open loot window holds its fixture and grid parts resident");
                EndInventory();
                await frames(3);
                require(ResidentFixtureOrGrid().Count == 0, $"[{tag}] closing the loot window releases its fixture and grid parts (still resident {string.Join(",", ResidentFixtureOrGrid())})");
                // ARC-UI-3147: the steal window is the same pile read as a pocket being picked: the same fixtures and grid are drawn over the kit background.
                _pickPocketVictim = pile;
                AreaKitFixturesProbes.ResetForSelfTest();
                OpenInventory(pile);
                await frames(4);
                if (_inventoryPanel?._area is { LootLook: true, Mode: AreaInventoryMode.Steal } stealArea)
                {
                    stealArea.SetBodyDoll(false); stealArea.SetHeroDoll(false);
                    stealArea.QueueRedraw();
                    await frames(2);
                    var stealDrawn = AreaKitFixturesProbes.DrawnForSelfTest();
                    require(stealArea.KitBackgroundShown && lootFields.All(stealDrawn.Contains), $"[{tag}] over the kit background the real steal window draws the pits, grids, count pits and signs and the arrange legend (drew {string.Join(",", stealDrawn)})");
                    require(ResidentFixtureOrGrid().Count > 0, $"[{tag}] the open steal window holds its fixture and grid parts resident");
                }
                else require(false, $"[{tag}] the steal window opens in the original look (mode {_inventoryPanel?._area?.Mode})");
                EndInventory();
                await frames(3);
                _pickPocketVictim = null;
                require(ResidentFixtureOrGrid().Count == 0, $"[{tag}] closing the steal window releases its fixture and grid parts (still resident {string.Join(",", ResidentFixtureOrGrid())})");
                GD.Print($"ARC-UI-3147 {tag} loot and steal windows: fixtures drawn, parts resident while open and released on close");
            }
            // ARC-UI-5444: the doll view of the other party needs a body, which the pile is not.
            if (skip is null && !await WithPartnerWindowsAsync(frames, require, async (window, partner) =>
            {
                await CheckKitPartnerDollAsync(window, barter: false, tag, partner, frames, require);
                if (window == "steal") await CheckKitHeroDollAsync(window, tag, partner, frames, require); // ARC-UI-5442: the loot window's is checked above, over the gold pile
            }))
                GD.Print($"ARC-UI-5444 kit loot and steal windows {tag} SKIP no NPC of the map wears an item");
            _smokeKitBackdrop = override_;
            if (InventoryOpen) EndInventory();
            ReturnGoldPile(pile);
            require(_areaSession is { } after && after.QueryGold() == goldBefore, $"[{tag}] the two dropped coins are back in the hero's purse (had {goldBefore}, has {_areaSession?.QueryGold()})");
        }
        if (skip is not null) GD.Print($"ARC-UI-3032 kit-loot-window {tag} SKIP {skip}");
    }

    /// <summary>
    /// ARC-UI-3035 (census G06 to G09; the NPC sheet G10 is the same window in the same interface mode, read-only): the open sheet takes the kit's character backdrop, and each page lays its kit sheet over it, read back by pixel, in
    /// place of its own panel art (29, 30, 31, 567); the sheets go with the window. With <paramref name="kitSheets"/> false the set lacks the four sheets: the background is still the kit's and every page keeps its own art (the fallback).
    /// </summary>
    private async Task CheckKitSheetPagesAsync(AreaGameBarPanel panel, string tag, Func<int, Task> frames, Action<bool, string> require, bool kitSheets = true, bool kitRounds = true)
    {
        OpenSheet(); await frames(5);
        require(SheetOpen && panel.KitForSelfTest().Background is [{ PartId: "backdrop.char_maint" }], $"[{tag}] the open sheet takes the kit's character backdrop (got {string.Join(",", panel.KitForSelfTest().Background.Select(draw => draw.PartId))})");
        require(kitSheets ? AreaKitSheetsProbes.ShownForSelfTest().SequenceEqual([29, 30, 31, 567]) : AreaKitSheetsProbes.ShownForSelfTest().Count == 0, $"[{tag}] the page sheets are {(kitSheets ? "the kit's" : "left to the pages' own art")} (got {string.Join(",", AreaKitSheetsProbes.ShownForSelfTest())})");
        // ARC-UI-3320: the kit's round-button faces are published with the sheets while the set holds them: all 28 buttons, or none when the set has no plate for any.
        require(kitRounds ? AreaKitSheetsProbes.RoundShownForSelfTest().SequenceEqual(SteamwovenKitTable.RoundFaces.Keys.Order()) : AreaKitSheetsProbes.RoundShownForSelfTest().Count == 0,
            $"[{tag}] the round buttons' faces are {(kitRounds ? "the kit's, all 28" : "none (the set has no plate)")} (got {AreaKitSheetsProbes.RoundShownForSelfTest().Count})");
        var view = _sheetPanel!._artView!;
        // A corner of the page's rectangle holds no text or button: the probe reads the sheet colour of the page's kit part.
        var pages = new (AreaSheetTab Tab, string Name, Func<bool> Visible, Func<bool> Shown, Func<double, double, Vector2> Point, Color Colour)[]
        {
            (AreaSheetTab.Skills, "skills", () => view.Pages.Visible, () => view.Pages.KitSheetShownForSelfTest(), view.Pages.PointForSelfTest, KitSkillsSheet),
            (AreaSheetTab.Tech, "tech", () => view.Pages.Visible, () => view.Pages.KitSheetShownForSelfTest(), view.Pages.PointForSelfTest, KitTechSheet),
            (AreaSheetTab.Spells, "spells", () => view.Spells.Visible, () => view.Spells.KitSheetShownForSelfTest(), view.Spells.PointForSelfTest, KitSpellsSheet),
            (AreaSheetTab.Schemes, "schemes", () => view.Schemes.Visible, () => view.Schemes.KitSheetShownForSelfTest(), view.Schemes.PointForSelfTest, KitSchemesSheet),
        };
        foreach (var page in pages)
        {
            _sheetPanel.SelectTabForSelfTest(page.Tab);
            await frames(4);
            require(page.Visible() && page.Shown() == kitSheets, $"[{tag}] the {page.Name} page shows and draws {(kitSheets ? "its kit sheet" : "its own panel art (no kit sheet)")}");
            // ARC-UI-3101: over the kit's sheet the page's round buttons go through the round-part layer (cut to their gold circle, with the generated shadow); on the page's own art none does.
            var rounds = page.Name switch { "skills" => view.Pages._round._shown, "tech" => view.Pages._round._shown, "spells" => view.Spells._round._shown, _ => [] };
            IReadOnlyList<int> expectedRounds = !kitSheets ? [] : page.Name switch
            {
                "skills" => [.. Enumerable.Range(AreaCharacterSheetPagesLayout.GroupTabArtBase, AreaCharacterSheetPagesLayout.Groups), .. SkillSigns(kitRounds)],
                "tech" => [.. Enumerable.Range(AreaCharacterSheetPagesLayout.DisciplineArtBase, AreaCharacterSheetPagesLayout.Disciplines)],
                "spells" => [.. AreaCharacterSheetSpellsLayout.CollegeArtNumbers],
                _ => [],
            };
            require(rounds.SequenceEqual(expectedRounds), $"[{tag}] the {page.Name} page draws its round buttons {(kitSheets ? "through the round-part layer" : "as they are")} (got {string.Join(",", rounds)})");
            if (kitSheets) RequireRoundPartShadows(tag, page.Name + " page", view, require, [.. expectedRounds.Except(SkillSigns(true))]);
            if (page.Name == "skills")
            {
                // ARC-UI-5500: the same page read-only (an NPC's sheet) has no + and −; over the kit's sheet the eight plain domes of art 29 stand in their sockets, on the page's own art (which paints them) none is added.
                var hero = view.Pages.ReadOnly;
                view.Pages.ReadOnly = true; view.Pages.QueueRedraw();
                await frames(2);
                IReadOnlyList<int> expectedReadOnly = kitSheets ? [.. expectedRounds.Except(SkillSigns(true)), .. Enumerable.Repeat(AreaCharacterSheetPagesLayout.SkillsBackgroundArt, 8)] : [];
                require(view.Pages._round._shown.SequenceEqual(expectedReadOnly), $"[{tag}] the read-only skills page draws its plain domes {(kitSheets ? "in the kit sheet's sockets" : "with its own art alone")} (got {string.Join(",", view.Pages._round._shown)})");
                view.Pages.ReadOnly = hero; view.Pages.QueueRedraw();
                await frames(2);
                require(view.Pages._round._shown.SequenceEqual(expectedRounds), $"[{tag}] the hero's skills page has no plain dome (got {string.Join(",", view.Pages._round._shown)})");
                if (kitSheets && kitRounds && !KitLookCapture) await CheckKitSkillSignsAsync(tag, view.Pages, frames, require);
            }
            using var shot = GetViewport().GetTexture().GetImage();
            var ratio = new Vector2(shot.GetWidth(), shot.GetHeight()) / GetViewport().GetVisibleRect().Size;
            Color PixelAt(Vector2 point) => shot.GetPixel(Math.Clamp((int)(point.X * ratio.X), 0, shot.GetWidth() - 1), Math.Clamp((int)(point.Y * ratio.Y), 0, shot.GetHeight() - 1));
            var probe = PixelAt(page.Point(3, 321));
            require(KitLookCapture || Near(probe, page.Colour) == kitSheets, $"[{tag}] the {page.Name} page's pixels are {(kitSheets ? "" : "not ")}its kit sheet's colour (got {probe})");
            // ARC-UI-3320: over the kit's sheet and the kit's plates the middle of a round button is its plate's colour (the selected one, the first of its row, is its pressed face), a corner of its art's rectangle is cut away (not the plate's colour);
            // otherwise (no kit sheet, or a set without the plates) it is the art's own frame, never the flat colour.
            const int selected = 0;
            List<(int Art, (int X, int Y) Place)> tabs = page.Name switch
            {
                "skills" => [.. Enumerable.Range(0, AreaCharacterSheetPagesLayout.Groups).Select(group => (AreaCharacterSheetPagesLayout.GroupTabArtBase + group, AreaCharacterSheetPagesLayout.GroupTab(group)))],
                "tech" => [.. Enumerable.Range(0, AreaCharacterSheetPagesLayout.Disciplines).Select(discipline => (AreaCharacterSheetPagesLayout.DisciplineArtBase + discipline, AreaCharacterSheetPagesLayout.DisciplineTab(discipline)))],
                "spells" => [.. Enumerable.Range(0, AreaCharacterSheetSpellsLayout.Colleges).Select(college => (AreaCharacterSheetSpellsLayout.CollegeArt(college), AreaCharacterSheetSpellsLayout.CollegeTab(college)))],
                _ => [],
            };
            // A look capture (ARC_STEAMWOVEN_KIT_LOOK) puts the real plates in place of the flat colours, so the colour reads are skipped.
            if (tabs.Count > 0 && !KitLookCapture)
            {
                Vector2 Middle(int index) { var part = AreaKitRoundParts.Of(tabs[index].Art)!.Value; return page.Point(tabs[index].Place.X + part.Cx, tabs[index].Place.Y + part.Cy); }
                var drawsKit = kitSheets && kitRounds;
                require(Near(PixelAt(Middle(1)), KitRound) == drawsKit, $"[{tag}] the {page.Name} page's second round button is {(drawsKit ? "" : "not ")}the kit's idle face (got {PixelAt(Middle(1))})");
                require(Near(PixelAt(Middle(selected)), KitRoundPressed) == drawsKit, $"[{tag}] the {page.Name} page's selected round button is {(drawsKit ? "" : "not ")}the kit's pressed face (got {PixelAt(Middle(selected))})");
                if (drawsKit)
                {
                    var corner = tabs[1];
                    require(!Near(PixelAt(page.Point(corner.Place.X + 0.5, corner.Place.Y + 0.5)), KitRound), $"[{tag}] the {page.Name} page's round button is cut to its circle (the art's corner is not the plate's colour)");
                }
            }
            await CaptureHudAsync("steamwoven-" + tag + "-sheet-" + page.Name + (!kitSheets ? "-own" : kitRounds ? "" : "-roundless"), frames);
        }
        require(SteamwovenKitStoreProbes.ResidentForSelfTest().Count(path => System.IO.Path.GetFileName(path).StartsWith("sheet.", StringComparison.Ordinal)) == (kitSheets ? 4 : 0), $"[{tag}] the open sheet holds {(kitSheets ? "its four kit sheets" : "no kit sheet")} in memory");
        EndSheet(); await frames(3);
        require(!SheetOpen && AreaKitSheetsProbes.ShownForSelfTest().Count == 0 && panel.KitForSelfTest().Background.Count == 0, $"[{tag}] the kit sheets go with the window");
        // SWI-RUN-5: the open window's sheets are resident while it is open and released with it.
        require(!SteamwovenKitStoreProbes.ResidentForSelfTest().Any(path => System.IO.Path.GetFileName(path).StartsWith("sheet.", StringComparison.Ordinal)), $"[{tag}] no kit sheet stays resident after the window closes");
    }

    /// <summary>
    /// ARC-UI-3037 (census G01, G05, G10 to G12, G15, G17): each covered window, opened for real, draws no background art of its own over a complete kit background and draws it otherwise. The kit's parts are flat colours, so the share
    /// of the zone's pixels (sampled) that are the window's kit colours says which one shows: most of the zone with the kit, none without (<paramref name="kit"/> false: the set lacks each window's backdrop, the
    /// window's own art stands). The window's controls, text and holes are drawn either way.
    /// </summary>
    private async Task CheckKitWindowBackgroundsAsync(AreaGameBarPanel panel, SteamwovenHudPlan plan, string tag, Func<int, Task> frames, Action<bool, string> require, bool kit, bool fixtures = true, bool sheetComplete = true, bool lensRing = true)
    {
        var zone = SteamwovenWindowZone.ZoneOf(plan);
        (string Name, Action Open, Func<bool> IsOpen, Action Close, SteamwovenKitWindow Window, Color[] Colours)[] windows =
        [
            ("inventory", () => OpenInventory(), () => InventoryOpen, EndInventory, SteamwovenKitWindow.Inventory, [KitDoll, KitInventory]),
            ("identify", () => SteamwovenOpenService(ItemServiceKind.Identify), () => ItemServiceOpen, EndItemService, SteamwovenKitWindow.Inventory, [KitDoll, KitInventory]),
            ("repair", () => SteamwovenOpenService(ItemServiceKind.Repair), () => ItemServiceOpen, EndItemService, SteamwovenKitWindow.Inventory, [KitDoll, KitInventory]),
            ("sheet", OpenSheet, () => SheetOpen, EndSheet, SteamwovenKitWindow.Character, [KitCharacter]),
            ("logbook", OpenLogbook, () => LogbookOpen, CloseLogbookByPlayer, SteamwovenKitWindow.Logbook, sheetComplete ? [KitLogSide, KitLogBook, KitLogFrame] : [KitLogSide, KitLogBook]),
            ("schematics", () => OpenSchematics(), () => SchematicsOpen, CloseSchematicsByPlayer, SteamwovenKitWindow.Schematic, [KitSchematic]),
        ];
        foreach (var (name, open, isOpen, close, window, colours) in windows.Where(window => BarWindowWanted(window.Name)))
        {
            if (isOpen()) close();
            await frames(3);
            // ARC-UI-3321: the character window is drawn from the kit whole or not at all: with a fixture or a sheet button layer missing it keeps its own art.
            var kitHere = kit && (!SteamwovenKitTable.NeedsEveryPart(window) || (fixtures && sheetComplete));
            AreaKitStandInsProbes.ResetForSelfTest();
            AreaKitFixturesProbes.ResetForSelfTest();
            open();
            await frames(6);
            require(isOpen(), $"[{tag}] the {name} window opens");
            require(AreaGameBarPanel.KitBackgroundWindow == (kitHere ? window : null) && (panel.KitForSelfTest().Background.Count > 0) == kitHere, $"[{tag}] the {name} window is {(kitHere ? "published as standing over its kit background" : "left to its own art (no complete kit background)")} (got {AreaGameBarPanel.KitBackgroundWindow})");
            require(AreaLensPlace.Unified == kitHere, $"[{tag}] the {name} window with {(kitHere ? "its kit background published" : "no kit background")} has the lens at {(kitHere ? "the kit's common place" : "its own place")} (Unified {AreaLensPlace.Unified})");
            await frames(3);
            // The window's own draw took the kit branch (it drew its stand-ins for the elements the old art held) exactly when the kit's background shows.
            require(AreaKitStandInsProbes.DrawnForSelfTest().Contains(window) == kitHere, $"[{tag}] the {name} window {(kitHere ? "drew its stand-in fields over the kit's background" : "drew its own art, no stand-in fields")}");
            // ARC-UI-3098: the window's fixtures that the set holds are the ones published and drawn from the kit; with the set lacking them none is, and the stand-ins are (the pixel probes of the sheet below say which).
            var expectedFixtures = kitHere && fixtures ? SteamwovenKitTable.PartsOf(window).Where(LookHolds).Order().ToArray() : [];
            if (window == SteamwovenKitWindow.Inventory && kitHere && fixtures) RequireDividerPlaces(tag, name + " window", require);
            require(AreaKitFixturesProbes.ShownForSelfTest().SequenceEqual(expectedFixtures), $"[{tag}] the {name} window shows {(expectedFixtures.Length > 0 ? "its fixtures" : "no fixture")} from the kit (got {string.Join(", ", AreaKitFixturesProbes.ShownForSelfTest())})");
            require(expectedFixtures.Where(id => !id.EndsWith("_hover", StringComparison.Ordinal) && !id.EndsWith("_pressed", StringComparison.Ordinal) && !SteamwovenKitTable.SlotCoverUnits.ContainsKey(id) && !SteamwovenKitTable.ComponentOverlays.Values.Contains(id)).All(id => AreaKitFixturesProbes.DrawnForSelfTest().Contains(id)) && (expectedFixtures.Length > 0 || AreaKitFixturesProbes.DrawnForSelfTest().Count == 0), $"[{tag}] the {name} window draws every fixture the kit has (drawn {string.Join(", ", AreaKitFixturesProbes.DrawnForSelfTest())})");
            if (name == "inventory" && _inventoryPanel?._area is { _view: { } own })
                RequireSlotCovers(tag, "inventory window", AreaInventoryDrag.SlotRects.ToDictionary(pair => pair.Key, pair => (pair.Value.X, pair.Value.Y, (float?)null, (float?)null)),
                    slot => own.Doll.FirstOrDefault(entry => entry.Slot == slot)?.Entity, kitHere && fixtures, require);
            // ARC-UI-3101, ARC-UI-3296: a composed surface puts the lens at its own place; the lens is 89 units either way, and its ring is drawn once.
            require(AreaLensPlace.Surface == (kitHere ? AreaKitLens.CornerOf(window) : null), $"[{tag}] the {name} window's lens place is {(kitHere ? "the surface's" : "its own")} (got {AreaLensPlace.Surface})");
            var lensUnit = SteamwovenWindowZone.UnitScale(plan);
            foreach (var lens in AreaRoundView.VisibleRects()) require(Math.Abs(lens.Size.X - AreaLensPlace.Side * lensUnit) <= 1, $"[{tag}] the {name} lens is {AreaLensPlace.Side} units wide ({lens.Size.X / lensUnit:F2})");
            RequireOneLensRing(tag, name, kitHere && lensRing, require);
            if (name == "logbook") // ARC-UI-2930: the page frame is the kit's sheet over the kit's background and the window's own art without it.
                require(_logbookPanel?._artView is { } logbookView && logbookView._kitSheet.Shown == (kitHere && sheetComplete) && AreaKitSheetsProbes.ShownForSelfTest().SequenceEqual(kitHere && sheetComplete ? [AreaLogbookArtLayout.PageArt] : []),
                    $"[{tag}] the logbook's page frame is {(kitHere && sheetComplete ? "the kit's sheet" : "its own art")} (got {string.Join(",", AreaKitSheetsProbes.ShownForSelfTest())})");
            using (var shot = GetViewport().GetTexture().GetImage())
            {
                var ratio = new Vector2(shot.GetWidth(), shot.GetHeight()) / GetViewport().GetVisibleRect().Size;
                int total = 0, hits = 0;
                var perColour = new int[colours.Length];
                for (var y = zone.Y + 6; y < zone.Bottom - 6; y += 6)
                    for (var x = zone.X + 6; x < zone.Right - 6; x += 6)
                    {
                        var pixel = shot.GetPixel(Math.Clamp((int)(x * ratio.X), 0, shot.GetWidth() - 1), Math.Clamp((int)(y * ratio.Y), 0, shot.GetHeight() - 1));
                        total++;
                        if (colours.Any(colour => Near(pixel, colour))) hits++;
                        for (var c = 0; c < colours.Length; c++) if (Near(pixel, colours[c])) perColour[c]++;
                    }
                var share = total == 0 ? 0 : (double)hits / total;
                // Every piece of the window's background shows (a window that still drew only one of its two old arts would hide the other piece).
                // ARC-UI-3165: a look capture puts a real surface in place of the flat colours, so the colour shares are not asked.
                require(!kitHere || KitLookCapture || perColour.All(count => total > 0 && (double)count / total > 0.02), $"[{tag}] every piece of the {name} window's kit background shows (shares {string.Join(", ", perColour.Select(count => ((double)count / Math.Max(1, total)).ToString("F3")))})");
                GD.Print($"ARC-UI-3037 {tag} {name} kit-colour share {share:F3}");
                require(KitLookCapture || (kitHere ? share > 0.10 : share < 0.01), $"[{tag}] the {name} window's pixels are {(kitHere ? "mostly" : "not")} the kit's colours (share {share:F3}): its own background art is {(kitHere ? "not drawn" : "drawn")}");
                // ARC-UI-3165 (method A condition 1): the words and numbers art 22 had baked in are the sheet's own text over the kit's background (the eight stat names, the dial's E and G, the ruler's seven divisions), none with the art's own background.
                if (name == "sheet" && _sheetPanel?._artView is { } labelView)
                {
                    var allLabels = AreaKitStandIns.SheetLabels().Select(label => label.Text).ToArray();
                    require(allLabels.Length == 17 && string.Join(" ", allLabels) == "ST IN CN WP DX PE BE CH E G 75 50 25 0 25 50 75", $"[{tag}] the baked-in text of art 22 the sheet owes is 8 stat names, E, G and 7 ruler divisions (got {string.Join(" ", allLabels)})");
                    // ARC-UI-3299, ARC-UI-3321: over the kit the label parts and the ruler part (with its divisions) are laid, so no text of theirs is written; a set without them leaves the whole sheet to its own art.
                    var partIds = AreaKitStandIns.SheetLabelPartPlaces.Select(place => place.Id).ToArray();
                    var expectedParts = kitHere ? partIds.Order().ToArray() : [];
                    require(labelView.KitLabelPartsDrawnForSelfTest.SequenceEqual(expectedParts), $"[{tag}] the sheet laid {(expectedParts.Length > 0 ? "the kit's label parts" : "no kit label part")} over the background (got {string.Join(", ", labelView.KitLabelPartsDrawnForSelfTest)})");
                    var carriedParts = expectedParts.ToHashSet();
                    if (kitHere) carriedParts.Add(AreaKitStandIns.RulerPart);
                    var expectedLabels = AreaKitStandIns.SheetLabels(carriedParts).Select(label => label.Text).ToArray();
                    require(kitHere ? labelView.KitLabelsDrawnForSelfTest.SequenceEqual(expectedLabels) : labelView.KitLabelsDrawnForSelfTest.Count == 0, $"[{tag}] the sheet {(kitHere ? "wrote its own stat names, dial letters and ruler divisions over the kit's background" : "wrote none of them over its own art")} (drew {string.Join(" ", labelView.KitLabelsDrawnForSelfTest)})");
                }
                // ARC-UI-3037, ARC-UI-3321: the sheet's gauges and two of its buttons are drawn from the kit (a point of each, in window units): the health heart, the fatigue cross, the alignment dial's face, the ruler, strength's − and health's + button.
                if (kitHere && name == "sheet" && _sheetPanel?._artView is { } sheetView && System.Environment.GetEnvironmentVariable("ARC_STEAMWOVEN_KIT_FIXTURES") is not { Length: > 0 })
                    foreach (var (what, wx, wy, kitColour) in new (string, float, float, Color)[] { ("health heart", 449, 164, KitFixture), ("fatigue cross", 449, 236, KitFixture), ("alignment dial face", 30, 170, KitFixture), ("magic-technology ruler", 783, 300, KitFixture), ("strength minus button", 176, 123, KitSheetButton), ("health plus button", 472, 151, KitSheetButton) })
                    {
                        var at = sheetView.GetGlobalTransform() * new Vector2(wx, wy);
                        var probe = shot.GetPixel(Math.Clamp((int)(at.X * ratio.X), 0, shot.GetWidth() - 1), Math.Clamp((int)(at.Y * ratio.Y), 0, shot.GetHeight() - 1));
                        require(KitLookCapture || Math.Abs(probe.R - kitColour.R) < .12f && Math.Abs(probe.G - kitColour.G) < .12f && Math.Abs(probe.B - kitColour.B) < .12f, $"[{tag}] the sheet's {what} is drawn from the kit part at ({wx}, {wy}) (got {probe})");
                    }
            }
            // ARC-UI-3368: a sheet button hovered and pressed draws its overlay layer from the kit over its face, at the face's place (one + and one − button, one of each size family).
            if (kitHere && name == "sheet" && fixtures && _sheetPanel?._artView is { } overlayView)
            {
                var saved = overlayView._hovered;
                foreach (var hit in new[] { new AreaCharacterSheetArtView.Hit(AreaCharacterSheetArtView.Kind.Plus, 2), new(AreaCharacterSheetArtView.Kind.Minus, 0) })
                    foreach (var pressed in new[] { false, true })
                    {
                        var button = SteamwovenKitTable.SheetButtonName(hit.Index, hit.Kind == AreaCharacterSheetArtView.Kind.Plus);
                        var layers = SteamwovenKitTable.SheetButtonLayers(button);
                        var (want, other) = pressed ? (layers.Pressed, layers.Hover) : (layers.Hover, layers.Pressed);
                        overlayView._hovered = hit;
                        // The look alone: the state is given to the view with no input, so no step is taken and no repeat comes.
                        if (pressed) overlayView._press.Press(hit, 0); else overlayView._press.Drop();
                        AreaKitFixturesProbes.ResetForSelfTest();
                        overlayView.QueueRedraw();
                        await frames(3);
                        // Rows share the button's parts, so the face is laid once for each row; the overlay is laid once, over the hovered row's face.
                        var faces = AreaKitFixturesProbes.PlacesForSelfTest(layers.Plate);
                        var overs = AreaKitFixturesProbes.PlacesForSelfTest(want);
                        require(overs.Count == 1 && faces.Contains(overs.First()), $"[{tag}] the {(pressed ? "pressed" : "hovered")} sheet button {button} draws its overlay {want} over its face {layers.Plate} ({faces.Count} faces, overlay at {string.Join(";", overs)})");
                        require(AreaKitFixturesProbes.PlaceForSelfTest(other) is null, $"[{tag}] the {(pressed ? "pressed" : "hovered")} sheet button {button} does not draw {other}");
                    }
                overlayView._hovered = saved;
                overlayView._press.Drop();
                AreaKitFixturesProbes.ResetForSelfTest();
                overlayView.QueueRedraw();
                await frames(2);
            }
            await CaptureHudAsync("steamwoven-" + tag + "-" + name + (!lensRing ? "-kit-lensless" : kit ? (fixtures ? (sheetComplete ? "-kit" : "-kit-incomplete") : "-kit-standin") : "-own"), frames);
            if (kitHere && name == "sheet" && fixtures) await CaptureSheetButtonStatesAsync(tag, frames); // ARC-UI-7121
            close();
            await frames(4);
            require(!isOpen() && AreaGameBarPanel.KitBackgroundWindow is null, $"[{tag}] the {name} window's kit background goes with it");
            require(AreaKitSheetsProbes.ShownForSelfTest().Count == 0, $"[{tag}] the {name} window closed leaves no kit sheet published");
            require(!AreaLensPlace.Unified, $"[{tag}] the {name} window closed leaves the lenses at the windows' own places");
        }
    }

    // ARC-UI-4632, ARC-UI-4701 (AC2): the divider's line and its dark column lie at the original's places: the line on units 356 to 358, the column on 358 to 359, both the window's full height.
    // ARC-UI-4716: after a redraw of the barter window the two name studs are the kit's at the original's places and, on the merchant's plain art, the picture's frame too (the follower's art 825 takes none).
    private static void RequireBarterHolderPlaces(string tag, string window, bool follower, Action<bool, string> require)
    {
        var frame = AreaKitFixturesProbes.PlaceForSelfTest("fixture.holder_frame_loot");
        var dots = AreaKitFixturesProbes.PlacesForSelfTest("fixture.holder_dot_loot");
        // A place within a unit of the original's: the rest is the pixel snap correction of the resolution (AreaKitStandIns.BarterSnap).
        static bool At(Rect2? place, float x, float y, float side) => place is { } at && Math.Abs(at.Position.X - x) < 1 && Math.Abs(at.Position.Y - y) < 1 && at.Size == new Vector2(side, side);
        require(AreaKitStandIns.NameDotX.All(x => dots.Any(dot => At(dot, x, AreaKitStandIns.NameDotY, 20))) && (follower ? frame is null : At(frame, 181, 31, 68)),
            $"[{tag}] the {window}'s two name studs and picture frame are at the original's places (studs {string.Join(" ", dots)}, frame {frame})");
        // ARC-UI-4716: the follower's window draws its plate and one ring a socket, the plain window neither.
        var plate = AreaKitFixturesProbes.PlaceForSelfTest(SteamwovenKitTable.FollowerPlate);
        var rings = AreaKitFixturesProbes.PlacesForSelfTest(SteamwovenKitTable.CycleRing);
        var side = SteamwovenKitTable.CycleRingUnits;
        var sockets = AreaKitStandIns.CycleRingCorners().Select(corner => new Rect2(corner.X, corner.Y, side, side)).ToList();
        require(follower ? plate == new Rect2(SteamwovenKitTable.FollowerPlateX, SteamwovenKitTable.FollowerPlateY, 140, 80) && sockets.Count == 2 && sockets.All(rings.Contains) : plate is null && rings.Count == 0,
            $"[{tag}] the {window}'s plate and socket rings ({(follower ? "drawn" : "not drawn")}: plate {plate}, rings {string.Join(" ", rings)})");
    }

    private static void RequireDividerPlaces(string tag, string window, Action<bool, string> require)
    {
        var line = AreaKitFixturesProbes.PlaceForSelfTest("fixture.panel_divider");
        var shade = AreaKitFixturesProbes.PlaceForSelfTest("fixture.panel_divider_shade");
        require(line == new Rect2(356, 0, 2, 400) && shade == new Rect2(358, 0, 1, 400), $"[{tag}] the {window}'s divider line and dark column are at the original's places (line {line}, column {shade})");
    }

    /// <summary>
    /// ARC-UI-4230 (AC1, AC2; TRD "Schematic record constructor"): the schematic window lays a record from layers, read back by pixel over the synthetic set: layer 1 the paper (0.8, 0.7, 0.5), layer 2 the record's ink multiplied over it (art 514's part:
    /// its left half 0.5, its right half white), layer 3 the ruling subtracted over both (the lines take 0.2 away), then the window's own draw. Expected: the paper alone outside the record, paper x 0.5 on the left half, paper on the right half (white
    /// multiplies nothing), a line outside the record paper - 0.2, over the left half paper x 0.5 - 0.2 (the ruling lies over the ink: with the ruling under it the line would be (paper - 0.2) x 0.5 = paper x 0.5 - 0.1) and over the right half paper - 0.2;
    /// the layers' modes are mix, multiply and subtract, in that order of the window's children. A record the set has no part for (art 515) is drawn from its original art (no ink layer, the paper and the ruling stand). The captures
    /// (ARC_AREA_BAR_CAPTURE) are the look pictures: ARC_STEAMWOVEN_SCHEM_RECORDS=514,521 lays those records over the real look set (the colour reads are then skipped) once with the kit and once with the HD option off (the original's own look).
    /// </summary>
    private async Task CheckKitSchematicLayersAsync(string tag, Func<int, Task> frames, Action<bool, string> require)
    {
        if (SchematicsOpen) CloseSchematicsByPlayer();
        await frames(3);
        OpenSchematics(); await frames(6);
        require(SchematicsOpen && _schematicsPanel?.View is not null, $"[{tag}] the schematic window opens for the layer check");
        if (!SchematicsOpen || _schematicsPanel?.View is not { } baseView) return;
        var window = _schematicsPanel._artView;
        const int Layered = 514;
        var Plain = KitLookCapture ? 520 : 515; // a record the set holds no picture of: 515 in the synthetic set (only 514's part), 520 (not built) in a look set
        Image Shot() => GetViewport().GetTexture().GetImage();
        Color Probe(Image shot, float wx, float wy)
        {
            var at = window.GetGlobalTransform() * new Vector2(wx, wy);
            var ratio = new Vector2(shot.GetWidth(), shot.GetHeight()) / GetViewport().GetVisibleRect().Size;
            return shot.GetPixel(Math.Clamp((int)(at.X * ratio.X), 0, shot.GetWidth() - 1), Math.Clamp((int)(at.Y * ratio.Y), 0, shot.GetHeight() - 1));
        }
        // ARC-UI-4575: a ruling line is 1 unit wide, 1 to 2 screen pixels at the steps 1920x1080 and 1024x768 use, so the pixel at its centre may be a blend with the paper: the line's own colour is the darkest pixel within two pixels across it.
        Color ProbeLine(Image shot, float wx, float wy, bool across)
        {
            var at = window.GetGlobalTransform() * new Vector2(wx, wy);
            var ratio = new Vector2(shot.GetWidth(), shot.GetHeight()) / GetViewport().GetVisibleRect().Size;
            int cx = (int)(at.X * ratio.X), cy = (int)(at.Y * ratio.Y);
            var darkest = shot.GetPixel(Math.Clamp(cx, 0, shot.GetWidth() - 1), Math.Clamp(cy, 0, shot.GetHeight() - 1));
            for (var d = -2; d <= 2; d++)
            {
                var pixel = shot.GetPixel(Math.Clamp(cx + (across ? d : 0), 0, shot.GetWidth() - 1), Math.Clamp(cy + (across ? 0 : d), 0, shot.GetHeight() - 1));
                if (pixel.R + pixel.G + pixel.B < darkest.R + darkest.G + darkest.B) darkest = pixel;
            }
            return darkest;
        }
        bool Is(Color probe, Color expected) => Math.Abs(probe.R - expected.R) < .06f && Math.Abs(probe.G - expected.G) < .06f && Math.Abs(probe.B - expected.B) < .06f;
        Color Times(Color paper, float by) => new(paper.R * by, paper.G * by, paper.B * by);
        Color Minus(Color paper, float drop) => new(Math.Max(0, paper.R - drop), Math.Max(0, paper.G - drop), Math.Max(0, paper.B - drop));
        var layers = SteamwovenKitTable.SchematicRecords[Layered];

        window.Render(baseView with { RecordArt = Layered });
        await frames(4);
        var (paper, ink, ruling) = window.SheetLayersForSelfTest();
        // The structure reads are the synthetic set's; a look set (a real baked kit, which may hold no picture of art 514 at all) is only captured.
        if (!KitLookCapture)
        {
            require(paper.Select(piece => piece.Part).SequenceEqual([SteamwovenKitTable.SchematicPaper]) && ink.Select(piece => piece.Part).SequenceEqual([layers]) && ruling.Select(piece => piece.Part).SequenceEqual([SteamwovenKitTable.SchematicGrid]),
                $"[{tag}] a record with a constructor layer lays the paper, its ink and the ruling (got {string.Join(",", paper.Select(piece => piece.Part))} | {string.Join(",", ink.Select(piece => piece.Part))} | {string.Join(",", ruling.Select(piece => piece.Part))})");
            require(window.SheetBlendModesForSelfTest() == (CanvasItemMaterial.BlendModeEnum.Mix, CanvasItemMaterial.BlendModeEnum.Mul, CanvasItemMaterial.BlendModeEnum.Sub), $"[{tag}] the paper mixes, the ink multiplies and the ruling subtracts (got {window.SheetBlendModesForSelfTest()})");
            var order = new[] { "SheetPaper", "RecordInk", "SheetRuling" }.Select(name => window.GetNode(name).GetIndex()).ToArray();
            require(order[0] < order[1] && order[1] < order[2] && ((AreaKitBlendLayer)window.GetNode("SheetPaper")).ShowBehindParent, $"[{tag}] the layers are children drawn behind the window's own draw, paper under ink under ruling (indices {string.Join(",", order)})");
            require(ink[0].Rect == new Rect2(240, 146, 295, 225) && paper[0].Rect == new Rect2(193, 6, 533, 381) && ruling[0].Rect == paper[0].Rect, $"[{tag}] the ink lies at the record's place (240, 146, 295 x 225) and the paper and ruling at the sheet's (193, 6, 533 x 381)");
        }
        if (!KitLookCapture)
        {
            using var shot = Shot();
            var p = KitPaper;
            foreach (var (what, wx, wy, expected, line) in new (string, float, float, Color, int)[]
            {
                ("paper outside the record", 205, 100, p, 0), ("the record's left half over the paper (multiply)", 307, 198, Times(p, .5f), 0), ("the record's right half (white multiplies nothing)", 465, 198, p, 0),
                ("a ruling line over the bare paper (subtract)", 227.5f, 100, Minus(p, .2f), 1), ("a ruling line over the record's left half (the ruling lies over the ink)", 291.5f, 198, Minus(Times(p, .5f), .2f), 1),
                ("a cross line over the record's left half", 307, 182.5f, Minus(Times(p, .5f), .2f), 2), ("a ruling line over the record's right half", 451.5f, 198, Minus(p, .2f), 1),
            })
            {
                var probe = line == 0 ? Probe(shot, wx, wy) : ProbeLine(shot, wx, wy, line == 1);
                require(Is(probe, expected), $"[{tag}] the sheet's {what} reads {expected} (got {probe} at {wx}, {wy})");
            }
        }
        await CaptureHudAsync($"steamwoven-{tag}-schematic-layers", frames);

        // AC2: a record with no part in the set is drawn from its original art; the paper and the ruling stand, no ink layer.
        window.Render(baseView with { RecordArt = Plain });
        await frames(4);
        (paper, ink, ruling) = window.SheetLayersForSelfTest();
        require(!SteamwovenKitTable.SchematicRecords.TryGetValue(Plain, out var plainPart) || ink.Count == 0, $"[{tag}] a record the set holds no picture of ({plainPart}) is drawn from its original art, no ink layer (got {ink.Count})");
        require(paper.Count == 1 && ruling.Count == 1, $"[{tag}] the paper and the ruling stand under a record drawn from its art");
        if (!KitLookCapture)
        {
            using var shot = Shot();
            var probe = Probe(shot, 307, 198);
            require(!Is(probe, Times(KitPaper, .5f)), $"[{tag}] a record without a constructor layer is not darkened by anyone's ink (got {probe})");
        }
        await CaptureHudAsync($"steamwoven-{tag}-schematic-plain", frames);

        // The owner's look pictures: ARC_STEAMWOVEN_SCHEM_RECORDS=514,521: each record with the kit, then with the HD option off (the original's own look).
        if (System.Environment.GetEnvironmentVariable("ARC_STEAMWOVEN_SCHEM_RECORDS") is { Length: > 0 } list && _schematicData?.Data is { } data)
        {
            // The diagnostic text of the automated run is hidden for the look pictures (the original's own look draws the window over it, so it would show through the picture).
            var hudWas = _hud?.Visible ?? false;
            if (_hud is not null) _hud.Visible = false;
            foreach (var art in list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(int.Parse))
            {
                var record = data.Catalog.Records.FirstOrDefault(candidate => candidate.Art == art);
                string Text(int? number) => number is { } index && Arcanum.Data.Messages.MesText.Decode(System.Text.Encoding.Latin1.GetBytes(data.Catalog.Text(index) ?? ""), AreaHoverIndex.TextProfile) is { Status: Arcanum.Data.Messages.MesDecodeStatus.Decoded, Text: { } text } ? text : "";
                var view = baseView with { RecordArt = art, Name = record is null ? baseView.Name : Text(record.NameText), Description = record is null ? baseView.Description : Text(record.DescriptionText), Page = 0, Pages = 1 };
                window.Render(view);
                await frames(4);
                await CaptureHudAsync($"steamwoven-{tag}-schematic-record-{art}", frames);
                // The source overlay (Ctrl+U) on the same picture: every element outlined by its source, kit parts green with their ids.
                void Chord(bool pressed) => InputWorld(new InputEventKey { Keycode = Key.U, PhysicalKeycode = Key.U, CtrlPressed = true, Pressed = pressed });
                Chord(true); Chord(false);
                for (long until = 0; !AreaSourceProbe.On && SmokeWaiting(ref until);) await frames(1);
                await frames(24);
                await CaptureHudAsync($"steamwoven-{tag}-schematic-record-{art}-sources", frames);
                Chord(true); Chord(false);
                await frames(4);
                var saved = _gameSettings;
                _gameSettings = _gameSettings with { HdInterface = false };
                SyncInterfaceHd();
                window.Render(view);
                await frames(6);
                await CaptureHudAsync($"steamwoven-{tag}-schematic-record-{art}-original", frames);
                _gameSettings = saved;
                SyncInterfaceHd();
                await frames(4);
            }
            if (_hud is not null) _hud.Visible = hudWas;
        }
        CloseSchematicsByPlayer();
        await frames(4);
        GD.Print($"ARC-UI-4230 kit-schematic-layers {tag} checked");
    }

    /// <summary>
    /// ARC-UI-3347: the ringed buttons of the views no pass of this smoke opens (the strip's note entry and quantity pane, the dialog box), each made alone over the window: its buttons draw the kit's faces (read back by pixel on the quantity
    /// pane's All button, idle, hovered and pressed), a set without their plates keeps each art's own frame, and with the HD option off nothing is the kit's.
    /// </summary>
    private async Task CheckKitRingViewsAsync(string tag, string root, string ringlessRoot, Func<int, Task> frames, Action<bool, string> require)
    {
        using var flat = Image.CreateEmpty(23, 23, false, Image.Format.Rgba8);
        flat.Fill(Colors.White);
        Texture2D[] own = [ImageTexture.CreateFromImage(flat), ImageTexture.CreateFromImage(flat), ImageTexture.CreateFromImage(flat)];
        var layer = new CanvasLayer { Name = "KitRingViews", Layer = 60 };
        AddChild(layer);
        var pane = new AreaQuantityPaneView();
        var note = new AreaMapNoteEntryView { Position = new Vector2(0, 220) };
        layer.AddChild(pane); layer.AddChild(note);
        AreaDialogBoxView? dialog = null;
        if (DialogBoxArt() is { } dialogArt)
        {
            dialog = new AreaDialogBoxView();
            layer.AddChild(dialog);
            dialog.SetArt(dialogArt);
        }
        var savedHd = _gameSettings.HdInterface;
        void Draw()
        {
            pane.Bind(new(null, [.. QuantityPaneRules.Buttons.Select(_ => (Texture2D[]?)own)], null));
            note.Bind(new(null, [.. MapNoteEntry.Buttons.Select(_ => (Texture2D[]?)null)], [.. MapNoteEntry.Markers.Select(_ => (Texture2D[]?)[own[0], own[1]])], null!));
            note.SetState("", 0);
            dialog?.QueueRedraw();
        }
        async Task AllMiddleIs(Color expected, string state)
        {
            await frames(3);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            var all = QuantityPaneRules.Buttons.Single(button => button.Art == 299);
            var at = pane.GetGlobalTransformWithCanvas() * new Vector2(all.X + 11.5f, all.Y - AreaGameBarLayout.BottomTop + 11.5f);
            var ratio = new Vector2(image.GetWidth(), image.GetHeight()) / GetViewport().GetVisibleRect().Size;
            var colour = image.GetPixel(Math.Clamp((int)(at.X * ratio.X), 0, image.GetWidth() - 1), Math.Clamp((int)(at.Y * ratio.Y), 0, image.GetHeight() - 1));
            require(KitLookCapture || Near(colour, expected), $"[{tag}] the All button's middle is the kit's {state} face (got {colour})");
        }
        try
        {
            Draw();
            dialog?.Show("?", AreaDialogBoxKind.YesNo, (420, 20));
            int[] markers = [.. MapNoteEntry.Markers.Select(marker => marker.Art)];
            await frames(3);
            require(pane.RingsShownForSelfTest().SequenceEqual([299]), $"[{tag}] the quantity pane's All button is the kit's (from the kit {string.Join(",", pane.RingsShownForSelfTest())})");
            require(note.RingsShownForSelfTest().SequenceEqual(markers), $"[{tag}] the note entry's markers are the kit's (from the kit {string.Join(",", note.RingsShownForSelfTest())})");
            require(dialog is null || dialog.RingsShownForSelfTest().Order().SequenceEqual([AreaDialogBoxLayout.AcceptArt, AreaDialogBoxLayout.CancelArt]),
                $"[{tag}] the dialog box's accept and cancel buttons are the kit's (from the kit {string.Join(",", dialog?.RingsShownForSelfTest() ?? [])})");
            RequireRoundPartShadows(tag, "quantity pane, note entry and dialog box", layer, require, [.. dialog is null ? Array.Empty<int>() : [AreaDialogBoxLayout.AcceptArt, AreaDialogBoxLayout.CancelArt]]);
            await AllMiddleIs(KitRing, "idle");
            // AC1: every state. The pointer over the button, then held down on it, then gone.
            var allRect = pane.GetNode<TextureRect>("QuantityAll");
            allRect.EmitSignal(Control.SignalName.MouseEntered);
            await AllMiddleIs(KitRingHover, "hover");
            allRect.EmitSignal(Control.SignalName.GuiInput, new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = allRect.Size / 2 });
            await AllMiddleIs(KitRingPressed, "pressed");
            allRect.EmitSignal(Control.SignalName.GuiInput, new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = -Vector2.One });
            allRect.EmitSignal(Control.SignalName.MouseExited);
            await AllMiddleIs(KitRing, "idle again");
            // AC2: a set without the ringed buttons' plates keeps each art's own frame.
            SteamwovenKitStore.UseRoot(ringlessRoot);
            pane.Bind(new(null, [.. QuantityPaneRules.Buttons.Select(_ => (Texture2D[]?)own)], null));
            note.SetState("", 0);
            dialog?.QueueRedraw();
            await frames(3);
            require(pane.RingsShownForSelfTest().Count == 0 && note.RingsShownForSelfTest().Count == 0 && (dialog?.RingsShownForSelfTest().Count ?? 0) == 0, $"[{tag}] without their plates the ringed buttons draw their own frames");
            // The kit's faces back on every view, so the HD switch below has something to take away; the switch alone redraws them.
            SteamwovenKitStore.UseRoot(root);
            Draw();
            await frames(3);
            require(pane.RingsShownForSelfTest().Count == 1 && note.RingsShownForSelfTest().Count == markers.Length && (dialog is null || dialog.RingsShownForSelfTest().Count == 2), $"[{tag}] with their plates back the ringed buttons are the kit's again");
            _gameSettings = _gameSettings with { HdInterface = false };
            SyncInterfaceHd();
            await frames(3);
            require(pane.RingsShownForSelfTest().Count == 0 && note.RingsShownForSelfTest().Count == 0 && (dialog?.RingsShownForSelfTest().Count ?? 0) == 0, $"[{tag}] with the HD option off no ringed button is the kit's");
            GD.Print($"ARC-UI-3347 kit-ring-views {tag} checked pane note dialog={(dialog is null ? "no art" : "yes")}");
        }
        finally
        {
            SteamwovenKitStore.UseRoot(root);
            _gameSettings = _gameSettings with { HdInterface = savedHd };
            SyncInterfaceHd();
            layer.QueueFree();
        }
        await frames(3);
    }

    /// <summary>ARC-UI-5240: the hot key bar's lamp: unlit, lit while Shift is held under the Steamwoven rules, unlit with Shift held under the Original ones; from the kit on the housing's socket, or (<paramref name="kitFaces"/> false) the art's own frames at the original's place.</summary>
    private async Task CheckKitLampAsync(string tag, Func<int, Task> frames, Action<bool, string> require, bool kitFaces)
    {
        if (AnyWindowOpen) { CloseOtherInterfaceWindows(); await frames(2); }
        var session = _areaSession ?? throw new InvalidOperationException("ARC-UI-5240 lamp: no session");
        var view = _hotkeyBarView ?? throw new InvalidOperationException("ARC-UI-5240 lamp: no hot key bar");
        var rules = session.Rules.Mode;
        static void Shift(bool down)
        {
            Godot.Input.ParseInputEvent(new InputEventKey { Device = AutomatedPointerGate.TestDevice, Keycode = Key.Shift, PhysicalKeycode = Key.Shift, Pressed = down, ShiftPressed = down });
            Godot.Input.FlushBufferedEvents();
        }
        async Task State(string name, bool shift, RuleMode mode, int art)
        {
            session.SelectRules(mode);
            Shift(shift);
            await frames(4);
            require(view.LampArtForSelfTest() == art, $"[{tag}] the lamp ({name}) shows art {art} (got {view.LampArtForSelfTest()})");
            require(view.LampFromKitForSelfTest() == kitFaces, $"[{tag}] the lamp ({name}) is {(kitFaces ? "the kit's lens" : "the art's own frame")}");
            var centre = view.LampCentreForSelfTest();
            // The drawn centre against the housing's socket (the kit), or the middle of art 182's rectangle at (616, 14) of the strip: within 0.05 unit.
            var unit = view.GetGlobalTransformWithCanvas().Scale.X;
            var wanted = kitFaces ? _gameBarPanel!.KitLampSocket : view.GetGlobalTransformWithCanvas() * new Vector2(623, 21);
            require(wanted is { } at && centre.DistanceTo(at) <= 0.05f * unit, $"[{tag}] the lamp ({name}) stands on {(kitFaces ? "the housing's socket" : "the original's place")} (centre {centre}, wanted {wanted})");
            GD.Print(FormattableString.Invariant($"ARC-UI-5240 lamp-centre {tag} {name} kit={kitFaces} px={centre.X:0.###},{centre.Y:0.###} scale={view.GetGlobalTransformWithCanvas().Scale.X:0.####}"));
            using var shot = GetViewport().GetTexture().GetImage();
            var ratio = new Vector2(shot.GetWidth(), shot.GetHeight()) / GetViewport().GetVisibleRect().Size;
            var pixel = shot.GetPixel((int)(centre.X * ratio.X), (int)(centre.Y * ratio.Y));
            if (!KitLookCapture) require(Near(pixel, art == HotkeyBarRules.LitLightArt ? KitRingPressed : KitRing) == kitFaces, $"[{tag}] the lamp ({name}) is {(kitFaces ? "" : "not ")}the kit part's colour (got {pixel})");
            await CaptureHudAsync("steamwoven-" + tag + "-lamp-" + name + (kitFaces ? "-kit" : "-own"), frames);
        }
        try
        {
            await State("off", false, RuleMode.Steamwoven, HotkeyBarRules.LightArt);
            await State("lit", true, RuleMode.Steamwoven, HotkeyBarRules.LitLightArt);
            await State("original-rules", true, RuleMode.Original, HotkeyBarRules.LightArt);
            await State("released", false, RuleMode.Steamwoven, HotkeyBarRules.LightArt);
        }
        finally { Shift(false); session.SelectRules(rules); }
    }

    /// <summary>
    /// ARC-UI-5230: the Fate window's toggles and the combat panel's End Turn button draw the kit's face of their state (idle, pressed; hover is the idle face for the two-frame Fate art) in the art's place while the set holds the faces
    /// (<paramref name="kitFaces"/>), and the art's own frame otherwise. The window opens as the F key opens it and the buttons are set through the view's own state (no point is spent); the End Turn button is pressed through its input handler
    /// and released off the button (no turn ends). The captures (<c>-flat-*</c>) are the look pictures of the task; with ARC_STEAMWOVEN_KIT_LOOK the colour reads are skipped.
    /// </summary>
    private async Task CheckKitFlatFacesAsync(string tag, Func<int, Task> frames, Action<bool, string> require, bool kitFaces)
    {
        var variant = kitFaces ? "-kit" : "-own";
        Color Pixel(Vector2 at)
        {
            using var shot = GetViewport().GetTexture().GetImage();
            var ratio = new Vector2(shot.GetWidth(), shot.GetHeight()) / GetViewport().GetVisibleRect().Size;
            return shot.GetPixel(Math.Clamp((int)(at.X * ratio.X), 0, shot.GetWidth() - 1), Math.Clamp((int)(at.Y * ratio.Y), 0, shot.GetHeight() - 1));
        }
        void Colour(string what, Vector2 at, Color colour)
        {
            if (KitLookCapture) return;
            require(Near(Pixel(at), colour) == kitFaces, $"[{tag}] {what} is {(kitFaces ? "" : "not ")}the kit part's colour (got {Pixel(at)})");
        }
        if (AnyWindowOpen) { CloseOtherInterfaceWindows(); await frames(2); }
        // ARC-UI-3189: the maintain bar draws the kit's slot under every slot without a spell and the kit's plug over every closed one, else the arts' own frames.
        if (_maintainBarView is { } maintain)
        {
            maintain.ShowKitFaces(); // the smoke swaps the set under the view; in the game the set changes with the HD option or the window's size, which the view hears
            var shown = maintain.KitFacesForSelfTest();
            var plugged = Enumerable.Range(0, Arcanum.Simulation.Magic.MaintainBarRules.Slots).Where(maintain.PluggedForSelfTest).Select(AreaMaintainBarLayout.PluggedArt).ToArray();
            require(kitFaces ? plugged.All(art => shown.Any(face => face.Art == art)) && shown.Any(face => face.Art < AreaMaintainBarLayout.FirstPluggedArt)
                && shown.All(face => ReferenceEquals(face.Texture, AreaKitFlatFaces.Face(face.Art, 0, GetViewport().GetVisibleRect().Size))) : shown.Length == 0,
                $"[{tag}] the maintain bar draws {(kitFaces ? "the kit's slots and plugs" : "the arts' own frames")} (kit faces {string.Join(",", shown.Select(face => face.Art))}, plugs {string.Join(",", plugged)})");
        }
        ToggleFate("kit flat faces");
        await frames(6);
        require(FateOpen && FateViewForSelfTest is { ArtSet: true }, $"[{tag}] the Fate window opened for the flat faces");
        var fate = FateViewForSelfTest!;
        // Kind 0 at rest, kind 1 down (armed by a press as the player's: a point is spent and the host keeps the button down), kind 2 under the pointer: frames 0, 1 and (two-frame art) 0.
        var session = _areaSession ?? throw new InvalidOperationException("ARC-UI-5230 flat faces: no session");
        require(session.GrantHeroFatePoint(session.Version).Disposition == GameSessionDisposition.Changed, $"[{tag}] a fate point was granted for the armed toggle");
        Vector2 Toggle(int kind) { var (x, y) = AreaFateLayout.ButtonAt(kind); return new(x + 9, y + 6); }
        fate._GuiInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = Toggle(1) });
        fate._GuiInput(new InputEventMouseMotion { Position = Toggle(2) });
        await frames(4);
        require(fate.DownForSelfTest(1) && fate.HoveredForSelfTest() == 2, $"[{tag}] the press armed the second toggle and the pointer is over the third (down {fate.DownForSelfTest(1)}, hovered {fate.HoveredForSelfTest()})");
        var kinds = fate.KitFacesForSelfTest();
        require(kitFaces ? kinds.Count == AreaFateLayout.Kinds && kinds.All(face => face.Art == AreaFateLayout.ButtonArt) : kinds.Count == 0, $"[{tag}] the Fate window draws {(kitFaces ? "the kit's face for each of its twelve toggles" : "the art's own frames")} (got {kinds.Count})");
        require(fate.FrameForSelfTest(1) == 1 && fate.FrameForSelfTest(0) == 0 && fate.FrameForSelfTest(2) == 0, $"[{tag}] the toggles are on frames 0, 1 and 0 (idle, armed, hovered two-frame art)");
        if (kitFaces) require(kinds.Select(face => face.Texture).Distinct().Count() == 2, $"[{tag}] the Fate toggles show two faces, the idle one and the pressed one");
        // The art rectangles' middles in window pixels (the task's centring read: the placement of the faces against the original's rectangle) and the window's scale.
        GD.Print(FormattableString.Invariant($"ARC-UI-5230 flat-centre fate {tag} scale={fate.GetGlobalTransformWithCanvas().Scale.X:0.####} k0={fate.ButtonCentreForSelfTest(0).X:0.###},{fate.ButtonCentreForSelfTest(0).Y:0.###} k1={fate.ButtonCentreForSelfTest(1).X:0.###},{fate.ButtonCentreForSelfTest(1).Y:0.###} k2={fate.ButtonCentreForSelfTest(2).X:0.###},{fate.ButtonCentreForSelfTest(2).Y:0.###} kit={kitFaces}"));
        Colour("the Fate toggle at rest", fate.ButtonCentreForSelfTest(0), KitFace);
        Colour("the armed Fate toggle", fate.ButtonCentreForSelfTest(1), KitFacePressed);
        Colour("the hovered Fate toggle (the idle face)", fate.ButtonCentreForSelfTest(2), KitFace);
        await CaptureHudAsync("steamwoven-" + tag + "-flat-fate" + variant, frames);
        // An event uses the armed kind (no point back): the hero ends with the points it had, as the fate smoke after this one expects.
        require(session.UseHeroFate(session.Version, (FateKind)1).Disposition == GameSessionDisposition.Changed, $"[{tag}] the armed fate was used");
        await frames(3);
        fate._buttons.Reset(); fate.QueueRedraw();
        ToggleFate("kit flat faces");
        await frames(4);
        // The End Turn button of the combat lamp panel: a lamp panel of its own over the bars (a round is not needed to draw it), with the bars' art.
        var hud = new AreaCombatHud();
        AddChild(hud);
        try
        {
            await frames(2);
            hud.SetArt(number => _gameBarPanel?.ArtFrames(number));
            hud.Show(new AreaCombatHudView(ActionPointRules.Lamps(5, 0), true, 1, null, 0), _gameBarPanel);
            await frames(8);
            require(hud.EndTurnShownForSelfTest(), $"[{tag}] the combat panel shows its End Turn button for the flat faces");
            if (!hud.EndTurnShownForSelfTest()) return;
            var middle = hud.EndTurnCentreForSelfTest();
            GD.Print(FormattableString.Invariant($"ARC-UI-5230 flat-centre endturn {tag} scale={hud._panel.GetGlobalTransformWithCanvas().Scale.X:0.####} centre={middle.X:0.###},{middle.Y:0.###} kit={kitFaces}"));
            require(kitFaces ? hud.KitFacesForSelfTest().Count == 1 && hud.KitFacesForSelfTest()[0].Art == AreaCombatLampLayout.EndTurnArt : hud.KitFacesForSelfTest().Count == 0, $"[{tag}] the End Turn button draws {(kitFaces ? "the kit's face" : "the art's own frame")}");
            Colour("the End Turn button at rest", middle, KitFace);
            await CaptureHudAsync("steamwoven-" + tag + "-flat-endturn-idle" + variant, frames);
            // Pressed and held (the probe's click releases at once).
            hud.EndTurnInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = hud._endTurn.Size / 2 });
            await frames(4);
            require(hud._endTurnHeld && hud.EndTurnFrameForSelfTest() == 1, $"[{tag}] the press holds the End Turn button on its pressed frame (got {hud.EndTurnFrameForSelfTest()})");
            Colour("the pressed End Turn button", middle, KitFacePressed);
            await CaptureHudAsync("steamwoven-" + tag + "-flat-endturn-pressed" + variant, frames);
            hud.EndTurnInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = new Vector2(-50, -50) });
            await frames(3);
            require(!hud._endTurnHeld && (!kitFaces || hud.KitFacesForSelfTest().Count == 1), $"[{tag}] a release off the End Turn button lets it go");
            Colour("the End Turn button after the release", middle, KitFace);
        }
        finally { hud.Show(null, null); hud.QueueFree(); }
        await frames(4);
    }

    /// <summary>
    /// ARC-UI-5216 (#3310): the logbook's page arrows (272, 273; over the kit's logbook background) and the reading window's book arrows (495, 496; over the pack's frame, the kit's reading background is not built) draw the kit's face of their state
    /// (idle, hover, pressed) in the art's place while the set holds the faces (<paramref name="kitFaces"/>), and the art's own frame otherwise. Each window is turned to a middle spread so that both arrows show; the pointer is moved and pressed over each
    /// arrow through the view's own input and released beside it (no page is turned). The captures (<c>-arrows-*</c>) are the look pictures of the task; with ARC_STEAMWOVEN_KIT_LOOK the colour reads are skipped.
    /// </summary>
    private async Task CheckKitPageArrowsAsync(string tag, Func<int, Task> frames, Action<bool, string> require, bool kitFaces)
    {
        var variant = kitFaces ? "-kit" : "-own";
        static InputEventMouseMotion Motion(Vector2 at) => new() { Position = at, GlobalPosition = at };
        static InputEventMouseButton Click(Vector2 at, bool pressed) => new() { ButtonIndex = MouseButton.Left, Pressed = pressed, Position = at, GlobalPosition = at, ButtonMask = pressed ? MouseButtonMask.Left : 0 };
        var beside = new Vector2(400, 380);
        Color Pixel(Vector2 at)
        {
            using var shot = GetViewport().GetTexture().GetImage();
            var ratio = new Vector2(shot.GetWidth(), shot.GetHeight()) / GetViewport().GetVisibleRect().Size;
            return shot.GetPixel(Math.Clamp((int)(at.X * ratio.X), 0, shot.GetWidth() - 1), Math.Clamp((int)(at.Y * ratio.Y), 0, shot.GetHeight() - 1));
        }
        // One arrow in one state: the face the layer holds for it (or none, with the art's own frame) and the pixel in its middle.
        void Check(string what, Control view, IReadOnlyList<AreaKitFaceLayer.Item> shown, int art, (int X, int Y) corner, Func<int, int, Texture2D?> expected, int frame, Color colour)
        {
            var item = shown.Where(face => face.Art == art).ToList();
            require(kitFaces ? item.Count == 1 && ReferenceEquals(item[0].Texture, expected(art, frame)) : item.Count == 0, $"[{tag}] {what} {(kitFaces ? "draws the kit's face of frame " + frame : "draws the art's own frame")} (faces {item.Count})");
            var middle = view.GetGlobalTransform() * new Vector2(corner.X + 9, corner.Y + 11);
            GD.Print(FormattableString.Invariant($"ARC-UI-5216 arrows-centre {tag} {what} scale={view.GetGlobalTransformWithCanvas().Scale.X:0.####} corner={(view.GetGlobalTransform() * new Vector2(corner.X, corner.Y)).X:0.###},{(view.GetGlobalTransform() * new Vector2(corner.X, corner.Y)).Y:0.###} rect={(kitFaces && item.Count == 1 ? item[0].Rect.Position.X.ToString("0.###") + "," + item[0].Rect.Position.Y.ToString("0.###") + "," + item[0].Rect.Size.X.ToString("0.###") + "," + item[0].Rect.Size.Y.ToString("0.###") : "own")} kit={kitFaces}"));
            if (KitLookCapture) return;
            require(Near(Pixel(middle), colour) == kitFaces, $"[{tag}] {what} is {(kitFaces ? "" : "not ")}the kit part's colour (got {Pixel(middle)})");
        }
        async Task States(string window, Control view, Func<IReadOnlyList<AreaKitFaceLayer.Item>> shown, (string Name, int Art, (int X, int Y) Corner)[] arrows, Func<int, int, Texture2D?> expected)
        {
            // The original draws the arrows before the page's text, so the text layer stays above the face layer.
            require(view.ChildList().OfType<AreaKitFaceLayer>().Single().GetIndex() < view.ChildList().OfType<AreaTextOverlay>().Single().GetIndex(), $"[{tag}] the {window} text is drawn above the kit faces");
            foreach (var (name, art, corner) in arrows)
            {
                var at = new Vector2(corner.X + 9, corner.Y + 11);
                view._GuiInput(Motion(beside)); await frames(3);
                Check($"the {window} {name} arrow at rest", view, shown(), art, corner, expected, 0, KitFace);
                await CaptureHudAsync($"steamwoven-{tag}-arrows-{window}-{name}-idle{variant}", frames);
                view._GuiInput(Motion(at)); await frames(3);
                Check($"the {window} {name} arrow hovered", view, shown(), art, corner, expected, 2, KitFaceHover);
                await CaptureHudAsync($"steamwoven-{tag}-arrows-{window}-{name}-hover{variant}", frames);
                view._GuiInput(Click(at, true)); await frames(3);
                Check($"the {window} {name} arrow pressed", view, shown(), art, corner, expected, 1, KitFacePressed);
                await CaptureHudAsync($"steamwoven-{tag}-arrows-{window}-{name}-pressed{variant}", frames);
                view._GuiInput(Motion(beside)); view._GuiInput(Click(beside, false)); await frames(3);
            }
        }

        // The logbook: seventy rumors fill several spreads; the second spread has both arrows.
        if (AnyWindowOpen) { CloseOtherInterfaceWindows(); await frames(2); }
        var session = _areaSession ?? throw new InvalidOperationException("ARC-UI-5216 page arrows: no session");
        for (var rumor = 1100; rumor < 1170; rumor++) session.LearnRumor(session.Version, rumor);
        _logbookTab = AreaLogbookTab.Rumors;
        OpenLogbook(); await frames(6);
        require(LogbookOpen && _logbookPanel?._artView is { ArtSet: true, Visible: true }, $"[{tag}] the logbook opened in the original's look for the page arrows");
        if (LogbookOpen && _logbookPanel?._artView is { } book)
        {
            // The book keeps its spread across a close and an open (LB3): go back to the first, then to the second, so that every variant shows the same spread.
            while (_logbookPanel.Turn(-1)) await frames(1);
            _logbookPanel.Turn(1); await frames(4);
            require(book.HasPrevious && book.HasNext, $"[{tag}] the logbook's second spread shows both arrows (previous {book.HasPrevious}, next {book.HasNext})");
            await States("logbook", book, () => book.KitFacesForSelfTest(), [("previous", AreaLogbookArtLayout.PreviousArt, AreaLogbookArtLayout.PreviousCorner), ("next", AreaLogbookArtLayout.NextArt, AreaLogbookArtLayout.NextCorner)],
                (art, frame) => AreaKitSheets.Face(art, frame));
        }
        if (LogbookOpen) CloseLogbookByPlayer();
        await frames(3);

        // The reading window: a book of the game's data turned to its second spread (both arrows), drawn over the pack's frame.
        for (long until = 0; _readingData is null && SmokeWaiting(ref until);) { AdoptReadingData(); await frames(1); }
        // The longest book of the data (the page arrows show only in a book of three pages or more): every start line is asked once.
        WrittenDocument? longest = null;
        if (_areaSession is { } readerSession && _readingData?.Data is { } readerData)
            for (var line = 0; line < 4000; line++)
                if (readerSession.QueryWrittenDocument(new((int)WrittenSubtype.Book, line), readerData.Texts) is { Readable: true, Body.Count: > 0 } candidate
                    && (longest is null || candidate.Body.Sum(message => message.Text.Length) > longest.Body.Sum(message => message.Text.Length))) longest = candidate;
        if ((longest ?? SteamwovenReading(WrittenSubtype.Book)) is not { } document) { GD.Print($"ARC-UI-5216 page arrows [{tag}]: the map's data has no readable book for the reading window"); return; }
        OpenReading(document, "page arrows", replaceWindows: true); await frames(6);
        require(ReadingOpen && _readingPanel?._artView is { ArtSet: true, Visible: true }, $"[{tag}] the reading window opened in the original's look for the book arrows");
        if (ReadingOpen && _readingPanel?._artView is { } reading)
        {
            _readingPanel!.TurnArt(1); await frames(4);
            if (!(reading.HasPrevious && reading.HasNext)) GD.Print($"ARC-UI-5216 page arrows [{tag}]: the book has {reading.Spreads} spreads, no middle spread: the next arrow only is checked");
            var arrows = new List<(string, int, (int, int))>();
            if (reading.HasPrevious) arrows.Add(("previous", AreaReadingArtLayout.PreviousArt, AreaReadingArtLayout.PreviousCorner));
            if (reading.HasNext) arrows.Add(("next", AreaReadingArtLayout.NextArt, AreaReadingArtLayout.NextCorner));
            await States("reading", reading, () => reading.KitFacesForSelfTest(), [.. arrows], (art, frame) => AreaKitFlatFaces.Face(art, frame, GetViewport().GetVisibleRect().Size));
        }
        if (ReadingOpen) CloseReadingByPlayer();
        await frames(3);
    }

    /// <summary>
    /// ARC-UI-5209: the logbook's seven note tabs draw the kit's faces in the arts' places, the shown and the pressed one its pressed face, while the set holds all seven in both states (<paramref name="kitFaces"/>), and the arts' own frames
    /// otherwise, none from the kit. Every tab is shown once and pressed once from another tab through the view's input (released beside it, so the page stays). The captures (<c>-notetabs-*</c>) are the look pictures; with
    /// ARC_STEAMWOVEN_KIT_LOOK the colour reads are skipped.
    /// </summary>
    private async Task CheckKitLogbookTabsAsync(string tag, Func<int, Task> frames, Action<bool, string> require, bool kitFaces, string variant)
    {
        var tabs = AreaLogbookArtLayout.Tabs;
        var beside = new Vector2(400, 380);
        if (AnyWindowOpen) { CloseOtherInterfaceWindows(); await frames(2); }
        var kept = _logbookTab;
        _logbookTab = AreaLogbookTab.Rumors;
        OpenLogbook(); await frames(6);
        require(LogbookOpen && _logbookPanel?._artView is { ArtSet: true, Visible: true }, $"[{tag}] the logbook opened in the original's look for the note tabs");
        if (LogbookOpen && _logbookPanel?._artView is { } book)
        {
            void Check(string what, Func<int, bool> down)
            {
                var shown = book.KitFacesForSelfTest();
                for (var i = 0; i < tabs.Count; i++)
                {
                    var (art, x, y) = tabs[i];
                    var items = shown.Where(face => face.Art == art).ToList();
                    require(kitFaces
                        ? items.Count == (down(i) && x > AreaLogbookArtLayout.PageEnd ? 2 : 1) && items.All(item => ReferenceEquals(item.Texture, AreaKitSheets.Face(art, down(i) ? 1 : 0))) && items[0].Rect == new Rect2(x, y, 46, 41)
                            && items.Skip(1).All(item => item.Rect == new Rect2(AreaLogbookArtLayout.PageEnd, y, x - AreaLogbookArtLayout.PageEnd, 41)) && !book.OwnFaceArtsForSelfTest().Contains(art)
                        : items.Count == 0 && book.OwnFaceArtsForSelfTest().Contains(art),
                        $"[{tag}] {what}: tab {art} draws {(kitFaces ? $"the kit's {(down(i) ? "pressed" : "idle")} face in the art's place" : "the art's own frame")} (faces {items.Count})");
                }
                if (KitLookCapture) return;
                using var shot = GetViewport().GetTexture().GetImage();
                var ratio = new Vector2(shot.GetWidth(), shot.GetHeight()) / GetViewport().GetVisibleRect().Size;
                for (var i = 0; i < tabs.Count; i++)
                {
                    var at = book.GetGlobalTransformWithCanvas() * new Vector2(tabs[i].X + 23, tabs[i].Y + 20);
                    var pixel = shot.GetPixel(Math.Clamp((int)(at.X * ratio.X), 0, shot.GetWidth() - 1), Math.Clamp((int)(at.Y * ratio.Y), 0, shot.GetHeight() - 1));
                    require(kitFaces ? Near(pixel, down(i) ? KitFacePressed : KitFace) : !Near(pixel, KitFacePressed) && !Near(pixel, KitFace), $"[{tag}] {what}: tab {tabs[i].Art} is {(kitFaces ? "" : "not ")}the kit part's colour (got {pixel})");
                }
            }
            for (var i = 0; i < tabs.Count; i++)
            {
                var own = i;
                var name = ((AreaLogbookTab)i).ToString().ToLowerInvariant();
                SelectLogbookTab((AreaLogbookTab)i);
                book._GuiInput(new InputEventMouseMotion { Position = beside, GlobalPosition = beside });
                await frames(4);
                Check($"the {name} page", tab => tab == own);
                await CaptureHudAsync($"steamwoven-{tag}-notetabs-{name}-{variant}", frames);
                // The next tab hovered (its idle look: the arts have no hover frame), then pressed from this page.
                var other = (i + 1) % tabs.Count;
                var at = new Vector2(tabs[other].X + 23, tabs[other].Y + 20);
                book._GuiInput(new InputEventMouseMotion { Position = at, GlobalPosition = at });
                await frames(3);
                Check($"tab {tabs[other].Art} hovered on the {name} page", tab => tab == own);
                book._GuiInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = at, GlobalPosition = at, ButtonMask = MouseButtonMask.Left });
                await frames(3);
                Check($"tab {tabs[other].Art} pressed on the {name} page", tab => tab == own || tab == other);
                book._GuiInput(new InputEventMouseMotion { Position = beside, GlobalPosition = beside });
                book._GuiInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = beside, GlobalPosition = beside });
                await frames(3);
                require(_logbookPanel._view?.Tab == (AreaLogbookTab)own, $"[{tag}] the release beside tab {tabs[other].Art} keeps the {name} page");
            }
        }
        if (LogbookOpen) CloseLogbookByPlayer();
        _logbookTab = kept;
        await frames(3);
    }

    /// <summary>
    /// ARC-UI-3341: the sheet's schematics tab and the schematic window's two page arrows draw the kit's face of their state (idle, hover, pressed; the shown tab the pressed face) in the art's place while the set holds the faces
    /// (<paramref name="kitFaces"/>), and the art's own frame otherwise. The arrows show only with more than one page, so the window is given a middle page of three to draw; the pointer is moved and pressed over each control and released
    /// beside it (no page is turned). The captures are the look pictures of the task (with ARC_STEAMWOVEN_KIT_LOOK the real masters; the colour reads are then skipped).
    /// ARC-DEV-3749: the engine can take a GUI control's hover away at any frame (see BarSmokePointer), so the window's GUI routes a motion, a press and a release to each control with no
    /// frame between them, and the looks that outlive frames are given to the view itself, with the engine's pointer parked off the view and a hover drop probed during each.
    /// </summary>
    private async Task CheckKitWindowFacesAsync(string tag, Func<int, Task> frames, Action<bool, string> require, bool kitFaces)
    {
        var variant = kitFaces ? "-kit" : "-own";
        static InputEventMouseMotion Motion(Vector2 at, MouseButtonMask held = 0) => new() { Position = at, GlobalPosition = at, ButtonMask = held };
        static InputEventMouseButton Click(Vector2 at, bool pressed) => new() { ButtonIndex = MouseButton.Left, Pressed = pressed, Position = at, GlobalPosition = at, ButtonMask = pressed ? MouseButtonMask.Left : 0 };
        // Viewport coordinates, as PointForSelfTest gives them (ARC-DEV-3746).
        void Gui(InputEvent input) => GetViewport().PushInput(input, true);
        // The engine's pointer in a gap beside the view, so that what the engine does to its own hover cannot reach the view.
        Vector2 Park(Control view)
        {
            var screen = GetViewport().GetVisibleRect();
            var rect = view.GetGlobalRect();
            Vector2[] gaps = [new(rect.Position.X / 2, screen.GetCenter().Y), new((rect.End.X + screen.End.X) / 2, screen.GetCenter().Y),
                new(screen.GetCenter().X, rect.Position.Y / 2), new(screen.GetCenter().X, (rect.End.Y + screen.End.Y) / 2)];
            var free = gaps.Where(at => screen.HasPoint(at) && !rect.Grow(1).HasPoint(at)).ToList();
            require(free.Count > 0, $"[{tag}] a point of the screen {screen} lies beside the view {rect}");
            Gui(Motion(free[0]));
            return free[0];
        }
        // The window's GUI routing, with no frame in it: its motion lights the control, its press holds it, and the release dragged off the view goes to the view that took the press and acts on nothing.
        void GuiRoutes(string what, Control view, Func<(int? Hovered, int? Held)> pointer, int art, Vector2 at)
        {
            var off = Park(view);
            Gui(Motion(at));
            require(pointer().Hovered == art, $"[{tag}] a motion through the GUI hovers {what}: {pointer()}");
            Gui(Click(at, true));
            require(pointer() == (art, art), $"[{tag}] a press through the GUI holds {what}: {pointer()}");
            Gui(Motion(off, MouseButtonMask.Left));
            require(pointer() == (null, art), $"[{tag}] the held press dragged off {what} through the GUI unlights it: {pointer()}");
            Gui(Click(off, false));
            require(pointer() == (null, null), $"[{tag}] the GUI gives the release off the view to the view of {what}: {pointer()}");
        }
        // A look that outlives frames is the view's own input (viewport point in, no hover or press in the window's GUI).
        void Move(Control view, Vector2 at) => view._GuiInput(Motion(view.GetGlobalTransform().AffineInverse() * at));
        void Button(Control view, Vector2 at, bool pressed) => view._GuiInput(Click(view.GetGlobalTransform().AffineInverse() * at, pressed));
        // Outside events during such a look: the window's focus-out notification and the engine dropping its GUI hover.
        // ARC-UI-4836: a window that loses the focus lets a held press go (the release never comes), so a look with a press held (pressed = true) gets the hover drop only; the focus-out letting go is
        // probed by `focusOutLetsGo` below and by TerrainViewerArtFocusOutTest.
        async Task Outlive(bool pressed = false)
        {
            if (!pressed) GetWindow().PropagateNotification((int)NotificationWMWindowFocusOut);
            GetViewport().GuiDisableInput = true;
            GetViewport().GuiDisableInput = false;
            await frames(3);
        }
        // One control in one look: the face the layer holds for the art (or none), and the pixel in the control's middle.
        void Check(string what, IReadOnlyList<AreaKitFaceLayer.Item> shown, IReadOnlyList<int> own, int art, int frame, Vector2 middle, Color colour)
        {
            var item = shown.Where(face => face.Art == art).ToList();
            require(kitFaces ? item.Count == 1 && ReferenceEquals(item[0].Texture, AreaKitSheets.Face(art, frame)) && !own.Contains(art) : item.Count == 0 && own.Contains(art),
                $"[{tag}] {what} {(kitFaces ? "draws the kit's face of frame " + frame : "draws the art's own frame")}");
            if (KitLookCapture) return;
            using var shot = GetViewport().GetTexture().GetImage();
            var ratio = new Vector2(shot.GetWidth(), shot.GetHeight()) / GetViewport().GetVisibleRect().Size;
            var pixel = shot.GetPixel(Math.Clamp((int)(middle.X * ratio.X), 0, shot.GetWidth() - 1), Math.Clamp((int)(middle.Y * ratio.Y), 0, shot.GetHeight() - 1));
            require(Near(pixel, colour) == kitFaces, $"[{tag}] {what} is {(kitFaces ? "" : "not ")}the kit part's colour (got {pixel})");
        }

        OpenSheet(); await frames(6);
        int[] sheetFaces = kitFaces ? [AreaCharacterSheetSchemesLayout.UpArrowArt, AreaCharacterSheetSchemesLayout.DownArrowArt, 568, AreaCharacterSheetPagesLayout.TechPlusArt, AreaCharacterSheetPagesLayout.TechMinusArt, AreaCharacterSheetArtLayout.CycleLeftArt, AreaCharacterSheetArtLayout.CycleRightArt] : [];
        require(SheetOpen && AreaKitSheetsProbes.FacesShownForSelfTest().SequenceEqual(sheetFaces), $"[{tag}] the open sheet publishes {(kitFaces ? "the kit faces of the schematics tab and the follower arrows" : "no kit face")} (got {string.Join(",", AreaKitSheetsProbes.FacesShownForSelfTest())})");
        var sheet = _sheetPanel!._artView!;
        var tab = AreaCharacterSheetArtLayout.Tab(AreaSheetTab.Schemes);
        var tabMiddle = sheet.GetGlobalTransform() * new Vector2(tab.X + 16, tab.Y + 16);
        var beside = sheet.GetGlobalTransform() * new Vector2(300, 200);
        GuiRoutes("the schematics tab", sheet, () => sheet.PointerArtsForSelfTest(), tab.Art, tabMiddle);
        // ARC-UI-5430: the tab showed its page on that press, so the skills page is shown again for the tab at rest.
        require(sheet.Tab == AreaSheetTab.Schemes, $"[{tag}] the press on the schematics tab shows its page");
        _sheetPanel.SelectTabForSelfTest(AreaSheetTab.Skills);
        Move(sheet, beside);
        await Outlive();
        Check("the schematics tab at rest", sheet.KitFacesForSelfTest(), sheet.OwnFaceArtsForSelfTest(), tab.Art, 0, tabMiddle, KitFace);
        await CaptureHudAsync("steamwoven-" + tag + "-faces-tab-idle" + variant, frames);
        Move(sheet, tabMiddle);
        await Outlive();
        Check("the hovered schematics tab", sheet.KitFacesForSelfTest(), sheet.OwnFaceArtsForSelfTest(), tab.Art, 2, tabMiddle, KitFaceHover);
        await CaptureHudAsync("steamwoven-" + tag + "-faces-tab-hover" + variant, frames);
        Button(sheet, tabMiddle, true);
        await Outlive(true);
        Check("the pressed schematics tab", sheet.KitFacesForSelfTest(), sheet.OwnFaceArtsForSelfTest(), tab.Art, 1, tabMiddle, KitFacePressed);
        await CaptureHudAsync("steamwoven-" + tag + "-faces-tab-pressed" + variant, frames);
        GetWindow().PropagateNotification((int)NotificationWMWindowFocusOut);
        require(sheet.PointerArtsForSelfTest().Held == null, $"[{tag}] the window losing the focus lets the press on the schematics tab go: {sheet.PointerArtsForSelfTest()}");
        Move(sheet, beside);
        Button(sheet, beside, false);
        require(sheet.PointerArtsForSelfTest() == (null, null), $"[{tag}] the release beside the schematics tab ends its press: {sheet.PointerArtsForSelfTest()}");
        _sheetPanel.SelectTabForSelfTest(AreaSheetTab.Schemes); await frames(4);
        Check("the shown schematics tab", sheet.KitFacesForSelfTest(), sheet.OwnFaceArtsForSelfTest(), tab.Art, 1, tabMiddle, KitFacePressed);
        await CheckSchemesArrowsAsync(tag, sheet.Schemes, frames, require, kitFaces);
        await CheckStonePagesAsync(tag, frames, require, kitFaces);
        _sheetPanel.SelectTabForSelfTest(AreaSheetTab.Schemes); await frames(4);
        // ARC-UI-4488: the three tabs of the pages are the kit's domes with their one ring part (never the pack's frames) in every look.
        require(sheet.KitTabsForSelfTest().SequenceEqual([34, 35, 36]), $"[{tag}] the sheet's three tabs are the kit's domes with the ring part, never the pack's frames (got {string.Join(",", sheet.KitTabsForSelfTest())})");
        // ARC-UI-4560: every one of them in each state is the kit's face, symbol, overlay and ring.
        await CheckKitSheetTabStatesAsync(tag, sheet, frames, require, async (art, state) =>
        {
            if (state != SheetTabState.Idle) await CaptureHudAsync("steamwoven-" + tag + "-faces-tab" + art + (state == SheetTabState.Hover ? "-hover" : "-pressed") + variant, frames);
            else if (art == 34) await CaptureHudAsync("steamwoven-" + tag + "-faces-tabs-idle" + variant, frames);
        });
        require(sheet.PointerArtsForSelfTest() == (null, null), $"[{tag}] the releases beside the tabs end their presses: {sheet.PointerArtsForSelfTest()}");
        // The page's own tab keeps the pressed look.
        _sheetPanel.SelectTabForSelfTest(AreaSheetTab.Tech); await frames(4);
        await CaptureHudAsync("steamwoven-" + tag + "-faces-tabs-selected-tech" + variant, frames);
        // ARC-UI-3364 (ledger CHW28): the follower arrows are not on the hero's sheet; the NPC sheet's view (read-only, a follower with another one) draws them in every look. The smoke `sheet-cycle` checks the rule and the switch.
        foreach (var next in new[] { false, true })
        {
            var (art, x, y) = AreaCharacterSheetArtLayout.Cycle(next);
            var middle = sheet.GetGlobalTransform() * new Vector2(x + 6, y + 9.5f);
            var side = next ? "right" : "left";
            Move(sheet, middle);
            require(sheet.PointerArtsForSelfTest() == (null, null) && sheet.KitFacesForSelfTest().All(face => face.Art != art) && !sheet.OwnFaceArtsForSelfTest().Contains(art), $"[{tag}] the hero's sheet has no {side} follower arrow");
            sheet.ReadOnly = true; sheet.CycleShown = true;
            await frames(2);
            GuiRoutes($"the {side} follower arrow", sheet, () => sheet.PointerArtsForSelfTest(), art, middle);
            Move(sheet, beside);
            await Outlive();
            Check($"the {side} follower arrow at rest", sheet.KitFacesForSelfTest(), sheet.OwnFaceArtsForSelfTest(), art, 0, middle, KitFace);
            await CaptureHudAsync("steamwoven-" + tag + "-faces-follower-" + side + "-idle" + variant, frames);
            Move(sheet, middle);
            await Outlive();
            Check($"the hovered {side} follower arrow", sheet.KitFacesForSelfTest(), sheet.OwnFaceArtsForSelfTest(), art, 2, middle, KitFaceHover);
            await CaptureHudAsync("steamwoven-" + tag + "-faces-follower-" + side + "-hover" + variant, frames);
            Button(sheet, middle, true);
            await Outlive(true);
            Check($"the pressed {side} follower arrow", sheet.KitFacesForSelfTest(), sheet.OwnFaceArtsForSelfTest(), art, 1, middle, KitFacePressed);
            await CaptureHudAsync("steamwoven-" + tag + "-faces-follower-" + side + "-pressed" + variant, frames);
            Move(sheet, beside);
            Button(sheet, beside, false);
            sheet.CycleShown = false; sheet.ReadOnly = false;
            await frames(2);
            require(sheet.PointerArtsForSelfTest() == (null, null), $"[{tag}] the release beside the {side} follower arrow ends its press: {sheet.PointerArtsForSelfTest()}");
        }
        EndSheet(); await frames(4);
        require(!SheetOpen && AreaKitSheetsProbes.FacesShownForSelfTest().Count == 0, $"[{tag}] the sheet's kit faces go with the sheet");

        OpenSchematics(); await frames(6);
        int[] windowFaces = kitFaces ? [.. Enumerable.Range(0, AreaSchematicWindowLayout.Disciplines).Select(AreaSchematicWindowLayout.DisciplineArt).Order(), AreaSchematicWindowLayout.PreviousArt, AreaSchematicWindowLayout.NextArt] : [];
        require(SchematicsOpen && AreaKitSheetsProbes.FacesShownForSelfTest().SequenceEqual(windowFaces), $"[{tag}] the open schematic window publishes {(kitFaces ? "its discipline tabs' and arrows' kit faces" : "no kit face")} (got {string.Join(",", AreaKitSheetsProbes.FacesShownForSelfTest())})");
        var window = _schematicsPanel!._artView;
        window.Render(_schematicsPanel.View! with { Page = 1, Pages = 3 });
        await frames(4);
        var away = window.PointForSelfTest(300, 200);
        foreach (var (name, art, place) in new[] { ("previous", AreaSchematicWindowLayout.PreviousArt, AreaSchematicWindowLayout.Previous), ("next", AreaSchematicWindowLayout.NextArt, AreaSchematicWindowLayout.Next) })
        {
            // The middle of the arrow's ink: the arrows are 18 x 22 units.
            var middle = window.PointForSelfTest(place.X + 9, place.Y + 11);
            GuiRoutes($"the {name} arrow", window, () => window.PointerArtsForSelfTest(), art, middle);
            Move(window, away);
            await Outlive();
            Check($"the {name} arrow at rest", window.KitFacesForSelfTest(), window.OwnFaceArtsForSelfTest(), art, 0, middle, KitFace);
            await CaptureHudAsync("steamwoven-" + tag + "-faces-" + name + "-idle" + variant, frames);
            Move(window, middle);
            await Outlive();
            Check($"the hovered {name} arrow", window.KitFacesForSelfTest(), window.OwnFaceArtsForSelfTest(), art, 2, middle, KitFaceHover);
            await CaptureHudAsync("steamwoven-" + tag + "-faces-" + name + "-hover" + variant, frames);
            Button(window, middle, true);
            await Outlive(true);
            Check($"the pressed {name} arrow", window.KitFacesForSelfTest(), window.OwnFaceArtsForSelfTest(), art, 1, middle, KitFacePressed);
            await CaptureHudAsync("steamwoven-" + tag + "-faces-" + name + "-pressed" + variant, frames);
            GetWindow().PropagateNotification((int)NotificationWMWindowFocusOut);
            require(window.PointerArtsForSelfTest().Held == null, $"[{tag}] the window losing the focus lets the press on the {name} arrow go: {window.PointerArtsForSelfTest()}");
            Move(window, away);
            Button(window, away, false);
            require(window.PointerArtsForSelfTest() == (null, null), $"[{tag}] the release beside the {name} arrow ends its press: {window.PointerArtsForSelfTest()}");
        }
        await CheckSourceOverlayOnceAsync(tag, window, kitFaces, () => Move(window, window.PointForSelfTest(AreaSchematicWindowLayout.Previous.X + 9, AreaSchematicWindowLayout.Previous.Y + 11)), () => Move(window, away), frames, require);
        CloseSchematicsByPlayer(); await frames(4);
        require(!SchematicsOpen && AreaKitSheetsProbes.FacesShownForSelfTest().Count == 0, $"[{tag}] the arrows' kit faces go with the window");
        GD.Print($"ARC-DEV-3749 steamwoven {tag} window faces{variant} checked: GUI routing, rest, hover, pressed");
    }

    private async Task CaptureSteamwovenKitAsync(AreaGameBarPanel panel, Window window, Func<int, Task> frames, Action<bool, string> require)
    {
        var root = ViewerAutomatedStorage.TempFolder("arc-steamwoven-kit-");
        var fallbackRoot = ViewerAutomatedStorage.TempFolder("arc-steamwoven-kit-fallback-");
        var sheetlessRoot = ViewerAutomatedStorage.TempFolder("arc-steamwoven-kit-sheetless-");
        var backdroplessRoot = ViewerAutomatedStorage.TempFolder("arc-steamwoven-kit-backdropless-");
        var noMapRoot = ViewerAutomatedStorage.TempFolder("arc-steamwoven-kit-nomap-");
        var markerlessRoot = ViewerAutomatedStorage.TempFolder("arc-steamwoven-kit-markerless-"); // ARC-UI-3338
        var fixturelessRoot = ViewerAutomatedStorage.TempFolder("arc-steamwoven-kit-fixtureless-");
        var facelessRoot = ViewerAutomatedStorage.TempFolder("arc-steamwoven-kit-faceless-");
        var oneTablessRoot = ViewerAutomatedStorage.TempFolder("arc-steamwoven-kit-onetabless-");
        var caplessRoot = ViewerAutomatedStorage.TempFolder("arc-steamwoven-kit-capless-");
        var noGlyphRoot = ViewerAutomatedStorage.TempFolder("arc-steamwoven-kit-noglyph-");
        var ringlessRoot = ViewerAutomatedStorage.TempFolder("arc-steamwoven-kit-ringless-");
        var roundlessRoot = ViewerAutomatedStorage.TempFolder("arc-steamwoven-kit-roundless-");
        var lenslessRoot = ViewerAutomatedStorage.TempFolder("arc-steamwoven-kit-lensless-");
        var socketlessRoot = ViewerAutomatedStorage.TempFolder("arc-steamwoven-kit-socketless-");
        var sourcesRoot = ViewerAutomatedStorage.TempFolder("arc-steamwoven-kit-sources-");
        var noDollRoot = ViewerAutomatedStorage.TempFolder("arc-steamwoven-kit-nodoll-");
        var savedHd = _gameSettings.HdInterface;
        var done = new HashSet<(string, SteamwovenStep)>();
        void Ensure(string where, string folder, SteamwovenStep step, params string[] without)
        {
            if (done.Add((where, step))) WriteSyntheticKitSet(folder, step, without);
        }
        try
        {
            SteamwovenHud.Options = SteamwovenLayoutOptions.ColumnFitted;
            await CheckKitLensRingsAsync(panel, window, root, step => Ensure("kit", root, step), frames, require); // ARC-UI-4401
            var first = true;
            foreach (var size in SteamwovenSizes())
            {
                var plan0 = SteamwovenHud.Plan(size.X, size.Y, SteamwovenLayoutOptions.ColumnFitted);
                require(plan0 is not null, $"[kit {size.X}x{size.Y}] the layout is supported");
                var step = plan0!.Layout.Step;
                Ensure("kit", root, step);
                SteamwovenKitStore.UseRoot(root);
                window.ContentScaleSize = size;
                await FitWindowToRenderTargetAsync(panel, window, size, frames, require);
                for (long until = 0; (Vector2I)window.GetVisibleRect().Size != size && SmokeWaiting(ref until);) await frames(1);
                require((Vector2I)window.GetVisibleRect().Size == size, $"[kit {size.X}x{size.Y}] the viewport is {size}, got {window.GetVisibleRect().Size}");
                panel.Relayout();
                await WaitFramesResampledAsync(frames);
                await frames(3);
                var tag = $"kit-{size.X}x{size.Y}";
                var plan = panel._plan;
                require(plan is not null && plan.Layout == plan0.Layout, $"[{tag}] the panel is laid out by the column plan");
                var column = plan!.Column;
                // AC1 (SWI-LAY-4): the set of the step the layout chose is the one read; the plan's step is the smallest set at least f.
                require(SteamwovenKitStore.SetFor(step) is { Step: var readStep } && readStep == step, $"[{tag}] the kit's {SteamwovenKitSet.FolderName(step)} set is read");
                var (top, bottom, _, boards) = panel.KitForSelfTest();
                require(top is not null && bottom is not null, $"[{tag}] both strips are drawn from the kit");
                require(top!.Board.Rect == column.TopStrip && bottom!.Board.Rect == column.BottomStrip, $"[{tag}] the strips' art is the plan's rectangles {column.TopStrip} and {column.BottomStrip}");
                require(!panel.GetNode<CanvasItem>("TopStrip/Art").Visible && !panel.GetNode<CanvasItem>("BottomStrip/Art").Visible && boards.Visible, $"[{tag}] the pack's strip art gives way to the kit's");
                // SWI-LAY-5: the filter follows exactness (the strips' 150 and 570 master px are not the 148 and 572 device rows: scaled, linear).
                var exactBoards = boards.AllExact;
                require(boards.TextureFilter == (exactBoards ? CanvasItem.TextureFilterEnum.Nearest : CanvasItem.TextureFilterEnum.Linear), $"[{tag}] the strip art is sampled {(exactBoards ? "nearest" : "linear")} as its draw is {(exactBoards ? "exact" : "scaled")}");
                await frames(2);
                using (var image = GetViewport().GetTexture().GetImage())
                {
                    Color Pixel(int x, int y) => image.GetPixel(Math.Clamp(x, 0, image.GetWidth() - 1), Math.Clamp(y, 0, image.GetHeight() - 1));
                    var (t, b) = (column.TopStrip, column.BottomStrip);
                    // ARC-UI-2481: the hardware layers lie over the strip art, so the art's colour is read where no layer is (the top strip between its plates, 1000 master px from its left; the bottom strip below the right ring, where the bar draws nothing of its own)
                    // and the hardware's colour where a layer is (the top plate's body, the bottom strip's wires: the bar's own bars and slots draw over the vial and the rest). A look capture puts real masters in place of the flat colours and asks no colour.
                    Color AtMaster(Godot.Rect2 strip, int masterX, int masterY, int stripMasterHeight) => Pixel((int)(strip.Position.X + strip.Size.X * masterX / 2880.0), (int)(strip.Position.Y + strip.Size.Y * masterY / stripMasterHeight));
                    var (tRect, bRect) = (new Godot.Rect2(t.X, t.Y, t.Width, t.Height), new Godot.Rect2(b.X, b.Y, b.Width, b.Height));
                    require(KitLookCapture || Near(AtMaster(tRect, 1000, 75, 150), KitTop), $"[{tag}] the top strip's pixels between the plates are the kit art's colour (got {AtMaster(tRect, 1000, 75, 150)})");
                    require(KitLookCapture || Near(AtMaster(bRect, 2600, 560, 570), KitBottom), $"[{tag}] the bottom strip's pixels below the right ring are the kit art's colour (got {AtMaster(bRect, 2600, 560, 570)})");
                    require(KitLookCapture || Near(AtMaster(tRect, 850, 75, 150), KitHardware), $"[{tag}] the top strip's plate is the hardware layer's colour (got {AtMaster(tRect, 850, 75, 150)})");
                    require(KitLookCapture || Near(AtMaster(bRect, 1440, 3, 570), KitHardware), $"[{tag}] the bottom strip's wires are the hardware layer's colour (got {AtMaster(bRect, 1440, 3, 570)})");
                    await CheckKitClockSkyAsync(tag, panel, seams: false, frames, require);
                    require(top!.Layers.Count == SteamwovenKitTable.Strips[AreaBarStrip.Top].Layers.Count && bottom!.Layers.Count == SteamwovenKitTable.Strips[AreaBarStrip.Bottom].Layers.Count, $"[{tag}] every hardware layer of the table is composed ({top!.Layers.Count} on the top strip, {bottom!.Layers.Count} on the bottom)");
                    // ARC-UI-5347 (SWI-LAY-12): outside each end of a strip lies the end cap's soft shadow alone, touching the strip; nothing of its brass is drawn, and the strip's own first and last columns are untouched. 4:3 has no side: no shadow.
                    require(boards.DrawsForSelfTest().All(draw => draw.Clip.Width <= 0 || draw.Clip.X >= t.X && draw.Clip.Right <= t.Right), $"[{tag}] no kit art or layer of the strips is drawn beyond their ends {t.X} and {t.Right}");
                    var shadows = panel.KitShadowsForSelfTest();
                    // A window barely wider than 4:3 has a margin narrower than the shadow (the window clips it) or on one side only.
                    var ends = new[] { t.X, size.X - t.Right, b.X, size.X - b.Right }.Count(margin => margin > 0);
                    // The layout rounds the column's edges, so the ends are counted from the rectangles, not from the screen's aspect: exact 4:3 has none, 16:9 all four.
                    require((size.X * 3 != size.Y * 4 || ends == 0) && (size.X * 9 != size.Y * 16 || ends == 4), $"[{tag}] 4:3 has no side beside the strips and 16:9 has all four, got {ends}");
                    require(shadows.Visible == (ends > 0) && shadows.DrawsForSelfTest().Count() == ends, $"[{tag}] every strip end with the world beside it has a shadow, {ends} of them (got {shadows.DrawsForSelfTest().Count()})");
                    // The rows: the middle of the top strip; the last rows of the bottom strip, below the vials.
                    foreach (var (name, strip, y) in new[] { ("top", t, t.Y + t.Height / 2), ("bottom", b, b.Bottom - 2) })
                        foreach (var (side, x, beside) in new[] { ("left", strip.X, strip.X - 1), ("right", strip.Right - 1, strip.Right) })
                        {
                            bool IsKit(Color pixel) => Near(pixel, name == "top" ? KitTop : KitBottom) || Near(pixel, KitHardware);
                            require(KitLookCapture || IsKit(Pixel(x, y)), $"[{tag}] the {name} strip's {side}most column is the kit's own art (got {Pixel(x, y)} at {x}, {y})");
                            if ((side == "left" ? strip.X : size.X - strip.Right) <= 0) continue;
                            var shadow = shadows.DrawsForSelfTest().Single(draw => draw.PartId == $"cap.{name}_strip_{side}");
                            require(side == "left" ? shadow.Clip.Right == strip.X : shadow.Clip.X == strip.Right, $"[{tag}] the {name} strip's {side} shadow touches the strip's end (got {shadow.Clip})");
                            var (far, past) = side == "left" ? (shadow.Clip.X, shadow.Clip.X - 1) : (shadow.Clip.Right - 1, shadow.Clip.Right);
                            require(KitLookCapture || Near(Pixel(beside, y), KitCapShadow) && Near(Pixel(far, y), KitCapShadow), $"[{tag}] the {name} strip's {side} shadow is the cap's shadow and not its brass from its first column to its last (got {Pixel(beside, y)} and {Pixel(far, y)})");
                            require(KitLookCapture || past < 0 || past >= size.X || !Near(Pixel(past, y), KitCapShadow) && !Near(Pixel(past, y), KitCapBrass), $"[{tag}] past the {name} strip's {side} shadow the world shows (got {Pixel(past, y)})");
                        }
                }
                // The bar button: the Character button is the kit's plate with its glyph over it (the buttons' look overlays need a look the smoke does not press).
                require(panel.KitButtonForSelfTest(AreaBarButton.Character).Count >= 2, $"[{tag}] the Character button is drawn from the kit's plate and glyph");
                // Every other button of the bars is drawn from the kit too; the HD pack's own button in the kit's ring is a part without a row in the synthetic set (ARC-DEV-6159).
                foreach (var spec in AreaGameBarLayout.Buttons) require(panel.KitButtonForSelfTest(spec.Button).Count > 0, $"[{tag}] the {spec.Button} button (art {panel.ArtForSelfTest(spec.Button)}) is drawn from the kit");
                // ARC-UI-3096 (AC2): the glyph's pixels lie over the plate in the screen (the middle of the button is the symbol's colour, a point near its corner the plate's), and a button with no glyph in the set is not the kit's.
                await frames(2);
                var (glyphProbe, plateProbe) = panel.KitButtonProbesForSelfTest(AreaBarButton.Character);
                using (var image = GetViewport().GetTexture().GetImage())
                {
                    Color Pixel(Vector2 point) => image.GetPixel(Math.Clamp((int)point.X, 0, image.GetWidth() - 1), Math.Clamp((int)point.Y, 0, image.GetHeight() - 1));
                    require(KitLookCapture || Near(Pixel(glyphProbe), KitGlyph), $"[{tag}] the Character button's middle is the kit glyph's colour (got {Pixel(glyphProbe)} at {glyphProbe})");
                    require(KitLookCapture || Near(Pixel(plateProbe), KitPlate), $"[{tag}] the Character button's corner is the kit plate's colour (got {Pixel(plateProbe)} at {plateProbe})");
                }
                // AC: the covered window's background, with no window over it: the pieces tile the zone and meet at the 1290 px split; the world beside is dimmed by the layer as with a window.
                _smokeKitBackdrop = (SteamwovenBackdropFamily.Inventory, SteamwovenKitWindow.Inventory);
                await frames(3);
                var background = panel.KitForSelfTest().Background;
                var zone = SteamwovenWindowZone.ZoneOf(plan);
                require(background.Count == 2 && background[0].Rect.X == zone.X && background[1].Rect.Right == zone.Right && background[0].Rect.Right == background[1].Rect.X
                    && background.All(piece => piece.Rect.Y == zone.Y && piece.Rect.Bottom == zone.Bottom), $"[{tag}] the inventory's kit background tiles the zone {zone} in two pieces, got {string.Join(" + ", background.Select(piece => piece.Rect))}");
                var shown = panel.BackdropsForSelfTest();
                require(shown[0].Visible && shown[1].Visible && !shown[2].Visible && !shown[3].Visible, $"[{tag}] two backdrop pieces show");
                for (var i = 0; i < 2; i++)
                    require(shown[i].Position == new Vector2(background[i].Rect.X, background[i].Rect.Y) && shown[i].Size == new Vector2(background[i].Rect.Width, background[i].Rect.Height)
                        && shown[i].Pixels == new Vector2I(SteamwovenGrid.BakedLength(i == 0 ? 1290 : 1590, step), SteamwovenGrid.BakedLength(1440, step)), $"[{tag}] backdrop piece {i} is the baked part at the draw's rectangle");
                require(shown.Take(2).All(piece => piece.Filter == (background.All(draw => draw.Exact) ? CanvasItem.TextureFilterEnum.Nearest : CanvasItem.TextureFilterEnum.Linear)), $"[{tag}] the pieces' sampling follows exactness");
                await CaptureHudAsync("steamwoven-" + tag + "-window", frames);
                using (var image = GetViewport().GetTexture().GetImage())
                {
                    Color Pixel(int x, int y) => image.GetPixel(Math.Clamp(x, 0, image.GetWidth() - 1), Math.Clamp(y, 0, image.GetHeight() - 1));
                    var y0 = zone.Y + zone.Height / 2;
                    require(KitLookCapture || Near(Pixel(zone.X + 16, y0), KitDoll), $"[{tag}] the zone's left is the paper-doll piece (got {Pixel(zone.X + 16, y0)})");
                    require(KitLookCapture || Near(Pixel(zone.Right - 16, y0), KitInventory), $"[{tag}] the zone's right is the inventory piece (got {Pixel(zone.Right - 16, y0)})");
                    require(KitLookCapture || Near(Pixel(background[1].Rect.X - 1, y0), KitDoll) && Near(Pixel(background[1].Rect.X, y0), KitInventory), $"[{tag}] the pieces meet at the split with no gap");
                }
                // SWI-RUN-5: only the open window's background and only the step in use are in memory.
                require(SteamwovenKitStoreProbes.ResidentForSelfTest().All(path => path.StartsWith(System.IO.Path.Combine(root, SteamwovenKitSet.FolderName(step)) + System.IO.Path.DirectorySeparatorChar, StringComparison.Ordinal)), $"[{tag}] only the {SteamwovenKitSet.FolderName(step)} set is resident");
                require(SteamwovenKitStoreProbes.ResidentForSelfTest().Count(path => System.IO.Path.GetFileName(path).StartsWith("backdrop.", StringComparison.Ordinal)) == 2, $"[{tag}] only the two pieces of the open window are resident");
                _smokeKitBackdrop = null;
                await frames(3);
                require(panel.KitForSelfTest().Background.Count == 0 && !SteamwovenKitStoreProbes.ResidentForSelfTest().Any(path => System.IO.Path.GetFileName(path).StartsWith("backdrop.", StringComparison.Ordinal)), $"[{tag}] the background goes with the window and is released");
                // ARC-UI-3032 (AC1): the loot, steal and See Contents windows' kit background, shown with no window over it: the loot part left, the inventory's part right, tiling the zone; the doll covers are resident with it.
                _smokeKitBackdrop = (SteamwovenBackdropFamily.Inventory, SteamwovenKitWindow.Loot);
                await frames(3);
                var lootBackground = panel.KitForSelfTest().Background;
                require(lootBackground.Count == 2 && lootBackground.Select(piece => piece.PartId).SequenceEqual(["backdrop.loot", "backdrop.inventor"]) && lootBackground[0].Rect.X == zone.X && lootBackground[1].Rect.Right == zone.Right
                    && lootBackground[0].Rect.Right == lootBackground[1].Rect.X, $"[{tag}] the loot window's kit background is the loot part and the inventory's tiling the zone, got {string.Join(" + ", lootBackground.Select(piece => piece.PartId + piece.Rect))}");
                await CaptureHudAsync("steamwoven-" + tag + "-loot-window", frames);
                using (var image = GetViewport().GetTexture().GetImage())
                {
                    Color Pixel(int x, int y) => image.GetPixel(Math.Clamp(x, 0, image.GetWidth() - 1), Math.Clamp(y, 0, image.GetHeight() - 1));
                    var y0 = zone.Y + zone.Height / 2;
                    require(KitLookCapture || Near(Pixel(zone.X + 16, y0), KitLoot) && Near(Pixel(zone.Right - 16, y0), KitInventory), $"[{tag}] the loot zone's left is the loot piece and its right the inventory piece (got {Pixel(zone.X + 16, y0)} and {Pixel(zone.Right - 16, y0)})");
                }
                require(AreaGameBarPanel.KitBackgroundWindow == SteamwovenKitWindow.Loot && AreaGameBarPanel.KitCover(349) is not null && AreaGameBarPanel.KitCover(341) is not null,
                    $"[{tag}] the loot window's kit background and both doll covers are published for the window over it");
                require(SteamwovenKitStoreProbes.ResidentForSelfTest().Count(path => System.IO.Path.GetFileName(path).StartsWith("backdrop.", StringComparison.Ordinal)) == 4, $"[{tag}] the loot window holds its two pieces and its two covers");
                await CheckKitLootWindowAsync(tag, panel, root, frames, require, size);
                _smokeKitBackdrop = null;
                await frames(3);
                require(AreaGameBarPanel.KitBackgroundWindow is null && AreaGameBarPanel.KitCover(349) is null && !SteamwovenKitStoreProbes.ResidentForSelfTest().Any(path => System.IO.Path.GetFileName(path).StartsWith("backdrop.", StringComparison.Ordinal)),
                    $"[{tag}] the loot window's kit background and covers go with it");
                // The real window path: the inventory on the interface stack names the kit window through the host.
                OpenInventory(); await frames(4);
                require(InventoryOpen && panel.KitForSelfTest().Background.Count == 2, $"[{tag}] the open inventory takes its kit background (got {panel.KitForSelfTest().Background.Count} pieces)");
                EndInventory(); await frames(3);
                // ARC-UI-3033: the real barter window of the map's trading NPC through the host: it takes the kit's background, its frame draws no background art of its own, and the rest of its content (grids, portrait, name,
                // counters, buttons) is drawn over it as before; captured as PREFIX-hud-steamwoven-kit-WxH-barter-window.png.
                for (long until = 0; _barterData is null && SmokeWaiting(ref until);) { AdoptBarterData(); await frames(1); }
                if (SteamwovenBarter() is { } barterModel)
                {
                    AreaKitFixturesProbes.ResetForSelfTest();
                    OpenBarterWindow(barterModel); await frames(6);
                    await WaitFramesResampledAsync(frames);
                    var frame = _barterPanel?._area;
                    require(BarterOpen && _barterPanel is { KitState.InZone: true } && frame is { KitBackdrop: not null, BarterLook: true } && frame._kitDraw is { Background: false, Pack: false }, $"[{tag}] the open barter window takes the kit background and its frame draws no background art (frame {frame?._kitDraw}, kit {frame?.KitBackdrop is not null})");
                    require(panel.KitForSelfTest().Background.Count == 2 && panel.KitForSelfTest().Background[0].PartId is "backdrop.barter" or "backdrop.barter_follower", $"[{tag}] the barter window's kit background is the merchant piece and the inventory piece");
                    RequireOneLensRing(tag, "barter", true, require);
                    RequireDividerPlaces(tag, "barter window", require);
                    RequireBarterHolderPlaces(tag, "barter window", follower: AreaBarterArtLayout.CycleShown(frame!.BarterFrame?.Background ?? AreaBarterArtLayout.BarterArt), require);
                    await CaptureHudAsync("steamwoven-" + tag + "-barter-window", frames);
                    await CheckKitHeroDollAsync("barter", tag, frame!, frames, require); // ARC-UI-5414
                    await CheckKitPartnerDollAsync("barter", barter: true, tag, frame!, frames, require); // ARC-UI-5444
                    await CaptureBarterCycleStatesAsync(tag, frames, require); // ARC-UI-4801
                    await CheckKitOvalBoxesAsync("barter", tag, size, panel, frame!, frames, require, kitFaces: true);
                    // ARC-UI-4716: the follower's art 825 keeps the name's studs, takes no flat frame and draws its own plate with the two socket rings. The window is drawn again as the follower's, so the kit window and its parts follow.
                    if (_barterPanel!.ArtForSelfTest() is { Frame.Background: AreaBarterArtLayout.BarterArt } plain && _barterPanel!.View is { } barterShown)
                    {
                        _barterPanel.Render(barterShown, null, (plain.Inventory, plain.Frame with { Background = AreaBarterArtLayout.FollowerArt }));
                        await frames(4);
                        AreaKitFixturesProbes.ResetForSelfTest();
                        frame!.QueueRedraw();
                        await frames(2);
                        RequireBarterHolderPlaces(tag, "follower barter window", follower: true, require);
                        _barterPanel.Render(barterShown, null, plain);
                        await frames(4);
                    }
                    CloseBarterByPlayer(); await frames(3);
                    require(!BarterOpen && frame!.KitBackdrop is null, $"[{tag}] closing the barter window drops the kit background from its frame");
                }
                else require(false, $"[{tag}] the map has a trading NPC for the barter window");
                // ARC-UI-3033 (G03): the barter window's kit background, with no window over it: the merchant's side (plain, or the follower's variant) and the hero's inventory tile the zone at the 1290 px split, the
                // kit's doll view and doll cover are resident with them, and the window's frame is told to draw no background of its own while it shows (the frame's own draw is checked by the barter stage).
                foreach (var (kitWindow, leftId, leftColour, name) in new[] { (SteamwovenKitWindow.Barter, "backdrop.barter", KitBarter, "barter"), (SteamwovenKitWindow.BarterFollower, "backdrop.barter_follower", KitBarterFollower, "barter-follower") })
                {
                    _smokeKitBackdrop = (SteamwovenBackdropFamily.Inventory, kitWindow);
                    await frames(3);
                    var pieces = panel.KitForSelfTest().Background;
                    require(pieces.Count == 2 && pieces[0].PartId == leftId && pieces[1].PartId == "backdrop.inventor" && pieces[0].Rect.X == zone.X && pieces[1].Rect.Right == zone.Right && pieces[0].Rect.Right == pieces[1].Rect.X
                        && pieces.All(piece => piece.Rect.Y == zone.Y && piece.Rect.Bottom == zone.Bottom), $"[{tag}] the {name} window's kit background is {leftId} + backdrop.inventor tiling the zone, got {string.Join(" + ", pieces.Select(piece => piece.PartId + piece.Rect))}");
                    require(panel.KitWindowBackdrop is { Doll: not null, HeroDollCover: not null } overlays && overlays.Doll.UnitWidth > 358 && overlays.Doll.UnitWidth < 359 && Math.Abs(overlays.HeroDollCover.UnitHeight - 400) < 1e-6,
                        $"[{tag}] the {name} window names the kit's doll view and doll cover for its frame");
                    var barterBackdrops = panel.BackdropsForSelfTest();
                    require(barterBackdrops[0].Visible && barterBackdrops[1].Visible && !barterBackdrops[2].Visible && !barterBackdrops[3].Visible, $"[{tag}] two backdrop pieces show for the {name} window");
                    require(SteamwovenKitStoreProbes.ResidentForSelfTest().Count(path => System.IO.Path.GetFileName(path).StartsWith("backdrop.", StringComparison.Ordinal)) == 4, $"[{tag}] the {name} window holds its two pieces and its two overlays resident");
                    if (kitWindow == SteamwovenKitWindow.Barter) await CaptureHudAsync("steamwoven-" + tag + "-barter", frames);
                    else
                    {
                        using var image = GetViewport().GetTexture().GetImage();
                        Color Pixel(int x, int y) => image.GetPixel(Math.Clamp(x, 0, image.GetWidth() - 1), Math.Clamp(y, 0, image.GetHeight() - 1));
                        var yMid = zone.Y + zone.Height / 2;
                        require(KitLookCapture || Near(Pixel(zone.X + 16, yMid), leftColour) && Near(Pixel(zone.Right - 16, yMid), KitInventory), $"[{tag}] the {name} window's zone is the merchant piece on the left (got {Pixel(zone.X + 16, yMid)}) and the inventory piece on the right (got {Pixel(zone.Right - 16, yMid)})");
                    }
                }
                _smokeKitBackdrop = null;
                await frames(3);
                require(panel.KitWindowBackdrop is null && panel.KitForSelfTest().Background.Count == 0 && !SteamwovenKitStoreProbes.ResidentForSelfTest().Any(path => System.IO.Path.GetFileName(path).StartsWith("backdrop.", StringComparison.Ordinal)),
                    $"[{tag}] the barter window's background and overlays are released with it");
                await CheckKitSheetPagesAsync(panel, tag, frames, require);
                // AC2 (fallback): a set without the four sheets keeps the kit's background and every page's own panel art.
                Ensure("sheetless", sheetlessRoot, step, [.. SteamwovenKitTable.Sheets.Values.Select(sheet => sheet.Part)]);
                SteamwovenKitStore.UseRoot(sheetlessRoot);
                panel.Relayout();
                await frames(4);
                await CheckKitSheetPagesAsync(panel, tag, frames, require, kitSheets: false);
                // ARC-UI-3320: a set whose round plates are missing keeps its sheets and every round button draws the art's own frame through the layer (ARC-UI-3101), no face of the kit.
                Ensure("roundless", roundlessRoot, step, [.. SteamwovenKitTable.RoundFaces.Values.SelectMany(id => new[] { id, id + "_pressed", id + "_hover", "glyph." + id["plate.".Length..] }), .. SteamwovenKitTable.LayeredFaces.Values.Select(name => SteamwovenKitTable.SheetButtonLayers(name).Plate)]);
                SteamwovenKitStore.UseRoot(roundlessRoot);
                panel.Relayout();
                await frames(4);
                await CheckKitSheetPagesAsync(panel, tag, frames, require, kitRounds: false);
                // ARC-UI-3037: the covered windows draw none of their own background art over the kit's, and all of it without.
                SteamwovenKitStore.UseRoot(root);
                panel.Relayout();
                await frames(4);
                await CheckKitWindowBackgroundsAsync(panel, plan, tag, frames, require, kit: true);
                await CheckKitSchematicLayersAsync(tag, frames, require); // ARC-UI-4230
                // ARC-UI-3034: the reading window is the kit's whole or its own art whole.
                await CheckKitReadingAsync(panel, plan, tag, frames, require);
                foreach (var lacking in new[] { "sheet.bookbackground", "backdrop.readingdesk", "backdrop.writensidebar" })
                {
                    var partless = System.IO.Path.Combine(root, "without-" + lacking);
                    Ensure("without " + lacking, partless, step, lacking);
                    SteamwovenKitStore.UseRoot(partless);
                    panel.Relayout();
                    await frames(4);
                    await CheckKitReadingAsync(panel, plan, tag, frames, require, lacking);
                }
                // ARC-UI-3296: a set without the lens ring part keeps the kit's background and every window draws the old lens art's ring.
                Ensure("lensless", lenslessRoot, step, AreaKitLens.RingPart);
                SteamwovenKitStore.UseRoot(lenslessRoot);
                panel.Relayout();
                await frames(4);
                await CheckKitWindowBackgroundsAsync(panel, plan, tag, frames, require, kit: true, lensRing: false);
                // ARC-UI-3098: a set without the fixtures keeps the kit's background and every window draws its stand-ins for them (no fixture shown); ARC-UI-3321: the character window keeps its own art instead.
                Ensure("fixtureless", fixturelessRoot, step, [.. SteamwovenKitTable.FixtureUnits.Keys, .. SteamwovenKitTable.SlotCoverUnits.Keys, .. SteamwovenKitTable.ComponentOverlays.Values]);
                SteamwovenKitStore.UseRoot(fixturelessRoot);
                panel.Relayout();
                await frames(4);
                await CheckKitWindowBackgroundsAsync(panel, plan, tag, frames, require, kit: true, fixtures: false);
                // ARC-UI-3321: with one sheet button layer missing the character window alone keeps its own art whole; the other windows are the kit's.
                Ensure("socketless", socketlessRoot, step, "glyph.char_plus", "sheet.book_quests"); // ARC-UI-2930: and the logbook without its page frame keeps art 261 over the kit's background
                SteamwovenKitStore.UseRoot(socketlessRoot);
                panel.Relayout();
                await frames(4);
                await CheckKitWindowBackgroundsAsync(panel, plan, tag, frames, require, kit: true, sheetComplete: false);
                SteamwovenKitStore.UseRoot(root);
                panel.Relayout();
                await frames(4);
                // ARC-UI-3341: the schematics tab and the schematic window's arrows from the kit in every state; a set without their faces keeps the arts.
                SteamwovenKitStore.UseRoot(root);
                panel.Relayout();
                await frames(4);
                await CheckKitWindowFacesAsync(tag, frames, require, kitFaces: true);
                await CheckKitFlatFacesAsync(tag, frames, require, kitFaces: true);
                await CheckKitGaugesAsync(tag, panel, frames, require, kit: true);
                await CheckKitLampAsync(tag, frames, require, kitFaces: true);
                await CheckKitPageArrowsAsync(tag, frames, require, kitFaces: true);
                await CheckKitLogbookTabsAsync(tag, frames, require, kitFaces: true, "kit");
                await CheckKitSchematicControlsAsync(tag, part =>
                {
                    var partless = System.IO.Path.Combine(root, "without-" + part);
                    Ensure("without " + part, partless, step, part);
                    SteamwovenKitStore.UseRoot(partless);
                }, () => SteamwovenKitStore.UseRoot(root), panel, frames, require); // ARC-UI-3352
                await CheckKitHexedAsync(tag, size, panel, frames, require, kitFaces: true);
                Ensure("faceless", facelessRoot, step, [.. SteamwovenKitTable.WindowFaces.Values.Concat(SteamwovenKitTable.FlatFaces.Values.Select(flat => new SteamwovenKitFaceSpec(SteamwovenKitWindow.Character, flat.Part, flat.MasterWidth, flat.MasterHeight))).SelectMany(spec => new[] { spec.Part, spec.Part + "_pressed", spec.Part + "_hover" }), .. SteamwovenKitTable.LampFaces.Values.Select(lamp => lamp.Part), .. KitGauges.Parts.Values.Select(gauge => gauge.Part)]);
                SteamwovenKitStore.UseRoot(facelessRoot);
                panel.Relayout();
                await frames(4);
                await CheckKitWindowFacesAsync(tag, frames, require, kitFaces: false);
                await CheckKitFlatFacesAsync(tag, frames, require, kitFaces: false);
                await CheckKitGaugesAsync(tag + "-faceless", panel, frames, require, kit: false);
                await CheckKitLampAsync(tag, frames, require, kitFaces: false);
                await CheckKitPageArrowsAsync(tag, frames, require, kitFaces: false);
                await CheckKitLogbookTabsAsync(tag, frames, require, kitFaces: false, "own");
                // ARC-UI-5209: a set without one tab's pressed face draws none of the seven from the kit.
                Ensure("onetabless", oneTablessRoot, step, "plate.tab_keys_pressed");
                SteamwovenKitStore.UseRoot(oneTablessRoot);
                panel.Relayout();
                await frames(4);
                await CheckKitLogbookTabsAsync(tag, frames, require, kitFaces: false, "one-missing");
                SteamwovenKitStore.UseRoot(facelessRoot);
                panel.Relayout();
                await frames(4);
                await CheckKitHexedAsync(tag, size, panel, frames, require, kitFaces: false);
                SteamwovenKitStore.UseRoot(root);
                panel.Relayout();
                await frames(4);
                Ensure("backdropless", backdroplessRoot, step, "backdrop.pdoll", "backdrop.char_maint", "backdrop.book_main", "backdrop.schematic_base");
                SteamwovenKitStore.UseRoot(backdroplessRoot);
                panel.Relayout();
                await frames(4);
                await CheckKitWindowBackgroundsAsync(panel, plan, tag, frames, require, kit: false);
                SteamwovenKitStore.UseRoot(root);
                panel.Relayout();
                await frames(4);
                await CheckKitWorldMapAsync(tag, plan, panel, frames, require, first ? () => { Ensure("nomap", noMapRoot, step, "backdrop.mapmain"); SteamwovenKitStore.UseRoot(noMapRoot); } : null, () => SteamwovenKitStore.UseRoot(root), size,
                    first ? () => { Ensure("markerless", markerlessRoot, step, [.. SteamwovenKitTable.MapMarkerUnits.Keys, SteamwovenKitTable.MapCover]); SteamwovenKitStore.UseRoot(markerlessRoot); } : null);
                if (BigButtonsOn) await CheckKitWeaponButtonAsync(tag, size, panel, frames, require);
                await CheckKitPanelsAsync(tag, size, panel, frames, require);
                await CaptureHudAsync("steamwoven-" + tag, frames);
                if (size == new Vector2I(2560, 1440))
                {
                    // ARC-UI-4215: the source overlay over a set without two fixtures (their stand-ins draw) and one without the paper doll's piece.
                    Ensure("sources", sourcesRoot, step, "fixture.count_pit", "fixture.name_pit");
                    Ensure("nodoll", noDollRoot, step, "backdrop.pdoll");
                    await CheckSourceOverlayAsync(root, sourcesRoot, noDollRoot, panel, frames, require);
                }
                if (first)
                {
                    first = false;
                    // SWI-RUN-3: a strip with a part missing is the pack's art, whole; the other strip is the kit's.
                    Ensure("fallback", fallbackRoot, step, "hardware.hud_top_clock");
                    SteamwovenKitStore.UseRoot(fallbackRoot);
                    panel.Relayout();
                    await frames(4);
                    var (fallbackTop, fallbackBottom, _, _) = panel.KitForSelfTest();
                    require(fallbackTop is null && fallbackBottom is not null, $"[{tag}] with a top layer missing the top strip is the pack's and the bottom strip the kit's");
                    require(panel.GetNode<CanvasItem>("TopStrip/Art").Visible && !panel.GetNode<CanvasItem>("BottomStrip/Art").Visible, $"[{tag}] the fallback shows the pack's top art and the kit's bottom art");
                    // ARC-UI-5347: the end caps are optional: without them the strips are the kit's all the same, with no shadow.
                    Ensure("capless", caplessRoot, step, "cap.top_strip_left", "cap.top_strip_right", "cap.bottom_strip_left", "cap.bottom_strip_right");
                    SteamwovenKitStore.UseRoot(caplessRoot);
                    panel.Relayout();
                    await frames(4);
                    require(panel.KitForSelfTest() is { Top: not null, Bottom: not null } && !panel.KitShadowsForSelfTest().Visible, $"[{tag}] with no end cap in the set both strips are the kit's, without a shadow");
                    SteamwovenKitStore.UseRoot(null);
                    panel.Relayout();
                    await frames(4);
                    require(panel.KitForSelfTest() is { Top: null, Bottom: null } && !panel.KitShadowsForSelfTest().Visible, $"[{tag}] with no kit folder both strips are the pack's art");
                    SteamwovenKitStore.UseRoot(root);
                    panel.Relayout();
                    await frames(4);
                    // ARC-UI-3096 (AC1): a face whose glyph is missing is not drawn from the kit (the pack's art stays), the strips still are.
                    Ensure("noglyph", noGlyphRoot, step, "glyph.char_but");
                    SteamwovenKitStore.UseRoot(noGlyphRoot);
                    panel.Relayout();
                    await frames(4);
                    require(panel.KitButtonForSelfTest(AreaBarButton.Character).Count == 0 && panel.KitForSelfTest() is { Top: not null, Bottom: not null }, $"[{tag}] with the glyph missing the Character button is not the kit's plate and the strips still are");
                    SteamwovenKitStore.UseRoot(root);
                    panel.Relayout();
                    await frames(4);
                    require(panel.KitButtonForSelfTest(AreaBarButton.Character).Count >= 2, $"[{tag}] with the glyph back the Character button is drawn from the kit again");
                    Ensure("ringless", ringlessRoot, step, [.. SteamwovenKitTable.RingFaces.Values.SelectMany(id => new[] { id, id + "_pressed", id + "_hover" })]);
                    await CheckKitRingViewsAsync(tag, root, ringlessRoot, frames, require);
                    panel.Relayout();
                    await frames(4);
                }
                // ARC-UI-5347: for a look, the play screen over the kit the run was given, by the ordinary path (no synthetic size, no ARC_STEAMWOVEN_KIT_LOOK resample).
                if (System.Environment.GetEnvironmentVariable("ARC_AREA_BAR_CAPTURE") is { Length: > 0 } && System.Environment.GetEnvironmentVariable(SteamwovenKitRoot.EnvName) is { Length: > 0 } given && System.IO.Directory.Exists(given))
                {
                    SteamwovenKitStore.ClearOverride();
                    panel.Relayout();
                    await frames(4);
                    await WaitFramesResampledAsync(frames);
                    await CaptureHudAsync($"steamwoven-real-{size.X}x{size.Y}", frames);
                    SteamwovenKitStore.UseRoot(root);
                    panel.Relayout();
                    await frames(4);
                }
                // ARC-DEV-4216: after the checks of the size, the centring capture over the real kit.
                if (CentringFolder is not null) await DumpPlayCentringAsync(size, plan, root, frames, require);
                GD.Print($"ARC-UI-2461 steamwoven {tag} step={step} exact={plan.Layout.ExactStep} runtime={plan.Layout.RuntimeScale.ToDouble():F4} top={column.TopStrip} bottom={column.BottomStrip} zone={zone}");
            }
            // AC2 (SWI-RUN-4): with the HD option off the kit is not read and nothing of it shows.
            _gameSettings = _gameSettings with { HdInterface = false };
            SyncInterfaceHd();
            panel.Relayout();
            await frames(4);
            require(!AreaGameBarPanel.SteamwovenOn && panel.KitForSelfTest() is { Top: null, Bottom: null } kitOff && kitOff.Background.Count == 0 && !kitOff.Boards.Visible && !panel.KitShadowsForSelfTest().Visible
                && panel.GetNode<CanvasItem>("TopStrip/Art").Visible && panel.GetNode<CanvasItem>("BottomStrip/Art").Visible && panel.KitButtonForSelfTest(AreaBarButton.Character).Count == 0,
                "[kit] with the HD option off nothing of the kit shows and the strips are the original's");
        }
        finally
        {
            _smokeKitBackdrop = null;
            SteamwovenKitStore.ClearOverride();
            _gameSettings = _gameSettings with { HdInterface = savedHd };
            SyncInterfaceHd();
            panel.Relayout();
            await frames(3);
            DeleteCentringKits();
            foreach (var folder in new[] { root, fallbackRoot, sheetlessRoot, roundlessRoot, noMapRoot, markerlessRoot, backdroplessRoot, caplessRoot, noGlyphRoot, fixturelessRoot, socketlessRoot, ringlessRoot, facelessRoot, oneTablessRoot, lenslessRoot, sourcesRoot, noDollRoot })
                try { System.IO.Directory.Delete(folder, true); } catch (Exception exception) when (exception is System.IO.IOException or UnauthorizedAccessException) { GD.Print("ARC-UI-2461 synthetic kit not removed: " + folder); }
        }
    }
}
