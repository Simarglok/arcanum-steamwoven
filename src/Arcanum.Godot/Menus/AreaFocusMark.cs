using Arcanum.Presentation.Pad;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>PROJECT: the mark of the element in focus over a window that keeps the original's picture: a light line with round corners and a dark edge on either
/// side, so that it stands out from bright and dark wood alike. The line has the accent of the theme of the gamepad. It covers nothing inside.</summary>
internal static class AreaFocusMark
{
    /// <summary>The corner of a place with round ends, and of one with sharp corners.</summary>
    public const int Round = 21, Sharp = 8;

    /// <summary>Draws the mark on <paramref name="canvas"/>; a square place gets a ring, for the round buttons.</summary>
    public static void Draw(CanvasItem canvas, (int X, int Y, int Width, int Height) place, int corner = Round)
    {
        var box = new Rect2(place.X, place.Y, place.Width, place.Height);
        var radius = place.Width == place.Height ? place.Width / 2 : Math.Min(corner, place.Height / 2);
        using var dark = Line(new Color(0, 0, 0, .75f), 5, radius + 1);
        using var light = Line(PadKitFiles.Theme == PadThemes.Glass ? Color.Color8(0x8e, 0xcb, 0xf0) : new Color(1f, .93f, .68f), 3, radius);
        canvas.DrawStyleBox(dark, box.Grow(1));
        canvas.DrawStyleBox(light, box);
    }

    private static StyleBoxFlat Line(Color colour, int width, int radius)
    {
        var line = new StyleBoxFlat { DrawCenter = false, BorderColor = colour };
        line.SetBorderWidthAll(width);
        line.SetCornerRadiusAll(radius);
        return line;
    }
}
