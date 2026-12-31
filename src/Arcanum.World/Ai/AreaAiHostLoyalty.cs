using Arcanum.Data.Characters;
using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Party;
using Arcanum.Simulation.Skills;

namespace Arcanum.World;

/// <summary>
/// ARC-WORLD-2130: the loyalty step of the non-combat perform (0x4AC380) for a follower whose DIRECT leader (0x45DE00) is an NPC. The original runs the same step for any leader: the follow check
/// (0x4AD950) with the follower limit ignored, a refusal gives an unforced leave (0x45DFC0), and a leave that went through sets JILTED and says the refusal line. The hero's followers
/// run it through the party (<see cref="GameSessionOwner.RunLoyaltyStep"/>, <c>AreaCompanions.Loyalty</c>), so the host leaves a hero-led follower to that.
/// </summary>
public sealed partial class AreaAiHost
{
    /// <summary>The reaction a non-PC target gives (0x4C0CC0 → 0x4C0D00): a fixed 50, or 0 when the target is in the NPC's enemy list (0x4AFB30).</summary>
    internal const int NpcLeaderReaction = 50;

    /// <summary>
    /// The loyalty check after the follow request (<see cref="IAiPerformWorld.LoyaltyCheck"/>, 0x4AC380) of an NPC with a NPC leader that it can read: no step while the follow request just started the
    /// follow goal or another goal of the action class runs (OL18, the overlay goals do not count); otherwise <see cref="NpcLoyaltyStep"/> with the leader link's forced bit. The check-leader step (0x4ADB50)
    /// does not run: every setter of its flag (0x4C0DE0, 0x4B0980) needs a PC leader, so an NPC leader never arms it. NOT READY: whether the original reads another map's NPC as a leader (a handle that
    /// does not resolve answers no leader, 0x406FB0, and the pass takes the free branch); a leader this host cannot read here gives no step.
    /// </summary>
    public void LoyaltyCheck(string npc, bool followStarted)
    {
        if (followStarted || LoyaltyGoalRuns(npc)) return;
        if (Leader(npc) is not { } leader || leader == Pc) return;
        if (_session.QueryNpcLink(npc) is not { } link) return;
        NpcLoyaltyStep(npc, leader, link.Forced);
    }

    // The test before the step (0x423300, OL18): a run whose bottom goal is no overlay, a fidget too.
    // ARC-COMBAT-4061: an auto-animator's fidget is a running goal here in the Original setting only (CombatAnomalyProfile.AutoAnimatorNeverWanders).
    private bool LoyaltyGoalRuns(string npc) =>
        _session.QueryGoals().RunsOf(npc).Any(r => GoalRunTable.IsMainRun(r) && !AutoFidgetGivesWay(npc, r));

    /// <summary>
    /// Whether the AI pass of the hero's follower <paramref name="npc"/> does not come to the loyalty step for a reason this host knows (ledger OL18, OL19; its own walk after the hero is the group's,
    /// <see cref="AreaCompanion.FollowGoal"/>): a goal run of the host (0x423300), a danger state (0x4AC180 then performs something else), or a gate (0x4A8570) that ends the pass: the hero switched off
    /// for a journey over the world map (<see cref="PcHidden"/>, every follower's), the open dialog's partner, a dead, hidden, stoned, stunned or unconscious one. A paralysed follower comes to it, as in the original.
    /// </summary>
    internal bool PassMissesLoyalty(string npc) =>
        PcHidden || LoyaltyGoalRuns(npc) || _session.QueryDanger(npc).State != DangerState.None || Conversation(npc) != AiConversation.None
        || Status(npc) is { } status && (status.IsDead || status.IsUnconscious) || !Sleeping(npc) && Hidden(npc) || Stoned(npc)
        || (LifeState(npc)?.Conditions.HasFlag(LifeConditions.Stunned) ?? false);

    /// <summary>Whether the NPC carries the mind-controlled spell flag (0x8000000, the object-flag layer over the stored word); false for an NPC whose fields do not read here.</summary>
    internal bool IsMindControlled(string npc) => Fields(npc) is { } fields && (SpellFlagsOf(npc, fields.Object.SpellFlags) & MindControlledSpell) != 0;

