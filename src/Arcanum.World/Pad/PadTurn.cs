using System.Collections.Immutable;
using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.Simulation.Skills;

namespace Arcanum.World;

/// <summary>How a planned order of the hero's turn ends.</summary>
public enum PadTurnEnd
{
    /// <summary>He stands on the cell.</summary>
    Arrives,
    /// <summary>He strikes the foe, or does at the thing what he came for.</summary>
    Strikes,
    /// <summary>A step or the blow is refused for its points: his turn is over (<see cref="PadTurnPlan.RefusedAt"/>).</summary>
    OutOfPoints,
    /// <summary>His fatigue runs out before the end and he falls.</summary>
    KnockedOut,
    /// <summary>Something stops him before the end, or no way leads all the way there and he goes as near as he can.</summary>
    Blocked,
    /// <summary>The fast walk of the Original rules is over after one row of cells (<see cref="NavigationRuleProfile.FastWalkIsOneJump"/>).</summary>
    RowOver,
    /// <summary>The jump of a window at the end of a segment of the way ends the order behind it, under the Original rules (<see cref="CombatAnomalyProfile.WindowJumpEndsOrder"/>).</summary>
    WindowOver,
    /// <summary>No way leads there and he takes no step.</summary>
    NoWay,
    /// <summary>The walks to the foe find no clear shot.</summary>
    NoShot,
    /// <summary>The hero cannot strike at all now: the weapon has no attack or is away in flight.</summary>
    CannotStrike,
    /// <summary>A spell holds the hero's feet: he takes no step.</summary>
    Held,
}

/// <summary>What the gamepad orders by a plan: nothing, the walk or the act itself, or a walk only as near as the points pay for.</summary>
public enum PadTurnOrder { Nothing, Walk, Act, Nearer }

/// <summary>What an order of the hero would do in his turn of the round, before it is given. Cells are those of the shown map's chart.</summary>
public sealed record PadTurnPlan(PadTurnEnd End)
{
    /// <summary>The whole way, without the cell the hero stands on, also beyond the points.</summary>
    public ImmutableArray<CellCoord> Way { get; init; } = [];

    /// <summary>How many cells of <see cref="Way"/> he gets to in this turn.</summary>
    public int Walked { get; init; }

    /// <summary>The points of the whole way, with the cells that stop a fast walk of the Original rules: they are paid and not entered.</summary>
    public int WayCost { get; init; }

    /// <summary>The points of the blow or of what he does at a thing, 0 for a walk.</summary>
    public int BlowCost { get; init; }

    public int Points { get; init; }

    /// <summary>The points left after all he gets to do.</summary>
    public int Left { get; init; }

    /// <summary>The payment he makes with fatigue instead of points, as a place in <see cref="Way"/>; null for none. Its length is the blow, or a cell that stops the way there; for an attack that ends <see cref="PadTurnEnd.OutOfPoints"/> the two are not told apart.</summary>
    public int? ExertsAt { get; init; }

    /// <summary>The fatigue that payment takes.</summary>
    public int Exertion { get; init; }

    /// <summary>The payment that is refused and ends his turn, counted as <see cref="ExertsAt"/>; null for none.</summary>
    public int? RefusedAt { get; init; }

    /// <summary>The fatigue the running takes.</summary>
    public int RunFatigue { get; init; }

    /// <summary>He is out of fatigue at the end and falls.</summary>
    public bool KnockedOut { get; init; }

    /// <summary>The chance of the blow from the cell it is struck on; null when nothing is told or the plan does not end with the blow.</summary>
    public SessionActionChance? Chance { get; init; }

    /// <summary>The worst word the rule has for a payment of this order.</summary>
    public ActionPointChargeKind Payment => RefusedAt is not null ? ActionPointChargeKind.Refused : ExertsAt is not null ? ActionPointChargeKind.Overexerted : ActionPointChargeKind.Paid;

    /// <summary>What may be ordered so that no fatigue goes for points on the way and no turn is lost by a way that is too long. The blow itself may still take fatigue, as in the game.</summary>
    public PadTurnOrder Order => End == PadTurnEnd.Strikes && !(ExertsAt < Way.Length) ? PadTurnOrder.Act
        : Way.Length == 0 ? PadTurnOrder.Nothing
        : this is { End: PadTurnEnd.Arrives, Payment: ActionPointChargeKind.Paid, KnockedOut: false } ? PadTurnOrder.Walk : PadTurnOrder.Nearer;
}

