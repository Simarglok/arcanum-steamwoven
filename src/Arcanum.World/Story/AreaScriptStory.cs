using Arcanum.Scripting.Scr;
using Arcanum.Session;

namespace Arcanum.World;

/// <summary>
/// ARC-SCRIPT-019: the story effects of a viewer script run applied to the session: the raised story-state number (SS1), then the
/// quest, area, rumor and reputation requests in action order (SS2–SS5), each for a PC only (the original's functions do nothing
/// for any other object; the viewer's one PC is the local player), then (ARC-DEV-205) the town maps to reveal whole in action order (UF1:
/// game-wide, no object; a number outside the session's range is skipped). The quest's alignment change of a completion is the session's (ARC-SCRIPT-2956); the quest giver's reaction changes of the original (a reaction
/// raised to 41 at state 2, 10 more at state 4) are the host's <c>questGiver</c> step (ARC-SCRIPT-5099, SQ17, IV18: the run's attachee, after the quest changed) and, without one, not applied for a script run. A request the session refuses (a number outside its ranges, where
/// the original stores it unchecked) stops the later ones; the earlier stay, as the original applies as it goes.
/// ARC-SCRIPT-1165 (E5-c, SQ7–SQ12): the same list carries set quest global state (game-wide), quell rumor, quest experience, the fate point, set PC quest unbotched and the blessing and curse
/// changes in action order. A session without a hero (or without experience tables) gives nothing for the PC-only ones and the later requests go on; a blessing or curse needs
/// <c>blessingEffect</c>, the host's rule of the number's effect (the module's blessing and curse tables and the effect tables), and without one it is refused (the later requests stop). The "received"
/// message and the logbook mark of the original are the host's.
/// </summary>
public static class AreaScriptStory
{
    /// <summary>ARC-SCRIPT-1661: the stat number of the alignment (19), the one stat an adjust stat changes here.</summary>
    public const int AlignmentStat = 19;

