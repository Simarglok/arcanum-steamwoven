using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Steamwoven;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>ARC-UI-1365: the experience progress strip of the bottom strip (ledger GB13, GB14; the draw 0x556C20): the table, the scaling of the
/// progress, the whole pieces, the cut last row and the edges.</summary>
[TestClass]
public sealed class AreaExperienceStripTests
{
    [TestMethod]
    public void The_table_is_the_originals()
    {
        CollectionAssert.AreEqual(
            new[] { (211, 37, 773), (249, 37, 774), (287, 37, 775), (327, 37, 776), (365, 37, 777), (403, 37, 778), (439, 37, 779), (478, 37, 780), (516, 37, 781), (555, 37, 782), (216, 47, 772) },
            AreaExperienceStripLayout.Rows.ToArray(), "0x5C71D0 and 0x5C7270");
        CollectionAssert.AreEqual(Enumerable.Range(772, 11).ToArray(), AreaExperienceStripLayout.ArtNumbers.ToArray());
        Assert.AreEqual((211, 37, 384, 14), (AreaExperienceStripLayout.ClearX, AreaExperienceStripLayout.ClearY, AreaExperienceStripLayout.ClearWidth, AreaExperienceStripLayout.ClearHeight));
        Assert.IsTrue(AreaGameBarLayout.ArtNumbers.Intersect(AreaExperienceStripLayout.ArtNumbers).Count() == 11, "the bars read the strip's arts");
        Assert.IsTrue(AreaExperienceStripLayout.Rows.All(row => row.Y >= AreaHotkeyBandBottom), "the strip lies under the hot-key bar's band");
    }

    // The hot-key bar's band ends at row 36 of the strip (440 + 37 = 477 on the screen, minus the strip's top 441).
    private const int AreaHotkeyBandBottom = 37;

    [TestMethod]
    public void Nothing_draws_without_progress_data_or_at_the_start_of_a_level()
    {
        Assert.AreEqual(0, AreaExperienceStripLayout.Pieces(null).Count);
        Assert.AreEqual(0, AreaExperienceStripLayout.Pieces(0).Count, "no whole hundred and no remainder");
        Assert.AreEqual(0, AreaExperienceStripLayout.Pieces(-5).Count, "a negative scaled value draws nothing (C truncation)");
        Assert.AreEqual(0, AreaExperienceStripLayout.Pieces(-200).Count);
    }

    [TestMethod]
    public void Progress_is_scaled_by_eleven_tenths_and_split_at_hundreds()
    {
        Assert.AreEqual(550, AreaExperienceStripLayout.Scaled(500));
        Assert.AreEqual(1100, AreaExperienceStripLayout.Scaled(1000));
        Assert.AreEqual(1098, AreaExperienceStripLayout.Scaled(999));
        var half = AreaExperienceStripLayout.Pieces(500);
        CollectionAssert.AreEqual(
            new[] { new AreaExperiencePiece(773, 211, 37, 100), new(774, 249, 37, 100), new(775, 287, 37, 100), new(776, 327, 37, 100), new(777, 365, 37, 100), new(772, 216, 47, 50) },
            half.ToArray(), "five whole pieces, then the last row at 50 percent");
        var small = AreaExperienceStripLayout.Pieces(1);
        CollectionAssert.AreEqual(new[] { new AreaExperiencePiece(772, 216, 47, 1) }, small.ToArray(), "1 permille scales to 1: only the cut last row");
        Assert.AreEqual(new AreaExperiencePiece(772, 216, 47, 99), AreaExperienceStripLayout.Pieces(909).Last(), "909 scales to 999: nine whole pieces and 99 percent");
        Assert.AreEqual(9, AreaExperienceStripLayout.Pieces(909).Count(p => p.WidthPercent == 100));
    }

    [TestMethod]
    [DataRow(null, 0, 0)]
    [DataRow(-200, 0, 0)]
    [DataRow(0, 0, 0)]
    [DataRow(90, 0, 99)]
    [DataRow(91, 1, 0)]
    [DataRow(500, 5, 50)]
    [DataRow(909, 9, 99)]
    [DataRow(910, 10, 1)]
    [DataRow(1000, 11, 0)]
    public void A_whole_piece_stands_for_an_eleventh_of_the_way(int? progress, int whole, int rest) => Assert.AreEqual((whole, rest), AreaExperienceStripLayout.Split(progress));

