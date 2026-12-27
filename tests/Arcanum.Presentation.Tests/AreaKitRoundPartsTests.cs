using Arcanum.Presentation;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>ARC-UI-3101: the round parts the windows draw as separate arts over the kit's background: the table of their arts and rings, the cut and the shadow (the numbers the shader mirrors), on the table's own numbers (no original data).</summary>
[TestClass]
public sealed class AreaKitRoundPartsTests
{
    [TestMethod]
    public void The_table_holds_the_college_rings_and_the_round_tabs()
    {
        // The sixteen colleges, the four skill group buttons, the eight discipline buttons and the twelve small ringed buttons (ARC-UI-3347): nothing else, nothing twice (the lens rings are not round parts of the pages).
        var arts = AreaKitRoundParts.ArtNumbers;
        Assert.AreEqual(16 + 4 + 8 + 12 + 4 + 2 + 2 + 2 + 2, arts.Count);   // + Travel 813, compass 139, weapon 563, Take all 808 (ARC-UI-5204) and the menu strips' Next 321, Back 323 (ARC-UI-5203), the skills page's 624, 625 (ARC-UI-5666), the options arrows 667, 668 (ARC-UI-5671), the schematic window's list tab 6 and dome 357 (ARC-UI-3352)
        foreach (var ring in new[] { 145, 146, 147, 148, 299, 338, 339, 340, 757, 758, 823, 824 }) Assert.IsNotNull(AreaKitRoundParts.Of(ring), $"ringed button {ring}");
        // The character sheet's plus and minus stand in the sheet's sockets, not as round parts.
        foreach (var socket in new[] { 23, 24, 770, 771 }) Assert.IsNull(AreaKitRoundParts.Of(socket), $"sheet button {socket}");
        Assert.AreEqual(arts.Count, arts.Distinct().Count());
        foreach (var lens in new[] { 231, 232, 233, 198 }) Assert.IsNull(AreaKitRoundParts.Of(lens), $"lens ring {lens}: the surface carries the ring");
        foreach (var college in AreaCharacterSheetSpellsLayout.CollegeArtNumbers) Assert.IsNotNull(AreaKitRoundParts.Of(college), $"college ring {college}");
        for (var group = 0; group < AreaCharacterSheetPagesLayout.Groups; group++) Assert.IsNotNull(AreaKitRoundParts.Of(AreaCharacterSheetPagesLayout.GroupTabArtBase + group));
        for (var discipline = 0; discipline < AreaCharacterSheetPagesLayout.Disciplines; discipline++) Assert.IsNotNull(AreaKitRoundParts.Of(AreaCharacterSheetPagesLayout.DisciplineArtBase + discipline));
        Assert.IsNull(AreaKitRoundParts.Of(0));
        Assert.IsNull(AreaKitRoundParts.Of(AreaCharacterSheetSpellsLayout.BackgroundArt), "a window background is no round part");
    }

    [TestMethod]
    public void Every_ring_lies_inside_its_art_and_is_nearly_the_arts_own_circle()
    {
        foreach (var art in AreaKitRoundParts.ArtNumbers)
        {
            var part = AreaKitRoundParts.Of(art)!.Value;
            const float slack = 1.5f;
            Assert.IsTrue(part.Cx - part.CutRadius > -slack && part.Cx + part.CutRadius < part.Width + slack, $"art {art}: the cut circle stays in the art's width");
            Assert.IsTrue(part.Cy - part.CutRadius > -slack && part.Cy + part.CutRadius < part.Height + slack, $"art {art}: the cut circle stays in the art's height");
            Assert.AreEqual(part.Radius + AreaKitRoundParts.Trim, part.CutRadius, 1e-6f);
            // ARC-UI-5203: the menu strips' 321 and 323 keep the original's own drop shadow lower right inside the art, so their dome stands 2.00, 2.45 units up and left of the middle.
            var roughly = art is 321 or 323 ? 2.6f : 2f;
            Assert.IsTrue(Math.Abs(part.Cx - part.Width / 2f) < roughly && Math.Abs(part.Cy - part.Height / 2f) < roughly, $"art {art}: the ring is roughly centred");
        }
    }

