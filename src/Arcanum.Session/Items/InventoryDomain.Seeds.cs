using System.Collections;
using System.Diagnostics.CodeAnalysis;
using Arcanum.Simulation.Movement;

namespace Arcanum.Session;

// The lists each map begins with, as the host read them from the map's data. They are no state: no save holds them and no revision counts them, the host attaches them again after a load.
internal sealed partial class InventoryDomain
{
    internal sealed class Seed(SessionMapInventorySeed source, Dictionary<string, SessionSeedItem> items,
        Dictionary<string, SessionSeedHolder> holders, Dictionary<string, string> holderOf)
    {
        internal SessionMapInventorySeed Source { get; private set; } = source;
        internal IReadOnlyDictionary<string, SessionSeedItem> Items => _items;
        internal IReadOnlyDictionary<string, SessionSeedHolder> Holders => _holders;
        /// <summary>Item entity to its T0 holder entity.</summary>
        internal IReadOnlyDictionary<string, string> HolderOf { get; } = holderOf;

        private readonly Dictionary<string, SessionSeedItem> _items = items;
        private readonly Dictionary<string, SessionSeedHolder> _holders = holders;

        /// <summary>
        /// ARC-DEV-386 (E1-c4, OM16): a holder the host's map data does not list: a critter the session created on this map. It has no seed items (its list is what the session adds to it), no
        /// script points (the session reads no game data) and is alive; it joins <see cref="Source"/> after the map's own holders, so a view lists it last. False when the entity is already a holder
        /// or an item of the seed (an entity is never given twice).
        /// </summary>
        internal bool AddCreatedHolder(string entity)
        {
            if (_holders.ContainsKey(entity) || _items.ContainsKey(entity)) return false;
            var holder = new SessionSeedHolder(entity, SessionHolderKind.Npc, false, false, [], []);
            _holders.Add(entity, holder);
            Source = Source with { Holders = Array.AsReadOnly([.. Source.Holders, holder]) };
            return true;
        }

        /// <summary>ARC-DEV-386: takes a created holder out again (its critter was destroyed); false for an entity that is no holder of this seed.</summary>
        internal bool RemoveCreatedHolder(string entity)
        {
            if (!_holders.Remove(entity)) return false;
            Source = Source with { Holders = Array.AsReadOnly(Source.Holders.Where(holder => holder.Entity != entity).ToArray()) };
            return true;
        }

        /// <summary>Keeps the rows of <paramref name="previous"/> that this seed does not list and the session still tracks, for questions about the item only: they join neither the ground nor a holder's list.</summary>
        internal void KeepRows(Seed previous, Func<string, bool> tracked)
        {
            foreach (var (entity, kept) in previous._items)
                if (tracked(entity) && !_items.ContainsKey(entity)) _items.Add(entity, kept);
        }
    }

    /// <summary>The seeds by map, to read. It hands out the dictionary's own enumerators, so walking it makes no garbage; a read-only interface would box one for every walk.</summary>
    internal sealed class SeedsByMap(Dictionary<SessionMapId, Seed> seeds) : ICollection<KeyValuePair<SessionMapId, Seed>>
    {
        public int Count => seeds.Count;
        internal Seed this[SessionMapId map] => seeds[map];
        internal Dictionary<SessionMapId, Seed>.ValueCollection Values => seeds.Values;
        internal bool ContainsKey(SessionMapId map) => seeds.ContainsKey(map);
        internal bool TryGetValue(SessionMapId map, [MaybeNullWhen(false)] out Seed seed) => seeds.TryGetValue(map, out seed);
        public Dictionary<SessionMapId, Seed>.Enumerator GetEnumerator() => seeds.GetEnumerator();

