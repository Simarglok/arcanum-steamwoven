// smoke zones: as src/Arcanum.World/Scripts/AreaUseScriptHost.cs
using Arcanum.Data.Area;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;

namespace Arcanum.World;

public sealed partial class AreaUseScriptHost
{
    /// <summary>The map-change property of a slot's part at a point the host writes back: <c>use.*</c> for the use point,
    /// <c>scr&lt;point&gt;.*</c> for the catching-thief point and (ARC-WORLD-114) the first-heartbeat and heartbeat points, and
    /// (ARC-SCRIPT-047) the dialog point's <c>dialog.*</c>, the keys the dialog host keeps a speaker's dialog slot under
    /// (<see cref="AreaScriptHost"/>), which a heartbeat's call-ex of the dialog point writes.</summary>
    public static string SlotProperty(int point, string part) => point switch
    {
        ScrPoint.Use => "use." + part,
        ScrPoint.Dialog => "dialog." + part,
        // ARC-SCRIPT-3716: slots are read on AI ticks, so the names of a point are built once.
        _ => SlotProperties.GetOrAdd((point, part), static key => $"scr{key.Point}.{key.Part}"),
    };

    /// <summary>
    /// ARC-DEV-316 (B32 tail): the row of the item whose use script runs (<see cref="RunItemUse"/>) when its origin map is one the host was
    /// not given (an item taken on another map and used here), read by identity from the stored rows (the viewer wires the inventory host's
    /// record resolver). In the original an object carries its script slots wherever it is, so an item's use script runs on any map. Only
    /// the running item is asked: every other query about an object of an unheld map still answers as before (no row). Called with the
    /// item's origin map as <see cref="ScrObjectRef.Map"/>; null when no such row is found.
    /// </summary>
    public Func<ScrObjectRef, AreaObjectRecord?>? OtherMapRow { get; set; }

    /// <summary>The slot an object's row loaded for the point, or null.</summary>
    public static ScrSlot? LoadedSlot(AreaObjectRecord row, int point)
    {
        ArgumentNullException.ThrowIfNull(row);
        var element = row.EffectiveFields.SingleOrDefault(field => field.Slot == 31)?.Elements.SingleOrDefault(e => e.Key == point);
        if (element is not { Words.Count: 3 } || element.Words[2] is < 0 or > ScrCatalogue.MaxScriptNumber || element.Words[0] is < 0 or > uint.MaxValue
            || element.Words[1] is < 0 or > uint.MaxValue) return null;
        return new((int)element.Words[2], (uint)element.Words[0], (uint)element.Words[1]);
    }

    // ARC-WORLD-125: an object whose map data holds no use slot still has the (empty) element in the original (SA1); a script trap device writes its slot onto such an object, so the use point reads as an empty
    // slot under the written script exactly when the session holds one. Every other point and every object the session wrote nothing on keep reading the loaded slot alone.
    private ScrSlot? LoadedOrPlaced(AreaObjectRecord row, string entity, int point) =>
        LoadedSlot(row, point) ?? (point == ScrPoint.Use && Written(row, entity, point, ScriptPart) ? new ScrSlot(0, 0, 0)
            : CreatesElement(row, point) && (Written(row, entity, point, ScriptPart) || Written(row, entity, point, LocalFlagsPart) || Written(row, entity, point, CountersPart)) ? new ScrSlot(0, 0, 0) : null);

    private bool Written(AreaObjectRecord row, string entity, int point, string part) =>
        _session.QueryObjectChange(new SessionMapId(row.Key.RuntimeMap), MapChangeKey.ForEntity(entity, SlotProperty(point, part))) is not null;

    // ARC-SCRIPT-3716 (ledger TZ23; case 99 of 0x447220, 0x4E7740): a slot write onto an element the object's attachment array lacks makes it, from zeros. ARC-SCRIPT-3626 (TZ97): built for every point the host keeps
    // on an NPC (script 2707 writes the heartbeat point onto NPCs that load none; tile script 2023 writes Virgil's first-heartbeat point); an element that is there but unreadable is never replaced, and another object type still needs its loaded element.
    private static bool CreatesElement(AreaObjectRecord row, int point) => row.Type == NpcType && KeptAsMapChanges(point)
        && row.EffectiveFields.SingleOrDefault(field => field.Slot == 31)?.Elements.Any(e => e.Key == point) != true;