    [TestMethod]
    public void The_big_buttons_of_the_map_the_strip_and_the_loot_window_are_round_parts_with_the_big_button_kits_circles()
    {
        // ARC-UI-5204: the circles of big_button_kit.BUTTONS (the olive dome's face 26.63 plus the 1.5 black outline less Trim; the ringed buttons' outer circle); 808 is a ragged wooden ring cut by its own alpha.
        var travel = AreaKitRoundParts.Of(813)!.Value;
        Assert.AreEqual((57, 57, 27.51f, 28.05f), (travel.Width, travel.Height, travel.Cx, travel.Cy));
        Assert.AreEqual(26.63f + 1.5f, travel.CutRadius, 1e-4f);
        var compass = AreaKitRoundParts.Of(139)!.Value;
        Assert.AreEqual((45, 45, 21.45f, 21.60f, 21.5f), (compass.Width, compass.Height, compass.Cx, compass.Cy, compass.CutRadius));
        var weapon = AreaKitRoundParts.Of(563)!.Value;
        Assert.AreEqual((35, 36, 17.60f, 17.60f, 18.0f), (weapon.Width, weapon.Height, weapon.Cx, weapon.Cy, weapon.CutRadius));
        foreach (var art in new[] { 813, 139 }) Assert.IsFalse(AreaKitRoundParts.Of(art)!.Value.Uncut, $"art {art} is cut at its circle");
        Assert.IsTrue(weapon.Uncut, "the weapon button's face reaches past its circle at the lower right, over the steel of the dial (ARC-UI-6256)");
        foreach (var art in new[] { 813, 139, 563, 808 }) Assert.IsFalse(AreaKitRoundParts.IsSocketDome(art), $"art {art} is no socket dome (it is a button with its own ring)");
    }

    [TestMethod]
    public void An_uncut_part_keeps_its_whole_face_and_casts_no_shadow_where_the_original_has_none()
    {
        var take = AreaKitRoundParts.Of(808)!.Value;
        Assert.IsTrue(take.Uncut);
        Assert.AreEqual((51, 50), (take.Width, take.Height));
        // The baked shadow lies outside the ring's circle and is kept; the original paints no shadow beside Take all (nor the weapon button), so none is cast.
        Assert.AreEqual(1f, AreaKitRoundParts.Coverage(take, 1, 1, .3f), "the corner of the art");
        Assert.AreEqual(1f, AreaKitRoundParts.Coverage(take, take.Cx + take.CutRadius + 5, take.Cy, .3f), "beyond the circle");
        Assert.IsTrue(take.Shadowless);
        Assert.IsTrue(AreaKitRoundParts.Of(563)!.Value.Shadowless);
        Assert.AreEqual(0f, AreaKitRoundParts.ShadowAt(take, take.Cx + take.CutRadius + 2, take.Cy + 2, .3f), "no shadow down and right of the circle");
        foreach (var art in new[] { 813, 139 }) Assert.IsTrue(AreaKitRoundParts.Of(art)!.Value.Shadowless, $"the map window's picture has the shadow of art {art} already");
        Assert.AreEqual(0f, AreaKitRoundParts.ShadowAt(take, take.Cx, take.Cy, .3f), 1e-6f, "none on the face");
        // A cut part loses its corner as before.
        Assert.AreEqual(0f, AreaKitRoundParts.Coverage(AreaKitRoundParts.Of(139)!.Value, 0, 0, .3f));
    }

