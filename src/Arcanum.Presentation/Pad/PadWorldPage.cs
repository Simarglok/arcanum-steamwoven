using Arcanum.Data.Area;
using Arcanum.Input;
using Arcanum.Presentation.Hud;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>The target as it is drawn now, in units of 1920 × 1080.</summary>
/// <param name="Name">The name the game shows; empty when the examine script keeps it silent.</param>
/// <param name="Body">Its picture, and <paramref name="Ground"/> the ellipse on the ground around the place it stands on.</param>
public sealed record PadWorldTarget(AreaObjectKey Key, string Name, IReadOnlyList<(string Text, string Detail)> Lines, PadBox Body, PadBox Ground)
{
    /// <summary>The thing is a person itself, and not a bed with one in it.</summary>
    public bool Person { get; init; } = true;
}

/// <summary>What the page of the world asks of the running game and orders there.</summary>
public interface IPadWorldPort
{
    /// <summary>What the hero has in front of him, or the player chose; null when there is nothing.</summary>
    PadWorldTarget? Target { get; }
    /// <summary>What A does with the target now, asked of the press itself.</summary>
    PadTargetWord Word { get; }
    /// <summary>There is a target to go on to.</summary>
    bool HasOthers { get; }
    /// <summary>The hero walks by himself, to a thing or a place.</summary>
    bool HeroWalks { get; }
    /// <summary>A would attack somebody who is no foe of the hero.</summary>
    bool AttacksNoFoe { get; }
    /// <summary>What the plate must not cover: the hero, the texts over heads.</summary>
    IReadOnlyList<PadBox> KeepInView { get; }
    /// <summary>The part of the screen where the world shows.</summary>
    PadBox Free { get; }
    GlyphFamily Family { get; }
    /// <summary>Something near the hero can be named.</summary>
    bool HasNear { get; }
    /// <summary>The names stand at their things, that of the target too.</summary>
    bool NamesStand { get; }

    double Measure(string text, double size, bool heavy);
    /// <summary>Does with the target what a click does.</summary>
    void Press();
    void Step(int by);
    void Drop();
    /// <summary>Lays the names of what is near over the world.</summary>
    void OpenNames();
    void StopHero();
    /// <summary>Lays the question before an attack over the world, or takes it away.</summary>
    void Ask(bool open);
}

/// <summary>What <see cref="PadWorldPage"/> orders of the game beside the target.</summary>
public interface IPadWorldHost
{
    /// <summary>The skill bar's Prowling button.</summary>
    void Prowl();
    void NextZoom();
    /// <summary>What the key Home does.</summary>
    void CentreView();
}

/// <summary>
/// The world with the pad: the target with its name, what the game tells of it, its mark on the ground and what A does. D-pad left and right take the next one, B stops
/// a hero who walks by himself and else drops the target. The left stick pressed prowls or, when the player chose so, switches between walking and running;
/// the right one goes to the next step of the zoom and, held, centres the view. D-pad up names everything near. The bags, the slots and the rest of the world's buttons have no row yet.
/// </summary>
/// <param name="gait">What the switch changes.</param>
/// <param name="choice">How the player chooses the gait now.</param>
public sealed class PadWorldPage(IPadWorldPort port, IPadWorldHost host, PadGait gait, Func<PadGaitChoice> choice) : IPadPage
{
    public const string Act = "act", Previous = "previous target", Next = "next target", Names = "names", Prowl = "prowl", Gait = "gait", Zoom = "zoom", Centre = "centre";

    private const double NameSize = 24, LineSize = 22, Row = 48, Gap = 8, LineHeight = 34, Side = 14;

    /// <summary>Where the values and companions, the clock and signs and the messages of the pad's HUD stand; the plate leaves them free.</summary>
    public static readonly IReadOnlyList<PadBox> HudPlaces = [new(96, 886, 300, 140), new(96, 772, 640, 114), new(1474, 54, 350, 100), new(96, 54, 470, 150)];

    private readonly PadPlate _plate = new();
    private AreaObjectKey? _placed;

    public PadLayer Layer { get; } = new(PadLayer.World, PadLayer.Row(Act, "Act", ControllerButtons.A) with { AtRelease = true },
        PadLayer.Row(PadLayer.Back, "Drop target", ControllerButtons.B), PadLayer.Row(Previous, "Previous", ControllerButtons.DpadLeft), PadLayer.Row(Next, "Next", ControllerButtons.DpadRight),
        PadLayer.Row(Names, "Nearby", ControllerButtons.DpadUp),
        PadLayer.Row(Prowl, "Prowl", ControllerButtons.L3) with { Quiet = true }, PadLayer.Row(Gait, "Walk or run", ControllerButtons.L3) with { Quiet = true },
        PadLayer.Row(Zoom, "Zoom", ControllerButtons.R3, Centre, "Centre") with { Quiet = true })
    { StickMovesFocus = false, ShowsHud = true };

    /// <summary>The question before an attack on somebody who is no foe. The harmless answer has the focus.</summary>
    public PadQuestionPage Question { get; } = new("attack", firstLoses: true, () => port is { Target: { } target, AttacksNoFoe: true }
        ? new("Attack?", (!target.Person ? "The one who sleeps here" : target.Name.Length > 0 ? target.Name : "This one") + " is no foe of yours.", "Attack", "Let be") : null, yes =>
    {
        port.Ask(false);
        if (yes) port.Press();
    });

