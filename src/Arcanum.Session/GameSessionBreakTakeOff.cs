using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Magic;

namespace Arcanum.Session;

public sealed partial class GameSessionOwner
{
    /// <summary>
    /// ARC-SCRIPT-4264: the item spell executors of the host, which the take-off of a worn item that breaks needs for its wield-off item spells (<see cref="ISessionItemTriggers.Withdraw"/>); null
    /// when the host has none, and then an item that needs them leaves its slot with no events. Never saved.
    /// </summary>
    public Func<ISessionItemTriggers?>? StandingItemTriggers { get; set; }

    /// <summary>
    /// ARC-SCRIPT-4264 (ledger IB2, IBS3, BTO1–BTO6; the item branch of the break, 0x43F1C0): a first break of a worn item takes it off before the BUST point. The unwield (0x464C80) is the normal
    /// take-off: the no-drop and insert checks, wield-off item spells (before the points, ARC-SCRIPT-4273), then points 25, 28 and 21 with the holder as triggerer and no answer read. When it is refused the item is dropped on the
    /// holder's tile (0x461A70, distance 0: point 5 first, then the no-drop check, then the removal's 25 and 28; no 21). The hero's goes through <see cref="Unequip"/> and <see cref="DropHeroItem"/>;
    /// an NPC's through <see cref="NpcWearerScripts"/> and the critical's drop, without which context nothing moves.
    /// The lines the item scripts print go to <see cref="ItemRunOutput"/> (ARC-SCRIPT-4694 for the hero's).
    /// </summary>
    private void TakeOffBroken(string entity, ItemCondition condition)
    {
        if (_equipment.SlotOf(entity) is { } slot) TakeOffBrokenHero(slot, entity);
        else TakeOffBrokenNpc(entity, condition);
    }

    private void TakeOffBrokenHero(EquipmentSlot slot, string entity)
    {
        var worn = _equipment.Worn[slot];
        var scripts = Asked(HeroWearerScripts, nameof(HeroWearerScripts));
        var triggers = Asked(StandingItemTriggers, nameof(StandingItemTriggers));
        var off = Unequip(Version, slot, _ => SessionInsertVerdict.Accepted, scripts, triggers);
        TellHeroLines(off.Messages);
        // Only the original's refusals lead to the drop: a refusal of the session's own (no script or spell host, a run it cannot apply) does not.
        if (off.Failure is GameSessionFailure.WearRefused or GameSessionFailure.InsertRefused && HeldKind(entity) is { } kind)
            TellHeroLines(DropHeroItem(Version, entity, new SessionGridMoveItem(kind, worn.Item.NoDrop, worn.ScriptPoints), scripts, triggers).Messages);
        // The worn record never holds a broken item (the restore refuses one): what neither step moved leaves the slot with no events. The original keeps a no-drop item worn (BTO3), which no
        // installed wearable is (BTO1).
        if (_equipment.Worn.TryGetValue(slot, out var left) && left.Entity == entity)
        {
            _equipment.Worn.Remove(slot);
            if (_revision != long.MaxValue) Revise();
        }
    }

    private void TakeOffBrokenNpc(string entity, ItemCondition condition)
    {
        // A companion carried from another map holds its items in that map's seed.
        var holder = _inventory.NpcOf(entity) ?? _inventory.Seeds.Values.Select(listing => listing.HolderOf.GetValueOrDefault(entity)).FirstOrDefault(of => of is not null);
        if (holder is not null) TakeOffNpcWornItem(holder, entity, condition, unwield: true, drop: true);
    }

    /// <summary>
    /// ARC-SCRIPT-4679 (ledger TR3, a step of <see cref="SessionSpellCaster"/>'s Trait apply): the apply takes every worn item off an NPC, the slots 1000 to 1008 in order, before the new body is set.
    /// Each item is taken off into its pack as a broken item is (<see cref="TakeOffNpcWornItem"/>: points 25, 28 and 21 at their lines), twice as the original calls the take-off (a script that
    /// wears an item again is answered by the second); one still worn after both is dropped once on the NPC's tile, and what the drop refuses (a no-drop item) stays worn. Without the NPC's
    /// script context (<see cref="NpcWearerScripts"/>) nothing moves.
    /// </summary>
    internal void TakeOffNpcWorn(string npc)
    {
        foreach (var slot in Enum.GetValues<EquipmentSlot>())
        {
            SessionInventoryItem? Held() => QueryHolderItems(npc)?.FirstOrDefault(listed => listed.Facts.Worn && listed.Facts.InventoryLocation == (int)slot);
            for (var pass = 0; pass < 2 && Held() is { } item; pass++)
                TakeOffNpcWornItem(npc, item.Entity, _durability.Records.GetValueOrDefault(item.Entity), unwield: true, drop: false);
            if (Held() is { } stays) TakeOffNpcWornItem(npc, stays.Entity, _durability.Records.GetValueOrDefault(stays.Entity), unwield: false, drop: true);
        }
    }

