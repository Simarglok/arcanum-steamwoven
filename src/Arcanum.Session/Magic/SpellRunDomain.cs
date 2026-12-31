using Arcanum.Simulation.Character;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Events;
using Arcanum.Simulation.Magic;

namespace Arcanum.Session;

/// <summary>What the running spells ask the rest of the session: the hero's stats now, the clocks a new event is timed by, and the start of what waited for the run rules' end.</summary>
internal interface ISpellRunPort
{
    /// <summary>The hero's stat as the original's effective getter gives it now; null without a hero.</summary>
    int? HeroEffectiveStat(CharacterStat stat);

    /// <summary>The three clocks an event is scheduled by, at this game time.</summary>
    GameEventClocks EventClocks(long gameMs);

    /// <summary>Starts the critter states that were asked for while the run rules acted.</summary>
    void DrainCritterStarts();
}

/// <summary>
/// The running spells of one session: the run table, the hero's maintain bar, their events and what a save restores of them. Only this class changes them; the rest of the session calls it
/// through GameSessionSpellRuns.cs. What a spell costs, what its effects do and which runs a save keeps is decided in the session.
/// </summary>
internal sealed partial class SpellRunDomain(SessionCore core, GameClockOwner clock, GameEventQueue events, InventoryDomain inventory, ISpellRunPort session)
{
    private readonly SessionCore _core = core;
    private readonly GameClockOwner _clock = clock;
    private readonly GameEventQueue _events = events;
    private readonly InventoryDomain _inventory = inventory;
    private readonly ISpellRunPort _session = session;

    // The original's run table (ARC-MAGIC-010). Not saved, like its magic-tech events, until the saved runs (MT9b).
    private SpellRunTable _spellRuns = SpellRunTable.Empty;
    private List<SessionSpellRunFiring>? _passSpellRuns;
    // Set while the run rules act (a call or a magic-tech event): a host port calling back into the runs is refused, so no
    // change is overwritten by the outer call's table.
    private bool _spellRunsBusy;
    // ARC-MAGIC-6856: how many runs this session has started and which of them each slot holds (0: a restored one): an ending told late must know the runs that stood when it was called for, and a slot is used again. Not saved, as no ending waits over a save.
    private long _starts;
    private readonly long[] _startOf = new long[SpellRunTable.Slots];
    // The last positive cost a payment charged (the original's global 0x5E762C, which its reflection charges, MG15); not saved.
    private int _spellLastCost;
    // ARC-MAGIC-026: the local player's maintain bar (the original's table 0x5CB3A8), changed with the runs; not saved, like them.
    private MaintainBar _maintainBar = MaintainBar.Empty;
    // The run rules acting now (a call or a magic-tech event): the bar question of a host port is answered against the bar after
    // the notes they left so far (a run ended earlier in the same pass frees its slot first, as in the original).
    private SpellRunSystem? _activeSpellSystem;

    /// <summary>The runs, the bar and the last charged cost as they stand, for the rest of the session to read; <see cref="Busy"/>: the run rules act now.</summary>
    internal SpellRunTable Table => _spellRuns;
    internal MaintainBar Bar => _maintainBar;
    internal int LastCost => _spellLastCost;
    internal bool Busy => _spellRunsBusy;
    internal long SpellRunStarts => _starts;

    // The runs, the maintain bar and the last charged cost of a loaded save, checked by ImportSpells.
    internal void RestoreSpellRuns(SpellRunTable runs, MaintainBar bar, int lastCost) => (_spellRuns, _maintainBar, _spellLastCost) = (runs, bar, lastCost);

    // An event pass begins: what each spell event of it does is reported in this list until the pass ends.
    internal void ReportSpellEvents(List<SessionSpellRunFiring> firings) => _passSpellRuns = firings;
    internal void StopReportingSpellEvents() => _passSpellRuns = null;

