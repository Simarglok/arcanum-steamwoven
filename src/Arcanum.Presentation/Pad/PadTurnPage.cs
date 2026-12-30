using Arcanum.Input;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using GamepadLab.Core;

namespace Arcanum.Presentation.Pad;

/// <summary>The hero's own turn of a round as it is drawn now. While he acts, or another one does, there is none.</summary>
/// <param name="Points">The points he has left.</param>
/// <param name="Word">What A does.</param>
/// <param name="Target">Who, what or which cell is meant, with the points, the chance and the warnings in its lines.</param>
public sealed record PadTurnView(int Points, PadTargetWord Word, PadWorldTarget Target)
{
    /// <summary>A cell of the ground is meant and no thing.</summary>
    public bool OnGround { get; init; }
    /// <summary>The marker is with the hero and means nothing.</summary>
    public bool AtHero { get; init; }
    /// <summary>The cells of the way, each a rhomb in its box; those the points do not pay for are not paid.</summary>
    public IReadOnlyList<(PadBox Box, bool Paid)> Way { get; init; } = [];
    /// <summary>The cells the points reach, around the hero's own, whose rhomb lies in <see cref="Hero"/>.</summary>
    public PadGroundArea? Reach { get; init; }
    public PadBox Hero { get; init; }
    /// <summary>The points A takes.</summary>
    public int Takes { get; init; }
    /// <summary>There is a foe to go on to.</summary>
    public bool Foes { get; init; }
    /// <summary>The blow can be aimed at a part of the body.</summary>
    public bool Aims { get; init; }
    /// <summary>Nobody near fights the hero or his followers, so the game lets him put the weapon away, which ends the rounds.</summary>
    public bool MayLeave { get; init; }
    /// <summary>A strikes, and does not only go nearer.</summary>
    public bool Attacks { get; init; }
}

/// <summary>What the page of the turn asks of the running game and orders there, besides the target.</summary>
public interface IPadTurnPort
{
    PadTurnView? View { get; }
    void MoveMarker(NeighborDirection to);
    /// <summary>The marker goes to a place, or the target is what stands there; true when that is what was meant already.</summary>
    bool PointAt(double x, double y);
    void StepFoe(int by);
    /// <summary>The part of the body above (-1) or below (+1).</summary>
    void Aim(int by);
    void SwitchGait();
    /// <summary>Walks, or does what is planned at the target.</summary>
    void Press();
    /// <summary>The marker goes back to the hero.</summary>
    void Drop();
    /// <summary>What the key E does.</summary>
    void EndTurn();
}

/// <summary>
/// The hero's turn of a round: the left stick moves a marker cell by cell, D-pad left and right go through the foes, up and down choose the part of the body, A walks or walks up and strikes, B lets the target go and LB ends the turn,
/// which asks first while points are left. With nothing meant and nobody fighting the hero B puts the weapon away, for no round ends by itself. A held is the menu of the target and, with the marker at the hero, prowling. The slots lie where they do in the world. While the hero acts or another one has the turn it gives no orders.
/// It knows no rule: way, points and chance are the game's own plan (<see cref="PadTurn"/>).
/// </summary>
public sealed class PadTurnPage(IPadTurnPort port, IPadWorldPort world, IPadWorldHost host, PadWorldPage below, PadSlotsPage slots, Func<IPadLayers> layers) : IPadPage
{
    public const string Self = "self", Part = "part up", PartDown = "part down", End = "end turn";
    /// <summary>For so many seconds after the hero can act a press gives no order: it was meant for what was before.</summary>
    public const double Settles = .25;

    private const double LampsY = 922, LampsHigh = 48, LampGap = 5;
    private const int MostLamps = 24;
    private static readonly PadColour Lamp = new(0x8c, 0xd9, 0x9a);

    // Between the values of the hero, which grow with the text, and the slots.
    private double LampsX => PadHud.Beside(world.Look);
    private double LampsWide => PadSlots.X - 12 - LampsX;

    private readonly PadTargetPlate _plate = new();
    private readonly PadStickSteps _marker = new();
    // The seconds since B let the target go: a second quick press of it was meant for that.
    private double _mine, _letBe = double.PositiveInfinity;
    private PadQuestionPage? _question;

