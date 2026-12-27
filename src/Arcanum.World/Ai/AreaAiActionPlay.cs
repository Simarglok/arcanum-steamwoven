using Arcanum.Simulation.Animation;
using Arcanum.Simulation.Goals;

namespace Arcanum.World;

/// <summary>
/// The body clip of an NPC's action goal (the skill 34 and 86, the throw 37, the cast 83) as the AI host started it: at <see cref="StartMs"/> on the host's animation clock, for the run <see cref="Run"/>, with the ART read and its
/// <see cref="ActionClip"/>. It belongs to its run: whatever ends the run (a refused attempt, an interrupt, a death) ends the picture.
/// </summary>
public sealed record AreaAiActionPlay(GoalHandle Run, long StartMs, AreaAiAttackArt Art, ActionClip Clip)
{
    /// <summary>The frame shown at <paramref name="nowMs"/>, or null before the start and once the goal has its stand again.</summary>
    public int? Frame(long nowMs) => nowMs < StartMs || nowMs >= StartMs + Clip.WholeMs ? null : Clip.FrameAt(nowMs - StartMs);
}