    // The element a slot write is stored against: the loaded or placed one, else the zero element the write itself makes; null where the host cannot keep the write.
    private ScrSlot? WriteBaseline(AreaObjectRecord row, string entity, int point) => LoadedOrPlaced(row, entity, point) ?? (CreatesElement(row, point) ? new ScrSlot(0, 0, 0) : null);

    /// <summary>The slot of the object at the point. The use slot is the loaded one under the session's map changes, and since
    /// ARC-WORLD-110 its script is 0 once the trap state removed the trap it names (docs/world/trap-state-runtime.md).</summary>
    public ScrSlot? Slot(ScrObjectRef attachee, int point)
    {
        // ARC-SCRIPT-1594 (VT8): a made or kit item reads the slot the session kept for it, else its prototype's element.
        if (IsPrototypeItem(attachee)) return _session.QueryItemScriptSlot(attachee.Code, point) is { } own ? new(own.Script, own.LocalFlags, own.Counters) : null;
        return Row(attachee) is { } row ? SlotOf(row, attachee, point) : null;
    }

    private ScrSlot? SlotOf(AreaObjectRecord row, ScrObjectRef attachee, int point)
    {
        if (LoadedOrPlaced(row, attachee.Code, point) is not { } loaded) return null;
        if (!KeepsSlot(row, point)) return loaded;
        // ARC-SCRIPT-3717: a map item's wield-on slot the session's item runs kept is the one they and this host read (the original has the one element).
        if (IsMapItemWieldSlot(row, point) && _session.QueryItemScriptSlot(attachee.Code, point) is { } wielded) return new(wielded.Script, wielded.LocalFlags, wielded.Counters);
        var slot = OverMapChanges(attachee, point, loaded);
        return point == ScrPoint.Use && TrapStateOf(row, attachee.Code, slot) is { Removed: true } ? slot with { Script = 0 } : slot;
    }

    private ScrSlot OverMapChanges(ScrObjectRef attachee, int point, ScrSlot loaded) => OverMapChanges(_session, attachee, point, loaded);

    internal static ScrSlot OverMapChanges(GameSessionOwner session, ScrObjectRef attachee, int point, ScrSlot loaded)
    {
        long? Read(string property) => session.QueryObjectChange(new SessionMapId(attachee.Map), MapChangeKey.ForEntity(attachee.Code, property));
        return new(Read(SlotProperty(point, ScriptPart)) is { } script ? checked((int)script) : loaded.Script,
            Read(SlotProperty(point, LocalFlagsPart)) is { } flags ? checked((uint)flags) : loaded.LocalFlags,
            Read(SlotProperty(point, CountersPart)) is { } counters ? checked((uint)counters) : loaded.Counters);
    }

    // The points whose slot a run writes back as map changes (SlotProperty). ARC-DEV-312: the dying point's slot is kept under scr12.* (no save schema step: the keys are strings).
    // ARC-SCRIPT-3716 (ledger TZ22): the will-KOS point is kept too (scr22.*), and the will-KOS run reads it live (0x441980 reads the element at every call).
    private static bool KeptAsMapChanges(int point) => point is ScrPoint.Examine or ScrPoint.Use or ScrPoint.Dialog or CatchingThiefPoint or ScrPoint.FirstHeartbeat or ScrPoint.Heartbeat or ScrPoint.TakingDamage or ScrPoint.NewSector or ScrPoint.LeaderSleeping or ScrPoint.Bust or ScrPoint.Dying or ScrPoint.Destroy
        or ScrPoint.EnterCombat or ScrPoint.ExitCombat or ScrPoint.StartCombat or ScrPoint.EndCombat or ScrPoint.CaughtThief or ScrPoint.LeaderKilling or ScrPoint.Unlock or ScrPoint.Raise or ScrPoint.WillKos or ScrPoint.Hit or ScrPoint.CritterHits or ScrPoint.CriticalHit or ScrPoint.Miss or ScrPoint.CriticalMiss;

