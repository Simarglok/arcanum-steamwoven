// smoke zones: as src/Arcanum.World/Ai/AreaAiHost.cs
using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;

namespace Arcanum.World;

// A follower's attack on an object that is no critter (a door, window, container, scenery, trap or item on the ground; ledger R5766), ordered or joined with the hero (R5766-9): the object's row, and when Steamwoven's follower gives it up.
public sealed partial class AreaAiHost
{
    // The object a follower attacks and its blows on it in a row that did no damage (Steamwoven only; not saved: after a load it tries again).
    private readonly Dictionary<string, (string Target, int Futile)> _objectOrders = new(StringComparer.Ordinal);

    /// <summary>The object the NPC's running strike is made on, for a flight begun by it (as <see cref="LaunchingWeapon"/>); null outside one and for a wall.</summary>
    public AreaObjectAttackTarget? LaunchingObject { get; private set; }

    public bool GaveUpOn(string npc, string target) => !_session.Rules.Combat.OrderedAttackOnUnbreakableNeverEnds && _objectOrders.TryGetValue(npc, out var order) && order.Target == target && order.Futile >= FollowerRules.FutileBlows;

    /// <summary>An attack order locked the follower on its target: it begins afresh, also on an object it had given up.</summary>
    public void AttackOrdered(string follower) => _objectOrders.Remove(follower);

    // The row of an attack's target as the line of fire names it: a critter's the host runs, or an object's. An item lying away from its data's cell has a row of its own.
    private AreaObjectRecord? TargetRow(string id) => TryNpc(id, out var npc) ? npc.Row : id == Pc ? null : _scene.ObjectAttackTarget(id)?.Row;

    // What the NPC fights, when that is an object; its record then blocks no step of the way to it (the target is made no-block for the original's step test, AP1).
    private AreaObjectKey? FoughtObject(string npc, string? target) =>
        target is not null && target != Pc && !TryNpc(target, out _) && _session.QueryDanger(npc).Focus?.Entity == target ? TargetRow(target)?.Key : null;

    // After a blow on an object: an attack on one that cannot be broken is given up (CombatAnomalyProfile.OrderedAttackOnUnbreakableNeverEnds), an ordered one and that of any follower of the hero. Only the focus counts, not an object that stood in the line.
    private void NoteObjectBlow(string npc, string? struck, SessionObjectAttackResult? result)
    {
        if (_session.Rules.Combat.OrderedAttackOnUnbreakableNeverEnds || _session.QueryDanger(npc) is not { Focus.Entity: { } focus, Flags: var flags } || (flags & DangerFlags.TargetLocked) == 0 && !_session.QueryCompanion(npc).LedByPc || focus == Pc || TryNpc(focus, out _)) return;
        if (result is not null && (result.Disposition == GameSessionDisposition.Rejected || result.Resolution?.Refusal != AttackRefusal.None || result.Life is not null
            || struck is null || _scene.ObjectAttackTarget(focus) is { } now && now.Entity != struck)) return;
        var before = _objectOrders.TryGetValue(npc, out var order) && order.Target == focus ? order.Futile : 0;
        var hurt = result?.Object is { } hit ? hit.Damage > hit.DamageBefore : result?.Item is { Disposition: GameSessionDisposition.Changed };
        var broke = result?.Object?.Broken == true;
        // A break that leaves the object a valid target (a junk pile, one its destroy script keeps) will not end by itself, nor will blows on nothing the session damages.
        var stands = broke && _scene.ObjectFacts(focus) is { Destroyed: false, Off: false, Busted: false };
        _objectOrders[npc] = (focus, result is null || stands ? FollowerRules.FutileBlows : hurt || broke ? 0 : before + 1);
        if (GaveUpOn(npc, focus)) Trace(npc).Hit += " (cannot break it: the attack is given up)";
    }
}
