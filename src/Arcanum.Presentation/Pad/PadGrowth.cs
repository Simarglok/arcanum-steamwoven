using Arcanum.Input;
namespace Arcanum.Presentation.Pad;

/// <summary>
/// Makes room on one page for text larger than the usual. A page lays itself out for the usual size; here each box grows as its text needs, what stands below it moves down, and a column that no longer fits scrolls: with
/// the focus, or by the right stick where it has none. At the usual size nothing is changed. A size is only ever less than the player's where a word or a line of tabs has no room for it, and never less than the usual one.
/// </summary>
internal sealed class PadGrowth
{
    /// <summary>A finger on the line under a text that goes on.</summary>
    public const string More = "more of the text";
    // Boxes of neighbouring lines may overlap by this much; columns closer than Beside scroll as one.
    private const double Overlap = 6, Beside = 12, BarWidth = 8, MoreText = 22, Speed = 900, Tilt = .25, HighestDialog = 54;
    private const string Answers = "answers";

    // One element, or a panel or a long list with what it holds.
    private sealed record Node(PadElement? Element, PadBox Usual, IReadOnlyList<Node> Inside);
    // Rows: the focus is in it and moves it, and there is no text to read beside the rows.
    private sealed record Part(double Offset, double Most, double View, bool Rows, int Said);

    private readonly Dictionary<string, Part> _parts = [];
    private readonly HashSet<string> _seen = [];
    private IReadOnlyList<PadElement> _usual = [], _laid = [];
    private (PadLook Look, string? Focus, double Width, GlyphFamily Family)? _for;
    private (string? Focus, PadLook Look)? _last;
    private PadType _type = null!;
    private List<PadElement> _out = [];

    /// <summary>The page with its text in the player's size.</summary>
    /// <param name="focus">The element that has the focus.</param>
    public IReadOnlyList<PadElement> Lay(IPadPage page, IReadOnlyList<PadElement> elements, string? focus, PadType type)
    {
        if (type.Look.Text == 1 || elements.Count == 0) return elements;
        var now = (type.Look, focus, type.Measure("Quick", 100, false), type.Family);
        if (_for == now && _usual.SequenceEqual(elements)) return _laid;
        (_for, _usual, _type, _out) = (now, elements, type, new(elements.Count));
        _seen.Clear();
        if (page.FitsText) _out.AddRange(Sized(elements, page.Layer.CoversWorld, type)); else Page(page, elements, focus);
        foreach (var gone in _parts.Keys.Except(_seen).ToArray()) _parts.Remove(gone);
        _last = (focus, type.Look);
        return _laid = _out;
    }

    /// <summary>The elements where they stand, with their text as large as its box allows, for a page that made the room itself.</summary>
    public static IEnumerable<PadElement> Sized(IReadOnlyList<PadElement> elements, bool covers, PadType type) => elements.Select(element =>
    {
        var plated = PadPicture.Plated(covers, elements, element);
        var size = element.TextSize * type.Look.Text;
        if (element.Kind == PadElementKind.Spot) size = Math.Max(element.TextSize, Math.Min(size, element.Box.Height - 8));
        else while (size > element.TextSize && !PadPicture.Fits(element with { TextSize = size, Larger = type.Look.Text }, plated, type.Family, type.Measure)) size = Math.Max(element.TextSize, size - 1);
        return element with { TextSize = size, Larger = type.Look.Text };
    });

    /// <summary>The right stick, or a finger on the line under the text, moves the texts that do not fit. Rows alone go with the focus.</summary>
    /// <returns>Something moved.</returns>
    public bool Scroll(double by, bool round = false)
    {
        var moved = false;
        foreach (var (key, part) in _parts.ToArray())
        {
            if (part.Most <= 0 || part.Rows) continue;
            var to = round && part.Offset >= part.Most - 1 ? 0 : Math.Clamp(part.Offset + by, 0, part.Most);
            moved |= to != part.Offset;
            _parts[key] = part with { Offset = to };
        }
        if (moved) _for = null;
        return moved;
    }

    /// <summary>A direction was pressed: the focus comes back into view, also where it has no neighbour to go to.</summary>
    public void ToFocus() => (_last, _for) = (null, null);

    public bool Stick(double y, double seconds) => Math.Abs(y) > Tilt && Scroll(y * Speed * seconds);

    /// <summary>One text further, and from its end back to the start.</summary>
    public bool Turn() => Scroll(_parts.Values.Where(part => part is { Rows: false, Most: > 0 }).Select(part => part.View * .8).DefaultIfEmpty(0).Min(), round: true);

