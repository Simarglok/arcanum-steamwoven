// smoke zones: as src/Arcanum.World/Scripts/AreaUseScriptHost.cs
using Arcanum.Data.Area;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation;

namespace Arcanum.World;

public sealed partial class AreaUseScriptHost
{
    private const int SceneryType = 3;

    /// <summary>
    /// ARC-WORLD-081 (PG3), ARC-SCRIPT-2976 (ledger VL1, VL5, VL8): the shown map's scenery within <see cref="ScrWorld.VicinityReach"/> tiles of the centre on both axes, not destroyed or switched off, in the original's tile-list order
    /// (<see cref="TileListAround"/>); the PC's place is its live cell. Empty for a centre of another map or without a place (an item centre follows <see cref="VicinityCentre"/>: any map).
    /// </summary>
    public IReadOnlyList<ScrObjectRef> SceneryInVicinity(ScrObjectRef centre) => VicinityCentre(centre) is not { } at ? [] : SceneryAround(at);

    private IReadOnlyList<ScrObjectRef> SceneryAround(CellCoord at) => TileListAround(_scenery, at);

    /// <summary>
    /// ARC-SCRIPT-2041 (PV1–PV3), ARC-SCRIPT-2976 (VL5, VL8): the shown map's portals within <see cref="ScrWorld.VicinityReach"/> tiles of the centre on both axes, not destroyed or switched off, open, closed or locked alike, in the original's
    /// tile-list order (<see cref="TileListAround"/>). Empty for a centre of another map or without a place (an item centre follows <see cref="VicinityCentre"/>: any map).
    /// </summary>
    public IReadOnlyList<ScrObjectRef> PortalsInVicinity(ScrObjectRef centre) => VicinityCentre(centre) is not { } at ? [] : TileListAround(_portals, at);

    private const int OffsetXSlot = 2, OffsetYSlot = 3, TypeSpecificFlagsSlot = 36;
    private const long FlatObjectFlag = 0x4, FrontSceneryFlag = 0x200;

    /// <summary>
    /// ARC-SCRIPT-2976 (ledger VL5, SO2): the objects of the tile lists within reach in the original's walk: tile rows from the low y, the tiles of a row from the low x (a raster across the sector edges), and inside a tile the draw order: flat
    /// objects (object flag 0x4) first in insert order, a flat scenery with scenery flag 0x200 at the very front; then ascending by the second rank (v + h) and the first (v - h) of the offsets (<see cref="AreaScenePlan.BodyRanks"/>: the offsets' ranks, a portal's fixed offset by its art rotation), an equal pair in insert order, which for map-loaded objects is the file's record order, taken as the snapshot's. Not modelled: the wall rules of the insert (a wall on the tile can reorder portals and scenery; walls are no part of these lists), sectors that fail to lock, the moves and later inserts of objects (a moved or created object counts as newest) and the order of a fold.
    /// </summary>
    [OriginalFunction(0x4F20A0, OriginalFunctionScope.Partial)]
    private IReadOnlyList<ScrObjectRef> TileListAround(List<(string Entity, AreaObjectRecord Row)> list, CellCoord at)
    {
        return list.Select((s, index) => (s, index))
            .Where(t => Math.Abs(t.s.Row.WorldX!.Value - at.X) <= ScrWorld.VicinityReach && Math.Abs(t.s.Row.WorldY!.Value - at.Y) <= ScrWorld.VicinityReach && _world?.Gone(t.s.Row) != true)
            .Select(t => (t.s, t.index, Key: TileKey(t.s.Row, t.index)))
            .OrderBy(t => t.s.Row.WorldY!.Value).ThenBy(t => t.s.Row.WorldX!.Value)
            .ThenBy(t => t.Key.Group).ThenBy(t => t.Key.Second).ThenBy(t => t.Key.First).ThenBy(t => t.index)
            .Select(t => new ScrObjectRef(_shownMap, t.s.Entity)).ToArray();
    }

