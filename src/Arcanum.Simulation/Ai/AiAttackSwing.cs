using Arcanum.Simulation.Combat;

namespace Arcanum.Simulation.Ai;

/// <summary>
/// The attack animation's timing: game milliseconds to its action frame, then to its end (with the pause, RT8). <see cref="Failed"/>
/// (ARC-COMBAT-1932, node 0x42B9C0): the attacker's attack ART exists in no file even after the missing-art repair, so the node fails and
/// the goal ends with no swing and no hit; the timing is then 1 ms and unused.
/// </summary>
public readonly record struct AiAttackSwing(int ActionFrameMs, int RestMs, bool Failed = false)
{
    /// <summary>The start that failed for a missing attack ART.</summary>
    public static AiAttackSwing NoArt { get; } = new(1, 1, true);

    /// <summary>The swing plays to its end and has no hit step (ARC-COMBAT-5606, <see cref="AttackClip.NeverHits"/>): the node goes on at the animation's end.</summary>
    public bool NoHit { get; init; }

    /// <summary>The whole swing, for one without a hit.</summary>
    public int WholeMs => Math.Max(ActionFrameMs, 0) + Math.Max(RestMs, 0);

    /// <summary>The timing of a clip and its plan (<see cref="RealTimeCombatRules.Schedule"/>): to the hit, or to the end where the plan has none, then the rest.</summary>
    public static AiAttackSwing Of(AttackClip clip, IReadOnlyList<AttackMoment> moments)
    {
        ArgumentNullException.ThrowIfNull(clip); ArgumentNullException.ThrowIfNull(moments);
        var hit = moments.FirstOrDefault(m => m.Kind == AttackUpdateKind.Hit);
        var end = moments[^1];
        var action = (int)Math.Max(1, hit.Kind == AttackUpdateKind.Hit ? hit.AtMs : end.AtMs);
        return new(action, (int)Math.Max(1, end.AtMs - action)) { NoHit = clip.NeverHits };
    }
}
