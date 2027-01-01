using Arcanum.Data.Area;
using Arcanum.Data.Characters;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Reaction;
using Arcanum.Simulation.Goals;

namespace Arcanum.World;

/// <summary>
/// ARC-WORLD-092 (NPC AI slice I10, first fight): the AREA viewer's AI host. It is the scheduler's host (<see cref="ISessionAiWorld"/>,
/// forwarding the event pass's script and party questions to the viewer's event world), the executor's world (<see cref="IAiPerformWorld"/>)
/// and the hostility and morale rules' world (<see cref="IMoraleWorld"/>) over the shown map. ARC-DEV-134 (MIG13 S4): an NPC's goal run is a run of the session's goal
/// table (<see cref="GoalRun"/>, not saved), started by the host's starts and stepped by the frame step at its deadline (<see cref="StepGoal"/>, the world runtime's
/// <see cref="GoalStepper"/>); <see cref="RunOf"/> and <see cref="AnimationRunning"/> read the table. The pass's perform stage
/// runs <see cref="AiExecutorRules.Perform"/>; the danger stage runs <see cref="HostilityRules.DangerUpdate"/> and applies its plan through
/// the session's setter; the hit step is the session's <see cref="GameSessionOwner.AttackByNpc"/>, followed by the attack event; the
/// hero's hits run the attack event here too (<see cref="HeroAttacked"/>). The walker moves NPCs tile by tile (<see cref="Movers"/>).
/// The runs go by the session's animation clock (<c>goal.step</c> events), the ticks by the session's game clock. In a turn-based round
/// (ARC-WORLD-095) the host follows the round's subturns (<see cref="ObserveRound"/>): a round's start and each new subturn interrupt
/// runs as the original's do, the pending cost reads 0 after each subturn start, and the round host
/// (<see cref="AreaTurnBased.Step(GameSessionOwner, ISessionCombatWorld, bool, AreaAiHost?, int, bool)"/>) runs the NPCs' subturn hooks.
/// ARC-WORLD-099: an NPC's subturn end asks its end-combat script (<see cref="SubturnsEnded"/>), a turn set's interrupt that frees the
/// last run runs the completion check, and a done run's end may start the NPC's fidget (<see cref="AiExecutorRules.FidgetAfterRun"/>).
/// ARC-WORLD-102: the support rules' spell half (<see cref="IAiSupportWorld"/>, the spell answers through the map's cast host) chooses
/// a spell at the danger update's target (<see cref="AiSupportRules.ChooseSpell"/>), perform casts it (<see cref="Cast"/>,
/// <see cref="SessionSpellCaster.CastByAi"/>) and the casting goals play through the cast host (start, turn, play, release, end).
/// ARC-WORLD-104: a cast while the NPC's casting goal 26 or 27 plays is queued beneath it (SU13, AC5), its goal played once the goals
/// above it are done; the AI pass itself never meets one, as the gate holds a casting NPC busy (AC6). ARC-WORLD-105: a spell with a
/// missile launches it at the play's action frame (AC8), the viewer flying it from the NPC. ARC-WORLD-113: the attack starter's throw of
/// a "default throws" weapon plays the throw goal 37 (<see cref="ThrowItem"/>, the session's <see cref="GameSessionOwner.ThrowByNpc"/>).
/// ARC-WORLD-108: the NPCs' items are listed (<see cref="Inventory"/>, <see cref="Item"/>), the pass's heal step chooses among them
/// (<see cref="Heal"/>), perform casts from an item (<see cref="Cast"/>) and goal 39 uses one through the cast host's item use.
/// ARC-WORLD-115 (I9's host part): the companions of the shown map are run too (<see cref="AreaAiSharedPorts.Followers"/>): their ticks, passes
/// and goal runs, their steps and turns through their own walk, which the host holds while they fight (<see cref="Holds"/>); every
/// attack event tells the attacker's and the victim's followers (the follower rule, <see cref="TellFollowers"/>).
/// ARC-WORLD-119: free companions are run as any leaderless NPC; a leave ends the leaver's run (<see cref="ObserveLeaves"/>), and an
/// order's attack event (the curse's) runs through <see cref="OrderAttack"/>.
/// ARC-DEV-075 (MIG2, TM3): a companion carried here from another home map is run like any other: the host asks its combat values, worn
/// and held items, AI parameter row and sheet by identity (<see cref="AreaCombatHost.Fields(string)"/> and the other identity overloads, the
/// record resolver of MIG1 reading its home map's rows), so it is told of attacks, stands in scans' and noises' squares, counts in a flee
/// test's party, attacks and is attacked (the ARC-DEV-065 skip of every visitor is gone). A follower left on
/// another map is still not here (<see cref="Followers"/>). A companion whose home map cannot be read (the main map's window is not read
/// on demand: the resolver's NOT READY, MIG9) has no record, so it is not found and stays out of the rules as before (<see cref="Unresolved"/>).
/// NOT READY (later slices): the visitor's faction change of a script (the shown map's change), the main-map window as a home;
/// the heal skill's rung and goal 40, pickups, a thrown item's flight, grenades, the back-off's away path, the attack order's target and pass, the comment lines, NPC
/// ranged attacks, scripts at the AI points, routines and waypoints, saved NPC positions.
/// </summary>
public sealed partial class AreaAiHost : ISessionAiWorld, ISessionPartyEventWorld, ISessionLootWindowWorld, ISessionBodyWorld, IAiPerformWorld, IMoraleWorld, IAiSupportWorld, IAiGrenadeWorld, IAiItemSearchWorld, IGoalStepHost, ISessionCombatEntry
{
    private const string Pc = AiSchedulerRules.Pc;
    // Object flags: destroyed, off, don't draw, invisible, invulnerable; critter flags; spell flags; NPC flags (HostilityCritter's bits).
    private const uint DontDraw = 0x100, ObjectInvisible = 0x200, Invulnerable = 0x400000, OffObject = 0x2;
    private const uint Undead = 0x4, Animal = 0x8, SleepingFlag = 0x1000, NoFleeFlag = 0x8000000, NoAttackNpc = 0x20000000, NonLethal = 0x10000000, AnimalEnshrouded = 0x40000000;
    private const uint NighInvulnerable2 = 0x200, AutoAnimates2 = 0x2, DarkSight2 = 0x800;
    private const uint InvisibleSpell = 0x1, DetectsInvisibleSpell = 0x200, StonedSpell = 0x10000, EntangledSpell = 0x1000000, MindControlledSpell = 0x8000000, EnshroudedSpell = 0x20000000, PolymorphedSpell = 0x20000;
    private const uint WaitingHereNpc = 0x8, KillOnSightNpc = 0x100, KosOverrideNpc = 0x800, GeneratorNpc = 0x80000;
    // ARC-WORLD-102: critter flag MECHANICAL and NPC flag CAST_HIGHEST (field 0x118, read in 0x4AE720).
    private const uint MechanicalFlag = 0x20000000, CastHighestNpc = 0x40000;
    // ARC-WORLD-108: item flags identified, hexed and valid AI action (field 0x57, read by 0x4CCA30, 0x4CC810, 0x4CC930).
    private const uint IdentifiedItem = 0x1, HexedItem = 0x40, ValidAiActionItem = 0x200000;
    // The lists of a host without spell records: every spell without AI values.
    private static readonly AiGlobalLists NoLists = AiGlobalLists.Build([.. Enumerable.Repeat(AiSpellValues.None, AiGlobalLists.Spells)]);
    private const int GuardClass = 5;
    // The fixed human attack ART (hmfuwxbu: 9 frames, action frame 6, 15 frames per second) stands in for an NPC's own when the viewer
    // reads none (ARC-RENDER-038: <see cref="AreaAiScene.AttackArt"/>).
    private static readonly (int Frames, int ActionFrame, int RawFramesPerSecond) FixedAttackArt = (9, 6, 15);
    private const uint StunnedCritter = 0x20, ParalysedCritter = 0x40, BlindedCritter = 0x80, ProwlingCritter = 0x1;
    // ARC-DEV-135 (MIG13 S5): the levels of the host's own interrupts (GS20): the AI tick's far path, the follower catch-up and the waypoint and standpoint moves interrupt at 4
    // (TL42), a follower's removal from the party at 5 (0x45E040).
    private const int FarPathLevel = 4, LeaveLevel = 5;

