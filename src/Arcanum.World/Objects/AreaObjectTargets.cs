using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Data.Lighting;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Locks;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Traps;

namespace Arcanum.World;

/// <summary>
/// An object of the shown map the hero can attack (ARC-COMBAT-008): its entity, its row, and either the portal, container, scenery or
/// trap with its damage baseline (<see cref="Object"/>) or the item on the ground with its durability values and facts
/// (<see cref="Item"/>, <see cref="ItemFacts"/>); <see cref="Refusal"/> says why its fields give no baseline.
/// </summary>
public sealed record AreaObjectAttackTarget(string Entity, AreaObjectRecord Row, DamageableObjectKind Kind, SessionObjectTarget? Object,
    SessionWearItem? Item, SessionObjectBaseline? ItemFacts, string? Refusal)
{
    /// <summary>The session's attack on it from <paramref name="distance"/> cells with the hero's worn items.</summary>
    public SessionObjectAttack Attack(int distance, HitLocation? aim, IReadOnlyDictionary<EquipmentSlot, SessionWearItem>? heroWorn) =>
        new() { Target = Object, Item = Item, ItemFacts = ItemFacts, Distance = distance, Aim = aim, HeroWorn = heroWorn };
}

/// <summary>
/// ARC-COMBAT-008: the objects of one shown map an attack reaches besides NPCs: its drawn doors and windows (the map's
/// <see cref="AreaPortals"/>), containers, scenery and traps (their stored fields through <see cref="CombatFieldReader.ReadBreakable"/>
/// and <see cref="SessionObjectFacts"/>), and the items lying on its ground (<see cref="SessionWearItem"/>,
/// <see cref="SessionObjectFacts.ItemFacts"/>). A container's entity is its inventory holder's, so its spill reaches the
/// holder's items; a portal's is the lock domain's; any other static object's is <see cref="AreaUseScriptHost.EntityId"/>. Whether
/// an object's use script is a trap is the caller's (<see cref="AreaUseScriptHost.IsTrap"/>, ARC-COMBAT-011). It also names the objects the session destroyed or
/// switched off, which the view no longer draws, and since ARC-WORLD-114 the NPCs a script switched off (<see cref="AreaUseScriptHost.OffProperty"/>),
/// since ARC-SCRIPT-052 also those a script destroyed (<see cref="AreaUseScriptHost.DestroyedProperty"/>).
/// </summary>
public sealed class AreaObjectTargets
{
    private const int TypeFlagsSlot = 36, KeySlot = 38, ObjectFlagsSlot = 18;
    private readonly SessionMapId _map;
    private readonly IReadOnlyDictionary<AreaObjectKey, (string Entity, SessionOpenableBaseline Baseline)> _portals;
    private readonly AreaInventoryMap? _inventory;
    private readonly Dictionary<AreaObjectKey, (AreaObjectRecord Row, string Entity, DamageableObjectKind Kind)> _objects = [];
    // ARC-RENDER-3126: the sceneries the map data stores off (object flag 0x2), read once: the data does not change, and the removed-object test runs for every row.
    private readonly HashSet<AreaObjectKey> _dataOff = [];
    // The night scenery by key: whether it stands on an outdoor tile, where the hour switches it (ledger R5759-1).
    private readonly Dictionary<AreaObjectKey, bool> _night = [];
    private readonly HashSet<AreaObjectKey> _dontDrawTraps = [];
    private readonly List<(AreaObjectKey Key, string Entity, CellCoord Cell, int Flags)> _traps = [];
    // ARC-WORLD-114: the NPC rows by key, with their session entity, which a script can switch off.
    // ARC-SCRIPT-1360: with the map data's object flags, since a toggle state switches an NPC the data stores off on.
    private readonly Dictionary<AreaObjectKey, (string Entity, long Flags, CellCoord Cell)> _npcs = [];

