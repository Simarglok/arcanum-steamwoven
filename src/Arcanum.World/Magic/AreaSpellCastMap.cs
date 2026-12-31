using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Data.Lighting;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Traps;
using Arcanum.Simulation;

namespace Arcanum.World;

/// <summary>
/// ARC-MAGIC-014: the AREA map as a cast reads it (<see cref="ISpellCastMap"/>), for any map the viewer opens. Objects are the map's
/// rows — an object with a session entity (an NPC, a container, an item: the inventory seed) under that id, any other under
/// <c>row:</c> kind and source index — on their world cells (a carried item, object flag 0x1000, on none), the hero (<see cref="SessionSpellCaster.Hero"/>) on its live cell, and (ARC-DEV-259) an item the session lists as lying on the map, from the session's entry for it. An NPC's facts
/// are its combat values (<see cref="AreaCombatHost"/>) and stored fields with its life in the session; the line of fire is the
/// original's (<see cref="LineOfFireRules.ReachTrace"/>, ARC-COMBAT-012) over the map's live <see cref="AreaLineOfFire"/>.
/// Stand-ins, each documented in the contract: the sector kind is one for the whole map, a path exists to every tile the terrain verdict does not block (objects and the walk are not tested; ARC-MAGIC-055), NPCs other than
/// the companions stand on their map cells (a companion where it stands, none while on another map: ARC-MAGIC-021), and an NPC wields no weapon for a spell's context. Damage to objects other than critters reaches doors, windows, containers, scenery and traps (ARC-DEV-255) and items lying on the ground or worn (ARC-COMBAT-025).
/// </summary>
public sealed class AreaSpellCastMap : ISpellCastMap
{
    private const int ObjectFlagsSlot = 18, SpellFlagsSlot = 19, PcType = 15, NpcType = 16;
    private const int ArtSlot = 0, OffsetXSlot = 2, OffsetYSlot = 3, SceneryFlagsSlot = 36, FlatFlag = 0x4, UnderAllFlag = 0x200;
    private const int DestroyedOrOff = 0x3, OffFlag = 0x2, LockLevelSlot = 37, ResistanceSlot = 30, MagicResistanceIndex = 4;

    private readonly GameSessionOwner _session;
    private readonly int _map;
    private readonly AreaStepSnapshot _steps;
    private readonly AreaCombatHost _combat;
    private readonly Func<CellCoord?> _heroCell;
    private readonly Func<AreaLineOfFire?> _lineOfFire;
    private readonly Func<AreaObjectKey, bool> _gone;
    private readonly Func<IReadOnlyDictionary<AreaObjectKey, (long X, long Y)?>> _placed;
    private readonly Func<string, bool> _held;
    private readonly Func<IReadOnlyList<(string Entity, AreaObjectRecord Row)>>? _visitors;
    private readonly Func<AreaObjectRecord, AreaObjectAttackTarget?>? _objects;
    private readonly Func<IReadOnlyList<SessionWearItem?>?>? _heroKit;
    private readonly Func<Arcanum.Simulation.Items.IDropMap?>? _dropMap;
    // ARC-COMBAT-025: the holder of each item a worn-items query listed (the acid's steps ask the item's combat values and damage by its id after it).
    private readonly Dictionary<string, string> _wornHolder = new(StringComparer.Ordinal);
    private readonly Dictionary<string, AreaObjectRecord> _rows = new(StringComparer.Ordinal);
    // The rows by their world cell, and each row's stored fields read once.
    private readonly Dictionary<(long X, long Y), List<string>> _cells = [];
    private readonly Dictionary<string, CombatFields?> _fields = new(StringComparer.Ordinal);
    // The ids of the rows in the cell index, by their key.
    private readonly Dictionary<AreaObjectKey, string> _keys = [];
    // ARC-DEV-076: the visiting companions now listed, by their row's key (they stand only where `placed` says, never on a home-map cell).
    private readonly Dictionary<AreaObjectKey, string> _visitorKeys = [];

    /// <param name="session">The session (life, companions, the hero).</param>
    /// <param name="runtimeMap">The runtime map the rows belong to.</param>
    /// <param name="steps">The map's step evidence (its admitted tiles are the map).</param>
    /// <param name="rows">The map's object rows.</param>
    /// <param name="combat">The NPCs' combat values of the map.</param>
    /// <param name="heroCell">The hero's cell now (null: not on the map).</param>
    /// <param name="lineOfFire">The map's line of fire now (null: none, every line is clear).</param>
    /// <param name="gone">Whether the session destroyed or switched off a row (none when null).</param>
    /// <param name="placed">ARC-MAGIC-021: the rows that stand elsewhere than their map cell now (the companions: their live cell, or
    /// null while on another map), asked at each query (none when null).</param>
    /// <param name="held">ARC-UI-016: whether the hero holds the item a row's id names now (taken from the map, listed or worn); such a
    /// row is no map object, so the cast host's item lookup answers for it as an item in the hero's inventory (none when null).</param>
    /// <param name="objects">ARC-DEV-255: the damage baseline of a row that is a portal, container, scenery or trap, as the object-attack host
    /// names it now (null for any other row, or when it is destroyed or off), so spell, script, burn and trap damage reach doors and containers
    /// through <see cref="GameSessionOwner.DamageObject"/> (none when null: such damage is not ready).</param>
    /// <param name="heroKit">ARC-COMBAT-025: the durability values of the hero's starting kit (<see cref="AreaStartingHero.KitDurability"/>), so the items the hero
    /// wears answer an acid and take its damage (none when null: the items are not reached while it wears one of its kit).</param>
    /// <param name="dropMap">ARC-MAGIC-1232 (DW2): the shown map's drop map now (<see cref="AreaDropMap"/>), where a spell's weapon drop (Disarm) places the item as a critical drop does (none when null or when it answers null: the item lands on its holder's cell).</param>
    /// <param name="visitors">ARC-DEV-076 (MIG3): the NPCs standing on this map whose rows are not among <paramref name="rows"/> (the companions carried
    /// from their home map, or from another window of this map: ARC-MAGIC-4644), each with its entity and its row, asked at each query; one whose entity is a row already is not joined twice. They are targets, casters' party and critters like
    /// the map's own NPCs, found by identity through the combat host's resolver; they stand where <paramref name="placed"/> says (none:
    /// not on the map), never on their home-map cell (none when null).</param>
    public AreaSpellCastMap(GameSessionOwner session, int runtimeMap, AreaStepSnapshot steps, IEnumerable<AreaObjectRecord> rows, AreaCombatHost combat,
        Func<CellCoord?> heroCell, Func<AreaLineOfFire?> lineOfFire, Func<AreaObjectKey, bool>? gone = null,
        Func<IReadOnlyDictionary<AreaObjectKey, (long X, long Y)?>>? placed = null, Func<string, bool>? held = null,
        Func<IReadOnlyList<(string Entity, AreaObjectRecord Row)>>? visitors = null, Func<AreaObjectRecord, AreaObjectAttackTarget?>? objects = null,
        Func<IReadOnlyList<SessionWearItem?>?>? heroKit = null, Func<Arcanum.Simulation.Items.IDropMap?>? dropMap = null)
    {
        _dropMap = dropMap;
        _visitors = visitors;
        _objects = objects;
        _heroKit = heroKit;
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _map = runtimeMap;
        _steps = steps ?? throw new ArgumentNullException(nameof(steps));
        ArgumentNullException.ThrowIfNull(rows);
        _combat = combat ?? throw new ArgumentNullException(nameof(combat));
        _heroCell = heroCell ?? throw new ArgumentNullException(nameof(heroCell));
        _lineOfFire = lineOfFire ?? throw new ArgumentNullException(nameof(lineOfFire));
        _gone = gone ?? (_ => false);
        _placed = placed ?? (() => new Dictionary<AreaObjectKey, (long X, long Y)?>());
        _held = held ?? (_ => false);
        foreach (var row in rows)
        {
            // A carried item (object flag 0x1000) stands in no sector list, whatever location it stores.
            if (row.WorldX is not { } x || row.WorldY is not { } y) continue;
            var id = Id(row);
            _rows[id] = row;
            if ((Flags(row, ObjectFlagsSlot) & SpellTargetObject.Inventory) != 0) continue;
            if (!_cells.TryGetValue((x, y), out var list)) _cells[(x, y)] = list = [];
            list.Add(id);
            _keys[row.Key] = id;
        }
    }

