using System.Collections.Immutable;

namespace Arcanum.Session;

/// <summary>
/// The flags and changed looks that spells and scripts wrote on the objects of one session, their part of a save, and the stamp that says whether the objects still stand as they did. Only this class
/// changes them; the rest of the session calls it through GameSessionObjectFlags.cs. It asks nothing back, so it has no port: beside the core it is given the recorded map changes, which it only reads.
/// What a flag means for a critter (its holds, its speed, its body spell) is decided in the session, and which component writes it by the cast host.
/// </summary>
internal sealed partial class ObjectFlagDomain(SessionCore core, SessionMapChanges maps)
{
    private readonly SessionCore _core = core;
    private readonly SessionMapChanges _maps = maps;

    /// <summary>The most critters that carry written flags at once.</summary>
    public const int MaxObjectFlagCritters = 4096;

    private ImmutableSortedDictionary<string, SessionObjectFlags> _objectFlags = ImmutableSortedDictionary.Create<string, SessionObjectFlags>(StringComparer.Ordinal);

    /// <summary>The written flags by entity. The same instance until the next write, so a reader may keep what it made of them for that instance.</summary>
    internal ImmutableSortedDictionary<string, SessionObjectFlags> Flags => _objectFlags;

    /// <summary>
    /// ARC-DEV-302: the flags the session wrote on a critter (the hero <c>pc</c> or a mobile NPC <c>oid:</c>), empty when none. A reader applies it over the value the critter's
    /// data stores (<see cref="SessionObjectFlags.Spell"/>, <see cref="SessionObjectFlags.Critter"/>).
    /// </summary>
    public SessionObjectFlags QueryObjectFlags(string entity)
    {
        _core.ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(entity);
        return _objectFlags.GetValueOrDefault(entity);
    }

    /// <summary>The critters with written flags, ascending by entity.</summary>
    public IReadOnlyList<SessionObjectFlagRecord> QueryAllObjectFlags()
    {
        _core.ThrowIfDisposed();
        return [.. _objectFlags.Select(pair => new SessionObjectFlagRecord(pair.Key, pair.Value))];
    }

    /// <summary>
    /// ARC-DEV-302 (the field write of the ObjFlag component 0x454A10, 0x406D40): turns <paramref name="mask"/> on or off in one flag field of a critter, over what its data
    /// stores. The decision whether to write (the reference count over the runs, 0x455100) is the caller's. One revision; the same change again is NoChange. An entity that is not
    /// the hero or a mobile object, or a zero mask, is refused (<see cref="GameSessionFailure.InvalidChangeKey"/>), as is a new critter beyond
    /// <see cref="MaxObjectFlagCritters"/>. <paramref name="dataHas"/>, when the caller knows it, says whether the critter's data has the bits: a write that gives back the data's
    /// value drops the change of those bits.
    /// </summary>
    [Arcanum.Simulation.OriginalFunction(0x454A10, Arcanum.Simulation.OriginalFunctionScope.Partial)]
    public GameSessionMutationResult WriteObjectFlag(GameSessionVersion expected, string entity, SessionObjectFlagField field, int mask, bool on, bool? dataHas = null)
    {
        _core.ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(entity);
        if (!ObjectFlagEntity(entity) || mask == 0 || !Enum.IsDefined(field)) return _core.Reject(GameSessionFailure.InvalidChangeKey);
        if (!_core.IsCurrent(expected)) return _core.Reject(GameSessionFailure.StaleVersion);
        var held = _objectFlags.TryGetValue(entity, out var old);
        var now = old.With(field, mask, on, dataHas);
        if (now == old) return _core.NoChange();
        if (!held && _objectFlags.Count >= MaxObjectFlagCritters) return _core.Reject(GameSessionFailure.InvalidChangeKey);
        if (_core.Revision == long.MaxValue) return _core.Reject(GameSessionFailure.RevisionExhausted);
        if (now.IsEmpty) DropObjectFlags(entity); else PutObjectFlags(entity, now);
        return _core.Changed();
    }

    /// <summary>
    /// ARC-MAGIC-047 (MG10: the Trait component's plain writes 0x406D40 of the critter flags 2 and the blit flags for an elemental body): the field is exactly <paramref name="value"/> from now on, over whatever
    /// the data and earlier writes held. One revision; the same assignment again is NoChange. An entity that is not the hero or a mobile object is refused (<see cref="GameSessionFailure.InvalidChangeKey"/>),
    /// as is a new critter beyond <see cref="MaxObjectFlagCritters"/>.
    /// </summary>
    public GameSessionMutationResult AssignObjectFlag(GameSessionVersion expected, string entity, SessionObjectFlagField field, int value)
    {
        _core.ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(entity);
        if (!ObjectFlagEntity(entity) || !Enum.IsDefined(field)) return _core.Reject(GameSessionFailure.InvalidChangeKey);
        if (!_core.IsCurrent(expected)) return _core.Reject(GameSessionFailure.StaleVersion);
        var held = _objectFlags.TryGetValue(entity, out var old);
        var now = old.Assign(field, value);
        if (now == old) return _core.NoChange();
        if (!held && _objectFlags.Count >= MaxObjectFlagCritters) return _core.Reject(GameSessionFailure.InvalidChangeKey);
        if (_core.Revision == long.MaxValue) return _core.Reject(GameSessionFailure.RevisionExhausted);
        PutObjectFlags(entity, now);
        return _core.Changed();
    }

