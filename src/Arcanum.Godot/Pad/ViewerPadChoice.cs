using Arcanum.Data.Area;
using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Arcanum.Simulation.Movement;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

/// <summary>
/// The choice of a target in the client: what is meant now, where it is drawn, and the press. What fits, the chance and the warnings are <see cref="ViewerPadChoiceAsks"/>'s, who asks what the mouse's press asks.
/// </summary>
internal sealed class ViewerPadChoice(ViewerPadChoiceAsks asks, ViewerPadWorld world, ViewerPadTurn turn) : IPadChoicePort
{
    // What fits, and what is told of the meant one, is asked anew after so many seconds; a press and a step ask at once.
    private const double ListAgain = .25, TellAgain = .15;

    private readonly PadNear _near = new();
    private readonly PadChoice _choice = new();
    // Whether somebody is a foe may ask a script of theirs, so it is asked once until a press, a cast that ended or the combat mode may have changed it.
    private readonly Dictionary<AreaObjectKey, bool> _foes = [];
    private (bool, bool) _foesFor;
    private ViewerPadChoiceOpen? _open;
    private (long X, long Y) _hero;
    private double _now, _listedAt, _toldAt;
    private (PadChoiceAim Aim, ulong Mask)? _toldFor;
    private IReadOnlyList<(string, string)> _told = [];
    // What a throw takes of the turn, asked with what is told.
    private PadTurnFromHere _takes;

    public PadChoiceView? View { get; private set; }
    /// <summary>The object that is meant; the hero himself has the key of his body. Null at a cell of the ground.</summary>
    internal AreaObjectKey? Marked => View is { OnGround: false, Target.Key: var key } && _choice.Aim.Thing is not null ? key : null;
    public IReadOnlyList<PadBox> KeepInView => world.KeepInView;
    public PadBox Free => world.Free;
    public IReadOnlyList<PadBox> Hud => world.Hud;
    /// <summary>The points of the hero's turn that what is meant takes.</summary>
    internal int Points { get; private set; }
    /// <summary>What of them is the way, and the word for the rest.</summary>
    internal int Way { get; private set; }
    internal string? Act => _open is not { } open ? null : open.For switch { PadChoiceFor.Spell => "Spell", PadChoiceFor.Throw => "Throw", PadChoiceFor.Attack => "Attack", _ => "Use" };
    public GlyphFamily Family => world.Family;
    public double Measure(string text, double size, bool heavy) => world.Measure(text, size, heavy);
    public PadLook Look => world.Look;

    /// <summary>The game has a choice open over the world.</summary>
    internal bool Opens => asks.Open() is not null;
    /// <summary>A thing on the cursor waits for the place it is thrown at.</summary>
    internal bool Throws => asks.ThingInHand is not null;

    /// <summary>What a thing of the bag as the target takes of the hero's turn; the default outside a round.</summary>
    internal PadTurnFromHere Giving(string item) => turn.InRound && asks.CostOfThing(item) is { } cost ? turn.FromHere(cost) : default;

    internal IReadOnlyList<PadChoiceThing> ThingsForSelfTest => _choice.Things;
    internal PadChoiceAim AimForSelfTest => _choice.Aim;
    internal ViewerPadChoiceOpen? OpenForSelfTest => _open;
    internal ViewerPadChoiceAsks AsksForSelfTest => asks;
    internal void ReadForSelfTest() => List();

    /// <summary>One frame of the world, after it moved and before it is drawn.</summary>
    /// <param name="plays">The choice is on screen and the pad plays by its layers.</param>
    public void Update(bool plays, double now)
    {
        if (!plays || asks.Open() is not { } open || world.SeeForChoice() is not { } hero) { Close(); return; }
        (_now, _hero) = (now, hero);
        if (asks.FoesFor is var foesFor && foesFor != _foesFor) { _foesFor = foesFor; _foes.Clear(); }
        if (!Still()) Begin(open);
        else if (Math.Abs(now - _listedAt) >= ListAgain) List();
        _choice.KeepMark(world.AwayFromView);
        Show(open);
    }