    /// <summary>The cast's id of a map row: its session entity, else <c>row:</c> kind and source index.</summary>
    public string Id(AreaObjectRecord row)
    {
        ArgumentNullException.ThrowIfNull(row);
        // ARC-TECHNOLOGY-5459: a laid trap marker is no row of the map: the cast names it by its session entity.
        if (row.Key.SourceSha256 == Arcanum.Data.Objects.CreatedObjectRows.MarkerSource) return AreaUseScriptHost.EntityId(row);
        // An item of another map that lies here: its place in that map's data may be one of a row of this map.
        if (IsItem(row) && row.Key.RuntimeMap != _map) return AreaUseScriptHost.EntityId(row);
        // ARC-DEV-255: a static row of a sector is told by its sector (the entity a script names it by, AreaUseScriptHost.EntityId): the source
        // index alone repeats from sector to sector, so two statics shared one id and a damage hit the wrong one.
        return _combat.Entity(_map, row.Key) ?? _visitorKeys.GetValueOrDefault(row.Key)
            ?? (row.Key.Kind == AreaSourceKind.Static && row.Key.Sector is not null ? AreaUseScriptHost.EntityId(row) : RowId(row));
    }

    /// <summary>The cast's id of a map row that has neither a session entity nor a sector.</summary>
    internal static string RowId(AreaObjectRecord row) => $"{MapLocalNames.RowPrefix}{row.Key.Kind}:{row.Key.SourceIndex}";

    // ARC-DEV-076 (MIG3), ARC-MAGIC-4644: the companions the rows do not hold join them by their entity (never the cell index: their row's
    // cell is where they were at home; the placed rows say where they stand).
    private void SyncVisitors()
    {
        if (_visitors is null) return;
        var now = _visitors();
        // A companion that is no longer carried here leaves the rows (it would otherwise stand on its home-map cell).
        foreach (var (key, entity) in _visitorKeys.ToArray())
            if (!now.Any(visitor => visitor.Entity == entity))
            {
                _visitorKeys.Remove(key); _rows.Remove(entity); _keys.Remove(key);
            }
        foreach (var (entity, row) in now)
        {
            if (_rows.ContainsKey(entity)) continue;
            _rows[entity] = row;
            _keys[row.Key] = entity;
            _visitorKeys[row.Key] = entity;
        }
    }

    /// <summary>ARC-MAGIC-021: the cast's id of a row by its key, or null (a carried item). ARC-DEV-076 (MIG3): a visiting companion's
    /// row, another map's or another window's, is found too (by its entity). ARC-MAGIC-5837: an item lying on the map's ground is found whatever its row: one whose data puts it in a holder (flag 0x1000), and one drawn
    /// under a key of the view's own (<see cref="DrawnEntityOfKey"/>: a kit or made item, another map's), as is a junk pile the session made.</summary>
    public string? IdOf(AreaObjectKey key)
    {
        SyncVisitors();
        if (_keys.GetValueOrDefault(key) is { } listed) return listed;
        if (_combat.Entity(_map, key) is { } own && Ground(own) is not null) return own;
        return DrawnEntityOfKey?.Invoke(key) is { } drawn && (Ground(drawn) is not null || JunkPile(drawn) is not null || TrapMarker(drawn) is not null) ? drawn : null;
    }

    /// <summary>ARC-TECHNOLOGY-5471 (ledger LT6): the damage target of a created object that still stands, by its session entity: a laid trap marker (<see cref="AreaTraps.LaidTarget"/>) or, since ARC-MAGIC-5489, a scenery (<see cref="AreaCreatedSceneryTargets.Target"/>); null for any other object. Null: no created object takes damage.</summary>
    public Func<string, AreaObjectAttackTarget?>? CreatedTarget { get; set; }

    /// <summary>The module's prototype reader of the moment, which the row of a kit or made item on the ground takes its fields from (the sound of its break, its trap); null: such a row holds its place only.</summary>
    public Func<Func<int, Arcanum.Data.Characters.PrototypeFile>?>? Prototypes { get; set; }

    /// <summary>Whether the use script of an item on the ground with no row on this map is a trap (0x4BBDD0, <see cref="AreaUseScriptHost.IsTrap"/>), so that its break sets it off wherever it was made (ledger OD4); null: none is.</summary>
    public Func<AreaObjectRecord, bool>? Trapped { get; set; }

    /// <summary>The session entity of the object the view draws under a key of its own (it has no row among the map's), so a cast's pixel pick finds it; null for any other key. <see cref="IdOf"/> takes only a laid trap marker
    /// (ARC-TECHNOLOGY-5471), an item on the ground and a junk pile (ARC-MAGIC-5837) from it.</summary>
    public Func<AreaObjectKey, string?>? DrawnEntityOfKey { get; set; }

    /// <summary>The key the view draws an object under that has none of its own among the map's rows, by its session entity: the way back of <see cref="DrawnEntityOfKey"/>. Null: it draws none.</summary>
    public Func<string, AreaObjectKey?>? DrawnKeyOfEntity { get; set; }

    /// <summary>The key the view picks an object of <see cref="ObjectsAt"/> by; null when it draws no such body.</summary>
    public AreaObjectKey? KeyOf(string id) => DrawnKeyOfEntity?.Invoke(id) ?? Row(id)?.Key ?? _combat.RowKey(_map, id);

    // The rows of the created objects a damage reached: the host reads the row of a hit after the break took the object away.
    private readonly Dictionary<string, AreaObjectRecord> _laidRows = new(StringComparer.Ordinal);

    private AreaObjectAttackTarget? Laid(string id)
    {
        if (SessionCreatedObject.KindOf(id) != SessionCreatedKind.Scenery || CreatedTarget?.Invoke(id) is not { } laid) return null;
        _laidRows[id] = laid.Row;
        return laid;
    }

    /// <summary>
    /// ARC-SCRIPT-1576: the cast id of the object a script names by <paramref name="entity"/>. A row with a session entity or a sector static is named alike by the script host and here; a mobile row with no session
    /// entity (scenery, a mobile portal or trap) is <c>oid:</c> and its digest in the script host but <c>row:Mobile:N</c> here, so the row is found by the script host's name. Any other entity passes through.
    /// </summary>
    public string CastIdOfScriptEntity(string entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        SyncVisitors();
        if (_rows.ContainsKey(entity)) return entity;
        foreach (var (id, row) in _rows)
            if (AreaUseScriptHost.EntityId(row) == entity) return id;
        return entity;
    }

