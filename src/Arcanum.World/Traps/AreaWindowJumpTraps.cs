using Arcanum.Session;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>A window jump and the trap on its far tile (ledger R6352-2): the walk's trap test is in the walk step (0x4305D0), which the jump's change of tile (0x42F000) does not run, so in Original it neither looks for the
/// trap nor sets it off; for the hero and a companion on its own walk (the AI host's walkers ask the same switch in their goals).</summary>
public static class AreaWindowJumpTraps
{
    /// <summary>Whether the step about to begin passes the traps of its tile by.</summary>
    public static bool Passes(GameSessionOwner? session, AreaGridSession grid, AdmissionKey step)
    {
        ArgumentNullException.ThrowIfNull(grid);
        return session?.Rules.Combat.WindowJumpPassesTraps == true && grid.JumpsWindow(step.From, step.To, step.Direction);
    }

    /// <summary>Whether the step that began passed the traps of its tile by.</summary>
    public static bool Passed(GameSessionOwner? session, AreaGridStepEvidence step)
    {
        ArgumentNullException.ThrowIfNull(step);
        return step.Assessment.WindowJump is not null && session?.Rules.Combat.WindowJumpPassesTraps == true;
    }
}
