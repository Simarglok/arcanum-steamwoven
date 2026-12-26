using System.Collections.Immutable;
using Arcanum.Simulation.Events;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Party;
using Arcanum.Simulation.Travel;

namespace Arcanum.Session;

// The pending events of a save: each kind's shape and times, the bounds, and the queue they go into.
internal static partial class SessionRestore
{
    // Saved timers: the queue's strict restore (registry version, kinds, sequences, order, payloads, keys), plus what only
    // the session knows: a hero timer needs the hero, an NPC timer a life record of its NPC, and every timer was set at a
    // game time no later than the saved clock, exactly its kind's delay before its deadline.
    private static GameSessionFailure ImportEvents(SessionEventState saved, SessionHeroState? heroState, LifeDomain life, PartyDomain party,
        SessionMapChanges mapChanges, SessionClockState clock, int actorMap,
        SessionEventSink sink, GameEventQueueProfile profile, IReadOnlySet<int> spellRuns, out GameEventQueue? events)
    {
        var clockMs = clock.GameTimestampMs;
        events = null;
        var hero = heroState is not null;
        var registry = SessionEventKinds.Build(sink);
        var converted = ImmutableArray.CreateBuilder<GameEvent>(saved.Pending.Count);
        var maps = new Dictionary<string, int>(StringComparer.Ordinal);
        var decaying = new HashSet<string>(StringComparer.Ordinal);
        var restocking = new HashSet<GameEventEntity>();
        foreach (var read in saved.Pending)
        {
            var pending = read is null ? null : OnFollowersMap(read, party, mapChanges, actorMap);
            if (pending is null || !registry.TryGet(pending.Kind, out var kind) || pending.Entities.IsDefault || pending.Values.IsDefault ||
                pending.Values.Length != kind.ValueCount) return GameSessionFailure.InvalidEvents;
            if (pending.Kind == SessionEventKinds.ScriptCall)
            {
                // A deferred call: set at a game time no later than the saved clock, exactly its delay before its
                // deadline, two roles (each a valid entity or the absent marker). Its objects are checked when it fires.
                if (pending.Entities.Length != 2 || pending.Values[0] < 0 || pending.Values[0] > clockMs ||
                    pending.Values[1] is < 1 or > SessionEventKinds.MaxScriptCallDelayMs || pending.DeadlineMs != pending.Values[0] + pending.Values[1] ||
                    !pending.Entities.All(e => e.Map >= 1 && SessionValidation.Entity(e.Code))) return GameSessionFailure.InvalidEvents;
                var park = SessionEventKinds.ScriptCallMap(pending.Entities, actorMap);
                converted.Add(new(pending.Sequence, pending.Kind, kind.Domain, pending.DeadlineMs, park,
                    new(pending.Entities.Select(e => e with { Map = park }).ToImmutableArray(), pending.Values)));
                continue;
            }
            if (pending.Kind == SessionEventKinds.HeroEncumbrance)
            {
                // The hero's encumbrance timer (ARC-WORLD-087): set no later than the saved clock, one of the drain intervals before its
                // deadline (the registry keeps one). The level it found is read when it fires.
                if (heroState is null || !pending.Entities.IsEmpty || pending.Values[0] < 0 || pending.Values[0] > clockMs ||
                    !Enumerable.Range(0, CarryRules.Levels).Any(level => CarryRules.DrainIntervalMs(level) == pending.DeadlineMs - pending.Values[0]))
                    return GameSessionFailure.InvalidEvents;
                converted.Add(new(pending.Sequence, pending.Kind, kind.Domain, pending.DeadlineMs, 0, new(pending.Entities, pending.Values)));
                continue;
            }
            if (pending.Kind == SessionEventKinds.NpcEncumbrance)
            {
                // An NPC's encumbrance timer (ARC-MAGIC-1568): one NPC with a life record, set no later than the saved clock, one of the drain intervals before its deadline, one per NPC
                // (the queue's key check), on the one map of the NPC's timers. The level it finds is read when it fires.
                if (pending.Entities.Length != 1 || pending.Entities[0].Map < 1 || !life.Critters.ContainsKey(pending.Entities[0].Code) || pending.Values[0] < 0 || pending.Values[0] > clockMs ||
                    !Enumerable.Range(0, CarryRules.Levels).Any(level => CarryRules.DrainIntervalMs(level) == pending.DeadlineMs - pending.Values[0]) ||
                    (!maps.TryAdd(pending.Entities[0].Code, pending.Entities[0].Map) && maps[pending.Entities[0].Code] != pending.Entities[0].Map))
                    return GameSessionFailure.InvalidEvents;
                converted.Add(new(pending.Sequence, pending.Kind, kind.Domain, pending.DeadlineMs, pending.Entities[0].Map, new(pending.Entities, pending.Values)));
                continue;
            }
            if (pending.Kind == SessionEventKinds.LockReset)
            {
                // A Lock event (ARC-WORLD-050): one object whose lock state the saved map changes record, set no later than
                // the saved clock, an hour (unlock) or a day (jam) before its deadline.
                if (pending.Entities.Length != 1 || pending.Entities[0].Code == SessionEventKinds.AbsentRole ||
                    GameSessionOwner.RecordedIn(mapChanges, new(new(pending.Entities[0].Map), pending.Entities[0].Code)) is null ||
                    pending.Values[0] < 0 || pending.Values[0] > clockMs ||
                    (pending.DeadlineMs - pending.Values[0]) is not (Arcanum.Simulation.Locks.LockRules.UnlockResetDelayMs or Arcanum.Simulation.Locks.LockRules.JamResetDelayMs))
                    return GameSessionFailure.InvalidEvents;
                converted.Add(new(pending.Sequence, pending.Kind, kind.Domain, pending.DeadlineMs, pending.Entities[0].Map, new(pending.Entities, pending.Values)));
                continue;
            }
            if (pending.Kind == SessionEventKinds.AiTick)
            {
                // An AI tick (ARC-WORLD-084): one NPC of the actor's map, set no later than the saved clock, its delay before its
                // deadline, one per NPC (the queue's key check). Whether the NPC is still there is asked when it fires.
                if (pending.Entities.Length != 1 || pending.Entities[0].Map != actorMap || !SessionValidation.Entity(pending.Entities[0].Code) ||
                    !SessionEventKinds.AiTickPayload(new(pending.Entities, pending.Values)) || pending.Values[0] > clockMs ||
                    pending.DeadlineMs != pending.Values[0] + pending.Values[1])
                    return GameSessionFailure.InvalidEvents;
                converted.Add(new(pending.Sequence, pending.Kind, kind.Domain, pending.DeadlineMs, pending.Entities[0].Map, new(pending.Entities, pending.Values)));
                continue;
            }
            if (pending.Kind == SessionEventKinds.ItemDecay)
            {
                // An Item Decay event (ARC-WORLD-062): one item on a map, set no later than the saved clock, the decay delay or the
                // retry's before its deadline, one per item. Whether the item still lies there is asked when it fires (seeds are host
                // data the restore does not have).
                if (pending.Entities.Length != 1 || pending.Entities[0].Map < 1 || !SessionValidation.Entity(pending.Entities[0].Code) ||
                    !SessionEventKinds.DecayPayload(new(pending.Entities, pending.Values)) || pending.Values[0] > clockMs ||
                    pending.DeadlineMs != pending.Values[0] + pending.Values[1] || !decaying.Add(pending.Entities[0].Code))
                    return GameSessionFailure.InvalidEvents;
                converted.Add(new(pending.Sequence, pending.Kind, kind.Domain, pending.DeadlineMs, pending.Entities[0].Map, new(pending.Entities, pending.Values)));
                continue;
            }
            if (pending.Kind == SessionEventKinds.ItemRecharge)
            {
                // A recharge event of a worn mana store (ARC-MAGIC-2371): one item, set no later than the saved clock, the fixed delay before its deadline (a merge keeps the first stamp and deadline). Whether the item
                // still has a store copy is asked when it fires. Scoped to the map it was scheduled on or parked on (ARC-MAGIC-2400).
                if (pending.Entities.Length != 1 || pending.Entities[0].Map < 1 ||
                    !RechargePayload(pending.Entities, pending.Values) || pending.Values[0] > clockMs || pending.DeadlineMs != pending.Values[0] + SessionEventKinds.ItemRechargeDelayMs)
                    return GameSessionFailure.InvalidEvents;
                converted.Add(new(pending.Sequence, pending.Kind, kind.Domain, pending.DeadlineMs, pending.Entities[0].Map, new(pending.Entities, pending.Values)));
                continue;
            }
            if (pending.Kind == SessionEventKinds.Restock)
            {
                // A restock event (ARC-WORLD-094): one NPC or container on a map, set no later than the saved clock, a restock delay or
                // the retry's before its deadline, one per object. Whether the object is still there is asked when it fires.
                if (pending.Entities.Length != 1 || pending.Entities[0].Map < 1 || !SessionEventKinds.RestockPayload(new(pending.Entities, pending.Values)) ||
                    pending.Values[0] > clockMs || pending.DeadlineMs != pending.Values[0] + pending.Values[1] || !restocking.Add(pending.Entities[0]))
                    return GameSessionFailure.InvalidEvents;
                converted.Add(new(pending.Sequence, pending.Kind, kind.Domain, pending.DeadlineMs, pending.Entities[0].Map, new(pending.Entities, pending.Values)));
                continue;
            }
            if (pending.Kind == SessionEventKinds.ObjectRespawn)
            {
                // A respawn event (ARC-COMBAT-008): one scenery the saved map changes record switched off, set no later than the
                // saved clock, its delay before its deadline.
                if (pending.Entities.Length != 1 || pending.Entities[0].Code == SessionEventKinds.AbsentRole ||
                    GameSessionOwner.RecordedObject(mapChanges, new(pending.Entities[0].Map), pending.Entities[0].Code) is not { Condition: SessionObjectCondition.Off } ||
                    pending.Values[0] < 0 || pending.Values[0] > clockMs || pending.Values[1] is < 1 or > SessionEventKinds.MaxRespawnDelayMs ||
                    pending.DeadlineMs != pending.Values[0] + pending.Values[1])
                    return GameSessionFailure.InvalidEvents;
                converted.Add(new(pending.Sequence, pending.Kind, kind.Domain, pending.DeadlineMs, pending.Entities[0].Map, new(pending.Entities, pending.Values)));
                continue;
            }
            if (pending.Kind == SessionEventKinds.BodyDecay)
            {
                // A Decay Dead Bodies event (ARC-WORLD-1158): one NPC with a life record, set no later than the saved clock, the decay delay or the retry's before its deadline, one per NPC
                // (the queue's key check), on the one map of the NPC's timers.
                if (pending.Entities.Length != 1 || pending.Entities[0].Map < 1 || !SessionEventKinds.BodyDecayPayload(new(pending.Entities, pending.Values)) ||
                    !life.Critters.ContainsKey(pending.Entities[0].Code) || pending.Values[0] > clockMs || pending.DeadlineMs != pending.Values[0] + pending.Values[1] ||
                    converted.Any(e => e.Kind == SessionEventKinds.BodyDecay && SessionEventKinds.NamesNpc(e, pending.Entities[0].Code)) ||
                    (!maps.TryAdd(pending.Entities[0].Code, pending.Entities[0].Map) && maps[pending.Entities[0].Code] != pending.Entities[0].Map))
                    return GameSessionFailure.InvalidEvents;
                converted.Add(new(pending.Sequence, pending.Kind, kind.Domain, pending.DeadlineMs, pending.Entities[0].Map, new(pending.Entities, pending.Values)));
                continue;
            }
            if (pending.Kind == SessionEventKinds.FocusWipe)
            {
                // A Combat-Focus Wipe event (ARC-MAGIC-1146): one NPC with a life record, set no later than the saved clock, the fixed delay before its deadline, on the one map of the NPC's timers (several per NPC are allowed).
                if (pending.Entities.Length != 1 || pending.Entities[0].Map < 1 || !SessionEventKinds.FocusWipePayload(new(pending.Entities, pending.Values)) ||
                    !life.Critters.ContainsKey(pending.Entities[0].Code) || pending.Values[0] > clockMs || pending.DeadlineMs != pending.Values[0] + pending.Values[1] ||
                    (!maps.TryAdd(pending.Entities[0].Code, pending.Entities[0].Map) && maps[pending.Entities[0].Code] != pending.Entities[0].Map))
                    return GameSessionFailure.InvalidEvents;
                converted.Add(new(pending.Sequence, pending.Kind, kind.Domain, pending.DeadlineMs, pending.Entities[0].Map, new(pending.Entities, pending.Values)));
                continue;
            }
            if (pending.Kind == SessionEventKinds.TrapDevice)
            {
                // A trap fuse (ARC-WORLD-124): one entity on a valid map, set no later than the saved clock, the fuse or the retry before its deadline, a spell record, a cell.
                if (pending.Entities.Length != 1 || pending.Entities[0].Map < 1 || !SessionValidation.Entity(pending.Entities[0].Code) ||
                    !SessionEventKinds.TrapDevicePayload(new(pending.Entities, pending.Values)) || pending.Values[0] > clockMs ||
                    pending.DeadlineMs != pending.Values[0] + pending.Values[1])
                    return GameSessionFailure.InvalidEvents;
                converted.Add(new(pending.Sequence, pending.Kind, kind.Domain, pending.DeadlineMs, pending.Entities[0].Map, new(pending.Entities, pending.Values)));
                continue;
            }
            if (pending.Kind == SessionEventKinds.PartyWait)
            {
                // A wait timer (ARC-WORLD-045): one NPC the saved party records waiting (or free with the wait flag, ARC-SCRIPT-1136), set no later than the saved clock, its
                // duration of the wait table (0 stored as 1 ms) before its deadline, any charisma; one per NPC.
                if (pending.Entities.Length != 1 || pending.Entities[0].Map < 1 || !party.Get(pending.Entities[0].Code).HoldsWaitTimer ||
                    pending.Values[0] < 0 || pending.Values[0] > clockMs || !CompanionLoyaltyRules.WaitDurationsMs.Contains(pending.Values[1]) ||
                    pending.DeadlineMs != pending.Values[0] + Math.Max(pending.Values[1], 1) || pending.Values[2] is < int.MinValue or > int.MaxValue ||
                    converted.Any(e => e.Kind == SessionEventKinds.PartyWait && SessionEventKinds.NamesNpc(e, pending.Entities[0].Code)) ||
                    // One map per NPC's timers, as for the life timers.
                    (!maps.TryAdd(pending.Entities[0].Code, pending.Entities[0].Map) && maps[pending.Entities[0].Code] != pending.Entities[0].Map))
                    return GameSessionFailure.InvalidEvents;
                converted.Add(new(pending.Sequence, pending.Kind, kind.Domain, pending.DeadlineMs, pending.Entities[0].Map, new(pending.Entities, pending.Values)));
                continue;
            }
            if (pending.Kind == SessionEventKinds.RandomEncounter)
            {
                // A Random Encounters event (ARC-WORLD-1159): global, set no later than the saved clock, whole game minutes before its deadline, 300 to 700 of them (0x559640).
                var delay = pending.DeadlineMs - pending.Values[0];
                if (!pending.Entities.IsEmpty || pending.Values[0] < 0 || pending.Values[0] > clockMs || delay % EncounterRules.MinuteMs != 0 ||
                    delay / EncounterRules.MinuteMs is < EncounterRules.MinDelayMinutes or > EncounterRules.MaxDelayMinutes) return GameSessionFailure.InvalidEvents;
                converted.Add(new(pending.Sequence, pending.Kind, kind.Domain, pending.DeadlineMs, 0, new(pending.Entities, pending.Values)));
                continue;
            }
            if (pending.Kind == SessionEventKinds.Newspaper)
            {
                // A Newspapers event (ARC-UI-1739): global, set no later than the saved clock, at most a day before its deadline (the first one is the time left to midnight, the chain's others a whole day).
                var delay = pending.DeadlineMs - pending.Values[0];
                if (!pending.Entities.IsEmpty || pending.Values[0] < 0 || pending.Values[0] > clockMs || delay is < 1 or > SessionEventKinds.NewspaperDayMs) return GameSessionFailure.InvalidEvents;
                converted.Add(new(pending.Sequence, pending.Kind, kind.Domain, pending.DeadlineMs, 0, new(pending.Entities, pending.Values)));
                continue;
            }
            if (pending.Kind == SessionEventKinds.SpellRun)
            {
                // ARC-DEV-210: [game ms it was set at, run slot, code]; global, so no entity; the run is in the saved table and the deadline is not before its setting.
                if (!pending.Entities.IsEmpty || pending.Values[0] < 0 || pending.Values[0] > clockMs || pending.Values[1] is < 0 or >= Arcanum.Simulation.Magic.SpellRunTable.Slots ||
                    !spellRuns.Contains((int)pending.Values[1]) || pending.DeadlineMs < pending.Values[0]) return GameSessionFailure.InvalidEvents;
                converted.Add(new(pending.Sequence, pending.Kind, kind.Domain, pending.DeadlineMs, 0, new(pending.Entities, pending.Values)));
                continue;
            }
            var scheduledAt = pending.Values[0];
            if (scheduledAt < 0 || scheduledAt > clockMs || scheduledAt > long.MaxValue - SessionEventKinds.Delay(GameSessionOwner.TimerOf(kind.Name)) ||
                pending.DeadlineMs != scheduledAt + SessionEventKinds.Delay(GameSessionOwner.TimerOf(kind.Name))) return GameSessionFailure.InvalidEvents;
            if (pending.Entities.IsEmpty ? !hero : !pending.Entities.All(entity => entity.Code is not null && life.Critters.ContainsKey(entity.Code)))
                return GameSessionFailure.InvalidEvents;
            // One map per NPC's timers.
            foreach (var entity in pending.Entities)
                if (!maps.TryAdd(entity.Code, entity.Map) && maps[entity.Code] != entity.Map) return GameSessionFailure.InvalidEvents;
            var scope = kind.Scope == GameEventScopeRule.Global || pending.Entities.IsEmpty ? 0 : pending.Entities[0].Map;
            converted.Add(new(pending.Sequence, pending.Kind, kind.Domain, pending.DeadlineMs, scope, new(pending.Entities, pending.Values)));
        }
        if (converted.Count(e => e.Kind == SessionEventKinds.ScriptCall) > SessionEventKinds.MaxScriptCalls ||
            converted.Count(e => e.Kind == SessionEventKinds.AiTick) > SessionEventKinds.MaxAiTicks ||
            converted.Count(e => e.Kind == SessionEventKinds.LockReset) > SessionEventKinds.MaxLockResets ||
            converted.Count(e => e.Kind == SessionEventKinds.ObjectRespawn) > SessionEventKinds.MaxObjectRespawns ||
            converted.Count(e => e.Kind == SessionEventKinds.ItemDecay) > SessionEventKinds.MaxItemDecays ||
            converted.Count(e => e.Kind == SessionEventKinds.ItemRecharge) > SessionEventKinds.MaxItemRecharges ||
            converted.Count(e => e.Kind == SessionEventKinds.BodyDecay) > SessionEventKinds.MaxBodyDecays ||
            converted.Count(e => e.Kind == SessionEventKinds.RandomEncounter) > SessionEventKinds.MaxRandomEncounters ||
            converted.Count(e => e.Kind == SessionEventKinds.Newspaper) > SessionEventKinds.MaxNewspapers ||
            converted.Count(e => e.Kind == SessionEventKinds.FocusWipe) > SessionEventKinds.MaxFocusWipes ||
            converted.Count(e => e.Kind == SessionEventKinds.Restock) > SessionEventKinds.MaxRestocks ||
            converted.Count(e => e.Kind == SessionEventKinds.TrapDevice) > SessionEventKinds.MaxTrapDevices ||
            converted.Count(e => e.Kind == SessionEventKinds.SpellRun) > SessionEventKinds.MaxSpellRunEvents) return GameSessionFailure.EventBudgetExceeded;
        var result = GameEventQueue.Restore(registry, new(saved.Registry, saved.NextSequence, converted.ToImmutable()), profile,
            SessionEventKinds.Limits);
        if (result.Queue is null)
            return result.Failure == GameEventFailure.QueueFull ? GameSessionFailure.EventBudgetExceeded : GameSessionFailure.InvalidEvents;
        // OQ2's Original setting rebuilds the AI ticks as the original's load does when it folds the sectors in: each NPC's tick
        // becomes a wake-up tick 1 ms after the restored clock (ARC-WORLD-084), in snapshot order. They only replace what was
        // dropped, so they fit.
        foreach (var dropped in result.Rebuild)
            if (result.Queue.ScheduleAfter(SessionEventKinds.AiTick, GameEventPayload.Of(dropped.Payload.Entities, clockMs, 1, 1), 1,
                    new(clock.RealMs, clockMs, clock.AnimationMs)).Disposition != GameEventScheduleDisposition.Added)
                return GameSessionFailure.InvalidEvents;
        events = result.Queue;
        return GameSessionFailure.None;
    }