    /// <summary>Whether every add blessing or add curse request that would change the hero has its effect rule, asked before anything of the run applies, so a missing rule refuses the run whole and not partway (a held number needs no rule, BC4).</summary>
    public static bool BlessingRulesResolve(GameSessionOwner session, ScrEffects effects, Func<ScrObjectRef, bool> isPc, Func<SessionBlessingKind, int, SessionEffectDefinition?>? blessingEffect)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(effects); ArgumentNullException.ThrowIfNull(isPc);
        foreach (var request in effects.States)
        {
            if (request.Kind is not (ScrStateKind.AddBlessing or ScrStateKind.AddCurse) || request.Object is not { } who || !isPc(who)) continue;
            var kind = request.Kind is ScrStateKind.AddBlessing ? SessionBlessingKind.Blessing : SessionBlessingKind.Curse;
            if (session.QueryHeroBlessings(kind) is not { } held || held.Any(b => b.Number == request.Number)) continue;
            if (blessingEffect?.Invoke(kind, request.Number) is null) return false;
        }
        return true;
    }

    /// <param name="award">Takes the experience a completed quest gave (the host passes its follower step and level-up messages on,
    /// as for a dialog's quest command).</param>
    /// <param name="blessingEffect">The effect rule of a blessing or curse number (<c>BlessingRules.EffectOf</c> over the tables, then the effect table); null when the host has none.</param>
    /// <param name="adjustOther">ARC-SCRIPT-1705: applies an adjust stat request (stat, number) whose object is not the PC (an NPC's alignment); false refuses the run. Without it such a request is skipped as every request for a non-PC is.</param>
    /// <param name="questGiver">ARC-SCRIPT-5099 (SQ17 step 3, IV18): the giver's reaction change after a set PC quest state request changed the quest; takes the giver (the run's attachee) and the quest's state now (Accepted or Completed only), false refuses the run. Null: none is applied.</param>
    public static bool Apply(GameSessionOwner session, ScrEffects effects, Func<ScrObjectRef, bool> isPc, Action<SessionExperienceAward> award,
        Func<SessionBlessingKind, int, SessionEffectDefinition?>? blessingEffect = null, Func<ScrObjectRef, int, int, bool>? adjustOther = null,
        Func<ScrObjectRef, SessionQuestState, bool>? questGiver = null)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(effects); ArgumentNullException.ThrowIfNull(isPc);
        ArgumentNullException.ThrowIfNull(award);
        if (effects.StoryState is { } story && session.RaiseStoryState(session.Version, story).Disposition == GameSessionDisposition.Rejected) return false;
        foreach (var request in effects.States)
        {
            // ARC-SCRIPT-1705 (CP12, 0x4B0980): adjust stat of an object that is no PC is the stat setter's write of that object's base stat (an NPC's alignment: no follower arming, which is the PC's).
            if (request.Kind == ScrStateKind.AdjustStat && adjustOther is not null && request.Object is { } other && !isPc(other))
            {
                if (!adjustOther(other, request.Number, request.Value)) return false;
                continue;
            }
            // Every request is for a PC but the game-wide ones (set quest global state).
            if (request.Kind != ScrStateKind.GlobalQuestState && (request.Object is not { } who || !isPc(who))) continue;
            switch (request.Kind)
            {
                case ScrStateKind.QuestExperience:
                {
                    var result = session.AwardQuestExperience(session.Version, request.Number);
                    if (result.Disposition == GameSessionDisposition.Rejected && result.Failure != GameSessionFailure.ExperienceUnavailable) return false;
                    if (result.Award is { } given) award(given);
                    continue;
                }
                case ScrStateKind.FatePoint:
                {
                    var result = session.GrantHeroFatePoint(session.Version);
                    if (result.Disposition == GameSessionDisposition.Rejected && result.Failure != GameSessionFailure.FateUnavailable) return false;
                    continue;
                }
                case ScrStateKind.AdjustGold:
                {
                    // ARC-SCRIPT-4067 (MSC9): the interpreter asks only a loss the hero's gold covers, so a refusal (no hero, a removal script the session cannot run) stops the later steps.
                    if (session.TakeHeroGold(session.Version, -(long)request.Value).Disposition == GameSessionDisposition.Rejected) return false;
                    continue;
                }
                case ScrStateKind.AdjustStat:
                {
                    // ARC-SCRIPT-1661 (CP12, 0x447220 case 0x89 → 0x4B0980): the hero's base alignment plus the number, clamped to the stat's −1000..1000 and the followers armed as every alignment change arms them (OL17). The host asked before the run
                    // (IScrStatAdjustQueries) and admits no other stat; a session without a hero refuses.
                    if (request.Number != AlignmentStat || session.QueryHeroStoredStat(AlignmentStat) is not { } stored) return false;
                    if (session.ChangeHeroAlignment(session.Version, (long)stored + request.Value).Disposition == GameSessionDisposition.Rejected) return false;
                    continue;
                }
                case ScrStateKind.AddBlessing or ScrStateKind.AddCurse or ScrStateKind.RemoveBlessing or ScrStateKind.RemoveCurse:
                {
                    var kind = request.Kind is ScrStateKind.AddBlessing or ScrStateKind.RemoveBlessing ? SessionBlessingKind.Blessing : SessionBlessingKind.Curse;
                    var adding = request.Kind is ScrStateKind.AddBlessing or ScrStateKind.AddCurse;
                    SessionEffectResult result;
                    if (adding)
                    {
                        if (session.QueryHeroBlessings(kind) is not { } held) continue;
                        // A held number is NoChange whatever its effect (BC4), so the rule is asked for only when it is needed.
                        if (held.Any(b => b.Number == request.Number)) continue;
                        if (blessingEffect?.Invoke(kind, request.Number) is not { } rule) return false;
                        result = session.AddHeroBlessing(session.Version, kind, request.Number, rule);
                    }
                    else result = session.RemoveHeroBlessing(session.Version, kind, request.Number);
                    if (result.Disposition == GameSessionDisposition.Rejected && result.Failure != GameSessionFailure.EffectsUnavailable) return false;
                    continue;
                }
            }
            SessionExperienceAward? gained = null;
            GameSessionMutationResult? mutation = request.Kind switch
            {
                // A state outside 0..6 is refused by the session (the original stores it unchecked), and stops the later steps.
                ScrStateKind.QuestState => session.SetQuestState(session.Version, request.Number, (SessionQuestState)request.Value, out gained),
                ScrStateKind.KnownArea => session.DiscoverArea(session.Version, request.Number),
                ScrStateKind.Rumor => session.LearnRumor(session.Version, request.Number),
                ScrStateKind.AddReputation => session.AddReputation(session.Version, request.Number),
                ScrStateKind.RemoveReputation => session.RemoveReputation(session.Version, request.Number),
                ScrStateKind.GlobalQuestState => session.SetGlobalQuestState(session.Version, request.Number, (SessionQuestState)request.Value),
                ScrStateKind.QuellRumor => session.QuellRumor(session.Version, request.Number),
                ScrStateKind.QuestUnbotched => session.UnbotchQuest(session.Version, request.Number),
                _ => null,
            };
            if (gained is not null) award(gained);
            if (mutation is not { Disposition: not GameSessionDisposition.Rejected }) return false;
            // SQ17 step 3: only a quest that changed reaches the setter (a request not above the state stops earlier, as for the dialog's QU).
            if (request.Kind == ScrStateKind.QuestState && mutation.Value.Disposition == GameSessionDisposition.Changed && request.Giver is { } giver && questGiver is not null
                && session.QueryQuest(request.Number)?.Effective is { } now and (SessionQuestState.Accepted or SessionQuestState.Completed) && !questGiver(giver, now)) return false;
        }
        // UF1, UF2: the original does nothing for a number it holds no town map for, so a number the session cannot keep is skipped, not refused.
        foreach (var townMap in effects.TownMaps)
            if (SessionStoryLimits.IsTownMap(townMap) && session.RevealTownMap(session.Version, townMap).Disposition == GameSessionDisposition.Rejected) return false;
        return true;
    }
}