    /// <summary>The place of an object in its tile's list: group 0 the flats (a front scenery before the rest, by the group), group 1 the upright ones with their two ranks (SO2).</summary>
    private (int Group, int Second, int First) TileKey(AreaObjectRecord row, int index)
    {
        var flags = Number(row, ObjectFlagsSlot) ?? 0;
        if ((flags & FlatObjectFlag) != 0)
            return row.Type == SceneryType && ((Number(row, TypeSpecificFlagsSlot) ?? 0) & FrontSceneryFlag) != 0 ? (-1, -index, 0) : (0, 0, 0);
        var (first, second) = AreaScenePlan.BodyRanks(row.Type, unchecked((uint)(Number(row, CurrentArtSlot) ?? 0)), unchecked((int)(Number(row, OffsetXSlot) ?? 0)), unchecked((int)(Number(row, OffsetYSlot) ?? 0)));
        return (1, second, first);
    }

    /// <summary>
    /// ARC-SCRIPT-2319 (GF2, GF5): the direct followers of <paramref name="leader"/> as the session's follower array holds them (field 0xF1; <see cref="GameSessionOwner.QueryFollowers"/>): the hero's party followers for the PC, an NPC's own followers for an
    /// NPC row of the shown map; nothing for any other object (the original reads a non-critter as having none). The followers are named on the shown map, as the leader tests of <see cref="Leader"/> and the follower walk of the critter-state
    /// conditions name them; a follower standing on another map is the carried companion of the shown map's seed (FM1).
    /// </summary>
    [OriginalFunction(0x4411C0, OriginalFunctionScope.Partial)]
    public IReadOnlyList<ScrObjectRef> FollowersOf(ScrObjectRef leader)
    {
        if (IsPc(leader)) return _session.QueryParty().Followers.Select(f => new ScrObjectRef(_shownMap, f.Entity)).ToArray();
        if (Row(leader) is not { Type: NpcType }) return [];
        return _session.QueryFollowers(leader.Code).Select(f => new ScrObjectRef(leader.Map, f)).ToArray();
    }

    /// <summary>
    /// ARC-SCRIPT-2322 (CV1–CV3): the shown map's containers within <see cref="ScrWorld.VicinityReach"/> tiles of the centre on both axes, not destroyed or switched off, in snapshot order (the portals' rule with the
    /// container type). Empty for a centre of another map or without a place (an item centre follows <see cref="VicinityCentre"/>: any map).
    /// </summary>
    public IReadOnlyList<ScrObjectRef> ContainersInVicinity(ScrObjectRef centre)
    {
        if (VicinityCentre(centre) is not { } at) return [];
        return ContainersAround(at);
    }

    /// <summary>
    /// ARC-SCRIPT-2335 (IV2): the containers in the vicinity of an item, the attachee of its insert-item script: the scan is centred on the item's own location field, which an insertion does not write, so it is the tile its map data
    /// gives (a held item keeps the tile it had where the map placed it, also on another map than its own: the original scans the current map around the stale coordinates, so an item taken to another map reads the row of its origin map) or, for an item the session put on the ground, the tile it lies on; null for an item of another map, one without a row (made at run time) or without a tile.
    /// </summary>
    public IReadOnlyList<ScrObjectRef>? ContainersNearItem(ScrObjectRef item) => ItemCentre(item) is { } cell ? ContainersAround(cell) : null;

    /// <summary>ARC-SCRIPT-4010 (ledger IV80, IV81): the containers in the vicinity of the hero, the attachee an insert-item script named in the item's place with assign object (2947): the scan is centred on the
    /// attachee's own location field, the hero's live tile. Null for any other object, a hero named on another map or one without a tile.</summary>
    public IReadOnlyList<ScrObjectRef>? ContainersNearHero(ScrObjectRef hero) => IsPc(hero) && hero.Map == _shownMap && Place(hero) is { } cell ? ContainersAround(cell) : null;

