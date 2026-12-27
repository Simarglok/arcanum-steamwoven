using Arcanum.Data.Area;
using Arcanum.Data.Terrain;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// ARC-WORLD-092: an NPC the AI host walked off its map data's cell: its world cell now, its facing and the step it is taking
/// (from <see cref="From"/>, started at <see cref="StepStartMs"/> game milliseconds, lasting <see cref="StepMs"/>).
/// </summary>
public sealed record AreaAiMover(string Entity, AreaObjectKey Key, CellCoord Origin, CellCoord Cell, NeighborDirection Facing)
{
    public CellCoord? From { get; init; }
    public long StepStartMs { get; init; }
    public int StepMs { get; init; }
    /// <summary>ARC-WORLD-5458: the milliseconds of one frame of the step's ART at the pace it was started with (the walker's Speed).</summary>
    public int FrameMs { get; init; }
    /// <summary>ARC-WORLD-111: whether the step is run (drawn with the run ART), else walked.</summary>
    public bool Running { get; init; }
    /// <summary>ARC-RENDER-2539: whether the step is the stealth walk (drawn with the stealth ART, animation 3), a concealed NPC below prowling expert (0x42EDC0).</summary>
    public bool Sneaking { get; init; }

    /// <summary>The milliseconds from the start of a window jump to the moment the body stands on the far tile (ledger R5777-3); null for every other step.</summary>
    public int? ShiftMs { get; init; }
    /// <summary>Whether the step jumps a window (drawn with the vault ART, animation 13).</summary>
    public bool Jumping => ShiftMs is not null;
    /// <summary>The frame of the jump's clip at <paramref name="nowMs"/>; null when no jump is under way.</summary>
    public int? JumpFrame(long nowMs) => Jumping && Stepping(nowMs) && FrameMs > 0 ? (int)(Math.Max(nowMs - StepStartMs, 0) / FrameMs) : null;

    /// <summary>ARC-RENDER-5144: the pixel offset of its map data (object fields 3 and 4), which its T0 body is drawn at.</summary>
    public (int X, int Y) MapOffset { get; init; }
    /// <summary>ARC-RENDER-5144: what is left of <see cref="MapOffset"/> now, at the end of a step under way. A walk starts from it; the first change of
    /// direction and the walk's end zero it (ledger WO1 to WO4). ARC-RENDER-5384: a step ends on the line through the tile's centre across the walk (WO8), so after it only the part beside the walk is left.</summary>
    public (int X, int Y) Rest { get; init; }
    /// <summary>ARC-RENDER-5384: the offset the step under way began with (<see cref="Rest"/> is the one it ends with).</summary>
    public (int X, int Y) RestFrom { get; init; }
    /// <summary>Whether a walk carries a pixel offset, which its end then drops.</summary>
    public bool Carrying { get; init; }

    /// <summary>ARC-WORLD-111: whether the NPC is on its way at <paramref name="nowMs"/> (drawn walking or running).</summary>
    public bool Stepping(long nowMs) => From is not null && Progress(nowMs) < 1;

    /// <summary>The step's progress 0..1 at <paramref name="nowMs"/> (1 without a step).</summary>
    public double Progress(long nowMs) => From is null || StepMs <= 0 ? 1 : Math.Clamp((nowMs - StepStartMs) / (double)StepMs, 0, 1);

    /// <summary>Its continuous anchor at <paramref name="nowMs"/> in cells (an integer is a cell's centre), without <see cref="RestAt"/>.</summary>
    public (double U, double V) AnchorAt(long nowMs)
    {
        var t = Progress(nowMs);
        var from = From ?? Cell;
        return (from.X + (Cell.X - from.X) * t, from.Y + (Cell.Y - from.Y) * t);
    }

    /// <summary>ARC-RENDER-5384: the pixel offset beside <see cref="AnchorAt"/> at <paramref name="nowMs"/>: with it the body moves evenly from where the step began to where it ends.</summary>
    public (double X, double Y) RestAt(long nowMs)
    {
        if (From is null || RestFrom == Rest) return Rest;
        var t = Progress(nowMs);
        return (RestFrom.X + (Rest.X - RestFrom.X) * t, RestFrom.Y + (Rest.Y - RestFrom.Y) * t);
    }

