using Arcanum.Data.Area;
using Arcanum.Input;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>One thing near the hero as the pad names it.</summary>
/// <param name="Body">Its picture where it is drawn now, in units of 1920 × 1080.</param>
public sealed record PadNamed(AreaObjectKey Key, string Name, PadNearKind Kind, int Steps, PadBox Body)
{
    public bool Dead { get; init; }
    public bool Follower { get; init; }
}

/// <summary>What <see cref="PadNamesPage"/> asks of the running game.</summary>
public interface IPadNamesPort : IPadLookPort
{
    /// <summary>What is near the hero, nearest first; null while the map on screen is changed for another and nothing is known.</summary>
    IReadOnlyList<PadNamed>? Near { get; }
    /// <summary>The thing in focus as the target that is marked, by the last frame.</summary>
    PadWorldTarget? Target { get; }
    /// <summary>What the pad's HUD shows now.</summary>
    IReadOnlyList<PadBox> Hud { get; }
    /// <summary>The texts over heads.</summary>
    IReadOnlyList<PadBox> Speech { get; }
    /// <summary>The part of the screen where the world shows.</summary>
    PadBox Free { get; }

    double Measure(string text, double size, bool heavy);
    /// <summary>In a turn A only makes it the target, whose way and points the player sees before he orders anything.</summary>
    bool OnlyChooses { get; }
    /// <summary>The marked thing becomes the target the player chose.</summary>
    void Choose();
}

/// <summary>Where names stand at their things: over them, and one that would cover another or the HUD farther up.</summary>
public static class PadNamePlaces
{
    /// <summary>The height of a name.</summary>
    public const double Height = 48;
    // Room for the frame of the focus between two names.
    private const double Space = 14;

    /// <summary>The places in the order of the things; null when moving up does not part them.</summary>
    /// <param name="keep">What no name may cover.</param>
    /// <param name="free">The part of the screen where they may stand.</param>
    public static IReadOnlyList<PadBox>? Of(IReadOnlyList<(double Width, PadBox Body)> things, IReadOnlyList<PadBox> keep, PadBox free)
    {
        ArgumentNullException.ThrowIfNull(things);
        ArgumentNullException.ThrowIfNull(keep);
        var places = new List<PadBox>(things.Count);
        foreach (var (width, body) in things)
        {
            var from = Math.Round(PadPlate.Clamp(body.Y - PadPlate.Gap - Height, free.Y, free.Bottom - Height));
            var box = new PadBox(Math.Round(PadPlate.Clamp(body.CentreX - width / 2, free.X, free.Right - width)), from, width, Height);
            // Each step goes over what stands lowest in the way, so the name stays as near to its thing as it can.
            while (keep.Concat(places).Where(other => PadPlate.Meet(PadPlate.Around(box, Space), other)).Select(other => (double?)other.Y).Max() is { } top)
            {
                box = box with { Y = top - Space - Height };
                if (box.Y < free.Y || from - box.Y > PadPlate.MostOver) return null;
            }
            places.Add(box);
        }
        return places;
    }
}

/// <summary>
/// The names of everything near the hero. Up to six stand at their things; more, or names that moving up does not part, are a list in groups, and it stays one until it is closed. The thing in focus
/// is the marked target of the world below, so A does here what it does there, and X opens the menu of it, which the world has under A held.
/// </summary>
/// <param name="world">The page below, whose A acts and whose menu of the target X opens.</param>
/// <param name="held">The element that has the focus of this layer.</param>
/// <param name="focus">Puts the focus of this layer on an element.</param>
/// <param name="close">Takes this layer away.</param>
public sealed class PadNamesPage(IPadNamesPort port, PadWorldPage world, Func<string?> held, Action<string> focus, Action close) : IPadPage
{
    public const string Id = "names", Act = "act", More = "more", Before = "name before", After = "name after", GroupBefore = "group before", GroupAfter = "group after";

    /// <summary>The most names that stand at their things.</summary>
    public const int Most = 6;

    private const double NameSize = 24, MostWide = 620, ListRight = 1824, ListWidth = 800, WidestList = 1000, ListTop = 166, Side = 16, TitleHeight = 50, Gutter = 164, GroupSize = 22;

    /// <summary>The groups of the list with their words, in their order.</summary>
    private static readonly (PadNearKind Kind, string Word)[] Groups = [(PadNearKind.Person, "People"), (PadNearKind.DoorOrChest, "Doors, chests"), (PadNearKind.Thing, "Things"), (PadNearKind.Other, "Other")];

    // An element is named by the number its thing got when it was first shown, so the focus stays with the thing.
    private readonly Dictionary<AreaObjectKey, string> _ids = [];
    private readonly Dictionary<string, AreaObjectKey> _keys = new(StringComparer.Ordinal);
    private PadList? _list;
    private PadBox _rows, _panel;
    private bool _listed;