    /// <summary>ARC-MAGIC-015: the map row behind a cast's object id, or null (the hero, or no such row).</summary>
    public AreaObjectRecord? Row(string id)
    {
        SyncVisitors();
        return _rows.GetValueOrDefault(id ?? throw new ArgumentNullException(nameof(id))) ?? Laid(id)?.Row ?? _laidRows.GetValueOrDefault(id);
    }

    /// <summary>The map location of a cell.</summary>
    public static SpellLocation Location(CellCoord cell) => new(checked((uint)cell.X), checked((uint)cell.Y));

    // ---- ISpellTargetWorld ----

    public SpellTargetObject? Object(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        if (id == SessionSpellCaster.Hero) return HeroObject();
        // ARC-MAGIC-2556: an item in a junk pile of this map is in the pile's inventory, whatever its ground record says (a hero's drop stays placed, an NPC's critical drop lies): no map object, so the item lookup places it at the pile.
        if (InPile(id)) return null;
        if (LyingItem(id) is { } lying) return lying;
        SyncVisitors();
        // ARC-UI-031: a carried item (object flag 0x1000) is no map object either: the cast host's item lookup places it at its holder.
        return !_held(id) && _rows.TryGetValue(id, out var row) && (Flags(row, ObjectFlagsSlot) & SpellTargetObject.Inventory) == 0
            && Cell(row, _placed()) is { } cell ? RowObject(id, row, cell) : DroppedItem(id) ?? GroundItem(id) ?? JunkPile(id) ?? TrapMarker(id);
    }

    // ARC-TECHNOLOGY-5459: a laid trap marker by its session entity (the trapped object of a firing): a trap object on its cell.
    private SpellTargetObject? TrapMarker(string id) =>
        _session.QueryScriptTrapMarker(new SessionMapId(_map), id) is { } marker
            // Its prototype's flags without don't-draw, which its spotted mark cleared; without a prototype to read it blocks nothing, as every trap object.
            ? new(id, TrapDeviceRules.ObjectTypeTrap, Location(marker.Cell), ObjectFlags: Laid(id) is { } laid ? Flags(laid.Row, ObjectFlagsSlot) & ~SpellTargetObject.DontDraw : SpellTargetObject.NoBlock, HitPoints: 1) : null;

    // ARC-MAGIC-2556: a junk pile the session made is a container object on its cell (JP1: created from prototype 3043 on the tile), no row of the map's data: the cast host's item lookup
    // places an item of its loot window at it (the item is an object in its holder's inventory, at the holder's location).
    private (long Revision, HashSet<string> Items)? _pileItemsAt;

    private bool InPile(string id)
    {
        if (_pileItemsAt is not { } known || known.Revision != _session.Version.Revision)
        {
            var items = _session.QueryJunkPiles().Where(pile => pile.Map.RuntimeMap == _map).SelectMany(pile => pile.Items).Select(item => item.Entity).ToHashSet(StringComparer.Ordinal);
            _pileItemsAt = known = (_session.Version.Revision, items);
        }
        return known.Items.Contains(id);
    }

    private SpellTargetObject? JunkPile(string id)
    {
        if (SessionJunkPile.Number(id) is null) return null;
        foreach (var pile in _session.QueryJunkPiles())
            if (pile.Entity == id)
                return pile.Map.RuntimeMap == _map ? new(id, SpellTargetObject.Container, Location(pile.Cell), ObjectFlags: JunkPileRules.ObjectFlags, HitPoints: 1, ContainerFlags: JunkPileRules.ContainerFlags) : null;
        return null;
    }

    // ARC-DEV-262: an NPC's seed item that lies on this map where it was dropped or thrown (its row still carries the carried flag the NPC's list
    // gave it) is a map object on that cell, like the hero's lying item: a grenade an NPC threw explodes there and destroys itself.
    private SpellTargetObject? DroppedItem(string id)
    {
        if (_session.QueryDroppedItem(id) is not { } dropped || dropped.Map.RuntimeMap != _map) return null;
        return new(id, (int)dropped.Item.Facts.Kind.Type, Location(dropped.Cell), ItemFlags(id), HitPoints: 1, Weight: ItemWeight(id));
    }

    // Any other item on the map's ground, such as one a broken container spilled (its row carries the carried flag, or it has none here; ARC-MAGIC-5837).
    private SpellTargetObject? GroundItem(string id) => Ground(id) is { } lying && !_session.QueryItemInFlight(id)
        ? new(id, (int)lying.Item.Facts.Kind.Type, Location(lying.Cell), ItemFlags(id), HitPoints: 1, Weight: ItemWeight(id)) : null;

    // The fields of an item on the ground, wherever they come from (its row here or on another map, its prototype); null when none are known.
    private CombatFields? GroundFields(string id) => Ground(id) is { } lying ? _combat.GroundItemFields(_map, lying.Item) : null;

    // The row of an item on the ground, on the cell it lies on: its own (here or on another map), else one with its prototype's fields (a kit or made item). Away from its data's cell it stands at the tile's centre, without the data's pixel offset (slots 2 and 3).
    private AreaObjectRecord? LyingRow(string id)
    {
        if (Ground(id) is not { } lying) return null;
        var kind = lying.Item.Facts.Kind;
        if ((_rows.GetValueOrDefault(id) ?? _combat.Known(_session, _map).Item(id)) is not { } row)
            return MadeRow(id, kind, lying.Cell);
        return row.WorldX == lying.Cell.X && row.WorldY == lying.Cell.Y ? row
            : row with { WorldX = lying.Cell.X, WorldY = lying.Cell.Y, EffectiveFields = [.. row.EffectiveFields.Where(field => field.Slot is not (2 or 3))] };
    }

    // The rows of the kit and made items asked for.
    private AreaGroundRows? _groundRows;

    private AreaObjectRecord MadeRow(string id, SessionItemKind kind, CellCoord cell) => (_groundRows ??= new(() => Prototypes?.Invoke())).Item(id, kind, _map, cell);

    /// <summary>The item on the map's ground <paramref name="id"/> names as an attack strikes it (ledger R5766); null for any other object, an item in a junk pile or one whose fields do not read.</summary>
    public AreaObjectAttackTarget? LyingTarget(string id) =>
        !InPile(id) && Ground(id) is not null && ItemTarget(id) is { OnGround: true } item && LyingRow(id) is { } row ? new(id, row, DamageableObjectKind.Item, null, item.Wear, item.Facts, null) : null;

    // The flags an area test reads of an item on the ground: its data's invulnerable flag, and "off" (its data's, or a script's toggle). The facts of an item the session placed do not hold the first, its fields do.
    private int ItemFlags(string id) => Ground(id) is not { } lying ? 0
        : (lying.Item.Facts.Invulnerable || ((GroundFields(id)?.Object.Flags ?? 0) & SpellTargetObject.Invulnerable) != 0 ? SpellTargetObject.Invulnerable : 0) | (_session.QueryItemOff(new SessionMapId(_map), id, lying.Item.Facts.OffInData) ? OffFlag : 0);

