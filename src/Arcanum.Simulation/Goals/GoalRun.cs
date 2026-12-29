using System.Collections.Immutable;
using Arcanum.Simulation.Movement;

namespace Arcanum.Simulation.Goals;

/// <summary>Flags of a goal frame (the original's frame flags, the integer parameter at +0x70, ledger GS5).</summary>
[Flags]
public enum GoalFrameFlags
{
    None = 0,
    /// <summary>0x1: the plant flag of the pick pocket starter (GT141), ORed into the frame's flag word.</summary>
    Plant = 0x1,
    /// <summary>0x80: the goal is "not counted" (TL39): the run's current goal being so keeps the run out of the significant-goal count and the round-start sweep.</summary>
    NotCounted = 0x80,
    /// <summary>0x1000: set by the follow starter.</summary>
    Follow = 0x1000,
    /// <summary>0x10 of the original's run flags, kept on the frame (ARC-DEV-137): the goal's animation is playing, so its first node steps a frame instead of starting it.</summary>
    Playing = 0x10,
    /// <summary>0x4 of the original's run flags, kept on the frame like <see cref="Playing"/> (ARC-DEV-143, GT72): the eye candy's timing part reached its ART action frame (set by the step, never cleared).</summary>
    ActionReached = 0x4,
    /// <summary>0x8 of the original's run flags, kept on the frame (ARC-DEV-143): the callback gate (0x42CAA0) fired once; never cleared, so a callback eye candy calls back once per run.</summary>
    ActionHandled = 0x8,
    /// <summary>0x20: the hover (goal 44) is raised (ARC-DEV-143, GT69): set by its begin, cleared by its finish.</summary>
    Raised = 0x20,
    /// <summary>0x40: the eye candy has begun (ARC-DEV-143, GT68): its overlay parts are placed; node 1 then steps instead of beginning.</summary>
    Begun = 0x40,
    /// <summary>0x800: the eye candy begins at a random frame (the play flag <c>random_start</c>, GT70).</summary>
    RandomStart = 0x800,
    /// <summary>0x2000 of the original's run flags, kept on the frame like <see cref="Playing"/>: the eye candy found its overlay entries at its first begin and keeps them (GT68).</summary>
    OverlaysFound = 0x2000,
    /// <summary>0x4000: the eye candy's fire damage is normal damage (the play flag <c>ice_dmg</c>, GT70, GT74).</summary>
    NormalDamage = 0x4000,
    /// <summary>0x10000 (Steamwoven, not the original's): the hero's walk goal hands its destination to the viewer's route follower (a far or corridor goal: ARC-DEV-149, S10b-2b); the goal waits while the route follows it.</summary>
    RouteFollow = 0x10000,
    /// <summary>0x20000 (Steamwoven, not the original's): a script's walk to (69) or run to (74) commands this walk's destination (ARC-SCRIPT-4159, ledger SW1), so the run plans and steps as the original in both rule
    /// modes. Kept on the bottom frame; a script's retarget sets it and another starter's new destination clears it. A save writes it.</summary>
    ScriptWalk = 0x20000,
}

/// <summary>
/// One goal of a run's stack, typed (ARC-DEV-131, docs/architecture/goal-table.md §3.1): the original's 21 parameter slots become the fields the
/// goals read. Every field is a plain value (the object parameters are session entity strings, the locations cells) so a save can hold a stack
/// unchanged (MIG14). It widened the NPC executor's former <c>AiGoalFrame</c> with <see cref="Flags"/>, and S4 (ARC-DEV-134) replaced that record by this one.
/// </summary>
public sealed record GoalFrame
{
    private readonly GoalType goal;
    private readonly int range;
    private readonly ImmutableArray<CellCoord> path = [];

    public GoalFrame(GoalType goal, string? target = null, CellCoord? tile = null, int range = 0, int? sound = null)
    {
        if (!GoalTypes.IsDefined((int)goal)) throw new ArgumentOutOfRangeException(nameof(goal));
        if (range < 0) throw new ArgumentOutOfRangeException(nameof(range));
        Goal = goal; Target = target; Tile = tile; Range = range; Sound = sound;
    }

