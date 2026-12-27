namespace Arcanum.Simulation.Animation;

/// <summary>
/// The clip a critter's body plays for an action goal, for the hero and an NPC alike: the frame shown at a moment, when the action frame comes and how long the goal waits for the end. The numbers are the
/// ART header's own (frames, action frame, rate); neither speed, haste nor load changes them (ledger R5753-8).
/// </summary>
/// <param name="Frames">The frames of one facing.</param>
/// <param name="ActionFrame">The frame (from 0) whose showing runs a goal's effect; a goal that acts before its clip (86) does not read it.</param>
/// <param name="PauseMs">Milliseconds between two frames.</param>
public readonly record struct ActionClip(int Frames, int ActionFrame, int PauseMs)
{
    /// <summary>The frame after the action frame comes at once instead of a pause later, so the rest of the clip is a pause shorter: a cast that lets no missile fly (goal 83, ledger R6284-3).</summary>
    public bool GoesOnAtOnce { get; init; }

    /// <summary>The animation number of a skill (the attempt goals 34, 67 and 86). Its ART is named without weapon and shield, as every animation from 6 to 19 is, and no other ART stands in for a missing one.</summary>
    public const int SkillAnimation = 12;

    /// <summary>The pause when the ART's header does not read.</summary>
    public const int UnreadPauseMs = 100;

    /// <summary>The clip of an ART: 1000 / its rate, a whole number.</summary>
    public static ActionClip Of(int frames, int actionFrame, int framesPerSecond)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(frames, 1);
        return new(frames, actionFrame, framesPerSecond > 0 ? Math.Max(1000 / framesPerSecond, 1) : UnreadPauseMs);
    }

    /// <summary>The frame shown <paramref name="elapsedMs"/> after the start: the first step comes at once, so frame 1 is the first one seen; the last frame stays.</summary>
    public int FrameAt(long elapsedMs) => (int)Math.Min(Math.Max(elapsedMs, 0) / PauseMs + (GoesOnAtOnce && ReachesActionFrame && elapsedMs >= ActionMs ? 2 : 1), Frames - 1);

    /// <summary>Whether the clip shows its action frame as one: frame 0 is never stepped onto, and a frame past the last does not come.</summary>
    public bool ReachesActionFrame => ActionFrame >= 1 && ActionFrame < Frames;

    /// <summary>Milliseconds from the start to the showing of the action frame.</summary>
    public int ActionMs => Math.Max(ActionFrame - 1, 0) * PauseMs;

    /// <summary>Milliseconds from the start to the stand: the step on the last frame ends the clip, and the goal waits one more pause.</summary>
    public int WholeMs => (Frames - (GoesOnAtOnce && ReachesActionFrame ? 1 : 0)) * PauseMs;
}
