using Arcanum.Data.Traversal;
using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;

namespace Arcanum.World;

/// <summary>What the hero runs this moment, as far as the round and the right release need it.</summary>
public readonly record struct AreaHeroActionFacts(bool Settled, bool Attacking, bool Casting, bool StickHeld, bool Turning, bool Walking)
{
    /// <summary>The hero runs no action: settled, no walk, attack, cast, turn (goal 53) or held stick.</summary>
    public bool Idle => Settled && !Attacking && !Casting && !StickHeld && !Turning && !Walking;
}

/// <summary>ARC-DEV-4726: what the hero's combat mode and turn-based round ask of their host (the viewer and the quest kit).</summary>
public interface IHeroCombatLive
{
    /// <summary>The session, or null without one.</summary>
    GameSessionOwner? Session { get; }
    /// <summary>An AREA map is shown, so combat mode and rounds exist.</summary>
    bool Active { get; }
    /// <summary>The hero's AREA grid, or null when the hero is not drawn on one.</summary>
    AreaGridSession? Grid { get; }
    /// <summary>ARC-UI-1950: the map the hero's click walk plans over (its occupants and terrain), for the hover preview's path request; null without one (the preview counts straight-line steps).</summary>
    AreaRouteSource? HoverRouteSource(AreaGridSession grid) => null;
    /// <summary>A combat host reads the critters' values.</summary>
    bool HasCombat { get; }
    /// <summary>The shown map's runtime number.</summary>
    int Map { get; }
    /// <summary>The companions of the shown map at their live world cells.</summary>
    IEnumerable<(string Entity, CellCoord World)> Companions();
    /// <summary>The shown map's companion bodies; null without any.</summary>
    AreaCompanionGroup? CompanionGroup { get; }
    /// <summary>The map's AI host as it stands, never built by asking (where the walked NPCs are read).</summary>
    AreaAiHost? BuiltAi { get; }
    /// <summary>The original's turn-based setting.</summary>
    bool TurnBasedSetting { get; set; }
    /// <summary>The setting is kept as the player's preference.</summary>
    void SaveTurnBasedSetting(bool value, bool chosen);
    /// <summary>The round's world for a session call.</summary>
    ISessionCombatWorld World();
    /// <summary>The map's AI host; asking may build it (and revise the session). Null without one.</summary>
    AreaAiHost? Ai();
    /// <summary>The exit gate's facts (0x4B3D90).</summary>
    SessionCombatExit CombatExit();
    /// <summary>What the hero runs now.</summary>
    AreaHeroActionFacts Action();
    /// <summary>An attack plays that keeps the hero from switching the turn-based setting.</summary>
    bool AttackPlaying { get; }
    /// <summary>A cast goal plays.</summary>
    bool Casting { get; }
    /// <summary>The hero is falling, down or getting up.</summary>
    bool Lying { get; }
    /// <summary>The hero holds its idle fidget.</summary>
    bool Fidgeting { get; }
    /// <summary>A real-time frame step fires the turn-based event.</summary>
    bool HasFrameSource { get; }
    /// <summary>A transfer, reset or reload waits, so the frame is not stepped.</summary>
    bool FramePending { get; }
    void CancelAttack(string why);
    /// <summary>A round began: the hero's walk and approaches end.</summary>
    void InterruptForRound();
    /// <summary>The hero's walk ends with <paramref name="reason"/>.</summary>
    void StopRoute(string reason);
    /// <summary>The hero's stored location is <paramref name="cell"/> (a chart cell).</summary>
    void WriteHeroLocation(CellCoord cell);
    /// <summary>One action-point charge of the hero.</summary>
    void Charged(string what, int cost, AreaHeroCharge charge);
    void TurnBasedNotice(string text);
    void CombatModeNotice(string text);
    /// <summary>A run step in combat mode took the last fatigue: the rest of the move walks.</summary>
    void OutOfFatigue();
    /// <summary>The right release ended prowling (or was refused: <paramref name="failure"/>).</summary>
    void ConcealmentLeft(GameSessionFailure? failure);
    /// <summary>The right release's tail (RR5): the hero's runs are interrupted and it turns toward <paramref name="pointer"/>.</summary>
    HeroRequestResult StopHero(CellCoord? pointer);
    void Refresh();
    void Log(string line);
    void LogRound(IReadOnlyList<SessionCombatEvent> events);
}

/// <summary>
/// ARC-DEV-4726: the hero's combat mode (ARC-COMBAT-004, -022) and turn-based round (ARC-COMBAT-020) over the session's combat domain (ARC-COMBAT-003), moved out of the viewer; Godot-free.
/// The host reads keys, the pointer and the guards on who owns input; this class holds what they decide.
/// </summary>
public sealed class AreaHeroCombatHost
{
    private readonly IHeroCombatLive _live;
    private readonly AreaSectorEntries _sectorEntries;
    private long _seenSubturns = -1;
    // The session's refused requests for the turn-based event already answered by a frame pass, and the session they were counted in.
    private long _seenTurnBasedRefusals;
    private WeakReference<GameSessionOwner>? _seenRefusalsOf;

