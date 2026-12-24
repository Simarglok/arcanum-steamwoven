using System.Collections.Immutable;

namespace Arcanum.Session;

/// <summary>
/// ARC-DEV-5515 (before it ARC-RENDER-3362, which every recorded change moved): the identity of what decides whether the objects stand, and how (<see cref="GameSessionOwner.ObjectStandingStamp"/>). Equality is all it offers;
/// it names its session's records, so two sessions never give equal stamps.
/// </summary>
public readonly record struct SessionObjectStandingStamp
{
    internal SessionObjectStandingStamp(object changes, long writes, long flagWrites) => (Changes, Writes, FlagWrites) = (changes, writes, flagWrites);

    private object Changes { get; }
    private long Writes { get; }
    private long FlagWrites { get; }
}

public sealed partial class GameSessionOwner
{
    /// <summary>
    /// ARC-DEV-5515: the recorded properties that decide which objects stand and how: the off flag (<c>obj.off</c>), the destroyed mark (<c>obj.destroyed</c>), the condition of a door, container, scenery or trap
    /// (<c>object.condition</c>), the map an NPC is away on (<c>npc.map</c>) and a trap's marks (<c>trap.state</c>). A reader that keeps an answer under <see cref="ObjectStandingStamp"/> reads no other recorded property;
    /// one that needs another adds it here.
    /// </summary>
    public static IReadOnlyList<string> ObjectStandingProperties { get; } =
        Array.AsReadOnly([ObjectStateVocabulary.OffProperty, ObjectDestroyedProperty, ObjectConditionProperty, AwayMapProperty, TrapStateProperty]);

    internal static bool ObjectStanding(string property) =>
        property is ObjectStateVocabulary.OffProperty or ObjectDestroyedProperty or ObjectConditionProperty or AwayMapProperty or TrapStateProperty;

    // The object flag "off" (0x2), the one written object flag the readers of the stamp ask.
    private const int StandingObjectFlag = 0x2;

    private long _standingFlagWrites;

    /// <summary>
    /// ARC-DEV-5515: moves with every write or removal of one of <see cref="ObjectStandingProperties"/> on any map, and with every written object flag that changes the off bit (0x2) of an entity. While two stamps are equal,
    /// <see cref="QueryObjectCondition"/>, <see cref="QueryObjectOff"/>, <see cref="QueryObjectOffRecord"/>, <see cref="TrapSpotRecorded"/>, the off bit of <see cref="QueryObjectFlags"/> and <see cref="QueryMapChange"/> of those
    /// properties answer as before, so a host keeps what it made of them while NPCs walk and fight (their cells, routes, script variables and damage do not move it). The created objects are not in it
    /// (<see cref="QueryCreatedObjectsStamp"/>).
    /// </summary>
    public SessionObjectStandingStamp ObjectStandingStamp
    {
        get
        {
            ThrowIfDisposed();
            return new(_maps, _maps.StandingWrites, _standingFlagWrites);
        }
    }

    // The one write of the critters' written flags after the load: the stamp moves here when the off bit does.
    private void PutObjectFlags(string entity, SessionObjectFlags flags) => ReplaceObjectFlags(entity, flags, _objectFlags.SetItem(entity, flags));

    private void DropObjectFlags(string entity) => ReplaceObjectFlags(entity, default, _objectFlags.Remove(entity));

    private void ReplaceObjectFlags(string entity, SessionObjectFlags now, ImmutableSortedDictionary<string, SessionObjectFlags> all)
    {
        var old = _objectFlags.GetValueOrDefault(entity);
        _objectFlags = all;
        if (((old.ObjectSet ^ now.ObjectSet | old.ObjectCleared ^ now.ObjectCleared) & StandingObjectFlag) != 0) _standingFlagWrites++;
    }
}
