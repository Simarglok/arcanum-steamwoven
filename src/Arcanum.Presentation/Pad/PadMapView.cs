using Arcanum.Input;
using GamepadLab.Core;

namespace Arcanum.Presentation.Pad;

/// <summary>A name that stands beside its mark on the map.</summary>
/// <param name="Sign">What stands in the mark; empty for a plain one.</param>
/// <param name="Chosen">It has the focus: its mark is light, and its whole text stands there.</param>
internal sealed record PadMapName(string Id, double X, double Y, string Text, string Sign, bool Chosen)
{
    /// <summary>The row of the list that stands for it: a finger on the mark or its name is one on the row.</summary>
    public string Row { get; init; } = Id;
}

/// <summary>
/// The part of a picture of the original's that the page Map shows at its right side: which part, where a pixel of it lies on the page, and the marks over it.
/// </summary>
/// <param name="look">The look now; null: the usual one.</param>
/// <param name="scale">Units of the page for one pixel of the original's picture.</param>
/// <param name="dark">The picture is a dark one, as that of a town: the names on it are light.</param>
internal sealed class PadMapView(double scale, PadMeasure measure, Func<PadLook>? look = null, bool dark = false)
{
    /// <summary>Where the map stands on the page.</summary>
    public static readonly PadBox Box = new(700, PadPageFrame.Top, 1124, PadPageFrame.Bottom - PadPageFrame.Top);
    /// <summary>How wide the mark of a point with its number is.</summary>
    public const double Point = 38;
    private const double Margin = 140, NameSize = 22, NameHeight = 34, Spot = 18, SignSpot = 28, MostNameWidth = 420, Nearer = 22, WayStep = 24;

    private double _left, _top, _width, _height;

    /// <summary>The part in sight, in pixels of the picture.</summary>
    public PadBox Source => new(_left, _top, Box.Width / scale, Box.Height / scale);

    /// <summary>The size of the picture.</summary>
    public void Size(double width, double height) => (_width, _height) = (width, height);

    public void Centre(double x, double y) => Look(x - Source.Width / 2, y - Source.Height / 2);

    /// <summary>Moves only as far as it must to show the place, so the eye keeps its own.</summary>
    public void Show(double x, double y) =>
        Look(Math.Clamp(_left, x - Source.Width + Margin / scale, x - Margin / scale), Math.Clamp(_top, y - Source.Height + Margin / scale, y - Margin / scale));

    private void Look(double left, double top) => (_left, _top) = (Within(left, _width - Source.Width), Within(top, _height - Source.Height));

    // A picture smaller than the box stands in its middle.
    private static double Within(double at, double most) => most < 0 ? most / 2 : Math.Clamp(at, 0, most);

    /// <summary>A place inside the picture, whose pixels begin at 1 across as the original's click has it.</summary>
    public (double X, double Y) Inside(double x, double y) => (Math.Clamp(x, 1, _width - 1), Math.Clamp(y, 0, _height - 1));

    /// <summary>Units of the page as pixels of the picture.</summary>
    public double Pixels(double units) => units / scale;

    private (double X, double Y) On(double x, double y) => (Box.X + (x - _left) * scale, Box.Y + (y - _top) * scale);

    /// <summary>The pixel of the picture under a place of the page; null beside the map.</summary>
    public (double X, double Y)? At(double x, double y) =>
        x < Box.X || x >= Box.Right || y < Box.Y || y >= Box.Bottom ? null : Inside(_left + (x - Box.X) / scale, _top + (y - Box.Y) / scale);

    private static bool Fits(double x, double y, double by) => x - by >= Box.X && x + by <= Box.Right && y - by >= Box.Y && y + by <= Box.Bottom;
    private static PadBox Round(double x, double y, double size) => new(x - size / 2, y - size / 2, size, size);
    private static bool Cross(PadBox a, PadBox b) => a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom;

    public PadElement Land(string id) => new(id, PadElementKind.Land, Box) { Source = Source };

    /// <summary>The cursor over the map.</summary>
    public PadElement Cursor(double x, double y, double size)
    {
        var (at, level) = On(x, y);
        return new("cursor", PadElementKind.Cursor, Round(at, level, size)) { TakesFocus = true };
    }