    private void Page(IPadPage page, IReadOnlyList<PadElement> elements, string? focus)
    {
        var land = elements.FirstOrDefault(element => element.Kind == PadElementKind.Land);
        // What lies on a map or on the ground keeps its place.
        bool Fixed(PadElement element) => element.Kind is PadElementKind.Ring or PadElementKind.Ground or PadElementKind.Line or PadElementKind.Spot or PadElementKind.Cursor or PadElementKind.Land
            || land is not null && PadPlate.Meet(land.Box, element.Box);
        var rest = Strips(elements.Where(element => !Fixed(element)));
        var plate = rest.FirstOrDefault(panel => IsPlate(panel) && rest.All(element => element.Hidden || ReferenceEquals(element, panel) || PadPicture.Holds(panel.Box, element.Box)));
        if (plate is not null) Dialog(plate, [.. rest.Where(element => !ReferenceEquals(element, plate))], focus);
        else
        {
            var panels = rest.Where(IsPlate).ToArray();
            var head = rest.Where(element => element.Strip is not null || page.Layer.CoversWorld && element.List is null && element.Box.Bottom <= PadPageFrame.Top && !panels.Any(panel => PadPicture.Holds(panel.Box, element.Box))).ToArray();
            var (top, down) = (Flow(head), 0d);
            // The room between the head and the page is used up first.
            var body = rest.Except(head).Select(element => element.Box.Y).DefaultIfEmpty(PadPageFrame.Top).Min();
            // A page that begins higher keeps a gap for the frame of the focus.
            var free = !page.Layer.CoversWorld ? 0 : body < PadPageFrame.Top ? body - 16 : PadPageFrame.Top - 8;
            foreach (var element in top) { _out.Add(element.Now); down = Math.Max(down, element.Now.Box.Bottom - Math.Max(free, element.Usual.Bottom)); }
            foreach (var column in Columns(rest.Except(head))) Column(column, down, focus, page.Layer.CoversWorld);
        }
        _out.AddRange(Sized([.. elements.Where(Fixed)], page.Layer.CoversWorld, _type));
    }

    private static bool IsPlate(PadElement element) => element is { Kind: PadElementKind.Panel, Text.Length: 0, Detail.Length: 0 };

    // A line of tabs shares its width anew, as large as all its names have room for.
    private List<PadElement> Strips(IEnumerable<PadElement> elements)
    {
        var all = elements.ToList();
        foreach (var strip in all.Where(element => element is { Strip: not null, Text.Length: > 0 }).GroupBy(element => element.Strip).ToArray())
        {
            PadElement[] names = [.. strip];
            var (room, size) = (names.Sum(name => name.Box.Width), names[0].TextSize * _type.Look.Text);
            double Wide(PadElement name) => _type.Measure(name.Text, size, true) + 2 * PadPicture.Padding;
            while (size > names[0].TextSize && names.Sum(Wide) > room) size = Math.Max(names[0].TextSize, size - .5);
            var (x, free) = (names[0].Box.X, (room - names.Sum(Wide)) / names.Length);
            for (var i = 0; i < names.Length; i++)
            {
                var width = Wide(names[i]) + free;
                var at = all.IndexOf(names[i]);
                all[at] = names[i] with { Box = names[i].Box with { X = x, Width = width }, TextSize = size };
                (names[i], x) = (all[at], x + width + (i + 1 < names.Length ? names[i + 1].Box.X - names[i].Box.Right : 0));
            }
            // The lines between the names go with them.
            if (all.RemoveAll(element => element.Strip == strip.Key && element.Role == PadPageFrame.Divider) > 0) all.AddRange(PadPageFrame.Dividers(strip.Key!, names));
        }
        return all;
    }

    // What stands side by side with a gap scrolls apart. The bar of a list belongs to it and takes nothing from the gap.
    private static List<List<PadElement>> Columns(IEnumerable<PadElement> elements)
    {
        var columns = new List<List<PadElement>>();
        var right = double.NegativeInfinity;
        foreach (var element in elements.OrderBy(element => element.Box.X))
        {
            var bar = element.Kind == PadElementKind.Scroll && columns.Count > 0;
            if (!bar && element.Box.X > right + Beside) columns.Add([]);
            columns[^1].Add(element);
            if (!bar) right = Math.Max(right, element.Box.Right);
        }
        return columns;
    }

