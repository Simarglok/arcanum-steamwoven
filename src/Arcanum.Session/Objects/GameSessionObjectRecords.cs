using Arcanum.Simulation.Movement;

namespace Arcanum.Session;

/// <summary>
/// ARC-DEV-091 (MIG6d-3, TM2, GR4, GR17): the saved records of the objects the session itself creates and destroys outside the item
/// lists: the junk piles and the pools of blood, with the high-water marks of their numbers. It is one snapshot section
/// (<see cref="GameSessionSnapshot.Objects"/>, schema 61) captured from <see cref="ObjectRecords"/>, the directory's store of those
/// records; schema 60 saved the same rows inside <see cref="SessionInventoryState"/> and the 60 to 61 upgrade step moves them.
/// </summary>
public sealed class SessionObjectRecords
{
    /// <summary>No junk pile, no pool and no number given.</summary>
    internal static SessionObjectRecords Empty { get; } = new([], [], 0, 0);

    internal SessionObjectRecords(SessionJunkPile[] junkPiles, SessionBloodPool[] bloodPools, int lastJunkNumber, int lastPoolNumber,
        SessionObjectField[]? state = null, SessionObjectLink[]? links = null, SessionCreatedObject[]? created = null, int lastCreatedNumber = 0)
    {
        Created = Array.AsReadOnly(created ?? []);
        LastCreatedNumber = lastCreatedNumber;
        State = Array.AsReadOnly(state ?? []);
        Links = Array.AsReadOnly(links ?? []);
        JunkPiles = Array.AsReadOnly(junkPiles);
        BloodPools = Array.AsReadOnly(bloodPools);
        LastJunkNumber = lastJunkNumber;
        LastPoolNumber = lastPoolNumber;
    }

    /// <summary>ARC-WORLD-063: the junk piles the session made, in the order they were made.</summary>
    public IReadOnlyList<SessionJunkPile> JunkPiles { get; }
    /// <summary>ARC-RENDER-041: the pools of blood the session left, in the order they were left (a decayed one stays until the next
    /// pool is left).</summary>
    public IReadOnlyList<SessionBloodPool> BloodPools { get; }
    /// <summary>ARC-DEV-084 (MIG6, TM1): the highest junk pile number the session ever gave (0 when none), so a new pile never takes the
    /// number of one that was dissolved: an object id is never reassigned.</summary>
    public int LastJunkNumber { get; }
    /// <summary>ARC-DEV-084 (MIG6, TM1): the highest blood pool number the session ever gave (0 when none), so a new pool never takes the
    /// number of one that decayed.</summary>
    public int LastPoolNumber { get; }
    /// <summary>ARC-DEV-092 (MIG7a, TM2, GR5, schema 62), ARC-DEV-093 (MIG7b, schema 63): the recorded fields of map-data objects, by entity, property
    /// (ordinal) and map: the state of the directory entries. A mobile object (<c>oid:</c>) has one record per property, kept by its identity and not
    /// under the map it stands on (schema 61 saved these as entity changes in <see cref="GameSessionSnapshot.Maps"/>; the 61 to 62 upgrade step
    /// moves them); a static object (<c>sector:S:I</c>) has one record per map, entity and property, because its identity is the map and the
    /// entity together (schema 62 saved these in the maps too; the 62 to 63 step moves them).</summary>
    public IReadOnlyList<SessionObjectField> State { get; }

    /// <summary>ARC-DEV-095 (MIG7d, TM10, GR36, schema 65): the link fields of the NPCs' entries (combat focus, fleeing from, who hit the holder last,
    /// the enemy list), by holder then field (ordinal), each with the map the holder's links were written on and the targets' identities. Schema 64 saved
    /// these inside the danger records; the 64 to 65 upgrade step moves them.</summary>
    public IReadOnlyList<SessionObjectLink> Links { get; }

    /// <summary>ARC-DEV-347 (E1-a, schema 85): the scenery and eye-candy objects the session created from prototypes (<see cref="SessionCreatedObject"/>), in the order they were created.</summary>
    public IReadOnlyList<SessionCreatedObject> Created { get; }
    /// <summary>ARC-DEV-347 (E1-a): the highest number the one counter of <c>scenery:n</c> and <c>eyecandy:n</c> ever gave (0 when none), so an id is never given again.</summary>
    public int LastCreatedNumber { get; }

    internal SessionObjectRecords WithState(SessionObjectField[] state) => new([.. JunkPiles], [.. BloodPools], LastJunkNumber, LastPoolNumber, state, [.. Links], [.. Created], LastCreatedNumber);

    internal SessionObjectRecords WithLinks(SessionObjectLink[] links) => new([.. JunkPiles], [.. BloodPools], LastJunkNumber, LastPoolNumber, [.. State], links, [.. Created], LastCreatedNumber);
}

