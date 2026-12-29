// smoke zones: as src/Arcanum.World/Ai/AreaAiHost.cs
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;

namespace Arcanum.World;

// An NPC's danger state: the update, the setter, fleeing, backing off, surrender and combat mode.
public sealed partial class AreaAiHost
{
    /// <summary>
    /// The danger stage: the update's plan applied through the setter. ARC-WORLD-102: for a fight the spell and item choice runs for
    /// the found target before the setter (0x4ABC20, HS1, SP4), the setter's target is then <see cref="HostilityRules.FocusTarget"/>
    /// of the pass record's (SP16), and the choice stays in the pass record for perform unless the setter's NO_ATTACK or "NPC
    /// fighting" rule refused the fight in the Steamwoven setting (FO8, <see cref="HostilityRules.KeepsChosenAction"/>).
    /// </summary>
    public void UpdateDanger(string npc)
    {
        _passChoices.Remove(npc);
        _passSounds.Remove(npc);
        var plan = HostilityRules.DangerUpdate(this, npc, _session.AiRolls, _session.Rules.Combat);
        Trace(npc).Danger = $"{plan.Path} {plan.Request?.ToString() ?? "-"} {plan.Target ?? "-"}";
        if (plan.Path == DangerUpdatePath.Flee) { FleeSpell(npc); return; }
        // ARC-AI-1518 (0x4AB460's end, ST5): a scan that found no target but perceived a concealed PC turns the scanner to face it, when the rotate starter lets it.
        if (plan.Scan is { Target: null, TurnToward: { } toward }) StartTurn(npc, toward);
        if (plan.Unlocks) _session.UnlockDangerTarget(_session.Version, npc);
        // ARC-AI-1317 (VAG6): the pick's purge of the saved enemy list (the original runs it inside the pick, before the setter).
        if (plan.PurgesEnemies) _session.PurgeDangerEnemies(_session.Version, npc, enemy => Exists(Id(enemy)));
        if (plan.Request is not { } state) return;
        AiPassChoice? choice = null;
        if (plan.ChoosesAction && plan.Target is { } found)
        {
            var chosen = AiSupportRules.ChooseSpell(this, npc, found, _session.AiRolls);
            choice = chosen.Choice;
            Trace(npc).Spell = $"{chosen.Stop} chance={chosen.Chance} spell={choice?.Spell.ToString() ?? "-"} item={choice?.Item ?? chosen.ItemUse?.Entry?.Item ?? "-"} target={choice?.Target ?? "-"}";
            // ARC-WORLD-108: an AI-action item entry is used at once (0x462CC0); the setter then runs without a choice.
            if (chosen.ItemUse is { } atOnce && !WouldBeginFight(npc, found))
            {
                Trace(npc).Item = "fight item";
                UseItemAtOnce(npc, atOnce);
            }
        }
        var target = state == DangerState.CombatFocus ? HostilityRules.FocusTarget(plan, choice?.Target ?? plan.Target, _session.Rules.Combat) : null;
        // ARC-RENDER-1126: the danger update's setter call asks for the alerted sound (0x4A92D0 passes the pass record's bark slot); the setter gives it when it made the NPC hostile (rule 7).
        var result = SetDanger(npc, state, target, alertSound: true);
        if (result.Transition is { AlertSound: true } && _scene.AlertedSound(npc) is { } bark) _passSounds[npc] = bark;
        if (choice is not null && (result.Transition is not { } transition || HostilityRules.KeepsChosenAction(transition, _session.Rules.Combat)))
            _passChoices[npc] = choice;
    }

    // ARC-AI-3608: the danger update's whole FLEE path, the flee-spell step (0x4AAF50): SPELL_FLEE set → cleared, nothing chosen; else the chooser over the NPC's
    // flee list with itself as the target (AiSupportRules.ChooseFleeAction), and a found entry sets SPELL_FLEE. A cast or item use goes to this pass's perform as the
    // pass record's choice, so the NPC does not flee that pass (a refused start has no fallback); an AI-action item is used at once and perform flees in the same pass.
    private void FleeSpell(string npc)
    {
        AiChooserResult? chosen = null;
        var result = _session.RunFleeSpellStep(_session.Version, npc, () => (chosen = AiSupportRules.ChooseFleeAction(this, npc, _session.AiRolls)).Found);
        Trace(npc).Spell = $"flee {(result.Failure == GameSessionFailure.None ? result.Outcome : result.Failure)} spell={chosen?.Choice?.Spell.ToString() ?? "-"} item={chosen?.Choice?.Item ?? chosen?.Entry?.Item ?? "-"}";
        if (result.Failure != GameSessionFailure.None || chosen is null) return;
        // The original uses the item inside the chooser, before the bit's write; the session's step takes no call back into the owner, so the use follows it.
        if (chosen.Outcome == AiChooserOutcome.ItemUsedAtOnce)
        {
            Trace(npc).Item = "flee item";
            UseItemAtOnce(npc, chosen);
        }
        else if (chosen.Choice is { } choice) _passChoices[npc] = choice;
    }

