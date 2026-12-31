using Arcanum.Simulation;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;

namespace Arcanum.Session;

/// <summary>
/// ARC-DEV-352 (E1-b): what the cast host needs of an object prototype to summon it and to answer for the object it made: the object type (3 a scenery), the object flags (<c>OF_NO_BLOCK</c> 0x400,
/// <c>OF_CLICK_THROUGH</c>, <c>OF_INVULNERABLE</c> and the rest, as the prototype file holds them), the scenery flags (<c>OSCF_IS_FIRE</c> 0x10) and the hit points the object answers with (the viewer
/// does not read them and leaves 1: a damage reads the object's own, through <see cref="ISpellCastMap.ObjectCombat"/> and <see cref="ISpellCastMap.DamageObject(string, AttackDamage)"/>). The session reads no game data: the host reads them from the module's prototype file (<see cref="SessionSpellCaster.SummonPrototypes"/>).
/// </summary>
public sealed record SessionSummonPrototype(int Type, int ObjectFlags, int SceneryFlags = 0, int HitPoints = 1);

/// <summary>
/// ARC-DEV-352 (E1-b of the missing-systems plan; ARC-RES-101, ledger SUM1–SUM16): the Summon component (type 18, ProcFunc 0x452830, effect 0x450C40) for the objects it makes that are not
/// critters, and the eye-candy callbacks the summoning records wait for (EC11, EC14). Fireflash (spell 22) makes the flash (basic prototype 4050) on an empty strike tile and its CALLBACK line destroys it
/// after the eye candy's action frame; Wall of Fire (spell 21) makes five pieces (basic prototype 4031) along the wall line and its END_CALLBACK line destroys all of them. The run keeps its summoned list as
/// the created objects that name it (<see cref="SessionCreatedObject.Run"/>, newest first, SUM7); a freed run's slot lets go of the list (<see cref="GameSessionOwner"/>'s commit). <b>Not ready:</b> a dispel
/// of a summoned scenery, the network paths. ARC-MAGIC-053 (E1-e) adds the critter half (an NPC prototype or the list pick, the flags the effect writes, the follower's join through the records' own ObjFlag line).
/// </summary>
public sealed partial class SessionSpellCaster
{
    /// <summary>SC7: the <c>Proto:</c> number is a basic prototype number; the object is made from the prototype file at the number + 20.</summary>
    public const int PrototypeFileOffset = 20;

    /// <summary>The object type of a scenery.</summary>
    public const int SceneryObjectType = SpellTargetObject.Scenery;

    /// <summary>ARC-MAGIC-053: the object type of a critter a summon makes (an NPC).</summary>
    public const int CritterObjectType = SpellTargetObject.Npc;

    /// <summary>The play flags of an EyeCandy component that call the run back (EC11): <c>callback</c> (0x8) and <c>end_callback</c> (0x10).</summary>
    public const uint PlayDestroy = 0x4, PlayCallback = 0x8, PlayEndCallback = 0x10;

    /// <summary>ARC-DEV-352: the facts of a prototype by its file number (null: the prototype does not read). Null: nothing is summoned and created objects are no map objects of this host.</summary>
    public Func<int, SessionSummonPrototype?>? SummonPrototypes { get; set; }

    /// <summary>ARC-DEV-352: the map this host casts on, where a summon creates its object and whose created objects are map objects here (null: none).</summary>
    public SessionMapId? SummonMap { get; set; }

    /// <summary>
    /// ARC-DEV-352 (EC9, EC11, EC14): whether the eye-candy entry of an index plays as a goal of its own (an animating entry with art and a foreground or underlay part, 0x4CD49D): played with a callback flag
    /// the run waits for the animation, which calls it back (<see cref="EyeCandyCallback"/>); not played the callback runs at once (the END callback for <c>end_callback</c>). Null: the callbacks are not
    /// ready (the run does not wait and no callback runs), as before this slice.
    /// </summary>
    public Func<int, bool>? EyeCandyPlays { get; set; }

    // SUM1: the context's "summoned" slot, which the records' Tgt_Summoned lines re-aim to; reset once per action, not per entry (a refused entry re-aims to the previous entry's object).
    private string? _lastSummoned;

