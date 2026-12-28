using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.Simulation.Reaction;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-WORLD-016: Virgil follows the PC in crash-site-area. The measured companions of the shown map (the roster in
// AreaCompanionRoster) are moving actors of an AreaCompanionGroup: each walks on its own grid session over the map's
// T0 step evidence, and while the session party says it follows the PC it is driven after the PC to the same frame
// boundary (start beyond 4 cells, stop within 2, stand on the PC beyond 30 then step off). The PC and the companions
// block each other where they stand; a companion's T0 record no longer blocks its serialized cell. The group is
// rebuilt from the session whenever the PC's session is (spawn, reset, reload, transfer, quick load); a companion's
// cell is written to the session when the PC leaves the map and on F7, like the PC's. The body is the NPC's T0 frame
// moved with the actor, drawn with its walk or run cycle and facing since ARC-WORLD-111 (ViewerBodies.cs).
// ARC-WORLD-017: a following companion goes with the PC through the cave entrance and exit and is drawn, lit, picked and
// talked to where it stands there; on the exterior its T0 body is not in the world while it is away.
public partial class TerrainViewerApp
{
    // ARC-SCRIPT-4328: the group and its bind/drive are the shared AreaCompanionBodies (Arcanum.World; the headless quest kit uses it too); this class is its live side (CompanionLive below).
    private AreaCompanionBodies? _companionBodies;
    private AreaCompanionBodies CompanionBodies => _companionBodies ??= new(new CompanionLive(this));
    private protected AreaCompanionGroup? _areaCompanions => _companionBodies?.Group;
    private protected string? _companionNotice;
    // ARC-WORLD-017: the roster companions' home T0 data (exterior), set with the area session.
    private protected IReadOnlyList<AreaCompanionTemplate> _companionTemplates = [];

    // ARC-SCRIPT-3530: the companions as the use-script host reads them, built once per group: a script asks for them for every object it places.
    private IReadOnlyList<AreaScriptCompanion> ScriptCompanions() => CompanionBodies.ScriptRows();

    /// <summary>Rebuilds the companions of the shown map from the session (placement and standing), at the PC's time.</summary>
    private protected void BindAreaCompanions()
    {
        // ARC-RENDER-5116: the steps print as companions.NAME next to the publication's own laps.
        using var lap = PerfProbe.Lap("companions");
        lap.Step("portals");
        // ARC-WORLD-051: the portals are bound with the same session and grid.
        BindAreaPortals();
        lap.Step("fallen");
        NoteFallenCompanions();
        lap.Step("unbind");
        CompanionBodies.Unbind(); RecheckWornCompanions(); _unreadVisitors = [];
        CancelPendingOrder("the companions were rebuilt");
        lap.Step("portraits");
        RefreshFollowerPortraits();
        lap.Step("party");
        if (_areaSession is not { } session || _conversationHost is not { PartyWired: true } || _worldActor.Session is not AreaGridSession grid) return;
        // ARC-WORLD-037: in map mode only the NPCs the party has touched move as companions (following, waiting, or recorded
        // elsewhere than their T0 cell); every other speaker stays its T0 body until it joins.
        // ARC-WORLD-049: a dead NPC is a corpse where it lies, never a moving companion.
        // ARC-DEV-079 (MIG4): a companion standing here whose body the shown scene does not draw is read from its home map's data.
        lap.Step("visitors");
        if (_readyMapName is not null) RefreshVisitorBodies(session, grid);
        lap.Step("bind");
        // ARC-SCRIPT-4131, ARC-WORLD-5729: a dead or destroyed NPC of another window or map number is no companion; its list is attached all the same, before the templates are asked who is dead and before the companions' own windows are read (so those are read last).
        _inventoryHost?.AttachFallenHolders(session, CurrentAreaMap);
        var templates = _readyMapName is null ? _companionTemplates : AreaCompanionBodies.Included(session, _companionTemplates, SpeakerDead);
        var group = CompanionBodies.Bind(templates, session, grid, new(CurrentAreaMap),
            // ARC-UI-039: never the hero body's timing; ARC-WORLD-5468: a companion steps with its own body's (CompanionLive.TimingOf), the human's where that does not read.
            grid.Timing is null ? null : GaitTiming.HumanFixed);
        lap.Step("living");
        NoteLivingCompanions();
        lap.Step("frames");
        if (_readyMapName is not null) AdoptVisitorFrames(group);
        foreach (var skipped in group.Skipped) GD.Print("ARC-WORLD-016 companion skipped " + skipped);
        // ARC-WORLD-047: a waiting follower whose map data this run can read now gets the level steps it missed.
        lap.Step("levels");
        ApplyMissedAreaLevels();
        lap.Step("portraits-again");
        RefreshFollowerPortraits();
        lap.Step("print");
        GD.Print("ARC-WORLD-016 companions bound " + System.Text.Json.JsonSerializer.Serialize(group.Companions.Select(c => new {
            c.Speaker.ScriptId, Standing = c.Standing.ToString(), Cell = grid.Chart.ToWorld(c.Grid.State.CommittedCell), Visiting = c.Template.Home.RuntimeMap != CurrentAreaMap }).ToArray())
            + " map=" + CurrentAreaMap + " absent=" + group.Absent.Count);
    }

    // ARC-SCRIPT-4924: the companions of the group that were alive when it was last built or left (a visitor body of one of them that appears now died in view and falls; any other lies at once).
    private protected readonly HashSet<string> _livingBeforeRebind = new(StringComparer.Ordinal);

    /// <summary>
    /// ARC-SCRIPT-4924 (CW11, CW14): before the group is built again, the dead companions of the old one are recorded on the cell they died on (the group no longer holds them afterwards), and the living ones
    /// are remembered, so a body that appears for one of them afterwards falls and one that was dead already lies.
    /// </summary>
    private void NoteFallenCompanions()
    {
        if (_areaCompanions is not { } group || _areaSession is not { } session) return;
        NoteLivingCompanions();
        var failure = group.RecordFallen(session, c => CompanionFallen(session, c));
        if (failure != GameSessionFailure.None) GD.Print($"ARC-SCRIPT-4924 fallen companion cells not recorded failure={failure}");
    }

    private (ObjectMark Session, long Revision)? _companionDeathChecked;
    private bool _rebuildingOnDeath;
    private readonly HashSet<string> _rebuiltForDeath = new(StringComparer.Ordinal);

    /// <summary>
    /// ARC-SCRIPT-4934: a companion of the group that died in combat (the kill takes it out of the leader's followers, CW12) is left to the group only until the next rebuild; nothing else rebuilds it
    /// at the death. So when the session changed and the group holds a dead companion, the group is built again at once: the body is recorded on the cell it died on and drawn (CW19, ARC-SCRIPT-4864
    /// for a companion of another window), and its fall and bark play at the death in view (a companion known alive, ARC-SCRIPT-4924). Checked once per session revision.
    /// </summary>
    private void RebuildGroupOnCompanionDeath(GameSessionOwner session)
    {
        if (_rebuildingOnDeath || _areaCompanions is not { } group) return;
        var stamp = (ObjectMark.Of(session), session.Version.Revision);
        if (_companionDeathChecked == stamp) return;
        _companionDeathChecked = stamp;
        // A dead companion the rebuilt group still holds (a group kept without the dead filter) is rebuilt for once, not at every revision.
        var fallen = group.Companions.Where(c => CompanionFallen(session, c)).Select(c => c.Entity).ToHashSet(StringComparer.Ordinal);
        // ARC-WORLD-5729: a body of another window or map raised here is a companion of the group again.
        foreach (var template in _companionTemplates)
            if (!GroupHolds(template.Entity) && _inventoryHost?.AddedRow(template.Entity) is not null && !session.QueryNpcKilled(template.Entity)
                && AreaCompanionPlacement.Where(session, template.Home, template.Entity).Map.RuntimeMap == CurrentAreaMap) fallen.Add(template.Entity);
        _rebuiltForDeath.IntersectWith(fallen);
        if (fallen.All(_rebuiltForDeath.Contains)) return;
        _rebuiltForDeath.UnionWith(fallen);
        _rebuildingOnDeath = true;
        try { BindAreaCompanions(); }
        finally { _rebuildingOnDeath = false; }
        _companionDeathChecked = (ObjectMark.Of(session), session.Version.Revision);
    }

    private bool CompanionFallen(GameSessionOwner session, AreaCompanion c) =>
        _combatHost?.Build(session, c.Entity).Combat is { } combat && session.QueryLife(combat.Target).View is { } life && life.Status.IsDead;

    /// <summary>ARC-SCRIPT-4924: the living companions of the group as it stands are remembered (after a group is bound, and when a map and session are first shown).</summary>
    private protected void NoteLivingCompanions()
    {
        if (_areaCompanions is not { } group || _areaSession is not { } session) return;
        foreach (var companion in group.Companions) if (!CompanionFallen(session, companion)) _livingBeforeRebind.Add(companion.Entity);
    }
    /// <summary>A map and session are first shown: only the companions alive now count as seen alive.</summary>
    private void NoteLivingCompanionsAfresh() { _livingBeforeRebind.Clear(); NoteLivingCompanions(); }

    private void UnbindAreaCompanions()
    {
        CompanionBodies.Unbind(); ForgetWornCompanions(); _companionNotice = null; _unreadVisitors = []; _visitorFrames.Clear(); if (_pendingOrder is not null) CloseTargetMode(Arcanum.World.InterfaceMode.FollowerOrder);
        RefreshFollowerPortraits();
    }

    // ARC-DEV-079 (MIG4): companions recorded on the shown map whose body their home map could not give (the entity and why), named on the HUD.
    private protected IReadOnlyList<string> _unreadVisitors = [];

    // ARC-WORLD-037: companions on any map (--area-map). Their follow facts come from the map's own data (AreaCompanionData:
    // the AI parameter table and the effect tables); a companion that follows the PC to another map goes with it. ARC-DEV-079 (MIG4):
    // its T0 body (commands, visuals and frames) is read from its home map's data (AreaHomeDirectory, by identity: the home map the session's
    // away change names and the stored cell it recorded), on any map and after a quick load or a fresh run; the viewer keeps no body of its own.
    private protected (string Module, AreaCompanionData? Data, string Detail)? _companionData;
    // ARC-MAGIC-1551: kept with the entries a TraitIdx spell wrote into the NPC (their signature) and the effect list the session holds for it (ARC-WORLD-5119), read again when one changes.
    // ARC-SCRIPT-6309: and with the row they were read from: after a load another creature can stand under a created critter's number, so under its key.
    private readonly Dictionary<AreaObjectKey, (AreaObjectRecord Row, string Written, AreaCompanionFacts? Facts)> _companionFacts = new();
    // The bodies of the shown map's own speakers (its templates), and the frames of the visitors' bodies this scene adds.
    private IReadOnlyList<AreaCompanionTemplate> _ownCompanionTemplates = [];
    private protected readonly Dictionary<string, IReadOnlyDictionary<AreaFrameKey, DecodedAreaFrame>> _visitorFrames = new(StringComparer.Ordinal);
    // The home maps' data, read on demand and kept (derived: a fresh run or a quick load reads again).
    private protected AreaHomeDirectory? _homes;

    private AreaCompanionData? MapCompanionData(string module)
    {
        if (_companionData is { } cached && cached.Module == module) return cached.Data;
        var (status, data, detail) = AreaCompanionData.Open(module);
        GD.Print($"ARC-WORLD-037 companion data status={status} detail={detail}");
        _companionData = (module, data, $"{status}: {detail}"); _companionFacts.Clear();
        return data;
    }

    private protected AreaCompanionFacts? MapCompanionFacts(AreaSpeaker speaker)
    {
        if (_companionData?.Data is not { } data) return null;
        var written = AreaWrittenCritterFields.Signature(_areaSession, speaker.Row);
        if (_companionFacts.TryGetValue(speaker.Row.Key, out var known) && ReferenceEquals(known.Row, speaker.Row) && known.Written == written) return known.Facts;
        var facts = data.Facts(speaker, out var refusal, _areaSession);
        if (refusal is not null) GD.Print($"ARC-WORLD-037 companion facts script={speaker.ScriptId} refused: {refusal}");
        _companionFacts[speaker.Row.Key] = (speaker.Row, written, facts);
        return facts;
    }

    /// <summary>The map's own companion templates (every drawn speaker with follow facts); the companions visiting it come from their home maps
    /// (<see cref="RefreshVisitorBodies"/>).</summary>
    private IReadOnlyList<AreaCompanionTemplate> MapCompanionTemplates(TerrainViewerArguments arguments, AreaLoadResult area)
    {
        _ownCompanionTemplates = [];
        if (MapCompanionData(arguments.ModulePath) is null) return [];
        var prepared = PreparedFor(area);
        return _ownCompanionTemplates = AreaCompanionTemplate.From(prepared?.Speakers ?? AreaConversationHost.FindSpeakers(area.Snapshot), area.Plan, area.Snapshot.Visuals, area.Plan.Chart,
            new(area.Snapshot.RuntimeMap), MapCompanionFacts, lookups: prepared?.Bodies);
    }

    /// <summary>
    /// ARC-DEV-079 (MIG4): the companions standing on the shown map whose body its own scene does not draw (<see cref="AreaVisitors.Here"/>)
    /// get their body, and the frames it draws, from their home map's data through <see cref="AreaHomeDirectory.Body"/> (the home map the
    /// session's away change names, the stored cell it recorded; a map the viewer holds answers from memory, any other is read once). A body
    /// that cannot be read is named on the HUD and left out, never guessed. The templates the shown map's rules see are its own plus these.
    /// </summary>
    private void RefreshVisitorBodies(GameSessionOwner session, AreaGridSession grid)
    {
        // ARC-RENDER-5116: the steps print as visitors.NAME.
        using var lap = PerfProbe.Lap("visitors");
        lap.Step("led");
        _visitorFrames.Clear(); _unreadVisitors = [];
        // ARC-AI-1622: the shown map's own NPCs without a dialog that the hero leads (a Dominate Will target) are companions with a body of the shown scene.
        var led = LedMapNpcTemplates(session);
        lap.Step("here");
        var visitors = AreaCompanionBodies.VisitorsHere(session, new(CurrentAreaMap), _ownCompanionTemplates, led, world => grid.Chart.Contains(grid.Chart.ToChart(new(world.X, world.Y))), _homes);
        foreach (var line in visitors.Log) GD.Print(line);
        var bodies = new List<AreaCompanionTemplate>(visitors.Bodies);
        foreach (var (entity, frames) in visitors.Frames) _visitorFrames[entity] = frames;
        _unreadVisitors = visitors.Unread;
        // ARC-MAGIC-050: the created critters in the party stand here with a body of their own (they have no home map).
        lap.Step("created");
        var created = CreatedCompanionTemplates(session, grid);
        foreach (var (template, frames) in created) { bodies.Add(template); _visitorFrames[template.Entity] = frames; }
        bodies.AddRange(led);
        IReadOnlyList<AreaCompanionTemplate> next = [.. _ownCompanionTemplates, .. bodies];
        if (next.SequenceEqual(_companionTemplates, ReferenceEqualityComparer.Instance)) return;
        _companionTemplates = next; _hoverIndex = null; _hoverIndexArea = null; NoteVisitorsChanged();
    }

    /// <summary>Adds the frames of the visiting companions' bodies (read from their home maps) to the shown map's frame repository.</summary>
    private void AdoptVisitorFrames(AreaCompanionGroup group)
    {
        var frames = (AreaFrameOverlay)AreaFrames();
        foreach (var companion in group.Companions)
        {
            var template = companion.Template;
            if (!_visitorFrames.TryGetValue(template.Entity, out var kept)) continue;
            foreach (var command in template.Commands)
                if (kept.TryGetValue(command.Frame, out var frame)) frames.Add(command.Frame, frame);
                else GD.Print($"ARC-WORLD-037 companion script={template.Speaker.ScriptId} frame {command.Frame} not read; not drawn here");
        }
    }

    // ARC-DEV-4418: the transfer facts and the bodyless followers of a move list are Arcanum.World's AreaMapChange (the quest kit calls the same code).
    private SessionTransferFacts TransferFacts() => AreaMapChange.TransferFacts(MapLive());

    private bool GroupHolds(string entity) => _areaCompanions?.Companions.Any(c => c.Entity == entity) == true;

    private IReadOnlyList<AreaBodylessFollower> BodylessFollowers(SessionMoveList? moveList) => AreaMapChange.BodylessFollowers(MapLive(), moveList);

    /// <summary>The companions that follow the PC off this map, with their facing (recorded before the PC leaves), and the session's
    /// move list for the change of place (ARC-DEV-073).</summary>
    private (IReadOnlyList<(AreaCompanionTemplate Template, NeighborDirection Facing)> Companions, SessionMoveList? MoveList) LeavingCompanions()
    {
        if (_areaCompanions is not { } group || _areaSession is not { } session) return ([], null);
        RecordAreaCompanions("leaving the map");
        return group.Leaving(session, TransferFacts());
    }

    /// <summary>ARC-DEV-073 (FM6, another map only): the followers that travel with the PC leave combat mode, as the source's move does
    /// (0x4B3F20); the one rule of the toggle applies (a stunned, stoned, paralysed or crouching follower stays in it). Run on the map being left.</summary>
    private void LeaveFollowersCombatMode(SessionMoveList? moveList)
    {
        if (moveList is null || _aiHost is not { } host || _areaSession is not { } session) return;
        foreach (var entity in moveList.Travelling)
            if (session.QueryCombatMode(SessionCombatant.Critter(entity))) host.LeaveCombatMode(entity);
    }

    /// <summary>Writes the companions' cells to the session (quick save, leaving the map). False when the session refused.</summary>
    private protected bool RecordAreaCompanions(string why)
    {
        if (_areaCompanions is not { } group || _areaSession is not { } session) return true;
        var failure = group.Record(session);
        GD.Print($"ARC-WORLD-016 companions recorded why={why} failure={failure}");
        if (failure == GameSessionFailure.None) return true;
        _companionNotice = $"companion placement not saved ({failure})";
        return false;
    }

    // ARC-SCRIPT-4119: a companion a script destroyed leaves the group, its body and its portrait with it; the others keep where they stand.
    private void SyncDestroyedCompanions(GameSessionOwner session)
    {
        if (_readyMapName is null || _areaCompanions is not { } group || !group.HoldsDestroyed(session)) return;
        RecordAreaCompanions("a companion was destroyed");
        BindAreaCompanions();
    }

    /// <summary>One frame after the PC's advance to <paramref name="frontier"/>: every following companion drives to it.</summary>
    private void DriveAreaCompanions(IGridSession session, SimulationTime frontier)
    {
        if (_areaSession is { } created) { SyncCreatedCompanions(created); SyncLedMapNpcCompanions(created); SyncDestroyedCompanions(created); }
        if (_areaCompanions is null || _areaSession is not { } owner || session is not AreaGridSession pc) return;
        // ARC-COMBAT-020 / ARC-SCRIPT-4298 / ARC-SCRIPT-4328: the drive (in a round only the companions the AI holds), the tiles its steps entered and the loyalty pass are the shared AreaCompanionBodies'
        // (the headless quest kit calls it too); the logs, the notice, the tile scripts and traps are this side's.
        if (CompanionBodies.Drive(owner, pc.State, frontier, _mapTransfers?.Map.Chart, _conversationHost?.State, _aiHost) is not { } frame) return;
        var driven = frame.Driven;
        var entered = driven.Entered.ToList();
        var stepped = driven.Stepped.ToList();
        foreach (var (companion, advance) in driven.Advances)
            foreach (var item in advance.Movement.Events)
                if (item.Kind is MovementEventKind.StepStarted or MovementEventKind.StepRejected or MovementEventKind.CenterArrived)
                    GD.Print($"ARC-WORLD-016 companion script={companion.Speaker.ScriptId} event={item.Kind} {item.Key.From.X},{item.Key.From.Y}->{item.Key.To.X},{item.Key.To.Y} reason={item.Reason}"
                        + (advance.AreaEvidence.LastOrDefault(e => e.Key == item.Key) is { } evidence ? $" step={evidence.Live?.ReasonCode ?? evidence.Assessment.ReasonCode}" : ""));
        foreach (var companion in driven.Jumped)
            GD.Print($"ARC-WORLD-016 companion script={companion.Speaker.ScriptId} jumped onto its leader's cell (the PC stands on {pc.State.CommittedCell})");
        ReportCompanionLoyalty(frame.Loyalty);
        RunCompanionTileScripts(entered);
        RunCompanionTraps(stepped);
        RefreshFollowerPortraits();
    }

    /// <summary>ARC-SCRIPT-4328: the viewer's side of the companion bodies: the live reads and overlays the group's callbacks need (the AI host, the object targets, the doors, the inventory host).</summary>
    private sealed class CompanionLive(TerrainViewerApp app) : ICompanionBodiesLive
    {
        public IReadOnlySet<AreaObjectKey> Removed() => app.AreaRemovedObjects();
        public IReadOnlySet<CellCoord>? KnownTraps(AreaChart chart) => app.PcOverlay.KnownTraps(chart).PcSide;
        public IReadOnlySet<CellCoord>? Fires(AreaChart chart, string entity) => app.PcOverlay.Fires(chart, entity);
        public bool CritterDead(AreaObjectKey key) => app.AreaCritterDeadNow(key);
        public bool HeldByAi(string entity) => app._aiHost?.Holds(entity) == true;
        public FollowHold HoldOf(string entity) => app._aiHost?.FollowHoldOf(entity) ?? FollowHold.None;
        public bool WalkGoesOn(string entity) => app._aiHost?.WalkGoesOn(entity) == true;
        public GaitPace PaceOf(string entity) => WalkPaces.Npc(app._areaSession, app._combatHost, entity);
        public GaitTiming? TimingOf(string entity, AreaObjectRecord row) => app.NpcBodyTiming(entity, row);
        public Arcanum.Simulation.Combat.SkillTraining ProwlingTraining(string entity) => app._areaSession is { } session && app.AreaFollowerSheet(entity) is { } sheet
            ? session.QueryNpcSkills(sheet.Loaded, sheet.Modifiers)[Arcanum.Simulation.Skills.Skill.Prowling].Training : Arcanum.Simulation.Combat.SkillTraining.None;
        public AreaOccupancy WithAiMovers(AreaOccupancy occupancy) => app.PcOverlay.ForCompanion(occupancy);
        public IReadOnlyDictionary<AreaObjectKey, AreaPortalPassage>? Passages(string entity) => app._areaPortals is { } portals && app._areaSession is { } shown ? portals.Passages(shown, entity) : null;
        public bool StepDoors(string entity, AreaStepAssessment step) => app.OpenCompanionDoors(entity, step);
        public bool TrapSpottedOn(string entity, CellCoord cell) => app._aiHost?.TrapSpottedOn(entity, cell) == true;
        public void AttachHome(GameSessionOwner session, string entity, int homeMap) => app._inventoryHost?.AttachCompanionHome(session, entity, homeMap);
    }

    // ARC-SCRIPT-046: the original runs a tile's script for an NPC that moved onto it too (ledger TR3), with the NPC as the triggerer: each
    // step a following companion of the shown map (not a visitor from another map) started into a tile with a script runs it, in step
    // order. A run that asked for a conversation opens it with the dialog's NPC; once one is open the remaining steps of this drive run
    // nothing. Runs that did nothing are not logged.
    private void RunCompanionTileScripts(List<(AreaCompanion Companion, Arcanum.Data.Traversal.AreaStepCell Cell)> entered) => CompanionTileScripts.Run(_mapTransfers, entered, TileScripts);

    // ARC-WORLD-045: each following companion's AI tick runs the loyalty step (the original's non-combat pass, so none while a turn-based round runs) with the shown area's conversation state as the PC side
    // (AreaCompanionBodies.Drive); a step that changed the session or was refused is logged, and its line range shown on the HUD.
    private void ReportCompanionLoyalty(IReadOnlyList<(AreaCompanion Companion, SessionLoyaltyResult Result)> changed)
    {
        foreach (var (companion, result) in changed)
        {
            GD.Print(AreaCompanionLoyalty.Log(companion, result));
            if (result.Step is { } step && AreaCompanionLoyalty.Shown(step) is { } shown) _companionNotice = $"companion script {companion.Speaker.ScriptId}: {shown}";
            else if (result.Disposition == GameSessionDisposition.Rejected) _companionNotice = $"companion script {companion.Speaker.ScriptId}: loyalty step refused ({result.Failure})";
        }
    }

    // ARC-WORLD-045: a wait timer that came due made its companion free and jilted; the HUD names it.
    private void ReportCompanionWaits(IReadOnlyList<SessionWaitFiring> waits)
    {
        foreach (var firing in waits)
        {
            GD.Print(AreaCompanionLoyalty.Log(firing));
            _companionNotice = $"wait ended for {firing.Entity}: jilted" + (firing.Reaction is { } reaction ? $" (reaction {reaction.Delta:+0;-0;0})" : " (no reaction facts)");
        }
        if (waits.Count > 0 && _areaSession is { } session) _areaCompanions?.Refresh(session);
    }

    /// <summary>The companions' bodies as they stand now, for the shown plan only, with their gait and facing (ARC-WORLD-111).</summary>
    private protected IReadOnlyList<AreaDrawCommand>? AreaCompanionCommands() =>
        _areaCompanions is { } group && _readyArea is { } area && group.Map.RuntimeMap == area.Snapshot.RuntimeMap ? AnimateCompanions(group, group.Commands()) : null;

    /// <summary>ARC-WORLD-017: whether a dialog NPC is in the shown map's world: a companion standing here, or (on the
    /// exterior, the speakers' map) any other speaker that is not a companion away on another map.</summary>
    // ARC-DEV-081: a companion carried here (listed by the one host after the map's own) is present only while the companion group holds it:
    // its template's cell is its home map's, so a speaker the group dropped must not stand at it on this map.
    // ARC-DEV-304 (B24, GT216): a dead speaker with the spoken-with-dead spell flag is present (the can-speak test 0x4AD800 answers 0 for it); the flag taken off, it is a corpse to loot again.
    private protected bool SpeakerPresent(AreaSpeaker speaker) => SpeakerPresent(speaker, includeDead: false);

    /// <summary>ARC-AI-1320: <paramref name="includeDead"/> counts a body (without the spoken-with flag) as there: the talk goal 21 holds no death test.</summary>
    private bool SpeakerPresent(AreaSpeaker speaker, bool includeDead) => _conversationHost?.IsCreatedGone(speaker) != true
        && (includeDead || !SpeakerDead(speaker) || SpeakerSpokenWith(speaker)) && (_areaCompanions is { } group
        ? group.Of(speaker) is not null || (!InCave && !group.Absent.Contains(speaker.Row.Key) && _conversationHost?.IsCarried(speaker) != true)
        : !InCave && _conversationHost?.IsCarried(speaker) != true);

    /// <summary>ARC-COMBAT-005: a dead speaker (its map data or the session) is looted, not talked to, as the original's click on a
    /// corpse that was not spoken with by spell.</summary>
    private protected bool SpeakerDead(AreaSpeaker speaker) => InventoryActive
        && _inventoryHost!.IsDeadNpc(_areaSession!, CurrentAreaMap, speaker.Row.Key);

    /// <summary>ARC-DEV-304 (GT216, CanSpeakRules): whether a dead speaker may be talked to now: it carries the spoken-with-dead spell flag (spell 56) over the stored fields.</summary>
    private protected bool SpeakerSpokenWith(AreaSpeaker speaker) =>
        CanSpeakRules.DeadMayTalk(SpokenWithDead(AreaConversationState.EntityId(speaker.Row)));

    /// <summary>ARC-DEV-304 (GT216): the spoken-with-dead spell flag (0x2000000) of an NPC now: the spells' writes over the stored fields' spell flags.</summary>
    private protected bool SpokenWithDead(string entity) =>
        _areaSession is { } session && AreaHeroClickFacts.SpokenWithDead(session, _combatHost, entity);

    /// <summary>Where a speaker stands now (ARC-WORLD-2238, ARC-SCRIPT-1601): a following companion's live cell, else the cell the shown map's AI host has the NPC on (where its walker moved it),
    /// else its T0 cell. The one rule of the talk reach, the hover's Talk/WalkToTalk choice, the hero-run talk checks and the dialog's <c>d:</c>/<c>x:</c> directions.</summary>
    private protected Func<AreaSpeaker, (long X, long Y)> SpeakerCell => _speakerCell ??= AreaSpeakerCells.Live(
        speaker => _areaCompanions is { } group && group.Of(speaker) is not null ? group.WorldCell(speaker) : null,
        entity => AreaAiHostNow()?.NpcCell(entity));
    private Func<AreaSpeaker, (long X, long Y)>? _speakerCell;

    // ARC-WORLD-067: the PC side of the party rules for the HUD, read once per session revision.
    private (ObjectMark Session, long Revision, string Label)? _partySideLabel;

    private protected string PartySideLabel()
    {
        if (_areaSession is not { } session) return AreaCompanionRoster.PartySideLabel(null);
        if (_partySideLabel is { } cached && ReferenceEquals(cached.Session, ObjectMark.Of(session)) && cached.Revision == session.Version.Revision) return cached.Label;
        var label = AreaCompanionRoster.PartySideLabel(session.QueryHeroPartySide());
        _partySideLabel = (ObjectMark.Of(session), session.Version.Revision, label);
        return label;
    }

    private string CompanionStatus()
    {
        if (_conversationHost is not { PartyWired: true }) return "";
        var text = (_areaCompanions is { } group ? group.Status() : "companions: none") + " | " + PartySideLabel();
        var unbodied = (_unreadVisitors.Count == 0 ? "" : " | companion body not read from its home map: " + string.Join(", ", _unreadVisitors))
            + (_pendingOrder is not { } pending ? "" : pending.Type == CompanionOrderType.Attack
                ? " | attack order: click an object (any key cancels)" : " | walk order: click a tile (any key cancels)");
        return " | " + text + unbodied + (_companionNotice is { } notice ? " | " + notice : "");
    }
}
