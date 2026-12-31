using Arcanum.Simulation.Items;

namespace Arcanum.Session;

// What comes in coins and units: the hero's gold, the gold piles and the ammunition stacks. The hero's pile is a counter; any other pile or stack of a map's data keeps the count of its
// map row until the session first changes it, so the methods below are given the stack or the count as the caller sees it. The callers check that a sum fits an int.
internal sealed partial class InventoryDomain
{
    private readonly SortedDictionary<string, int> _piles = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, SessionAmmoRecord> _ammo = new(StringComparer.Ordinal);

    /// <summary>The hero's coins.</summary>
    internal int Gold { get; private set; }

    /// <summary>The coins of every gold pile the session made or changed, by entity.</summary>
    internal IReadOnlyDictionary<string, int> Piles => _piles;

    /// <summary>The type and units of every ammunition stack the session holds, made or changed, by entity.</summary>
    internal IReadOnlyDictionary<string, SessionAmmoRecord> Ammo => _ammo;

    /// <summary>Told a stack before its units are written (a stack that grows in place enters no list, WEA1).</summary>
    internal Action<SessionAmmoRecord>? StackChanging { get; private set; }

    // ---- the hero's gold ----

    /// <summary>A new game begins with this much gold.</summary>
    internal void StartWithGold(int coins) => Gold = coins;

    /// <summary>A new hero begins with the items of its kit, kit:1 the first, an ammunition pile with its units, what the background gave identified. False for a kit no hero can have: too many items, an item of a type or with facts no kit
    /// holds, ammunition without its units (or units on another item), a second pile of one prototype (the host folds them, <see cref="SessionHeroKitItem.Add"/>).</summary>
    internal bool StartWithKit(IReadOnlyList<SessionHeroKitItem>? kit, GameSessionLimits limits)
    {
        if (kit is null || kit.Count > limits.MaxPcItems) return false;
        foreach (var item in kit.ToArray())
        {
            if (item is null || !Enum.IsDefined(item.Kind.Type) || !StartAdmitted(item.Kind.Type) || !item.Weight.IsValid || (item.Kind.Type == SessionItemType.Ammo) != item.Ammunition is not null) return false;
            var entity = HeroDomain.KitEntity(Kit.Count);
            if (item.Ammunition is { } units)
            {
                if (!units.IsValid || _ammo.Count >= limits.MaxAmmoRecords || Kit.Any(held => held.Kind.Type == SessionItemType.Ammo && held.Kind.Prototype == item.Kind.Prototype)) return false;
                AddStack(new(entity, units.AmmoType, units.Units));
            }
            Add(new SessionKitItem(entity, item.Kind));
            Weigh(entity, item.Weight);
            if (item.Identified) Identify(entity);
        }
        return true;
    }

    /// <summary>The hero gets coins.</summary>
    internal void GainGold(int coins) => Gold += coins;

    /// <summary>The hero parts with coins: paid, dropped, thrown or lost.</summary>
    internal void LoseGold(int coins) => Gold -= coins;

    /// <summary>The hero pays from the count read before a script ran, as the original writes it back: what the script gave or took is overwritten.</summary>
    internal void PayGoldOutOf(int held, int coins) => Gold = held - coins;

    // ---- gold piles ----

    /// <summary>A new gold pile holds these coins.</summary>
    internal void AddPile(string entity, int coins) => SetPile(entity, coins);

    /// <summary>Coins are paid out of a pile that held this many; at least one stays (an emptied pile is destroyed).</summary>
    internal void TakeFromPile(string entity, int held, int coins) => SetPile(entity, held - coins);

    /// <summary>Coins join a pile that held this many. Returns what it holds now.</summary>
    internal int PayIntoPile(string entity, int held, int coins) => SetPile(entity, held + coins);

    private int SetPile(string entity, int coins)
    {
        _piles[entity] = coins;
        _listedFactWrites++;
        return coins;
    }

    // ---- ammunition ----

    /// <summary>A stack comes into the session's keeping with its units: a new one, or one of a map's data that somebody takes.</summary>
    internal void AddStack(SessionAmmoRecord stack)
    {
        StackChanging?.Invoke(stack);
        _ammo[stack.Entity] = stack;
        _listedFactWrites++;
    }

    /// <summary>Units are spent or split off a stack; at least one stays (an emptied stack is destroyed).</summary>
    internal void TakeUnits(SessionAmmoRecord stack, int units) => AddStack(stack with { Units = stack.Units - units });

    /// <summary>Units join a stack.</summary>
    internal void JoinUnits(SessionAmmoRecord stack, int units) => AddStack(stack with { Units = stack.Units + units });

    // ---- two stacks become one ----