    /// <summary>
    /// ARC-SCRIPT-4683 (TR3): the same apply over the hero's worn items. Each is taken off twice as the original calls the take-off (<see cref="Unequip"/> with the hero's script and spell hosts); one still
    /// worn after that is dropped once on the hero's tile (<see cref="DropHeroItem"/>), which refuses a no-drop item. A refusal of the session's own (no script or spell host) drops nothing. The lines the item
    /// scripts print go to <see cref="ItemRunOutput"/>.
    /// </summary>
    internal void TakeOffHeroWorn()
    {
        foreach (var slot in Enum.GetValues<EquipmentSlot>())
        {
            if (!_equipment.Worn.ContainsKey(slot)) continue;
            var scripts = Asked(HeroWearerScripts, nameof(HeroWearerScripts));
            var triggers = Asked(StandingItemTriggers, nameof(StandingItemTriggers));
            var failure = GameSessionFailure.None;
            for (var pass = 0; pass < 2 && _equipment.Worn.ContainsKey(slot); pass++)
            {
                var off = Unequip(Version, slot, _ => SessionInsertVerdict.Accepted, scripts, triggers);
                failure = off.Failure;
                TellHeroLines(off.Messages);
            }
            if (_equipment.Worn.TryGetValue(slot, out var stays) && failure is GameSessionFailure.None or GameSessionFailure.WearRefused or GameSessionFailure.InsertRefused &&
                HeldKind(stays.Entity) is { } kind)
                TellHeroLines(DropHeroItem(Version, stays.Entity, new SessionGridMoveItem(kind, stays.Item.NoDrop, stays.ScriptPoints), scripts, triggers).Messages);
        }
    }

    // The lines a take-off or drop of the hero's own made with a script host given (the calls return them, they are not delivered as a standing host's are).
    private void TellHeroLines(IReadOnlyList<SessionScriptMessage> lines)
    {
        if (lines.Count == 0) return;
        try { ItemRunOutput?.Invoke(lines, []); }
        catch (Exception error) when (SessionHostErrors.Caught(error, nameof(ItemRunOutput))) { }
    }

    // One worn item of an NPC: the unwield (0x464C80) and/or the drop (0x461AB0), which with both comes only when the unwield refuses.
    private void TakeOffNpcWornItem(string holder, string entity, ItemCondition condition, bool unwield, bool drop)
    {
        if (QueryHolderItems(holder)?.FirstOrDefault(listed => listed.Entity == entity) is not { } item || !item.Facts.Worn ||
            Asked(() => NpcWearerScripts?.Invoke(holder), nameof(NpcWearerScripts)) is not { } wearer || !NpcHolderSeed(holder, out var map, out var seed, out _)) return;
        // The take-off needs the NPC's worn record: one that does not fit the saved budget moves nothing and runs nothing.
        if (!_inventory.NpcWorn.ContainsKey(holder) && _inventory.NpcWorn.Count >= SessionInventoryState.MaxNpcWorn) return;
        var slot = (EquipmentSlot)item.Facts.InventoryLocation;
        var noDrop = HolderItemNoDrop(seed, item);
        // The insert check (0x466510) of the NPC's own pack: its whole load against its carry weight (a levelled follower's by its saved sheet, ARC-COMBAT-5590), then a free place.
        var stats = NpcStatsOverSheet(holder, wearer.Stored);
        var refused = noDrop || (stats.Count > 0 && QueryNpcCarry(map, wearer.Target, stats, stats[0]) is { } carry && carry.Weight > carry.CarryWeight) ||
            HolderFreeSlotFor(holder, item with { Facts = item.Facts with { InventoryLocation = -1 } }, container: false) < 0;
        var triggers = Asked(StandingItemTriggers, nameof(StandingItemTriggers));
        if (!unwield || refused)
        {
            if (!drop) return;
            var side = new SessionWearSide
            {
                Life = wearer.Target,
                Worn = new Dictionary<EquipmentSlot, SessionWearItem> { [slot] = new(entity, condition) { NoDrop = noDrop } },
            };
            var steps = new List<SessionCriticalStep>();
            var failure = GameSessionFailure.None;
            // ARC-SCRIPT-4286 (BTO4): the unwear executor runs inside the drop, before points 25 and 28; what it ran could have moved the item, which must still be the NPC's worn item.
            bool Unwear()
            {
                if (triggers is null) return true;
                if (_revision >= long.MaxValue - 64) return false;
                triggers.Withdraw(ItemSpellTriggerRules.Unwear, entity, holder);
                ThrowIfDisposed();
                return QueryHolderItems(holder)?.FirstOrDefault(listed => listed.Entity == entity) is { Facts.Worn: true };
            }
            Drop(SessionCriticalStepKind.DropWeapon, DamageRecipient.Target, side, slot, _holderCells?.Invoke(holder), null, steps, ref failure, Unwear);
            // The removal's spell steps, as the hero's drop makes them.
            if (steps.Any(step => step.Outcome == SessionCriticalStepOutcome.Dropped)) triggers?.Remove(entity, holder);
            // A drop refused (point 5, the no-drop flag) or one the session cannot make leaves the item with the NPC.
            return;
        }
        // ARC-SCRIPT-4273 (BTO4): the unwear executor comes before points 25, 28 and 21, as the hero's take-off (<see cref="Unequip"/>) runs it.
        triggers?.Withdraw(ItemSpellTriggerRules.Unwear, entity, holder);
        // What the executor ran could have moved the item: it must still be the NPC's worn item.
        if (triggers is not null && QueryHolderItems(holder)?.FirstOrDefault(listed => listed.Entity == entity) is not { Facts.Worn: true }) return;
        var facts = WithWieldScripts(entity, item.Facts, wearer.Host);
        var points = EquipmentDomain.MovePoints(facts.ScriptPoints);
        // ARC-SCRIPT-4471 (ledger IAT35; exe 0x464C80 → 0x466E00 → 0x467860, 0x466640): the item leaves its worn place first, then 25 and 28 run at their lines, then the item goes into the pack and 21 runs.
        // ARC-SCRIPT-4611: whatever map is shown; with the revision budget spent the item is taken off with no script run.
        if (points.Count > 0 && _revision < long.MaxValue - 4 - TransferMoveRevisions)
        {
            TakeOffBrokenNpcAtLine(holder, entity, facts, points, wearer);
            return;
        }
        UnwearNpcItem(holder, entity);
        StoreInsertPlace(holder, entity);
        MarkCheckWield(holder);
        if (_revision != long.MaxValue) Revise();
    }

