using Arcanum.Presentation.Steamwoven;

namespace Arcanum.Presentation.Tests;

/// <summary>The ink of a schematic record without a kit picture (ARC-UI-5953): the drawing alone, white where the old sheet is bare. Synthetic pictures.</summary>
[TestClass]
public sealed class SchematicRecordInkTests
{
    private const int Width = 295, Height = 225;
    private static readonly byte[] Bare = Sheet(1, 0.9f, (_, _) => 1f);

    // A sheet with a slow light and the ruling of every 32 units (there the original has no blue at all); `drawn` is the share of light a drawing leaves at a unit.
    private static byte[] Sheet(int scale, float paper, Func<int, int, float> drawn, int lineShift = 0, bool rim = false)
    {
        var (width, height) = (Width * scale, Height * scale);
        var rgba = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var (ux, uy) = (x / scale, y / scale);
                var light = paper * (1f - 0.1f * ux / Width) * drawn(ux, uy);
                var line = (ux + lineShift - 19) % 32 == 0 || (uy + lineShift - 4) % 32 == 0;
                if (rim && (ux < 3 || uy < 3 || ux >= Width - 3 || uy >= Height - 3)) light *= 1.15f;
                if (rim && ux < 40 && uy < 22) light *= 0.6f;                       // the stain in the corner
                if (rim && ux is >= 3 and < 14 && uy > 100) light *= 0.7f;          // the dark edge
                var at = (y * width + x) * 4;
                (rgba[at], rgba[at + 1], rgba[at + 2], rgba[at + 3]) = ((byte)(230 * light), (byte)((line ? 160 : 210) * light), line ? (byte)0 : (byte)(150 * light), 255);
            }
        return rgba;
    }

    // A pale crate with a dark lid, up to the lower edge of the sheet.
    private static float Crate(int x, int y) => x is >= 100 and < 200 && y is >= 70 and < 218 ? y < 90 ? 0.4f : 0.9f : 1f;

    [TestMethod]
    public void The_bare_sheet_has_no_ink()
    {
        var ink = SchematicRecordInk.Of(Bare, Width, Height, Bare, Bare);
        Assert.IsNotNull(ink);
        Assert.IsTrue(ink.All(value => value == 255));
    }

    [TestMethod]
    public void An_original_gives_its_whole_drawing_the_pale_parts_too_and_nothing_beside_it()
    {
        var record = Sheet(1, 0.9f, Crate);
        var ink = SchematicRecordInk.Of(record, Width, Height, record, Bare);
        Assert.IsNotNull(ink);
        for (var y = 0; y < Height; y++)
            for (var x = 0; x < Width; x++)
            {
                var red = ink[(y * Width + x) * 4];
                if (x is >= 102 and < 198 && y is >= 72 and < 216) Assert.AreEqual(255 * Crate(x, y), red, y is >= 88 and < 92 ? 130 : 5, $"{x}, {y}");
                else if (x is < 94 or >= 206 || y is < 64) Assert.AreEqual(255, red, $"{x}, {y}");
            }
        for (var i = 3; i < ink.Length; i += 4) Assert.AreEqual(255, ink[i]);
    }

    [TestMethod]
    public void A_redraw_gives_its_drawing_without_its_paper_rim_stains_and_ruling()
    {
        const int scale = 3;
        var record = Sheet(1, 0.9f, Crate);
        var redraw = Sheet(scale, 0.7f, (x, y) => x is >= 98 and < 203 && y is >= 68 and < 218 ? 0.4f : 1f, lineShift: 1, rim: true);
        var ink = SchematicRecordInk.Of(redraw, Width * scale, Height * scale, record, Bare);
        Assert.IsNotNull(ink);
        int At(int x, int y) => ink[((y * scale + 1) * Width * scale + x * scale + 1) * 4];
        for (var y = 0; y < Height; y++)
            for (var x = 0; x < Width; x++)
                if (x is >= 101 and < 200 && y is >= 71 and < 215) Assert.IsLessThan(130, At(x, y), $"{x}, {y}");
                else if (x is < 92 or >= 209 || y is < 62) Assert.AreEqual(255, At(x, y), $"{x}, {y}");
    }

    [TestMethod]
    public void A_redraws_thin_bar_is_whole_where_the_ruling_crosses_it()
    {
        // A bar of six units over the pale one of the original, across the lines at x 115 and 147; beside it the orange line is no ink.
        const int scale = 3;
        var record = Sheet(1, 0.9f, (x, y) => x is >= 90 and < 180 && y is >= 110 and < 116 ? 0.9f : 1f);
        var redraw = Sheet(scale, 0.8f, (x, y) => x is >= 88 and < 182 && y is >= 110 and < 116 ? 0.45f : 1f);
        var ink = SchematicRecordInk.Of(redraw, Width * scale, Height * scale, record, Bare);
        Assert.IsNotNull(ink);
        for (var x = 90; x < 180; x++)
            for (var y = 111; y < 115; y++) Assert.IsLessThan(150, (int)ink[((y * scale + 1) * Width * scale + x * scale + 1) * 4], $"{x}, {y}");
        foreach (var x in new[] { 115, 147 })
            foreach (var y in new[] { 104, 106, 120, 122 }) Assert.AreEqual(255, ink[((y * scale + 1) * Width * scale + x * scale + 1) * 4], $"{x}, {y}");
    }

    [TestMethod]
    public void The_paper_between_a_redrawn_bow_and_its_string_is_no_ink()
    {
        // The original leaves the frame open on the right, the redraw closes it; the stain inside is the old paper's.
        const int scale = 3;
        var record = Sheet(1, 0.9f, (x, y) => x is >= 90 and < 170 && y is >= 72 and < 108 && (x < 98 || y < 78 || y >= 102) ? 0.5f : 1f);
        var redraw = Sheet(scale, 0.8f, (x, y) => x is < 90 or >= 170 || y is < 72 or >= 108 ? 1f : x < 98 || x >= 162 || y < 78 || y >= 102 ? 0.45f : x is >= 125 and < 135 && y is >= 88 and < 90 ? 0.8f : 1f);
        var ink = SchematicRecordInk.Of(redraw, Width * scale, Height * scale, record, Bare);
        Assert.IsNotNull(ink);
        Assert.IsLessThan(150, (int)ink[((90 * scale + 1) * Width * scale + 166 * scale + 1) * 4]);
        Assert.AreEqual(255, ink[((88 * scale + 1) * Width * scale + 130 * scale + 1) * 4]);
    }

    [TestMethod]
    public void A_picture_that_is_no_whole_record_gives_none()
    {
        Assert.IsNull(SchematicRecordInk.Of(new byte[64 * 64 * 4], 64, 64, Bare, Bare));
        Assert.IsNull(SchematicRecordInk.Of(new byte[10], Width, Height, Bare, Bare));
        Assert.IsNull(SchematicRecordInk.Of(Bare, Width, Height, Bare, new byte[10]));
        Assert.IsNull(SchematicRecordInk.Of(Bare, Width, Height, new byte[10], Bare));
    }
}