    [TestMethod]
    public void The_cut_keeps_the_inside_and_leaves_the_corners_out_with_one_device_pixel_of_edge()
    {
        var lens = AreaKitRoundParts.Of(AreaCharacterSheetSpellsLayout.CollegeArt(0))!.Value;
        Assert.AreEqual(1f, AreaKitRoundParts.Coverage(lens, lens.Cx, lens.Cy, .3f), "the middle");
        Assert.AreEqual(1f, AreaKitRoundParts.Coverage(lens, lens.Cx + lens.Radius, lens.Cy, .3f), "the ring's gold");
        Assert.AreEqual(0f, AreaKitRoundParts.Coverage(lens, 0, 0, .3f), "the square's top left corner (old stone)");
        Assert.AreEqual(0f, AreaKitRoundParts.Coverage(lens, 23, 23, .3f), "the square's bottom right corner");
        Assert.AreEqual(.5f, AreaKitRoundParts.Coverage(lens, lens.Cx + lens.CutRadius, lens.Cy, .3f), 1e-4f, "half on the circle");
        Assert.AreEqual(1f, AreaKitRoundParts.Coverage(lens, lens.Cx + lens.CutRadius - .15f, lens.Cy, .3f), 1e-5f, "one half pixel inside");
        Assert.AreEqual(0f, AreaKitRoundParts.Coverage(lens, lens.Cx + lens.CutRadius + .15f, lens.Cy, .3f), 1e-5f, "one half pixel outside");
        // A finer device pixel narrows the edge; a coarser one widens it.
        Assert.IsTrue(AreaKitRoundParts.Coverage(lens, lens.Cx + lens.CutRadius + .1f, lens.Cy, 1f) > AreaKitRoundParts.Coverage(lens, lens.Cx + lens.CutRadius + .1f, lens.Cy, .1f));
    }

    [TestMethod]
    public void The_shadow_falls_down_and_right_outside_the_part_and_never_on_it()
    {
        var button = AreaKitRoundParts.Of(AreaCharacterSheetPagesLayout.DisciplineArtBase)!.Value;
        const float pixel = .3f;
        Assert.AreEqual(0f, AreaKitRoundParts.ShadowAt(button, button.Cx, button.Cy, pixel), 1e-6f, "none on the part");
        Assert.AreEqual(0f, AreaKitRoundParts.ShadowAt(button, button.Cx + button.Radius - 1, button.Cy, pixel), 1e-6f);
        var right = AreaKitRoundParts.ShadowAt(button, button.Cx + button.CutRadius + 2, button.Cy + 2, pixel);
        var left = AreaKitRoundParts.ShadowAt(button, button.Cx - button.CutRadius - 2, button.Cy - 2, pixel);
        var below = AreaKitRoundParts.ShadowAt(button, button.Cx + 2, button.Cy + button.CutRadius + 2, pixel);
        var above = AreaKitRoundParts.ShadowAt(button, button.Cx + 2, button.Cy - button.CutRadius - 2, pixel);
        Assert.IsTrue(right > left * 3 && below > above * 3, $"down and right is darker: right {right}, left {left}, below {below}, above {above}");
        Assert.IsTrue(right > .1f && right <= AreaKitRoundParts.ShadowStrength, "a visible shadow, never stronger than its strength");
        // Far from the part nothing is left; the node of a shadow reaches the offset and three sigma beyond the disc.
        Assert.IsTrue(AreaKitRoundParts.ShadowAt(button, button.Cx + button.CutRadius + button.ShadowReach + 5, button.Cy, pixel) < .01f);
        Assert.AreEqual(button.ShadowOffset + 3 * button.ShadowSigma, button.ShadowReach, 1e-5f);
    }