    // The setter call with the facts its rules read; a fight on the hero carries the reaction facts (rule 8).
    private SessionDangerResult SetDanger(string npc, DangerState state, string? target, bool alertSound = false)
    {
        var request = new SessionDangerRequest
        {
            Entity = npc, State = state, AlertSound = alertSound, Target = target is null ? null : Combatant(target), Facts = SetterFacts(npc),
            Reaction = target == Pc && state == DangerState.CombatFocus && ReactionFacts(npc) is { } facts
                ? new SessionDangerReaction(facts.Npc, facts.Pc, Row(npc)?.HostileReaction ?? 0) : null,
            CombatMode = NpcCombatMode(npc),
        };
        var result = _session.SetDangerState(_session.Version, request);
        Trace(npc).Setter = $"{state} {target ?? "-"} {result.Disposition} {result.Failure} {result.Transition?.Rule}";
        if (result.Transition is { Applied: DangerState.CombatFocus }) NoteFoe(npc);
        // ARC-UI-2079 (ledger TB28): the setter's fleeing line (0x413EA0) when the NPC takes a fleeing or surrendered state it was not in; the listener is the requested target (null: none).
        if (result.Transition is { FleeLine: true }) Bark(npc, FleeBarkLines, target);
        return result;
    }

    public DangerState ReadDanger(string npc) => _session.QueryDanger(npc).State;
    public DangerFlags DangerBits(string npc) => _session.QueryDanger(npc).Flags;

    /// <summary>The grenade step's bit write (the session's support-bit operations: only CHECK_GRENADE and the look-for bits may be cleared,
    /// the support bits set).</summary>
    public void WriteDangerBits(string npc, DangerFlags set, DangerFlags clear)
    {
        if (clear != DangerFlags.None) _session.ClearAiSupportBits(_session.Version, npc, clear);
        if (set != DangerFlags.None) _session.SetAiSupportBits(_session.Version, npc, set);
    }
    public BackOffRun BackOff(string npc, string? target) => MoraleRules.BackOff(this, npc, target ?? Pc, DangerBits(npc));
    // ARC-AI-1512 (VBG1): the back-off's "away" path (0x41F3C0 with flag 0x800, 0x41F6C0): the first of the eight lines from the side opposite the target, range - distance
    // tiles out, that the direct attempt completes over the NPC's own step evidence (critters block it as in the NPC's other paths, no gate, no search); none when no line is clear.
    public CellCoord? AwayTile(string npc, string? target, int range)
    {
        if (Tile(npc) is not { } from || Tile(target ?? Pc) is not { } to) return null;
        // The target is no exception: the direct attempt treats it as any other blocker of a line through its cell. A trap the NPC knows ends a line too (ARC-WORLD-5470).
        var source = new AreaRouteSource(Steps, _scene.Chart, OccupancyOnce(npc, null), PassagesFor(npc), dead: DeadRecord, knownTraps: () => KnownTrapCells(npc));
        return RoutePlanner.AwayTile(source, ToChart(from), ToChart(to), range) is { } tile ? ToWorld(tile) : null;
    }
    public void EndBackOff(string npc) => _session.EndBackOff(_session.Version, npc);

    /// <summary>ARC-RENDER-1544: puts the NPC into combat mode as the attack goal's start does (<see cref="BeginAttack"/>), for a caller that shows or tests what it wields.</summary>
    public SessionCombatModeResult? EnterCombatMode(string npc) =>
        NpcCombatMode(npc) is { } context ? WriteCombatMode(npc, true, context) : null;

    public void LeaveCombatMode(string npc)
    {
        if (NpcCombatMode(npc) is { } context) WriteCombatMode(npc, false, context);
    }

    public bool StartBackOff(string npc, string? target) =>
        target is not null && MoraleRules.StartsBackOff(this, npc, target, _session.AiRolls)
        && _session.StartBackOff(_session.Version, npc).Disposition == GameSessionDisposition.Changed;

    public AiFleeing PerformFleeing(string npc)
    {
        var result = _session.PerformFleeing(_session.Version, new SessionPerformFleeingRequest
        {
            Entity = npc, Facts = SetterFacts(npc), CombatMode = NpcCombatMode(npc),
        });
        var source = _session.QueryDanger(npc).FleeingFrom is { } from ? Id(from) : null;
        return new(result.StartsFleeGoal, source);
    }

    public void PerformSurrender(string npc)
    {
        if (MoraleRules.SurrenderEnds(this, npc)) SetDanger(npc, DangerState.None, null);
    }

    public HostilityParameters Parameters(string npc) => Row(npc) is { } row
        ? new(row.FleeDistance, row.HostileReaction, row.HostileAlignmentGap, row.GoodFollowerStop) : default;

    public MoraleParameters MoraleParameters(string npc) => Row(npc) is { } row
        ? new(row.FleeHpPercent, row.FleeOutnumbered, row.FleeOutlevelled, row.StandWhileTargetWeakPercent, row.CombatDistance) : default;

    public HostilityDanger Danger(string npc)
    {
        var record = _session.QueryDanger(npc);
        return new(record.State, record.Source is { } source ? Id(source) : null, record.Focus is { } focus ? Id(focus) : null,
            record.HitBy is { } hit ? Id(hit) : null, record.Enemies.Select(Id).ToArray());
    }
}