    /// <summary><see cref="RestAt"/> in whole pixels.</summary>
    public (int X, int Y) RestPixels(long nowMs)
    {
        var (x, y) = RestAt(nowMs);
        return ((int)Math.Round(x, MidpointRounding.AwayFromZero), (int)Math.Round(y, MidpointRounding.AwayFromZero));
    }

    /// <summary>
    /// ARC-RENDER-5384 (0x42EF60, ledger WO8): a walk step of a body that stands <paramref name="rest"/> off its tile's centre ends when the anchor has passed the next tile's centre along the walk: on screen
    /// up, down, left and right by that one axis, in the four slanted directions by both, the later one deciding. Returns the step's length as a share of a whole one and the offset left at its end.
    /// The original tests once a frame, so it runs over by less than a frame's movement; ours ends on the line.
    /// </summary>
    [OriginalFunction(0x42EF60, OriginalFunctionScope.Partial)]
    public static (double Share, (int X, int Y) Left) StepEnd((int X, int Y) rest, CellCoord from, CellCoord to)
    {
        int du = to.X - from.X, dv = to.Y - from.Y;
        if (rest == (0, 0) || (du, dv) == (0, 0) || Math.Abs(du) > 1 || Math.Abs(dv) > 1) return (1, rest);
        double dx = 40 * (dv - du), dy = 20 * (du + dv), share = 0;
        if (dx != 0) share = Math.Max(share, 1 - rest.X / dx);
        if (dy != 0) share = Math.Max(share, 1 - rest.Y / dy);
        return (share, ((int)Math.Round(rest.X + dx * (share - 1), MidpointRounding.AwayFromZero), (int)Math.Round(rest.Y + dy * (share - 1), MidpointRounding.AwayFromZero)));
    }

    /// <summary>ARC-RENDER-5143: the cell its anchor lies in at <paramref name="nowMs"/>, the object's location in the original: the walk update re-bases a walking
    /// object on the tile under its anchor (0x4B9420, ledger HL1), so it changes tile half way along a step. A point on the border belongs to the higher cell
    /// (the floor of 0x4B8730). <see cref="Cell"/>, the goal machine's cell, is the step's destination from its start.</summary>
    [OriginalFunction(0x4B9420, OriginalFunctionScope.Partial)]
    public CellCoord CellAt(long nowMs)
    {
        // ARC-RENDER-5551: a standing body is on its own tile at any offset (the object's location is stored, and 0x4B8730's whole pixels round a point of the border by one).
        if (From is null) return Cell;
        if (ShiftMs is { } shift) return nowMs - StepStartMs >= shift ? Cell : From.Value;
        var (u, v) = AnchorAt(nowMs);
        // ARC-RENDER-5144: the pixel offset is a part of the anchor (the inverse of the 40 and 20 pixel projection).
        var rest = RestAt(nowMs);
        if (rest != (0, 0)) { u += rest.Y / 40d - rest.X / 80d; v += rest.Y / 40d + rest.X / 80d; }
        return new CellCoord((int)Math.Floor(u + 0.5), (int)Math.Floor(v + 0.5));
    }
}

/// <summary>
/// ARC-WORLD-092: the NPCs of the shown map that the AI host moved, in world cells (an NPC never moved stands on its map data's
/// cell and has no entry). The goal machine's step puts an NPC on its next cell at once (it stands there when the run's next step
/// comes); the drawing slides its body there over the step's time (ARC-WORLD-111: the viewer draws the walk or run cycle on it). ARC-DEV-094: where an NPC stands is session state (<see cref="GameSessionOwner.RecordNpcPlace"/>); a host built again (a load, a map change, a window move) restores its movers from it. Caller-serialized; no Godot.
/// </summary>
public sealed class AreaAiMovers
{
    private readonly Dictionary<string, AreaAiMover> _movers = new(StringComparer.Ordinal);

