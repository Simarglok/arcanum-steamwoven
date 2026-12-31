using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;

namespace Arcanum.World;

/// <summary>Whether a worn item counts as identified (0x464370, ledger IW42) where a window prints a critter's armour in its display form: its doll and its character sheet.</summary>
public static class AreaWornIdentity
{
    private const uint IdentifiedItemFlag = 0x1;

    /// <summary>The item's own flag, or the session's mark.</summary>
    public static bool Of(GameSessionOwner session, string item, CombatFields? fields)
    {
        ArgumentNullException.ThrowIfNull(session);
        return fields?.Item is { } stored && (stored.Flags & IdentifiedItemFlag) != 0 || session.QueryItemIdentified(item);
    }

    /// <summary>The same by wear slot for the items an NPC wears now; false for an empty slot.</summary>
    public static Func<EquipmentSlot, bool> Of(GameSessionOwner session, IReadOnlyList<AreaNpcWornItem> worn)
    {
        ArgumentNullException.ThrowIfNull(worn);
        var identified = worn.ToDictionary(item => item.Slot, item => Of(session, item.Entity, item.Fields));
        return slot => identified.GetValueOrDefault(slot);
    }

    /// <summary>The hero's worn items by the session's marks alone, where no combat host reads their stored flags (<see cref="AreaCombatHost.HeroIdentified"/>): the draft of a new character, a map without one.</summary>
    public static Func<EquipmentSlot, bool> Marked(GameSessionOwner session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var marked = session.QueryEquipment().Worn.Where(worn => session.QueryItemIdentified(worn.Entity)).Select(worn => worn.Slot).ToHashSet();
        return marked.Contains;
    }
}