    /// <summary>The targets of a shown map from its snapshot, its drawn portals and its inventory map (null without a seed).</summary>
    public static AreaObjectTargets From(AreaSnapshot snapshot, AreaPortals portals, AreaInventoryMap? inventory)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(portals);
        return new(snapshot.RuntimeMap, snapshot.Objects, portals.All.ToDictionary(p => p.Key, p => (p.Entity, p.Baseline)), inventory, NightScenery.OutdoorOf(snapshot));
    }

    /// <summary>The targets of a map's rows: <paramref name="portals"/> names each drawn portal's lock entity and baseline (a portal
    /// not listed is not attackable); a map without a runtime number has none. <paramref name="outdoorNight"/> names the night scenery on outdoor tiles (<see cref="NightScenery.OutdoorOf"/>), which the hour switches;
    /// any other night scenery is always on.</summary>
    public AreaObjectTargets(int runtimeMap, IEnumerable<AreaObjectRecord> rows,
        IReadOnlyDictionary<AreaObjectKey, (string Entity, SessionOpenableBaseline Baseline)> portals, AreaInventoryMap? inventory,
        IReadOnlySet<AreaObjectKey>? outdoorNight = null)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(portals);
        _map = new(runtimeMap);
        _portals = portals;
        _inventory = inventory;
        if (runtimeMap < 1) return;
        foreach (var row in rows)
        {
            if (row.Type == CombatFieldReader.NpcType && row.WorldX is not null && row.WorldY is not null) _npcs.TryAdd(row.Key, (AreaUseScriptHost.EntityId(row), row.EffectiveFields.FirstOrDefault(f => f.Slot == ObjectFlagsSlot) is { Presence: AreaPresence.Value, Number: { } flags } ? flags : 0,
                new(checked((int)row.WorldX.Value), checked((int)row.WorldY.Value))));
            DamageableObjectKind? kind = row.Type switch
            {
                CombatFieldReader.PortalType => DamageableObjectKind.Portal,
                CombatFieldReader.ContainerType => DamageableObjectKind.Container,
                CombatFieldReader.SceneryType => DamageableObjectKind.Scenery,
                CombatFieldReader.TrapType => DamageableObjectKind.Trap,
                _ => null,
            };
            if (kind is not { } k || row.WorldX is null || row.WorldY is null) continue;
            string entity;
            if (k == DamageableObjectKind.Portal)
            {
                // Only the drawn portals the lock domain knows.
                if (!portals.TryGetValue(row.Key, out var portal)) continue;
                entity = portal.Entity;
            }
            else entity = k == DamageableObjectKind.Container && inventory?.TryGetEntity(row.Key, out var holder) == true ? holder : AreaUseScriptHost.EntityId(row);
            _objects[row.Key] = (row, entity, k);
            if (k == DamageableObjectKind.Scenery && DataOff(row)) _dataOff.Add(row.Key); else _dataOff.Remove(row.Key);
            if (k == DamageableObjectKind.Scenery && NightScenery.Is(row)) _night[row.Key] = outdoorNight?.Contains(row.Key) == true;
            if (k == DamageableObjectKind.Trap && DataFlag(row, TrapRules.DontDrawFlag)) _dontDrawTraps.Add(row.Key);
            // The tile's list leaves out what the data stores destroyed or off (0x4407C0).
            if (k == DamageableObjectKind.Trap && !DataFlag(row, 0x3))
                _traps.Add((row.Key, entity, new(checked((int)row.WorldX.Value), checked((int)row.WorldY.Value)), unchecked((int)(row.EffectiveFields.FirstOrDefault(f => f.Slot == ObjectFlagsSlot)?.Number ?? 0))));
        }
    }

    public int Count => _objects.Count;

    /// <summary>ARC-WORLD-5470: the map's trap objects (type 17) that the session has not destroyed or switched off, in row order, with their object flags now (the recorded spotted and PC-placed marks over the data's).</summary>
    public IEnumerable<(CellCoord Cell, int ObjectFlags)> StandingTraps(GameSessionOwner session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return _traps.Where(trap => !IsGone(session, trap.Key)).Select(trap => (trap.Cell, session.TrapFlags(new(_map, trap.Entity), trap.Flags)));
    }

    private Dictionary<string, AreaObjectKey>? _sceneries;

    /// <summary>The cell of the map's scenery whose goal runs <paramref name="owner"/> names (its session entity, or the cast id an eye candy's run has), while the session has not destroyed it or switched it off; null for any other owner.</summary>
    public CellCoord? StandingScenery(GameSessionOwner session, string owner)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(owner);
        if (_sceneries is null)
        {
            _sceneries = new(StringComparer.Ordinal);
            foreach (var (key, found) in _objects)
                if (found.Kind == DamageableObjectKind.Scenery) { _sceneries[found.Entity] = key; if (key.Sector is null) _sceneries[AreaSpellCastMap.RowId(found.Row)] = key; }
        }
        return _sceneries.TryGetValue(owner, out var scenery) && !IsGone(session, scenery) ? new(checked((int)_objects[scenery].Row.WorldX!.Value), checked((int)_objects[scenery].Row.WorldY!.Value)) : null;
    }

    /// <summary>ARC-DEV-255: the keys of the shown map's attackable portals, containers, scenery and traps, in row order (a smoke picks one).</summary>
    public IReadOnlyCollection<AreaObjectKey> Keys => _objects.Keys;

    /// <summary>ARC-DEV-255: the shown map's attackable object (a portal, container, scenery or trap) named by its session entity, the id
    /// a script's object handle and a cast hold, or null for any other entity (an NPC, an item, a wall).</summary>
    public AreaObjectKey? KeyOfEntity(string entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        foreach (var pair in _objects)
            if (pair.Value.Entity == entity) return pair.Key;
        return null;
    }

    /// <summary>ARC-DEV-261: the session entity (the id a script's object handle holds) of the shown map's attackable object <paramref name="key"/>, or null for any other row.</summary>
    public string? EntityOfKey(AreaObjectKey key) => _objects.TryGetValue(key, out var found) ? found.Entity : null;

    /// <summary>The attackable object drawn as <paramref name="key"/>, or null for anything else (an NPC, a wall, an object the session
    /// destroyed or switched off, an item no longer on the ground). <paramref name="trapped"/> says whether a row's use script is a
    /// trap (ARC-COMBAT-011); without it none is.</summary>
    public AreaObjectAttackTarget? Target(GameSessionOwner session, AreaObjectKey key, Func<AreaObjectRecord, bool>? trapped = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (_objects.TryGetValue(key, out var found))
        {
            if (ObjectGone(session, found)) return null;
            // ARC-SCRIPT-2386 (IV13, screen pick 0x43D9F0): a switched-off item (a script's toggle) is not a target.
            if (found.Kind == DamageableObjectKind.Item && session.QueryItemOff(_map, found.Entity, dataOff: false)) return null;
            var read = CombatFieldReader.ReadBreakable(found.Row);
            if (read.Fields is not { } fields) return new(found.Entity, found.Row, found.Kind, null, null, null, $"{read.Failure} {read.Detail}");
            var cell = new CellCoord(checked((int)found.Row.WorldX!.Value), checked((int)found.Row.WorldY!.Value));
            SessionOpenableBaseline? openable = found.Kind switch
            {
                DamageableObjectKind.Portal when _portals.TryGetValue(key, out var portal) => portal.Baseline,
                DamageableObjectKind.Container => ContainerBaseline(found.Row, fields),
                _ => null,
            };
            return SessionObjectFacts.FromCombatFields(fields, cell, openable, trapped?.Invoke(found.Row) == true) is { } baseline
                ? new(found.Entity, found.Row, found.Kind, new(_map, found.Entity, baseline with { NightOutdoor = _night.TryGetValue(key, out var outdoor) ? outdoor : null }), null, null, null)
                : new(found.Entity, found.Row, found.Kind, null, null, null, "values outside the damage rules' bounds");
        }
        // An item on the ground (the seed's, not taken or deleted).
        if (_inventory is null || !_inventory.TryGetEntity(key, out var item) || !_inventory.TryGetRow(item, out var row)) return null;
        if (session.QueryMapInventory(_map)?.Ground.FirstOrDefault(g => g.Item.Entity == item) is not { } lying) return null;
        // ARC-SCRIPT-2386 (IV15, screen pick 0x43D9F0): a switched-off item (a script's toggle, a thrown item in flight) is not a target; ARC-SCRIPT-2397 (IV18): nor is one whose map data is off.
        if (session.QueryItemOff(_map, item, lying.Item.Facts.OffInData)) return null;
        if (CombatFieldReader.Read(row).Fields is not { } itemFields) return new(item, row, DamageableObjectKind.Item, null, null, null, "item fields do not read");
        return SessionWearItem.FromCombatFields(item, itemFields) is { } wear && SessionObjectFacts.ItemFacts(itemFields, trapped?.Invoke(row) == true) is { } facts
            ? new(item, row, DamageableObjectKind.Item, null, wear, facts, null)
            : new(item, row, DamageableObjectKind.Item, null, null, null, "values outside the durability bounds");
    }

    /// <summary>ARC-TECHNOLOGY-5471: the damage target of an object that is no row of the map's data (a laid marker, a created scenery) from its row's fields; null when they give no baseline.</summary>
    internal static AreaObjectAttackTarget? CreatedTarget(SessionMapId map, string entity, AreaObjectRecord row, bool trapped) =>
        CombatFieldReader.ReadBreakable(row).Fields is { } fields && row is { WorldX: { } x, WorldY: { } y }
        && SessionObjectFacts.FromCombatFields(fields, new CellCoord(checked((int)x), checked((int)y)), null, trapped) is { } baseline
            ? new(entity, row, baseline.Kind, new(map, entity, baseline), null, null, null) : null;

    // ARC-DEV-5515: the four kept answers below stand under the session's standing stamp. What each reads of the records: Gone the condition of the objects, the day of the night scenery (part of the stamp), the off record of the sceneries, and of the NPCs the off record, the written
    // off bit (object flag 0x2), the destroyed mark and the away map; SceneryOffStates the off record of the sceneries and the condition of the objects; Undrawn what Gone reads and a trap's spot mark; Busted the condition. The rows' own data does not change. A new read of another
    // recorded property belongs in GameSessionOwner.ObjectStandingProperties, else the answer goes stale.
    private (SessionObjectStandingStamp Stamp, IReadOnlySet<AreaObjectKey> Keys)? _gone;

    /// <summary>ARC-DEV-5515: how often <see cref="Gone"/>, <see cref="Undrawn"/>, <see cref="SceneryOffStates"/> or <see cref="Busted"/> read the map's objects again (a test counts it).</summary>
    public int Walks { get; private set; }

    /// <summary>
    /// ARC-SCRIPT-2324 (ledger OT8): whether a scenery's off flag (0x2) is set now: the map data's bit, or the record of a script's toggle state (56) over it
    /// (<see cref="GameSessionOwner.QueryObjectOff"/>). Any other static object type is never asked: only a scenery is toggled and read as off.
    /// Night scenery reads neither: the original's hourly refresh and its sector load write the flag from the hour and the tile over the data's and a script's (ledger R5759-1). A broken lamp a sector load switched on again stands at any hour,
    /// since the hourly refresh passes a broken one by (ledger R6292-2).
    /// </summary>
    private bool SceneryOff(GameSessionOwner session, (AreaObjectRecord Row, string Entity, DamageableObjectKind Kind) found) =>
        found.Kind == DamageableObjectKind.Scenery && (_night.TryGetValue(found.Row.Key, out var outdoor)
            ? outdoor && session.NightSceneryDay && !StandsBroken(session, found)
            : session.QueryObjectOff(_map, found.Entity, _dataOff.Contains(found.Row.Key)));

    private bool StandsBroken(GameSessionOwner session, (AreaObjectRecord Row, string Entity, DamageableObjectKind Kind) found) =>
        session.QueryObjectCondition(_map, found.Entity, found.Kind) == SessionObjectCondition.StandsBroken;

    private (SessionObjectStandingStamp Stamp, IReadOnlyDictionary<AreaObjectKey, bool> States)? _sceneryOff;

    /// <summary>
    /// ARC-SCRIPT-2585 (ledger OT10): the sceneries of the shown map that a script's toggle state (56) changed, by their key: true for off, false for on over a data that stores it off, and (ledger R6293-1, R6293-3) those a break switched off
    /// until their respawn: true, whatever a toggle says, night scenery among them; and every destroyed object of the map (a scenery, door, container or trap): true. The lights of these objects follow the state
    /// (<see cref="AreaLocalLighting.WithObjectsOff"/>); any other scenery is not listed, so its lights stand as the map data loaded them, nor is standing night scenery, whose lights follow the hour, except a broken lamp a sector load switched on again (false: it burns by day too). The same dictionary is returned while the objects' recorded state is unchanged, and
    /// across revisions that change nothing here.
    /// </summary>
    public IReadOnlyDictionary<AreaObjectKey, bool> SceneryOffStates(GameSessionOwner session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var stamp = session.ObjectStandingStamp;
        if (_sceneryOff is { } known && known.Stamp == stamp) return known.States;
        Walks++;
        var states = new Dictionary<AreaObjectKey, bool>();
        foreach (var pair in _objects)
            if (BreakTookAway(session, pair.Value)) states[pair.Key] = true;
            else if (StandsBroken(session, pair.Value)) states[pair.Key] = false;
            else if (pair.Value.Kind == DamageableObjectKind.Scenery && !_night.ContainsKey(pair.Key) && session.QueryObjectOffRecord(_map, pair.Value.Entity) is { } off) states[pair.Key] = off;
        IReadOnlyDictionary<AreaObjectKey, bool> result = _sceneryOff is { } previous && previous.States.Count == states.Count && !states.Except(previous.States).Any() ? previous.States : states;
        _sceneryOff = (stamp, result);
        return result;
    }

    private static bool DataFlag(AreaObjectRecord row, int bit) =>
        row.EffectiveFields.FirstOrDefault(f => f.Slot == ObjectFlagsSlot) is { Presence: AreaPresence.Value, Number: { } flags and >= int.MinValue and <= uint.MaxValue } && (flags & bit) != 0;

    /// <summary>ARC-SCRIPT-2324: the object flag "off" (0x2) of a row's map data.</summary>
    internal static bool DataOff(AreaObjectRecord row) =>
        row.EffectiveFields.FirstOrDefault(f => f.Slot == ObjectFlagsSlot) is { Presence: AreaPresence.Value, Number: { } flags and >= int.MinValue and <= uint.MaxValue } && (flags & AreaUseScriptHost.OffObjectFlagBit) != 0;

    /// <summary>The objects the session destroyed or switched off (since ARC-WORLD-114 also the NPCs a script switched off, since ARC-SCRIPT-052
    /// those a script destroyed): the view no
    /// longer draws them, and since ARC-WORLD-065 they no longer block a step (the live overlay moves their T0 records). The same set is returned, without a walk of the map, until a property it reads is written
    /// (<see cref="GameSessionOwner.ObjectStandingStamp"/>, ARC-DEV-5515).</summary>
    public IReadOnlySet<AreaObjectKey> Gone(GameSessionOwner session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var stamp = session.ObjectStandingStamp;
        if (_gone is { } known && known.Stamp == stamp) return known.Keys;
        Walks++;
        var keys = _objects.Where(pair => ObjectGone(session, pair.Value)).Select(pair => pair.Key)
            .Concat(_npcs.Where(pair => NpcGone(session, pair.Value.Entity, pair.Value.Flags)).Select(pair => pair.Key)).ToHashSet();
        // An unchanged set keeps its reference, so overlays cached on it stay valid across unrelated revisions.
        IReadOnlySet<AreaObjectKey> result = _gone is { } previous && previous.Keys.SetEquals(keys) ? previous.Keys : keys;
        _gone = (stamp, result);
        return result;
    }

    private (SessionObjectStandingStamp Stamp, IReadOnlySet<AreaObjectKey> Keys, IReadOnlySet<AreaObjectKey> Gone)? _undrawn;

    /// <summary>
    /// ARC-RENDER-4881: the objects the view draws no body for: <see cref="Gone"/> and the trap objects the map data stores don't-draw (flag 0x100) that no spot mark was recorded on
    /// (<see cref="GameSessionOwner.TrapSpotRecorded"/>; the mark clears the flag, ledger TT4). The area data keeps those traps' bodies, so a spotted trap appears at once and after a
    /// save and load. Computed again only when the recorded object state changes (the same set while nothing changed); a map without a don't-draw trap returns <see cref="Gone"/> itself.
    /// </summary>
    public IReadOnlySet<AreaObjectKey> Undrawn(GameSessionOwner session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var gone = Gone(session);
        if (_dontDrawTraps.Count == 0) return gone;
        var stamp = session.ObjectStandingStamp;
        if (_undrawn is { } known && known.Stamp == stamp && ReferenceEquals(known.Gone, gone)) return known.Keys;
        Walks++;
        var keys = new HashSet<AreaObjectKey>(gone);
        foreach (var key in _dontDrawTraps)
            if (!session.TrapSpotRecorded(new(_map, _objects[key].Entity))) keys.Add(key);
        IReadOnlySet<AreaObjectKey> result = _undrawn is { } previous && previous.Keys.SetEquals(keys) ? previous.Keys : keys;
        _undrawn = (stamp, result, gone);
        return result;
    }

    /// <summary>Whether <paramref name="key"/> is a trap object that stands on the map and is not drawn, since nobody spotted it: the original's screen pick finds it all the same, and its target test then refuses it (ledger R6271-4).</summary>
    public bool StandsUndrawn(GameSessionOwner session, AreaObjectKey key)
    {
        ArgumentNullException.ThrowIfNull(session);
        return _dontDrawTraps.Contains(key) && !session.TrapSpotRecorded(new(_map, _objects[key].Entity)) && !IsGone(session, key);
    }

    /// <summary>ARC-RENDER-3126: whether <paramref name="key"/> is one of <see cref="Gone"/> now, read for that one object. <see cref="Gone"/> walks every object of the map again after each change of
    /// what it reads; a question about one object asks here.</summary>
    public bool IsGone(GameSessionOwner session, AreaObjectKey key)
    {
        ArgumentNullException.ThrowIfNull(session);
        return _objects.TryGetValue(key, out var found) && ObjectGone(session, found)
            || _npcs.TryGetValue(key, out var npc) && NpcGone(session, npc.Entity, npc.Flags);
    }

    /// <summary>ARC-MAGIC-5736 (PF17): how the door, window, container, scenery or trap <paramref name="key"/> is gone (destroyed, or switched off by its break or a script); null when it stands or is none of them.</summary>
    public AreaProjectileFlights.CritterPresence? GoneAs(GameSessionOwner session, AreaObjectKey key)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!_objects.TryGetValue(key, out var found) || !ObjectGone(session, found)) return null;
        return session.QueryObjectCondition(_map, found.Entity, found.Kind) == SessionObjectCondition.Destroyed ? AreaProjectileFlights.CritterPresence.Destroyed : AreaProjectileFlights.CritterPresence.Off;
    }

    private bool ObjectGone(GameSessionOwner session, (AreaObjectRecord Row, string Entity, DamageableObjectKind Kind) found) => BreakTookAway(session, found) || SceneryOff(session, found);

    // Destroyed, or broken and waiting for its respawn: gone whatever the hour or a script says, and its lights with it.
    private bool BreakTookAway(GameSessionOwner session, (AreaObjectRecord Row, string Entity, DamageableObjectKind Kind) found) =>
        session.QueryObjectCondition(_map, found.Entity, found.Kind) is SessionObjectCondition.Destroyed or SessionObjectCondition.Off;

    private bool NpcGone(GameSessionOwner session, string entity, long flags) =>
        AreaUseScriptHost.NpcOff(session, _map.RuntimeMap, entity, flags)
        || AreaUseScriptHost.Destroyed(session, _map.RuntimeMap, entity)
        // ARC-WORLD-2039 (FM1): an NPC a script's teleport moved to another map is no object of this map's lists (the original moves its record; this map's away change names where it stands).
        || session.QueryMapChange(_map, AreaCompanionPlacement.MapKey(entity)) is { } away and >= 1 && away != _map.RuntimeMap;

    /// <summary>
    /// Whether the light of the creature <paramref name="key"/> is out because the session took the creature away (destroyed it, switched it off, or moved it to another map), null when it is no creature of the map's rows (ledger R6816-2).
    /// One that only its map data stores off keeps its light, as in the original (R6816-1).
    /// </summary>
    public bool? CreatureLightOut(GameSessionOwner session, AreaObjectKey key)
    {
        ArgumentNullException.ThrowIfNull(session);
        // Asked as if the data stored it on: what is left is the session's doing.
        return _npcs.TryGetValue(key, out var npc) ? NpcGone(session, npc.Entity, npc.Flags & ~(long)AreaUseScriptHost.OffObjectFlagBit) : null;
    }

    private (GameSessionVersion Version, IReadOnlyList<(AreaObjectKey Key, string Entity, CellCoord World)> Npcs)? _switchedOn;

    /// <summary>
    /// ARC-WORLD-1436: the NPCs the map data stores off (object flag 0x2) that the session has switched on (the quest NPCs a heartbeat switches on, ARC-SCRIPT-1360) and that are alive and
    /// not destroyed, with the world cell of their map data. The T0 step evidence leaves a data-off record out of its blockers, so such an NPC blocks no step until the live overlay holds
    /// its cell (<see cref="AreaOccupancy.WithHeld"/>); an NPC the AI host walked off its cell is the host's to hold. The same list is returned while the session's version is unchanged.
    /// </summary>
    public IReadOnlyList<(AreaObjectKey Key, string Entity, CellCoord World)> SwitchedOn(GameSessionOwner session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var version = session.Version;
        if (_switchedOn is { } known && known.Version == version) return known.Npcs;
        var list = _npcs.Where(pair => (pair.Value.Flags & AreaUseScriptHost.OffObjectFlagBit) != 0
                && !AreaUseScriptHost.NpcOff(session, _map.RuntimeMap, pair.Value.Entity, pair.Value.Flags)
                && !AreaUseScriptHost.Destroyed(session, _map.RuntimeMap, pair.Value.Entity) && !session.QueryNpcKilled(pair.Value.Entity))
            .Select(pair => (pair.Key, pair.Value.Entity, pair.Value.Cell)).ToArray();
        IReadOnlyList<(AreaObjectKey Key, string Entity, CellCoord World)> result = _switchedOn is { } previous && previous.Npcs.SequenceEqual(list) ? previous.Npcs : list;
        _switchedOn = (version, result);
        return result;
    }

    /// <summary>
    /// ARC-AI-1636 (0x43F630, the AI's busted test of a focus): whether the shown map's object <paramref name="key"/> is busted now. Not for a destroyed or switched-off object (the original's test answers 0 once object flag 0x1 is set, and
    /// the AI reads those as gone first). A portal or container reads its lock domain's busted bit 0x80 (a window the hits broke, or the map data's); a scenery or trap its busted condition (the stored flag 0x2 of its type flags
    /// at T0, or the break the session recorded). Any other row, a wall (answered 0 by the original: its validity is the wall rule's) or an object whose fields give no baseline is not busted.
    /// </summary>
    [OriginalFunction(0x43F630, OriginalFunctionScope.Partial)]
    public bool IsBusted(GameSessionOwner session, AreaObjectKey key, Func<AreaObjectRecord, bool>? trapped = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!_objects.TryGetValue(key, out var found) || Target(session, key, trapped) is not { Object: { } target }) return false;
        return found.Kind switch
        {
            DamageableObjectKind.Scenery or DamageableObjectKind.Trap => session.QueryObject(target).Condition == SessionObjectCondition.Busted,
            DamageableObjectKind.Portal or DamageableObjectKind.Container => target.Baseline.Openable is { } baseline
                && (session.QueryOpenable(new SessionOpenable(target.Map, target.Entity), baseline).Flags & LockRules.BustedBit) != 0,
            _ => false,
        };
    }

    private (SessionObjectStandingStamp Stamp, IReadOnlyList<AreaObjectKey> Keys)? _busted;

    /// <summary>ARC-RENDER-033: the scenery and traps the session busted (they take their destroyed ART). The same list is returned while the objects' recorded state is
    /// unchanged.</summary>
    public IReadOnlyList<AreaObjectKey> Busted(GameSessionOwner session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var stamp = session.ObjectStandingStamp;
        if (_busted is { } known && known.Stamp == stamp) return known.Keys;
        Walks++;
        var keys = Array.AsReadOnly(_objects.Where(pair => pair.Value.Kind is DamageableObjectKind.Scenery or DamageableObjectKind.Trap
            && session.QueryObjectCondition(_map, pair.Value.Entity, pair.Value.Kind) == SessionObjectCondition.Busted).Select(pair => pair.Key).ToArray());
        _busted = (stamp, keys);
        return keys;
    }

    /// <summary>One line for the status bar about an object attack (no original text).</summary>
    public static string Describe(SessionObjectAttackResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Disposition == GameSessionDisposition.Rejected) return $"attack refused: {result.Failure}";
        if (result.Resolution is not { } resolution) return "attack: nothing happened";
        if (resolution.Refusal != AttackRefusal.None) return $"attack: {resolution.Refusal}";
        if (resolution.Damage is { Prevented: not DamagePrevention.None } prevented) return $"hit: no damage ({prevented.Prevented})";
        if (result.Vetoed) return "hit: the object's script cancelled the damage";
        if (result.Life is { } life) return $"critical miss: the hero takes {life.HitPointDamage} damage";
        var trap = result.Host.HasFlag(SessionObjectHostSteps.TrapFires) ? " — its trap goes off" : "";
        if (result.Object is { } hit)
            return (hit.Broken ? $"hit: {hit.Damage - hit.DamageBefore} damage, {(result.Host.HasFlag(SessionObjectHostSteps.DestroyKept) ? KeptBroke(hit.Break) : Broke(hit.Break))}" : $"hit: {hit.Damage - hit.DamageBefore} damage") + trap;
        if (result.Item is { } item) return item.Break switch
        {
            Arcanum.Simulation.Items.ItemBreakStep.Broken => "hit: the item breaks",
            Arcanum.Simulation.Items.ItemBreakStep.Deleted => result.Host.HasFlag(SessionObjectHostSteps.DestroyKept) ? "hit: the destroy is refused, the item stays" : "hit: the item is destroyed",
            _ => $"hit: the item has {item.Condition?.HitPoints} hit points left",
        } + trap;
        return "attack: no damage";
    }

    // ARC-SCRIPT-2686: a destroy the object's destroy point refused (the object stays, the break's other effects stand).
    private static string KeptBroke(ObjectBreak kind) => kind switch
    {
        ObjectBreak.ContainerSpilled => "the container breaks, but it is not destroyed",
        _ => "the destroy is refused, the object stays",
    };

    private static string Broke(ObjectBreak kind) => kind switch
    {
        ObjectBreak.Destroyed => "destroyed",
        ObjectBreak.WindowBusted => "the window is busted",
        ObjectBreak.Spared => "a junk pile does not break",
        ObjectBreak.ContainerSpilled => "the container breaks and spills its contents",
        ObjectBreak.SceneryRespawns => "it breaks and will come back",
        ObjectBreak.SceneryBusted or ObjectBreak.TrapBusted => "busted",
        _ => kind.ToString(),
    };

    /// <summary>A container's lock baseline: its flags (field 0x38) and lock key (field 0x3A), its current ART's frame and whether it is a
    /// junk pile (ARC-WORLD-101: the loot window's open attempt reads the same baseline as an attack).</summary>
    public static SessionOpenableBaseline ContainerBaseline(AreaObjectRecord row, CombatBreakableFields fields)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(fields);
        return new(OpenableKind.Container, unchecked((int)Field(row, TypeFlagsSlot)), unchecked((int)Field(row, KeySlot)),
            (int)((fields.Object.CurrentArt >> 14) & 31), fields.Object.Prototype == SessionObjectFacts.JunkPilePrototypeFile);
    }

    /// <summary>ARC-SCRIPT-1164 (WO3, WO4), ARC-SCRIPT-4027: what a script's lock, open and change art number actions read of a container among <paramref name="rows"/> (the shown map's): its lock identity, T0 baseline and the
    /// frame count <paramref name="frames"/> answers for its art; null for an object that is no container there or whose breakable fields do not read.</summary>
    public static AreaScriptOpenable? ContainerScriptOpenable(int runtimeMap, IReadOnlyList<AreaObjectRecord> rows, string entity, Func<AreaObjectRecord, int> frames)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(frames);
        var row = rows.FirstOrDefault(o => o.Type == CombatFieldReader.ContainerType && AreaUseScriptHost.EntityId(o) == entity);
        if (row is null || CombatFieldReader.ReadBreakable(row).Fields is not { } fields) return null;
        return new(new(new(runtimeMap), entity), ContainerBaseline(row, fields), null, frames(row));
    }

    private static long Field(AreaObjectRecord row, int slot) =>
        row.EffectiveFields.FirstOrDefault(f => f.Slot == slot && f.Presence == AreaPresence.Value)?.Number ?? 0;
}