    /// <summary>
    /// ARC-WORLD-2543 (0x4AD950, 0x45DFC0, read in the executable, ledger NLD8): the mind-control bits of the follow facts of an NPC the hero leads, read from the controller record
    /// (<see cref="MindController"/>) in place of the roster's fixed false. The check accepts a mind-controlled follower whose controller is the proposed leader, the hero, or, with no
    /// controller record, whose chain of leaders reaches a PC (<see cref="MindControlAcceptance"/>: the hero leads it, so the chain does); an NPC's controller (a summon or a dominated NPC
    /// the hero then recruited) accepts nothing here and the ordinary tests follow. Any controller record, whoever it names, refuses an unforced leave (<see cref="PartyConsentFacts.MindControllerFound"/>).
    /// An NPC that is not mind controlled has both bits cleared; one whose fields do not read here counts as not mind controlled.
    /// </summary>
    internal PartyConsentFacts WithMindControl(PartyConsentFacts facts, string npc)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (!IsMindControlled(npc)) return facts with { MindControlledByPc = false, MindControllerFound = false };
        var controller = MindController(npc);
        return facts with { MindControlledByPc = MindControlAcceptance(true, controller, Pc, () => PcLeader(npc) is not null).First, MindControllerFound = controller is not null };
    }

    /// <summary>ARC-WORLD-2543 (0x4AA7A0, ledger NLD3): the wait timer's mind-control test is the NPC's spell flag alone (no controller is read); a mind-controlled NPC gets no timer.</summary>
    internal PartyWaitFacts WithMindControl(PartyWaitFacts facts, string npc)
    {
        ArgumentNullException.ThrowIfNull(facts);
        return facts with { MindControlled = IsMindControlled(npc) };
    }

    /// <summary>
    /// The step itself: the follow check of <paramref name="npc"/> against the NPC <paramref name="leader"/> (<see cref="NpcLedConsent"/>); a refusal gives the unforced leave
    /// (<see cref="LeaveUnforced"/>: an extraordinary-charisma leader refuses it, and so does a mind-control controller record, <see cref="MindController"/>: any controller refuses, whoever it is, 0x45DFC0 via 0x459040; the step goes on as if accepted); a leave that went through sets JILTED
    /// (the session's) and, when the NPC is active and a line callback exists, says the refusal line of its reason to that leader (<see cref="CompanionLoyaltyRules.RefusalLines"/>, 0x413A90; <see cref="AiBarks"/>: the line's file, override text and name and the speaker's turn are the listener's). Returns the consent, or
    /// null when the leader or the NPC could not be read here (nothing ran).
    /// </summary>
    internal FollowConsent? NpcLoyaltyStep(string npc, string leader, bool forced)
    {
        if (NpcLedConsent(npc, leader, forced) is not { } consent) { Trace(npc).Event = "loyalty: leader not readable"; return null; }
        if (consent == FollowConsent.Accepted) return consent;
        var left = LeaveUnforced(npc, MindController(npc) is not null, jilt: true);
        Trace(npc).Event = $"loyalty: {consent} {(left.Disposition == GameSessionDisposition.Changed ? "left " + leader : "stays (" + left.Failure + ")")}";
        if (left.Disposition == GameSessionDisposition.Changed && CompanionLoyaltyRules.RefusalLines(consent) is { } lines) Bark(npc, lines, leader);
        return consent;
    }

    /// <summary>
    /// The follow check (0x4AD950, <see cref="FollowConsentRules.Evaluate"/>) of <paramref name="npc"/> against its NPC <paramref name="leader"/>, the limit ignored: mind control accepts when the controller is the leader
    /// or, with no controller record (<see cref="MindController"/> answers null: the spell run that sets the flag holds the NPC, ARC-WORLD-2144), a PC leads the NPC up its chain (0x45DDA0); the leader's Persuasion training, alignment and level are its own; the reaction is <see cref="NpcLeaderReaction"/> (0 for a
    /// leader in the NPC's enemy list); the follow thresholds are the NPC's AI row fields 5 to 8; the forced bit is the link's. The alignment is the stat getter's value (<see cref="AlignmentOf"/>: the stored base with TraitIdx writes laid over it, then the effect list's changes of the stat); the level is <see cref="LevelOf"/> (the stat getter's value, effects included, #2155). Never "already in group" (the leader is the NPC's own). Null when the leader's or the NPC's stats
    /// or AI row are not readable here.
    /// </summary>
    internal FollowConsent? NpcLedConsent(string npc, string leader, bool forced)
    {
        if (Fields(npc)?.Critter is null || Build(npc) is not { } build || Row(npc) is not { } row) return null;
        if (CharismaOf(leader) is not { } charisma || Fields(leader)?.Critter is null || Build(leader) is not { } leaderBuild) return null;
        var controller = MindController(npc);
        var mindControlled = MindControlAcceptance((SpellFlagsOf(npc, Fields(npc)!.Object.SpellFlags) & MindControlledSpell) != 0, controller, leader, () => PcLeader(npc) is not null).First;
        var persuasion = (PersuasionTraining)(int)(NpcSkill(leader, Skill.Persuasion)?.Training ?? SkillTraining.None);
        var reaction = _session.QueryDanger(npc).Enemies.Contains(SessionCombatant.Critter(leader)) ? 0 : NpcLeaderReaction;
        return FollowConsentRules.Evaluate(new(mindControlled, persuasion, charisma, AlignmentOf(leader) ?? 0, LevelOf(leader) ?? leaderBuild.Level, OtherLeaderCharisma: null,
            forced, reaction, new(row.FollowReaction, row.FollowAlignmentAbove, row.FollowAlignmentBelow, row.JoinLevelGap), AlignmentOf(npc) ?? 0, LevelOf(npc) ?? build.Level,
            MaxFollowers: 0, NonForcedFollowers: 0, IgnoreCharismaLimit: true));
    }

    /// <summary>
    /// ARC-WORLD-2148 (0x4B0490 for stat 0x13, read in the executable): the NPC's alignment as the follow check reads it, through the stat getter: the stored base (the value a TraitIdx spell wrote lies over it,
    /// <see cref="AreaCombatHost.Fields(string)"/>), then every change of stat 19 in the effect list the session holds for it (or the loaded one), as the getter aggregates them (0x4EA6C0), clamped to the
    /// stat's range. Null when the NPC's fields do not read here.
    /// </summary>
    internal int? AlignmentOf(string npc) => AlignmentOf(npc, EffectsOf(npc));

    // The same with the NPC's effect list already read (a caller that reads level and alignment together reads the list once).
    internal int? AlignmentOf(string npc, SessionNpcEffectsView? effects) => Fields(npc)?.Critter is { } critter ? AlignmentUnder(critter, effects) : null;

    // ARC-COMBAT-5721: the getter's value from the NPC's fields (written stats laid over them) and its effect list; the character sheet shows the same number.
    internal static int AlignmentUnder(Arcanum.Data.Combat.CombatCritterFields critter, SessionNpcEffectsView? effects)
    {
        var stored = critter.BaseStats.Count > AreaCompanionData.AlignmentStat ? critter.BaseStats[AreaCompanionData.AlignmentStat] : 0;
        return Math.Clamp(EffectModifiers.Apply(stored, EffectChangesOf(effects, AreaCompanionData.AlignmentStat)), AreaCompanionData.MinAlignment, AreaCompanionData.MaxAlignment);
    }

    /// <summary>
    /// ARC-AI-2155 (0x4B0490 for stat 0x11, read in the executable): the NPC's level as every hostility, flee and follow reader gets it, through the stat getter: the level the session's advancement record
    /// holds when it levelled the NPC, else the stored one (<see cref="SessionCritterCombat.Level"/>; the value a TraitIdx spell wrote lies over the stored one of an NPC the session has not levelled), then every change of
    /// stat 17 in the effect list the session holds for it (or the loaded one), clamped to the level range. Null when the NPC's build does not read here.
    /// </summary>
    internal int? LevelOf(string npc) => LevelOf(npc, EffectsOf(npc));

    internal int? LevelOf(string npc, SessionNpcEffectsView? effects)
    {
        if (RawBuild(npc) is not { } build) return null;
        return Math.Clamp(EffectModifiers.Apply(AreaAdvancement.Level(_session, npc, build.Level), EffectChangesOf(effects, AreaCompanionData.LevelStat)), AreaCompanionData.MinLevel, AreaCompanionData.MaxLevel);
    }

    // The NPC's effect list as the session holds it (else the loaded one); null for an NPC whose build does not read here.
    internal SessionNpcEffectsView? EffectsOf(string npc) => RawBuild(npc) is { } build ? _session.QueryNpcEffects(build.Target) : null;

    // The changes of one stat over an effect list in list order; an entry without a rule changes nothing.
    internal static List<EffectModifier> EffectChangesOf(SessionNpcEffectsView? view, int stat)
    {
        var changes = new List<EffectModifier>();
        if (view is null || view.Entries.Count == 0) return changes;
        var rules = view.Definitions.ToDictionary(definition => definition.Number);
        foreach (var entry in view.Entries)
        {
            if (!rules.TryGetValue(entry.Number, out var rule)) continue;
            foreach (var change in rule.Changes)
                if (change.Kind == EffectAttributeKind.Stat && change.Attribute == stat)
                    changes.Add(new(AreaCompanionData.Operator(change.Operator), change.Value));
        }
        return changes;
    }
}
