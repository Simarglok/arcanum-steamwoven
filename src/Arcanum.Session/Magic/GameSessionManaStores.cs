using Arcanum.Simulation;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Events;
using Arcanum.Simulation.Magic;

namespace Arcanum.Session;

public sealed partial class GameSessionOwner
{
    /// <summary>ARC-MAGIC-2371 (ledger BC10): the mana store (object field 92) the session holds for <paramref name="entity"/> after a payment drained it
    /// or a recharge restored it, or null when it changed none (the item's own field, the prototype's value for a fresh item, holds it).</summary>
    public int? QueryItemManaStore(string entity)
    {
        ThrowIfDisposed();
        return SessionValidation.Entity(entity) && _durability.ManaStores.TryGetValue(entity, out var store) ? store : null;
    }

    /// <summary>
    /// ARC-MAGIC-2371: the item's mana store (field 92) is written, as the original's payment (0x450420, which writes the drained store back) and its
    /// recharge handler (0x459680, which adds to it with no cap at the prototype's value) write it. <paramref name="baseline"/> is the item's own field,
    /// read only until the session holds a store; a store equal to the current one is <see cref="GameSessionDisposition.NoChange"/>. The store is a plain
    /// 32-bit value as in the original (ARC-MAGIC-2401): any int, a negative one included. Refused for an invalid entity (<see cref="GameSessionFailure.InvalidItem"/>),
    /// a stale version, an item the session deleted (<see cref="GameSessionFailure.ItemNotAvailable"/>), an item it does not track (unless the session already holds its store) and a full store budget (<see cref="GameSessionLimits.MaxManaStores"/>, which no other record shares). One revision.
    /// ARC-MAGIC-2403: the payment's own write (<see cref="WriteWornManaStore"/>) needs no tracking: the original needs no other fact than that a critter wears the item, whatever seed the session has attached for its map. A store the session holds is written on too (the recharge event), tracked or not.
    /// </summary>
    public GameSessionMutationResult WriteItemManaStore(GameSessionVersion expected, string entity, int baseline, int store) =>
        WriteManaStore(expected, entity, baseline, store, worn: false);

    /// <summary>ARC-MAGIC-2403: <see cref="WriteItemManaStore"/> for an item a critter wears (the payment's drain: the host's map names it in a payer's slot), written whatever seeds the session has attached.</summary>
    internal GameSessionMutationResult WriteWornManaStore(GameSessionVersion expected, string entity, int baseline, int store) =>
        WriteManaStore(expected, entity, baseline, store, worn: true);