    public PadLayer Layer { get; } = new(Id, PadLayer.Row(Act, "Act", ControllerButtons.A), PadLayer.Row(More, "More", ControllerButtons.X),
        PadLayer.Row(Before, "Previous", ControllerButtons.LB), PadLayer.Row(After, "Next", ControllerButtons.RB),
        PadLayer.Row(GroupBefore, "Previous group", ControllerButtons.LB), PadLayer.Row(GroupAfter, "Next group", ControllerButtons.RB))
    { Unnamed = [Before, After, GroupBefore] };

    /// <summary>The names stand at their things, and the words of the groups beside their rows.</summary>
    public bool FitsText => true;

    /// <summary>The thing in focus; null while none is.</summary>
    public AreaObjectKey? Marked => KeyOf(held());

    /// <summary>Where the list stands; null while the names stand at their things.</summary>
    public PadBox? ListBox => _listed ? _panel : null;

    /// <summary>The layer was opened: everything is shown, with the focus on the target or, without one, on the nearest thing.</summary>
    public void Begin(AreaObjectKey? target)
    {
        _ids.Clear(); _keys.Clear();
        (_list, _listed) = (null, false);
        if (port.Near is not { Count: > 0 } near) return;
        focus(IdOf((near.FirstOrDefault(thing => thing.Key == target) ?? near[0]).Key));
    }

    public IReadOnlyList<PadElement> Elements()
    {
        // Another window of the map comes in a moment: the focus waits for it.
        if (port.Near is not { } near) return [];
        if (!_listed && near.Count <= Most && AtThings(near) is { } names) return names;
        _listed = true;
        return List(near);
    }

    private List<PadElement>? AtThings(IReadOnlyList<PadNamed> near)
    {
        // One line tells which name has the focus and how far its thing is. Right of what the HUD has at the left edge: the panel of the turn goes up to where the slots begin.
        var line = new PadBox(PadSlots.X, port.Free.Bottom - 60, port.Look.Text == 1 ? 700 : PadPicture.Width - 96 - PadSlots.X, 60);
        double Wide(string name) => Math.Min(MostWide * port.Look.Text, Math.Ceiling(port.Measure(name, NameSize, true)) + 2 * PadPicture.Padding + 1);
        (double, PadBox)[] things = [.. near.Select(thing => (Wide(thing.Name), thing.Body))];
        PadBox[] keep = [.. PadWorldPage.HudPlaces, .. port.Hud, line];
        // A text that somebody speaks stays free where that can be, but it comes and goes: for it the names become no list.
        if ((PadNamePlaces.Of(things, [.. keep, .. port.Speech], port.Free) ?? PadNamePlaces.Of(things, keep, port.Free)) is not { } places) return null;
        var elements = new List<PadElement>();
        if (near.Count == 0) elements.Add(new("nothing", PadElementKind.Entry, line, "Nothing is near", NameSize) { Centred = true, Grey = true });
        for (var i = 0; i < near.Count; i++) elements.Add(new(IdOf(near[i].Key), PadElementKind.Entry, places[i], near[i].Name, NameSize, Id) { Centred = true });
        if (At(near, Marked) is not (>= 0 and var at)) return elements;
        elements.Add(new("line", PadElementKind.Panel, line));
        var turns = near.Count > 1;
        if (turns)
        {
            elements.Add(new("line before", PadElementKind.Label, new(line.X + 8, line.Y, 68, line.Height)) { Button = ControllerButtons.LB });
            elements.Add(new("line after", PadElementKind.Label, new(line.Right - 76, line.Y, 68, line.Height)) { Button = ControllerButtons.RB });
        }
        elements.Add(new("line text", PadElementKind.Label, new(line.X + 84, line.Y, line.Width - 168, line.Height), near[at].Name, NameSize)
        { Detail = (turns ? $"{at + 1} of {near.Count}, " : "") + About(near[at]) });
        return elements;
    }

