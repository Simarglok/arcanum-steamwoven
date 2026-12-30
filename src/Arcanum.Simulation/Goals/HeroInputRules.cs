using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;

namespace Arcanum.Simulation.Goals;

/// <summary>What the rotate starter 0x433440 does for an object that should face a rotation (ARC-DEV-145, GT100).</summary>
public enum RotateStartVerdict
{
    /// <summary>A null object: the starter answers 0 and starts nothing.</summary>
    NoObject,
    /// <summary>The art already faces the target: nothing starts.</summary>
    AlreadyFacing,
    /// <summary>The object is not active (destroyed or off, dead, unconscious, stunned, paralysed or stoned): nothing starts.</summary>
    NotActive,
    /// <summary>A round runs and the object is not the current participant: nothing starts.</summary>
    NotParticipant,
    /// <summary>The object runs a main goal (an overlay does not count): nothing starts, and a fidget has no goal 53 from here.</summary>
    MainRunBusy,
    /// <summary>Goal 53 starts (interrupting runs of priority 2 or less at its own level).</summary>
    Start,
}

/// <summary>The facts the rotate starter's gates read (ARC-DEV-145).</summary>
/// <param name="HasObject">The object exists.</param>
/// <param name="Facing">The art's rotation 0..7 now.</param>
/// <param name="Target">The rotation asked for, 0..7.</param>
/// <param name="Active">0x45D790: not destroyed or off, dead, unconscious, stunned, paralysed or stoned.</param>
/// <param name="InRound">A turn-based round runs (0x4B6D70).</param>
/// <param name="IsCurrentParticipant">The object is the round's current participant (0x4B6D80); read only in a round.</param>
/// <param name="HasMainRun">The object runs a goal that is not an overlay (0x423300).</param>
public readonly record struct RotateStartFacts(bool HasObject, int Facing, int Target, bool Active, bool InRound, bool IsCurrentParticipant, bool HasMainRun);

/// <summary>What the game view's right release does after its combat-mode or concealment part (RR5, GT101), for the hero.</summary>
/// <param name="Interrupted">The level-3 interrupt of the hero's runs went through (no run of priority 4 or 5 refused).</param>
/// <param name="Turn">The rotate starter's verdict for the turn toward the pointer; <see cref="RotateStartVerdict.NoObject"/> when the tail stopped before it.</param>
/// <param name="Rotation">The rotation toward the pointer's tile, 0..7; null without a turn (a refused interrupt, a pointer off the game view or off the map).</param>
/// <param name="WritesFacing">ARC-COMBAT-4100: the hero holds a fidget run, so <paramref name="Rotation"/> is written to its art at once; the rotate starter is not asked (<paramref name="Turn"/> stays <see cref="RotateStartVerdict.NoObject"/>).</param>
public readonly record struct RightReleaseTail(bool Interrupted, RotateStartVerdict Turn, int? Rotation, bool WritesFacing = false)
{
    /// <summary>Goal 53 starts.</summary>
    public bool StartsTurn => Turn == RotateStartVerdict.Start;
}

/// <summary>
/// ARC-DEV-145 (MIG13 S10a): the pure rules of the hero's input that the request boundary applies: the always-run rule, the rotate goal
/// (53) and the right release's tail. Godot-free; the executable's reading is the S10 read of <c>docs/architecture/goal-table.md</c>.
/// </summary>
public static class HeroInputRules
{
    /// <summary>The level the right release interrupts the hero at (RR5): it ends runs of priority 3 or less and is refused by a run of priority 4 or 5.</summary>
    public const int RightReleaseLevel = 3;

    /// <summary>Game milliseconds between two 45-degree steps of goal 53 (the node's 30 ms restart, GT102).</summary>
    public const int RotateStepMs = 30;

    /// <summary>
    /// 0x4304C0: whether a walk the hero starts is a run. With the Always Run option on it runs unless Ctrl is held; with it off it
    /// runs while Ctrl is held or the Num Lock toggle is on (GS25). The starter then also needs encumbrance below 4 (L2–L4), which the
    /// caller reads.
    /// </summary>
    [OriginalFunction(0x4304C0, OriginalFunctionScope.Full)]
    public static bool AlwaysRun(bool option, bool ctrl, bool numLock) => option ? !ctrl : ctrl || numLock;