    /// <param name="entries">The world's record of sector entries when another owner keeps it (the quest kit), else this host's own.</param>
    public AreaHeroCombatHost(IHeroCombatLive live, AreaSectorEntries? entries = null)
    {
        _live = live ?? throw new ArgumentNullException(nameof(live));
        _sectorEntries = entries ?? new();
    }

    /// <summary>ARC-MAGIC-5646: when the shown map's critters entered their sectors, brought up to now, for the order of the round's scan and of a script's critters in vicinity.</summary>
    public AreaSectorEntries SectorEntries { get { ObserveSectorEntries(); return _sectorEntries; } }

    public bool HeroInCombatMode => _live.Session is { } session && session.QueryHero() is not null && session.QueryCombatMode(SessionCombatant.Hero);

    /// <summary>A turn-based round runs on an AREA map.</summary>
    public bool InRound => _live.Active && _live.Session?.QueryCombatRound() is not null;

    /// <summary>ARC-COMBAT-020: a world press waits, for another participant holds the turn.</summary>
    public bool AnotherHasTheTurn => InRound && _live.Session?.QueryCombatRound() is { Actor.IsHero: false };

    public bool HeroIdle => _live.Grid is not null && _live.Action().Idle;

    /// <summary>The combat-mode context of every toggle: the turn-based setting and the round's world. A round that runs is ended by
    /// leaving whatever the host can scan (leaving needs no world).</summary>
    public SessionCombatModeContext Context() => _live.TurnBasedSetting && _live.HasCombat && _live.Grid is not null
        ? new() { TurnBased = true, World = _live.World() }
        : _live.Session?.QueryCombatRound() is not null ? new() { TurnBased = true } : SessionCombatModeContext.RealTime;

    // ---- the pending cost ----

    /// <summary>ARC-UI-1114 (CH4): the action-point cost the last check stored, which the lamps show against the points.</summary>
    public int PendingCost { get; private set; }

    /// <summary>A subturn start clears the pending cost (the original's subturn start runs the action-point check with 0, CH4); called before any read or write of the pending cost of <paramref name="round"/>.</summary>
    public void NoteSubturn(SessionCombatRound round)
    {
        ArgumentNullException.ThrowIfNull(round);
        if (round.SubturnStarts == _seenSubturns) return;
        _seenSubturns = round.SubturnStarts;
        PendingCost = 0;
    }

    /// <summary>An action-point check of <paramref name="round"/> stores <paramref name="cost"/> as the pending one (a hover preview's, or a charge's).</summary>
    public void StorePendingCost(SessionCombatRound? round, int cost)
    {
        if (round is not null) NoteSubturn(round);
        PendingCost = cost;
    }

    /// <summary>The end of a round and a replaced session start afresh (the original's load resets the pending cost).</summary>
    public void ResetPendingCost()
    {
        PendingCost = 0;
        _seenSubturns = -1;
    }

    /// <summary>
    /// ARC-UI-1114 (CH4, 0x557370): on the hero's subturn of a round the action under the pointer runs its action-point check, whose cost is
    /// stored as the pending one; an action that runs no check leaves it. <paramref name="target"/> is the row of the object under the pointer (none for
    /// none), measured to where it stands now (<see cref="AreaLiveCell"/>: a companion or a walked NPC has left its map-data cell), <paramref name="pointed"/> the chart cell a walk goes to.
    /// </summary>
    public void PreviewHover(AreaHoverAction action, AreaObjectRecord? target, CellCoord? pointed, bool alwaysRun)
    {
        if (!InRound || _live.Session?.QueryCombatRound() is not { Actor.IsHero: true } round || _live.Grid is null) return;
        NoteSubturn(round);
        if (OrderCost(action, target, pointed, alwaysRun) is { } value) StorePendingCost(round, value);
    }

