namespace Arcanum.Presentation.Pad;

/// <summary>One row of a <see cref="PadList"/>.</summary>
/// <param name="Id">Names what the row stands for, not its place, so the focus stays with it when others come and go.</param>
public sealed record PadListRow(string Id, string Text)
{
    /// <summary>A second text at the right edge: a price, a state.</summary>
    public string Detail { get; init; } = string.Empty;
    /// <summary>The row cannot act now; the focus still goes there.</summary>
    public bool Grey { get; init; }
    /// <summary>The thing whose picture stands before the name; empty when it has none, null in a list that has no pictures.</summary>
    public string? Picture { get; init; }
    public PadColour? Ink { get; init; }
    public bool Struck { get; init; }
}

/// <summary>
/// The common list of the pages: rows of one height, one below the other. It scrolls with the focus, goes round at its ends (<see cref="PadFocus"/>) and says when it is
/// empty. Rows out of sight are elements too, so the focus walks to them. A page with several lists gives each its name.
/// </summary>
/// <param name="name">Tells the list from the others of the page; a row that goes hands the focus on inside its list.</param>
/// <param name="box">Where the rows stand; as many are in sight as fit wholly.</param>
/// <param name="empty">What an empty list says.</param>
/// <param name="focus">The element that has the focus of the layer now.</param>
public sealed class PadList(string name, PadBox box, string empty, Func<string?> focus)
{
    public const double RowHeight = 60, Gap = 8, TextSize = 24;
    /// <summary>How far the bar stands from the rows, clear of the frame of the focus, and how wide it is; what stands beside a list leaves it both.</summary>
    public const double ScrollGap = 12, ScrollWidth = 8;
    private const double Pitch = RowHeight + Gap;

    private readonly int _shown = Math.Max(1, (int)((box.Height + Gap) / Pitch));
    private int _top;

    /// <summary>The row that had the focus last; it stays marked while the focus is beside the list. Null before the first.</summary>
    public string? Chosen { get; private set; }

    /// <summary>The element of an empty list. It takes the focus, so there always is one.</summary>
    public string Nothing => name + " nothing";

    /// <summary>The rows as elements, those in sight by the focus, and the bar that tells how far the list is scrolled.</summary>
    public IReadOnlyList<PadElement> Elements(IReadOnlyList<PadListRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Count == 0)
        {
            (_top, Chosen) = (0, null);
            return [new(Nothing, PadElementKind.Entry, box with { Height = RowHeight }, empty, TextSize, name) { Grey = true }];
        }
        var now = focus();
        var held = Find(rows, now);
        if (held >= 0) Chosen = now;
        var last = Math.Max(0, rows.Count - _shown);
        _top = Math.Clamp(_top, 0, last);
        if (Find(rows, Chosen) is >= 0 and var at) _top = Math.Clamp(_top, Math.Max(0, at - _shown + 1), Math.Min(at, last));
        var elements = new List<PadElement>(rows.Count + 1);
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            elements.Add(new(row.Id, PadElementKind.Entry, new(box.X, box.Y + (i - _top) * Pitch, box.Width, RowHeight), row.Text, TextSize, name)
            {
                Detail = row.Detail, Grey = row.Grey, Picture = row.Picture, Ink = row.Ink, Struck = row.Struck, Hidden = i < _top || i >= _top + _shown, Marked = held < 0 && row.Id == Chosen,
            });
        }
        if (last > 0)
        {
            var track = new PadBox(box.Right + ScrollGap, box.Y, ScrollWidth, _shown * Pitch - Gap);
            var part = track.Height * _shown / rows.Count;
            elements.Add(new(name + " scroll", PadElementKind.Scroll, track) { Thumb = track with { Y = track.Y + (track.Height - part) * _top / last, Height = part } });
        }
        return elements;
    }

    private static int Find(IReadOnlyList<PadListRow> rows, string? id)
    {
        if (id is not null) for (var i = 0; i < rows.Count; i++) if (rows[i].Id == id) return i;
        return -1;
    }
}