    public IReadOnlyCollection<AreaAiMover> All => _movers.Values;

    /// <summary>Counts the changes (a step, a turn, a reset), so a caller can keep what it derived while nothing changed.</summary>
    public long Version { get; private set; }

    public AreaAiMover? Of(string entity) => _movers.GetValueOrDefault(entity);

    /// <summary>The NPC's world cell now: its mover's, else <paramref name="origin"/>.</summary>
    public CellCoord CellOf(string entity, CellCoord origin) => _movers.TryGetValue(entity, out var mover) ? mover.Cell : origin;

    /// <summary>The NPC's facing now: its mover's, else <paramref name="facing"/>.</summary>
    public NeighborDirection FacingOf(string entity, NeighborDirection facing) => _movers.TryGetValue(entity, out var mover) ? mover.Facing : facing;

    /// <summary>Starts the NPC's step to <paramref name="next"/> (a neighbour of its cell), facing it unless <paramref name="keepFacing"/>, run when <paramref name="running"/>.
    /// Returns its milliseconds: <paramref name="stepMs"/>, shorter or longer for a walk that begins off the tile's centre (<see cref="AreaAiMover.StepEnd"/>).</summary>
    public int Step(string entity, AreaObjectKey key, CellCoord origin, CellCoord next, long nowMs, int stepMs, bool running = false, bool keepFacing = false, bool sneaking = false,
        (int X, int Y) mapOffset = default, int frameMs = 0, int? shiftMs = null)
    {
        var from = CellOf(entity, origin);
        // ARC-DEV-141: a pushed NPC slides without turning (the knockback step moves the object and sets no rotation, GT61).
        var facing = keepFacing ? FacingOf(entity, NeighborDirection.XPlus) : AreaCombatHost.Facing(from, next) ?? FacingOf(entity, NeighborDirection.XPlus);
        // ARC-RENDER-5144: the walk goes on from the offset the NPC has; a step in another direction than the one before drops it (0x430E23), and so does a push of a walking NPC (the walk's end).
        var before = _movers.GetValueOrDefault(entity);
        var rest = before is null ? mapOffset : before.Carrying && (keepFacing || before.Facing != facing) ? (0, 0) : before.Rest;
        // ARC-RENDER-5384: a push moves the body whole tiles, so it keeps the offset it had (0x42FA50, WO9).
        // A window jump takes its clip's whole time and ends on the tile's centre.
        var (share, left) = shiftMs is not null ? (1d, (0, 0)) : keepFacing ? (1d, rest) : AreaAiMover.StepEnd(rest, from, next);
        if (share != 1) stepMs = Math.Max((int)Math.Round(stepMs * share), 1);
        _movers[entity] = new AreaAiMover(entity, key, origin, next, facing)
        {
            FrameMs = frameMs > 0 ? frameMs : GaitTiming.HumanFixed.FrameMs(running ? MovementGait.Run : sneaking ? MovementGait.Sneak : MovementGait.Walk),
            From = from, StepStartMs = nowMs, StepMs = stepMs, Running = running, Sneaking = sneaking && !running, ShiftMs = shiftMs,
            MapOffset = mapOffset, RestFrom = rest, Rest = left, Carrying = !keepFacing && rest != (0, 0),
        };
        Version++;
        return stepMs;
    }

    /// <summary>
    /// ARC-DEV-094 (MIG7c): stands the NPC where the session recorded it (<see cref="GameSessionOwner.QueryNpcPlaces"/>), with no step under way: what a
    /// load, a map change or a window move gives back to a mover the host had before. ARC-RENDER-5144: it stands at its cell's centre (a relocation writes the
    /// offsets 0, 0) unless <paramref name="keepOffset"/> says it still has the offset of its map data, <paramref name="mapOffset"/>, or (ARC-RENDER-5384) <paramref name="rest"/> names the one it has.
    /// </summary>
    public void Restore(string entity, AreaObjectKey key, CellCoord origin, CellCoord cell, NeighborDirection facing, (int X, int Y) mapOffset = default, bool keepOffset = false, (int X, int Y)? rest = null)
    {
        _movers[entity] = new AreaAiMover(entity, key, origin, cell, facing) { MapOffset = mapOffset, Rest = rest ?? (keepOffset ? mapOffset : (0, 0)) };
        Version++;
    }