    [TestMethod]
    public void The_cut_row_is_always_the_tables_last_row_never_the_next_piece()
    {
        foreach (var progress in new[] { 1, 99, 100, 250, 505, 700, 905, 999 })
        {
            var cut = AreaExperienceStripLayout.Pieces(progress).Where(p => p.WidthPercent < 100).ToArray();
            foreach (var piece in cut) Assert.AreEqual((772, 216, 47), (piece.Art, piece.X, piece.Y), $"progress {progress}");
        }
    }

    [TestMethod]
    public void A_full_progress_draws_all_eleven_rows_whole_and_no_cut()
    {
        var full = AreaExperienceStripLayout.Pieces(1000);
        Assert.AreEqual(11, full.Count);
        Assert.IsTrue(full.All(p => p.WidthPercent == 100));
        CollectionAssert.AreEqual(AreaExperienceStripLayout.Rows.Select(r => r.Art).ToArray(), full.Select(p => p.Art).ToArray());
        Assert.AreEqual(11, AreaExperienceStripLayout.Pieces(5000).Count, "beyond the table the original reads past it; the viewer stops at the rows");
    }

    [TestMethod]
    public void A_wrapped_progress_scales_as_a_32_bit_product_does()
    {
        // 0x556CA0: LEA gives progress * 11 in 32 bits, the division by 10 truncates toward zero.
        Assert.AreEqual(-99496729, AreaExperienceStripLayout.Scaled(300_000_000), "300,000,000 * 11 wraps to -994,967,296 in 32 bits; the division truncates toward zero");
        Assert.AreEqual(214748363, AreaExperienceStripLayout.Scaled(int.MaxValue));
        Assert.AreEqual(-5, AreaExperienceStripLayout.Scaled(-5));
    }

    [TestMethod]
    public void A_cut_width_truncates()
    {
        Assert.AreEqual(19, AreaExperienceStripLayout.CutWidth(38, 50));
        Assert.AreEqual(0, AreaExperienceStripLayout.CutWidth(38, 1), "a width of 0 draws nothing");
        Assert.AreEqual(37, AreaExperienceStripLayout.CutWidth(38, 99));
    }

    // ---- ARC-UI-5805: the lit sections over the kit's strip and the pack's frames without their edge line ----

    private static SteamwovenKitSet SectionSet(SteamwovenStep step, string? without = null, string? wrongSize = null) => SteamwovenKitSet.FromParts(step, "/kit",
        SteamwovenKitTable.ExperienceSections.Values.Where(section => section.Part != without)
            .Select(section => new SteamwovenKitPart(section.Part, SteamwovenGrid.BakedLength(section.MasterWidth, step) + (section.Part == wrongSize ? 1 : 0), SteamwovenGrid.BakedLength(section.MasterHeight, step))));

    [TestMethod]
    public void Every_whole_piece_has_a_kit_section_at_the_grid_place_of_its_art()
    {
        CollectionAssert.AreEqual(AreaExperienceStripLayout.Rows.Take(10).Select(row => row.Art).ToArray(), SteamwovenKitTable.ExperienceSections.Keys.Order().ToArray());
        foreach (var (x, y, art) in AreaExperienceStripLayout.Rows.Take(10))
        {
            var section = SteamwovenKitTable.ExperienceSections[art];
            Assert.AreEqual((SteamwovenKitTable.MasterOf(x), SteamwovenKitTable.MasterOf(y)), (section.MasterX, section.MasterY), $"art {art}");
        }
    }