    // ARC-COMBAT-5710: a build before it set a waiting follower's encumbrance timer on the hero's map, and the drain there left its recovery timer beside it. A load puts every timer of the one-map rule (OneMapKinds: the life, wait, decay
    // and focus timers, always together, so a load never splits them) of a waiting follower on the map the records place it on, and those of one that follows again on the hero's map when the records place it there. Deadlines and
    // values stay; a follower no record places keeps its timers as saved (ReturnWaitingTimers finds it by its list).
    private static SessionPendingEvent OnFollowersMap(SessionPendingEvent pending, PartyDomain party, SessionMapChanges maps, int actorMap)
    {
        if (!GameSessionOwner.OneMapKinds.Contains(pending.Kind) || pending.Entities.IsDefault || pending.Entities.Length != 1 || pending.Entities[0] is not { Map: >= 1 } at || !SessionValidation.Entity(at.Code)) return pending;
        var standing = party.Get(at.Code).Standing;
        if (standing == CompanionStanding.Free || GameSessionOwner.RecordedNpcMap(maps, at.Code) is not { } stands || stands.RuntimeMap == at.Map || standing == CompanionStanding.Following && stands.RuntimeMap != actorMap) return pending;
        return pending with { Entities = [at with { Map = stands.RuntimeMap }] };
    }

    private static bool RechargePayload(System.Collections.Immutable.ImmutableArray<GameEventEntity> entities, System.Collections.Immutable.ImmutableArray<long> values) =>
        values.Length == 2 && values[0] >= 0 && values[1] is >= int.MinValue and <= int.MaxValue && SessionValidation.Entity(entities[0].Code) && entities[0].Code != SessionEventKinds.AbsentRole;
}
