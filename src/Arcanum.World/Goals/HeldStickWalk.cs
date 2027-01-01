using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;

namespace Arcanum.World;

/// <summary>One frame of the stick that walks the hero.</summary>
/// <param name="Direction">The stick's direction; null: it rests, or the frame holds the hero.</param>
/// <param name="Held">The stick walked him in the last frame.</param>
/// <param name="Runs">The gait the stick chose; null leaves it to the game's option.</param>
/// <param name="Cell">The chart cell he stands on, or the one his step under way enters.</param>
/// <param name="Walks">A walk of his is on the goal table.</param>
/// <param name="InRound">A round runs: a new way costs him points, so he walks straight and only the clock asks again.</param>
/// <param name="Through">The way of the open door he is pushed at (<see cref="StickDoorPush"/>): he goes the one step through it.</param>
/// <param name="OnCourse">He keeps the line of <see cref="HeldStickWalk.Course"/>, which was aimed for this frame; <paramref name="Direction"/> is what it answered. Never in a round.</param>
public readonly record struct HeldStickFrame(NeighborDirection? Direction, bool Held, bool? Runs, CellCoord Cell, bool Walks, bool InRound, NeighborDirection? Through = null, bool OnCourse = false);

/// <summary>What the frame asks of the hero: nothing, the end of his walk, or a walk to <paramref name="Target"/> (null: no cell lies ahead). <paramref name="Turned"/>: a new push or another direction.</summary>
public readonly record struct HeldStickAnswer(HeroInputRules.HeldStickAction Action, CellCoord? Target = null, bool Turned = false);

/// <summary>The hero's steps, whether a door that is shut stands on the edge a step crosses, and the cells a walk in a direction may be asked for (null: all of the ground).</summary>
public readonly record struct HeldStickGround(IRouteStepSource Steps, Func<CellCoord, NeighborDirection, bool> ShutDoor, Func<NeighborDirection, Func<CellCoord, bool>>? Reach = null);

/// <summary>
/// The stick as a held walk: it asks when it is pushed, when it turns or changes the gait, and every 250 ms as the original's held button does. Outside a round it also leads him round small obstacles (<see cref="HeldWay"/>), with a request
/// at every cell where the way turns, and asks again soon after his walk ended for another reason than the stick, as long as a step is free.
/// </summary>
/// <param name="ground">The ground the hero walks on now.</param>
public sealed class HeldStickWalk(Func<HeldStickGround> ground)
{
    /// <summary>Milliseconds between two looks for a way while the hero stands with the stick held.</summary>
    public const int LookMs = 100;

    private (NeighborDirection Direction, bool? Runs, double At)? _asked;
    // Where he was at the last look, when that was, and the way it found (null: he stands before something he cannot go round).
    private (CellCoord Cell, double At, NeighborDirection? Way)? _looked;
    private int _side;
    // The stick's direction in the last frame; the walk's own differs from it at a door.
    private NeighborDirection? _pushed;

    /// <summary>The line of a stick that is not cut to eight directions.</summary>
    public StickCourse Course { get; } = new();

    /// <summary>The next frame is a new push (another map, another session).</summary>
    public void Forget() { Course.Forget(); _asked = null; _looked = null; _side = 0; _pushed = null; }

    /// <summary>One frame of a stick that holds him before a shut door: he asks for no walk, and for one at once when the door is no longer in his way.</summary>
    public HeldStickAnswer Stand(NeighborDirection stick, bool held)
    {
        var turned = !held || _pushed != stick;
        (_asked, _looked, _side) = (null, null, 0);
        _pushed = stick;
        return new(HeroInputRules.HeldStickAction.None, Turned: turned);
    }