    // ARC-SCRIPT-3717 (ledger TZ24): the wield-on point of a map item, which a combat-point run writes through call script ex. The session's item runs keep that slot in the session's item slots; before they did, this host keeps it as map changes (scr24.*,
    // no save schema change), which the item script host reads under them (<see cref="AreaItemScriptHost.Slot"/>).
    private static bool IsMapItemWieldSlot(AreaObjectRecord row, int point) => point == SessionScriptPoint.WieldOn && row.Type is >= FirstItemType and <= LastItemType;

    private static bool KeepsSlot(AreaObjectRecord row, int point) => KeptAsMapChanges(point) || IsMapItemWieldSlot(row, point);

    // The trap's view of the use slot: the loaded one under the session's script and counters; null without a use slot or for a stored
    // script number outside the catalogue's range (it names no script the content holds).
    private ScrSlot? TrapSlot(AreaObjectRecord row, string entity)
    {
        // A kit or made item keeps its slots in the session's item slots, not as map changes (as Slot reads them): a device used up holds none.
        if (IsPrototypeItem(new ScrObjectRef(row.Key.RuntimeMap, entity)) && _session.QueryItemScriptSlot(entity, ScrPoint.Use) is { } own) return new(own.Script, own.LocalFlags, own.Counters);
        if (LoadedOrPlaced(row, entity, ScrPoint.Use) is not { } loaded) return null;
        long? Read(string part) => _session.QueryObjectChange(new SessionMapId(row.Key.RuntimeMap), MapChangeKey.ForEntity(entity, SlotProperty(ScrPoint.Use, part)));
        var script = Read(ScriptPart) ?? loaded.Script;
        if (script is < 0 or > ScrCatalogue.MaxScriptNumber) return null;
        return new((int)script, loaded.LocalFlags, Read(CountersPart) is { } counters ? unchecked((uint)counters) : loaded.Counters);
    }

    /// <summary>
    /// ARC-WORLD-125: the use script now in the slot 1 of the shown map's object <paramref name="row"/> as a script trap device finds it: the loaded slot under the session's writes, 0 for a slot that holds no script, one
    /// the trap state removed or an object with no slot at all.
    /// </summary>
    public int UseScriptOf(AreaObjectRecord row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return Slot(new ScrObjectRef(row.Key.RuntimeMap, EntityId(row)), ScrPoint.Use)?.Script ?? 0;
    }

    /// <summary>
    /// ARC-WORLD-125: the use slot (attachment point 1) of the item <paramref name="entity"/> that was taken from the map <paramref name="originMap"/> and is carried now, as its own data holds it (the
    /// item's use script a trap device copies); null for an item the host does not find, as <see cref="RunItemUse"/> reads it.
    /// </summary>
    public ScrSlot? ItemUseSlot(int originMap, string entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var item = new ScrObjectRef(originMap, entity);
        var before = _itemUse;
        _itemUse = item;
        try { return Row(item) is null ? null : Slot(item, ScrPoint.Use); }
        finally { _itemUse = before; }
    }

    /// <summary>ARC-WORLD-125: the script file header flags of a script number the content holds (0 for any other): the trap class of a device's script (<see cref="Arcanum.Simulation.Traps.TrapRules.Classify"/>).</summary>
    public uint TrapHeaderFlags(int script) =>
        script != 0 && _content is not null && Script(script) is { Status: ScrScriptStatus.Found, Program: { } program } ? program.FileFlags : 0;

    /// <summary>ARC-WORLD-110: a trap's session object: the row's map and its entity (<see cref="EntityId"/>).</summary>
    public static SessionTrapped Trapped(AreaObjectRecord row) => new(new SessionMapId((row ?? throw new ArgumentNullException(nameof(row))).Key.RuntimeMap), EntityId(row));