    private readonly GameSessionOwner _session;
    // ARC-DEV-119 (MIG9 S5c): replaced by Rebind when the map's window moves; the host itself is built once per map.
    private AreaAiScene _scene;
    private readonly ISessionScriptWorld _events;
    private readonly ISessionCombatWorld _round;
    private readonly Dictionary<string, AreaAiNpc> _npcs;
    // ARC-DEV-359 (E1-c): the critters the session created that this host runs (a created critter has no window to give its row back, so a window move never forgets it).
    private readonly HashSet<string> _created = new(StringComparer.Ordinal);
    // A created critter whose first tick the session refused (the event budget): asked again at the next sync, since nothing else starts a chain for it.
    private readonly HashSet<string> _createdUnticked = new(StringComparer.Ordinal);
    // ARC-WORLD-115: the companions the host runs (their cells are their walk's, never the movers'); ARC-WORLD-119: free ones too.
    private readonly Dictionary<string, AreaAiNpc> _followers;
    // ARC-WORLD-119: the companions the hero led at the host's last look (ObserveLeaves).
    private readonly HashSet<string> _led;
    // ARC-COMBAT-4112: the NPCs whose run a leave dropped since ObserveLeaves last answered.
    private readonly List<string> _droppedByLeave = [];
    // ARC-WORLD-1840: the leader each NPC of the map had at the host's last look (ObserveLeaves).
    private readonly Dictionary<string, string> _npcLeaders = new(StringComparer.Ordinal);
    // ARC-DEV-134 (MIG13 S4): the runs are the session's goal table (GameSessionOwner.QueryGoals); the host keeps none. The steps taken since TakeSteps.
    private int _steps;
    private readonly Dictionary<string, AreaAiTrace> _traces = new(StringComparer.Ordinal);
    private readonly List<AreaAiNotice> _notices = [];
    // The round's events of the host's own session calls (the executor's consumes and subturn ends), for the viewer's round log.
    private readonly List<SessionCombatEvent> _roundEvents = [];
    // The world milliseconds of the last frame or step (the frame step's clock, ARC-DEV-124).
    private long _nowMs;
    // ARC-DEV-134: the run the stepper is ending (its end hooks run before the session frees it, so the fidget's "no run" test leaves it out).
    private GoalHandle? _ending;
    // ARC-DEV-134: the runs stepped since the last frame (a run steps at most once a frame, as the former pump stepped it: a delay shorter than the frame, 0 among
    // them, is the next frame), the world milliseconds of the last frame and its length (the wait of a run that came due again within its frame).
    private readonly HashSet<GoalHandle> _steppedThisFrame = [];
    private long _lastFrameMs = -1;
    private long _frameLengthMs = 16;
    // ARC-WORLD-095: the round as last observed (whether one ran, the session's subturn starts then, the critter of the last turn set:
    // 0x5FC248), the pending cost (0x5FC244) and the subturn start it was written in.
    private bool _roundSeen;
    private long _subturnsSeen = -1;
    private string? _turnSetActor;
    private int _pendingCost;
    private long _pendingAt = -1;
    // ARC-WORLD-099: the round actor whose done run's fidget call waits for its subturn hook.
    private string? _fidgetAfterHook;
    // ARC-WORLD-102: the pass record's choice the danger update wrote for perform (0x4ABC20 → 0x4AC180), the list cache (SP11, not
    // saved), the facing a casting goal's start computed for its turn, and the magic runs whose play reaches no action frame.
    private readonly Dictionary<string, AiPassChoice> _passChoices = new(StringComparer.Ordinal);
    // ARC-RENDER-1126: the alerted sound the pass's setter call stored in its pass record (0x4A92D0), for this pass's perform.
    private readonly Dictionary<string, int> _passSounds = new(StringComparer.Ordinal);
    // ARC-DEV-292: the NPCs whose immediate pass after a hit is running (Struck): a hit inside it does not start another.
    private readonly HashSet<string> _striking = new(StringComparer.Ordinal);
    // ARC-DEV-292: the NPCs whose own goal step is running (StepGoal): a hit on one of them inside its step (a critical miss that turned on it, a spell its step cast) does not start a pass in the middle of that step (a project choice: the original's call stack has no such guard).
    private readonly HashSet<string> _stepping = new(StringComparer.Ordinal);
    // ARC-COMBAT-4970: the NPC whose own immediate pass (after its critical miss) waits for the end of its goal step; one slot, no allocation.
    // One slot: when the slot is held by an outer NPC's step, a nested step of another NPC that critically misses has its pass swallowed by the recursion guard (rare, accepted).
    private string? _pendingSelfPass;
    internal string? PendingSelfPass => _pendingSelfPass;
    /// <summary>The immediate passes started here (<see cref="Struck"/> past its guards); the tests count them.</summary>
    internal int PassesRun { get; private set; }
    private AiListCache _listCache = AiListCache.Empty;
    // ARC-WORLD-108: the items each NPC used or cast from, until they are gone (the list cache's drops, List).
    private readonly Dictionary<string, HashSet<string>> _usedItems = new(StringComparer.Ordinal);
    private readonly Dictionary<int, SpellFacing?> _castFacing = [];
    private readonly HashSet<int> _noRelease = [];
    // ARC-DEV-289 (MIG14 S8): the magic runs whose play this host started (BeginCast): a casting goal a load restored reaches its action frame without one, and the host then asks
    // the play again whether it reaches its release (the play is the same eye candy for the same spell; its slots are the caster's).
    private readonly HashSet<int> _playedCasts = [];
    // ARC-WORLD-104: the magic runs of queued casting goals that have not started yet (SU13); an end step leaves them unplayed.
    private readonly HashSet<int> _queuedCasts = [];
    // ARC-WORLD-105: the runs launched by a casting goal still playing, with the cast host that launched them (its handled frame and
    // missile live there): a host rebuilt before the goal's end would see neither and free the run charged.
    private readonly Dictionary<int, SessionSpellCaster> _launched = [];
    // ARC-RENDER-038: each NPC's last attack animation (the viewer draws it while it plays).
    private readonly Dictionary<string, AreaAiAttackPlay> _attackPlays = new(StringComparer.Ordinal);
    // ARC-RENDER-038: the weapon part and shield each NPC shows, for one session revision.
    private readonly Dictionary<string, (int Weapon, int Shield)> _shown = new(StringComparer.Ordinal);
    private long _shownRevision = -1;

