using Arcanum.Simulation.Items;

namespace Arcanum.Session;

/// <summary>
/// ARC-WORLD-085: the weight facts of one object as the original's object keeps them: its stored weight (field 0x59), its magic weight
/// adjustment (field 0x5A) and its magick/tech complexity (field 0x60), which scales the adjustment by the holder's power. A seed item's
/// come from its seed's facts when the hero takes it; an object the session creates (a made item, a new stack) has its prototype's
/// (<see cref="GameSessionOwner.AttachItemWeights"/>); a kit item's come with the hero definition.
/// </summary>
public readonly record struct SessionItemWeight(int Weight, int MagicWeight = 0, int Complexity = 0, bool Hexed = false, int UnknownDescription = 0, int SpellFlags = 0, int ItemFlags = 0, int? KeyId = null)
{
    /// <summary>Weight and adjustment within ±<see cref="CarryLimits.MaxWeight"/>; any 32-bit complexity; a non-negative unknown description number.</summary>
    public bool IsValid => Weight is >= -CarryLimits.MaxWeight and <= CarryLimits.MaxWeight &&
        MagicWeight is >= -CarryLimits.MaxWeight and <= CarryLimits.MaxWeight && UnknownDescription >= 0 && SpellFlags >= 0 && ItemFlags >= 0 && KeyId is null or >= 0;

    /// <summary>ARC-WORLD-4191: whether the row says anything besides weight: a hexed item (item flag 0x40), or the unknown description (field 0x62) of an item that is
    /// magickal (positive complexity), which a map instance can set apart from its prototype's, or the number of a key (field 0xBA, schema 117). The pack keeps these two facts of an item so that an item carried
    /// away from the map that holds its row still shows as the original does while it is not identified.</summary>
    public bool HasItemTraits => Hexed || (Complexity > 0 && UnknownDescription != 0) || SpellFlags != 0 || ItemFlags != 0 || KeyId is not null;

    /// <summary>ARC-MAGIC-1834 (schema 111): the item's spell flag 0x4000 (field 0x14, "summoned") that the Summon effect's whole-inventory mark (0x463630) sets on every item a summoned critter carries.</summary>
    public const int SummonedSpellFlag = 0x4000;

    /// <summary>ARC-MAGIC-1834 (schema 111): the item flag 0x20 (field 0x57, "not droppable") that the same mark sets.</summary>
    public const int NoDropItemFlag = 0x20;

    /// <summary>ARC-MAGIC-1834: the row says the item is summoned (spell flag 0x4000).</summary>
    public bool Summoned => (SpellFlags & SummonedSpellFlag) != 0;

    /// <summary>ARC-MAGIC-1834: the row says the item is not droppable (item flag 0x20).</summary>
    public bool NoDrop => (ItemFlags & NoDropItemFlag) != 0;
}

/// <summary>ARC-WORLD-085: one saved weight row: an object the session tracks and its weight facts. Only rows with a non-zero weight or
/// adjustment are kept; an object without a row weighs 0 and has no adjustment.</summary>
public readonly record struct SessionItemWeightRecord(string Entity, SessionItemWeight Facts);

/// <summary>
/// ARC-WORLD-085: what the hero carries: the total weight of its list (<see cref="CarryRules.TotalWeight"/> with the hero as holder,
/// worn items included, its coins weightless), its effective carry weight (stat 8) and the encumbrance level these give
/// (<see cref="CarryRules.Level"/>, 0..6). Its consequences follow a recalculation (ARC-WORLD-087), which may lag this level (ledger WE7).
/// </summary>
public sealed record SessionHeroCarry(int Weight, int CarryWeight, int Level)
{
    /// <summary>ARC-WORLD-087: whether the level lets the hero run (<see cref="CarryRules.CanRun"/>, below level 4; ledger WE9). The run's
    /// fatigue test is the host's.</summary>
    public bool CanRun => CarryRules.CanRun(Level);
}
