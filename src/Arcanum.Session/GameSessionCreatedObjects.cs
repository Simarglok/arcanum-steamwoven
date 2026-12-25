using Arcanum.Simulation;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;

namespace Arcanum.Session;

/// <summary>ARC-DEV-347 (E1-a): what a created object is. <see cref="Scenery"/> is a scenery object made from a prototype of object type 3 (a wall of fire's piece, a
/// flash's marker): it is drawn and picked as scenery. <see cref="EyeCandy"/> is an object made only to be seen (an effect's art): it is drawn and never picked. The exact kind of
/// each spell's creation is the research slice E1-r's (ledger rows), so the frame is generic by prototype.</summary>
public enum SessionCreatedKind { Scenery, EyeCandy, Critter }

/// <summary>
/// ARC-DEV-347 (E1-a, TM4): a scenery or eye-candy object the session created from a prototype on a map, a created object of the directory
/// (<c>scenery:n</c> or <c>eyecandy:n</c>; origins <see cref="SessionObjectOrigin.Scenery"/> and <see cref="SessionObjectOrigin.EyeCandy"/>): its prototype number (the host
/// reads the art and flags from the game's data by it), its map, its cell and pixel offsets, and the game time it was created. It is map-local state: it belongs to <see cref="Map"/>
/// ARC-RES-101 (SUM2, SUM4, SUM7): the object also keeps what a summon writes on its creation and a rebuild needs: the spell flags (<see cref="SpellFlags"/>), the summoner (<see cref="Summoner"/>, the entity
/// whose goal runs' source slot the summon writes; the fire wall's burn spares it and its followers; ARC-WORLD-1526: for a critter a monster generator made, which carries no spell flag, the generator object it is the copy of, whose fields are its row's template) and the spell run that owns it (<see cref="Run"/>, the run whose summoned list holds it). It has
/// no life of its own: it leaves only by a destroy (the record's own Destroy line at the callback or END, SUM-hand-off), singly or with its run's others in one step (<see cref="GameSessionOwner.DestroyCreatedObjects"/>).
/// It lies in the sector of its cell, so the open map lists it among its residents and the sector's fold reaches it; the other maps' objects stay in the save until their map opens
/// (nothing here reads the game's data). Saved (schema 85) and never given its number again.
/// </summary>
public sealed record SessionCreatedObject(string Entity, SessionCreatedKind Kind, int Prototype, SessionMapId Map, CellCoord Cell, int OffsetX, int OffsetY, long CreatedMs,
    uint SpellFlags = 0, string? Summoner = null, int? Run = null)
{
    /// <summary>The spell flag <c>OSF_SUMMONED</c> (field spell flags, bit 0x4000) the Summon component sets on every object it makes (ARC-RES-101, SUM2); the caller passes it in <see cref="SpellFlags"/>.</summary>
    public const uint SummonedFlag = 0x4000;
    /// <summary>The created objects the session holds at once (project bound; the original has none but the object table's).</summary>
    public const int MaxObjects = 4096;
    /// <summary>The highest prototype number a created object may name (a prototype file's number has six digits, the data reader's own bound).</summary>
    public const int MaxPrototype = 999_999;
    /// <summary>The largest pixel offset in either direction (a cell is under 100 pixels wide: a larger offset is another cell).</summary>
    public const int MaxOffset = 256;
    /// <summary>The entity prefix of a created scenery object.</summary>
    public const string SceneryPrefix = "scenery:";
    /// <summary>The entity prefix of a created eye-candy object.</summary>
    public const string EyeCandyPrefix = "eyecandy:";

    /// <summary>The entity prefix of a created critter (ARC-DEV-359, E1-c). It starts with the mobile map object's prefix <c>oid:</c> on purpose: every per-object state of the session (damage, the off
    /// and destroyed flags, a walking NPC's place, the effect list, the faction, the script attachments) is keyed by an <c>oid:</c> entity, so a created critter has all of it with no second vocabulary;
    /// the directory still reads its own origin (<see cref="SessionObjectOrigin.Critter"/>) from the longer prefix.</summary>
    public const string CritterPrefix = "oid:critter:";

    /// <summary>ARC-DEV-371 (PG1): the critter flag (field 218, bit 0x20000) the script action create object writes on a critter it made: an encounter creature, which the AI's tick destroys
    /// when it is left without a next tick outside a round (<c>SchedulerRules</c>, <c>IAiSchedulerWorld.IsEncounterCreature</c>). The action writes it on type 16 only, and on nothing else.</summary>
    public const int EncounterCritterFlag = 0x20000;

    /// <summary>The entity prefix of a kind.</summary>
    public static string PrefixOf(SessionCreatedKind kind) => kind switch { SessionCreatedKind.Scenery => SceneryPrefix, SessionCreatedKind.EyeCandy => EyeCandyPrefix, _ => CritterPrefix };

    /// <summary>The object's number in its entity, or null when the entity is not a created object's.</summary>
    public static int? Number(string? entity) => Number(entity, SceneryPrefix) ?? Number(entity, EyeCandyPrefix) ?? Number(entity, CritterPrefix);

    /// <summary>The number of a <paramref name="prefix"/> entity, or null.</summary>
    public static int? Number(string? entity, string prefix) =>
        entity is not null && entity.StartsWith(prefix, StringComparison.Ordinal) &&
        int.TryParse(entity.AsSpan(prefix.Length), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) &&
        n >= 1 && entity == prefix + n.ToString(System.Globalization.CultureInfo.InvariantCulture) ? n : null;

    /// <summary>The kind an entity names (null when it is no created object's).</summary>
    public static SessionCreatedKind? KindOf(string? entity) =>
        Number(entity, SceneryPrefix) is not null ? SessionCreatedKind.Scenery : Number(entity, EyeCandyPrefix) is not null ? SessionCreatedKind.EyeCandy
            : Number(entity, CritterPrefix) is not null ? SessionCreatedKind.Critter : null;
}