    /// <summary>ARC-SCRIPT-2376 (IV25, PG3): the scenery in the vicinity of an item, the attachee of its insert-item script, around the same centre as <see cref="ContainersNearItem"/> (null when the item has none).</summary>
    public IReadOnlyList<ScrObjectRef>? SceneryNearItem(ScrObjectRef item) => ItemCentre(item) is { } cell ? SceneryAround(cell) : null;

    /// <summary>ARC-SCRIPT-2376 (IV25, TG4): the PCs and NPCs in the vicinity of an item, the attachee of its insert-item script, around the same centre as <see cref="ContainersNearItem"/> (null when the item has none).</summary>
    public IReadOnlyList<ScrObjectRef>? CrittersNearItem(ScrObjectRef item) => ItemCentre(item) is { } cell ? CrittersAround(cell) : null;

    /// <summary>ARC-SCRIPT-3786 (ledger TZ34): the PCs and NPCs around a container of the shown map, the attachee of its transfer script (altar 2145 names everyone in the vicinity), by the container's place; null for any
    /// other object.</summary>
    public IReadOnlyList<ScrObjectRef>? CrittersNearContainer(ScrObjectRef container) =>
        container.Map == _shownMap && Row(container) is { Type: ContainerObjectType } && Place(container) is { } cell ? CrittersAround(cell) : null;

    /// <summary>
    /// ARC-SCRIPT-2323 (ledger MSC12, KV1–KV6): the items lying on the shown map within <see cref="ScrWorld.VicinityReach"/> tiles of the centre (<see cref="VicinityCentre"/>) on both axes, not destroyed or switched
    /// off, in the order of the session's ground view (the original's order, the sectors' mobile lists, is not read); an item in an inventory or a junk pile is not on the ground. Empty for a centre without a place.
    /// </summary>
    public IReadOnlyList<ScrObjectRef> ItemsInVicinity(ScrObjectRef centre) => VicinityCentre(centre) is { } at ? ItemsAround(at) : [];

    private IReadOnlyList<ScrObjectRef> ItemsAround(CellCoord at)
    {
        var map = new SessionMapId(_shownMap);
        // A map whose inventory seed is not attached has only the items the session itself laid on it.
        var lying = _session.QueryMapInventory(map) is { } view
            ? view.Ground.Select(ground => (ground.Item.Entity, ground.Cell))
            : _session.QueryPlacedItems().Where(placed => placed.Map == map).Select(placed => (placed.Entity, placed.Cell));
        return lying.Where(item => Math.Abs((long)item.Cell.X - at.X) <= ScrWorld.VicinityReach && Math.Abs((long)item.Cell.Y - at.Y) <= ScrWorld.VicinityReach && !_session.IsItemDestroyed(item.Entity))
            .Select(item => new ScrObjectRef(_shownMap, item.Entity))
            // Off or gone in the map data or the session, as the other vicinity scans leave such objects out.
            .Where(item => Row(item) is not { } row || _world?.Gone(row) != true && IsSwitchedOff(item) != true).ToArray();
    }

    // ARC-SCRIPT-2323: an item lying on the shown map that the session can destroy there: one it put on the ground, or an NPC's item lying where it dropped.
    private bool LyingScriptItem(ScrObjectRef obj) => obj.Map == _shownMap && !IsPc(obj) && IsItemObject(obj)
        && (_session.QueryPlacedItems().Any(placed => placed.Entity == obj.Code && placed.Map.RuntimeMap == _shownMap) || _session.QueryDroppedItem(obj.Code) is { } dropped && dropped.Map.RuntimeMap == _shownMap);