    // The run rules act (null: a test stands inside them) until they are done; what waited for their end is the caller's to start.
    internal void BeginRunRules(SpellRunSystem? system) { _spellRunsBusy = true; _activeSpellSystem = system; }
    internal void EndRunRules() { _spellRunsBusy = false; _activeSpellSystem = null; }

    // The run table as the run rules see it now: inside an action or pass the processing's own table (a component counting the runs that provide a flag must see the runs that action
    // already ended), else the session's.
    internal SpellRunTable LiveSpellRuns() => _activeSpellSystem?.Table ?? _spellRuns;

    // The run whose action is processed now (the original's guard 0x5B0BA4), -1 for none: what a component does ends the other runs, never this one.
    internal int ProcessedSpellRun() => _activeSpellSystem?.Processed ?? -1;

    /// <summary>The session's spell runs (ARC-MAGIC-010; not saved).</summary>
    public SpellRunTable QuerySpellRuns() { _core.ThrowIfDisposed(); return _spellRuns; }

    /// <summary>ARC-MAGIC-026: the local player's maintain bar (not saved, like the runs).</summary>
    public MaintainBar QueryMaintainBar() { _core.ThrowIfDisposed(); return _maintainBar; }

    /// <summary>ARC-MAGIC-026: the maintain bar's open slots (0x57C4B0): the hero's effective intelligence / 4, at most 5; all 5
    /// without a hero, as the slot draw takes it (0x5533C0).</summary>
    public int QueryMaintainBarOpenSlots()
    {
        _core.ThrowIfDisposed();
        return _session.HeroEffectiveStat(CharacterStat.Intelligence) is { } intelligence ? MaintainBarRules.OpenSlots(intelligence) : MaintainBarRules.Slots;
    }

    /// <summary>
    /// ARC-MAGIC-026: the answer of the maintain bar to a run's maintenance tick (0x4604A0 → 0x57C290), for a host's
    /// <see cref="ISpellRunHost.MaintainBarHasSlot"/>: whether the bar, after the notes the acting run rules left so far, shows the run
    /// or has an empty open slot for it. The add itself follows the rules' <see cref="SpellRunNoteKind.MaintainBarAdd"/> note when
    /// the change is committed.
    /// </summary>
    public bool MaintainBarTakes(SpellRun run)
    {
        _core.ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(run);
        var intelligence = _session.HeroEffectiveStat(CharacterStat.Intelligence) ?? 0;
        var bar = _activeSpellSystem is { } system ? MaintainBarRules.Apply(_maintainBar, system.Notes, id => system.Table[id], intelligence) : _maintainBar;
        return MaintainBarRules.Add(bar, run.Id, run.Spell, intelligence).Added;
    }

    /// <summary>
    /// ARC-MAGIC-026: a click on maintain-bar slot <paramref name="slot"/> (0x57C370): a slot showing a run turns to stopping and its
    /// run is interrupted through the run rules (<see cref="SessionSpellRunActionKind.Interrupt"/>, 0x457110) with the host's world;
    /// the run's end frees the slot. Refused, in order: a slot outside 0..4 or a call from inside the run rules
    /// (<see cref="GameSessionFailure.InvalidSpellRun"/>); the version. A slot that shows no run is NoChange; otherwise as
    /// <see cref="ActOnSpellRun"/>, and the slot's stopping state is a change even when the interrupt changes no run.
    /// </summary>
    public SessionSpellRunResult StopMaintainedSpell(GameSessionVersion expected, ISpellRunHost host, int slot)
    {
        _core.ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(host);
        if (slot is < 0 or >= MaintainBarRules.Slots || _spellRunsBusy) return RejectRun(GameSessionFailure.InvalidSpellRun);
        if (!_core.IsCurrent(expected)) return RejectRun(GameSessionFailure.StaleVersion);
        if (MaintainBarRules.Stop(_maintainBar, slot) is not var (stopping, run))
            return new(GameSessionDisposition.NoChange, GameSessionFailure.None, null, [], _core.Version);
        return ActCore(host, new(SessionSpellRunActionKind.Interrupt, run), stopping);
    }

