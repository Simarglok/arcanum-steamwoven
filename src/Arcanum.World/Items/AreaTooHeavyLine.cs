namespace Arcanum.World;

/// <summary>
/// Where the line with the minimum strength lies on a weapon too heavy for its wearer: one text line over the bottom edge of the weapon's picture as drawn, from the
/// picture's left side and as wide as the picture. The text breaks at that width and only its first line has room, so a narrow picture shows the words without the number.
/// (0x577554, 0x577EEE; ledger R6331-2)
/// </summary>
public static class AreaTooHeavyLine
{
    /// <summary>On a doll with pictures at their own size; <paramref name="drawn"/> is the picture's place in the window's units.</summary>
    public static (int X, int Y, int Width, int Height) OwnSize((float X, float Y, float Width, float Height) drawn, int lineHeight) =>
        ((int)drawn.X, (int)drawn.Y + (int)drawn.Height - lineHeight, (int)drawn.Width, lineHeight);

    /// <summary>On the other party's doll, whose pictures are two thirds of their size in whole pixels, centred in <paramref name="slot"/>; the text keeps its size.</summary>
    public static (int X, int Y, int Width, int Height) TwoThirds((int X, int Y, int Width, int Height) slot, int artWidth, int artHeight, int lineHeight)
    {
        var (width, height) = (artWidth * 2 / 3, artHeight * 2 / 3);
        return (slot.X + (slot.Width - width) / 2, slot.Y + (slot.Height - height) / 2 + height - lineHeight, width, lineHeight);
    }
}