    /// <summary>The gates of the rotate starter 0x433440 in the order the original tests them (GT100).</summary>
    [OriginalFunction(0x433440, OriginalFunctionScope.Partial)]
    public static RotateStartVerdict RotateStart(RotateStartFacts facts)
    {
        if (!facts.HasObject) return RotateStartVerdict.NoObject;
        if (facts.Facing == facts.Target) return RotateStartVerdict.AlreadyFacing;
        if (!facts.Active) return RotateStartVerdict.NotActive;
        if (facts.InRound && !facts.IsCurrentParticipant) return RotateStartVerdict.NotParticipant;
        return facts.HasMainRun ? RotateStartVerdict.MainRunBusy : RotateStartVerdict.Start;
    }

    /// <summary>
    /// One step of goal 53's node 0x42C440: the rotation 0..7 one 45-degree step toward <paramref name="target"/> the short way (a 180-degree
    /// tie turns by −1 when the current rotation is the larger, by +1 otherwise), or <paramref name="current"/> when they are equal.
    /// </summary>
    [OriginalFunction(0x42C440, OriginalFunctionScope.Partial)]
    public static int RotateStep(int current, int target)
    {
        CheckRotation(current); CheckRotation(target);
        var diff = current - target;
        if (diff == 0) return current;
        var step = diff switch { >= 1 and <= 4 => -1, >= 5 and <= 7 => 1, <= -1 and >= -4 => 1, _ => -1 };
        return (current + step + 8) % 8;
    }

    /// <summary>
    /// The right release's tail (RR5, GT101), after the combat-mode or concealment part: the hero's runs are interrupted at level 3, and a
    /// refusal (a run of priority 4 or 5, such as a spell attempt) ends the tail; otherwise the idle restart (0x4B4320, the caller's) runs and
    /// the hero turns toward the pointer's tile (<c>0x4B8D50</c>: the same tile gives rotation 5): while it holds a fidget run the rotation is
    /// written to its art directly, with no gate and no equality test (ARC-COMBAT-4100, ATB35); without a main run the rotate starter is asked.
    /// </summary>
    /// <param name="highestRunPriority">The highest priority among the hero's runs whose current goal is no overlay now (0 for none; the hero's viewer-hosted action is priority 2 walking, 3 any ordinary action, 4 casting).</param>
    /// <param name="hero">The hero's cell; null when it has none on the map (no turn).</param>
    /// <param name="pointer">The tile under the pointer; null when the pointer is off the game view or off the map (no turn).</param>
    /// <param name="facing">The art's rotation now.</param>
    /// <param name="active">0x45D790 for the hero.</param>
    /// <param name="inRound">A round runs.</param>
    /// <param name="isCurrentParticipant">The hero is the round's current participant.</param>
    /// <param name="holdsFidget">The hero's main run is the fidget (goal 2) as it stands after the interrupt and the idle restart.</param>
    /// <param name="hasMainRun">The hero still has a main run after the interrupt (0x423300): one whose current goal is a no-interrupt goal (a door being opened within a use). It gets no turn.</param>
    public static RightReleaseTail RightReleaseTailOf(int highestRunPriority, CellCoord? hero, CellCoord? pointer, int facing, bool active, bool inRound, bool isCurrentParticipant, bool holdsFidget = false, bool hasMainRun = false)
    {
        if (highestRunPriority > RightReleaseLevel) return new(false, RotateStartVerdict.NoObject, null);
        if (hero is not { } from || pointer is not { } tile) return new(true, RotateStartVerdict.NoObject, null);
        var target = LineOfFireRules.Rotation(from, tile);
        if (holdsFidget) return new(true, RotateStartVerdict.NoObject, target, WritesFacing: true);
        var verdict = RotateStart(new(true, facing, target, active, inRound, isCurrentParticipant, hasMainRun));
        return new(true, verdict, target);
    }

