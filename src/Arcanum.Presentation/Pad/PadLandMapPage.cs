using Arcanum.Input;
using Arcanum.Simulation.Travel;
using Arcanum.World;
using GamepadLab.Core;

namespace Arcanum.Presentation.Pad;

/// <summary>What the map of the land asks of the game and orders it. Every order goes the way of a click on the original's map; it answers with the refusal in words, null when there is none to tell.</summary>
public interface IPadLandMapPort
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
    double Measure(string text, double size, bool heavy);
}

/// <summary>
/// The map of the land: at the left the known places and after them the points of the way, under them the way with its hours, at the right the original's map, which moves with the focus.
/// X frees a cursor for a point anywhere (<see cref="Cursor"/>, a layer of its own). <see cref="AreaWorldMap"/> keeps every rule.
/// </summary>
public sealed class PadLandMapPage : IPadPage
{
    public const string Set = "set", Free = "free", Go = "travel", TakeBack = "take back";
    /// <summary>The picture of the map; one unit is one pixel of the original's picture.</summary>
    public static readonly PadBox Picture = new(700, PadPageFrame.Top, 1124, PadPageFrame.Bottom - PadPageFrame.Top);

    private const double Margin = 140, NameSize = 22, NameHeight = 34, Spot = 18, Point = 38;
    private static readonly PadBox ListBox = new(96, PadPageFrame.Top, 540, 604), WayBox = new(96, 836, 540, PadPageFrame.Bottom - 836);

    private readonly IPadLandMapPort _port;
    private readonly PadPageFrame _frame;
    private readonly Func<string?> _held;
    private readonly Action<string> _focus;
    private readonly Action<IPadPage, bool> _lay;
    private readonly PadList _list;
    // A mark, not the map: a closed one would hold its whole session.
    private ObjectMark? _map;
    // The place the map was last moved to by the focus.
    private WorldMapPixel? _seen;
    private double _left, _top;

    /// <param name="held">The element that has the focus of the page now.</param>
    /// <param name="focus">Puts the focus of the page on an element.</param>
    /// <param name="lay">Lays the cursor over the page, or takes it away.</param>
    public PadLandMapPage(IPadLandMapPort port, PadPageFrame frame, Func<string?> held, Action<string> focus, Action<IPadPage, bool> lay)
    {
        (_port, _frame, _held, _focus, _lay) = (port, frame, held, focus, lay);
        _list = new("land", ListBox, "No place is known yet", held);
        Cursor = new(this);
    }