    // ARC-DEV-259 (B14): an item of the hero's the session lists as placed on this map, and not in flight, is a map object on its cell: a thrown
    // grenade is its own parent (0x450A50) and source when its shot's end fires the item event (0x4CBDB0), so the cast host must find it. The
    // item's map row may still carry the carried flag (0x1000) the hero's pick-up left, and a kit or made item has no row at all, so the
    // object comes from the session's placed entry (kind and cell), never from the row's flags.
    private SpellTargetObject? LyingItem(string id)
    {
        foreach (var placed in _session.QueryPlacedItems())
        {
            if (placed.Entity != id) continue;
            if (placed.Map.RuntimeMap != _map || _session.QueryItemInFlight(id) || _session.IsItemDestroyed(id)) return null;
            return new(id, (int)placed.Kind.Type, Location(placed.Cell), ItemFlags(id), HitPoints: 1, Weight: ItemWeight(id));
        }
        return null;
    }

    // A row's cell now: a placed row's live cell (none while on another map), any other its map cell.
    // ARC-MAGIC-1230: a map-data item a push left elsewhere stands on the cell of the push.
    private (long X, long Y)? Cell(AreaObjectRecord row, IReadOnlyDictionary<AreaObjectKey, (long X, long Y)?> placed) =>
        placed.TryGetValue(row.Key, out var live) ? live : _visitorKeys.ContainsKey(row.Key) ? null
            : IsItem(row) && _keys.TryGetValue(row.Key, out var item) && Ground(item) is { } lying ? (lying.Cell.X, lying.Cell.Y)
            : _keys.TryGetValue(row.Key, out var id) && Moved().TryGetValue(id, out var pushed) ? (pushed.X, pushed.Y) : (row.WorldX!.Value, row.WorldY!.Value);

    // ARC-MAGIC-1230: the map-data items a push left on another cell than their data holds (UO5), by id, read again when the session's state changed.
    private (long Revision, IReadOnlyDictionary<string, CellCoord> Moved)? _movedAt;

    private IReadOnlyDictionary<string, CellCoord> Moved()
    {
        if (_movedAt is { } known && known.Revision == _session.Version.Revision) return known.Moved;
        var moved = _session.QueryMovedItems();
        _movedAt = (_session.Version.Revision, moved);
        return moved;
    }

    // What the session says lies on the map's ground: the loose items (in no holder and no junk pile) by id and by cell, and its junk piles by cell. Not attached: the session cannot tell where the map's items are.
    private sealed record GroundState(long Revision, long Seeds, bool Attached, Dictionary<string, SessionGroundItem> Items, ILookup<(long X, long Y), string> Loose, ILookup<(long X, long Y), string> Piles);

    private GroundState? _groundAt;

    /// <summary>This map's inventory at the session's revision, where the caller already keeps it: the pointer asks for its tile at every revision (ARC-INPUT-6271). Null: read from the session.</summary>
    public Func<SessionMapInventory?>? Inventory { get; set; }

    // Built again when the session's state or its attached seeds changed.
    private GroundState GroundNow()
    {
        var (revision, seeds) = (_session.Version.Revision, _session.QueryInventorySeedGeneration());
        if (_groundAt is { } known && known.Revision == revision && known.Seeds == seeds) return known;
        var inventory = Inventory is { } shared ? shared() : _session.QueryMapInventory(new SessionMapId(_map));
        var items = new Dictionary<string, SessionGroundItem>(StringComparer.Ordinal);
        foreach (var lying in inventory?.Ground ?? []) items[lying.Item.Entity] = lying;
        var moved = Moved();
        return _groundAt = new(revision, seeds, inventory is not null, items,
            // An item a push moved was put into its tile's list last (0x43E770, ledger R6244-1).
            items.Values.OrderBy(lying => moved.ContainsKey(lying.Item.Entity)).ToLookup(lying => ((long)lying.Cell.X, (long)lying.Cell.Y), lying => lying.Item.Entity),
            _session.QueryJunkPiles().Where(pile => pile.Map.RuntimeMap == _map).ToLookup(pile => ((long)pile.Cell.X, (long)pile.Cell.Y), pile => pile.Entity));
    }

    private SessionGroundItem? Ground(string id) => GroundNow().Items.GetValueOrDefault(id);

    private const int ItemTypes = 0x7FE0;

    private static bool IsItem(AreaObjectRecord row) => row.Type is >= 5 and <= 14;

    // Whether the session, not the map's data, says where a row's item is: its ground view then lists the item where it lies, and one that is taken, deleted or swept into a pile lies nowhere.
    private bool SessionPlaces(AreaObjectRecord row) => IsItem(row) && GroundNow().Attached && _combat.Entity(_map, row.Key) is not null;

    // The session's loose items on a cell, oldest first; one that is off (0x2) is in no list of the original (the object filter 0x5E2F88).
    private IEnumerable<string> LyingAt(long x, long y)
    {
        var map = new SessionMapId(_map);
        var ground = GroundNow();
        return ground.Loose[(x, y)].Where(id => !_session.QueryItemOff(map, id, ground.Items[id].Item.Facts.OffInData));
    }

    // ARC-MAGIC-1230 (UO2): the weight the spell area test "weight below 5" reads. An item the ground view does not list (in a junk pile, a pushed carried row) weighs what the session keeps for it, else 0.
    private int ItemWeight(string id) => _session.QueryItemWeight(id)?.Weight ?? Ground(id)?.Item.Facts.Weight ?? 0;

    [OriginalFunction(0x440B40, OriginalFunctionScope.Partial)]
    public IReadOnlyList<SpellTargetObject> ObjectsInSquare(SpellLocation centre, int radius, int typeMask)
    {
        var found = new List<SpellTargetObject>();
        if (radius < 0) return found;
        SyncVisitors();
        if ((typeMask & (1 << PcType)) != 0 && HeroObject() is { } hero
            && Math.Max(Math.Abs((long)hero.Location.X - centre.X), Math.Abs((long)hero.Location.Y - centre.Y)) <= radius) found.Add(hero);
        var placed = _placed();
        for (long y = (long)centre.Y - radius; y <= (long)centre.Y + radius; y++)
            for (long x = (long)centre.X - radius; x <= (long)centre.X + radius; x++)
            {
                AddLying(found, x, y, typeMask);
                Add(found, x, y, typeMask, placed);
                AddPiles(found, x, y, typeMask);
            }
        AddPlaced(found, placed, typeMask, cell => Math.Max(Math.Abs(cell.X - centre.X), Math.Abs(cell.Y - centre.Y)) <= radius);
        return found;
    }

    [OriginalFunction(0x4407C0, OriginalFunctionScope.Partial)]
    public IReadOnlyList<SpellTargetObject> ObjectsAt(SpellLocation tile, int typeMask)
    {
        var found = new List<SpellTargetObject>();
        SyncVisitors();
        var placed = _placed();
        // In the order of their coming: the map's own, what was dropped or laid since, then who walked here and the piles made last (ledger R6244-1).
        Add(found, tile.X, tile.Y, typeMask, placed);
        AddLying(found, tile.X, tile.Y, typeMask);
        AddMarkers(found, tile, typeMask);
        if ((typeMask & (1 << PcType)) != 0 && HeroObject() is { } hero && hero.Location == tile) found.Add(hero);
        AddPlaced(found, placed, typeMask, cell => cell.X == tile.X && cell.Y == tile.Y);
        AddPiles(found, tile.X, tile.Y, typeMask);
        // The dead lie down at the end of their dying, which puts them into the list anew (R6355-7).
        return found.Count < 2 ? found : AreaTileList.Ordered([.. found.Where(o => !Lies(o)), .. found.Where(Lies)], PlaceOf);
    }