    [TestMethod]
    public void The_schematic_windows_list_tab_casts_the_shadow_and_its_dome_does_not()
    {
        // ARC-UI-3352: the centres of ring_button_kit.py (RINGED, DOME) and the dome's circle.
        var tab = AreaKitRoundParts.Of(AreaSchematicWindowLayout.ListTabArt)!.Value;
        Assert.AreEqual((39, 38, 19.2f, 18.95f), (tab.Width, tab.Height, tab.Cx, tab.Cy), "the art's 37 x 36 and a unit more on every side");
        Assert.IsFalse(tab.Uncut || tab.Shadowless);
        Assert.AreEqual(18.4f, tab.CutRadius, 0.05f, "the outer radius of the original's ring");
        Assert.IsTrue(tab.CutRadius <= new[] { tab.Cx, tab.Cy, tab.Width - tab.Cx, tab.Height - tab.Cy }.Min(), "the whole circle lies on the face");
        var dome = AreaKitRoundParts.Of(AreaSchematicWindowLayout.AssembleArt)!.Value;
        Assert.AreEqual((51, 51, 25.5f, 25.5f, 25.0f), (dome.Width, dome.Height, dome.Cx, dome.Cy, dome.Radius));
        Assert.IsTrue(dome is { Uncut: false, Shadowless: true }, "the dome stands in the brass cup of its channel");
        foreach (var art in new[] { AreaSchematicWindowLayout.ListTabArt, AreaSchematicWindowLayout.AssembleArt })
        {
            Assert.IsFalse(AreaKitRoundParts.IsSocketDome(art));
            Assert.AreEqual((0f, 0f), AreaKitRoundParts.SocketShift(art, 29, 160));
        }
    }

    [TestMethod]
    public void The_shared_shadow_grows_with_the_parts_diameter()
    {
        // ARC-UI-3348 (owner 2026-11-26, #3270): offset 13/3.6 and sigma 16/3.6 units stand for a cut of 23.5 units, both in proportion to the diameter, the strength the same.
        var reference = new AreaKitRoundParts.Part(24, 24, 12, 12, 11.35f);
        Assert.AreEqual(13f / 3.6f, reference.ShadowOffset, 1e-5f);
        Assert.AreEqual(16f / 3.6f, reference.ShadowSigma, 1e-5f);
        foreach (var art in AreaKitRoundParts.ArtNumbers)
        {
            var part = AreaKitRoundParts.Of(art)!.Value;
            if (part.Own is not null) continue;
            Assert.AreEqual(13f / 3.6f * 2 * part.CutRadius / 23.5f, part.ShadowOffset, 1e-4f, $"art {art}: offset");
            Assert.AreEqual(16f / 3.6f * 2 * part.CutRadius / 23.5f, part.ShadowSigma, 1e-4f, $"art {art}: sigma");
        }
        // The picture of the shadow scales with the part: the same place in diameters has the same darkness.
        var large = new AreaKitRoundParts.Part(48, 48, 24, 24, 23.5f - AreaKitRoundParts.Trim);
        Assert.AreEqual(AreaKitRoundParts.ShadowAt(reference, 12 + 13, 12 + 13, .01f), AreaKitRoundParts.ShadowAt(large, 24 + 26, 24 + 26, .01f), 1e-4f);
    }

    [TestMethod]
    public void The_buttons_measured_on_the_original_cast_a_shadow_of_their_own()
    {
        var own = AreaKitRoundParts.ArtNumbers.Where(art => AreaKitRoundParts.Of(art)!.Value.Own is not null).ToDictionary(art => art, art => AreaKitRoundParts.Of(art)!.Value);
        CollectionAssert.AreEquivalent((int[])[338, 339, 340, 823, 824, AreaSchematicWindowLayout.ListTabArt, .. Enumerable.Range(302, 12), .. AreaCharacterSheetSpellsLayout.CollegeArtNumbers], own.Keys);
        Assert.IsTrue(own.Values.All(part => !part.Shadowless));
        foreach (var art in new[] { 338, 339, 340 })
        {
            var part = own[art];
            Assert.AreEqual((1.5f, 1.5f, .6f), (part.ShadowOffset, part.ShadowSigma, part.ShadowOpacity));
            float LowerRight(AreaKitRoundParts.Part of, float past) => AreaKitRoundParts.ShadowAt(of, of.Cx + (of.CutRadius + past) / MathF.Sqrt(2), of.Cy + (of.CutRadius + past) / MathF.Sqrt(2), .3f);
            Assert.IsTrue(LowerRight(part, 1) > .3f, "dark at the edge");
            Assert.IsTrue(LowerRight(part, 5) < .06f, "the wood has its full light again five units past the edge");
            Assert.IsTrue(LowerRight(part with { Own = null }, 5) > .3f, "the shared shadow is far longer");
        }
    }