    // The choice that was drawn is open still, with what its cursor takes now. An act can close it, and a key open another, before the next frame is drawn: nothing may be done for that one, nor in the world behind.
    private bool Still()
    {
        if (_open is not { } drawn || asks.Open() is not { } open || open.For != drawn.For || !open.Token.Equals(drawn.Token)) return false;
        _open = open;
        return true;
    }

    /// <summary>The scene goes for another window of the same map: its bodies are held no longer and the next frame lists anew, but who is meant stays.</summary>
    public void WindowMoved()
    {
        _near.Clear();
        (_listedAt, _toldFor) = (double.NegativeInfinity, null);
    }

    internal bool ListsAnewForSelfTest => double.IsNegativeInfinity(_listedAt);

    /// <summary>Nothing of the choice or the map is held.</summary>
    public void Close()
    {
        if (_open is null) return;
        (_open, View, _toldFor, _told, _takes, Points, Way) = (null, null, null, [], default, 0, 0);
        _foes.Clear(); _choice.Clear(); _near.Clear();
    }

    private void Begin(ViewerPadChoiceOpen open)
    {
        _open = open;
        _foes.Clear(); _choice.Clear();
        _toldFor = null;
        Anew(open, Things(open), world.Faced);
    }

    private void Anew(ViewerPadChoiceOpen open, IReadOnlyList<PadChoiceThing> things, AreaObjectKey? faced) =>
        _choice.Open(things, asks.Wanted(open), faced, things.Count > 0 || !ViewerPadChoiceAsks.TakesGround(open) ? null : StartOfMark(open));

    private (long X, long Y) StartOfMark(ViewerPadChoiceOpen open) =>
        PadChoice.StartOfMark(open.For == PadChoiceFor.Walk ? _hero : NearestFoe() ?? _hero, _hero, cell => world.InView(cell) && asks.FitsCell(open, cell));

    private void List() { if (_open is { } open) _choice.Update(Things(open)); }

    private (long X, long Y)? NearestFoe() =>
        _near.Read(world, new(PadNearAsk.WholeView, null, _ => true)).Where(thing => SideOf(thing) == PadChoiceSide.Foe).Select(thing => ((long X, long Y)?)thing.Cell).FirstOrDefault();

    private List<PadChoiceThing> Things(ViewerPadChoiceOpen open)
    {
        _listedAt = _now;
        if (open.For == PadChoiceFor.Walk) return [];
        var spares = asks.Spares(open);
        // One that stands behind something for a moment stays while it is meant.
        var meant = _choice.Aim.Thing?.Key;
        var things = _near.Read(world, new(PadNearAsk.WholeView, spares, key => spares?.Invoke(key) != true && asks.Fits(open, key)))
            .Concat(_near.Covered.Where(thing => thing.Key == meant)).Select(thing => new PadChoiceThing(thing.Key, thing.Name, thing.Cell, thing.Steps, SideOf(thing), thing.Dead)).ToList();
        foreach (var trap in asks.KnownTraps(open))
            if (trap is { WorldX: { } x, WorldY: { } y } && things.All(thing => thing.Key != trap.Key) && world.InView((x, y)))
                things.Add(new(trap.Key, "Trap", (x, y), (int)Math.Min(int.MaxValue, Math.Max(Math.Abs(x - _hero.X), Math.Abs(y - _hero.Y))), PadChoiceSide.Other));
        if (open.For == PadChoiceFor.Trap) things.Sort((a, b) => a.Steps.CompareTo(b.Steps));
        if (asks.FitsHero(open, _hero)) things.Add(new(null, "Myself", _hero, 0, PadChoiceSide.Myself));
        return things;
    }