    /// <summary>The points an order would take from the hero in his turn of a round, the way to it included; null outside of his turn and for an order that takes none. Asking changes nothing.</summary>
    /// <param name="walks">False: only what is done at the end of the way.</param>
    public int? OrderCost(AreaHoverAction action, AreaObjectRecord? target, CellCoord? pointed, bool alwaysRun, bool walks = true)
    {
        if (!InRound || _live.Session is not { } session || session.QueryCombatRound() is not { Actor.IsHero: true } || _live.Grid is not { } grid) return null;
        var distance = 0L;
        CellCoord? goal = null;
        // A walk goes to the picked cell, even when the pointer is over an object that offers no action of its own.
        if (action != AreaHoverAction.Walk && target is { WorldX: not null, WorldY: not null } row)
        {
            var there = AreaLiveCell.Of(row, _live.CompanionGroup, _live.BuiltAi);
            var actor = grid.Chart.ToWorld(grid.State.CommittedCell);
            distance = Math.Max(Math.Abs(there.X - (long)actor.X), Math.Abs(there.Y - (long)actor.Y));
            goal = grid.Chart.ToChart(new AreaStepCell(there.X, there.Y));
        }
        else if (action == AreaHoverAction.Walk && pointed is { } cell)
        {
            var from = grid.State.CommittedCell;
            distance = Math.Max(Math.Abs((long)cell.X - from.X), Math.Abs((long)cell.Y - from.Y));
            goal = cell;
        }
        var hero = session.QueryHeroAttack() is { Supported: true } attack ? attack : null;
        var steps = !walks ? 0 : goal is { } to ? HoverPathSteps(action, session.Version, grid, to, distance, hero?.Range ?? 0) : null;
        return AreaActionPointPreview.Cost(action, (int)Math.Min(distance, TurnBasedRules.MaxPathSteps),
            hero is null ? 0 : TurnBasedRules.AttackCost(hero.WeaponSpeed), hero?.Range ?? 0, alwaysRun, steps,
            AreaSpellHolds.HeroForms(session).Polymorphed, target?.Type ?? -1, AreaSpellHolds.HeroPreviewHeld(session));
    }

    // ARC-UI-1950 (VC51-VC54, VC63): the path request the original's preview asks (0x41F3C0 through 0x4B7BA0) over the hero's own map: option 0 to the
    // tile for a walk and a pick-up, option 1 (the goal's gate skipped, one step short of it) for a use and an attack; at most 8 steps, 0 for a failed
    // path. Asked only when the action adds a move and the answer is not kept: the answer lasts for one state of the session (a step, a door or a
    // moved critter revises it) and one pair of cells, so a pointer resting on a cell, or sliding over the same cell, searches once.
    private int? HoverPathSteps(AreaHoverAction action, GameSessionVersion version, AreaGridSession grid, CellCoord goal, long distance, int weaponRange)
    {
        bool approach;
        switch (action)
        {
            case AreaHoverAction.Walk or AreaHoverAction.PickUp or AreaHoverAction.WalkToPickUp: approach = false; break;
            case AreaHoverAction.Use or AreaHoverAction.WalkToUse or AreaHoverAction.Loot or AreaHoverAction.WalkToLoot: approach = true; break;
            // A ranged weapon adds no move, a melee blow only beyond one cell (0x4B78D0).
            case AreaHoverAction.Attack or AreaHoverAction.WalkToAttack when weaponRange <= 1 && distance > 1: approach = true; break;
            default: return null;
        }
        // On the target's cell (or the walk's own): the request answers 0 without a search.
        if (distance == 0) return 0;
        if (_live.HoverRouteSource(grid) is not { } source) return null;
        var from = grid.State.CommittedCell;
        if (_hoverPathsVersion != version || _hoverPaths.Count >= HoverPathCacheLimit) { _hoverPaths.Clear(); _hoverPathsVersion = version; }
        var key = new HoverPathKey(from, goal, approach);
        if (_hoverPaths.TryGetValue(key, out var kept)) return kept;
        var steps = AreaActionPointPreview.PathSteps(source, from, goal, approach);
        _hoverPaths[key] = steps;
        return steps;
    }

    private const int HoverPathCacheLimit = 64;
    private readonly record struct HoverPathKey(CellCoord From, CellCoord To, bool Approach);
    private readonly Dictionary<HoverPathKey, int> _hoverPaths = [];
    private GameSessionVersion? _hoverPathsVersion;

    // ---- the turn-based round ----

    /// <summary>Space (the original's turn-based toggle): the setting, and with the hero in combat mode the round's start or end.</summary>
    public void ToggleTurnBased()
    {
        if (_live.Session is not { } session) return;
        if (session.QueryHero() is null || !_live.HasCombat || _live.Grid is null) { _live.TurnBasedNotice("turn-based needs a hero (start with --hero)"); _live.Refresh(); return; }
        var requested = !_live.TurnBasedSetting;
        if (requested && session.QueryHeroLife() is not { Status.IsActive: true }) { _live.TurnBasedNotice("the hero cannot act: turn-based stays off"); _live.Refresh(); return; }
        // The original refuses while the PC runs an animation it cannot interrupt; the viewer counts an attack and a cast as such.
        var busy = _live.AttackPlaying || _live.Casting;
        var result = session.SwitchTurnBased(session.Version, _live.TurnBasedSetting, requested, _live.World(), !busy);
        if (result.Store) _live.TurnBasedSetting = requested;
        // ARC-UI-013: the same setting as the options window's default combat mode, kept as a user preference.
        if (result.Store) _live.SaveTurnBasedSetting(requested, chosen: true);
        _live.LogRound(result.Round?.Events ?? []);
        if (result.Round is { Disposition: GameSessionDisposition.Changed } && session.QueryCombatRound() is not null) _live.InterruptForRound();
        _live.TurnBasedNotice(result switch
        {
            { Disposition: GameSessionDisposition.Rejected } => $"turn-based refused: {result.Failure}",
            { Store: false } => "turn-based unchanged: " + (busy ? "the hero's action cannot be interrupted" : "no round could start"),
            _ => $"turn-based {(_live.TurnBasedSetting ? "on" : "off")}" + (session.QueryCombatRound() is { } round ? $": round {round.Turn} began" : HeroInCombatMode ? "" : " (a round starts with combat mode)"),
        });
        _live.Log($"ARC-COMBAT-020 turn-based setting={_live.TurnBasedSetting} disposition={result.Disposition} failure={result.Failure} store={result.Store} round={session.QueryCombatRound()?.Turn}");
        _live.Refresh();
    }

