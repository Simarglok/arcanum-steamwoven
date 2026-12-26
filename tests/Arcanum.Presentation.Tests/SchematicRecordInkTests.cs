using Arcanum.Presentation.Steamwoven;

namespace Arcanum.Presentation.Tests;

/// <summary>The ink of a schematic record without a kit picture (ARC-UI-5953): the drawing alone, white where the old sheet is bare. Synthetic pictures.</summary>
[TestClass]
public sealed class SchematicRecordInkTests
{
    private const int Width = 295, Height = 225;

    // A pale sheet with a slow light, a bright rim, the ruling of every 32 units and a stain in a corner; the drawing is a dark box with a light middle.
    private static byte[] Sheet(int scale, Func<int, int, bool>? drawn = null)
    {
        var (width, height) = (Width * scale, Height * scale);
        var rgba = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var (ux, uy) = (x / scale, y / scale);
                var light = 1f - 0.1f * ux / Width;
                if (ux < 2 || uy < 2 || ux >= Width - 2 || uy >= Height - 2) light = 1.12f;
                else if ((ux - 19) % 32 == 0 || (uy - 4) % 32 == 0) light *= 0.88f;
                else if (ux < 22 && uy < 14) light *= 0.7f;
                if (drawn?.Invoke(ux, uy) == true) light = 0.4f;
                var at = (y * width + x) * 4;
                (rgba[at], rgba[at + 1], rgba[at + 2], rgba[at + 3]) = ((byte)(200 * light), (byte)(180 * light), (byte)(120 * light), 255);
            }
        return rgba;
    }

    private static bool Box(int x, int y) => x is >= 100 and < 200 && y is >= 70 and < 150 && !(x is >= 120 and < 180 && y is >= 90 and < 130);

    [TestMethod]
    [DataRow(1)]
    [DataRow(3)]
    public void A_bare_sheet_leaves_no_ink_neither_its_rim_nor_its_ruling_nor_its_corner(int scale)
    {
        var ink = SchematicRecordInk.Of(Sheet(scale), Width * scale, Height * scale);
        Assert.IsNotNull(ink);
        Assert.IsTrue(ink.All(value => value == 255));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(3)]
    public void The_drawing_alone_is_ink_and_its_light_middle_stays_paper(int scale)
    {
        var ink = SchematicRecordInk.Of(Sheet(scale, Box), Width * scale, Height * scale);
        Assert.IsNotNull(ink);
        int At(int x, int y) => ink[(y * scale * Width * scale + x * scale) * 4];
        Assert.IsLessThan(130, At(110, 80), "the drawing");
        Assert.IsGreaterThan(245, At(142, 110), "the light middle, between two ruling lines");
        for (var x = 0; x < Width; x++)
            foreach (var y in new[] { 0, 5, 60, 160, Height - 1 }) Assert.AreEqual(255, At(x, y), $"{x}, {y}");
        for (var i = 3; i < ink.Length; i += 4) Assert.AreEqual(255, ink[i]);
    }

    [TestMethod]
    public void The_sheets_dark_edge_beside_a_drawing_is_left_out_with_the_corner()
    {
        // The box reaches the left side; under it the old sheet's edge is dimmed by a sixth, as beside the rifle of art 520.
        var sheet = Sheet(1, (x, y) => x is >= 4 and < 60 && y is >= 90 and < 130);
        for (var y = 130; y < 160; y++)
            for (var x = 3; x < 14; x++)
                for (var k = 0; k < 3; k++) sheet[(y * Width + x) * 4 + k] = (byte)(sheet[(y * Width + x) * 4 + k] * 0.84f);
        var ink = SchematicRecordInk.Of(sheet, Width, Height);
        Assert.IsNotNull(ink);
        Assert.IsLessThan(130, (int)ink[(110 * Width + 20) * 4]);
        for (var x = 0; x < 20; x++) Assert.AreEqual(255, ink[(142 * Width + x) * 4], $"{x}");
    }

    [TestMethod]
    public void A_picture_that_is_no_whole_record_gives_none()
    {
        Assert.IsNull(SchematicRecordInk.Of(new byte[64 * 64 * 4], 64, 64));
        Assert.IsNull(SchematicRecordInk.Of(new byte[10], Width, Height));
    }
}