    /// <summary>ARC-RENDER-5384: a restored NPC whose saved walk goes on carries its offset as before the save.</summary>
    public void CarryOn(string entity)
    {
        if (_movers.TryGetValue(entity, out var mover) && mover.Rest != (0, 0)) _movers[entity] = mover with { Carrying = true };
    }

    /// <summary>
    /// ARC-RENDER-5384: writes the NPC's pixel offset 0, 0 where it stands (an end node, ledger WO4 and WO7; a blocked push, WO9). An NPC never moved gets a mover on its map data's cell, facing <paramref name="facing"/>.
    /// A walk step under way goes on and drops its offset at its end (<see cref="Settle"/>). Whether something changed.
    /// </summary>
    public bool Centre(string entity, AreaObjectKey key, CellCoord origin, NeighborDirection facing, (int X, int Y) mapOffset)
    {
        if (!_movers.TryGetValue(entity, out var mover))
        {
            if (mapOffset == (0, 0)) return false;
            _movers[entity] = new AreaAiMover(entity, key, origin, origin, facing) { MapOffset = mapOffset };
        }
        else
        {
            if (mover.Rest == (0, 0) && mover.RestFrom == (0, 0) || mover is { Carrying: true, From: not null }) return false;
            _movers[entity] = mover with { Rest = (0, 0), RestFrom = (0, 0), Carrying = false };
        }
        Version++;
        return true;
    }

    /// <summary>
    /// ARC-RENDER-5551 (0x42FA50, ledger WO9): a push cut half way adds the last sample of its line, <paramref name="offset"/> from the centre of the tile the NPC stands on, to the pixel offset it had before the push. No walk
    /// carries it, so it stays until something writes 0, 0. An NPC pushed off no tile yet gets a mover on its map data's cell, facing <paramref name="facing"/>. A slide step under way ends at the offset.
    /// </summary>
    public void LeaveOffCentre(string entity, AreaObjectKey key, CellCoord origin, NeighborDirection facing, (int X, int Y) mapOffset, (int X, int Y) offset)
    {
        var mover = _movers.GetValueOrDefault(entity) ?? new AreaAiMover(entity, key, origin, origin, facing) { MapOffset = mapOffset, Rest = mapOffset };
        // The offset of a walk the push ended was dropped with the walk (WO4).
        var before = mover.Carrying ? (X: 0, Y: 0) : mover.Rest;
        _movers[entity] = mover with { Rest = (before.X + offset.X, before.Y + offset.Y), Carrying = false };
        Version++;
    }

    /// <summary>
    /// ARC-DEV-119 (MIG9 S5c): gives a mover the map record and origin a later window holds for the same NPC (a window move keeps the host, so the
    /// movers stay; the T0 record the overlay hides is the new window's). The cell, facing and step stay; none without a mover or with the same record.
    /// </summary>
    public void Rekey(string entity, AreaObjectKey key, CellCoord origin)
    {
        if (!_movers.TryGetValue(entity, out var mover) || (mover.Key == key && mover.Origin == origin)) return;
        _movers[entity] = mover with { Key = key, Origin = origin };
        Version++;
    }

    /// <summary>Turns the NPC toward <paramref name="toward"/> where it stands (no turn on the same cell). A turn in place keeps its pixel offset; one that cuts a walk ends it.</summary>
    public void Face(string entity, AreaObjectKey key, CellCoord origin, CellCoord toward, (int X, int Y) mapOffset = default)
    {
        var at = CellOf(entity, origin);
        if (AreaCombatHost.Facing(at, toward) is not { } facing) return;
        _movers[entity] = _movers.TryGetValue(entity, out var mover) ? mover with { Facing = facing, From = null, StepMs = 0, Rest = mover.Carrying ? (0, 0) : mover.Rest, RestFrom = default, Carrying = false }
            : new AreaAiMover(entity, key, origin, at, facing) { MapOffset = mapOffset, Rest = mapOffset };
        Version++;
    }