    private static bool Lies(SpellTargetObject o) => o.IsCritter && o.IsDead;

    // Where an object goes in its tile's list. Every item prototype is flat; a critter stands at the offset of the step it is walking.
    private AreaTileList.Place PlaceOf(SpellTargetObject o)
    {
        var row = Row(o.Id);
        var flat = o.IsItem || Lies(o) || (o.ObjectFlags & FlatFlag) != 0;
        if (flat) return new(o.Type, true, o.Type == SpellTargetObject.Scenery && row is not null && (Flags(row, SceneryFlagsSlot) & UnderAllFlag) != 0, 0, 0);
        var (x, y) = o.IsCritter && ParentOffset is { } live ? live(o.Id) : row is null ? (0, 0) : (Flags(row, OffsetXSlot), Flags(row, OffsetYSlot));
        var (first, second) = AreaScenePlan.BodyRanks(o.Type, row is null ? 0 : unchecked((uint)Flags(row, ArtSlot)), x, y);
        return new(o.Type, false, false, first, second);
    }

    // The trap markers the hero laid on a cell, which are no rows of the map.
    private void AddMarkers(List<SpellTargetObject> found, SpellLocation tile, int typeMask)
    {
        if ((typeMask & (1 << TrapDeviceRules.ObjectTypeTrap)) == 0 || tile.X > int.MaxValue || tile.Y > int.MaxValue) return;
        foreach (var marker in _session.QueryScriptTrapMarkers(new SessionMapId(_map), new CellCoord((int)tile.X, (int)tile.Y)))
            if (TrapMarker(marker.Entity) is { } laid) found.Add(laid);
    }

    // The session's loose items on a cell, whatever their row: a kit or made item, one of another map, one whose data puts it in a holder, and the map's own.
    private void AddLying(List<SpellTargetObject> found, long x, long y, int typeMask)
    {
        if ((typeMask & ItemTypes) == 0) return;
        foreach (var id in LyingAt(x, y))
            if (Object(id) is { } lying && (typeMask & (1 << lying.Type)) != 0) found.Add(lying);
    }

    // The junk piles the session made on a cell; their things are in the pile's list, not the tile's.
    private void AddPiles(List<SpellTargetObject> found, long x, long y, int typeMask)
    {
        if ((typeMask & (1 << SpellTargetObject.Container)) == 0) return;
        foreach (var id in GroundNow().Piles[(x, y)])
            if (JunkPile(id) is { } pile) found.Add(pile);
    }

    // The rows on a map cell, without the placed ones (they are added where they stand, after the cell's own rows).
    private void Add(List<SpellTargetObject> found, long x, long y, int typeMask, IReadOnlyDictionary<AreaObjectKey, (long X, long Y)?> placed)
    {
        foreach (var id in IdsAt(x, y))
            if (!placed.ContainsKey(_rows[id].Key) && Matches(_rows[id], typeMask) && !_held(id)) found.Add(RowObject(id, _rows[id], (x, y)));
    }

    // The rows on a map cell without the items the session places (LyingAt): those of the cell index that a push did not move away, then the map-data items a push left here (ARC-MAGIC-1230).
    private IEnumerable<string> IdsAt(long x, long y)
    {
        var moved = Moved();
        if (_cells.TryGetValue((x, y), out var ids))
            foreach (var id in ids)
                if ((moved.Count == 0 || !moved.TryGetValue(id, out var live) || live.X == x && live.Y == y) && !SessionPlaces(_rows[id])) yield return id;
        foreach (var (id, live) in moved)
            // A carried row (flag 0x1000: an NPC's dropped item, a broken container's) has no map cell, so without the session's ground it joins the area queries as little after a push as before it.
            if (live.X == x && live.Y == y && _rows.TryGetValue(id, out var row) && (row.WorldX != x || row.WorldY != y)
                && (Flags(row, ObjectFlagsSlot) & SpellTargetObject.Inventory) == 0 && !SessionPlaces(row)) yield return id;
    }

    private void AddPlaced(List<SpellTargetObject> found, IReadOnlyDictionary<AreaObjectKey, (long X, long Y)?> placed, int typeMask,
        Func<(long X, long Y), bool> at)
    {
        foreach (var entry in placed)
            if (entry.Value is { } cell && at(cell) && _keys.TryGetValue(entry.Key, out var id) && Matches(_rows[id], typeMask)) found.Add(RowObject(id, _rows[id], cell));
    }

    private static bool Matches(AreaObjectRecord row, int typeMask) => row.Type is >= 0 and < 32 && (typeMask & (1 << row.Type)) != 0;

    /// <summary>
    /// 0x4D7110 from the evidence (ARC-MAGIC-055, PB1): a tile is blocked when the sector's block mask says so or its tile name does, which is the step evidence's own terrain verdict;
    /// a tile outside the admitted sectors, or one the evidence cannot speak for, counts as blocked (as <see cref="AreaDropMap"/> and the path request count it). Before, only the
    /// sector test was made, so <c>Tgt_Tile_Empty</c> and <c>Tgt_Tile_Empty_Immobiles</c> (Wall of Fire, Wall of Stone, Fireflash) never refused a tile of blocking terrain.
    /// </summary>
    public bool TileBlocked(SpellLocation tile)
    {
        var cell = new AreaStepCell(tile.X, tile.Y);
        return !_steps.IsAdmitted(cell) || _steps.Terrain(cell) is not { Coverage: CardinalTraversalCoverage.Supported, Disposition: CardinalTraversalDisposition.Open };
    }

    public bool PathExists(SpellTargetObject source, SpellLocation tile) => !TileBlocked(tile);

    public int SectorKind(SpellLocation location) => 0;

    /// <summary>The original's direction of a tile offset (0x4B8D50): the octant of the line, a 2:1 slope rule deciding between a
    /// straight and a diagonal step; no offset answers 5.</summary>
    public static int Direction(long dx, long dy)
    {
        int sx = Math.Sign(dx), sy = Math.Sign(dy);
        if (Math.Abs(dx) > 2 * Math.Abs(dy)) sy = 0;
        if (Math.Abs(dy) > 2 * Math.Abs(dx)) sx = 0;
        return (sx, sy) switch
        {
            (-1, -1) => 0, (-1, 0) => 1, (-1, 1) => 2, (0, 1) => 3, (1, 1) => 4, (1, 0) => 5, (1, -1) => 6, (0, -1) => 7, _ => 5,
        };
    }

    public int Direction(SpellLocation from, SpellLocation to) => Direction((long)to.X - from.X, (long)to.Y - from.Y);

    /// <summary>The team of a spell's source (0x4413E0): the hero and its follower tree, those on this map, in the original's order; any other source, an NPC with followers too, is alone.</summary>
    [OriginalFunction(0x4413E0, OriginalFunctionScope.Partial)]
    public IReadOnlyList<SpellTargetObject> Party(SpellTargetObject source)
    {
        ArgumentNullException.ThrowIfNull(source);
        // Not the chain of leaders the area test reads (PcLeader): a waiting or dead companion has a leader and stands in no array.
        return source.Id == SessionSpellCaster.Hero ? [source, .. _session.QueryFollowerTree(source.Id).Select(Object).OfType<SpellTargetObject>()] : [source];
    }

    // ---- ISpellCastMap ----