/// <summary>The cells the hero can get to with the points he has left, each with their cost, walking and running.</summary>
public sealed record PadTurnReach(IReadOnlyDictionary<CellCoord, int> Walking, IReadOnlyDictionary<CellCoord, int> Running);

/// <summary>The search for the cells of <see cref="PadTurn.Reach"/>, done in parts so that no frame waits for it. It holds as long as the hero stands where he stood with the points he had.</summary>
public sealed class PadTurnSearch
{
    private readonly IEnumerator<bool> _cells;

    internal PadTurnSearch(PadTurnReach found, IEnumerable<bool> cells) => (Found, _cells) = (found, cells.GetEnumerator());

    /// <summary>What is found so far, from the hero outwards.</summary>
    public PadTurnReach Found { get; }
    public bool Done { get; private set; }

    /// <summary>Goes on cell by cell as long as <paramref name="more"/> says so; true when all is found.</summary>
    public bool Go(Func<bool> more)
    {
        ArgumentNullException.ThrowIfNull(more);
        while (!Done && more()) Done = !_cells.MoveNext();
        return Done;
    }
}

/// <summary>
/// The plan of the hero's turn for the gamepad: the way, its points, what is left and the chance of the blow, before anything is done. It has no rule of its own: the way is planned segment by segment
/// by what plans the hero's walk (<see cref="RouteFollower.PlanWalk"/>) and his approach (<see cref="AreaHeroAttackSteps.ApproachCell(AreaGridSession, long, long)"/>), and paid by the rules of the round
/// (<see cref="HeroTurnForecast"/>). It answers for a hero who stands in his own turn, else null. Asking changes nothing.
/// </summary>
/// <remarks>
/// Not foretold: a trap nobody knows, a script on the way, a foe who moves; and after a way a backstab, since the foe may turn or notice him: only a blow from where he stands counts it. The way goes round whatever blocks the hero's own walk, also a creature the player does not see:
/// what is drawn is <see cref="AsSeen"/>.
/// </remarks>
/// <param name="unseen">The creatures the player does not see, with their cells of the chart; null: none.</param>
public sealed class PadTurn(IHeroLive hero, HeroAdapter adapter, IHeroStrikeLive strikes, Func<IReadOnlyCollection<(AreaObjectKey Key, CellCoord Cell)>>? unseen = null)
{
    private readonly record struct Leg(CellCoord To, bool NewSegment, bool Window, bool InRow, bool Refused = false, bool Door = false);

    // The way as the goals of the hero walk it. A refused leg: the cell that stops the row of a fast walk, which is paid before it is tested and not entered.
    private sealed class Route(CellCoord from)
    {
        public readonly List<Leg> Legs = [];
        public CellCoord At = from;
    }

    private readonly Dictionary<(CellCoord From, NeighborDirection Direction), (bool Open, bool Window, bool Shut)> _steps = [];

    // The gait of a skill's walk, the pad's presses having no Ctrl (HeroRequestHost asks the same for the order).
    private bool RunsBySetting => hero.Options().Runs(ctrl: false);

    /// <summary>A walk to <paramref name="cell"/>; null when it is not the hero's turn to act.</summary>
    public PadTurnPlan? Walk(CellCoord cell, bool run)
    {
        if (Begin() is not { } turn) return null;
        var route = new Route(Grid.State.CommittedCell);
        return Price(turn, route, Walk(route, cell, ownWalk: true, stopsAt: null), blow: 0, run);
    }

    /// <summary>
    /// The attack on the creature <paramref name="foe"/> with the weapon in hand, the walk to it included, which runs as after any press on an object. <paramref name="defaultThrow"/>: the weapon in hand is one that is
    /// thrown (<see cref="AreaDefaultThrow.Takes"/>), which is done from where the hero stands and whose chance the throw itself tells (<see cref="ActionChances.Throw"/>). Null when it is not his turn to act or no
    /// living creature is meant.
    /// </summary>
    public PadTurnPlan? Strike(AreaObjectKey foe, HitLocation? aim = null, bool defaultThrow = false)
    {
        if (Begin() is not { } turn || strikes.TargetOf(foe) is not { Dead: false, Build.Combat: not null } target) return null;
        var session = hero.Session!;
        var route = new Route(Grid.State.CommittedCell);
        if (defaultThrow) return Price(turn, route, PadTurnEnd.Strikes, session.QueryHeroThrowCost(), run: true);
        if (AreaHeroAttackSteps.Refusal(session) is not null || session.QueryHeroAttack() is not { } weapon) return new(PadTurnEnd.CannotStrike) { Points = turn.Points, Left = turn.Points };
        var end = Approach(route, target.Row, weapon);
        var plan = Price(turn, route, end, TurnBasedRules.AttackCost(weapon.WeaponSpeed), run: true);
        return plan.End == PadTurnEnd.Strikes ? plan with { Chance = Chance(target, weapon, route, aim) } : plan;
    }

