namespace Arcanum.Simulation.Skills;

/// <summary>
/// The lines of <c>mes\skill_ui.mes</c> that tell the player how a repair, an attempt at a lock or the work on a trap ended (ledger ARC-UI-6770). The skill run tells a success or a failure and nothing of a critical
/// result.
/// </summary>
public static class SkillResultLines
{
    public const int Success = PickPocketRules.SuccessLine, Failure = PickPocketRules.FailureLine, NothingToRepair = 505,
        LockSuccess = 550, LockFailure = 551, TrapSuccess = 560, TrapFailure = 561;

    /// <summary>The numbers above.</summary>
    public static IReadOnlyList<int> All { get; } = [Success, Failure, NothingToRepair, LockSuccess, LockFailure, TrapSuccess, TrapFailure];

    /// <summary>The line floats in white; the others in red.</summary>
    public static bool Good(int line) => line is Success or LockSuccess or TrapSuccess;
}
