using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;

namespace Arcanum.World;

/// <summary>
/// The object flags (the original's field 0x13) of an object as they are now, as the original reads them from the object (0x406CA0): what the session wrote (the Shrink spell's shrunk bit, a don't-draw)
/// over the value its data stores. One answer for whoever asks: the attack animation of the hero and of an NPC, and what is drawn on a shrunk body.
/// </summary>
public static class AreaObjectFlags
{
    // A row's fields are numbered from 0, the original's from 1.
    private const int ObjectFlagsSlot = 18;

    /// <summary>The flags of <paramref name="entity"/> (an NPC, an object or the hero <c>pc</c>) now, over the <paramref name="stored"/> ones; the stored ones without a session.</summary>
    public static uint Of(GameSessionOwner? session, string entity, uint stored)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return session is null ? stored : unchecked((uint)session.QueryObjectFlags(entity).Object(unchecked((int)stored)));
    }

    /// <summary>The same over the flags the map row of <paramref name="entity"/> stores, 0 for a row that has none.</summary>
    public static uint Of(GameSessionOwner? session, string entity, AreaObjectRecord row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return Of(session, entity, unchecked((uint)(row.EffectiveFields.FirstOrDefault(f => f.Slot == ObjectFlagsSlot && f.Presence == AreaPresence.Value)?.Number ?? 0)));
    }

    /// <summary>Whether these flags say the object is shrunk (0x80): the Shrink spell (47) holds it, or its data stores the bit.</summary>
    public static bool IsShrunk(uint flags) => (flags & WeaponArtRules.ShrunkFlag) != 0;
}
