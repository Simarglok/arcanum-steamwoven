// smoke zones: as src/Arcanum.World/Scripts/AreaUseScriptHost.cs
using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Data.Lighting;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

public sealed partial class AreaUseScriptHost
{
    // The magick-tech complexity of an item the host has a row for (the item in use is a row of its origin map), else of an item the hero wears (a made or kit item has no row, ARC-SCRIPT-1562); null for any other (not modelled).
    // ARC-DEV-1591: the item in use that its own run destroyed, with the complexity read just before (a made or kit item owns no row, and the session forgets it at once).
    private (ScrObjectRef Item, int? Complexity)? _destroyedUseComplexity;

    private int? ComplexityOf(ScrObjectRef item) => _destroyedUseComplexity is { } kept && kept.Item.Equals(item) && _session.IsItemDestroyed(item.Code) ? kept.Complexity : Row(item) is { } row
        ? Arcanum.Data.Combat.CombatFieldReader.Read(row).Fields?.Item is { } fields ? fields.MagickTechComplexity : null
        : _session.QueryWornComplexity(item.Code) ?? PrototypeItemComplexity(item);

    /// <summary>ARC-SCRIPT-1594 (VT8): the magick-tech complexity of a made or kit item's prototype (the original makes every object as a copy of its prototype, which holds the value until something writes it), as the viewer reads it
    /// (<see cref="AreaInventoryHost.PrototypeComplexity"/>); null without the source or for an item that stands on no prototype of the session.</summary>
    public Func<int, int?>? PrototypeComplexity { get; set; }

    private int? PrototypeItemComplexity(ScrObjectRef item) =>
        IsPrototypeItem(item) && _session.QueryPrototypeItemKind(item.Code) is { } kind ? PrototypeComplexity?.Invoke(kind.Prototype) : null;

    // ARC-SCRIPT-1594 (VT8): an item of the shown map's session that owns no object row: one the session made (a made item) or the starting kit holds, wherever it lies or is carried; its slots and prototype come from the session.
    private bool IsPrototypeItem(ScrObjectRef obj) => obj.Map == _shownMap && !IsPc(obj) && Row(obj) is null && _session.QueryPrototypeItemKind(obj.Code) is not null;

    /// <summary>ARC-SCRIPT-3717 (WE5, 0x464370): the identified test: the PC and an object that is no item are not identified; an item with complexity 0 or less is, else its stored flag 0x1 or the session's mark. Null (not known) for an object the
    /// host has no row of, and for a made or kit item above complexity 0 without the mark (its prototype's flag is not read here).</summary>
    public bool? IsIdentified(ScrObjectRef obj)
    {
        if (IsPc(obj)) return false;
        if (Row(obj) is { } row) return IdentifiedRow(_session, row, obj.Code);
        return PrototypeItemComplexity(obj) is { } complexity && (complexity < 1 || _session.QueryItemIdentified(obj.Code)) ? true : null;
    }

    /// <summary>The identified test over an object row (WE5, 0x464370): a row of no item type is not identified; an item row by its complexity, its stored flag 0x1 and the session's mark. Null when the row's item fields
    /// do not read. The item script host asks it too (ARC-SCRIPT-3748).</summary>
    internal static bool? IdentifiedRow(GameSessionOwner session, AreaObjectRecord row, string entity)
    {
        if (row.Type is < FirstItemType or > LastItemType) return false;
        return Arcanum.Data.Combat.CombatFieldReader.Read(row).Fields?.Item is { } stored
            ? ItemServiceRules.IsIdentified(row.Type, stored.MagickTechComplexity, (stored.Flags & IdentifiedItemFlag) != 0 || session.QueryItemIdentified(entity))
            : null;
    }

    /// <summary>The use host runs no rewield.</summary>
    public bool ItemsBeingRewielded() => false;

    /// <summary>ARC-SCRIPT-049 (HW3): an object's tile as the vicinity places it (the PC's and an NPC's live cell, a row's world cell); null
    /// without one.</summary>
    public (long X, long Y)? Location(ScrObjectRef obj) => Place(obj) is { } cell ? (cell.X, cell.Y) : null;