    /// <param name="events">The viewer's event world: the pass's script calls, life facts, party and loot questions.</param>
    /// <param name="round">The turn-based round's world (the scan of the map's critters).</param>
    public AreaAiHost(GameSessionOwner session, AreaAiScene scene, ISessionScriptWorld events, ISessionCombatWorld round)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _scene = scene ?? throw new ArgumentNullException(nameof(scene));
        _events = events ?? throw new ArgumentNullException(nameof(events));
        _round = round ?? throw new ArgumentNullException(nameof(round));
        _npcs = scene.Npcs.ToDictionary(n => n.Entity, StringComparer.Ordinal);
        _followers = (scene.Shared.Followers?.Npcs ?? []).Where(n => !_npcs.ContainsKey(n.Entity)).ToDictionary(n => n.Entity, StringComparer.Ordinal);
        _led = _followers.Keys.Where(f => _session.QueryCompanion(f).LedByPc).ToHashSet(StringComparer.Ordinal);
        _ledOut.UnionWith(scene.LedOut);
        // ARC-WORLD-1840: the NPCs of the map with a leader (an NPC summoner's summon, a script's group) at the first look.
        foreach (var npc in _npcs.Keys) if (_session.QueryLeader(npc) is { } leader) _npcLeaders[npc] = leader;
        RestoreMovers();
        RestoreQueuedCasts();
        RestoreFidgetArts();
        // ARC-COMBAT-4112: the newest host of a session answers its concealment changes at the write.
        _session.ConcealmentNotice = TakeConcealment;
        _session.AskCrouchArt(HasCrouchArt);
    }

    // ARC-DEV-289 (MIG14 S8): a load restores the NPCs' casting goals (the goals section, saved with the spell runs they name). The queued ones are the casting goals 26 and 82 a
    // cast put beneath a playing goal (Perform's queue, SU13): below the run's top and never started (node 1), so a host built for the restored runs knows them as the one that
    // queued them did. The facing a start computed is applied in the same step, and a launched run's release lives in the cast host (rebuilt from the session's missiles).
    private void RestoreQueuedCasts()
    {
        _castClipsDue = true;
        foreach (var run in LiveRuns())
            for (var i = 0; i < run.Frames.Length - 1; i++)
                if (run.Frames[i] is { Goal: GoalType.CastSpell or GoalType.CastSpellWithAnimation, Node: 1, SpellRun: { } id }) _queuedCasts.Add(id);
    }

    // ARC-DEV-094 (MIG7c, GR10): where an NPC stands is session state, the place the host last walked or turned it to. A host built for the map
    // (after a load, a map change or a window move) stands each of its NPCs there again; an NPC with no record is on its map data's cell.
    private void RestoreMovers() => RestorePlaces(null);

    // ARC-DEV-119: only = the NPCs a window move added to a standing host (their places are restored as a built host would); null: every NPC.
    private void RestorePlaces(ISet<string>? only)
    {
        foreach (var place in AreaCompanionPlacement.StandingPlaces(_session, new SessionMapId(_scene.RuntimeMap)))
        {
            // ARC-WORLD-1474: a switched-off NPC keeps its place too (the object keeps its location), so switched on again it stands there; while it is off
            // the overlays hold no cell for its mover.
            if ((only is not null && !only.Contains(place.Entity)) || !_npcs.TryGetValue(place.Entity, out var npc)) continue;
            // A place a whole map does not hold (a damaged value) or the hero's own cell is not restored: the NPC stands on its map data's cell, as before the place was state.
            // ARC-INPUT-1946: a body the hero pulled onto its own cell is restored there (only a dead NPC may lie on the hero's cell).
            if (!RecordedPlaceHeld(place.World, Status(place.Entity) is { IsDead: true }))
            {
                Trace(npc.Entity).Step = $"place {place.World.X},{place.World.Y} not restored";
                continue;
            }
            // ARC-RENDER-5384: the pixel offset recorded with the place. A place without one (a save from before schema 113) off the map data's cell is taken as walked or placed there (0, 0), on that cell as only turned.
            Movers.Restore(npc.Entity, npc.Row.Key, npc.Origin, place.World, place.Facing, npc.MapOffset, keepOffset: place.World == npc.Origin, rest: place.Offset);
            // A walk saved under way goes on from here: its next turn or its end drops the offset.
            if (RunsOf(npc.Entity).Any(run => !run.Done && run.Frames.Any(f => !f.Path.IsDefaultOrEmpty && f.Path.Contains(place.World)))) Movers.CarryOn(npc.Entity);
        }
    }

    /// <summary>
    /// ARC-DEV-206 (B25, GR12, RL6): the location notification of a relocation the host made for an NPC (a step into a cell, a knockback's slide, a route's relocation): the original runs the tile's
    /// scripts for a PC or an NPC after every move, so the viewer is told the cell to run the shown map's tile script for the NPC (<see cref="AreaAiNoticeKind.Entered"/>). A follower is not told:
    /// the companion drive runs its tile scripts (ARC-SCRIPT-046). The wading is <see cref="AreaWading"/>'s; a new sector's script and point 27 are not part of this slice.
    /// </summary>
    private void NoteEntered(string id, CellCoord cell, bool body = false)
    {
        if (!_followers.ContainsKey(id)) _notices.Add(new(AreaAiNoticeKind.Entered, id, null) { Cell = cell, Body = body });
    }

    // The mover's cell and facing into the session (one revision, none when it is already recorded). A refusal only leaves the NPC's place unsaved.
    private void RecordPlace(string id)
    {
        if (Movers.Of(id) is not { } mover) return;
        // A dead companion that died exactly on its stored cell and facing has no companion cell yet: its first move writes the group's own record with the stored cell, by which a window without its row
        // finds, draws and lists the body and its decay takes it away (ARC-COMBAT-6696). Refused, the place below is recorded alone.
        if (DeadCompanionWithoutCell(id) is { } stored)
            _session.ApplyChanges(_session.Version, null, AreaCompanionPlacement.Edits(id, new(_scene.RuntimeMap), stored, new(_scene.RuntimeMap), mover.Cell, mover.Facing));
        var result = _session.RecordNpcPlace(_session.Version, new SessionMapId(_scene.RuntimeMap), id, mover.Cell, mover.Facing,
            // ARC-RENDER-5551: an offset an interrupted push left is written over once it is gone (the session keeps a field no value is named for).
            mover.MapOffset != (0, 0) || mover.Rest != (0, 0) || _session.QueryNpcOffset(id) is { } kept && kept != (0, 0) ? mover.Rest : null);
        if (result.Failure != GameSessionFailure.None) Trace(id).Step = $"place not recorded: {result.Failure}";
    }

    // The stored cell of a map-data NPC of the party order that is dead and has no companion cell on the shown map; null for every other.
    private CellCoord? DeadCompanionWithoutCell(string id) =>
        _npcs.TryGetValue(id, out var npc) && SessionCreatedObject.KindOf(id) is null && _session.QueryCompanion(id).LedByPc && _session.QueryNpcDeadByLife(id)
            && _session.QueryMapChange(new(_scene.RuntimeMap), AreaCompanionPlacement.Key(id)) is null ? npc.Origin : null;

    // ARC-RENDER-5144, ARC-RENDER-5384: the slides done; a walk's end that dropped a pixel offset is recorded.
    private void SettleMovers()
    {
        foreach (var id in Movers.Settle(_nowMs, WalksOn)) RecordPlace(id);
    }

    /// <summary>ARC-RENDER-5384: whether the critter's walk has steps left to give (a live run with an unfinished path), so a companion that came to rest between two of them is still walking.</summary>
    public bool WalkGoesOn(string id) => RunsOf(id).Any(run => !run.Done && run.Frames.Any(f => !f.Path.IsDefaultOrEmpty && f.PathIndex < f.Path.Length));

    /// <inheritdoc />
    public void CentreOnTile(string id)
    {
        if (id == Pc) _scene.HeroPush?.Centre();
        else if (_followers.ContainsKey(id)) _scene.Shared.Followers?.Centre(id);
        else if (_npcs.TryGetValue(id, out var npc) && Movers.Centre(id, npc.Row.Key, npc.Origin, npc.MapFacing, npc.MapOffset)) RecordPlace(id);
    }

    // The pixel offset and the facing the planners of goals 3, 4 and 68 (0x426560) and of the move away (0x426A80) read; null for a critter on its tile's centre and for the hero.
    private NeighborDirection? OffCentreFacing(string id)
    {
        if (_followers.ContainsKey(id)) return _scene.Shared.Followers?.Stance(id) is { } stance && stance.Offset != (0, 0)
            // Its body may still be on its way to the end of a walk whose steps are all given: that end zeroes the offset.
            && !RunsOf(id).Any(run => run.Frames.Any(f => !f.Path.IsDefaultOrEmpty && f.PathIndex >= f.Path.Length)) ? stance.Facing : null;
        if (!_npcs.TryGetValue(id, out var npc)) return null;
        return Movers.Of(id) is { } mover ? mover.Rest != (0, 0) ? mover.Facing : null : npc.MapOffset != (0, 0) ? npc.MapFacing : null;
    }

    public AreaAiScene Scene => _scene;
    public AreaAiMovers Movers { get; } = new();
    public GameSessionOwner Session => _session;

    /// <summary>
    /// ARC-WORLD-102: ends every NPC's own run as a dropped one (its end nodes, <see cref="EndDroppedRun"/>: a casting goal's magic run is freed,
    /// so no NPC's spell run outlives its goal), then <see cref="Reset"/>. The viewer calls it before it drops or replaces the host of
    /// the same session (a follower joining or leaving, a map change, the AI turned off).
    /// An overlay run beside them (an eye candy, the hover) goes on (ledger ES11).
    /// </summary>
    public void Retire()
    {
        ClaimSessionEnds();
        foreach (var npc in RunOwners()) DropRun(npc);
        Reset();
        if (ReferenceEquals(_session.ConcealmentNotice?.Target, this)) { _session.ConcealmentNotice = null; _session.AskCrouchArt(null); }
    }

    /// <summary>Forgets the host's own state and movers (a load: the session's goal table belongs to the restored session, which starts with no run; ARC-DEV-134:
    /// the runs are the session's, so the host holds none to clear).</summary>
    public void Reset()
    {
        _steps = 0; _ending = null; _steppedThisFrame.Clear(); _lastFrameMs = -1; _frameLengthMs = 16;
        ForgetHeldFidgets();
        ForgetFoes();
        _droppedByLeave.Clear();
        _traces.Clear();
        _pickupItems.Clear(); _objectOrders.Clear();
        _notices.Clear();
        _roundEvents.Clear();
        _roundSeen = false; _subturnsSeen = -1; _turnSetActor = null; _pendingCost = 0; _pendingAt = -1; HookedSubturn = -1; _fidgetAfterHook = null;
        _passChoices.Clear(); _passSounds.Clear(); _listCache = AiListCache.Empty; _castFacing.Clear(); _noRelease.Clear(); _queuedCasts.Clear(); _launched.Clear(); _playedCasts.Clear();
        _attackPlays.Clear(); _actionPlays.Clear(); _shown.Clear(); _shownRevision = -1;
        Movers.Clear();
        RestoreMovers();
        RestoreQueuedCasts();
        RestoreFidgetArts();
    }

    /// <summary>
    /// ARC-DEV-119 (MIG9 S5c, K1 §3.5): the map's window moved, so the viewer built the scene again (the chart, the evidence, the rows the new window holds, the
    /// companion group and every provider) while the host goes on: its goal runs, traces, movers, round state and pending ticks are the map's, not the
    /// window's. The NPCs the host runs become those of every window it has seen: a row the new window holds replaces the earlier one (its record key is the new
    /// window's, and so is its mover's), an NPC the new window no longer holds keeps its row (it still walks, fights and ticks while its sector is loaded). The companions
    /// are the new group's. Casting runs end first (<see cref="ReleaseCasts"/>), since the window's cast host and eye candy are gone. Another map is a new host.
    /// </summary>
    public void Rebind(AreaAiScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (scene.RuntimeMap != _scene.RuntimeMap) throw new ArgumentException("A host serves one map; another map is a new host.", nameof(scene));
        ReleaseCasts();
        _autoAnimateData.Clear();
        var followers = (scene.Shared.Followers?.Npcs ?? []).ToDictionary(n => n.Entity, StringComparer.Ordinal);
        // The NPCs the earlier windows gave that stand on their map data's cell and run nothing are forgotten (a window that holds them again gives their rows back): the
        // host keeps the NPCs that act, so the set stays that of the windows near the hero and the ones walking.
        foreach (var entity in _npcs.Keys.ToArray())
        {
            if (_created.Contains(entity) || scene.Npcs.Any(n => n.Entity == entity)) continue;
            if (CompanionBody(entity)) { DropRun(entity); Movers.Remove(entity); }
            else if (RunsBeyondFidget(entity) || Movers.Of(entity) is not null) continue;
            // A held fidget keeps no NPC: it goes with the NPC (its overlay runs stay), and a window that holds it again inserts it anew.
            EndHeldFidget(entity, GoalInterruptRules.MaxLevel); _inserted.Remove(entity); _npcs.Remove(entity);
        }
        var added = new HashSet<string>(StringComparer.Ordinal);
        foreach (var npc in scene.Npcs) { if (!_npcs.ContainsKey(npc.Entity)) added.Add(npc.Entity); _npcs[npc.Entity] = npc; }
        foreach (var companion in followers.Keys) _npcs.Remove(companion);
        _followers.Clear();
        _noFarWalk.Clear();
        foreach (var (entity, npc) in followers) _followers[entity] = npc;
        foreach (var npc in scene.Npcs) if (_npcs.ContainsKey(npc.Entity)) Movers.Rekey(npc.Entity, npc.Row.Key, npc.Origin);
        _led.RemoveWhere(entity => !_followers.ContainsKey(entity));
        foreach (var gone in _npcLeaders.Keys.Where(entity => !_npcs.ContainsKey(entity)).ToArray()) _npcLeaders.Remove(gone);
        _scene = scene with { Npcs = [.. _npcs.Values] };
        _deadByLife.Clear();
        // ARC-COMBAT-4127: the followers outside the group are the new scene's too.
        added.UnionWith(TakeLedOut(scene.Npcs, scene.LedOut));
        // A row the host did not hold stands where the session recorded the NPC, as in a host built for it (the first step would overwrite the place).
        if (added.Count > 0) RestorePlaces(added);
        _listCache = AiListCache.Empty; _shown.Clear(); _shownRevision = -1;
    }

    /// <summary>
    /// ARC-DEV-359 (E1-c, TM4): the critters the session created on this host's map, as the host runs them: a critter new to the host joins its NPCs (stands where the session recorded it, else on its
    /// creation cell, as a host built for it would put it) and gets its heartbeat chain, the delayed first tick a created NPC gets (<see cref="SessionAiTickStart.Delayed"/>, a chain starts at creation, which loads the sector it stands in; one found at the first sync in a sector that is not loaded waits for its fold);
    /// a critter this host ran that the list no longer holds (the session destroyed it) is dropped: its goal runs end at the highest level, its mover goes and it is no NPC of the host; one that joined the party leaves the NPCs the same way with its runs going on. A row of another
    /// map is skipped. Called whenever the session's created critters change (the viewer's frame, a load); a list with nothing new and nothing gone changes nothing. Answers the critters added.
    /// </summary>
    public int SyncCreated(IReadOnlyList<AreaAiNpc> created)
    {
        ArgumentNullException.ThrowIfNull(created);
        var met = !_createdSynced;
        _createdSynced = true;
        // A created critter that joined the party is run as a follower (Rebind takes followers out of the NPCs): it is no NPC of this list.
        var wanted = created.Where(npc => npc.Row.Key.RuntimeMap == _scene.RuntimeMap && !_followers.ContainsKey(npc.Entity)).GroupBy(npc => npc.Entity, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var changed = false;
        foreach (var entity in _created.ToArray())
        {
            if (wanted.ContainsKey(entity)) continue;
            // A joiner lives on: no run of it ends here (its join's concealment call has ended the ordinary ones; ledger ATB37, ES11). One that is gone keeps none, its overlay runs included.
            if (!_followers.ContainsKey(entity) || CreatedGone(entity)) InterruptRuns(entity, GoalInterruptRules.MaxLevel);
            _npcs.Remove(entity); _created.Remove(entity); _createdUnticked.Remove(entity); Movers.Remove(entity); _traces.Remove(entity);
            changed = true;
        }
        var added = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (entity, npc) in wanted)
        {
            if (!_npcs.ContainsKey(entity)) added.Add(entity);
            _npcs[entity] = npc;
            // One that left the party is among the NPCs already (Regroup), so nothing else would tell StandingWithoutBlocker of it.
            if (_created.Add(entity)) _standing = null;
        }
        _createdUnticked.UnionWith(added);
        if (added.Count == 0 && !changed && _createdUnticked.Count == 0) return 0;
        if (added.Count > 0 || changed)
        {
            _scene = _scene with { Npcs = [.. _npcs.Values] };
            RestorePlaces(added);
            _listCache = AiListCache.Empty; _shown.Clear(); _shownRevision = -1;
        }
        foreach (var entity in _createdUnticked.ToArray())
        {
            // One this host finds at its start (a load, a return) in a sector that is not loaded waits for the fold as a map NPC does (ScheduleTicks): its tick would find no sector and destroy an encounter creature (ledger R6846-5).
            if (!_created.Contains(entity) || _session.QueryAiTick(entity) is not null || Life(entity) is null || met && !SectorLoaded(entity)) { _createdUnticked.Remove(entity); continue; }
            var result = _session.ScheduleAiTick(_session.Version, new SessionAiTickRequest { Entity = entity, Start = SessionAiTickStart.Delayed, DistanceToPc = DistanceToPc(entity) });
            // Refused inside an event pass: the next sync asks again.
            if (result.Disposition == GameSessionDisposition.Rejected) continue;
            // One made in play loads its sector by being put there, and the fold's immediate tick takes the place of this one (0x442260, ledger R6846-5).
            if (!SectorLoaded(entity) && Tile(entity) is { } at) TouchArrival(at);
            _createdUnticked.Remove(entity);
        }
        return added.Count;
    }

    private (CellCoord? At, bool Away) Location(string npc)
    {
        if (Tile(npc) is { } tile) return (tile, false);
        var cell = _session.QueryResidentNpcCell(new(_scene.RuntimeMap), npc, out var away);
        return (cell, away);
    }

    /// <summary>ARC-AI-2793: whether the host holds the NPC's row (<see cref="Find"/>); <see cref="Rebind"/> forgets a standing NPC the new window does not hold, while its tick chain goes on.</summary>
    // ARC-RENDER-3126: true exactly when Find answers (its guards), without reading the critter's whole record: every AI tick asks. ARC-SCRIPT-3941: but false for a removed created critter, whose cached row Find answers until the next sync.
    public bool Knows(string npc) => npc == Pc ? _session.QueryHeroLife() is not null
        : CreatedGone(npc) ? false
        // ARC-COMBAT-4136: a hero follower outside the group is a live critter to the others, but its own pass is none of this host's (it still stops at the pass's first test, as it did when it counted as gone).
        : _ledOut.Contains(npc) && !_npcs.ContainsKey(npc) && !_followers.ContainsKey(npc) ? false
        : !_npcs.ContainsKey(npc) && CompanionCell(npc) is null ? ObjectFound(npc) is not null
        : Fields(npc) is { Critter: not null, Npc: not null } && Build(npc) is not null;

    // ARC-SCRIPT-3941: a created critter the session removed (a script's destroy or transform), which this host may hold until its next sync.
    private bool CreatedGone(string npc) => npc.StartsWith(SessionCreatedObject.CritterPrefix, StringComparison.Ordinal) && _session.QueryCreatedObject(npc) is null;

    /// <summary>ARC-WORLD-114: the first-heartbeat and heartbeat points run the NPC's script through the scene's
    /// <see cref="AreaAiSharedPorts.Heartbeat"/> (true: continue). ARC-SCRIPT-2820: the start-combat and end-combat points run through <see cref="AreaAiSharedPorts.CombatScript"/> and always continue (the original ignores their answer);
    /// the other points run no script yet and continue.</summary>
    public bool RunScript(AiScriptPoint point, string npc, string? triggerer)
    {
        if (point is AiScriptPoint.StartCombat or AiScriptPoint.EndCombat) { _scene.Shared.CombatScript(point, npc, triggerer); return true; }
        return point is not (AiScriptPoint.FirstHeartbeat or AiScriptPoint.Heartbeat) || _scene.Shared.Heartbeat(point, npc);
    }
    // ARC-DEV-117 (MIG9 S4b): the fold's waypoint and standpoint steps (0x4ACBB0, 0x4ACDB0), in AreaAiHostRoutes.cs.
    public bool RunWaypoints(string npc) => RunRouteStep(npc, NpcRouteRules.ForcedWaypoints, waypoints: true);
    public void RunStandpoints(string npc) => RunRouteStep(npc, NpcRouteRules.ForcedStandpoint, waypoints: false);
    // ARC-WORLD-1157 (0x4BA720): a critter a generator made is no generator, whatever its prototype's flags say.
    public bool IsGenerator(string npc) => Fields(npc)?.Npc is { } fields && (fields.Flags & GeneratorNpc) != 0 && _session.QueryGeneratorCopy(npc) is null;
    // ARC-WORLD-1157 (E2-a): the spawner of a generator is in AreaAiHostGenerators.cs.
    /// <summary>ARC-DEV-371 (PG1): the critter flag 0x20000 (field 0xDA) the script action create object writes on a critter it made, over the data's own flags. Only a critter the session created is asked (a map
    /// NPC's data has none of them): the AI tick then destroys it when it is left without a next tick outside a round (the sector its tick found not loaded), which this host answers by queuing the
    /// session's destroy of the created critter (<see cref="TakeDestroyedCreated"/>; the viewer applies it outside the tick, which holds the session).</summary>
    public bool IsEncounterCreature(string npc) => _created.Contains(npc)
        && (_session.QueryObjectFlags(npc).Critter(unchecked((int)(Fields(npc)?.Critter?.Flags ?? 0))) & SessionCreatedObject.EncounterCritterFlag) != 0;

    private readonly List<string> _destroyedCreated = [];

    // Whether the created critters were synced before: those of the first sync were there before this host.
    private bool _createdSynced;

    /// <summary>ARC-DEV-371: the created critters an AI tick destroyed since the last call (an encounter creature left without a next tick), in order; the caller destroys them in the session
    /// (<see cref="GameSessionOwner.DestroyCreatedObject"/>), after which <see cref="SyncCreated"/> drops them.</summary>
    public IReadOnlyList<string> TakeDestroyedCreated()
    {
        var taken = _destroyedCreated.ToArray();
        _destroyedCreated.Clear();
        return taken;
    }
    // The object destroy (0x43CCA0) kills every run of the object (0x423FF0, GS21): no rule, no level; the end nodes of the runs that ended run (they do nothing for a killed run
    // in the original; this host's also free a cast's unbegun magic run, ARC-WORLD-102).
    // ARC-DEV-301: the destroy also tells the spell runs (0x43CCA0 calls 0x459740 three times).
    public void Destroy(string npc)
    {
        EndNodes(_session.KillGoals(npc).Steps); _scene.Spells()?.ObjectGone(npc);
        if (_created.Contains(npc) && !_destroyedCreated.Contains(npc)) _destroyedCreated.Add(npc);
    }
    // The AI tick's far path (0x424070 at level 4, TL42, GS20).
    public void InterruptAnimations(string npc) => InterruptRuns(npc, FarPathLevel);
    /// <summary>ARC-DEV-104 (MIG9 S4, RL16's loaded test): the session answers for the open map's sector cache (a whole map whose residency the
    /// viewer opened); a map without one (a window of the main map) counts every sector loaded, as before.</summary>
    public bool SectorLoaded(string npc)
    {
        var (at, away) = Location(npc);
        if (away) return false;
        return at is not { } cell || _session.QuerySectorLoaded(new(_scene.RuntimeMap), ResidentSector.Of(cell)) != false;
    }

    public bool MapClearing => false;

    /// <summary>The line sink of the host's refusals (ARC-WORLD-4179); standard output by default.</summary>
    public Action<string> Log { get; set; } = Console.WriteLine;

    public bool InterfaceHoldsObject => !NpcPickupsOn; // 0x460C20: the loot window the scene reports (ARC-AI-4024), also for the three-kind search 0x4A8E70
    public bool Loading => false;

    private static int Percent(LifeStatus status) => status.MaxHitPoints <= 0 ? 0 : (int)(100L * status.HitPoints / status.MaxHitPoints);

    public int Distance(string from, string to) => Tile(from) is { } a && Tile(to) is { } b ? AiExecutorRules.Distance(a, b) : int.MaxValue;

    // ---- the event world's questions (forwarded) ----

    public LifeFacts? CritterFacts(SessionMapId map, string entity) => _events.CritterFacts(map, entity);
    public IReadOnlyList<SessionEffect> CritterStoredEffects(SessionMapId map, string entity) => _events.CritterStoredEffects(map, entity);
    public bool ObjectExists(SessionMapId map, string entity) => _events.ObjectExists(map, entity);
    public bool RunScriptCall(SessionScriptCall call) => _events.RunScriptCall(call);
    public ReactionNpcFacts? ReactionNpcFacts(SessionMapId map, string entity) => (_events as ISessionPartyEventWorld)?.ReactionNpcFacts(map, entity);
    public ReactionPcFacts? ReactionPcFacts() => (_events as ISessionPartyEventWorld)?.ReactionPcFacts();
    public bool LootWindowShowsContainer => (_events as ISessionLootWindowWorld)?.LootWindowShowsContainer == true;
    public IReadOnlyList<SessionCombatCandidate> ScanCombatants(SessionMapId map) => _round.ScanCombatants(map);
    public SessionCombatantFacts? CombatantFacts(SessionMapId map, string entity) => _round.CombatantFacts(map, entity);

    // ---- helpers ----

    private AreaAiTrace Trace(string npc)
    {
        if (!_traces.TryGetValue(npc, out var trace)) _traces[npc] = trace = new();
        return trace;
    }

    private static string Id(SessionCombatant combatant) => combatant.Entity ?? Pc;

    private SessionCombatant? Combatant(string id) => id == Pc ? SessionCombatant.Hero : SessionCombatant.Critter(id);

    // The session entity of a map row: a row of the shown map, or the T0 row of a companion standing here (ARC-DEV-075: a visitor's is a
    // row of its home map, which the shown map's entity index does not hold).
    private string? EntityOf(AreaObjectKey key) =>
        _scene.Combat.Entity(_scene.RuntimeMap, key) ?? _scene.Shared.Companions().FirstOrDefault(c => c.Key == key).Entity;

    private AreaObjectKey? Key(string id) => TryNpc(id, out var npc) ? npc.Row.Key : null;

    // ARC-WORLD-115: an NPC the host walks: one of the map's or a companion the host runs.
    // ARC-DEV-075: the one case left of ARC-DEV-065's skip: a companion run here whose record no reachable map gives (Find is null: its home
    // is the main map's window, which the resolver does not read on demand, MIG1's NOT READY, MIG9). The rules' Get refuses an object the
    // world cannot describe, so such a follower stays out of them; any companion with a record is run like an NPC of the shown map.
    private bool Unresolved(string id) => _followers.ContainsKey(id) && Find(id) is null;
    private bool TryNpc(string id, out AreaAiNpc npc) => _npcs.TryGetValue(id, out npc!) || _followers.TryGetValue(id, out npc!);

    private AiParameterRow? Row(string npc) =>
        _scene.Shared.Parameters is { } table && Fields(npc)?.Npc is { } fields && table.Lookup(fields) is { Status: AiParameterLookupStatus.Found, Row: { } row } ? row : null;

    private CellCoord ToChart(CellCoord world) => _scene.Chart.ToChart(new AreaStepCell(world.X, world.Y));

    private CellCoord ToWorld(CellCoord chart)
    {
        var world = _scene.Chart.ToWorld(chart);
        return new(checked((int)world.X), checked((int)world.Y));
    }

    // The line of fire as a hearing map: no tile is soundproof here (not read yet).
    private sealed class SoundMap(ILineOfFireMap<AreaObjectRecord> map) : IAwarenessMap<AreaObjectRecord>
    {
        public CellCoord? Step(CellCoord from, int rotation) => map.Step(from, rotation);
        public bool Contains(CellCoord tile) => map.Contains(tile);
        public IEnumerable<LineOfFirePiece<AreaObjectRecord>> Edge(CellCoord tile, int edge) => map.Edge(tile, edge);
        public IEnumerable<LineOfFireObject<AreaObjectRecord>> Objects(CellCoord tile) => map.Objects(tile);
        public bool Soundproof(CellCoord tile) => false;
    }
}
