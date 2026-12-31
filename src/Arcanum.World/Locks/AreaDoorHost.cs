using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Locks;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;

namespace Arcanum.World;

/// <summary>
/// ARC-DEV-138 (MIG13 S7, docs/architecture/goal-table.md §3.5, the S7 read GT38–GT51): the host of the shown map's doors and windows as owners of goal runs. A door's change is its own
/// run on the session's table: <see cref="Open"/> starts goal 70 (the opening: the first open step at once, one more per ART frame delay, the open sound, then goal 72 after 1.5 s unless the portal
/// keeps itself open), 72 tests the doorway every 1.5 s (no close in a round, none with a living critter on the door's tile) and starts 71, the closing, whose last step closes the door;
/// <see cref="Close"/> starts 71 at once. The run is the start of the original's goals 12 and 50 (their node 8 and node 4): the opener's own goals 11, 12, 49 and 50 are nodes of the
/// executor (<see cref="AiExecutorRules.StepDoor"/>) that the hero's click and the walkers' door step will push in the slices S10 and S11; until then the viewer decides the open attempt itself
/// (<see cref="AreaPortals.Decide"/>) and charges the action points. The runs step on the animation clock inside the frame step (<see cref="IGoalStepHost"/>), so they stop with the pause and take
/// a round's time jump once; each step writes the session's frame (the passage rule reads it), so a door is passable from its first open step and blocks again at its last close step.
/// This host answers the door ports from the session and the portals; a critter's tiles and the sounds are the viewer's.
/// </summary>
public sealed class AreaDoorHost : IAiDoorWorld, IGoalStepHost
{
    private readonly GameSessionOwner _session;
    private readonly AreaPortals _portals;
    private readonly Func<IEnumerable<AreaStepCell>> _critters;
    private readonly Action<AreaPortal, DoorSound> _sound;
    private readonly StartPorts _startPorts;

