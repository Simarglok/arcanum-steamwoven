using Arcanum.Input;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>The open map of a town, in pixels of its picture.</summary>
/// <param name="Opened">Tells one opening of the map from the next.</param>
/// <param name="Hero">Where the hero stood when the map opened.</param>
public sealed record PadTown(ObjectMark Opened, int Width, int Height, (int X, int Y) Hero, IReadOnlyList<(int X, int Y)> Followers, IReadOnlyList<AreaTownWaypoint> Points);

/// <summary>What the map of a town asks of the game and orders it. Every order goes the way of a click on the original's map; it answers with the refusal in words, null when there is none to tell.</summary>
public interface IPadTownMapPort : IPadMapNotesPort
{
    /// <summary>The town whose map is open; null while none is.</summary>
    PadTown? Town { get; }
    string? AddPoint(long x, long y);
    /// <summary>Takes back a point of the way.</summary>
    void RemovePoint(int index);
    /// <summary>Closes the map and walks the way.</summary>
    string? Walk();
    /// <summary>The other part of the page: the map of the land.</summary>
    void ShowLand();
}

/// <summary>
/// The map of the town the hero stands in: at the left his place, the notes and the points of the way, since the game has no names of places there; at the right the
/// original's map. <see cref="AreaTownWaypoints"/> and <see cref="AreaTownNotes"/> keep every rule.
/// </summary>
public sealed class PadTownMapPage : IPadPage, IPadCursorMap
{
    public const string Here = "here";
    /// <summary>The names of the parts of the page Map.</summary>
    internal static readonly string[] Parts = ["The land", "The town"];
    /// <summary>Units of the page for a pixel of the picture: the page shows a little more of the town than the original's window, and its small streets are easy to point at.</summary>
    public const double Scale = 2;

    private readonly IPadTownMapPort _port;
    private readonly PadPageFrame _frame;
    private readonly Func<IPadLayers> _layers;
    private readonly PadList _list;
    private readonly PadMapView _view;
    private readonly PadMapNotes _notes;
    private ObjectMark? _opened;
    // The place the map was last moved to by the focus.
    private (double X, double Y)? _seen;

    public PadTownMapPage(IPadTownMapPort port, PadPageFrame frame, Func<IPadLayers> layers, PadMeasure measure, Func<PadLook>? look = null)
    {
        (_port, _frame, _layers, _view) = (port, frame, layers, new(Scale, measure, look, dark: true));
        _list = new("town", PadLandMapPage.ListBox, string.Empty, Held);
        _notes = new("town", port, frame, layers, () => _port.Town is not null);
        Cursor = new("town cursor", "Walk there", this);
    }

