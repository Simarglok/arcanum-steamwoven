using System.Diagnostics;
using Arcanum.Data.Area;
using Arcanum.Presentation.Pad;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

/// <summary>What <see cref="ViewerPadTurn"/> asks of the client besides what the world of the pad and the menu of a target ask.</summary>
internal interface IViewerPadTurnPort : IViewerPadTargetMenuPort
{
    /// <summary>The plan of the hero's turn over the running game.</summary>
    /// <param name="unseen">The creatures the player does not see.</param>
    PadTurn PlanTurn(Func<IReadOnlyCollection<(AreaObjectKey, CellCoord)>> unseen);
    /// <summary>Moves the view by so much of the world, as far as its bounds let it.</summary>
    void MoveView(Godot.Vector2 by);
    /// <summary>What a click on the ground does, with the gait the player chose for the turn.</summary>
    void WalkTo(CellCoord cell, bool run);
}

/// <summary>
/// The hero's turn of a round in the client: the chosen foe is the target of <see cref="ViewerPadWorld"/>, what A does is <see cref="PadTurnChoice"/>'s, and here stands when it is asked anew and where it is drawn. The reach is asked once for
/// a place and its points, some milliseconds a frame.
/// </summary>
internal sealed class ViewerPadTurn(ViewerScene scene, IViewerPadTurnPort client, IViewerPadWorldPort game, ViewerPadWorld world) : IPadTurnPort, IPadTurnWorld
{
    // Where the game changed without a sign the plan can go by, it is asked again after so many seconds.
    private const double AskAgain = .25;
    // What the search for the reach may take of a frame.
    private const double ReachMilliseconds = 3;
    // The view goes to a foe that was chosen for so many seconds.
    private const double GoesFor = .5;
    // A foe in here leaves room for its plate beside the HUD.
    private static readonly PadBox Roomy = new(470, 330, 980, 400);

    // Whether somebody is a foe may ask a script of theirs, so it is asked once in a turn.
    private readonly Dictionary<AreaObjectKey, bool> _foes = [];
    private PadTurnChoice? _made;
    // The one who is meant, as long as he lives: his body is not meant with him.
    private AreaObjectKey? _living;
    private (object, (long, long), int, long, (long, long)?, AreaObjectKey?, ObjectPressAnswer, HitLocation, bool)? _plannedFor;
    private (object, (long, long), int, long, bool)? _reachFor;
    private double _plannedAt, _now, _goesUntil;
    private PadTurn? _turn;
    private PadTurnSearch? _search;
    private PadGroundArea? _reach;

    internal PadTurnChoice Choice => _made ??= new(this);

    public PadTurnView? View { get; private set; }

    /// <summary>A round runs, whoever acts.</summary>
    public bool InRound => client.Combat.InRound;

    /// <summary>The hero has the turn and does nothing else: the pad may order.</summary>
    public bool Acts => InRound && !client.Combat.AnotherHasTheTurn && client.Combat.HeroIdle && !game.PressHeld;

    /// <summary>The plan has a chance of its own.</summary>
    public bool TellsChance => Choice.Drawn?.Chance?.Chance is not null;

    /// <summary>The plan of the press on a thing; null for another than the one that is meant.</summary>
    public PadTurnPlan? PlanOf(AreaObjectKey key) => world.Meant?.Thing.Key == key ? Choice.Drawn : null;

    /// <summary>How many cells are shaded; -1 while the search goes on.</summary>
    internal int ReachForSelfTest => _search is { Done: true } ? _reach?.Count ?? 0 : -1;

    /// <summary>One frame of the world, after its target was read and before it is drawn.</summary>
    public void Update(bool plays, double now)
    {
        var passed = Math.Clamp(now - _now, 0, .1);
        _now = now;
        if (!plays || !Acts || scene.Session is not { } session || session.QueryCombatRound() is not { } round || game.ActorCell() is not { } hero) { Rest(); return; }
        if (world.Meant is { } meant)
        {
            if (!meant.Thing.Dead) _living = meant.Thing.Key;
            else if (_living == meant.Thing.Key) { _living = null; world.Drop(); return; }
        }
        if (Choice.Marker is not null && (world.Target is not null || Choice.Marker == hero)) Choice.Marker = null;
        if (now < _goesUntil && world.Target is { Body: var body } && AwayFrom(Roomy, body) is var way && way != default) client.MoveView(world.Ground(way) * (float)Math.Min(1, passed * 12));
        _turn ??= client.PlanTurn(world.Unseen);
        var stamp = (session, hero, round.ActionPoints, round.Turn, Choice.Marker, world.Meant?.Thing.Key, world.Meant?.Answer ?? default, Choice.Part, Choice.Walks);
        if (_plannedFor != stamp || Math.Abs(now - _plannedAt) >= AskAgain) { (_plannedFor, _plannedAt) = (stamp, now); Choice.Plan(_turn); }
        Search((session, hero, round.ActionPoints, round.Turn, Choice.Walks));
        Show(round.ActionPoints, hero);
    }

    /// <summary>The map is left: nothing of it is held.</summary>
    public void Clear() { Rest(); Choice.Clear(); _living = null; }

    // The marker does not outlast the hero's own act: it begins with him again.
    private void Rest()
    {
        if (_turn is null) return;
        (View, _plannedFor, _reachFor, _turn, _search, _reach, Choice.Marker) = (null, null, null, null, null, null, null);
        _foes.Clear();
    }