    /// <summary>
    /// Starts a run (0x455AC0, 0x455C30, ARC-MAGIC-009's <see cref="SpellRunRules.Create"/>): the invocation check, a slot and
    /// the run; a run without a parent gets its BEGIN as a process event 2 ms later (the creation's), a run with one waits for
    /// its casting goal's release frame (<see cref="SessionSpellRunActionKind.Begin"/>). Refused, in order: a call from inside the
    /// run rules (a host port; <see cref="GameSessionFailure.InvalidSpellRun"/>); the version; the rules
    /// (<see cref="GameSessionFailure.SpellRunRefused"/> with the creation's status); the event budget; the revision.
    /// </summary>
    public SessionSpellRunResult StartSpellRun(GameSessionVersion expected, SpellRunRequest request, SpellRunRecord record, ISpellInvocationWorld world,
        ISpellRollSource rolls, bool magicDisabled = false)
    {
        _core.ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(rolls);
        if (_spellRunsBusy) return RejectRun(GameSessionFailure.InvalidSpellRun);
        if (!_core.IsCurrent(expected)) return RejectRun(GameSessionFailure.StaleVersion);
        var creation = SpellRunRules.Create(_spellRuns, request, record, world, rolls, _core.Rules.Magic, magicDisabled);
        if (creation.Status != SpellRunCreationStatus.Created)
            return new(GameSessionDisposition.Rejected, GameSessionFailure.SpellRunRefused, creation, [], _core.Version);
        SpellRunEvent[] queued = creation.BeginEvent ? [new(creation.Run!.Id, SpellRunEventCode.Process, SpellRunSystem.ParentlessBeginDelayMs)] : [];
        if (!SpellEventsFit(queued.Length)) return RejectRun(GameSessionFailure.EventBudgetExceeded);
        if (_core.Revision == long.MaxValue) return RejectRun(GameSessionFailure.RevisionExhausted);
        _spellRuns = creation.Table;
        _startOf[creation.Run!.Id] = ++_starts;
        QueueSpellEvents(queued);
        _core.Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, creation, [], _core.Version);
    }

    /// <summary>
    /// Acts on the session's runs through the run rules (<see cref="SpellRunSystem"/>) with the host's world: the table changes,
    /// the events the rules queue are added, the ticks they remove are removed, and the notes are handed back. Refused, in order:
    /// an undefined action, a run outside 0..511, a missing object, or a call from inside the run rules (a host port;
    /// <see cref="GameSessionFailure.InvalidSpellRun"/>); the version; the event budget (the runs stay as they were; what the host's
    /// ports already did is the host's); the revision. An action that changes nothing is <see cref="GameSessionDisposition.NoChange"/>;
    /// its notes (payments, messages) still come back and are the host's to apply.
    /// </summary>
    public SessionSpellRunResult ActOnSpellRun(GameSessionVersion expected, ISpellRunHost host, SessionSpellRunAction action)
    {
        _core.ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(action);
        var objectScoped = action.Kind is SessionSpellRunActionKind.Demaintain or SessionSpellRunActionKind.ClearSources or SessionSpellRunActionKind.ObjectGone or SessionSpellRunActionKind.Dispel;
        if (!Enum.IsDefined(action.Kind) || (objectScoped ? !SessionValidation.Entity(action.Object) : action.Run is < 0 or >= SpellRunTable.Slots)
            || _spellRunsBusy)
            return RejectRun(GameSessionFailure.InvalidSpellRun);
        if (!_core.IsCurrent(expected)) return RejectRun(GameSessionFailure.StaleVersion);
        return ActCore(host, action, _maintainBar);
    }

    // An admitted action on the runs, starting from <paramref name="bar"/> (the session's bar, or the bar with a clicked slot
    // stopping, ARC-MAGIC-026).
    private SessionSpellRunResult ActCore(ISpellRunHost host, SessionSpellRunAction action, MaintainBar bar)
    {
        var before = _maintainBar;
        var system = NewSpellSystem(host);
        system.Stood = run => _startOf[run] <= action.Starts;
        BeginRunRules(system);
        try { _maintainBar = bar; Act(system, action); }
        finally { EndRunRules(); _maintainBar = before; _session.DrainCritterStarts(); }
        if (!system.Changed(_spellRuns))
        {
            // Its payments come back for the host to apply, so their last cost follows (not saved, no revision).
            _spellLastCost = system.LastCostCharged;
            // Only the bar can have changed (a clicked slot's stopping state with an interrupt that changed no run; defensive, as an
            // interrupt of a run the bar holds always sets it).
            var after = MaintainBarAfter(system, bar);
            if (after.SameAs(_maintainBar)) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, null, system.Notes, _core.Version);
            if (_core.Revision == long.MaxValue) return RejectRun(GameSessionFailure.RevisionExhausted);
            _maintainBar = after;
            _core.Revise();
            return new(GameSessionDisposition.Changed, GameSessionFailure.None, null, system.Notes, _core.Version);
        }
        if (!SpellEventsFit(system.Queued.Count)) return RejectRun(GameSessionFailure.EventBudgetExceeded);
        if (_core.Revision == long.MaxValue) return RejectRun(GameSessionFailure.RevisionExhausted);
        CommitSpellSystem(system, bar);
        _core.Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, null, system.Notes, _core.Version);
    }

    private static void Act(SpellRunSystem system, SessionSpellRunAction action)
    {
        switch (action.Kind)
        {
            case SessionSpellRunActionKind.Begin: system.Begin(action.Run); break;
            case SessionSpellRunActionKind.Callback: system.SetAndProcess(action.Run, SpellRunAction.Callback); break;
            case SessionSpellRunActionKind.EndCallback: system.SetAndProcess(action.Run, SpellRunAction.EndCallback); break;
            case SessionSpellRunActionKind.Interrupt: system.Interrupt(action.Run); break;
            case SessionSpellRunActionKind.ForceEnd: system.ForceEnd(action.Run); break;
            case SessionSpellRunActionKind.Free: system.Free(action.Run, chargeBegin: false); break;
            case SessionSpellRunActionKind.FreeCharged: system.Free(action.Run, chargeBegin: true); break;
            case SessionSpellRunActionKind.EndByEvent: if (system.Stood(action.Run)) system.EndByEvent(action.Run); break;
            case SessionSpellRunActionKind.DetachSource: system.DetachSource(action.Run); break;
            case SessionSpellRunActionKind.ClearSource: system.ClearSource(action.Run); break;
            case SessionSpellRunActionKind.Demaintain: system.Demaintain(action.Object!); break;
            case SessionSpellRunActionKind.ClearSources: system.ClearSources(action.Object!); break;
            case SessionSpellRunActionKind.ObjectGone: system.ObjectGone(action.Object!, action.Run); break;
            case SessionSpellRunActionKind.Dispel: system.Dispel(action.Object!, action.Run); break;
        }
    }

    // A magic-tech event (0x459430): through the pass host's run rules, or (no host, or the rules act already) consumed and reported not run.
    internal GameEventHandlerOutcome FireSpellRun(GameEventFiring firing, ISpellRunHost? host)
    {
        var run = (int)firing.Event.Payload.Values[1];
        var code = (SpellRunEventCode)firing.Event.Payload.Values[2];
        if (host is null || _spellRunsBusy)
        {
            _passSpellRuns?.Add(new(firing.Event, run, code, false, []));
            return GameEventHandlerOutcome.Refused;
        }
        var system = NewSpellSystem(host);
        BeginRunRules(system);
        try { system.Fire(run, code); }
        finally { EndRunRules(); _session.DrainCritterStarts(); }
        if (!system.Changed(_spellRuns))
        {
            // No bar change without a table change here: a removal comes with its run's end or free, an add with its tick.
            _spellLastCost = system.LastCostCharged;
            _passSpellRuns?.Add(new(firing.Event, run, code, true, system.Notes));
            return GameEventHandlerOutcome.Completed;
        }
        // The event left the queue; what the rules queue must fit, or the step is not applied.
        if (!SpellEventsFit(system.Queued.Count) || _core.Revision == long.MaxValue)
        {
            _passSpellRuns?.Add(new(firing.Event, run, code, false, system.Notes));
            return GameEventHandlerOutcome.Refused;
        }
        CommitSpellSystem(system, _maintainBar);
        _core.Revise();
        _passSpellRuns?.Add(new(firing.Event, run, code, true, system.Notes));
        return GameEventHandlerOutcome.Completed;
    }

    // ARC-MAGIC-026: the bar after the run rules' notes (adds and removes in order, the freed runs' slots emptied).
    private MaintainBar MaintainBarAfter(SpellRunSystem system, MaintainBar bar) =>
        MaintainBarRules.Apply(bar, system.Notes, id => system.Table[id], _session.HeroEffectiveStat(CharacterStat.Intelligence) ?? 0);

    private SpellRunSystem NewSpellSystem(ISpellRunHost host) =>
        new(_spellRuns, host, _core.Rules.Magic, _events.QueryPending().Where(IsSpellTick).Select(e => (int)e.Payload.Values[1]), _spellLastCost);

    private static bool IsSpellTick(GameEvent e) => e.Kind == SessionEventKinds.SpellRun && e.Payload.Values[2] == (long)SpellRunEventCode.Tick;

    private bool SpellEventsFit(int added) =>
        _events.QueryPending().Count(e => e.Kind == SessionEventKinds.SpellRun) + added <= SessionEventKinds.MaxSpellRunEvents &&
        _events.Count + added <= _events.Limits.MaxPending && _events.NextSequence <= long.MaxValue - added;

    private void CommitSpellSystem(SpellRunSystem system, MaintainBar bar)
    {
        _maintainBar = MaintainBarAfter(system, bar);
        _spellRuns = system.Table;
        _spellLastCost = system.LastCostCharged;
        // ARC-DEV-352 (SUM7): a freed run's summoned list goes with its slot; the objects stay.
        foreach (var note in system.Notes)
            if (note.Kind == SpellRunNoteKind.Freed) _inventory.LetGoOfRun(note.Run);
        foreach (var run in system.RemovedEvents)
            _events.RemoveAll(SessionEventKinds.SpellRun, e => e.Payload.Values[1] == run);
        foreach (var run in system.RemovedTicks)
            _events.RemoveAll(SessionEventKinds.SpellRun, e => e.Payload.Values[1] == run && e.Payload.Values[2] == (long)SpellRunEventCode.Tick);
        QueueSpellEvents(system.Queued);
    }

    private void QueueSpellEvents(IReadOnlyList<SpellRunEvent> events)
    {
        var now = _clock.QueryClockSnapshot().GameTimestampMs;
        foreach (var e in events)
        {
            var scheduled = _events.ScheduleAfter(SessionEventKinds.SpellRun, GameEventPayload.Of([], now, e.Run, (long)e.Code), Math.Max(1, e.DelayMs),
                _session.EventClocks(now));
            // Every refusal was checked before (the kind keeps any number), so a failure here is a defect.
            if (scheduled.Disposition != GameEventScheduleDisposition.Added) throw new InvalidOperationException("An admitted magic-tech event could not be scheduled.");
        }
    }

    private SessionSpellRunResult RejectRun(GameSessionFailure failure) => new(GameSessionDisposition.Rejected, failure, null, [], _core.Version);
}
