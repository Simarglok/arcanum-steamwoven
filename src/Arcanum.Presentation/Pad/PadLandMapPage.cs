using Arcanum.Input;
using Arcanum.Simulation.Travel;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>What the map of the land asks of the game and orders it. Every order goes the way of a click on the original's map; it answers with the refusal in words, null when there is none to tell.</summary>
public interface IPadLandMapPort : IPadMapNotesPort
{
    /// <summary>The open map with its rules; null while it is closed.</summary>
    AreaWorldMap? Map { get; }
    /// <summary>A teleport spell opened the map: it asks for a place, and no journey starts.</summary>
    bool Teleports { get; }
    /// <summary>A click on a known place: a point of the way, or the choice of the spell.</summary>
    string? ChoosePlace(int area);
    string? AddPoint(WorldMapPixel pixel);
    /// <summary>Takes back a point of the way.</summary>
    string? RemovePoint(int index);
    string? Travel();
    /// <summary>The other part of the page: the map of the town the hero stands in; false where there is none.</summary>
    bool ShowTown();
}

/// <summary>
/// The map of the land: at the left the known places and after them the notes and the points of the way, under them the way with its hours, at the right the original's map, which moves with the focus.
/// X frees a cursor for a point or a note anywhere (<see cref="Cursor"/>, a layer of its own). <see cref="AreaWorldMap"/> keeps every rule.
/// The other part is <see cref="PadTownMapPage"/>; where the hero stands in no town with a map, this page says so in its place.
/// </summary>
public sealed class PadLandMapPage : IPadPage, IPadCursorMap
{
    public const string Set = "set", Free = "free", Go = "travel", TakeBack = "take back";
    /// <summary>The picture of the map; one unit is one pixel of the original's picture.</summary>
    public static readonly PadBox Picture = PadMapView.Box;

    internal static readonly PadBox ListBox = new(96, PadPageFrame.Top, 540, 604);
    private static readonly PadBox WayBox = new(96, 836, 540, PadPageFrame.Bottom - 836);

    private readonly IPadLandMapPort _port;
    private readonly PadPageFrame _frame;
    private readonly Func<IPadLayers> _layers;
    private readonly PadList _list, _none;
    private readonly PadMapView _view;
    private readonly PadMapNotes _notes;
    private readonly PadParts _parts;
    // A mark, not the map: a closed one would hold its whole session.
    private ObjectMark? _map;
    // The place the map was last moved to by the focus.
    private WorldMapPixel? _seen;
    // The part of the town is chosen, and there is no town.
    private bool _townless;

    public PadLandMapPage(IPadLandMapPort port, PadPageFrame frame, Func<IPadLayers> layers, PadMeasure measure, Func<PadLook>? look = null)
    {
        (_port, _frame, _layers, _view) = (port, frame, layers, new(1, measure, look));
        _list = new("land", ListBox, "No place is known yet", Held);
        _none = new("no town", ListBox, "There is no map of a town here", Held);
        _notes = new("land", port, frame, layers, () => !port.Teleports);
        _parts = new(Held, Focus);
        Cursor = new("land cursor", "Travel", this);
    }

