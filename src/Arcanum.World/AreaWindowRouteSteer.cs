using Arcanum.Data.Traversal;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// ARC-DEV-4445 (viewer rules S2b): the steering of a walk along a route planned over a map's windows (<see cref="AreaMapWalk.Plan"/>), shared by the native walk
/// smoke and the quest kit's headless walk. The follower is given, each time it arrives or the window moves, the farthest route cell the route reaches without
/// leaving the shown window (its corridor carries it beyond its own reach); the steer counts the route progress and says which cell is next. Test support, not a
/// game rule: the player's own walk is a click or a held stick.
/// </summary>
public sealed class AreaWindowRouteSteer
{
    /// <summary>The route cells ahead of the progress a later cell near the actor still counts as progress over.</summary>
    public const int ProgressAhead = 24;
    /// <summary>The cells (either axis) a later route cell may lie from the actor and count as reached: the follower's own path may leave the route's cells (the original's search breaks ties its own way).</summary>
    public const int ProgressNear = 3;

    private readonly IReadOnlyList<AreaStepCell> _path;
    private readonly AreaStepCell _goal;
    private readonly Dictionary<AreaStepCell, int> _index;
    private object? _steered;

    public AreaWindowRouteSteer(IReadOnlyList<AreaStepCell> path, AreaStepCell goal)
    {
        ArgumentNullException.ThrowIfNull(path);
        _path = path; _goal = goal;
        _index = new(path.Count);
        for (var i = 0; i < path.Count; i++) _index.TryAdd(path[i], i);
    }

    /// <summary>The route cell index reached so far.</summary>
    public int Reached { get; private set; }

    /// <summary>The frame of the last progress (the caller's frame counter).</summary>
    public int LastProgress { get; private set; }

    /// <summary>How many targets were handed to the follower.</summary>
    public int Retargets { get; private set; }

    public int Count => _path.Count;

    /// <summary>The index of a world cell on the route (the first one), or -1.</summary>
    public int IndexOf(AreaStepCell cell) => _index.TryGetValue(cell, out var at) ? at : -1;

    /// <summary>Counts the progress at <paramref name="frame"/>: the route cell the follower arrived at, the route cell it stands on, or a later route cell within <see cref="ProgressNear"/> cells of it.</summary>
    public void Observe(AreaStepCell here, AreaStepCell? arrivedAt, int frame)
    {
        if (arrivedAt is { } arrived && _index.TryGetValue(arrived, out var at) && at > Reached) { Reached = at; LastProgress = frame; }
        if (_index.TryGetValue(here, out var on) && on > Reached) { Reached = on; LastProgress = frame; }
        for (var i = Math.Min(_path.Count - 1, Reached + ProgressAhead); i > Reached; i--)
            if (Math.Max(Math.Abs(_path[i].X - here.X), Math.Abs(_path[i].Y - here.Y)) <= ProgressNear) { Reached = i; LastProgress = frame; break; }
    }

    /// <summary>The follower's next target as a chart cell of the shown window, or null when none is to be set: the actor is on the goal, the follower is still following for the session it was
    /// steered in, or no route cell is shown. The route's first cell inside the window from the progress on, then as far as the route stays inside it.</summary>
    public CellCoord? NextTarget(AreaChart chart, AreaStepCell here, object session, bool following)
    {
        if (here == _goal || ReferenceEquals(session, _steered) && following) return null;
        bool Shown(int i) => chart.Contains(chart.ToChart(_path[i]));
        var first = Reached;
        while (first < _path.Count - 1 && !Shown(first)) first++;
        var next = first;
        while (next + 1 < _path.Count && Shown(next + 1)) next++;
        _steered = session;
        if (!Shown(next) || _path[next] == here) return null;
        Retargets++;
        return chart.ToChart(_path[next]);
    }
}
