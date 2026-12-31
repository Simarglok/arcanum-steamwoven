using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// An NPC the hero can click in combat mode (ARC-COMBAT-005): its entity id, its row, whether it is dead now (its map data or
/// the session), whether it follows the hero (the original wants left Alt to attack a follower) and its combat values (or why
/// its stored fields give none).
/// </summary>
public sealed record AreaCombatTarget(string Entity, AreaObjectRecord Row, bool Dead, bool Follower, SessionCritterCombatBuild Build);

/// <summary>ARC-WORLD-106: an item an NPC wears now (<see cref="AreaCombatHost.Worn"/>): its slot, entity, combat fields and durability
/// values.</summary>
public readonly record struct AreaNpcWornItem(Arcanum.Simulation.Equipment.EquipmentSlot Slot, string Entity, CombatFields Fields, SessionWearItem Wear);

/// <summary>
/// ARC-COMBAT-005: the AREA viewer's combat targets. Every NPC of a map with an inventory seed (ARC-UI-004; every NPC of the map
/// is a holder there) is a target; its combat values come from its effective fields (<see cref="CombatFieldReader.Read"/>) and
/// the fields of the items it wears. Since ARC-WORLD-106 the worn items are the session's (<see cref="Worn"/>: the NPC's list as the
/// session shows it, with a regeneration's best-items record, the items given to or made for it and without the taken, dropped,
/// destroyed or broken ones), rebuilt when that set changes; <see cref="Critter(int, string)"/> keeps the map data's worn items for the
/// values that do not depend on them (wearer and best-items chooser). The same reader serves the pinned exterior, the cave and every
/// whole map. It holds no session state: life, party and wear come from the session it is given (the event world's questions from
/// <c>session</c>, the viewer's shown session).
/// </summary>
public sealed class AreaCombatHost : IAreaEventObjects
{
    private readonly AreaInventoryHost _inventory;
    private readonly RecordResolver _resolver;
    private readonly Func<int, CombatFields?>? _prototypes;
    private readonly Func<GameSessionOwner?>? _session;
    // An entity names another object after a load (a created critter's or a made item's number is given again), so each of the three caches below
    // keeps the row its entry was read from and answers only for that same row.
    // ARC-MAGIC-1475: the session-less build over the written entries (SessionCritterIndexedWrites.Signature, empty when none) it was made for.
    private readonly Dictionary<(int Map, string Entity), (AreaObjectRecord Row, string Written, SessionCritterCombatBuild Build)> _builds = [];
    // ARC-WORLD-106: the NPC's build over the session's worn set it was made for (slot:item:prototype, in slot order), for one session (a
    // loaded save may reuse a made item's number for another item); and the worn sets of one session revision, kept only when every
    // worn item had fields (a prototype may load later without a revision).
    private readonly Dictionary<(int Map, string Entity), (AreaObjectRecord Row, string Worn, SessionCritterCombatBuild Build)> _wornBuilds = [];
    // ARC-SCRIPT-4351: the session a cache was made for is held weakly, so a host kept across a load does not keep the replaced session alive.
    private WeakReference<GameSessionOwner>? _buildSession;
    private readonly Dictionary<(int Map, string Entity), IReadOnlyList<AreaNpcWornItem>?> _wornNow = [];
    private (WeakReference<GameSessionOwner> Session, long Revision)? _wornStamp;
    // The combat fields of an object row, by entity (null: the row does not read), read once per row; without a row: lent for a smoke, for any row of the entity.
    private readonly Dictionary<string, (AreaObjectRecord? Row, CombatFields? Fields)> _rowFields = new(StringComparer.Ordinal);
    // The NPC holders of one map as the session last showed them, and the NPC holding each of their items (ARC-UI-031), rebuilt when
    // the session or what its holders are listed by changes (GameSessionOwner.QueryHolderListVersion).
    // ARC-DEV-072: one entry per map (a visiting companion's holder lies on its home map, the shown map's NPCs on the shown one).
    private (WeakReference<GameSessionOwner> Session, long Lists)? _holdersStamp;
    private int _holdersCreated;
    // The maps asked about that have no seed in the session, and the revision they were asked at.
    private readonly HashSet<int> _unattached = [];
    private long _unattachedRevision;
    private readonly HashSet<int> _refusedAttach = [];
    private readonly Dictionary<int, (Dictionary<string, SessionHolderInventory> Holders, Dictionary<string, string> NpcItems)> _holders = [];
    // ARC-MAGIC-1336: per map, the item entity -> its container's entity, read from the same holders as _holders and dropped with them.
    private readonly Dictionary<int, Dictionary<string, string>> _containerItems = [];
    private readonly Dictionary<(int Map, string Entity), SessionHolderInventory?> _holderNow = [];
    private readonly HashSet<int> _attachTried = [];

