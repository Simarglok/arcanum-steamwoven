namespace Arcanum.Presentation.Pad;

/// <summary>
/// A window of the original with its two strips (the ready heroes, a new character, the lists of saves) where it stands on the pad's screen: how large one of its 800 × 600 pixels is, and its
/// top left corner, in units of 1920 × 1080. Where it fills the height, the usual line of prompts would lie over its round button at the right, so the prompts stand in the message window between the two buttons.
/// </summary>
/// <param name="Tells">The game tells something in the message window.</param>
public sealed record PadStripScreen(double Scale, double X, double Y, bool Tells = false)
{
    /// <summary>The black inside of the message window, within its frame.</summary>
    private static readonly (int X, int Y, int Width, int Height) Field = (210, 503, 380, 84);

    /// <summary>The round buttons of the bottom strip with the mark of the focus round them, at the same places in all these windows.</summary>
    public static IReadOnlyList<(int X, int Y, int Width, int Height)> Buttons { get; } = [AreaNewCharacterArtLayout.Mark(AreaNewCharacterRow.Cancel), AreaNewCharacterArtLayout.Mark(AreaNewCharacterRow.Accept)];

    public PadBox Place((int X, int Y, int Width, int Height) box) => new(X + box.X * Scale, Y + box.Y * Scale, box.Width * Scale, box.Height * Scale);

    /// <summary>Where the prompts stand instead of their usual line; null where that line is as high or as low as no button. The words on the buttons do not matter, so the prompts do not jump with the focus.</summary>
    public PadBox? Room(PadBox line)
    {
        if (!Buttons.Select(Place).Any(button => button.Y < line.Bottom && button.Bottom > line.Y)) return null;
        var field = Place(Field);
        // As high as usual where the window has room there; under what the game tells.
        var lowest = Math.Max(field.Y, field.Bottom - line.Height);
        return new(field.X, Tells ? lowest : Math.Clamp(line.Y, field.Y, lowest), field.Width, line.Height);
    }
}
