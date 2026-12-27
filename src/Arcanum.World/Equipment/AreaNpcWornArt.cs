using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;

namespace Arcanum.World;

/// <summary>
/// ARC-RENDER-4167: the art id an NPC's body shows once its body armour is no longer the one its map data wears (ledger BA1–BA5: the
/// original's insert and removal of the body-armour slot rewrite the critter's current art, alive or dead; nothing else changes the body).
/// The session keeps no NPC art: it is derived from what the NPC wears now, so a loaded game derives it again.
/// </summary>
public static class AreaNpcWornArt
{
    // Object field 1 (current art) and field 0x18 (the art the object was built with, whose palette a bare body takes).
    private const int CurrentArtSlot = 0, BaseArtSlot = 23, NpcType = 16;

    /// <summary>
    /// The art id the body of <paramref name="entity"/> shows in place of its row's current art, or null when the row's art stands: the NPC
    /// wears the body armour its map data wears (or none in both), the new art equals the stored one, the NPC is transformed (its monster body
    /// is drawn instead), the row is no NPC with a stored art, or the new armour's use art is not read.
    /// </summary>
    /// <param name="useArt">The use art (item field 0x5F) of an item the NPC holds now; null when not read.</param>
    public static uint? Changed(AreaObjectRecord row, string entity, GameSessionOwner session, Func<string, uint?> useArt)
    {
        ArgumentNullException.ThrowIfNull(row); ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(useArt);
        // The session first: almost every NPC answers "unchanged", and the drawing asks for each of them at every session revision.
        if (row.Type != NpcType || session.QueryNpcBodyArmorChange(entity) is not { } change || session.QueryTraitArt(entity) is not null) return null;
        if (Number(row, CurrentArtSlot) is not { } stored) return null;
        var baseArt = Number(row, BaseArtSlot) ?? stored;
        uint? use = null;
        if (change.Item is { } item && (use = useArt(item)) is null) return null;
        // A part the art type cannot hold is refused at the wield (BA6): the part the removal before it wrote stays, bare.
        var art = BodyArmorArtRules.WornArt(stored, baseArt, use) ?? BodyArmorArtRules.WornArt(stored, baseArt, null)!.Value;
        return art == stored ? null : art;
    }

    /// <summary>
    /// The art id the body of <paramref name="entity"/> has now, in the shown map window or outside it: the monster art a spell gave it (<see cref="TraitArt"/>), else the one its body armour makes
    /// (<see cref="Changed"/>), else its row's; null when the row stores none.
    /// </summary>
    /// <param name="useArt">As for <see cref="Changed"/>.</param>
    public static uint? Now(AreaObjectRecord row, string entity, GameSessionOwner session, Func<string, uint?> useArt)
    {
        ArgumentNullException.ThrowIfNull(row); ArgumentNullException.ThrowIfNull(session);
        if (Number(row, CurrentArtSlot) is not { } stored) return null;
        return session.QueryTraitArt(entity) is { } monster ? TraitArt(stored, monster) : Changed(row, entity, session, useArt) ?? stored;
    }

    /// <summary>As the other overload, the use arts read from what the NPC holds in <paramref name="combat"/>.</summary>
    public static uint? Now(AreaObjectRecord row, string entity, GameSessionOwner session, AreaCombatHost combat)
    {
        ArgumentNullException.ThrowIfNull(combat);
        return Now(row, entity, session, item => combat.HeldItemFields(session, entity, item)?.Item?.UseArtFragment);
    }

    /// <summary>The monster art id of an NPC whose own current art is <paramref name="old"/> (0x452B00 → 0x503CD0): class 12, the species, no armour or shield fields, frame 0, the old art's rotation (0x502880: bits 9 to 11
    /// for the classes 9 and 14, bits 11 to 13 for the others) and animation (0x503E20: bits 6 to 10 for a critter, monster or unique NPC art), the weapon-part bit (1 when the old art's weapon part, bits 0 to 3, is not 0) and the palette.</summary>
    public static uint TraitArt(uint old, SessionTraitArt art) =>
        (12u << 28) | ((uint)art.Species << 23) | ((uint)AreaScenePlan.ArtRotation(old) << 11) | ((uint)WeaponArtRules.AnimationOf(old) << 6) | ((old & 0xFu) != 0 ? 1u : 0u) | ((uint)art.Palette << 4);

    private static uint? Number(AreaObjectRecord row, int slot) =>
        row.EffectiveFields.FirstOrDefault(field => field.Slot == slot && field.Presence == AreaPresence.Value)?.Number is { } value ? unchecked((uint)value) : null;
}
