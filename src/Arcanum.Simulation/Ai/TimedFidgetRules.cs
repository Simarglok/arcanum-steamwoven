namespace Arcanum.Simulation.Ai;

/// <summary>What the candidate test of the timed random fidget (0x4303D0) reads of a PC or NPC.</summary>
/// <param name="HasMainRun">A run that is not an overlay (0x423300, <see cref="Goals.GoalRunTable.MainRunOf"/>).</param>
/// <param name="InCombatMode">The combat-mode bit of a PC or NPC (0x4B3D50).</param>
/// <param name="CanAct">The can-act test (0x45D790).</param>
/// <param name="IsPc">The object is a player character, which is not put to the talk test.</param>
/// <param name="TalkingToPc">An NPC's conversation partner (0x4C1110) is the local player character.</param>
/// <param name="ArtAnimation">The animation of the object's art (0x503E20).</param>
public readonly record struct TimedFidgetFacts(bool HasMainRun, bool InCombatMode, bool CanAct, bool IsPc, bool TalkingToPc, int ArtAnimation);

/// <summary>
/// ARC-COMBAT-3861 (ledger ATB20–ATB23): the rules of the timed random fidget, the event 0x4300D0 that every 4 s picks one idle critter of a constant screen rectangle (SZ8) and starts the
/// fidget goal (2) on it. ARC-COMBAT-3979: the live chain (<c>AreaTimedFidget</c>), the listing of the rectangle (<c>AreaAiHost.TimedFidget</c>) and the goal-2 runs call these rules.
/// </summary>
public static class TimedFidgetRules
{
    /// <summary>The technology record "Wine" (0xAC): the only run the event asks about (0x459380).</summary>
    public const int WineSpell = 172;
    /// <summary>The stand animation (animation 0).</summary>
    public const int StandAnimation = 0;
    /// <summary>The real milliseconds from one event of the chain to the next (0x4300D0, ATB22, TL30).</summary>
    public const long PeriodMs = 4000;
    /// <summary>The size of the constant screen rectangle at 0, 0 whose critters the event lists (SZ8).</summary>
    public const int ScreenWidth = 800, ScreenHeight = 400;
    /// <summary>ARC-COMBAT-3979 (0x42CDF0): the fidget begins only for a holder at most this many tiles from the local player character.</summary>
    public const int BeginRange = 30;
    /// <summary>ARC-COMBAT-3979 (0x4298D0): an auto-animating holder out of combat mode plays again only strictly under this distance.</summary>
    public const int ReplayRange = 30;

    /// <summary>
    /// ATB21 (0x4303D0): a critter qualifies with no main run, out of combat mode, able to act, showing animation 0 and, for an NPC, not talking to the local player character. The local player
    /// character is a candidate like any other.
    /// </summary>
    [OriginalFunction(0x4303D0, OriginalFunctionScope.Partial)]
    public static bool IsCandidate(in TimedFidgetFacts facts) =>
        !facts.HasMainRun && !facts.InCombatMode && facts.CanAct && (facts.IsPc || !facts.TalkingToPc) && facts.ArtAnimation == StandAnimation;

    /// <summary>
    /// ATB22 (0x4300D0): the pick among the candidates in their listed order, or null when there are none. One candidate is always picked. Of two or more the last pick
    /// (<paramref name="lastPick"/>) is first taken out of the list when it is there; one left is picked without a draw, otherwise <paramref name="draw"/> (low and high both included) names the
    /// index. The caller keeps the answer as the next last pick and keeps the old one when the answer is null.
    /// </summary>
    [OriginalFunction(0x4300D0, OriginalFunctionScope.Partial)]
    public static string? Pick(IReadOnlyList<string> candidates, string? lastPick, Func<int, int, int> draw)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(draw);
        if (candidates.Count < 2) return candidates.Count == 0 ? null : candidates[0];
        var left = candidates.ToList();
        if (lastPick is not null) left.Remove(lastPick);
        return left.Count < 2 ? left[0] : left[draw(0, left.Count - 1)];
    }

    /// <summary>
    /// ATB23 (0x4300D0): the animation the picked critter's art is left in, at frame 0, once the event asked for its fidget. A candidate shows animation 0; one under a Wine run
    /// (<paramref name="underWine"/>) is written the stun animation 23 before the start, and animation 0 again when the start is refused.
    /// </summary>
    public static int ArtAnimation(bool underWine, bool started) =>
        underWine && started ? AiExecutorRules.StunAnimation : StandAnimation;
}