    public PadLayer Layer { get; } = new(PadPages.Turn, [PadLayer.Row(Self, string.Empty, ControllerButtons.A, PadWorldPage.Prowl, "Prowl") with { HeldToggles = true },
        PadLayer.Row(PadWorldPage.Act, "Act", ControllerButtons.A, PadWorldPage.More, "More") with { AtRelease = true }, PadLayer.Row(PadLayer.Back, "Let be", ControllerButtons.B), PadLayer.Row(End, "End the turn", ControllerButtons.LB),
        PadLayer.Row(PadWorldPage.Next, "Next foe", ControllerButtons.DpadRight), PadLayer.Row(PadWorldPage.Previous, "Previous foe", ControllerButtons.DpadLeft) with { Quiet = true },
        PadLayer.Row(Part, "Aim", ControllerButtons.DpadUp), PadLayer.Row(PartDown, "Aim lower", ControllerButtons.DpadDown) with { Quiet = true },
        PadLayer.Row(PadWorldPage.Gait, "Walk or run", ControllerButtons.L3) with { Quiet = true }, PadLayer.Row(PadWorldPage.Zoom, "Zoom", ControllerButtons.R3, PadWorldPage.Centre, "Centre") with { Quiet = true },
        .. PadSlots.Rows(0, PadSlots.Near), PadLayer.Row(PadWorldPage.Six, "Six more", PromptTrigger.Left) with { Quiet = true }])
    { StickMovesFocus = false, ShowsHud = true };

    /// <summary>The question at the end of the turn. It opens on "Go on"; LB again ends the turn.</summary>
    public PadQuestionPage Question => _question ??= new("end turn", firstLoses: true, () => port.View is { Points: > 0 } view
        ? new("End the turn?", PadTurnWords.Points(view.Points) + (view.Points == 1 ? " is left." : " are left."), "End the turn", "Go on") : null, yes =>
    {
        layers().Close(Question.Layer.Id);
        if (yes) EndTurn();
    }, ControllerButtons.LB);

    private bool Leaves => _letBe >= Settles && Mine is { AtHero: true, MayLeave: true };

    // The hero can act, and has for long enough that a press is meant for it.
    private PadTurnView? Mine => _mine >= Settles ? port.View : null;

    public bool FitsText => true;

    public IReadOnlyList<PadElement> Elements()
    {
        if (port.View is not { } view) { _plate.Forget(); return []; }
        var elements = new List<PadElement>();
        if (view.Reach is { } reach) elements.Add(new("reach", PadElementKind.Reach, view.Hero) { Reach = reach });
        for (var i = 0; i < view.Way.Count; i++) elements.Add(new("way " + (i + 1), PadElementKind.Ground, view.Way[i].Box) { Grey = !view.Way[i].Paid });
        if (!view.AtHero && (view.OnGround || !view.Target.Ringed)) elements.Add(new("mark", view.OnGround ? PadElementKind.Ground : PadElementKind.Ring, view.Target.Ground));
        // The menu names the target itself, and at the names his stands there already.
        if (!world.MenuOpen && !world.NamesStand && !slots.IsOpen)
            elements.AddRange(_plate.Elements(view.Target, view.Word, view.Word.Acts ? ControllerButtons.A : ControllerButtons.None, world.KeepInView, world.Free, world.Family, world.Measure, world.Look));
        var lamps = Math.Min(MostLamps, view.Points);
        var wide = (LampsWide - 2 * 12 + LampGap) / MostLamps;
        if (lamps > 0) elements.Add(new("lamps", PadElementKind.Panel, new(LampsX, LampsY, 2 * 12 + lamps * wide - LampGap, LampsHigh)));
        for (var i = 0; i < lamps; i++) elements.Add(new("lamp " + (i + 1), PadElementKind.Gauge, new(LampsX + 12 + i * wide, LampsY + 10, wide - LampGap, LampsHigh - 20)) { Part = i < view.Points - view.Takes ? 1 : .35, Colour = Lamp });
        return elements;
    }

    public bool Can(string action, string? focus) => action switch
    {
        PadWorldPage.Zoom or PadWorldPage.Centre => true,
        PadWorldPage.Six => slots.HasSlots,
        PadLayer.Back => world.HeroWalks || port.View is { AtHero: false } || Leaves,
        PadWorldPage.Act => Mine is { Word.Acts: true },
        PadWorldPage.More => Mine is not null && world.Target is not null,
        PadWorldPage.Prowl => Mine is { AtHero: true },
        End => Mine is not null,
        PadWorldPage.Next or PadWorldPage.Previous => port.View is { Foes: true },
        Part or PartDown => port.View is { Aims: true },
        PadWorldPage.Gait => port.View is not null,
        _ => slots.HasSlots && PadSlots.PlaceOf(action) is not null,
    };