    /// <param name="inventory">The maps' seeds and object rows.</param>
    /// <param name="prototypes">ARC-WORLD-106: an item prototype's stored fields (the facts of an item the session made or a regeneration
    /// created for an NPC, which has no object row), or null while they are not loaded; null: such an item has no facts.</param>
    /// <param name="session">ARC-WORLD-106: the session the event world's questions (<see cref="Facts(int, string)"/>) read the NPC's wear
    /// from; null or no session: its map data's.</param>
    public AreaCombatHost(AreaInventoryHost inventory, Func<int, CombatFields?>? prototypes = null, Func<GameSessionOwner?>? session = null)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        _inventory = inventory;
        _resolver = inventory.Resolver;
        _prototypes = prototypes;
        _session = session;
    }

    public bool Covers(int runtimeMap) => _resolver.Holds(runtimeMap);

    /// <summary>ARC-MAGIC-014: the session entity id of a map object (its inventory seed's), or null.</summary>
    public string? Entity(int runtimeMap, AreaObjectKey key) =>
        Held(runtimeMap, out var map) && map.TryGetEntity(key, out var entity) ? entity : null;

    /// <summary>ARC-AI-1369: the key of the row the session entity names on that map's data, or of a created critter's one-row map; null for an entity of neither.</summary>
    public AreaObjectKey? RowKey(int runtimeMap, string entity) =>
        Held(runtimeMap, out var map) && map.TryGetRow(entity, out var row) ? row.Key
        : _resolver.CreatedMap(entity) is { } made && made.TryGetRow(entity, out var created) ? created.Key : null;

    /// <summary>ARC-WORLD-5877: the lookup by identity over the records this host reads (<see cref="AreaInventoryHost.Known"/>).</summary>
    public IAreaKnownObjects Known(GameSessionOwner session, int shownMap) => _inventory.Known(session, shownMap);

    /// <summary>ARC-WORLD-039: whether an object of the map's T0 data has this session entity id (a deferred call's role).</summary>
    public bool HasObject(int runtimeMap, string entity) => Held(runtimeMap, out var map) && map.TryGetRow(entity, out _);

    /// <summary>ARC-WORLD-039: the NPC's life facts from its combat fields on that map, or null. ARC-WORLD-106: with the items the
    /// session's NPC wears (its normal resistance counts its armour) when the host was given the session; the map data's when that build
    /// fails (only the normal resistance depends on the worn items, and a null answer would drop the NPC's life timers).</summary>
    public LifeFacts? Facts(int runtimeMap, string entity) =>
        (_session?.Invoke() is { } session ? Sector(session, Build(session, runtimeMap, entity).Combat)?.Facts : null) ?? Build(runtimeMap, entity).Combat?.Facts;

    // ARC-WORLD-5002 (AQ3, AQ5): the build with the aptitude adjustment of the sector the NPC stands in now (the poison tick's normal resistance counts the worn armour's aptitude-bound part), and a levelled follower's saved sheet (ARC-COMBAT-5590).
    private static SessionCritterCombat? Sector(GameSessionOwner session, SessionCritterCombat? build) => build is null ? null : session.WithNpcSheet(build);

    /// <summary>ARC-DEV-076 (MIG3): <see cref="Facts(int, string)"/> by identity: the NPC's life facts wherever it stands (a companion on a
    /// map other than its home map answers as on its home map), or null without a record. ARC-SCRIPT-4145: they are read from the rows of the
    /// record itself, never by the home map's number: a companion from another window of the shown map and a created critter (ARC-WORLD-1158,
    /// its one-row map) have no row in the map held under that number, and a null answer drops their AI tick and life timers.</summary>
    public LifeFacts? Facts(string entity) =>
        Record(entity ?? throw new ArgumentNullException(nameof(entity))) is { } found
            ? (_session?.Invoke() is { } session ? Sector(session, Build(session, found.Map, entity).Combat)?.Facts : null) ?? Build(found.Map, entity).Combat?.Facts
            : null;

    /// <summary>ARC-WORLD-5360: the effect list the NPC's data stores, by identity as <see cref="Facts(string)"/> (its facts carry none); empty without a record or a build.</summary>
    public IReadOnlyList<SessionEffect> StoredEffects(string entity) =>
        Record(entity ?? throw new ArgumentNullException(nameof(entity))) is { } found
            ? ((_session?.Invoke() is { } session ? Build(session, found.Map, entity).Combat : null) ?? Build(found.Map, entity).Combat)?.StoredEffects ?? [] : [];

    /// <summary>ARC-DEV-076 (MIG3): whether any reachable map's stored objects hold this entity (a deferred call's role), wherever the
    /// object stands now; <see cref="HasObject(int, string)"/> asks one map's rows.</summary>
    public bool HasObject(string entity) => Record(entity ?? throw new ArgumentNullException(nameof(entity))) is not null;

    /// <summary>ARC-WORLD-103: the NPC's combat values from its combat fields on that map, or null. Its worn items are the map data's: the
    /// regeneration asks it for the wearer and the best-items chooser, which do not depend on them, while the session's lists change.</summary>
    public SessionCritterCombat? Critter(int runtimeMap, string entity) => Build(runtimeMap, entity).Combat;

    /// <summary>ARC-DEV-076 (MIG3): <see cref="Critter(int, string)"/> by identity.</summary>
    public SessionCritterCombat? Critter(string entity) => Build(entity ?? throw new ArgumentNullException(nameof(entity))).Combat;

    /// <summary>The NPC drawn as <paramref name="key"/> on <paramref name="runtimeMap"/>, or null for anything else.</summary>
    public AreaCombatTarget? Target(GameSessionOwner session, int runtimeMap, AreaObjectKey key)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (key.RuntimeMap == runtimeMap && CreatedRecord(key) is { } created) return Target(session, created);
        if (!Held(runtimeMap, out var map) || !map.TryGetEntity(key, out var entity)
            || HolderNow(session, runtimeMap, entity) is not { Kind: SessionHolderKind.Npc } holder)
            return null;
        return new(entity, map.Row(entity), holder.Dead, session.QueryCompanion(entity).LedByPc, Build(session, map, entity));
    }

    /// <summary>
    /// ARC-DEV-076 (MIG3, TM3, FM3): the NPC <paramref name="entity"/> as a combat target by identity alone, wherever it stands now (a
    /// companion carried onto a map other than its home map too): its row, whether it is dead and follows the PC, and its combat values
    /// with the items the session says it wears (<see cref="Build(GameSessionOwner, string)"/>); null for an entity no reachable map
    /// lists, one that is no NPC holder, or one the resolver cannot read (<see cref="Record"/>).
    /// </summary>
    public AreaCombatTarget? Target(GameSessionOwner session, string entity)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(entity);
        return Record(entity) is { } found ? Target(session, found) : null;
    }

    private AreaCombatTarget? Target(GameSessionOwner session, ResolvedRecord found)
    {
        var entity = found.Entity;
        if (HolderNow(session, found.HomeMap, entity) is not { Kind: SessionHolderKind.Npc } holder) return null;
        return new(entity, found.Row, holder.Dead, session.QueryCompanion(entity).LedByPc, Build(session, found.Map, entity));
    }

    /// <summary>ARC-DEV-076 (MIG3): the NPC drawn as <paramref name="key"/>, on whichever map's rows hold it: an object key names its map
    /// (<see cref="AreaObjectKey.RuntimeMap"/>), so a visiting companion's key resolves to the NPC through its home map's rows like a
    /// shown map object does; only a map this host holds answers (the hover asks every frame, so it reads no map: a visiting companion
    /// whose home is not held is asked by its entity, <see cref="Target(GameSessionOwner, string)"/>, which reads it once). The record
    /// is the key's own map's row.</summary>
    public AreaCombatTarget? Target(GameSessionOwner session, AreaObjectKey key)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (CreatedRecord(key) is { } created) return Target(session, created);
        if (!Held(key.RuntimeMap, out var map) || !map.TryGetEntity(key, out var entity)) return null;
        return Target(session, new ResolvedRecord(entity, map.RuntimeMap, map, map.Row(entity)));
    }

    // ARC-DEV-359: the row a created critter's key names (its one-row map answers by the key it was built with), or null for any other key.
    private ResolvedRecord? CreatedRecord(AreaObjectKey key)
    {
        if (key.SourceSha256 != Arcanum.Data.Objects.CreatedObjectRows.Source) return null;
        var entity = "oid:" + key.ObjectIdSha256;
        return _resolver.CreatedMap(entity) is { } map && map.TryGetRow(entity, out var row) && row.Key == key ? new ResolvedRecord(entity, map.RuntimeMap, map, row) : null;
    }

    internal (Dictionary<string, SessionHolderInventory> Holders, Dictionary<string, string> NpcItems) HolderIndex(GameSessionOwner session, int runtimeMap)
    {
        DropStaleHolders(session);
        if (_holders.TryGetValue(runtimeMap, out var cached)) return cached;
        AttachRead(session, runtimeMap);
        HolderReads++;
        var holders = session.QueryMapInventory(new(runtimeMap))?.Holders.ToDictionary(holder => holder.Entity, StringComparer.Ordinal) ?? [];
        // ARC-DEV-359: the critters the session created on this map are NPC holders (ARC-DEV-386: the session's seed lists them with what it added; one the seed does not list yet, as before the map's seed is
        // attached again, is an NPC holder with an empty list).
        foreach (var made in _resolver.CreatedOn(runtimeMap)) holders.TryAdd(made, new SessionHolderInventory(made, SessionHolderKind.Npc, false, []));
        var npcItems = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var holder in holders.Values.Where(holder => holder.Kind == SessionHolderKind.Npc))
            foreach (var item in holder.Items) npcItems.TryAdd(item.Entity, holder.Entity);
        return _holders[runtimeMap] = (holders, npcItems);
    }

    /// <summary>How often the holders of a map were listed (read by tests).</summary>
    internal int HolderReads { get; private set; }

    private void DropStaleHolders(GameSessionOwner session)
    {
        var version = session.QueryHolderListVersion();
        if (_holdersStamp is { } stamp && stamp.Session.TryGetTarget(out var stamped) && ReferenceEquals(stamped, session) && stamp.Lists == version && _holdersCreated == _resolver.CreatedVersion)
        {
            DropUnattached(session);
            return;
        }
        _holders.Clear();
        _holderNow.Clear();
        _attachTried.Clear();
        _containerItems.Clear();
        _unattached.Clear();
        // An attach moves no revision and may add an NPC of another window to a seed; the lists' version counts it.
        _holdersStamp = (new(session), version);
        _holdersCreated = _resolver.CreatedVersion;
        _unattachedRevision = session.Version.Revision;
    }

    // A map without a seed in the session has no lists to count: the resolver may read it, or the session take its seed, later. It is asked again once the session has moved.
    private void DropUnattached(GameSessionOwner session)
    {
        if (_unattachedRevision == session.Version.Revision) return;
        _unattachedRevision = session.Version.Revision;
        if (_unattached.Count == 0) return;
        foreach (var map in _unattached)
        {
            _holders.Remove(map);
            _containerItems.Remove(map);
            _attachTried.Remove(map);
        }
        foreach (var key in _holderNow.Keys.Where(key => _unattached.Contains(key.Map)).ToArray()) _holderNow.Remove(key);
        _unattached.Clear();
    }

    // ARC-DEV-072: a map the resolver read on demand has no seed in the session until it is first asked about (a given map's was
    // attached with the host, and a restore attaches them again).
    private void AttachRead(GameSessionOwner session, int runtimeMap)
    {
        // ARC-RENDER-3126: once per map until the session moves, so a refused seed is not checked again for every holder asked.
        if (_attachTried.Add(runtimeMap) && _inventory.AttachReadMap(session, runtimeMap) is { } refused && _refusedAttach.Add(runtimeMap))
            Console.WriteLine($"ARC-DEV-072 record-map-attach refused map={runtimeMap} failure={refused}");
        if (!session.HasMapInventory(new(runtimeMap))) _unattached.Add(runtimeMap);
    }

    // ARC-RENDER-3126: one holder as HolderIndex lists it, read alone; the index of all the map's holders is for the readers that need them all.
    internal SessionHolderInventory? HolderNow(GameSessionOwner session, int runtimeMap, string entity)
    {
        DropStaleHolders(session);
        if (_holders.TryGetValue(runtimeMap, out var all)) return all.Holders.GetValueOrDefault(entity);
        if (_holderNow.TryGetValue((runtimeMap, entity), out var known)) return known;
        AttachRead(session, runtimeMap);
        var found = session.QueryMapHolder(new(runtimeMap), entity)
            ?? (_resolver.CreatedOn(runtimeMap).Contains(entity) ? new SessionHolderInventory(entity, SessionHolderKind.Npc, false, []) : null);
        return _holderNow[(runtimeMap, entity)] = found;
    }

    // The map this host holds (given or read on demand), without reading one.
    private bool Held(int runtimeMap, out AreaInventoryMap map)
    {
        map = _resolver.Held(runtimeMap)!;
        return map is not null;
    }

    /// <summary>
    /// ARC-UI-031: the spell facts of an item an NPC of a map this host covers holds now, listed or worn, as the session shows the
    /// map's holders (a dead NPC's too: its dying fires its worn items, IC5): the item's fields (<see cref="ItemFields"/>: its object row,
    /// or since ARC-WORLD-106 a made item's prototype) through <see cref="SessionItemSpells.FromCombatFields"/> with the NPC as its holder
    /// (the parent field 0x58). The cast host's item lookup asks it for anything that is not the hero's; null for an item no NPC of that
    /// map holds (a container's, the hero's, a visiting companion's from its own map), a destroyed one, or one whose fields do not read as
    /// an item.
    /// </summary>
    public SessionItemSpells? NpcItemSpells(GameSessionOwner session, int runtimeMap, string entity)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(entity);
        if (!Held(runtimeMap, out var map)) return null;
        var (holders, npcItems) = HolderIndex(session, runtimeMap);
        if (!npcItems.TryGetValue(entity, out var holder) || session.IsItemDestroyed(entity)
            || holders[holder].Items.FirstOrDefault(item => item.Entity == entity) is not { Entity: not null } listed || ItemFields(map, listed) is not { } fields)
            return null;
        return SessionItemSpells.FromCombatFields(entity, holder, fields);
    }

    /// <summary>ARC-DEV-076 (MIG3): <see cref="NpcItemSpells(GameSessionOwner, int, string)"/> by identity of the item: the spell facts of an
    /// item an NPC of any map this host holds has now (a visiting companion's holder entry lies on its home map), or null.</summary>
    public SessionItemSpells? NpcItemSpells(GameSessionOwner session, string item)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(item);
        if (session.IsItemDestroyed(item)) return null;
        foreach (var map in _resolver.Maps)
            if (HolderIndex(session, map.RuntimeMap).NpcItems.ContainsKey(item)) return NpcItemSpells(session, map.RuntimeMap, item);
        // ARC-DEV-262: an item its NPC threw or a critical dropped lies loose and has left the NPC's list, but its spells stay its own (a thrown
        // grenade's explosion at the end of its flight): the holder is the NPC that held it.
        // ARC-MAGIC-2556: an item that has gone into a junk pile is the pile's (ContainerItemSpells), not its dropper's.
        if (session.QueryJunkPiles().Any(pile => pile.Items.Any(inPile => inPile.Entity == item))) return null;
        return session.QueryDroppedItem(item) is { } dropped && Held(dropped.Map.RuntimeMap, out var lying) && ItemFields(lying, dropped.Item) is { } fields
            ? SessionItemSpells.FromCombatFields(item, dropped.Holder, fields) : null;
    }

    /// <summary>
    /// ARC-MAGIC-1336 (ledger IW44): the spell facts of an item a container of a map this host covers holds now, as the loot window lists it (the cast host's
    /// item lookup asks it for an item that is neither the hero's nor an NPC's, so a spell that targets an item in an inventory can name it): the item's fields
    /// (<see cref="ItemFields"/>) through <see cref="SessionItemSpells.FromCombatFields"/> with the container as its holder (the item is an object in its
    /// holder's inventory, at the holder's location). Null for an item no container lists (an NPC's, the hero's), a destroyed one, or one whose fields do not
    /// read as an item.
    /// </summary>
    public SessionItemSpells? ContainerItemSpells(GameSessionOwner session, string item)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(item);
        if (session.IsItemDestroyed(item)) return null;
        foreach (var map in _resolver.Maps)
        {
            if (!Held(map.RuntimeMap, out var held)) continue;
            // ARC-MAGIC-2556: a junk pile the session made is a container object on its cell (0x466E50, JP1) the map's seed does not list: its items are the pile's list, the pile their holder.
            if (session.QueryMapInventory(new(map.RuntimeMap))?.JunkPiles is { Count: > 0 } piles)
                foreach (var pile in piles)
                    if (pile.Items.FirstOrDefault(listed => listed.Entity == item) is { Entity: not null } inPile && ItemFields(held, inPile) is { } pileFields)
                        return SessionItemSpells.FromCombatFields(item, pile.Entity, pileFields);
            if (!ContainerItemIndex(session, map.RuntimeMap).TryGetValue(item, out var container)) continue;
            var (holders, _) = HolderIndex(session, map.RuntimeMap);
            if (holders[container].Items.FirstOrDefault(listed => listed.Entity == item) is { Entity: not null } found && ItemFields(held, found) is { } fields)
                return SessionItemSpells.FromCombatFields(item, container, fields);
        }
        return null;
    }

    /// <summary>
    /// The items of the substitute container (0x45F650, <see cref="AreaInventoryHost.SubstituteContainer"/>: no leader, within 20 tiles) of an NPC of <paramref name="runtimeMap"/>, in the container's order, each with its fields. Empty for an NPC
    /// with none, and for one of another map: its container stays there, and the original's teleport clears the link (ledger NI7).
    /// </summary>
    public IReadOnlyList<(string Entity, CombatFields Fields)> SubstituteItems(GameSessionOwner session, int runtimeMap, string npc)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(npc);
        if (Record(npc)?.HomeMap != runtimeMap || !Held(runtimeMap, out var map) || _inventory.SubstituteContainer(session, npc) is not { } container
            || HolderNow(session, runtimeMap, container) is not { Kind: SessionHolderKind.Container } holder)
            return [];
        var items = new List<(string, CombatFields)>();
        foreach (var item in holder.Items)
            if (!session.IsItemDestroyed(item.Entity) && ItemFields(map, item) is { Item: not null } fields) items.Add((item.Entity, fields));
        return items;
    }

    /// <summary>The fields of an item a container of a map this host covers holds now; null for an item no container lists, a destroyed one and one without fields.</summary>
    public CombatFields? ContainerItemFields(GameSessionOwner session, string item)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(item);
        if (session.IsItemDestroyed(item)) return null;
        foreach (var listing in _resolver.Maps)
            if (Held(listing.RuntimeMap, out var map) && ContainerItemIndex(session, listing.RuntimeMap).TryGetValue(item, out var container)
                && HolderNow(session, listing.RuntimeMap, container)?.Items.FirstOrDefault(listed => listed.Entity == item) is { Entity: not null } found)
                return ItemFields(map, found);
        return null;
    }

    internal Dictionary<string, string> ContainerItemIndex(GameSessionOwner session, int runtimeMap)
    {
        var (holders, _) = HolderIndex(session, runtimeMap);
        if (_containerItems.TryGetValue(runtimeMap, out var cached)) return cached;
        var index = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var holder in holders.Values.Where(holder => holder.Kind == SessionHolderKind.Container))
            foreach (var item in holder.Items) index.TryAdd(item.Entity, holder.Entity);
        return _containerItems[runtimeMap] = index;
    }

    /// <summary>
    /// ARC-WORLD-108: the items an NPC of a map this host covers holds now, listed or worn, in its list's order as the session shows the
    /// map's holders (the AI's inventory, fields 0xED/0xEE), each with its fields (<see cref="ItemFields"/>); a destroyed item and one
    /// without fields (NOT READY: an item without a row before the prototypes load) are left out. Empty for an NPC the session does
    /// not list.
    /// </summary>
    public IReadOnlyList<(string Entity, CombatFields Fields)> NpcItems(GameSessionOwner session, int runtimeMap, string entity)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(entity);
        if (!Held(runtimeMap, out var map) || HolderNow(session, runtimeMap, entity) is not { Kind: SessionHolderKind.Npc } holder)
            return [];
        var items = new List<(string, CombatFields)>();
        foreach (var item in holder.Items)
            if (!session.IsItemDestroyed(item.Entity) && ItemFields(map, item) is { Item: not null } fields) items.Add((item.Entity, fields));
        return items;
    }

    /// <summary>ARC-WORLD-108: the fields of an item an NPC of a map this host covers holds now (<see cref="ItemFields"/>), or null for
    /// an item no NPC of that map holds, a destroyed one, or one without fields.</summary>
    public CombatFields? NpcItemFields(GameSessionOwner session, int runtimeMap, string item)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(item);
        if (!Held(runtimeMap, out var map)) return null;
        var (holders, npcItems) = HolderIndex(session, runtimeMap);
        return npcItems.TryGetValue(item, out var holder) && !session.IsItemDestroyed(item)
            && holders[holder].Items.FirstOrDefault(listed => listed.Entity == item) is { Entity: not null } found
            && ItemFields(map, found) is { Item: not null } fields ? fields : null;
    }

    /// <summary>ARC-AI-1309: the fields of an item lying on a map this host covers (a loose seed item, a placed one, a junk pile's: <see cref="ItemFields"/>), or null for a map the host does not cover or an item
    /// without fields. The item search reads its item flags (NO_NPC_PICKUP, NO_DISPLAY) and its worth.</summary>
    public CombatFields? GroundItemFields(int runtimeMap, SessionInventoryItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return Held(runtimeMap, out var map) && ItemSource(map, item, out var fields) ? fields : null;
    }

    /// <summary>ARC-AI-1486: the junk piles of the map's data that still stand on a map this host covers, with the cell of each and the target the session names it by (<see cref="AreaContainerLoot.MapJunkPile"/>),
    /// in the order of the map's seed; only the piles whose cell <paramref name="near"/> admits are read.</summary>
    public IReadOnlyList<(string Entity, CellCoord Cell, SessionObjectTarget Target)> MapJunkPiles(GameSessionOwner session, int runtimeMap, Func<CellCoord, bool> near)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(near);
        if (!Held(runtimeMap, out var map)) return [];
        var piles = new List<(string, CellCoord, SessionObjectTarget)>();
        foreach (var holder in map.Seed.Holders)
        {
            if (holder.Kind != SessionHolderKind.Container || !map.TryGetRow(holder.Entity, out var row) || row is not { WorldX: { } x, WorldY: { } y } ||
                x is < int.MinValue or > int.MaxValue || y is < int.MinValue or > int.MaxValue || !near(new((int)x, (int)y))) continue;
            if (AreaContainerLoot.MapJunkPile(session, map, holder.Entity) is { } found) piles.Add((holder.Entity, found.Cell, found.Target));
        }
        return piles;
    }

    /// <summary>ARC-AI-1486: the named container as a standing junk pile of the map's data on a map this host covers, with the items its seed lists in it (the barter's added items are not a seed's), or null.</summary>
    public (Arcanum.Simulation.Movement.CellCoord Cell, IReadOnlyList<string> SeedItems)? MapJunkPileNamed(GameSessionOwner session, int runtimeMap, string container)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(container);
        if (!Held(runtimeMap, out var map) || map.Seed.Holders.FirstOrDefault(holder => holder.Entity == container && holder.Kind == SessionHolderKind.Container) is not { } found) return null;
        return AreaContainerLoot.MapJunkPile(session, map, container) is { } pile ? (pile.Cell, found.Items) : null;
    }

    /// <summary>ARC-AI-1486: the standing junk pile of the map's data on a map this host covers whose seed lists <paramref name="item"/> in it (the session's current list tells whether the item is still there), or null.</summary>
    public (string Entity, CellCoord Cell, SessionObjectTarget Target)? MapJunkPileHolding(GameSessionOwner session, int runtimeMap, string item)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(item);
        if (!Held(runtimeMap, out var map)) return null;
        foreach (var holder in map.Seed.Holders)
        {
            if (holder.Kind != SessionHolderKind.Container || !holder.Items.Contains(item, StringComparer.Ordinal) || AreaContainerLoot.MapJunkPile(session, map, holder.Entity) is not { } found) continue;
            return session.QueryHolderItems(holder.Entity)?.Any(listed => listed.Entity == item) == true ? (holder.Entity, found.Cell, found.Target) : null;
        }
        return null;
    }

    /// <summary>ARC-WORLD-108: the NPC of a map this host covers that holds the item now (0x4612A0 for an NPC's item), or null.</summary>
    public string? NpcHolder(GameSessionOwner session, int runtimeMap, string item)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(item);
        return _resolver.Holds(runtimeMap) && HolderIndex(session, runtimeMap).NpcItems.TryGetValue(item, out var holder) && !session.IsItemDestroyed(item)
            ? holder : null;
    }

    /// <summary>ARC-WORLD-036: an NPC's stored fields on a map this host covers (a follower's loaded sheet), or null. ARC-MAGIC-1475: the stored values as its row has
    /// them, without what a spell wrote (<see cref="Fields(string)"/> lays that over); its callers read no stat or resistance.</summary>
    public CombatFields? Fields(int runtimeMap, string entity) =>
        Held(runtimeMap, out var map) && map.TryGetRow(entity, out var row) ? CombatFieldReader.Read(row).Fields : null;

    /// <summary>ARC-UI-042: the body armour an NPC wears on a map this host covers: since ARC-WORLD-106 the session's (<see cref="Worn"/>,
    /// the armour slot 1006) by its object row, or null (none, or a made armour without a row: <see cref="WornArmorEntity"/> names it). A hit on
    /// the NPC sounds as a hit on it (audio study SN23).</summary>
    public AreaObjectRecord? WornArmor(GameSessionOwner session, int runtimeMap, string entity)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!Held(runtimeMap, out var map) || WornArmorEntity(session, runtimeMap, entity) is not { } armor) return null;
        if (map.TryGetRow(armor, out var row)) return row;
        return _resolver.Maps.Select(other => other.TryGetRow(armor, out var found) ? found : null).FirstOrDefault(found => found is not null);
    }

    /// <summary>ARC-DEV-315: the entity of the body armour (slot 1006) an NPC wears on a map this host covers, whether it has an object row or is an item
    /// the session made (no row: the reader takes its prototype, <see cref="AreaMadeItems"/>); null when none is worn, the map is not covered or the
    /// worn set does not read (<see cref="Worn"/>).</summary>
    public string? WornArmorEntity(GameSessionOwner session, int runtimeMap, string entity)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!Held(runtimeMap, out _) || Worn(session, runtimeMap, entity) is not { } worn) return null;
        var armor = worn.FirstOrDefault(item => item.Slot == Arcanum.Simulation.Equipment.EquipmentSlot.Armor);
        return armor.Entity;
    }

    /// <summary>ARC-DEV-076 (MIG3): <see cref="WornArmor(GameSessionOwner, int, string)"/> by identity: the body armour the NPC wears now,
    /// whichever map it stands on.</summary>
    public AreaObjectRecord? WornArmor(GameSessionOwner session, string entity)
    {
        ArgumentNullException.ThrowIfNull(session);
        return Record(entity ?? throw new ArgumentNullException(nameof(entity))) is { } found ? WornArmor(session, found.HomeMap, entity) : null;
    }

    /// <summary>ARC-DEV-315: <see cref="WornArmorEntity(GameSessionOwner, int, string)"/> by identity: the body armour the NPC wears now, whichever map it
    /// stands on.</summary>
    public string? WornArmorEntity(GameSessionOwner session, string entity)
    {
        ArgumentNullException.ThrowIfNull(session);
        return Record(entity ?? throw new ArgumentNullException(nameof(entity))) is { } found ? WornArmorEntity(session, found.HomeMap, entity) : null;
    }

    /// <summary>
    /// ARC-COMBAT-008: the items in the NPC's wear slots with their durability values, for the attack's wear: <see cref="Worn"/>, each
    /// through <see cref="SessionWearItem.FromCombatFields"/>. Null when the map is not covered, the session does not list the NPC, a worn
    /// item does not read or two share a slot (the attack then wears none of the NPC's items).
    /// </summary>
    public IReadOnlyDictionary<Arcanum.Simulation.Equipment.EquipmentSlot, SessionWearItem>? WornItems(GameSessionOwner session, int runtimeMap, string entity) =>
        Worn(session, runtimeMap, entity)?.ToDictionary(item => item.Slot, item => item.Wear);

    /// <summary>
    /// ARC-WORLD-106: the items the NPC wears now, in slot order: the items of its list as the session shows it (a regeneration's
    /// best-items record over its map data's inventory locations, ARC-WORLD-103; the items given to or made for it; never the taken, dropped
    /// or destroyed ones) whose location is a wear slot (1000..1008) and that are not broken (the original takes an item off at its first
    /// break; for an NPC that is the host's, so a broken item is no longer worn). An item's fields are <see cref="ItemFields"/>; one
    /// without any (an item without a row before the prototypes load: NOT READY) is skipped. Null when the map is not covered, the
    /// session does not list the NPC, a worn item's fields give no durability values, or two items share a slot. Kept per session
    /// revision.
    /// </summary>
    public IReadOnlyList<AreaNpcWornItem>? Worn(GameSessionOwner session, int runtimeMap, string entity)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (_wornStamp is not { } stamp || !stamp.Session.TryGetTarget(out var stamped) || !ReferenceEquals(stamped, session) || stamp.Revision != session.Version.Revision)
        {
            _wornNow.Clear();
            _wornStamp = (new(session), session.Version.Revision);
        }
        if (_wornNow.TryGetValue((runtimeMap, entity), out var known)) return known;
        if (!Held(runtimeMap, out var map) || HolderNow(session, runtimeMap, entity) is not { } holder) return null;
        var worn = new SortedDictionary<Arcanum.Simulation.Equipment.EquipmentSlot, AreaNpcWornItem>();
        var complete = true;
        IReadOnlyList<AreaNpcWornItem>? Keep(IReadOnlyList<AreaNpcWornItem>? found)
        {
            if (complete) _wornNow[(runtimeMap, entity)] = found;
            return found;
        }
        foreach (var item in holder.Items)
        {
            var slot = (Arcanum.Simulation.Equipment.EquipmentSlot)item.Facts.InventoryLocation;
            if (!Enum.IsDefined(slot) || session.IsItemDestroyed(item.Entity)) continue;
            if (!ItemSource(map, item, out var fields)) { complete = false; continue; }
            if (fields?.Item is null || SessionWearItem.FromCombatFields(item.Entity, fields) is not { } wear) return Keep(null);
            if (session.QueryItemCondition(item.Entity, wear.Baseline) is not { Broken: false }) continue;
            if (!worn.TryAdd(slot, new(slot, item.Entity, fields, wear))) return Keep(null);
        }
        return Keep(Array.AsReadOnly(worn.Values.ToArray()));
    }

    /// <summary>ARC-SCRIPT-3528: whether the NPC <paramref name="entity"/> holds an item on the wear location <paramref name="slot"/> whose combat fields have no source yet, which <see cref="Worn(GameSessionOwner, int, string)"/>
    /// leaves out; false for an NPC the covered maps do not list.</summary>
    public bool HoldsUnreadWornItem(GameSessionOwner session, string entity, Arcanum.Simulation.Equipment.EquipmentSlot slot)
    {
        ArgumentNullException.ThrowIfNull(session);
        return Record(entity) is { } found && Held(found.HomeMap, out var map) && HolderNow(session, found.HomeMap, entity) is { } holder
            && holder.Items.Any(item => item.Facts.InventoryLocation == (int)slot && !session.IsItemDestroyed(item.Entity) && !ItemSource(map, item, out _));
    }

    /// <summary>
    /// ARC-WORLD-109: the fields of <paramref name="item"/> when the NPC <paramref name="holder"/> holds it now (its list as the session
    /// shows it, as <see cref="Worn"/> reads it; never a destroyed item), else null; null too for an item without fields.
    /// </summary>
    public CombatFields? HeldItemFields(GameSessionOwner session, int runtimeMap, string holder, string item)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!Held(runtimeMap, out var map) || HolderNow(session, runtimeMap, holder) is not { } inventory
            || inventory.Kind != SessionHolderKind.Npc || session.IsItemDestroyed(item)) return null;
        return inventory.Items.FirstOrDefault(held => held.Entity == item) is { } found && ItemSource(map, found, out var fields) ? fields : null;
    }

    /// <summary>
    /// ARC-WORLD-106: an item's combat fields: its object row's on the map, else on another covered map (a taken item the hero gave
    /// away), else in an extra window of a main-map number the resolver keeps (ARC-SCRIPT-4151: a companion's item of another window), else (an item the session made, an item a regeneration created, a hero kit item given away) its prototype's stored fields
    /// from <c>prototypes</c> (the item's kind names the prototype), as the regeneration's wielder reads such an item; null without any.
    /// </summary>
    public CombatFields? ItemFields(AreaInventoryMap map, SessionInventoryItem item)
    {
        ArgumentNullException.ThrowIfNull(map);
        return ItemSource(map, item, out var fields) ? fields : null;
    }

    // Whether the item has a source of fields (a row, which may not read, or a loaded prototype) and its fields.
    private bool ItemSource(AreaInventoryMap map, SessionInventoryItem item, out CombatFields? fields)
    {
        if (RowFields(map, item.Entity, out fields)) return true;
        foreach (var other in _resolver.Maps)
            if (!ReferenceEquals(other, map) && RowFields(other, item.Entity, out fields)) return true;
        // ARC-SCRIPT-4151: an item of a companion followed into another window of the main map is listed by that window's rows, which the resolver keeps beside its maps.
        if (_resolver.Window(item.Entity) is { } window && !ReferenceEquals(window, map) && RowFields(window, item.Entity, out fields)) return true;
        fields = _prototypes?.Invoke(item.Facts.Kind.Prototype);
        return fields is not null;
    }

    /// <summary>ARC-DEV-1762 (smoke only): lends the item the given combat fields in place of its object row's (a null <paramref name="fields"/> gives the row's own back), so a smoke can make a seed
    /// item of a real NPC another kind of weapon (the throwing dagger) without any item the session added. Every cache of worn sets and builds is dropped.</summary>
    public void LendItemFieldsForSmoke(string entity, CombatFields? fields)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (fields is null) _rowFields.Remove(entity); else _rowFields[entity] = (null, fields);
        _wornNow.Clear(); _wornStamp = null; _wornBuilds.Clear(); _builds.Clear();
    }

    private bool RowFields(AreaInventoryMap map, string entity, out CombatFields? fields)
    {
        fields = null;
        if (!map.TryGetRow(entity, out var row)) return false;
        if (!_rowFields.TryGetValue(entity, out var read) || (read.Row is { } from && !ReferenceEquals(from, row))) _rowFields[entity] = read = (row, CombatFieldReader.Read(row).Fields);
        fields = read.Fields;
        return true;
    }

    /// <summary>ARC-COMBAT-025: the stored material, resistances and invulnerable flag of an item the hero holds, from its stored fields (a starting-kit or a made item's are its prototype's, a taken item's its row's),
    /// for damage that reaches the item the hero wears (<see cref="SessionObjectFacts.ItemFacts"/>); null for an item the hero does not hold, one whose fields do not read or that is no item.</summary>
    public SessionObjectBaseline? HeroItemFacts(GameSessionOwner session, string entity)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(entity);
        var fields = session.QueryHeroKit().FirstOrDefault(item => item.Entity == entity) is { Entity: not null } kit ? _prototypes?.Invoke(kit.Kind.Prototype) : _inventory.AcquiredItemFields(session, entity);
        return fields is null ? null : SessionObjectFacts.ItemFacts(fields);
    }

    /// <summary>The hero's worn items by slot with the values of each, whether it started with the item, took it or was given a made one (<see cref="AreaInventoryHost.HeldItemWear"/>); null when one of them does not read.</summary>
    public IReadOnlyDictionary<Arcanum.Simulation.Equipment.EquipmentSlot, SessionWearItem>? HeroWornNow(GameSessionOwner session, IReadOnlyList<SessionWearItem?>? kit)
    {
        ArgumentNullException.ThrowIfNull(session);
        var worn = new Dictionary<Arcanum.Simulation.Equipment.EquipmentSlot, SessionWearItem>();
        foreach (var item in session.QueryEquipment().Worn)
        {
            if (_inventory.HeldItemWear(session, item.Entity, kit) is not { } wear) return null;
            worn[item.Slot] = wear;
        }
        return worn;
    }

    /// <summary>
    /// ARC-DEV-072 (MIG1, TM3, FM3): an object's base record by identity alone: its row in the map whose stored objects hold it, wherever
    /// it stands now. It is found among the maps this host holds; otherwise the session names the home map of a travelling NPC
    /// (<see cref="EntityHomes"/>) and the resolver reads that map on demand, so a companion of a map this run never loaded resolves
    /// too. Null for an entity no reachable map lists, or whose home map cannot be read or passes the resolver's limits.
    /// </summary>
    public ResolvedRecord? Record(string entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (_resolver.Resolve(entity).Record is { } held) return held;
        if (_session?.Invoke() is not { } session || EntityHomes.RecordedHomeOf(session, entity) is not { } home) return null;
        return _resolver.Resolve(entity, home).Record;
    }

    /// <summary>ARC-WORLD-036: the map whose stored objects hold the NPC (its home map, wherever it stands now), or null when
    /// no reachable map does. Since ARC-DEV-072 it is the resolver's (<see cref="Record"/>): a home map this run never loaded counts.</summary>
    public int? HomeMap(string entity) =>
        Record(entity)?.HomeMap;

    /// <summary>ARC-DEV-072: the NPC's stored fields by identity (<see cref="Record"/>), wherever it stands; null without a record. ARC-MAGIC-1475: with the base stats
    /// and resistances a spell wrote into the NPC laid over them (<see cref="SessionCritterIndexedWrites.Apply"/>, when the host has a session).</summary>
    public CombatFields? Fields(string entity) =>
        Record(entity) is { } found && RowFields(found.Map, entity, out var fields) && fields is not null ? Written(null, entity).Apply(fields) : null;

    /// <summary>ARC-AI-5567: the NPC's side of its reaction by identity (<see cref="AreaReactionFacts"/>).</summary>
    public Arcanum.Simulation.Reaction.ReactionNpcFacts? ReactionFacts(string entity) =>
        _session?.Invoke() is { } session ? AreaReactionFacts.Npc(session, entity, Fields(entity)) : null;

    /// <summary>ARC-MAGIC-1568: the NPC's stored base stats, the entries a spell wrote laid over them (<see cref="Fields(string)"/>).</summary>
    public IReadOnlyList<int>? StoredStats(string entity) => Fields(entity ?? throw new ArgumentNullException(nameof(entity)))?.Critter?.BaseStats;

    // ARC-MAGIC-1475: the entries a spell wrote into the NPC, from the given session or else the host's (none without one).
    private SessionCritterIndexedWrites Written(GameSessionOwner? session, string entity) =>
        (session ?? _session?.Invoke())?.QueryCritterIndexedWrites(entity) ?? SessionCritterIndexedWrites.None;

    /// <summary>ARC-DEV-072: <see cref="Build(int, string)"/> by identity: the NPC's combat values with its home map's worn items.</summary>
    public SessionCritterCombatBuild Build(string entity) =>
        Record(entity) is { } found ? Build(found.Map, entity) : new(SessionCritterCombatFailure.NotAnNpc, null);

    /// <summary>ARC-DEV-072: <see cref="Build(GameSessionOwner, int, string)"/> by identity: the NPC's combat values with the items the
    /// session's NPC wears now, whichever map it stands on.</summary>
    public SessionCritterCombatBuild Build(GameSessionOwner session, string entity)
    {
        ArgumentNullException.ThrowIfNull(session);
        return Record(entity) is { } found ? Build(session, found.Map, entity) : new(SessionCritterCombatFailure.NotAnNpc, null);
    }

    /// <summary>ARC-DEV-072: the session's holder entry of an NPC or container by identity (its seed is the home map's), or null.</summary>
    public SessionHolderInventory? Holder(GameSessionOwner session, string entity)
    {
        ArgumentNullException.ThrowIfNull(session);
        return Record(entity) is { } found ? HolderNow(session, found.HomeMap, entity) : null;
    }

    /// <summary>ARC-DEV-072: <see cref="Worn(GameSessionOwner, int, string)"/> by identity: the items the NPC wears now, whichever map it
    /// stands on.</summary>
    public IReadOnlyList<AreaNpcWornItem>? Worn(GameSessionOwner session, string entity)
    {
        ArgumentNullException.ThrowIfNull(session);
        return Record(entity) is { } found ? Worn(session, found.HomeMap, entity) : null;
    }

    /// <summary>ARC-DEV-075 (MIG2): <see cref="WornItems(GameSessionOwner, int, string)"/> by identity: the durability values of the items the
    /// NPC wears now, whichever map it stands on.</summary>
    public IReadOnlyDictionary<Arcanum.Simulation.Equipment.EquipmentSlot, SessionWearItem>? WornItems(GameSessionOwner session, string entity) =>
        Worn(session, entity)?.ToDictionary(item => item.Slot, item => item.Wear);

    /// <summary>
    /// ARC-UI-1121 (B30, ledger IW25, IW29, IW41–IW43): the numbers and the overlay the loot window's doll view shows for the NPC <paramref name="entity"/>
    /// (<see cref="SessionCritterCombat.DollValues"/> with its life state and effects now, a levelled follower's under its saved sheet (ARC-COMBAT-5591, <see cref="GameSessionOwner.Levelled"/>), the items it wears now, the stored magic resistance of its fields and the
    /// identification of each worn item: the item's own flag, or the session's mark); null when the NPC is no NPC of the covered maps or the session has no life
    /// record for it.
    /// </summary>
    public SessionDollRatings? DollRatings(GameSessionOwner session, string entity)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (Build(session, entity).Combat is not { } built || Fields(entity) is not { } fields || Worn(session, entity) is not { } worn) return null;
        if (session.QueryLife(built.Target).View is not { } life) return null;
        var identified = AreaWornIdentity.Of(session, worn);
        var resistances = fields.Object.Resistances;
        try
        {
            return session.Levelled(built).DollValues(life.Status, life.Record.State, session.Rules.Combat, resistances.Count > 4 ? resistances[4] : 0,
                identified, worn.Select(item => item.Slot).ToArray());
        }
        catch (ArgumentException) { return null; }
    }

    /// <summary>
    /// ARC-UI-1267 (B30, ledger IW25, IW41, IW43): the numbers and the overlay the hero's own window prints under its doll (<see cref="GameSessionOwner.QueryHeroDollRatings"/>, from
    /// the hero's session values). A worn item counts as identified when the session marks it, or its stored item flags (its object row, else its prototype by the kind the
    /// session holds it as: a starting kit, taken or made item) carry the identified flag; null without a hero.
    /// </summary>
    public SessionDollRatings? HeroDollRatings(GameSessionOwner session)
    {
        ArgumentNullException.ThrowIfNull(session);
        try { return session.QueryHeroDollRatings(HeroIdentified(session)); }
        catch (ArgumentException) { return null; }
    }

    /// <summary>Whether the item the hero wears in a slot counts as identified (0x464370), for its doll and its character sheet: the session's mark, or the flag of its stored fields (<see cref="HeroDollRatings"/>).</summary>
    public Func<Arcanum.Simulation.Equipment.EquipmentSlot, bool> HeroIdentified(GameSessionOwner session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var kinds = session.QueryHeroKit().Select(item => (item.Entity, item.Kind)).Concat(session.QueryPcInventory().Select(item => (item.Entity, item.Kind)))
            .Concat(session.QueryMadeItems().Select(item => (item.Entity, item.Kind))).GroupBy(pair => pair.Entity, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First().Kind, StringComparer.Ordinal);
        var identified = new Dictionary<Arcanum.Simulation.Equipment.EquipmentSlot, bool>();
        foreach (var worn in session.QueryEquipment().Worn)
        {
            var fields = Fields(worn.Entity) ?? (kinds.TryGetValue(worn.Entity, out var kind) ? _prototypes?.Invoke(kind.Prototype) : null);
            identified[worn.Slot] = AreaWornIdentity.Of(session, worn.Entity, fields);
        }
        return slot => identified.GetValueOrDefault(slot);
    }

    /// <summary>ARC-DEV-075 (MIG2): <see cref="NpcItems(GameSessionOwner, int, string)"/> by identity: the items the NPC holds now, listed or
    /// worn, whichever map it stands on (its holder entry is the home map's).</summary>
    public IReadOnlyList<(string Entity, CombatFields Fields)> NpcItems(GameSessionOwner session, string entity)
    {
        ArgumentNullException.ThrowIfNull(session);
        return Record(entity) is { } found ? NpcItems(session, found.HomeMap, entity) : [];
    }

    /// <summary>ARC-DEV-075 (MIG2): <see cref="HeldItemFields(GameSessionOwner, int, string, string)"/> by identity of the holder.</summary>
    public CombatFields? HeldItemFields(GameSessionOwner session, string holder, string item)
    {
        ArgumentNullException.ThrowIfNull(session);
        return Record(holder) is { } found ? HeldItemFields(session, found.HomeMap, holder, item) : null;
    }

    /// <summary>ARC-DEV-075 (MIG2): the NPC that holds the item now (0x4612A0 for an NPC's item), found among every map this host holds
    /// (a visiting companion's holder entry lies on its home map), or null.</summary>
    public string? NpcHolder(GameSessionOwner session, string item)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(item);
        if (session.IsItemDestroyed(item)) return null;
        foreach (var map in _resolver.Maps)
            if (HolderIndex(session, map.RuntimeMap).NpcItems.TryGetValue(item, out var holder)) return holder;
        return null;
    }

    /// <summary>ARC-DEV-075 (MIG2): <see cref="NpcItemFields(GameSessionOwner, int, string)"/> by identity of the item: the fields of an item an
    /// NPC of any map this host holds has now, or null.</summary>
    public CombatFields? NpcItemFields(GameSessionOwner session, string item)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(item);
        if (session.IsItemDestroyed(item)) return null;
        foreach (var map in _resolver.Maps)
            if (HolderIndex(session, map.RuntimeMap).NpcItems.ContainsKey(item)) return NpcItemFields(session, map.RuntimeMap, item);
        return null;
    }

    /// <summary>The NPC's combat values with its map data's worn items (the items its seed lists in a wear slot by their stored
    /// location), read once per entity and map: for the values that do not depend on what it wears (<see cref="Critter(int, string)"/>).</summary>
    public SessionCritterCombatBuild Build(int runtimeMap, string entity) => RowsOf(runtimeMap, entity) is { } map
        ? Build(map, entity) : new(SessionCritterCombatFailure.NotAnNpc, null);

    /// <summary>The rows that list <paramref name="entity"/> on <paramref name="runtimeMap"/>: the held map's own, or the one-row map of a critter the session created there; null for an entity of neither.</summary>
    private AreaInventoryMap? RowsOf(int runtimeMap, string entity) =>
        Held(runtimeMap, out var map) && map.TryGetRow(entity, out _) ? map
        : _resolver.CreatedMap(entity) is { } made && made.RuntimeMap == runtimeMap ? made : null;

    /// <summary>
    /// ARC-WORLD-106: the NPC's combat values with the items the session's NPC wears now (<see cref="Worn"/>, each in the slot the session
    /// names: <see cref="SessionCritterCombat.FromWorn"/>), rebuilt when that set changes: what it attacks with, defends with (armour class,
    /// resistances, light) and its life facts. An NPC the session does not list (no inventory for its map yet) keeps its map data's worn
    /// items; a worn item without durability values or two in one slot is <see cref="SessionCritterCombatFailure.InvalidWornItem"/>.
    /// A critter the session created on the map is an NPC of it as its placed ones are.
    /// </summary>
    public SessionCritterCombatBuild Build(GameSessionOwner session, int runtimeMap, string entity)
    {
        ArgumentNullException.ThrowIfNull(session);
        return RowsOf(runtimeMap, entity) is { } map ? Build(session, map, entity) : new(SessionCritterCombatFailure.NotAnNpc, null);
    }

    private SessionCritterCombatBuild Build(GameSessionOwner session, AreaInventoryMap map, string entity)
    {
        if (!map.TryGetRow(entity, out var row) || HolderNow(session, map.RuntimeMap, entity) is null) return Build(map, entity, session);
        if (!RowFields(map, entity, out var fields) || fields is null) return new(SessionCritterCombatFailure.NotAnNpc, null);
        if (Worn(session, map.RuntimeMap, entity) is not { } worn) return new(SessionCritterCombatFailure.InvalidWornItem, null);
        if (_buildSession is null || !_buildSession.TryGetTarget(out var built) || !ReferenceEquals(built, session)) { _wornBuilds.Clear(); _buildSession = new(session); }
        // ARC-MAGIC-1295: the base stats and resistances a spell wrote into the NPC lie over its stored fields (and name the cached build).
        var written = session.QueryCritterIndexedWrites(entity);
        fields = written.Apply(fields);
        // ARC-SCRIPT-4151: the fields' identity names the source an item's fields came from (its row, a window's row or its prototype), so a build made from one source is not served for another.
        var key = string.Join('|', worn.Select(item => $"{(int)item.Slot}:{item.Entity}:{item.Fields.Object.Prototype}:{System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(item.Fields)}")) + (written.IsEmpty ? "" : "#" + written.Signature);
        if (_wornBuilds.TryGetValue((map.RuntimeMap, entity), out var cached) && ReferenceEquals(cached.Row, row) && cached.Worn == key) return cached.Build;
        var build = SessionCritterCombat.FromWorn(entity, fields, worn.Select(item => KeyValuePair.Create(item.Slot, item.Fields)));
        _wornBuilds[(map.RuntimeMap, entity)] = (row, key, build);
        return build;
    }

    private SessionCritterCombatBuild Build(AreaInventoryMap map, string entity, GameSessionOwner? session = null)
    {
        // ARC-SCRIPT-4145: a miss of a map that does not list the entity is not kept: the builds are keyed by the map's number, which another window of the same map shares.
        if (!map.TryGetRow(entity, out var row)) return new(SessionCritterCombatFailure.NotAnNpc, null);
        // ARC-MAGIC-1475: the base stats and resistances a spell wrote into the NPC lie over its stored fields here too (and name the cached build).
        var written = Written(session, entity);
        if (_builds.TryGetValue((map.RuntimeMap, entity), out var cached) && ReferenceEquals(cached.Row, row) && cached.Written == written.Signature) return cached.Build;
        SessionCritterCombatBuild build;
        // ARC-DEV-076 (MIG3): an entity that is no holder of the map's seed (an item's row) is no NPC: the identity questions reach any entity.
        if (!RowFields(map, entity, out var fields) || fields is null || map.Seed.Holders.FirstOrDefault(h => h.Entity == entity) is not { } holder)
            build = new(SessionCritterCombatFailure.NotAnNpc, null);
        else
        {
            var carried = new List<CombatFields>();
            foreach (var item in holder.Items)
                if (RowFields(map, item, out var itemFields) && itemFields is not null) carried.Add(itemFields);
            build = SessionCritterCombat.From(entity, written.Apply(fields), carried);
        }
        _builds[(map.RuntimeMap, entity)] = (row, written.Signature, build);
        return build;
    }

    /// <summary>The direction a critter on <paramref name="from"/> turns to toward <paramref name="to"/>, near or far (<see cref="LineOfFireRules.Rotation"/>: diagonal only when twice the minor
    /// distance reaches the major one), or null on the same cell.</summary>
    public static NeighborDirection? Facing(CellCoord from, CellCoord to) => from == to ? null : (NeighborDirection)LineOfFireRules.Rotation(from, to);

    /// <summary>One log fragment for the critical effects of an attack (ARC-COMBAT-009): the table's effects and each item step.</summary>
    public static string Criticals(AttackResolution? resolution, IReadOnlyList<SessionCriticalStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        var effects = resolution?.Damage is { } damage ? $"{damage.HitEffects}|{damage.MissEffects}" : "-";
        return effects + string.Concat(steps.Select(step => $",{step.Kind}:{step.Entity}:{step.Outcome}"));
    }

    /// <summary>One line for the status bar about an attack's result (no original text): the outcome, the damage and the
    /// target's hit points after it, a knockout or death, injuries and drops (ARC-COMBAT-009), and the experience it paid.</summary>
    public static string Describe(SessionAttackResult result, int? hitPoints, int? maxHitPoints)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Disposition == GameSessionDisposition.Rejected) return $"attack refused: {result.Failure}";
        if (result.Resolution is not { } resolution) return "attack: nothing happened";
        if (resolution.Refusal != AttackRefusal.None) return $"attack: {resolution.Refusal}";
        var where = resolution.Aimed ? $" (aimed at the {resolution.HitLocation.ToString().ToLowerInvariant()})" : string.Empty;
        var text = resolution.Outcome switch
        {
            AttackOutcome.Hit => "hit",
            AttackOutcome.CriticalHit => "critical hit",
            AttackOutcome.Miss => resolution.MissCause == AttackMissCause.Dodged ? "dodged" : "miss",
            AttackOutcome.CriticalMiss => "critical miss",
            _ => resolution.Outcome.ToString(),
        } + where;
        // ARC-DEV-261 (GT199): the victim's taking-damage script cancelled the damage step.
        if (result.Vetoed) return text + ": the target's script cancelled the damage";
        if (result.Life is { } life)
        {
            var self = result.Recipient == DamageRecipient.Attacker;
            text += self ? $": the hero takes {life.HitPointDamage} damage" : $": {life.HitPointDamage} damage";
            var fatigue = life.After.FatigueDamage - life.Before.FatigueDamage;
            if (fatigue > 0) text += $", {fatigue} fatigue";
            if (!self && hitPoints is { } hp && maxHitPoints is { } max) text += $", HP {Math.Max(hp, 0)}/{max}";
            if (life.Events.HasFlag(LifeEvents.Died)) text += self ? ", the hero dies" : ", killed";
            else if (life.Events.HasFlag(LifeEvents.LostConsciousness) || life.Events.HasFlag(LifeEvents.KnockedOut)) text += ", knocked out";
            else if (life.Events.HasFlag(LifeEvents.KnockedDown)) text += ", knocked down";
            if (life.Events.HasFlag(LifeEvents.Stunned)) text += ", stunned";
            if (life.Events.HasFlag(LifeEvents.Blinded)) text += ", blinded";
            if ((life.Events & (LifeEvents.CrippledArm | LifeEvents.CrippledBothArms | LifeEvents.CrippledLegs)) != 0) text += ", crippled";
            if (life.Events.HasFlag(LifeEvents.Scarred)) text += ", scarred";
        }
        else if (resolution.Damage is { Prevented: not DamagePrevention.None } prevented) text += $": no damage ({prevented.Prevented})";
        foreach (var step in result.Criticals)
            text += step.Outcome switch
            {
                SessionCriticalStepOutcome.Dropped => $", drops its {step.Slot?.ToString().ToLowerInvariant()}",
                SessionCriticalStepOutcome.HeroCellUnfit => $", would drop the {step.Slot?.ToString().ToLowerInvariant()} (no cell for it)",
                _ => string.Empty,
            };
        var experience = (result.HitAward?.Award ?? 0) + (result.KillAward?.Award ?? 0);
        if (experience != 0) text += $", +{experience} XP";
        if (result.StepFailure != GameSessionFailure.None) text += $" (step refused: {result.StepFailure})";
        return text;
    }
}