    /// <summary>
    /// GR19 (ARC-DEV-078): a round a load brought takes its load rule (Original rebuilds it as round 1, Steamwoven resumes it)
    /// before the host hands the round's world to any other session call, so no commit keeps it as loaded: every frame before
    /// the world steps, and before each input action that may charge or end a subturn (the hero's charges do it in
    /// <see cref="AreaTurnBased.ChargeHero(GameSessionOwner, int, ISessionCombatWorld, out IReadOnlyList{SessionCombatEvent})"/>).
    /// A rebuilt round interrupts the hero's walk and approaches as a round's start does. NoChange once the rule ran.
    /// </summary>
    public void ResumeLoadedRound()
    {
        if (!InRound || !_live.HasCombat || _live.Grid is null || _live.Session is not { } session) return;
        var result = session.ResumeLoadedCombatRound(session.Version, _live.World());
        _live.LogRound(result.Events);
        if (result.Disposition == GameSessionDisposition.Rejected)
        {
            _live.TurnBasedNotice("loaded round refused: " + result.Failure);
            _live.Log($"ARC-DEV-078 loaded-round failure={result.Failure}");
            _live.Refresh();
            return;
        }
        if (result.Events.Count == 0) return;
        _live.Log($"ARC-DEV-078 loaded-round rules={session.Rules.Name} round={session.QueryCombatRound()?.Turn} actor={session.QueryCombatRound()?.Actor}");
        if (session.QueryCombatRound() is not null) _live.InterruptForRound();
        _live.Refresh();
    }

    /// <summary>E and the end-turn button: the hero's own subturn ends when it runs no action (the original's E with the PC idle, ledger CT5).</summary>
    public void EndSubturn()
    {
        ResumeLoadedRound();
        if (_live.Session is not { } session) return;
        if (session.QueryCombatRound() is not { } round) { _live.TurnBasedNotice("E: no turn-based round"); _live.Refresh(); return; }
        if (!round.Actor.IsHero) { _live.TurnBasedNotice("E: not the hero's turn"); _live.Refresh(); return; }
        if (!HeroIdle) { _live.TurnBasedNotice("E: the hero's action has not ended"); _live.Refresh(); return; }
        var result = session.EndCombatTurn(session.Version, SessionCombatant.Hero, _live.World());
        _live.LogRound(result.Events);
        _live.TurnBasedNotice(result.Disposition == GameSessionDisposition.Rejected ? $"E refused: {result.Failure}" : "the hero ended its turn");
        _live.Log($"ARC-COMBAT-020 end-turn disposition={result.Disposition} failure={result.Failure}");
        _live.Refresh();
    }

    /// <summary>
    /// The goal runner's guard ends the hero's turn within the step of its own run (ledger R6263-2, <see cref="GameSessionOwner.EndCombatTurn"/>: only in a round, only the current participant; the action points become 0 and the next participant's turn starts), so unlike
    /// <see cref="EndSubturn"/> it does not ask for an idle hero. The next participant acts at the round's next step.
    /// </summary>
    public void EndTurnOfRefusedOrder()
    {
        if (!InRound || !_live.HasCombat || _live.Grid is null || _live.Session is not { } session) return;
        // A loaded round takes its load rule first (GR19), through the session as a charge does: the host's own call would interrupt the run whose step this is.
        var resumed = session.ResumeLoadedCombatRound(session.Version, _live.World());
        _live.LogRound(resumed.Events);
        if (resumed.Disposition == GameSessionDisposition.Rejected || session.QueryCombatRound() is not { Actor.IsHero: true }) return;
        var result = session.EndCombatTurn(session.Version, SessionCombatant.Hero, _live.World());
        _live.LogRound(result.Events);
        _live.TurnBasedNotice(result.Disposition == GameSessionDisposition.Rejected ? $"turn end refused: {result.Failure}" : (AreaSpellHolds.HeroStepsHeld(session) ? AreaItemAimHost.HeldLine : "out of reach") + ", the hero's turn ended");
        _live.Log($"refused-order end-turn disposition={result.Disposition} failure={result.Failure}");
        _live.Refresh();
    }

