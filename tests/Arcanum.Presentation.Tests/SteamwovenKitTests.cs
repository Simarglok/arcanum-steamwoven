using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Steamwoven;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>ARC-UI-2461 (SWI-RUN-2, SWI-RUN-3, SWI-LAY-4, SWI-LAY-5): the kit set, its step choice, its composition into strips, window backgrounds, plates and buttons, and the fallback when a part is missing. All with a synthetic kit.</summary>
[TestClass]
public sealed class SteamwovenKitTests
{
    private static SteamwovenHudPlan Plan(int width, int height) => SteamwovenHud.Plan(width, height, SteamwovenLayoutOptions.ColumnFitted)!;

    /// <summary>ARC-UI-2481: the master sizes of the hardware parts of the two HUD strips (kit.json rows <c>hardware.hud_*</c>, laid by <see cref="SteamwovenKitTable.Strips"/>).</summary>
    private static readonly (string Id, int Width, int Height)[] HardwareSizes =
    [
        ("hardware.hud_plate_left", 948, 150), ("hardware.hud_plate_right", 948, 150), ("hardware.hud_top_rivet_left", 30, 30), ("hardware.hud_top_rivet_shade", 30, 30), ("hardware.hud_top_rivet_right", 30, 30), ("hardware.hud_top_ring", 108, 108),
        ("hardware.hud_top_clock", 486, 132), ("hardware.hud_top_infinity", 108, 108), ("hardware.hud_top_hourglass", 78, 132), ("hardware.hud_top_rivet", 30, 30),
        ("hardware.hud_vial", 204, 558), ("hardware.hud_vial_r", 204, 558), ("hardware.hud_cylinder", 108, 324), ("hardware.hud_cylinder_r", 108, 324), ("hardware.hud_wires", 114, 144),
        ("hardware.hud_ring", 198, 192), ("hardware.hud_dial", 144, 144), ("hardware.hud_gem", 138, 144), ("hardware.hud_slot", 138, 144),
        // ARC-UI-3260: the metal of the two-strip menu screens' strips (their top strip's rivets are the HUD's own part).
        ("hardware.menu_plate_left", 966, 150), ("hardware.menu_plate_right", 966, 150), ("hardware.menu_window", 1476, 384), ("hardware.menu_ring", 258, 258),
    ];

    /// <summary>A set holding every part of the table at the step's sizes (strips at the manifest's provisional 150 / 570).</summary>
    private static SteamwovenKitSet Full(SteamwovenStep step, params string[] without)
    {
        int B(int master) => SteamwovenGrid.BakedLength(master, step);
        var parts = new List<SteamwovenKitPart>
        {
            new("board.inttop", B(2880), B(150)), new("board.intbotom", B(2880), B(570)),
            new("plate.char_but", B(120), B(120)), new("plate.char_but_hover", B(120), B(120)), new("plate.char_but_pressed", B(120), B(120)), new("state.char_on", B(120), B(120)),
            new("glyph.char_but", B(120), B(120)), new("glyph.char_but_lit", B(120), B(120)), new("plate.lilgrnbut", B(84), B(84)), new("glyph.fate_but", B(84), B(84)), new("glyph.sleep_but", B(84), B(84)),
            new("backdrop.mainmenuback", B(2880), B(2160)),
        };
        // ARC-UI-2481: the hardware layers of the two HUD strips are required parts of the strips.
        parts.AddRange(HardwareSizes.Select(hardware => new SteamwovenKitPart(hardware.Id, B(hardware.Width), B(hardware.Height))));
        // The inventory's right piece is shared by several windows (ARC-UI-3033): a part is added once.
        foreach (var window in SteamwovenKitTable.Windows.Values)
            foreach (var (id, width) in window.Pieces)
                if (parts.All(part => part.Id != id)) parts.Add(new(id, B(width), B(1440))); // the inventory's right half is shared by the loot window
        foreach (var sheet in SteamwovenKitTable.Sheets.Values.Concat(SteamwovenKitTable.LogbookSheets.Values).Concat(SteamwovenKitTable.ReadingSheets.Values)) parts.Add(new(sheet.Part, B(sheet.MasterWidth), B(sheet.MasterHeight)));
        // ARC-UI-3038: the two-strip screens' strips (provisional 150 / 570 master px) and bodies.
        foreach (var screen in SteamwovenKitTable.Screens.Values)
        {
            // ARC-UI-3039: the screens share the two strips; a part is added once.
            foreach (var part in new SteamwovenKitPart[] { new(screen.TopStrip, B(2880), B(150)), new(screen.BottomStrip, B(2880), B(570)) })
                if (parts.All(existing => existing.Id != part.Id)) parts.Add(part);
            // ARC-UI-3041: a screen whose body is a game window has no body part of its own (the window's pieces are added above).
            if (screen.Body is { } body && parts.All(existing => existing.Id != body)) parts.Add(new(body, B(2880), B(1440)));
        }
        foreach (var overlay in new[] { SteamwovenKitTable.BarterDoll, SteamwovenKitTable.HeroDollCover }) parts.Add(new(overlay.Part, B(overlay.MasterWidth), B(overlay.MasterHeight)));
        return SteamwovenKitSet.FromParts(step, "/kit/" + SteamwovenKitSet.FolderName(step), parts.Where(part => !without.Contains(part.Id)));
    }

    [TestMethod]
    [DataRow(3840, 2160, SteamwovenStep.One, true)]
    [DataRow(2560, 1440, SteamwovenStep.TwoThirds, true)]
    [DataRow(1920, 1080, SteamwovenStep.Half, true)]
    [DataRow(1280, 720, SteamwovenStep.Third, true)]
    [DataRow(2560, 1600, SteamwovenStep.One, false)]
    [DataRow(1920, 1200, SteamwovenStep.TwoThirds, false)]
    [DataRow(1366, 768, SteamwovenStep.Half, false)]
    [DataRow(3440, 1440, SteamwovenStep.TwoThirds, true)]
    [DataRow(1024, 768, SteamwovenStep.Half, false)]
    public void The_step_is_the_smallest_set_at_least_f_and_exact_only_at_a_set_s_own_scale(int width, int height, SteamwovenStep step, bool exact)
    {
        var layout = Plan(width, height).Layout;
        Assert.AreEqual(step, layout.Step);
        Assert.AreEqual(exact, layout.ExactStep);
    }

    [TestMethod]
    public void A_strip_is_the_art_in_the_column_s_strip_rectangle_at_the_reference_size()
    {
        var plan = Plan(3840, 2160);
        var set = Full(SteamwovenStep.One);
        var top = SteamwovenKitComposer.Strip(plan, set, AreaBarStrip.Top).Value!;
        Assert.AreEqual(plan.Column.TopStrip, top.Board.Rect);
        // The board is 150 px high at the step and the strip 148: not exact (the strip heights are the TRD's open exception).
        Assert.IsFalse(top.Board.Exact);
        var bottom = SteamwovenKitComposer.Strip(plan, set, AreaBarStrip.Bottom).Value!;
        Assert.AreEqual(plan.Column.BottomStrip, bottom.Board.Rect);
    }

    /// <summary>The set of the table's parts at the step with the four end caps beside them (72 master px wide, as the installed kit has them).</summary>
    private static SteamwovenKitSet WithCaps(SteamwovenStep step, int capMasterWidth = 72)
    {
        var full = Full(step);
        string[] caps = ["cap.top_strip_left", "cap.top_strip_right", "cap.bottom_strip_left", "cap.bottom_strip_right"];
        return SteamwovenKitSet.FromParts(step, "/kit/" + SteamwovenKitSet.FolderName(step), full.Ids.Select(id => full.TryGet(id, out var part) ? part : default)
            .Concat(caps.Select(id => new SteamwovenKitPart(id, SteamwovenGrid.BakedLength(capMasterWidth, step), SteamwovenGrid.BakedLength(id.Contains("top") ? 150 : 570, step)))));
    }

    /// <summary>ARC-UI-5347 (SWI-LAY-12): outside each end of a strip lies the end cap's soft shadow alone. It touches the strip, no device column of it samples the cap's brass (linear filtering included), and the strip itself is the same with the
    /// caps in the set and without them (then it has no shadow). 4:3 has no side and no shadow.</summary>
    [TestMethod]
    [DataRow(3840, 2160, SteamwovenStep.One)]
    [DataRow(2560, 1440, SteamwovenStep.TwoThirds)]
    [DataRow(1920, 1080, SteamwovenStep.Half)]
    [DataRow(1366, 768, SteamwovenStep.Half)]
    [DataRow(5120, 2880, SteamwovenStep.One)]
    [DataRow(1024, 768, SteamwovenStep.Half)]
    [DataRow(1040, 768, SteamwovenStep.Half)]
    [DataRow(1025, 768, SteamwovenStep.Half)]
    [DataRow(1026, 769, SteamwovenStep.Half)]
    public void A_strip_s_ends_have_the_cap_s_soft_shadow_and_none_of_its_brass(int width, int height, SteamwovenStep step)
    {
        var plan = Plan(width, height);
        var (without, with) = (Full(step), WithCaps(step));
        var bakedShadow = SteamwovenGrid.BakedLength(48, step);
        foreach (var (strip, rect, name) in new[] { (AreaBarStrip.Top, plan.Column.TopStrip, "top"), (AreaBarStrip.Bottom, plan.Column.BottomStrip, "bottom") })
        {
            var bare = SteamwovenKitComposer.Strip(plan, without, strip).Value!;
            Assert.AreEqual(rect, bare.Board.Clip);
            Assert.IsTrue(bare.Layers.All(layer => layer.Clip.X >= rect.X && layer.Clip.Right <= rect.Right));
            Assert.AreEqual(0, bare.Shadows.Count);
            var drawn = SteamwovenKitComposer.Strip(plan, with, strip).Value!;
            Assert.AreEqual(bare.Board, drawn.Board);
            CollectionAssert.AreEqual(bare.Layers.ToList(), drawn.Layers.ToList());
            if (width * 3 <= height * 4) { Assert.AreEqual(0, drawn.Shadows.Count); continue; }
            var expected = new[] { (Id: $"cap.{name}_strip_left", Margin: rect.X), (Id: $"cap.{name}_strip_right", Margin: width - rect.Right) }.Where(end => end.Margin > 0).ToArray();
            CollectionAssert.AreEqual(expected.Select(end => end.Id).ToArray(), drawn.Shadows.Select(shadow => shadow.PartId).ToArray());
            var left = drawn.Shadows.SingleOrDefault(shadow => shadow.PartId.EndsWith("_left", StringComparison.Ordinal));
            foreach (var shadow in drawn.Shadows)
            {
                if (shadow == left) Assert.AreEqual(rect.X, shadow.Clip.Right);
                else Assert.AreEqual(rect.Right, shadow.Clip.X);
                Assert.IsTrue(shadow.Clip.X >= 0 && shadow.Clip.Right <= width, $"{shadow.PartId}: {shadow.Clip}");
            }
            foreach (var shadow in drawn.Shadows)
            {
                Assert.AreEqual((rect.Y, rect.Height), (shadow.Clip.Y, shadow.Clip.Height));
                Assert.IsTrue(with.TryGet(shadow.PartId, out var cap));
                var scale = (double)cap.Width / shadow.Rect.Width;
                // The device column nearest the brass: its centre lies at least half a baked pixel inside the shadow, so the filter reads no brass; the next one would not.
                var inner = shadow == left ? (shadow.Clip.Right - 0.5 - shadow.Rect.X) * scale : cap.Width - (shadow.Clip.X + 0.5 - shadow.Rect.X) * scale;
                Assert.IsTrue(inner <= bakedShadow - 0.5 + 1e-9 && inner + scale > bakedShadow - 0.5, $"{shadow.PartId}: {inner} of {bakedShadow}");
            }
        }
    }

    [TestMethod]
    public void A_cap_of_another_width_gives_no_shadow_and_does_not_hold_the_strip_back()
    {
        var strip = SteamwovenKitComposer.Strip(Plan(1920, 1080), WithCaps(SteamwovenStep.Half, 120), AreaBarStrip.Top);
        Assert.IsTrue(strip.Complete);
        Assert.AreEqual(0, strip.Value!.Shadows.Count);
    }

    [TestMethod]
    [DataRow("board.inttop")]
    [DataRow("hardware.hud_top_clock")]
    public void A_strip_with_any_part_missing_is_not_drawn_from_the_kit_and_names_it(string missingPart)
    {
        var result = SteamwovenKitComposer.Strip(Plan(1920, 1080), Full(SteamwovenStep.Half, missingPart), AreaBarStrip.Top);
        Assert.IsFalse(result.Complete);
        CollectionAssert.Contains(result.Missing.ToList(), missingPart);
        // The other strip is whole.
        Assert.IsTrue(SteamwovenKitComposer.Strip(Plan(1920, 1080), Full(SteamwovenStep.Half, missingPart), AreaBarStrip.Bottom).Complete);
    }