    /// <summary>
    /// ARC-WORLD-110: the trap baseline of a row (<see cref="SessionTrapBaseline"/>): a trap object (type 17) or another object, its use
    /// slot as the session's map changes hold it (the script a use wrote back, before the trap state's removal), the script file's header
    /// flags (0 for a script the content does not hold) and the row's object flags (slot 18). Null without script content, without a
    /// use slot, or for a stored number outside the catalogue's range.
    /// </summary>
    public SessionTrapBaseline? TrapBaseline(AreaObjectRecord row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return TrapSlot(row, EntityId(row)) is { } slot ? Baseline(row, slot) : null;
    }

    private SessionTrapBaseline? Baseline(AreaObjectRecord row, ScrSlot slot)
    {
        if (_content is null || slot.Script is < 0 or > ScrCatalogue.MaxScriptNumber) return null;
        var header = slot.Script != 0 && Script(slot.Script) is { Status: ScrScriptStatus.Found, Program: { } program } ? program.FileFlags : 0;
        return new(row.Type == TrapObjectType ? Arcanum.Simulation.Traps.TrapCarrier.TrapObject : Arcanum.Simulation.Traps.TrapCarrier.TrappedObject,
            slot.Script, header, unchecked((int)slot.Counters), unchecked((int)(Number(row, ObjectFlagsSlot) ?? 0)));
    }

    /// <summary>ARC-WORLD-110: the row's trap state now (<see cref="GameSessionOwner.QueryTrap"/> over <see cref="TrapBaseline"/>), or
    /// null without a baseline.</summary>
    public SessionTrapState? TrapState(AreaObjectRecord row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var entity = EntityId(row);
        return TrapSlot(row, entity) is { } slot ? TrapStateOf(row, entity, slot) : null;
    }

    // The trap state over the written slot; without a recorded trap state the baseline alone (no session call).
    private SessionTrapState? TrapStateOf(AreaObjectRecord row, string entity, ScrSlot slot)
    {
        if (Baseline(row, slot) is not { } baseline) return null;
        var map = new SessionMapId(row.Key.RuntimeMap);
        if (_session.QueryMapChange(map, MapChangeKey.ForEntity(entity, GameSessionOwner.TrapStateProperty)) is null)
            return new(Arcanum.Simulation.Traps.TrapRules.Classify(baseline.Script, baseline.HeaderFlags), baseline.Script, baseline.ObjectFlags, false);
        return _session.QueryTrap(new(map, entity), baseline);
    }

    private const int TrapObjectType = 17, ObjectFlagsSlot = 18;

    /// <summary>
    /// ARC-COMBAT-011: whether the object's use script is a trap (0x4BBDD0, ledger OD6): the script of its point-1 slot as the
    /// session holds it, when it is not 0 and its file's header flags carry 0x1 (non-magical) or 0x2 (magical); a script the
    /// content does not hold or cannot read is none, as the original's header read fails. Since ARC-WORLD-110 a trap the trap state
    /// removed is none. Null without script content (unknown).
    /// </summary>
    public bool? IsTrap(AreaObjectRecord row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (_content is null) return null;
        // A stored number outside the catalogue's range names no script the content holds, so it is no trap, like a script the
        // original cannot load.
        return TrapState(row) is { Trapped: true };
    }

    public ScrScriptLookup Script(int number) => AreaScriptHost.Lookup(_content, number);
    public ScrTrapCheck CheckTrapBeforeUse(ScrObjectRef triggerer, ScrObjectRef attachee) => ScrTrapCheck.NoTrap;
    /// <summary>ARC-SCRIPT-3565 (E3, 0x441980): a trap object of the shown map, by its object type alone (17): one whose script becomes 0 is destroyed instead of the slot's writeback.</summary>
    public bool IsTrapObject(ScrObjectRef attachee) => ShownTrapObject(attachee);

    /// <summary>Map-change keys of a tile or sector script's slot, on its sector: <c>tile.N.script</c>, <c>tile.N.lf</c>,
    /// <c>tile.N.counters</c> for the tile index N, <c>sector.script</c>, <c>sector.lf</c>, <c>sector.counters</c>.</summary>
    public static string PlacedProperty(MapPlacedScript placed, string part)
    {
        ArgumentNullException.ThrowIfNull(placed);
        return placed.Trigger == MapTransitionTrigger.TileEntry ? $"tile.{placed.Tile}.{part}" : $"sector.{part}";
    }

