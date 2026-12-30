using Arcanum.Session;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

/// <summary>What the items of the hero's starting kit are, each list by the item's place in the kit: read with the hero from the prototypes, null where nothing was read.</summary>
internal sealed class HeroKitTables
{
    /// <summary>Takes over the lists of the hero who plays now, none for null; the rest of the read is not kept. Only the app calls it.</summary>
    internal void Take(AreaHeroLoad? hero)
    {
        Healing = hero?.KitHealing;
        Lockpicks = hero?.KitLockpicks;
        Durability = hero?.KitDurability;
        Wear = hero?.KitWear;
        GridMove = hero?.KitGridMove;
        Art = hero?.KitArt;
        ThrowWeight = hero?.KitThrowWeight;
        ItemSpells = hero?.KitItemSpells;
        Use = hero?.KitUse;
    }

    /// <summary>The healing items.</summary>
    public IReadOnlyList<SessionHealingItem?>? Healing { get; private set; }
    /// <summary>The lockpicks.</summary>
    public IReadOnlyList<SessionLockpick?>? Lockpicks { get; private set; }
    /// <summary>The durability values for the wear of a fight.</summary>
    public IReadOnlyList<SessionWearItem?>? Durability { get; private set; }
    /// <summary>The wear facts.</summary>
    public IReadOnlyList<SessionWearableItem?>? Wear { get; internal set; }
    /// <summary>The facts for a move in the inventory grid.</summary>
    public IReadOnlyList<SessionGridMoveItem?>? GridMove { get; internal set; }
    /// <summary>The art numbers on the ground.</summary>
    public IReadOnlyList<uint?>? Art { get; private set; }
    /// <summary>The art number on the ground of the kit item <paramref name="entity"/> ("kit:N", counted from 1); null for any other item.</summary>
    internal uint? ArtOf(string entity) =>
        entity.StartsWith("kit:", StringComparison.Ordinal) && int.TryParse(entity.AsSpan(4), System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out var number) && number >= 1 && Art is { } kit && number <= kit.Count ? kit[number - 1] : null;
    /// <summary>The weights of the weapons that an attack throws.</summary>
    public IReadOnlyList<int?>? ThrowWeight { get; private set; }
    /// <summary>The spells.</summary>
    public IReadOnlyList<SessionItemSpells?>? ItemSpells { get; private set; }
    /// <summary>The facts for a use.</summary>
    public IReadOnlyList<AreaItemUseFacts?>? Use { get; private set; }
}