    // The item's own location field as the host reads it (IV2, IV8): the placed cell of a session-dropped item lying on the ground, else the tile it last lay on after the session dropped it and took it up again or a pickup took it from the ground where an NPC dropped it, a container spilled it or a push left it (a held item keeps that stale
    // location field in the original, also on another map: the scan is of the shown map around those coordinates), else the tile of its map data or of the carried item's row; null for an item of another map with no drop, or one without a tile.
    // ARC-SCRIPT-1704: with <paramref name="anyMap"/> (a vicinity scan, whose centre is the location field whichever map the reference names) an item named on another map reads its row by identity too, and a dropped item matches on its origin map.
    private CellCoord? ItemCentre(ScrObjectRef item, bool anyMap = false)
    {
        if ((item.Map == _shownMap || anyMap) && _session.QueryPlacedItems().FirstOrDefault(p => p.Entity == item.Code && (p.Map.RuntimeMap == item.Map || anyMap && p.Origin?.RuntimeMap == item.Map)) is { } placed) return placed.Cell;
        if (_session.QueryItemLastDrop(item.Code) is { } dropped) return dropped;
        if (item.Map != _shownMap && !anyMap) return null;
        // ARC-SCRIPT-2701 (IV8): a map-data item lying loose on another tile than its data holds (a drop of an NPC, a spill, a throw's landing, a push) reads that tile, also in the insert-item run of its own pickup.
        if (_session.QueryItemLooseCell(item.Code) is { } loose) return loose;
        // Only an item has this centre: a callee a call script ex runs for an NPC or scenery asks the use host's own scans (live cells), so such an attachee has no answer here and the session refuses the move.
        return (Row(item) ?? CarriedItemRow(item)) is { Type: >= FirstItemType and <= LastItemType, WorldX: { } x, WorldY: { } y } && x is >= int.MinValue and <= int.MaxValue && y is >= int.MinValue and <= int.MaxValue ? new CellCoord((int)x, (int)y) : null;
    }

    /// <summary>
    /// ARC-SCRIPT-2975 (ledger VL2, VL3, VL6): the containers within reach, in the original's order: sector rows from the low y, the sectors of a row from the low x (64-tile sectors), inside a sector newest first, which for a
    /// container (it never moves) is the reverse of its load order, read as the reverse of the snapshot order. Not modelled: a sector not loaded is skipped there, and the order of the loads of the sector's own file is taken as the snapshot's.
    /// </summary>
    private IReadOnlyList<ScrObjectRef> ContainersAround(CellCoord at)
    {
        return _containers.Select((s, index) => (s, index))
            .Where(t => Math.Abs(t.s.Row.WorldX!.Value - at.X) <= ScrWorld.VicinityReach && Math.Abs(t.s.Row.WorldY!.Value - at.Y) <= ScrWorld.VicinityReach && _world?.Gone(t.s.Row) != true)
            .OrderBy(t => t.s.Row.WorldY!.Value >> SectorShift).ThenBy(t => t.s.Row.WorldX!.Value >> SectorShift).ThenByDescending(t => t.index)
            .Select(t => new ScrObjectRef(_shownMap, t.s.Entity)).ToArray();
    }

    /// <summary>The sectors are 64 tiles wide (ledger VL1): a tile's sector is its coordinate shifted by this.</summary>
    private const int SectorShift = 6;

    /// <summary>
    /// ARC-SCRIPT-1704 (CP14, IV2): the centre of a vicinity scan whose centre is <paramref name="centre"/>. The original's vicinity builder reads the object's own location field (the object field reader's field 2, ledger CP14) and scans the current map around it, so an item
    /// (a combat-point script's weapon, which the hero carries from the map it took it on, or an NPC holds) is centred on its own stale location (<see cref="ItemCentre"/>: the tile a session-dropped item lies on, else the tile of its map data, read by
    /// identity from the origin map when the item is carried here), whichever map the reference names; any other object is centred on its place when it is of the shown map. Null (an empty scan) for an object without a place, a made or kit item
    /// (the location its creation wrote is not read) and an object of another map.
    /// </summary>
    private CellCoord? VicinityCentre(ScrObjectRef centre) => !IsPc(centre) && IsItemObject(centre) ? ItemCentre(centre, anyMap: true) : OnShownMap(centre) ? Place(centre) : null;