    /// <summary>Per frame, before the hero moves: the sector entries, then, while a round runs, the host's frame of the round. ARC-DEV-136 (MIG13 S5b, goal-table.md §3.7, TL39): the turn-based
    /// event (kind 12, 2 ms ahead) is asked for by the animation system's callback, not by the frame: the session's goal table calls the callback
    /// (<see cref="GameSessionOwner.AnimationsDone"/>, 0x4B7080) when a slot is freed with no significant goal left, and the hero, whose actions are no runs yet (S10-S13), calls it through
    /// <see cref="AreaTurnBased.Frame"/> once it is idle with nothing significant playing. The completion itself (the forced spend and the pass of the turn) runs when that
    /// event falls due, in the frame step (MIG12 S8, ARC-DEV-127), so it fires behind the Esc menu as the original's does. The frame here only follows the round and plays the NPCs' hooks (the
    /// goal stepper's end of a done run is the round host's next frame, as before). A scene without a frame step (no session on the shown map; an unlit map has the frame driver of ARC-DEV-124)
    /// has no real list to fire the event, so the event a callback asked for counts as due in the same frame.</summary>
    public void Frame()
    {
        ObserveSectorEntries();
        if (!InRound || !_live.HasCombat || _live.Grid is null) return;
        Step(false);
        if (_live.Session is not { } session) return;
        // Without a frame step there is no real list to fire the event: the one a callback asked for counts as due now.
        var due = !_live.HasFrameSource && session.CancelRealStep(SessionRealStep.TurnBasedStep);
        // A request for the event that the session refused (a full queue) must not stall the round: the handler's pass runs here, as the frame ran the step when the request was refused before.
        // The count belongs to the session (a new session starts at 0), so it is compared with the one it was last read from.
        if (_seenRefusalsOf is null || !_seenRefusalsOf.TryGetTarget(out var seenOf) || !ReferenceEquals(seenOf, session)) { _seenRefusalsOf = new(session); _seenTurnBasedRefusals = 0; }
        var refused = session.TurnBasedEventRefusals != _seenTurnBasedRefusals;
        if (refused)
        {
            _seenTurnBasedRefusals = session.TurnBasedEventRefusals;
            _live.Log("ARC-COMBAT-020 turn-based event refused by the session; stepping in the frame");
        }
        if (due || refused) Step(true);
    }

    /// <summary>The turn-based event's handler (<see cref="AreaRealStepHost"/>): one pass of the round, without a repeat (the callback asks for the next event).</summary>
    public long? StepEvent()
    {
        Step(true);
        return null;
    }

    /// <summary>ARC-COMBAT-5524 (0x4B7690 → 0x4B7010): the round's next participant takes its subturn hook now, inside the hero's failed payment, not at the next frame's step: it decides with the hero where it stands. Nothing while
    /// the turn is the hero's.</summary>
    public void StepNextTurn()
    {
        if (_live.Session?.QueryCombatRound() is { Actor.IsHero: false }) Step(false, heroIdle: true);
    }

    private void Step(bool eventFired, bool? heroIdle = null)
    {
        if (!InRound || !_live.HasCombat || _live.Grid is null) return;
        // The step runs at the head of the frame (the frame step), before the world's own pass: a frame in which a transfer, reset or reload is
        // pending was skipped whole by the world, and so is the round's step; a loaded round takes its load rule first (GR19).
        if (_live.FramePending)
        {
            // The event's pass the frame skipped is not lost: it is asked for again (the next frame step fires it).
            if (eventFired) _live.Session?.RequestTurnBasedEvent();
            return;
        }
        ResumeLoadedRound();
        if (!InRound) return;
        var session = _live.Session!;
        var step = AreaTurnBased.Step(session, _live.World(), heroIdle ?? HeroIdle, _live.Ai(), AreaTurnBased.MaxSubturnsPerFrame, eventFired);
        _live.LogRound(step.Events);
        if (step.Failure != GameSessionFailure.None) { _live.TurnBasedNotice("round step refused: " + step.Failure); _live.Log($"ARC-COMBAT-020 round-step failure={step.Failure}"); }
        if (step.WriteFailure != GameSessionFailure.None) _live.Log($"ARC-WORLD-095 subturn-hook write-failure={step.WriteFailure}");
        if (step.Events.Count > 0) _live.Refresh();
    }

    // ---- the action points ----

    /// <summary>
    /// The PC's step charge (<see cref="AreaGridSession.StepCharge"/>): free outside a round; in one, the step's action points (walk 2,
    /// run 1) through the session; a refused charge, another participant's subturn or an inactive hero refuses the step.
    /// </summary>
    public string? StepCharge(AdmissionKey key, MovementGait gait) =>
        FreeJump(key) && CanPayStep(gait) ? null : StepChargeAt(key.From, key.To, gait);

    // Ledger R6352-1: a window jump is not paid in Original; the points of a step are asked for before it.
    private bool FreeJump(AdmissionKey key) => _live.Session?.Rules.Combat.WindowJumpIsFree == true && _live.Grid?.JumpsWindow(key.From, key.To, key.Direction) == true;

