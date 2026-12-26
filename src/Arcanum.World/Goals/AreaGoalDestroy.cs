using Arcanum.Session;

namespace Arcanum.World;

/// <summary>ARC-MAGIC-5821: what goal 32 did to its object (<see cref="AreaUseScriptHost.DestroyByGoal"/>).</summary>
public enum AreaGoalDestroyOutcome
{
    /// <summary>The object is destroyed, by the goal or by its own destroy script.</summary>
    Destroyed,
    /// <summary>It was destroyed before (a container breaks inside the damage step), or its destroy script is running.</summary>
    Gone,
    /// <summary>Its destroy script answered 0: the object stays, switched off.</summary>
    Kept,
    /// <summary>Steamwoven only (MG49): the creature lives, so it stays as it is.</summary>
    Alive,
    /// <summary>The destroy script did not apply, or the session has no room for the drops: nothing was destroyed.</summary>
    Refused,
    /// <summary>The hero, or an object the shown map holds no row of.</summary>
    NoObject,
}

/// <summary>ARC-MAGIC-5821: the outcome of goal 32, with the lines the remove-item scripts of the dropped items printed.</summary>
public sealed record AreaGoalDestroy(AreaGoalDestroyOutcome Outcome)
{
    public IReadOnlyList<SessionScriptMessage> Messages { get; init; } = [];
}