    /// <summary>The way from point to point as the original draws it.</summary>
    public IEnumerable<PadElement> Way(double x, double y, IReadOnlyList<(double X, double Y)> points)
    {
        var from = On(x, y);
        for (var i = 0; i < points.Count; i++)
        {
            var to = On(points[i].X, points[i].Y);
            if (PadPicture.Clip(from, to, Box) is { } line) yield return new($"way {i + 1}", PadElementKind.Line, line);
            from = to;
        }
    }

    /// <summary>The points with their numbers.</summary>
    /// <param name="chosen">The one in focus; -1 for none.</param>
    public IEnumerable<PadElement> Points(IReadOnlyList<(double X, double Y)> points, int chosen)
    {
        for (var i = 0; i < points.Count; i++)
            if (On(points[i].X, points[i].Y) is var (x, y) && Fits(x, y, Point / 2)) yield return new($"number {i + 1}", PadElementKind.Spot, Round(x, y, Point), $"{i + 1}", NameSize) { Role = PadMapLook.Point, Marked = i == chosen, Tap = new(PadLandMapPage.PointId(i)) };
    }

    /// <summary>The hero, or somebody of his: a wedge that points down at the place.</summary>
    public IEnumerable<PadElement> Stands(string id, double x, double y, double size = 1)
    {
        if (On(x, y) is var (at, level) && Fits(at, level, 0)) yield return new(id, PadElementKind.Spot, new(at - 15 * size, level - 32 * size, 30 * size, 32 * size)) { Tail = at, Role = size < 1 ? PadMapLook.Follower : null };
    }

    /// <summary>The marks with their names, those that come first having the first choice of room. A name that finds none is left out, also where it would stand nearer to another mark than to its own; its place has it
    /// when the focus comes there.</summary>
    /// <param name="over">The marks that will lie over the names: a name goes out of their way, and only the chosen one, where it cannot, lies under them.</param>
    /// <param name="way">The places the way goes through, from the hero on; a name stands beside it where that is free.</param>
    public (IReadOnlyList<PadElement> Marks, IReadOnlyList<PadElement> Names) Names(IEnumerable<PadMapName> names, IReadOnlyList<PadElement> over, IReadOnlyList<(double X, double Y)>? way = null)
    {
        var (marks, plates, taken) = (new List<PadElement>(), new List<PadElement>(), new List<PadBox>());
        PadMapName[] all = [.. names.OrderByDescending(name => name.Chosen)];
        foreach (var name in all)
        {
            var ((x, y), size) = (On(name.X, name.Y), name.Sign.Length > 0 ? SignSpot : Spot);
            if (Fits(x, y, size / 2)) marks.Add(new($"spot {name.Id}", PadElementKind.Spot, Round(x, y, size), name.Sign, name.Sign.Length > 0 ? NameSize : 0) { Role = name.Sign.Length > 0 ? PadMapLook.Note : null, Marked = name.Chosen, Tap = new(name.Row) });
        }
        PadElement[] signs = [.. marks, .. over.Where(mark => mark.Role == PadMapLook.Point)];
        PadBox[] passes = [.. Passes(way ?? [])];
        var larger = look?.Invoke().Text ?? 1;
        foreach (var name in all)
        {
            if (marks.Find(mark => mark.Id == $"spot {name.Id}") is not { } own) continue;
            var (x, y, size) = (own.Box.CentreX, own.Box.CentreY, own.Box.Width);
            // On a light map every name is heavy, dark letters being thinner for the eye.
            var heavy = name.Chosen || !dark;
            // Above and below it is far enough for a point at the same height beside the mark.
            var (by, off) = (Math.Max(Spot, size / 2 + 6), Point / 2 + 2);
            var others = signs.Where(mark => mark.Id != own.Id && Apart(own.Box, mark.Box.CentreX, mark.Box.CentreY) > 4).ToArray();
            var (free, bare) = Room(Math.Min(MostNameWidth * larger, Math.Ceiling(measure(name.Text, NameSize, heavy)) + 2 * PadMapLook.NameSide + 1));
            // Large letters that find no free place stand in more and shorter lines.
            if (name.Chosen && bare.Length == 0 && larger > 1 && Room(MostNameWidth) is { Bare.Length: > 0 } narrow) (free, bare) = narrow;
            (PadBox[] Free, PadBox[] Bare) Room(double width)
            {
                // Only the chosen one takes the room for more than a line.
                var height = name.Chosen ? NameHeight - NameSize + Math.Ceiling(PadPicture.TextHeight(name.Text, width - 2 * PadMapLook.NameSide, NameSize, true, measure) * larger) : NameHeight + NameSize * (larger - 1);
                // Beside the mark, else over or under it: in its middle, or toward one side as far as the map goes.
                double[] along = [x - width / 2, Math.Clamp(x - by, Box.X, Box.Right - width), Math.Clamp(x + by - width, Box.X, Box.Right - width)];
                PadBox[] sides = [new(x + by, y - height / 2, width, height), new(x - by - width, y - height / 2, width, height), .. from left in along from top in new[] { y + off, y - off - height } select new PadBox(left, top, width, height)];
                PadBox[] free = [.. sides.Where(box => box.X >= Box.X && box.Right <= Box.Right && box.Y >= Box.Y && box.Bottom <= Box.Bottom && !taken.Any(other => Cross(other, box)))];
                return (free, [.. free.Where(box => !over.Any(mark => Cross(mark.Box, box)))]);
            }
            PadBox[] clear = [.. bare.Where(box => others.All(mark => !Cross(mark.Box, box) && Apart(box, mark.Box.CentreX, mark.Box.CentreY) >= Apart(box, x, y) + Nearer))];
            if (clear.Length == 0 && (!name.Chosen || free.Length == 0)) continue;
            // The chosen one without a clear place stands as far from the other marks as it can, lest it be read as the name of one of them.
            var place = clear.Length == 0 ? bare.OrderByDescending(box => others.Select(mark => Apart(box, mark.Box.CentreX, mark.Box.CentreY)).DefaultIfEmpty(0).Min()).Append(free[0]).First() : clear.Where(box => !passes.Any(pass => Cross(pass, box))).Append(clear[0]).First();
            taken.Add(place);
            plates.Add(new($"name {name.Id}", PadElementKind.Label, place, name.Text, NameSize) { Role = dark ? PadMapLook.NameOnDark : PadMapLook.Name, Strong = heavy, OnPlate = true, Centred = true, Marked = name.Chosen, Tap = new(name.Row) });
        }
        return (marks, plates);
    }

