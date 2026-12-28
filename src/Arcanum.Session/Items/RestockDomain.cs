using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Events;
using Arcanum.Simulation.Items;

namespace Arcanum.Session;

/// <summary>What the restock events ask the rest of the session: a roll, what became of a holder and where it stands, and the regeneration itself.</summary>
internal interface IRestockPort
{
    /// <summary>One labelled roll of the session's generator.</summary>
    SessionRollResult Roll(string label, int min, int max);
    /// <summary>Whether the object is destroyed.</summary>
    bool ObjectDestroyed(SessionMapId map, string entity);
    /// <summary>The hero when the critter's chain of leaders ends at the hero, else null.</summary>
    string? QueryPcLeader(string critter);
    /// <summary>Whether the NPC is dead by its record or its life.</summary>
    bool QueryNpcDeadByLife(string npc);
    /// <summary>A recorded change of one map, or null.</summary>
    long? QueryMapChange(SessionMapId map, MapChangeKey key);
    /// <summary>The maps that record a change of an object's property.</summary>
    IReadOnlyList<(SessionMapId Map, long Value)> QueryEntityChanges(string entity, string property);
    /// <summary>Carries a plan out: the holder's goods are cleared and made anew, and an NPC then wears its best.</summary>
    SessionRestockRegeneration Regenerate(ISessionRestockWorld world, SessionMapId map, InventoryDomain.Seed seed, RestockPlan plan);
}

/// <summary>
/// The restock events of one session: when a holder's next one comes due, which wait for their holder's part of the map, and what a due one decides. The session carries the regeneration out.
/// Contract: docs/world/barter-runtime.md.
/// </summary>
internal sealed class RestockDomain(SessionCore core, GameClockOwner clock, FrameClockKeeper frame, GameEventQueue events, InventoryDomain inventory, RestockPlans plans, IRestockPort session)
{
    private readonly SessionCore _core = core;
    private readonly GameClockOwner _clock = clock;
    private readonly FrameClockKeeper _frame = frame;
    private readonly GameEventQueue _events = events;
    private readonly InventoryDomain _inventory = inventory;
    private readonly RestockPlans _plans = plans;
    private readonly IRestockPort _session = session;
    private readonly RestockWaits _waits = new();

    private const string DelayLabel = "restock.delay";

    // The attached seed that lists a holder standing on the actor's map (InventoryDomain.StandingHolderSeed), for an NPC whose away record names that map its home map's.
    internal (SessionMapId Map, InventoryDomain.Seed Seed)? Listing(string holder) => _inventory.StandingHolderSeed(_core.Actor.Map, holder,
        home => _session.QueryMapChange(home, MapChangeKey.ForEntity(holder, GameSessionOwner.EntityAwayProperty)) == _core.Actor.Map.RuntimeMap);

    // The holder's restock event replaced by a new one: after a restock.delay roll, or after the given delay (the retry). The rolled draw
    // comes after the budget checks, so a refusal draws nothing.
    internal GameSessionFailure Schedule(SessionMapId map, string holder, long? delayMs = null)
    {
        var now = _clock.QueryClockSnapshot().GameTimestampMs;
        var entity = new GameEventEntity(map.RuntimeMap, holder);
        if (!_events.Any(SessionEventKinds.Restock, e => e.Payload.Entities[0] == entity) &&
            (_events.Count >= _events.Limits.MaxPending || _events.QueryPending(SessionEventKinds.Restock).Length >= SessionEventKinds.MaxRestocks))
            return GameSessionFailure.EventBudgetExceeded;
        if (_events.NextSequence == long.MaxValue || now > long.MaxValue - RestockRules.MaxDelayMs) return GameSessionFailure.EventBudgetExceeded;
        long delay;
        if (delayMs is { } given) delay = given;
        else
        {
            // VPG5: the original's 15-bit draw reaches only 12 hours plus 32,767 ms; Steamwoven draws the intended 12..24 hours.
            var roll = _session.Roll(DelayLabel, (int)RestockRules.MinDelayMs,
                (int)(_core.Rules.Items.RestockDelayIsNarrow ? RestockRules.NarrowMaxDelayMs : RestockRules.MaxDelayMs));
            if (roll.Roll is null) return roll.Failure;
            // The quarter delay of a multiplayer game is not modelled.
            delay = RestockRules.Delay(roll.Roll.Value, multiplayer: false);
        }
        var scheduled = _events.ScheduleAfter(SessionEventKinds.Restock, GameEventPayload.Of([entity], now, delay), delay, new(_frame.RealMs, now, _frame.AnimationMs));
        return scheduled.Disposition is GameEventScheduleDisposition.Added or GameEventScheduleDisposition.Replaced ? GameSessionFailure.None
            : GameSessionFailure.EventConflict;
    }