    private static double Top(IEnumerable<PadElement> elements) => elements.Where(element => !element.Hidden).Min(element => element.Box.Y);
    private static double Bottom(IEnumerable<PadElement> elements) => elements.Where(element => !element.Hidden).Max(element => element.Box.Bottom);

    // A column of a page: its own plate stays, and what is below a long list stays under it.
    private void Column(List<PadElement> column, double down, string? focus, bool covers)
    {
        var plate = column.FirstOrDefault(panel => IsPlate(panel) && column.All(element => element.Hidden || ReferenceEquals(element, panel) || PadPicture.Holds(panel.Box, element.Box)));
        List<PadElement> inside = [.. column.Where(element => !ReferenceEquals(element, plate))];
        if (inside.Count == 0) { _out.Add(plate!); return; }
        var lists = inside.Where(element => element.Hidden).Select(element => element.List).ToHashSet();
        // So does a panel at the lower edge of the page, however few the rows are.
        var foot = inside.Where(IsPlate).Where(panel => inside.Any(element => !element.Hidden && (lists.Contains(element.List) || element.List is not null && plate is null && panel.Box.Bottom >= PadPageFrame.Bottom) && element.Box.Bottom <= panel.Box.Y)).Select(panel => (double?)panel.Box.Y).Min();
        PadElement[] below = [.. inside.Where(element => !element.Hidden && element.Box.Y >= foot)];
        inside.RemoveAll(below.Contains);
        var (top, bottom) = (Top(inside) + down, plate is null ? PadPageFrame.Bottom : Math.Max(PadPageFrame.Bottom, plate.Box.Bottom));
        if (below.Length > 0)
        {
            var feet = Flow(below);
            var up = Bottom(below) - feet.Max(element => element.Now.Box.Bottom);
            _out.AddRange(feet.Select(element => Down(element.Now, up)));
            // A few rows end far above it, and may come down as near to it as many do.
            bottom = Top(below) + up - Math.Min(24, Top(below) - Bottom(inside));
        }
        var laid = Flow(inside);
        var need = Height(laid);
        if (plate is not null)
        {
            var under = Math.Clamp(plate.Box.Bottom - Bottom(inside), 8, 24);
            var end = Math.Clamp(top + need + under, plate.Box.Bottom, bottom);
            _out.Add(plate with { Box = plate.Box with { Y = plate.Box.Y + down, Height = end - plate.Box.Y - down } });
            bottom = end - under;
        }
        // Over the world there is room above.
        else if (!covers) top = Math.Max(HighestDialog, Math.Min(top, bottom - need));
        View("column " + column[0].Box.X.ToString(System.Globalization.CultureInfo.InvariantCulture), laid, top, bottom, focus, Bar(column, plate));
    }

    // A box over the page or the world: it grows around its middle, the title and the answers stay in view.
    private void Dialog(PadElement plate, List<PadElement> inside, string? focus)
    {
        var title = inside.Where(element => element.Kind == PadElementKind.Title).Select(element => (double?)element.Box.Bottom).Min();
        PadElement[] head = [.. inside.Where(element => element.Strip is not null || element.Box.Bottom <= title)], foot = [.. inside.Where(element => element.List == Answers)];
        var columns = Columns(inside.Except(head).Except(foot));
        var (over, under) = (Flow(head), Flow(foot));
        var from = columns.Count > 0 ? columns.Min(Top) : Bottom(head);
        var to = columns.Count > 0 ? columns.Max(Bottom) : from;
        var (above, below) = (from - plate.Box.Y + (head.Length > 0 ? over.Max(element => element.Now.Box.Bottom) - Bottom(head) : 0), plate.Box.Bottom - to + (foot.Length > 0 ? Height(under) - (Bottom(foot) - Top(foot)) : 0));
        var laid = columns.Select(Flow).ToArray();
        var (highest, lowest) = (Math.Min(HighestDialog, plate.Box.Y), Math.Max(PadPageFrame.Bottom, plate.Box.Bottom));
        var need = columns.Select((column, i) => Top(column) - from + Height(laid[i])).DefaultIfEmpty(0).Max();
        var height = Math.Min(Math.Max(plate.Box.Height, above + need + below), lowest - highest);
        var y = Math.Round(Math.Clamp(plate.Box.CentreY - height / 2, highest, lowest - height));
        _out.Add(plate with { Box = plate.Box with { Y = y, Height = height } });
        _out.AddRange(over.Select(element => Down(element.Now, y - plate.Box.Y)));
        for (var i = 0; i < laid.Length; i++) View("part " + i, laid[i], y + above + Top(columns[i]) - from, y + height - below, focus, Bar(columns[i], null));
        if (foot.Length > 0) _out.AddRange(under.Select(element => Down(element.Now, y + height - (plate.Box.Bottom - Bottom(foot)) - under.Max(last => last.Now.Box.Bottom))));
    }