    public PadLayer Layer { get; } = PadPageFrame.Layer(PadTab.Map, parts: false,
        PadLayer.Row(Set, "Set a point", ControllerButtons.A), PadLayer.Row(Free, "Free point", ControllerButtons.X), PadLayer.Row(Go, "Travel", ControllerButtons.Y), PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B));

    /// <summary>The cursor for a point anywhere, a layer over the page.</summary>
    public LandCursor Cursor { get; }

    private static string PlaceId(int area) => $"place {area}";
    private static string PointId(int index) => $"point {index + 1}";
    private static int Number(string? id, string kind) => id is not null && id.StartsWith(kind, StringComparison.Ordinal) && int.TryParse(id.AsSpan(kind.Length), out var number) ? number : 0;
    private static int PlaceOf(string? id) => Number(id, "place ");
    private static int PointOf(string? id) => Number(id, "point ") - 1;

    private static string NameOf(AreaWorldMap map, int area) => map.Data.Areas.Areas[area].Name;
    private static WorldMapPixel PixelOf(AreaWorldMap map, int area) => WorldTravelGeometry.Pixel(map.Data.TravelAreas[area].Location, map.Data.Width);

    // The places the hero knows, by name. One without a location on the map has nothing to be shown or gone to.
    private static int[] Places(AreaWorldMap map) =>
        [.. map.Session.QueryKnownAreas().Where(area => area > 0 && area < map.Data.TravelAreas.Count && map.Data.TravelAreas[area].Location != default).OrderBy(area => NameOf(map, area), StringComparer.InvariantCultureIgnoreCase).ThenBy(area => area)];

    public IReadOnlyList<PadElement> Elements()
    {
        if (_port.Map is not { } map) return [];
        var places = Places(map);
        var points = map.Waypoints;
        var fresh = !ReferenceEquals(ObjectMark.Of(map), _map);
        if (fresh) Opened(map, places);
        // A known place takes the point that is set near it (its end, not its mark on the picture), so its name tells more than a number.
        var names = points.Select(point => places.FirstOrDefault(area => map.Data.TravelAreas[area].Location == point.End)).ToArray();
        var rows = _list.Elements(
        [
            .. places.Select(area => new PadListRow(PlaceId(area), NameOf(map, area)) { Detail = names.Contains(area) ? "on the way" : string.Empty }),
            .. points.Select((_, i) => new PadListRow(PointId(i), $"Point {i + 1}" + (names[i] > 0 ? ": " + NameOf(map, names[i]) : string.Empty)) { Ink = PadPicture.Blue }),
        ]);
        if (!fresh) Follow(map, _held());
        return [.. _frame.Elements(PadTab.Map, [], 0), .. rows, .. Way(map), new("land", PadElementKind.Land, Picture) { Source = new(_left, _top, Picture.Width, Picture.Height) }, .. Marks(map, places, _held())];
    }

    // The map opens on the hero, and the list on the place nearest to him.
    private void Opened(AreaWorldMap map, int[] places)
    {
        (_map, _seen) = (ObjectMark.Of(map), null);
        Centre(map, map.HasPosition ? map.Position : new(map.Data.Width / 2, map.Data.Width / 2));
        if (places.Length == 0) return;
        var nearest = map.HasPosition ? places.MinBy(area => Distance(PixelOf(map, area), map.Position)) : places[0];
        _seen = PixelOf(map, nearest);
        _focus(PlaceId(nearest));
    }

    private static double Distance(WorldMapPixel a, WorldMapPixel b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));

    private void Follow(AreaWorldMap map, string? focus)
    {
        if (map.Travelling) { Centre(map, map.Position); return; }
        if (Cursor.At is { } at) { Show(map, at.X, at.Y); return; }
        // By its place, not its name: a point that goes gives its number to the next one.
        if (TargetOf(map, focus) is not { } target || target == _seen) return;
        _seen = target;
        Show(map, target.X, target.Y);
    }

    private static WorldMapPixel? TargetOf(AreaWorldMap map, string? id) => PlaceOf(id) is > 0 and var area ? PixelOf(map, area)
        : PointOf(id) is >= 0 and var point && point < map.Waypoints.Count ? map.Waypoints[point].Pixel : null;

    private void Centre(AreaWorldMap map, WorldMapPixel at) => Look(map, at.X - Picture.Width / 2, at.Y - Picture.Height / 2);

    // Only as far as it must, so the eye keeps its place.
    private void Show(AreaWorldMap map, double x, double y) =>
        Look(map, Math.Clamp(_left, x - Picture.Width + Margin, x - Margin), Math.Clamp(_top, y - Picture.Height + Margin, y - Margin));

    private void Look(AreaWorldMap map, double left, double top) =>
        (_left, _top) = (Math.Clamp(left, 0, Math.Max(0, map.Data.Width - Picture.Width)), Math.Clamp(top, 0, Math.Max(0, map.Data.Width - Picture.Height)));

    private (double X, double Y) On(double x, double y) => (Picture.X + x - _left, Picture.Y + y - _top);

    private IEnumerable<PadElement> Way(AreaWorldMap map)
    {
        yield return new("way", PadElementKind.Panel, WayBox);
        var (first, second) = map.Travelling ? ("On the way", Hours(map) + " to go")
            : _port.Teleports ? ("The spell takes you there", "Choose a place")
            : !map.Walkable ? ("No journey starts from here", "You can only look at the map")
            : ($"{map.Waypoints.Count} of {WorldRoute.MaxWaypoints} points", map.Waypoints.Count == 0 ? "No way chosen yet" : Hours(map));
        var width = WayBox.Width - 2 * PadPicture.Padding;
        yield return new("way points", PadElementKind.Label, new(WayBox.X + PadPicture.Padding, WayBox.Y + 14, width, 36), first, 26);
        yield return new("way hours", PadElementKind.Label, new(WayBox.X + PadPicture.Padding, WayBox.Y + 58, width, 36), second, 24) { Ink = PadPicture.Dim };
    }

    private static string Hours(AreaWorldMap map) => map.Estimate().Hours is var hours && hours == 1 ? "about 1 hour" : $"about {Math.Max(0, hours)} hours";

    // The way from point to point as the original draws it, the places, the points with their numbers and the hero.
    private IEnumerable<PadElement> Marks(AreaWorldMap map, int[] places, string? focus)
    {
        var marks = new List<PadElement>();
        if (map.HasPosition)
        {
            var from = On(map.Position.X, map.Position.Y);
            for (var i = 0; i < map.Waypoints.Count; i++)
            {
                var to = On(map.Waypoints[i].Pixel.X, map.Waypoints[i].Pixel.Y);
                if (PadPicture.Clip(from, to, Picture) is { } line) marks.Add(new($"way {i + 1}", PadElementKind.Line, line));
                from = to;
            }
        }
        var chosen = Cursor.At is null ? PlaceOf(focus) : 0;
        var taken = new List<PadBox>();
        var names = new List<PadElement>();
        foreach (var area in places.OrderByDescending(area => area == chosen))
        {
            var pixel = PixelOf(map, area);
            var (x, y) = On(pixel.X, pixel.Y);
            if (!Inside(x, y, Spot / 2)) continue;
            marks.Add(new($"spot {area}", PadElementKind.Spot, Round(x, y, Spot)) { Marked = area == chosen });
            // A name that finds no room is left out; its place has it when the focus comes there.
            var width = _port.Measure(NameOf(map, area), NameSize, area == chosen) + 2 * PadPicture.Padding;
            PadBox[] sides = [new(x + Spot, y - NameHeight / 2, width, NameHeight), new(x - Spot - width, y - NameHeight / 2, width, NameHeight), new(x - width / 2, y + Spot, width, NameHeight), new(x - width / 2, y - Spot - NameHeight, width, NameHeight)];
            foreach (var box in sides)
            {
                if (box.X < Picture.X || box.Right > Picture.Right || box.Y < Picture.Y || box.Bottom > Picture.Bottom || taken.Any(other => Cross(other, box))) continue;
                taken.Add(box);
                names.Add(new($"name {area}", PadElementKind.Panel, box, NameOf(map, area), NameSize) { Marked = area == chosen });
                break;
            }
        }
        for (var i = 0; i < map.Waypoints.Count; i++)
        {
            var (x, y) = On(map.Waypoints[i].Pixel.X, map.Waypoints[i].Pixel.Y);
            if (Inside(x, y, Point / 2)) names.Add(new($"number {i + 1}", PadElementKind.Spot, Round(x, y, Point), $"{i + 1}", NameSize) { Marked = PointOf(focus) == i && Cursor.At is null });
        }
        if (map.HasPosition && On(map.Position.X, map.Position.Y) is var (heroX, heroY) && Inside(heroX, heroY, 0)) names.Add(new("hero", PadElementKind.Spot, new(heroX - 15, heroY - 32, 30, 32)) { Tail = heroX });
        return [.. marks, .. names];
    }

    private static bool Inside(double x, double y, double by) => x - by >= Picture.X && x + by <= Picture.Right && y - by >= Picture.Y && y + by <= Picture.Bottom;
    private static PadBox Round(double x, double y, double size) => new(x - size / 2, y - size / 2, size, size);
    private static bool Cross(PadBox a, PadBox b) => a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom;

    public bool Can(string action, string? focus) => _port.Map is { } map && action switch
    {
        PadLayer.Back => true,
        // On the way there is only to stop.
        _ when map.Travelling => false,
        Set => PlaceOf(focus) > 0 ? _port.Teleports || map.Walkable : PointOf(focus) >= 0 && map.Walkable,
        Free => map.Walkable && !_port.Teleports,
        Go => map.Walkable && !_port.Teleports && map.Waypoints.Count > 0,
        _ => true,
    };

    public string Word(PromptEntry row, string? focus) => row.Id switch
    {
        PadLayer.Back when _port.Map is { Travelling: true } => "Stop here",
        Set when _port.Teleports => "Teleport here",
        Set when PointOf(focus) >= 0 => "Take back",
        _ => row.Text,
    };

    public void Do(string action, string? focus)
    {
        if (_port.Map is not { } map || _frame.Do(action)) return;
        if (action == Free) { Cursor.Begin(map, TargetOf(map, focus)); _lay(Cursor, true); }
        else if (action == Go) Travel();
        else if (PointOf(focus) is >= 0 and var point) Remove(map, point);
        else if (PlaceOf(focus) is > 0 and var area) Add(map, () => _port.ChoosePlace(area));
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
        if (_port.Map is { Travelling: true }) _lay(Cursor, false);
    }

    /// <summary>The cursor over the map. The left stick moves it freely, the D-pad by small steps; at the edge the map goes with it.</summary>
    public sealed class LandCursor(PadLandMapPage page) : IPadPage
    {
        private const double Speed = 520, Still = .2, Step = 10, Size = 52;
        private (double X, double Y) _at;
        private bool _free;

        public PadLayer Layer { get; } = new("land cursor", PadLayer.Row(Set, "Set a point", ControllerButtons.A), PadLayer.Row(TakeBack, "Take back", ControllerButtons.X), PadLayer.Row(Go, "Travel", ControllerButtons.Y),
            PadLayer.Row(PadLayer.Back, "To the list", ControllerButtons.B)) { StickMovesFocus = false };

        /// <summary>Where it stands on the map, in pixels of the original's picture; null while it is not free.</summary>
        public (double X, double Y)? At => _free ? _at : null;

        // It starts where the focus of the list was, else at the hero.
        internal void Begin(AreaWorldMap map, WorldMapPixel? from)
        {
            var at = from ?? map.Position;
            (_at, _free) = ((at.X, at.Y), true);
        }

        internal void End() => _free = false;

        public IReadOnlyList<PadElement> Elements()
        {
            // A journey the mouse or a key began under it: there is nothing to point at.
            if (At is not { } at || page._port.Map is not { Travelling: false }) return [];
            var (x, y) = page.On(at.X, at.Y);
            return [new("cursor", PadElementKind.Cursor, Round(x, y, Size)) { TakesFocus = true }];
        }

        public bool Can(string action, string? focus) => page._port.Map is { } map && (action == PadLayer.Back || !map.Travelling && (action == Set || map.Waypoints.Count > 0));

        /// <summary>To the list; on a journey B stops the hero here too.</summary>
        public bool GoBack() => page._port.Map is { Travelling: true } && page.GoBack();

        // A point under the cursor, else the last one.
        private int Chosen(AreaWorldMap map)
        {
            for (var i = map.Waypoints.Count - 1; i >= 0; i--) if (Math.Abs(map.Waypoints[i].Pixel.X - _at.X) <= Point / 2 && Math.Abs(map.Waypoints[i].Pixel.Y - _at.Y) <= Point / 2) return i;
            return map.Waypoints.Count - 1;
        }

        public string Word(PromptEntry row, string? focus) => row.Id == PadLayer.Back && page._port.Map is { Travelling: true } ? "Stop here" : row.Id == TakeBack && page._port.Map is { Waypoints.Count: > 0 } map ? $"Take back point {Chosen(map) + 1}" : row.Text;

        public void Do(string action, string? focus)
        {
            if (page._port.Map is not { } map) return;
            if (action == Set) page.Add(map, () => page._port.AddPoint(new((long)Math.Round(_at.X), (long)Math.Round(_at.Y))));
            else if (action == TakeBack) page.Remove(map, Chosen(map));
            else page.Travel();
        }

        public bool Move(PadDirection direction, bool again)
        {
            Shift(direction switch { PadDirection.Left => -Step, PadDirection.Right => Step, _ => 0 }, direction switch { PadDirection.Up => -Step, PadDirection.Down => Step, _ => 0 });
            return true;
        }

        public void Stick(Vec2 stick, double seconds)
        {
            var tilt = Math.Min(1, Math.Sqrt(stick.X * stick.X + stick.Y * stick.Y));
            if (tilt <= Still) return;
            var way = Speed * seconds * (tilt - Still) / (1 - Still) / tilt;
            Shift(stick.X * way, stick.Y * way);
        }

        // Inside the picture, whose pixels begin at 1 across as the original's click has it.
        private void Shift(double x, double y)
        {
            if (page._port.Map is not { } map) return;
            _at = (Math.Clamp(_at.X + x, 1, map.Data.Width - 1), Math.Clamp(_at.Y + y, 0, map.Data.Width - 1));
        }
    }
}