/// <summary>
/// ARC-COMBAT-005: one attack animation of the hero in real time (<see cref="RealTimeCombatRules"/> playback on the viewer's
/// clock): it starts on frame 0 and every due update is returned in order; the host runs the hit when an update is
/// <see cref="AttackUpdateKind.Hit"/> and stops on <see cref="AttackUpdateKind.Ended"/>.
/// </summary>
public sealed class AreaAttackPlayer
{
    public AreaAttackPlayer(AttackClip clip, long startMs)
    {
        ArgumentNullException.ThrowIfNull(clip);
        Clip = clip; Playback = RealTimeCombatRules.Begin(clip); NextUpdateMs = startMs + RealTimeCombatRules.FirstUpdateDelayMs;
    }

    public AttackClip Clip { get; }
    public AttackPlayback Playback { get; private set; }
    public long NextUpdateMs { get; private set; }
    public bool Playing => Playback.Playing;

    /// <summary>Every update due by <paramref name="nowMs"/>, at most <paramref name="limit"/> (a long stall plays at most that
    /// many frames at once), each with the time it was due. <paramref name="canAct"/> is asked before each.</summary>
    public IReadOnlyList<(long AtMs, AttackUpdate Update)> Advance(long nowMs, Func<bool> canAct, int limit = 64)
    {
        ArgumentNullException.ThrowIfNull(canAct);
        var updates = new List<(long, AttackUpdate)>();
        while (Playback.Playing && NextUpdateMs <= nowMs && updates.Count < limit)
        {
            var at = NextUpdateMs;
            var update = RealTimeCombatRules.Update(Clip, Playback, canAct(), false, false);
            Playback = update.Playback;
            if (update.NextUpdateMs is { } delay) NextUpdateMs = at + delay;
            updates.Add((at, update));
        }
        return updates;
    }

    /// <summary>How the swing fires on after its hit; null when its weapon does not, or the swing was aborted. A swing drawn to its end still answers: after a late frame the picture may be ahead of the goal's own steps.</summary>
    public AttackFireOn? FireOnTiming => _aborted ? null : RealTimeCombatRules.FireOn(Clip);

    /// <summary>The swing goes back at <paramref name="nowMs"/> to fire on: that frame is shown for one pause.</summary>
    public void FireOn(long nowMs)
    {
        if (FireOnTiming is not { } back) return;
        Playback = new(back.Frame, false, false, true);
        NextUpdateMs = nowMs + back.PauseMs;
    }

    /// <summary>The hit found the target gone or out of reach: the animation ends without damage.</summary>
    public void Abort()
    {
        _aborted = true;
        Playback = RealTimeCombatRules.Abort(Playback);
    }

    private bool _aborted;
}