    // Where the bar of a column stands that scrolls: in a panel between its frame and the text.
    private static double Bar(List<PadElement> column, PadElement? plate) => column.FirstOrDefault(element => element.Kind == PadElementKind.Scroll)?.Box.X ?? (plate is null ? column.Max(element => element.Box.Right) + PadList.ScrollGap : plate.Box.Right - 3 * BarWidth);

    private static PadElement Down(PadElement element, double by) => element with { Box = element.Box with { Y = element.Box.Y + by } };

    private static double Height(IReadOnlyList<(PadElement Now, PadBox Usual)> laid) => laid.Count == 0 ? 0 : laid.Max(element => element.Now.Box.Bottom) - laid.Min(element => element.Now.Box.Y);

    // Shows as much of a column as there is room for.
    private void View(string key, IReadOnlyList<(PadElement Now, PadBox Usual)> laid, double top, double bottom, string? focus, double bar)
    {
        if (laid.Count == 0) return;
        var (from, need) = (laid.Min(element => element.Now.Box.Y), Height(laid));
        if (need <= bottom - top + 1) { _out.AddRange(laid.Select(element => Down(element.Now, top - from))); return; }
        var held = laid.Select(element => element.Now).FirstOrDefault(element => element.Id == focus && element.TakesFocus);
        // The line that tells how to go on; in a list the focus does it, but for a text under its rows.
        var rows = laid.Any(element => element.Now.List is not null && element.Now.List != Answers) && laid.All(element => element.Now.Kind != PadElementKind.Reading);
        var line = MoreText * _type.Look.Text + 14;
        if (held is null || !rows) bottom -= line;
        var said = new HashCode();
        // In letters of another size a text begins anew.
        said.Add(_type.Look);
        foreach (var (element, _) in laid) said.Add(element.Text);
        var (now, before) = (said.ToHashCode(), _parts.GetValueOrDefault(key));
        var (view, most) = (bottom - top, need - (bottom - top));
        var offset = before is null || held is null && before.Said != now ? 0 : Math.Clamp(before.Offset, 0, most);
        if (held is not null && (before is null || _last != (focus, _type.Look) || before.Said != now))
        {
            var (at, end) = (held.Box.Y - from, held.Box.Bottom - from);
            offset = Math.Clamp(offset, Math.Min(end - view, at), at);
            // The first and the last one bring what stands over and under them.
            if (laid.All(element => !element.Now.TakesFocus || element.Now.Box.Y - from >= at)) offset = Math.Max(0, Math.Min(offset, end - view));
            else if (laid.All(element => !element.Now.TakesFocus || element.Now.Box.Bottom - from <= end)) offset = Math.Min(most, at);
        }
        _parts[key] = new(offset, most, view, held is not null && rows, now);
        _seen.Add(key);
        PadElement[] shown = [.. laid.SelectMany(element => Lines(Down(element.Now, top - from - offset)))];
        bool Whole(PadBox box) => box.Y >= top - 1 && box.Bottom <= bottom + 1;
        // The edge of a panel none of whose words is in sight would look like an empty field.
        bool Empty(PadElement panel) { var held = shown.Where(element => !ReferenceEquals(element, panel) && PadPicture.Holds(panel.Box, element.Box)).ToArray(); return held.Length > 0 && !held.Any(element => Whole(element.Box)); }
        foreach (var element in shown)
        {
            var box = element.Box;
            if (Whole(box)) { _out.Add(element); continue; }
            var seen = box with { Y = Math.Max(top, box.Y), Height = Math.Min(bottom, box.Bottom) - Math.Max(top, box.Y) };
            if (IsPlate(element) && seen.Height > 0) { if (!Empty(element)) _out.Add(element with { Box = seen }); }
            else if (element.Kind == PadElementKind.Grid && seen.Height > 0) _out.Add(element with { Box = seen, WholeGrid = box });
            else
            {
                // The cells of a thing that is cut are not shown as empty ones.
                if (element.Kind == PadElementKind.Thing && seen.Height > 4) _out.Add(new(element.Id + " cut", PadElementKind.Thing, seen) { Grey = element.Grey });
                if (element.TakesFocus) _out.Add(element with { Hidden = true });
            }
        }
        var track = new PadBox(bar, top, BarWidth, view);
        _out.Add(new(key + " scroll", PadElementKind.Scroll, track) { Thumb = track with { Y = top + view * offset / need, Height = view * view / need } });
        if (held is not null && rows) return;
        var (left, right) = (laid.Min(element => element.Now.Box.X), laid.Max(element => element.Now.Box.Right));
        _out.Add(new(key + " more", PadElementKind.Label, new(left, bottom + 2, right - left, line - 2), "Right stick: more", MoreText * _type.Look.Text) { Centred = true, Ink = PadPicture.Dim, Larger = _type.Look.Text, Tap = new(Action: More) });
    }