    private static double Apart(PadBox box, double x, double y)
    {
        var (a, b) = (Math.Max(0, Math.Max(box.X - x, x - box.Right)), Math.Max(0, Math.Max(box.Y - y, y - box.Bottom)));
        return Math.Sqrt(a * a + b * b);
    }

    // Small places along the way, so that a name can be told to cross it.
    private IEnumerable<PadBox> Passes(IReadOnlyList<(double X, double Y)> way)
    {
        for (var i = 1; i < way.Count; i++)
        {
            if (PadPicture.Clip(On(way[i - 1].X, way[i - 1].Y), On(way[i].X, way[i].Y), Box) is not { } line) continue;
            var steps = (int)Math.Ceiling(Math.Max(Math.Abs(line.Width), Math.Abs(line.Height)) / WayStep);
            for (var step = 0; step <= steps; step++) yield return Round(line.X + line.Width * step / Math.Max(1, steps), line.Y + line.Height * step / Math.Max(1, steps), 8);
        }
    }
}

/// <summary>What the cursor asks of the map it goes over, and orders it.</summary>
internal interface IPadCursorMap
{
    PadMapView View { get; }
    /// <summary>The map is open and nobody is on his way over it.</summary>
    bool Rests { get; }
    /// <summary>The hero is on his way over it, and B stops him.</summary>
    bool Travelling { get; }
    /// <summary>A way can be planned here.</summary>
    bool Plans { get; }
    IReadOnlyList<(double X, double Y)> Points { get; }
    PadMapNotes Notes { get; }
    void AddPoint(long x, long y);
    void RemovePoint(int index);
    void Go();
    /// <summary>B while the hero is on his way.</summary>
    bool Stop();
}

/// <summary>The cursor over a map, a layer of its own. The left stick moves it freely, the D-pad by small steps; at the edge the map goes with it.</summary>
public sealed class PadMapCursor : IPadPage
{
    private const double Speed = 520, Still = .2, Step = 10, Size = 52;
    private readonly IPadCursorMap _map;
    private (double X, double Y) _at;
    private bool _free;