    private PadChoiceSide SideOf(PadNearThing thing)
    {
        if (thing.Dead) return PadChoiceSide.Other;
        if (thing.Follower) return PadChoiceSide.Friend;
        if (thing.Kind != PadNearKind.Person) return PadChoiceSide.Other;
        if (!_foes.TryGetValue(thing.Key, out var foe)) _foes[thing.Key] = foe = asks.IsFoe(thing.Key);
        return foe ? PadChoiceSide.Foe : PadChoiceSide.Other;
    }

    private void Show(ViewerPadChoiceOpen open)
    {
        var (aim, ground, things) = (_choice.Aim, ViewerPadChoiceAsks.TakesGround(open), _choice.Things.Count);
        PadBox[] area = aim.Cell is { } cell ? Reach(open, aim, cell) : [];
        var target = Target(open, aim);
        // The plate leaves the ground it speaks of free.
        if (target is not null && aim.Mark is not null) target = target with { Body = PadBox.Around(area) };
        var marks = target is null ? null : Marks(open, aim);
        if (marks is not null && target is not null) target = turn.Marks.Dress(target, aim.Thing?.Key ?? TerrainCanvas.ActorSentinel, world.ChartCell(aim.Cell!.Value), world.ChartCell(_hero), marks.Target is not null, aside: true);
        View = new(open.Title, things > 0 ? ground ? "a target, or a place with the left stick" : "a target" : ground ? "a place on the ground" : "nothing fits here",
            asks.AnotherHasTheTurn ? PadTargetWords.NotYourTurn : PadTurnWords.FromHere(_takes, new(ViewerPadChoiceAsks.Word(open.For), true)), target, area)
        {
            Ground = ground, Things = things > 0, Others = things > 1 || things == 1 && aim.Thing is null, OnGround = aim.Mark is not null, SparesParty = asks.SparesParty(open), Marks = marks,
        };
    }

    // In the hero's turn a spell on one creature has a style of its own; a foe it harms keeps that of the target, which steps back.
    private PadFightPicture? Marks(ViewerPadChoiceOpen open, PadChoiceAim aim)
    {
        if (!turn.InRound || asks.AnotherHasTheTurn || aim.Thing is not { } thing || aim.Cell is not { } cell || asks.HelpsOne(open, thing.Key, _hero, cell) is not { } helps) return null;
        var (name, at, from) = (turn.Marks.NameOf(thing.Key ?? TerrainCanvas.ActorSentinel), world.ChartCell(cell), world.ChartCell(_hero));
        return new() { Spell = new(name, at, from, helps), Target = helps || thing.Key is null ? null : new(name, at, Foe: true) { Aside = PadFightAside.Action } };
    }

    private PadWorldTarget? Target(ViewerPadChoiceOpen open, PadChoiceAim aim)
    {
        if (aim.Cell is not { } cell) { (Points, Way) = (0, 0); return null; }
        if (_toldFor != (aim, open.Mask) || Math.Abs(_now - _toldAt) >= TellAgain)
        {
            _takes = TakesOf(open);
            var plan = open.For == PadChoiceFor.Throw ? _takes.Plan : turn.Told((plan, objects) => asks.Plan(open, plan, objects, aim.Thing?.Key, cell));
            (Points, Way) = plan is null ? (0, 0) : (plan.WayCost + plan.BlowCost, plan.WayCost);
            var points = open.For == PadChoiceFor.Throw ? _takes.Lines : plan is null ? [] : PadTurnWords.Warned(plan);
            (_told, _toldFor, _toldAt) = ([.. points, .. asks.Told(open, aim.Thing?.Key, cell, _hero)], (aim, open.Mask), _now);
        }
        if (aim.Thing is { Key: { } key } thing && world.Shown(key, thing.Name, _now) is { } shown)
            return shown with { Lines = PadTurnWords.Joined(_told, shown.Lines, open.For is PadChoiceFor.Spell or PadChoiceFor.Item) };
        return new(aim.Thing is { } known ? known.Key ?? TerrainCanvas.ActorSentinel : default, aim.Thing?.Name ?? string.Empty, _told,
            aim.Thing is { Key: null } ? world.HeroBox(cell) : world.GroundBox(cell), world.RingOn(cell)) { Ringed = aim.Thing is { Key: null } && world.HeroRinged };
    }