    // A long text goes line by line over the edge of its part.
    private IEnumerable<PadElement> Lines(PadElement element)
    {
        if (element.Kind is not (PadElementKind.Reading or PadElementKind.Label or PadElementKind.Title) || element.Detail.Length > 0 || element.Text.Length == 0) { yield return element; yield break; }
        var (left, right) = PadPicture.Room(element, false, _type.Family, _type.Measure);
        var lines = PadPicture.Lines(element.Text, right - left, element.TextSize, element.Heavy, int.MaxValue, _type.Measure);
        if (lines.Count == 1) { yield return element; yield break; }
        var pitch = element.TextSize * PadPicture.LinePitch;
        var y = element.Kind == PadElementKind.Reading ? element.Box.Y : element.Box.CentreY - ((lines.Count - 1) * pitch + element.TextSize) / 2;
        for (var i = 0; i < lines.Count; i++, y += pitch)
            if (lines[i].Length > 0) yield return element with { Id = $"{element.Id} line {i + 1}", Box = element.Box with { Y = y, Height = element.TextSize }, Text = lines[i] };
    }

    // The elements one below the other, each as high as its text, with the gaps they had.
    private List<(PadElement Now, PadBox Usual)> Flow(IReadOnlyList<PadElement> elements)
    {
        var laid = new List<(PadElement, PadBox)>(elements.Count);
        if (elements.Count > 0) Place(Nodes(elements), 0, laid);
        return laid;
    }

    private static List<Node> Nodes(IReadOnlyList<PadElement> elements)
    {
        var (nodes, taken) = (new List<Node>(), new HashSet<string>());
        // A list that scrolls by itself is laid out whole: its rows out of sight stand over and under the others.
        foreach (var rows in elements.Where(element => element.List is not null).GroupBy(element => element.List).Where(list => list.Any(row => row.Hidden)))
        {
            PadElement[] all = [.. rows];
            var (first, from) = (Top(all), all[0].Box.Y);
            nodes.Add(new(null, PadBox.Around([.. all.Select(row => row.Box)]) with { Y = first, Height = Bottom(all) - first }, [.. all.Select(row => row with { Hidden = false, Box = row.Box with { Y = first + row.Box.Y - from } }).Select(row => new Node(row, row.Box, []))]));
            taken.UnionWith(all.Select(row => row.Id));
        }
        PadElement[] single = [.. elements.Where(element => element.Kind != PadElementKind.Scroll && !taken.Contains(element.Id))];
        foreach (var panel in single.Where(IsPlate).OrderBy(panel => panel.Box.Width * panel.Box.Height))
        {
            PadElement[] held = [.. single.Where(element => !taken.Contains(element.Id) && !ReferenceEquals(element, panel) && PadPicture.Holds(panel.Box, element.Box))];
            var kept = nodes.Where(node => PadPicture.Holds(panel.Box, node.Usual)).ToArray();
            if (held.Length == 0 && kept.Length == 0) continue;
            nodes.RemoveAll(kept.Contains);
            nodes.Add(new(panel, panel.Box, [.. held.Select(element => new Node(element, element.Box, [])), .. kept]));
            taken.UnionWith(held.Select(element => element.Id));
            taken.Add(panel.Id);
        }
        nodes.AddRange(single.Where(element => !taken.Contains(element.Id)).Select(element => new Node(element, element.Box, [])));
        return nodes;
    }