    /// <param name="critters">The tiles of the living player characters and NPCs of the map (world cells), read when a pending close tests the doorway.</param>
    /// <param name="sound">Plays a door's sound at its place.</param>
    public AreaDoorHost(GameSessionOwner session, AreaPortals portals, Func<IEnumerable<AreaStepCell>> critters, Action<AreaPortal, DoorSound> sound)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _portals = portals ?? throw new ArgumentNullException(nameof(portals));
        _critters = critters ?? throw new ArgumentNullException(nameof(critters));
        _sound = sound ?? throw new ArgumentNullException(nameof(sound));
        _startPorts = new(this);
    }

    /// <summary>
    /// ARC-DEV-176 (MIG13 S11d): the viewer's side of the hero as opener. <see cref="HeroUse"/> is the use node of goal 12 for the hero (0x428A10: the 2 action points first, then the door's use script, <see cref="HeroScript"/>): false ends the run.
    /// <see cref="HeroNotice"/> reports what a door goal of the hero did (a refusal of the open attempt: locked, jammed, held, script; the opening or closing started) for the status line and the locked sound.
    /// </summary>
    public Func<AreaPortal, bool>? HeroUse { get; set; }
    public Action<AreaPortal, AreaPortalUse>? HeroNotice { get; set; }

    /// <summary>
    /// ARC-WORLD-1469, ARC-WORLD-1668 (ledger TT18, TT7; 0x428A10 → 0x441980 point 1): the viewer's side of an NPC or a companion as opener. The use node of goal 12 for it runs the door's use script through the object entry point with
    /// the opener as the triggerer and the extra object: first the door's trap meets the opener (a trap spotted now, a native run that went off or a refused meeting stops the use), then the door's own use script (an ordinary trap script
    /// included) runs, and an answer of "skip default" stops the use too. The opener's entity and the portal in; true when the use stops, so the opener's run ends and the door stays shut. Null: nothing is met or run, as before.
    /// </summary>
    public Func<string, AreaPortal, bool>? OpenerScript { get; set; }

    /// <summary>
    /// ARC-WORLD-1581, ARC-WORLD-1668 (ledger TT18, TT7): the same for the hero as opener. After <see cref="HeroUse"/> charged the 2 action points (the node's first call, 0x4B7CD0 with the cost 2, for any target type: CT3) the node runs the door's use script through the object entry
    /// point with the hero as the triggerer and the extra object: the door's trap meets the hero first, then the door's own use script runs (the portal in; true when the use stops: the trap was spotted now, a native run went off, the session refused
    /// the meeting, or the script answered "skip default"), which ends the run and leaves the door shut (the points stay spent). Null: nothing is met or run, as before.
    /// </summary>
    public Func<AreaPortal, bool>? HeroScript { get; set; }

    /// <summary>Whether the hero has noticed a trap on the door. Null: he knows of none.</summary>
    public Func<AreaPortal, bool>? HeroKnowsTrap { get; set; }
    /// <summary>Whether the hero's walk leaves the door shut without a try (<see cref="HeroAdapter.HeldWalkStopsAt"/>). Null: never.</summary>
    public Func<AreaPortal, bool>? HeroHoldsBack { get; set; }

    /// <summary>The door (no window) of that object that still bars a way: neither destroyed nor broken, and able to open.</summary>
    public AreaPortal? StandingDoor(AreaObjectKey key) =>
        _portals.TryGet(key, out var portal) && portal.Art.Door && portal.OpenFrame != 0 && (State(portal).Flags & LockRules.BustedBit) == 0 && DoorValid(portal.Entity) ? portal : null;

    /// <summary>
    /// The closed, idle door or window (its entity) on a step of the hero who may take that step (the walker's door test 0x440700 and the node 0x4284F0, for the hero); null when there is none, and when the step is shut to him: he does not try what his way does not lead through.
    /// A step uses one door: the original names the first shut one alone (0x43FE00), and when the walker's goal pops that one still stands at its first frame while its run is on, so a second leaf on the same step is not asked.
    /// <paramref name="source"/> holds his own passages and rule for critters; <paramref name="pastCritters"/>: a creature in the way hides no door.
    /// </summary>
    public string? ShutOn(AreaRouteSource source, CellCoord from, CellCoord next, bool pastCritters)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (AiExecutorRules.Distance(from, next) != 1) return null;
        var direction = RoutePlanner.Toward(from, next);
        AreaPortal? shut = null;
        // The doors come first: most steps cross none, and then nothing else is asked.
        if (!source.ShutDoorOn(from, direction, step => (shut = FirstShut(step, AreaHeroRunsHost.Hero)) is not null) || shut is null) return null;
        return source.Assess(from, direction) == RouteStepVerdict.Open || pastCritters && source.StepPastCritters(from, direction).Open ? shut.Entity : null;
    }

    /// <summary>The door or window <paramref name="walker"/> (a critter's session entity, or <see cref="AreaHeroRunsHost.Hero"/>) uses on a step that is open to it: the first shut one, and none while that one has a run
    /// (ledger R6808-1 and R6808-2). One rule for the hero, a companion and an NPC.</summary>
    public AreaPortal? FirstShut(AreaStepAssessment step, string walker)
    {
        ArgumentNullException.ThrowIfNull(step);
        // The leaf it has just used has perhaps left its first frame already; one that somebody else opens is passed over there.
        foreach (var key in step.Portals)
            if (_portals.TryGet(key, out var portal) && RunsOf(portal).FirstOrDefault()?.Top is { Goal: GoalType.AnimateDoorOpen } run && run.Target == walker) return null;
        return _portals.CrossedClosed(_session, step, open: true).FirstOrDefault() is { } first && !DoorBusy(first.Entity) ? first : null;
    }

    /// <summary>ARC-AI-4169 (ledger LV4, DN2): whether an opener (the hero too, ARC-AI-4170) stands where its open attempt on the portal counts as leaving a building. Null: never.</summary>
    public Func<string, AreaPortal, bool>? Leaving { get; set; }

    /// <inheritdoc />
    public bool DoorOpenerCapable(string opener) => _portals.MayHandle(_session, opener);

    /// <summary>The session this host's doors belong to.</summary>
    public GameSessionOwner Session => _session;

    /// <summary>The runs this host stepped (a test and the diagnostic line read it).</summary>
    public int Steps { get; private set; }

    /// <summary>Whether <paramref name="entity"/> is a door or window of the shown map.</summary>
    public bool Owns(string entity) => _portals.ByEntity(entity) is not null;

    /// <summary>Starts the door's opening as its own run (goal 12's node 8, starter 0x4246E0): the runs of the door end first (level 3), the first step comes 5 animation milliseconds later. False
    /// when the table refused the start. <paramref name="opener"/> is the critter that opened it.</summary>
    public bool Open(AreaPortal portal, string opener) => Start(portal, GoalType.AnimateDoorOpen, opener);

    /// <summary>Starts the door's closing (goal 50's node 4): a magically held door refuses (the caller decided; the run's own begin does not test it).</summary>
    public bool Close(AreaPortal portal, string opener) => Start(portal, GoalType.AnimateDoorClosed, opener);

    /// <summary>The fallback of a start the table refused (spell runs hold it, the queue is full): the final open frame is written at once, as before the door had a run, so a step the actor already
    /// took through the door does not cross a portal that stays shut. False when the portal cannot open or the session refused.</summary>
    public bool OpenNow(AreaPortal portal) => portal.OpenFrame != 0
        && _session.SetOpenableFrame(_session.Version, _portals.Openable(portal), portal.Baseline, portal.OpenFrame).Disposition != GameSessionDisposition.Rejected;

    /// <summary>The door's runs in the table (an opening, a pending close or a closing), in slot order.</summary>
    public IReadOnlyList<GoalRun> RunsOf(AreaPortal portal) => _session.QueryGoals().RunsOf(portal.Entity);

    /// <summary>The goal a door is playing now (70, 71 or 72), or null when it has no run.</summary>
    public GoalType? GoalOf(AreaPortal portal) => RunsOf(portal).FirstOrDefault()?.Top.Goal;

    private bool Start(AreaPortal portal, GoalType goal, string opener)
    {
        var started = _session.StartGoal(new GoalStartRequest(portal.Entity, GoalStarters.Generic, AiExecutorRules.DoorRunFrame(goal, opener)), _startPorts);
        foreach (var end in started.Ended) EndNodes(end);
        return started.Started;
    }

    /// <summary>The end nodes of a door run the table ended from outside the stepper (a start's interrupts, a map's close): a closing that was cut short closes the door. A reset runs none
    /// and a killed run skips them (GS21). The AI host hands the ends it drains here.</summary>
    public void EndNodes(GoalRunEnd end)
    {
        if (end.Kind is GoalEndKind.Reset or GoalEndKind.Killed || !Owns(end.Run.Owner)) return;
        AiExecutorRules.EndDoorRun(end.Run, this);
    }

    /// <summary>The level of the break's interrupt of the door's runs (0x43F1C0 → 0x424070 with level 5; the same as <see cref="AreaSceneryHost.BreakInterruptLevel"/>).</summary>
    public const int BreakInterruptLevel = AreaSceneryHost.BreakInterruptLevel;

    /// <summary>
    /// ARC-SCRIPT-2669 (ledger OD7, BS3c, 0x43F1C0 → 0x424070, rule 0x44E2C0): a break of a door or window that is not already destroyed starts with the interrupt of the object's goal runs at level 5, before the type dispatch (0x4F06E0), so before the BUST script.
    /// The door's runs (70 opening, 72 pending close, 71 closing) have priority 3 and are not no-interrupt, so the walk ends them in slot order; a closing that was cut short snaps the door shut by its end node (0x42B6F0, as any interrupt of it does), an
    /// opening or a pending close leaves it where it stands. The attempt goals 12 and 50 are no-interrupt and belong to the opener, not the door, so they are not on this owner. A call the session refuses for a pass in progress is tried again by <see cref="RetryPending"/>. True when a run of the door ended.
    /// </summary>
    public bool ObjectBroken(string entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (!Owns(entity)) return false;
        var change = _session.InterruptGoals(entity, BreakInterruptLevel);
        if (change.Failure == SessionGoalFailure.PassInProgress) { _pendingInterrupt.Add(entity); return false; }
        var ended = false;
        foreach (var end in change.Ended) { ended = true; EndNodes(end); }
        return ended;
    }

    /// <summary>ARC-SCRIPT-2669: the breaks whose interrupt the session refused for a pass in progress are tried again (the viewer calls it each frame). Returns how many doors had a run end.</summary>
    public int RetryPending()
    {
        if (_pendingInterrupt.Count == 0) return 0;
        var ended = 0;
        foreach (var entity in _pendingInterrupt.ToArray())
        {
            _pendingInterrupt.Remove(entity);
            if (ObjectBroken(entity)) ended++;
        }
        return ended;
    }

    private readonly HashSet<string> _pendingInterrupt = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public SessionGoalStepAnswer StepGoal(GoalRun run, FrameClocks clocks)
    {
        ArgumentNullException.ThrowIfNull(run);
        // A door of another window of the map (the view moved on) has no portal here: its run ends and the door stays where it stands.
        if (!Owns(run.Owner)) return SessionGoalStepAnswer.End;
        Steps++;
        var stepped = GoalStepper.StepDoor(run, this);
        if (stepped.End is GoalStepperEnd.Killed or GoalStepperEnd.NodeLimit or GoalStepperEnd.Overflow) AiExecutorRules.EndDoorRun(run, this);
        // A node that ended the run from outside (its own start's interrupt) ran the end nodes already; the session's close ends the marked run.
        return !_session.QueryGoals().TryGet(run.Handle, out var now) || now.Done ? SessionGoalStepAnswer.End : stepped.Answer;
    }

    // ---- the door ports ----

    private AreaPortal? Portal(string door) => _portals.ByEntity(door);

    public bool DoorValid(string door) => Portal(door) is { } portal
        && _session.QueryObjectCondition(_portals.Map, portal.Entity, DamageableObjectKind.Portal) != SessionObjectCondition.Destroyed;

    public bool DoorOpen(string door) => Portal(door) is { } portal && _portals.Frame(_session, portal) != 0;

    public bool DoorBusy(string door) => _session.QueryGoals().MainRunOf(door) is not null;

    public bool DoorRefusesOpen(string opener, string door)
    {
        if (Portal(door) is not { } portal) return true;
        // Nothing is told: the repeats of the held button come here four times a second.
        if (opener == AreaHeroRunsHost.Hero && HeroHoldsBack?.Invoke(portal) == true) return true;
        // A portal with no open frame (a one-frame ART) cannot open: the attempt refuses it, as the viewer's open decision did (AreaPortals.Decide), so nothing is charged and nothing starts.
        // ARC-AI-4170: the hero's own attempt asks the leaving case too, from the tile it stands on (ledger LV2, LV4).
        var leaving = Leaving?.Invoke(opener, portal) == true;
        var refusal = _portals.OpenRefusal(_session, portal, opener, leaving) ?? (portal.OpenFrame == 0 ? AreaPortalUse.CannotOpen : null);
        if (refusal is { } why && opener == AreaHeroRunsHost.Hero) HeroNotice?.Invoke(portal, why);
        return refusal is not null;
    }

    public bool UseDoor(string opener, string door) => Portal(door) is not { } portal
        || (opener == AreaHeroRunsHost.Hero ? HeroUse?.Invoke(portal) != false && HeroScript?.Invoke(portal) != true : OpenerScript?.Invoke(opener, portal) != true);

    public bool DoorHeld(string door) => Portal(door) is { } portal && (State(portal).Flags & LockRules.MagicallyHeldBit) != 0;

    public bool DoorStaysOpen(string door) => Portal(door) is { } portal && (State(portal).Flags & LockRules.StaysOpenBit) != 0;

    public bool DoorRound => _session.QueryCombatRound() is not null;

    public bool DoorwayOccupied(string door) => Portal(door) is { } portal && _critters().Any(cell => cell == portal.Cell);

    public bool StartDoorRun(string door, GoalType goal, string opener)
    {
        if (Portal(door) is not { } portal || !Start(portal, goal, opener)) return false;
        if (opener == AreaHeroRunsHost.Hero) HeroNotice?.Invoke(portal, goal == GoalType.AnimateDoorOpen ? AreaPortalUse.Opened : AreaPortalUse.Closed);
        return true;
    }

    /// <summary>The portal of a door's session entity, or null when it is not a portal of the shown map.</summary>
    public AreaPortal? PortalOf(string entity) => Portal(entity);

    public bool DoorStep(string door, bool opening)
    {
        if (Portal(door) is not { } portal) return false;
        var frame = _portals.Frame(_session, portal);
        if ((opening ? PortalFrameRules.OpenStep(portal.Art, frame) : PortalFrameRules.CloseStep(portal.Art, frame)) is not { } step) return false;
        return _session.SetOpenableFrame(_session.Version, _portals.Openable(portal), portal.Baseline, step.Frame).Disposition != GameSessionDisposition.Rejected;
    }

    public int DoorStepMs(string door) => Portal(door) is { } portal ? (int)Math.Min(portal.StepMs, int.MaxValue) : 100;

    public void PlayDoorSound(string door, DoorSound sound)
    {
        if (Portal(door) is { } portal) _sound(portal, sound);
    }

    public void SnapDoorClosed(string door)
    {
        if (Portal(door) is { } portal)
            _session.SetOpenableFrame(_session.Version, _portals.Openable(portal), portal.Baseline, PortalFrameRules.Closed);
    }

    private SessionOpenableState State(AreaPortal portal) => _session.QueryOpenable(_portals.Openable(portal), portal.Baseline);

    // The table's start ports: a door's start passes every gate (the starter 0x4246E0 calls none, GT42); nothing loads; a destroyed door is not started for.
    private sealed class StartPorts(AreaDoorHost host) : IGoalStartPorts
    {
        public bool GatePasses(GoalStartRequest request) => true;
        public bool Loading => false;
        public bool IsDestroyed(string owner) => host.Portal(owner) is { } portal
            && host._session.QueryObjectCondition(host._portals.Map, portal.Entity, DamageableObjectKind.Portal) == SessionObjectCondition.Destroyed;
    }
}