    // ARC-SCRIPT-4471 (IAT35): the NPC's accepted take-off in the original's order. The item is unworn and its place noted (check-wield bit, 0x467860) before 25 and 28; the pack insertion (0x466640: place, bit again) and
    // point 21 follow. The original inserts into the holder captured before the scripts whatever they did; here an item a script destroyed or took out of the NPC's list is not inserted (a Steamwoven limit: the
    // list has no off-list state, so 25 and 28 see the item unworn in the pack). A script never undoes the move (IAD4).
    private void TakeOffBrokenNpcAtLine(string holder, string entity, SessionItemFacts facts, IReadOnlyList<int> points, SessionNpcWieldScripts wearer)
    {
        UnwearNpcItem(holder, entity);
        MarkCheckWield(holder);
        Revise();
        var runs = new ItemScriptRuns(this, wearer.Host, _actor.Map.RuntimeMap, new Dictionary<string, int>(StringComparer.Ordinal) { [entity] = facts.Complexity }) { NpcTriggerer = true };
        bool Listed() => !IsItemDestroyed(entity) && QueryHolderItems(holder)?.Any(held => held.Entity == entity) == true;
        if (points.Contains(SessionScriptPoint.WieldOff)) runs.Run(SessionScriptPoint.WieldOff, entity, holder, null);
        if (runs.Failure == GameSessionFailure.None && points.Contains(SessionScriptPoint.RemoveItem) && !IsItemDestroyed(entity)) runs.Run(SessionScriptPoint.RemoveItem, entity, holder, null);
        ThrowIfDisposed();
        if (runs.Failure == GameSessionFailure.None && Listed())
        {
            StoreInsertPlace(holder, entity);
            MarkCheckWield(holder);
            if (_revision != long.MaxValue) Revise();
            if (points.Contains(SessionScriptPoint.InsertItem)) runs.Run(SessionScriptPoint.InsertItem, entity, holder, null);
        }
        ThrowIfDisposed();
        var planned = runs.Changes;
        runs.FinishAtLine();
        ThrowIfDisposed();
        if (planned && _revision != long.MaxValue) Revise();
        try { ItemRunOutput?.Invoke(runs.Messages, runs.EyeCandies); }
        catch (Exception error) when (SessionHostErrors.Caught(error, nameof(ItemRunOutput))) { }
    }

    // The caller of Asked goes into the report: Asked itself says nothing about the place.
    private static T? Asked<T>(Func<T?>? ask, string hook, [System.Runtime.CompilerServices.CallerMemberName] string caller = "") where T : class
    {
        try { return ask?.Invoke(); }
        catch (Exception error) when (SessionHostErrors.Caught(error, hook, caller)) { return null; }
    }
}