    /// <summary>
    /// ARC-SCRIPT-047 (TG4): the shown map's PCs and NPCs within <see cref="ScrWorld.VicinityReach"/> tiles of the centre on both axes, not
    /// destroyed or switched off, the centre itself and the dead included: the NPC rows at their live cells
    /// (<see cref="AreaScriptWorld.CritterCell"/>, else the row's), the critters the session created there (ARC-MAGIC-5587) and the PC at its live cell, listed in the original's order as far as it is read: sector rows from the low y, sectors from the low x, newest first inside a sector by the record of sector entries (ARC-SCRIPT-2975, ARC-MAGIC-5646, ledger VL2-VL4, VL6, VL10).
    /// Empty for a centre of another map or without a place (an item centre follows <see cref="VicinityCentre"/>: any map).
    /// </summary>
    [OriginalFunction(0x440FF0, OriginalFunctionScope.Partial)]
    public IReadOnlyList<ScrObjectRef> CrittersInVicinity(ScrObjectRef centre) => VicinityCentre(centre) is not { } at ? [] : CrittersAround(at);

    /// <summary>ARC-MAGIC-5646 (VL11): the same list with the PC first of its sector.</summary>
    public IReadOnlyList<ScrObjectRef> CrittersInVicinityPcFirst(ScrObjectRef centre) => VicinityCentre(centre) is not { } at ? [] : CrittersAround(at, pcFirst: true);

    /// <summary>ARC-SCRIPT-6787 (<see cref="ScrRuleProfile.FarCompanionMissesHisWord"/>): the hero's living followers who stand on the shown map, near or far, less a destroyed or switched off one; around a follower also everyone in the hero's vicinity, so
    /// that the word finds its way back.</summary>
    public IReadOnlyList<ScrObjectRef> FarSpeakers(ScrObjectRef centre)
    {
        if (!OnShownMap(centre)) return [];
        var carried = _world?.Companions() ?? [];
        bool Here(ScrObjectRef obj) => Place(obj) is not null
            && (_npcs.FirstOrDefault(n => n.Entity == obj.Code) is { Row: { } row }
                ? ((Number(row, ObjectFlagsSlot) ?? 0) & DestroyedObjectFlag) == 0 && !NpcOff(_session, _shownMap, obj.Code, Number(row, ObjectFlagsSlot) ?? 0) && _world?.Gone(row) != true
                : carried.FirstOrDefault(c => c.Entity == obj.Code) is { Row: { } own } one && ((Number(own, ObjectFlagsSlot) ?? 0) & DestroyedObjectFlag) == 0
                    && !Destroyed(_session, one.HomeMap, obj.Code) && !NpcOff(_session, one.HomeMap, obj.Code, Number(own, ObjectFlagsSlot) ?? 0));
        var followers = FollowersOf(Pc).Where(f => !_session.QueryNpcDead(f.Code) && Here(f)).ToArray();
        return followers.Contains(centre) && Place(Pc) is { } hero ? [.. followers, .. CrittersAround(hero).Except(followers)] : followers;
    }