        // A sort copies the pairs in one go, as it does from the dictionary itself.
        void ICollection<KeyValuePair<SessionMapId, Seed>>.CopyTo(KeyValuePair<SessionMapId, Seed>[] array, int arrayIndex) =>
            ((ICollection<KeyValuePair<SessionMapId, Seed>>)seeds).CopyTo(array, arrayIndex);
        bool ICollection<KeyValuePair<SessionMapId, Seed>>.Contains(KeyValuePair<SessionMapId, Seed> item) => seeds.Contains(item);
        IEnumerator<KeyValuePair<SessionMapId, Seed>> IEnumerable<KeyValuePair<SessionMapId, Seed>>.GetEnumerator() => seeds.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => seeds.GetEnumerator();
        bool ICollection<KeyValuePair<SessionMapId, Seed>>.IsReadOnly => true;
        void ICollection<KeyValuePair<SessionMapId, Seed>>.Add(KeyValuePair<SessionMapId, Seed> item) => throw new NotSupportedException();
        void ICollection<KeyValuePair<SessionMapId, Seed>>.Clear() => throw new NotSupportedException();
        bool ICollection<KeyValuePair<SessionMapId, Seed>>.Remove(KeyValuePair<SessionMapId, Seed> item) => throw new NotSupportedException();
    }

    private readonly Dictionary<SessionMapId, Seed> _seeds;

    internal InventoryDomain()
    {
        _seeds = [];
        Seeds = new(_seeds);
    }

    /// <summary>The attached seeds by map.</summary>
    internal SeedsByMap Seeds { get; }

    /// <summary>The attached seed that lists <paramref name="npc"/> as an NPC holder: that of <paramref name="first"/>, else the other attached ones in runtime-map order.</summary>
    internal bool NpcSeed(SessionMapId first, string npc, out SessionMapId map, out Seed seed, out SessionSeedHolder row)
    {
        map = first;
        if (Seeds.TryGetValue(first, out seed!) && seed.Holders.TryGetValue(npc, out row!) && row.Kind == SessionHolderKind.Npc) return true;
        foreach (var (other, attached) in Seeds.OrderBy(pair => pair.Key.RuntimeMap))
        {
            if (other == first || !attached.Holders.TryGetValue(npc, out row!) || row.Kind != SessionHolderKind.Npc) continue;
            (map, seed) = (other, attached);
            return true;
        }
        (seed, row) = (null!, null!);
        return false;
    }

    /// <summary>
    /// The attached seed that lists a holder standing on <paramref name="at"/>: that map's own, else the home map's of an NPC <paramref name="standsHere"/> says yes for (its home map given), as a companion dismissed there. The seed of
    /// <paramref name="at"/> again for an object neither lists, which the caller then finds in no list; null without any seed to ask.
    /// </summary>
    internal (SessionMapId Map, Seed Seed)? StandingHolderSeed(SessionMapId at, string holder, Func<SessionMapId, bool> standsHere)
    {
        var attached = Seeds.TryGetValue(at, out var own);
        if (attached && own!.Holders.ContainsKey(holder)) return (at, own);
        if (NpcSeed(at, holder, out var home, out var seed, out _) && standsHere(home)) return (home, seed);
        return attached ? (at, own!) : null;
    }

    /// <summary>Moves on every seed attach; a seed is not state, so it moves no revision, but a transfer that called the host must
    /// see that the seeds it read are still the same.</summary>
    internal long SeedGeneration { get; private set; }

    /// <summary>
    /// Adds to a seed what the session knows of its map and the host's list leaves out: the critters it created there are holders whatever the map's data lists, and a seed of one window keeps the rows its
    /// predecessor had of items the hero took or that lie in a junk pile. The seed is not attached yet, so a refusal after this leaves no trace.
    /// </summary>
    internal void Complete(SessionMapId map, Seed admitted)
    {
        if (admitted.Source.Window && _seeds.TryGetValue(map, out var previous))
        {
            var piled = Objects.Piles.Where(pile => pile.Map == map).SelectMany(pile => pile.Items).Select(entry => entry.Entity).ToHashSet(StringComparer.Ordinal);
            admitted.KeepRows(previous, entity => Taken.Contains(entity) || piled.Contains(entity));
        }
        foreach (var made in Objects.Created.Where(made => made.Kind == SessionCreatedKind.Critter && made.Map == map)) admitted.AddCreatedHolder(made.Entity);
    }

    /// <summary>The map's items lie as this seed says from now on.</summary>
    internal void Attach(SessionMapId map, Seed seed)
    {
        _seeds[map] = seed;
        SeedGeneration++;
    }

