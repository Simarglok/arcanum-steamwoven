using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;

namespace Arcanum.World;

/// <summary>
/// The line a stick points along on the screen, kept by whole steps. Of the two directions beside it each step takes the one after which the way really gone lies nearer to the line, as a line is drawn on a raster. The cells stay the
/// rules' own. Steamwoven's own for the gamepad's stick, the same in both rule modes; not in a round.
/// </summary>
/// <remarks>It measures in points of the screen, where a tile is 80 wide and 40 high: a slanted step is 45 long, one to the side 80 and one up or down 40.</remarks>
public sealed class StickCourse
{
    /// <summary>Degrees from one of the eight directions within which a stick goes straight there, and the degrees at which one that goes straight leaves it: a thumb that trembles by a degree does not change between the two.</summary>
    public const double StraightFrom = 4, StraightTo = 5;

    /// <summary>Degrees past the middle between two directions at which he turns to the other one.</summary>
    public const double FacingKeeps = 5;

    /// <summary>Steps in a row that were not the line's own after which he faces his steps: a wall leads him.</summary>
    public const int ForcedTurns = 2;

    // Half of what the two steps beside a line can lie apart: on free ground the way never leaves the line by more, and what an obstacle added is not made up for.
    private static readonly double Widest = Math.Sqrt(40 * 40 + 20 * 20) / 2;

    private (double X, double Y) _aim;
    private NeighborDirection _main, _other;
    private bool _aims, _straight;
    private bool _shut;
    private int _forced;
    private double _off;
    private CellCoord? _at;

    /// <summary>The direction he faces on this course, whatever the single step: the nearer of the two. Null without a course, and where he goes another way than the line for long.</summary>
    public NeighborDirection? Facing => _aims && _forced < ForcedTurns ? _main : null;

    /// <summary>The stick points at one of the eight directions itself.</summary>
    public bool Straight => _straight;

    /// <summary>The stick rests or something else moves him: the next push begins a new line.</summary>
    public void Forget() { _aims = _straight = _shut = false; _forced = 0; _off = 0; _at = null; }

    /// <summary>The stick points to (<paramref name="x"/>, <paramref name="y"/>) on the screen, y downward; not zero. The answer is the nearer of the two directions beside it, which he faces.</summary>
    public NeighborDirection Aim(double x, double y)
    {
        var length = Math.Sqrt(x * x + y * y);
        if (!(length > 0) || !double.IsFinite(length)) throw new ArgumentOutOfRangeException(nameof(x), "A course needs a direction.");
        _aim = (x / length, y / length);
        var low = 0;
        // The directions go clockwise on the screen.
        while (low < 7 && !(Cross(OnScreen((NeighborDirection)low), _aim) >= 0 && Cross(_aim, OnScreen((NeighborDirection)(low + 1))) > 0)) low++;
        var (near, far) = ((NeighborDirection)low, (NeighborDirection)((low + 1) % 8));
        if (Angle(far) < Angle(near)) (near, far) = (far, near);
        var straight = Angle(near) <= (_straight && _main == near ? StraightTo : StraightFrom);
        if (!straight && _aims && _main == far && Angle(far) - Angle(near) <= 2 * FacingKeeps) (near, far) = (far, near);
        // Another pair of directions is another line. While he goes straight the way still counts, so a thumb that trembles at the edge of that band keeps its mean.
        if (!_aims || !(near == _main && far == _other || near == _other && far == _main)) _off = 0;
        (_main, _other, _straight, _aims) = (near, far, straight, true);
        return near;
    }

    /// <summary>He stands on <paramref name="cell"/>, or his step under way enters it: the way from the cell before counts.</summary>
    public void Moved(CellCoord cell)
    {
        if (_at is { } from && from != cell)
        {
            var (x, y) = (cell.X - from.X, cell.Y - from.Y);
            var steps = Math.Max(Math.Abs(x), Math.Abs(y)) == 1;
            _forced = steps && _shut ? _forced + 1 : 0;
            _shut = false;
            _off = steps ? Math.Clamp(_off + Cross(_aim, Shown(x, y)), -Widest, Widest) : 0;
        }
        _at = cell;
    }

    /// <summary>Whether the step <see cref="Next"/> named from this cell is shut, so that he takes another one.</summary>
    public void Shut(bool shut) => _shut = shut;

    /// <summary>The direction of the next step; <paramref name="Beside"/>: the other one of the two, for when the first is shut (null: the line goes straight).</summary>
    public (NeighborDirection Way, NeighborDirection? Beside) Next()
    {
        if (_straight) return (_main, null);
        var main = Math.Abs(_off + Cross(_aim, OnScreen(_main))) <= Math.Abs(_off + Cross(_aim, OnScreen(_other)));
        return main ? (_main, _other) : (_other, _main);
    }

    /// <summary>A step of this direction in points of the screen, x to the right and y downward.</summary>
    public static (double X, double Y) OnScreen(NeighborDirection way) { var step = RoutePlanner.Neighbor(default, way); return Shown(step.X, step.Y); }

    private static (double X, double Y) Shown(long x, long y) => ((y - x) * 40, (x + y) * 20);
    private static double Cross((double X, double Y) a, (double X, double Y) b) => a.X * b.Y - a.Y * b.X;
    private double Angle(NeighborDirection way) { var step = OnScreen(way); return Math.Abs(Math.Atan2(Cross(_aim, step), _aim.X * step.X + _aim.Y * step.Y)) * 180 / Math.PI; }
}
