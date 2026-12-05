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

    private static uint? Number(AreaObjectRecord row, int slot) =>
        row.EffectiveFields.FirstOrDefault(field => field.Slot == slot && field.Presence == AreaPresence.Value)?.Number is { } value ? unchecked((uint)value) : null;
}