    /// <summary>
    /// ARC-MAGIC-053 (E1-e): told the entity of each critter a Summon made, right after it exists and before the record's next component (the records' <c>Tgt_Summoned</c> lines act on it): the host hands the shown map's created
    /// critters to the resolver and the AI host, queues its inventory and its tile notification (the creation finish 0x442260 ends with the location notification, mode 2, for a type 15 or 16 object, TG9). Null: none of it.
    /// </summary>
    public Action<string>? CritterSummoned { get; set; }

    /// <summary>
    /// ARC-DEV-352 (SUM1–SUM4, SUM9) and ARC-MAGIC-053 (SUM5, SUM6): the Summon component on one list entry. Only a tile entry is summoned on (an object entry has no tile, TA9); the component's own area test (the gate) has already
    /// refused a tile that is not empty (<c>Tgt_Tile_Empty</c>: Fireflash) or holds a blocking immobile (<c>Tgt_Tile_Empty_Immobiles</c>: Wall of Fire). The prototype is the component's <c>Proto:</c>, else the pick of its
    /// <c>List:</c> (<see cref="SummonLists.Pick"/>, drawn for each entry). The object is made from the prototype file prototype + 20 at the entry's tile with no offset, marked summoned (0x4000) with the run's parent as its
    /// summoner and the run as its owner, and becomes the last summoned. A scenery is made by <see cref="GameSessionOwner.CreateObject"/>; a critter (an NPC prototype) by <see cref="GameSessionOwner.CreateSummonedCritter"/>
    /// (written <c>OF_DONTDRAW</c> and <c>OCF2_NO_PICKPOCKET</c>) and told to <see cref="CritterSummoned"/>. A prototype of any other type, a component with a <c>Clear_Faction:</c> or a <c>Palette:</c> on a critter (no installed record has
    /// either, SC12; the faction and palette changes are not built) or a list outside the table is not ready (false). A creation the session refuses is logged (<see cref="SpellCastEventKind.SummonRefused"/>; the original
    /// exits, an unreachable bug, SUM2).
    /// </summary>
    [OriginalFunction(0x452830, OriginalFunctionScope.Partial)]
    private bool SummonComponent(SpellRun run, SessionSpellComponent component, SpellRunTarget target)
    {
        if (component.Summon is not { } data) return false;
        if (target.Object is not null || target.Tile.IsNone) return true;
        if (SummonMap is not { } map) return false;
        // SUM6: the component's own prototype, else the list pick (the original builds the request for each entry that passed the area test, so each entry draws).
        var prototype = data.Prototype;
        if (prototype <= 0)
        {
            if (!SummonLists.Exists(data.List)) return false;
            prototype = SummonLists.Pick(data.List, run.Parent?.Aptitude ?? 0, (low, high) => Rolls.Roll(SpellRollPurpose.SummonPick, low, high)) ?? 0;
        }
        if (prototype <= 0 || prototype > SessionCreatedObject.MaxPrototype - PrototypeFileOffset) return false;
        var file = prototype + PrototypeFileOffset;
        if (SummonPrototypes?.Invoke(file) is not { Type: SceneryObjectType or CritterObjectType } facts) return false;
        var critter = facts.Type == CritterObjectType;
        if (critter && (data.ClearFaction != 0 || data.Palette != 0)) return false;
        if (target.Tile.X > int.MaxValue || target.Tile.Y > int.MaxValue) { _log.Add(new(SpellCastEventKind.SummonRefused, run.Id, file, null, (int)GameSessionFailure.InvalidCreatedObject)); return true; }
        var cell = new CellCoord((int)target.Tile.X, (int)target.Tile.Y);
        var made = critter ? _owner.CreateSummonedCritter(_owner.Version, file, map, cell, run.Parent?.Id, run.Id)
            : _owner.CreateObject(_owner.Version, SessionCreatedKind.Scenery, file, map, cell, 0, 0, SessionCreatedObject.SummonedFlag, run.Parent?.Id, run.Id);
        if (made.Object is not { } summoned) { _log.Add(new(SpellCastEventKind.SummonRefused, run.Id, file, null, (int)made.Failure)); return true; }
        _lastSummoned = summoned.Entity;
        _log.Add(new(SpellCastEventKind.Summoned, run.Id, file, summoned.Entity));
        if (critter) CritterSummoned?.Invoke(summoned.Entity);
        return true;
    }

