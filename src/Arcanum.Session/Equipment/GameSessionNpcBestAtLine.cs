using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Equipment;

namespace Arcanum.Session;

public sealed partial class GameSessionOwner
{
    /// <summary>What the walk of an NPC's best-wield made (<see cref="WieldNpcBestAtLine"/>): <c>Stop</c> the failure that ended the walk (a refusal of the rules ends only its step), <c>ScriptFailure</c> the first run the
    /// session refused after lines applied (the walk goes on, IAD4), the steps in slot order, the item scripts that ran, the lines they printed and whether the session moved on.</summary>
    private sealed record NpcBestAtLineResult(GameSessionFailure Stop, GameSessionFailure ScriptFailure, IReadOnlyList<SessionEquipBestStep> Steps, IReadOnlyList<SessionItemScriptRun> Runs,
        IReadOnlyList<SessionScriptMessage> Messages, bool Moved)
    {
        internal IReadOnlyList<ScrEyeCandy> EyeCandies => Runs.SelectMany(run => run.Run.Effects.EyeCandies).ToArray();
        internal GameSessionFailure Failure => Stop != GameSessionFailure.None ? Stop : ScriptFailure;
    }

    /// <summary>Whether the NPC's best-wield makes its moves and runs their scripts at their lines: the host gives the NPC's script context.</summary>
    private bool HasNpcWieldScripts(ISessionRestockWorld world, SessionMapId map, string npc)
    {
        var given = world.NpcWieldScripts(map, npc);
        ThrowIfDisposed();
        return given is not null;
    }

