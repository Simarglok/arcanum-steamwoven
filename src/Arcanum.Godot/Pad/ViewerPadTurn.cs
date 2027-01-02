using System.Diagnostics;
using Arcanum.Data.Area;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Pad;
using Arcanum.Session.Launcher;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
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
    /// <summary>The world takes a click on the ground now.</summary>
    bool MayWalk { get; }
    /// <summary>A new order replaces the walk to a door and the attack.</summary>
    void EndOrders(string why);
    void Walk(WalkRequest walk);
    /// <summary>The weapon in hand is one that is thrown.</summary>
    bool ThrowsWeapon { get; }
    /// <summary>How the player wants the marks of a fight to look.</summary>
    FightMarksChoice FightMarks { get; }
    /// <summary>The game lets the hero leave combat mode now.</summary>
    bool MayLeaveCombat { get; }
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
    private (object Session, (long X, long Y) Hero, int Points, long Turn, bool Walks, int? Blow)? _reachFor;
    private double _plannedAt, _now, _goesUntil;
    private bool _mayLeave;
    // How long others had the turn in this fight: by that their lights run.
    private double _others;
    // The points the hero began his turn with, as far as they were seen.
    private (long Turn, int Most) _own;
    private PadTurn? _turn;
    private PadTurnSearch? _search;
    // The last one that was found: it stands while another is searched for the same place in the same turn.
    private PadFightReach? _reach;
    // The cells the search found, and how many of them were looked at for a roof.
    private CellCoord[]? _found;
    private int _looked;
    private Dictionary<CellCoord, PadFightCell> _shaded = [];

    internal PadTurnChoice Choice => _made ??= new(this);

    public PadTurnView? View { get; private set; }
    public PadTurnLamps? Lamps { get; private set; }

    /// <summary>A round runs, whoever acts.</summary>
    public bool InRound => client.Combat.InRound;

    /// <summary>The hero has the turn and does nothing else: the pad may order.</summary>
    public bool Acts => InRound && !client.Combat.AnotherHasTheTurn && client.Combat.HeroIdle && !game.PressHeld;

    /// <summary>What a throw takes of the hero's turn: he throws from where he stands.</summary>
    public PadTurnFromHere Throw => InRound && scene.Session is { } session ? FromHere(session.QueryHeroThrowCost()) : default;

    /// <summary>What an act without a step takes of the hero's turn.</summary>
    internal PadTurnFromHere FromHere(int cost) => InRound ? new(true, client.PlanTurn(world.Unseen).Here(cost)) : default;

    /// <summary>The plan of an act as it may be told, in the hero's turn of a round; else null.</summary>
    internal PadTurnPlan? Told(Func<PadTurn, AreaObjectPress, PadTurnPlan?> ask)
    {
        if (!InRound) return null;
        var turn = client.PlanTurn(world.Unseen);
        return ask(turn, client.ObjectPress) is { } plan ? turn.AsSeen(plan, again => ask(again, client.ObjectPress)) : null;
    }

    /// <summary>What the turn knows of the orders of a thing's menu.</summary>
    /// <param name="asSeen">The plans as they may be told, else those the hero goes by.</param>
    internal PadTurnMenu MenuOf(PadNearThing thing, bool asSeen)
    {
        if (_turn is not { } turn || world.Meant is not { Answer: var answer } meant || meant.Thing.Key != thing.Key) return default;
        var (press, key, combat) = (client.ObjectPress, thing.Key, client.Combat);
        PadTurnPlan? Told(Func<PadTurn, PadTurnPlan?> ask) => ask(turn) is { } plan ? asSeen ? turn.AsSeen(plan, ask) : plan : null;
        PadTurnPlan? Attack(PadTurn turn)
        {
            // A refused press, as on a companion, is an attack too, but the menu has one of its own.
            if (answer is { Branch: ObjectPressBranch.Attack, Goal: not HeroClickGoal.None }) return null;
            var own = press.WouldAttack(key, ViewerPadTargetMenu.AttackKeys);
            if (press.StruckBy(key) is { } struck) return turn.Strike(struck, defaultThrow: own.Throws);
            // The walk up to a thing that is broken has no plan, so it is attacked from where he stands.
            return !press.FromHere(key, ViewerPadTargetMenu.AttackKeys) ? null
                : (own.Throws ? scene.Session!.QueryHeroThrowCost() : combat.OrderCost(AreaHoverAction.Attack, client.RowOf(key), null, client.AlwaysRun, walks: false)) is { } cost ? turn.Here(cost) : null;
        }
        return new(asSeen ? Choice.Drawn : Choice.True, Told(Attack), Told(client.LockOf(key) is { } name ? turn => turn.UseSkill(name) : _ => null), Told(turn => turn.Steal(key)),
            client.KnownTrapOf(key) is null ? null : turn.Here(TurnBasedRules.UseSkillCost));
    }

    /// <summary>What an entry of the menu does whose way is not free as it was told.</summary>
    internal void GoNearer(PadTurnMenu told, PadTargetOrder order)
    {
        if (_turn is { } turn && told.Refuses(order) is null && told.PlanOf(order) is { } plan) Choice.GoNearer(turn, plan);
    }

    /// <summary>How many cells are shaded; -1 while the search goes on.</summary>
    internal int ReachForSelfTest => _search is null && _reach is { } reach ? reach.Cells.Count : -1;

    /// <summary>One frame of the world, after its target was read and before it is drawn.</summary>
    public void Update(bool plays, double now)
    {
        var passed = Math.Clamp(now - _now, 0, .1);
        _now = now;
        Light(passed);
        if (!plays || !Acts || scene.Session is not { } session || session.QueryCombatRound() is not { } round || game.ActorCell() is not { } hero) { Rest(); return; }
        if (world.Meant is { } meant)
        {
            var fell = meant.Thing.Dead && _living == meant.Thing.Key;
            _living = meant.Thing.Dead ? null : meant.Thing.Key;
            if (fell) { world.Drop(); return; }
        }
        if (Choice.Marker is not null && (world.Target is not null || Choice.Marker == hero)) Choice.Marker = null;
        if (now < _goesUntil && world.Target is { Body: var body } && AwayFrom(Roomy, body) is var way && way != default) client.MoveView(world.Ground(way) * (float)Math.Min(1, passed * 12));
        _turn ??= client.PlanTurn(world.Unseen);
        var stamp = (session, hero, round.ActionPoints, round.Turn, Choice.Marker, world.Meant?.Thing.Key, world.Meant?.Answer ?? default, Choice.Part, Choice.Walks);
        if (_plannedFor != stamp || Math.Abs(now - _plannedAt) >= AskAgain) { (_plannedFor, _plannedAt, _mayLeave) = (stamp, now, client.MayLeaveCombat); Choice.Plan(_turn); }
        Search((session, hero, round.ActionPoints, round.Turn, Choice.Walks, _turn.BlowCost(client.ThrowsWeapon)));
        Show(round.ActionPoints, hero);
        Lamps = new(round.ActionPoints, View!.Takes) { Way = View.Way, Act = View.Act, Most = _own.Most };
    }

    private void Light(double passed)
    {
        if (!InRound || scene.Session is not { } session || session.QueryCombatRound() is not { } round) { (Lamps, _others, _own) = (null, 0, default); return; }
        if (!round.Actor.IsHero) _others += passed;
        if (round.Actor.IsHero) _own = (round.SubturnStarts, _own.Turn == round.SubturnStarts ? Math.Max(_own.Most, round.ActionPoints) : round.ActionPoints);
        // Only whole motion has running lights.
        var step = client.FightMarks.Motion == FightMarksMotion.Full ? (int)(_others * 1000 / ActionPointRules.CueStepMs) : 0;
        Lamps = (round.Actor.IsHero ? new(round.ActionPoints, 0) : new PadTurnLamps(0, 0, step)) with { Most = _own.Most };
    }

    /// <summary>The map is left: nothing of it is held.</summary>
    public void Clear() { Rest(); Lamps = null; Choice.Clear(); _living = null; _marks?.Clear(); }

    // The marker does not outlast the hero's own act: it begins with him again.
    private void Rest()
    {
        if (_turn is null) return;
        (View, _plannedFor, _reachFor, _turn, _search, _reach, Choice.Marker) = (null, null, null, null, null, null, null);
        _foes.Clear();
    }

    private void Search((object Session, (long X, long Y) Hero, int Points, long Turn, bool Walks, int? Blow) stamp)
    {
        if (_reachFor != stamp)
        {
            // Another gait or blow, or points spent where he stands, change the shade cell by cell; only from another place it begins anew.
            if (_reachFor is not { } was || (was.Session, was.Hero, was.Turn) != (stamp.Session, stamp.Hero, stamp.Turn)) _reach = null;
            (_reachFor, _search, _found) = (stamp, _turn!.BeginReach(), null);
        }
        if (_search is not { } search) return;
        var began = Stopwatch.GetTimestamp();
        bool More() => Stopwatch.GetElapsedTime(began).TotalMilliseconds < ReachMilliseconds;
        if (!search.Go(More)) return;
        var origin = world.ChartCell(stamp.Hero);
        var costs = stamp.Walks ? search.Found.Walking : search.Found.Running;
        if (_found is null) (_found, _looked, _shaded) = ([.. costs.Keys.Append(origin)], 0, []);
        // The ground under a closed roof is not shaded: the player sees none.
        for (; _looked < _found.Length && More(); _looked++)
            if (_found[_looked] is var cell && !world.UnderRoof(cell))
            {
                var cost = costs.GetValueOrDefault(cell); // his own cell takes nothing
                _shaded[cell] = new(cost, stamp.Blow is { } blow && cost + blow <= stamp.Points);
            }
        if (_looked == _found.Length) (_reach, _search) = (new(origin, _shaded), null);
    }

    // The way with the hero's own cell before it, and the cell that is meant where no way leads to it.
    private PadFightWay? WayOf(PadTurnPlan? plan, CellCoord hero, int paid)
    {
        CellCoord? marker = Choice.Marker is { } cell ? world.ChartCell(cell) : null;
        CellCoord[] way = [hero, .. plan?.Way ?? []];
        return way.Length == 1 && marker is null ? null : new(way, Math.Min(paid, way.Length - 1), marker == way[^1] ? null : marker);
    }

    private PadFightDrawer? _marks;

    /// <summary>Draws the marks of the fight on the ground, each frame that the pad's own picture stands there; else they are gone at once.</summary>
    internal void ShowMarks(bool shows, double now)
    {
        if (!shows || game.WorldCanvas is not { } canvas) { _marks?.Clear(); return; }
        if (_marks is null) { if (View is null) return; canvas.GroundMarks = _marks = new(); }
        _marks.Show(View?.Marks, client.FightMarks, PadKitFiles.Theme, ViewerPadWorld.Middle, now * 1000);
    }

    /// <summary>The map goes on in another window, whose chart has other numbers for the same cells: all is asked again, and the marker stays.</summary>
    internal void WindowMoved()
    {
        var marker = Choice.Marker;
        Rest();
        Choice.Marker = marker;
        _marks?.Clear();
    }

    internal PadFightDrawer? MarksForSelfTest => _marks;

    private void Show(int points, (long X, long Y) hero)
    {
        var (plan, attacks) = (Choice.Drawn, world.Meant is { Answer.Branch: ObjectPressBranch.Attack } && world.Word.Acts);
        var aims = attacks && world.Meant is { Answer.Throws: false };
        // Where the true way is longer than the drawn one, nothing says so.
        var last = plan is { Order: PadTurnOrder.Nearer } && Choice.Nearer is { } nearer ? plan.Way.IndexOf(nearer) + 1 : (int?)null;
        var ground = world.GroundBox(Choice.Marker ?? hero);
        IReadOnlyList<(string, string)> lines = plan is null ? [] : PadTurnWords.Lines(plan, aims ? Choice.Part : null);
        // The plan tells the chance of the aimed blow from where it is struck, the hover window that of this place: then only the plan's stands.
        var target = world.Target is { } thing ? thing with { Lines = [.. lines, .. thing.Lines.Where(line => lines.All(own => own.Item1 != line.Text))] } : new PadWorldTarget(default, string.Empty, lines, ground, ground);
        var takes = last is not null ? Choice.NearerTakes : plan is null ? 0 : plan.WayCost + plan.BlowCost;
        View = new(points, Choice.Word, target)
        {
            OnGround = world.Target is null, AtHero = world.Target is null && Choice.Marker is null, Takes = takes,
            Way = last is not null ? takes : plan?.WayCost ?? 0, Act = !attacks ? "Use" : !aims ? "Throw" : scene.Session?.QueryHeroAttack() is { RangedSkill: true } ? "Shoot" : "Strike",
            Marks = new()
            {
                Reach = _reach, Way = WayOf(plan, world.ChartCell(hero), last ?? plan?.Walked ?? 0), Points = new(points, Math.Min(points, takes)),
                Target = world.Meant is { } meant ? new(meant.Thing.Name, world.ChartCell(meant.Thing.Cell), attacks, PadChance.Text(plan?.Chance)) : null,
            },
            Foes = Foes().Any(foe => foe.Key != world.Target?.Key), Aims = aims, MayLeave = _mayLeave, Attacks = attacks && Choice.MayAct && Choice.Word.Acts,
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
        else { world.Drop(); (Choice.Marker, _living) = (cell, null); }
    }

    public bool PointAt(double x, double y)
    {
        if (!Acts || game.ActorCell() is not { } hero) return false;
        var seen = world.SeenAt(x, y);
        if (seen.Select(key => world.Things.FirstOrDefault(thing => thing.Key == key)).FirstOrDefault(thing => thing.Name is not null && world.TakesPress(thing)) is { Name: not null } found)
        {
            if (world.Meant?.Thing.Key == found.Key) return true;
            world.Choose(found, hero);
            Choice.Marker = null;
            return false;
        }
        if (world.CellAt(x, y) is not { } cell || !world.InView(cell)) return false;
        if (world.Target is null && Choice.Marker == cell) return true;
        Drop();
        if (cell != hero) Choice.Marker = cell;
        return false;
    }

    public void Aim(int by) => Choice.Aim(by);
    public void SwitchGait() => Choice.SwitchGait();
    public void Drop() { world.Drop(); (Choice.Marker, _living) = (null, null); }
    public void EndTurn() { if (Acts) client.Combat.EndSubturn(); }

    public void Press()
    {
        if (!Acts || _turn is null) return;
        _plannedFor = null;
        if (Choice.Press(_turn) && Choice.True is { } plan) Godot.GD.Print($"Pad turn: {Choice.Word.Text}, {plan.Order}, {plan.Way.Length} cells for {plan.WayCost} and {plan.BlowCost} of {plan.Points} points");
    }

    // What the choice asks.
    PadTurnMeant? IPadTurnWorld.Meant => world.Meant is not { } meant ? null
        : new(meant.Answer.Branch == ObjectPressBranch.Attack && client.ObjectPress.StruckBy(meant.Thing.Key) is { } struck ? struck : meant.Thing.Key, meant.Thing.Cell, meant.Answer, client.ObjectPress.NameOf(meant.Thing.Key, meant.Answer.Branch), world.Word);
    CellCoord IPadTurnWorld.Chart((long X, long Y) cell) => world.ChartCell(cell);
    // What a click on the ground does, with the gait the player chose for the turn.
    void IPadTurnWorld.WalkTo(CellCoord cell, bool run) => WalkTo(cell, run);

    /// <summary>What a click on the ground does.</summary>
    /// <param name="run">The gait; null: as the click chooses it.</param>
    internal void WalkTo(CellCoord cell, bool? run)
    {
        if (!client.MayWalk) return;
        client.EndOrders("the pad ordered a walk");
        client.Walk(new WalkRequest(cell, Ctrl: false, Runs: run));
    }
    void IPadTurnWorld.PressMeant() => world.Press(PadTargetOrder.Act);
}
