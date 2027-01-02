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
    /// <summary>The world draws the original's rings at it, so the pad draws no ring of its own.</summary>
    public bool Ringed { get; init; }
    /// <summary>The marks of the fight show it at its own picture, so no ring is drawn for it, neither the game's nor the pad's.</summary>
    public bool Marked { get; init; }
    /// <summary>Where its second shadow lies, which its plate leaves free; null: it has none.</summary>
    public PadBox? Shadow { get; init; }
    /// <summary>A small picture at the left of its plate; null: none.</summary>
    public string? Portrait { get; init; }
    /// <summary>Where the blade between it and its plate ends, the better side first; the plate stands there if it can, else the blade lies in it. Empty: no blade.</summary>
    public IReadOnlyList<PadHilt> Hilts { get; init; } = [];
}

/// <summary>The end of the blade of target 29, where the edge of the plate begins.</summary>
/// <param name="Right">The plate goes on to the right of it, else to the left.</param>
public readonly record struct PadHilt(double X, double Y, bool Right);

/// <summary>What the page of the world asks of the running game and orders there.</summary>
public interface IPadWorldPort : IPadTargetMenuPort
{
    /// <summary>What A does with the target now, asked of the press itself.</summary>
    PadTargetWord Word { get; }
    /// <summary>There is a target to go on to.</summary>
    bool HasOthers { get; }
    /// <summary>The hero walks by himself, to a thing or a place.</summary>
    bool HeroWalks { get; }
    /// <summary>The attack the open question is about; null while none is open.</summary>
    PadTargetOrder? Asked { get; }
    bool MenuOpen { get; }
    GlyphFamily Family { get; }
    /// <summary>Something near the hero can be named.</summary>
    bool HasNear { get; }
    /// <summary>Somebody follows the hero, or waits near enough to be called.</summary>
    bool HasCompanions { get; }
    /// <summary>The names stand at their things, that of the target too.</summary>
    bool NamesStand { get; }
    /// <summary>The target is a written thing that A takes: held, A reads it too.</summary>
    bool Paper => false;
    /// <summary>The target is read as soon as it is the hero's, by the press that follows.</summary>
    void WillRead() { }
    /// <summary>A button that is held has an action of its own; with <see cref="PadHoldMode.Toggle"/> the rows that have a press too have none, and nothing promises it.</summary>
    bool Holds => true;
    /// <summary>The name of a written thing the hero was given a moment ago and has not read; null without one.</summary>
    string? Given => null;
    void ReadGiven() { }

    void Step(int by);
    void Drop();
    /// <summary>Lays the names of what is near over the world.</summary>
    void OpenNames();
    /// <summary>Opens the page of the companions with everyone chosen.</summary>
    void OpenCompanions();
    void StopHero();
    /// <summary>Makes what the player sees at a place the target when a press on it would do something; false: the place is ground.</summary>
    bool ChooseAt(double x, double y);
    /// <summary>What a click on the ground at a place does.</summary>
    void WalkTo(double x, double y);
}

/// <summary>What <see cref="PadWorldPage"/> orders of the game beside the target.</summary>
public interface IPadWorldHost
{
    /// <summary>The skill bar's Prowling button.</summary>
    void Prowl();
    void NextZoom();
    /// <summary>What the key Home does.</summary>
    void CentreView();
    /// <summary>The hero is in combat mode: A attacks the living.</summary>
    bool WeaponReady { get; }
    /// <summary>There is a hero who can ready his weapon or put it away.</summary>
    bool MayTurnWeapon { get; }
    /// <summary>What the key R does. Where the game keeps the hero in combat mode the pad tells it in the game's words.</summary>
    void TurnWeapon();
}

