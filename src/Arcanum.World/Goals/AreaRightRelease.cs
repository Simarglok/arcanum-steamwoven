using Arcanum.Session;
using Arcanum.Simulation.Combat;

namespace Arcanum.World;

/// <summary>What a right release of the game view did: the action on the hero's mode and the tail's result.</summary>
public sealed record AreaRightReleaseResult(RightReleaseAction Action, HeroRequestResult Tail);

/// <summary>
/// ARC-COMBAT-022 (ledger RR1–RR5, ARC-COMBAT-4100): the composition of the game view's right release past the viewer's own guards (input open, no armed targeting), shared with the headless
/// scenarios: only on the hero's own turn-based subturn, the action of <see cref="RealTimeCombatRules.RightRelease"/> on the hero as it stands, then the hero request tail
/// (<see cref="StopRequest"/>). The caller supplies the toggle of combat mode and of concealment, which carry its own notices.
/// </summary>
public static class AreaRightRelease
{
    /// <summary>Null when the release is not the hero's to take (no hero, or another combatant's subturn).</summary>
    public static AreaRightReleaseResult? Apply(GameSessionOwner session, bool lying, bool idle, bool fidgeting, Action<RightReleaseAction> chosen,
        Action toggleCombatMode, Action leaveConcealment, Func<HeroRequestResult> tail)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(chosen);
        ArgumentNullException.ThrowIfNull(toggleCombatMode);
        ArgumentNullException.ThrowIfNull(leaveConcealment);
        ArgumentNullException.ThrowIfNull(tail);
        if (session.QueryHeroLife() is not { } life) return null;
        if (session.QueryCombatRound() is { } round && !round.Actor.IsHero) return null;
        // A held fidget does not count as animating: the original toggles when the first run is the fidget or there is no main run (ARC-COMBAT-4100).
        var action = RealTimeCombatRules.RightRelease(new(life.Status.IsActive, lying, session.QueryCombatMode(SessionCombatant.Hero),
            session.IsConcealed(SessionCombatant.Hero), Animating: !idle, Fidgeting: fidgeting));
        chosen(action);
        if (action == RightReleaseAction.ToggleCombatMode) toggleCombatMode();
        else if (action == RightReleaseAction.LeaveConcealment) leaveConcealment();
        // ARC-DEV-145 (RR5, GT101): then, in both cases, the tail: the runs are interrupted at level 3, the idle fidget restarts and the hero turns toward the pointer.
        return new(action, tail());
    }
}
