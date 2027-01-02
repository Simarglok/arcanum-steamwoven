using Arcanum.Presentation.Pad;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// The square picture at the head of a row, such as that of a spell: where it stands on the screen, and its very soft edge, the style Shade of the prototype (<c>tools/pad_prototype/library/sheet.js</c>). A dark edge runs out into the picture; on the
/// focus it is half as dark, so that no box comes of it, and a shade goes on softly into the metal.
/// </summary>
internal static class PadSoftEdge
{
    // Units of 1920 × 1080: how far the edge reaches into the picture, and the spread of the shade around it.
    private const double Reach = 3.5, Spread = 2;
    private const float Dark = .6f, Around = .3f;

    /// <summary>The square in the row: the same whole number of pixels above, below and at the left.</summary>
    /// <param name="height">The height of the row in units.</param>
    public static Rect2 Seat(Rect2 row, double height, double scale)
    {
        var gap = (float)Math.Round(PadPicture.Seat(height).Gap * scale);
        return new(row.Position + new Vector2(gap, gap), Vector2.One * (row.Size.Y - 2 * gap));
    }

    /// <param name="strength">How strongly the picture itself is drawn.</param>
    /// <param name="lit">It lies on the focus.</param>
    public static void Draw(CanvasItem canvas, Rect2 place, double scale, float strength, bool lit)
    {
        if (lit)
        {
            // The blurred edge of a shadow as frames of one pixel, the outer ones weaker.
            var sigma = Spread * scale;
            for (var i = 0; i < Math.Ceiling(2.5 * sigma); i++) canvas.DrawRect(place.Grow(i + .5f), new(0, 0, 0, (float)(Around * strength * Math.Exp(-Math.Pow((i + .5) / sigma, 2) / 1.3))), filled: false, width: 1);
        }
        var (reach, dark, none) = ((float)(Reach * scale), new Color(0, 0, 0, Dark * strength * (lit ? .5f : 1)), new Color(0, 0, 0, 0));
        var (from, to) = (place.Position, place.End);
        void Side(Vector2 a, Vector2 b, Vector2 inward) => canvas.DrawPolygon([a, b, b + inward, a + inward], [dark, dark, none, none]);
        Side(from, new(from.X, to.Y), new(reach, 0));
        Side(new(to.X, from.Y), to, new(-reach, 0));
        Side(from, new(to.X, from.Y), new(0, reach));
        Side(new(from.X, to.Y), to, new(0, -reach));
    }
}
