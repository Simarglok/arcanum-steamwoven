namespace Arcanum.Presentation.Pad;

/// <summary>What stands at the head of a row in place of a picture of the game: a sign of the kit, such as that of a skill, or the two letters of an attribute. It is a name in <see cref="PadElement.Picture"/>, and drawn like the square picture of a spell.</summary>
public static class PadRowSign
{
    private const string Part = "kit ", Two = "letters ", LargeTwo = "large letters ";
    /// <summary>The size of the font of the two letters, and where the words behind them begin.</summary>
    private const double LetterSize = 31, LargeSize = 42, LetterRoom = 78, Words = 12;
    private static readonly PadColour Silver = new(0xcf, 0xd2, 0xd2);

    /// <summary>The name of a sign of the kit, by its kind in the style.</summary>
    public static string Kit(string kind) => Part + kind;
    /// <summary>The name of two letters.</summary>
    /// <param name="large">As at the head of a panel.</param>
    public static string Letters(string two, bool large = false) => (large ? LargeTwo : Two) + two;

    /// <summary>The role is a picture of the kit alone: without the kit nothing stands there.</summary>
    internal static bool Adorns(string? role) => role is "dial" or "dial.needle" or "scale" or "scale.pointer" or "heart" or "cross" || role is not null && (role.StartsWith("skill.", StringComparison.Ordinal) || role.StartsWith("group.", StringComparison.Ordinal));

    private static string? After(string? name, string mark) => name is not null && name.StartsWith(mark, StringComparison.Ordinal) ? name[mark.Length..] : null;

    /// <summary>Where the words of a row begin behind its sign; null when it has none of these.</summary>
    internal static double? Width(PadElement element) => After(element.Picture, Two) is not null ? LetterRoom
        : After(element.Picture, Part) is not null && PadPicture.Seat(element.Box.Height) is var (gap, size) ? gap + size + Words : null;

    /// <returns>False when the element has another picture, or none.</returns>
    internal static bool Draw(List<PadMark> marks, PadKit? kit, PadElement element, bool on, PadColour ink)
    {
        if (After(element.Picture, Two) is { } two)
        {
            marks.Add(Lettered(two, new(element.Box.X, element.Box.Y, LetterRoom, element.Box.Height), LetterSize, on ? ink : kit?.Ink("letters") ?? Silver));
            return true;
        }
        if (After(element.Picture, LargeTwo) is { } head)
        {
            marks.Add(Lettered(head, element.Box, LargeSize, kit?.Ink("letters") ?? Silver));
            return true;
        }
        if (After(element.Picture, Part) is not { } kind) return false;
        var (gap, size) = PadPicture.Seat(element.Box.Height);
        PadDress.Lay(marks, kit, kind, "", new(element.Box.X + gap, element.Box.Y + gap, size, size));
        return true;
    }

    /// <summary>Two letters in the middle of a box. They do not grow with the text: the name beside them does.</summary>
    internal static PadMark Lettered(string two, PadBox box, double size, PadColour ink) => new(PadMarkKind.Text, new(box.X, box.CentreY - size / 2, box.Width, size), ink, size, two) { Lettered = true };

    /// <summary>What lies on the element in focus takes its ink there.</summary>
    internal static PadElement InFocus(PadElement element, PadKit? kit) => element.Text.Length == 0 && element.Detail.Length == 0 ? element : element with { Ink = kit is null ? PadPicture.Dark : null, ValueInk = null, Role = kit is null ? null : "line.focus" };
}