    /// <summary>The points one blow with the weapon in hand takes, as <see cref="Strike"/> counts them; null when the hero cannot strike now.</summary>
    public int? BlowCost(bool defaultThrow) => hero.Session is not { } session ? null : defaultThrow ? session.QueryHeroThrowCost()
        : AreaHeroAttackSteps.Refusal(session) is null && session.QueryHeroAttack() is { } weapon ? TurnBasedRules.AttackCost(weapon.WeaponSpeed) : null;

    /// <summary>What a press on a thing does, the walk to it included: the item is picked up, the door, the chest or the body used. Null when it is not his turn to act or the thing is gone.</summary>
    /// <param name="name">The name the hero's goal knows the thing by (<see cref="AreaObjectPress.NameOf"/>).</param>
    public PadTurnPlan? Use(string name, HeroClickGoal goal)
    {
        if (Begin() is not { } turn || adapter.ObjectTarget(name) is not { } there) return null;
        var route = new Route(Grid.State.CommittedCell);
        // A word with somebody, also with a body that talks, takes no points.
        var (cost, range) = goal switch
        {
            HeroClickGoal.Pickup => (TurnBasedRules.PickUpCost, 0), HeroClickGoal.Talk => (0, AiExecutorRules.HeroTalkApproachRange), _ => (TurnBasedRules.UseObjectCost, there.UseRange),
        };
        return Price(turn, route, adapter.ActsFromHere(goal, name) ? PadTurnEnd.Strikes : WalkBeside(route, name, range), cost, run: true);
    }

    /// <summary>What the lockpicks do at a lock: he walks up beside it, or runs by the always-run rule, and tries, which takes its own points. Null as for <see cref="Use"/>.</summary>
    /// <param name="name">The name the hero's skill goal knows the target by.</param>
    public PadTurnPlan? UseSkill(string name)
    {
        if (Begin() is not { } turn || adapter.ObjectTarget(name) is not { } there) return null;
        var route = new Route(Grid.State.CommittedCell);
        var end = Reaches(route.At, there.Tile, AiExecutorRules.HeroSkillRange, there.Portal) ? PadTurnEnd.Strikes
            : BehindAWall(route, WalkBeside(route, name, AiExecutorRules.HeroSkillRange), there.Tile, there.Portal);
        return Price(turn, route, end, TurnBasedRules.UseSkillCost, RunsBySetting);
    }

    /// <summary>A thing used on somebody, on something or on a place: he walks up beside it first, or uses it from where he stands. Null when it is not his turn to act.</summary>
    public PadTurnPlan? UseItem(AreaItemAimForecast use)
    {
        if (use.WalksTo is not { } there) return Here(use.Cost);
        if (Begin() is not { } turn) return null;
        var (route, range) = (new Route(Grid.State.CommittedCell), AiExecutorRules.HeroItemUseRange);
        var run = use.OnGround ? RunsBySetting && hero.Session?.Rules.Navigation.TileUseWalks != true : !use.Skill || RunsBySetting;
        var end = use.OnGround
            ? AiExecutorRules.Distance(World(route.At), there) <= range ? PadTurnEnd.Strikes : WalkUp(route, adapter.ApproachCell(Grid, there.X, there.Y, range))
            : Reaches(route.At, there, range, use.Portal) ? PadTurnEnd.Strikes : BehindAWall(route, WalkUp(route, adapter.ReachCell(Grid, there.X, there.Y, range, use.Portal)), there, use.Portal);
        return Price(turn, route, end, use.Cost, run);
    }

    // The range test of the hero's skill and item goals (ledger R6350) from a cell of the chart.
    private bool Reaches(CellCoord from, CellCoord there, int range, bool portal) => AiExecutorRules.Distance(World(from), there) <= range && adapter.StepClear(Grid, from, there, portal);