    public const string PlacedScriptPart = "script", PlacedLocalFlagsPart = "lf", PlacedCountersPart = "counters";

    /// <summary>A tile or sector script's slot now: the sector file's attachment, overridden by the session's map changes on
    /// its sector (<see cref="PlacedProperty"/>) of the shown map.</summary>
    public ScrSlot PlacedSlot(MapPlacedScript placed)
    {
        ArgumentNullException.ThrowIfNull(placed);
        long? Read(string part) => _session.QueryMapChange(new SessionMapId(_shownMap), MapChangeKey.ForSector(placed.Sector.Id, PlacedProperty(placed, part)));
        return new(Read(PlacedScriptPart) is { } script ? checked((int)script) : placed.Script,
            Read(PlacedLocalFlagsPart) is { } flags ? checked((uint)flags) : placed.LocalFlags,
            Read(PlacedCountersPart) is { } counters ? checked((uint)counters) : placed.Counters);
    }

    /// <summary>ARC-SCRIPT-2198: whether <see cref="WriteObjectSlot(ScrWriteback)"/> can store the slot (an object of the shown map with the loaded element at a point kept as map changes), a pure lookup.</summary>
    internal bool CanWriteObjectSlot(ScrWriteback writeback) => writeback is { Source: ScrSource.Object, Attachee: { } attachee }
        && (IsPrototypeItem(attachee) ? KeptAsMapChanges(writeback.Point) : Row(attachee) is { } row && KeepsSlot(row, writeback.Point) && WriteBaseline(row, attachee.Code, writeback.Point) is not null);

    /// <summary>ARC-SCRIPT-2198: stores the slot of another object a talk run wrote (change script, a call-ex callee's result) as map changes, as a use run does.</summary>
    internal bool WriteObjectSlot(ScrWriteback writeback) => CanWriteObjectSlot(writeback) && WriteObjectSlot(writeback, writeback.Attachee!.Value);

    /// <summary>ARC-WORLD-2382: whether <see cref="WriteUseSlot"/> can store the run's slot (a use slot of an object of the shown map that has the loaded element), a pure lookup the talk host asks before anything applies.</summary>
    internal bool CanWriteUseSlot(ScrWriteback writeback) => writeback is { Source: ScrSource.Object, Point: ScrPoint.Use, Attachee: { } attachee }
        && Row(attachee) is { } row && LoadedOrPlaced(row, attachee.Code, ScrPoint.Use) is not null;

    /// <summary>ARC-WORLD-2382 (point 1, 0x447282): the use-slot write a deferred call's dialog action makes (the speaker's local flags and counters), as map changes of the shown map's object, as a tile run's writes are.</summary>
    internal bool WriteUseSlot(ScrWriteback writeback) => CanWriteUseSlot(writeback) && WriteObjectSlot(writeback, writeback.Attachee!.Value);

    private bool WriteObjectSlot(ScrWriteback writeback, ScrObjectRef attachee) =>
        writeback.Attachee == attachee && IsPrototypeItem(attachee) ? WritePrototypeItemSlot(writeback, attachee)
        // ARC-SCRIPT-3717: a map item's wield-on slot the session already keeps takes the write there.
        : writeback.Attachee == attachee && writeback.Source == ScrSource.Object && Row(attachee) is { } row && IsMapItemWieldSlot(row, writeback.Point) && _session.QueryItemScriptSlot(attachee.Code, writeback.Point) is not null
            ? _session.StoreItemScriptSlot(_session.Version, new(attachee.Code, writeback.Point, writeback.Slot.Script, writeback.Slot.LocalFlags, writeback.Slot.Counters)).Disposition != GameSessionDisposition.Rejected
        : writeback.Attachee == attachee && ObjectSlotEdits(writeback) is { } edits && _session.ApplyChanges(_session.Version, null, edits).Disposition != GameSessionDisposition.Rejected;

