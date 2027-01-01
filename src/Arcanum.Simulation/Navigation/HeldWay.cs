using Arcanum.Simulation.Movement;

namespace Arcanum.Simulation.Navigation;

/// <summary>
/// The next step of a hero a held stick walks: straight where it points, or round a small obstacle and back to that direction. The original has no stick and its held button walks a straight line only, so this is Steamwoven's own rule for
/// the stick, the same in both rule modes.
/// <para>No step goes back: he turns at most 90 degrees off the stick, so along the stick he never loses ground, and a step of 90 degrees is taken only on the shortest way past the obstacle. The next cell of that way is nearer its end,
/// so he cannot go to and fro in a corner. Where no way leads past within <see cref="Reach"/> steps (a long wall) he slides along by 45 degrees, or stands.</para>
/// </summary>
public static class HeldWay
{
    /// <summary>The steps a way round an obstacle may take.</summary>
    public const int Reach = 8;

    /// <summary>
    /// The direction of the next step from <paramref name="from"/> for a stick held toward <paramref name="stick"/>, or null when he stands. <paramref name="side"/> is the side (-1 or 1, 0: none) of the last step beside the stick that
    /// won no ground: the other one is not taken until he won some. <paramref name="shuns"/> names further steps he takes only where the stick itself points. <paramref name="pointed"/> is false when the stick does not point straight at the step ahead and that one <see cref="Harms"/>: he goes round it.
    /// </summary>
    public static NeighborDirection? Next(IRouteStepSource ground, CellCoord from, NeighborDirection stick, int side = 0, Func<CellCoord, NeighborDirection, bool>? shuns = null, bool pointed = true)
    {
        ArgumentNullException.ThrowIfNull(ground);
        if (pointed && ground.Assess(from, stick) == RouteStepVerdict.Open) return stick;
        // The end of the loaded ground is no obstacle: more of it comes.
        if (!ground.Contains(RoutePlanner.Neighbor(from, stick))) return null;
        var (traps, fires) = (ground.KnownTraps, ground.Fires);
        return Past() ?? Slide();

        // A step beside the stick is his own choice: it crosses no window and enters no known trap and no fire.
        bool Free(CellCoord at, NeighborDirection way) => HeldWay.Free(ground, traps, fires, at, way, shuns);

        NeighborDirection? Past()
        {
            var seen = new HashSet<CellCoord> { from };
            var open = new Queue<(CellCoord At, NeighborDirection First, int Steps)>();
            open.Enqueue((from, stick, 0));
            var ahead = 2 * Won(stick, stick);
            while (open.TryDequeue(out var at))
            {
                if (at.Steps > 0 && Ground(at.At) >= ahead && Free(at.At, stick)) return at.First;
                if (at.Steps == Reach) continue;
                foreach (var turn in Turns(side))
                {
                    if (at.Steps == 0 && turn == -2 * side && side != 0) continue;
                    var way = Turned(stick, turn);
                    var next = RoutePlanner.Neighbor(at.At, way);
                    if (seen.Contains(next) || !Free(at.At, way)) continue;
                    seen.Add(next);
                    open.Enqueue((next, at.Steps == 0 ? way : at.First, at.Steps + 1));
                }
            }
            return null;
        }

        NeighborDirection? Slide()
        {
            var (best, length) = ((NeighborDirection?)null, 0);
            foreach (var turn in side < 0 ? new[] { -1, 1 } : [1, -1])
            {
                var (way, at, steps) = (Turned(stick, turn), from, 0);
                for (; steps < Reach && Free(at, way); steps++) at = RoutePlanner.Neighbor(at, way);
                if (steps > length) (best, length) = (way, steps);
            }
            return best;
        }

        int Ground(CellCoord at)
        {
            var step = RoutePlanner.Neighbor(default, stick);
            return (at.X - from.X) * step.X + (at.Y - from.Y) * step.Y;
        }
    }

    /// <summary>Whether the step enters a known trap or a fire.</summary>
    public static bool Harms(IRouteStepSource ground, CellCoord at, NeighborDirection way)
    {
        ArgumentNullException.ThrowIfNull(ground);
        var next = RoutePlanner.Neighbor(at, way);
        return ground.KnownTraps?.Contains(next) == true || ground.Fires?.Contains(next) == true;
    }

    /// <summary>Whether a step the stick does not itself point at may be taken: it is open, crosses no window and nothing <paramref name="shuns"/> names, and enters no known trap and no fire.</summary>
    public static bool Free(IRouteStepSource ground, CellCoord at, NeighborDirection way, Func<CellCoord, NeighborDirection, bool>? shuns = null)
    {
        ArgumentNullException.ThrowIfNull(ground);
        return Free(ground, ground.KnownTraps, ground.Fires, at, way, shuns);
    }

    private static bool Free(IRouteStepSource ground, IReadOnlySet<CellCoord>? traps, IReadOnlySet<CellCoord>? fires, CellCoord at, NeighborDirection way, Func<CellCoord, NeighborDirection, bool>? shuns) =>
        ground.Assess(at, way) == RouteStepVerdict.Open && ground.ExtraCost(at, way) == 0 && RoutePlanner.Neighbor(at, way) is var next && traps?.Contains(next) != true && fires?.Contains(next) != true && shuns?.Invoke(at, way) != true;

    /// <summary>The side <see cref="Next"/> is to keep after a step of <paramref name="way"/>: none once it won ground along <paramref name="stick"/>.</summary>
    public static int SideAfter(NeighborDirection stick, NeighborDirection way) => (((int)way - (int)stick + 8) % 8) switch { 2 => 1, 6 => -1, _ => 0 };

    private static int[] Turns(int side) => side < 0 ? [0, -1, 1, -2, 2] : [0, 1, -1, 2, -2];
    private static NeighborDirection Turned(NeighborDirection stick, int by) => (NeighborDirection)(((int)stick + by + 8) % 8);
    private static int Won(NeighborDirection stick, NeighborDirection way)
    {
        var (a, b) = (RoutePlanner.Neighbor(default, stick), RoutePlanner.Neighbor(default, way));
        return a.X * b.X + a.Y * b.Y;
    }
}