    // SUM7 / TA10: the run's summoned list, newest first (head insertion), the objects of this host's map that are still there.
    private IReadOnlyList<SpellTargetObject> SummonedOf(SpellRun run)
    {
        if (SummonMap is not { } map) return [];
        var made = _owner.QueryCreatedObjects(map);
        var list = new List<SpellTargetObject>();
        for (var i = made.Count - 1; i >= 0; i--)
            if (made[i].Run == run.Id && _map.Object(made[i].Entity) is { } summoned) list.Add(summoned);
        return list;
    }

    /// <summary>the object the hover of maintain slot <paramref name="slot"/> marks on the map (<see cref="MaintainBarRules.MarkedObject"/>); null for a slot that shows no run.</summary>
    public string? MaintainedObject(int slot) =>
        MaintainBarRules.Hovered(_owner.QueryMaintainBar(), slot) is { } id && _owner.QuerySpellRuns()[id] is { } run
            ? MaintainBarRules.MarkedObject(run, SummonedOf(run).FirstOrDefault()?.Id) : null;

    private SpellTargetObject? LastSummoned => _lastSummoned is { } entity ? _map.Object(entity) : null;

    /// <summary>
    /// ARC-DEV-352 (DS2, SUM8): a Destroy component on a summoned object this session created: the object goes (one revision) and the runs hear of it after the outer action (0x459740). False when the
    /// session refuses (the caller logs the component as not done).
    /// </summary>
    private bool DestroyCreated(SpellRun run, string entity) => DestroyCreated(run.Id, entity);

    private bool DestroyCreated(int run, string entity)
    {
        // ARC-WORLD-2503: the critter's items drop where it stands now (its live cell, read from the shown map, so only for a critter of the summon's map), not where it was made; a cell out of range is refused by the drop's own test.
        var live = SummonMap is { } shown && _owner.QueryCreatedObject(entity) is { } made && made.Map == shown && _map.Object(entity) is { Location: { IsNone: false } at }
            ? new CellCoord(unchecked((int)at.X), unchecked((int)at.Y)) : (CellCoord?)null;
        // ARC-SCRIPT-2903 (IE3): the critter's dropped items run their remove-item scripts (28) through the viewer's item script host; one that cannot run refuses the destroy (the component is logged as not done).
        var destroyed = _owner.DestroyCreatedObject(_owner.Version, entity, live, ItemScripts?.Invoke());
        if (destroyed.Disposition == GameSessionDisposition.NoChange) return true;
        if (destroyed.Disposition != GameSessionDisposition.Changed) return false;
        foreach (var message in destroyed.Messages) _log.Add(new(SpellCastEventKind.ItemScriptLine, run, message.Kind, entity, message.Script) { Text = message.Text });
        _goneObjects.Add((SessionSpellRunActionKind.ObjectGone, entity, run, _owner.SpellRunStarts));
        _log.Add(new(SpellCastEventKind.SummonDestroyed, run, destroyed.Object?.Prototype ?? 0, entity));
        return true;
    }

    // EC11: an Add played with a callback flag makes the run wait for the animation; one that does not play calls back at once (the END callback for end_callback alone). Without the host's answer
    // the callbacks are not ready.
    private SpellComponentOutcome EyeCandyOutcome(int index, uint play)
    {
        if ((play & (PlayCallback | PlayEndCallback)) == 0 || EyeCandyPlays is not { } plays) return SpellComponentOutcome.None;
        return plays(index) ? new(CallbackPending: true) : new(CallbackNow: true, EndCallback: (play & PlayCallback) == 0);
    }

    /// <summary>
    /// ARC-DEV-352 (EC11, EC14): the animation of an eye candy played with a callback flag reached its callback: <paramref name="phase"/> 3 is the action frame of goals 47/48 (the run's CALLBACK action),
    /// 4 the end of goals 58/59 (its END_CALLBACK action). Also the host's answer for an add it could not play after all (no free place, a duplicate, a full goal table): the callback runs at once.
    /// The run <paramref name="run"/> is acted on only while its record has components there and it stands where that callback can come (BEGIN or MAINTAIN for 3, END for 4); otherwise nothing (a run already gone).
    /// A callback of an overlay run whose spell run was freed is dropped by the overlay host before it gets here (a run that took the slot is not called).
    /// </summary>
    public SessionSpellRunResult? EyeCandyCallback(int run, int phase)
    {
        if (phase is not (3 or 4) || _owner.QuerySpellRuns()[run] is not { } live) return null;
        var action = phase == 3 ? SpellRunAction.Callback : SpellRunAction.EndCallback;
        if (_records(live.Spell) is not { } record || !record.Of(action).Any()) return null;
        if (phase == 3 ? live.Action is not (SpellRunAction.Begin or SpellRunAction.Maintain) : live.Action != SpellRunAction.End) return null;
        return Act(new(phase == 3 ? SessionSpellRunActionKind.Callback : SessionSpellRunActionKind.EndCallback, run));
    }