    public GoalType Goal
    {
        get => goal;
        init => goal = GoalTypes.IsDefined((int)value) ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }
    /// <summary>The node the goal continues at; a goal starts and restarts at 1.</summary>
    public int Node { get; init; } = 1;
    /// <summary>The goal's object (object parameter 1): the attack's target, the flight's source, the follower's leader.</summary>
    public string? Target { get; init; }
    /// <summary>The goal's item (an object parameter): the item of an item use, a skill's tool, a throw or a pickup.</summary>
    public string? Item { get; init; }
    /// <summary>The goal's destination location (parameter 5): the walk's and the run's destination tile.</summary>
    public CellCoord? Tile { get; init; }
    /// <summary>The goal's range in tiles (the attack's approach 1, the flight's 9, the follower's 2 or 5).</summary>
    public int Range
    {
        get => range;
        init => range = value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }
    /// <summary>The attack's alerted sound, played once when the approach starts moving and then cleared.</summary>
    public int? Sound { get; init; }
    /// <summary>The skill of a skill goal (the original's skill numbers: 5 pickpocket, 10 heal, 14 pick locks).</summary>
    public int? Skill { get; init; }
    /// <summary>The magic run a casting goal plays (the cast host's run slot).</summary>
    public int? SpellRun { get; init; }
    /// <summary>The walk goals' planned segment, else empty.</summary>
    public ImmutableArray<CellCoord> Path
    {
        get => path;
        init => path = value.IsDefault ? [] : value;
    }
    /// <summary>The next step of <see cref="Path"/>.</summary>
    public int PathIndex { get; init; }
    /// <summary>The target's tile when the segment was planned (the approach walks stop when it changes). ARC-WORLD-3992: on a hero's walk goal that follows the host's route (<see cref="GoalFrameFlags.RouteFollow"/>), the hero's tile when the route follower was handed the goal.</summary>
    public CellCoord? PlannedTargetTile { get; init; }
    /// <summary>The wait from the action frame to the animation's end, in game milliseconds (also the action goals' rest after their action frame).</summary>
    public int RestMs { get; init; }
    /// <summary>The frame flags (<see cref="GoalFrameFlags"/>).</summary>
    public GoalFrameFlags Flags { get; init; }
    /// <summary>ARC-DEV-137 (MIG13 S6): the animation a critter-state goal plays (parameter slot 8 or 14: the stun's 23, the fall's 7, the get-up's 8, the kill's dying animation 7, 17..19), 0 when none.</summary>
    public int Animation { get; init; }
    /// <summary>ARC-DEV-137: the frame of <see cref="Animation"/> the critter shows now (the animation step's own counter).</summary>
    public int FrameIndex { get; init; }
    /// <summary>ARC-DEV-137: the stun's countdown (parameter slot 18): how many plays or skipped turns the stun still lasts.</summary>
    public int Count { get; init; }
    /// <summary>ARC-SCRIPT-2752 (ledger SX3, SX4): the invocation modifier of the use-item-with-skill goal 40, which the starter 0x4352C0 is handed and the node 0x428E10 reads. It shares <see cref="Count"/>'s slot (the stun goal never holds a skill), so a save keeps it with no new field.</summary>
    public int Modifier { get => Count; init => Count = value; }
    /// <summary>ARC-DEV-139 (MIG13 S8): the straight-flight goals' path flag (the run's +0xC00 bit 0x1, GT58): set, the goal's next node 2 builds its line (the original sets it at the table's init, on every free and
    /// when a retarget writes a new destination); the line builder clears it. A goal 28 frame is built with it set.</summary>
    public bool PathPending { get; init; }
    /// <summary>ARC-DEV-142 (MIG13 S9a): the scenery loop's last distance answer (the run's slot 17, GT75): the player character was within 30 tiles when the loop last measured.</summary>
    public bool Near { get; init; }
    /// <summary>ARC-DEV-143 (MIG13 S9b): the eye candy a goal 45–48, 58, 59, 75 or 76 plays (the run's slots 8, 9, 11, 14–17, GT68, GT70), else null. A looping eye candy has <see cref="GoalFrameFlags.NotCounted"/> set (the original's 0x80 is both).</summary>
    public GoalEyeCandy? EyeCandy { get; init; }
    /// <summary>ARC-DEV-144 (MIG13 S9c): the burning goals' round gate (the frame's slot 19, GT94): the id of the turn-based round the run last burned in, 0 for a fresh run; a burn in the same round hurts nobody.</summary>
    public int FireRound { get; init; }
    /// <summary>ARC-DEV-146 (MIG13 S10b): the rotate goal's (53) target rotation 0..7 (the frame's slot 14, GT100); 0 for any other goal.</summary>
    public int Rotation { get; init; }
    /// <summary>ARC-COMBAT-5395 (0x430FC0, the frame's +0x90): the run steps in combat mode counted toward the next fatigue charge. A pushed walk step (goals 5, 61, 80) starts from its parent's count, and only a
    /// retarget hands the count back to the parent, so an ordinary segment end (at most 8 steps) loses it, as in the original. The hero's walk step holds only the count it started from; the host counts its steps.
    /// Not saved: a restored walk counts from 0.</summary>
    public int RunSteps { get; init; }
}