    /// <summary>One frame at <paramref name="nowMs"/> of the world's clock.</summary>
    public HeldStickAnswer Frame(in HeldStickFrame frame, double nowMs)
    {
        var action = HeroInputRules.HeldStick(frame.Through ?? frame.Direction, frame.Held, _asked?.Direction, nowMs - _asked?.At, gaitChanged: _asked?.Runs != frame.Runs);
        if (frame.Direction is not { } pushed) { Forget(); return new(action); }
        var turned = !frame.Held || _pushed != pushed;
        _pushed = pushed;
        var stick = frame.Through ?? pushed;
        if (!frame.Held || _asked?.Direction != stick) { _looked = null; _side = 0; }
        if (frame.OnCourse) Course.Moved(frame.Cell);
        var asks = action == HeroInputRules.HeldStickAction.Ask;
        var stepped = _looked is { } last && last.Cell != frame.Cell;
        if (!asks && (frame.InRound || !stepped && (frame.Walks || nowMs - _looked?.At < LookMs))) return new(HeroInputRules.HeldStickAction.None);
        if (stepped && _looked is { Way: { } went }) _side = HeldWay.SideAfter(stick, went);
        var source = ground();
        var before = _looked?.Way;
        var line = frame.OnCourse && !frame.InRound && frame.Through is null ? OnLine(source, frame.Cell) : null;
        // A stick between two directions points at no trap and no fire, so the walk in the faced one ends before it where no way leads round.
        var harm = frame.OnCourse && !frame.InRound && frame.Through is null && line is null && !Course.Straight && HeldWay.Harms(source.Steps, frame.Cell, stick);
        var way = frame.InRound ? stick : line ?? Way(source, frame.Cell, stick, harm);
        _looked = (frame.Cell, nowMs, way);
        if (harm && way is null)
        {
            if (!frame.Walks) return new(HeroInputRules.HeldStickAction.None, Turned: turned);
            _asked = (stick, frame.Runs, nowMs);
            return new(HeroInputRules.HeldStickAction.Ask, null, turned);
        }
        // Straight on the walk under way goes there by itself. Before something he cannot go round only the clock asks, which turns him to it; but a walk that led him aside ends there.
        if (!asks && (way is null ? !frame.Walks || before is null || before == stick : frame.Walks && way == before && (way == stick || way == line))) return new(HeroInputRules.HeldStickAction.None);
        _asked = (stick, frame.Runs, nowMs);
        var target = frame.Through is { } door ? RoutePlanner.Neighbor(frame.Cell, door) : HeroInputRules.HeldWalkTarget(frame.Cell, way ?? stick, source.Reach?.Invoke(way ?? stick) ?? source.Steps.Contains);
        return new(HeroInputRules.HeldStickAction.Ask, target, turned);
    }

    // The next step of the line, or the other one beside it where that one is free: none of the two is what the stick points at, so neither leads into a known trap, a fire, a window or a shut door. Null: the walk looks for its way as ever.
    private NeighborDirection? OnLine(HeldStickGround at, CellCoord cell)
    {
        var (way, beside) = Course.Next();
        var free = HeldWay.Free(at.Steps, cell, way, at.ShutDoor);
        Course.Shut(!free);
        return free ? way : beside is { } other && HeldWay.Free(at.Steps, cell, other, at.ShutDoor) ? other : null;
    }

    private NeighborDirection? Way(in HeldStickGround at, CellCoord cell, NeighborDirection stick, bool harm) =>
        !harm && at.Steps.Assess(cell, stick) == RouteStepVerdict.Open ? stick : DoorAhead(at, cell, stick) ? null : HeldWay.Next(at.Steps, cell, stick, _side, at.ShutDoor, pointed: !harm);

    // A door he pushes at is no obstacle to go round, on either edge of a diagonal push: he stays before it.
    private static bool DoorAhead(in HeldStickGround at, CellCoord cell, NeighborDirection stick) => ((int)stick & 1) == 1 ? at.ShutDoor(cell, stick)
        : at.ShutDoor(cell, (NeighborDirection)(((int)stick + 1) % 8)) || at.ShutDoor(cell, (NeighborDirection)(((int)stick + 7) % 8));
}
