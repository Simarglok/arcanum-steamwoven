using Arcanum.Simulation.Combat;

namespace Arcanum.Session;

/// <summary>
/// The object that is no critter a throw is launched at (ARC-COMBAT-6465, ledger R6465-1, R6465-2): the pressed door, window, container, scenery, trap (<see cref="Target"/>) or item on the ground (<see cref="Item"/> with
/// <see cref="ItemFacts"/>), or the object or wall (<see cref="Wall"/>) that stops the line of fire. Exactly one is named, as <see cref="SessionObjectAttack"/> names it.
/// </summary>
public sealed record SessionThrowObject
{
    public SessionObjectTarget? Target { get; init; }
    public SessionWearItem? Item { get; init; }
    public SessionObjectBaseline? ItemFacts { get; init; }
    public bool Wall { get; init; }

    /// <summary>What the dispatcher reads of it (0x4B3170): its combat values and kind (<paramref name="side"/>: the session's answer for an object or item, null for one it holds no more). Null when it is not exactly one thing or is gone: the throw is then one at the location.</summary>
    internal (Combatant Combatant, AttackTargetKind Kind)? Defender(Func<SessionThrowObject, (Combatant, AttackTargetKind)?> side) =>
        (Target is null ? 0 : 1) + (Item is null ? 0 : 1) + (Wall ? 1 : 0) != 1 ? null : Wall ? (new Combatant(), AttackTargetKind.Wall) : side(this);

    /// <summary>The key an NPC's shot carries for it (<see cref="SessionNpcShotFacts.Target"/>).</summary>
    internal string NpcKey => Wall ? GameSessionOwner.NpcShotWallTarget : Item?.Entity ?? Target!.Entity;

    /// <summary>It as the hero's object attack names it, whose key the hero's shot carries.</summary>
    internal SessionObjectAttack Attack => new() { Target = Target, Item = Item, Wall = Wall };
}