    // The original's light beside the buttons of arts 29, 30 and 31, lower right over upper left, by distance past the ring (medians of a page's buttons at 2560x1440).
    [TestMethod]
    [DataRow(302, 305, 2f, .5f)]
    [DataRow(302, 305, 3f, .52f)]
    [DataRow(302, 305, 7f, 1f)]
    [DataRow(306, 313, 2f, .47f)]
    [DataRow(306, 313, 7f, .97f)]
    public void The_sheet_pages_buttons_cast_the_original_s_crescent(int first, int last, float past, float light)
    {
        for (var art = first; art <= last; art++)
        {
            var part = AreaKitRoundParts.Of(art)!.Value;
            float At(float distance) => 1 - AreaKitRoundParts.ShadowAt(part, part.Cx + distance / MathF.Sqrt(2), part.Cy + distance / MathF.Sqrt(2), .3f);
            Assert.AreEqual(light, At(part.CutRadius + past), .06f, $"art {art}, {past} units past the lower right");
            for (var k = 1f; k <= 3f; k += .5f) Assert.IsTrue(At(-part.CutRadius - k) > .97f, $"art {art}: the upper left is lit");
        }
    }

    [TestMethod]
    public void The_colleges_of_the_sheet_have_a_faint_line_of_shadow_and_no_more()
    {
        foreach (var art in AreaCharacterSheetSpellsLayout.CollegeArtNumbers)
        {
            var part = AreaKitRoundParts.Of(art)!.Value;
            float LowerRight(float past) => AreaKitRoundParts.ShadowAt(part, part.Cx + (part.CutRadius + past) / MathF.Sqrt(2), part.Cy + (part.CutRadius + past) / MathF.Sqrt(2), .3f);
            Assert.IsTrue(LowerRight(.5f) is > .15f and < .25f, $"art {art}");
            Assert.IsTrue(LowerRight(2f) < .05f, $"art {art}");
        }
    }

    /// <summary>The shadows the sheet's change leaves as they are, by number: offset, sigma, strength (0 for none). (ARC-UI-6107)</summary>
    [TestMethod]
    public void Every_other_round_part_keeps_its_shadow()
    {
        var pages = Enumerable.Range(302, 12).Concat(AreaCharacterSheetSpellsLayout.CollegeArtNumbers).ToHashSet();
        var kept = string.Join("; ", AreaKitRoundParts.ArtNumbers.Where(art => !pages.Contains(art)).Select(art =>
        {
            var part = AreaKitRoundParts.Of(art)!.Value;
            return part.Shadowless ? $"{art} none" : FormattableString.Invariant($"{art} {part.ShadowOffset:F2} {part.ShadowSigma:F2} {part.ShadowOpacity:F2}");
        }));
        Assert.AreEqual("6 5.50 1.50 0.70; 139 none; 145 3.41 4.20 0.70; 146 3.41 4.20 0.70; 147 3.41 4.20 0.70; 148 3.41 4.20 0.70; 299 none; 321 8.65 10.64 0.70; 323 8.65 10.64 0.70; 338 1.50 1.50 0.60; 339 1.50 1.50 0.60; 340 1.50 1.50 0.60; 357 none; 563 none; 624 none; 625 none; 667 none; 668 none; 757 3.41 4.20 0.70; 758 3.41 4.20 0.70; 808 none; 813 none; 823 2.50 1.00 0.60; 824 2.50 1.00 0.60", kept);
    }