    public string Word(PromptEntry row, string? focus)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.Id switch { PadWorldPage.Act => port.View?.Word.Text ?? row.Text, PadLayer.Back when world.HeroWalks => "Stop", PadLayer.Back when Leaves => PadWorldPage.Away, _ => row.Text };
    }

    public void Do(string action, string? focus)
    {
        switch (action)
        {
            case PadWorldPage.Act when port.View is { Attacks: true } && world.AttacksNoFoe(PadTargetOrder.Act): world.Ask(PadTargetOrder.Act); break;
            case PadWorldPage.Act: port.Press(); break;
            case PadWorldPage.Prowl: host.Prowl(); break;
            case PadWorldPage.Next: port.StepFoe(1); break;
            case PadWorldPage.Previous: port.StepFoe(-1); break;
            case Part: port.Aim(-1); break;
            case PartDown: port.Aim(1); break;
            case PadWorldPage.Gait: port.SwitchGait(); break;
            case End when port.View is { Points: > 0 }:
                layers().Open(Question);
                layers().SetFocus(Question.Layer.Id, PadQuestionPage.Second);
                break;
            case End: EndTurn(); break;
            default: below.Do(action, focus); break;
        }
    }

    private void EndTurn() { below.TurnEnded(); port.EndTurn(); }

    public void Watch(PadFrame frame, double seconds) => (_mine, _letBe) = (port.View is null ? 0 : _mine + seconds, _letBe + seconds);

    public void Stick(Vec2 stick, double seconds) { if (_marker.Update(stick, seconds) is { } to && port.View is not null) port.MoveMarker(to); }

    /// <summary>The first finger on a place moves the marker there, the next one does what A does.</summary>
    public PadTouched Touch(double x, double y)
    {
        if (Mine is null) return PadTouched.Nothing;
        if (!port.PointAt(x, y) || !Can(PadWorldPage.Act, null)) return PadTouched.Chose;
        Do(PadWorldPage.Act, null);
        return PadTouched.Did;
    }

    public void OnTop() { _marker.Drop(); _mine = 0; }

    public bool GoBack()
    {
        if (world.HeroWalks) world.StopHero(); else if (Leaves) host.TurnWeapon(); else { _letBe = 0; port.Drop(); }
        return true;
    }
}

/// <summary>The words of a planned order of the turn. The numbers and the ends are the plan's.</summary>
public static class PadTurnWords
{
    public const string GoNearer = "Go nearer", TooFar = "too far for this turn", NotNow = "not possible now", GoFirst = "go up to it first", FewPoints = "too few points";

    /// <summary>The parts of the body from the head down, as the D-pad goes through them.</summary>
    public static readonly IReadOnlyList<HitLocation> Parts = [HitLocation.Head, HitLocation.Arm, HitLocation.Torso, HitLocation.Leg];

    public static string Points(int points) => points == 1 ? "1 point" : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{points} points");

    public static string Of(HitLocation part) => part switch { HitLocation.Head => "head", HitLocation.Arm => "arms", HitLocation.Leg => "legs", _ => "body" };