    public SpellLineOfFire LineOfFire(SpellObjectFacts parent, SpellLocation tile)
    {
        ArgumentNullException.ThrowIfNull(parent);
        if (_lineOfFire() is not { } map) return new(0, null);
        var (offsetX, offsetY) = ParentOffset?.Invoke(parent.Id) ?? (0, 0);
        // The cast's own line test (0x456BC0) agrees with the AI's (0x4AE720): a tile beside the caster is read past what stands on the side tiles of the corner.
        var trace = LineOfFireRules.ReachTrace(new(checked((int)parent.Location.X), checked((int)parent.Location.Y)), offsetX, offsetY,
            new(checked((int)tile.X), checked((int)tile.Y)), map, _session.Rules.Combat);
        var blocker = trace.Blocker is { } row && row.WorldX is { } x && row.WorldY is { } y
            ? new SpellObjectFacts(Id(row), row.Type, new(checked((uint)x), checked((uint)y)), Flags(row, ObjectFlagsSlot), Flags(row, SpellFlagsSlot))
            : null;
        return new(trace.LineFailed ? LineOfFireRules.FailedLineCost : trace.Cost, blocker);
    }

    public SpellCastCritter? Critter(string entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        SyncVisitors();
        if (entity == SessionSpellCaster.Hero || !_rows.TryGetValue(entity, out var row) || row.Type != NpcType) return null;
        // ARC-MAGIC-021: a companion on another map is not on this one.
        if (Cell(row, _placed()) is null) return null;
        // ARC-DEV-076 (MIG3): by identity (a carried companion's record is its home map's).
        if (_combat.Build(_session, entity).Combat is not { } combat || Fields(entity, row) is not { } fields) return null;
        var resistances = fields.Object.Resistances;
        return new(combat, resistances.Count > 4 ? resistances[4] : 0, unchecked((int)fields.Object.Flags), unchecked((int)fields.Object.SpellFlags),
            unchecked((int)(fields.Critter?.Flags ?? 0)), unchecked((int)(fields.Critter?.Flags2 ?? 0)))
        {
            // ARC-WORLD-102: the college ranks and mastery its fields store.
            Book = fields.Critter is { } critter ? SpellBookRules.FromFields(critter.SpellTech) : null,
            // ARC-MAGIC-1295: the stored values the TraitIdx component adds to (the session lays what it wrote over them).
            StoredStats = fields.Critter?.BaseStats, StoredResistances = resistances,
            StoredBasicSkills = fields.Critter?.BasicSkills, StoredTechSkills = fields.Critter?.TechSkills,
            // ARC-MAGIC-1476: the tech degrees (the values after the 16 college ranks and the mastery) the intelligence guard reads.
            StoredDegrees = fields.Critter is { } c && c.SpellTech.Count >= SpellBookRules.Colleges + 1 + AutoLevelRules.TechDisciplines
                ? [.. c.SpellTech.Skip(SpellBookRules.Colleges + 1).Take(AutoLevelRules.TechDisciplines)] : null,
        };
    }

    public CombatWeapon WieldedWeapon(string entity) => CombatWeapon.Unarmed();

    public IReadOnlyList<SpellAcidItem> WornItems(string entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var worn = Worn(entity);
        foreach (var item in worn) _wornHolder[item.Wear.Entity] = entity;
        return worn.Select(item => new SpellAcidItem(item.Wear.Entity, (int)item.Slot, false, Math.Clamp(item.Facts.Resistances.Normal, 0, 95))).ToArray();
    }

    /// <summary>ARC-MAGIC-1232 (DW2): the critter's worn items by slot with their durability values, as the attack path's worn-items lists give them (an item's stored facts are not needed, as for the acid): the NPC's from the combat
    /// host, the hero's from the item each came from (<see cref="AreaCombatHost.HeroWornNow"/>: a kit item, a taken or a made one). Null when the host has no item data (no kit values, an unknown NPC): the weapon block
    /// then reports an unknown step, not an empty slot.</summary>
    public IReadOnlyDictionary<Arcanum.Simulation.Equipment.EquipmentSlot, SessionWearItem>? WornBySlot(string entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (entity == SessionSpellCaster.Hero) return _combat.HeroWornNow(_session, _heroKit?.Invoke());
        return _combat.Worn(_session, entity) is { } worn ? worn.ToDictionary(item => item.Slot, item => item.Wear) : null;
    }

    /// <summary>ARC-MAGIC-1232: the shown map's drop map now, or null.</summary>
    public Arcanum.Simulation.Items.IDropMap? DropMap => _dropMap?.Invoke();

    // The items a critter wears now with their durability values and stored facts, in slot order. An NPC's are the session's (ARC-DEV-076, MIG3: by identity,
    // from the worn items' own fields, so a carried companion's items answer as on its home map). The hero's are those the attack's wear
    // takes too (HeroWornNow), whether it started with them, took them or was given made ones. An item whose facts do not read is left out.
    private WornItem[] Worn(string entity)
    {
        var items = new List<WornItem>();
        if (entity == SessionSpellCaster.Hero)
        {
            if (_combat.HeroWornNow(_session, _heroKit?.Invoke()) is { } heroWorn)
                foreach (var (slot, wear) in heroWorn.OrderBy(p => (int)p.Key))
                    if (_combat.HeroItemFacts(_session, wear.Entity) is { } facts) items.Add(new(slot, wear, facts));
        }
        else if (_combat.Worn(_session, entity) is { } worn)
            foreach (var item in worn.OrderBy(item => (int)item.Slot))
                if (SessionObjectFacts.ItemFacts(item.Fields) is { } facts) items.Add(new(item.Slot, item.Wear, facts));
        return [.. items];
    }

    private readonly record struct WornItem(Arcanum.Simulation.Equipment.EquipmentSlot Slot, SessionWearItem Wear, SessionObjectBaseline Facts);

    // ARC-DEV-255 (GT195): a door, window, container, scenery or trap row takes damage through the session's object rules (material reduction,
    // hit points, the break at 0). A row the object-attack host does not name now (an item, an NPC, a wall, a destroyed or off object) takes none.
    public (Combatant Combatant, AttackTargetKind Kind)? ObjectCombat(string id) =>
        ObjectTarget(id) is { } target ? _session.QueryObjectCombat(target)
        : ItemTarget(id) is { } item ? _session.QueryItemCombat(item.Wear, item.Facts) : null;

    /// <summary>ARC-AI-1755 (RE2, RS5): the stored magic resistance of a row that is no critter, the resistance array's element 4 (the 32-bit word as signed), or that of an item on the ground with no row here; 0 for no object, a critter row or a missing element.</summary>
    public int ObjectMagicResistance(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        SyncVisitors();
        if ((_rows.GetValueOrDefault(id) ?? Laid(id)?.Row) is not { } row) return GroundFields(id)?.Object.Resistances is { Count: > MagicResistanceIndex } own ? own[MagicResistanceIndex] : 0;
        if (row.Type is PcType or NpcType) return 0;
        var element = row.EffectiveFields.FirstOrDefault(f => f.Slot == ResistanceSlot && f.Presence == AreaPresence.Array)?.Elements.FirstOrDefault(e => e.Key == MagicResistanceIndex);
        return element is { Words: [var word] } && word is >= 0 and <= uint.MaxValue ? unchecked((int)(uint)word) : 0;
    }

    public bool DamageObject(string id, AttackDamage damage) => DamageObject(id, damage, null, null);