    /// <summary>
    /// ARC-SCRIPT-2426 (IV36–IV39, HW3): the location field distance between reads on an insert-item run: an item reads its own location field (the tile a session-dropped item lies on, else the tile it last lay on after a pickup (IV8), else the tile of its map data or the carried item's row: the same centre as
    /// the vicinity scans of the run, <see cref="ContainersNearItem"/>, IV2), any other object its place as <see cref="Location"/> gives it. Null for an object without a place (an item of another map, one with no tile).
    /// </summary>
    public (long X, long Y)? LocationOfObject(ScrObjectRef obj)
    {
        if (IsPc(obj) || !IsItemObject(obj)) return Location(obj);
        return ItemCentre(obj) is { } at ? (at.X, at.Y) : null;
    }

    // An item the run can name: a row of the item types (the shown map's or a carried item's) or one the session put on the ground.
    private bool IsItemObject(ScrObjectRef obj) =>
        Row(obj) is { } row ? row.Type is >= FirstItemType and <= LastItemType
        : CarriedItemRow(obj) is not null || _session.QueryPlacedItems().Any(p => p.Entity == obj.Code && (p.Map.RuntimeMap == obj.Map || p.Origin?.RuntimeMap == obj.Map)) || _session.QueryItemLastDrop(obj.Code) is not null;

    /// <summary>ARC-SCRIPT-049 (HW2): the "off" object flag of the row's map data, or for an NPC (of the shown map or a carried follower's home map, ARC-WORLD-1436) what <see cref="NpcOff"/> says:
    /// the session's object-flag change over the data's and a script's toggle state (<see cref="OffProperty"/>); the PC is never off; null for an object of no loaded row.</summary>
    public bool? IsSwitchedOff(ScrObjectRef obj)
    {
        if (IsPc(obj)) return false;
        if (Row(obj) is not { } row) return null;
        var data = Number(row, ObjectFlagsSlot) ?? 0;
        if (row.Type == NpcType) return NpcOff(_session, obj.Map, obj.Code, data);
        // The hour decides the off flag of night scenery, over the data's and a script's (ledger R5759-1); the shown world knows it.
        if (NightScenery.Is(row) && _world is { } world) return world.Gone(row);
        // ARC-SCRIPT-2324 (OT8): a scenery's off flag is the map data's under a script's toggle state of it; any other object type reads the map data's.
        return row.Type == Arcanum.Data.Combat.CombatFieldReader.SceneryType ? _session.QueryObjectOff(new SessionMapId(obj.Map), obj.Code, (data & OffObjectFlag) != 0) : (data & OffObjectFlag) != 0;
    }

    // An object's tile: the PC's live cell (the session's placement without a world), an NPC's live cell (ARC-SCRIPT-047), a row's world cell.
    private CellCoord? Place(ScrObjectRef obj)
    {
        if (IsPc(obj)) return _world?.PcCell() ?? _session.QueryActor().Cell;
        if (_thrown is { } thrown && thrown.Item == obj) return thrown.Tile;
        if (Gone(obj) is { } gone) return gone.Cell;
        // ARC-SCRIPT-3530: a companion stands where the party holds it; the record's cell is its home map's, so it answers only on that map's number.
        if (Companion(obj) is { } carried && _world?.CritterCell(new(carried.HomeMap, obj.Code)) is { } held) return held;
        if (CarriedFromAway(obj)) return _world?.CritterCell(obj) ?? Known?.Invoke()?.Place(obj.Code)?.Cell;
        if (_world?.CritterCell(obj) is { } live) return live;
        if (CarriedBody(obj) is not null) return Known!.Invoke()!.Place(obj.Code)?.Cell;
        return Row(obj) is { WorldX: { } x, WorldY: { } y } && x is >= int.MinValue and <= int.MaxValue && y is >= int.MinValue and <= int.MaxValue
            ? new CellCoord((int)x, (int)y) : null;
    }

    /// <summary>ARC-SCRIPT-3561: where an object stands now (the PC's cell, an NPC's live cell, a row's world cell), for the viewer to play a play-sound-on request there; null when unknown.</summary>
    /// <remarks>ARC-SCRIPT-3646 (0x41B930 reads the object's location at the action): an item lying on the shown map is where it lies, and a thrown item that its run destroyed or transformed is still heard where it landed.</remarks>
    public CellCoord? CellOf(ScrObjectRef obj) => !IsPc(obj) && LyingCell(obj.Code) is { } lying ? lying
        : _thrownCells.TryGetValue(obj.Code, out var landed) ? landed : Place(obj);

