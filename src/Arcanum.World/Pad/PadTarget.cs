using Arcanum.Data.Area;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// The numbers by which the faced target is chosen, in one place to be tuned on the handheld. Distances are straight, in cells; angles are in radians from the hero's facing.
/// Each candidate gets a cost, distance plus turn, and the lowest is faced.
/// </summary>
public sealed record PadTargetWeights
{
    public static readonly PadTargetWeights Default = new();

    /// <summary>A thing farther than this is not turned to by facing.</summary>
    public double FacedDistance { get; init; } = 4;

    /// <summary>A thing farther aside than this is not turned to, unless it is <see cref="CloseDistance"/>.</summary>
    public double FacedAngle { get; init; } = 1.1;

    /// <summary>A thing this near is a candidate on any side: the eight cells around the hero.</summary>
    public double CloseDistance { get; init; } = 1.5;

    /// <summary>What a turn of one radian costs, in cells.</summary>
    public double AngleCost { get; init; } = 1.6;

    /// <summary>What a follower, and in combat mode a dead creature, costs more.</summary>
    public double LaterCost { get; init; } = 1.5;

    /// <summary>How much lower another's cost must be to take the place of the present target.</summary>
    public double ClearlyBetter { get; init; } = 1;

    /// <summary>With nothing in front of him the hero keeps his target up to this distance.</summary>
    public double KeptDistance { get; init; } = 4.5;

    /// <summary>A target chosen by hand is kept until the hero is this far from where he chose it.</summary>
    public double ByHandDistance { get; init; } = 3;

    /// <summary>A target that another body covers stays this many seconds, so a passer-by does not take it away.</summary>
    public double CoveredSeconds { get; init; } = .5;
}

/// <summary>What moves the hero now.</summary>
public enum PadHeroMotion
{
    /// <summary>No stick is pushed and no walk goes on, also while he ends the step he had begun.</summary>
    Stands,
    /// <summary>The player's stick: what the hero faces is what the player means.</summary>
    Steered,
    /// <summary>A walk of its own, to a thing or a place: his facing says nothing.</summary>
    Sent,
}

/// <summary>
/// The one thing the hero has in front of him, as the pad means it. It is chosen by distance and facing while the player steers, and stays when he lets the stick go. Out of the list it is gone.
/// </summary>
public sealed class PadTarget(PadTargetWeights? weights = null)
{
    private readonly PadTargetWeights _weights = weights ?? PadTargetWeights.Default;
    private (long X, long Y) _chosenAt;
    private (long X, long Y)? _droppedAt;
    private double _coveredFor;
    private bool _dead;

    /// <summary>The faced thing, or null.</summary>
    public AreaObjectKey? Key { get; private set; }

    /// <summary>The player chose it himself, so facing does not take it away at once.</summary>
    public bool ByHand { get; private set; }

    /// <summary>One frame: <paramref name="near"/> is the list of <see cref="PadNear"/> with the hero on <paramref name="hero"/>.</summary>
    /// <param name="covered">What only another body keeps out of the list (<see cref="PadNear.Covered"/>).</param>
    /// <param name="seconds">Since the last frame.</param>
    public AreaObjectKey? Update(IReadOnlyList<PadNearThing> near, (long X, long Y) hero, NeighborDirection facing, PadHeroMotion motion,
        IReadOnlyList<PadNearThing>? covered = null, double seconds = 0)
    {
        ArgumentNullException.ThrowIfNull(near);
        // The rest of a step the hero had begun is no move of the player's.
        if (_droppedAt is { } dropped && dropped != hero) _droppedAt = motion == PadHeroMotion.Stands ? hero : null;
        var present = At(near) is var at and >= 0 ? near[at] : (PadNearThing?)null;
        var hidden = present is null;
        if (present is { } seen) (_coveredFor, _dead) = (0, seen.Dead);
        else if (covered is not null && At(covered) is var behind and >= 0 && covered[behind].Dead == _dead && (_coveredFor += seconds) <= _weights.CoveredSeconds) present = covered[behind];
        if (present is null) Set(null, false, hero);
        // Dropped: nothing takes its place before the hero moves.
        if (_droppedAt is not null) return Key;
        if (present is not null && (motion != PadHeroMotion.Steered || ByHand && Distance(hero, _chosenAt) < _weights.ByHandDistance)) return Key;
        if (motion == PadHeroMotion.Sent) return Key;

        PadNearThing? best = null;
        var lowest = double.PositiveInfinity;
        foreach (var thing in near) Weigh(thing);
        // Covered for a moment it still stands against the others, as the one who covers it does.
        if (hidden && present is { } covers) Weigh(covers);
        void Weigh(PadNearThing thing)
        {
            double distance = Distance(thing.Cell, hero), angle = Angle(thing.Cell, hero, facing);
            if (distance > _weights.FacedDistance || angle > _weights.FacedAngle && distance > _weights.CloseDistance) return;
            var cost = distance + angle * _weights.AngleCost + (thing.Follower || thing.After ? _weights.LaterCost : 0) - (thing.Key == Key ? _weights.ClearlyBetter : 0);
            if (cost < lowest) { lowest = cost; best = thing; }
        }
        if (best is { } found) { if (found.Key != Key) Set(found.Key, false, hero); _dead = found.Dead; }
        else if (present is { } old && Distance(old.Cell, hero) > _weights.KeptDistance) Set(null, false, hero);
        return Key;
    }