    // The object flag "off" (0x2), the one written object flag the readers of the stamp ask.
    private const int StandingObjectFlag = 0x2;

    private long _standingFlagWrites;

    // The one write of the critters' written flags after the load: the stamp moves here when the off bit does.
    internal void PutObjectFlags(string entity, SessionObjectFlags flags) => ReplaceObjectFlags(entity, flags, _objectFlags.SetItem(entity, flags));

    internal void DropObjectFlags(string entity) => ReplaceObjectFlags(entity, default, _objectFlags.Remove(entity));

    private void ReplaceObjectFlags(string entity, SessionObjectFlags now, ImmutableSortedDictionary<string, SessionObjectFlags> all)
    {
        var old = _objectFlags.GetValueOrDefault(entity);
        _objectFlags = all;
        if (((old.ObjectSet ^ now.ObjectSet | old.ObjectCleared ^ now.ObjectCleared) & StandingObjectFlag) != 0) _standingFlagWrites++;
    }

    // The hero or a mobile map object: a static object has no critter flags, and its positional id repeats from map to map.
    internal static bool ObjectFlagEntity(string entity) => SessionValidation.Entity(entity)
        && (entity == SessionEventKinds.PlayerEntity || entity.StartsWith(ObjectStateVocabulary.EntityPrefix, StringComparison.Ordinal));

    // The flags of a loaded save, checked by ImportObjectFlags. The stamp of a new session starts anew, so it does not move.
    internal void RestoreObjectFlags(ImmutableSortedDictionary<string, SessionObjectFlags> flags) => _objectFlags = flags;

    internal IReadOnlyList<SessionObjectFlagRecord> CaptureObjectFlags() => QueryAllObjectFlags();

    // A save's written flags: ascending distinct entities of the kinds above, each change well formed and not empty, at most MaxObjectFlagCritters.
    internal static GameSessionFailure ImportObjectFlags(IReadOnlyList<SessionObjectFlagRecord> saved, out ImmutableSortedDictionary<string, SessionObjectFlags> flags)
    {
        flags = ImmutableSortedDictionary.Create<string, SessionObjectFlags>(StringComparer.Ordinal);
        if (saved.Count > MaxObjectFlagCritters) return GameSessionFailure.InvalidSnapshot;
        var builder = flags.ToBuilder();
        foreach (var record in saved)
        {
            if (record is null || !ObjectFlagEntity(record.Entity) || !record.Flags.IsValid || record.Flags.IsEmpty || !builder.TryAdd(record.Entity, record.Flags))
                return GameSessionFailure.InvalidSnapshot;
        }
        flags = builder.ToImmutable();
        return GameSessionFailure.None;
    }

    /// <summary>
    /// ARC-DEV-5515: the recorded properties that decide which objects stand and how: the off flag (<c>obj.off</c>), the destroyed mark (<c>obj.destroyed</c>), the condition of a door, container, scenery or trap
    /// (<c>object.condition</c>), the map an NPC is away on (<c>npc.map</c>) and a trap's marks (<c>trap.state</c>). A reader that keeps an answer under <see cref="ObjectStandingStamp"/> reads no other recorded property;
    /// one that needs another adds it here.
    /// </summary>
    public static IReadOnlyList<string> ObjectStandingProperties { get; } =
        Array.AsReadOnly([ObjectStateVocabulary.OffProperty, GameSessionOwner.ObjectDestroyedProperty, GameSessionOwner.ObjectConditionProperty, GameSessionOwner.AwayMapProperty, GameSessionOwner.TrapStateProperty]);

    internal static bool ObjectStanding(string property) =>
        property is ObjectStateVocabulary.OffProperty or GameSessionOwner.ObjectDestroyedProperty or GameSessionOwner.ObjectConditionProperty or GameSessionOwner.AwayMapProperty or GameSessionOwner.TrapStateProperty;

    /// <summary>
    /// ARC-DEV-5515: moves with every write or removal of one of <see cref="ObjectStandingProperties"/> on any map, and with every written object flag that changes the off bit (0x2) of an entity. While two stamps are equal,
    /// <see cref="GameSessionOwner.QueryObjectCondition"/>, <see cref="GameSessionOwner.QueryObjectOff"/>, <see cref="GameSessionOwner.QueryObjectOffRecord"/>, <see cref="GameSessionOwner.TrapSpotRecorded"/>, the off bit of <see cref="QueryObjectFlags"/> and <see cref="GameSessionOwner.QueryMapChange"/> of those
    /// properties answer as before, so a host keeps what it made of them while NPCs walk and fight (their cells, routes, script variables and damage do not move it). The created objects are not in it
    /// (<see cref="GameSessionOwner.QueryCreatedObjectsStamp"/>). It also moves when the day of the night scenery begins or ends (<paramref name="day"/>, <see cref="GameSessionOwner.NightSceneryDay"/>).
    /// </summary>
    public SessionObjectStandingStamp ObjectStandingStamp(bool day)
    {
        _core.ThrowIfDisposed();
        return new(_maps, _maps.StandingWrites, _standingFlagWrites, day);
    }
}