    /// <param name="go">What Y does with the way.</param>
    internal PadMapCursor(string id, string go, IPadCursorMap map)
    {
        _map = map;
        Layer = new(id, PadLayer.Row(PadLandMapPage.Set, "Set a point", ControllerButtons.A), PadLayer.Row(PadLandMapPage.TakeBack, "Take back", ControllerButtons.X), PadLayer.Row(PadLandMapPage.Go, go, ControllerButtons.Y),
            PadMapNotes.Row, PadLayer.Row(PadLayer.Back, "To the list", ControllerButtons.B)) { StickMovesFocus = false };
    }

    public PadLayer Layer { get; }

    /// <summary>Where it stands on the map, in pixels of the original's picture; null while it is not free.</summary>
    public (double X, double Y)? At => _free ? _at : null;

    private (long X, long Y) Pixel => ((long)Math.Round(_at.X), (long)Math.Round(_at.Y));

    internal void Begin(double x, double y) => (_at, _free) = ((x, y), true);

    internal void End() => _free = false;

    /// <summary>The note under it, by the game's own measure.</summary>
    internal AreaTownNote? Note => _free ? _map.Notes.At(Pixel.X, Pixel.Y) : null;

    public IReadOnlyList<PadElement> Elements()
    {
        // A journey the mouse or a key began under it: there is nothing to point at.
        if (At is not { } at || !_map.Rests) return [];
        return [_map.View.Cursor(at.X, at.Y, Size)];
    }

    public bool Can(string action, string? focus) => action switch
    {
        PadLayer.Back => _map.Rests || _map.Travelling,
        PadMapNotes.Act => _map.Rests && _map.Notes.Writes,
        PadLandMapPage.Set => _map.Rests && _map.Plans,
        // A point goes also where no way can be planned, as with the right button.
        PadLandMapPage.TakeBack => _map.Rests && _map.Points.Count > 0,
        _ => _map.Rests && _map.Plans && _map.Points.Count > 0,
    };

    /// <summary>To the list; on a journey B stops the hero here too.</summary>
    public bool GoBack() => _map.Travelling && _map.Stop();

    // A point under the cursor, else the last one.
    private int Chosen()
    {
        var reach = _map.View.Pixels(PadMapView.Point / 2);
        for (var i = _map.Points.Count - 1; i >= 0; i--) if (Math.Abs(_map.Points[i].X - _at.X) <= reach && Math.Abs(_map.Points[i].Y - _at.Y) <= reach) return i;
        return _map.Points.Count - 1;
    }

    public string Word(PromptEntry row, string? focus) => row.Id switch
    {
        PadLayer.Back when _map.Travelling => "Stop here",
        PadLandMapPage.TakeBack when _map.Points.Count > 0 => $"Take back point {Chosen() + 1}",
        PadMapNotes.Act => PadMapNotes.Word(Note),
        _ => row.Text,
    };

    public void Do(string action, string? focus)
    {
        if (!_map.Rests) return;
        if (action == PadLandMapPage.Set) _map.AddPoint(Pixel.X, Pixel.Y);
        else if (action == PadLandMapPage.TakeBack) _map.RemovePoint(Chosen());
        else if (action == PadMapNotes.Act) _map.Notes.Do(Note, Pixel.X, Pixel.Y);
        else _map.Go();
    }

    public bool Move(PadDirection direction, bool again)
    {
        Shift(direction switch { PadDirection.Left => -Step, PadDirection.Right => Step, _ => 0 }, direction switch { PadDirection.Up => -Step, PadDirection.Down => Step, _ => 0 });
        return true;
    }

    /// <summary>The cursor goes to the place; a second finger, then on the cursor itself, is A there.</summary>
    public PadTouched Touch(double x, double y)
    {
        if (!_map.Rests || _map.View.At(x, y) is not { } at) return PadTouched.Nothing;
        _at = at;
        return PadTouched.Chose;
    }

    public void Stick(Vec2 stick, double seconds)
    {
        var tilt = Math.Min(1, Math.Sqrt(stick.X * stick.X + stick.Y * stick.Y));
        if (tilt <= Still) return;
        var way = Speed * seconds * (tilt - Still) / (1 - Still) / tilt;
        Shift(stick.X * way, stick.Y * way);
    }

    private void Shift(double x, double y) { if (_map.Rests) _at = _map.View.Inside(_at.X + _map.View.Pixels(x), _at.Y + _map.View.Pixels(y)); }
}