    /// <summary>
    /// ARC-SCRIPT-4485 (ledger IAT46; exe 0x4654F0 over the slots 1000 to 1008, each 0x465170 → 0x464C50 → 0x464C80 and 0x464AE0, as <see cref="BestAtLine"/> for the hero): an NPC's best-items wield (the regeneration's, the AI gate's CHECK_WIELD and
    /// CHECK_WEAPON). Each slot is read as the session holds the NPC then (its list, what it wears, the values the earlier slots' scripts left), decided by the rules of <see cref="WieldBest"/> (WB1–WB8) without running any
    /// script, its move is made (the NPC's worn record, one revision) and the scripts the original runs for it, in its order (the new item out of the pack 28; the occupant out 25 28; the insert check; the occupant into the pack 21; the new item into the slot
    /// 24 21, or both put back and their scripts again after a refusal; a failed occupant's take-off 25 28 21 first), run at their lines with the NPC as the triggerer, every effect group applied as its line runs. A run the session refuses after lines applied
    /// keeps them and never undoes the move (IAD4); the walk goes on and names the first such failure. An item with item spells moves through the host's standing executors (<see cref="StandingItemTriggers"/>) with
    /// the NPC as the holder, each at its place: the unwear before the wield off 25, the wear before the wield on 24. Without them (or for an item they do not know as the NPC's) a choice with item spells stays unsupported, and an item taken off for
    /// it stays off (as in the original). Difference: the weapon slot's choice reads the NPC's damage bonus, aptitude, intelligence and the stat caps of its weapon skills over its live effect list, but a skill level an effect itself raised is not read.
    /// </summary>
    private NpcBestAtLineResult WieldNpcBestAtLine(ISessionRestockWorld world, SessionMapId map, InventoryDomain.Seed seed, string npc, IReadOnlyList<EquipmentSlot> slots)
    {
        var started = _revision;
        var spells = new NpcWieldSpells(Asked(StandingItemTriggers, nameof(StandingItemTriggers)), npc);
        var steps = new List<SessionEquipBestStep>();
        var ran = new List<SessionItemScriptRun>();
        var messages = new List<SessionScriptMessage>();
        var scriptFailure = GameSessionFailure.None;
        var applied = false;
        var read = false;
        EquipmentChooser? startChooser = null;
        NpcChooserReads? startReads = null;
        NpcBestAtLineResult End(GameSessionFailure stop)
        {
            ThrowIfDisposed();
            return new(stop, scriptFailure, steps, ran, messages, _revision != started);
        }
        foreach (var slot in slots)
        {
            // A slot whose occupant fails the wear check is taken off first and the take-off's scripts run before the choice (the original unwields, then chooses: 0x465170), so it takes up to two passes.
            for (var pass = 0; pass < 2; pass++)
            {
                ThrowIfDisposed();
                if (_revision > long.MaxValue - EquipmentMoveRevisions - (spells.Run ? NpcWieldSpells.MostSteps * ExecutorRevisions : 0)) return End(GameSessionFailure.RevisionExhausted);
                // The host's context is read again for every pass: the stored stats are those the earlier scripts left.
                var given = world.NpcWieldScripts(map, npc);
                ThrowIfDisposed();
                if (given is null) return End(GameSessionFailure.ItemScriptUnsupported);
                BestPlan plan;
                SortedDictionary<EquipmentSlot, string> before;
                NpcWearer wearer;
                Dictionary<string, int> items;
                try
                {
                    var blocked = new HashSet<string>(StringComparer.Ordinal);
                    (plan, before) = ReadNpcPlan(world, map, seed, npc, given.Host, blocked);
                    plan.UseDeferred(blocked, pauseAfterTakeOff: pass == 0);
                    plan.Spells = spells;
                    wearer = new NpcWearer(npc, given.Target, NpcStatsOverSheet(npc, given.Stored));
                    items = plan.Facts.ToDictionary(pair => pair.Key, pair => pair.Value.Item.MagickTechComplexity, StringComparer.Ordinal);
                    // The values the first choice starts from, and for a weapon choice after scripts applied the values as the NPC's live effect list gives them now (ARC-SCRIPT-4022).
                    if (!read || applied && slot == EquipmentSlot.Weapon)
                    {
                        var reads = new ItemScriptRuns(this, given.Host, map.RuntimeMap, items, wearer) { NpcTriggerer = true }.ChooserReads();
                        if (!read) (read, startChooser, startReads) = (true, plan.Wielder, reads);
                        else if (reads is { } now && startReads is { } first && startChooser is { } chooser0 && now.Apply(chooser0, first) is { } chooser) plan.UseWielder(chooser with { Ammunition = plan.Wielder.Ammunition });
                    }
                    WieldBest(plan, slot);
                    plan.Fresh();
                }
                catch (BestPlan.Refused refused) { return End(refused.Failure); }
                var record = new SortedDictionary<EquipmentSlot, string>();
                foreach (var (place, worn) in plan.Worn) record[place] = worn.Entity;
                var changed = record.Count != before.Count || record.Any(pair => !before.TryGetValue(pair.Key, out var entity) || entity != pair.Value);
                // A first record for an NPC the session never dressed counts against the saved budget (a save holds at most MaxNpcWorn).
                if (changed && !_inventory.CanDress(npc)) return End(GameSessionFailure.BudgetExceeded);
                // The two passes of one slot are one step: the take-off, then the wield.
                steps.AddRange(plan.Steps);
                if (pass == 1 && plan.Steps.Count > 0 && steps.Count > 1 && steps[^2].Slot == steps[^1].Slot)
                {
                    var merged = steps[^1] with { TakenOff = steps[^1].TakenOff ?? steps[^2].TakenOff };
                    steps.RemoveRange(steps.Count - 2, 2);
                    steps.Add(merged);
                }
                if (changed)
                {
                    SetNpcWorn(npc, record, plan.WearsLight);
                    foreach (var worn in record.Values) _inventory.ForgetSlot(worn);
                    Revise();
                }
                // The scripts of the pass's moves (also of a refused move: both items went back and their scripts ran) run at their lines over the session that holds the move.
                if (plan.Deferred!.Count > 0)
                {
                    var runs = new ItemScriptRuns(this, given.Host, map.RuntimeMap, items, wearer) { NpcTriggerer = true };
                    applied |= spells.RunAll(plan.Deferred, (point, entity) => runs.Run(point, entity, npc, null), ThrowIfDisposed);
                    var anything = runs.Changes || runs.AppliedAtLine;
                    var failure = runs.FinishAtLine();
                    ThrowIfDisposed();
                    if (anything && _revision != long.MaxValue) Revise();
                    applied |= anything;
                    ran.AddRange(runs.Runs);
                    messages.AddRange(runs.Messages);
                    if (failure != GameSessionFailure.None && scriptFailure == GameSessionFailure.None) scriptFailure = failure;
                }
                if (!plan.Paused) break;
            }
        }
        return End(GameSessionFailure.None);
    }
}