    private GameSessionMutationResult WriteManaStore(GameSessionVersion expected, string entity, int baseline, int store, bool worn)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(entity)) return new(GameSessionDisposition.Rejected, GameSessionFailure.InvalidItem, Version);
        if (!IsCurrent(expected)) return new(GameSessionDisposition.Rejected, GameSessionFailure.StaleVersion, Version);
        var recorded = _durability.ManaStores.TryGetValue(entity, out var current);
        if (IsItemDestroyed(entity) || !(recorded || worn || TracksItem(entity))) return new(GameSessionDisposition.Rejected, GameSessionFailure.ItemNotAvailable, Version);
        if ((recorded ? current : baseline) == store) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, Version);
        if (!recorded && _durability.ManaStores.Count >= _limits.MaxManaStores) return new(GameSessionDisposition.Rejected, GameSessionFailure.BudgetExceeded, Version);
        if (_revision == long.MaxValue) return new(GameSessionDisposition.Rejected, GameSessionFailure.RevisionExhausted, Version);
        _durability.DrainOrRestoreMana(entity, store);
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, Version);
    }

    /// <summary>
    /// ARC-MAGIC-2371: the recharge event of a drained worn store (0x459590, ledger BC10): with <paramref name="merge"/> an item's pending event takes the amount
    /// (its stamp and deadline stay, a 0 or negative amount too), otherwise (and when none is pending) a new one fires <see cref="SessionEventKinds.ItemRechargeDelayMs"/> on. A full queue schedules none (project bound).
    /// ARC-MAGIC-2400: the event is on the map the PC is on (the original's events live in memory until the PC leaves; TL33), and a merge finds only a pending event of that map: one parked on another map is not in memory.
    /// </summary>
    [OriginalFunction(0x459590, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x459640, OriginalFunctionScope.Partial)]
    internal void ScheduleManaRecharge(string entity, int amount, bool merge)
    {
        if (!SessionValidation.Entity(entity) || entity == SessionEventKinds.AbsentRole) return;
        var map = _actor.Map.RuntimeMap;
        if (merge && _events.QueryPending(SessionEventKinds.ItemRecharge).FirstOrDefault(e => e.Payload.Entities[0].Code == entity && e.Payload.Entities[0].Map == map) is { } pending)
        {
            if (_events.NextSequence == long.MaxValue) return;
            // The callback 0x459640 adds the amount to the pending event's 32-bit field (ARC-MAGIC-2401: it wraps, no bound).
            var sum = unchecked((int)pending.Payload.Values[1] + amount);
            _events.RemoveFirst(SessionEventKinds.ItemRecharge, e => e.Sequence == pending.Sequence);
            _events.ScheduleAt(SessionEventKinds.ItemRecharge, GameEventPayload.Of([new(map, entity)], pending.Payload.Values[0], sum), pending.DeadlineMs);
            return;
        }
        var now = _clock.QueryClockSnapshot().GameTimestampMs;
        if (_events.Count >= _events.Limits.MaxPending || _events.NextSequence == long.MaxValue || now > long.MaxValue - SessionEventKinds.ItemRechargeDelayMs) return;
        if (_events.QueryPending(SessionEventKinds.ItemRecharge).Length >= SessionEventKinds.MaxItemRecharges) return;
        _events.ScheduleAfter(SessionEventKinds.ItemRecharge, GameEventPayload.Of([new(map, entity)], now, amount), SessionEventKinds.ItemRechargeDelayMs, EventClocks(now));
    }

    /// <summary>The pending recharge events of worn mana stores (ARC-MAGIC-2371): the item, the pending amount, the stamp and the deadline, in queue order (the parked ones of other maps too).</summary>
    internal IReadOnlyList<(string Entity, int Pending, long StampMs, long DeadlineMs)> QueryManaRecharges()
    {
        ThrowIfDisposed();
        return Array.AsReadOnly(_events.QueryPending(SessionEventKinds.ItemRecharge)
            .Select(e => (e.Payload.Entities[0].Code, (int)e.Payload.Values[1], e.Payload.Values[0], e.DeadlineMs)).ToArray());
    }

    /// <summary>ARC-MAGIC-2400: the maps the pending recharge events of <paramref name="entity"/> are on (parked ones included), ascending.</summary>
    internal IReadOnlyList<int> QueryManaRechargeMaps(string entity)
    {
        ThrowIfDisposed();
        return Array.AsReadOnly(_events.QueryPending(SessionEventKinds.ItemRecharge).Where(e => e.Payload.Entities[0].Code == entity)
            .Select(e => e.Payload.Entities[0].Map).Order().ToArray());
    }

    // ARC-MAGIC-2400 (ledger BC10, TL33): the PC changes map, so the pending recharge events of the items that travel go with them: the PC's own (pack and worn) and those of the travelling followers
    // (the filter 0x45C500 counts the PC, its followers and their inventories as travellers). The other events stay on the map they are on, as the original parks them in that map's file; they fire when
    // the PC is back, late. A destroyed item travels nowhere (its events are removed with it).
    private HashSet<string> TravellingRechargeItems(IReadOnlySet<string> followers)
    {
        var items = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pending in _events.QueryPending(SessionEventKinds.ItemRecharge))
        {
            var item = pending.Payload.Entities[0].Code;
            if (HeldByTravellers(item, followers)) items.Add(item);
        }
        return items;
    }

    // An item the PC or a travelling follower holds goes with it (0x4D3760 lists the travellers' inventories).
    internal bool HeldByTravellers(string item, IReadOnlySet<string> followers) => Locate(item) is { } entry &&
        (entry.Place is SessionObjectPlace.HeroPack or SessionObjectPlace.HeroWorn ||
         entry.Place is SessionObjectPlace.NpcList or SessionObjectPlace.SeedHolder && entry.Holder is { } holder && followers.Contains(holder));

    // The recharge event (kind 0x17; 0x459680): units = elapsed game seconds / 120 (at least 1), restored = min(pending, 2 × units) added to the store with no cap at the prototype's value,
    // the rest scheduled again without merging. An item the session deleted, or one whose store it never changed (a pending 0 only), has nothing to restore and the event ends.
    // The store is a plain 32-bit value (ARC-MAGIC-2401): a negative pending amount is restored as it is (min(pending, 2 × units) is a signed compare), so the store goes back to its old negative value and nothing is
    // scheduled again; the sum wraps as the original's 32-bit add does.
    internal GameEventHandlerOutcome FireItemRecharge(GameEventFiring firing)
    {
        var entity = firing.Event.Payload.Entities[0].Code;
        if (IsItemDestroyed(entity) || !_durability.ManaStores.TryGetValue(entity, out var store)) return GameEventHandlerOutcome.Completed;
        var pending = (int)firing.Event.Payload.Values[1];
        var elapsed = (int)Math.Min((firing.NowMs - firing.Event.Payload.Values[0]) / 1000, int.MaxValue);
        var (restored, remaining) = SpellCostRules.Recharge(elapsed, pending);
        var written = WriteItemManaStore(Version, entity, store, unchecked(store + restored));
        // A store the session cannot write (the item was deleted, a stale revision counter) ends the event: the points are not held anywhere else.
        if (written.Disposition == GameSessionDisposition.Rejected) return written.Failure == GameSessionFailure.RevisionExhausted ? GameEventHandlerOutcome.Refused : GameEventHandlerOutcome.Completed;
        if (remaining > 0) ScheduleManaRecharge(entity, remaining, merge: false);
        return GameEventHandlerOutcome.Completed;
    }

    /// <summary>
    /// ARC-MAGIC-014: a spell payment's fatigue (<see cref="SpellPayment.FatigueDamageAdded"/>, the cast host's payment of a run's
    /// stage or a reflection): the payer's fatigue damage grows by it through the life domain, as the original's payment writes it
    /// (0x450420; losing consciousness ends a subturn like any life step). 1..1,000,000.
    /// </summary>
    public SessionLifeResult PaySpellFatigue(GameSessionVersion expected, SessionLifeTarget payer, int fatigue)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(payer);
        return Life(expected, payer, fatigue is >= 1 and <= LifeLimits.MaxAmount, (state, facts, _) => LifeRules.ChargeFatigue(state, facts, fatigue));
    }

    /// <summary>ARC-MAGIC-022: the spell charges (field 0x69) the session left on <paramref name="entity"/> after spending some, or null
    /// when it spent none (the item's own field holds them). A charge left also means the item's magical flag (0x4) is set.</summary>
    public int? QueryItemCharges(string entity)
    {
        ThrowIfDisposed();
        return SessionValidation.Entity(entity) && _durability.Charges.TryGetValue(entity, out var left) ? left : null;
    }

    /// <summary>
    /// ARC-MAGIC-022: a spell payment's spent charge (<see cref="SpellPayment.ChargeSpent"/>, the cast host's payment of an item source):
    /// one of the item's positive charges goes, from the session's count or else <paramref name="baseline"/> (the item's own field), and
    /// the item is marked magical (0x450420, ledger DV1). Refused for an invalid entity, a baseline outside 1..1,000,000 while the session
    /// holds no count
    /// (<see cref="GameSessionFailure.InvalidItem"/>), a stale version, an item the session deleted
    /// (<see cref="GameSessionFailure.ItemNotAvailable"/>), the 65,537th count (<see cref="GameSessionLimits.MaxItemCharges"/>, which no other record shares) and an exhausted revision counter.
    /// ARC-MAGIC-2434: the original's payment always writes field 105 of the source it was given, so the spend needs no tracking: the host's item lookup names the item, whatever seed
    /// the session has attached, and a full durability budget cannot lose it. No charge left is NoChange (the payment refuses that before it spends). One revision.
    /// </summary>
    public GameSessionMutationResult SpendItemCharge(GameSessionVersion expected, string entity, int baseline)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(entity)) return new(GameSessionDisposition.Rejected, GameSessionFailure.InvalidItem, Version);
        var recorded = _durability.Charges.TryGetValue(entity, out var left);
        // The baseline matters only until the session holds a count.
        if (!recorded && baseline is < 1 or > SessionItemUseLimits.MaxUses) return new(GameSessionDisposition.Rejected, GameSessionFailure.InvalidItem, Version);
        if (!IsCurrent(expected)) return new(GameSessionDisposition.Rejected, GameSessionFailure.StaleVersion, Version);
        if (IsItemDestroyed(entity)) return new(GameSessionDisposition.Rejected, GameSessionFailure.ItemNotAvailable, Version);
        var current = recorded ? left : baseline;
        if (current <= 0) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, Version);
        if (!recorded && _durability.Charges.Count >= _limits.MaxItemCharges) return new(GameSessionDisposition.Rejected, GameSessionFailure.BudgetExceeded, Version);
        if (_revision == long.MaxValue) return new(GameSessionDisposition.Rejected, GameSessionFailure.RevisionExhausted, Version);
        _durability.SpendCharge(entity, current - 1);
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, Version);
    }

    /// <summary>
    /// ARC-MAGIC-1146 (the Recharge component): the item's spell charges (field 0x69) grow by <paramref name="amount"/>, not above <paramref name="maximum"/> and only while they are below it: from the session's count
    /// or else <paramref name="baseline"/> (the item's own field), as <see cref="SpendItemCharge"/> keeps it. A count that already reaches the maximum is <see cref="GameSessionDisposition.NoChange"/>, as is a sum equal to it.
    /// Refused for an invalid entity, a baseline or a resulting count outside the saved bounds 0..1,000,000 (<see cref="GameSessionFailure.InvalidItem"/>; the original's negative count, unlimited charges, is not kept by the session),
    /// a stale version, an item the session deleted (<see cref="GameSessionFailure.ItemNotAvailable"/>), a full charge budget (<see cref="GameSessionLimits.MaxItemCharges"/>) and an exhausted revision counter. One revision.
    /// ARC-MAGIC-2443: the original's handler always writes field 105 of an item target, so the recharge asks no tracked item: the host's item lookup names the item and its own field is the baseline, whatever map seed the session has attached (as <see cref="SpendItemCharge"/>, ARC-MAGIC-2434). Like a spent charge, a recorded count also marks the item magical
    /// when the host reads it (<see cref="QueryItemCharges"/>): the original's recharge writes the field only.
    /// </summary>
    public GameSessionMutationResult RechargeItemCharges(GameSessionVersion expected, string entity, int baseline, int amount, int maximum)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(entity)) return new(GameSessionDisposition.Rejected, GameSessionFailure.InvalidItem, Version);
        var recorded = _durability.Charges.TryGetValue(entity, out var left);
        var current = recorded ? left : baseline;
        if (current is < 0 or > SessionItemUseLimits.MaxUses) return new(GameSessionDisposition.Rejected, GameSessionFailure.InvalidItem, Version);
        if (!IsCurrent(expected)) return new(GameSessionDisposition.Rejected, GameSessionFailure.StaleVersion, Version);
        if (IsItemDestroyed(entity)) return new(GameSessionDisposition.Rejected, GameSessionFailure.ItemNotAvailable, Version);
        // 0x454920: charges that already reach the maximum are left alone; below it the sum is clipped at the maximum.
        if (current >= maximum) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, Version);
        var sum = (int)Math.Min((long)current + amount, maximum);
        if (sum is < 0 or > SessionItemUseLimits.MaxUses) return new(GameSessionDisposition.Rejected, GameSessionFailure.InvalidItem, Version);
        if (sum == current) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, Version);
        if (!recorded && _durability.Charges.Count >= _limits.MaxItemCharges) return new(GameSessionDisposition.Rejected, GameSessionFailure.BudgetExceeded, Version);
        if (_revision == long.MaxValue) return new(GameSessionDisposition.Rejected, GameSessionFailure.RevisionExhausted, Version);
        _durability.Recharge(entity, sum);
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, Version);
    }
}