/// <summary>
/// The world with the pad: the target with its name, what the game tells of it, its mark on the ground and what A does. A held opens the menu of the target. D-pad left and right take the next one, B stops
/// a hero who walks by himself and else drops the target. The left stick pressed prowls or, when the player chose so, switches between walking and running;
/// the right one goes to the next step of the zoom and, held, centres the view. D-pad up names everything near, down brings the companions. X, Y, RB and RT are
/// the slots 1 to 4 and LT brings the others (<see cref="PadSlotsPage"/>). LB readies the weapon and puts it away. Held, D-pad down leads to the spells that are kept up (<see cref="PadActiveSpellsPage"/>), View opens the menu of the target too, A takes and
/// reads a written thing in place of that menu, and Menu reads one the hero was just given.
/// </summary>
/// <param name="gait">What the switch changes.</param>
/// <param name="choice">How the player chooses the gait now.</param>
/// <param name="slots">The slots; null: their buttons do nothing.</param>
/// <param name="active">The spells that are kept up; null: nothing leads to them.</param>
public sealed class PadWorldPage(IPadWorldPort port, IPadWorldHost host, PadGait gait, Func<PadGaitChoice> choice, PadSlotsPage? slots = null, PadActiveSpellsPage? active = null) : IPadPage
{
    public const string Act = "act", More = "more", Previous = "previous target", Next = "next target", Other = "other target", Names = "names", Companions = "companions", Prowl = "prowl", Gait = "gait", Zoom = "zoom", Centre = "centre", Six = "six more", Weapon = "weapon",
        Active = "active spells", Read = "take and read", MoreToo = "more by view", MoreOfPaper = "more of a paper", ReadGiven = "read what was given";
    public const string Ready = "Combat", Away = "End combat";
    /// <summary>For so many seconds after the last turn of a round LB does nothing: a second quick press was meant for that turn, where LB ended it.</summary>
    public const double Settles = .25;

    public bool FitsText => true;

    /// <inheritdoc cref="PadTargetPlate.HudPlaces"/>
    public static IReadOnlyList<PadBox> HudPlaces => PadTargetPlate.HudPlaces;

    private readonly PadTargetPlate _plate = new();
    private readonly PadGivenPlate _given = new();
    private double _waits;

    /// <summary>The rows with nothing but a held action, which the plain row on the same button gets: they stand before the others.</summary>
    internal static IReadOnlyList<PromptEntry> Held { get; } = [PadLayer.Row(Read + " row", string.Empty, ControllerButtons.A, Read, "Read"), PadLayer.Row(MoreOfPaper + " row", string.Empty, ControllerButtons.View, MoreOfPaper, "More"),
        PadLayer.Row(MoreToo + " row", string.Empty, ControllerButtons.View, MoreToo, "More") with { Quiet = true },
        PadLayer.Row(ReadGiven + " row", string.Empty, ControllerButtons.Menu, ReadGiven, "Read") with { Quiet = true }, PadLayer.Row(Active + " row", string.Empty, ControllerButtons.DpadDown, Active) with { Quiet = true }];

    public PadLayer Layer { get; } = new(PadLayer.World, [.. Held, PadLayer.Row(Act, "Act", ControllerButtons.A, More, "More") with { AtRelease = true },
        PadLayer.Row(PadLayer.Back, "Drop target", ControllerButtons.B), PadLayer.Row(Weapon, Ready, ControllerButtons.LB), PadLayer.Row(Previous, "Previous", ControllerButtons.DpadLeft) with { Quiet = true }, PadLayer.Row(Next, "Next", ControllerButtons.DpadRight),
        // With a target chosen the line has no room for it: A, B, LB, Nearby and Companions are five.
        PadLayer.Row(Other, "Next", ControllerButtons.DpadRight) with { Quiet = true },
        PadLayer.Row(Names, "Nearby", ControllerButtons.DpadUp), PadLayer.Row(Companions, "Companions", ControllerButtons.DpadDown) with { AtRelease = true },
        PadLayer.Row(Prowl, "Prowl", ControllerButtons.L3) with { Quiet = true }, PadLayer.Row(Gait, "Walk or run", ControllerButtons.L3) with { Quiet = true },
        PadLayer.Row(Zoom, "Zoom", ControllerButtons.R3, Centre, "Centre") with { Quiet = true },
        .. PadSlots.Rows(0, PadSlots.Near), PadLayer.Row(Six, "Six more", PromptTrigger.Left) with { Quiet = true }])
    { StickMovesFocus = false, ShowsHud = true };

    /// <summary>The question before an attack on somebody who is no foe. The harmless answer has the focus.</summary>
    public PadQuestionPage Question { get; } = new("attack", firstLoses: true, () => port is { Target: { } target, Asked: { } attack } && port.AttacksNoFoe(attack)
        ? new("Attack?", (!target.Person ? "The one who sleeps here" : target.Name.Length > 0 ? target.Name : "This one") + " is no foe of yours.", "Attack", "Let be") : null, yes =>
    {
        var order = port.Asked;
        port.Ask(null);
        if (!yes || order is not { } attack) return;
        port.OpenMenu(false);
        port.Press(attack);
    });

    /// <summary>The menu of the target.</summary>
    public PadTargetMenuPage Menu { get; } = new(port);