/// <summary>
/// ARC-DEV-091 (MIG6d-3, TM2, GR4, GR17): the object directory's records of the junk piles and the pools of blood, found by entity in one
/// step. It replaces the two lists <c>JunkPiles</c> and <c>BloodPools</c> and the two marks of <see cref="InventoryDomain"/>, which found
/// the pile of an item by a scan of every pile. A pile is a record of its own (entity, map, cell, items in the pile's order); an item
/// is in at most one pile, and the record index answers "which pile holds this item". Records keep the order they were made in.
/// Mutations go through here only, so the item index never drifts from the piles.
/// </summary>
internal sealed class ObjectRecords
{
    private readonly List<SessionJunkPile> _piles = [];
    private readonly Dictionary<string, SessionJunkPile> _pileByEntity = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _pileOfItem = new(StringComparer.Ordinal);
    private readonly List<SessionBloodPool> _pools = [];
    private readonly Dictionary<string, SessionBloodPool> _poolByEntity = new(StringComparer.Ordinal);
    private readonly List<SessionCreatedObject> _created = [];
    private readonly Dictionary<string, SessionCreatedObject> _createdByEntity = new(StringComparer.Ordinal);

    /// <summary>The highest junk pile number ever given (the saved mark): a number is never given again.</summary>
    internal int LastJunkNumber { get; private set; }
    /// <summary>The highest blood pool number ever given.</summary>
    internal int LastPoolNumber { get; private set; }
    /// <summary>ARC-DEV-347: the highest number of the shared scenery and eye-candy counter ever given.</summary>
    internal int LastCreatedNumber { get; private set; }

    /// <summary>The number was given to an object of this origin: it is the highest of its counter now. An origin that has no counter here changes nothing.</summary>
    internal void NumberGiven(SessionObjectOrigin origin, int number)
    {
        if (origin == SessionObjectOrigin.JunkPile) LastJunkNumber = number;
        else if (origin == SessionObjectOrigin.BloodPool) LastPoolNumber = number;
        else if (origin is SessionObjectOrigin.Scenery or SessionObjectOrigin.EyeCandy or SessionObjectOrigin.Critter) LastCreatedNumber = number;
    }

    /// <summary>The junk piles in the order they were made.</summary>
    internal IReadOnlyList<SessionJunkPile> Piles => _piles;
    /// <summary>The pools of blood in the order they were left.</summary>
    internal IReadOnlyList<SessionBloodPool> Pools => _pools;
    /// <summary>ARC-DEV-347: the created scenery and eye-candy objects in the order they were created.</summary>
    internal IReadOnlyList<SessionCreatedObject> Created => _created;
    /// <summary>ARC-MAGIC-5460: counts the created objects that came, moved or went (not saved): the set derived from them is read again only when it changed.</summary>
    internal long CreatedGeneration { get; private set; }
    /// <summary>The items all junk piles hold (the bound of <see cref="SessionJunkPile.MaxItems"/>).</summary>
    internal int PileItems => _pileOfItem.Count;

    /// <summary>The junk pile with this entity, or null.</summary>
    internal SessionJunkPile? Pile(string entity) => _pileByEntity.GetValueOrDefault(entity);

    /// <summary>The junk pile that holds the item, or null.</summary>
    internal SessionJunkPile? PileOf(string entity) => _pileOfItem.TryGetValue(entity, out var pile) ? _pileByEntity[pile] : null;

    /// <summary>The pool of blood with this entity, or null (a decayed pool is still here until it is destroyed).</summary>
    internal SessionBloodPool? Pool(string entity) => _poolByEntity.GetValueOrDefault(entity);

    /// <summary>ARC-DEV-347: the created scenery or eye-candy object with this entity, or null.</summary>
    internal SessionCreatedObject? CreatedObject(string entity) => _createdByEntity.GetValueOrDefault(entity);

    /// <summary>Adds a pile at the end. A pile entity or an item that is recorded already is a broken invariant of the caller.</summary>
    internal void AddPile(SessionJunkPile pile)
    {
        if (_pileByEntity.ContainsKey(pile.Entity)) throw new InvalidOperationException("JUNK_PILE_TWICE");
        if (pile.Items.Any(item => _pileOfItem.ContainsKey(item.Entity))) throw new InvalidOperationException("ITEM_PILED_TWICE");
        _piles.Add(pile);
        _pileByEntity[pile.Entity] = pile;
        foreach (var item in pile.Items) _pileOfItem[item.Entity] = pile.Entity;
    }