    /// <summary>The player takes this thing.</summary>
    /// <param name="dead">He is dead: one that dies while another body covers him is lost.</param>
    public void Choose(AreaObjectKey key, (long X, long Y) hero, bool dead = false)
    {
        Set(key, true, hero);
        _dead = dead;
        _droppedAt = null;
    }

    /// <summary>The player goes on by <paramref name="by"/> places in the list, round its ends; without a target +1 is the first and -1 the last. False when the list is empty.</summary>
    public bool Step(IReadOnlyList<PadNearThing> near, int by, (long X, long Y) hero)
    {
        ArgumentNullException.ThrowIfNull(near);
        if (near.Count == 0) return false;
        var at = At(near);
        if (at < 0 && by < 0) at = 0;
        var next = near[(int)((((long)at + by) % near.Count + near.Count) % near.Count)];
        Choose(next.Key, hero, next.Dead);
        return true;
    }

    /// <summary>What <see cref="Step"/> goes over: in combat mode the living, and everything where none of them is near.</summary>
    public static IReadOnlyList<PadNearThing> StepsOver(IReadOnlyList<PadNearThing> near, bool combat)
    {
        ArgumentNullException.ThrowIfNull(near);
        return combat && near.Where(thing => thing is { Kind: PadNearKind.Person, Dead: false }).ToArray() is { Length: > 0 } living ? living : near;
    }

    /// <summary>The player lets the target go: none is faced until he moves the hero.</summary>
    public void Drop((long X, long Y) hero)
    {
        Set(null, false, hero);
        _droppedAt = hero;
    }

    /// <summary>Another map or a loaded game: nothing is remembered.</summary>
    public void Clear()
    {
        Set(null, false, default);
        _droppedAt = null;
    }

    private void Set(AreaObjectKey? key, bool byHand, (long X, long Y) hero) => (Key, ByHand, _chosenAt, _coveredFor) = (key, byHand, hero, 0);

    private int At(IReadOnlyList<PadNearThing> near)
    {
        if (Key is { } key)
            for (var i = 0; i < near.Count; i++)
                if (near[i].Key == key) return i;
        return -1;
    }

    private static double Distance((long X, long Y) a, (long X, long Y) b) => Math.Sqrt(PadNear.Square(a, b));

    // The angle between the hero's facing and the thing, 0 to pi; a thing on his own cell is before him.
    private static double Angle((long X, long Y) thing, (long X, long Y) hero, NeighborDirection facing)
    {
        long dx = thing.X - hero.X, dy = thing.Y - hero.Y;
        if (dx == 0 && dy == 0) return 0;
        var (fx, fy) = Vector(facing);
        return Math.Abs(Math.Atan2(fx * dy - fy * dx, fx * dx + fy * dy));
    }

    /// <summary>The cell a direction leads to from the cell (0, 0).</summary>
    public static (int X, int Y) Vector(NeighborDirection direction) => direction switch
    {
        NeighborDirection.XMinusYMinus => (-1, -1), NeighborDirection.XMinus => (-1, 0), NeighborDirection.XMinusYPlus => (-1, 1), NeighborDirection.YPlus => (0, 1),
        NeighborDirection.XPlusYPlus => (1, 1), NeighborDirection.XPlus => (1, 0), NeighborDirection.XPlusYMinus => (1, -1), NeighborDirection.YMinus => (0, -1),
        _ => throw new ArgumentOutOfRangeException(nameof(direction)),
    };
}