    [TestMethod]
    public void A_socket_dome_stands_on_its_sockets_centre()
    {
        // ARC-UI-3347: the centres of the socket rings the screens draw, in the screen's own units (the HD pack's new character body 765 and note pane 200; the follower barter's are the original art 825's, where the kit's own plate puts them, ARC-UI-4716).
        var sockets = new Dictionary<AreaNewCharacterArtButton, (float X, float Y)>
        {
            [AreaNewCharacterArtButton.GenderPrevious] = (52.97f, 291.04f), [AreaNewCharacterArtButton.GenderNext] = (265.96f, 291.2f),
            [AreaNewCharacterArtButton.RacePrevious] = (52.97f, 341.29f), [AreaNewCharacterArtButton.RaceNext] = (265.96f, 341.53f),
            [AreaNewCharacterArtButton.BackgroundPrevious] = (52.95f, 391.74f), [AreaNewCharacterArtButton.BackgroundNext] = (265.93f, 391.75f),
        };
        foreach (var (button, socket) in sockets)
        {
            var (art, x, y) = AreaNewCharacterArtLayout.Button(button);
            AssertCentre(art, x, y, socket);
        }
        AssertCentre(AreaBarterArtLayout.CycleLeftArt, AreaBarterArtLayout.CycleLeft.X, AreaBarterArtLayout.CycleLeft.Y, (166.42f, 66.17f));
        AssertCentre(AreaBarterArtLayout.CycleRightArt, AreaBarterArtLayout.CycleRight.X, AreaBarterArtLayout.CycleRight.Y, (264.42f, 66.17f));
        foreach (var marker in new[] { 145, 146, 147, 148 }) AssertCentre(marker, 10, 20, (21.61f, 31.18f));
        Assert.AreEqual((0f, 0f), AreaKitRoundParts.SocketShift(757, 10, 20), "no socket there: the table position");
        // Only the bare domes move and lose the shadow: a ringed button stays at its table position.
        foreach (var art in AreaKitRoundParts.ArtNumbers)
        {
            Assert.AreEqual(art is 145 or 146 or 147 or 148 or 757 or 758, AreaKitRoundParts.IsSocketDome(art), $"art {art}");
            if (!AreaKitRoundParts.IsSocketDome(art) && !AreaKitRoundParts.IsPageSocket(art) && art is not (AreaCharacterSheetPagesLayout.SkillPlusArt or AreaCharacterSheetPagesLayout.SkillMinusArt)) Assert.AreEqual((0f, 0f), AreaKitRoundParts.SocketShift(art, 42, 281), $"art {art}");
        }
        // ARC-UI-3182: a page's round button stands in its page master's socket (the skill group 302 at its tab (21, 17)), whatever the part table's dome centre says.
        // ARC-UI-6095, ARC-UI-6096: the skill groups and technologies stand at the original's places.
        AssertCentre(302, 21, 17, (37.09f, 33.18f));
        AssertCentre(303, 75, 17, (91.45f, 33.00f));
        AssertCentre(304, 129, 17, (146.80f, 33.09f));
        AssertCentre(305, 185, 17, (200.65f, 33.20f));
        AssertCentre(306, 8, 7, (23.85f, 22.08f));
        AssertCentre(307, 34, 29, (49.41f, 43.95f));
        AssertCentre(308, 61, 7, (77.62f, 22.12f));
        AssertCentre(309, 88, 28, (103.79f, 42.96f));
        AssertCentre(310, 116, 7, (131.61f, 21.99f));
        AssertCentre(311, 142, 29, (158.05f, 43.93f));
        AssertCentre(312, 171, 7, (186.90f, 21.99f));
        AssertCentre(313, 198, 29, (213.55f, 43.90f));
        foreach (var (art, x, y) in new[] { (302, 21, 17), (303, 75, 17), (304, 129, 17), (305, 185, 17), (306, 8, 7), (307, 34, 29), (308, 61, 7), (309, 88, 28), (310, 116, 7), (311, 142, 29), (312, 171, 7), (313, 198, 29) })
        {
            var (dx, dy) = AreaKitRoundParts.SocketShift(art, x, y);
            Assert.IsTrue(MathF.Abs(dx) < .06f && MathF.Abs(dy) < .06f, $"art {art}: the kit's face stands where the original's dome does ({dx}, {dy})");
        }
        AssertCentre(11, 13, 15, (25.03f, 26.87f));
        Assert.AreEqual(28, AreaKitRoundParts.ArtNumbers.Count(AreaKitRoundParts.IsPageSocket), "the twelve skill and technology buttons and sixteen college rings");

        static void AssertCentre(int art, int x, int y, (float X, float Y) socket)
        {
            var part = AreaKitRoundParts.Of(art)!.Value;
            var (dx, dy) = AreaKitRoundParts.SocketShift(art, x, y);
            Assert.AreEqual(socket.X, x + dx + part.Cx, .005f, $"art {art} at {x},{y}: across");
            Assert.AreEqual(socket.Y, y + dy + part.Cy, .005f, $"art {art} at {x},{y}: down");
        }
    }