    private bool LedOrDead(string holder) => _session.QueryPcLeader(holder) is not null || _session.QueryNpcDeadByLife(holder);

    // A due restock event that waits for its holder's window stays in the queue, unasked and unlogged, until the attached lists change and one lists the holder. The event of a holder that is destroyed, dead or led by the hero is let go, to end (RK3).
    internal bool Held(GameEvent due)
    {
        if (due.Kind != SessionEventKinds.Restock || due.Payload.Values[1] != SessionEventKinds.RestockWindowDelayMs) return false;
        if (_waits.Asked(due.Sequence, _inventory.SeedGeneration)) return true;
        var holder = due.Payload.Entities[0];
        if (_session.ObjectDestroyed(new(holder.Map), holder.Code) || LedOrDead(holder.Code) || Listing(holder.Code) is var (_, seed) && seed.Holders.ContainsKey(holder.Code)) return false;
        _waits.Add(due.Sequence, _inventory.SeedGeneration);
        return true;
    }

    // The restock event (type 0x16; 0x464180 → 0x463C60, RK3): the host's facts decide through RestockRules.Fire; a container on screen is
    // scheduled again; a regeneration (the merchant's first, when it has a source of its own, then the container's) is one revision. The
    // event is never repeated otherwise: a holder that does nothing gets no new event.
    [Arcanum.Simulation.OriginalFunction(0x464180, Arcanum.Simulation.OriginalFunctionScope.Partial)]
    internal GameEventHandlerOutcome Fire(GameEventFiring firing, ISessionRestockWorld? host, List<SessionRestockFiring>? firings)
    {
        var entity = firing.Event.Payload.Entities[0];
        // ARC-SCRIPT-2913 (TL33): the map is always the actor's: the queue fires an event of a scoped kind only while the PC is on its map (GameEventQueue.NextEligible; the original parks the other maps' events in their files), and the actor's map cannot change
        // during a pass (PlaceActor refuses with InvalidEventPass). So a restock never regenerates a holder that stands on a map that is not shown, and the created items' scripts always run on the shown map (NewNpcEntry).
        // The event travels with a companion (MoveFollowerEvents), so one dismissed on another map than its home has its event here and its list on its home map's seed (stock; ARC-WORLD-5892).
        var map = new SessionMapId(entity.Map);
        GameEventHandlerOutcome Report(RestockDecision decision, IReadOnlyList<SessionRestockRegeneration> regenerations, bool postponed = false,
            GameSessionFailure scheduled = GameSessionFailure.None)
        {
            firings?.Add(new(firing.Event, map, entity.Code, decision, regenerations) { Postponed = postponed, ScheduleFailure = scheduled });
            return GameEventHandlerOutcome.Completed;
        }
        // An event that waited for its holder's window keeps that mark through any further wait.
        var unseen = firing.Event.Payload.Values[1] == SessionEventKinds.RestockWindowDelayMs;
        GameEventHandlerOutcome Postpone(RestockDecision decision, bool window = false)
        {
            var scheduled = Schedule(map, entity.Code, window || unseen ? SessionEventKinds.RestockWindowDelayMs : SessionEventKinds.RestockRetryDelayMs);
            if (window && scheduled == GameSessionFailure.None) _waits.Add(_events.NextSequence - 1, _inventory.SeedGeneration);
            return Report(decision, [], postponed: true, scheduled);
        }
        var none = new RestockDecision(RestockStep.None, false);
        // The queue leaves the object check to this handler (it cannot tell a missing object from one in another window). A destroyed object's event ends (0x45B620).
        if (_session.ObjectDestroyed(map, entity.Code))
        {
            if (_core.Revision < long.MaxValue) _core.Revise();
            return Report(none, []);
        }
        if (host is not { RestockReady: true } world || Listing(entity.Code) is not var (stock, seed)) return Postpone(none);
        // The attached list is a window of the main map without this holder, or the holder is a companion dismissed here whose home list nobody read: the original restocks it where it stands, this event waits until its list is shown. One the
        // hero leads or a dead one gets nothing wherever it is (RK3).
        if (!seed.Holders.ContainsKey(entity.Code) && (seed.Source.Window || _session.QueryEntityChanges(entity.Code, GameSessionOwner.EntityAwayProperty).Any(away => away.Value == map.RuntimeMap)))
            return LedOrDead(entity.Code) ? Report(none, []) : Postpone(none, window: true);
        // Any other object the host does not know is missing, and nothing happens.
        if (world.RestockFacts(stock, entity.Code) is not { } facts || !Enum.IsDefined(facts.Kind)) return Report(none, []);
        var holder = _plans.GeneratedFacts(stock, entity.Code, facts);
        // Such an event came due while the holder was not shown, so it was off screen then: the screen test is not asked again when its window opens on it.
        if (unseen) holder = holder with { OnScreen = false };
        string? merchant = null;
        RestockHolder? merchantFacts = null;
        // Only an off-screen container that does not regenerate alone looks for its merchant (RK3).
        if (holder.Kind == RestockHolderKind.Container && RestockRules.InventorySource(holder) != 0 &&
            (holder.ContainerFlags & RestockRules.RegeneratesAloneFlag) == 0 && !holder.OnScreen &&
            world.RestockMerchant(map, entity.Code) is { } found && found != entity.Code && SessionEventKinds.RestockHolder(found) &&
            world.RestockFacts(map, found) is { Kind: RestockHolderKind.Npc } user)
            (merchant, merchantFacts) = (found, user);
        var decision = RestockRules.Fire(holder, merchantFacts);
        // No merchant found for a chest at the edge of the shown window: it may stand in the part that is not read.
        if (decision.Step == RestockStep.None && merchant is null && holder.Kind == RestockHolderKind.Container && RestockRules.InventorySource(holder) != 0 && !world.RestockAreaListed(map, entity.Code)) return Postpone(decision, window: true);
        if (decision.Step == RestockStep.None) return Report(decision, []);
        if (decision.Step == RestockStep.Reschedule) return Report(decision, [], scheduled: Schedule(map, entity.Code));
        var plans = new List<RestockPlan>();
        if (decision.Step == RestockStep.RegenerateMerchantAndContainer && decision.MerchantRegenerates)
            plans.Add(_plans.Plan(world, stock, seed, merchant!, merchantFacts!.Value));
        plans.Add(_plans.Plan(world, stock, seed, entity.Code, holder));
        if (!_plans.Fits(plans)) return Postpone(decision);
        if (_core.Revision == long.MaxValue) return GameEventHandlerOutcome.Refused;
        var done = plans.Select(plan => _session.Regenerate(world, stock, seed, plan)).ToArray();
        if (done.Any(regeneration => regeneration.Outcome != SessionRestockOutcome.Unsupported)) _core.Revise();
        return Report(decision, Array.AsReadOnly(done));
    }
}