    private PadTurnFromHere TakesOf(ViewerPadChoiceOpen open) => open.For == PadChoiceFor.Throw ? turn.Throw : default;

    // A thing alone has only its ring.
    private PadBox[] Reach(ViewerPadChoiceOpen open, PadChoiceAim aim, (long X, long Y) cell)
    {
        var form = asks.Reach(open, _hero, cell);
        if (form.Wall is { } way) return [.. Enumerable.Range(-form.Radius, 2 * form.Radius + 1).Select(i => world.GroundBox((cell.X + i * way.X, cell.Y + i * way.Y)))];
        return form.Radius > 0 || aim.Mark is not null ? [world.GroundBox(cell, form.Radius)] : [];
    }

    public void Step(int by)
    {
        if (!Still()) return;
        List();
        _choice.Step(by);
    }

    public void MoveMark(NeighborDirection to)
    {
        if (Still() && ViewerPadChoiceAsks.TakesGround(_open!)) _choice.MoveMark(PadTarget.Vector(to), _choice.Aim.None ? StartOfMark(_open!) : _hero, world.InView);
    }

    public bool PointAt(double x, double y)
    {
        if (!Still()) return false;
        List();
        var before = _choice.Aim;
        AreaObjectKey?[] seen = [.. world.SeenAt(x, y, asks.Spares(_open!)).Select(key => (AreaObjectKey?)key)];
        var ground = ViewerPadChoiceAsks.TakesGround(_open!);
        // A trap in the ground has no picture: it is meant by its cell, as with the mouse.
        if (seen.Any(_choice.Choose) || _open!.For == PadChoiceFor.Trap && world.CellAt(x, y) is { } on && _choice.ChooseOn(on)) return !world.InRound || Again();
        // The hero has no body among the things: he is where he is drawn, behind everything the pointer finds there. The cells beside him lie under that too, so what can go to the ground asks for a second touch.
        if (world.HeroAt(x, y, _hero) && _choice.Choose(null)) return !world.InRound && !ground || Again();
        if (!ground || world.CellAt(x, y) is not { } cell || !world.InView(cell)) return false;
        _choice.PutMark(cell);
        return before.Mark == cell;

        bool Again() => _choice.Aim.Thing?.Key == before.Thing?.Key && before.Thing is not null;
    }

    public void Press()
    {
        if (!Still()) return;
        // The world may have changed since the frame was drawn; nobody else takes the place of the meant one under the press.
        var meant = _choice.Aim;
        List();
        var now = _choice.Aim;
        if (now.Cell is not { } cell || now.Thing?.Key != meant.Thing?.Key || now.Mark != meant.Mark) return;
        // A throw the points do not pay for would lose the turn.
        if (TakesOf(_open!).Refusal is not null) { _toldFor = null; return; }
        Godot.GD.Print($"Pad choice press: {_open!.For} at {(now.Thing is { } thing ? $"'{thing.Name}' {thing.Key?.SourceIndex}" : $"the cell {cell.X},{cell.Y}")}");
        asks.Press(now.Thing?.Key is { } key ? new(key, null) : new(null, world.ChartCell(cell)));
        _toldFor = null;
        _foes.Clear();
    }

    public void SpareParty(bool on)
    {
        if (!Still()) return;
        asks.SpareParty(on);
        if (!Still()) return;
        List();
        // With nobody meant any more the choice begins anew at the nearest that still fits.
        if (_choice.Aim.None) Anew(_open!, [.. _choice.Things], null);
    }

    public void Leave() => asks.Leave();
}