    private List<PadElement> List(IReadOnlyList<PadNamed> near)
    {
        // Under what the HUD has in the upper right corner, which grows with the signs and the spells kept up.
        var (larger, width) = (port.Look.Text, Math.Min(WidestList, ListWidth * port.Look.Text));
        var top = port.Hud.Where(box => box.Right > ListRight - width && box.Y < PadPicture.Height / 2).Select(box => box.Bottom + Side).Append(ListTop).Max();
        _panel = new(ListRight - width, top, width, port.Free.Bottom - top);
        var (gutter, title) = (Gutter * larger, TitleHeight * larger);
        // The bar that tells how far the list is scrolled stands at its right.
        var from = top + Side + title + Side;
        var rows = new PadBox(_panel.X + Side + gutter, from, width - 2 * Side - gutter - PadList.ScrollGap - PadList.ScrollWidth, _panel.Bottom - Side - from);
        if (_list is null || _rows != rows) (_list, _rows) = (new("near", rows, "Nothing is near", held), rows);
        var things = Grouped(near);
        var elements = new List<PadElement>
        {
            new("panel", PadElementKind.Panel, _panel),
            new("title", PadElementKind.Title, new(_panel.X + 26, top + Side, width - 52, title), "Nearby", 34),
            new("count", PadElementKind.Label, new(_panel.X + 26, top + Side, width - 52, title), TextSize: NameSize) { Detail = Count(near.Count, "thing") },
        };
        var list = _list.Elements([.. things.Select(thing => new PadListRow(IdOf(thing.Key), thing.Name) { Detail = About(thing), Height = RowHeight(thing, rows.Width) })]);
        PadNearKind? group = null;
        for (var i = 0; i < things.Length; i++)
        {
            if (list[i].Hidden || things[i].Kind == group) continue;
            // A thin line parts a group from the one above it.
            if (group is not null) elements.Add(new($"group {things[i].Kind} rule", PadElementKind.Panel, new(_panel.X + 22, list[i].Box.Y - 7, gutter - 20, 6)) { Role = "rule" });
            group = things[i].Kind;
            elements.Add(new($"group {group}", PadElementKind.Label, new(_panel.X + 22, list[i].Box.Y, gutter - 14, list[i].Box.Height), Groups.First(one => one.Kind == group).Word, GroupSize) { Ink = PadPicture.Dim });
        }
        return [.. elements, .. list];
    }

    // Each group by the distance, as the things come.
    private static PadNamed[] Grouped(IReadOnlyList<PadNamed> near) => [.. Groups.SelectMany(group => near.Where(thing => thing.Kind == group.Kind))];

    // A name that has no room in one line beside its distance takes more.
    private double RowHeight(PadNamed thing, double width)
    {
        var size = PadList.TextSize * port.Look.Text;
        var room = width - 2 * PadPicture.Padding - port.Measure(About(thing), size, true) - PadPicture.DetailGap;
        return Math.Max(PadList.RowHeight, PadPicture.HeightOf(PadPicture.Lines(thing.Name, room, size, true, int.MaxValue, port.Measure).Count, size) + 20);
    }

    private static string About(PadNamed thing) => (thing.Dead ? "dead, " : thing.Follower ? "companion, " : "") + Count(thing.Steps, "step");

    private static string Count(int count, string what) => count == 1 ? "1 " + what : $"{count} {what}s";

    public bool Can(string action, string? focus) => action switch
    {
        // The mark follows the focus with the next frame; a press before that would act on the thing marked before.
        Act or More => KeyOf(focus) is { } key && port.Target?.Key == key && (port.OnlyChooses && action == Act || world.Can(Below(action), null)),
        Before or After => !_listed && port.Near is { Count: > 1 },
        GroupBefore or GroupAfter => _listed && port.Near is { } near && near.Any(thing => thing.Kind != near[0].Kind),
        _ => true,
    };

    public string Word(PromptEntry row, string? focus)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.Id == Act ? port.OnlyChooses ? "Choose" : world.Word(world.Layer.Rows.Entries.First(below => below.Id == PadWorldPage.Act), null) : row.Text;
    }

    public void Do(string action, string? focus)
    {
        switch (action)
        {
            case Act when port.OnlyChooses:
                port.Choose();
                close();
                break;
            case Act or More:
                port.Choose();
                close();
                world.Do(Below(action), null);
                break;
            case Before: Turn(-1, focus); break;
            case After: Turn(1, focus); break;
            case GroupBefore or GroupAfter: TurnGroup(action == GroupAfter ? 1 : -1, focus); break;
        }
    }

    // What the world does for it.
    private static string Below(string action) => action == More ? PadWorldPage.More : PadWorldPage.Act;

    private void Turn(int by, string? from)
    {
        if (port.Near is not { Count: > 0 } near) return;
        focus(IdOf(near[(Math.Max(0, At(near, KeyOf(from))) + by + near.Count) % near.Count].Key));
    }

    // The focus goes to the first of the group before or after, round at the ends.
    private void TurnGroup(int by, string? from)
    {
        if (port.Near is not { Count: > 0 } near) return;
        PadNearKind[] have = [.. Grouped(near).Select(thing => thing.Kind).Distinct()];
        var at = At(near, KeyOf(from)) is >= 0 and var held ? Array.IndexOf(have, near[held].Kind) : 0;
        focus(IdOf(Grouped(near).First(thing => thing.Kind == have[(at + by + have.Length) % have.Length]).Key));
    }

    private static int At(IReadOnlyList<PadNamed> near, AreaObjectKey? key)
    {
        for (var i = 0; i < near.Count; i++) if (near[i].Key == key) return i;
        return -1;
    }

    private AreaObjectKey? KeyOf(string? id) => id is not null && _keys.TryGetValue(id, out var key) ? key : null;

    private string IdOf(AreaObjectKey key)
    {
        if (_ids.TryGetValue(key, out var id)) return id;
        _ids.Add(key, id = $"thing {_ids.Count + 1}");
        _keys.Add(id, key);
        return id;
    }
}
