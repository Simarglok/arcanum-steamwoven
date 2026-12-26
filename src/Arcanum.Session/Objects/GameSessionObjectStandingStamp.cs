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
            _core.ThrowIfDisposed();
            return new(_maps, _maps.StandingWrites, _standingFlagWrites);
        }
    }
}
