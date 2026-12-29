using Arcanum.Session;
using Arcanum.Simulation.Equipment;

namespace Arcanum.World;

/// <summary>
/// The wear test 0x464D20 for the other side of a window as the wearer: the merchant of a barter window or the body of the loot window, dead or alive (the test asks nothing about death, ledger R6489-3).
/// </summary>
public static class AreaHolderWear
{
    /// <summary>
    /// The refusal of the test over what the NPC wears now, <see cref="EquipmentRefusal.WrongType"/> for a slot the item cannot take (its own wear slot, a ring in either ring slot); null for an NPC the
    /// host cannot describe (no wearer, a worn item without wear facts). The art test comes last, as in the original: a picture the NPC would need and that does not exist refuses the item.
    /// </summary>
    public static EquipmentRefusal? Refusal(GameSessionOwner session, AreaInventoryHost host, string npc, SessionWearableItem wearable, EquipmentSlot slot)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(wearable);
        if (!AreaInventoryHost.WearSlots(wearable).Contains(slot)) return EquipmentRefusal.WrongType;
        var map = MapOf(session, npc);
        if (host.NpcWearerNow(session, map, npc) is not { } wearer) return null;
        var wielder = host.NpcWielder?.Invoke(map, npc);
        var worn = new Dictionary<EquipmentSlot, SessionWearableItem>();
        foreach (var listed in Worn(session, npc))
        {
            if ((host.HolderItemWearable(session, listed.Entity, listed.Facts.Kind) ?? wielder?.Items(listed)) is not { } facts) return null;
            worn[(EquipmentSlot)listed.Facts.InventoryLocation] = facts;
        }
        var refusal = EquipmentRules.CheckWear(wearable.Item, slot, wearer, worn.ToDictionary(pair => pair.Key, pair => pair.Value.Item));
        return refusal == EquipmentRefusal.None && EquipmentRules.NeedsArtCheck(wearable.Item, slot) && wielder?.ArtCheck(slot, wearable, worn) == false
            ? EquipmentRefusal.NotWieldable : refusal;
    }

    /// <summary>Whether the NPC wears an item in the slot: a window never swaps it.</summary>
    public static bool Filled(GameSessionOwner session, string npc, EquipmentSlot slot) => Worn(session, npc).Any(item => item.Facts.InventoryLocation == (int)slot);

    /// <summary>
    /// Whether a release on the slot goes on (0x574C07 and 0x574C22, ledger R6489-3): the wear test passes and the slot is empty. Otherwise the item goes back with its put-down sound and nobody reads a word;
    /// in the steal window that is no attempt.
    /// </summary>
    /// <param name="wearable">The item's wear facts; null for coins, ammunition and what has none, which no slot takes.</param>
    public static bool Takes(GameSessionOwner session, AreaInventoryHost host, string npc, SessionWearableItem? wearable, EquipmentSlot slot) =>
        wearable is not null && Refusal(session, host, npc, wearable, slot) == EquipmentRefusal.None && !Filled(session, npc, slot);

    /// <summary>The map that lists the NPC: the shown one, or the home map of a companion carried here.</summary>
    internal static SessionMapId MapOf(GameSessionOwner session, string npc)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.QueryNpcHolder(npc)?.Map ?? session.QueryActor().Map;
    }

    private static IEnumerable<SessionInventoryItem> Worn(GameSessionOwner session, string npc) =>
        (session.QueryNpcHolder(npc)?.Holder.Items ?? []).Where(item => item.Facts.Worn && item.Facts.Kind.Type != SessionItemType.Gold);
}
