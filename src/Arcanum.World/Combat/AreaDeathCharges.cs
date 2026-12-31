using Arcanum.Data.Characters;
using Arcanum.Data.Combat;
using Arcanum.Data.Objects;
using Arcanum.Session;

namespace Arcanum.World;

/// <summary>The death charge of a creature of our own table (<see cref="OwnPrototypes"/>), with the item's kind read from its prototype: what the cast host asks (<see cref="SessionSpellCaster.DeathCharges"/>).</summary>
public static class AreaDeathCharges
{
    /// <summary>The charge of prototype file <paramref name="prototype"/>; null without a prototype reader, for a prototype without one and when the item does not read.</summary>
    public static SessionDeathCharge? Of(Func<int, PrototypeFile>? prototypes, int prototype) =>
        prototypes is not null && OwnPrototypes.Creature(prototypes, prototype) is { DeathCharge: { } item, Spent: { } spent }
        && CombatFieldReader.ReadPrototype(prototypes, item).Fields is { Item: not null } fields && Enum.IsDefined((SessionItemType)fields.Object.Type)
            ? new(new((SessionItemType)fields.Object.Type, item, fields.Object.Name, fields.Object.Description), spent) : null;
}