    /// <summary>Breaks off the NPC's window jump under way at <paramref name="nowMs"/>: it stands on the centre of the tile it is on (<see cref="AreaAiMover.CellAt"/>, ledger R6352-4). False when none is under way.</summary>
    public bool BreakJump(string entity, long nowMs)
    {
        if (!_movers.TryGetValue(entity, out var mover) || !mover.Jumping || !mover.Stepping(nowMs)) return false;
        _movers[entity] = mover with { Cell = mover.CellAt(nowMs), From = null, StepMs = 0, ShiftMs = null, Rest = (0, 0), RestFrom = (0, 0), Carrying = false };
        Version++;
        return true;
    }

    public void Clear() { _movers.Clear(); Version++; }

    /// <summary>ARC-DEV-359: forgets the NPC's mover (a created critter that left the world); none for an NPC with no mover.</summary>
    public void Remove(string entity)
    {
        if (_movers.Remove(entity)) Version++;
    }

    /// <summary>Ends the slides done by <paramref name="nowMs"/>: the cell a mover left is no longer held. ARC-RENDER-5144: a walk that is over (<paramref name="walksOn"/>
    /// does not hold for the mover) zeroes the offset it carried (0x42B090, ledger WO3 and WO4). Returns the NPCs it did so for.</summary>
    [OriginalFunction(0x42B090, OriginalFunctionScope.Partial)]
    public IReadOnlyList<string> Settle(long nowMs, Func<AreaAiMover, bool>? walksOn = null)
    {
        List<string>? dropped = null;
        foreach (var mover in _movers.Values.Where(m => (m.From is not null || m.Carrying) && m.Progress(nowMs) >= 1).ToArray())
        {
            var on = mover.Carrying && walksOn?.Invoke(mover) == true;
            if (on && mover.From is null) continue;
            _movers[mover.Entity] = mover with { From = null, StepMs = 0, Rest = mover.Carrying && !on ? (0, 0) : mover.Rest, RestFrom = default, Carrying = on };
            if (mover.Carrying && !on) (dropped ??= []).Add(mover.Entity);
            Version++;
        }
        return dropped ?? (IReadOnlyList<string>)[];
    }

    /// <summary>Whether the NPC stands off its map data's cell or pixel offset, or is on its way (its T0 record is moved).</summary>
    public bool IsMoved(string entity) => _movers.TryGetValue(entity, out var mover) && (mover.Cell != mover.Origin || mover.From is not null || mover.Rest != mover.MapOffset);

    /// <summary>The T0 records the movers left (their body is drawn where they stand now).</summary>
    public IEnumerable<AreaObjectKey> Moved => _movers.Values.Where(m => IsMoved(m.Entity)).Select(m => m.Key);

    /// <summary>The world cells the movers hold: the cell each stands on and, during a step, the cell it left. ARC-WORLD-4594: a mover
    /// <paramref name="dead"/> names (by entity) holds none: a dead critter blocks no step in the original (null: every mover holds).</summary>
    public IEnumerable<CellCoord> Held(Func<string, bool>? dead = null)
    {
        foreach (var mover in _movers.Values)
        {
            if (dead?.Invoke(mover.Entity) == true) continue;
            yield return mover.Cell;
            if (mover.From is { } from && from != mover.Cell) yield return from;
        }
    }

