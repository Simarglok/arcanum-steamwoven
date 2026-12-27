using Arcanum.Simulation.Equipment;

namespace Arcanum.Session;

public sealed partial class GameSessionOwner
{
    /// <summary>
    /// ARC-SCRIPT-4412 (ledger IAT38): the hero's best-wield. The original's best-item call for a
    /// slot takes an item that fails the wear check off (the unwield), chooses over what the hero then has and wields the choice (the equip move, also when it is already worn; no
    /// choice in the weapon slot takes the weapon off again), so here each slot's moves are the public <see cref="Unequip"/> and <see cref="Equip"/> made one after the other: every move is made
    /// first and its item scripts run at their lines (ledger IAT23), and the choice of a slot is made over the lists, worn items and values the earlier moves' scripts left, as the original reads them
    /// live. A step the rules or the insert check refuse leaves its slot as it is and the call goes on. A script run refused after lines applied keeps them and never undoes the move (IAD4): the call
    /// goes on and names the first such failure. The item spells of what moves run through the host's standing executors (<see cref="StandingItemTriggers"/>), as in a wear of the player's: the wear executor of
    /// the choice, which is then marked (<see cref="SessionWornItem.ItemSpells"/>), and the unwear of what leaves the slot. Without them a chosen item with item spells is not wielded: its step names it and, when an
    /// item was taken off first (it failed the wear check, as in the original), the slot stays empty. Difference: the original reads the list's count once before the take-off, this re-reads the list. A failure that leaves the session unable to go on (stale version, no revisions left) ends the call there.
    /// </summary>
    /// <remarks>Exe: 0x4654F0, 0x465170, 0x464C50 → 0x464C80, 0x464AE0; the executors 0x4CB7D0 (inside 0x4677B0) and 0x4CBFC0 (inside 0x467CB0).</remarks>
    private EquipBestResult BestAtLine(SessionWearableLookup items, SessionWieldArtCheck artCheck, SessionInsertCheck insertCheck, IReadOnlyList<EquipmentSlot> slots, bool emptyOnly,
        SessionWieldTarget? target, ISessionItemScriptHost scripts)
    {
        var started = _revision;
        var triggers = Asked(StandingItemTriggers, nameof(StandingItemTriggers));
        ThrowIfDisposed();
        var steps = new List<SessionEquipBestStep>();
        var runs = new List<SessionItemScriptRun>();
        var messages = new List<SessionScriptMessage>();
        var scriptFailure = GameSessionFailure.None;

        EquipBestResult End(GameSessionFailure stop)
        {
            ThrowIfDisposed();
            var moved = _revision != started;
            var result = stop != GameSessionFailure.None && !moved ? RejectBest(stop) : new EquipBestResult(
                moved ? GameSessionDisposition.Changed : GameSessionDisposition.NoChange, stop != GameSessionFailure.None ? stop : scriptFailure, Array.AsReadOnly(steps.ToArray()), Version);
            return result with
            {
                Messages = messages.AsReadOnly(), Scripts = runs.AsReadOnly(), EyeCandies = runs.SelectMany(run => run.Run.Effects.EyeCandies).ToArray(),
            };
        }

        void Absorb(EquipmentMutationResult result)
        {
            runs.AddRange(result.Scripts);
            messages.AddRange(result.Messages);
            if (result.Disposition == GameSessionDisposition.Changed && result.Failure != GameSessionFailure.None && scriptFailure == GameSessionFailure.None) scriptFailure = result.Failure;
        }

        // A refusal of the rules or the insert check ends the step only; any other rejection ends the call.
        GameSessionFailure Refusal(EquipmentMutationResult result, EquipBestStepRecord step, string unsupported)
        {
            switch (result.Failure)
            {
                case GameSessionFailure.WearRefused: step.Refusal = result.Refusal; return GameSessionFailure.None;
                case GameSessionFailure.InsertRefused: step.Verdict = result.Verdict; return GameSessionFailure.None;
                case GameSessionFailure.ItemEffectUnsupported: step.Unsupported = unsupported; step.Failure = result.Failure; return GameSessionFailure.None;
                default: return result.Failure;
            }
        }

        GameSessionFailure TakeOff(EquipmentSlot slot, string occupant, EquipBestStepRecord step)
        {
            var result = Unequip(Version, slot, insertCheck, scripts, triggers);
            Absorb(result);
            if (result.Disposition == GameSessionDisposition.Rejected) return Refusal(result, step, occupant);
            if (result.Disposition == GameSessionDisposition.Changed && !_equipment.Worn.ContainsKey(slot)) step.TakenOff = occupant;
            return GameSessionFailure.None;
        }

        BestPlan Read()
        {
            BestPlan plan = null!;
            plan = new BestPlan(this, _equipment.CopyToPlan(), HeroWearer(), HeroChooser(), (slot, item) => artCheck(slot, item, plan.WornFacts()),
                worn => HeroInsertVerdict(insertCheck(new SessionInventoryItem(worn.Entity, CarriedFacts(worn.Entity, worn.Item.MagickTechComplexity))), worn.Item.MagickTechComplexity));
            plan.Collect(items);
            return plan;
        }

        GameSessionFailure Slot(EquipmentSlot slot, EquipBestStepRecord step)
        {
            var plan = Read();
            int? keptWorth = null;
            if (plan.Worn.TryGetValue(slot, out var current))
            {
                // WB1 (ARC-SCRIPT-4039): an item that still passes the wear check stays on; only outside the weapon slot is its worth the bar to beat.
                if (!plan.Eligible(plan.Facts[current.Entity], slot))
                {
                    var stop = TakeOff(slot, current.Entity, step);
                    if (stop != GameSessionFailure.None) return stop;
                    // A refused take-off (no room, no-drop) does not end the slot: the original clears the bar to beat, chooses and wields, and the move swaps the occupant out (0x465170, 0x464AE0).
                    if (_equipment.Worn.TryGetValue(slot, out var left) && left.Entity != current.Entity) return GameSessionFailure.None;
                }
                else if (slot != EquipmentSlot.Weapon) keptWorth = EquipmentChoice.Worth(plan.Candidate(current.Entity));
            }
            // What the take-off's scripts left (lists, worn items, the hero's values) is what the choice reads (ARC-SCRIPT-4022).
            if (_revision != plan.Revision) plan = Read();
            var held = plan.Held;
            var candidates = held.Select(plan.Candidate).ToArray();
            var best = EquipmentChoice.ChooseBest(slot, candidates, i => plan.Eligible(plan.Facts[held[i]], slot), keptWorth, plan.Wielder, target?.Distance, target?.MagneticInversion ?? false);
            var occupant = _equipment.Worn.GetValueOrDefault(slot);
            if (best is not { } index)
            {
                // WB5: with no weapon chosen the weapon slot is emptied.
                return slot == EquipmentSlot.Weapon && occupant is not null ? TakeOff(slot, occupant.Entity, step) : GameSessionFailure.None;
            }
            var entity = held[index];
            if (occupant?.Entity == entity) return GameSessionFailure.None;
            var facts = plan.Facts[entity];
            var wield = Equip(Version, entity, slot, facts, (to, item) => artCheck(to, item, plan.WornFacts()), insertCheck, scripts, triggers);
            Absorb(wield);
            if (wield.Disposition == GameSessionDisposition.Rejected) return Refusal(wield, step, facts.HasItemSpells || occupant is not { ItemSpells: true } ? entity : occupant.Entity);
            if (wield.RolledBack) step.Verdict = wield.Verdict;
            if (wield.Displaced is { } displaced && !_equipment.Worn.Values.Any(worn => worn.Entity == displaced)) step.TakenOff ??= displaced;
            if (_equipment.Worn.TryGetValue(slot, out var now) && now.Entity == entity) step.Wielded = entity;
            return GameSessionFailure.None;
        }

        foreach (var slot in slots)
        {
            if (emptyOnly && _equipment.Worn.ContainsKey(slot)) continue;
            var step = new EquipBestStepRecord(slot);
            GameSessionFailure stop;
            try { stop = Slot(slot, step); }
            catch (BestPlan.Refused refused) { stop = refused.Failure; }
            if (step.Happened) steps.Add(step.Capture());
            if (stop != GameSessionFailure.None) return End(stop);
        }
        return End(GameSessionFailure.None);
    }
}
