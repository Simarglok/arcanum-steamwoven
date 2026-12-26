using Arcanum.Simulation;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;

namespace Arcanum.World;

/// <summary>
/// ARC-WORLD-5747 (ledger R5747-1): what the original's walk of the hero has left of its pixel offset at the centre of the tile it stands on. The original's walk adds one frame of its ART after another (0x43F7F0), so it seldom meets a
/// centre exactly, and what is over stays while the path goes straight on; ours walks from centre to centre in even time. This counts the frames beside it, one step at a time, for the one question that depends on them: whether a
/// retargeted walk plans off its tile's centre (0x426560, <see cref="HeroAdapter.PlanOwnWalk"/>). Nothing is drawn from it.
/// </summary>
internal sealed class HeroStride
{
    // More frames than any ART needs for a tile: a walk that moves nothing (three installed ones do) has no rest.
    private const int MaxFramesPerStep = 1024;

    private CellCoord? _at;
    private NeighborDirection _direction;
    private StrideFrames? _frames;
    private int _frame;
    private (int X, int Y) _rest;

    /// <summary>The offset left at the centre of <paramref name="cell"/>, 0, 0 when the last step did not end there.</summary>
    public (int X, int Y) RestOn(CellCoord cell) => _at == cell ? _rest : (0, 0);

    /// <summary>The offset is written 0, 0 and the walk is over (its next one begins with the ART's first frame): the end of a path and of a run.</summary>
    public void Centre() => (_at, _frame, _rest) = (null, 0, (0, 0));

    /// <summary>A retarget at a tile where the old path turned: the offset is written 0, 0 (0x430E23), the ART's frames go on.</summary>
    public void Turn() => _rest = (0, 0);

    /// <summary>A step was given. <paramref name="frames"/> are its ART's, null when they are not known or the step is not walked (a window's vault): it then ends on the centre.</summary>
    public void Step(CellCoord from, CellCoord to, StrideFrames? frames)
    {
        var direction = RoutePlanner.Toward(from, to);
        if (_at != from || !Equals(_frames, frames)) (_frame, _rest) = (0, (0, 0));
        else if (_direction != direction) _rest = (0, 0); // 0x430E23: a turn starts from the centre, the ART's frames go on
        (_at, _direction, _frames) = (to, direction, frames);
        if (frames is null || Next(frames, direction, _frame, _rest) is not { } end) Centre();
        else (_frame, _rest) = end;
    }

    /// <summary>
    /// The walk update 0x4305D0 from one tile's centre to the next: each frame adds its offset; when the anchor lies on another tile the offset is counted from that one (0x4B9420), and from the next frame on the centre test
    /// 0x42EF60 ends the step. Null when the ART does not get there.
    /// </summary>
    internal static (int Frame, (int X, int Y) Left)? Next(StrideFrames frames, NeighborDirection direction, int frame, (int X, int Y) rest)
    {
        // The tiles counted from the one the step leaves; screen x is 40 (v - u), y is 20 (u + v), each at the tile's centre.
        var goal = RoutePlanner.Neighbor(default, direction);
        var (at, entered) = (default(CellCoord), false);
        for (var count = 0; count < MaxFramesPerStep; count++)
        {
            frame = (frame + 1) % frames.Count;
            var move = frames[direction, frame];
            rest = (rest.X + move.X, rest.Y + move.Y);
            if (entered)
            {
                if (!Passed(direction, rest)) continue;
                // Up, down, left and right over a tile's corner can lie on a side tile for some frames; the slanted ways do not ask.
                if (at == goal || ((int)direction & 1) == 1) return (frame, rest);
                entered = false;
                continue;
            }
            int x = 40 * (at.Y - at.X) + rest.X, y = 20 * (at.X + at.Y) + 20 + rest.Y, half = x >> 1;
            var tile = new CellCoord(FloorDiv(y - half), FloorDiv(y + half));
            if (tile == at) continue;
            rest = (x - 40 * (tile.Y - tile.X), y - 20 * (tile.X + tile.Y) - 20);
            (at, entered) = (tile, true);
        }
        return null;

        static int FloorDiv(int value) => value >= 0 ? value / 40 : -((39 - value) / 40);
    }

    // 0x42EF60, frame by frame (AreaAiMover.StepEnd solves the same test for the moment of the pass).
    private static bool Passed(NeighborDirection direction, (int X, int Y) at) => (int)direction switch
    {
        0 => at.Y <= 0, 1 => at.Y <= 0 && at.X >= 0, 2 => at.X >= 0, 3 => at.Y >= 0 && at.X >= 0,
        4 => at.Y >= 0, 5 => at.Y >= 0 && at.X <= 0, 6 => at.X <= 0, _ => at.Y <= 0 && at.X <= 0,
    };
}