    public IReadOnlyList<PadElement> Elements()
    {
        var elements = new List<PadElement>();
        if (port.Target is not { } target) { _plate.Forget(); elements.AddRange(GivenPlate([])); return elements; }
        if (target is { Ringed: false, Marked: false }) elements.Add(new("mark", PadElementKind.Ring, target.Ground));
        // The menu names the target itself, and at the names his stands there already.
        if (port.MenuOpen || port.NamesStand) { _given.Forget(); return elements; }
        // With the six others A is one of them.
        var word = slots is { IsOpen: true } ? default : port.Word;
        var button = word.Acts ? Layer.Rows.Entries.First(row => row.Id == Act).Button : ControllerButtons.None;
        elements.AddRange(_plate.Elements(target, word, button, port.KeepInView, port.Free, port.Family, port.Measure, port.Look, word.Acts && port.Holds && Can(Read, null) ? PadTargetPlate.TakeAndRead : null));
        elements.AddRange(GivenPlate([target.Body, .. elements.Select(element => element.Box)]));
        return elements;
    }

    /// <summary>The plate of what the hero was given, clear of these, of the hero and of the HUD.</summary>
    internal IReadOnlyList<PadElement> GivenPlate(IReadOnlyList<PadBox> keep) => _given.Elements(port.Given, [.. port.KeepInView, .. keep], port.Family, port.Measure, port.Look);

    public bool Can(string action, string? focus) => action switch
    {
        Act => port.Target is not null && port.Word.Acts,
        Read => port.Target is not null && port.Word.Acts && port.Paper,
        Active => active is { Has: true },
        ReadGiven => port.Given is not null,
        // A tells of the reading there, so the line names the other way to the menu.
        MoreOfPaper => Can(Read, focus),
        More or MoreToo => port.Target is not null,
        PadLayer.Back => port.HeroWalks || port.Target is not null,
        Previous => port.HasOthers,
        Next => port.HasOthers && port.Target is null,
        Other => port.HasOthers && port.Target is not null,
        Names => port.HasNear,
        Weapon => host.MayTurnWeapon,
        Companions => port.HasCompanions,
        Prowl => choice() == PadGaitChoice.Tilt,
        Gait => choice() == PadGaitChoice.Switch,
        Zoom or Centre => true,
        _ => slots is { HasSlots: true } && (action == Six || PadSlots.PlaceOf(action) is not null),
    };

    public string Word(PromptEntry row, string? focus)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.Id switch { Act => port.Word.Text, PadLayer.Back when port.HeroWalks => "Stop", Weapon when host.WeaponReady => Away, _ => row.Text };
    }

    public void Do(string action, string? focus)
    {
        switch (action)
        {
            case Act when port.AttacksNoFoe(PadTargetOrder.Act): port.Ask(PadTargetOrder.Act); break;
            case Act: port.Press(PadTargetOrder.Act); break;
            case Read: port.WillRead(); Do(Act, focus); break;
            case More or MoreToo or MoreOfPaper: port.OpenMenu(true); break;
            case Active: active?.Open(focus); break;
            case ReadGiven: port.ReadGiven(); break;
            case Previous: port.Step(-1); break;
            case Next or Other: port.Step(1); break;
            case Names: port.OpenNames(); break;
            case Weapon: if (_waits <= 0) host.TurnWeapon(); break;
            case Companions: port.OpenCompanions(); break;
            case Prowl: host.Prowl(); break;
            case Gait: gait.Switch(); break;
            case Zoom: host.NextZoom(); break;
            case Centre: host.CentreView(); break;
            case Six: slots?.Open(); break;
            default: if (PadSlots.PlaceOf(action) is { } place) slots?.Press(place); break;
        }
    }

    /// <summary>A finger on a thing is A on it, one on the ground a walk.</summary>
    public PadTouched Touch(double x, double y)
    {
        if (!port.ChooseAt(x, y)) port.WalkTo(x, y);
        else if (Can(Act, null)) Do(Act, null);
        else return PadTouched.Chose;
        return PadTouched.Did;
    }

    public void Watch(PadFrame frame, double seconds) => _waits = Math.Max(0, _waits - seconds);

    /// <summary>LB ended a turn. When it was the last one, this page comes next.</summary>
    internal void TurnEnded() => _waits = Settles;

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
        if (entry.CombatPanel is { } panel) Add("Chance", string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{panel.Percent}%"));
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