/// <summary>The outcome of <see cref="GameSessionOwner.CreateObject"/> and <see cref="GameSessionOwner.DestroyCreatedObject"/>: the object created or destroyed (Changed), or none
/// (Rejected, <see cref="Failure"/> says why; NoChange for a destroy of an object the session does not hold).</summary>
public sealed record SessionCreatedObjectResult(GameSessionDisposition Disposition, GameSessionFailure Failure, SessionCreatedObject? Object, GameSessionVersion Version)
{
    /// <summary>ARC-SCRIPT-2903: the lines the remove-item scripts (28) of the items a destroyed critter dropped printed, in order, for the host to show (empty for every other result).</summary>
    public IReadOnlyList<SessionScriptMessage> Messages { get; init; } = [];
}

/// <summary>The outcome of <see cref="GameSessionOwner.DestroyCreatedObjects"/>: the objects destroyed.</summary>
public sealed record SessionCreatedObjectsResult(GameSessionDisposition Disposition, GameSessionFailure Failure, IReadOnlyList<SessionCreatedObject> Objects, GameSessionVersion Version)
{
    /// <summary>ARC-SCRIPT-2903: as <see cref="SessionCreatedObjectResult.Messages"/>, over all the critters destroyed.</summary>
    public IReadOnlyList<SessionScriptMessage> Messages { get; init; } = [];
}

public sealed partial class GameSessionOwner
{
    /// <summary>
    /// ARC-DEV-347 (E1-a): why <see cref="CreateObject"/> would refuse a creation before any effect (an invalid kind, prototype, map, cell or offset, or the bound of
    /// <see cref="SessionCreatedObject.MaxObjects"/>, or the numbers running out), or null when it would not. The host checks a run's creations with it before it applies anything.
    /// </summary>
    public GameSessionFailure? QueryCreateObjectRefusal(SessionCreatedKind kind, int prototype, SessionMapId map, CellCoord cell, int offsetX = 0, int offsetY = 0, string? summoner = null, int? run = null,
        int count = 1)
    {
        ThrowIfDisposed();
        return CreateObjectRefusal(kind, prototype, map, cell, offsetX, offsetY, summoner, run, count);
    }

    private GameSessionFailure? CreateObjectRefusal(SessionCreatedKind kind, int prototype, SessionMapId map, CellCoord cell, int offsetX, int offsetY, string? summoner = null, int? run = null, int count = 1)
    {
        if (summoner is not null && (!SessionValidation.Entity(summoner) || summoner == SessionEventKinds.AbsentRole) || run is < 0) return GameSessionFailure.InvalidCreatedObject;
        if (!Enum.IsDefined(kind) || prototype is < 1 or > SessionCreatedObject.MaxPrototype || !SessionValidation.Map(map) || !DropCellFits(cell) ||
            Math.Abs((long)offsetX) > SessionCreatedObject.MaxOffset || Math.Abs((long)offsetY) > SessionCreatedObject.MaxOffset)
            return GameSessionFailure.InvalidCreatedObject;
        if (count < 1 || _inventory.Objects.Created.Count + (long)count > SessionCreatedObject.MaxObjects || NextObjectEntity(CreatedOrigin(kind)) is null) return GameSessionFailure.BudgetExceeded;
        return null;
    }

    private static SessionObjectOrigin CreatedOrigin(SessionCreatedKind kind) => kind switch { SessionCreatedKind.Scenery => SessionObjectOrigin.Scenery, SessionCreatedKind.EyeCandy => SessionObjectOrigin.EyeCandy, _ => SessionObjectOrigin.Critter };