    /// <summary>What A does by a plan.</summary>
    /// <param name="act">The word of the press on the target; the default for the ground.</param>
    /// <param name="nearer">There is a cell nearer to go to.</param>
    public static PadTargetWord Word(PadTurnPlan plan, PadTargetWord act, bool nearer, bool run)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return plan.Order switch
        {
            PadTurnOrder.Act => act,
            PadTurnOrder.Walk => new(run ? "Run here" : "Walk here", true),
            PadTurnOrder.Nearer when nearer => new(GoNearer, true),
            _ => plan.End switch
            {
                PadTurnEnd.CannotStrike => new("the weapon cannot strike now", false),
                PadTurnEnd.NoShot => new("no clear shot", false),
                PadTurnEnd.Held => new("a spell holds you", false),
                PadTurnEnd.OutOfPoints or PadTurnEnd.KnockedOut or PadTurnEnd.Arrives or PadTurnEnd.RowOver or PadTurnEnd.WindowOver when plan.Way.Length > 0 || plan.BlowCost > 0 => new(FewPoints, false),
                PadTurnEnd.Arrives => default,
                _ => new("no way there", false),
            },
        };
    }

    /// <summary>The lines of the plate: what the whole takes, what the running takes, the chance and its part of the body, and what a payment with fatigue means.</summary>
    /// <param name="aim">The part the blow is aimed at; null for what is no blow.</param>
    public static IReadOnlyList<(string Text, string Detail)> Lines(PadTurnPlan plan, HitLocation? aim)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var lines = new List<(string Text, string Detail)>();
        var takes = plan.WayCost + plan.BlowCost;
        if (takes > 0) lines.Add(("Takes", takes > plan.Points ? $"{Points(takes)}, you have {plan.Points}" : $"{takes} of {Points(plan.Points)}"));
        if (plan.Order != PadTurnOrder.Nearer && plan.RunFatigue > 0) lines.Add(("Running takes", $"{plan.RunFatigue} fatigue"));
        if (plan.Order == PadTurnOrder.Act && plan.ExertsAt is not null) lines.Add(("Too few points", Exertion(plan)));
        if (PadChance.Text(plan.Chance) is { Length: > 0 } chance) lines.Add(("Chance", chance));
        if (aim is { } part) lines.Add(("Aimed at", Of(part)));
        return lines;
    }

    /// <summary>The lines for an act that A orders whatever they say: what it takes with the way to it, and last what the turn does not pay for.</summary>
    public static IReadOnlyList<(string Text, string Detail)> Warned(PadTurnPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        // What takes no points itself is done also after a last step that took fatigue.
        if (plan is { End: PadTurnEnd.Strikes, ExertsAt: not null, Order: not PadTurnOrder.Act }) return [.. Lines(plan, null), ("Too few points", Exertion(plan))];
        return Short(plan) is { } why ? [.. Lines(plan, null), (string.Empty, why)] : Lines(plan, null);
    }

    // Why the turn does not bring the act; null when it does.
    private static string? Short(PadTurnPlan plan) => plan.Order switch
    {
        PadTurnOrder.Act => null,
        PadTurnOrder.Nearer when plan.End is PadTurnEnd.OutOfPoints or PadTurnEnd.KnockedOut => TooFar,
        _ => Word(plan, default, nearer: false, run: true).Text,
    };

    /// <summary>What A does for an act the hero does from where he stands: its own word, or why the turn does not pay for it.</summary>
    public static PadTargetWord FromHere(PadTurnFromHere turn, PadTargetWord act) => turn.Refusal is { } why ? new(why, false) : act;

    /// <summary>The entries of a target's menu in the hero's turn: each with the points of its own plan, the way included, and grey what the points do not pay for.</summary>
    public static IReadOnlyList<PadTargetEntry> Entries(PadTargetFacts facts, PadTurnMenu menu)
    {
        ArgumentNullException.ThrowIfNull(facts);
        PadTargetSkill? Priced(PadTargetSkill? skill, PadTargetOrder order) => skill is { Points: { } own } ? skill with { Points = Takes(menu.PlanOf(order)) ?? own } : skill;
        var priced = facts with
        {
            Points = Takes(menu.Act) ?? facts.Points, AttackPoints = Takes(menu.Attack) ?? facts.AttackPoints, Pocket = Priced(facts.Pocket, PadTargetOrder.PickPocket),
            Lock = Priced(facts.Lock, PadTargetOrder.PickLock), LockMyself = Priced(facts.LockMyself, PadTargetOrder.PickLockMyself),
            Trap = Priced(facts.Trap, PadTargetOrder.Disarm), TrapMyself = Priced(facts.TrapMyself, PadTargetOrder.DisarmMyself),
        };
        return [.. PadTargetMenu.Entries(priced).Select(entry => entry.Grey ? entry : menu.Refuses(entry.Order) is { } why ? entry with { Grey = true, Detail = why }
            : menu.PlanOf(entry.Order) is { ExertsAt: not null } plan ? entry with { Detail = $"{entry.Detail}, {Exertion(plan)}" } : entry)];

        static int? Takes(PadTurnPlan? plan) => plan?.WayCost + plan?.BlowCost;
    }

    internal static string Exertion(PadTurnPlan plan) => plan.KnockedOut ? "you fall down" : $"takes {plan.Exertion} fatigue";
}

/// <summary>What the turn knows of an act the hero does from where he stands, before it is ordered. The default is for the time outside a round: nothing is taken and nothing refused.</summary>
/// <param name="Plan">The plan of the act; null while the hero cannot act.</param>
public readonly record struct PadTurnFromHere(bool InRound, PadTurnPlan? Plan)
{
    /// <summary>Why it is not ordered; null when it may be.</summary>
    public string? Refusal => !InRound ? null : Plan is not { } plan ? PadTurnWords.NotNow : plan.Order == PadTurnOrder.Act ? null : PadTurnWords.Word(plan, default, nearer: false, run: true).Text;

    /// <summary>The points it takes, and the fatigue in place of those that are missing; empty when it takes nothing.</summary>
    public string Takes => !InRound || Plan is not { BlowCost: > 0 } plan ? string.Empty : PadTurnWords.Points(plan.BlowCost) + (plan.ExertsAt is null ? string.Empty : ", " + PadTurnWords.Exertion(plan));

    /// <summary>The same for the plate of a target.</summary>
    public IReadOnlyList<(string Text, string Detail)> Lines => InRound && Plan is { } plan ? PadTurnWords.Lines(plan, null) : [];
}

