using Arcanum.Input;
using Arcanum.Session;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Skills;
using Arcanum.World;
using GamepadLab.Core;

namespace Arcanum.Presentation.Pad;

/// <summary>The open choice of a target as it is drawn now.</summary>
/// <param name="Title">What it is for: the spell, the thing, the skill, the order.</param>
/// <param name="Asks">What is asked for: "a target", "a place on the ground".</param>
/// <param name="Word">What A does.</param>
/// <param name="Target">Who, what or where is meant now, with the chance and the warnings in its lines; null when nothing is.</param>
/// <param name="Area">The parts of the ground the act reaches, each a rhomb in its box.</param>
public sealed record PadChoiceView(string Title, string Asks, PadTargetWord Word, PadWorldTarget? Target, IReadOnlyList<PadBox> Area)
{
    /// <summary>A mark can be moved over the ground.</summary>
    public bool Ground { get; init; }
    /// <summary>There are things to go through; without them the D-pad moves the mark too.</summary>
    public bool Things { get; init; }
    /// <summary>There is another thing to go on to.</summary>
    public bool Others { get; init; }
    /// <summary>The meant one is a place and not a thing, so the ring around a thing is not drawn.</summary>
    public bool OnGround { get; init; }
    /// <summary>Whether the party is spared now; null where the game knows no such choice.</summary>
    public bool? SparesParty { get; init; }
    /// <summary>What the marks of a fight show of it; null outside of the hero's turn and where no single creature is meant.</summary>
    public PadFightPicture? Marks { get; init; }
}

/// <summary>What the page of a choice asks of the running game and orders there. The game's own mode opens the choice and closes it.</summary>
public interface IPadChoicePort : IPadLookPort
{
    /// <summary>The choice that is open; null when none is.</summary>
    PadChoiceView? View { get; }
    IReadOnlyList<PadBox> KeepInView { get; }
    PadBox Free { get; }
    /// <summary>What the HUD shows now.</summary>
    IReadOnlyList<PadBox> Hud { get; }
    GlyphFamily Family { get; }

    double Measure(string text, double size, bool heavy);
    void Step(int by);
    void MoveMark(NeighborDirection to);
    /// <summary>Means what stands at a place, else the ground there where the choice takes ground; true when A is meant with it: at once for a thing, but in a round, and always for the ground, only when it was meant already.</summary>
    bool PointAt(double x, double y);
    /// <summary>Does what a press of the mouse there does.</summary>
    void Press();
    void SpareParty(bool on);
    /// <summary>Drops the choice, as the right button does.</summary>
    void Leave();
}

/// <summary>
/// The choice of a target, one page for spells, items, skills, throws and orders: the D-pad goes to the previous and the next thing, the hero himself among them, the left stick moves a mark over the ground cell by cell, A does
/// it and B leaves. Where only the ground can be meant the D-pad moves the mark too. The button of the
/// slot that opened the choice does it as A does (with LT for the slots 5 to 8), and that of another slot takes its place. It knows no rule: what may be meant, the chance and the warnings are the game's, and A always asks the game.
/// </summary>
public sealed class PadChoicePage(IPadChoicePort port, PadSlotsPage? slots = null) : IPadPage
{
    public const string Act = "act", Previous = "previous target", Next = "next target", Spare = "spare the party";

    private const double AsksSize = 24, ThingEvery = .4;
    /// <summary>Where the choice says what it is for: over the values of the hero and the panel of a turn, and higher where the HUD stands there.</summary>
    private const double AsksX = 28, AsksGap = 6, AsksHeight = 40;