    public PadLayer Layer { get; } = PadPageFrame.Layer(PadTab.Map, parts: true,
        PadLayer.Row(Set, "Set a point", ControllerButtons.A), PadLayer.Row(Free, "Free point", ControllerButtons.X), PadLayer.Row(Go, "Travel", ControllerButtons.Y), PadMapNotes.Row, PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B));

    /// <summary>The cursor for a point or a note anywhere, a layer over the page.</summary>
    public PadMapCursor Cursor { get; }

    private string? Held() => _layers().Held(Layer.Id);
    private void Focus(string id) => _layers().SetFocus(Layer.Id, id);

    PadMapView IPadCursorMap.View => _view;
    bool IPadCursorMap.Rests => _port.Map is { Travelling: false };
    bool IPadCursorMap.Travelling => _port.Map is { Travelling: true };
    bool IPadCursorMap.Plans => _port.Map is { Walkable: true };
    IReadOnlyList<(double X, double Y)> IPadCursorMap.Points => _port.Map is { } map ? Points(map) : [];
    PadMapNotes IPadCursorMap.Notes => _notes;
    void IPadCursorMap.AddPoint(long x, long y) { if (_port.Map is { } map) Add(map, () => _port.AddPoint(new(x, y))); }
    void IPadCursorMap.RemovePoint(int index) { if (_port.Map is { } map) Remove(map, index); }
    void IPadCursorMap.Go() => Travel();
    bool IPadCursorMap.Stop() => GoBack();

    private static string PlaceId(int area) => $"place {area}";
    internal static string PointId(int index) => $"point {index + 1}";
    private static int Number(string? id, string kind) => id is not null && id.StartsWith(kind, StringComparison.Ordinal) && int.TryParse(id.AsSpan(kind.Length), out var number) ? number : 0;
    private static int PlaceOf(string? id) => Number(id, "place ");
    /// <summary>The point a row stands for; -1 for another row.</summary>
    internal static int PointOf(string? id) => Number(id, "point ") - 1;

    private static (double X, double Y)[] Points(AreaWorldMap map) => [.. map.Waypoints.Select(point => ((double)point.Pixel.X, (double)point.Pixel.Y))];

    private static string NameOf(AreaWorldMap map, int area) => map.Data.Areas.Areas[area].Name;
    private static WorldMapPixel PixelOf(AreaWorldMap map, int area) => WorldTravelGeometry.Pixel(map.Data.TravelAreas[area].Location, map.Data.Width);

    // The places the hero knows, by name. One without a location on the map has nothing to be shown or gone to.
    private static int[] Places(AreaWorldMap map) =>
        [.. map.Session.QueryKnownAreas().Where(area => area > 0 && area < map.Data.TravelAreas.Count && map.Data.TravelAreas[area].Location != default).OrderBy(area => NameOf(map, area), StringComparer.InvariantCultureIgnoreCase).ThenBy(area => area)];

    public IReadOnlyList<PadElement> Elements()
    {
        if (_port.Map is not { } map) return [];
        _view.Size(map.Data.Width, map.Data.Width);
        var places = Places(map);
        var points = map.Waypoints;
        var fresh = !ReferenceEquals(ObjectMark.Of(map), _map);
        if (fresh) Opened(map, places);
        // The map of a teleport spell has only its choice, and on the way there is only to stop.
        string[] parts = _port.Teleports ? [] : PadTownMapPage.Parts;
        if (_townless && !map.Travelling) return [.. _frame.Elements(PadTab.Map, parts, 1), .. _none.Elements([])];
        // A known place takes the point that is set near it (its end, not its mark on the picture), so its name tells more than a number.
        var names = points.Select(point => places.FirstOrDefault(area => map.Data.TravelAreas[area].Location == point.End)).ToArray();
        var rows = _list.Elements(
        [
            .. places.Select(area => new PadListRow(PlaceId(area), NameOf(map, area)) { Detail = names.Contains(area) ? "on the way" : string.Empty }),
            .. _port.Teleports ? [] : _notes.Rows(),
            .. points.Select((_, i) => new PadListRow(PointId(i), $"Point {i + 1}" + (names[i] > 0 ? ": " + NameOf(map, names[i]) : string.Empty)) { Ink = PadPicture.Blue }),
        ]);
        if (!fresh) Follow(map, Held());
        return [.. _frame.Elements(PadTab.Map, parts, 0), .. rows, .. Way(map), _view.Land("land"), .. Marks(map, places, Held())];
    }

    // The map opens on the hero, and the list on the place nearest to him.
    private void Opened(AreaWorldMap map, int[] places)
    {
        (_map, _seen, _townless) = (ObjectMark.Of(map), null, false);
        var at = map.HasPosition ? map.Position : new(map.Data.Width / 2, map.Data.Width / 2);
        _view.Centre(at.X, at.Y);
        if (places.Length == 0) return;
        var nearest = map.HasPosition ? places.MinBy(area => Distance(PixelOf(map, area), map.Position)) : places[0];
        _seen = PixelOf(map, nearest);
        Focus(PlaceId(nearest));
    }

    private static double Distance(WorldMapPixel a, WorldMapPixel b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));

    private void Follow(AreaWorldMap map, string? focus)
    {
        if (map.Travelling) { _view.Centre(map.Position.X, map.Position.Y); return; }
        if (Cursor.At is { } at) { _view.Show(at.X, at.Y); return; }
        // By its place, not its name: a point that goes gives its number to the next one.
        if (TargetOf(map, focus) is not { } target || target == _seen) return;
        _seen = target;
        _view.Show(target.X, target.Y);
    }

    private WorldMapPixel? TargetOf(AreaWorldMap map, string? id) => PlaceOf(id) is > 0 and var area ? PixelOf(map, area)
        : PointOf(id) is >= 0 and var point && point < map.Waypoints.Count ? map.Waypoints[point].Pixel
        : !_port.Teleports && _notes.Of(id) is { } note ? new(note.PixelX, note.PixelY) : null;

    private IReadOnlyList<PadElement> Way(AreaWorldMap map)
    {
        var (first, second) = map.Travelling ? ("On the way", Hours(map) + " to go")
            : _port.Teleports ? ("The spell takes you there", "Choose a place")
            : !map.Walkable ? ("No journey starts from here", "You can only look at the map")
            : ($"{map.Waypoints.Count} of {WorldRoute.MaxWaypoints} points", map.Waypoints.Count == 0 ? "No way chosen yet" : Hours(map));
        return WayPanel(first, second);
    }

    /// <summary>The panel under the list: how much of the way is planned, and what it takes.</summary>
    internal static IReadOnlyList<PadElement> WayPanel(string first, string second)
    {
        var width = WayBox.Width - 2 * PadPicture.Padding;
        return
        [
            new("way", PadElementKind.Panel, WayBox),
            new("way points", PadElementKind.Label, new(WayBox.X + PadPicture.Padding, WayBox.Y + 14, width, 36), first, 26),
            new("way hours", PadElementKind.Label, new(WayBox.X + PadPicture.Padding, WayBox.Y + 58, width, 36), second, 24) { Ink = PadPicture.Dim },
        ];
    }

    private static string Hours(AreaWorldMap map) => map.Estimate().Hours is var hours && hours == 1 ? "about 1 hour" : $"about {Math.Max(0, hours)} hours";

    // The way from point to point, the places, the notes, the points with their numbers and the hero.
    private IReadOnlyList<PadElement> Marks(AreaWorldMap map, int[] places, string? focus)
    {
        var points = Points(map);
        var listed = Cursor.At is null;
        PadElement[] over = [.. _view.Points(points, listed ? PointOf(focus) : -1), .. map.HasPosition ? _view.Stands("hero", map.Position.X, map.Position.Y) : []];
        var (marks, names) = _view.Names([.. from area in places let pixel = PixelOf(map, area) select new PadMapName($"{area}", pixel.X, pixel.Y, NameOf(map, area), string.Empty, listed && area == PlaceOf(focus)) { Row = PlaceId(area) },
            .. _port.Teleports ? [] : _notes.Names(listed ? _notes.Of(focus)?.Id : Cursor.Note?.Id)], over, map.HasPosition ? [(map.Position.X, map.Position.Y), .. points] : points);
        return [.. map.HasPosition ? _view.Way(map.Position.X, map.Position.Y, points) : [], .. marks, .. names, .. over];
    }

    public bool Can(string action, string? focus) => _port.Map is { } map && action switch
    {
        PadLayer.Back => true,
        // On the way there is only to stop.
        _ when map.Travelling => false,
        PadPageFrame.PartBefore or PadPageFrame.PartAfter => !_port.Teleports,
        _ when PadPageFrame.Leads(action) => true,
        _ when _townless => false,
        Set => PlaceOf(focus) > 0 ? _port.Teleports || map.Walkable : (map.Walkable || PointOf(focus) >= 0) && TargetOf(map, focus) is not null,
        Free => !_port.Teleports,
        Go => map.Walkable && !_port.Teleports && map.Waypoints.Count > 0,
        PadMapNotes.Act => _notes.Writes && _notes.Of(focus) is not null,
        _ => true,
    };

    public string Word(PromptEntry row, string? focus) => row.Id switch
    {
        PadLayer.Back when _port.Map is { Travelling: true } => "Stop here",
        Set when _port.Teleports => "Teleport here",
        Set when PointOf(focus) >= 0 => "Take back",
        // Where no journey starts the cursor is there for the notes and for looking about.
        Free when _port.Map is { Walkable: false } => "Cursor",
        PadMapNotes.Act => PadMapNotes.Word(_notes.Of(focus)),
        _ => row.Text,
    };

    public void Do(string action, string? focus)
    {
        if (_port.Map is not { } map || _frame.Do(action)) return;
        if (action is PadPageFrame.PartBefore or PadPageFrame.PartAfter) Turn();
        else if (action == Free) { var at = TargetOf(map, focus) ?? map.Position; Cursor.Begin(at.X, at.Y); _layers().Open(Cursor); }
        else if (action == Go) Travel();
        else if (action == PadMapNotes.Act) { if (_notes.Of(focus) is { } note) _notes.Do(note, note.PixelX, note.PixelY); }
        else if (PointOf(focus) is >= 0 and var point) Remove(map, point);
        else if (PlaceOf(focus) is > 0 and var area) Add(map, () => _port.ChoosePlace(area));
        else if (TargetOf(map, focus) is { } target) Add(map, () => _port.AddPoint(target));
    }

    /// <summary>A finger on the land beside every mark sets a point there.</summary>
    public PadTouched Touch(double x, double y)
    {
        if (_townless || _port.Map is not { Travelling: false, Walkable: true } map || _port.Teleports || _view.At(x, y) is not { } at) return PadTouched.Nothing;
        Add(map, () => _port.AddPoint(new((long)Math.Round(at.X), (long)Math.Round(at.Y))));
        return PadTouched.Did;
    }

    private void Turn()
    {
        if (!_townless && _port.ShowTown()) return;
        _townless = _parts.Turn(_townless ? 1 : 0, 1, 2) == 1;
    }

    /// <summary>The page opened, or the cursor over it is gone, whoever took it away.</summary>
    public void OnTop() { Cursor.End(); _seen = null; }

    public bool GoBack() { _frame.Leave(); return true; }

    // The original says nothing at the thirty-first point.
    private void Add(AreaWorldMap map, Func<string?> add)
    {
        var full = !_port.Teleports && map.Waypoints.Count >= WorldRoute.MaxWaypoints;
        _frame.Tell(add() ?? (full ? $"No more than {WorldRoute.MaxWaypoints} points" : string.Empty));
    }

    private void Remove(AreaWorldMap map, int index)
    {
        var count = map.Waypoints.Count;
        var why = _port.RemovePoint(index);
        _frame.Tell(map.Waypoints.Count == count ? "The next point cannot be reached without this one" : why ?? string.Empty);
    }

    private void Travel()
    {
        _frame.Tell(_port.Travel() ?? string.Empty);
        if (_port.Map is { Travelling: true }) _layers().Close(Cursor.Layer.Id);
    }
}
