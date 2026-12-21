using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-AI-2084 (FR-AI, ledger TB28 and GW1-GW10): the guard witnesses (0x4AEE50) of an act on a portal, container or scenery in the shown map. The AI host owns the rule (AreaAiHost.GuardWitnesses: the square of
// 10 tiles around the object, name or guard class, sight or hearing, the catching-thief script, the reaction, the attack event and the line to the actor); this partial asks it from the callers the original has:
// the damage step of an attack and of a spell's damage on the object (loud; the caster is the actor), the pick-locks skill (silent) and a spell that clears a lock (loud). The object's guard field is its notify NPC (portal slot 39, container slot 42).
public partial class TerrainViewerApp
{
    // ARC-DEV-4746: which act calls the witnesses, and how, is AreaGuardWitnesses (Arcanum.World); the viewer asks it and records the answer.
    private void WitnessesOfObjectHit(string entity, AreaObjectRecord row, SessionObjectHostSteps steps, string actor) =>
        NoteGuardWitnesses(AreaGuardWitnesses.ObjectHit(AreaAiHostNow(), entity, row, steps, actor));

    private void WitnessesOfLockPick(string entity, AreaObjectRecord row, string actor, Arcanum.Simulation.Skills.PickLockOutcome? outcome) =>
        NoteGuardWitnesses(AreaGuardWitnesses.LockPick(AreaAiHostNow(), entity, row, actor, outcome));

    private void WitnessesOfLockSpell(string entity, AreaObjectRecord row, string caster) =>
        NoteGuardWitnesses(AreaGuardWitnesses.LockSpell(AreaAiHostNow(), entity, row, caster));

    /// <summary>The shown map's row of a portal, container or scenery by its entity id (the cast map's, else the inventory host's map).</summary>
    private AreaObjectRecord? ObjectRowByEntity(string entity) =>
        _spellCastMap?.Row(entity) ?? (_inventoryHost?.Maps.FirstOrDefault(m => m.RuntimeMap == CurrentAreaMap) is { } map && map.TryGetRow(entity, out var row) ? row : null);

    /// <summary>The witnesses of an NPC's pick of a lock (the AI host's pick-locks attempt, a follower's own skill goal): the target string names a door or window, or a container's "inv:" string; the NPC is the actor, which
    /// the host's rule admits only when a player character leads it.</summary>
    private void WitnessesOfNpcLockPick(string npc, string target, SessionPickLockResult pick)
    {
        if (pick.Disposition == GameSessionDisposition.Rejected) return;
        string? entity = null;
        AreaObjectRecord? row = null;
        if (_areaDoors?.PortalOf(target) is { } door) { entity = door.Entity; row = ObjectRowByEntity(door.Entity); }
        else if (ContainerOfSkillTarget(target) is { } container) { entity = container.Entity; row = container.Row; }
        if (entity is not null && row is not null) WitnessesOfLockPick(entity, row, npc, pick.Outcome);
    }

    /// <summary>The last guard-witness ask (ARC-DEV-4556, for the item-aim stage): its caller, the object, the actor, the mode, the loudness and the witnesses it found.</summary>
    private protected (string Why, string Entity, string Actor, GuardWitnessMode Mode, Loudness Loudness, int Witnesses)? _lastGuardWitnessesForSelfTest;

    /// <summary>The last ask with its witness reports (ARC-AI-2113, for the guard-witness stage).</summary>
    private protected AreaGuardWitnessAsk? _lastGuardWitnessAskForSelfTest;

    private void NoteGuardWitnesses(AreaGuardWitnessAsk? asked)
    {
        if (asked is null) return;
        _lastGuardWitnessAskForSelfTest = asked;
        _lastGuardWitnessesForSelfTest = (asked.Why, asked.Entity, asked.Actor, asked.Mode, asked.Loudness, asked.Reports.Count);
        if (asked.Reports.Count > 0) GD.Print(asked.Line);
    }
}