    /// <summary>ARC-AI-2112 (GW10): as above, with the damage record's attacker (<see cref="AreaObjectHit.Breaker"/>) and its source, which the hit keeps as <see cref="AreaObjectHit.Actor"/> with the witness steps (<see cref="SessionObjectHostSteps.WitnessesHearBreak"/> or
    /// <see cref="SessionObjectHostSteps.WitnessesHearAttack"/>), which the host's guard witness call reads after the break.</summary>
    public bool DamageObject(string id, AttackDamage damage, string? attacker, string? source)
    {
        ArgumentNullException.ThrowIfNull(damage);
        if (ObjectTarget(id) is { } target)
        {
            var result = _session.DamageObject(_session.Version, target, damage.HitPointDamage, source is not null);
            if (result.Hit is not { } hit)
            {
                // ARC-SCRIPT-4548: a refused break may still have printed (a regeneration's runs): queued for the host to show, nothing else to read.
                if (result.Messages.Count > 0) _objectHits.Add(new(id, new ObjectHitOutcome(0, 0, false, ObjectBreak.None, 0), SessionObjectHostSteps.None) { WitnessOnly = true, Messages = result.Messages });
                // ARC-AI-2123 (GW1, GW8): a hit of 0 on an object that stays whole changes nothing and shows no damage, but the damage end still calls the witnesses (mode 1) for an attacker: queue a hit only they read.
                if (source is not null && (result.Host & SessionObjectHostSteps.WitnessesHearAttack) != 0)
                {
                    _objectHits.Add(new(id, new ObjectHitOutcome(0, 0, false, ObjectBreak.None, 0), result.Host) { Actor = source, WitnessOnly = true });
                    ObjectHitMade?.Invoke();
                }
                return false;
            }
            _objectHits.Add(new(id, hit, result.Host) { Breaker = BreakerEntity(id, attacker), Actor = source, Messages = result.Messages });
            if (source is not null) ObjectHitMade?.Invoke();
            return result.Disposition == GameSessionDisposition.Changed;
        }
        // ARC-COMBAT-025 (OD1–OD4, OD12): an item takes the same damage through its durability.
        if (ItemTarget(id) is not { } item) return false;
        var breaker = BreakerEntity(id, attacker);
        var lay = item.OnGround ? LyingRow(id) : null;
        var damaged = _session.DamageItemUnattacked(_session.Version, item.Wear, item.Facts, damage.HitPointDamage, item.OnGround, breaker);
        if (damaged.Item is not { } outcome) return false;
        _itemHits.Add(new(id, outcome, damaged.Host) { Breaker = breaker, Lay = lay, Amount = Math.Clamp(damage.HitPointDamage, 0, Arcanum.Simulation.Items.ItemDurabilityLimits.MaxDamageStep) });
        return damaged.Disposition == GameSessionDisposition.Changed;
    }

    // ARC-SCRIPT-4265 (0x4B4390 -> 0x43F1C0, ledger OD15, IBS2): the BUST breaker of a break by this damage is the damage record's attacker (a spell's run parent, not the damage source), by its script entity (the hero stays SessionSpellCaster.Hero); a strike that names its own attacker
    // for this target (DamageSource, a trap's shot) comes first. Read when the damage lands, for an object, a lying item and a carried item alike. Null: no attacker.
    private string? BreakerEntity(string target, string? attacker)
    {
        var who = DamageSource is { } named && named.Target == target ? named.Source : attacker;
        return who is null or SessionSpellCaster.Hero ? who : _rows.TryGetValue(who, out var row) ? AreaUseScriptHost.EntityId(row) : who;
    }

    private readonly List<AreaObjectHit> _objectHits = [];

    /// <summary>ARC-AI-2124 (GW9): told right after a hit with an attacker (a spell's damage on an object, a zero hit that only the witnesses read) was queued, inside the damage step that made it: the original runs the object's break and the guard witnesses
    /// (0x4AEE50) there, before the cast's next step, so the shown map takes the queued hits at once (<see cref="TakeObjectHits"/>) instead of at the cast log's flush. A damage with no attacker (script, burn, trap) does not call it and waits for the flush. Null: nothing happens.</summary>
    public Action? ObjectHitMade { get; set; }

    /// <summary>ARC-COMBAT-1934 (0x4ADE00, ledger RA7, VC56): the pixel offset of a caster (object fields 3 and 4, plus the step shift of a walking NPC) that the line of fire of its cast starts at.
    /// The viewer sets it to the AI host's (<see cref="AreaAiHost.ShooterOffset"/>); unset or a hero or unknown parent: the cell centre (0, 0).</summary>
    public Func<string, (int X, int Y)>? ParentOffset { get; set; }

    /// <summary>ARC-TECHNOLOGY-1760 (OD4, OD15): the attacker of the context that strikes <c>Target</c> now (a trap's shot: the shooter object's cast id), kept on the hit that reaches that object only (not on damage a script or an item event of the
    /// strike deals to another object) as the BUST breaker (<see cref="AreaObjectHit.Breaker"/>). Null: damage with no attacker. The host sets it around one strike and clears it.</summary>
    public (string Target, string Source)? DamageSource { get; set; }

    /// <summary>ARC-DEV-255: the hits the damage reached objects with since the last call (id, outcome, host steps), for the host to log and
    /// show; the objects' state itself is the session's.</summary>
    public IReadOnlyList<AreaObjectHit> TakeObjectHits()
    {
        var hits = _objectHits.ToArray();
        _objectHits.Clear();
        return hits;
    }

    private readonly List<AreaItemHit> _itemHits = [];

    /// <summary>ARC-COMBAT-025: the items lying on <paramref name="cell"/> that damage reaches now (types 5..14, whatever their row, not taken or deleted, not in
    /// a container or a junk pile), by cast id in the order of <see cref="ObjectsAt"/>, for the burn of a burning object's tile (<see cref="AreaFireBurner"/>).</summary>
    public IReadOnlyList<string> GroundItemsAt(CellCoord cell) =>
        LyingAt(cell.X, cell.Y).Concat(IdsAt(cell.X, cell.Y).Where(id => IsItem(_rows[id]) && !_gone(_rows[id].Key) && !_held(id))).Where(id => ItemTarget(id) is { OnGround: true }).ToArray();

    /// <summary>ARC-COMBAT-025: the hits the damage reached items with since the last call (id, durability result, host steps), for the host to log and
    /// show; the items' state itself is the session's.</summary>
    public IReadOnlyList<AreaItemHit> TakeItemHits()
    {
        var hits = _itemHits.ToArray();
        _itemHits.Clear();
        return hits;
    }

    // An item the damage reaches: lying on the shown map's ground (a row the object-attack host names as an item, or an item with no row here), or worn by a critter whose worn items a
    // query listed (listed again now, so an item taken off since is no target). Items in a pack, a container or a junk pile are not reached by areas.
    private (SessionWearItem Wear, SessionObjectBaseline Facts, bool OnGround)? ItemTarget(string id)
    {
        if (_objects is not null && _rows.TryGetValue(id, out var row) && row.Type is not (NpcType or PcType) &&
            _objects(row) is { Item: { } lying, ItemFacts: { } lyingFacts })
            return (lying, lyingFacts, true);
        // An item on the ground with no row here takes damage by its own fields (ARC-MAGIC-5837).
        if (_objects is not null && (ItemFlags(id) & OffFlag) == 0 && GroundFields(id) is { } fields
            && SessionWearItem.FromCombatFields(id, fields) is { } wear && SessionObjectFacts.ItemFacts(fields, Trapped is { } trap && LyingRow(id) is { } own && trap(own)) is { } facts)
            return (wear, facts, true);
        if (!_wornHolder.TryGetValue(id, out var holder)) return null;
        foreach (var item in Worn(holder))
            if (item.Wear.Entity == id) return (item.Wear, item.Facts, false);
        return null;
    }