    // ARC-SCRIPT-1594 (VT8): the slot a run left on a made or kit item is the session's (the item owns no row, so no map change keeps it); an item the run destroyed keeps none.
    private bool WritePrototypeItemSlot(ScrWriteback writeback, ScrObjectRef item) =>
        !KeptAsMapChanges(writeback.Point) ? false
        : _session.IsItemDestroyed(item.Code) ? true
        : _session.StoreItemScriptSlot(_session.Version, new(item.Code, writeback.Point, writeback.Slot.Script, writeback.Slot.LocalFlags, writeback.Slot.Counters)).Disposition != GameSessionDisposition.Rejected;

    // The map changes that keep a slot write of an object: the loaded element's three parts, each cleared where it is back at its loaded value (ARC-DEV-096: where the object's record sits, which may be another map than the attachee's). Null for a write the
    // host does not keep (no row, a point outside the kept ones, no loaded element).
    private MapChangeEdit[]? ObjectSlotEdits(ScrWriteback writeback)
    {
        if (writeback.Source != ScrSource.Object || writeback.Attachee is not { } attachee
            || Row(attachee) is not { } row || !KeepsSlot(row, writeback.Point) || WriteBaseline(row, attachee.Code, writeback.Point) is not { } loaded) return null;
        return SlotEdits(attachee, writeback.Point, writeback.Slot, loaded);
    }

    private MapChangeEdit[] SlotEdits(ScrObjectRef attachee, int point, ScrSlot slot, ScrSlot loaded)
    {
        var map = new SessionMapId(StateMap(attachee));
        MapChangeEdit Edit(string property, long value, long baseline)
        {
            var key = MapChangeKey.ForEntity(attachee.Code, property);
            return value == baseline ? new(_session.QueryObjectRecordMap(key) ?? map, key, null) : new(map, key, value);
        }
        return
        [
            Edit(SlotProperty(point, ScriptPart), slot.Script, loaded.Script),
            Edit(SlotProperty(point, LocalFlagsPart), slot.LocalFlags, loaded.LocalFlags),
            Edit(SlotProperty(point, CountersPart), slot.Counters, loaded.Counters),
        ];
    }

    /// <summary>
    /// ARC-SCRIPT-2432 (IV40): the map changes of a change script (99) of a critter of the shown map, for the session's item set, which applies them in its own revision: the same edits a use run writes (<see cref="WriteObjectSlot"/>); null for any
    /// other object (a scenery, a container, an item, the hero) (a critter with no loaded element at the point gets it made, ARC-SCRIPT-3626).
    /// </summary>
    public IReadOnlyList<MapChangeEdit>? PlanCritterSlot(ScrWriteback writeback) =>
        writeback.Attachee is { } attachee && Row(attachee) is { Type: NpcType } ? ObjectSlotEdits(writeback) : null;

    /// <summary>ARC-SCRIPT-2432 (IV40): whether the object is a critter the host holds a row for (its attachment slots are kept as map changes, <see cref="Slot"/>).</summary>
    public bool IsCritterRow(ScrObjectRef obj) => Row(obj) is { Type: NpcType };

    private bool WritePlacedSlot(ScrWriteback writeback, MapPlacedScript placed, ScrSource source)
    {
        if (writeback.Source != source || writeback.Attachee is not null || writeback.Point != ScrPoint.Use) return false;
        var map = new SessionMapId(_shownMap);
        MapChangeEdit Edit(string part, long value, long baseline) =>
            new(map, MapChangeKey.ForSector(placed.Sector.Id, PlacedProperty(placed, part)), value == baseline ? null : value);
        var result = _session.ApplyChanges(_session.Version, null,
        [
            Edit(PlacedScriptPart, writeback.Slot.Script, placed.Script),
            Edit(PlacedLocalFlagsPart, writeback.Slot.LocalFlags, placed.LocalFlags),
            Edit(PlacedCountersPart, writeback.Slot.Counters, placed.Counters),
        ]);
        return result.Disposition != GameSessionDisposition.Rejected;
    }
}