    [TestMethod]
    public void A_strip_art_of_the_wrong_width_is_missing()
    {
        var narrow = SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [new("board.inttop", 1000, 75)]);
        var result = SteamwovenKitComposer.Strip(Plan(1920, 1080), narrow, AreaBarStrip.Top);
        Assert.IsFalse(result.Complete);
        Assert.IsTrue(result.Missing.Any(text => text.Contains("not 2880")));
    }

    [TestMethod]
    public void Hardware_layers_are_placed_by_master_position_with_rounded_edges_and_are_required()
    {
        var plan = Plan(1920, 1080);
        var table = new Dictionary<AreaBarStrip, SteamwovenKitStripSpec>
        {
            [AreaBarStrip.Top] = new("board.inttop", null, null, [new("hardware.socket", 300, 12)]),
        };
        var without = SteamwovenKitComposer.Strip(plan, Full(SteamwovenStep.Half), AreaBarStrip.Top, table);
        Assert.IsFalse(without.Complete);
        CollectionAssert.Contains(without.Missing.ToList(), "hardware.socket");
        var parts = Full(SteamwovenStep.Half).Ids.Select(id => Full(SteamwovenStep.Half).TryGet(id, out var p) ? p : default).Append(new SteamwovenKitPart("hardware.socket", 63, 63));
        var set = SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", parts);
        var layer = SteamwovenKitComposer.Strip(plan, set, AreaBarStrip.Top, table).Value!.Layers.Single();
        var strip = plan.Column.TopStrip;
        // f = 0.5: 300 master px is 150 device px from the strip's left, 12 is 6 from its top; the part is 126 master px = 63 device px: exact.
        Assert.AreEqual(new PixelRect(strip.X + 150, strip.Y + 6, 63, 63), layer.Rect);
        Assert.IsTrue(layer.Exact);
    }

    /// <summary>The four rings of the bottom strip stand where the original paints them, 0.68 right of and 0.29 below the middle of their button's 39-unit art, at every window size: they are not rounded to whole pixels. The dome goes with the
    /// ring; its signs are drawn at the original's places in the parts (SIGN_SHIFT of tools/steamwoven_ui/strips/strip_details.py). (ARC-UI-4226, ARC-UI-5939)</summary>
    [TestMethod]
    [DataRow(2560, 1440, SteamwovenStep.TwoThirds)]
    [DataRow(1920, 1080, SteamwovenStep.Half)]
    [DataRow(1366, 768, SteamwovenStep.Half)]
    [DataRow(1024, 768, SteamwovenStep.Third)]
    public void BottomStripRingsStandOnTheOriginalsRings(int width, int height, SteamwovenStep step)
    {
        (AreaBarButton Button, double X, double Y)[] buttons = [(AreaBarButton.Combat, 86, 16), (AreaBarButton.Skills, 693, 15), (AreaBarButton.Spells, 649, 53), (AreaBarButton.Schematics, 693, 98)];
        var plan = Plan(width, height);
        var composed = SteamwovenKitComposer.Strip(plan, Full(step), AreaBarStrip.Bottom).Value!;
        var rect = plan.Column.BottomStrip;
        var unit = (double)rect.Width / 800;
        var rings = composed.Layers.Where(layer => layer.PartId == "hardware.hud_ring").ToList();
        Assert.AreEqual(buttons.Length, rings.Count);
        foreach (var ((button, x, y), ring) in buttons.Zip(rings))
        {
            var place = ring.Place!.Value;
            var (ringX, ringY) = ((place.X + SteamwovenKitComposer.RingOpeningX / 198 * place.Width - rect.X) / unit, (place.Y + SteamwovenKitComposer.RingOpeningY / 192 * place.Height - rect.Y) / unit);
            Assert.AreEqual(x + 20.18, ringX, 0.05, $"{button} at {width}x{height}");
            Assert.AreEqual(y + 19.79, ringY, 0.05, $"{button} at {width}x{height}");
            Assert.IsTrue(Math.Abs(ring.Rect.X - place.X) <= 1 && Math.Abs(ring.Rect.Y - place.Y) <= 1, "the whole-pixel bounds are the same place");
            var face = SteamwovenKitComposer.RingedFace(composed, button)!.Value;
            Assert.AreEqual(ringX, (face.X + face.Side / 2 - rect.X) / unit, 0.001, "the dome is concentric with the ring");
            Assert.AreEqual(ringY, (face.Y + face.Side / 2 - rect.Y) / unit, 0.001, "the dome is concentric with the ring");
        }
        Assert.IsTrue(composed.Layers.All(layer => layer.Place is null == layer.PartId is not ("hardware.hud_ring" or SteamwovenKitTable.LampHousing)), "every other part stands on whole pixels");
    }

    /// <summary>The four rivets of the top strip, each its own part, stand with their middles on the original's at every size, on the play screen and on the menu screens. (ARC-UI-5885, ARC-UI-6168)</summary>
    [TestMethod]
    [DataRow(3840, 2160, SteamwovenStep.One)]
    [DataRow(2560, 1440, SteamwovenStep.TwoThirds)]
    [DataRow(1920, 1080, SteamwovenStep.Half)]
    [DataRow(1366, 768, SteamwovenStep.Half)]
    [DataRow(1024, 768, SteamwovenStep.Third)]
    public void TopStripRivetsStandOnTheOriginals(int width, int height, SteamwovenStep step)
    {
        (string Part, double X, double Y)[] rivets = [("hardware.hud_top_rivet_left", 240.2, 4.0), ("hardware.hud_top_rivet_shade", 222.0, 33.4), ("hardware.hud_top_rivet_right", 556.9, 4.2), ("hardware.hud_top_rivet", 574.3, 34.9)];
        var (plan, screen) = (Plan(width, height), Screen(width, height));
        var strip = plan.Column.TopStrip;
        var play = SteamwovenKitComposer.Strip(plan, Full(step), AreaBarStrip.Top).Value!.Layers;
        var menu = SteamwovenKitComposer.Screen(screen, Full(step), SteamwovenKitScreen.NewCharacter).Value!.Layers!;
        foreach (var (layers, x, y, unit) in new[] { (play, (double)strip.X, (double)strip.Y, strip.Width / 800.0), (menu, screen.Zone.X, screen.Zone.Y, screen.Factor) })
        {
            var laid = layers.Where(layer => SteamwovenKitTable.IsTopRivet(layer.PartId)).ToList();
            CollectionAssert.AreEqual(rivets.Select(rivet => rivet.Part).ToList(), laid.Select(layer => layer.PartId).ToList());
            foreach (var (rivet, draw) in rivets.Zip(laid))
            {
                var place = draw.Place!.Value;
                Assert.AreEqual(rivet.X, (place.X + SteamwovenKitComposer.TopRivetX / 30 * place.Width - x) / unit, 0.01, $"{rivet.Part} at {width}x{height}");
                Assert.AreEqual(rivet.Y, (place.Y + SteamwovenKitComposer.TopRivetY / 30 * place.Height - y) / unit, 0.01, $"{rivet.Part} at {width}x{height}");
                Assert.AreEqual(30 / 3.6, place.Width / unit, 0.01, "the size is the master's");
                Assert.IsTrue(Math.Abs(draw.Rect.X - place.X) <= 1 && Math.Abs(draw.Rect.Y - place.Y) <= 1, "the whole-pixel bounds are the same place");
            }
        }
    }

    /// <summary>The clock window's sky comes from the kit whole: the day and the night asked for while the set holds all nine pieces at their size, else none. (ARC-UI-5885)</summary>
    [TestMethod]
    public void ClockSkyIsTheKitsWholeOrNotAtAll()
    {
        CollectionAssert.AreEqual(Enumerable.Range(207, 9).ToList(), SteamwovenKitTable.ClockSky.Keys.Order().ToList());
        SteamwovenKitPart Piece(int art, int spare = 0) => new(SteamwovenKitTable.ClockSky[art].Part, SteamwovenGrid.BakedLength(SteamwovenKitTable.ClockSky[art].MasterWidth, SteamwovenStep.Half) + spare, SteamwovenGrid.BakedLength(102, SteamwovenStep.Half));
        SteamwovenKitSet Set(int without = 0, int wrong = 0) => SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", SteamwovenKitTable.ClockSky.Keys.Where(art => art != without).Select(art => Piece(art, art == wrong ? 1 : 0)));
        var sky = SteamwovenKitComposer.ClockSky(Set(), 212)!.Value;
        Assert.AreEqual(("gauge.clk_timestrip", "gauge.clk_moon5"), (sky.Day.Id, sky.Night.Id));
        Assert.IsNull(SteamwovenKitComposer.ClockSky(Set(without: 209), 212), "no kit day beside the pack's nights");
        Assert.IsNull(SteamwovenKitComposer.ClockSky(Set(wrong: 207), 212), "a piece of another size");
        Assert.IsNull(SteamwovenKitComposer.ClockSky(Set(), 207), "the day strip is no night");
    }

    /// <summary>ARC-UI-5407: the ten hotkey slot frames stand on their slots to half a device pixel, and a slot's icon (32 units from the slot's whole-pixel corner) covers the frame's opening from side to side: no strip of the well shows beside it.</summary>
    [TestMethod]
    [DataRow(3840, 2160, SteamwovenStep.One)]
    [DataRow(2560, 1440, SteamwovenStep.TwoThirds)]
    [DataRow(1920, 1080, SteamwovenStep.Half)]
    [DataRow(1366, 768, SteamwovenStep.Half)]
    [DataRow(1024, 768, SteamwovenStep.Third)]
    public void HotkeySlotFramesStandOnTheirSlots(int width, int height, SteamwovenStep step)
    {
        var plan = Plan(width, height);
        var composed = SteamwovenKitComposer.Strip(plan, Full(step), AreaBarStrip.Bottom).Value!;
        var rect = plan.Column.BottomStrip;
        var unit = (double)rect.Width / 800;
        var side = HotkeyBarRules.IconSize * unit;
        var frames = composed.Layers.Where(layer => layer.PartId == "hardware.hud_slot").Select(layer => layer.Rect).ToList();
        Assert.AreEqual(HotkeyBarRules.Entries, frames.Count);
        for (var i = 0; i < frames.Count; i++)
        {
            var (left, top) = (Math.Floor(rect.X + HotkeyBarRules.SlotX[i] * unit + 0.5), Math.Floor(rect.Y + HotkeyBarRules.SlotTop * unit + 0.5));
            var (openX, openY) = (frames[i].X + SteamwovenKitComposer.SlotOpeningX / 138 * frames[i].Width, frames[i].Y + SteamwovenKitComposer.SlotOpeningY / 144 * frames[i].Height);
            Assert.IsTrue(Math.Abs(openX - left - side / 2) <= 0.5 + 1e-6 && Math.Abs(openY - top - side / 2) <= 0.5 + 1e-6, $"frame {i} at {width}x{height}: ({openX - left - side / 2:F2}, {openY - top - side / 2:F2}) px off its slot");
            var (halfX, halfY) = (SteamwovenKitComposer.SlotOpeningWidth / 276 * frames[i].Width, SteamwovenKitComposer.SlotOpeningHeight / 288 * frames[i].Height);
            Assert.IsTrue(openX - halfX >= left && openX + halfX <= left + side, $"frame {i} at {width}x{height}: the opening {openX - halfX:F2}..{openX + halfX:F2} is wider than the icon {left:F2}..{left + side:F2}");
            // The opening is only 0.33 unit less high than the icon, so the rounding to whole pixels may leave a part of one pixel above or below it.
            Assert.IsTrue(openY - halfY >= top - 0.5 && openY + halfY <= top + side + 0.5, $"frame {i} at {width}x{height}: the opening {openY - halfY:F2}..{openY + halfY:F2} is higher than the icon {top:F2}..{top + side:F2}");
        }
    }

    /// <summary>ARC-UI-4390: the two rings of the top strip (Fate Points 157, 9 and Sleep 605, 9, art 137, 23 units) stand at the original's place to half a device pixel on each axis. ARC-UI-5869: they are square rasters (a round master stays round) and the
    /// button's face stands on the drawn ring exactly, at the ring's scale.</summary>
    [TestMethod]
    [DataRow(2560, 1440, SteamwovenStep.TwoThirds)]
    [DataRow(1920, 1080, SteamwovenStep.Half)]
    [DataRow(1024, 768, SteamwovenStep.Third)]
    [DataRow(1366, 768, SteamwovenStep.Half)]
    public void TopStripRingsStandOnTheirButtons(int width, int height, SteamwovenStep step)
    {
        (double X, double Y)[] buttons = [(157.0, 9.0), (605.0, 9.0)];
        var plan = Plan(width, height);
        var composed = SteamwovenKitComposer.Strip(plan, Full(step), AreaBarStrip.Top).Value!;
        var spec = SteamwovenKitTable.Strips[AreaBarStrip.Top].Layers;
        var rect = plan.Column.TopStrip;
        var unit = (double)rect.Width / 800;
        var rings = Enumerable.Range(0, spec.Count).Where(i => spec[i].Part == "hardware.hud_top_ring").ToList();
        Assert.AreEqual(buttons.Length, rings.Count);
        for (var k = 0; k < rings.Count; k++)
        {
            Assert.AreEqual(buttons[k], spec[rings[k]].Button, "ring " + k + " is anchored to its button");
            var draw = composed.Layers[rings[k]].Rect;
            var (openX, openY) = (draw.X + SteamwovenKitComposer.TopRingOpeningX / 108 * draw.Width, draw.Y + SteamwovenKitComposer.TopRingOpeningY / 108 * draw.Height);
            var (centreX, centreY) = (rect.X + buttons[k].X * unit + (SteamwovenKitComposer.TopRingButtonUnits / 2 + SteamwovenKitComposer.TopRingDiscShiftX) * unit, rect.Y + buttons[k].Y * unit + (SteamwovenKitComposer.TopRingButtonUnits / 2 + SteamwovenKitComposer.TopRingDiscShiftY) * unit);   // the dark disc of the plate, not its alpha circle
            Assert.IsTrue(Math.Abs(openX - centreX) <= 0.5 + 1e-6 && Math.Abs(openY - centreY) <= 0.5 + 1e-6, $"ring {k} at {width}x{height}: ({openX - centreX:F2}, {openY - centreY:F2}) px off its button");
            Assert.AreEqual(draw.Width, draw.Height, $"ring {k} at {width}x{height} is round");
            var face = SteamwovenKitComposer.RingedFace(composed, k == 0 ? AreaBarButton.FatePoints : AreaBarButton.Sleep)!.Value;
            Assert.AreEqual(openX, face.X + face.Side / 2, 1e-9, $"ring {k} at {width}x{height}: the face across");
            Assert.AreEqual(openY, face.Y + face.Side / 2, 1e-9, $"ring {k} at {width}x{height}: the face down");
            Assert.AreEqual(draw.Width * 84 / 108.0, face.Side, 1e-9, $"ring {k} at {width}x{height}: one scale");
        }
        Assert.IsNull(SteamwovenKitComposer.RingedFace(composed, AreaBarButton.Character), "a square button has no ring");
        Assert.IsNull(SteamwovenKitComposer.RingedFace(null, AreaBarButton.Sleep), "no kit strip, no ring");
    }

    /// <summary>ARC-UI-5869: every ring the bars anchor to a button keeps its master's proportions at every size (the edges rounded one by one made 38 x 39 px of a round ring).</summary>
    [TestMethod]
    [DataRow(2560, 1440, SteamwovenStep.TwoThirds)]
    [DataRow(1920, 1080, SteamwovenStep.Half)]
    [DataRow(1366, 768, SteamwovenStep.Half)]
    [DataRow(1024, 768, SteamwovenStep.Third)]
    public void AnchoredRingsHaveOneSize(int width, int height, SteamwovenStep step)
    {
        var plan = Plan(width, height);
        foreach (var strip in new[] { AreaBarStrip.Top, AreaBarStrip.Bottom })
        {
            var layers = SteamwovenKitTable.Strips[strip].Layers;
            var drawn = SteamwovenKitComposer.Strip(plan, Full(step), strip).Value!.Layers;
            foreach (var group in Enumerable.Range(0, layers.Count).Where(i => layers[i].Button is not null).GroupBy(i => layers[i].Part))
                Assert.AreEqual(1, group.Select(i => (drawn[i].Rect.Width, drawn[i].Rect.Height)).Distinct().Count(), $"{group.Key} at {width}x{height}");
        }
    }

    /// <summary>ARC-UI-4391: the two rings of the bottom strip of the two-strip screens (Back, art 323 at 69, 55 and Next, art 321 at 675, 55 units from the strip's corner, 61 units) stand on the visible dome of their buttons to half a device pixel on
    /// each axis: the dome is up and left of the art's middle by the layer's Disc (units); the art is drawn at its unsnapped place.</summary>
    [TestMethod]
    [DataRow(2560, 1440, SteamwovenStep.TwoThirds)]
    [DataRow(1920, 1080, SteamwovenStep.Half)]
    [DataRow(1024, 768, SteamwovenStep.Third)]
    public void TwoStripScreenRingsStandOnTheDomeOfTheirButtons(int width, int height, SteamwovenStep step)
    {
        (double X, double Y)[] buttons = [(69.0, 55.0), (675.0, 55.0)];       // Back 323, Next 321
        (double X, double Y)[] discs = [(-2.00, -2.45), (-2.00, -2.45)];
        var plan = Screen(width, height);
        var composed = SteamwovenKitComposer.Screen(plan, Full(step), SteamwovenKitScreen.NewCharacter).Value!;
        var spec = SteamwovenKitTable.MenuBottomLayers;
        var rings = Enumerable.Range(0, spec.Count).Where(i => spec[i].Part == "hardware.menu_ring").ToList();
        Assert.AreEqual(buttons.Length, rings.Count);
        var drawn = composed.Layers!.Where(layer => layer.PartId == "hardware.menu_ring").OrderBy(layer => layer.Rect.X).ToList();
        var zone = plan.Zone;
        var unit = plan.Factor;
        for (var k = 0; k < rings.Count; k++)
        {
            Assert.AreEqual(buttons[k], spec[rings[k]].Button, "ring " + k + " is anchored to its button");
            Assert.AreEqual(discs[k], spec[rings[k]].Disc, "ring " + k + " is centred on the dome of its button");
            var draw = drawn[k].Rect;
            var (openX, openY) = (draw.X + SteamwovenKitComposer.MenuRingOpeningX / 258 * draw.Width, draw.Y + SteamwovenKitComposer.MenuRingOpeningY / 258 * draw.Height);
            var (domeX, domeY) = (zone.X + (buttons[k].X + SteamwovenKitComposer.MenuRingButtonUnits / 2 + discs[k].X) * unit,
                zone.Y + (SteamwovenKitTable.TwoStripBodyBottomUnits + buttons[k].Y + SteamwovenKitComposer.MenuRingButtonUnits / 2 + discs[k].Y) * unit);
            Assert.IsTrue(Math.Abs(openX - domeX) <= 0.5 + 1e-6 && Math.Abs(openY - domeY) <= 0.5 + 1e-6, $"ring {k} at {width}x{height}: ({openX - domeX:F2}, {openY - domeY:F2}) px off the dome of its button");
        }
    }

    [TestMethod]
    [DataRow(3840, 2160, SteamwovenStep.One)]
    [DataRow(1920, 1080, SteamwovenStep.Half)]
    [DataRow(2560, 1440, SteamwovenStep.TwoThirds)]
    [DataRow(1280, 720, SteamwovenStep.Third)]
    public void A_two_part_window_background_is_exactly_the_zone_split_at_1290_master_px(int width, int height, SteamwovenStep step)
    {
        var plan = Plan(width, height);
        var zone = SteamwovenWindowZone.ZoneOf(plan);
        var pieces = SteamwovenKitComposer.Background(plan, Full(step), SteamwovenKitWindow.Inventory).Value!;
        Assert.AreEqual(2, pieces.Count);
        Assert.AreEqual(zone.X, pieces[0].Rect.X);
        Assert.AreEqual(zone.Right, pieces[1].Rect.Right);
        Assert.AreEqual(pieces[0].Rect.Right, pieces[1].Rect.X, "the pieces share the split");
        Assert.AreEqual(zone.Y, pieces[0].Rect.Y); Assert.AreEqual(zone.Bottom, pieces[0].Rect.Bottom);
        Assert.AreEqual(zone.X + (new Ratio(1290) * plan.Layout.Scale).RoundHalfUp(), pieces[0].Rect.Right);
        // At the exact scale the baked pieces are the device pixels.
        if (plan.Layout.ExactStep) Assert.IsTrue(pieces.All(piece => piece.Exact), "exact at the set's own scale");
    }

    [TestMethod]
    public void A_one_piece_window_fills_the_zone_and_a_window_with_a_missing_or_wrong_sized_piece_has_no_kit_background()
    {
        var plan = Plan(1920, 1080);
        var zone = SteamwovenWindowZone.ZoneOf(plan);
        var whole = SteamwovenKitComposer.Background(plan, Full(SteamwovenStep.Half), SteamwovenKitWindow.Character).Value!.Single();
        Assert.AreEqual(zone, whole.Rect);
        var missing = SteamwovenKitComposer.Background(plan, Full(SteamwovenStep.Half, "backdrop.inventor"), SteamwovenKitWindow.Inventory);
        Assert.IsFalse(missing.Complete);
        CollectionAssert.Contains(missing.Missing.ToList(), "backdrop.inventor");
        var wrong = SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [new("backdrop.char_maint", 1440, 700)]);
        Assert.IsTrue(SteamwovenKitComposer.Background(plan, wrong, SteamwovenKitWindow.Character).Missing.Single().Contains("wrong size"));
    }

    [TestMethod]
    public void The_map_view_the_continent_view_and_the_town_map_are_one_window_of_the_kit()
    {
        // ARC-UI-3036 (census G12 to G14): the three views of the map window are interface mode 5 (WorldMap, AreaWorldMapKind Map, Continent and Town are kinds inside it), so one kit window serves all of them.
        Assert.AreEqual(SteamwovenKitWindow.WorldMap, SteamwovenKitComposer.WindowOf(InterfaceMode.WorldMap));
        Assert.AreEqual(SteamwovenKitWindow.WorldMap, SteamwovenKitComposer.WindowOf([InterfaceMode.WorldMap]));
        Assert.AreEqual(SteamwovenKitWindow.WorldMap, SteamwovenKitComposer.WindowOf([InterfaceMode.Game, InterfaceMode.WorldMap]));
        Assert.AreEqual(SteamwovenBackdropFamily.WorldMap, SteamwovenBackdrops.FamilyOf(InterfaceMode.WorldMap));
        // A dialog over the map (a script opens one while the map is up) takes the window's background away with it.
        Assert.IsNull(SteamwovenKitComposer.WindowOf([InterfaceMode.WorldMap, InterfaceMode.Dialog]));
        var spec = SteamwovenKitTable.Windows[SteamwovenKitWindow.WorldMap];
        CollectionAssert.AreEqual(new[] { ("backdrop.mapmain", 2880) }, spec.Pieces.ToArray());
        // The part and its art are the census rows of kit.json (G12 to G14, art 138).
        var kit = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(FindKit())).RootElement;
        var part = kit.GetProperty("parts").EnumerateArray().Single(p => p.GetProperty("id").GetString() == "backdrop.mapmain");
        CollectionAssert.AreEqual(new[] { "G12", "G13", "G14" }, part.GetProperty("used_by").EnumerateArray().Select(u => u.GetString()).ToArray());
        CollectionAssert.AreEqual(new[] { "138" }, part.GetProperty("source_arts").EnumerateArray().Select(u => u.GetString()).ToArray());
    }

    [TestMethod]
    public void Every_covered_window_adds_up_to_the_composition_width()
    {
        foreach (var (window, spec) in SteamwovenKitTable.Windows)
            Assert.AreEqual(SteamwovenKitTable.CompositionMasterWidth, spec.Pieces.Sum(piece => piece.MasterWidth), window.ToString());
    }

    [TestMethod]
    public void The_window_of_a_stack_is_the_nearest_covered_window_and_others_have_none()
    {
        Assert.AreEqual(SteamwovenKitWindow.Inventory, SteamwovenKitComposer.WindowOf([InterfaceMode.Inventory]));
        Assert.AreEqual(SteamwovenKitWindow.Logbook, SteamwovenKitComposer.WindowOf([InterfaceMode.Logbook]));
        Assert.AreEqual(SteamwovenKitWindow.Inventory, SteamwovenKitComposer.WindowOf([InterfaceMode.InventoryKind5]));
        Assert.AreEqual(SteamwovenKitWindow.Inventory, SteamwovenKitComposer.WindowOf([InterfaceMode.Inventory, InterfaceMode.InventoryKind6]));
        // ARC-UI-3032: the loot, steal and See Contents windows (census G02, G04) have a kit background of their own, over an inventory too; the barter window (ARC-UI-3033) has its own two, picked by the frame's state in the other overload.
        Assert.AreEqual(SteamwovenKitWindow.Loot, SteamwovenKitComposer.WindowOf([InterfaceMode.Loot]));
        Assert.AreEqual(SteamwovenKitWindow.Loot, SteamwovenKitComposer.WindowOf([InterfaceMode.Inventory, InterfaceMode.Steal]));
        Assert.AreEqual(SteamwovenKitWindow.Loot, SteamwovenKitComposer.WindowOf([InterfaceMode.Loot, InterfaceMode.QuantityPicker]));
        Assert.AreEqual(SteamwovenKitWindow.Barter, SteamwovenKitComposer.WindowOf([InterfaceMode.Inventory, InterfaceMode.Barter]));
        Assert.IsNull(SteamwovenKitComposer.WindowOf([InterfaceMode.Loot, InterfaceMode.Dialog]));
        Assert.IsNull(SteamwovenKitComposer.WindowOf([InterfaceMode.Inventory, InterfaceMode.Dialog]));
        Assert.IsNull(SteamwovenKitComposer.WindowOf([]));
    }

    [TestMethod]
    [DataRow(3840, 2160, SteamwovenStep.One)]
    [DataRow(1920, 1080, SteamwovenStep.Half)]
    [DataRow(1280, 720, SteamwovenStep.Third)]
    public void The_barter_window_is_the_merchant_s_side_and_the_inventory_split_at_1290_and_its_follower_variant_swaps_only_the_left_piece(int width, int height, SteamwovenStep step)
    {
        // ARC-UI-3033 (G03).
        var plan = Plan(width, height);
        var zone = SteamwovenWindowZone.ZoneOf(plan);
        var plain = SteamwovenKitComposer.Background(plan, Full(step), SteamwovenKitWindow.Barter).Value!;
        CollectionAssert.AreEqual(new[] { "backdrop.barter", "backdrop.inventor" }, plain.Select(draw => draw.PartId).ToList());
        Assert.AreEqual(zone.X, plain[0].Rect.X);
        Assert.AreEqual(zone.Right, plain[1].Rect.Right);
        Assert.AreEqual(plain[0].Rect.Right, plain[1].Rect.X, "the pieces share the split");
        Assert.AreEqual(zone.X + (new Ratio(1290) * plan.Layout.Scale).RoundHalfUp(), plain[0].Rect.Right);
        var follower = SteamwovenKitComposer.Background(plan, Full(step), SteamwovenKitWindow.BarterFollower).Value!;
        CollectionAssert.AreEqual(new[] { "backdrop.barter_follower", "backdrop.inventor" }, follower.Select(draw => draw.PartId).ToList());
        Assert.AreEqual(plain[0].Rect, follower[0].Rect);
        Assert.AreEqual(plain[1].Rect, follower[1].Rect);
    }

    [TestMethod]
    public void A_barter_window_with_a_missing_piece_has_no_kit_background_and_the_other_variant_is_not_held_back()
    {
        var plan = Plan(1920, 1080);
        var noFollower = Full(SteamwovenStep.Half, "backdrop.barter_follower");
        Assert.IsFalse(SteamwovenKitComposer.Background(plan, noFollower, SteamwovenKitWindow.BarterFollower).Complete);
        CollectionAssert.Contains(SteamwovenKitComposer.Background(plan, noFollower, SteamwovenKitWindow.BarterFollower).Missing.ToList(), "backdrop.barter_follower");
        Assert.IsTrue(SteamwovenKitComposer.Background(plan, noFollower, SteamwovenKitWindow.Barter).Complete);
        // The hero's inventory piece is shared with the inventory window: without it neither window has a kit background.
        var noInventor = Full(SteamwovenStep.Half, "backdrop.inventor");
        Assert.IsFalse(SteamwovenKitComposer.Background(plan, noInventor, SteamwovenKitWindow.Barter).Complete);
        Assert.IsFalse(SteamwovenKitComposer.Background(plan, noInventor, SteamwovenKitWindow.BarterFollower).Complete);
        var wrong = SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [new("backdrop.barter", 645, 700), new("backdrop.inventor", 795, 720)]);
        Assert.IsTrue(SteamwovenKitComposer.Background(plan, wrong, SteamwovenKitWindow.Barter).Missing.Single().Contains("wrong size"));
    }

    [TestMethod]
    public void The_barter_window_is_the_plain_or_follower_variant_by_the_merchant_s_art_and_none_out_of_the_zone()
    {
        // ARC-UI-3033: mode 1; art 825 (the follower's cycle buttons) picks the follower variant; a frame out of the window zone (docked in the opening shop, or the diagnostic look) has none.
        Assert.AreEqual(SteamwovenKitWindow.Barter, SteamwovenKitComposer.WindowOf([InterfaceMode.Barter]));
        Assert.AreEqual(SteamwovenKitWindow.Barter, SteamwovenKitComposer.WindowOf([InterfaceMode.Inventory, InterfaceMode.Barter], new(AreaBarterArtLayout.BarterArt, true)));
        Assert.AreEqual(SteamwovenKitWindow.BarterFollower, SteamwovenKitComposer.WindowOf([InterfaceMode.Dialog, InterfaceMode.Barter], new(AreaBarterArtLayout.FollowerArt, true)));
        Assert.IsNull(SteamwovenKitComposer.WindowOf([InterfaceMode.Barter], new(AreaBarterArtLayout.BarterArt, false)));
        Assert.IsNull(SteamwovenKitComposer.WindowOf([InterfaceMode.Barter], new(AreaBarterArtLayout.FollowerArt, false)));
        // A dialog on top of the barter window, or the loot window over it, has none; the barter window over a loot window has its own.
        Assert.IsNull(SteamwovenKitComposer.WindowOf([InterfaceMode.Barter, InterfaceMode.Dialog], new(AreaBarterArtLayout.BarterArt, true)));
        Assert.AreEqual(SteamwovenKitWindow.Barter, SteamwovenKitComposer.WindowOf([InterfaceMode.Loot, InterfaceMode.Barter], new(AreaBarterArtLayout.BarterArt, true)));
        // The state does not touch the other windows.
        Assert.AreEqual(SteamwovenKitWindow.Inventory, SteamwovenKitComposer.WindowOf([InterfaceMode.Inventory], new(AreaBarterArtLayout.FollowerArt, true)));
    }

    [TestMethod]
    public void A_barter_overlay_is_the_part_at_its_size_at_the_step_and_has_unit_sizes_from_the_master_size()
    {
        // ARC-UI-3033: the merchant's doll 1290 x 876 and the hero's doll cover 1230 x 1440 master px; a unit is 3.6 master px.
        var set = Full(SteamwovenStep.Half);
        Assert.IsNotNull(SteamwovenKitComposer.Overlay(set, SteamwovenKitTable.BarterDoll));
        Assert.IsNotNull(SteamwovenKitComposer.Overlay(set, SteamwovenKitTable.HeroDollCover));
        Assert.IsNull(SteamwovenKitComposer.Overlay(Full(SteamwovenStep.Half, "backdrop.barter_pd"), SteamwovenKitTable.BarterDoll));
        Assert.IsNotNull(SteamwovenKitComposer.Overlay(Full(SteamwovenStep.Half, "backdrop.barter_pd"), SteamwovenKitTable.HeroDollCover), "an overlay does not hold the other back");
        var wrong = SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [new("backdrop.barter_pd", 645, 400)]);
        Assert.IsNull(SteamwovenKitComposer.Overlay(wrong, SteamwovenKitTable.BarterDoll));
        Assert.AreEqual(1290 / 3.6, SteamwovenKitTable.BarterDoll.UnitWidth, 1e-9);
        Assert.AreEqual(400.0, SteamwovenKitTable.HeroDollCover.UnitHeight, 1e-9);
        CollectionAssert.AreEqual(new[] { "backdrop.barter_pd", "backdrop.pd_cover4inven" }, SteamwovenKitTable.OverlaysOf(SteamwovenKitWindow.Barter).Select(overlay => overlay.Part).ToList());
        CollectionAssert.AreEqual(SteamwovenKitTable.OverlaysOf(SteamwovenKitWindow.Barter).ToList(), SteamwovenKitTable.OverlaysOf(SteamwovenKitWindow.BarterFollower).ToList());
        Assert.AreEqual(0, SteamwovenKitTable.OverlaysOf(SteamwovenKitWindow.Inventory).Count);
    }

    [TestMethod]
    [DataRow(3840, 2160, SteamwovenStep.One)]
    [DataRow(1920, 1080, SteamwovenStep.Half)]
    [DataRow(1280, 1024, SteamwovenStep.Third)]
    public void The_loot_background_is_the_loot_part_left_and_the_inventory_part_right_tiling_the_zone(int width, int height, SteamwovenStep step)
    {
        var plan = Plan(width, height);
        var zone = SteamwovenWindowZone.ZoneOf(plan);
        var result = SteamwovenKitComposer.Background(plan, Full(step), SteamwovenKitWindow.Loot);
        var pieces = result.Value!;
        CollectionAssert.AreEqual(new[] { "backdrop.loot", "backdrop.inventor" }, pieces.Select(piece => piece.PartId).ToArray());
        Assert.AreEqual(zone.X, pieces[0].Rect.X); Assert.AreEqual(zone.Right, pieces[1].Rect.Right);
        Assert.AreEqual(pieces[0].Rect.Right, pieces[1].Rect.X, "no gap at the split");
        Assert.AreEqual(zone.X + (new Ratio(1290) * plan.Layout.Scale).RoundHalfUp(), pieces[0].Rect.Right);
        Assert.IsTrue(pieces.All(piece => piece.Rect.Y == zone.Y && piece.Rect.Bottom == zone.Bottom));
        // The right half is the inventory's, one part for both windows.
        Assert.AreEqual("backdrop.inventor", SteamwovenKitComposer.Background(plan, Full(step), SteamwovenKitWindow.Inventory).Value![1].PartId);
    }

    [TestMethod]
    public void A_loot_background_with_a_missing_or_wrong_sized_piece_is_missing_whole_and_the_inventory_is_not_held_back()
    {
        var plan = Plan(1920, 1080);
        var noLoot = SteamwovenKitComposer.Background(plan, Full(SteamwovenStep.Half, "backdrop.loot"), SteamwovenKitWindow.Loot);
        Assert.IsFalse(noLoot.Complete);
        CollectionAssert.Contains(noLoot.Missing.ToList(), "backdrop.loot");
        Assert.IsTrue(SteamwovenKitComposer.Background(plan, Full(SteamwovenStep.Half, "backdrop.loot"), SteamwovenKitWindow.Inventory).Complete);
        var wrong = SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [new("backdrop.loot", 400, 700), new("backdrop.inventor", 795, 720)]);
        Assert.IsTrue(SteamwovenKitComposer.Background(plan, wrong, SteamwovenKitWindow.Loot).Missing.Single().Contains("wrong size"));
    }

    [TestMethod]
    public void The_loot_window_draws_no_background_art_over_a_kit_background_and_both_of_them_without()
    {
        CollectionAssert.AreEqual(new[] { 234, 221 }, SteamwovenKitComposer.LootBackgroundArts(false).ToArray());
        Assert.AreEqual(0, SteamwovenKitComposer.LootBackgroundArts(true).Count);
    }

    [TestMethod]
    public void A_doll_cover_is_the_kit_part_of_the_table_size_and_the_original_art_stays_without_it()
    {
        SteamwovenKitSet With(SteamwovenStep step, params (string Id, int Width, int Height)[] parts) =>
            SteamwovenKitSet.FromParts(step, "/kit/" + SteamwovenKitSet.FolderName(step), parts.Select(part => new SteamwovenKitPart(part.Id, SteamwovenGrid.BakedLength(part.Width, step), SteamwovenGrid.BakedLength(part.Height, step))));
        var set = With(SteamwovenStep.Half, ("backdrop.loot_pd", 1290, 960), ("backdrop.pd_cover4inven", 1230, 1440));
        Assert.AreEqual("backdrop.loot_pd", SteamwovenKitComposer.Cover(set, 349)?.Id);
        Assert.AreEqual("backdrop.pd_cover4inven", SteamwovenKitComposer.Cover(set, 341)?.Id);
        Assert.IsNull(SteamwovenKitComposer.Cover(With(SteamwovenStep.Half, ("backdrop.pd_cover4inven", 1230, 1440)), 349), "a missing cover");
        Assert.IsNull(SteamwovenKitComposer.Cover(With(SteamwovenStep.Half, ("backdrop.loot_pd", 1290, 1440)), 349), "a wrong sized cover");
        Assert.IsNull(SteamwovenKitComposer.Cover(set, 234), "an art that has no cover");
        // The covers are sized in original units from their master size (2880 over 800 units): 358.3 x 266.7 and 341.7 x 400.
        var (w, h) = SteamwovenKitComposer.CoverUnits(SteamwovenKitTable.Covers[349]);
        Assert.AreEqual(358.33, w, .01); Assert.AreEqual(266.67, h, .01);
        Assert.AreEqual(400.0, SteamwovenKitComposer.CoverUnits(SteamwovenKitTable.Covers[341]).Height, .001);
        // A set at another step holds the cover at that step's size.
        Assert.IsNotNull(SteamwovenKitComposer.Cover(With(SteamwovenStep.Third, ("backdrop.loot_pd", 1290, 960)), 349));
    }

    [TestMethod]
    public void The_hero_s_sheet_and_the_NPC_sheet_of_a_dialog_are_one_window_with_the_kit_s_character_background()
    {
        // ARC-UI-3035 AC1 (census G10): the NPC sheet of a dialog opens as the sheet's interface mode (the viewer's OpenNpcSheet is the window of mode Character, read-only), so it is the kit's character window like the hero's sheet.
        Assert.AreEqual(SteamwovenKitWindow.Character, SteamwovenKitComposer.WindowOf(InterfaceMode.Character));
        Assert.AreEqual(SteamwovenKitWindow.Character, SteamwovenKitComposer.WindowOf([InterfaceMode.Character]));
        Assert.AreEqual(SteamwovenKitWindow.Character, SteamwovenKitComposer.WindowOf([InterfaceMode.Game, InterfaceMode.Character]));
        // A dialog left under the sheet does not hide the window; a dialog over it does (the world stays in view, no kit background).
        Assert.AreEqual(SteamwovenKitWindow.Character, SteamwovenKitComposer.WindowOf([InterfaceMode.Dialog, InterfaceMode.Character]));
        Assert.IsNull(SteamwovenKitComposer.WindowOf([InterfaceMode.Character, InterfaceMode.Dialog]));
        CollectionAssert.AreEqual(new[] { "backdrop.char_maint" }, SteamwovenKitTable.Windows[SteamwovenKitWindow.Character].Pieces.Select(piece => piece.Part).ToArray());
    }

    [TestMethod]
    public void The_logbook_has_a_kit_sheet_for_its_page_frame_and_only_three_windows_have_sheets()
    {
        // ARC-UI-2930: art 261, 561 x 355 units at the book's cover, on the 6 px master grid.
        var (art, sheet) = SteamwovenKitTable.LogbookSheets.Single();
        Assert.AreEqual((AreaLogbookArtLayout.PageArt, "sheet.book_quests"), (art, sheet.Part));
        Assert.AreEqual(561 * 3.6, sheet.MasterWidth, 3);
        Assert.AreEqual(355 * 3.6, sheet.MasterHeight, 3);
        Assert.AreEqual((0, 0), (sheet.MasterWidth % 6, sheet.MasterHeight % 6));
        foreach (var window in Enum.GetValues<SteamwovenKitWindow>())
            CollectionAssert.AreEquivalent(window switch { SteamwovenKitWindow.Character => new[] { 29, 30, 31, 567 }, SteamwovenKitWindow.Logbook => new[] { 261 }, SteamwovenKitWindow.Reading => new[] { 477, 487, 489, 491, 566, 626, 633, 763, 764, 788, 803, 806, 816, 817, 829 }, _ => Array.Empty<int>() },
                SteamwovenKitTable.SheetsOf(window).Keys.ToArray(), window.ToString());
        var full = Full(SteamwovenStep.TwoThirds);
        Assert.AreEqual("sheet.book_quests", SteamwovenKitComposer.Sheet(full, 261)?.Id);
        Assert.IsNull(SteamwovenKitComposer.Sheet(Full(SteamwovenStep.TwoThirds, "sheet.book_quests"), 261), "a set without the frame leaves the art");
        Assert.IsNull(SteamwovenKitComposer.Sheet(full, 262));
    }

    [TestMethod]
    public void The_reading_window_has_a_kit_sheet_for_every_paper_and_opened_picture_and_its_right_part()
    {
        // ARC-UI-3034 (census G16): one sheet of the desk's own size for each background art the window shows, the six papers and the nine pictures the game opens, at the parts' place (unit 132 is master px 474 of the side bar, within the half unit the two pieces round to).
        var pictures = new Dictionary<int, string>
        {
            [566] = "sheet.tarantsewer", [626] = "sheet.tarantmap", [763] = "sheet.saltysmap", [764] = "sheet.tollosmap", [788] = "sheet.tullamural",
            [803] = "sheet.mazzerinsmystery", [806] = "sheet.musicboxmap", [816] = "sheet.bloodstone", [829] = "sheet.vorman",
        };
        CollectionAssert.AreEquivalent(AreaReadingArtLayout.BackgroundArts.Concat(pictures.Keys).ToArray(), SteamwovenKitTable.ReadingSheets.Keys.ToArray());
        foreach (var (art, id) in pictures) Assert.AreEqual(id, SteamwovenKitTable.ReadingSheets[art].Part);
        var parts = KitManifest().GetProperty("parts").EnumerateArray().ToDictionary(part => part.GetProperty("id").GetString()!);
        foreach (var (art, sheet) in SteamwovenKitTable.ReadingSheets) Assert.AreEqual(art.ToString(System.Globalization.CultureInfo.InvariantCulture), parts[sheet.Part].GetProperty("source_arts")[0].GetString(), sheet.Part);
        CollectionAssert.AreEqual(new[] { ("backdrop.writensidebar", 474), ("backdrop.readingdesk", 2406) }, SteamwovenKitTable.Windows[SteamwovenKitWindow.Reading].Pieces.ToArray());
        // A sheet starts at the desk's own first pixel (ARC-UI-5991), ends at the window's right edge and stands within half a unit of the original's art.
        var place = SteamwovenKitTable.ReadingSheetPlace;
        Assert.AreEqual(474, place.X * SteamwovenKitTable.MasterPerUnit, 1e-9);
        Assert.AreEqual((double)AreaReadingArtLayout.Window.Width, place.X + place.Width, 1e-9);
        Assert.AreEqual((0.0, 400.0), (place.Y, Math.Round(place.Height, 9)));
        Assert.AreEqual(AreaReadingArtLayout.BackgroundCorner.X, place.X, 0.5);
        foreach (var step in new[] { SteamwovenStep.One, SteamwovenStep.TwoThirds, SteamwovenStep.Half, SteamwovenStep.Third })
            foreach (var (art, sheet) in SteamwovenKitTable.ReadingSheets)
            {
                Assert.AreEqual((2406, 1440), (sheet.MasterWidth, sheet.MasterHeight), sheet.Part);
                Assert.AreEqual(sheet.Part, SteamwovenKitComposer.Sheet(Full(step), art)?.Id);
                Assert.IsNull(SteamwovenKitComposer.Sheet(Full(step, sheet.Part), art), sheet.Part);
            }
    }

    [TestMethod]
    public void The_reading_window_has_a_kit_background_only_under_a_paper_of_the_table()
    {
        InterfaceMode[] stack = [InterfaceMode.Game, InterfaceMode.Book];
        foreach (var art in AreaReadingArtLayout.BackgroundArts.Concat([566, 626, 788, 829])) Assert.AreEqual(SteamwovenKitWindow.Reading, SteamwovenKitComposer.WindowOf(stack, null, art), art.ToString());
        // A picture without a sheet (its art has the original's wood over the whole right part), the diagnostic look (no art): the window's own art whole.
        foreach (var art in new int?[] { null, 627, 687, 749, -1 }) Assert.IsNull(SteamwovenKitComposer.WindowOf(stack, null, art), art.ToString());
        Assert.IsNull(SteamwovenKitComposer.WindowOf([InterfaceMode.Book, InterfaceMode.Dialog], null, 477));
        // The other windows do not ask for a paper.
        Assert.AreEqual(SteamwovenKitWindow.Logbook, SteamwovenKitComposer.WindowOf([InterfaceMode.Logbook], null, null));
        // The two pieces tile the zone; a set without either has no background.
        var plan = Plan(2560, 1440);
        var zone = SteamwovenWindowZone.ZoneOf(plan);
        var draws = SteamwovenKitComposer.Background(plan, Full(plan.Layout.Step), SteamwovenKitWindow.Reading).Value!;
        Assert.AreEqual((zone.X, zone.Right, 2), (draws[0].Rect.X, draws[1].Rect.Right, draws.Count));
        Assert.AreEqual(draws[0].Rect.Right, draws[1].Rect.X);
        foreach (var gone in new[] { "backdrop.writensidebar", "backdrop.readingdesk" })
            Assert.IsNull(SteamwovenKitComposer.Background(plan, Full(plan.Layout.Step, gone), SteamwovenKitWindow.Reading).Value, gone);
    }

    [TestMethod]
    public void The_four_pages_have_a_kit_sheet_of_their_own_panel_size_and_the_page_arts_the_viewer_draws()
    {
        // ARC-UI-3035 AC2: the keys are the arts the page views draw as their own panels (29 skills, 30 tech, 31 spells, 567 schemes), at the panel's 235 x 325 units (3.6 master px each).
        CollectionAssert.AreEquivalent(new[] { AreaCharacterSheetPagesLayout.SkillsBackgroundArt, AreaCharacterSheetPagesLayout.TechBackgroundArt, AreaCharacterSheetSpellsLayout.BackgroundArt, AreaCharacterSheetSchemesLayout.BackgroundArt },
            SteamwovenKitTable.Sheets.Keys.ToArray());
        var (_, _, width, height) = AreaCharacterSheetArtLayout.Panel;
        foreach (var sheet in SteamwovenKitTable.Sheets.Values)
            Assert.AreEqual((width * 3.6, height * 3.6), ((double)sheet.MasterWidth, (double)sheet.MasterHeight), sheet.Part);
    }

    [TestMethod]
    [DataRow(29, "sheet.skills_window")]
    [DataRow(30, "sheet.disciplines_window")]
    [DataRow(31, "sheet.char_spells")]
    [DataRow(567, "sheet.scheme_rot")]
    public void A_page_takes_its_kit_sheet_only_when_the_set_has_it_at_the_table_s_size(int art, string id)
    {
        foreach (var step in new[] { SteamwovenStep.One, SteamwovenStep.Half, SteamwovenStep.Third })
        {
            Assert.AreEqual(id, SteamwovenKitComposer.Sheet(Full(step), art)?.Id);
            // Missing: the page keeps its own art.
            Assert.IsNull(SteamwovenKitComposer.Sheet(Full(step, id), art));
        }
        // Wrong size: the page keeps its own art.
        var wrong = SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [new(id, 100, 100)]);
        Assert.IsNull(SteamwovenKitComposer.Sheet(wrong, art));
        // An art that is no page panel has no sheet.
        Assert.IsNull(SteamwovenKitComposer.Sheet(Full(SteamwovenStep.Half), 22));
    }

    [TestMethod]
    public void A_plate_needs_the_composition_size_at_the_step()
    {
        Assert.IsNotNull(SteamwovenKitComposer.Plate(Full(SteamwovenStep.Half), 329));
        Assert.IsNull(SteamwovenKitComposer.Plate(Full(SteamwovenStep.Half, "backdrop.mainmenuback"), 329));
        Assert.IsNull(SteamwovenKitComposer.Plate(Full(SteamwovenStep.Half), 12345));
        var wrong = SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [new("backdrop.mainmenuback", 1440, 900)]);
        Assert.IsNull(SteamwovenKitComposer.Plate(wrong, 329));
    }

    [TestMethod]
    public void A_button_is_its_face_its_glyph_and_the_overlay_of_its_look_and_none_without_the_face()
    {
        var set = Full(SteamwovenStep.Half);
        static string[] Ids(IReadOnlyList<SteamwovenKitPart> layers) => [.. layers.Select(part => part.Id)];
        CollectionAssert.AreEqual(new[] { "plate.char_but", "glyph.char_but" }, Ids(SteamwovenKitComposer.ButtonLayers(set, 169, AreaBarButtonLook.Idle)));
        // The overlay of the look lies over the glyph (ARC-UI-3096).
        CollectionAssert.AreEqual(new[] { "plate.char_but", "glyph.char_but", "plate.char_but_hover" }, Ids(SteamwovenKitComposer.ButtonLayers(set, 169, AreaBarButtonLook.Hovered)));
        CollectionAssert.AreEqual(new[] { "plate.char_but", "glyph.char_but", "plate.char_but_pressed" }, Ids(SteamwovenKitComposer.ButtonLayers(set, 169, AreaBarButtonLook.Down)));
        // The lit face of a light button is its own part and takes its button's lit glyph (the lit art's own symbol, ARC-UI-2482).
        CollectionAssert.AreEqual(new[] { "state.char_on", "glyph.char_but_lit" }, Ids(SteamwovenKitComposer.ButtonLayers(set, 561, AreaBarButtonLook.Idle)));
        // Art 137 stands under two buttons with their own symbols: the glyph is told by the button, and none is drawn without it.
        CollectionAssert.AreEqual(new[] { "plate.lilgrnbut", "glyph.fate_but" }, Ids(SteamwovenKitComposer.ButtonLayers(set, 137, AreaBarButtonLook.Idle, AreaBarButton.FatePoints)));
        CollectionAssert.AreEqual(new[] { "plate.lilgrnbut", "glyph.sleep_but" }, Ids(SteamwovenKitComposer.ButtonLayers(set, 137, AreaBarButtonLook.Idle, AreaBarButton.Sleep)));
        Assert.AreEqual(0, SteamwovenKitComposer.ButtonLayers(set, 137, AreaBarButtonLook.Idle).Count);
        // No face (a button the kit has not made yet, or an art that is no button): the generated or legacy art stays.
        Assert.AreEqual(0, SteamwovenKitComposer.ButtonLayers(set, 472, AreaBarButtonLook.Idle).Count);
        Assert.AreEqual(0, SteamwovenKitComposer.ButtonLayers(set, 1, AreaBarButtonLook.Idle).Count);
        // An overlay of another size is not drawn.
        var odd = SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [new("plate.char_but", 60, 60), new("glyph.char_but", 60, 60), new("plate.char_but_hover", 30, 30)]);
        Assert.AreEqual(2, SteamwovenKitComposer.ButtonLayers(odd, 169, AreaBarButtonLook.Hovered).Count);
    }

    [TestMethod]
    public void The_round_faces_are_the_round_parts_art_for_art_and_each_has_its_own_plate()
    {
        // ARC-UI-3320: the sixteen college rings, the four skill groups and the eight disciplines; ARC-UI-3347: the twelve small ringed buttons; ARC-UI-5666, ARC-UI-5671: the four buttons of layers: together the arts of the round-part table, no more and no less, one plate each.
        CollectionAssert.AreEquivalent(AreaKitRoundParts.ArtNumbers.ToArray(), SteamwovenKitTable.RoundFaces.Keys.Concat(SteamwovenKitTable.RingFaces.Keys).Concat(SteamwovenKitTable.LayeredFaces.Keys).ToArray());
        Assert.AreEqual(28, SteamwovenKitTable.RoundFaces.Values.Distinct().Count());
        Assert.IsTrue(SteamwovenKitTable.RoundFaces.Values.All(id => id.StartsWith("plate.", StringComparison.Ordinal) && SteamwovenKitSet.ValidId(id)));
        // The names are those of #3204's manifest rows (a college is s_<college>, a school <name>_but).
        Assert.AreEqual("plate.s_conveyance", SteamwovenKitTable.RoundFaces[11]);
        Assert.AreEqual("plate.s_temporal", SteamwovenKitTable.RoundFaces[122]);
        Assert.AreEqual("plate.social_but", SteamwovenKitTable.RoundFaces[304]);
        Assert.AreEqual("plate.therapeutics_but", SteamwovenKitTable.RoundFaces[313]);
    }

    [TestMethod]
    public void The_skills_signs_and_the_options_arrows_are_their_plate_their_symbol_and_the_overlay_of_the_look()
    {
        // ARC-UI-5666 (#3323): the arts the views show and the names of their layers.
        CollectionAssert.AreEquivalent(new[] { AreaCharacterSheetPagesLayout.SkillPlusArt, AreaCharacterSheetPagesLayout.SkillMinusArt, AreaMenuArtLayout.LessArt, AreaMenuArtLayout.MoreArt }, SteamwovenKitTable.LayeredFaces.Keys.ToArray());
        static string[] Ids(IReadOnlyList<SteamwovenKitPart> layers) => [.. layers.Select(part => part.Id)];
        var manifest = System.IO.File.ReadAllText(FindKit());
        foreach (var (art, name) in SteamwovenKitTable.LayeredFaces)
        {
            var ids = SteamwovenKitTable.SheetButtonLayers(name);
            foreach (var id in new[] { ids.Plate, ids.Glyph, ids.Hover, ids.Pressed }) Assert.IsTrue(SteamwovenKitSet.ValidId(id) && manifest.Contains($"\"id\": \"{id}\""), id);
            SteamwovenKitPart[] whole = [new(ids.Plate, 51, 54), new(ids.Glyph, 51, 54), new(ids.Hover, 51, 54), new(ids.Pressed, 51, 54)];
            var set = SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", whole);
            CollectionAssert.AreEqual(new[] { ids.Plate, ids.Glyph }, Ids(SteamwovenKitComposer.LayeredFace(set, art, AreaBarButtonLook.Idle)));
            CollectionAssert.AreEqual(new[] { ids.Plate, ids.Glyph, ids.Hover }, Ids(SteamwovenKitComposer.LayeredFace(set, art, AreaBarButtonLook.Hovered)));
            CollectionAssert.AreEqual(new[] { ids.Plate, ids.Glyph, ids.Pressed }, Ids(SteamwovenKitComposer.LayeredFace(set, art, AreaBarButtonLook.Down)));
            // Without the plate or the symbol the art's own frame stays; a missing or odd overlay leaves the plate and the symbol.
            foreach (var gone in new[] { ids.Plate, ids.Glyph })
                Assert.AreEqual(0, SteamwovenKitComposer.LayeredFace(SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [.. whole.Where(part => part.Id != gone)]), art, AreaBarButtonLook.Down).Count, gone);
            Assert.AreEqual(0, SteamwovenKitComposer.LayeredFace(SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [whole[0], new(ids.Glyph, 30, 30)]), art, AreaBarButtonLook.Idle).Count);
            Assert.AreEqual(2, SteamwovenKitComposer.LayeredFace(SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [whole[0], whole[1], new(ids.Hover, 30, 30)]), art, AreaBarButtonLook.Hovered).Count);
            Assert.IsNull(SteamwovenKitComposer.RoundFace(set, art), "no full face per state");
        }
        Assert.AreEqual(0, SteamwovenKitComposer.LayeredFace(Full(SteamwovenStep.Half), 302, AreaBarButtonLook.Idle).Count);
    }

    [TestMethod]
    public void The_options_plates_and_arrows_are_the_kit_s_together_or_not_at_all()
    {
        // ARC-UI-5671: a set without any one of the ten parts, or with one of another size, keeps the old plates and the old arrows.
        SteamwovenKitPart[] whole = [new("hardware.optionmultichoice", 384, 102), new("hardware.optionslider", 384, 102),
            .. new[] { "sldrbutt_l_arrow", "sldrbutt_r_arrow" }.Select(SteamwovenKitTable.SheetButtonLayers).SelectMany(ids => new[] { ids.Plate, ids.Glyph, ids.Hover, ids.Pressed }).Select(id => new SteamwovenKitPart(id, 51, 54))];
        static bool Shown(IEnumerable<SteamwovenKitPart> parts) => SteamwovenKitComposer.OptionControls(SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [.. parts]));
        Assert.AreEqual(10, whole.Length);
        Assert.IsTrue(Shown(whole));
        foreach (var part in whole)
        {
            Assert.IsFalse(Shown(whole.Where(other => other.Id != part.Id)), "without " + part.Id);
            Assert.IsFalse(Shown(whole.Select(other => other.Id == part.Id ? other with { Width = 30, Height = 30 } : other)), "odd " + part.Id);
        }
        CollectionAssert.AreEqual(new[] { AreaOptionsControlLayout.Background(AreaOptionKind.List), AreaOptionsControlLayout.Background(AreaOptionKind.Slider) }, SteamwovenKitTable.OptionPlateArts.ToArray());
    }

    [TestMethod]
    public void The_schematic_windows_tabs_dome_and_wells_are_the_kit_s_together_or_not_at_all()
    {
        // ARC-UI-3352: a set without any one of the seven parts, or with a well of another size, keeps every art.
        SteamwovenKitPart[] whole = [new("plate.bgrn_but", 66, 66), new("plate.bgrn_but_pressed", 66, 66), new("plate.combinebutt", 93, 93), new("plate.combinebutt_pressed", 93, 93),
            .. Enumerable.Range(1, 3).Select(n => new SteamwovenKitPart($"picture.combineindicator{n}", 210, 39))];
        static bool Shown(IEnumerable<SteamwovenKitPart> parts) => SteamwovenKitComposer.SchematicControls(SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [.. parts]));
        Assert.IsTrue(Shown(whole));
        foreach (var part in whole)
        {
            Assert.IsFalse(Shown(whole.Where(other => other.Id != part.Id)), "without " + part.Id);
            if (part.Id.StartsWith("picture.", StringComparison.Ordinal) || part.Id.EndsWith("_pressed", StringComparison.Ordinal))
                Assert.IsFalse(Shown(whole.Select(other => other.Id == part.Id ? other with { Width = 30, Height = 30 } : other)), "odd " + part.Id);
        }
        CollectionAssert.AreEqual(new[] { 6, 357 }, SteamwovenKitTable.SchematicButtonArts.ToArray());
        CollectionAssert.AreEqual(new[] { 358, 359, 360 }, SteamwovenKitTable.SchematicWellArts.ToArray());
        // The cells of the two arrows keep both colours (owner 2026-11-26, #3269); the lamp and the buttons are sampled linearly.
        CollectionAssert.AreEqual(new[] { 359, 360 }, SteamwovenKitTable.SchematicWellArts.Where(SteamwovenKitTable.IsPointSampled).ToArray());
    }

    [TestMethod]
    public void The_menu_strip_buttons_are_round_parts_cut_on_the_originals_face_circle()
    {
        // ARC-UI-5203: plate.nextbut / plate.backbut are cut on the original's face circle (centre 28.50, 28.05 of 61 units); the rings stand on that dome, -2.00, -2.45 from the art's middle, for both buttons.
        foreach (var art in new[] { 321, 323 })
        {
            var part = AreaKitRoundParts.Of(art)!.Value;
            Assert.AreEqual((61, 61), (part.Width, part.Height));
            Assert.AreEqual(-2.00, part.Cx - part.Width / 2.0, 1e-6);
            Assert.AreEqual(-2.45, part.Cy - part.Height / 2.0, 1e-6);
            Assert.IsFalse(AreaKitRoundParts.IsSocketDome(art), "a face with its own outline, no socket shift");
            Assert.AreEqual((0f, 0f), AreaKitRoundParts.SocketShift(art, 69, 496));
        }
        Assert.AreEqual((-2.00, -2.45), SteamwovenKitTable.MenuBackDisc);
        Assert.AreEqual((-2.00, -2.45), SteamwovenKitTable.MenuNextDisc);
        var set = SteamwovenKitSet.FromParts(SteamwovenStep.TwoThirds, "/kit/x2-3", [new("plate.nextbut", 222, 222), new("plate.nextbut_pressed", 222, 222), new("plate.nextbut_hover", 222, 222), new("plate.backbut", 222, 222)]);
        CollectionAssert.AreEqual(new[] { "plate.nextbut", "plate.nextbut_pressed", "plate.nextbut_hover" }, SteamwovenKitComposer.RoundFace(set, 321)!.Parts.Select(part => part.Id).ToArray());
        Assert.IsNull(SteamwovenKitComposer.RoundFace(set, 323)!.Hover);
    }

    [TestMethod]
    public void The_ringed_buttons_are_the_plates_of_the_ring_kit_and_take_the_states_the_set_holds()
    {
        // ARC-UI-3347: the manifest rows of #3270 (tools/steamwoven_ui/controls/ring_kit.py), plate.<name> by art; the sheet's plus and minus are not among them (#3321 draws them into the sheet's sockets).
        // ARC-UI-5204 adds the world map's Travel 813 and compass 139, the weapon button 563 and Take all 808 (big_button_kit.py, #3271).
        CollectionAssert.AreEquivalent(new[] { 145, 146, 147, 148, 299, 338, 339, 340, 757, 758, 823, 824, 813, 139, 563, 808, 321, 323, 6, 357 }, SteamwovenKitTable.RingFaces.Keys.ToArray());
        // ARC-UI-3352: the schematic window's list tab 6 and assemble dome 357 (tools/steamwoven_ui/controls/ring_button_kit.py).
        Assert.AreEqual(("plate.bgrn_but", "plate.combinebutt"), (SteamwovenKitTable.RingFaces[6], SteamwovenKitTable.RingFaces[357]));
        Assert.AreEqual(12 + 4 + 2 + 2, SteamwovenKitTable.RingFaces.Values.Distinct().Count());
        Assert.AreEqual("plate.maptravelbut", SteamwovenKitTable.RingFaces[813]);
        Assert.AreEqual("plate.navbutton", SteamwovenKitTable.RingFaces[139]);
        Assert.AreEqual("plate.magickweapon_butt", SteamwovenKitTable.RingFaces[563]);
        Assert.AreEqual("plate.takeallbutt", SteamwovenKitTable.RingFaces[808]);
        // ARC-UI-5203: the menu strips' Next 321 and Back 323 (tools/steamwoven_ui/menus/big_button_kit.py).
        Assert.AreEqual("plate.nextbut", SteamwovenKitTable.RingFaces[321]);
        Assert.AreEqual("plate.backbut", SteamwovenKitTable.RingFaces[323]);
        Assert.IsTrue(SteamwovenKitTable.RingFaces.Values.All(id => id.StartsWith("plate.", StringComparison.Ordinal) && SteamwovenKitSet.ValidId(id)));
        Assert.AreEqual("plate.tiny_butt", SteamwovenKitTable.RingFaces[340]);
        Assert.AreEqual("plate.lil_cancel", SteamwovenKitTable.RingFaces[824]);
        var set = SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [new("plate.lil_accept", 51, 51), new("plate.lil_accept_pressed", 51, 51), new("plate.lil_accept_hover", 51, 51), new("plate.tiny_butt", 51, 48), new("plate.tiny_butt_pressed", 51, 48)]);
        var accept = SteamwovenKitComposer.RoundFace(set, 823)!;
        CollectionAssert.AreEqual(new[] { "plate.lil_accept", "plate.lil_accept_pressed", "plate.lil_accept_hover" }, accept.Parts.Select(part => part.Id).ToArray());
        // A two-frame art has no hover face.
        var arrange = SteamwovenKitComposer.RoundFace(set, 340)!;
        Assert.IsNotNull(arrange.Pressed);
        Assert.IsNull(arrange.Hover);
        // A button the set has no idle face for keeps its own art.
        Assert.IsNull(SteamwovenKitComposer.RoundFace(set, 824));
    }

    [TestMethod]
    public void The_big_round_buttons_take_the_states_their_art_has_frames_for()
    {
        // ARC-UI-5204: the parts of big_button_kit: 813 and 139 have an idle and a pressed face (two frames), 563 and 808 an idle, a pressed and a hover face (three); the glyph part is empty and never asked for.
        var set = SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [new("plate.maptravelbut", 102, 102), new("plate.maptravelbut_pressed", 102, 102), new("plate.navbutton", 81, 81), new("plate.navbutton_pressed", 81, 81),
            new("plate.magickweapon_butt", 63, 66), new("plate.magickweapon_butt_pressed", 63, 66), new("plate.magickweapon_butt_hover", 63, 66), new("plate.takeallbutt", 93, 90), new("plate.takeallbutt_pressed", 93, 90), new("plate.takeallbutt_hover", 93, 90)]);
        foreach (var (art, hover) in new[] { (813, false), (139, false), (563, true), (808, true) })
        {
            var face = SteamwovenKitComposer.RoundFace(set, art)!;
            Assert.IsNotNull(face.Pressed, $"art {art} pressed");
            Assert.AreEqual(hover, face.Hover is not null, $"art {art} hover");
        }
        // The Travel button's idle face alone is a face; a pressed face of another size is not taken (the idle face shows).
        var odd = SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [new("plate.maptravelbut", 102, 102), new("plate.maptravelbut_pressed", 90, 90)]);
        Assert.IsNull(SteamwovenKitComposer.RoundFace(odd, 813)!.Pressed);
        Assert.IsNull(SteamwovenKitComposer.RoundFace(odd, 139));
    }

    [TestMethod]
    public void A_round_button_is_its_idle_face_and_the_pressed_and_hover_faces_of_its_own_size()
    {
        var set = SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [new("plate.s_air", 42, 42), new("plate.s_air_pressed", 42, 42), new("plate.s_air_hover", 42, 42), new("glyph.s_air", 42, 42)]);
        var face = SteamwovenKitComposer.RoundFace(set, 38)!;
        Assert.AreEqual("plate.s_air", face.Idle.Id);
        Assert.AreEqual("plate.s_air_pressed", face.Pressed!.Value.Id);
        Assert.AreEqual("plate.s_air_hover", face.Hover!.Value.Id);
        CollectionAssert.AreEqual(new[] { "plate.s_air", "plate.s_air_pressed", "plate.s_air_hover" }, face.Parts.Select(part => part.Id).ToArray());
        // The glyph is an empty layer (the symbol is in the plate): the face stands without it.
        var bare = SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [new("plate.social_but", 60, 57)]);
        var social = SteamwovenKitComposer.RoundFace(bare, 304)!;
        Assert.AreEqual("plate.social_but", social.Idle.Id);
        Assert.IsNull(social.Pressed);
        Assert.IsNull(social.Hover);
        // A state of another size is left out; the idle face is the one that must be there.
        var odd = SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [new("plate.s_air", 42, 42), new("plate.s_air_pressed", 21, 21), new("plate.s_air_hover", 42, 42)]);
        Assert.IsNull(SteamwovenKitComposer.RoundFace(odd, 38)!.Pressed);
        Assert.IsNotNull(SteamwovenKitComposer.RoundFace(odd, 38)!.Hover);
        var noIdle = SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [new("plate.s_air_hover", 42, 42), new("plate.s_air_pressed", 42, 42)]);
        Assert.IsNull(SteamwovenKitComposer.RoundFace(noIdle, 38));
        // An art that is no round part, or a button of another set, has no face.
        Assert.IsNull(SteamwovenKitComposer.RoundFace(set, 1));
        Assert.IsNull(SteamwovenKitComposer.RoundFace(set, 74));
    }

    [TestMethod]
    public void The_window_faces_are_the_manifest_s_plates_of_their_arts_at_their_master_sizes()
    {
        // ARC-UI-3341: the schematics tab and the schematic window's page arrows, each with its idle, hover and pressed rows (#3272).
        var parts = KitManifest().GetProperty("parts").EnumerateArray().ToDictionary(part => part.GetProperty("id").GetString()!);
        // ARC-UI-4331: and the eight discipline tabs of the schematic window (two frames: idle and pressed, no hover row).
        int[] tabs = [355, 356, 361, 362, 363, 364, 368, 369];
        // ARC-UI-5209: and the logbook's seven note tabs (their arts have two frames; the manifest has no hover row).
        tabs = [.. tabs, .. AreaLogbookArtLayout.Tabs.Select(tab => tab.Art)];
        int[] expected = [568, 827, 828, 317, 318, 647, 648, 372, 373, 272, 273, .. tabs];
        CollectionAssert.AreEquivalent(expected, SteamwovenKitTable.WindowFaces.Keys.ToArray());
        foreach (var (art, spec) in SteamwovenKitTable.WindowFaces)
        {
            Assert.IsTrue(parts.TryGetValue(spec.Part, out var part), spec.Part + " is a manifest part");
            Assert.AreEqual(art.ToString(System.Globalization.CultureInfo.InvariantCulture), part.GetProperty("source_arts")[0].GetString(), spec.Part);
            Assert.AreEqual(spec.MasterWidth, part.GetProperty("size")[0].GetInt32(), spec.Part + " width");
            Assert.AreEqual(spec.MasterHeight, part.GetProperty("size")[1].GetInt32(), spec.Part + " height");
            Assert.IsTrue((tabs.Contains(art) || parts.ContainsKey(spec.Part + "_hover")) && parts.ContainsKey(spec.Part + "_pressed"), spec.Part + " has its state rows");
        }
        Assert.AreEqual(SteamwovenKitWindow.Character, SteamwovenKitTable.WindowFaces[568].Window);
        // ARC-UI-3364: the NPC sheet's follower arrows.
        Assert.AreEqual(new(SteamwovenKitWindow.Character, "plate.followercycleleft", 42, 66), SteamwovenKitTable.WindowFaces[827]);
        Assert.AreEqual(new(SteamwovenKitWindow.Character, "plate.followercycleright", 42, 66), SteamwovenKitTable.WindowFaces[828]);
        // The scroll arrows of the schemes page (ARC-UI-5984).
        Assert.AreEqual(new(SteamwovenKitWindow.Character, "plate.scrllup", 42, 54), SteamwovenKitTable.WindowFaces[317]);
        Assert.AreEqual(new(SteamwovenKitWindow.Character, "plate.scrlldwn", 42, 48), SteamwovenKitTable.WindowFaces[318]);
        // The stone Add and Remove of the technology and spells pages. (ARC-UI-5960)
        Assert.AreEqual(new(SteamwovenKitWindow.Character, "plate.spelltech_add", 114, 114), SteamwovenKitTable.WindowFaces[647]);
        Assert.AreEqual(new(SteamwovenKitWindow.Character, "plate.spelltech_minus", 114, 114), SteamwovenKitTable.WindowFaces[648]);
        Assert.AreEqual(SteamwovenKitWindow.Schematic, SteamwovenKitTable.WindowFaces[372].Window);
        Assert.AreEqual(SteamwovenKitWindow.Schematic, SteamwovenKitTable.WindowFaces[373].Window);
        // ARC-UI-5216: the logbook's page arrows.
        Assert.AreEqual(SteamwovenKitWindow.Logbook, SteamwovenKitTable.WindowFaces[272].Window);
        Assert.AreEqual(SteamwovenKitWindow.Logbook, SteamwovenKitTable.WindowFaces[273].Window);
        Assert.AreEqual(("plate.pageturn_l", "plate.pageturn_r"), (SteamwovenKitTable.WindowFaces[272].Part, SteamwovenKitTable.WindowFaces[273].Part));
    }

    [TestMethod]
    public void The_logbook_s_note_tabs_come_from_the_kit_all_seven_or_not_at_all()
    {
        (int Art, string Part)[] tabs = [(265, "plate.tab_note"), (267, "plate.tab_quest"), (271, "plate.tab_rep"), (266, "plate.tab_blesscurse"), (270, "plate.tab_egoinjure"), (268, "plate.tab_backgrnd"), (269, "plate.tab_keys")];
        CollectionAssert.AreEqual(AreaLogbookArtLayout.Tabs.Select(tab => tab.Art).ToArray(), tabs.Select(tab => tab.Art).ToArray());
        foreach (var (art, part) in tabs) Assert.AreEqual(new(SteamwovenKitWindow.Logbook, part, 168, 150), SteamwovenKitTable.WindowFaces[art]);
        var parts = tabs.SelectMany(tab => new[] { tab.Part, tab.Part + "_pressed" }).Append("plate.pageturn_l").ToArray();
        SteamwovenKitSet Set(string? without = null, string? wrongSize = null) => SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2",
            [.. parts.Where(id => id != without).Select(id => id == "plate.pageturn_l" ? new SteamwovenKitPart(id, 33, 39) : new SteamwovenKitPart(id, id == wrongSize ? 80 : 84, 75))]);
        foreach (var (art, part) in tabs)
            CollectionAssert.AreEqual(new[] { part, part + "_pressed" }, SteamwovenKitComposer.WindowFace(Set(), art)!.Parts.Select(held => held.Id).ToArray());
        foreach (var id in parts.Where(id => id != "plate.pageturn_l"))
            foreach (var set in new[] { Set(without: id), Set(wrongSize: id) })
            {
                Assert.IsFalse(SteamwovenKitComposer.LogbookTabs(set), id);
                Assert.IsTrue(tabs.All(tab => SteamwovenKitComposer.WindowFace(set, tab.Art) is null), id);
                Assert.IsNotNull(SteamwovenKitComposer.WindowFace(set, 272), "the page arrows do not depend on the tabs");
            }
    }

    [TestMethod]
    public void A_window_face_is_its_idle_part_at_the_table_s_size_and_the_states_of_that_size()
    {
        var set = SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [new("plate.schm_larrow", 33, 39), new("plate.schm_larrow_pressed", 33, 39), new("plate.schm_larrow_hover", 33, 39)]);
        var face = SteamwovenKitComposer.WindowFace(set, 372)!;
        CollectionAssert.AreEqual(new[] { "plate.schm_larrow", "plate.schm_larrow_pressed", "plate.schm_larrow_hover" }, face.Parts.Select(part => part.Id).ToArray());
        // The other arrow and the tab are not in this set; an art outside the table has no face.
        Assert.IsNull(SteamwovenKitComposer.WindowFace(set, 373));
        Assert.IsNull(SteamwovenKitComposer.WindowFace(set, 568));
        Assert.IsNull(SteamwovenKitComposer.WindowFace(set, 1));
        // A state the set lacks or holds at another size is left out; without an idle face at the table's size the window keeps its art.
        var odd = SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [new("plate.char_schem_skills", 57, 57), new("plate.char_schem_skills_hover", 30, 30)]);
        var tab = SteamwovenKitComposer.WindowFace(odd, 568)!;
        Assert.IsNull(tab.Pressed);
        Assert.IsNull(tab.Hover);
        Assert.IsNull(SteamwovenKitComposer.WindowFace(SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [new("plate.char_schem_skills", 56, 57)]), 568));
        Assert.IsNull(SteamwovenKitComposer.WindowFace(SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [new("plate.char_schem_skills_hover", 57, 57)]), 568));
    }

    [TestMethod]
    public void The_flat_faces_are_the_manifest_s_fate_and_end_turn_plates_at_their_master_sizes()
    {
        // ARC-UI-5230 (#3311): the Fate toggle (two frames, no hover row) and the End Turn button (idle, hover, pressed); no window of the game draws the choose scrolls 320, 324 and 325, so they have no face.
        var parts = KitManifest().GetProperty("parts").EnumerateArray().ToDictionary(part => part.GetProperty("id").GetString()!);
        // ARC-UI-5253 (#3306), ARC-UI-5389: the eight hexed icons (one look) and the inventory's stat buttons 676 and 677; the original draws the trap button 289 nowhere, so it has no face.
        int[] icons = [440, 791, 792, 793, 794, 795, 796, 797];
        // ARC-UI-5368 (#3205): the parchment boxes, an art (and a part) for each state.
        int[] boxes = [224, 225, 348, 342, 343, 347, 345, 344, 346];
        // ARC-UI-5671 (#3279): the options controls' plates, one look each.
        int[] plates = [671, 688];
        // ARC-UI-3352 (#3269): the wells of the schematic window's assemble button, one look each.
        int[] wells = [358, 359, 360];
        // The bottom strip's counter pictures, one look each; the mana store's (469) stays the pack's. (ARC-UI-5928)
        int[] counters = [Arcanum.Presentation.Hud.BarCounterRules.GoldIcon, 250, 251, 252, 253];
        // The stone buttons under the followers' portraits; only the two scroll arrows have a pressed face. (ARC-UI-5960)
        int[] followers = [501, 502, 506, 507, 508, 509], still = [501, 502, 507, 509];
        Assert.IsFalse(SteamwovenKitTable.FlatFaces.ContainsKey(469));
        CollectionAssert.AreEquivalent(new[] { 293, 297, 495, 496, 503, 676, 677, 804, 805, 811, 812 }.Concat(icons).Concat(boxes).Concat(plates).Concat(wells).Concat(counters).Concat(followers).Concat(AreaMaintainBarLayout.ArtNumbers).ToArray(), SteamwovenKitTable.FlatFaces.Keys.ToArray());
        Assert.IsFalse(SteamwovenKitTable.FlatFaces.ContainsKey(289));
        // ARC-UI-3189: the maintain bar's slots and plugs, each its own part.
        CollectionAssert.AreEqual(new[] { "splslt1", "splslt2", "splslt3", "splslt4", "splslt5", "sp_plugged1", "sp_plugged2", "sp_plugged3", "sp_plugged4", "sp_plugged5" },
            AreaMaintainBarLayout.ArtNumbers.Select(art => SteamwovenKitTable.FlatFaces[art].Part["hardware.".Length..]).ToArray());
        // ARC-UI-5389: the plain hexed icon is a curse's message icon as well.
        Assert.AreEqual("picture.hexedicon", SteamwovenKitTable.FlatFaces[AreaMessageLayout.Icon(AreaMessageKind.Curse)].Part);
        CollectionAssert.AreEqual(new[] { "plate.totalattack", "plate.totaldefens" }, Arcanum.World.AreaStatHotSpots.ArtNumbers.Select(art => SteamwovenKitTable.FlatFaces[art].Part).ToArray());
        foreach (var id in new[] { "plate.totalattack_hover", "plate.totaldefens_hover" }) Assert.IsTrue(parts.ContainsKey(id), id);
        foreach (var (art, spec) in SteamwovenKitTable.FlatFaces)
        {
            Assert.IsTrue(parts.TryGetValue(spec.Part, out var part), spec.Part + " is a manifest part");
            Assert.AreEqual(art.ToString(System.Globalization.CultureInfo.InvariantCulture), part.GetProperty("source_arts")[0].GetString(), spec.Part);
            Assert.AreEqual(spec.MasterWidth, part.GetProperty("size")[0].GetInt32(), spec.Part + " width");
            Assert.AreEqual(spec.MasterHeight, part.GetProperty("size")[1].GetInt32(), spec.Part + " height");
            Assert.AreEqual(!icons.Contains(art) && !boxes.Contains(art) && !plates.Contains(art) && !wells.Contains(art) && !counters.Contains(art) && !still.Contains(art) && art != AreaFollowerFrameLayout.FrameArt && !AreaMaintainBarLayout.ArtNumbers.Contains(art), parts.ContainsKey(spec.Part + "_pressed"), spec.Part + " has its pressed row, an icon, a box, an options plate, a well, a counter picture or a maintain slot none");
        }
        Assert.IsTrue(parts.ContainsKey("plate.endturn_but_hover"));
        Assert.IsFalse(parts.ContainsKey("plate.fatebut_hover"));
        // ARC-UI-5216: the reading window's book arrows have three states.
        foreach (var arrow in new[] { "plate.wrtnbooklarro", "plate.wrtnbookrarro" }) Assert.IsTrue(parts.ContainsKey(arrow + "_hover"), arrow);
        Assert.AreEqual(("plate.wrtnbooklarro", "plate.wrtnbookrarro"), (SteamwovenKitTable.FlatFaces[495].Part, SteamwovenKitTable.FlatFaces[496].Part));
        // The world map's two buttons with a map beside the dome; the original has no hover frame of them. (ARC-UI-6769)
        Assert.AreEqual(("plate.mapzoombut", "plate.mapwholebut"), (SteamwovenKitTable.FlatFaces[811].Part, SteamwovenKitTable.FlatFaces[812].Part));
        foreach (var map in new[] { "plate.mapzoombut", "plate.mapwholebut" }) Assert.IsFalse(parts.ContainsKey(map + "_hover"), map);
        foreach (var scroll in new[] { 320, 324, 325 }) Assert.IsFalse(SteamwovenKitTable.FlatFaces.ContainsKey(scroll), $"scroll {scroll}");
        // The two arts are not drawn through another kit path as well.
        foreach (var art in SteamwovenKitTable.FlatFaces.Keys)
            Assert.IsFalse(SteamwovenKitTable.WindowFaces.ContainsKey(art) || SteamwovenKitTable.RingFaces.ContainsKey(art) || SteamwovenKitTable.RoundFaces.ContainsKey(art) || SteamwovenKitTable.ButtonFaces.ContainsKey(art), $"art {art}");
    }

    [TestMethod]
    public void A_follower_panel_button_is_the_kit_s_only_with_its_idle_face_at_the_table_s_size()
    {
        // The scroll arrows' pressed face is taken with the idle one; the show button has one look; a face of another size, or a set without it, leaves the art. (ARC-UI-5960)
        var set = SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [new("plate.follow_scroll_up", 60, 24), new("plate.follow_scroll_up_pressed", 60, 24), new("plate.followerarrow_dwn", 120, 24), new("plate.follow_scroll_dwn", 60, 26)]);
        Assert.AreEqual("plate.follow_scroll_up_pressed", SteamwovenKitComposer.FlatFace(set, AreaFollowerPanelRules.UpArt)!.Pressed!.Value.Id);
        Assert.IsNull(SteamwovenKitComposer.FlatFace(set, AreaFollowerPanelRules.ShownArt)!.Pressed);
        foreach (var art in new[] { AreaFollowerPanelRules.HiddenArt, AreaFollowerPanelRules.UpEndArt, AreaFollowerPanelRules.DownArt, AreaFollowerPanelRules.DownEndArt }) Assert.IsNull(SteamwovenKitComposer.FlatFace(set, art), $"art {art}");
    }

    [TestMethod]
    public void The_hot_key_lamp_s_two_lenses_are_the_kit_s_together_or_not_at_all()
    {
        // ARC-UI-5240 (#3305): arts 182 and 183 at the manifest's master size; one missing or of another size, and both keep the art's own frame.
        var parts = KitManifest().GetProperty("parts").EnumerateArray().ToDictionary(part => part.GetProperty("id").GetString()!);
        CollectionAssert.AreEquivalent(new[] { Arcanum.Presentation.Hud.HotkeyBarRules.LightArt, Arcanum.Presentation.Hud.HotkeyBarRules.LitLightArt }, SteamwovenKitTable.LampFaces.Keys.ToArray());
        foreach (var (art, spec) in SteamwovenKitTable.LampFaces)
        {
            Assert.AreEqual(art.ToString(System.Globalization.CultureInfo.InvariantCulture), parts[spec.Part].GetProperty("source_arts")[0].GetString(), spec.Part);
            Assert.AreEqual((spec.MasterWidth, spec.MasterHeight), (parts[spec.Part].GetProperty("size")[0].GetInt32(), parts[spec.Part].GetProperty("size")[1].GetInt32()), spec.Part);
        }
        var both = SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [new("plate.hktshoff", 24, 24), new("plate.hktshon", 24, 24)]);
        Assert.AreEqual("plate.hktshoff", SteamwovenKitComposer.LampFace(both, 182)!.Value.Id);
        Assert.AreEqual("plate.hktshon", SteamwovenKitComposer.LampFace(both, 183)!.Value.Id);
        Assert.IsNull(SteamwovenKitComposer.LampFace(both, 293));
        Assert.IsNull(SteamwovenKitComposer.LampFace(SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [new("plate.hktshoff", 24, 24)]), 182));
        Assert.IsNull(SteamwovenKitComposer.LampFace(SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [new("plate.hktshoff", 24, 24), new("plate.hktshon", 24, 25)]), 182));
    }

    [TestMethod]
    [DataRow(2560, 1440, SteamwovenStep.TwoThirds)]
    [DataRow(1920, 1080, SteamwovenStep.Half)]
    [DataRow(1024, 768, SteamwovenStep.Third)]
    public void The_hot_key_lamp_s_socket_is_at_the_original_s_lamp(int width, int height, SteamwovenStep step)
    {
        // The original's lamp stands at 623, 21 of the strip; the housing is not rounded to whole pixels. (ARC-UI-5941)
        var plan = Plan(width, height);
        var strip = SteamwovenKitComposer.Strip(plan, Full(step), AreaBarStrip.Bottom).Value!;
        var at = SteamwovenKitComposer.LampSocketCentre(strip)!.Value;
        var unit = strip.Board.Rect.Width / 800.0;
        Assert.AreEqual(623, (at.X - strip.Board.Rect.X) / unit, 0.1);
        Assert.AreEqual(21, (at.Y - strip.Board.Rect.Y) / unit, 0.1);
        Assert.IsNull(SteamwovenKitComposer.LampSocketCentre(strip with { Layers = [] }));
        Assert.IsNull(SteamwovenKitComposer.LampSocketCentre(null));
    }

    [TestMethod]
    [DataRow(true, true, false, 183)]
    [DataRow(false, true, false, 182)]
    [DataRow(true, false, false, 182)]
    [DataRow(true, true, true, 182)]
    public void The_hot_key_lamp_lights_while_the_on_hero_key_is_held_unless_the_rules_never_light_it(bool held, bool takesInput, bool neverLit, int art) =>
        Assert.AreEqual(art, Arcanum.Presentation.Hud.HotkeyBarRules.LampArt(held, takesInput, neverLit));

    [TestMethod]
    public void A_flat_face_is_its_idle_part_at_the_table_s_size_and_the_states_of_that_size()
    {
        var half = SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [new("plate.fatebut", 33, 24), new("plate.fatebut_pressed", 33, 24), new("plate.endturn_but", 57, 27), new("plate.endturn_but_hover", 57, 27), new("plate.endturn_but_pressed", 30, 30)]);
        var fate = SteamwovenKitComposer.FlatFace(half, 293)!;
        CollectionAssert.AreEqual(new[] { "plate.fatebut", "plate.fatebut_pressed" }, fate.Parts.Select(part => part.Id).ToArray());
        Assert.IsNull(fate.Hover);
        // A state of another size is left out; the button then shows its idle face in that state.
        var end = SteamwovenKitComposer.FlatFace(half, 297)!;
        Assert.IsNull(end.Pressed);
        Assert.AreEqual("plate.endturn_but_hover", end.Hover!.Value.Id);
        // ARC-UI-5253: the stat buttons show the kit in every state or in none, so a set without a state (or with one of another size) leaves the art's own frames.
        foreach (var (art, id, width) in new[] { (676, "plate.totalattack", 96), (677, "plate.totaldefens", 150) })
        {
            SteamwovenKitFace? Of(params SteamwovenKitPart[] parts) => SteamwovenKitComposer.FlatFace(SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", parts), art);
            Assert.AreEqual(3, Of(new(id, width, 129), new(id + "_pressed", width, 129), new(id + "_hover", width, 129))!.Parts.Count());
            Assert.IsNull(Of(new(id, width, 129), new(id + "_pressed", width, 129)), id + " without its hover");
            Assert.IsNull(Of(new(id, width, 129), new(id + "_hover", width, 129)), id + " without its pressed");
            Assert.IsNull(Of(new(id, width, 129), new(id + "_pressed", width, 129), new(id + "_hover", width, 128)), id + " with a hover of another size");
        }
        // An icon has one look and needs no other.
        Assert.IsNotNull(SteamwovenKitComposer.FlatFace(SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [new("plate.hexedbowicon", 114, 114)]), 792));
        // ARC-UI-5368: a box's three states are three arts, each drawn from its own part; one that is missing leaves that state on its art's own frame.
        var boxes = SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [new("plate.use_box_off", 144, 78), new("state.use_box_on", 144, 78)]);
        Assert.AreEqual("plate.use_box_off", SteamwovenKitComposer.FlatFace(boxes, 342)!.Idle.Id);
        Assert.AreEqual("state.use_box_on", SteamwovenKitComposer.FlatFace(boxes, 343)!.Idle.Id);
        Assert.IsNull(SteamwovenKitComposer.FlatFace(boxes, 347));
        // Without an idle face at the table's size the button keeps its art's own frame; an art outside the table has no face.
        Assert.IsNull(SteamwovenKitComposer.FlatFace(SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [new("plate.fatebut", 33, 25)]), 293));
        Assert.IsNull(SteamwovenKitComposer.FlatFace(SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [new("plate.fatebut_pressed", 33, 24)]), 293));
        Assert.IsNull(SteamwovenKitComposer.FlatFace(half, 320));
        Assert.IsNull(SteamwovenKitComposer.FlatFace(half, 1));
        // The master size is 3.67 px to the unit at the full step: 66 x 48 for the 18 x 13 unit toggle, 114 x 54 for the 31 x 15 unit button.
        var full = SteamwovenKitSet.FromParts(SteamwovenStep.One, "/kit/x1", [new("plate.fatebut", 66, 48), new("plate.endturn_but", 114, 54)]);
        Assert.IsNotNull(SteamwovenKitComposer.FlatFace(full, 293));
        Assert.IsNotNull(SteamwovenKitComposer.FlatFace(full, 297));
    }

    [TestMethod]
    public void A_face_without_its_glyph_or_with_one_of_another_size_is_not_drawn_from_the_kit()
    {
        // ARC-UI-3096 (AC1): the plate alone would be a button without its symbol, so the whole button stays the generated or legacy art.
        var without = Full(SteamwovenStep.Half, "glyph.char_but");
        foreach (var look in new[] { AreaBarButtonLook.Idle, AreaBarButtonLook.Hovered, AreaBarButtonLook.Down })
        {
            Assert.AreEqual(0, SteamwovenKitComposer.ButtonLayers(without, 169, look).Count, look.ToString());
        }
        // The lit face needs the lit glyph (ARC-UI-2482), not the idle one.
        var withoutLit = Full(SteamwovenStep.Half, "glyph.char_but_lit");
        foreach (var look in new[] { AreaBarButtonLook.Idle, AreaBarButtonLook.Hovered, AreaBarButtonLook.Down })
        {
            Assert.AreEqual(0, SteamwovenKitComposer.ButtonLayers(withoutLit, 561, look).Count, look.ToString());
            Assert.AreEqual(2, SteamwovenKitComposer.ButtonLayers(withoutLit, 169, AreaBarButtonLook.Idle).Count);
        }
        var odd = SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [new("plate.char_but", 60, 60), new("glyph.char_but", 30, 30)]);
        Assert.AreEqual(0, SteamwovenKitComposer.ButtonLayers(odd, 169, AreaBarButtonLook.Idle).Count);
    }

    [TestMethod]
    public void Every_button_face_has_a_glyph_by_its_art_or_by_its_button()
    {
        foreach (var art in SteamwovenKitTable.ButtonFaces.Keys.Where(art => art != 137)) Assert.IsNotNull(SteamwovenKitTable.GlyphOf(null, art), art.ToString());
        Assert.IsNull(SteamwovenKitTable.GlyphOf(null, 137));
        var shared = AreaGameBarLayout.Buttons.Where(spec => spec.Art == 137).ToList();
        CollectionAssert.AreEquivalent(new[] { AreaBarButton.FatePoints, AreaBarButton.Sleep }, shared.Select(spec => spec.Button).ToArray());
        foreach (var spec in shared) Assert.IsNotNull(SteamwovenKitTable.GlyphOf(spec.Button, 137), spec.Button.ToString());
        // A lit face shows the lit glyph of its idle face's symbol (ARC-UI-2482); the glyph names are safe file names.
        Assert.AreEqual(SteamwovenKitTable.GlyphOf(null, 169) + "_lit", SteamwovenKitTable.GlyphOf(null, 561));
        Assert.IsTrue(SteamwovenKitTable.ButtonGlyphs.Values.Concat(SteamwovenKitTable.SharedArtGlyphs.Values).All(SteamwovenKitSet.ValidId));
    }

    /// <summary>ARC-UI-3260: the hardware parts every two-strip screen needs over its strips (<see cref="SteamwovenKitTable.MenuTopLayers"/>, <see cref="SteamwovenKitTable.MenuBottomLayers"/>) at the step's sizes.</summary>
    private static SteamwovenKitPart[] MenuHardware(SteamwovenStep step) => SteamwovenKitTable.MenuTopLayers.Concat(SteamwovenKitTable.MenuBottomLayers).Select(layer => layer.Part).Distinct()
        .Select(id => HardwareSizes.Single(hardware => hardware.Id == id)).Select(hardware => new SteamwovenKitPart(hardware.Id, SteamwovenGrid.BakedLength(hardware.Width, step), SteamwovenGrid.BakedLength(hardware.Height, step))).ToArray();

    private static SteamwovenFullScreenPlan Screen(int width, int height) => SteamwovenFullScreen.Plan(width, height, SteamwovenLayoutOptions.ColumnOriginal)!;

    [TestMethod]
    [DataRow(3840, 2160, SteamwovenStep.One)]
    [DataRow(2560, 1440, SteamwovenStep.TwoThirds)]
    [DataRow(1920, 1080, SteamwovenStep.Half)]
    [DataRow(1920, 1200, SteamwovenStep.Half)]
    [DataRow(1280, 1024, SteamwovenStep.Third)]
    [DataRow(1024, 768, SteamwovenStep.Third)]
    public void A_two_strip_screen_is_the_top_strip_the_body_and_the_bottom_strip_tiling_the_plate_with_the_body_exactly_its_400_units(int width, int height, SteamwovenStep step)
    {
        var plan = Screen(width, height);
        Assert.AreEqual(step, plan.Layout.Step, "the set is the step the plan picks for this size");
        var set = Full(step);
        var composed = SteamwovenKitComposer.Screen(plan, set, SteamwovenKitScreen.SaveLoad);
        Assert.IsTrue(composed.Complete, string.Join(", ", composed.Missing));
        var screen = composed.Value!;
        CollectionAssert.AreEqual(new[] { "board.charcreatetopbar", "backdrop.saveloadbackground", "board.charcreatebottombar" }, screen.Draws.Select(draw => draw.PartId).ToArray());
        var zone = plan.Zone;
        Assert.IsTrue(screen.Draws.All(draw => draw.Rect.X == zone.X && draw.Rect.Right == zone.Right), "each part spans the plate's width");
        Assert.AreEqual(zone.Y, screen.Top.Rect.Y); Assert.AreEqual(zone.Bottom, screen.Bottom.Rect.Bottom);
        Assert.AreEqual(screen.Top.Rect.Bottom, screen.Body.Rect.Y, "no gap between the top strip and the body");
        Assert.AreEqual(screen.Body.Rect.Bottom, screen.Bottom.Rect.Y, "no gap between the body and the bottom strip");
        Assert.AreEqual(zone.Y + (int)Math.Round(41 * plan.Factor, MidpointRounding.AwayFromZero), screen.Body.Rect.Y);
        Assert.AreEqual(zone.Y + (int)Math.Round(441 * plan.Factor, MidpointRounding.AwayFromZero), screen.Body.Rect.Bottom);
        Assert.IsTrue(screen.Draws.All(draw => draw.Clip == draw.Rect), "nothing is clipped");
    }

    [TestMethod]
    public void At_the_exact_scale_the_body_is_the_baked_pixels_and_the_strips_are_scaled_into_their_rows()
    {
        // 3840 x 2160: 3.6 device px per unit, the step 1: the body 2880 x 1440 is the device pixels; the strips are 150 and 570 master px baked into 148 and 572 device px rows (SWI-LAY-7's open exception): scaled.
        var plan = Screen(3840, 2160);
        var screen = SteamwovenKitComposer.Screen(plan, Full(SteamwovenStep.One), SteamwovenKitScreen.SaveLoad).Value!;
        Assert.AreEqual(2880, screen.Body.Rect.Width); Assert.AreEqual(1440, screen.Body.Rect.Height);
        Assert.IsTrue(screen.Body.Exact);
        Assert.AreEqual(148, screen.Top.Rect.Height); Assert.AreEqual(572, screen.Bottom.Rect.Height);
        Assert.IsFalse(screen.Top.Exact); Assert.IsFalse(screen.Bottom.Exact);
    }

    [TestMethod]
    [DataRow("board.charcreatetopbar")]
    [DataRow("backdrop.saveloadbackground")]
    [DataRow("board.charcreatebottombar")]
    public void A_two_strip_screen_with_any_part_missing_has_no_kit_screen_and_names_the_part(string missingPart)
    {
        var plan = Screen(1920, 1080);
        var result = SteamwovenKitComposer.Screen(plan, Full(SteamwovenStep.Half, missingPart), SteamwovenKitScreen.SaveLoad);
        Assert.IsFalse(result.Complete);
        CollectionAssert.AreEqual(new[] { missingPart }, result.Missing.ToArray());
    }

    [TestMethod]
    public void A_strip_not_2880_wide_or_a_body_of_another_size_makes_the_screen_missing_whole()
    {
        var plan = Screen(1920, 1080);
        SteamwovenKitSet Set(int stripWidth, int bodyHeight) => SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2",
            [new("board.charcreatetopbar", stripWidth, 75), new("board.charcreatebottombar", 1440, 285), new("backdrop.saveloadbackground", 1440, bodyHeight), .. MenuHardware(SteamwovenStep.Half)]);
        var narrow = SteamwovenKitComposer.Screen(plan, Set(1000, 720), SteamwovenKitScreen.SaveLoad);
        Assert.IsFalse(narrow.Complete);
        Assert.IsTrue(narrow.Missing.Single().Contains("board.charcreatetopbar") && narrow.Missing.Single().Contains("not 2880 px wide"));
        var narrowBottom = SteamwovenKitComposer.Screen(plan, SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [new("board.charcreatetopbar", 1440, 75), new("board.charcreatebottombar", 700, 285), new("backdrop.saveloadbackground", 1440, 720), .. MenuHardware(SteamwovenStep.Half)]), SteamwovenKitScreen.SaveLoad);
        Assert.IsTrue(!narrowBottom.Complete && narrowBottom.Missing.Single().Contains("board.charcreatebottombar") && narrowBottom.Missing.Single().Contains("not 2880 px wide"));
        var low = SteamwovenKitComposer.Screen(plan, Set(1440, 700), SteamwovenKitScreen.SaveLoad);
        Assert.IsFalse(low.Complete);
        Assert.IsTrue(low.Missing.Single().Contains("backdrop.saveloadbackground") && low.Missing.Single().Contains("wrong size"));
        // The strips' heights are not checked (the provisional 150 and 570 master px move with #2927), only their width.
        Assert.IsTrue(SteamwovenKitComposer.Screen(plan, Set(1440, 720), SteamwovenKitScreen.SaveLoad).Complete);
    }

    [TestMethod]
    public void The_save_and_load_screen_draws_none_of_its_own_backdrop_arts_over_a_kit_screen_and_all_three_without()
    {
        CollectionAssert.AreEqual(new[] { 336, 335, 745 }, SteamwovenKitComposer.OwnBackdropArts(SteamwovenKitScreen.SaveLoad, false).ToArray());
        Assert.AreEqual(0, SteamwovenKitComposer.OwnBackdropArts(SteamwovenKitScreen.SaveLoad, true).Count);
        // The arts the table names are the screen's own (strips 336 and 335, the background 745), as the viewer draws them.
        CollectionAssert.AreEquivalent(new[] { AreaSaveListArtLayout.TopStripArt, AreaSaveListArtLayout.BottomStripArt, AreaSaveListArtLayout.BackgroundArt }, SteamwovenKitTable.Screens[SteamwovenKitScreen.SaveLoad].OwnArts.ToArray());
    }

    [TestMethod]
    [DataRow(3840, 2160, SteamwovenStep.One)]
    [DataRow(2560, 1440, SteamwovenStep.TwoThirds)]
    [DataRow(1920, 1080, SteamwovenStep.Half)]
    [DataRow(1280, 1024, SteamwovenStep.Third)]
    public void The_premade_browser_is_the_same_two_strips_around_its_own_pregen_body_tiling_the_plate(int width, int height, SteamwovenStep step)
    {
        // ARC-UI-3039 (census M07): the strips are the save screen's (the creation family shares them), the body is the pre-made background.
        var plan = Screen(width, height);
        var composed = SteamwovenKitComposer.Screen(plan, Full(step), SteamwovenKitScreen.PremadeBrowser);
        Assert.IsTrue(composed.Complete, string.Join(", ", composed.Missing));
        var screen = composed.Value!;
        CollectionAssert.AreEqual(new[] { "board.charcreatetopbar", "backdrop.pregencharacterbase", "board.charcreatebottombar" }, screen.Draws.Select(draw => draw.PartId).ToArray());
        Assert.AreEqual(plan.Zone.Y, screen.Top.Rect.Y); Assert.AreEqual(plan.Zone.Bottom, screen.Bottom.Rect.Bottom);
        Assert.AreEqual(screen.Top.Rect.Bottom, screen.Body.Rect.Y); Assert.AreEqual(screen.Body.Rect.Bottom, screen.Bottom.Rect.Y);
        Assert.AreEqual(plan.Zone.Y + (int)Math.Round(41 * plan.Factor, MidpointRounding.AwayFromZero), screen.Body.Rect.Y);
        Assert.AreEqual(plan.Zone.Y + (int)Math.Round(441 * plan.Factor, MidpointRounding.AwayFromZero), screen.Body.Rect.Bottom);
        // The save screen's plan over the same set differs only in the body part.
        var save = SteamwovenKitComposer.Screen(plan, Full(step), SteamwovenKitScreen.SaveLoad).Value!;
        Assert.AreEqual(save.Top, screen.Top); Assert.AreEqual(save.Bottom, screen.Bottom);
        Assert.AreEqual(save.Body.Rect, screen.Body.Rect); Assert.AreNotEqual(save.Body.PartId, screen.Body.PartId);
    }

    [TestMethod]
    [DataRow("board.charcreatetopbar")]
    [DataRow("backdrop.pregencharacterbase")]
    [DataRow("board.charcreatebottombar")]
    public void The_premade_browser_with_any_part_missing_has_no_kit_screen_and_names_the_part(string missingPart)
    {
        var plan = Screen(1920, 1080);
        var set = Full(SteamwovenStep.Half, missingPart);
        var result = SteamwovenKitComposer.Screen(plan, set, SteamwovenKitScreen.PremadeBrowser);
        Assert.IsFalse(result.Complete);
        CollectionAssert.AreEqual(new[] { missingPart }, result.Missing.ToArray());
        // The save screen is held back only by a strip they share, not by the pre-made body.
        Assert.AreEqual(missingPart == "backdrop.pregencharacterbase", SteamwovenKitComposer.Screen(plan, set, SteamwovenKitScreen.SaveLoad).Complete);
    }

    [TestMethod]
    public void The_premade_browser_draws_none_of_its_own_backdrop_arts_over_a_kit_screen_and_all_three_without()
    {
        CollectionAssert.AreEquivalent(new[] { 336, 335, 766 }, SteamwovenKitComposer.OwnBackdropArts(SteamwovenKitScreen.PremadeBrowser, false).ToArray());
        Assert.AreEqual(0, SteamwovenKitComposer.OwnBackdropArts(SteamwovenKitScreen.PremadeBrowser, true).Count);
        CollectionAssert.AreEquivalent(new[] { AreaPremadeBrowserArtLayout.TopStripArt, AreaPremadeBrowserArtLayout.BottomStripArt, AreaPremadeBrowserArtLayout.BackgroundArt }, SteamwovenKitTable.Screens[SteamwovenKitScreen.PremadeBrowser].OwnArts.ToArray());
    }

    [TestMethod]
    [DataRow(3840, 2160, SteamwovenStep.One)]
    [DataRow(2560, 1440, SteamwovenStep.TwoThirds)]
    [DataRow(1920, 1080, SteamwovenStep.Half)]
    [DataRow(1280, 1024, SteamwovenStep.Third)]
    public void The_new_character_screen_is_the_same_two_strips_around_its_own_create_body_tiling_the_plate(int width, int height, SteamwovenStep step)
    {
        // ARC-UI-3040 (census M08): the strips are the creation family's (shared with the save and pre-made screens), the body is the new character background.
        var plan = Screen(width, height);
        var composed = SteamwovenKitComposer.Screen(plan, Full(step), SteamwovenKitScreen.NewCharacter);
        Assert.IsTrue(composed.Complete, string.Join(", ", composed.Missing));
        var screen = composed.Value!;
        CollectionAssert.AreEqual(new[] { "board.charcreatetopbar", "backdrop.createcharacterbase", "board.charcreatebottombar" }, screen.Draws.Select(draw => draw.PartId).ToArray());
        Assert.AreEqual(plan.Zone.Y, screen.Top.Rect.Y); Assert.AreEqual(plan.Zone.Bottom, screen.Bottom.Rect.Bottom);
        Assert.AreEqual(screen.Top.Rect.Bottom, screen.Body.Rect.Y); Assert.AreEqual(screen.Body.Rect.Bottom, screen.Bottom.Rect.Y);
        Assert.AreEqual(plan.Zone.Y + (int)Math.Round(41 * plan.Factor, MidpointRounding.AwayFromZero), screen.Body.Rect.Y);
        Assert.AreEqual(plan.Zone.Y + (int)Math.Round(441 * plan.Factor, MidpointRounding.AwayFromZero), screen.Body.Rect.Bottom);
        // The pre-made browser's plan over the same set differs only in the body part.
        var premade = SteamwovenKitComposer.Screen(plan, Full(step), SteamwovenKitScreen.PremadeBrowser).Value!;
        Assert.AreEqual(premade.Top, screen.Top); Assert.AreEqual(premade.Bottom, screen.Bottom);
        Assert.AreEqual(premade.Body.Rect, screen.Body.Rect); Assert.AreNotEqual(premade.Body.PartId, screen.Body.PartId);
    }

    [TestMethod]
    [DataRow("board.charcreatetopbar")]
    [DataRow("backdrop.createcharacterbase")]
    [DataRow("board.charcreatebottombar")]
    public void The_new_character_screen_with_any_part_missing_has_no_kit_screen_and_names_the_part(string missingPart)
    {
        var plan = Screen(1920, 1080);
        var set = Full(SteamwovenStep.Half, missingPart);
        var result = SteamwovenKitComposer.Screen(plan, set, SteamwovenKitScreen.NewCharacter);
        Assert.IsFalse(result.Complete);
        CollectionAssert.AreEqual(new[] { missingPart }, result.Missing.ToArray());
        // The pre-made browser and the save screen are held back only by a strip they share, not by the new character body.
        foreach (var other in new[] { SteamwovenKitScreen.PremadeBrowser, SteamwovenKitScreen.SaveLoad })
            Assert.AreEqual(missingPart == "backdrop.createcharacterbase", SteamwovenKitComposer.Screen(plan, set, other).Complete);
    }

    [TestMethod]
    public void The_new_character_screen_draws_none_of_its_own_backdrop_arts_over_a_kit_screen_and_all_three_without()
    {
        CollectionAssert.AreEquivalent(new[] { 336, 335, 765 }, SteamwovenKitComposer.OwnBackdropArts(SteamwovenKitScreen.NewCharacter, false).ToArray());
        Assert.AreEqual(0, SteamwovenKitComposer.OwnBackdropArts(SteamwovenKitScreen.NewCharacter, true).Count);
        CollectionAssert.AreEquivalent(new[] { AreaPremadeBrowserArtLayout.TopStripArt, AreaPremadeBrowserArtLayout.BottomStripArt, AreaNewCharacterArtLayout.BackgroundArt }, SteamwovenKitTable.Screens[SteamwovenKitScreen.NewCharacter].OwnArts.ToArray());
    }

    [TestMethod]
    [DataRow(3840, 2160, SteamwovenStep.One)]
    [DataRow(2560, 1440, SteamwovenStep.TwoThirds)]
    [DataRow(1920, 1080, SteamwovenStep.Half)]
    [DataRow(1280, 1024, SteamwovenStep.Third)]
    public void The_character_editor_is_the_same_two_strips_around_the_character_window_s_kit_background_tiling_the_plate(int width, int height, SteamwovenStep step)
    {
        // ARC-UI-3041 (census M09): the strips are the creation family's, the body is the character sheet window's one-piece kit background in the plate's 800 x 400.
        var plan = Screen(width, height);
        var composed = SteamwovenKitComposer.Screen(plan, Full(step), SteamwovenKitScreen.CharacterEditor);
        Assert.IsTrue(composed.Complete, string.Join(", ", composed.Missing));
        var screen = composed.Value!;
        CollectionAssert.AreEqual(new[] { "board.charcreatetopbar", "backdrop.char_maint", "board.charcreatebottombar" }, screen.Draws.Select(draw => draw.PartId).ToArray());
        Assert.AreEqual(1, screen.BodyPieces.Count);
        Assert.AreEqual(plan.Zone.Y, screen.Top.Rect.Y); Assert.AreEqual(plan.Zone.Bottom, screen.Bottom.Rect.Bottom);
        Assert.AreEqual(screen.Top.Rect.Bottom, screen.Body.Rect.Y); Assert.AreEqual(screen.Body.Rect.Bottom, screen.Bottom.Rect.Y);
        Assert.AreEqual(plan.Zone.X, screen.Body.Rect.X); Assert.AreEqual(plan.Zone.Right, screen.Body.Rect.Right);
        Assert.AreEqual(plan.Zone.Y + (int)Math.Round(41 * plan.Factor, MidpointRounding.AwayFromZero), screen.Body.Rect.Y);
        Assert.AreEqual(plan.Zone.Y + (int)Math.Round(441 * plan.Factor, MidpointRounding.AwayFromZero), screen.Body.Rect.Bottom);
        // The same rectangle as the new character screen's body.
        var newCharacter = SteamwovenKitComposer.Screen(plan, Full(step), SteamwovenKitScreen.NewCharacter).Value!;
        Assert.AreEqual(newCharacter.Body.Rect, screen.Body.Rect); Assert.AreEqual(newCharacter.Top, screen.Top); Assert.AreEqual(newCharacter.Bottom, screen.Bottom);
    }

    [TestMethod]
    [DataRow(3840, 2160, SteamwovenStep.One, false)]
    [DataRow(2560, 1440, SteamwovenStep.TwoThirds, false)]
    [DataRow(1920, 1080, SteamwovenStep.Half, true)]
    [DataRow(1280, 1024, SteamwovenStep.Third, true)]
    [DataRow(1024, 768, SteamwovenStep.Third, false)]
    public void The_opening_shop_lays_the_barter_window_s_two_kit_pieces_across_the_body_meeting_at_the_1290_px_joint(int width, int height, SteamwovenStep step, bool follower)
    {
        // ARC-UI-3041 (census M10): the merchant's side (1290 master px) and the inventory's right piece (1590) are the body; a follower merchant's side is the follower background.
        var plan = Screen(width, height);
        var composed = SteamwovenKitComposer.Screen(plan, Full(step), SteamwovenKitScreen.OpeningShop, null, follower ? SteamwovenKitWindow.BarterFollower : null);
        Assert.IsTrue(composed.Complete, string.Join(", ", composed.Missing));
        var screen = composed.Value!;
        CollectionAssert.AreEqual(new[] { "board.charcreatetopbar", follower ? "backdrop.barter_follower" : "backdrop.barter", "backdrop.inventor", "board.charcreatebottombar" }, screen.Draws.Select(draw => draw.PartId).ToArray());
        Assert.AreEqual(2, screen.BodyPieces.Count);
        var (left, right) = (screen.BodyPieces[0], screen.BodyPieces[1]);
        Assert.AreEqual(plan.Zone.X, left.Rect.X); Assert.AreEqual(left.Rect.Right, right.Rect.X, "no gap between the two pieces"); Assert.AreEqual(plan.Zone.Right, right.Rect.Right);
        var plateHeight = plan.Zone.Bottom - plan.Zone.Y;
        Assert.AreEqual(plan.Zone.X + (int)new Ratio(1290 * plateHeight, 2160).RoundHalfUp(), left.Rect.Right, "the joint is at the 1290 px master position, rounded half up exactly");
        Assert.AreEqual(left.Rect.Y, right.Rect.Y); Assert.AreEqual(left.Rect.Bottom, right.Rect.Bottom);
        Assert.AreEqual(screen.Top.Rect.Bottom, left.Rect.Y); Assert.AreEqual(left.Rect.Bottom, screen.Bottom.Rect.Y);
        Assert.AreEqual(plan.Zone.Y + (int)Math.Round(41 * plan.Factor, MidpointRounding.AwayFromZero), left.Rect.Y);
        Assert.AreEqual(plan.Zone.Y + (int)Math.Round(441 * plan.Factor, MidpointRounding.AwayFromZero), left.Rect.Bottom);
    }

    [TestMethod]
    [DataRow(2496, 1404)]
    [DataRow(2624, 1476)]
    [DataRow(3008, 1692)]
    public void The_opening_shop_s_joint_rounds_half_up_exactly_where_the_plate_height_makes_a_tie(int width, int height)
    {
        // ARC-UI-3041: at these plate heights 1290 px master is an exact half device pixel; a double computation lands just below it.
        var plan = Screen(width, height);
        var composed = SteamwovenKitComposer.Screen(plan, Full(plan.Layout.Step), SteamwovenKitScreen.OpeningShop);
        Assert.IsTrue(composed.Complete, string.Join(", ", composed.Missing));
        var screen = composed.Value!;
        var plateHeight = plan.Zone.Bottom - plan.Zone.Y;
        Assert.AreEqual(height, plateHeight);
        Assert.AreEqual(plan.Zone.X + (int)new Ratio(1290 * plateHeight, 2160).RoundHalfUp(), screen.BodyPieces[0].Rect.Right);
    }

    [TestMethod]
    public void A_screen_with_a_body_part_of_its_own_ignores_the_window_variant()
    {
        var plan = Screen(1920, 1080);
        var set = Full(SteamwovenStep.Half);
        CollectionAssert.AreEqual(SteamwovenKitComposer.Screen(plan, set, SteamwovenKitScreen.NewCharacter).Value!.AllDraws.ToArray(), SteamwovenKitComposer.Screen(plan, set, SteamwovenKitScreen.NewCharacter, null, SteamwovenKitWindow.BarterFollower).Value!.AllDraws.ToArray());
        // The character editor's window is not switchable either way: the variant names the shop's barter window alone.
        Assert.AreEqual("backdrop.char_maint", SteamwovenKitComposer.Screen(plan, set, SteamwovenKitScreen.CharacterEditor).Value!.Body.PartId);
    }

    [TestMethod]
    [DataRow(SteamwovenKitScreen.CharacterEditor, "backdrop.char_maint", null)]
    [DataRow(SteamwovenKitScreen.OpeningShop, "backdrop.barter", null)]
    [DataRow(SteamwovenKitScreen.OpeningShop, "backdrop.inventor", null)]
    [DataRow(SteamwovenKitScreen.OpeningShop, "backdrop.barter_follower", SteamwovenKitWindow.BarterFollower)]
    [DataRow(SteamwovenKitScreen.OpeningShop, "backdrop.inventor", SteamwovenKitWindow.BarterFollower)]
    public void A_window_body_screen_with_any_piece_missing_has_no_kit_screen_and_names_the_piece(SteamwovenKitScreen screen, string missingPart, SteamwovenKitWindow? variant)
    {
        var plan = Screen(1920, 1080);
        var result = SteamwovenKitComposer.Screen(plan, Full(SteamwovenStep.Half, missingPart), screen, null, variant);
        Assert.IsFalse(result.Complete);
        CollectionAssert.AreEqual(new[] { missingPart }, result.Missing.ToArray());
    }

    [TestMethod]
    public void The_opening_shop_with_the_plain_follower_background_missing_is_still_a_kit_screen_for_a_plain_merchant()
    {
        // Only the variant asked for is needed: a set without the follower side composes the plain merchant's shop (the same rule as the barter window itself).
        var plan = Screen(1920, 1080);
        var set = Full(SteamwovenStep.Half, "backdrop.barter_follower");
        Assert.IsTrue(SteamwovenKitComposer.Screen(plan, set, SteamwovenKitScreen.OpeningShop).Complete);
        Assert.IsFalse(SteamwovenKitComposer.Screen(plan, set, SteamwovenKitScreen.OpeningShop, null, SteamwovenKitWindow.BarterFollower).Complete);
    }

    [TestMethod]
    public void A_window_body_screen_with_a_wrong_sized_piece_has_no_kit_screen()
    {
        var plan = Screen(1920, 1080);
        var full = Full(SteamwovenStep.Half);
        var parts = full.Ids.Select(id => { full.TryGet(id, out var part); return id == "backdrop.inventor" ? new SteamwovenKitPart(part.Id, part.Width, part.Height - 1) : part; }).ToList();
        var set = SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", parts);
        var result = SteamwovenKitComposer.Screen(plan, set, SteamwovenKitScreen.OpeningShop);
        Assert.IsFalse(result.Complete);
        CollectionAssert.AreEqual(new[] { "backdrop.inventor (wrong size)" }, result.Missing.ToArray());
        Assert.IsTrue(SteamwovenKitComposer.Screen(plan, set, SteamwovenKitScreen.CharacterEditor).Complete, "the editor does not use the inventory's piece");
    }

    [TestMethod]
    public void The_editor_and_the_shop_draw_none_of_their_own_backdrop_arts_over_a_kit_screen_and_the_strips_and_the_window_s_art_without()
    {
        CollectionAssert.AreEquivalent(new[] { 336, 335, 22 }, SteamwovenKitComposer.OwnBackdropArts(SteamwovenKitScreen.CharacterEditor, false).ToArray());
        CollectionAssert.AreEquivalent(new[] { 336, 335, 235, 221 }, SteamwovenKitComposer.OwnBackdropArts(SteamwovenKitScreen.OpeningShop, false).ToArray());
        Assert.AreEqual(0, SteamwovenKitComposer.OwnBackdropArts(SteamwovenKitScreen.CharacterEditor, true).Count);
        Assert.AreEqual(0, SteamwovenKitComposer.OwnBackdropArts(SteamwovenKitScreen.OpeningShop, true).Count);
        Assert.IsNull(SteamwovenKitTable.Screens[SteamwovenKitScreen.CharacterEditor].Body);
        Assert.AreEqual(SteamwovenKitWindow.Character, SteamwovenKitTable.Screens[SteamwovenKitScreen.CharacterEditor].BodyWindow);
        Assert.AreEqual(SteamwovenKitWindow.Barter, SteamwovenKitTable.Screens[SteamwovenKitScreen.OpeningShop].BodyWindow);
    }

    [TestMethod]
    public void The_save_screen_s_message_box_is_the_bottom_strip_below_the_middle_window_s_47_rows()
    {
        var box = AreaSaveListArtLayout.MessageBox;
        Assert.AreEqual((200, 488, 400, 112), box);
        // The strip art's middle window is 400 x 47 at the strip's top; the box is the rest of the strip below it, up to the screen's bottom edge.
        var middle = AreaSaveListArtLayout.BottomStripParts[0];
        Assert.AreEqual((middle.X, middle.Y + middle.Height, middle.Width), (box.X, box.Y, box.Width));
        Assert.AreEqual(AreaSaveListArtLayout.ScreenHeight, box.Y + box.Height);
    }

    [TestMethod]
    public void The_hud_strips_lay_the_hardware_parts_on_the_6_px_grid_inside_the_strip_and_every_part_is_sized()
    {
        var sizes = HardwareSizes.ToDictionary(hardware => hardware.Id);
        foreach (var (strip, height) in new[] { (AreaBarStrip.Top, 150), (AreaBarStrip.Bottom, 570) })
        {
            var layers = SteamwovenKitTable.Strips[strip].Layers;
            Assert.IsTrue(layers.Count > 0, strip.ToString());
            Assert.AreEqual(layers.Count, layers.Distinct().Count(), "a part is laid once at a place");
            foreach (var layer in layers)
            {
                if (SteamwovenKitTable.IsTopRivet(layer.Part)) continue;   // between the grid's steps, on the original's place (TopStripRivetsStandOnTheOriginals)
                Assert.IsTrue(sizes.ContainsKey(layer.Part), layer.Part);
                var (width, partHeight) = (sizes[layer.Part].Width, sizes[layer.Part].Height);
                Assert.AreEqual(0, layer.MasterX % 6, layer.Part + " x on the 6 px grid");
                Assert.AreEqual(0, layer.MasterY % 6, layer.Part + " y on the 6 px grid");
                Assert.AreEqual(0, width % 6, layer.Part + " width on the 6 px grid");
                Assert.AreEqual(0, partHeight % 6, layer.Part + " height on the 6 px grid");
                Assert.IsTrue(layer.MasterX >= 0 && layer.MasterY >= 0 && layer.MasterY + partHeight <= height, layer.Part + " inside the strip's height");
                // Inside the strip's 2880 px, except the top strip's right plate: its 948 px canvas (the original's plate on the 6 px grid) starts at 1938 and its last 6 px are padding the draw clips away.
                Assert.IsTrue(layer.MasterX + width <= SteamwovenKitTable.CompositionMasterWidth + (layer.Part == "hardware.hud_plate_right" ? 6 : 0), layer.Part + " inside the strip's width");
            }
        }
        // Every sized part is laid somewhere, so a part of the manifest never lies unused.
        var laid = SteamwovenKitTable.Strips.Values.SelectMany(spec => spec.Layers).Concat(SteamwovenKitTable.MenuTopLayers).Concat(SteamwovenKitTable.MenuBottomLayers).Select(layer => layer.Part).ToHashSet();
        CollectionAssert.AreEquivalent(sizes.Keys.ToList(), laid.ToList());
    }

    [TestMethod]
    [DataRow(3840, 2160, SteamwovenStep.One)]
    [DataRow(1920, 1080, SteamwovenStep.Half)]
    [DataRow(2560, 1440, SteamwovenStep.TwoThirds)]
    public void Each_hud_strip_composes_every_hardware_layer_inside_its_clip_and_a_missing_one_leaves_the_generated_chrome(int width, int height, SteamwovenStep step)
    {
        var plan = Plan(width, height);
        foreach (var strip in new[] { AreaBarStrip.Top, AreaBarStrip.Bottom })
        {
            var spec = SteamwovenKitTable.Strips[strip];
            var composed = SteamwovenKitComposer.Strip(plan, Full(step), strip).Value!;
            Assert.AreEqual(spec.Layers.Count, composed.Layers.Count);
            var rect = strip == AreaBarStrip.Top ? plan.Column.TopStrip : plan.Column.BottomStrip;
            for (var i = 0; i < composed.Layers.Count; i++)
            {
                var (layer, laid) = (composed.Layers[i], spec.Layers[i]);
                Assert.AreEqual(laid.Part, layer.PartId);
                Assert.IsTrue(layer.Clip.Width > 0 && layer.Clip.Height > 0, layer.PartId + " shows");
                Assert.IsTrue(layer.Clip.X >= rect.X && layer.Clip.Right <= rect.Right && layer.Clip.Y >= rect.Y && layer.Clip.Bottom <= rect.Bottom, layer.PartId);
                // The layer starts where its master position says: the strip's corner plus the position in device pixels (rounded from the master pixels at the plan's scale).
                var factor = (double)rect.Width / SteamwovenKitTable.CompositionMasterWidth;
                if (laid.Button is null)   // an anchored ring stands by its button (BottomStripRingsStandOnTheirButtons, TopStripRingsStandOnTheirButtons), not by its grid position
                    Assert.IsTrue(Math.Abs(layer.Rect.X - (rect.X + (laid.MasterX) * factor)) <= 1 && Math.Abs(layer.Rect.Y - (rect.Y + (laid.MasterY) * factor)) <= 1, $"{layer.PartId} at ({laid.MasterX}, {laid.MasterY}) is at {layer.Rect}");
            }
            var gone = spec.Layers[0].Part;
            var result = SteamwovenKitComposer.Strip(plan, Full(step, gone), strip);
            Assert.IsFalse(result.Complete);
            CollectionAssert.Contains(result.Missing.ToList(), gone);
        }
    }

    [TestMethod]
    public void The_menu_strips_lay_their_hardware_on_the_6_px_grid_inside_the_strip_and_every_two_strip_screen_shares_the_layers()
    {
        var sizes = HardwareSizes.ToDictionary(hardware => hardware.Id);
        foreach (var (layers, height) in new[] { (SteamwovenKitTable.MenuTopLayers, 150), (SteamwovenKitTable.MenuBottomLayers, 570) })
        {
            Assert.IsTrue(layers.Count > 0);
            Assert.AreEqual(layers.Count, layers.Distinct().Count(), "a part is laid once at a place");
            foreach (var layer in layers)
            {
                if (SteamwovenKitTable.IsTopRivet(layer.Part)) continue;   // between the grid's steps, on the original's place (TopStripRivetsStandOnTheOriginals)
                var (width, partHeight) = (sizes[layer.Part].Width, sizes[layer.Part].Height);
                Assert.AreEqual(0, layer.MasterX % 6, layer.Part + " x on the 6 px grid");
                Assert.AreEqual(0, layer.MasterY % 6, layer.Part + " y on the 6 px grid");
                Assert.AreEqual(0, width % 6, layer.Part + " width on the 6 px grid");
                Assert.AreEqual(0, partHeight % 6, layer.Part + " height on the 6 px grid");
                Assert.IsTrue(layer.MasterX >= 0 && layer.MasterX + width <= SteamwovenKitTable.CompositionMasterWidth && layer.MasterY >= 0 && layer.MasterY + partHeight <= height, layer.Part + " inside the strip");
            }
        }
        // The plates stand over the strip's two ends and meet its edges; the rivets (the HUD top strip's part) are laid over them.
        Assert.AreEqual("hardware.menu_plate_left", SteamwovenKitTable.MenuTopLayers[0].Part);
        Assert.AreEqual(SteamwovenKitTable.CompositionMasterWidth, SteamwovenKitTable.MenuTopLayers[1].MasterX + sizes["hardware.menu_plate_right"].Width);
        Assert.IsTrue(SteamwovenKitTable.MenuTopLayers.Skip(2).SequenceEqual(SteamwovenKitTable.TopRivets));
        foreach (var screen in SteamwovenKitTable.Screens.Values)
        {
            Assert.AreSame(SteamwovenKitTable.MenuTopLayers, screen.TopLayers);
            Assert.AreSame(SteamwovenKitTable.MenuBottomLayers, screen.BottomLayers);
        }
    }

    [TestMethod]
    [DataRow(SteamwovenKitScreen.SaveLoad, 1920, 1080, SteamwovenStep.Half)]
    [DataRow(SteamwovenKitScreen.PremadeBrowser, 3840, 2160, SteamwovenStep.One)]
    [DataRow(SteamwovenKitScreen.OpeningShop, 2560, 1440, SteamwovenStep.TwoThirds)]
    public void A_two_strip_screen_lays_the_strip_hardware_scaled_with_its_strips_and_a_missing_part_makes_the_screen_missing(SteamwovenKitScreen screen, int width, int height, SteamwovenStep step)
    {
        var plan = Screen(width, height);
        var composed = SteamwovenKitComposer.Screen(plan, Full(step), screen).Value!;
        var spec = SteamwovenKitTable.Screens[screen];
        Assert.AreEqual(spec.TopLayers!.Count + spec.BottomLayers!.Count, composed.Layers!.Count);
        Assert.AreEqual(composed.Draws.Count + composed.Layers.Count, composed.AllDraws.Count, "the strips and the body keep their own list");
        CollectionAssert.AreEqual(spec.TopLayers.Concat(spec.BottomLayers).Select(layer => layer.Part).ToArray(), composed.Layers.Select(draw => draw.PartId).ToArray());
        for (var i = 0; i < composed.Layers.Count; i++)
        {
            var onTop = i < spec.TopLayers.Count;
            var (draw, laid, strip, masterHeight) = (composed.Layers[i], onTop ? spec.TopLayers[i] : spec.BottomLayers[i - spec.TopLayers.Count], onTop ? composed.Top : composed.Bottom, onTop ? 150 : 570);
            var (sx, sy) = ((double)strip.Rect.Width / SteamwovenKitTable.CompositionMasterWidth, (double)strip.Rect.Height / masterHeight);
            Assert.IsTrue(draw.Clip.Width > 0 && draw.Clip.Height > 0, draw.PartId + " shows");
            Assert.IsTrue(draw.Rect.X >= strip.Rect.X && draw.Rect.Right <= strip.Rect.Right && draw.Rect.Y >= strip.Rect.Y && draw.Rect.Bottom <= strip.Rect.Bottom, draw.PartId + " lies inside its strip");
            // The strip is stretched to its rectangle, so its hardware is: the position scales by the strip's ratio on each axis.
            // An anchored ring stands by the dome of its button (TwoStripScreenRingsStandOnTheDomeOfTheirButtons), not by its grid position.
            if (laid.Button is null)
                Assert.IsTrue(Math.Abs(draw.Rect.X - (strip.Rect.X + laid.MasterX * sx)) <= 1 && Math.Abs(draw.Rect.Y - (strip.Rect.Y + laid.MasterY * sy)) <= 1, $"{draw.PartId} at ({laid.MasterX}, {laid.MasterY}) is at {draw.Rect}");
        }
        foreach (var gone in new[] { "hardware.menu_plate_left", "hardware.menu_ring", "hardware.hud_top_rivet" })
        {
            var result = SteamwovenKitComposer.Screen(plan, Full(step, gone), screen);
            Assert.IsFalse(result.Complete, gone);
            CollectionAssert.Contains(result.Missing.ToList(), gone);
        }
    }

    [TestMethod]
    public void The_table_names_only_ids_that_are_safe_file_names_and_parts_of_the_manifest()
    {
        var ids = SteamwovenKitTable.Strips.Values.SelectMany(strip => new[] { strip.Board, strip.ShadowLeft, strip.ShadowRight }.OfType<string>().Concat(strip.Layers.Select(layer => layer.Part)))
            .Concat(SteamwovenKitTable.Windows.Values.SelectMany(window => window.Pieces.Select(piece => piece.Part)))
            .Concat(SteamwovenKitTable.Plates.Values).Concat(SteamwovenKitTable.ButtonFaces.Values).Concat(SteamwovenKitTable.Sheets.Values.Concat(SteamwovenKitTable.ReadingSheets.Values).Select(sheet => sheet.Part)).Concat(SteamwovenKitTable.Covers.Values.Select(cover => cover.Part))
            .Concat(SteamwovenKitTable.Screens.Values.SelectMany(screen => new[] { screen.TopStrip, screen.Body, screen.BottomStrip }.OfType<string>()))
            .Concat(SteamwovenKitTable.MenuTopLayers.Concat(SteamwovenKitTable.MenuBottomLayers).Select(layer => layer.Part)).ToList();
        Assert.IsTrue(ids.All(SteamwovenKitSet.ValidId));
        // Every id is a row of the committed kit manifest (identifiers only), so a renamed part cannot leave the table behind.
        var manifest = System.IO.File.ReadAllText(FindKit());
        foreach (var id in ids) Assert.IsTrue(manifest.Contains($"\"id\": \"{id}\""), id);
    }

    private static string FindKit()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !System.IO.File.Exists(System.IO.Path.Combine(directory.FullName, "tools", "steamwoven_ui", "kit.json"))) directory = directory.Parent;
        return System.IO.Path.Combine(directory!.FullName, "tools", "steamwoven_ui", "kit.json");
    }

    [TestMethod]
    [DataRow("x1", SteamwovenStep.One)]
    [DataRow("x2-3", SteamwovenStep.TwoThirds)]
    [DataRow("x1-2", SteamwovenStep.Half)]
    [DataRow("x1-3", SteamwovenStep.Third)]
    public void A_step_has_the_bake_tools_folder_name(string name, SteamwovenStep step) => Assert.AreEqual(name, SteamwovenKitSet.FolderName(step));

    [TestMethod]
    [DataRow("board.inttop", true)]
    [DataRow("a/b_c-d.e", true)]
    [DataRow("../x", false)]
    [DataRow("/abs", false)]
    [DataRow(".hidden", false)]
    [DataRow("a\\b", false)]
    [DataRow("a//b", false)]
    [DataRow("", false)]
    [DataRow("a b", false)]
    public void Part_ids_that_could_leave_the_folder_are_refused(string id, bool valid) => Assert.AreEqual(valid, SteamwovenKitSet.ValidId(id));

    private static string Folder() => Directory.CreateTempSubdirectory("arc-kit-").FullName;

    private static void WriteSet(string root, SteamwovenStep step, string manifestParts, params string[] files)
    {
        var directory = System.IO.Path.Combine(root, SteamwovenKitSet.FolderName(step));
        Directory.CreateDirectory(directory);
        var scale = SteamwovenGrid.StepScale(step);
        File.WriteAllText(System.IO.Path.Combine(directory, "manifest.json"), $$"""{"schema":1,"step":"{{SteamwovenKitSet.FolderName(step)}}","ratio":[{{scale.Numerator}},{{scale.Denominator}}],"parts":[{{manifestParts}}]}""");
        foreach (var file in files) File.WriteAllBytes(System.IO.Path.Combine(directory, file + ".png"), [0]);
    }

    [TestMethod]
    public void A_set_reads_its_manifest_and_leaves_out_parts_with_a_bad_size_or_no_file()
    {
        var root = Folder();
        try
        {
            WriteSet(root, SteamwovenStep.Half,
                """{"id":"board.inttop","master":{"size":[2880,150],"sha256":"x"},"size":[1440,75]},{"id":"bad.size","master":{"size":[600,600],"sha256":"x"},"size":[301,300]},{"id":"nofile","master":{"size":[60,60],"sha256":"x"},"size":[30,30]},{"id":"../evil","master":{"size":[60,60],"sha256":"x"},"size":[30,30]},{"id":"off.grid","master":{"size":[61,60],"sha256":"x"},"size":[30,30]}""",
                "board.inttop", "bad.size", "off.grid");
            var set = SteamwovenKitSet.Read(root, SteamwovenStep.Half, out var problem)!;
            Assert.IsNotNull(set);
            Assert.AreEqual(1, set.Count);
            Assert.IsTrue(set.TryGet("board.inttop", out var part)); Assert.AreEqual((1440, 75), (part.Width, part.Height));
            StringAssert.Contains(problem, "bad.size"); StringAssert.Contains(problem, "nofile"); StringAssert.Contains(problem, "off.grid");
            Assert.AreEqual(System.IO.Path.Combine(root, "x1-2", "board.inttop.png"), set.PathOf("board.inttop"));
        }
        finally { Directory.Delete(root, true); }
    }

    [TestMethod]
    public void A_set_of_schema_2_says_which_parts_are_webp()
    {
        var root = Folder();
        try
        {
            static string Part(string id, string more) => $$"""{"id":"{{id}}","master":{"size":[60,60],"sha256":"x"},"size":[30,30]{{more}}}""";
            WriteSet(root, SteamwovenStep.Half, string.Join(",", Part("a", ""), Part("b", ""","format":"webp" """), Part("c", ""","format":"webp" """), Part("d", ""","format":"jpg" """), Part("e", ""","format":7""")), "a", "c", "d", "e");
            var directory = System.IO.Path.Combine(root, "x1-2");
            var manifest = System.IO.Path.Combine(directory, "manifest.json");
            File.WriteAllBytes(System.IO.Path.Combine(directory, "b.webp"), [0]);
            Assert.IsFalse(SteamwovenKitSet.Read(root, SteamwovenStep.Half, out _)!.Has("b"), "schema 1 has PNG parts only");
            File.WriteAllText(manifest, File.ReadAllText(manifest).Replace("\"schema\":1", "\"schema\":2"));
            var set = SteamwovenKitSet.Read(root, SteamwovenStep.Half, out _)!;
            CollectionAssert.AreEquivalent(new[] { "a", "b" }, set.Ids.ToArray());
            CollectionAssert.AreEquivalent(new[] { "c", "d", "e" }, set.LeftOut.ToArray(), "a WebP that is not there, and formats nobody knows");
            Assert.AreEqual((System.IO.Path.Combine(directory, "a.png"), System.IO.Path.Combine(directory, "b.webp")), (set.PathOf("a"), set.PathOf("b")));
        }
        finally { Directory.Delete(root, true); }
    }

    [TestMethod]
    public void A_set_of_another_step_a_missing_or_a_broken_manifest_reads_as_no_set()
    {
        var root = Folder();
        try
        {
            Assert.IsNull(SteamwovenKitSet.Read(root, SteamwovenStep.One, out var missing)); StringAssert.Contains(missing, "manifest");
            WriteSet(root, SteamwovenStep.Half, "");
            // The manifest of the half step sits in the third's folder: the ratio says it is not that set.
            Directory.CreateDirectory(System.IO.Path.Combine(root, "x1-3"));
            File.Copy(System.IO.Path.Combine(root, "x1-2", "manifest.json"), System.IO.Path.Combine(root, "x1-3", "manifest.json"));
            Assert.IsNull(SteamwovenKitSet.Read(root, SteamwovenStep.Third, out var other)); StringAssert.Contains(other, "not the set of this step");
            File.WriteAllText(System.IO.Path.Combine(root, "x1-2", "manifest.json"), "{not json");
            Assert.IsNull(SteamwovenKitSet.Read(root, SteamwovenStep.Half, out var broken)); StringAssert.Contains(broken, "does not parse");
            File.WriteAllText(System.IO.Path.Combine(root, "x1-2", "manifest.json"), """{"schema":3,"parts":[]}""");
            Assert.IsNull(SteamwovenKitSet.Read(root, SteamwovenStep.Half, out var schema)); StringAssert.Contains(schema, "schema 1");
        }
        finally { Directory.Delete(root, true); }
    }

    [TestMethod]
    public void The_root_is_the_environment_folder_or_the_ignored_baked_folder_found_on_the_way_up_or_none()
    {
        var root = Folder();
        try
        {
            var baked = System.IO.Path.Combine(root, "local", "steamwoven-ui", "baked");
            Directory.CreateDirectory(baked);
            var worktree = Directory.CreateDirectory(System.IO.Path.Combine(root, ".claude", "worktrees", "w", "tools")).FullName;
            Assert.AreEqual(baked, SteamwovenKitRoot.Resolve(null, ["/nonexistent-arc", worktree]));
            Assert.AreEqual(root, SteamwovenKitRoot.Resolve(root, [worktree]));
            Assert.IsNull(SteamwovenKitRoot.Resolve(System.IO.Path.Combine(root, "missing"), [worktree]));
            Assert.IsNull(SteamwovenKitRoot.Resolve("off", [worktree]));
            Assert.IsNull(SteamwovenKitRoot.Resolve(null, ["/nonexistent-arc"]));
            // A packaged game's own folder is the last resort, after the environment and the checkout.
            var installed = Directory.CreateDirectory(System.IO.Path.Combine(root, "user", "steamwoven-ui", "baked")).FullName;
            Assert.AreEqual(installed, SteamwovenKitRoot.Resolve(null, ["/nonexistent-arc"], [System.IO.Path.Combine(root, "missing"), installed]));
            Assert.AreEqual(baked, SteamwovenKitRoot.Resolve(null, [worktree], [installed]));
            Assert.AreEqual(root, SteamwovenKitRoot.Resolve(root, [worktree], [installed]));
        }
        finally { Directory.Delete(root, true); }
    }

    private static System.Text.Json.JsonElement KitManifest()
    {
        for (var directory = new System.IO.DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var path = System.IO.Path.Combine(directory.FullName, "tools", "steamwoven_ui", "kit.json");
            if (System.IO.File.Exists(path)) return System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(path)).RootElement.Clone();
        }
        throw new System.IO.FileNotFoundException("tools/steamwoven_ui/kit.json not found above " + AppContext.BaseDirectory);
    }

    /// <summary>ARC-UI-7121: no part of the kit is drawn point sampled while its baked rows are not the device's rows: a part exact across only repeated or dropped a row, a tear across its picture. The parts that do not fit the grid in
    /// height are named, so that a new one is seen: they are drawn linear.</summary>
    [TestMethod]
    public void NoPartExactAcrossOnlyIsDrawnPointSampled()
    {
        var across = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var part in KitManifest().GetProperty("parts").EnumerateArray())
        {
            var id = part.GetProperty("id").GetString()!;
            if (SteamwovenKitTable.PartUnits(id) is not { } units) continue;
            var size = part.GetProperty("size");
            if (size.ValueKind != System.Text.Json.JsonValueKind.Array) continue;
            foreach (var step in Enum.GetValues<Arcanum.Presentation.Steamwoven.SteamwovenStep>())
            {
                var baked = (Width: Arcanum.Presentation.Steamwoven.SteamwovenGrid.BakedLength(size[0].GetInt32(), step), Height: Arcanum.Presentation.Steamwoven.SteamwovenGrid.BakedLength(size[1].GetInt32(), step));
                var ratio = Arcanum.Presentation.Steamwoven.SteamwovenGrid.StepScale(step);
                var scale = 3.6f * ratio.Numerator / ratio.Denominator;
                if (MathF.Abs(units.Width * scale - baked.Width) > 0.01f || MathF.Abs(units.Height * scale - baked.Height) <= 0.01f) continue;
                across.Add(id);
                Assert.IsFalse(Arcanum.Presentation.Steamwoven.SteamwovenGrid.IsExactDraw(baked, (units.Width, units.Height), scale), $"{id} at {step}");
            }
        }
        CollectionAssert.AreEqual(new[] { "fixture.doll_pit", "fixture.mt_ruler", "fixture.name_pit", "fixture.sheet_name_box", "glyph.cvr_shield" }, across.ToArray(), string.Join(", ", across));
    }

    /// <summary>ARC-UI-3098: the runtime's fixture table is the manifest's: the same ids, each at the master size of its unit size on the 6 px grid.</summary>
    [TestMethod]
    public void The_fixture_table_is_the_manifest_s_fixtures_at_the_size_of_their_place()
    {
        var parts = KitManifest().GetProperty("parts").EnumerateArray().ToDictionary(part => part.GetProperty("id").GetString()!);
        foreach (var (id, units) in SteamwovenKitTable.FixtureUnits)
        {
            Assert.IsTrue(parts.TryGetValue(id, out var part), id + " is a manifest part");
            Assert.AreEqual("placed", part.GetProperty("size_basis").GetString(), id);
            Assert.AreEqual(SteamwovenKitTable.MasterOf(units.Width), part.GetProperty("size")[0].GetInt32(), id + " width");
            Assert.AreEqual(SteamwovenKitTable.MasterOf(units.Height), part.GetProperty("size")[1].GetInt32(), id + " height");
        }
        var placed = parts.Values.Where(part => part.GetProperty("size_basis").GetString() == "placed").Select(part => part.GetProperty("id").GetString()!).Order().ToArray();
        CollectionAssert.AreEqual(placed, SteamwovenKitTable.FixtureUnits.Keys.Order().ToArray(), "every placed part of the manifest is in the table");
        Assert.AreEqual(1164, SteamwovenKitTable.MasterOf(324));
        Assert.AreEqual(114, SteamwovenKitTable.MasterOf(32));
    }

    /// <summary>ARC-UI-5480: each worn slot's cover art has its kit part, at the art's size on the manifest, held by every window with a doll and by no other.</summary>
    [TestMethod]
    public void Every_empty_worn_slot_has_a_kit_cover_in_the_windows_with_a_doll()
    {
        var parts = KitManifest().GetProperty("parts").EnumerateArray().ToDictionary(part => part.GetProperty("id").GetString()!);
        CollectionAssert.AreEquivalent(AreaInventoryArtLayout.Covers.Values.ToArray(), SteamwovenKitTable.SlotCovers.Keys.ToArray());
        CollectionAssert.AreEquivalent(SteamwovenKitTable.SlotCovers.Values.ToArray(), SteamwovenKitTable.SlotCoverUnits.Keys.ToArray());
        foreach (var (art, id) in SteamwovenKitTable.SlotCovers)
        {
            var units = SteamwovenKitTable.SlotCoverUnits[id];
            Assert.AreEqual(units, SteamwovenKitTable.PartUnits(id), id);
            Assert.AreEqual(art.ToString(System.Globalization.CultureInfo.InvariantCulture), parts[id].GetProperty("source_arts")[0].GetString(), id);
            Assert.AreEqual((SteamwovenKitTable.MasterOf(units.Width), SteamwovenKitTable.MasterOf(units.Height)), (parts[id].GetProperty("size")[0].GetInt32(), parts[id].GetProperty("size")[1].GetInt32()), id);
            // The art is the slot's own size, a unit or two apart at most.
            var rect = AreaInventoryDrag.SlotRects[AreaInventoryArtLayout.Covers.Single(pair => pair.Value == art).Key];
            Assert.IsTrue(Math.Abs(units.Width - rect.Width) <= 2 && Math.Abs(units.Height - rect.Height) <= 2, id);
        }
        foreach (var window in Enum.GetValues<SteamwovenKitWindow>())
        {
            var doll = window is SteamwovenKitWindow.Inventory or SteamwovenKitWindow.Loot or SteamwovenKitWindow.Barter or SteamwovenKitWindow.BarterFollower;
            Assert.AreEqual(doll ? 9 : 0, SteamwovenKitTable.PartsOf(window).Count(SteamwovenKitTable.SlotCoverUnits.ContainsKey), window.ToString());
        }
    }

    /// <summary>ARC-UI-3338: every marker art of the world map has its kit part, at the art's size on the manifest, held by the world map and by no other window; no second frame is wired (the original draws none).</summary>
    [TestMethod]
    public void Every_map_marker_has_a_kit_part_in_the_world_map_alone()
    {
        var parts = KitManifest().GetProperty("parts").EnumerateArray().ToDictionary(part => part.GetProperty("id").GetString()!);
        int[] drawn = [.. AreaWorldMapArtLayout.NoteTypeArts, AreaWorldMapArtLayout.PartyArt, AreaWorldMapArtLayout.AreaArt, AreaWorldMapArtLayout.WaypointArt, AreaWorldMapArtLayout.NewAreaArt];
        CollectionAssert.AreEquivalent(drawn, SteamwovenKitTable.MapMarkers.Keys.ToArray());
        CollectionAssert.AreEquivalent(SteamwovenKitTable.MapMarkers.Values.ToArray(), SteamwovenKitTable.MapMarkerUnits.Keys.ToArray());
        foreach (var (art, id) in SteamwovenKitTable.MapMarkers)
        {
            var units = SteamwovenKitTable.MapMarkerUnits[id];
            Assert.AreEqual(units, SteamwovenKitTable.PartUnits(id), id);
            Assert.AreEqual(art.ToString(System.Globalization.CultureInfo.InvariantCulture), parts[id].GetProperty("source_arts")[0].GetString(), id);
            Assert.AreEqual((SteamwovenKitTable.MasterOf(units.Width), SteamwovenKitTable.MasterOf(units.Height)), (parts[id].GetProperty("size")[0].GetInt32(), parts[id].GetProperty("size")[1].GetInt32()), id);
            Assert.IsNull(SteamwovenKitTable.PartUnits(id + "_lit"), id);
        }
        foreach (var window in Enum.GetValues<SteamwovenKitWindow>())
            Assert.AreEqual(window == SteamwovenKitWindow.WorldMap ? 8 : 0, SteamwovenKitTable.PartsOf(window).Count(SteamwovenKitTable.MapMarkerUnits.ContainsKey), window.ToString());
        Assert.IsFalse(SteamwovenKitTable.NeedsEveryPart(SteamwovenKitWindow.WorldMap), "a missing marker leaves its art, the kit's background stays");
        // A set without one marker, or with one of a wrong size, gives none for it.
        var step = SteamwovenStep.Half;
        int B(int units) => SteamwovenGrid.BakedLength(SteamwovenKitTable.MasterOf(units), step);
        var set = SteamwovenKitSet.FromParts(step, "/kit/x1-2", [new("glyph.mm_locnew", B(11), B(11)), new("glyph.mm_loc", B(9), B(9) + 1)]);
        Assert.IsNotNull(SteamwovenKitComposer.Fixture(set, "glyph.mm_locnew"));
        Assert.AreEqual((11, 11), SteamwovenKitTable.PartUnits("glyph.mm_cross"));
        Assert.IsNull(SteamwovenKitComposer.Fixture(set, "glyph.mm_loc"));
        Assert.IsNull(SteamwovenKitComposer.Fixture(set, "glyph.mm_wayp"));
    }

    /// <summary>The map's brass cover and the two sheets of the component boxes: each is the manifest's part of its art, held by its one window, taken at the table's size alone; a window without one keeps the kit's background.</summary>
    [TestMethod]
    public void The_map_cover_and_the_component_sheets_belong_to_their_windows_and_leave_their_arts_when_missing()
    {
        var parts = KitManifest().GetProperty("parts").EnumerateArray().ToDictionary(part => part.GetProperty("id").GetString()!);
        var step = SteamwovenStep.Half;
        foreach (var (id, art, window) in new[] { (SteamwovenKitTable.MapCover, AreaWorldMapArtLayout.CoverArt, SteamwovenKitWindow.WorldMap),
            ("hardware.schem_no_item", AreaSchematicWindowLayout.MissingOverlayArt, SteamwovenKitWindow.Schematic), ("hardware.schem_have_item", AreaSchematicWindowLayout.FoundOverlayArt, SteamwovenKitWindow.Schematic) })
        {
            var (width, height) = (parts[id].GetProperty("size")[0].GetInt32(), parts[id].GetProperty("size")[1].GetInt32());
            var units = SteamwovenKitTable.PartUnits(id)!.Value;
            Assert.AreEqual((width, height), (SteamwovenKitTable.MasterOf(units.Width), SteamwovenKitTable.MasterOf(units.Height)), id);
            Assert.AreEqual(art.ToString(System.Globalization.CultureInfo.InvariantCulture), parts[id].GetProperty("source_arts")[0].GetString(), id);
            foreach (var other in Enum.GetValues<SteamwovenKitWindow>()) Assert.AreEqual(other == window, SteamwovenKitTable.PartsOf(other).Contains(id), $"{id} in {other}");
            Assert.IsFalse(SteamwovenKitTable.NeedsEveryPart(window), id);
            var (w, h) = (SteamwovenGrid.BakedLength(width, step), SteamwovenGrid.BakedLength(height, step));
            Assert.AreEqual(id, SteamwovenKitComposer.Fixture(SteamwovenKitSet.FromParts(step, "/kit/x1-2", [new(id, w, h)]), id)?.Id);
            Assert.IsNull(SteamwovenKitComposer.Fixture(SteamwovenKitSet.FromParts(step, "/kit/x1-2", [new(id, w, h + 1)]), id), id);
            Assert.IsNull(SteamwovenKitComposer.Fixture(SteamwovenKitSet.FromParts(step, "/kit/x1-2", [new("fixture.gear_hat", 1, 1)]), id), id);
        }
        CollectionAssert.AreEquivalent(new[] { AreaSchematicWindowLayout.MissingOverlayArt, AreaSchematicWindowLayout.FoundOverlayArt }, SteamwovenKitTable.ComponentOverlays.Keys.ToArray());
        // The cover's lower edge is the map view's: a part laid lower would be cut, one laid higher would leave the picture showing between the two halves of the bracket.
        var cover = SteamwovenKitTable.MapCoverPlace;
        Assert.AreEqual((294f, 341f), (cover.X, cover.Y));
        Assert.AreEqual(744 / 3.6, cover.Width, 1e-4);
        Assert.AreEqual(AreaWorldMapArtLayout.View.Y + AreaWorldMapArtLayout.View.Height, cover.Y + cover.Height, 1e-4);
        // The sheets lie between the lines of the drawn boxes: DRAWN of tools/steamwoven_ui/schematics/slot_overlay.py.
        var tool = System.IO.File.ReadAllText(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(FindKit())!, "schematics", "slot_overlay.py"));
        var inside = SteamwovenKitTable.ComponentBoxInside;
        StringAssert.Contains(tool, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"DRAWN = ({inside.Left:F1}, {inside.Top:F2}, {inside.Right:F2}, {inside.Bottom:F2})"));
        // The window squeezes the paper's 1920 x 1374 master px into 533 x 381 units, and the sheets with it: a master point keeps its share of the paper.
        foreach (var slot in new[] { 0, 1 })
        {
            var corner = AreaSchematicWindowLayout.Slot(slot);
            var place = SteamwovenKitTable.ComponentOverlayPlace(corner.X, corner.Y);
            Assert.AreEqual((corner.X + inside.Left - 193) * 3.6 / 1920, (place.X - 193) / 533, 1e-6, "left");
            Assert.AreEqual((corner.X + inside.Right - 193) * 3.6 / 1920, (place.X + place.Width - 193) / 533, 1e-6, "right");
            Assert.AreEqual((corner.Y + inside.Top - 6) * 3.6 / 1374, (place.Y - 6) / 381, 1e-6, "top");
            Assert.AreEqual((corner.Y + inside.Bottom - 6) * 3.6 / 1374, (place.Y + place.Height - 6) / 381, 1e-6, "bottom");
        }
    }

    /// <summary>ARC-UI-5414: the loot and barter windows hold the hero's doll parts, and lay them with the hero's toggle on the doll at the places art 341 paints them, none on the bag.</summary>
    [TestMethod]
    public void The_heros_doll_frames_belong_to_the_doll_view_of_the_loot_and_barter_windows()
    {
        var parts = SteamwovenKitTable.HeroDollParts(true);
        // The original's places; the weight plate's takes back a fraction of a unit, the frames stand on theirs but for the window corner's rounding (ARC-UI-5443).
        var original = new[] { (Id: "fixture.name_pit", X: 404, Y: 24), (Id: "fixture.doll_pit", X: 356, Y: 101), (Id: "fixture.weapon_frame", X: 369, Y: 311), (Id: "fixture.shield_frame", X: 594, Y: 311) };
        CollectionAssert.AreEqual(original.Select(part => part.Id).ToArray(), parts.Select(part => part.Id).ToArray());
        foreach (var (part, at) in parts.Zip(original)) Assert.IsTrue(Math.Abs(part.X - at.X) < 0.5f && Math.Abs(part.Y - at.Y) < 0.5f, $"{part}");
        foreach (var (part, at) in parts.Zip(original).Skip(1)) Assert.IsTrue(part.X == at.X && Math.Abs(part.Y - at.Y) < 0.2f, part.Id);
        Assert.AreEqual(0, SteamwovenKitTable.HeroDollParts(false).Count);
        foreach (var window in new[] { SteamwovenKitWindow.Loot, SteamwovenKitWindow.Barter, SteamwovenKitWindow.BarterFollower })
            CollectionAssert.IsSubsetOf(parts.Select(part => part.Id).ToArray(), SteamwovenKitTable.FixturesOf(window).ToArray(), window.ToString());
        // The doll and its corner frames move with the worn slots; art 341 is 341 units wide from its place.
        Assert.IsTrue(original.Skip(1).Zip(new[] { 8, 21, 246 }).All(pair => pair.First.X == pair.Second + AreaHeroDollToggle.Offset));
        Assert.AreEqual((AreaHeroDollToggle.Cover.X, AreaHeroDollToggle.Cover.X + 341), (SteamwovenKitTable.HeroDollLeft, SteamwovenKitTable.HeroDollRight));
    }

    /// <summary>ARC-UI-5442: the kit's doll cover ends at x 698, where art 341's opaque columns end, so the counter signs and the arrange legend show the original's columns; the doll frame's curl and every other cover keep their width.</summary>
    [TestMethod]
    public void The_heros_doll_cover_ends_where_the_originals_opaque_art_does()
    {
        var spec = SteamwovenKitTable.Covers[AreaHeroDollToggle.CoverArt];
        double own = spec.MasterWidth / 3.6, left = AreaHeroDollToggle.Cover.X;
        Assert.IsTrue(left + own > SteamwovenKitTable.HeroDollRight, "the master itself reaches past the art");
        Assert.AreEqual(698, left + SteamwovenKitTable.CoverWidth(AreaHeroDollToggle.CoverArt, left, own), 1e-9);
        Assert.AreEqual(300, SteamwovenKitTable.CoverWidth(AreaHeroDollToggle.CoverArt, left, 300), 1e-9);
        foreach (var other in new[] { AreaLootArtLayout.DollViewArt, 337 }) Assert.AreEqual(358.3, SteamwovenKitTable.CoverWidth(other, 0, 358.3), 1e-9);
    }

    /// <summary>ARC-UI-5452: the merchant's doll cover begins at y 163, below the six transparent rows of art 337: the quote field's lower rim stays in sight and the merchant's pit is covered; the other covers begin at their own top.</summary>
    [TestMethod]
    public void The_merchants_doll_cover_begins_where_the_originals_opaque_art_does()
    {
        Assert.AreEqual(163, AreaBarterArtLayout.DollView.Y + SteamwovenKitTable.CoverSkip(AreaBarterArtLayout.DollViewArt, AreaBarterArtLayout.DollView.Y), 1e-9);
        Assert.AreEqual(0, SteamwovenKitTable.CoverSkip(AreaBarterArtLayout.DollViewArt, 170), 1e-9);
        Assert.AreEqual(0, SteamwovenKitTable.CoverSkip(AreaLootArtLayout.DollViewArt, AreaLootArtLayout.DollView.Y), 1e-9);
        Assert.AreEqual(0, SteamwovenKitTable.CoverSkip(AreaHeroDollToggle.CoverArt, AreaHeroDollToggle.Cover.Y), 1e-9);
    }

    /// <summary>ARC-UI-5444: the loot (and steal) and barter windows lay the other party's doll frames with its toggle on the doll, at the places and the 0.66 scale of arts 349 and 337, and none on the bag; the sword and the shield are the barter window's only.</summary>
    [TestMethod]
    public void The_other_partys_doll_frames_belong_to_its_doll_view_in_the_loot_and_barter_windows()
    {
        // ARC-UI-5443: one part in the window's own units holds the doll's frame and its two corner frames at 0.66; these are the original's boxes of the three.
        var part = SteamwovenKitTable.PartnerDollParts(true).Single();
        Assert.AreEqual((SteamwovenKitTable.PartnerDoll, 60f, 176.1f, 240f, 205f), part);
        Assert.AreEqual((240, 205), SteamwovenKitTable.FixtureUnits[SteamwovenKitTable.PartnerDoll]);
        var frames = new[] { (X: 62.6f, Y: 178.1f, Width: 350 * SteamwovenKitTable.PartnerDollScale, Height: 299 * SteamwovenKitTable.PartnerDollScale), (X: 71.2f, Y: 316.7f, Width: 66.7f, Height: 58.7f), (X: 219.6f, Y: 316.7f, Width: 66.7f, Height: 58.7f) };
        foreach (var frame in frames) // each with room for its shadow below it
            Assert.IsTrue(frame.X > part.X && frame.Y > part.Y && frame.X + frame.Width < part.X + part.Width && frame.Y + frame.Height + 5 < part.Y + part.Height, $"{frame}");
        Assert.AreEqual(0, SteamwovenKitTable.PartnerDollParts(false).Count);
        foreach (var window in new[] { SteamwovenKitWindow.Loot, SteamwovenKitWindow.Barter, SteamwovenKitWindow.BarterFollower })
            CollectionAssert.Contains(SteamwovenKitTable.FixturesOf(window).ToArray(), part.Id, window.ToString());
        // Every worn slot lies inside the doll's frame.
        foreach (var rect in AreaLootArtLayout.BodySlotRects.Values)
            Assert.IsTrue(rect.X > frames[0].X && rect.Y > frames[0].Y && rect.X + rect.Width < frames[0].X + frames[0].Width && rect.Y + rect.Height < frames[0].Y + frames[0].Height, $"{rect}");
        CollectionAssert.AreEqual(new[] { 676, 677 }, SteamwovenKitTable.PartnerDollPictures(true, barter: true).Select(picture => picture.Art).ToArray());
        Assert.AreEqual(0, SteamwovenKitTable.PartnerDollPictures(true, barter: false).Count + SteamwovenKitTable.PartnerDollPictures(false, barter: true).Count);
        // Each picture lies inside its corner frame.
        foreach (var (picture, frame) in SteamwovenKitTable.PartnerDollPictures(true, barter: true).Zip(frames.Skip(1)))
        {
            var spec = SteamwovenKitTable.FlatFaces[picture.Art];
            const float k = SteamwovenKitTable.PartnerDollScale;
            Assert.IsTrue(picture.X > frame.X && picture.Y > frame.Y && picture.X + spec.MasterWidth / 3.6f * k < frame.X + frame.Width && picture.Y + spec.MasterHeight / 3.6f * k < frame.Y + frame.Height, $"{picture}");
        }
    }

    [TestMethod]
    public void Each_covered_window_names_the_fixtures_it_draws_and_no_other()
    {
        foreach (var window in Enum.GetValues<SteamwovenKitWindow>())
        {
            var ids = SteamwovenKitTable.FixturesOf(window);
            Assert.AreEqual(ids.Count, ids.Distinct().Count(), window + " lists a fixture twice");
            Assert.IsTrue(ids.All(SteamwovenKitTable.FixtureUnits.ContainsKey), window + " names a fixture the table does not size");
        }
        // ARC-UI-4716: the follower's window draws the merchant's fixtures and its brass plate, and holds the sockets' ring beside them.
        CollectionAssert.AreEqual(SteamwovenKitTable.FixturesOf(SteamwovenKitWindow.Barter).Append(SteamwovenKitTable.FollowerPlate).ToArray(), SteamwovenKitTable.FixturesOf(SteamwovenKitWindow.BarterFollower).ToArray());
        CollectionAssert.AreEqual(SteamwovenKitTable.FixturesOf(SteamwovenKitWindow.BarterFollower).Append(SteamwovenKitTable.CycleRing).Concat(SteamwovenKitTable.SlotCoverUnits.Keys).ToArray(), SteamwovenKitTable.PartsOf(SteamwovenKitWindow.BarterFollower).ToArray());
        Assert.AreEqual((SteamwovenKitTable.CycleRingUnits, SteamwovenKitTable.CycleRingUnits), SteamwovenKitTable.PartUnits(SteamwovenKitTable.CycleRing));
        Assert.IsTrue(KitManifest().GetProperty("parts").EnumerateArray().Any(part => part.GetProperty("id").GetString() == SteamwovenKitTable.CycleRing), "the ring is a row of kit.json");
        Assert.AreEqual(0, SteamwovenKitTable.FixturesOf(SteamwovenKitWindow.Logbook).Count);
        // ARC-UI-3358: the loot, steal and See Contents windows draw the pack and holder pits, the cell wells, the count pits and signs and the arrange legend over their kit background.
        CollectionAssert.IsSubsetOf(new[] { "grid.inventory_cells", "fixture.pack_pit", "fixture.holder_pit_loot", "fixture.holder_frame_loot", "fixture.holder_dot_loot", "fixture.panel_divider", "fixture.panel_divider_shade", "fixture.count_pit", "fixture.count_icons", "fixture.arrange_legend" }, SteamwovenKitTable.FixturesOf(SteamwovenKitWindow.Loot).ToArray());
        Assert.IsTrue(SteamwovenKitTable.FixturesOf(SteamwovenKitWindow.Character).Contains("fixture.mt_ruler") && SteamwovenKitTable.FixturesOf(SteamwovenKitWindow.Schematic).Contains("fixture.gear_hat"));
        // ARC-UI-3299: the sheet's label parts (stat names, the dial's E&G) are fixtures of the character window, each on the 5-unit grid (3.6 px a unit, 6 px grid cells) at the corner the viewer draws it at.
        foreach (var id in new[] { "fixture.sheet_stat_names_l", "fixture.sheet_stat_names_r", "fixture.sheet_dial_letters" })
        {
            Assert.IsTrue(SteamwovenKitTable.FixturesOf(SteamwovenKitWindow.Character).Contains(id), id);
            var (width, height) = SteamwovenKitTable.FixtureUnits[id];
            Assert.IsTrue(width % 5 == 0 && height % 5 == 0, id + " is not on the 5-unit grid");
            Assert.AreEqual(width * 36 / 10, SteamwovenKitTable.MasterOf(width), id + " width is the exact 3.6 px a unit");
        }
    }

    [TestMethod]
    public void The_divider_s_dark_column_takes_each_pixel_s_share_and_one_full_column_at_1920()
    {
        // ARC-UI-4632: 2560 x 1440 (2.4 px a unit), 1024 x 768 (1.28) and 1920 x 1080 (1.8).
        static void Check(float scale, params (int Pixel, float Cover)[] expected)
        {
            var columns = SteamwovenKitTable.DividerShadeColumns(scale);
            CollectionAssert.AreEqual(expected.Select(c => c.Pixel).ToArray(), columns.Select(c => c.Pixel).ToArray(), $"pixels at {scale}");
            for (var i = 0; i < expected.Length; i++) Assert.AreEqual(expected[i].Cover, columns[i].Cover, 0.005f, $"share of pixel {expected[i].Pixel} at {scale}");
        }

        Check(2.4f, (859, 0.8f), (860, 1f), (861, 0.6f));
        Check(1.28f, (458, 0.76f), (459, 0.52f));
        Check(1.8f, (645, 1f));
        Check(1.6f, (573, 1f));
    }

    [TestMethod]
    public void A_fixture_is_the_set_s_part_at_the_table_s_size_else_nothing()
    {
        var step = SteamwovenStep.Half;
        int B(int units) => SteamwovenGrid.BakedLength(SteamwovenKitTable.MasterOf(units), step);
        var set = SteamwovenKitSet.FromParts(step, "/kit/x1-2", [new("fixture.count_pit", B(64), B(20)), new("fixture.mt_ruler", B(60), B(332) + 1)]);
        Assert.AreEqual("fixture.count_pit", SteamwovenKitComposer.Fixture(set, "fixture.count_pit")?.Id);
        Assert.IsNull(SteamwovenKitComposer.Fixture(set, "fixture.mt_ruler"), "a wrong sized part is left out");
        Assert.IsNull(SteamwovenKitComposer.Fixture(set, "fixture.align_dial"), "a missing part is left out");
        Assert.IsNull(SteamwovenKitComposer.Fixture(set, "fixture.unknown"), "an id the table does not size");
    }

    /// <summary>ARC-UI-4230: the schematic window's table of record pictures is the manifest's: each G15 record picture (1062 x 810 master px = 295 x 225 units at 3.6) by its source art, and no other.</summary>
    [TestMethod]
    public void The_schematic_record_table_is_the_manifest_s_record_pictures()
    {
        var rows = KitManifest().GetProperty("parts").EnumerateArray()
            .Where(part => part.GetProperty("kind").GetString() == "picture" && part.GetProperty("used_by").EnumerateArray().Any(use => use.GetString() == "G15")
                && part.GetProperty("size")[0].GetInt32() == SteamwovenKitTable.MasterOf(SteamwovenKitTable.SchematicRecordUnits.Width)).ToArray();
        var expected = rows.SelectMany(part => part.GetProperty("source_arts").EnumerateArray().Select(art => (Art: int.Parse(art.GetString()!), Id: part.GetProperty("id").GetString()!))).OrderBy(pair => pair.Art).ToArray();
        CollectionAssert.AreEqual(expected, SteamwovenKitTable.SchematicRecords.OrderBy(pair => pair.Key).Select(pair => (pair.Key, pair.Value)).ToArray());
        Assert.AreEqual(134, expected.Length);
        Assert.AreEqual(SteamwovenKitTable.MasterOf(SteamwovenKitTable.SchematicRecordUnits.Height), rows.First().GetProperty("size")[1].GetInt32());
        Assert.AreEqual(1062, SteamwovenKitTable.MasterOf(295));
        Assert.AreEqual(810, SteamwovenKitTable.MasterOf(225));
        Assert.AreEqual(SteamwovenKitTable.SchematicRecords[513], SteamwovenKitTable.SchematicRecords[592], "arts 513 and 592 share one frame");
        foreach (var id in SteamwovenKitTable.SchematicRecords.Values) Assert.AreEqual(SteamwovenKitTable.SchematicRecordUnits, SteamwovenKitTable.PartUnits(id), id);
    }

    /// <summary>ARC-UI-4230: the window draws the paper and the ruling in place of the old `fixture.schem_page`, which stays a manifest part (the cut's source) and is no longer a part the window draws.</summary>
    [TestMethod]
    public void The_schematic_window_draws_the_paper_and_the_ruling_and_no_longer_the_old_page()
    {
        var parts = SteamwovenKitTable.FixturesOf(SteamwovenKitWindow.Schematic);
        CollectionAssert.Contains(parts.ToArray(), "fixture.schem_paper");
        CollectionAssert.Contains(parts.ToArray(), "grid.schematic");
        CollectionAssert.DoesNotContain(parts.ToArray(), "fixture.schem_page");
        Assert.IsTrue(SteamwovenKitTable.FixtureUnits.ContainsKey("fixture.schem_page"), "the manifest part stays in the table of placed parts");
    }

    /// <summary>ARC-UI-4230: a record's picture is the set's part at the record's size at the step, else nothing (the record is drawn from its original art).</summary>
    [TestMethod]
    public void A_record_picture_is_the_set_s_part_at_the_record_size_else_nothing()
    {
        var step = SteamwovenStep.Half;
        int B(int units) => SteamwovenGrid.BakedLength(SteamwovenKitTable.MasterOf(units), step);
        var set = SteamwovenKitSet.FromParts(step, "/kit/x1-2", [new("picture.boost_mental_faculties_scheme", B(295), B(225)), new("picture.acid_scheme", B(295), B(225) + 1)]);
        Assert.AreEqual("picture.boost_mental_faculties_scheme", SteamwovenKitComposer.Record(set, 514)?.Id);
        Assert.IsNull(SteamwovenKitComposer.Record(set, 510), "a wrong sized part is left out");
        Assert.IsNull(SteamwovenKitComposer.Record(set, 515), "a part the set lacks is left out");
        Assert.IsNull(SteamwovenKitComposer.Record(set, 1), "an art that is no schematic record");
    }

    /// <summary>ARC-UI-3321: each of the 21 needle frames has its own cell of 35 units inside the needle part (the largest frame is 31 x 28 units, drawn 2 units larger for its shadow).</summary>
    [TestMethod]
    public void The_needle_frames_lie_in_their_own_cells_of_the_needle_part()
    {
        var units = SteamwovenKitTable.FixtureUnits["fixture.align_needle"];
        var cells = Enumerable.Range(0, 21).Select(AreaCharacterSheetArtLayout.NeedleCell).ToArray();
        Assert.AreEqual(21, cells.Distinct().Count());
        Assert.IsTrue(cells.All(cell => cell.X % 35 == 0 && cell.Y % 35 == 0 && cell.X + 35 <= units.Width && cell.Y + 35 <= units.Height));
        Assert.AreEqual((0, 0), cells[0]);
        Assert.AreEqual((210, 0), cells[6]);
        Assert.AreEqual((0, 35), cells[7]);
        Assert.AreEqual((210, 70), cells[20]);
        Assert.IsTrue(SteamwovenKitTable.PartsOf(SteamwovenKitWindow.Character).Contains("fixture.align_needle"));
    }

    /// <summary>ARC-UI-3321: the sheet's + and − buttons are the manifest's button plates at their art's size (made by #3270); the character window needs every one of their layers and every fixture.</summary>
    /// <summary>ARC-UI-4488: the three tabs of the character sheet (arts 34, 35, 36) draw kit faces: dome, symbol and the two overlays of the 39-unit art, the manifest's plates (source art 34, 35, 36) at the art's master size, and the one ring part
    /// <c>hardware.sheet_tab_ring</c> (kit.json), all of them parts the character window needs.</summary>
    [TestMethod]
    public void The_three_sheet_tabs_are_kit_faces_with_one_ring_part()
    {
        var parts = KitManifest().GetProperty("parts").EnumerateArray().ToDictionary(part => part.GetProperty("id").GetString()!);
        var ids = SteamwovenKitTable.PartsOf(SteamwovenKitWindow.Character);
        CollectionAssert.AreEqual(new[] { 34, 35, 36 }, SteamwovenKitTable.SheetTabs.Keys.Order().ToArray());
        foreach (var (art, name) in SteamwovenKitTable.SheetTabs)
        {
            var layers = SteamwovenKitTable.SheetButtonLayers(name);
            foreach (var id in new[] { layers.Plate, layers.Glyph, layers.Hover, layers.Pressed })
            {
                Assert.IsTrue(ids.Contains(id), id);
                Assert.AreEqual((SteamwovenKitTable.SheetTabUnits, SteamwovenKitTable.SheetTabUnits), SteamwovenKitTable.PartUnits(id), id);
            }
            var plate = parts[layers.Plate];
            Assert.AreEqual(SteamwovenKitTable.MasterOf(SteamwovenKitTable.SheetTabUnits), plate.GetProperty("size")[0].GetInt32(), layers.Plate);
            Assert.AreEqual(art.ToString(), plate.GetProperty("source_arts")[0].GetString(), layers.Plate);
            Assert.IsNotNull(SteamwovenKitTable.SheetTabRingOf(art));
        }
        Assert.IsNull(SteamwovenKitTable.SheetTabRingOf(568), "the schematics tab is a flat window face (#3341), not a ringed dome");
        Assert.IsTrue(ids.Contains(SteamwovenKitTable.SheetTabRing));
        Assert.AreEqual((SteamwovenKitTable.SheetTabRingWidth, SteamwovenKitTable.SheetTabRingHeight), SteamwovenKitTable.PartUnits(SteamwovenKitTable.SheetTabRing));
        Assert.IsTrue(parts.ContainsKey(SteamwovenKitTable.SheetTabRing), "the ring is a row of kit.json");
        Assert.AreEqual("hardware", parts[SteamwovenKitTable.SheetTabRing].GetProperty("kind").GetString());
    }

    /// <summary>ARC-UI-4488: each ring is anchored to its tab (<see cref="SteamwovenKitLayer.Button"/>: the tab's art, 39 units) and its opening, the inner brass edge, stands on the middle of the tab's dome, which is the socket's centre in the original's
    /// art 22 (0.5 unit right of the art's middle). At every size the layout puts the two on that point to the unit; on the device grid <see cref="SteamwovenKitTable.SheetTabPlace"/> puts the ring's corner on a whole pixel and sizes the ring within 1.2 % so that
    /// its opening and the face's middle are on the socket's place to a thousandth of a pixel (a ring laid by its layout place alone stood up to 0.17 unit off at 2560 x 1440).</summary>
    [TestMethod]
    public void The_sheet_tab_glyphs_keep_the_originals_place_against_the_dome()
    {
        // the plate's alpha circle is the middle of its 39-unit canvas plus the plate's move (the visible dome is on the middle, ARC-UI-4944), the original's alpha circle's centre at 19.83 by 19.78: the glyph moves by the difference
        double[] shift = [SteamwovenKitTable.SheetTabGlyphShiftX, SteamwovenKitTable.SheetTabGlyphShiftY];
        double[] move = [SteamwovenKitTable.SheetTabPlateMoveX, SteamwovenKitTable.SheetTabPlateMoveY];
        double[] original = [19.83, 19.78];
        for (var k = 0; k < 2; k++) Assert.AreEqual(SteamwovenKitTable.SheetTabUnits / 2.0 + move[k] - original[k], shift[k], 0.01);
    }

    [TestMethod]
    [DataRow(2560, 1440, 320.0, 98.0)]
    [DataRow(1920, 1080, 240.0, 74.0)]
    [DataRow(1024, 768, 0.0, 52.0)]
    [DataRow(1280, 800, 106.0 + 2.0 / 3, 54.0 + 1.0 / 6)] // ARC-UI-4561: under a content-scale stretch the window's corner stands between device pixels
    public void SheetTabRingsStandOnTheDomeOfTheirTabs(int width, int height, double originX, double originY)
    {
        var scale = Math.Min(width / 800.0, height / 600.0);
        var tabs = new[] { AreaSheetTab.Skills, AreaSheetTab.Tech, AreaSheetTab.Spells };
        var rings = SteamwovenKitTable.SheetTabRings;
        Assert.AreEqual(tabs.Length, rings.Count);
        for (var k = 0; k < rings.Count; k++)
        {
            var tab = AreaCharacterSheetArtLayout.Tab(tabs[k]);
            Assert.AreEqual(SteamwovenKitTable.SheetTabRing, rings[k].Part);
            Assert.AreEqual(((double)tab.X, (double)tab.Y), rings[k].Button, $"ring {k} is anchored to its tab's art");
            Assert.AreEqual((0.5, 0.0), rings[k].Disc, $"ring {k} stands on the socket's centre, right of the art's middle");
            // On the layout's own grid the opening and the face's middle are one point, the socket the original paints the ring in (art 22, fitted by the ring's dark gap): 547.0, 615.0, 683.0 by 30.5.
            var (faceX, faceY) = SteamwovenKitTable.SheetTabFaceCorner(rings[k]);
            var (ringX, ringY) = SteamwovenKitTable.SheetTabRingCorner(rings[k]);
            var (openUnitsX, openUnitsY) = (SteamwovenKitTable.SheetTabRingOpeningX / SteamwovenKitTable.MasterOf(SteamwovenKitTable.SheetTabRingWidth) * SteamwovenKitTable.SheetTabRingWidth,
                SteamwovenKitTable.SheetTabRingOpeningY / SteamwovenKitTable.MasterOf(SteamwovenKitTable.SheetTabRingHeight) * SteamwovenKitTable.SheetTabRingHeight);
            Assert.AreEqual(547.0 + 68 * k, faceX + SteamwovenKitTable.SheetTabUnits / 2.0, 1e-9);
            Assert.AreEqual(30.5, faceY + SteamwovenKitTable.SheetTabUnits / 2.0, 1e-9);
            Assert.AreEqual(547.0 + 68 * k, ringX + openUnitsX, 1e-9);
            Assert.AreEqual(30.5, ringY + openUnitsY, 1e-9);
            // On the device grid: the ring's corner on a whole pixel, its size within 1.2 % of the layout's in each axis (1.4 % at 1280 x 800, where the up to half a pixel the size takes up weighs more), the opening and the face's middle on the socket's place to a thousandth of a pixel.
            var most = width == 1280 ? 0.014 : 0.012;
            var place = SteamwovenKitTable.SheetTabPlace(rings[k], scale, (originX, originY));
            var (ringDevX, ringDevY) = (originX + place.RingX * scale, originY + place.RingY * scale);
            Assert.AreEqual(Math.Round(ringDevX), ringDevX, 1e-6, $"ring {k} stands on a whole pixel (x) at {width}x{height}");
            Assert.AreEqual(Math.Round(ringDevY), ringDevY, 1e-6, $"ring {k} stands on a whole pixel (y) at {width}x{height}");
            Assert.AreEqual(SteamwovenKitTable.SheetTabRingWidth, place.RingWidth, SteamwovenKitTable.SheetTabRingWidth * most, $"ring {k} width at {width}x{height}");
            Assert.AreEqual(SteamwovenKitTable.SheetTabRingHeight, place.RingHeight, SteamwovenKitTable.SheetTabRingHeight * most, $"ring {k} height at {width}x{height}");
            var (openDevX, openDevY) = (ringDevX + SteamwovenKitTable.SheetTabRingOpeningX / SteamwovenKitTable.MasterOf(SteamwovenKitTable.SheetTabRingWidth) * place.RingWidth * scale,
                ringDevY + SteamwovenKitTable.SheetTabRingOpeningY / SteamwovenKitTable.MasterOf(SteamwovenKitTable.SheetTabRingHeight) * place.RingHeight * scale);
            var (domeDevX, domeDevY) = (originX + (place.FaceX + SteamwovenKitTable.SheetTabUnits / 2.0) * scale, originY + (place.FaceY + SteamwovenKitTable.SheetTabUnits / 2.0) * scale);
            var (idealX, idealY) = (originX + (547.0 + 68 * k) * scale, originY + 30.5 * scale);
            Assert.IsTrue(Math.Abs(openDevX - domeDevX) < 1e-3 && Math.Abs(openDevY - domeDevY) < 1e-3, $"ring {k}: the dome is on the opening at {width}x{height}: ({openDevX - domeDevX:F4}, {openDevY - domeDevY:F4}) px");
            Assert.IsTrue(Math.Abs(openDevX - idealX) < 1e-3 && Math.Abs(openDevY - idealY) < 1e-3, $"ring {k} at {width}x{height}: ({openDevX - idealX:F4}, {openDevY - idealY:F4}) px off the socket's place");
        }
    }

    [TestMethod]
    public void The_sheet_buttons_are_manifest_plates_and_the_character_window_needs_all_its_parts()
    {
        var parts = KitManifest().GetProperty("parts").EnumerateArray().ToDictionary(part => part.GetProperty("id").GetString()!);
        var ids = SteamwovenKitTable.PartsOf(SteamwovenKitWindow.Character);
        var arts = new Dictionary<string, string> { ["char_minus"] = "23", ["char_plus"] = "24", ["char_htftminus"] = "770", ["char_htftplus"] = "771" };
        CollectionAssert.AreEquivalent(arts.Keys.ToArray(), SteamwovenKitTable.SheetButtonUnits.Keys.ToArray());
        var checkedLayers = 0;
        foreach (var (name, units) in SteamwovenKitTable.SheetButtonUnits)
        {
            var layers = SteamwovenKitTable.SheetButtonLayers(name);
            foreach (var id in new[] { layers.Plate, layers.Glyph, layers.Hover, layers.Pressed })
            {
                Assert.IsTrue(ids.Contains(id), id);
                Assert.AreEqual((units, units), SteamwovenKitTable.PartUnits(id), id);
            }
            var plate = parts[layers.Plate];
            Assert.AreEqual(SteamwovenKitTable.MasterOf(units), plate.GetProperty("size")[0].GetInt32(), layers.Plate);
            Assert.AreEqual(arts[name], plate.GetProperty("source_arts")[0].GetString(), layers.Plate);
            checkedLayers += 4;
            // ARC-UI-3368: all four layers of the button are rows of kit.json; the symbol and the overlays keep their size open (the canvas of the plate) or, when a row states one, the plate's.
            foreach (var id in new[] { layers.Plate, layers.Glyph, layers.Hover, layers.Pressed })
            {
                Assert.IsTrue(parts.TryGetValue(id, out var row), "kit.json has no row for " + id);
                var size = row!.GetProperty("size");
                if (size.ValueKind == System.Text.Json.JsonValueKind.Null) continue;
                Assert.AreEqual(SteamwovenKitTable.MasterOf(units), size[0].GetInt32(), id + " width");
                Assert.AreEqual(SteamwovenKitTable.MasterOf(units), size[1].GetInt32(), id + " height");
            }
        }
        Assert.AreEqual(16, checkedLayers, "the four sheet buttons have 16 layers in all");
        CollectionAssert.AreEquivalent(new[] { "char_htftminus", "char_htftplus", "char_minus", "char_plus" },
            Enumerable.Range(0, AreaStatsPage.Rows).SelectMany(row => new[] { SteamwovenKitTable.SheetButtonName(row, false), SteamwovenKitTable.SheetButtonName(row, true) }).Distinct().ToArray());
        Assert.AreEqual("char_htftminus", SteamwovenKitTable.SheetButtonName(1, false));
        Assert.AreEqual("char_plus", SteamwovenKitTable.SheetButtonName(2, true));
        CollectionAssert.IsSubsetOf(SteamwovenKitTable.FixturesOf(SteamwovenKitWindow.Character).ToArray(), ids.ToArray());
        // 16 layers of the + and − buttons, 12 of the three tabs (ARC-UI-4488) and the tabs' ring part.
        Assert.AreEqual(SteamwovenKitTable.FixturesOf(SteamwovenKitWindow.Character).Count + 16 + 12 + 1, ids.Count);
        foreach (var window in Enum.GetValues<SteamwovenKitWindow>())
        {
            Assert.AreEqual(window == SteamwovenKitWindow.Character, SteamwovenKitTable.NeedsEveryPart(window), window.ToString());
            if (window is not (SteamwovenKitWindow.Character or SteamwovenKitWindow.BarterFollower)) CollectionAssert.AreEqual(SteamwovenKitTable.FixturesOf(window).ToArray(), SteamwovenKitTable.PartsOf(window).Except(SteamwovenKitTable.SlotCoverUnits.Keys).Except(SteamwovenKitTable.MapMarkerUnits.Keys)
                .Except(SteamwovenKitTable.ComponentOverlays.Values.Append(SteamwovenKitTable.MapCover)).ToArray(), window.ToString());
        }
        var step = SteamwovenStep.Half;
        int B(int units) => SteamwovenGrid.BakedLength(SteamwovenKitTable.MasterOf(units), step);
        var set = SteamwovenKitSet.FromParts(step, "/kit/x1-2", [new("plate.char_minus", B(19), B(19)), new("glyph.char_minus", B(19), B(19) + 1), new("plate.char_htftplus", B(19), B(19))]);
        Assert.IsNotNull(SteamwovenKitComposer.Fixture(set, "plate.char_minus"));
        Assert.IsNull(SteamwovenKitComposer.Fixture(set, "glyph.char_minus"), "a wrong sized layer is left out");
        Assert.IsNull(SteamwovenKitComposer.Fixture(set, "plate.char_htftplus"), "a disc button at the stat button's size is left out");
        Assert.IsNull(SteamwovenKitTable.PartUnits("plate.char_but"));
    }

    [TestMethod]
    public void A_sheet_button_lays_its_pressed_or_hover_part_over_its_face_and_none_at_rest()
    {
        int Frame(AreaBarButtonLook look) => AreaGameBarLayout.Frame(look, 3);
        Assert.AreEqual("plate.char_plus_pressed", SteamwovenKitTable.SheetButtonOverlay("char_plus", Frame(AreaBarButtonLook.Down)));
        Assert.AreEqual("plate.char_plus_hover", SteamwovenKitTable.SheetButtonOverlay("char_plus", Frame(AreaBarButtonLook.Hovered)));
        Assert.IsNull(SteamwovenKitTable.SheetButtonOverlay("char_plus", Frame(AreaBarButtonLook.Idle)));
    }

    /// <summary>
    /// ARC-UI-3321: the knob of each of the twenty socket buttons lies on its fixture's socket: the oval's copy at its own place (corner 167 + 143 c, 105 + 40 r, sockets at 12.5 and 67.5, 21.5 from it) and the two discs (corner 405, 122 and
    /// 192, sockets at 14.5 and 70.5, 32 from it), the places the cut puts them (<c>sheet_parts.py</c>).
    /// </summary>
    [TestMethod]
    public void The_sheet_buttons_are_centred_in_the_sockets_of_the_fixtures()
    {
        for (var row = 0; row < AreaStatsPage.Rows; row++)
        {
            var (corner, sockets) = row < 2
                ? (Corner: (X: 405, Y: row == 0 ? 122 : 192), Sockets: (Left: 14.5, Right: 70.5, Y: 32.0))
                : (Corner: (X: 167 + 143 * ((row - 2) / 4), Y: 105 + 40 * ((row - 2) % 4)), Sockets: (Left: 12.5, Right: 67.5, Y: 21.5));
            foreach (var plus in new[] { false, true })
            {
                var socket = AreaCharacterSheetArtLayout.Socket(row, plus);
                Assert.AreEqual(corner.X + (plus ? sockets.Right : sockets.Left), socket.X, 1e-9, $"row {row} plus {plus}");
                Assert.AreEqual(corner.Y + sockets.Y, socket.Y, 1e-9, $"row {row} plus {plus}");
            }
        }
    }

    // ARC-UI-4287: a round button of a two-strip screen is drawn in the socket as the kit's whole-pixel parts draw it.
    [TestMethod]
    [DataRow(2560, 1440, SteamwovenStep.TwoThirds)]
    [DataRow(1920, 1080, SteamwovenStep.Half)]
    [DataRow(1024, 768, SteamwovenStep.Third)]
    public void RoundButtonsOfATwoStripScreenAreSeatedOnTheDrawnParts(int width, int height, SteamwovenStep step)
    {
        var plan = Screen(width, height);
        var draws = SteamwovenKitComposer.Screen(plan, Full(step), SteamwovenKitScreen.NewCharacter).Value!.AllDraws;
        var (zone, unit) = (plan.Zone, plan.Factor);
        var rings = draws.Where(draw => draw.PartId == SteamwovenKitSeat.MenuRing).OrderBy(draw => draw.Rect.X).Select(draw => draw.Rect).ToList();
        foreach (var (x, ring) in new[] { (69 + 28.5, rings[0]), (675 + 28.5, rings[1]) })
        {
            var seat = SteamwovenKitSeat.Centre(draws, x, 441 + 55 + 28.05)!.Value;
            Assert.AreEqual(ring.X + 127.91 / 258 * ring.Width, seat.X, 1e-6);
            Assert.AreEqual(ring.Y + 126.09 / 258 * ring.Height, seat.Y, 1e-6);
            Assert.IsTrue(Math.Abs(seat.X - (zone.X + x * unit)) <= 0.5 + 1e-6, "the seat is within the ring's rounding");
        }
        var body = draws.Single(draw => draw.PartId.StartsWith("backdrop.", StringComparison.Ordinal)).Rect;
        Assert.AreEqual((body.X + body.Width / 2.0, body.Y + body.Height / 4.0), SteamwovenKitSeat.Centre(draws, 400, 141)!.Value);
        Assert.IsNull(SteamwovenKitSeat.Centre(draws, 400, 20), "no socket is known on the top strip");
        Assert.IsNull(SteamwovenKitSeat.Centre([.. draws.Where(draw => draw.PartId != SteamwovenKitSeat.MenuRing)], 97.5, 524), "a strip without its rings leaves the button at its place");
    }

    [TestMethod]
    public void ABodyInSeveralPiecesSeatsNothing()
    {
        var plan = Screen(1920, 1080);
        var draws = SteamwovenKitComposer.Screen(plan, Full(SteamwovenStep.Half), SteamwovenKitScreen.OpeningShop).Value!.AllDraws;
        Assert.IsNull(SteamwovenKitSeat.Centre(draws, 100, 141));
    }
}