/// <summary>
/// ARC-DEV-143 (MIG13 S9b, docs/architecture/goal-table.md §3.5, GT68, GT70): the typed slots of an eye-candy goal (the original's slots 4, 8, 11, 14, 15 and 17): the art id of the entry's frame 0, the entry (the list and the index in it, <see cref="Arcanum.Simulation.Magic.EyeCandyEntryRef"/>; list 0 is the spell list the spells' runs and every earlier save hold), the tag (the magic-tech
/// run's id, or −1) the callbacks and the removal compare, the frame the timing part shows now, the frame the background shows beside a foreground, and the object that caused it (the fire damage's source). A plain value, so a save can hold a stack unchanged (MIG14).
/// </summary>
public sealed record GoalEyeCandy(uint Art, int Entry, int Tag, string? Source = null, int Frame = 0, int BackgroundFrame = 0);

/// <summary>The run flags the table models (the original's run flags at +0xC, ledger GS6); the numbers are the original's. In use is a slot being filled and done is <see cref="GoalRun.Done"/>.</summary>
[Flags]
public enum GoalRunFlags
{
    None = 0,
    /// <summary>0x4: the action frame was reached.</summary>
    ActionFrameReached = 0x4,
    /// <summary>0x8: the action frame was handled.</summary>
    ActionFrameHandled = 0x8,
    /// <summary>0x40: the run walks running.</summary>
    Running = 0x40,
    /// <summary>0x100: set after a click with Shift; the walk step then answers 0 at once, so the run does not walk ("act from where you stand", inference).</summary>
    NoWalk = 0x100,
    /// <summary>0x400: a flight: path requests relax their mask and the move-away nodes test it.</summary>
    Flight = 0x400,
    /// <summary>0x4000: the approach may end beside an occupied tile.</summary>
    NearOccupied = 0x4000,
    /// <summary>0x8000: the run was killed (GS21): its end nodes do nothing.</summary>
    Killed = 0x8000,
    /// <summary>0x80000 (ARC-WORLD-4875, 0x4305D0): the hero's walk is a town-map route travel; the view follows it by jumps. Set only by the town travel (0x5618B0 through 0x436D20); the run carries it into a save.</summary>
    TravelFollow = 0x80000,
}

/// <summary>The run's path-block flags (+0xC00).</summary>
[Flags]
public enum GoalPathFlags
{
    None = 0,
    /// <summary>0x4: the walk re-plans its path (set by a retarget in place, GS14).</summary>
    Replan = 0x4,
    /// <summary>ARC-WORLD-4965: Steamwoven's own, never saved: the replan flag of a load (the hero's walk is restored planning again, the step under way is not saved), which is no retarget: node 5 of goal 5
    /// charges no step cost for it, and the plan clears it with <see cref="Replan"/>.</summary>
    LoadReplan = 0x1000,
}

/// <summary>A run's handle: its slot and its run id (the original's third word, the change counter, is 0 in single player and not kept). A freed slot's id is cleared, so an old handle never matches (GS1).</summary>
public readonly record struct GoalHandle(int Slot, int RunId);

/// <summary>
/// One goal run: the original's run slot (ledger GS1) as an immutable value (ARC-DEV-131). It belongs to an <see cref="Owner"/> (the object's session
/// entity string; a run never holds a reference) and holds a stack of at most <see cref="MaxFrames"/> goal frames, bottom first. A run
/// always has a goal (the original's empty run is never kept: popping the bottom goal ends the run). The table stores it; the stepper returns the next one.
/// </summary>
public sealed record GoalRun
{
    /// <summary>The goal stack's depth limit (GS1, GS5).</summary>
    public const int MaxFrames = 8;
    /// <summary>The pace of a run whose art has no frame rate: 100 ms (the original's default, GS1).</summary>
    public const int DefaultPaceMs = 100;