    /// <summary>Replaces the record of a pile (same entity, same place in the order) with new items.</summary>
    internal void ReplacePile(SessionJunkPile pile)
    {
        var at = _piles.FindIndex(held => held.Entity == pile.Entity);
        if (at < 0) throw new InvalidOperationException("JUNK_PILE_GONE");
        if (pile.Items.Any(item => _pileOfItem.TryGetValue(item.Entity, out var holder) && holder != pile.Entity))
            throw new InvalidOperationException("ITEM_PILED_TWICE");
        foreach (var item in _piles[at].Items) _pileOfItem.Remove(item.Entity);
        _piles[at] = pile;
        _pileByEntity[pile.Entity] = pile;
        foreach (var item in pile.Items) _pileOfItem[item.Entity] = pile.Entity;
    }

    /// <summary>Removes a pile's record; its items stay wherever their own records put them. False when there is none.</summary>
    internal bool RemovePile(string entity)
    {
        if (!_pileByEntity.Remove(entity, out var pile)) return false;
        _piles.RemoveAll(held => held.Entity == entity);
        foreach (var item in pile.Items) _pileOfItem.Remove(item.Entity);
        return true;
    }

    /// <summary>Takes the item out of its junk pile; returns the pile as it is now, or null when no pile held it.</summary>
    internal SessionJunkPile? LeaveItem(string entity)
    {
        if (PileOf(entity) is not { } pile) return null;
        var left = pile with { Items = Array.AsReadOnly(pile.Items.Where(item => item.Entity != entity).ToArray()) };
        ReplacePile(left);
        return left;
    }

    /// <summary>Adds a pool at the end; a pool entity recorded already is a broken invariant of the caller.</summary>
    internal void AddPool(SessionBloodPool pool)
    {
        if (!_poolByEntity.TryAdd(pool.Entity, pool)) throw new InvalidOperationException("BLOOD_POOL_TWICE");
        _pools.Add(pool);
    }

    /// <summary>Removes a pool's record; false when there is none.</summary>
    internal bool RemovePool(string entity)
    {
        if (!_poolByEntity.Remove(entity)) return false;
        _pools.RemoveAll(held => held.Entity == entity);
        return true;
    }

    /// <summary>ARC-DEV-347: adds a created object at the end; an entity recorded already is a broken invariant of the caller.</summary>
    internal void AddCreated(SessionCreatedObject made)
    {
        if (!_createdByEntity.TryAdd(made.Entity, made)) throw new InvalidOperationException("CREATED_OBJECT_TWICE");
        _created.Add(made);
        CreatedGeneration++;
    }

    /// <summary>ARC-MAGIC-050: puts the record of created object <paramref name="entity"/> on <paramref name="map"/> at <paramref name="cell"/>, keeping its place in the creation order; false when there is none.</summary>
    internal bool MoveCreated(string entity, SessionMapId map, CellCoord cell)
    {
        if (!_createdByEntity.TryGetValue(entity, out var held)) return false;
        var moved = held with { Map = map, Cell = cell };
        _createdByEntity[entity] = moved;
        _created[_created.FindIndex(made => made.Entity == entity)] = moved;
        CreatedGeneration++;
        return true;
    }

    /// <summary>The created object is of another prototype from now on, with everything else kept (a creature whose death charge went off); false when there is none.</summary>
    internal bool ChangeCreatedPrototype(string entity, int prototype)
    {
        if (!_createdByEntity.TryGetValue(entity, out var held)) return false;
        _created[_created.FindIndex(made => made.Entity == entity)] = _createdByEntity[entity] = held with { Prototype = prototype };
        CreatedGeneration++;
        return true;
    }

    /// <summary>ARC-DEV-347: removes a created object's record; false when there is none.</summary>
    internal bool RemoveCreated(string entity)
    {
        if (!_createdByEntity.Remove(entity)) return false;
        _created.RemoveAll(held => held.Entity == entity);
        CreatedGeneration++;
        return true;
    }

    /// <summary>
    /// ARC-DEV-352 (E1-b, ARC-RES-101 SUM7): a freed spell run's slot lets go of its summoned list: the created objects that name run <paramref name="run"/> keep everything but the run
    /// (the original's slot free releases the list's nodes and destroys nothing), so a later run that takes the same slot does not find them. Returns how many were let go.
    /// </summary>
    internal int ReleaseRun(int run)
    {
        var released = 0;
        for (var i = 0; i < _created.Count; i++)
        {
            if (_created[i].Run != run) continue;
            var free = _created[i] with { Run = null };
            _created[i] = free;
            _createdByEntity[free.Entity] = free;
            released++;
        }
        return released;
    }

    /// <summary>The records as the snapshot saves them (the state and link fields are the owner's: <see cref="SessionObjectRecords.WithState"/>).</summary>
    internal SessionObjectRecords Capture() => new([.. _piles], [.. _pools], LastJunkNumber, LastPoolNumber, null, null, [.. _created], LastCreatedNumber);
}
