using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Skills;

namespace Arcanum.World;

/// <summary>One ask for the guard witnesses of an act on an object and the witnesses that answered.</summary>
public sealed record AreaGuardWitnessAsk(string Why, string Entity, string Actor, GuardWitnessMode Mode, Loudness Loudness, IReadOnlyList<AreaAiHost.GuardWitnessReport> Reports)
{
    /// <summary>The trace line of an ask that found witnesses.</summary>
    public string Line => $"ARC-AI-2084 guard-witnesses {Why} object={Entity} actor={Actor} mode={Mode} loudness={Loudness} witnesses={string.Join(",", Reports.Select(r => $"{r.Witness}:{(r.ReactionLowered ? "lowered" : "-")}:{(r.Attacked ? "attacked" : "-")}:{(r.Shouted ? "line" : "-")}"))}";
}

/// <summary>
/// ARC-AI-2084 (ledger TB28, GW1-GW10), moved out of the viewer by ARC-DEV-4746: which acts on a portal, container or scenery call the guard witnesses (0x4AEE50) and with what mode and loudness: the damage step of an
/// attack and of a spell's damage on the object (loud), the pick-locks skill (silent) and a spell that clears a lock (loud). The rule itself is <see cref="AreaAiHost.GuardWitnesses"/>. The object's guard field is its
/// notify NPC (portal slot 39, container slot 42). Every method answers null when nothing is asked (no AI host, a row without a position, an act that calls none).
/// </summary>
public static class AreaGuardWitnesses
{
    private const int NotifyNpcPortalSlot = 39, NotifyNpcContainerSlot = 42;

    /// <summary>The damage step's witnesses of an attack on an object, after the new hit points are written and the break's trap and BUST script ran: mode 0 for a hit that broke it, mode 1 for one that left it whole, both loud.</summary>
    public static AreaGuardWitnessAsk? ObjectHit(AreaAiHost? ai, string entity, AreaObjectRecord row, SessionObjectHostSteps steps, string actor)
    {
        GuardWitnessMode? mode = (steps & SessionObjectHostSteps.WitnessesHearBreak) != 0 ? GuardWitnessMode.Done
            : (steps & SessionObjectHostSteps.WitnessesHearAttack) != 0 ? GuardWitnessMode.Attempt : null;
        return mode is { } called ? Ask(ai, entity, row, actor, called, Loudness.Loud, "damage") : null;
    }

    /// <summary>The pick-locks skill's witnesses (only for an object that was locked): mode 0 when the pick opened the lock, mode 1 when it failed, both silent.</summary>
    public static AreaGuardWitnessAsk? LockPick(AreaAiHost? ai, string entity, AreaObjectRecord row, string actor, PickLockOutcome? outcome) =>
        outcome is { WitnessesCalled: true } called
            ? Ask(ai, entity, row, actor, called.WitnessFailure ? GuardWitnessMode.Attempt : GuardWitnessMode.Done, Loudness.Silent, "lock pick")
            : null;

    /// <summary>The witnesses of a spell that cleared the lock flag of a portal or container (mode 0, loud; never a line).</summary>
    public static AreaGuardWitnessAsk? LockSpell(AreaAiHost? ai, string entity, AreaObjectRecord row, string caster) =>
        Ask(ai, entity, row, caster, GuardWitnessMode.Done, Loudness.Loud, "lock spell");

    private static AreaGuardWitnessAsk? Ask(AreaAiHost? ai, string entity, AreaObjectRecord row, string actor, GuardWitnessMode mode, Loudness loudness, string why)
    {
        if (ai is null || row.WorldX is not { } x || row.WorldY is not { } y) return null;
        var notify = row.EffectiveFields.FirstOrDefault(f => f.Slot == (row.Type == 1 ? NotifyNpcPortalSlot : NotifyNpcContainerSlot) && f.Presence == AreaPresence.Value)?.Number;
        var at = new CellCoord(checked((int)x), checked((int)y));
        var reports = ai.GuardWitnesses(actor, entity, row.Type, notify is { } n ? unchecked((int)n) : 0, at, mode, loudness);
        return new(why, entity, actor, mode, loudness, reports);
    }
}
