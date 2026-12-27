using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// ARC-DEV-4733 (viewer rules slice S4): the objects of the shown map as the AI host reads them, for the viewer and the headless kit alike: the facts of an object that is no critter
/// (ARC-TECHNOLOGY-1619, VB2-2 gap d: a trap's shooter, a wall, a portal, a scenery or a trap object, as the attack event and target validity read it) with the busted state (0x43F630,
/// <see cref="AreaObjectTargets.IsBusted"/>), so an NPC drops a focus the object's break has made invalid, and the object an NPC's attack on its focus strikes (ARC-AI-1636). The busted answers
/// are kept until the session or the target set changes.
/// </summary>
/// <param name="session">The session of the moment (null: nothing is known).</param>
/// <param name="map">The shown map's cast map of the moment.</param>
/// <param name="targets">The shown map's object targets of the moment.</param>
/// <param name="trapped">Whether a map row is a trap (the use-script host's answer).</param>
/// <param name="companion">Whether a map row is a companion's (a companion is no object).</param>
public sealed class AreaAiObjects(Func<GameSessionOwner?> session, Func<AreaSpellCastMap?> map, Func<AreaObjectTargets?> targets,
    Func<AreaObjectRecord, bool> trapped, Func<AreaObjectKey, bool> companion)
{
    private readonly Dictionary<string, bool> _busted = new(StringComparer.Ordinal);
    private GameSessionVersion _version;
    private AreaObjectTargets? _targets;

    /// <summary>The facts of the object <paramref name="id"/> names; null for the hero, a critter, an item that lies on no ground of the map or an id the cast map does not know.</summary>
    public AreaAiObjectFacts? Facts(string id) =>
        map()?.Object(id) is { IsCritter: false } found
            ? new AreaAiObjectFacts(found.Type, new CellCoord(checked((int)found.Location.X), checked((int)found.Location.Y)))
            {
                Destroyed = (found.ObjectFlags & SpellTargetObject.Destroyed) != 0, Off = (found.ObjectFlags & SpellTargetObject.Off) != 0,
                DontDraw = (found.ObjectFlags & SpellTargetObject.DontDraw) != 0, Invulnerable = (found.ObjectFlags & SpellTargetObject.Invulnerable) != 0,
                Busted = Busted(id),
                // ARC-AI-1756 (0x42B9C0 node 5): the object's art and flags the attack animation reads.
                Art = unchecked((uint)(map()?.Row(id)?.EffectiveFields.FirstOrDefault(field => field.Slot == 0 && field.Presence == AreaPresence.Value)?.Number ?? 0)),
                Flags = unchecked((uint)found.ObjectFlags),
            }
            : null;

    /// <summary>The object an NPC's attack on <paramref name="id"/> strikes: the item on the ground or the map row the cast id names, unless it is a companion's.</summary>
    public AreaObjectAttackTarget? AttackTarget(string id) =>
        map()?.LyingTarget(id)
        ?? (session() is { } owner && map()?.Row(id) is { } row && !companion(row.Key) ? targets()?.Target(owner, row.Key, trapped) : null);

    private bool Busted(string id)
    {
        if (session() is not { } owner) return false;
        // An item keeps its broken mark in its durability record or its data (ledger OD12).
        if (map()?.LyingTarget(id) is { Item: { } item }) return owner.QueryItemCondition(item.Entity, item.Baseline) is { Broken: true };
        if (map()?.Row(id) is not { } row || targets() is not { } shown) return false;
        if (_version != owner.Version || !ReferenceEquals(_targets, shown))
        {
            _busted.Clear();
            (_version, _targets) = (owner.Version, shown);
        }
        if (_busted.TryGetValue(id, out var known)) return known;
        return _busted[id] = shown.IsBusted(owner, row.Key, trapped);
    }
}
