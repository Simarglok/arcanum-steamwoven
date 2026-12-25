using Arcanum.Simulation.Equipment;

namespace Arcanum.Session;

/// <summary>
/// ARC-SCRIPT-2854 (ledger IE3, TQ20; exe read 0x467860, 0x43CCA0, 0x447220): the remove-item script (point 28) of an item the session deletes out of a holder's list. The original's removal (0x466E00 → 0x467860) unlinks the item from the holder and only
/// then runs point 28 with the holder as the triggerer and the item as the attachee, ignoring the result; every destroy of an item that has a parent goes through it (the destroy script, point 2, first). The session runs it at its lines (ARC-SCRIPT-4627,
/// <see cref="RemovalAtLine"/>); these are the two questions that decide whether it can.
/// </summary>
public sealed partial class GameSessionOwner
{
    // The item's script row belongs to another attached map and the host reads no row of it (ARC-SCRIPT-4017): such a run is refused, never skipped.
    private bool ItemRowOfOtherMap(string item, ISessionItemScriptHost? scripts)
    {
        foreach (var (map, seed) in _inventory.Seeds)
            if (map != _actor.Map && seed.Items.ContainsKey(item)) return !ReadsCarriedRow(item, scripts);
        return false;
    }

    // ARC-SCRIPT-2885: whether the NPC wears the item as the removal sees it (inventory location 1000..1008): the record of an NPC the session dressed decides (ARC-WORLD-103), else the item's row in the attached seed that lists the NPC (ARC-WORLD-5733: a companion's own of its home map too); body armour (slot 1006) the
    // session's durability record shows broken was taken off by the break (its original location -1 then, ledger AR8, QueryNpcBodyArmorTakenOff), so no 25 runs for it again.
    private bool NpcItemWorn(string npc, string item) =>
        _inventory.NpcWorn.TryGetValue(npc, out var worn) ? worn.ContainsValue(item)
            : WornRowOf(npc, item) is { } row && row.Facts.Worn && !(row.Facts.InventoryLocation == (int)EquipmentSlot.Armor && _durability.Records.TryGetValue(item, out var condition) && condition.Broken);

    // The row of the NPC's own item in the attached seed that lists the NPC, unless it was taken. A dropped item still answers: a body's walk (0x4639E0) asks after it laid the item down.
    private SessionSeedItem? WornRowOf(string npc, string item) =>
        NpcItemSeed(npc, item) ?? (!_inventory.Taken.Contains(item) && NpcHolderSeed(npc, out _, out var seed, out _) && seed.HolderOf.TryGetValue(item, out var of) && of == npc ? seed.Items[item] : null);
}