    public PadLayer Layer { get; } = new(PadPages.TownMap, [PadLayer.Row(PadLandMapPage.Set, "Set a point", ControllerButtons.A), PadLayer.Row(PadLandMapPage.Free, "Cursor", ControllerButtons.X),
        PadLayer.Row(PadLandMapPage.Go, "Walk there", ControllerButtons.Y), PadMapNotes.Row, PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B), .. PadPageFrame.Rows, .. PadPageFrame.PartRows])
    {
        // Whether the world stands the game's own window tells, as for the land.
        CoversWorld = true, Unnamed = [PadPageFrame.Before, PadPageFrame.After, PadPageFrame.Close, PadPageFrame.PartBefore, PadPageFrame.PartAfter],
    };

    /// <summary>The cursor for a point or a note anywhere, a layer over the page.</summary>
    public PadMapCursor Cursor { get; }

    private string? Held() => _layers().Held(PadPages.TownMap);

    PadMapView IPadCursorMap.View => _view;
    bool IPadCursorMap.Rests => _port.Town is not null;
    bool IPadCursorMap.Travelling => false;
    bool IPadCursorMap.Plans => true;
    IReadOnlyList<(double X, double Y)> IPadCursorMap.Points => _port.Town is { } town ? Points(town) : [];
    PadMapNotes IPadCursorMap.Notes => _notes;
    void IPadCursorMap.AddPoint(long x, long y) => Add(x, y);
    void IPadCursorMap.RemovePoint(int index) => Remove(index);
    void IPadCursorMap.Go() => Walk();
    bool IPadCursorMap.Stop() => false;

    private static (double X, double Y)[] Points(PadTown town) => [.. town.Points.Select(point => ((double)point.Pixel.X, (double)point.Pixel.Y))];

    public IReadOnlyList<PadElement> Elements()
    {
        if (_port.Town is not { } town) return [];
        _view.Size(town.Width, town.Height);
        if (!ReferenceEquals(town.Opened, _opened))
        {
            (_opened, _seen) = (town.Opened, town.Hero);
            _view.Centre(town.Hero.X, town.Hero.Y);
            _layers().SetFocus(PadPages.TownMap, Here);
        }
        var points = Points(town);
        var rows = _list.Elements([new(Here, "Where you stand"), .. _notes.Rows(), .. points.Select((_, i) => new PadListRow(PadLandMapPage.PointId(i), $"Point {i + 1}") { Ink = PadPicture.Blue })]);
        var focus = Held();
        if (Cursor.At is { } at) _view.Show(at.X, at.Y);
        else if (TargetOf(town, focus) is { } target && target != _seen) { _seen = target; _view.Show(target.X, target.Y); }
        PadElement[] over = [.. _view.Points(points, Cursor.At is null ? PadLandMapPage.PointOf(focus) : -1), .. town.Followers.SelectMany((follower, i) => _view.Stands($"follower {i + 1}", follower.X, follower.Y, .7)), .. _view.Stands("hero", town.Hero.X, town.Hero.Y)];
        var (marks, names) = _view.Names(_notes.Names(Cursor.At is null ? _notes.Of(focus)?.Id : Cursor.Note?.Id), over, [(town.Hero.X, town.Hero.Y), .. points]);
        return [.. _frame.Elements(PadTab.Map, Parts, 1), .. rows, .. PadLandMapPage.WayPanel($"{points.Length} of {AreaTownWaypoints.TownCap} points", points.Length == 0 ? "No way chosen yet" : "You walk it yourself"), _view.Land("town"),
            .. _view.Way(town.Hero.X, town.Hero.Y, points), .. marks, .. names, .. over];
    }

    // The place of the element in focus; null for one of the frame.
    private (double X, double Y)? TargetOf(PadTown town, string? focus) => focus == Here ? town.Hero : _notes.Of(focus) is { } note ? (note.PixelX, note.PixelY)
        : PadLandMapPage.PointOf(focus) is >= 0 and var point && point < town.Points.Count ? Points(town)[point] : null;

    public bool Can(string action, string? focus) => _port.Town is { } town && action switch
    {
        // The game knows no way from a place to itself, so the hero's place is only a later point.
        PadLandMapPage.Set => TargetOf(town, focus) is not null && (focus != Here || town.Points.Count > 0),
        PadLandMapPage.Go => town.Points.Count > 0,
        PadMapNotes.Act => _notes.Writes && _notes.Of(focus) is not null,
        _ => true,
    };

    public string Word(PromptEntry row, string? focus) => row.Id switch
    {
        PadLandMapPage.Set when PadLandMapPage.PointOf(focus) >= 0 => "Take back", PadMapNotes.Act => PadMapNotes.Word(_notes.Of(focus)), _ => row.Text
    };

    public void Do(string action, string? focus)
    {
        if (_port.Town is not { } town || _frame.Do(action)) return;
        var target = TargetOf(town, focus);
        switch (action)
        {
            case PadPageFrame.PartBefore or PadPageFrame.PartAfter: _port.ShowLand(); break;
            case PadLandMapPage.Free: Cursor.Begin(target?.X ?? town.Hero.X, target?.Y ?? town.Hero.Y); _layers().Open(Cursor); break;
            case PadLandMapPage.Go: Walk(); break;
            case PadMapNotes.Act: if (_notes.Of(focus) is { } note) _notes.Do(note, note.PixelX, note.PixelY); break;
            default:
                if (PadLandMapPage.PointOf(focus) is >= 0 and var point) Remove(point);
                else if (target is { } at) Add((long)at.X, (long)at.Y);
                break;
        }
    }

    /// <summary>A finger on the town beside every mark sets a point there.</summary>
    public PadTouched Touch(double x, double y)
    {
        if (_port.Town is null || _view.At(x, y) is not { } at) return PadTouched.Nothing;
        Add((long)Math.Round(at.X), (long)Math.Round(at.Y));
        return PadTouched.Did;
    }

    /// <summary>The page opened, or the cursor over it is gone, whoever took it away.</summary>
    public void OnTop() { Cursor.End(); _seen = null; }

    public bool GoBack() { _frame.Leave(); return true; }

    // A click on a point that stands there chooses it, silently in the original.
    private void Add(long x, long y)
    {
        var before = _port.Town?.Points.Count;
        var why = _port.AddPoint(x, y);
        _frame.Tell(why ?? (_port.Town?.Points.Count == before ? "A point stands here already" : string.Empty));
    }

    private void Remove(int index) { _port.RemovePoint(index); _frame.Tell(string.Empty); }

    private void Walk() => _frame.Tell(_port.Walk() ?? string.Empty);
}