    /// <summary>
    /// ARC-DEV-347 (E1-a, TM4, GR4): creates a scenery or eye-candy object by <paramref name="prototype"/> on <paramref name="map"/> at <paramref name="cell"/> with the pixel offsets from
    /// the tile's centre, and returns it (the one create path of these kinds, <see cref="SessionObjectOrigin.Scenery"/> and <see cref="SessionObjectOrigin.EyeCandy"/>; the id is the
    /// next number of the shared counter, never given again). The map need not be the open one: the object is map-local and waits for its map. One revision. The session reads no game
    /// data, so the prototype is the host's to have checked (the host reads its art, type and flags when it draws it). Refused before any effect: the version, an invalid input,
    /// <see cref="SessionCreatedObject.MaxObjects"/>, the numbers running out, the revision bound.
    /// </summary>
    public SessionCreatedObjectResult CreateObject(GameSessionVersion expected, SessionCreatedKind kind, int prototype, SessionMapId map, CellCoord cell, int offsetX = 0, int offsetY = 0,
        uint spellFlags = 0, string? summoner = null, int? run = null)
    {
        ThrowIfDisposed();
        SessionCreatedObjectResult Reject(GameSessionFailure failure) => new(GameSessionDisposition.Rejected, failure, null, new(_identity, _revision));
        if (CreateObjectRefusal(kind, prototype, map, cell, offsetX, offsetY, summoner, run) is { } refused) return Reject(refused);
        if (!IsCurrent(expected)) return Reject(GameSessionFailure.StaleVersion);
        if (_revision == long.MaxValue) return Reject(GameSessionFailure.RevisionExhausted);
        var made = CreateCreatedObject(kind, prototype, map, cell, offsetX, offsetY, _clock.QueryClockSnapshot().GameTimestampMs, spellFlags, summoner, run);
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, made, new(_identity, _revision));
    }

    /// <summary>ARC-DEV-371: why <see cref="CreateCritterNear"/> would refuse <paramref name="count"/> creations before any draw (the checks of <see cref="QueryCreateObjectRefusal"/> and the bound of critters with
    /// written flags, which the encounter flag each one carries counts against), or null when it would not; the host checks a whole run with it before it applies anything.</summary>
    public GameSessionFailure? QueryCreateCritterRefusal(int prototype, SessionMapId map, CellCoord near, int count = 1)
    {
        ThrowIfDisposed();
        return CreateCritterRefusal(prototype, map, near, count);
    }

    private GameSessionFailure? CreateCritterRefusal(int prototype, SessionMapId map, CellCoord near, int count, string? summoner = null, int? run = null) =>
        CreateObjectRefusal(SessionCreatedKind.Critter, prototype, map, near, 0, 0, summoner, run, count)
        ?? (count < 1 || (long)_objectFlags.Count + count > MaxObjectFlagCritters ? GameSessionFailure.BudgetExceeded : null);

    /// <summary>ARC-MAGIC-053 (E1-e, SUM5): the object flag <c>OF_DONTDRAW</c> (0x100) and the critter flags 2 bit <c>OCF2_NO_PICKPOCKET</c> (0x80) the summon effect writes on every NPC it makes (0x450C40: 0x43D0E0 with 0x100, field 0xDB |= 0x80).</summary>
    public const int SummonedDontDrawFlag = 0x100, SummonedNoPickpocketFlag2 = 0x80;

    /// <summary>
    /// ARC-MAGIC-053 (E1-e of the missing-systems plan; ARC-RES-101, ledger SUM2, SUM3, SUM5): the Summon component's creation of a critter (0x450C40 for a type 16 object) at <paramref name="cell"/> exactly (the entry's tile: the
    /// summon places nothing near it) from the prototype file <paramref name="prototype"/>: an <c>oid:critter:n</c> (<see cref="SessionCreatedKind.Critter"/>) marked summoned (spell flag 0x4000, the one
    /// <see cref="SessionCreatedObject.SpellFlags"/> keeps and the written spell flags too, so the flag tests and the cast host read it), with the run that made it and its summoner, and written the flags the NPC branch of the
    /// effect sets: the object flag <c>OF_DONTDRAW</c> (the records' CALLBACK line clears it when the summoning animation reaches its callback frame) and <c>OCF2_NO_PICKPOCKET</c>; all in one revision. It does not
    /// carry the encounter flag (the script action's, 0x20000, is not the summon's). The session reads no game data, so the prototype being a critter is the host's to have checked. Refused before any effect: an invalid
    /// input, the bounds of <see cref="SessionCreatedObject.MaxObjects"/> and of the critters with written flags, the version, a tile outside the ground store's range, the revision bound, the map-change budget.
    /// ARC-MAGIC-5751 (SUM23, SO13): a hero summoner's alignment as the stat getter gives it (<see cref="QueryHeroScriptStat"/>, effects included) is written once as the critter's base stat 19
    /// (<see cref="SessionCritterIndexedWrites"/>, saved), so neither a later change of the hero's nor a load moves it.
    /// </summary>
    [OriginalFunction(0x450C40, OriginalFunctionScope.Partial)]
    public SessionCreatedObjectResult CreateSummonedCritter(GameSessionVersion expected, int prototype, SessionMapId map, CellCoord cell, string? summoner, int? run)
    {
        ThrowIfDisposed();
        SessionCreatedObjectResult Reject(GameSessionFailure failure) => new(GameSessionDisposition.Rejected, failure, null, new(_identity, _revision));
        if (CreateCritterRefusal(prototype, map, cell, 1, summoner, run) is { } refused) return Reject(refused);
        if (!IsCurrent(expected)) return Reject(GameSessionFailure.StaleVersion);
        if (_revision == long.MaxValue) return Reject(GameSessionFailure.RevisionExhausted);
        var critter = NextObjectEntity(SessionObjectOrigin.Critter)!;
        var alignment = summoner == SessionSpellCaster.Hero && QueryHeroScriptStat(ScriptStatAlignment) is { } effective
            ? EffectiveChanges([new(map, MapChangeKey.ForEntity(critter, SessionCritterIndexedWrites.StatProperty(ScriptStatAlignment)), effective)]) : [];
        if (!ChangesFit(alignment)) return Reject(GameSessionFailure.BudgetExceeded);
        var made = CreateCreatedObject(SessionCreatedKind.Critter, prototype, map, cell, 0, 0, _clock.QueryClockSnapshot().GameTimestampMs, SessionCreatedObject.SummonedFlag, summoner, run);
        System.Diagnostics.Debug.Assert(made.Entity == critter, "the predicted entity is the allocated one");
        foreach (var change in alignment) _maps.Set(change.Map, change.Key, change.Value!.Value);
        PutObjectFlags(made.Entity, new SessionObjectFlags(unchecked((int)SessionCreatedObject.SummonedFlag), 0, 0, 0, ObjectSet: SummonedDontDrawFlag, Critter2Set: SummonedNoPickpocketFlag2));
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, made, new(_identity, _revision));
    }

    /// <summary>
    /// ARC-DEV-371 (E1-c3, ledger PG1, PG2, PG12): a script's create object (action 52, 0x447220 case 0x34) of a critter prototype next to the object on <paramref name="near"/>: the tile is the action's
    /// (up to ten tries of a distance 1..3 and a direction over the host's <paramref name="dropMap"/>, <see cref="DropPlacementRules.PlaceCreated"/>, drawn from the session's generator, the same tile
    /// search a created item's), the critter an <c>oid:critter:n</c> (<see cref="SessionCreatedKind.Critter"/>) with the critter flag 0x20000 written on it
    /// (<see cref="SessionCreatedObject.EncounterCritterFlag"/>, the only thing the action adds to a created type 16 object), both in one revision. <paramref name="prototype"/> is the prototype file's number
    /// (the script's number + 20). The session reads no game data, so the prototype being a critter is the host's to have checked (<see cref="Arcanum.Data.Objects.CreatedObjectRows"/>). Refused before any effect: an
    /// invalid input, the bounds of <see cref="SessionCreatedObject.MaxObjects"/> and of the critters with written flags, the version, a generator at its end
    /// (<see cref="GameSessionFailure.RandomExhausted"/>), a tile outside the ground store's range, the revision bound.
    /// </summary>
    public SessionCreatedObjectResult CreateCritterNear(GameSessionVersion expected, int prototype, SessionMapId map, CellCoord near, IDropMap dropMap, DropOwner owner = DropOwner.Object)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(dropMap);
        if (!Enum.IsDefined(owner)) throw new ArgumentOutOfRangeException(nameof(owner));
        SessionCreatedObjectResult Reject(GameSessionFailure failure) => new(GameSessionDisposition.Rejected, failure, null, new(_identity, _revision));
        if (CreateCritterRefusal(prototype, map, near, 1) is { } refused) return Reject(refused);
        if (!IsCurrent(expected)) return Reject(GameSessionFailure.StaleVersion);
        if (_revision == long.MaxValue) return Reject(GameSessionFailure.RevisionExhausted);
        var revision = _revision;
        CellCoord cell;
        try { cell = DropPlacementRules.PlaceCreated(near, dropMap, new SessionDropRolls(_random), owner); }
        catch (SessionDropRolls.ExhaustedException) { return Reject(GameSessionFailure.RandomExhausted); }
        ThrowIfDisposed();
        if (_revision != revision) return Reject(GameSessionFailure.StaleVersion);
        if (!DropCellFits(cell)) return Reject(GameSessionFailure.InvalidCreatedObject);
        var made = CreateCreatedObject(SessionCreatedKind.Critter, prototype, map, cell, 0, 0, _clock.QueryClockSnapshot().GameTimestampMs);
        PutObjectFlags(made.Entity, new SessionObjectFlags(0, 0, SessionCreatedObject.EncounterCritterFlag, 0));
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, made, new(_identity, _revision));
    }

    /// <summary>
    /// ARC-DEV-347 (E1-a, TM4): destroys a created scenery or eye-candy object (the one destroy path, <see cref="DestroyObject"/>; the number stays used). NoChange for an entity the
    /// session holds no such object under; Rejected for a stale version. One revision. The run that created it (a spell's END, a dispel) calls this. ARC-WORLD-2503 (the inventory-on-destroy, ledger DD10): a critter's items with object flag 0x400000 are taken out and dropped first
    /// on <paramref name="cell"/> (the cell it stands on now, when the caller knows it; else the cell it was made on) with their decay, planned before anything changes: a drop the tile or the budgets refuse is not laid down: the items are discarded with the critter (ARC-WORLD-2583, DD14), and only a removal script the session cannot run still refuses the destroy.
    /// </summary>
    public SessionCreatedObjectResult DestroyCreatedObject(GameSessionVersion expected, string entity, CellCoord? cell = null, ISessionItemScriptHost? scripts = null)
    {
        ThrowIfDisposed();
        SessionCreatedObjectResult Reject(GameSessionFailure failure) => new(GameSessionDisposition.Rejected, failure, null, new(_identity, _revision));
        if (!SessionValidation.Entity(entity) || SessionCreatedObject.KindOf(entity) is null) return Reject(GameSessionFailure.InvalidCreatedObject);
        if (!IsCurrent(expected)) return Reject(GameSessionFailure.StaleVersion);
        // ARC-SCRIPT-4500: a line of the critter's own walk that destroys it again does nothing (the outer destroy ends it).
        if (_inventory.Objects.CreatedObject(entity) is not { } held || _walkingHolders.Contains(entity)) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, null, new(_identity, _revision));
        if (_revision == long.MaxValue) return Reject(GameSessionFailure.RevisionExhausted);
        // ARC-WORLD-2503: a critter's invulnerable items are taken out and dropped first (planned before anything changes; a drop the budgets or the tile refuse is not laid down and the items go with the critter, ARC-WORLD-2583, DD14).
        var drops = PlanCreatedCritterDrops([held], cell);
        // ARC-WORLD-2583 (DD14): the original has no refusal here, so a drop the budgets or the tile refuse is not laid down and the critter goes with its list.
        if (drops.Refusal is GameSessionFailure.DropTileUnfit or GameSessionFailure.BudgetExceeded) drops = ([], GameSessionFailure.None);
        if (drops.Refusal != GameSessionFailure.None) return Reject(drops.Refusal);
        // ARC-SCRIPT-2903 (IE3), ARC-SCRIPT-4627: a removal script of a dropped item that cannot run refuses before anything changes.
        var (linePlans, scriptFailure) = CreatedWalkAtLinePlans(drops.Drops, scripts);
        if (scriptFailure != GameSessionFailure.None) return Reject(scriptFailure);
        if (linePlans is not null)
        {
            // ARC-SCRIPT-4500 (IAT40): with removal scripts the party links go first and the walk runs per item at its lines, the critter's own destroy after it.
            var (lineFailure, lineMessages) = CreatedWalksAtLine(linePlans);
            if (_inventory.Objects.CreatedObject(entity) is not null) DestroyObject(entity);
            if (_revision != long.MaxValue) Revise();
            return new(GameSessionDisposition.Changed, lineFailure, held, new(_identity, _revision)) { Messages = lineMessages };
        }
        DropCreatedCritterItems(drops);
        DestroyObject(entity);
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, held, new(_identity, _revision));
    }

    /// <summary>ARC-SCRIPT-3941: why <see cref="DestroyCreatedObject"/> would refuse the created object (the drops of a critter's invulnerable items and their remove-item scripts, as <see cref="DestroyMapNpcRefusal"/> asks them of a map NPC), or null when it would
    /// destroy it (also for an entity the session holds no object under); changes nothing. A script run checks it before it applies any effect.</summary>
    public GameSessionFailure? DestroyCreatedObjectRefusal(string entity, CellCoord? cell = null, ISessionItemScriptHost? scripts = null)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(entity) || SessionCreatedObject.KindOf(entity) is null) return GameSessionFailure.InvalidCreatedObject;
        if (_inventory.Objects.CreatedObject(entity) is not { } held || _walkingHolders.Contains(entity)) return null;
        if (_revision >= long.MaxValue - 2) return GameSessionFailure.RevisionExhausted;
        var drops = PlanCreatedCritterDrops([held], cell);
        if (drops.Refusal is GameSessionFailure.DropTileUnfit or GameSessionFailure.BudgetExceeded) drops = ([], GameSessionFailure.None); // ARC-WORLD-2583 (DD14): a refused drop is not a refusal of the destroy.
        if (drops.Refusal != GameSessionFailure.None) return drops.Refusal;
        return CreatedWalkAtLinePlans(drops.Drops, scripts).Failure is var failure and not GameSessionFailure.None ? failure : null;
    }

    /// <summary>
    /// ARC-DEV-347 (ARC-RES-101 hand-off): destroys the created objects <paramref name="entities"/> names in one step, one revision (a caller that removes a list at once; the spell's Destroy component, ARC-DEV-352,
    /// destroys one object per list entry, as the original's component does, so a wall's five pieces go in one action with five revisions). An entity that is no object the session holds is skipped (a piece already gone, the original's skip of destroyed objects).
    /// Changed with the objects destroyed (in the order given) when any was; NoChange with none; Rejected for a stale version, a list over <see cref="SessionCreatedObject.MaxObjects"/>
    /// or an entity that is no created object's name at all (nothing destroyed then).
    /// </summary>
    public SessionCreatedObjectsResult DestroyCreatedObjects(GameSessionVersion expected, IReadOnlyList<string> entities, ISessionItemScriptHost? scripts = null)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(entities);
        SessionCreatedObjectsResult Reject(GameSessionFailure failure) => new(GameSessionDisposition.Rejected, failure, [], new(_identity, _revision));
        if (entities.Count > SessionCreatedObject.MaxObjects || entities.Any(entity => !SessionValidation.Entity(entity) || SessionCreatedObject.KindOf(entity) is null)) return Reject(GameSessionFailure.InvalidCreatedObject);
        if (!IsCurrent(expected)) return Reject(GameSessionFailure.StaleVersion);
        var held = entities.Distinct(StringComparer.Ordinal).Where(entity => !_walkingHolders.Contains(entity)).Select(entity => _inventory.Objects.CreatedObject(entity)).OfType<SessionCreatedObject>().ToArray();
        if (held.Length == 0) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, [], new(_identity, _revision));
        if (_revision == long.MaxValue) return Reject(GameSessionFailure.RevisionExhausted);
        // ARC-WORLD-2503: the critters' invulnerable items are dropped first, all planned before anything changes (the budgets count the whole list's drops).
        var drops = PlanCreatedCritterDrops(held, null);
        // ARC-WORLD-2583 (DD14): the original has no refusal here, so a drop the budgets or the tile refuse is not laid down and the critter goes with its list.
        if (drops.Refusal is GameSessionFailure.DropTileUnfit or GameSessionFailure.BudgetExceeded) drops = ([], GameSessionFailure.None);
        if (drops.Refusal != GameSessionFailure.None) return Reject(drops.Refusal);
        // ARC-SCRIPT-2903 (IE3), ARC-SCRIPT-4627: the same for all the dropped items.
        var (linePlans, scriptFailure) = CreatedWalkAtLinePlans(drops.Drops, scripts);
        if (scriptFailure != GameSessionFailure.None) return Reject(scriptFailure);
        if (linePlans is not null)
        {
            // ARC-SCRIPT-4500 (IAT40): as DestroyCreatedObject, the critters' walks in the list's order.
            var (lineFailure, lineMessages) = CreatedWalksAtLine(linePlans);
            foreach (var made in held) if (_inventory.Objects.CreatedObject(made.Entity) is not null) DestroyObject(made.Entity);
            if (_revision != long.MaxValue) Revise();
            return new(GameSessionDisposition.Changed, lineFailure, Array.AsReadOnly(held), new(_identity, _revision)) { Messages = lineMessages };
        }
        DropCreatedCritterItems(drops);
        foreach (var made in held) DestroyObject(made.Entity);
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, Array.AsReadOnly(held), new(_identity, _revision));
    }

    /// <summary>
    /// ARC-MAGIC-050 (FM1, FM3, FM12): the created critters among <paramref name="entities"/> (the followers a PC's change of place carries) stand on the destination <paramref name="map"/> at the arrival
    /// <paramref name="cell"/> now: the original moves each object whole, with its inventory, and a created critter is an object like any other. Its record moves (the creation order stays), and it is a
    /// holder of the destination's seed instead of the source's (a seed attached later adds it itself). The caller's revision covers it; nothing happens for an entity that is no created critter or is on the map already.
    /// </summary>
    private void RehomeCreatedCritters(IEnumerable<string> entities, SessionMapId map, CellCoord cell)
    {
        foreach (var entity in entities)
        {
            if (_inventory.Objects.CreatedObject(entity) is not { Kind: SessionCreatedKind.Critter } held || held.Map == map) continue;
            _inventory.Objects.MoveCreated(entity, map, cell);
            foreach (var (seedMap, seed) in _inventory.Seeds)
                if (seedMap != map && seed.RemoveCreatedHolder(entity)) _inventory.SeedGeneration++;
            if (_inventory.Seeds.TryGetValue(map, out var destination) && destination.AddCreatedHolder(entity)) _inventory.SeedGeneration++;
        }
    }

    /// <summary>
    /// ARC-SCRIPT-4634: the map an edit of <paramref name="key"/> names once placed. A created critter is one object in one place, as the original keeps its fields on the
    /// object, so a value written under its entity lands on the map it stands on whatever map the caller named (a host still bound to the map it just left, a script that
    /// names the shown map), and a removal removes its one row: an object field's on the map its record names, a per-map key's on the map the critter stands on. A refusal
    /// would fail a talk or a script step for a map name the original never asks for. Every other key keeps the caller's map.
    /// </summary>
    internal SessionMapId CreatedCritterEditMap(SessionMapId map, MapChangeKey key, bool removal)
    {
        if (HeldCreatedCritter(key) is not { } held) return map;
        return removal && ObjectStateVocabulary.Mobile(key) && _maps.RecordMap(key) is { } record ? record : held.Map;
    }

    /// <summary>ARC-SCRIPT-4634: the created critter the session holds that <paramref name="key"/> is an entity key of, or null (a key of no such critter, an
    /// <c>oid:critter:</c> spelling of none among them, keeps the caller's map and every edit of it like any other key). Allocates nothing.</summary>
    private SessionCreatedObject? HeldCreatedCritter(MapChangeKey key) =>
        key.Scope == MapChangeScope.Entity && key.Entity is { } entity && entity.StartsWith(SessionCreatedObject.CritterPrefix, StringComparison.Ordinal) &&
        _inventory.Objects.CreatedObject(entity) is { Kind: SessionCreatedKind.Critter } held ? held : null;

    /// <summary>ARC-SCRIPT-4634: the one placed batch of a write path (<see cref="SetMapChange"/>, <see cref="ClearMapChange"/>, <see cref="ApplyChanges"/>, an item script's
    /// map edits, a script trap's edits), which both its budget check and its commit use: each edit of a held created critter's key placed by <see cref="CreatedCritterEditMap"/>,
    /// and of such a key only the last edit (the newest; <see cref="EffectiveChanges"/> compares each edit with the stored value alone and would keep an earlier one), at the
    /// place of that last edit. A batch without a held created critter's key is returned as given, with nothing allocated.</summary>
    internal IReadOnlyList<MapChangeEdit> PlaceCreatedCritterEdits(IReadOnlyList<MapChangeEdit> edits)
    {
        for (var i = 0; i < edits.Count; i++)
            if (HeldCreatedCritter(edits[i].Key) is not null) return PlaceHeldCritterEdits(edits);
        return edits;
    }

    private MapChangeEdit[] PlaceHeldCritterEdits(IReadOnlyList<MapChangeEdit> edits)
    {
        var last = new Dictionary<MapChangeKey, int>();
        for (var i = 0; i < edits.Count; i++) if (HeldCreatedCritter(edits[i].Key) is not null) last[edits[i].Key] = i;
        var placed = new List<MapChangeEdit>(edits.Count);
        for (var i = 0; i < edits.Count; i++)
        {
            var edit = edits[i];
            if (!last.TryGetValue(edit.Key, out var newest)) placed.Add(edit);
            else if (newest == i) placed.Add(edit with { Map = CreatedCritterEditMap(edit.Map, edit.Key, edit.Value is null) });
        }
        return [.. placed];
    }

    // ARC-SCRIPT-4634: whether a traveller is a held created critter on another map than the destination; a HashSet (the transfer plan's) or a list allocates nothing.
    private bool CreatedCritterLeaves(IReadOnlyCollection<string> travelling, SessionMapId destination)
    {
        if (travelling.Count == 0) return false;
        if (travelling is HashSet<string> set)
        {
            foreach (var entity in set) if (CreatedCritterLeaves(entity, destination)) return true;
            return false;
        }
        if (travelling is IReadOnlyList<string> list)
        {
            for (var i = 0; i < list.Count; i++) if (CreatedCritterLeaves(list[i], destination)) return true;
            return false;
        }
        foreach (var entity in travelling) if (CreatedCritterLeaves(entity, destination)) return true;
        return false;
    }

    private bool CreatedCritterLeaves(string entity, SessionMapId destination) =>
        entity.StartsWith(SessionCreatedObject.CritterPrefix, StringComparison.Ordinal) &&
        _inventory.Objects.CreatedObject(entity) is { Kind: SessionCreatedKind.Critter } held && held.Map != destination;

    /// <summary>
    /// ARC-SCRIPT-4634: the step's edits with the records of the created critters among <paramref name="travelling"/> that leave their map for <paramref name="destination"/>
    /// carried there. The original keeps an object's changed fields (its script attachments' local flags, counters and scripts among them) on the object itself and moves
    /// the object whole (OM9, OM10, SA1–SA7, FM1), so such a critter has one value per key afterwards, recorded on the destination: one write there per key (an object field
    /// moves by it), and every row of a per-map key on another map removed. The value is the newest the session knows: the step's own last edit of the key (its teleport
    /// map, <see cref="WithTeleportMaps"/>, among them; null returns the key to its baseline), taken from the step's edits as given (<see cref="PlaceCreatedCritterEdits"/>
    /// keeps the last one of each key) before <see cref="EffectiveChanges"/> drops those that repeat a stored value. Without one, the critter's writes all land on the map
    /// it stands on (<see cref="CreatedCritterEditMap"/>), so its rows are there; the destination's row, else the lowest map's, is only the fallback for rows a session kept
    /// on several maps before this rule, whose order it never recorded. The edits go through the step's budget check with its others, so a refusal changes nothing.
    /// </summary>
    internal IReadOnlyList<MapChangeEdit> CarryCreatedCritterRecords(IReadOnlyList<MapChangeEdit> edits, IReadOnlyCollection<string> travelling, SessionMapId destination) =>
        CreatedCritterLeaves(travelling, destination) ? CarryLeavingCritterRecords(edits, travelling, destination) : edits;

    private MapChangeEdit[] CarryLeavingCritterRecords(IReadOnlyList<MapChangeEdit> edits, IReadOnlyCollection<string> travelling, SessionMapId destination)
    {
        var sources = new Dictionary<string, SessionMapId>(StringComparer.Ordinal);
        foreach (var entity in travelling)
            if (CreatedCritterLeaves(entity, destination)) sources[entity] = _inventory.Objects.CreatedObject(entity)!.Map;
        bool Carried(MapChangeKey key) => key.Scope == MapChangeScope.Entity && key.Entity is { } entity && sources.ContainsKey(entity);
        var stepped = new Dictionary<MapChangeKey, long?>();
        foreach (var edit in edits.Where(edit => Carried(edit.Key))) stepped[edit.Key] = edit.Value;
        var carried = new List<MapChangeEdit>();
        foreach (var (entity, source) in sources.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            var rows = _maps.EntityRecords(entity);
            foreach (var key in rows.Select(row => row.Key).Distinct())
            {
                var held = rows.Where(row => row.Key == key).ToArray();
                long? value = stepped.Remove(key, out var newest) ? newest
                    : (held.Where(row => row.Map == source).Concat(held.Where(row => row.Map == destination)).Concat(held)).First().Value;
                if (ObjectStateVocabulary.Mobile(key))
                {
                    // One record: a write naming the destination moves it, a removal names the map it is on.
                    carried.Add(value is null ? new(held[0].Map, key, null) : new(destination, key, value));
                    continue;
                }
                foreach (var row in held.Where(row => row.Map != destination)) carried.Add(new(row.Map, key, null));
                var there = held.Where(row => row.Map == destination).Select(row => (long?)row.Value).FirstOrDefault();
                if (value != there) carried.Add(new(destination, key, value));
            }
        }
        // The step's writes of keys the critters had no record of yet; a removal of such a key changes nothing.
        foreach (var (key, value) in stepped)
            if (value is not null) carried.Add(new(destination, key, value));
        return [.. carried, .. edits.Where(edit => !Carried(edit.Key))];
    }

    /// <summary>ARC-DEV-347: the created scenery and eye-candy objects lying on <paramref name="map"/> now, in the order they were created.</summary>
    public IReadOnlyList<SessionCreatedObject> QueryCreatedObjects(SessionMapId map)
    {
        ThrowIfDisposed();
        return Array.AsReadOnly(_inventory.Objects.Created.Where(made => made.Map == map).ToArray());
    }

    /// <summary>ARC-MAGIC-5460: a stamp that changes when a created object of any map comes, moves or goes, so a reader keeps what it derived from <see cref="QueryCreatedObjects"/> while the stamp stays
    /// (it means nothing across two sessions and is not saved).</summary>
    public long QueryCreatedObjectsStamp()
    {
        ThrowIfDisposed();
        return _inventory.Objects.CreatedGeneration;
    }

    /// <summary>
    /// ARC-MAGIC-5489 (ledger CPB3): whether a piece of a summoned scenery is gone though the spell that made it still holds it: a break left it busted and the rules are Steamwoven's
    /// (<see cref="Arcanum.Simulation.Navigation.NavigationRuleProfile.BrokenPieceStillBlocks"/> off). Such a piece blocks no way, is not drawn and no area reaches it; the object stays recorded until the spell's end destroys it with the
    /// others, so its run hears nothing of the break. Always false in Original, where the broken piece stands on.
    /// </summary>
    public bool QueryCreatedPieceGone(SessionCreatedObject made)
    {
        ArgumentNullException.ThrowIfNull(made);
        return made.Kind == SessionCreatedKind.Scenery && (made.SpellFlags & SessionCreatedObject.SummonedFlag) != 0 && !Rules.Navigation.BrokenPieceStillBlocks
            && QueryObjectCondition(made.Map, made.Entity, Arcanum.Simulation.Combat.DamageableObjectKind.Scenery) == SessionObjectCondition.Busted;
    }

    /// <summary>ARC-DEV-347: a created object of the session by its entity, or null.</summary>
    public SessionCreatedObject? QueryCreatedObject(string entity)
    {
        ThrowIfDisposed();
        return SessionValidation.Entity(entity) ? _inventory.Objects.CreatedObject(entity) : null;
    }

    /// <summary>
    /// ARC-DEV-347 (TM4): the one creation of a scenery or eye-candy object: it takes the next number of the shared counter (the high-water mark moves to it, so the number is never
    /// given again) and is recorded. The caller made the checks (<see cref="CreateObjectRefusal"/>) and keeps the revision.
    /// </summary>
    internal SessionCreatedObject CreateCreatedObject(SessionCreatedKind kind, int prototype, SessionMapId map, CellCoord cell, int offsetX, int offsetY, long createdMs,
        uint spellFlags = 0, string? summoner = null, int? run = null)
    {
        var number = AllocateObjectNumber(CreatedOrigin(kind));
        var made = new SessionCreatedObject(SessionCreatedObject.PrefixOf(kind) + number.ToString(System.Globalization.CultureInfo.InvariantCulture), kind, prototype, map, cell, offsetX, offsetY, createdMs, spellFlags, summoner, run);
        _inventory.Objects.AddCreated(made);
        // ARC-DEV-386 (E1-c4): a created critter is at once a holder of its map's seed (when one is attached; the next attach adds it otherwise).
        if (kind == SessionCreatedKind.Critter && _inventory.Seeds.TryGetValue(map, out var seed) && seed.AddCreatedHolder(made.Entity)) _inventory.SeedGeneration++;
        return made;
    }

    // The saved created objects within the bounds, each a scenery or eye-candy entity once, by the prefix of its kind, of a prototype in range, on a valid map and cell, created not after the saved clock.
    private static GameSessionFailure ImportCreatedObjects(SessionObjectRecords saved, long clockMs, InventoryDomain inventory)
    {
        if (saved.Created.Count > SessionCreatedObject.MaxObjects) return GameSessionFailure.BudgetExceeded;
        if (saved.LastCreatedNumber < 0) return GameSessionFailure.InvalidSnapshot;
        var entities = new HashSet<string>(StringComparer.Ordinal);
        foreach (var made in saved.Created)
        {
            if (made is null || !Enum.IsDefined(made.Kind) || SessionCreatedObject.KindOf(made.Entity) != made.Kind || !entities.Add(made.Entity) ||
                made.Prototype is < 1 or > SessionCreatedObject.MaxPrototype || !SessionValidation.Map(made.Map) || !DropCellFits(made.Cell) ||
                Math.Abs((long)made.OffsetX) > SessionCreatedObject.MaxOffset || Math.Abs((long)made.OffsetY) > SessionCreatedObject.MaxOffset ||
                made.CreatedMs < 0 || made.CreatedMs > clockMs || made.Run is < 0 ||
                made.Summoner is not null && (!SessionValidation.Entity(made.Summoner) || made.Summoner == SessionEventKinds.AbsentRole))
                return GameSessionFailure.InvalidSnapshot;
            inventory.Objects.AddCreated(made);
        }
        inventory.Objects.LastCreatedNumber = Math.Max(saved.LastCreatedNumber, saved.Created.Select(made => SessionCreatedObject.Number(made.Entity) ?? 0).DefaultIfEmpty(0).Max());
        return GameSessionFailure.None;
    }
}