    private CellCoord? LyingCell(string entity) => _session.QueryPlacedItems().FirstOrDefault(placed => placed.Entity == entity && placed.Map.RuntimeMap == _shownMap)?.Cell;

    /// <summary>ARC-SCRIPT-2335: whether the host reads a row for the object (the shown map's, a loaded map's or a created critter's).</summary>
    public bool KnowsObject(ScrObjectRef obj) => Row(obj) is not null || IsMadePile(obj);

    // A junk pile the session made is in no map row: the triggerer of the insert-item script of what enters it. It answers as the container it is, a bare one of its prototype.
    private bool IsMadePile(ScrObjectRef obj) => obj.Map == _shownMap && GameSessionOwner.ObjectOriginOf(obj.Code) == SessionObjectOrigin.JunkPile;

    /// <summary>ARC-SCRIPT-3530: the companion the object names while the party holds it on the shown map, under the shown map's number (as the talk host and this host's follower
    /// and vicinity lists name it) or its home map's (as a deferred call's role and a tile script's triggerer do); else null.</summary>
    private AreaScriptCompanion? Companion(ScrObjectRef obj) => IsPc(obj) ? null
        : _world?.Companions().FirstOrDefault(c => c.Entity == obj.Code && (obj.Map == _shownMap || obj.Map == c.HomeMap)) ?? CarriedBody(obj);

    /// <summary>ARC-WORLD-5877: the lookup by identity for the shown map, asked for an NPC neither the maps' rows nor the party hold; null: none is asked.</summary>
    public Func<IAreaKnownObjects?>? Known { get; set; }

    // ARC-WORLD-5877: the body of a companion that died here away from its home map or window: the group drops the dead, the object still lies here and keeps its list and its state on its home map.
    private AreaScriptCompanion? CarriedBody(ScrObjectRef obj)
    {
        if (Known is null || _shown.ContainsKey(obj.Code) || CreatedCritter(obj) || _maps.Any(map => map.RuntimeMap == _shownMap && map.TryGetRow(obj.Code, out _))) return null;
        if (Known.Invoke() is not { } known || known.Critter(obj.Code) is not { } row || (obj.Map != _shownMap && obj.Map != row.Key.RuntimeMap) || known.Place(obj.Code) is null) return null;
        return new(obj.Code, row, row.Key.RuntimeMap);
    }

    // ARC-SCRIPT-3530: whether the row's object is on the shown map: a row of it, or a companion the party holds there.
    private bool StandsOnShownMap(AreaObjectRecord row, string entity) => row.Key.RuntimeMap == _shownMap || Companion(new(_shownMap, entity)) is not null;

    // ARC-SCRIPT-3530: the map whose records keep the object's state: a companion's home map wherever it stands (as its dialog state, ARC-DEV-081), else the object's own.
    private int StateMap(ScrObjectRef obj) => Companion(obj)?.HomeMap ?? obj.Map;

    // ARC-SCRIPT-3530: a companion carried here from another map, whose transform (which lays things on the shown map's cells) is not modelled.
    private bool CarriedFromAway(ScrObjectRef obj) => Companion(obj) is { } carried && carried.HomeMap != _shownMap;

    // ARC-SCRIPT-4119: the map the destroy of a carried companion lays its items on (null: the map that keeps its record).
    private SessionMapId? DropMapOfCarried(ScrObjectRef obj) => CarriedFromAway(obj) ? new SessionMapId(_shownMap) : null;