    public IReadOnlyList<PadElement> Elements()
    {
        if (port.Target is not { } target) { _placed = null; return []; }
        if (_placed != target.Key) { _placed = target.Key; _plate.Forget(); }
        var elements = new List<PadElement> { new("mark", PadElementKind.Ring, target.Ground) };
        // The name stands there already.
        if (port.NamesStand) return elements;
        var word = port.Word;
        var button = word.Acts ? Layer.Rows.Entries.First(row => row.Id == Act).Button : ControllerButtons.None;
        double Wide(string text, double size, ControllerButtons sign) => text.Length == 0 ? 0 : PadPicture.PlateWidth(text, size, sign, port.Family, port.Measure);
        var (name, act) = (Math.Min(Wide(target.Name, NameSize, ControllerButtons.None), 620), Wide(word.Text, LineSize, button));
        var head = name + act + (name > 0 && act > 0 ? Gap : 0);
        var lines = target.Lines.Count == 0 ? 0 : Math.Min(620, target.Lines.Max(line => 2 * Side + port.Measure(line.Text, LineSize, false) + port.Measure(line.Detail, LineSize, false)
            + (line.Text.Length > 0 && line.Detail.Length > 0 ? 24 : 0) + 2));
        if (head == 0 && lines == 0) return elements;
        var top = head > 0 ? Row + (lines > 0 ? Gap : 0) : 0;
        var box = _plate.Place(Math.Max(head, lines), top + (lines > 0 ? target.Lines.Count * LineHeight + 12 : 0), target.Body, [.. port.KeepInView, .. HudPlaces], port.Free);
        var x = Math.Round(box.CentreX - head / 2);
        var y = Math.Round(box.Y);
        if (name > 0) elements.Add(new("name", PadElementKind.Label, new(x, y, name, Row), target.Name, NameSize) { Centred = true });
        if (act > 0) elements.Add(new("word", PadElementKind.Label, new(x + head - act, y, act, Row), word.Text, LineSize) { Button = button, Grey = !word.Acts });
        if (lines > 0)
        {
            var panel = new PadBox(Math.Round(box.CentreX - lines / 2), y + top, lines, target.Lines.Count * LineHeight + 12);
            elements.Add(new("look", PadElementKind.Panel, panel));
            for (var i = 0; i < target.Lines.Count; i++)
                elements.Add(new("line " + (i + 1), PadElementKind.Label, new(panel.X + Side, panel.Y + 6 + i * LineHeight, lines - 2 * Side, LineHeight), target.Lines[i].Text, LineSize) { Detail = target.Lines[i].Detail });
        }
        return elements;
    }

    public bool Can(string action, string? focus) => action switch
    {
        Act => port.Target is not null && port.Word.Acts,
        PadLayer.Back => port.HeroWalks || port.Target is not null,
        Previous or Next => port.HasOthers,
        Names => port.HasNear,
        Prowl => choice() == PadGaitChoice.Tilt,
        Gait => choice() == PadGaitChoice.Switch,
        Zoom or Centre => true,
        _ => false,
    };

    public string Word(PromptEntry row, string? focus)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.Id switch { Act => port.Word.Text, PadLayer.Back when port.HeroWalks => "Stop", _ => row.Text };
    }

    public void Do(string action, string? focus)
    {
        switch (action)
        {
            case Act when port.AttacksNoFoe: port.Ask(true); break;
            case Act: port.Press(); break;
            case Previous: port.Step(-1); break;
            case Next: port.Step(1); break;
            case Names: port.OpenNames(); break;
            case Prowl: host.Prowl(); break;
            case Gait: gait.Switch(); break;
            case Zoom: host.NextZoom(); break;
            case Centre: host.CentreView(); break;
        }
    }

    public bool GoBack()
    {
        if (port.HeroWalks) port.StopHero(); else port.Drop();
        return true;
    }

    /// <summary>The lines of the game's hover window under the name: what it writes at the left and at the right of each of its rows.</summary>
    /// <param name="life">The health and fatigue the window shows as bars with their numbers.</param>
    public static IReadOnlyList<(string Text, string Detail)> Lines(AreaMessageEntry entry, (AreaLife Life, bool PcSide)? life)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var lines = new List<(string Text, string Detail)>();
        void Add(string text, string detail = "") { if (text.Length > 0 || detail.Length > 0) lines.Add((text, detail)); }
        if (entry.CombatPanel is { } panel) Add(panel.Label, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{panel.Percent}%"));
        Add(entry.SecondLine, entry.SecondValue);
        if (life is { } shown)
        {
            Add("Health", LifeBarRules.HoverText(shown.Life.Health, shown.Life.MaxHealth, shown.PcSide));
            Add("Fatigue", LifeBarRules.HoverText(shown.Life.Fatigue, shown.Life.MaxFatigue, shown.PcSide));
        }
        if (entry.ItemLines is { } item)
        {
            Add(item.Second, item.Speed);
            Add(item.Third, item.ThirdRight);
            Add(item.Weight, item.HitPoints);
        }
        if (entry.StatCells is { } cells) { Add(cells.Left1, cells.Right1); Add(cells.Left2, cells.Right2); Add(cells.Left3, cells.Right3); }
        Add(entry.Line, entry.Value);
        Add(entry.Detail);
        return lines;
    }
}