    /// <summary>How far ahead of the hero the stick's held walk puts its tile, in cells (a walk segment, <see cref="RouteLimits.SegmentMaximum"/>).</summary>
    public const int HeldWalkReach = RouteLimits.SegmentMaximum;

    /// <summary>
    /// ARC-DEV-147 (Steamwoven's own mapping, the original has no stick): the tile a stick held toward <paramref name="direction"/> asks the hero to walk to, the farthest cell within <see cref="HeldWalkReach"/>
    /// cells straight ahead of <paramref name="from"/> that <paramref name="contains"/> accepts; null when the first cell is outside. A held walk is a straight line (the run is marked as a flight), so the cells between are
    /// the stick's line and the grid's own refusals stop the hero at a wall.
    /// </summary>
    public static CellCoord? HeldWalkTarget(CellCoord from, NeighborDirection direction, Func<CellCoord, bool> contains)
    {
        ArgumentNullException.ThrowIfNull(contains);
        CellCoord? target = null;
        var at = from;
        for (var i = 0; i < HeldWalkReach; i++)
        {
            var next = RoutePlanner.Neighbor(at, direction);
            if (!contains(next)) break;
            target = at = next;
        }
        return target;
    }

    /// <summary>Milliseconds a held button must have been down since its last record before the polled mouse posts the next repeat (0x4FF5A0: more than 250 ms since the button's stamp, GT106).</summary>
    public const int HeldRepeatMs = 250;

    /// <summary>
    /// ARC-DEV-147 (GT106): whether a held input posts its next repeat: more than <see cref="HeldRepeatMs"/> milliseconds have passed since its last record (the press, or the last repeat). Every repeat is an ordinary press
    /// of the game view (GT107): the same gates, the same starter. The stick also asks again at once when it turns to another direction (a new deflection is a new press, Steamwoven's decision), which the caller decides.
    /// </summary>
    [OriginalFunction(0x4FF5A0, OriginalFunctionScope.Partial)]
    public static bool HeldRepeatDue(double elapsedMs) => elapsedMs > HeldRepeatMs;

    /// <summary>What the stick's held walk does in a frame (<see cref="HeldStick"/>).</summary>
    public enum HeldStickAction
    {
        /// <summary>Nothing: no stick, or the walk it asked for goes on.</summary>
        None,
        /// <summary>The stick was let go (or a gate of the frame holds the hero): the held walk ends.</summary>
        Release,
        /// <summary>The stick asks for its walk: it was pressed, it turned, or the repeat is due.</summary>
        Ask,
    }

    /// <summary>
    /// ARC-DEV-147: one frame of the stick's held walk. <paramref name="direction"/> is the stick's resolved direction (null: neutral, or a gate of the frame holds the hero), <paramref name="held"/> whether the stick was
    /// held in the frame before, <paramref name="askedDirection"/> and <paramref name="elapsedMs"/> the direction of its last ask and the time since (null: none yet). A neutral stick that was held releases; a stick
    /// that was not held, or turned, asks at once; a held stick asks again once more than <see cref="HeldRepeatMs"/> ms have passed (<see cref="HeldRepeatDue"/>), and at once when the clock went back.
    /// <paramref name="gaitChanged"/>: the stick asks for another gait than its last request did, which is asked at once.
    /// </summary>
    public static HeldStickAction HeldStick(NeighborDirection? direction, bool held, NeighborDirection? askedDirection, double? elapsedMs, bool gaitChanged = false)
    {
        if (direction is not { } d) return held ? HeldStickAction.Release : HeldStickAction.None;
        if (!held || gaitChanged || askedDirection != d || elapsedMs is not { } elapsed || elapsed < 0) return HeldStickAction.Ask;
        return HeldRepeatDue(elapsed) ? HeldStickAction.Ask : HeldStickAction.None;
    }

    private static void CheckRotation(int rotation)
    {
        if (rotation is < 0 or > 7) throw new ArgumentOutOfRangeException(nameof(rotation), rotation, "A rotation is 0..7.");
    }
}