    private AreaObjectRecord? Row(ScrObjectRef obj)
    {
        // ARC-WORLD-5810: the row of the run answers under its own map too: an item of a companion carried here (or taken from it) is named by its home map, where its slot is kept.
        if (_clicked is { } clicked && clicked.Entity == obj.Code && (obj.Map == _shownMap || obj.Map == clicked.Row.Key.RuntimeMap)) return clicked.Row;
        if (obj.Map == _shownMap && _shown.TryGetValue(obj.Code, out var shown)) return shown;
        if (_maps.FirstOrDefault(map => map.RuntimeMap == obj.Map) is { } map && map.TryGetRow(obj.Code, out var row)) return row;
        // ARC-DEV-371: a critter created at run time is in none of the maps' rows.
        if (obj.Map == _shownMap && _world?.CreatedRow(obj.Code) is { } created) return created;
        // ARC-SCRIPT-3530: a companion the party holds here is no row of the shown map; its home map's record answers.
        if (Companion(obj) is { } carried) return carried.Row;
        return _itemUse is { } item && item.Equals(obj) ? OtherMapRow?.Invoke(obj) : null;
    }

    public bool GlobalFlag(int index)
    {
        var flags = _session.Flags;
        var read = flags.Read(new GlobalFlagReadRequest(new GlobalFlagRequestId(Guid.NewGuid()), flags.Version, new FlagId(index)));
        return read.Status == GlobalFlagReadStatus.Known && read.Value is { } value ? value : throw new InvalidOperationException("AREA_USE_SCRIPT_FLAG_UNREADABLE");
    }
    public ScrObjectRef? Player() => Pc;
    public bool IsPc(ScrObjectRef critter) => critter.Code == AreaScriptHost.PcCode;

    // ARC-SCRIPT-1164 (WO4, WO5, WO9): the world-object questions. A portal's or container's open state is the session's ART frame (0x4F08C0, 0x502B50: not 0 is open); any other object is not open; an object the host has no row of is unknown.
    private AreaScriptOpenable? OpenableOf(ScrObjectRef obj) => _world?.Openable(obj);

    bool? IScrWorldObjectQueries.IsOpen(ScrObjectRef obj)
    {
        if (IsPc(obj)) return false;
        if (Row(obj) is not { } row) return null;
        if (row.Type is not (PortalObjectType or ContainerObjectType)) return false;
        return OpenableOf(obj) is { } facts ? _session.QueryOpenable(facts.Openable, facts.Baseline).Open : null;
    }

    bool? IScrWorldObjectQueries.CanOpen(ScrObjectRef obj)
    {
        if (IsPc(obj)) return false;
        if (Row(obj) is not { } row) return null;
        if (row.Type is not (PortalObjectType or ContainerObjectType)) return false;
        return OpenableOf(obj)?.CanOpen;
    }

    bool IScrWorldObjectQueries.SectorBlocked(int x, int y) => _session.QuerySectorBlocked(new SessionMapId(_shownMap), x, y);

    bool IScrWorldObjectQueries.GeneratorBlocked(int slot) => _session.QueryGeneratorSlot(slot)?.Blocked ?? false;

    private const int PortalObjectType = 1, ContainerObjectType = 2;

    // SG2: a direct item of the object's current list (the hero: kit and carried items; a holder: its list now).
    public bool HoldsItemNamed(ScrObjectRef obj, int name) => Items(obj).Any(item => item.Name == name);

    // SG3: the object's own name number (field 22) and spell flags (field 20) of any type, from its row's effective fields.
    // The PC has no row: its name number is not modelled and reads 0, its spell flags none.
    // ARC-SCRIPT-2323: an item the shown map has no row for answers by the row it carried here, else by its kind (a made or script-created item has no row: its name is its prototype's, or the one a script gave it).
    public int NameOf(ScrObjectRef obj) => (Row(obj) ?? (IsPc(obj) ? null : CarriedItemRow(obj))) is { } row ? NameOf(_session, row) : IsPc(obj) ? 0 : IsMadePile(obj) ? JunkPileRules.NameNumber : RowlessItemName(obj);

    private int RowlessItemName(ScrObjectRef obj) => _session.QueryPrototypeItemKind(obj.Code) is { } kind ? _session.QueryItemName(obj.Code, kind.Name) : 0;

    public bool IsMindControlled(ScrObjectRef obj) => Row(obj) is { } row && IsMindControlled(row);

    /// <summary>SG3 (and the dialog's PA condition, ARC-DEV-227): a row's own name number (field 22), 0 when it holds none.</summary>
    public static int NameOf(AreaObjectRecord row) => Number(row, NameSlot) is { } name ? unchecked((int)name) : 0;

