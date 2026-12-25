using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Sound;

namespace Arcanum.World;

/// <summary>
/// The critter flags (the original's field 0xDA) of a critter's map row as they are now, as the original reads them from the object (0x406CA0): what the session wrote (Create Undead's undead bit) over the
/// instance's own value over its prototype's. A row's fields are numbered by its own type's record, where these flags are slot 36; 0xDA is the original's number and is no slot of a row.
/// </summary>
public static class AreaCritterFlags
{
    private const int CritterFlagsSlot = 36, PcType = 15, NpcType = 16;

    /// <summary>The flags now; the stored ones without a session, 0 for a row that is no PC or NPC (slot 36 is another field there) or has none.</summary>
    public static uint Of(GameSessionOwner? session, AreaObjectRecord row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.Type is not (PcType or NpcType)) return 0;
        var stored = row.EffectiveFields.FirstOrDefault(f => f.Slot == CritterFlagsSlot && f.Presence == AreaPresence.Value)?.Number is { } value ? unchecked((int)value) : 0;
        return unchecked((uint)(session?.QueryObjectFlags(AreaConversationState.EntityId(row)).Critter(stored) ?? stored));
    }

    /// <summary>Whether the footstep sounds when a walk or run shows <paramref name="frame"/> (0x430902..0x430963, SN26): on frames 3 and 8 of a critter that is not monstrous now (0x45F730). Nothing sounds in its place.</summary>
    public static bool FootstepSounds(GameSessionOwner? session, AreaObjectRecord row, int frame) =>
        SoundCueRules.FootstepFrame(frame) && !SoundCueRules.IsMonstrous(Of(session, row));
}