    [TestMethod]
    public void A_kit_section_is_laid_on_whole_pixels_with_the_unit_of_the_strip_under_it()
    {
        foreach (var (width, height) in new[] { (3840, 2160), (2560, 1440), (1920, 1080), (1024, 768) })
        {
            var plan = SteamwovenHud.Plan(width, height, SteamwovenLayoutOptions.ColumnFitted)!;
            var draws = SteamwovenKitComposer.ExperienceSections(plan, SectionSet(plan.Layout.Step)).Value!;
            Assert.AreEqual(10, draws.Count);
            var strip = plan.Column.BottomStrip;
            // Where the ten unlit units of the row start (RAIL_LEFT of tools/steamwoven_ui/strips/gauge_kit.py); they are in the strip's dial, no layer of their own.
            int[] units = [780, 918, 1056, 1200, 1338, 1464, 1602, 1740, 1884, 2022];
            for (var n = 0; n < 10; n++)
            {
                var (draw, section) = (draws[773 + n], SteamwovenKitTable.ExperienceSections[773 + n]);
                Assert.AreEqual((strip.X + SteamwovenKitComposer.Device(plan, section.MasterX), strip.Y + SteamwovenKitComposer.Device(plan, section.MasterY)), (draw.Rect.X, draw.Rect.Y), $"{width}x{height} section {n + 1}");
                Assert.AreEqual(draw.Rect, draw.Clip, "the section lies inside the strip");
                // The tube of the unit (master px 26 to 77 of it) lies inside the section with room for its light on both sides.
                Assert.IsTrue(units[n] + 26 - section.MasterX >= 36 && section.MasterX + section.MasterWidth - units[n] - 77 >= 36, $"section {n + 1}");
                if (width != 1024) Assert.IsTrue(draw.Exact, $"{width}x{height} section {n + 1} is drawn pixel for pixel");
            }
        }
    }

    [TestMethod]
    public void The_sections_come_from_the_kit_all_ten_or_none()
    {
        var plan = SteamwovenHud.Plan(2560, 1440, SteamwovenLayoutOptions.ColumnFitted)!;
        var missing = SteamwovenKitComposer.ExperienceSections(plan, SectionSet(plan.Layout.Step, without: "gauge.xp_pip7"));
        Assert.IsNull(missing.Value);
        CollectionAssert.AreEqual(new[] { "gauge.xp_pip7" }, missing.Missing.ToArray());
        Assert.IsNull(SteamwovenKitComposer.ExperienceSections(plan, SectionSet(plan.Layout.Step, wrongSize: "gauge.xp_pip1")).Value);
    }

    [TestMethod]
    public void The_packs_frame_loses_its_edge_line_in_whole_device_pixels_and_keeps_its_lower_edge()
    {
        foreach (var scale in new[] { 1f, 1.28f, 1.8f, 2.4f, 3.6f, 4f })
        {
            var (x, y, width, height) = AreaExperienceStripLayout.PackRegion(38, 10, scale);
            Assert.AreEqual(MathF.Round(x * scale), x * scale, 1e-3, $"scale {scale}: whole pixels");
            Assert.IsTrue(x >= AreaExperienceStripLayout.PackEdge - 1e-3 && x < AreaExperienceStripLayout.PackEdge + 1 / scale, $"scale {scale}: {x}");
            Assert.AreEqual((x, 38 - 2 * x, 10 - x), (y, width, height));
        }
        // Art 779 loses 1.5 units at the right alone. (ARC-UI-6541)
        Assert.AreEqual(1.5f, AreaExperienceStripLayout.PackRightEdge(779));
        Assert.IsTrue(AreaExperienceStripLayout.ArtNumbers.Where(art => art != 779).All(art => AreaExperienceStripLayout.PackRightEdge(art) == AreaExperienceStripLayout.PackEdge));
        foreach (var (scale, right) in new[] { (4f / 3, 2f), (1.8f, 3f), (2.4f, 4f) })
        {
            var (x, _, width, _) = AreaExperienceStripLayout.PackRegion(39, 10, scale, 1.5f);
            Assert.AreEqual(AreaExperienceStripLayout.PackRegion(39, 10, scale).X, x);
            Assert.AreEqual(right, (39 - x - width) * scale, 1e-3, $"scale {scale}");
        }
        // The light over the edges left out is strongest beside the tube and weak at the piece's top.
        Assert.AreEqual(0.22f, AreaExperienceStripLayout.EdgeLight(6), 1e-4);
        Assert.IsTrue(AreaExperienceStripLayout.EdgeLight(0) < 0.02f && AreaExperienceStripLayout.EdgeLight(10) < 0.1f);
    }
}