    /// <summary>
    /// ARC-DEV-352: the callback a run can only be waiting for, or null: an END with END_CALLBACK components (an END whose callback is not pending frees the run), or a BEGIN processed with CALLBACK components
    /// and neither maintenance nor duration (such a run otherwise ends at its BEGIN). The viewer calls such a run back at once when no overlay run will (the goal that would was given up with its map or window,
    /// or cut from a save: the overlay runs are not saved), so a flash never outlives its run.
    /// </summary>
    public int? AwaitedCallback(int run)
    {
        if (_owner.QuerySpellRuns()[run] is not { } live || _records(live.Spell) is not { } record) return null;
        if (live.Action == SpellRunAction.End && record.Of(SpellRunAction.EndCallback).Any()) return 4;
        if (live.Action == SpellRunAction.Begin && (live.Flags & SpellRunFlags.Processed) != 0 && record.Run.MaintainPeriod <= 0 && record.Run.Duration.None
            && record.Of(SpellRunAction.Callback).Any()) return 3;
        return null;
    }

    /// <summary>
    /// ARC-DEV-352 (GT94, SUM4): the burn's bonus for a source (a summoned fire's summoner): its stat 16 (magick/tech aptitude, F1-low) × 5 / 100 − 1 when that stat is positive, else 0.
    /// </summary>
    public int BurnBonus(string? source)
    {
        if (source is null || RunObject(source) is not { } who || Stat(who, 16) is not { } stat || stat <= 0) return 0;
        return stat * 5 / 100 - 1;
    }

    // GT94: a burn with a source spares the source and an NPC whose leader chain reaches a PC source (0x45DDA0).
    private bool BurnSpares(string victim, string? source) =>
        source is not null && (victim == source || source == Hero && _map.Object(victim)?.PcLeader == source);

    /// <summary>
    /// ARC-DEV-352 (E1-b): the created objects of the summon map as objects of the map the run rules ask: their type, flags and hit points from their prototype, the spell flags they were made with,
    /// at their tile; listed before the map's own objects on a tile (they entered their sector last). The rest of the map is <paramref name="map"/>'s.
    /// </summary>
    private sealed class CreatedCastMap(ISpellCastMap map, SessionSpellCaster host) : ISpellCastMap
    {
        private SpellTargetObject? Of(SessionCreatedObject made) =>
            made.Kind == SessionCreatedKind.Scenery && host.SummonPrototypes?.Invoke(made.Prototype) is { } facts
                ? new(made.Entity, facts.Type, new((uint)made.Cell.X, (uint)made.Cell.Y), ObjectFlags(made, facts), unchecked((int)made.SpellFlags), HitPoints: facts.HitPoints)
                : null;

        // ARC-TECHNOLOGY-5471 (0x4BC090, 0x4F2D20, ledger LT6): the spotted mark of a laid trap marker clears its prototype's don't-draw flag, so an area reaches it; one a damage destroyed is a destroyed object until its record goes.
        // ARC-MAGIC-5489 (0x43F1C0, ledger CPB3): a scenery a damage broke is invulnerable.
        private int ObjectFlags(SessionCreatedObject made, SessionSummonPrototype facts) =>
            facts.Type != Arcanum.Simulation.Traps.TrapDeviceRules.ObjectTypeTrap
                ? host._owner.QueryObjectCondition(made.Map, made.Entity, DamageableObjectKind.Scenery) == SessionObjectCondition.Busted ? facts.ObjectFlags | SpellTargetObject.Invulnerable : facts.ObjectFlags
            : (host._owner.TrapSpotRecorded(new(made.Map, made.Entity)) ? facts.ObjectFlags & ~SpellTargetObject.DontDraw : facts.ObjectFlags)
                | (host._owner.QueryObjectCondition(made.Map, made.Entity, DamageableObjectKind.Trap) == SessionObjectCondition.Destroyed ? SpellTargetObject.Destroyed : 0);