/// <summary>What the turn knows of the orders of a target's menu before one is given: each has a plan with its own points. An order that takes points and has no plan is not taken, since its way might be too long.</summary>
/// <param name="Act">The plan of A.</param>
/// <param name="Attack">The plan of the menu's own attack, on somebody A does not strike, or on a thing the weapon reaches from here.</param>
/// <param name="Lock">The plan of the lockpicks.</param>
/// <param name="Pocket">The plan of one theft.</param>
/// <param name="Trap">The plan of the disarming.</param>
public readonly record struct PadTurnMenu(PadTurnPlan? Act, PadTurnPlan? Attack = null, PadTurnPlan? Lock = null, PadTurnPlan? Pocket = null, PadTurnPlan? Trap = null)
{
    /// <summary>The plan of an order; null for one that has none.</summary>
    public PadTurnPlan? PlanOf(PadTargetOrder order) => order switch
    {
        PadTargetOrder.Act => Act, PadTargetOrder.Attack => Attack, PadTargetOrder.PickLock or PadTargetOrder.PickLockMyself => Lock, PadTargetOrder.PickPocket => Pocket,
        PadTargetOrder.Disarm or PadTargetOrder.DisarmMyself => Trap,
        // Without walking up it is what A does, as long as that needs no way.
        PadTargetOrder.FromHere when Act is { Way.Length: 0 } => Act, _ => null,
    };

    /// <summary>Why the order is not given now; null when it may be. To look, to draw a thing nearer and to order a companion take nothing.</summary>
    public string? Refuses(PadTargetOrder order) => PlanOf(order) switch
    {
        { Order: PadTurnOrder.Act } => null,
        { Order: PadTurnOrder.Nearer } => PadTurnWords.TooFar + (order == PadTargetOrder.Act ? ", A goes nearer" : string.Empty),
        { End: PadTurnEnd.OutOfPoints or PadTurnEnd.KnockedOut } => PadTurnWords.FewPoints,
        null when order is PadTargetOrder.Look or PadTargetOrder.Pull or PadTargetOrder.FromHere or PadTargetOrder.Orders => null,
        null when order == PadTargetOrder.Attack => PadTurnWords.GoFirst,
        _ => PadTurnWords.NotNow,
    };
}

/// <summary>A part of the ground as cells around one, for a single shape: its rows of cells and the line around it. X and Y are those of the chart; a cell's corners lie half a cell from its middle.</summary>
public sealed class PadGroundArea
{
    public PadGroundArea(IEnumerable<(int X, int Y)> cells)
    {
        ArgumentNullException.ThrowIfNull(cells);
        var set = cells.ToHashSet();
        Count = set.Count;
        List<(int, int, int)> rows = [];
        List<(double, double, double, double)> edges = [];
        foreach (var (x, y) in set.OrderBy(cell => cell.Y).ThenBy(cell => cell.X))
        {
            if (rows is [.., var (row, from, to)] && row == y && to == x - 1) rows[^1] = (y, from, x); else rows.Add((y, x, x));
            if (!set.Contains((x - 1, y))) edges.Add((x - .5, y - .5, x - .5, y + .5));
            if (!set.Contains((x + 1, y))) edges.Add((x + .5, y - .5, x + .5, y + .5));
            if (!set.Contains((x, y - 1))) edges.Add((x - .5, y - .5, x + .5, y - .5));
            if (!set.Contains((x, y + 1))) edges.Add((x - .5, y + .5, x + .5, y + .5));
        }
        (Rows, Edges) = (rows, edges);
    }

    public int Count { get; }
    public IReadOnlyList<(int Y, int From, int To)> Rows { get; }
    public IReadOnlyList<(double X1, double Y1, double X2, double Y2)> Edges { get; }

    /// <summary>Where a point of the chart lies when the cell (0, 0) is the rhomb in the box.</summary>
    public static (double X, double Y) At(PadBox origin, double x, double y) => (origin.CentreX + (y - x) * origin.Width / 2, origin.CentreY + (x + y) * origin.Height / 2);
}
