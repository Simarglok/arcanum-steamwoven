using Arcanum.Input;
using Arcanum.Session;

namespace Arcanum.Presentation.Pad;

/// <summary>
/// What the tabs Spells and Schematics have alike (docs/ui/console-interface/pad-prototype.md, round 9): the column at the left chooses, the list beside it shows, the panel tells. Left leads to the column, right back to the list; up and down stay on their side.
/// </summary>
internal static class PadChoiceColumn
{
    public const double RowHeight = 51, ListLeft = 504, ListWidth = 704, LeftWidth = 364, Top = PadPageFrame.Top;
    private const double Left = 96, UnderPoints = Top + 96;

    /// <param name="points">The lamps of the points stand over it.</param>
    public static PadList Column(string name, bool points, double bottom, Func<string?> held) =>
        new(name, points ? new(Left, UnderPoints, LeftWidth, bottom - UnderPoints) : new(Left, Top, LeftWidth, bottom - Top), string.Empty, held, RowHeight);

    public static PadList Rows(string name, double bottom, string empty, Func<string?> held) => new(name, new(ListLeft, Top, ListWidth, bottom - Top), empty, held);

    /// <summary>The rows with room for a larger text: one whose state has no place beside its name has it below, and is higher for it.</summary>
    public static IReadOnlyList<PadListRow> Roomy(IEnumerable<PadListRow> rows, double width, double usual, double text, PadMeasure inPlayersSize) => text == 1 ? [.. rows] : [.. rows.Select(row =>
    {
        var measure = PadStory.Usual(inPlayersSize, text);
        var element = new PadElement(row.Id, PadElementKind.Entry, new(0, 0, width, usual), row.Text, PadList.TextSize * text) { Detail = row.Detail, Picture = row.Picture, Square = row.Square, ValueInk = row.ValueInk, Larger = text };
        if (PadPicture.Fits(element, true, GlyphFamily.Xbox, measure)) return row;
        // A word that is too long beside the picture takes its place.
        var (from, to) = PadPicture.Room(element with { Box = element.Box with { Height = 2 * usual } }, true, GlyphFamily.Xbox, measure);
        if (row.Text.Split(' ').Any(word => measure(word, element.TextSize, true) > to - from)) (row, element) = (row with { Picture = null, Square = false, Round = false }, element with { Picture = null, Square = false });
        for (var high = usual; ; high += 10)
        {
            // The picture grows with the row, so the room for the name is measured anew.
            var (left, right) = PadPicture.Room(element with { Box = element.Box with { Height = high } }, true, GlyphFamily.Xbox, measure);
            var need = PadPicture.HeightOf(PadPicture.Lines(row.Text, right - left, element.TextSize, true, int.MaxValue, measure).Count + (row.Detail.Length > 0 ? 1 : 0), element.TextSize) + 20;
            if (need <= high || high > 4 * usual) return row with { Height = high, DetailBelow = row.Detail.Length > 0 };
        }
    })];

    /// <summary>The rows of one list as they stand at every size of the text, the chosen one marked while the focus is elsewhere.</summary>
    /// <param name="marked">The one that is chosen; null: none is marked.</param>
    public static IEnumerable<PadElement> Settled(IEnumerable<PadElement> rows, string? marked, string? focus) =>
        rows.Select(row => row with { Settled = true, Marked = row.Kind == PadElementKind.Entry && row.Id == marked && row.Id != focus });

    /// <summary>The sign of the button something lies on, between its name and what stands at the right; none where there is no room for it.</summary>
    /// <param name="from">Where the name begins, from the left edge of the row.</param>
    public static IEnumerable<PadElement> Signs(PadElement row, int place, double from, double y, PadMeasure measure)
    {
        var (thumb, signs) = (PadSlots.ThumbOf(place), new List<(ControllerButtons Button, PromptTrigger Trigger, double Wide)>());
        double Wide(ControllerButtons button, PromptTrigger trigger) => PadPicture.SignWidth(button, trigger, GlyphFamily.Xbox, measure);
        if (place >= PadSlots.Near) signs.Add((ControllerButtons.None, PromptTrigger.Left, Wide(ControllerButtons.None, PromptTrigger.Left)));
        signs.Add((thumb.Button, thumb.Trigger, Wide(thumb.Button, thumb.Trigger)));
        var at = row.Box.Right - (row.Inset ?? PadPicture.Padding) - (row.Detail.Length == 0 || row.DetailBelow ? 0 : measure(row.Detail, row.TextSize, true) + PadPicture.DetailGap) - signs.Sum(sign => sign.Wide + 4);
        if (at < row.Box.X + from + measure(row.Text, row.TextSize, true) + PadPicture.DetailGap) yield break;
        foreach (var ((button, trigger, wide), i) in signs.Select((sign, i) => (sign, i)))
        {
            yield return new($"{row.Id} button {i}", PadElementKind.Label, new(at, y, wide, 40)) { Settled = row.Settled, On = row.Id, Button = button, Trigger = trigger, Inset = 0, Tap = row.TakesFocus ? new(Element: row.Id) : null };
            at += wide + 4;
        }
    }

    /// <summary>Where a direction leads; null: nowhere.</summary>
    /// <param name="column">The name of the list at the left, <paramref name="list"/> that of the one beside it, <paramref name="low"/> that of the places under both.</param>
    /// <param name="chosen">What was chosen last in the column and in the list.</param>
    public static string? Next(IReadOnlyList<PadElement> elements, string? focus, PadDirection to, bool again, string column, string list, string? low, (string? Column, string? List) chosen)
    {
        string[] Of(string? name) => name is null ? [] : [.. elements.Where(element => element.TakesFocus && element.List == name).Select(element => element.Id)];
        string? Kept(string[] rows, string? id) => rows.Contains(id) ? id : rows.FirstOrDefault();
        var (left, middle, under) = (Of(column), Of(list), Of(low));
        var step = to is PadDirection.Up or PadDirection.Left ? -1 : 1;
        if (Array.IndexOf(left, focus) is >= 0 and var at)
            return to == PadDirection.Right ? again ? null : Kept(middle, chosen.List) : to == PadDirection.Left ? null : at + step is var next && next >= 0 && next < left.Length ? left[next] : again ? null : left[(next + left.Length) % left.Length];
        if (Array.IndexOf(under, focus) is >= 0 and var place)
            return to == PadDirection.Up ? again ? null : Kept(middle, chosen.List) : to == PadDirection.Down ? null : under.ElementAtOrDefault(place + step) ?? (to == PadDirection.Left && !again ? Kept(left, chosen.Column) : null);
        return to switch
        {
            PadDirection.Left => again ? null : Kept(left, chosen.Column), PadDirection.Right => null,
            _ => Array.IndexOf(middle, focus) + step is var row && row >= 0 && row < middle.Length ? middle[row] : to == PadDirection.Down && !again ? under.FirstOrDefault() : null,
        };
    }
}
