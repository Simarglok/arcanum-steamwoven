using Arcanum.Simulation.Equipment;

namespace Arcanum.Session;

// What the NPCs wear that the session dressed. For such an NPC an item is worn only in the slot its record names (an empty record: it wears nothing), whatever its map data says; any other NPC wears what the map data says.
internal sealed partial class InventoryDomain
{
    private readonly SortedDictionary<string, SortedDictionary<EquipmentSlot, string>> _npcWorn = new(StringComparer.Ordinal);
    private readonly SortedSet<string> _npcBodyArt = new(StringComparer.Ordinal);
    private readonly SortedSet<string> _npcWornLight = new(StringComparer.Ordinal);

    /// <summary>What the NPC wears by slot, in slot order; null when the session never dressed it.</summary>
    internal IReadOnlyDictionary<EquipmentSlot, string>? WornBy(string npc) => _npcWorn.GetValueOrDefault(npc);

    /// <summary>How many NPCs the session dressed.</summary>
    internal int DressedNpcs => _npcWorn.Count;

    /// <summary>Whether a save has room for what this NPC wears: it has a record, or one more fits.</summary>
    internal bool CanDress(string npc) => _npcWorn.ContainsKey(npc) || _npcWorn.Count < SessionInventoryState.MaxNpcWorn;

    /// <summary>The NPCs whose body art the wield hooks wrote, because a record changed their body-armour slot (<see cref="SessionInventoryState.NpcBodyArt"/>).</summary>
    internal IReadOnlySet<string> NpcBodyArt => _npcBodyArt;

    /// <summary>The NPCs that wore an item with light flags since the session dressed them (<see cref="SessionInventoryState.NpcWornLight"/>).</summary>
    internal IReadOnlySet<string> NpcWornLight => _npcWornLight;

    /// <summary>The NPC wears exactly this from now on; <paramref name="newBodyArt"/>: its body art is written with it; <paramref name="light"/>: an item of it has light flags. The caller asked <see cref="CanDress"/>.</summary>
    internal void Dress(string npc, IReadOnlyDictionary<EquipmentSlot, string> worn, bool newBodyArt = false, bool light = false)
    {
        if (light) _npcWornLight.Add(npc);
        if (newBodyArt) _npcBodyArt.Add(npc);
        var record = new SortedDictionary<EquipmentSlot, string>();
        foreach (var (slot, item) in worn) record.Add(slot, item);
        _npcWorn[npc] = record;
        _listedFactWrites++;
    }

    /// <summary>The NPC did not get what it was dressed in: it wears again what it wore before (null: the session had not dressed it), with the body art and the light mark it had.</summary>
    internal void UndoDress(string npc, IReadOnlyDictionary<EquipmentSlot, string>? before, bool hadBodyArt, bool hadWornLight = false)
    {
        if (before is not null) Dress(npc, before);
        else if (_npcWorn.Remove(npc)) _listedFactWrites++;
        if (!hadBodyArt) _npcBodyArt.Remove(npc);
        if (!hadWornLight) _npcWornLight.Remove(npc);
    }

    /// <summary>The dressed NPC wears nothing in this slot from now on.</summary>
    internal void TakeOff(string npc, EquipmentSlot slot)
    {
        if (_npcWorn[npc].Remove(slot)) _listedFactWrites++;
    }

    /// <summary>An item that leaves an NPC's list (to the hero, the ground, deletion) is worn no more; an item that comes back to the list later is not worn either (ARC-WORLD-103).</summary>
    internal void Unwear(string entity)
    {
        foreach (var worn in _npcWorn.Values)
            if (worn.FirstOrDefault(pair => pair.Value == entity) is { Value: not null } pair) { worn.Remove(pair.Key); _listedFactWrites++; return; }
    }

    /// <summary>The inventory location of an item in an NPC's list: for an NPC the session dressed, the slot its record names, or -1 (in the pack) for an item its map data had worn; the map data's location otherwise (ARC-WORLD-103).</summary>
    internal SessionItemFacts Worn(string holder, string entity, SessionItemFacts facts) =>
        !_npcWorn.TryGetValue(holder, out var worn) ? facts
            : worn.FirstOrDefault(pair => pair.Value == entity) is { Value: not null } pair ? facts with { InventoryLocation = (int)pair.Key }
            : facts.Worn ? facts with { InventoryLocation = -1 } : facts;

    private SessionNpcWear[] CaptureNpcWear() =>
        _npcWorn.Select(pair => new SessionNpcWear(pair.Key, Array.AsReadOnly(pair.Value.Select(worn => new SessionNpcWornItem(worn.Key, worn.Value)).ToArray()))).ToArray();

    // ---- restore ----

    private GameSessionFailure RestoreNpcWear(IReadOnlyList<SessionNpcWear> worn, IReadOnlyList<string> bodyArt, IReadOnlyList<string> wornLight, IReadOnlySet<string> destroyed)
    {
        // ARC-WORLD-103: the dressed NPCs by entity in ordinal order, within the bound: an NPC (an object of a map), its worn items in
        // ascending slots, each item worn once and not deleted.
        if (worn.Count > SessionInventoryState.MaxNpcWorn) return GameSessionFailure.BudgetExceeded;
        string? lastDressed = null;
        var wornItems = new HashSet<string>(StringComparer.Ordinal);
        foreach (var npc in worn)
        {
            if (npc?.Worn is null || !SessionEventKinds.RestockHolder(npc.Npc) || lastDressed is not null && string.CompareOrdinal(lastDressed, npc.Npc) >= 0)
                return GameSessionFailure.InvalidSnapshot;
            lastDressed = npc.Npc;
            var record = new SortedDictionary<EquipmentSlot, string>();
            foreach (var item in npc.Worn)
                if (!Enum.IsDefined(item.Slot) || !SessionValidation.Entity(item.Item) || destroyed.Contains(item.Item) || !wornItems.Add(item.Item) ||
                    !record.TryAdd(item.Slot, item.Item) || record.Keys.Last() != item.Slot) return GameSessionFailure.InvalidSnapshot;
            _npcWorn.Add(npc.Npc, record);
        }
        // ARC-RENDER-4176, ARC-RENDER-6242: the NPCs whose body art the hooks wrote, and those that wore a light item.
        return RestoreDressedMarks(bodyArt, _npcBodyArt) is not GameSessionFailure.None and var badArt ? badArt : RestoreDressedMarks(wornLight, _npcWornLight);
    }

    // Marks of dressed NPCs name a holder, in ascending order, within the dressed NPCs' bound.
    private GameSessionFailure RestoreDressedMarks(IReadOnlyList<string> saved, SortedSet<string> marks)
    {
        if (saved.Count > SessionInventoryState.MaxNpcWorn) return GameSessionFailure.BudgetExceeded;
        string? last = null;
        foreach (var npc in saved)
        {
            // The session marks only an NPC it holds a worn record for (the record can be empty), so a mark without one is no save of this session.
            if (!SessionEventKinds.RestockHolder(npc) || !_npcWorn.ContainsKey(npc) || last is not null && string.CompareOrdinal(last, npc) >= 0) return GameSessionFailure.InvalidSnapshot;
            last = npc;
            marks.Add(npc);
        }
        return GameSessionFailure.None;
    }
}