    // Where no cell without a wall is reached the hero walks up all the same, and his order ends there with nothing done.
    private PadTurnEnd BehindAWall(Route route, PadTurnEnd end, CellCoord there, bool portal) =>
        end != PadTurnEnd.Strikes || adapter.StepClear(Grid, route.At, there, portal) ? end : route.Legs.Count == 0 ? PadTurnEnd.NoWay : PadTurnEnd.Blocked;

    /// <summary>One theft from a pocket. To look into it takes no step and no points, but each theft walks up and takes its own.</summary>
    public PadTurnPlan? Steal(AreaObjectKey victim) => strikes.TargetOf(victim) is { } target ? UseSkill(hero.PickPocketTarget(target.Entity)) : null;

    /// <summary>What is done for so many points without a step, such as disarming a trap, which the game does from any distance.</summary>
    public PadTurnPlan? Here(int cost) => Begin() is { } turn ? Price(turn, new Route(Grid.State.CommittedCell), PadTurnEnd.Strikes, cost, run: true) : null;

    // The walk of the hero's goals up to a thing they know by its name.
    private PadTurnEnd WalkBeside(Route route, string name, int range) => WalkUp(route, adapter.ApproachTile(name, range) is { } beside ? Grid.Chart.ToChart(new(beside.X, beside.Y)) : null);

    private PadTurnEnd WalkUp(Route route, CellCoord? beside)
    {
        var end = beside is { } cell ? Walk(route, cell, ownWalk: false, stopsAt: null) : PadTurnEnd.NoWay;
        return end == PadTurnEnd.Arrives ? PadTurnEnd.Strikes : end;
    }

    /// <summary>The farthest cell of a way that an own walk to it reaches for points alone; null when they pay for no step.</summary>
    public CellCoord? Nearer(ImmutableArray<CellCoord> way, bool run)
    {
        // Every step takes a point at least; only a window may be free.
        for (var i = Math.Min(way.Length, hero.Session?.QueryCombatRound()?.ActionPoints + 1 ?? 0) - 1; i >= 0; i--)
            if (Walk(way[i], run) is { Order: PadTurnOrder.Walk }) return way[i];
        return null;
    }

