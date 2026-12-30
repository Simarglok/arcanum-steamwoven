namespace Arcanum.Presentation.Hud;

/// <summary>A rectangle in whole device pixels from the portrait entry's own origin.</summary>
public readonly record struct FollowerFrameBox(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
}

/// <summary>A piece of the frame's metal: where it is drawn, and the texels of the frame's picture it shows. A piece beside black shows only whole texels that no black edge crosses, so the metal is not half dark there.</summary>
public readonly record struct FollowerFramePiece(FollowerFrameBox Place, double Left, double Top, double Right, double Bottom);

/// <summary>
/// A follower's portrait entry over the kit's frame <c>hardware.followerframe</c> in whole device pixels, all counted from the entry's origin, which the viewer rounds once. One stretched picture could not give an even black line: its edges
/// fall between pixels, at each place of the column otherwise. The rule is <c>screen_layout</c> and <c>on_screen</c> of <c>tools/steamwoven_ui/strips/follower_frame.py</c>; round is half up. Godot-free. (ARC-UI-5940)
/// </summary>
public sealed record FollowerFramePixels(FollowerFrameBox Frame, FollowerFrameBox Portrait, FollowerFrameBox Ring, FollowerFrameBox HealthSlot, FollowerFrameBox FatigueSlot, int Line)
{
    private static readonly int[] UnitColumns = [0, 3, 37, 40], UnitRows = [0, 3, 37, 38, 41, 43, 46, 49];

    /// <summary>The entry at <paramref name="scale"/> device pixels a unit.</summary>
    public static FollowerFramePixels At(double scale)
    {
        if (!double.IsFinite(scale) || scale <= 0) throw new ArgumentOutOfRangeException(nameof(scale));
        int line = Math.Max(Whole(scale), 1), tall = Math.Max(Whole(3 * scale), 3);
        int near = Whole(AreaFollowerFrameLayout.ImageX * scale), far = Whole((AreaFollowerFrameLayout.ImageX + AreaFollowerFrameLayout.PortraitSize) * scale);
        var ring = new FollowerFrameBox(near - line, near - line, far + line, far + line);
        var first = Math.Max(Whole(UnitRows[3] * scale), ring.Bottom + line);
        var second = first + Whole((UnitRows[5] - UnitRows[3]) * scale);
        return new(new(0, 0, Whole(AreaFollowerFrameLayout.Width * scale), Whole(AreaFollowerFrameLayout.Height * scale)), new(near, near, far, far), ring,
            new(ring.Left, first, ring.Right, first + tall), new(ring.Left, second, ring.Right, second + tall), line);
    }

    /// <summary>The health bar's full place: the slot's width and height, one line lower, as the original lays it over the slot's light lip.</summary>
    public FollowerFrameBox HealthBar => Lower(HealthSlot);

    /// <summary>The fatigue bar's full place.</summary>
    public FollowerFrameBox FatigueBar => Lower(FatigueSlot);

    /// <summary>The black line round the portrait, four strips outside it: without a portrait picture the opening stays clear.</summary>
    public IReadOnlyList<FollowerFrameBox> RingStrips =>
    [
        new(Ring.Left, Ring.Top, Ring.Right, Portrait.Top), new(Ring.Left, Portrait.Bottom, Ring.Right, Ring.Bottom),
        new(Ring.Left, Portrait.Top, Portrait.Left, Portrait.Bottom), new(Portrait.Right, Portrait.Top, Ring.Right, Portrait.Bottom),
    ];

    /// <summary>A bar's row <paramref name="row"/> of three for a fill of <paramref name="units"/> of the bar's 34.</summary>
    public static FollowerFrameBox BarRow(FollowerFrameBox bar, int row, int units) =>
        new(bar.Left, bar.Top + Whole(row * bar.Height / 3.0), bar.Left + Whole(bar.Width * Math.Clamp(units, 0, AreaFollowerFrameLayout.BarWidth) / (double)AreaFollowerFrameLayout.BarWidth), bar.Top + Whole((row + 1) * bar.Height / 3.0));

    /// <summary>The metal of a picture of <paramref name="width"/> x <paramref name="height"/> texels in pieces between the edges of the frame's parts; the opening and the two slots are left out, and a piece without a pixel.</summary>
    public IReadOnlyList<FollowerFramePiece> Metal(int width, int height)
    {
        int[] columns = [0, Ring.Left, Ring.Right, Frame.Right], rows = [0, Ring.Top, Ring.Bottom, HealthSlot.Top, HealthSlot.Bottom, FatigueSlot.Top, FatigueSlot.Bottom, Frame.Bottom];
        double kx = width / (double)AreaFollowerFrameLayout.Width, ky = height / (double)AreaFollowerFrameLayout.Height;
        bool Black(int column, int row) => column == 1 && (row is 1 or 3 or 5);
        var pieces = new List<FollowerFramePiece>();
        for (var i = 0; i < columns.Length - 1; i++)
            for (var j = 0; j < rows.Length - 1; j++)
            {
                var place = new FollowerFrameBox(columns[i], rows[j], columns[i + 1], rows[j + 1]);
                if (Black(i, j) || place.Width <= 0 || place.Height <= 0) continue;
                // A side column keeps off the black along its whole height: a piece that meets it at a corner alone would mix it in too.
                var (left, right) = Texels(UnitColumns[i] * kx, UnitColumns[i + 1] * kx, i == 2, i == 0);
                var (top, bottom) = Texels(UnitRows[j] * ky, UnitRows[j + 1] * ky, Black(i, j - 1), Black(i, j + 1));
                pieces.Add(new(place, left, top, right, bottom));
            }
        return pieces;
    }

    // The texels from one edge to the other, set back to whole ones beside black; between two black edges that leave none, the one in the middle.
    private static (double From, double To) Texels(double from, double to, bool blackBefore, bool blackAfter)
    {
        var (low, high) = (blackBefore ? Math.Ceiling(from - 1e-9) : from, blackAfter ? Math.Floor(to + 1e-9) : to);
        return high - low >= 1 ? (low, high) : (Math.Floor((from + to) / 2), Math.Floor((from + to) / 2) + 1);
    }

    private FollowerFrameBox Lower(FollowerFrameBox slot) => slot with { Top = slot.Top + Line, Bottom = slot.Bottom + Line };

    private static int Whole(double value) => (int)Math.Floor(value + 0.5);
}
