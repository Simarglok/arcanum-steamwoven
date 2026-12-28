using Arcanum.Session;
using Arcanum.Simulation.Party;

namespace Arcanum.World;

/// <summary>A raised NPC and its leader (0x4B58C0, ledger R6500-1): what the session's follow check needs from the NPC's stored fields, wherever its home map is, and what a refused one says.</summary>
public sealed partial class AreaAiHost
{
    /// <summary>The facts of the raise's join (<see cref="RaisedFollowers.Bind"/>). The companion group left the dead one out, so nothing here asks it.</summary>
    internal RaisedFollowerFacts? RaisedFacts(string npc)
    {
        var reaction = ReactionFacts(npc);
        PartyConsentFacts? hero = null;
        if (_session.QueryCompanion(npc).LedByPc && Row(npc) is { } row && AlignmentOf(npc) is { } alignment && LevelOf(npc) is { } level && StandardReaction(npc) is { } now && _session.QueryHeroPartySide() is { } side)
            hero = WithMindControl(new PartyConsentFacts(MindControlledByPc: false, side.Persuasion, side.Charisma, side.Alignment, side.Level, OtherLeaderCharisma: null, now,
                new(row.FollowReaction, row.FollowAlignmentAbove, row.FollowAlignmentBelow, row.JoinLevelGap), alignment, level, side.MaxFollowers), npc);
        return new(reaction, hero, _session.QueryNpcLink(npc) is null ? null : LeaderUnwaitFacts(npc));
    }

    /// <summary>A raised companion stays behind (<see cref="RaisedFollowers.Bind"/>): silent in the original, in Steamwoven it says the refusal line of the reason
    /// (<see cref="CompanionOrderRuleProfile.RaisedRefusalIsSilent"/>).</summary>
    internal void RaisedRefused(string npc, FollowConsent reason)
    {
        var lines = _session.Rules.Orders.RaisedRefusalIsSilent || !Active(npc) ? null : CompanionLoyaltyRules.RefusalLines(reason);
        if (lines is { } said) Speak(npc, said);
        Trace(npc).Event = $"raised: {reason}, left the hero{(lines is null ? " in silence" : "")}";
    }
}