    private static readonly PromptEntry ActRow = PadLayer.Row(Act, "Use", ControllerButtons.A), BackRow = PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B), SpareRow = PadLayer.Row(Spare, "Spare the party", ControllerButtons.LB);
    private readonly PadLayer _things = Rows(ActRow, SpareRow, BackRow, PadLayer.Row(Previous, "Previous", ControllerButtons.DpadLeft), PadLayer.Row(Next, "Next", ControllerButtons.DpadRight)), _ground = Rows(ActRow, SpareRow, BackRow);
    private readonly PadTargetPlate _plate = new();
    private readonly PadStickSteps _overGround = new(), _overThings = new(ThingEvery);

    private bool _six;

    /// <summary>Where the plate stands to the blade of target 29.</summary>
    public PadBladeSide Blade => _plate.Blade;

    private static PadLayer Rows(params PromptEntry[] rows) => new(PadPages.Choice, [.. rows, .. PadSlots.Rows(0, PadSlots.Near)]) { StickMovesFocus = false, ShowsHud = true };

    public PadLayer Layer => port.View is { Things: false } ? _ground : _things;

    public bool FitsText => true;

    public IReadOnlyList<PadElement> Elements()
    {
        if (port.View is not { } view) { _plate.Forget(); return []; }
        var elements = new List<PadElement>();
        for (var i = 0; i < view.Area.Count; i++) elements.Add(new("ground " + (i + 1), PadElementKind.Ground, view.Area[i]));
        if (view.Target is { } target)
        {
            if (!view.OnGround && target is { Ringed: false, Marked: false }) elements.Add(new("mark", PadElementKind.Ring, target.Ground));
            elements.AddRange(_plate.Elements(target, view.Word, view.Word.Acts ? ControllerButtons.A : ControllerButtons.None, port.KeepInView, port.Free, port.Family, port.Measure, port.Look));
        }
        else _plate.Forget();
        var asks = view.Title.Length == 0 ? view.Asks : $"{view.Title}: {view.Asks}";
        var (x, wide) = (PadHud.Beside(port.Look) + AsksX, PadPicture.PlateWidth(asks, AsksSize, ControllerButtons.None, port.Family, port.Measure));
        // Larger, it has the line up to the edge, or up to the six slots, and goes on upwards.
        wide = Math.Min(port.Look.Text == 1 ? 900 : (slots is { IsOpen: true } ? PadSlots.X - 12 : PadPicture.Width - 96) - x, wide);
        var more = port.Look.Text == 1 ? 0 : (PadPicture.TextHeight(asks, wide - 2 * PadPicture.Padding, AsksSize, false, port.Measure) - AsksSize) * port.Look.Text;
        var high = AsksHeight + AsksSize * (port.Look.Text - 1) + more;
        var place = new PadBox(x, PadHud.ValuesAt(port.Look).Y - AsksGap - high, wide, high);
        while (port.Hud.Where(box => PadPlate.Meet(box, place)).ToArray() is { Length: > 0 } met) place = place with { Y = met.Min(box => box.Y) - AsksGap - high };
        elements.Add(new("asks", PadElementKind.Label, place, asks, AsksSize));
        return elements;
    }

    public bool Can(string action, string? focus) => port.View is { } view && action switch
    {
        Act => view.Target is not null,
        PadLayer.Back => true,
        Previous or Next => view.Others,
        Spare => view.SparesParty is not null,
        _ => slots is { HasSlots: true } && PadSlots.PlaceOf(action) is not null,
    };

    public string Word(PromptEntry row, string? focus)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.Id switch { Act => port.View?.Word.Text ?? row.Text, Spare when port.View is { SparesParty: true } => "Strike the party too", _ => row.Text };
    }

    public void Do(string action, string? focus)
    {
        switch (action)
        {
            case Act: port.Press(); break;
            case Previous: port.Step(-1); break;
            case Next: port.Step(1); break;
            case Spare when port.View is { SparesParty: { } spares }: port.SpareParty(!spares); break;
            default: if (PadSlots.PlaceOf(action) is { } button) Slot(_six || slots?.Plain is { } plain && plain == button + PadSlots.Near && slots.Own == plain ? button + PadSlots.Near : button); break;
        }
    }

    // B with LT is no slot here: B always leaves.
    private void Slot(int place)
    {
        if (slots?.Own != place) slots?.Press(place);
        else if (port.View is { Target: not null }) port.Press();
    }

    public void Watch(PadFrame frame, double seconds) => _six = frame.LeftTrigger >= (_six ? PadActions.TriggerRelease : PadActions.TriggerPress);

    public bool Move(PadDirection direction, bool again)
    {
        if (port.View is not { Things: false, Ground: true }) return true;
        port.MoveMark(direction switch
        {
            PadDirection.Up => NeighborDirection.XMinusYMinus, PadDirection.Down => NeighborDirection.XPlusYPlus, PadDirection.Left => NeighborDirection.XPlusYMinus, _ => NeighborDirection.XMinusYPlus,
        });
        return true;
    }

    public void Stick(Vec2 stick, double seconds)
    {
        var (mark, thing) = (_overGround.Update(stick, seconds), _overThings.Update(stick, seconds));
        if (port.View is not { } view) return;
        if (view.Ground) { if (mark is { } to) port.MoveMark(to); }
        // To the right or straight down is on, everything else back.
        else if (thing is { } by && view.Others) port.Step(by is NeighborDirection.XMinusYPlus or NeighborDirection.YPlus or NeighborDirection.XMinus or NeighborDirection.XPlusYPlus ? 1 : -1);
    }

    /// <summary>A finger on what can be chosen.</summary>
    public PadTouched Touch(double x, double y)
    {
        if (port.View is null) return PadTouched.Nothing;
        if (!port.PointAt(x, y)) return PadTouched.Chose;
        port.Press();
        return PadTouched.Did;
    }

    // LT may have been let go half way: it is held here as long as it was for the slots.
    public void OnTop() { _overGround.Drop(); _overThings.Drop(); _six = slots is { Held: true }; }

    public bool GoBack()
    {
        port.Leave();
        return true;
    }

    /// <summary>The chance of an attempt that can succeed, as a line of the plate; null when there is nothing to tell.</summary>
    public static (string Text, string Detail)? ChanceLine(ActionChance? chance) => chance is null ? null : ("Chance", PadChance.Of(chance));

    /// <summary>The chance that a spell is resisted. A spell nobody resists, which harms nobody, tells nothing.</summary>
    public static (string Text, string Detail)? ResistLine(ActionChance? chance, bool harms) =>
        chance is null || !harms && chance.Word == ActionChanceWord.Never ? null : (chance.InPart ? "Resisted in part" : "Resisted", PadChance.Of(chance));

    /// <summary>The way is longer than the act reaches.</summary>
    public const string TooFar = "Too far";

    /// <summary>Why a cast there would not begin, by its own answer; null when it would.</summary>
    public static string? Warning(SpellCastForecast forecast) => forecast switch
    {
        { Outcome: SpellCastAttemptOutcome.CannotAfford } => "Not enough strength for it",
        { Outcome: SpellCastAttemptOutcome.NoLineOfFire } or { Refusal: SpellInvocationRefusal.NoLineOfFire } => "No clear line",
        { Refusal: SpellInvocationRefusal.OutOfRange } => TooFar,
        { Outcome: SpellCastAttemptOutcome.Refused } => "It would fail there",
        _ => null,
    };

    /// <summary>Why an attempt could not be made, by its own answer.</summary>
    public static string Refused(GameSessionFailure why) => why switch
    {
        GameSessionFailure.InvalidLockpick => "The lockpicks are of no use",
        GameSessionFailure.ItemNotDroppable => "It stays with you",
        _ => "Not possible now",
    };
}