    /// <summary>
    /// The movers' T0 body commands (<paramref name="body"/>: the NPC's command on its T0 cell, or null) shifted by the projected offset
    /// of where it stands at <paramref name="nowMs"/> from its T0 cell, ordered and lit at the cell under its anchor (<see cref="AreaAiMover.CellAt"/>); frame, flip and visual stay the T0 body's,
    /// as for the companions.
    /// </summary>
    public IReadOnlyList<AreaDrawCommand> Commands(Func<AreaObjectKey, AreaDrawCommand?> body, long nowMs)
    {
        ArgumentNullException.ThrowIfNull(body);
        var moved = new List<AreaDrawCommand>();
        foreach (var (mover, pose) in PosesOf(nowMs))
        {
            if (body(mover.Key) is not { } command) continue;
            // ARC-RENDER-4992: what the walk has left inside the present cell, the offsets the original lights the object at.
            var (u, v) = mover.AnchorAt(nowMs);
            var step = AreaCritterLights.StepOffset(u - pose.CellX, v - pose.CellY);
            // ARC-RENDER-5144: the visual still carries the map data's offset, so the step's part takes it out once the walk dropped it, and the body ranks by the offset it has (SO3).
            var rest = mover.RestPixels(nowMs);
            // A corpse lies over what is on its tile, whatever its offset (AreaFlatBodies.LieFlat).
            var ranks = rest != mover.MapOffset && command.Phase == 4 ? AreaScenePlan.SameCellRanks(rest.X, rest.Y) : (command.FirstRank, command.SecondRank);
            moved.Add(command with
            {
                Destination = new TerrainRect(checked(command.Destination.X + pose.ShiftX), checked(command.Destination.Y + pose.ShiftY), command.Destination.Width, command.Destination.Height),
                MapX = checked((int)pose.CellX), MapY = checked((int)pose.CellY),
                StepOffsetX = step.X + rest.X - mover.MapOffset.X, StepOffsetY = step.Y + rest.Y - mover.MapOffset.Y,
                FirstRank = ranks.Item1, SecondRank = ranks.Item2,
            });
        }
        return moved.AsReadOnly();
    }

    /// <summary>ARC-DEV-353: where each mover stands at <paramref name="nowMs"/> (the cell under its anchor, <see cref="AreaAiMover.CellAt"/>, and its projected shift from the T0 anchor), the
    /// pose its body command carries and its carried light (<see cref="AreaCritterLights"/>) is stood by.</summary>
    public IReadOnlyList<AreaCritterPose> Poses(long nowMs) => PosesOf(nowMs).Select(pair => pair.Pose).ToArray();

    /// <summary>ARC-AI-1520: where one mover stands at <paramref name="nowMs"/> (null for an NPC that never moved: it stands at its T0 place).</summary>
    public AreaCritterPose? PoseOf(string entity, long nowMs) => _movers.TryGetValue(entity, out var mover) ? PoseOf(mover, nowMs) : null;

    /// <summary>
    /// ARC-RENDER-5382: the anchor what is drawn on one mover's body shares with it at <paramref name="nowMs"/>: the cell under the body's anchor and the pixel offsets there (the map data's offset with the pose's shift from
    /// the T0 place). The original's object draw computes one anchor from the object's tile and its offsets (fields 3 and 4) for the body, the underlays and the overlays (0x43B390, ledger WO5). Null for an NPC that never moved.
    /// </summary>
    public (long CellX, long CellY, int OffsetX, int OffsetY)? StandOf(string entity, long nowMs) => _movers.TryGetValue(entity, out var mover)
        ? AreaCritterLights.Stand(mover.Origin.X, mover.Origin.Y, mover.MapOffset.X, mover.MapOffset.Y, PoseOf(mover, nowMs)) : null;

    private IEnumerable<(AreaAiMover Mover, AreaCritterPose Pose)> PosesOf(long nowMs)
    {
        foreach (var mover in _movers.Values) yield return (mover, PoseOf(mover, nowMs));
    }

    private static AreaCritterPose PoseOf(AreaAiMover mover, long nowMs)
    {
        var (u, v) = mover.AnchorAt(nowMs);
        double du = u - mover.Origin.X, dv = v - mover.Origin.Y;
        int px = (int)Math.Round(40 * (dv - du), MidpointRounding.AwayFromZero), py = (int)Math.Round(20 * (du + dv), MidpointRounding.AwayFromZero);
        var cell = mover.CellAt(nowMs);
        var rest = mover.RestPixels(nowMs);
        return new AreaCritterPose(mover.Key, cell.X, cell.Y, px + rest.X - mover.MapOffset.X, py + rest.Y - mover.MapOffset.Y);
    }
}