    /// <summary>
    /// The plan as it may be drawn. The true one goes round a creature the player does not see, or ends before it, and would give it away: this is what the same order would be if nobody unseen stood on the map, with its way, its points, its end and its chance.
    /// </summary>
    /// <param name="plan">The true plan, also the answer when nobody is unseen.</param>
    /// <param name="ask">Asks for the same order again.</param>
    public PadTurnPlan AsSeen(PadTurnPlan plan, Func<PadTurn, PadTurnPlan?> ask)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(ask);
        return Seen(() => plan, turn => ask(turn) ?? plan);
    }

    /// <summary>The cell <see cref="Nearer"/> would find if nobody unseen stood on the map, with the points of the walk to it: what is told of a way that is too long. Null as for <see cref="Nearer"/>.</summary>
    public (CellCoord Cell, int Takes)? NearerAsSeen(ImmutableArray<CellCoord> way, bool run)
    {
        return Seen(() => Told(this), Told);

        (CellCoord, int)? Told(PadTurn turn) => turn.Nearer(way, run) is { } cell && turn.Walk(cell, run) is { } walk ? (cell, walk.WayCost) : null;
    }

    private T Seen<T>(Func<T> whole, Func<PadTurn, T> ask)
    {
        if (Hidden() is not { Count: > 0 } hidden || Begin() is null) return whole();
        var grid = Grid;
        grid.PlannedOver = Known(hidden);
        _notThere = hidden.Select(creature => creature.Key).ToHashSet();
        try { return ask(this); }
        finally { grid.PlannedOver = null; _notThere = null; _steps.Clear(); }
    }

    // Who is taken off the map while a plan is asked for as the player sees it.
    private HashSet<AreaObjectKey>? _notThere;

    private AreaLineOfFire? LineOfFire() => strikes.HeroLineOfFire() is { } map ? _notThere is { } gone ? map.Without(gone) : map : null;

    /// <summary>Every cell a walk or a run ends on that the points left pay for, without fatigue in their place. Null when it is not the hero's turn to act.</summary>
    public PadTurnReach? Reach()
    {
        var search = BeginReach();
        search?.Go(() => true);
        return search?.Found;
    }

    /// <summary>The same in parts: all of it takes longer than a frame.</summary>
    public PadTurnSearch? BeginReach()
    {
        if (Begin() is not { } turn) return null;
        Dictionary<CellCoord, int> walking = [], running = [];
        var runs = MayRun(row: false) || Jumps && MayRun(row: true);
        return new(new(walking, runs ? running : walking), Search(turn, walking, runs ? running : null));
    }

    private IEnumerable<bool> Search(HeroTurnForecast turn, Dictionary<CellCoord, int> walking, Dictionary<CellCoord, int>? running)
    {
        if (hero.StepsHeld || hero.Entangled) yield break;
        var start = Grid.State.CommittedCell;
        var hidden = Hidden().Where(creature => Math.Max(Math.Abs(creature.Cell.X - start.X), Math.Abs(creature.Cell.Y - start.Y)) <= turn.Points + 1).ToArray();
        var step = running is null ? TurnBasedRules.WalkStepCost : TurnBasedRules.RunStepCost;
        foreach (var (cell, paid, doors) in Near(turn.Points, step, hidden.Length == 0 ? hero.RouteSource(Grid) : Seen(hidden)))
        {
            if (hidden.Length > 0)
            {
                // The hero's own walk would leave a hole in the shade where somebody stands unseen, so the open steps alone are counted.
                var walk = (paid - doors) / step * TurnBasedRules.WalkStepCost + doors;
                if (walk <= turn.Points) walking.TryAdd(cell, walk);
                running?.TryAdd(cell, paid);
            }
            else
            {
                var route = new Route(start);
                if (Walk(route, cell, ownWalk: true, stopsAt: null) == PadTurnEnd.Arrives)
                {
                    Add(route, cell, walking, false);
                    if (running is not null) Add(route, cell, running, true);
                }
            }
            yield return true;
        }

        void Add(Route route, CellCoord cell, Dictionary<CellCoord, int> cells, bool run)
        {
            if (Price(turn, route, PadTurnEnd.Arrives, 0, run) is { Order: PadTurnOrder.Walk } plan) cells[cell] = plan.WayCost;
        }
    }

    private IReadOnlyCollection<(AreaObjectKey Key, CellCoord Cell)> Hidden() => unseen?.Invoke() ?? [];

    // Who stands on the ground as the player knows it: whoever he does not see is not there.
    private AreaOccupancy Known(IReadOnlyCollection<(AreaObjectKey Key, CellCoord Cell)> hidden) => (Grid.Occupancy?.Invoke() ?? AreaOccupancy.None).Without(hidden);

    private AreaRouteSource Seen(IReadOnlyCollection<(AreaObjectKey Key, CellCoord Cell)> hidden)
    {
        var occupancy = Known(hidden);
        return new(Grid.Snapshot, Grid.Chart, () => occupancy, () => Grid.Portals?.Invoke(), dead: Grid.Dead, knownTraps: Grid.KnownTraps, fires: Grid.Fires, light: Grid.Light);
    }

    private AreaGridSession Grid => hero.Grid!;

    private HeroTurnForecast? Begin()
    {
        _steps.Clear();
        return hero is { Session: { } session, Grid.State.Phase: MovementPhase.Settled, Acting: true, RouteFollowing: false } ? session.QueryHeroTurn() : null;
    }

    private CellCoord World(CellCoord cell) => HeroAdapter.WorldTile(Grid, cell);

    // The cells a way of open steps leads to for these points, the nearest first: no more than that, since the walk may choose a longer way.
    private IEnumerable<(CellCoord Cell, int Paid, int Doors)> Near(int points, int step, AreaRouteSource source)
    {
        var start = Grid.State.CommittedCell;
        var free = hero.Session!.Rules.Combat.WindowJumpIsFree;
        // The points of the way there, and how many of them its shut doors take.
        var costs = new Dictionary<CellCoord, (int Paid, int Doors)> { [start] = (0, 0) };
        var open = new PriorityQueue<CellCoord, int>();
        open.Enqueue(start, 0);
        while (open.TryDequeue(out var cell, out var paid))
        {
            if (paid > costs[cell].Paid) continue;
            var doors = costs[cell].Doors;
            if (cell != start) yield return (cell, paid, doors);
            foreach (var direction in Enum.GetValues<NeighborDirection>())
            {
                if (source.Assess(cell, direction) != RouteStepVerdict.Open) continue;
                var next = RoutePlanner.Neighbor(cell, direction);
                var window = Step(cell, direction).Window;
                // By the ground the player knows, as the step itself.
                var door = adapter.ClosedDoorOn(source, cell, next) is not null ? TurnBasedRules.UseObjectCost : 0;
                var cost = paid + door + (free && window ? 0 : step);
                if (cost > points || costs.TryGetValue(next, out var known) && known.Paid <= cost) continue;
                costs[next] = (cost, doors + door);
                open.Enqueue(next, cost);
            }
        }
    }

    // The attack goal 18 over the hero's steps: the reach test, else a walk to the approach's cell, a few times at most.
    private PadTurnEnd Approach(Route route, AreaObjectRecord foe, SessionHeroAttack weapon)
    {
        var session = hero.Session!;
        var ranged = AreaHeroBlows.RangedPath(weapon);
        var at = strikes.NpcCell(foe);
        bool InReach(CellCoord cell) => AreaHeroAttackSteps.InReach(strikes, session, foe, World(cell), weapon, LineOfFire);
        for (var walks = 0; !InReach(route.At); walks++)
        {
            if (walks == AreaHeroAttackSteps.Approaches) return PadTurnEnd.NoShot;
            if (AreaHeroAttackSteps.ApproachCell(Grid, route.At, at.X, at.Y) is not { } cell || cell == route.At) return walks == 0 ? PadTurnEnd.NoWay : PadTurnEnd.NoShot;
            var end = Walk(route, cell, ownWalk: false, ranged && !session.Rules.Combat.RangedApproachSkipsClearShot ? InReach : null);
            // A walk that something stops lets the attack look again; a row that is over ends only a shooter's attack.
            if (end is PadTurnEnd.NoWay or PadTurnEnd.Held or PadTurnEnd.WindowOver || ranged && route.Legs is [.., { InRow: true }]) return end is PadTurnEnd.Arrives ? PadTurnEnd.RowOver : end;
        }
        return PadTurnEnd.Strikes;
    }

    // The walk goals 3 and 5: a plan, at most a segment of it, and a new plan from there.
    private PadTurnEnd Walk(Route route, CellCoord goal, bool ownWalk, Func<CellCoord, bool>? stopsAt)
    {
        if (route.At == goal) return PadTurnEnd.Arrives;
        if (hero.StepsHeld || hero.Entangled || hero.RouteOf(Grid) is not { } feet) return PadTurnEnd.Held;
        var rules = hero.Session!.Rules.Navigation;
        var jump = Jumps;
        var straight = false;
        while (route.At != goal)
        {
            var found = feet.PlanWalk(route.At, goal, straight);
            if (found.Far)
            {
                var far = FarWalk(route, goal, hero.FastTurnBased, stopsAt);
                if (hero.FastTurnBased && far == PadTurnEnd.Arrives && stopsAt?.Invoke(route.At) != true) continue;
                return far;
            }
            var cells = found.Plan.Cells;
            if (ownWalk && route.Legs.Count == 0 && adapter.ForcesFirstStep)
            {
                var plan = adapter.PlanOwnWalk(World(goal), running: false, straight: false);
                if (plan.Outcome != AiHeroPlanOutcome.Found) return plan.Outcome == AiHeroPlanOutcome.StepRefused ? PadTurnEnd.Blocked : PadTurnEnd.NoWay;
                cells = [.. plan.Steps.Select(step => Grid.Chart.ToChart(new(step.X, step.Y)))];
                straight = plan.Straight;
            }
            else if (found.Plan.Outcome != RouteOutcome.Found) return PadTurnEnd.NoWay;
            else straight = found.Straight;
            var count = Math.Min(cells.Count, AiExecutorRules.SegmentSteps);
            var row = false;
            for (var i = 0; i < count; i++)
            {
                var direction = RoutePlanner.Toward(route.At, cells[i]);
                var (open, window, shut) = Step(route.At, direction);
                var last = i == count - 1;
                var firstOfRow = jump && !window && !row;
                row |= firstOfRow;
                // A planned cell is not tested again for a creature before the segment's last, under the Original rules; a row tests its last cell alone.
                if (!open && (last || straight || !row && !(rules.MiddleStepPassesCritters && hero.RouteSource(Grid).StepPastCritters(route.At, direction).Open))
                    // A row on the straight line goes through no window and no closed door but one before its first cell, which is opened first.
                    || row && straight && !firstOfRow && (window || shut))
                {
                    if (row && !(firstOfRow && shut)) route.Legs.Add(new(cells[i], i == 0, window, true, Refused: true));
                    return PadTurnEnd.Blocked;
                }
                // The doors a row passes behind its first cell are not asked.
                route.Legs.Add(new(cells[i], i == 0, window, row, Door: shut && (!row || firstOfRow)));
                route.At = cells[i];
                if (last && window && !row && hero.Session.Rules.Combat.WindowJumpEndsOrder) return ownWalk && route.At == goal ? PadTurnEnd.Arrives : PadTurnEnd.WindowOver;
                if (!row && stopsAt?.Invoke(route.At) == true) return PadTurnEnd.Arrives;
            }
            if (row) return route.At == goal || !ownWalk ? PadTurnEnd.Arrives : PadTurnEnd.RowOver;
        }
        return PadTurnEnd.Arrives;
    }

    // The far walk of the Steamwoven rules (RouteFollower.SetTarget): a corridor over the whole ground, from waypoint to waypoint. A fast walk takes one segment of it at a time; the ordinary one follows the corridor to its end. Both are stopped like any other walk.
    private PadTurnEnd FarWalk(Route route, CellCoord goal, bool oneSegment, Func<CellCoord, bool>? stopsAt)
    {
        var source = hero.RouteSource(Grid);
        var corridor = RouteCorridor.Plan(source, route.At, goal);
        var begun = route.Legs.Count;
        foreach (var waypoint in corridor.Waypoints)
            while (route.At != waypoint)
            {
                var plan = RoutePlanner.Plan(source, route.At, waypoint);
                if (plan.Outcome != RouteOutcome.Found) plan = RouteCorridor.Plan(source, route.At, waypoint).WalkPlan();
                if (plan is null) return PadTurnEnd.Blocked;
                foreach (var cell in plan.Cells.Take(plan.Segment.Count))
                {
                    var (open, window, shut) = Step(route.At, RoutePlanner.Toward(route.At, cell));
                    if (!open) return PadTurnEnd.Blocked;
                    route.Legs.Add(new(cell, (route.Legs.Count - begun) % RealTimeCombatRules.RunSegmentTiles == 0, window, false, Door: shut));
                    route.At = cell;
                    if (stopsAt?.Invoke(cell) == true) return PadTurnEnd.Arrives;
                }
                if (oneSegment) return PadTurnEnd.Arrives;
            }
        return corridor.Outcome == RouteCorridorOutcome.Found ? PadTurnEnd.Arrives : corridor.Waypoints.Count == 0 ? PadTurnEnd.NoWay : PadTurnEnd.Blocked;
    }

    private (bool Open, bool Window, bool Shut) Step(CellCoord from, NeighborDirection direction)
    {
        if (_steps.TryGetValue((from, direction), out var known)) return known;
        var to = RoutePlanner.Neighbor(from, direction);
        return _steps[(from, direction)] = (Grid.StepOpen(from, to), Grid.JumpsWindow(from, to, direction), adapter.ClosedDoorOn(World(from), World(to)) is not null);
    }

    // The fast walk of the Original rules: a row of cells at once.
    private bool Jumps => hero.Session!.Rules.Navigation.FastWalkIsOneJump && TurnBasedRules.FastTurn(true, true, hero.FastTurnBased, pc: true, inCombatMode: true, attackGoal: false, backingOff: false);

    // Below this load, and prowling only as a master, he runs (the client's StepGait); a row is paid by the order's own gait, which does not ask for the prowling.
    private bool MayRun(bool row)
    {
        var session = hero.Session!;
        return session.QueryHeroCarry() is not { CanRun: false }
            && (row || !session.IsConcealed(SessionCombatant.Hero) || session.QueryHeroSkills() is { } skills && StealthRules.Gait(skills[Skill.Prowling].Training, fatigueLeft: true).CanRun);
    }

    // Every step pays when it starts (0x430FC0) and the blow when the swing does.
    private PadTurnPlan Price(HeroTurnForecast turn, Route route, PadTurnEnd end, int blow, bool run)
    {
        var session = hero.Session!;
        var freeJump = session.Rules.Combat.WindowJumpIsFree;
        var period = AreaAiHost.RunChargePeriod(session, AiSchedulerRules.Pc, 0, 0);
        if (end == PadTurnEnd.NoWay && route.Legs.Count > 0) end = PadTurnEnd.Blocked;
        var plan = new PadTurnPlan(end) { Way = [.. route.Legs.Where(leg => !leg.Refused).Select(leg => leg.To)], Points = turn.Points, BlowCost = blow };
        int cost = 0, walked = 0, at = 0, counted = 0, tired = 0, exertion = 0;
        int? exertsAt = null, refusedAt = null;
        var (steps, rows) = (run && MayRun(row: false), run && MayRun(row: true));
        foreach (var leg in route.Legs)
        {
            var free = freeJump && leg.Window && !leg.InRow;
            // The shut door before the cell is opened first, for the points of a use.
            if (leg.Door)
            {
                cost += TurnBasedRules.UseObjectCost;
                at = walked;
                if (refusedAt is null && turn.Active) Pay(TurnBasedRules.UseObjectCost);
            }
            if (refusedAt is not null || !turn.Active) { cost += free ? 0 : Cost(leg); continue; }
            at = walked;
            if (leg.InRow)
            {
                cost += Cost(leg);
                if (PayRow(leg) && !leg.Refused) walked++;
                continue;
            }
            if (leg.NewSegment) counted = 0;
            var step = Cost(leg);
            if (!free || !TurnBasedRules.CanAfford(turn.Points, step, true, turn.Fatigue))
            {
                var runs = Runs(leg);
                cost += step;
                if (!Pay(step)) continue;
                if (runs && !free) Tire();
            }
            walked++;
        }
        var goesOn = refusedAt is null && turn.Active;
        at = walked;
        if (goesOn && end == PadTurnEnd.Strikes) Pay(blow);
        return plan with
        {
            End = refusedAt is not null ? PadTurnEnd.OutOfPoints : goesOn ? end : PadTurnEnd.KnockedOut,
            WayCost = cost, Walked = walked, Left = turn.Points, ExertsAt = exertsAt, Exertion = exertion, RefusedAt = refusedAt, RunFatigue = tired, KnockedOut = !turn.Active,
        };

        // A runner out of fatigue walks.
        bool Runs(Leg leg) => (leg.InRow ? rows : steps) && turn.Fatigue > 0;
        int Cost(Leg leg) => TurnBasedRules.StepCost(Runs(leg), turn.Fatigue);

        // A cell of a row: without points it ends unasked, else the running tires, then the points are paid, and a hero whom either fells stays before the cell.
        bool PayRow(Leg leg)
        {
            if (leg.NewSegment) counted = 0;
            if (turn.Points == 0) { refusedAt = at; return false; }
            if (Runs(leg)) Tire();
            return turn.Active && Pay(Cost(leg)) && turn.Active;
        }

        bool Pay(int points)
        {
            turn = turn.Pay(points, out var paid);
            if (paid.Kind == ActionPointChargeKind.Overexerted) (exertsAt, exertion) = (at, paid.FatigueLost);
            if (!paid.GoesAhead) refusedAt = at;
            return paid.GoesAhead;
        }

        void Tire()
        {
            (counted, var charge) = RealTimeCombatRules.RunStep(counted, period);
            if (!charge) return;
            var before = turn.Fatigue;
            turn = turn.TireByRunning();
            tired += before - turn.Fatigue;
        }
    }

    // The request the blow itself would make from the cell (AreaHeroBlows.Hit), asked for its chance.
    private SessionActionChance? Chance(AreaCombatTarget foe, SessionHeroAttack weapon, Route route, HitLocation? aim)
    {
        var session = hero.Session!;
        var from = World(route.At);
        var line = AreaHeroBlows.RangedPath(weapon) ? AreaHeroStrikes.ShotLine(AreaHeroStrikes.Trace(strikes, session, from, foe.Row, LineOfFire()), foe.Row) : null;
        var attack = AreaHeroAttackRequests.Critter(strikes, session, foe, aim, (int)AreaHeroBlows.Distance(strikes, foe.Row, from), line);
        if (route.Legs.Any(leg => !leg.Refused)) attack = attack with { Backstab = null };
        return session.Chances.Blow(attack with { Flight = strikes.ShotFlight(weapon) is not null });
    }
}
