// smoke zones: as src/Arcanum.World/AreaAiHost.cs
using Arcanum.Session;
using Arcanum.Simulation.Party;

namespace Arcanum.World;

// What followers and NPCs say: float lines, barks and the loyalty lines.
public sealed partial class AreaAiHost
{
    // The attack event's clear of NPC flag 0x800 on the victim (0x406D40 of field 0x118): the session's NPC flag layer takes it off the data's value; a victim without the bit writes nothing.
    private void ClearKosOverride(string victim)
    {
        if (Fields(victim)?.Npc is not { } fields) return;
        var data = (fields.Flags & KosOverrideNpc) != 0;
        _session.WriteObjectFlag(_session.Version, victim, SessionObjectFlagField.Npc, unchecked((int)KosOverrideNpc), false, data);
    }

    /// <summary>
    /// ARC-AI-1527 (FR-DIALOG-003, VB4-1..VB4-5): the viewer's line speaker for a follower comment: the follower's session entity and the message range it says a random line of (the taunt, the upset line, the near-death line;
    /// 0x413F50, 0x414370, 0x414490). The viewer reads the line text from the module's generated files and floats it over the follower. Null: the comment is chosen but nobody says it (a host without line texts).
    /// </summary>
    public Action<string, LoyaltyLines>? FollowerSpeaks { get; set; }

    private void Speak(string follower, LoyaltyLines lines) => FollowerSpeaks?.Invoke(follower, lines);

    /// <summary>
    /// ARC-UI-2079 (ledger TB28): the viewer's line speaker for an AI bark that has its own listener: the speaker's session entity, the message range and the listener the speech display turns the speaker to (an entity
    /// id; <c>"pc"</c> for the hero; null: no listener). The same line pick and float as <see cref="FollowerSpeaks"/>, which stays the PC-listener path of the follower comments. Null: nobody says it.
    /// </summary>
    public Action<string, LoyaltyLines, string?>? AiBarks { get; set; }

    /// <summary>The fleeing line (0x413EA0, can-speak flag 1): said when an NPC takes a fleeing or surrendered state it was not in, and when a surrendered NPC keeps its surrender and runs from a new attacker.</summary>
    public static readonly LoyaltyLines FleeBarkLines = new(3000, 3099);

    // The AI float callback (0x5F8488) of an active NPC (0x45D790): the speaker and the listener the speech display turns it to (the attacker or the danger object).
    private void Bark(string npc, LoyaltyLines lines, string? listener)
    {
        if (AiBarks is not { } barks || !Active(npc)) return;
        barks(npc, lines, listener);
    }

    /// <summary>
    /// ARC-AI-1677: a follower that left by the loyalty step (<see cref="GameSessionOwner.RunLoyaltyStep"/>, not by the hero's hit) sets JILTED and, when it is active and a line
    /// callback exists, says the refusal line of its reason (the same line as the hit's leave) through <see cref="FollowerSpeaks"/>. Returns the line range asked, or null when the step did not leave, the
    /// follower is not active or nobody listens. The can-speak test with flag 1 (its head and the viewer's float, <see cref="Arcanum.Simulation.Reaction.CanSpeakRules.Tail"/> for the rest) is the speaker's.
    /// </summary>
    /// <remarks>The leave branch of 0x4AC380 (its registry row names the step rule): JILTED, the active test 0x45D790, then 0x413A90.</remarks>
    public LoyaltyLines? SayLoyaltyLeave(string follower, LoyaltyStepResult step)
    {
        ArgumentNullException.ThrowIfNull(follower);
        if (step.RefusalLines is not { } lines || FollowerSpeaks is null || !Active(follower)) return null;
        Speak(follower, lines);
        return lines;
    }

    /// <summary>
    /// ARC-AI-1685: a follower that stayed through the loyalty step with a leader-check warning (<see cref="LoyaltyStepResult.Warning"/>: too good 5200-5299, too evil 5300-5399, low
    /// reaction 5400-5499) says the warning line when it is active and a line callback exists, through <see cref="FollowerSpeaks"/>. Returns the line range asked, or null when the step gave no
    /// warning, the follower is not active or nobody listens. The can-speak test with flag 1 (its head and the viewer's float) is the speaker's, as for <see cref="SayLoyaltyLeave"/>.
    /// </summary>
    /// <remarks>The warning branch of 0x4AC380 (its registry row names the step rule): the active test 0x45D790, then 0x414290.</remarks>
    public LoyaltyLines? SayLoyaltyWarning(string follower, LoyaltyStepResult step)
    {
        ArgumentNullException.ThrowIfNull(follower);
        if (step.WarningLines is not { } lines || FollowerSpeaks is null || !Active(follower)) return null;
        Speak(follower, lines);
        return lines;
    }
}