    public GoalRun(string owner, GoalHandle handle, GoalFrame bottom, GoalRunFlags flags = GoalRunFlags.None, long dueMs = 0, int paceMs = DefaultPaceMs)
    {
        ArgumentException.ThrowIfNullOrEmpty(owner);
        ArgumentNullException.ThrowIfNull(bottom);
        if (!GoalDescriptors.Has(bottom.Goal)) throw new ArgumentException($"goal {(int)bottom.Goal} has no descriptor", nameof(bottom));
        ArgumentOutOfRangeException.ThrowIfNegative(paceMs);
        Owner = owner; Handle = handle; Frames = [bottom]; Flags = flags; DueMs = dueMs; PaceMs = paceMs;
    }

    public string Owner { get; }
    public GoalHandle Handle { get; }
    /// <summary>The goal stack, bottom first: 1..<see cref="MaxFrames"/> goals.</summary>
    public ImmutableArray<GoalFrame> Frames { get; private init; }
    public GoalRunFlags Flags { get; init; }
    public GoalPathFlags PathFlags { get; init; }
    /// <summary>The run is done (run flag 0x2): an interrupt of the stepped run marks it and the stepper ends it; every query skips a done run.</summary>
    public bool Done { get; init; }
    /// <summary>The animation-clock time of the run's next step, in milliseconds.</summary>
    public long DueMs { get; init; }
    /// <summary>The run's pace in milliseconds (1000 / the art's frame rate, 100 without one).</summary>
    public int PaceMs { get; init; }

    /// <summary>The bottom goal: the one the run was started with (the main-run test, the aliases and the carry read it).</summary>
    public GoalFrame Bottom => Frames[0];
    /// <summary>The current goal: the top of the stack (the interrupt rule and the idle test read it).</summary>
    public GoalFrame Top => Frames[^1];
    public int Depth => Frames.Length;

    /// <summary>
    /// The run as a walk: without the run flag, and with goal 3 in place of goal 4, whose extra first node would set the flag again at the next plan. Goal 3 has
    /// the other nodes one place earlier, so the walk goes on where it is.
    /// </summary>
    public GoalRun Slowed() => (Flags & GoalRunFlags.Running) == 0 && Frames.All(frame => frame.Goal != GoalType.RunToTile) ? this : WithFrames([.. Frames.Select(frame => frame.Goal == GoalType.RunToTile ? frame with { Goal = GoalType.MoveToTile, Node = Math.Max(1, frame.Node - 1) } : frame)])
        with { Flags = Flags & ~GoalRunFlags.Running };

    /// <summary>
    /// The run with another goal stack (the stepper's push and pop): 1..8 goals, each with a descriptor. The original reads the descriptor of the current goal in every
    /// rule and has no way to start goal 13 or 22 (Q5 asks whether the door goals push 13), so the model keeps no such goal on a stack: the interrupt rule always has a descriptor to read.
    /// </summary>
    public GoalRun WithFrames(ImmutableArray<GoalFrame> frames)
    {
        if (frames.IsDefaultOrEmpty || frames.Length > MaxFrames) throw new ArgumentOutOfRangeException(nameof(frames), "a run holds 1..8 goals");
        foreach (var frame in frames)
        {
            ArgumentNullException.ThrowIfNull(frame);
            if (!GoalDescriptors.Has(frame.Goal)) throw new ArgumentException($"goal {(int)frame.Goal} has no descriptor", nameof(frames));
        }
        return this with { Frames = frames };
    }

    /// <summary>
    /// Whether the run's current goal is "not counted" (0x44C9A0): its descriptor's flag or its frame's flag 0x80. The round-start sweep skips such a run
    /// and the significant-goal count leaves it out.
    /// </summary>
    [OriginalFunction(0x44C9A0, OriginalFunctionScope.Full)]
    public bool CurrentGoalNotCounted() =>
        GoalDescriptors.Of(Top.Goal)?.NotCounted == true || (Top.Flags & GoalFrameFlags.NotCounted) != 0;
}