    private bool CanPayStep(MovementGait gait)
    {
        if (!InRound) return true;
        if (_live.Session?.QueryCombatRound() is not { Actor.IsHero: true } round) return false;
        var fatigue = _live.Session.QueryHeroLife()?.Status.Fatigue ?? 0;
        var cost = AreaTurnBased.StepCost(gait, fatigue);
        StorePendingCost(round, cost);
        return TurnBasedRules.CanAfford(round.ActionPoints, cost, true, fatigue);
    }

    /// <summary>
    /// ARC-WORLD-4965 (goal 5 node 5, ledger RW1): a retargeted walk's replan charge, the cost of one step at the cell the hero stands on, paid the way a step's own charge is
    /// (<see cref="StepChargeAt"/>); false when a round refuses it (the run is over, the unpaid flag is set).
    /// </summary>
    /// <remarks>ARC-COMBAT-5395 (0x430FC0): the same call counts one more run step of a runner with fatigue left, before the action points.</remarks>
    public bool ChargeReplanStep(CellCoord at, bool running)
    {
        if (running && _live.Session?.QueryHeroLife()?.Status.Fatigue is >= 1) CountRunStep();
        return StepChargeAt(at, at, running ? MovementGait.Run : MovementGait.Walk) is null;
    }

    private string? StepChargeAt(CellCoord from, CellCoord to, MovementGait gait)
    {
        if (!InRound || !_live.HasCombat || _live.Grid is null) return null;
        var session = _live.Session!;
        // The charge asks inside an advance, before the advance's end writes the location; a step that follows another in one advance starts from the cell
        // the first one entered, so the location is written for the step's own start cell (the original charges when the step starts, 0x430FC0).
        _live.WriteHeroLocation(from);
        var cost = AreaTurnBased.StepCost(gait, session.QueryHeroLife()?.Status.Fatigue ?? 0);
        var charge = Charge(session, "step", cost);
        _live.Log($"ARC-COMBAT-020 step-charge cost={cost} charge={charge} ap={session.QueryCombatRound()?.ActionPoints} {from.X},{from.Y}->{to.X},{to.Y}");
        if (AreaTurnBased.Proceeds(charge)) { _live.Refresh(); return null; }
        _live.TurnBasedNotice("step refused: " + AreaTurnBased.Refusal(charge));
        StepUnpaid = true; // ARC-WORLD-3899: an unpaid step ends the hero's run; its approach does not plan again
        // The walk ends (the original fails the move goal); a route must not plan around the cell and walk on in a later turn.
        _live.StopRoute("ROUTE_STOPPED_BY_TURN_BASED");
        _live.Refresh();
        return "TURN_BASED_" + charge.ToString().ToUpperInvariant();
    }

    /// <summary>ARC-WORLD-3899: the last step the hero's walk gave was refused by the round's action points (the host clears it when the next step is given).</summary>
    public bool StepUnpaid { get; set; }

    /// <summary>A hero's action other than a step (attack, pickup, loot, use): true when it goes ahead; a refusal is shown.</summary>
    public bool ChargeAction(int cost, string what)
    {
        if (!InRound || !_live.HasCombat || _live.Grid is null) return true;
        var session = _live.Session!;
        var charge = Charge(session, what, cost);
        _live.Log($"ARC-COMBAT-020 action-charge what={what} cost={cost} charge={charge} ap={session.QueryCombatRound()?.ActionPoints}");
        if (AreaTurnBased.Proceeds(charge)) { _live.Refresh(); return true; }
        _live.TurnBasedNotice($"{what} refused: {AreaTurnBased.Refusal(charge)}");
        _live.Refresh();
        return false;
    }

    /// <summary>The attack's start charges its action points (ledger CT2); ARC-UI-063: a "default throws" weapon costs the throw's points (TT4).</summary>
    public bool ChargeAttack(SessionHeroAttack hero, bool throws) =>
        ChargeAction(throws ? _live.Session!.QueryHeroThrowCost() : TurnBasedRules.AttackCost(hero.WeaponSpeed), throws ? "throw" : "attack");

    private AreaHeroCharge Charge(GameSessionOwner session, string what, int cost)
    {
        StorePendingCost(session.QueryCombatRound(), cost); // CH4: the check stores its cost as the pending one
        var charge = AreaTurnBased.ChargeHero(session, cost, _live.World(), out var events);
        _live.Charged(what, cost, charge);
        _live.LogRound(events);
        return charge;
    }

    /// <summary>Where the shown map's critters stand, for the scan's in-sector order; cleared with a map change.</summary>
    private void ObserveSectorEntries()
    {
        if (!_live.Active || _live.Grid is not { } grid || _live.Session is not { } session) return;
        var hero = grid.Chart.ToWorld(grid.State.CommittedCell);
        _sectorEntries.Sync(session, _live.Map, new(checked((int)hero.X), checked((int)hero.Y)), _live.Companions(), _live.BuiltAi);
    }