        // ARC-TECHNOLOGY-5471: a created scenery takes damage when the map names it as a damage target (a laid trap marker; ARC-MAGIC-5489: a scenery whose prototype reads); a critter's damage is its life's.
        private static bool Damageable(string id) => SessionCreatedObject.KindOf(id) is null or SessionCreatedKind.Scenery;

        private IEnumerable<SpellTargetObject> Here(Func<SpellTargetObject, bool> where, int typeMask)
        {
            if (host.SummonPrototypes is null || host.SummonMap is not { } shown) yield break;
            var made = host._owner.QueryCreatedObjects(shown);
            for (var i = made.Count - 1; i >= 0; i--)
                // ARC-MAGIC-5489: an area finds no piece that is gone; the run's own list (Object) still names it, so the spell's end destroys it.
                if (!host._owner.QueryCreatedPieceGone(made[i]) && Of(made[i]) is { } o && o.Type is >= 0 and < 32 && (typeMask & (1 << o.Type)) != 0 && where(o)) yield return o;
        }

        private static IReadOnlyList<SpellTargetObject> Join(IEnumerable<SpellTargetObject> created, IReadOnlyList<SpellTargetObject> rest)
        {
            var list = created.ToList();
            if (list.Count == 0) return rest;
            list.AddRange(rest);
            return list;
        }

        public SpellTargetObject? Object(string id)
        {
            // ARC-MAGIC-053: a created critter is a map NPC of the host (its row and live cell), not one of the created sceneries listed here.
            if (SessionCreatedObject.KindOf(id) is null or SessionCreatedKind.Critter) return map.Object(id);
            return host.SummonMap is { } shown && host._owner.QueryCreatedObject(id) is { } made && made.Map == shown ? Of(made) : null;
        }

        public IReadOnlyList<SpellTargetObject> ObjectsInSquare(SpellLocation centre, int radius, int typeMask) =>
            radius < 0 ? map.ObjectsInSquare(centre, radius, typeMask)
            : Join(Here(o => Math.Max(Math.Abs((long)o.Location.X - centre.X), Math.Abs((long)o.Location.Y - centre.Y)) <= radius, typeMask), map.ObjectsInSquare(centre, radius, typeMask));

        public IReadOnlyList<SpellTargetObject> ObjectsAt(SpellLocation tile, int typeMask) => Join(Here(o => o.Location == tile, typeMask), map.ObjectsAt(tile, typeMask));
        public bool TileBlocked(SpellLocation tile) => map.TileBlocked(tile);
        public string CastIdOfScriptEntity(string entity) => map.CastIdOfScriptEntity(entity);
        public bool PathExists(SpellTargetObject source, SpellLocation tile) => map.PathExists(source, tile);
        public int SectorKind(SpellLocation location) => map.SectorKind(location);
        public int Direction(SpellLocation from, SpellLocation to) => map.Direction(from, to);
        public IReadOnlyList<SpellTargetObject> Party(SpellTargetObject source) => map.Party(source);
        public SpellLineOfFire LineOfFire(SpellObjectFacts parent, SpellLocation tile) => map.LineOfFire(parent, tile);
        public SpellCastCritter? Critter(string entity) => map.Critter(entity);
        public CombatWeapon WieldedWeapon(string entity) => map.WieldedWeapon(entity);
        public IReadOnlyList<SpellAcidItem> WornItems(string entity) => map.WornItems(entity);
        public (Combatant Combatant, AttackTargetKind Kind)? ObjectCombat(string id) => Damageable(id) ? map.ObjectCombat(id) : null;
        public bool DamageObject(string id, AttackDamage damage) => Damageable(id) && map.DamageObject(id, damage);
        public bool DamageObject(string id, AttackDamage damage, string? attacker, string? source) => Damageable(id) && map.DamageObject(id, damage, attacker, source);
        public SpellOpenable? Openable(string id) => SessionCreatedObject.KindOf(id) is null ? map.Openable(id) : null;
        public int ObjectMagicResistance(string id) => Damageable(id) ? map.ObjectMagicResistance(id) : 0;
        public IReadOnlyDictionary<EquipmentSlot, SessionWearItem>? WornBySlot(string entity) => map.WornBySlot(entity);
        public IDropMap? DropMap => map.DropMap;
    }
}