    [TestMethod]
    public void The_skills_signs_stand_in_the_pages_sockets()
    {
        // ARC-UI-5666: every row's − and + is centred on the socket of the kit's page; the art's place (and the hit area) is the original's.
        for (var row = 0; row < AreaCharacterSheetPagesLayout.GroupRows; row++)
            foreach (var plus in new[] { false, true })
            {
                var art = plus ? AreaCharacterSheetPagesLayout.SkillPlusArt : AreaCharacterSheetPagesLayout.SkillMinusArt;
                var (x, y) = plus ? AreaCharacterSheetPagesLayout.SkillPlus(row) : AreaCharacterSheetPagesLayout.SkillMinus(row);
                var part = AreaKitRoundParts.Of(art)!.Value;
                var (dx, dy) = AreaKitRoundParts.SocketShift(art, x, y);
                var socket = AreaSheetPlainDomes.Socket(row, plus);
                Assert.AreEqual(socket.X, x + dx + part.Cx, 0.001f, $"{art} row {row}");
                Assert.AreEqual(socket.Y, y + dy + part.Cy, 0.001f, $"{art} row {row}");
                Assert.IsTrue(MathF.Abs(dx) < 1f && MathF.Abs(dy) < 1f, "the socket is where the art's dome is, to a unit");
            }
        foreach (var art in new[] { AreaCharacterSheetPagesLayout.SkillPlusArt, AreaCharacterSheetPagesLayout.SkillMinusArt, AreaMenuArtLayout.LessArt, AreaMenuArtLayout.MoreArt })
        {
            var part = AreaKitRoundParts.Of(art)!.Value;
            Assert.AreEqual((29, 30, 14.5f, 14.5f), (part.Width, part.Height, part.Cx, part.Cy));
            Assert.AreEqual(14.2f, part.CutRadius, 1e-4f, "small_kit.DOME_OUTER");
            Assert.IsTrue(part.Uncut && part.Shadowless, "the plate's own alpha is its edge; it casts no shadow (owner, #3324)");
        }
    }

    [TestMethod]
    public void The_shader_carries_the_numbers_of_the_rules()
    {
        // The logistic slope of a Gaussian (1.702), the half-pixel edge and the shadow's complement of the cut are written in the shader as in the C# functions.
        StringAssert.Contains(AreaKitRoundParts.Shader, "1.702");
        StringAssert.Contains(AreaKitRoundParts.Shader, "0.5 - d / pixel");
        StringAssert.Contains(AreaKitRoundParts.Shader, "(1.0 - keep)");
        StringAssert.Contains(AreaKitRoundParts.Shader, "render_mode blend_premul_alpha");
        StringAssert.Contains(AreaKitRoundParts.Shader, "COLOR *= keep");
        StringAssert.Contains(AreaKitRoundParts.Shader, "COLOR.rgb *= COLOR.a");   // ARC-UI-3320: a kit face is straight alpha
    }
}
