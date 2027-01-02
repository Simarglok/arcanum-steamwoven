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
    /// <summary>The picture is a square with a soft edge, as that of a spell (<see cref="PadElement.Square"/>).</summary>
    public bool Square { get; init; }
    /// <inheritdoc cref="PadElement.Round"/>
    public bool Round { get; init; }
    /// <summary>What stands before the name in place of a picture: the mark of a group, or a tick.</summary>
    public PadHead Head { get; init; }
    /// <summary>How far the row is moved in, as one of a group under its heading.</summary>
    public double Indent { get; init; }
    /// <summary>The height where it is not that of the list.</summary>
    public double? Height { get; init; }
    /// <inheritdoc cref="PadElement.DetailBelow"/>
    public bool DetailBelow { get; init; }
    public PadColour? Ink { get; init; }
    /// <inheritdoc cref="PadElement.ValueInk"/>
    public PadColour? ValueInk { get; init; }
    public bool Struck { get; init; }
}

/// <summary>
/// The common list of the pages: rows one below the other, of one height where a row does not say another. It scrolls with the focus, goes round at its ends (<see cref="PadFocus"/>) and says when it is
/// empty. Rows out of sight are elements too, so the focus walks to them. A page with several lists gives each its name.
/// </summary>
/// <param name="name">Tells the list from the others of the page; a row that goes hands the focus on inside its list.</param>
/// <param name="box">Where the rows stand; as many are in sight as fit wholly.</param>
/// <param name="empty">What an empty list says.</param>
/// <param name="focus">The element that has the focus of the layer now.</param>
/// <param name="height">The height of a row, so that a list can end level with what stands beside it.</param>
public sealed class PadList(string name, PadBox box, string empty, Func<string?> focus, double height = PadList.RowHeight)
{
    public const double RowHeight = 60, Gap = 8, TextSize = 24;
    /// <summary>How far the bar stands from the rows, clear of the frame of the focus, and how wide it is; what stands beside a list leaves it both.</summary>
    public const double ScrollGap = 12, ScrollWidth = 8;

    private int _top;

    /// <summary>The row that had the focus last; it stays marked while the focus is beside the list. Null before the first.</summary>
    public string? Chosen { get; private set; }

    /// <summary>The element of an empty list. It takes the focus, so there always is one.</summary>
    public string Nothing => name + " nothing";

    /// <summary>The rows as elements, those in sight by the focus, and the bar that tells how far the list is scrolled.</summary>
    /// <param name="says">What the list says now when it is empty; null: the usual.</param>
    public IReadOnlyList<PadElement> Elements(IReadOnlyList<PadListRow> rows, string? says = null)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Count == 0)
        {
            (_top, Chosen) = (0, null);
            return [new(Nothing, PadElementKind.Entry, box with { Height = height }, says ?? empty, TextSize, name) { Grey = true }];
        }
        var now = focus();
        var held = Find(rows, now);
        if (held >= 0) Chosen = now;
        // Where each row begins, with the gap under it, and the end of the last one.
        var from = new double[rows.Count + 1];
        for (var i = 0; i < rows.Count; i++) from[i + 1] = from[i] + (rows[i].Height ?? height) + Gap;
        // The row after the last one that is in sight when the list begins at this one.
        int Until(int top) { var end = top + 1; while (end < rows.Count && from[end + 1] - from[top] <= box.Height + Gap + .01) end++; return end; }
        var last = rows.Count - 1;
        while (last > 0 && from[^1] - from[last - 1] <= box.Height + Gap + .01) last--;
        _top = Math.Clamp(_top, 0, last);
        if (Find(rows, Chosen) is >= 0 and var at) { _top = Math.Min(_top, at); while (at >= Until(_top)) _top++; }
        var until = Until(_top);
        var elements = new List<PadElement>(rows.Count + 1);
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            elements.Add(new(row.Id, PadElementKind.Entry, new(box.X + row.Indent, box.Y + from[i] - from[_top], box.Width - row.Indent, row.Height ?? height), row.Text, TextSize, name)
            {
                Detail = row.Detail, DetailBelow = row.DetailBelow, Grey = row.Grey, Picture = row.Picture, Square = row.Square, Round = row.Round, Head = row.Head, Ink = row.Ink, ValueInk = row.ValueInk, Struck = row.Struck, Hidden = i < _top || i >= until, Marked = held < 0 && row.Id == Chosen,
            });
        }
        if (last > 0)
        {
            var track = new PadBox(box.Right + ScrollGap, box.Y, ScrollWidth, from[until] - from[_top] - Gap);
            elements.Add(new(name + " scroll", PadElementKind.Scroll, track) { Thumb = track with { Y = track.Y + track.Height * from[_top] / from[^1], Height = track.Height * (from[until] - from[_top]) / from[^1] } });
        }
        return elements;
    }

    private static int Find(IReadOnlyList<PadListRow> rows, string? id)
    {
        if (id is not null) for (var i = 0; i < rows.Count; i++) if (rows[i].Id == id) return i;
        return -1;
    }
}