    private int SeedComplexity(SessionMapId map, string entity) =>
        Seeds.TryGetValue(map, out var seed) && seed.Items.TryGetValue(entity, out var row) ? row.Facts.Complexity : 0;

    /// <summary>Checks a seed's structure and copies it, so later changes to the caller's lists cannot reach the
    /// session; null when it is not admissible.</summary>
    internal static Seed? Validate(SessionMapInventorySeed? source)
    {
        if (source?.Holders is null || source.Items is null) return null;
        if (source.Items.Count > SessionMapInventorySeed.MaxItems || source.Holders.Count > SessionMapInventorySeed.MaxHolders) return null;
        var items = new Dictionary<string, SessionSeedItem>(StringComparer.Ordinal);
        var itemOrder = new List<SessionSeedItem>(source.Items.Count);
        foreach (var raw in source.Items)
        {
            if (raw is null || !SessionValidation.Entity(raw.Entity) || !Facts(raw.Facts)) return null;
            if (raw.Cell is { } cell && (cell.X < 0 || cell.Y < 0)) return null;
            var item = raw with { Facts = raw.Facts with { ScriptPoints = Array.AsReadOnly(raw.Facts.ScriptPoints.ToArray()) } };
            if (!items.TryAdd(item.Entity, item)) return null;
            itemOrder.Add(item);
        }
        var holders = new Dictionary<string, SessionSeedHolder>(StringComparer.Ordinal);
        var holderOrder = new List<SessionSeedHolder>(source.Holders.Count);
        var holderOf = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var raw in source.Holders)
        {
            if (raw?.Items is null || raw.ScriptPoints is null || !SessionValidation.Entity(raw.Entity) ||
                !Enum.IsDefined(raw.Kind) || !Points(raw.ScriptPoints) || raw.Items.Count > SessionMapInventorySeed.MaxListLength) return null;
            // A container has no life and no substitute inventory.
            if (raw.Kind == SessionHolderKind.Container && (raw.Dead || raw.HasSubstituteInventory)) return null;
            var holder = raw with { ScriptPoints = Array.AsReadOnly(raw.ScriptPoints.ToArray()), Items = Array.AsReadOnly(raw.Items.ToArray()) };
            if (items.ContainsKey(holder.Entity) || !holders.TryAdd(holder.Entity, holder)) return null;
            foreach (var entity in holder.Items)
                if (entity is null || !items.TryGetValue(entity, out var listed) || listed.Cell is not null || !holderOf.TryAdd(entity, holder.Entity))
                    return null;
            holderOrder.Add(holder);
        }
        // Every item is either listed once or on the ground.
        if (items.Values.Any(item => item.Cell is null && !holderOf.ContainsKey(item.Entity))) return null;
        return new(new(Array.AsReadOnly(holderOrder.ToArray()), Array.AsReadOnly(itemOrder.ToArray())) { Window = source.Window }, items, holders, holderOf);
    }

    // ARC-WORLD-066: an ammunition item carries its type in the original's range (a type out of it indexes past the original's tables,
    // crash class: refused in both settings); a negative count is refused too (the original lets it grow the source of a use).
    private static bool Facts(SessionItemFacts? facts) => facts?.ScriptPoints is not null && Enum.IsDefined(facts.Kind.Type) &&
        Points(facts.ScriptPoints) && (facts.Quantity is null) == (facts.Kind.Type is not (SessionItemType.Gold or SessionItemType.Ammo)) &&
        facts.Quantity is null or >= 0 && (facts.AmmoType is null) == (facts.Kind.Type != SessionItemType.Ammo) &&
        facts.AmmoType is null or >= 0 and < SessionAmmoRecord.AmmoTypes && (facts.KeyId is null || facts.Kind.Type == SessionItemType.Key) && facts.WeightFacts.IsValid &&
        // ARC-WORLD-063: a size in cells as the original's art read gives it (at least one cell a side, at most 2^27).
        facts.InventoryWidth is >= 1 and <= SessionItemFacts.MaxInventoryCells && facts.InventoryHeight is >= 1 and <= SessionItemFacts.MaxInventoryCells;

    private static bool Points(IReadOnlyList<int> points) =>
        points.All(point => point is >= 0 and <= SessionScriptPoint.Last) && points.Distinct().Count() == points.Count;
}