    private IReadOnlyList<ScrObjectRef> CrittersAround(CellCoord at, bool pcFirst = false)
    {
        static bool Near(CellCoord cell, CellCoord at) => Math.Abs((long)cell.X - at.X) <= ScrWorld.VicinityReach && Math.Abs((long)cell.Y - at.Y) <= ScrWorld.VicinityReach;
        // ARC-MAGIC-5646 (VL3, VL10): inside a sector the latest entry comes first. The record numbers the creations and the crossings of everyone in one sequence; a map NPC it has no number for came with the map.
        var entries = _world?.SectorEntries() ?? new AreaSectorEntries();
        var found = new List<(ScrObjectRef Ref, CellCoord Cell, long Entered, int Index)>();
        // Off in the play mask (0x5E2F88 = 3): destroyed or switched off in the map data (object flags 0x1, 0x2) or gone in the session.
        for (var index = 0; index < _npcs.Count; index++)
        {
            var n = _npcs[index];
            if (((Number(n.Row, ObjectFlagsSlot) ?? 0) & DestroyedObjectFlag) != 0 || NpcOff(_session, _shownMap, n.Entity, Number(n.Row, ObjectFlagsSlot) ?? 0) || _world?.Gone(n.Row) == true) continue;
            var obj = new ScrObjectRef(_shownMap, n.Entity);
            if (Place(obj) is not { } cell || !Near(cell, at)) continue;
            var home = n.Row is { WorldX: { } hx, WorldY: { } hy } && hx is >= int.MinValue and <= int.MaxValue && hy is >= int.MinValue and <= int.MaxValue ? new CellCoord((int)hx, (int)hy) : cell;
            found.Add((obj, cell, entries.OfLoaded(n.Entity, cell, home), index));
        }
        var party = _world?.Companions() ?? [];
        // ARC-MAGIC-5587 (VL9): the critters the session created on the shown map (a summon, an encounter creature, a generator's copy, a script's), dead or alive, less the switched off (a destroyed one the session no longer
        // holds) and those of the party, listed below. The walk of 0x440B40 knows no difference. One the record has not seen (this run made it) is the newest, the last made first.
        foreach (var made in _session.QueryCreatedObjects(new SessionMapId(_shownMap)))
        {
            var obj = new ScrObjectRef(_shownMap, made.Entity);
            if (made.Kind != SessionCreatedKind.Critter || party.Any(c => c.Entity == made.Entity) || _world?.CreatedRow(made.Entity) is not { } row || Place(obj) is not { } cell) continue;
            entries.Admit(made.Entity, cell);
            var flags = Number(row, ObjectFlagsSlot) ?? 0;
            if ((flags & DestroyedObjectFlag) == 0 && !Destroyed(_session, _shownMap, made.Entity) && !NpcOff(_session, _shownMap, made.Entity, flags) && !_world.Gone(row) && Near(cell, at))
                found.Add((obj, cell, entries.Of(made.Entity), 0));
        }
        if (Place(Pc) is { } pc)
        {
            entries.Admit(null, pc);
            if (Near(pc, at)) found.Add((Pc, pc, pcFirst ? long.MaxValue : entries.Of(null), 0));
        }
        // ARC-SCRIPT-3530: the companions held here whose record is no row of the shown map's list. The party arrives the hero first, then its followers from the last to the first (VL10).
        foreach (var carried in party.Reverse())
        {
            var flags = Number(carried.Row, ObjectFlagsSlot) ?? 0;
            var obj = new ScrObjectRef(_shownMap, carried.Entity);
            if (_npcs.Any(n => n.Entity == carried.Entity) || (flags & DestroyedObjectFlag) != 0 || Destroyed(_session, carried.HomeMap, carried.Entity)
                || NpcOff(_session, carried.HomeMap, carried.Entity, flags) || Place(obj) is not { } cell) continue;
            entries.Admit(carried.Entity, cell);
            if (Near(cell, at)) found.Add((obj, cell, entries.Of(carried.Entity), 0));
        }
        // ARC-SCRIPT-2975 (VL2, VL3): sector rows from the low y, sectors from the low x, newest first inside a sector (rows that came with the map: the reverse of the snapshot order). Not modelled (VL6): sectors the original has not loaded.
        return found.OrderBy(f => (long)f.Cell.Y >> SectorShift).ThenBy(f => (long)f.Cell.X >> SectorShift).ThenByDescending(f => f.Entered).ThenByDescending(f => f.Index)
            .Select(f => f.Ref).ToArray();
    }
}
