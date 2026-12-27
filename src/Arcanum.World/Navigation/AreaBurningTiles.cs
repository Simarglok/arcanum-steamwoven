using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// The cells of the shown map that routes go round because scenery burns there (ledger R5779-1, 0x444500), and who goes round them (R5779-6). A scenery burns while its goal run is the burning loop (goal 77) or the forward
/// fire eye candy (goal 75): the run on the session's goal table decides, never the picture, so a fire that ended or was switched off is none and one a spell made (Wall of Fire) is one. A burning critter or item is none here.
/// The set is made again only when a burning run, the standing of the objects or the created objects changed, and an unchanged set keeps its instance.
/// </summary>
public sealed class AreaBurningTiles
{
    private static readonly IReadOnlySet<CellCoord> None = new HashSet<CellCoord>();
    private readonly WeakReference<GoalRunTable?> _table = new(null);
    private readonly List<string> _owners = [];
    // The session and the map's targets are remembered by their marks, which keep neither alive.
    private (ObjectMark Session, ObjectMark? Targets, SessionObjectStandingStamp Standing, long Created, bool PiecesStay, int Map)? _stamp;
    private IReadOnlySet<CellCoord> _cells = None;
    private (IReadOnlySet<CellCoord> World, AreaChart Chart, IReadOnlySet<CellCoord> Cells)? _charted;

    /// <summary>How often the cells were looked up for the burning runs (a test counts it).</summary>
    public int Reads { get; private set; }

    /// <summary>The burning cells of <paramref name="map"/> in world cells; none without a session.</summary>
    /// <param name="targets">The shown map's objects, whose sceneries count (null: the created ones alone).</param>
    [OriginalFunction(0x444500, OriginalFunctionScope.Partial)]
    public IReadOnlySet<CellCoord> World(GameSessionOwner? session, int map, AreaObjectTargets? targets)
    {
        if (session is null || map < 1) return None;
        var same = SameBurningRuns(session.QueryGoals());
        var stamp = (ObjectMark.Of(session), ObjectMark.Of(targets), session.ObjectStandingStamp, session.QueryCreatedObjectsStamp(), session.Rules.Navigation.BrokenPieceStillBlocks, map);
        if (same && _stamp == stamp) return _cells;
        Reads++;
        HashSet<CellCoord>? cells = null;
        foreach (var owner in _owners)
        {
            var cell = targets?.StandingScenery(session, owner);
            if (cell is null && SessionCreatedObject.KindOf(owner) == SessionCreatedKind.Scenery && session.QueryCreatedObject(owner) is { } made && made.Map == new SessionMapId(map) && !session.QueryCreatedPieceGone(made)) cell = made.Cell;
            if (cell is { } burning) (cells ??= []).Add(burning);
        }
        _stamp = stamp;
        if (!_cells.SetEquals(cells ?? None)) _cells = cells ?? None;
        return _cells;
    }

    // The owners of the burning runs into _owners, in the table's order; whether they are the ones of the last call. The table is a new instance after each step of any run, so the owners are compared, not the table.
    private bool SameBurningRuns(GoalRunTable table)
    {
        if (_table.TryGetTarget(out var last) && ReferenceEquals(last, table)) return true;
        _table.SetTarget(table);
        var (count, same) = (0, true);
        for (var slot = 0; slot < GoalRunTable.SlotCount; slot++)
        {
            if (table[slot] is not { Done: false, Bottom.Goal: GoalType.AnimateLoopFireDamage or GoalType.EyeCandyFireDamage } run) continue;
            if (count == _owners.Count) { _owners.Add(run.Owner); same = false; }
            else if (_owners[count] != run.Owner) { _owners[count] = run.Owner; same = false; }
            count++;
        }
        if (count == _owners.Count) return same;
        _owners.RemoveRange(count, _owners.Count - count);
        return false;
    }

    /// <summary><see cref="World"/> in the cells of <paramref name="chart"/>.</summary>
    public IReadOnlySet<CellCoord> On(AreaChart chart, GameSessionOwner? session, int map, AreaObjectTargets? targets)
    {
        ArgumentNullException.ThrowIfNull(chart);
        var world = World(session, map, targets);
        if (world.Count == 0) return None;
        if (_charted is { } known && ReferenceEquals(known.World, world) && known.Chart == chart) return known.Cells;
        IReadOnlySet<CellCoord> cells = world.Select(cell => chart.ToChart(new(cell.X, cell.Y))).ToHashSet();
        _charted = (world, chart, cells);
        return cells;
    }

    /// <summary>
    /// Whether the routes of <paramref name="walker"/> (the hero is <see cref="AiSchedulerRules.Pc"/>, any other an NPC, companions included) go round fire: its effective fire resistance (stored, worn armour, effects) is below
    /// <see cref="FireDamageRules.RouteIgnoresFireFrom"/>. A walker whose values do not read has none and goes round.
    /// </summary>
    public static bool Avoids(GameSessionOwner? session, AreaCombatHost? combat, string walker)
    {
        ArgumentNullException.ThrowIfNull(walker);
        if (session is null) return true;
        if (walker == AiSchedulerRules.Pc) return FireDamageRules.RouteAvoidsFire(session.QueryHeroAttack()?.Combatant.Resistances.Fire ?? 0);
        return combat?.Build(session, walker).Combat is not { } raw || session.Levelled(raw) is not { } build || session.QueryLife(build.Target).View is not { } life
            || FireDamageRules.RouteAvoidsFire(build.Combatant(life.Status, life.Record.State, session.Rules.Combat).Resistances.Fire);
    }
}