    /// <summary>The gold or ammunition an item on the ground or of an attached map's data is, as <see cref="StackMergeRules"/> compares it; null for any other item and for one whose count is unknown or below 1.</summary>
    internal ItemStack? StackOf(string entity)
    {
        var facts = _seeds.Values.Select(seed => seed.Items.GetValueOrDefault(entity)?.Facts).FirstOrDefault(found => found is not null);
        if ((PlacedItem(entity)?.Kind ?? facts?.Kind) is not { Type: SessionItemType.Gold or SessionItemType.Ammo } kind) return null;
        var units = kind.Type == SessionItemType.Gold ? _piles.TryGetValue(entity, out var coins) ? coins : facts?.Quantity : AmmoRecordOf(entity, facts)?.Units;
        return units is >= 1 and var count ? new(kind.Prototype, count) : null;
    }

    /// <summary>All coins or units of one stack go into another of its prototype. The caller chose the two by <see cref="StackOf"/> and <see cref="StackMergeRules.Target"/>, and destroys the emptied one.</summary>
    internal void MergeStack(string into, string from)
    {
        var (held, added) = (StackOf(into)!.Value.Units, StackOf(from)!.Value.Units);
        var facts = _seeds.Values.Select(seed => seed.Items.GetValueOrDefault(into)?.Facts).FirstOrDefault(found => found is not null);
        if (AmmoRecordOf(into, facts) is { } stack) JoinUnits(stack, added);
        else PayIntoPile(into, held, added);
    }

    private SessionAmmoRecord? AmmoRecordOf(string entity, SessionItemFacts? facts) =>
        _ammo.TryGetValue(entity, out var tracked) ? tracked : facts is { AmmoType: { } type, Quantity: { } units } ? new(entity, type, units) : null;

    /// <summary>A gold pile, an ammunition stack or a key ring is gone, with what it held.</summary>
    internal void ForgetStack(string entity)
    {
        if (_ammo.Remove(entity) | _piles.Remove(entity) | _keyRings.Remove(entity)) _listedFactWrites++;
    }

    // ---- reading ----

    /// <summary>ARC-WORLD-066: an item's facts with its tracked ammunition units (a made or placed stack's type and units, a seed
    /// stack's changed units), a gold pile's coins, a key's number or a ring's; any other item's facts unchanged.</summary>
    internal SessionItemFacts WithAmmo(string entity, SessionItemFacts facts) =>
        _ammo.TryGetValue(entity, out var stack) ? facts with { AmmoType = stack.AmmoType, Quantity = stack.Units }
        // ARC-WORLD-071: a tracked gold pile's coins too.
        : _piles.TryGetValue(entity, out var coins) ? facts with { Quantity = coins } : WithKeys(entity, facts);

    // ---- restore ----

    // The piles by entity in ordinal order.
    private GameSessionFailure RestorePiles(IReadOnlyList<SessionGoldRecord> saved, IReadOnlySet<string> destroyed)
    {
        string? lastPile = null;
        foreach (var pile in saved)
        {
            // A move that empties a pile destroys it, so a tracked pile holds a coin or more.
            if (!SessionValidation.Entity(pile.Entity) || lastPile is not null && string.CompareOrdinal(lastPile, pile.Entity) >= 0 || pile.Quantity < 1 ||
                destroyed.Contains(pile.Entity)) return GameSessionFailure.InvalidSnapshot;
            lastPile = pile.Entity;
            _piles[pile.Entity] = pile.Quantity;
        }
        return GameSessionFailure.None;
    }

    private GameSessionFailure RestoreAmmo(IReadOnlyList<SessionAmmoRecord> saved, GameSessionLimits limits, IReadOnlySet<string> destroyed)
    {
        // ARC-WORLD-066: the ammunition stacks by entity in ordinal order, within the budget, each of a type 0..3 with 0 or more units and
        // not deleted; every ammunition item the hero holds or placed, and every one added to an NPC, has its stack; a stack of the
        // hero's, the NPC store's or a placed item is of an ammunition item.
        if (saved.Count > limits.MaxAmmoRecords) return GameSessionFailure.BudgetExceeded;
        string? last = null;
        foreach (var stack in saved)
        {
            if (!SessionValidation.Entity(stack.Entity) || last is not null && string.CompareOrdinal(last, stack.Entity) >= 0 ||
                stack.AmmoType is < 0 or >= SessionAmmoRecord.AmmoTypes || stack.Units < 0 || destroyed.Contains(stack.Entity))
                return GameSessionFailure.InvalidSnapshot;
            last = stack.Entity;
            _ammo[stack.Entity] = stack;
        }
        var tracked = Kit.Select(item => (item.Entity, item.Kind)).Concat(Pc.Select(item => (item.Entity, item.Kind))).Concat(Made.Select(item => (item.Entity, item.Kind)))
            .Concat(Placed.Select(item => (item.Entity, item.Kind)))
            .Concat(Lists.All.Select(item => (item.Entity, item.Kind)));
        foreach (var (entity, kind) in tracked)
            if ((kind.Type == SessionItemType.Ammo) != _ammo.ContainsKey(entity)) return GameSessionFailure.InvalidSnapshot;
        return GameSessionFailure.None;
    }
}