    private void Search((object, (long X, long Y) Hero, int, long, bool Walks) stamp)
    {
        if (_reachFor != stamp) (_reachFor, _search, _reach) = (stamp, _turn!.BeginReach(), null);
        if (_search is not { Done: false } search) return;
        var began = Stopwatch.GetTimestamp();
        search.Go(() => Stopwatch.GetElapsedTime(began).TotalMilliseconds < ReachMilliseconds);
        var origin = world.ChartCell(stamp.Hero);
        // The ground under a closed roof is not shaded: the player sees none.
        _reach = new((stamp.Walks ? search.Found.Walking : search.Found.Running).Keys.Append(origin).Where(cell => !world.UnderRoof(cell)).Select(cell => (cell.X - origin.X, cell.Y - origin.Y)));
    }

    private void Show(int points, (long X, long Y) hero)
    {
        var (plan, attacks) = (Choice.Drawn, world.Meant is { Answer.Branch: ObjectPressBranch.Attack } && world.Word.Acts);
        var aims = attacks && world.Meant is { Answer.Throws: false };
        // Where the true way is longer than the drawn one, nothing says so.
        var last = plan is { Order: PadTurnOrder.Nearer } && Choice.Nearer is { } nearer ? plan.Way.IndexOf(nearer) + 1 : (int?)null;
        var ground = world.GroundBox(Choice.Marker ?? hero);
        IReadOnlyList<(string, string)> lines = plan is null ? [] : PadTurnWords.Lines(plan, aims ? Choice.Part : null);
        var target = world.Target is { } thing ? thing with { Lines = [.. lines, .. thing.Lines] } : new PadWorldTarget(default, string.Empty, lines, ground, ground);
        View = new(points, Choice.Word, target)
        {
            OnGround = world.Target is null, AtHero = world.Target is null && Choice.Marker is null, Hero = world.GroundBox(hero), Reach = _reach,
            // Smaller than the cells, so that they are told apart.
            Way = plan is null ? [] : [.. plan.Way.Select((cell, i) => (world.GroundBoxOf(cell, .6), i < (last ?? plan.Walked)))],
            Takes = Math.Min(points, last is not null ? Choice.NearerTakes : plan is null ? 0 : plan.WayCost + plan.BlowCost),
            Foes = Foes().Any(foe => foe.Key != world.Target?.Key), Aims = aims, Attacks = attacks && Choice.MayAct && Choice.Word.Acts,
        };
    }

    // How far the middle of a box is from another one.
    private static (double X, double Y) AwayFrom(PadBox room, PadBox box) =>
        (box.CentreX - Math.Clamp(box.CentreX, room.X, room.Right), box.CentreY - Math.Clamp(box.CentreY, room.Y, room.Bottom));

    private IEnumerable<PadNearThing> Foes() => world.Things.Where(thing => thing is { Kind: PadNearKind.Person, Dead: false, Follower: false } && IsFoe(thing.Key));

    private bool IsFoe(AreaObjectKey key) => _foes.TryGetValue(key, out var foe) ? foe : _foes[key] = game.IsFoe(key);

    public void StepFoe(int by)
    {
        if (!Acts || game.ActorCell() is not { } hero || Foes().ToArray() is not { Length: > 0 } foes) return;
        var at = Array.FindIndex(foes, foe => foe.Key == world.Target?.Key);
        _goesUntil = _now + GoesFor;
        world.Choose(foes[at < 0 ? by > 0 ? 0 : foes.Length - 1 : (at + by + foes.Length) % foes.Length], hero);
        Choice.Marker = null;
    }

    public void MoveMarker(NeighborDirection to)
    {
        if (!Acts || game.ActorCell() is not { } hero) return;
        var (from, (x, y)) = (world.Meant?.Thing.Cell ?? Choice.Marker ?? hero, PadTarget.Vector(to));
        var cell = (X: from.X + x, Y: from.Y + y);
        // It stays in the view; one that the view was moved away from comes back.
        if (!world.InView(cell) && world.AwayFromView(cell) >= world.AwayFromView(from)) return;
        // Who stands there comes before what lies there.
        PadNearThing[] things = [.. world.Things.Where(thing => thing.Cell == cell).OrderBy(thing => thing is { Kind: PadNearKind.Person, Dead: false } ? 0 : 1)];
        if (things.FirstOrDefault(world.TakesPress) is { Name: not null } thing) { world.Choose(thing, hero); Choice.Marker = null; }
        else { world.Drop(); Choice.Marker = cell; }
    }

    public void Aim(int by) => Choice.Aim(by);
    public void SwitchGait() => Choice.SwitchGait();
    public void Drop() { world.Drop(); Choice.Marker = null; }
    public void EndTurn() { if (Acts) client.Combat.EndSubturn(); }

    public void Press()
    {
        if (!Acts || _turn is null) return;
        _plannedFor = null;
        if (Choice.Press(_turn) && Choice.True is { } plan) Godot.GD.Print($"Pad turn: {Choice.Word.Text}, {plan.Order}, {plan.Way.Length} cells for {plan.WayCost} and {plan.BlowCost} of {plan.Points} points");
    }

    // What the choice asks.
    PadTurnMeant? IPadTurnWorld.Meant => world.Meant is not { } meant ? null
        : new(meant.Thing.Key, meant.Thing.Cell, meant.Answer, client.ObjectPress.NameOf(meant.Thing.Key, meant.Answer.Branch), world.Word);
    CellCoord IPadTurnWorld.Chart((long X, long Y) cell) => world.ChartCell(cell);
    void IPadTurnWorld.WalkTo(CellCoord cell, bool run) => client.WalkTo(cell, run);
    void IPadTurnWorld.PressMeant() => world.Press(PadTargetOrder.Act);
}