    /// <summary>
    /// ARC-MAGIC-037 (MA-6): a portal or container row as the lock flags of a spell read it: the session's lock identity and T0 baseline (the object-attack host's, so a door the session
    /// destroyed or switched off answers none) with the row's lock level (the portal's field 47, the container's 57: slot 37 of both).
    /// </summary>
    public SpellOpenable? Openable(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        if (ObjectTarget(id) is not { Baseline.Openable: { } baseline } target || !_rows.TryGetValue(id, out var row)) return null;
        return new(new(target.Map, target.Entity), baseline, (int)Math.Clamp(Number(row, LockLevelSlot), -GameSessionOwner.MaxLockDifficulty, GameSessionOwner.MaxLockDifficulty));
    }

    // The lock flags a portal or container row has now: the session's over its T0 baseline (the held and locked tests of a spell's target areas read these).
    private int LockFlagsNow(string id) => Openable(id) is { } openable ? _session.QueryOpenable(openable.Openable, openable.Baseline).Flags : 0;

    private SessionObjectTarget? ObjectTarget(string id) =>
        _objects is not null && _rows.TryGetValue(id, out var row) && row.Type is not (NpcType or PcType) ? _objects(row)?.Object : Laid(id)?.Object;

    // ---- facts ----

    private CombatFields? Fields(string id, AreaObjectRecord row)
    {
        if (!_fields.TryGetValue(id, out var fields)) _fields[id] = fields = CombatFieldReader.Read(row).Fields;
        return fields;
    }

    private SpellTargetObject? HeroObject()
    {
        if (_heroCell() is not { } cell || _session.QueryHeroLife() is not { } life) return null;
        var state = life.Record.State;
        return new(SessionSpellCaster.Hero, PcType, Location(cell), HitPoints: life.Status.HitPoints, HitPointDamage: state.HitPointDamage,
            Alignment: _session.QueryHero()?.Alignment ?? 0, Poison: state.PoisonLevel);
    }

    private SpellTargetObject RowObject(string id, AreaObjectRecord row, (long X, long Y) cell)
    {
        var location = new SpellLocation(checked((uint)cell.X), checked((uint)cell.Y));
        // ARC-SCRIPT-1360: an NPC the data stores off and a heartbeat switched on is no longer off, nor is night scenery stored off while the hour has it on; the gone set (the session's change over the data's) names the NPCs that are.
        var objectFlags = (row.Type == NpcType || NightScenery.Is(row) ? Flags(row, ObjectFlagsSlot) & ~OffFlag : Flags(row, ObjectFlagsSlot)) | (_gone(row.Key) ? DestroyedOrOff : 0);
        // ARC-TECHNOLOGY-5471 (0x4BC090, 0x4F2D20, ledger LT6): a trap object's spotted mark clears the don't-draw flag its data stores, so a spell or an explosion reaches it like any drawn object.
        if (row.Type == TrapDeviceRules.ObjectTypeTrap && _session.TrapSpotRecorded(AreaUseScriptHost.Trapped(row))) objectFlags &= ~SpellTargetObject.DontDraw;
        if (row.Type == NpcType && Critter(id) is { } npc && _session.QueryLife(npc.Combat.Target).View is { } life)
            return new(id, NpcType, location, objectFlags, npc.SpellFlags, npc.CritterFlags, npc.CritterFlags2, life.Status.HitPoints,
                life.Record.State.HitPointDamage, Poison: life.Record.State.PoisonLevel,
                PcLeader: _session.QueryPcLeader(id) is not null ? SessionSpellCaster.Hero : null);
        // ARC-MAGIC-037: a portal's or container's lock flags are the session's, so a spell's "locked" and "not magically held" area tests see what a spell wrote.
        var lockFlags = row.Type is SpellTargetObject.Portal or SpellTargetObject.Container ? LockFlagsNow(id) : 0;
        return new(id, row.Type, location, objectFlags, Flags(row, SpellFlagsSlot), HitPoints: 1,
            PortalFlags: row.Type == SpellTargetObject.Portal ? lockFlags : 0, ContainerFlags: row.Type == SpellTargetObject.Container ? lockFlags : 0,
            Weight: row.Type is >= 5 and <= 14 ? ItemWeight(id) : 0);
    }

    private static long Number(AreaObjectRecord row, int slot) => row.EffectiveFields.FirstOrDefault(f => f.Slot == slot && f.Presence == AreaPresence.Value)?.Number ?? 0;

    private static int Flags(AreaObjectRecord row, int slot) =>
        unchecked((int)(row.EffectiveFields.FirstOrDefault(f => f.Slot == slot && f.Presence == AreaPresence.Value)?.Number ?? 0));
}

/// <summary>ARC-DEV-255: one hit that reached a door, window, container, scenery or trap: its cast id, the outcome and the host's steps.</summary>
public sealed record AreaObjectHit(string Id, ObjectHitOutcome Hit, SessionObjectHostSteps Host)
{
    /// <summary>ARC-SCRIPT-4265 (OD15): the script entity of the BUST script's breaker, the hit's attacker (a spell run's parent; a trap's shot: the shooter object; <see cref="SessionSpellCaster.Hero"/> for the hero); null: no attacker.</summary>
    public string? Breaker { get; init; }

    /// <summary>ARC-AI-2112 (GW10): the source of the damage record (a spell's other object, else its caster) the damage end's guard witnesses read; null: a record with none (script, burn, trap damage).</summary>
    public string? Actor { get; init; }

    /// <summary>ARC-AI-2123 (GW8): a hit of 0 that left the object whole and changed nothing: it has no damage to log, float or run a break for; only the guard witnesses (mode 1, loud) read it. <see cref="Hit"/> is then an empty outcome.</summary>
    public bool WitnessOnly { get; init; }

    /// <summary>ARC-SCRIPT-4548: the lines a container's break printed (<see cref="SessionObjectDamageResult.Messages"/>), in order, for the host to show; empty when none.</summary>
    public IReadOnlyList<SessionScriptMessage> Messages { get; init; } = [];
}

/// <summary>ARC-COMBAT-025: one hit that reached an item (lying on the ground or worn): its cast id, the durability result and the host's steps.</summary>
public sealed record AreaItemHit(string Id, ItemDurabilityResult Item, SessionObjectHostSteps Host)
{
    /// <summary>ARC-SCRIPT-4265 (OD15): as <see cref="AreaObjectHit.Breaker"/>; the host runs it for a lying item (a carried item's BUST point already ran inside the damage step).</summary>
    public string? Breaker { get; init; }

    /// <summary>The row of an item on the ground, on the cell it lay on when it was struck (it may be gone after the hit); null for a worn one.</summary>
    public AreaObjectRecord? Lay { get; init; }

    /// <summary>ARC-COMBAT-1138: the hit-point damage the item was struck with (the damage packet's, clamped as the session applies it), the number its floater shows.</summary>
    public int Amount { get; init; }
}