    /// <summary>SG3 (and the dialog's PA condition, ARC-DEV-227): whether a row's own spell flags (field 20) carry the mind-controlled bit.</summary>
    public static bool IsMindControlled(AreaObjectRecord row) => Number(row, SpellFlagsSlot) is { } flags && (unchecked((uint)flags) & MindControlledFlag) != 0;

    /// <summary>
    /// ARC-SCRIPT-1772 (CQ5): <see cref="NameOf(AreaObjectRecord)"/> with the name number a script's rename gave an NPC (<see cref="SessionNpcName.Property"/>, kept only while it differs from the map data's), which the name conditions and the dialog's follower-named test
    /// read; ARC-SCRIPT-2375 (IV30): and an item (<see cref="SessionItemName.Property"/>); every other row keeps its own.
    /// </summary>
    public static int NameOf(GameSessionOwner session, AreaObjectRecord row)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(row);
        if (row.Type == NpcType && session.QueryMapChange(new SessionMapId(row.Key.RuntimeMap), SessionNpcName.Key(EntityId(row))) is { } renamed) return unchecked((int)renamed);
        // ARC-SCRIPT-2375 (IV30): an item's renamed number is the item's own field, found by its identity wherever the item is now.
        return row.Type is >= FirstItemType and <= LastItemType && session.QueryObjectChange(new SessionMapId(row.Key.RuntimeMap), SessionItemName.Key(EntityId(row))) is { } itemRenamed ? unchecked((int)itemRenamed) : NameOf(row);
    }

    private const int SpellFlagsSlot = 19, NameSlot = 21, SocialClassSlot = 85, CurrentArtSlot = 0;

    private static long? Number(AreaObjectRecord row, int slot) =>
        row.EffectiveFields.FirstOrDefault(field => field.Slot == slot) is { Presence: AreaPresence.Value, Number: { } n } && n is >= int.MinValue and <= uint.MaxValue ? n : null;

    // SG4: the item in that inventory location (the hero's worn slots; a holder's items by their location).
    public int? WieldedItemName(ScrObjectRef obj, int location) => Items(obj).FirstOrDefault(item => item.Location == location)?.Name;

    /// <summary>OV3: a row's type field; the PC (no row) is type 15, a scenery the session created (no row: a spell's fire, which is the attacker of its burn) type 3, a junk pile it made type 2.</summary>
    public int? ObjectType(ScrObjectRef obj) => IsPc(obj) ? PcType : Row(obj)?.Type ?? (IsMadePile(obj) ? ContainerObjectType : GameSessionOwner.ObjectOriginOf(obj.Code) == SessionObjectOrigin.Scenery ? CombatFieldReader.SceneryType : null);

    private sealed record HeldItem(int Name, int? Location);

    private IEnumerable<HeldItem> Items(ScrObjectRef obj)
    {
        if (IsPc(obj))
        {
            var worn = _session.QueryEquipment().Worn.ToDictionary(item => item.Entity, item => (int)item.Slot, StringComparer.Ordinal);
            int? Location(string entity) => worn.TryGetValue(entity, out var slot) ? slot : null;
            return _session.QueryHeroKit().Select(item => new HeldItem(_session.QueryItemName(item.Entity, item.Kind.Name), Location(item.Entity)))
                .Concat(_session.QueryPcInventory().Select(item => new HeldItem(_session.QueryItemName(item.Entity, item.Kind.Name), Location(item.Entity))))
                // ARC-MAGIC-051: an item the hero assembled lives in the made items, not the kit or the pack (the powered shield's timer needs its name).
                .Concat(_session.QueryMadeItems().Select(item => new HeldItem(_session.QueryItemName(item.Entity, item.Kind.Name), Location(item.Entity)))).ToArray();
        }
        var holder = _session.QueryMapInventory(new SessionMapId(StateMap(obj)))?.Holders.FirstOrDefault(h => h.Entity == obj.Code);
        return holder is null ? [] : holder.Items.Select(item => new HeldItem(_session.QueryItemName(item.Entity, item.Facts.Kind.Name), item.Facts.InventoryLocation)).ToArray();
    }
}
