using Arcanum.Scripting.Dialog;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Party;

namespace Arcanum.World;

/// <summary>Why a bark was not said.</summary>
public enum AreaBarkRefusal { None, NotSpeaker, CannotSpeak }

/// <summary>What an asked bark did: the line (null: refused, or the range had no entry) and why it was refused.</summary>
public readonly record struct AreaBark(AreaBarkRefusal Refusal, AreaSpeaker? Speaker, AreaSaidLine? Line)
{
    /// <summary>The original's builders write a blank line when the can-speak test fails and the callback is called all the same, so the speaker still turns to its listener. A pick that finds nothing here counts as such a line.</summary>
    public bool TurnsToListener => Refusal == AreaBarkRefusal.CannotSpeak || (Refusal == AreaBarkRefusal.None && Line?.Text is null);

    /// <summary>Whether the bubble the speaker has goes with that blank line, with or without a listener: the display takes the old bubble away before it makes the empty one, which draws nothing (0x568540).</summary>
    public bool BlanksBubble(DialogRuleProfile rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return rules.RefusedBarkBlanksBubble && TurnsToListener;
    }
}

/// <summary>An AI bark an order asks: a range of lines, or a race group (the curse's insult), and whether the can-speak test also refuses a fighting or fleeing speaker (flag 0).</summary>
public readonly record struct AreaOrderBark(LoyaltyLines? Lines, int? RaceGroup, bool RefusesFightOrFlee);

/// <summary>
/// ARC-AI-1527, ARC-UI-2079, ARC-UI-2085 (ledger TB28): the followers' barks, shared by the viewer and the headless quest kit: which speaker says the line, the can-speak test (0x4AD800) before it, and which bark each companion order
/// says. The conversation host picks and floats the text; voice, log and the turn toward the listener stay the host's.
/// </summary>
public static class AreaFollowerSpeech
{
    /// <summary>The speaker <paramref name="entity"/> of <paramref name="talk"/> says <paramref name="say"/>'s line to <paramref name="listener"/> (null: nobody), after the can-speak test: flag 0 (<paramref name="refusesFightOrFlee"/>) is the whole test,
    /// flag 1 its head, the fatigue and the partner: an NPC in a talk with the hero says nothing to another.</summary>
    public static AreaBark Say(AreaConversationHost talk, AreaCanSpeak canSpeak, GameSessionOwner session, string entity, string? listener, bool refusesFightOrFlee, Func<AreaConversationHost, AreaSpeaker, AreaSaidLine?> say)
    {
        ArgumentNullException.ThrowIfNull(talk); ArgumentNullException.ThrowIfNull(canSpeak); ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(say);
        var speaker = talk.Speakers.FirstOrDefault(candidate => AreaConversationState.EntityId(candidate.Row) == entity);
        if (speaker is null) return new(AreaBarkRefusal.NotSpeaker, null, null);
        return canSpeak.LineFree(session, speaker, listener, refusesFightOrFlee) ? new(AreaBarkRefusal.None, speaker, say(talk, speaker)) : new(AreaBarkRefusal.CannotSpeak, speaker, null);
    }

    /// <summary>The line a reached follower says after an order (the order handler's broadcast callback): the acknowledgement, the refusal or a farewell; null when the order gives none.</summary>
    public static AreaOrderBark? Acknowledgement(CompanionOrderOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        if (outcome.Lines is not { } lines) return null;
        return new(lines, null, outcome.Line is CompanionOrderLine.Cannot or CompanionOrderLine.FriendlyFarewell or CompanionOrderLine.HostileFarewell);
    }

    /// <summary>The line said inside an order's handler: the curse's race line (group 1000, flag 0), the move order's acknowledgement, or its refusal (flag 0).</summary>
    public static AreaOrderBark InOrder(AreaOrderSpeech speech) => speech switch
    {
        AreaOrderSpeech.CurseRace => new(null, 1000, true),
        AreaOrderSpeech.MoveAcknowledge => new(CompanionOrderRules.Lines(CompanionOrderLine.Acknowledge), null, false),
        _ => new(CompanionOrderRules.Lines(CompanionOrderLine.Cannot), null, true),
    };
}