    // Gives back the lowest edge.
    private double Place(IReadOnlyList<Node> nodes, double by, List<(PadElement, PadBox)> laid)
    {
        var (done, lowest) = (new List<(PadBox Usual, double Bottom)>(), double.NegativeInfinity);
        foreach (var node in nodes.OrderBy(node => node.Usual.Y))
        {
            var box = node.Usual;
            var y = box.Y + done.Where(above => above.Usual.Bottom <= box.Y + Overlap && above.Usual.X < box.Right - 1 && box.X < above.Usual.Right - 1).Select(above => above.Bottom - above.Usual.Bottom).Append(by).Max();
            double bottom;
            if (node.Inside.Count > 0)
            {
                var at = laid.Count;
                bottom = Place(node.Inside, y - box.Y, laid);
                if (node.Element is { } panel)
                {
                    bottom = Math.Max(y + box.Height, bottom + box.Bottom - node.Inside.Max(inside => inside.Usual.Bottom));
                    laid.Insert(at, (panel with { Box = box with { Y = y, Height = bottom - y } }, box));
                }
            }
            else
            {
                var element = Grown(node.Element!, out var height);
                // Plates of one list stay alike, as high as the fullest one needs.
                if (element.Under.Length > 0) height = nodes.Where(other => other.Element is { Under.Length: > 0 } plate && plate.List == element.List).Max(other => PadPlateText.Grown(other.Element!, _type).Height);
                if (element.List == PadTypingPage.ReadyList) height = nodes.Where(other => other.Element?.List == element.List).Max(other => { Grown(other.Element!, out var high); return high; });
                // A text to read takes what room is left over it, so what stands below it moves only when it must.
                bottom = element.Kind == PadElementKind.Reading ? Math.Max(y + height, box.Bottom) : y + Math.Max(height, box.Height);
                laid.Add((element with { Box = box with { Y = y, Height = (element.Kind == PadElementKind.Reading ? y + height : bottom) - y } }, box));
            }
            done.Add((box, bottom));
            lowest = Math.Max(lowest, bottom);
        }
        return lowest;
    }

    // The element in the player's size, and the height its text takes.
    private PadElement Grown(PadElement element, out double height)
    {
        height = element.Box.Height;
        if (element.TextSize == 0 || element.Strip is not null || element.Kind is not (PadElementKind.Label or PadElementKind.Entry or PadElementKind.Reading or PadElementKind.Title or PadElementKind.Panel))
            return element with { TextSize = element.Strip is not null ? element.TextSize : element.TextSize * _type.Look.Text, Larger = _type.Look.Text };
        var (size, heavy, plated) = (element.TextSize * _type.Look.Text, element.Heavy || element.Kind == PadElementKind.Entry, element.Kind is PadElementKind.Entry or PadElementKind.Panel);
        if (element.Under.Length > 0) { var (plate, high) = PadPlateText.Grown(element, _type); height = high; return plate; }
        var larger = element with { Larger = _type.Look.Text };
        var (left, right) = PadPicture.Room(larger, plated, _type.Family, _type.Measure);
        var width = right - left;
        double Longest(string text) => text.Split((char[])[' ', '\n']).Max(word => _type.Measure(word, size, heavy));
        while (size > element.TextSize && Math.Max(Longest(element.Text), Longest(element.Detail)) > width) size = Math.Max(element.TextSize, size - 1);
        int Count(string text, double room) => text.Length == 0 ? 0 : PadPicture.Lines(text, room, size, heavy, int.MaxValue, _type.Measure).Count;
        var (lines, below) = (Count(element.Text, width), false);
        if (element.Detail.Length > 0)
        {
            var beside = width - _type.Measure(element.Detail, size, heavy) - PadPicture.DetailGap;
            var stacked = lines + Count(element.Detail, width);
            below = beside < 0 || element.Text.Length > 0 && (Longest(element.Text) > beside || Count(element.Text, beside) > stacked);
            lines = below ? stacked : Math.Max(1, Count(element.Text, Math.Max(1, beside)));
        }
        // A row that shows only how a long text begins shows as many lines as before.
        if (element.Kind == PadElementKind.Entry && lines > 1)
        {
            var (from, to) = PadPicture.Room(element, plated, _type.Family, _type.Measure);
            var rows = (int)((element.Box.Height - 2 * PadPicture.Margin - element.TextSize) / (element.TextSize * PadPicture.LinePitch) + 1.01);
            if (PadPicture.Lines(element.Text, to - from, element.TextSize, heavy, int.MaxValue, _type.Measure).Count > 2 * rows) lines = Math.Min(lines, rows);
        }
        height = PadPicture.HeightOf(lines, size) + (element.Kind == PadElementKind.Entry ? 20 : 2 * PadPicture.Margin + .5);
        return larger with { TextSize = size, DetailBelow = below };
    }
}