    /// <summary>A replaced session (a quick load) keeps the setting, and a round it brings turns the setting on (and the saved
    /// preference with it, ARC-UI-013: the original's save carries the setting and its settings file keeps it).</summary>
    public void SyncSetting(GameSessionOwner session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.QueryCombatRound() is not null) { _live.TurnBasedSetting = true; _live.SaveTurnBasedSetting(true, chosen: false); }
        _sectorEntries.Clear();
    }

    // ---- combat mode ----

    /// <summary>The original Ready/Unready key (R) and the right release's toggle. The answer is why the game's rules refused it.</summary>
    public SessionCombatModeRefusal ToggleCombatMode()
    {
        if (_live.Session is not { } session) return default;
        if (session.QueryHero() is null) { _live.CombatModeNotice("combat mode needs a hero (start with --hero)"); _live.Refresh(); return default; }
        // ARC-COMBAT-005: an attack animation playing keeps the hero in combat mode (the exit gate's attempt-attack test).
        // ARC-COMBAT-020: with the turn-based setting on, entering starts a round and leaving ends it.
        // ARC-COMBAT-1935 (ledger VC59, VC60): and the NPCs near the hero that fight it or its followers keep it in combat mode too (the gate's NPC threat scan).
        // ARC-COMBAT-3833: the AI host plays the head's truncated subturn of the round an entry begins (Original setting). Asked for before the version is read: building it can revise the session.
        var context = Context() with { Entry = _live.Ai() };
        var exit = _live.CombatExit();
        var result = session.ToggleHeroCombatMode(session.Version, context, exit);
        if (!HeroInCombatMode) _live.CancelAttack("left combat mode");
        if (result.Round is { Disposition: GameSessionDisposition.Changed } && session.QueryCombatRound() is not null) _live.InterruptForRound();
        _live.LogRound(result.Round?.Events ?? []);
        // Under attack the player is told by the game's own line, which the caller shows.
        if (result.Refusal != SessionCombatModeRefusal.UnderAttack) _live.CombatModeNotice(result switch
        {
            { Disposition: GameSessionDisposition.Changed, InCombatMode: true } => session.QueryCombatRound() is { } round
                ? $"entered combat mode: round {round.Turn} began" : _live.TurnBasedSetting ? "entered combat mode (turn-based, no round)" : "entered combat mode (real time)",
            { Disposition: GameSessionDisposition.Changed } => "left combat mode",
            { Disposition: GameSessionDisposition.NoChange } => $"combat mode unchanged: {Refusal(result.Refusal)}",
            _ => $"combat mode refused: {result.Failure}",
        });
        _live.Log($"ARC-COMBAT-004 combat-mode disposition={result.Disposition} refusal={result.Refusal} failure={result.Failure} on={result.InCombatMode}");
        _live.Refresh();
        return result.Refusal;
    }

    /// <summary>
    /// ARC-COMBAT-022: the game view's mouse right release once the host's own guards (who owns input, an armed targeting) let it through: <see cref="AreaRightRelease"/> with this hero's toggle,
    /// concealment and tail toward the <paramref name="pointer"/>. <paramref name="toggleCombatMode"/> is the toggle of the key R, so a refusal is told the same way.
    /// </summary>
    public AreaRightReleaseResult? RightRelease(CellCoord? pointer, Action toggleCombatMode)
    {
        if (_live.Session is not { } session) return null;
        var released = AreaRightRelease.Apply(session, _live.Lying, HeroIdle, _live.Fidgeting,
            action => _live.Log($"ARC-COMBAT-022 right-release action={action}"), toggleCombatMode,
            () =>
            {
                var result = session.ToggleHeroConcealment(session.Version);
                _live.ConcealmentLeft(result.Disposition == GameSessionDisposition.Rejected ? result.Failure : null);
            },
            // Over a held fidget the facing is written at once, without one goal 53 turns.
            () => _live.StopHero(pointer));
        if (released is not { Tail: var stop }) return released;
        _live.Log($"ARC-DEV-145 right-release tail outcome={stop.Outcome} verdict={stop.Verdict} rotation={stop.Rotation?.ToString() ?? "none"} written={stop.FacingWritten}");
        _live.Refresh();
        return released;
    }

    public static string Refusal(SessionCombatModeRefusal refusal) => refusal switch
    {
        SessionCombatModeRefusal.Inactive => "the hero cannot act (unconscious or stunned)",
        SessionCombatModeRefusal.Stunned => "a stunned hero cannot leave it",
        SessionCombatModeRefusal.UnderAttack => "cannot leave combat mode when under attack",
        SessionCombatModeRefusal.HeroDead => "the hero is dead",
        _ => refusal.ToString(),
    };

    /// <summary>Before a dialog starts: false when the hero must stay in combat mode (under attack); a refused deactivation
    /// of a stunned hero lets the dialog go ahead, as the source does.</summary>
    public bool LeaveForDialog()
    {
        if (!HeroInCombatMode) return true;
        var (proceeds, result) = AreaDialogCombatLeave.Apply(_live.Session!, Context(), _live.CombatExit());
        _live.Log($"ARC-COMBAT-004 dialog-leave disposition={result.Disposition} refusal={result.Refusal} on={result.InCombatMode}");
        if (!proceeds) { _live.CombatModeNotice("no dialog: " + Refusal(result.Refusal)); return false; }
        if (result.Disposition == GameSessionDisposition.Changed) _live.CombatModeNotice("left combat mode to talk");
        return true;
    }

    /// <summary>
    /// ARC-UI-1940 (WM3, ledger VC60): the hero leaves combat mode as the world map opens, after the opener has asked the exit gate (a refusal there is message 600 and no map). A stunned hero the
    /// leave refuses stays in it and the open goes on, as for a dialog start.
    /// </summary>
    public void LeaveForWorldMap()
    {
        if (!HeroInCombatMode) return;
        var session = _live.Session!;
        var result = session.LeaveHeroCombatMode(session.Version, Context(), _live.CombatExit());
        _live.Log($"ARC-UI-1940 world-map-leave disposition={result.Disposition} refusal={result.Refusal} on={result.InCombatMode}");
        if (!HeroInCombatMode) _live.CancelAttack("left combat mode");
        if (result.Disposition == GameSessionDisposition.Changed) _live.CombatModeNotice("left combat mode to open the world map");
    }

    /// <summary>The hero leaves combat mode with a map change (the source's teleport).</summary>
    public void LeaveForMapChange()
    {
        if (!HeroInCombatMode) return;
        var session = _live.Session!;
        var result = session.SetCombatMode(session.Version, SessionCombatant.Hero, false, Context());
        _live.Log($"ARC-COMBAT-004 map-change-leave disposition={result.Disposition} refusal={result.Refusal}");
        if (result.Disposition == GameSessionDisposition.Changed) _live.CombatModeNotice("left combat mode with the map change");
    }

    // ---- the run counter (0x430FC0, ARC-COMBAT-5395) ----

    /// <summary>The run steps counted toward the hero's next fatigue charge.</summary>
    public int RunSteps { get; private set; }

    /// <summary>The run charges the session took (a smoke counts them: the fatigue recovers on the session clock meanwhile).</summary>
    public int RunCharges { get; private set; }

    // The count the segment under way started from, and the tiles entered since. A far walk is handed to the route follower whole: every RunSegmentTiles tiles of it are a segment, as the original plans them.
    private int _segmentStart, _segmentTiles;

    /// <summary>A planned segment of the hero's walk starts (<see cref="Arcanum.Simulation.Ai.IAiHeroWalkWorld.StartRunSegment"/>): the counter goes on from <paramref name="count"/>, 0 for a new walk, else what the last retarget handed over.</summary>
    public void StartRunSegment(int count)
    {
        RunSteps = _segmentStart = Math.Max(count, 0);
        _segmentTiles = 0;
    }

    /// <summary>
    /// After an advance: every run step the hero started in combat mode counts (<see cref="RealTimeCombatRules.RunStep"/>), and the one that reaches the period charges one fatigue through the session. A step the hero
    /// started out of fatigue walked and counts nothing; when a charge empties the fatigue, the rest of the move walks.
    /// </summary>
    public void ObserveRunSteps(GridAdvance advance)
    {
        ArgumentNullException.ThrowIfNull(advance);
        if (!_live.Active) return;
        foreach (var evidence in advance.AreaEvidence)
        {
            if ((evidence.Live?.Disposition ?? evidence.Assessment.Disposition) != Arcanum.Data.Traversal.CardinalTraversalDisposition.Open) continue;
            if (_segmentTiles >= RealTimeCombatRules.RunSegmentTiles) StartRunSegment(_segmentStart);
            _segmentTiles++;
            if (evidence.Gait == MovementGait.Run && !(evidence.Assessment.WindowJump is not null && _live.Session?.Rules.Combat.WindowJumpIsFree == true)) CountRunStep();
        }
    }

    // The period reads the critter flags the session wrote on the hero (a script, a spell).
    private void CountRunStep()
    {
        if (!HeroInCombatMode) return;
        var session = _live.Session!;
        (RunSteps, var charge) = RealTimeCombatRules.RunStep(RunSteps, AreaAiHost.RunChargePeriod(session, AiSchedulerRules.Pc, 0, 0));
        if (!charge) return;
        var result = session.ChargeCombatRun(session.Version, SessionLifeTarget.Hero);
        if (result.Disposition == GameSessionDisposition.Changed) RunCharges++;
        var fatigue = session.QueryHeroLife()?.Status.Fatigue;
        _live.Log($"ARC-COMBAT-004 run-charge disposition={result.Disposition} failure={result.Failure} fatigue={fatigue}");
        if (fatigue is <= 0) _live.OutOfFatigue();
    }
}
