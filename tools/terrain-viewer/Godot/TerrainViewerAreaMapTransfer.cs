using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-WORLD-031: map-to-map transitions in map mode (--area-map). The map's unconditional transitions come from the
// content stack (ARC-DATA-025), so any map works the same way: a use click on a trigger object (within use range,
// walking there first when it is farther), entering a jump point or an unconditional tile script. A transfer on the same
// map moves the actor to the arrival; a transfer to another map loads that map through the ordinary load path and places
// the actor on the authored arrival, carrying the game session over (its actor placement moves to the new map in one
// session step, once the new map is published). When the destination cannot be loaded, the origin map is loaded again
// with the actor where it stood. A reset or reload drops a queued transfer.
public partial class TerrainViewerApp
{
    // ARC-RENDER-024: Stream moves the window of a map too large to load whole (the main map) around the walking actor.
    private enum MapHandoffKind { Transfer, QuickLoad, Stream }
    private AreaMapTransfers? _mapTransfers;
    private MapTransferHandoff? _mapHandoff;
    // Tiles the actor stepped into since the last frame, in order (a frame can complete several steps; ledger TR3 fires on each).
    private readonly Queue<MapEntry> _mapEntered = new();
    // ARC-DEV-351: a tile the hero entered (a step, a push) or was placed on (an arrival). RequestsRefused: the notification of a same-map change of place runs inside it, while the
    // hero's own request is pending, so the jump point and the tile's teleport ask for nothing (ledger TG9, RL21).
    // ARC-MAGIC-036: TileScriptOnly is a tile the spell Movement component's path walk (0x455350) stepped the hero onto: only its tile script runs (0x4C0980), no jump point and no sector entry.
    private readonly record struct MapEntry(AreaStepCell From, AreaStepCell To, bool RequestsRefused = false, bool TileScriptOnly = false);
    // ARC-DEV-328: the followers that arrived with the actor, whose arrival tile's script has not run yet (entity, home map, the cell).
    private readonly List<(string Entity, int HomeMap, AreaStepCell Cell)> _arrivalTilePending = [];
    private string? _lastPublishedFailure;

    /// <summary>A load of another map in progress: the session the destination adopts (null on an unlit map without one),
    /// the map it leaves and the destination's name, the facing, and the origin map and cell to fall back to.
    /// <see cref="Loading"/> is the map being loaded: the destination, or the origin again after the destination failed
    /// (<see cref="Failure"/>). ARC-WORLD-038: a quick load to another map carries the loaded session and keeps the running
    /// one as <see cref="Previous"/>, which the origin adopts again on a fallback (with <see cref="OriginFacing"/>), and which
    /// is released only once the destination is published with the loaded session; a transfer carries one session for both.</summary>
    private sealed record MapTransferHandoff(GameSessionOwner? Session, int FromMap, string To, NeighborDirection Facing,
        TerrainViewerArguments Origin, AreaStepCell OriginCell, string Loading, string? Failure = null, GameSessionOwner? Previous = null,
        MapHandoffKind Kind = MapHandoffKind.Transfer, NeighborDirection? OriginFacing = null,
        IReadOnlyList<(AreaCompanionTemplate Template, NeighborDirection Facing)>? Companions = null, SessionMoveList? MoveList = null,
        bool ChangeOfPlace = false, AreaLoadMessageRoute LoadMessages = AreaLoadMessageRoute.None, IReadOnlyList<AreaBodylessFollower>? Bodyless = null)
    {
        public bool Fallback => Failure is not null;
        /// <summary>The facing the actor arrives with on the map being loaded.</summary>
        public NeighborDirection ArrivalFacing => Fallback && OriginFacing is { } origin ? origin : Facing;
        /// <summary>The session the map being loaded adopts.</summary>
        public GameSessionOwner? Adopted => Fallback && Previous is not null ? Previous : Session;
        /// <summary>The session that is released once the map being loaded has adopted <see cref="Adopted"/>.</summary>
        public GameSessionOwner? Released => Previous is null ? null : Fallback ? Session : Previous;
    }

    // A window move (ARC-RENDER-024) loads in the background and leaves the shown map playable.
    private bool AreaTransferPending => _areaTransitions?.Pending is not null || _mapTransfers?.Pending is not null || _mapHandoff is { Kind: not MapHandoffKind.Stream } || TransitionFadePending;

    private bool IsAreaTrigger(AreaObjectKey key) =>
        _mapTransfers?.Site(key) is not null || _mapTransfers?.ScriptedSite(key) is not null || _mapTransfers?.IsBed(key) == true || _mapTransfers?.ScriptScenery(key) > 0 || _areaTransitions?.Triggers().Any(t => t.Trigger.Key == key) == true;

    /// <summary>The session the arriving map adopts: the carried one of a transfer to this map, else null.</summary>
    private GameSessionOwner? AdoptHandoffSession(TerrainViewerArguments arguments)
    {
        if (_mapHandoff is not { } handoff || !string.Equals(handoff.Loading, arguments.AreaMapName, StringComparison.Ordinal)) return null;
        return handoff.Adopted;
    }

    /// <summary>ARC-DEV-351 (RL27, TG9): the open of <paramref name="here"/> takes the change-of-place mark off every object that carries it there and queues the notification (the
    /// script of the tile it was written on) of each readable one for the AI frame, named by its home map when it is not this map's.</summary>
    private void TakeTeleportedMarks(GameSessionOwner session, SessionMapId here)
    {
        var (result, objects) = session.TakeTeleportedMarks(session.Version, here);
        if (result.Disposition == GameSessionDisposition.Rejected) { GD.Print("ARC-DEV-351 teleported marks refused " + result.Failure); return; }
        foreach (var marked in objects)
        {
            // Named by its home map even when that is this map: a notified object is the session's, so its death is the session's to tell (RunNpcTilePending), not the AI host's rows (a former
            // follower whose home cell lies outside the loaded window is no row of the host, but the original loads every mobile object at the open, RL27).
            var home = EntityHomes.HomeOf(session, marked.Entity) ?? here.RuntimeMap;
            _arrivalTilePending.Add((marked.Entity, home, new AreaStepCell(marked.Cell.X, marked.Cell.Y)));
            GD.Print($"ARC-DEV-351 teleported {marked.Entity} on map {here.RuntimeMap} at {marked.Cell.X},{marked.Cell.Y}");
            _teleportedNoticesForSmoke.Add((marked.Entity, here.RuntimeMap, new AreaStepCell(marked.Cell.X, marked.Cell.Y)));
            if (_teleportedNoticesForSmoke.Count > 64) _teleportedNoticesForSmoke.RemoveAt(0);
        }
    }

    private void StartMapTransfers(TerrainViewerArguments arguments, TerrainLoadResult result)
    {
        _mapTransfers = null; _mapEntered.Clear(); _useScriptHost = null; _arrivalTilePending.Clear();
        var area = result.Area!; var steps = result.AreaStepSnapshot!; var chart = area.Plan.Chart;
        var handoff = _mapHandoff; _mapHandoff = null;
        // ARC-DEV-204 (B16): a publish nobody asked for (a reload) drops a hero change that waited for its fade-out.
        if (handoff is null && TransitionFadePending) ClearTransition();
        // ARC-DEV-204 (B16): the map of a transfer is there (or the origin again after a failed load): the clock goes; the black stays until the
        // change has run to its end (the fade-in) or gives the draw back below.
        var transferShown = handoff is { Kind: MapHandoffKind.Transfer or MapHandoffKind.QuickLoad }; // ARC-UI-1362: a load of another map shows the screen too
        if (transferShown) EndTransitionLoad();
        // A carried session that this map did not adopt (another load published meanwhile) is released.
        if (handoff?.Adopted is { } stray && !ReferenceEquals(stray, _areaSession)) { stray.Dispose(); handoff.Released?.Dispose(); handoff = null; }
        // ARC-WORLD-038: on a fallback the loaded session ends here; the running session a quick load replaced ends only once
        // the destination is published with the loaded one (LoadTransferAsync), so a refusal while binding it can fall back.
        if (handoff is { Fallback: true }) handoff.Released?.Dispose();
        // ARC-DEV-351 (TG9): the cell the hero was placed on by a transfer that came here (null: it was not placed by one).
        AreaStepCell? heroArrival = null;
        if (handoff is not null && _areaSession is { } session)
        {
            // The carried session records the actor on the arrival map in one step.
            var arrival = chart.ToWorld(chart.Spawn);
            // ARC-WORLD-037: the companions that follow the PC arrive on the same cell in the same session step.
            var here = new SessionMapId(area.Snapshot.RuntimeMap); var cell = new CellCoord(checked((int)arrival.X), checked((int)arrival.Y));
            // ARC-DEV-113 (MIG11 S2): the session's change of place waits for this map: it writes the travellers here now, or, on the
            // origin loaded again after a failure, stops before anything was written (the session never left the origin).
            var failedBefore = handoff.Fallback;
            var resumed = handoff.ChangeOfPlace ? ResumeMapChange(session, handoff, here, cell) : null;
            var placed = resumed ?? PlaceArrival(session, handoff, here, cell);
            GD.Print("ARC-WORLD-031 transfer arrived " + System.Text.Json.JsonSerializer.Serialize(new {
                Kind = handoff.Kind.ToString(), From = handoff.FromMap, To = area.Snapshot.RuntimeMap, Arrival = arrival, handoff.Fallback,
                Session = placed.Disposition.ToString(), placed.Failure, Revision = session.Version.Revision, ChangeOfPlace = resumed is not null }));
            // ARC-DEV-351 (TG9): the hero is one of the objects the change of place carried (RL22), so the open's notification below runs the arrival tile's script for it too.
            if (handoff is { Kind: MapHandoffKind.Transfer, Fallback: false } && placed.Disposition != GameSessionDisposition.Rejected) heroArrival = new AreaStepCell(cell.X, cell.Y);
            if (placed.Disposition == GameSessionDisposition.Rejected && handoff.Kind == MapHandoffKind.Stream)
                _mapStreamStatus = $"window moved but the session refused the actor's placement ({placed.Failure})";
            else if (placed.Disposition == GameSessionDisposition.Rejected) handoff = handoff with { Failure = handoff.Failure ?? $"session refused the arrival ({placed.Failure})" };
            // ARC-DEV-168 (B35): a load of another map says it read, or failed on a refused arrival, once its map is there (a fallback after
            // the destination did not load was told in the transfer's failure branch).
            if (handoff is { Kind: MapHandoffKind.QuickLoad } loaded && !failedBefore) PostLoadMessages(!loaded.Fallback, loaded.LoadMessages);
            // A quick load asked for the saved cell; the map stands the actor on its start when the cell is not admitted.
            if (handoff is { Kind: MapHandoffKind.QuickLoad, Fallback: false } && arguments.AreaMapArrival is { } asked && (asked.X != arrival.X || asked.Y != arrival.Y))
                SetQuickStatus($"F8 quick loaded, but the saved cell ({asked.X},{asked.Y}) is not admitted here: the actor stands on the map's start ({arrival.X},{arrival.Y})");
        }
        if (transferShown) ReleaseTransition();
        if (result.MapTransitions is not { } transitions || result.MapDestinations is not { } destinations)
        {
            _areaUseStatus = $"map {arguments.AreaMapName}: transitions not read ({result.MapTransitionsFailure ?? "no map list row"})";
            return;
        }
        _mapTransfers = new(new(area.Snapshot, steps, chart), transitions, destinations, result.MapTemplateScripts);
        // ARC-SCRIPT-015: a guarded use site runs its use script on the session; the hosts are read at the click.
        _mapTransfers.ScriptRunner = (_, row, refusal) => UseScriptHost(area.Snapshot) is { } host
            ? Trapped(Awarded(host, host.Run(row, _areaSession!.Rules.Scripts, refusal))) : new(AreaScriptedUseOutcome.Refused, null, [], null, "no game session");
        // ARC-SCRIPT-3930: a scenery's click is a use while its slot 1 holds a script (read at the hover and the click).
        _mapTransfers.UseScript = row => UseScriptHost(area.Snapshot)?.UseScriptOf(row) ?? 0;
        // ARC-SCRIPT-017: every tile and sector script the player enters runs on the session the same way.
        _mapTransfers.PlacedRunner = (placed, refusal) => UseScriptHost(area.Snapshot) is { } host
            ? Awarded(host, host.RunPlaced(placed, _areaSession!.Rules.Scripts, refusal)) : new(AreaScriptedUseOutcome.Refused, null, [], null, "no game session");
        // ARC-SCRIPT-046: a tile script a companion stepped onto runs with it as the triggerer; its teleport is not modelled.
        _mapTransfers.CritterTileRunner = (placed, critter) => UseScriptHost(area.Snapshot) is { } host
            ? Awarded(host, host.RunPlaced(placed, _areaSession!.Rules.Scripts, _ => "a teleport from a tile an NPC entered is not modelled", critter))
            : new(AreaScriptedUseOutcome.Refused, null, [], null, "no game session");
        // ARC-DEV-351 (B25, GR12, ledger TG9, RL27): the open of a map notifies every object that carries the mark of a change of place to this map (post-load 0x410C50, the
        // Teleported callback 0x43EAC0 → 0x444270, mode 2): a follower that travelled with the hero, and a former follower sent home alone while this map was closed. The notice runs
        // the script of the tile each was written on; the runs wait for the map's AI host (ProcessAreaAi). A window move is not an open. Taken only once the map's transfers exist (they carry the notices' runner); a map whose transitions were not read leaves the marks for its next open.
        if (_areaSession is { } opened && handoff?.Kind != MapHandoffKind.Stream)
            TakeTeleportedMarks(opened, new SessionMapId(area.Snapshot.RuntimeMap));
        var kind = handoff?.Kind == MapHandoffKind.QuickLoad ? "quick load" : "transfer";
        var arrived = handoff is null || handoff.Kind == MapHandoffKind.Stream ? "" : handoff.Fallback ? $"; {kind} to '{handoff.To}' failed ({handoff.Failure}), back where it started"
            : handoff.Kind == MapHandoffKind.Transfer ? $"; arrived from map {handoff.FromMap}" : $"; quick load from map {handoff.FromMap}";
        // ARC-DEV-351 (TG9, RL6): the hero's own arrival is notified like the others'; its jump point and tile script run for it (a transfer from another map: the Teleported event comes 1 ms
        // after the change of place ended, so a transfer it asks for is taken; one from this map (the landing) was made inside the change, where the request is refused).
        if (heroArrival is { } landed) _mapEntered.Enqueue(new(landed, landed, RequestsRefused: handoff!.FromMap == area.Snapshot.RuntimeMap));
        _areaUseStatus = $"map {arguments.AreaMapName}: {_mapTransfers.Triggers.Count} exit objects, {_mapTransfers.TriggerCells.Count} exit tiles{arrived}";
        GD.Print("ARC-WORLD-031 transfers-ready " + System.Text.Json.JsonSerializer.Serialize(new {
            Map = arguments.AreaMapName, area.Snapshot.RuntimeMap, _mapTransfers.Exits, Objects = _mapTransfers.Triggers.Count,
            Tiles = _mapTransfers.TriggerCells.Count, Scripted = _mapTransfers.ScriptedTriggers.Count, _mapTransfers.Unmatched, Destinations = destinations.Count, Issues = transitions.Issues.Count }));
    }

    /// <summary>
    /// A guarded left press on a map-mode trigger object. ARC-DEV-174 (MIG13 S11b): the click is an <see cref="ObjectClickRequest"/>, the hero's use goal 38 of the goal table (<see cref="StartUseClick"/>): its steps test the range,
    /// walk the hero within use range (goal 8) and ask for the use in the last node, which <see cref="ApplyUse"/> applies at the frame's next safe point.
    /// </summary>
    private bool TryAreaMapUse(Vector2 screen, bool shift = false)
    {
        if (_mapTransfers is null || _worldActor.Session is not AreaGridSession || AreaObjectAtScreen(screen) is not { } hit
            || !IsAreaTrigger(hit)) return false;
        CancelTalkApproach("a use click replaced it"); CancelInventoryApproach("a use click replaced it");
        // An exit map mode cannot take is refused at once, without walking there (a scripted use's script names its exit).
        if (!_mapTransfers.IsBed(hit) && _mapTransfers.Site(hit) is { } site && _mapTransfers.Refusal(site) is { } refusal)
        {
            CancelAreaUseApproach("a refused use click replaced it");
            _areaUseStatus = $"use refused: {AreaUseOutcome.DestinationUnavailable} {refusal}"; RefreshAreaStatus();
            return true;
        }
        return StartUseClick(hit, shift);
    }

    /// <summary>A cell from which the use rule accepts a use of the trigger (so a walk-to-use ends where the use runs).</summary>
    private Func<CellCoord, bool> UsableFrom(AreaObjectKey trigger)
    {
        var transfers = _mapTransfers!; var row = transfers.Object(trigger);
        return cell => AreaUseRule.Check(transfers.Map, trigger, new(row.WorldX!.Value, row.WorldY!.Value), transfers.Map.Chart.ToWorld(cell)).Outcome == AreaUseOutcome.Accepted;
    }

    private string DescribeMapUse(AreaMapUseResult result) => result.Outcome switch
    {
        AreaUseOutcome.Accepted => _mapTransfers!.Pending is { } pending
            ? $"use accepted: to '{pending.To.Name}' ({pending.To.Catalogue}) at ({pending.Arrival.X},{pending.Arrival.Y})" + ScriptedLines() : "use accepted",
        AreaUseOutcome.TooFar => $"too far: {result.Distance} cells (use range {AreaUseRule.UseRange})",
        AreaUseOutcome.ScriptEnded => "use script: " + result.Reason + ScriptedLines(),
        _ => $"use refused: {result.Outcome} {result.Reason}" + ScriptedLines(),
    };

    // ARC-SCRIPT-017: one use-script host per shown map, session and script content (entry runs come every step).
    private (AreaSnapshot Snapshot, GameSessionOwner Session, Arcanum.Data.Scripts.ScriptContent? Content, AreaInventoryHost? Inventory, AreaUseScriptHost Host)? _useScriptHost;

    // ARC-SCRIPT-019: a run's completed quest levels the followers and shows the level-up messages, as a dialog's does.
    /// <summary>ARC-SCRIPT-3892: what the viewer takes of the run of an NPC's or an object's own event whose caller shows nothing else of it: <see cref="Awarded"/> and the printed lines to the message window.</summary>
    private AreaScriptedUse EventRun(AreaUseScriptHost host, AreaScriptedUse ran)
    {
        foreach (var entry in ScriptLineEntries(ran.Printed)) PostMessage(entry, "script line");
        return Awarded(host, ran);
    }

    private AreaScriptedUse Awarded(AreaUseScriptHost host, AreaScriptedUse ran)
    {
        foreach (var award in host.TakeAwards()) LevelAreaFollowers(award);
        // ARC-DEV-298 (B20): the float lines of the run (the ghost of Brego's) over their speakers, floated by the next frame.
        foreach (var line in host.TakeFloats()) _tileScriptFloats.Enqueue((line.Speaker == host.Pc ? HeroFloater : line.Speaker.Code, line.Text, ListenerOwner(line.Listener), line.Voice));
        NoteScriptCreations(host.TakeCreations());
        return ran;
    }

    /// <summary>
    /// ARC-WORLD-081: the items a run created (or did not, at the Steamwoven limit or a refusal) are logged. ARC-DEV-371 (E1-c3, ledger TG9, OM16): a critter it created is notified of its location at once
    /// (0x442260 ends with the location notification, mode 2, for a type 15 or 16 object, unconditionally), so the script of the tile it stands on runs with it as the triggerer (the AI frame runs the notice
    /// as it runs an NPC's step: after an open conversation, once the AI host holds the critter). The original runs it inside the action, before the script's next one; here it follows the run.
    /// </summary>
    private void NoteScriptCreations(IReadOnlyList<AreaScriptCreation> created)
    {
        foreach (var made in created)
        {
            GD.Print("ARC-WORLD-081 created " + System.Text.Json.JsonSerializer.Serialize(new { made.Prototype, Near = made.Near.Code,
                Disposition = made.Result.Disposition.ToString(), Failure = made.Result.Failure.ToString(), made.Result.Item, made.Critter }));
            if (made.Critter is not { } entity || made.Cell is not { } cell) continue;
            QueueCreationNotice(entity, cell);
        }
    }

    // The creation notices queued, for the smokes (entity, cell).
    private readonly List<(string Entity, AreaStepCell Cell)> _creationNoticesForSelfTest = [];

    /// <summary>
    /// ARC-DEV-402 (TG9): the location notification of one created critter (the creation finish 0x442260 ends with mode 2 of 0x444270 for any type 15 or 16 object), queued as an AI-host mover's step notice is: the script of the
    /// tile it stands on runs with it as the triggerer. Used by every creation path that makes a critter on the shown map (the script action 52, an item that became a critter).
    /// </summary>
    private void QueueCreationNotice(string entity, CellCoord cell)
    {
        _creationNoticesForSelfTest.Add((entity, new(cell.X, cell.Y)));
        if (_creationNoticesForSelfTest.Count > 64) _creationNoticesForSelfTest.RemoveAt(0);
        QueueNpcTileNotice(entity, null, new(cell.X, cell.Y), held: true);
    }

    private AreaUseScriptHost? UseScriptHost(AreaSnapshot snapshot)
    {
        if (_areaSession is not { } owner) return null;
        var content = _conversationContent?.Load.Content;
        if (_useScriptHost is { } cached && ReferenceEquals(cached.Snapshot, snapshot) && ReferenceEquals(cached.Session, owner)
            && ReferenceEquals(cached.Content, content) && ReferenceEquals(cached.Inventory, _inventoryHost)) return cached.Host;
        // ARC-WORLD-081: the world actions read the live actor, the session's removed objects, the module's prototypes and the shown map.
        var world = new AreaScriptWorld(
            () => _plantSmokePcCell ?? (_worldActor.Session is AreaGridSession grid ? LiveCell(grid) : null),
            row => _areaSession is { } now && ObjectTargets()?.Gone(now).Contains(row.Key) == true,
            number => PrototypeItems()?.ScriptItem(number),
            AreaDropMapNow,
            // ARC-WORLD-114: a heartbeat script's kill, checked before the run applies anything.
            KillByScript, CanKillByScript,
            // ARC-SCRIPT-047: the critters in a run's vicinity stand where the AI or the party walked them.
            ScriptCritterCell,
            // ARC-SCRIPT-050: get area reads the shown map's map-list row.
            () => _mapTransfers?.Transitions is { Entry: { } entry } transitions ? (entry.Area, transitions.IsStartMap) : null,
            // ARC-SCRIPT-052: a tile script's stop attacking reads the AI host's facts and interrupts the stopped NPC's run, as an order's stop does.
            npc => AreaAiHostNow()?.OrderFacts(npc) ?? new(), step => AreaAiHostNow()?.ApplyStop(step),
            // ARC-DEV-178: get area on the start map places an object by its location, which needs the world-map data's areas and town maps.
            // The data load runs in the background from the module's bind; a talk that comes before it is done is reported as not ready.
            cell => { AdoptWorldMapData(); return _worldMapData is { Data: { } mapData } ? AreaStartMapAreas.AreaAt(mapData, snapshot.Sectors, cell) : null; },
            // ARC-DEV-231 (MIG13 S14a): a script's walk to (69) and run to (74) start the NPC's goal 7 / 55 in the AI host.
            (npc, cell, run) => AreaAiHostNow()?.ScriptWalk(npc, cell, run) ?? "no AI host",
            // ARC-DEV-233 (S14b): a script's heal fatigue goes through the session's life step.
            HealFatigueByScript,
            // ARC-DEV-233 (S14b): a script's perform animation (62) starts goal 0 or 60 in the AI host.
            (npc, animation) => AreaAiHostNow()?.ScriptAnimate(npc, animation) ?? "no AI host",
            // ARC-DEV-234 (S14c): a script's try to steal 100 coins starts the thief's pickpocket skill goal in the AI host.
            (thief, victim) => AreaAiHostNow()?.ScriptSteal(thief, victim) ?? "no AI host",
            // ARC-DEV-236 (S14e): a script's become prone interrupts the NPC's runs at level 4 and lays it in the fall pose.
            npc => AreaAiHostNow()?.ScriptProne(npc) ?? "no AI host",
            // ARC-DEV-241 (S14f): a script's cast runs the cast host's script entry point; an NPC caster's casting goal starts in the AI host.
            (caster, target, spell, free, unresistable) => caster == Arcanum.Simulation.Ai.AiSchedulerRules.Pc
                ? CastByScriptAsHero(target, spell, free, unresistable) : AreaAiHostNow()?.ScriptCast(caster, target, spell, free, unresistable) ?? "no AI host",
            // ARC-DEV-243 (S14g): a script's damage and heal of hit points go through the cast host's damage step and the session's life step.
            DamageByScript, HealHitPointsByScript,
            // ARC-DEV-261 (GT198): a destroyed object's taking-damage script is asked all the same; the answer cannot change the outcome.
            code => TakingDamageGoesOn(code, null),
            // ARC-DEV-371 (E1-c3): a script's create object of a critter prototype makes a critter; a created critter's row is the session's (the maps' rows hold none).
            ScriptCritterPrototype, entity => CreatedCrittersRow(entity),
            // ARC-DEV-386 (E1-c4): the creation's finish generates the new critter's inventory (queued for the frame, see TakeCreatedInventories).
            CritterMade: entity => QueueCreatedInventory(entity),
            // ARC-SCRIPT-3915: the critter a use run's transform made is run by the AI host before the run's later actions on it.
            TransformMade: _ => { if (AreaAiHostNow() is { } ai) SyncCreatedCritters(owner, ai); },
            // ARC-SCRIPT-1163 (E5-a): a script's set and adjust reaction go through the AI host's reaction change of an NPC toward the hero.
            ScriptReaction: (npc, value, set) => AreaAiHostNow()?.ScriptReaction(npc, value, set) ?? "no AI host",
            // ARC-SCRIPT-1164 (E5-b): a script's set lock state, toggle open or closed and obj is open read the shown map's portals and containers.
            Openable: ScriptOpenable,
            // ARC-SCRIPT-1294 (RM6): a script's stop spell on object interrupts the first run of the spell that holds the object, in the cast host.
            ScriptStopSpell: (obj, spell) => AreaAiHostNow()?.ScriptStopSpell(obj, spell) ?? "no AI host",
            // ARC-SCRIPT-1481: get hit points, get fatigue points and get stat 24 of an NPC read the session's life; heal fatigue (the hero's) and heal poison go through its life step.
            Vitals: ScriptVitals, ScriptHealLife: HealLifeByScript,
            // ARC-SCRIPT-2506 (TI5): the made critter of a script's transform takes the old NPC's hit-point and fatigue percentages through the session's life.
            CarryVitals: (entity, hitPointPercent, fatiguePercent) => CarryTransformVitals(owner, entity, hitPointPercent, fatiguePercent),
            // ARC-SCRIPT-2519 (TI5c): the made critter of a script's transform takes the old NPC's facing (its mover's, else its map art's rotation).
            NpcFacing: ScriptNpcFacing,
            // ARC-SCRIPT-1620 (TI6): a script's attack (36) raises the attack event of the attacker on the victim in the AI host, no fan-out (flags 2).
            ScriptAttack: (attacker, victim) =>
            {
                if (AreaAiHostNow() is not { } ai) return "no AI host";
                // A critter this run created is synced first (the host holds the attacker only then), as the thrown item's attack does.
                SyncCreatedCritters(owner, ai);
                return $"{ai.ScriptAttack(attacker, victim)}";
            },
            // ARC-SCRIPT-1562: the magick-tech adjustments (91, 80) of a combat-point script read an NPC's effective aptitude from the session's life.
            Aptitude: ScriptAptitude,
            // ARC-SCRIPT-3894: get stat of an NPC reads its stored stats and the aptitude adjustment of the sector it stands in.
            NpcStats: ScriptNpcStats, SectorAptitude: ScriptSectorAptitude,
            // ARC-SCRIPT-3717: a combat-point script's add effect and remove effect on an NPC change its list through its life target.
            NpcEffectTarget: ScriptEffectTarget,
            // ARC-SCRIPT-1733 (CS5, CS6): obj can see obj and obj can hear obj are the AI host's sight (0x4AF260) and hearing (0x4AF470, normal loudness) checks of an NPC.
            CanSee: (observer, target) => AreaAiHostNow()?.ScriptCanSee(observer, target),
            CanHear: (listener, source) => AreaAiHostNow()?.ScriptCanHear(listener, source),
            // ARC-SCRIPT-1735 (E5-a tail, NS5): a script's change art number writes the new art id only when an ART file of the module's content names it.
            ArtExists: aid => ExtraArt()?.Exists(aid) == true,
            // ARC-SCRIPT-2326: get armor of the hero reads the armour part of the use art of its worn body armour (the viewer's hero body reads it, null when not read: NOT READY).
            BodyArmorUseArt: () => _areaSession is { } armorSession ? WornBodyArmorUseArt(armorSession) : null,
            // ARC-SCRIPT-2342 (AR2, AR7): get armor of an NPC the session dressed reads the use art of the body armour it wears now from the AI host's combat reads.
            NpcBodyArmor: npc => AreaAiHostNow()?.WornBodyArmor(npc),
            // ARC-SCRIPT-3528: get weapon type reads the use art of the wielded weapon, the hero's from the viewer's hero body reads and an NPC's from the AI host's combat reads.
            HeroWeaponUseArt: () => _areaSession is { } weaponSession ? WornWeaponUseArt(weaponSession) : null,
            NpcWeapon: npc => AreaAiHostNow()?.WieldedWeapon(npc),
            // ARC-SCRIPT-2505: get reaction of an NPC that is no dialog speaker reads the AI host's standard reaction toward the hero.
            StandardReaction: npc => AreaAiHostNow()?.StandardReaction(npc),
            // ARC-WORLD-1837 (TT20): a script's teleport of an NPC alone to a cell of the shown map is a request in the session's one slot; the AI host's relocation carries it out at the next ping (PingNpcChangeOfPlace).
            NpcTeleportRefusal: teleport => AreaAiHostNow() is { } ai ? ai.ScriptTeleportRefusal(teleport.Object.Code, teleport.RuntimeMap, new(teleport.X, teleport.Y)) : "no AI host",
            RequestNpcTeleport: teleport =>
            {
                if (AreaAiHostNow() is not { } ai) return;
                var (flags, seconds) = AreaChangeOfPlace.Flags(teleport.Fade);
                GD.Print($"ARC-WORLD-1837 script-teleport npc={teleport.Object.Code} to={teleport.X},{teleport.Y} request={ai.RequestScriptTeleport(teleport.Object.Code, teleport.RuntimeMap, new(teleport.X, teleport.Y), flags, seconds)}");
            },
            // ARC-SCRIPT-3598, ARC-SCRIPT-3602 (TT20): the hero's teleport of a handed-up item run or of an item's use script is the same request a dialog script's is (TerrainViewerConversation.cs), queued as the map transfer.
            HeroTeleportRefusal: teleport => ReferenceEquals(_readyArea?.Snapshot, snapshot) && _mapTransfers is { } transfers ? transfers.ScriptTeleportRefusal(teleport) : "no map transfers for this map",
            RequestHeroTeleport: teleport =>
            {
                if (!ReferenceEquals(_readyArea?.Snapshot, snapshot) || _mapTransfers is not { } transfers) return;
                var queued = transfers.QueueScriptTeleport(teleport);
                GD.Print($"ARC-SCRIPT-3598 item-script-teleport hero outcome={queued.Outcome} to={queued.Site?.DestinationCatalogue} arrival={queued.Site?.Arrival} reason={queued.Reason}");
            },
            // ARC-SCRIPT-2514 (BS3c), ARC-SCRIPT-3959: a script's destroy of a scenery, container or critter ends the object's goal runs and tells its spell runs.
            ObjectDestroyed: EndDestroyedObjectRuns,
            // ARC-SCRIPT-2752 (SX3): a script's use item with skill (79) starts the NPC's goal 40 in the AI host.
            ScriptUseItemWithSkill: (npc, item, target, skill, modifier) => AreaAiHostNow()?.ScriptUseItemWithSkill(npc, item, target, skill, modifier) ?? "no AI host",
            // ARC-SCRIPT-3530: the companions the party holds here, each read by its home map's record (its home sector or map may not be shown).
            Companions: ScriptCompanions);

        var inventory = _inventoryHost;
        var host = new AreaUseScriptHost(owner, snapshot.RuntimeMap, snapshot.Objects, inventory?.Maps ?? [], content, world)
        {
            // ARC-DEV-316: an item taken on another map runs its use script on the row of its home map, read on demand.
            OtherMapRow = inventory is null ? null : obj => inventory.RowOn(obj.Map, obj.Code),
            // ARC-SCRIPT-1594 (VT8): a made or kit item's use script reads its power ratio from the prototype's complexity.
            PrototypeComplexity = inventory is null ? null : inventory.PrototypeComplexity,
            // ARC-SCRIPT-1165 (E5-c): a script's add blessing and add curse take their effect from the module's tables.
            BlessingEffects = BlessingEffectOf,
            // ARC-SCRIPT-1164 (E5-b): a script's create item enters the holder's list under the inventory host's insert check.
            InsertCheck = inventory?.InsertCheck,
            // ARC-MAGIC-1823: a script's transfer item from the hero runs the item's wield-off, remove-item and insert-item scripts (the hero's give does).
            ItemScripts = inventory?.ItemScripts(owner),
            // ARC-SCRIPT-2787: a printed or floated line's @npcname@ is the shown name of the script's attachee (the description tables, as the hover reads them).
            NpcName = AreaDialogNames.NpcNameSource(() => _hoverNames?.Catalog),
            // ARC-SCRIPT-2811: an NPC triggerer's @pcname@ (its not-yet-met description) and an item attachee's @npcname@ of an item script's line.
            ObjectName = AreaDialogNames.ObjectNameSource(() => _hoverNames?.Catalog),
        };
        // ARC-WORLD-110: a use meets the object's trap first; the walk and the steps meet the same host's traps.
        _areaTraps = new AreaTraps(owner, host, snapshot.Objects, world.Gone, AreaTrapEffectsNow, AreaRowLightLevel);
        host.Traps = _areaTraps.Use;
        // ARC-DEV-371: creations a replaced host had not handed over yet keep their tile notification when it is the same map's.
        if (_useScriptHost is { } replaced && replaced.Snapshot.RuntimeMap == snapshot.RuntimeMap && ReferenceEquals(replaced.Session, owner)) NoteScriptCreations(replaced.Host.TakeCreations());
        _useScriptHost = (snapshot, owner, content, _inventoryHost, host);
        return host;
    }

    /// <summary>
    /// ARC-SCRIPT-1164 (E5-b, WO3, WO4): the lock identity, T0 baseline and ART facts of a portal or container of the shown map for a script's lock and open actions: a portal from the shown map's portals (its ART, the frames a toggle
    /// steps through), a container from its breakable fields and the frame count of its body; null for any other object.
    /// </summary>
    private AreaScriptOpenable? ScriptOpenable(Arcanum.Scripting.Scr.ScrObjectRef obj)
    {
        if (_readyArea is not { } area || obj.Map != area.Snapshot.RuntimeMap) return null;
        // ARC-SCRIPT-1778: a portal or container a script's change art number gave another art offers the new art's frames (the plan before it asked for them; the sync reads the session).
        SyncPortalArt();
        if (_areaPortals is { } portals && portals.ByEntity(obj.Code) is { } portal)
            return new(portals.Openable(portal), portal.Baseline, portal.Art, portal.Frames.Count);
        return AreaObjectTargets.ContainerScriptOpenable(obj.Map, area.Snapshot.Objects, obj.Code, ContainerFrameCount);
    }

    private static CellCoord? LiveCell(AreaGridSession grid)
    {
        var cell = grid.Chart.ToWorld(grid.State.CommittedCell);
        return new CellCoord(checked((int)cell.X), checked((int)cell.Y));
    }

    // ARC-SCRIPT-015: the floating lines the last scripted use printed (shown on the status line).
    /// <summary>ARC-DEV-309 (B21): the lines the last scripted run printed go to the message window with the entry type the script named, as
    /// the original does (ledger IS2, PW1, ML1-ML2); the status line keeps showing them as well. Call once per request, after it ran.</summary>
    private void PostScriptedLines()
    {
        if (_mapTransfers?.LastScripted is not { Printed.Count: > 0 } ran) return;
        foreach (var entry in ScriptLineEntries(ran.Printed)) PostMessage(entry, "script line");
    }

    private string ScriptedLines() => _mapTransfers?.LastScripted is { Lines.Count: > 0 } ran ? " — \"" + string.Join(" / ", ran.Lines) + "\"" : "";

    /// <summary>Per frame in map mode: drops a transfer on reset or reload, asks a walk-to-use on arrival, fires a jump point
    /// or tile script the actor entered, and applies a pending transfer once the actor is settled. True when the map or the
    /// actor's place changed.</summary>
    private bool ProcessAreaMapTransfer()
    {
        // A window move in flight (ARC-RENDER-024) keeps the shown map playable; a transfer it meets supersedes it.
        if (_mapTransfers is null || _mapHandoff is { Kind: not MapHandoffKind.Stream }) return false;
        if (_worldLifecycleSession is not null || _worldResetPending || _worldReloadPending)
        {
            CancelAreaUseApproach("reset/reload"); CancelTalkApproach("reset/reload"); CancelInventoryApproach("reset/reload");
            _callDialogs.Clear(); _callDialogsHeldAt = null;   // ARC-WORLD-2358: a conversation a call asked for before the reset belongs to the old session
            ClearTransition();
            if (_mapTransfers.Clear() is { } dropped) { _areaUseStatus = $"transfer to '{dropped.To.Name}' cancelled by reset/reload"; RefreshAreaStatus(); }
            // A reset puts the actor back on its spawn without entering it, as a load does.
            _mapEntered.Clear();
            return false;
        }
        if (_worldActor.Session is not AreaGridSession session) return false;
        // ARC-WORLD-2358 (TT20): a deferred call's run that started a conversation opens it now, with the speaker rules of any scripted start; a hero teleport the same run queued is taken at the next frame (the ping), with the dialog open.
        var callTalk = OpenCallDialogs();
        if (callTalk && _mapTransfers.Pending is not null) return false;
        // The original fires a jump point or tile script on every tile the player enters (ledger TR3), in step order; since
        // ARC-SCRIPT-017 every tile script runs through the session, then the script of a sector the step enters.
        // ARC-SCRIPT-046: a conversation a run opened holds the steps still queued for a later frame.
        var talkOpenBefore = ConversationOpen;
        RunMapEnteredSteps();
        // ARC-WORLD-2358 (TT20): a tile or sector script that started a conversation and asked for the hero's teleport leaves the dialog open for one frame; the ping takes the request at the next one.
        if (!talkOpenBefore && ConversationOpen && _mapTransfers.Pending is { ByTalkScript: true }) return false;
        // ARC-DEV-204: a change that waits for its fade-out is the only one: another request met meanwhile is dropped, not queued behind it.
        if (TransitionFadePending) { _mapTransfers.Clear(); return false; }
        if (_mapTransfers.Pending is null) ProcessAreaMapStream(session);
        // ARC-WORLD-2261, ARC-SCRIPT-3603 (ledger TT20, IV58, IV63): the original's ping applies a script's teleport at the next frame under every interface mode, so the hero's teleport a script run of the talk, deferred-call and item hosts asked for waits for no window, nor for the Esc menu, the options screen or the save and load lists (ARC-SCRIPT-3630); their confirm boxes and the viewer's own surfaces (palette, report box, covers, movies) still hold it.
        if (_mapTransfers.Pending is not { } transfer || (transfer.ByTalkScript ? ScriptTeleportHeld : WorldModal) || session.State.Phase != MovementPhase.Settled) return false;
        _mapTransfers.Clear();
        // ARC-SCRIPT-3603 (IV59-IV61): the interface's part of the change of place, while the old host, session and companions are still the windows' own.
        if (transfer.ByTalkScript) { LeaveInterfaceForHeroTeleport(transfer.SameMap); NoteTeleportUnderSaveList(); }
        // A map change leaves combat mode, as the source's teleport does (ARC-COMBAT-004).
        LeaveCombatModeForMapChange();
        // ARC-DEV-113 (MIG11 S2): with a session the transfer is the session's change of place, requested and run by this frame's ping.
        if (_areaSession is { } owner) return RequestMapChange(owner, transfer, session);
        if (transfer.SameMap) { MoveOnThisMap(transfer, session); return true; }
        BeginMapLoadTransfer(transfer, session);
        return true;
    }

    /// <summary>
    /// The tiles the hero entered, in step order: each one's tile script (and, for a full entry, jump point and the script of the sector it enters) runs through the map-transfer step. ARC-MAGIC-038 runs it
    /// at once for the tiles an immediate relocation walks, before the hero is placed (the original's order, 0x455350 then 0x43E770).
    /// </summary>
    private void RunMapEnteredSteps()
    {
        if (_mapTransfers is null) return;
        while (!ConversationOpen && _mapEntered.TryDequeue(out var step))
        {
            var queued = false;
            // The status line shows a transfer, a refused exit and a run that printed; refusals and silent runs are logged
            // only, and nothing replaces an accepted transfer while it is pending. A jump point's line carries the printed
            // lines of the tile script run with it.
            void Note(AreaMapUseResult entered)
            {
                var trigger = entered.Site!.Trigger;
                var shown = entered.Outcome is AreaUseOutcome.Accepted or AreaUseOutcome.DestinationUnavailable
                    || (entered.Outcome == AreaUseOutcome.ScriptEnded && _mapTransfers!.LastScripted is { Lines.Count: > 0 });
                if (shown && !queued && (_mapTransfers!.Pending is null || entered.Outcome == AreaUseOutcome.Accepted))
                {
                    _areaUseStatus = (trigger switch
                    {
                        Arcanum.Data.Maps.MapTransitionTrigger.JumpPoint => "jump point: ",
                        Arcanum.Data.Maps.MapTransitionTrigger.SectorEntry => "sector script: ",
                        _ => "tile script: ",
                    }) + (entered.Outcome == AreaUseOutcome.ScriptEnded ? "ran" + ScriptedLines() : DescribeMapUse(entered));
                    RefreshAreaStatus();
                }
                GD.Print("ARC-WORLD-031 enter " + System.Text.Json.JsonSerializer.Serialize(new { Trigger = trigger.ToString(), Cell = step.To,
                    Outcome = entered.Outcome.ToString(), entered.Reason }));
                queued |= entered.Outcome == AreaUseOutcome.Accepted;
            }
            if (step.From == step.To) GD.Print($"ARC-DEV-351 hero arrival tile {step.To.X},{step.To.Y} requestsRefused={step.RequestsRefused}");
            foreach (var entered in _mapTransfers.Enter(step.To, step.RequestsRefused, !step.TileScriptOnly)) Note(entered);
            PostScriptedLines();
            // ARC-SCRIPT-046: a run that asked for a conversation opens it (a later one is not opened while it is).
            if (_mapTransfers.LastScripted?.Dialog is { } tileTalk) BeginScriptedConversation(tileTalk);
            if (!step.TileScriptOnly && _mapTransfers.EnterSector(step.From, step.To) is { } sector)
            {
                Note(sector);
                PostScriptedLines();
                if (_mapTransfers.LastScripted?.Dialog is { } sectorTalk) BeginScriptedConversation(sectorTalk);
            }
            // ARC-SCRIPT-2822 (ledger TQ7, 0x4F2330): inside the same sector entry, after the sector's script (which may be none), every direct follower's new-sector script (point 27) runs; the arrival, teleport and placement are entries too.
            if (AreaMapTransfers.RunsFollowerNewSector(step.From, step.To, step.TileScriptOnly)) RunFollowersNewSector();
            if (queued) { StopWorldRoute("ROUTE_REPLACED_BY_TRANSFER"); _mapEntered.Clear(); }
        }
    }

    private readonly List<(string Follower, int Script, AreaScriptedUseOutcome Outcome, string? Detail)> _newSectorRuns = [];

    /// <summary>
    /// ARC-SCRIPT-2822 (ledger TQ7): the hero's sector entry runs the new-sector script (point 27) of every direct follower, the hero as the triggerer, with no map, distance, waiting or alive gate; a follower carried here is named by
    /// its home map. The answer decides nothing; a printed line is posted, a conversation a run asked for opens (none while one is open).
    /// </summary>
    private void RunFollowersNewSector()
    {
        if (_mapTransfers is not { } transfers || _areaSession is not { } session || UseScriptHost(transfers.Map.Snapshot) is not { } host) return;
        foreach (var follower in session.QueryParty().Followers)
        {
            // ARC-WORLD-2969 (ledger TQ30a): a member left behind by the change of place (the WAIT bit) has no body on the shown map; the original runs its point 27 with a null attachee (nothing), so none runs here, even where the shown map
            // lists a row of the same entity (its home map).
            // ARC-SCRIPT-4278 (ledger STF5): the same for a follower a script's teleport sent to another map.
            if ((follower.WaitFlag || AreaCompanionPlacement.StandsElsewhere(session, new(CurrentAreaMap), follower.Entity)) && !GroupHolds(follower.Entity) && _aiHost?.Holds(follower.Entity) != true) continue;
            var obj = new Arcanum.Scripting.Scr.ScrObjectRef(CompanionHomeMap(follower.Entity) ?? CurrentAreaMap, follower.Entity);
            var ran = Awarded(host, host.RunNewSector(obj, session.Rules.Scripts));
            if (ran.Run is null) { if (NpcTileLogAll) GD.Print("ARC-SCRIPT-2822 new-sector none " + follower.Entity + " map " + obj.Map + ": " + ran.Detail); continue; }
            _newSectorRuns.Add((follower.Entity, ran.Run.Script ?? 0, ran.Outcome, ran.Detail));
            if (_newSectorRuns.Count > 64) _newSectorRuns.RemoveAt(0);
            GD.Print("ARC-SCRIPT-2822 new-sector " + System.Text.Json.JsonSerializer.Serialize(new { Follower = follower.Entity, obj.Map, Outcome = ran.Outcome.ToString(), ran.Detail,
                Dialog = ran.Dialog?.Script, Lines = ran.Printed.Count }));
            foreach (var entry in ScriptLineEntries(ran.Printed)) PostMessage(entry, "script line");
            if (ran.Dialog is { } talk && !ConversationOpen) BeginScriptedConversation(talk);
        }
    }

    /// <summary>ARC-WORLD-2358: opens the conversation the deferred calls of the last frames started (<see cref="AreaEventWorld"/>'s call dialog), one at a time: the scripted start itself drops one met while a conversation is open. True when one was asked.</summary>
    private bool OpenCallDialogs()
    {
        // ARC-SCRIPT-2966 (0x567460, read ARC-SCRIPT-2965/2966): the original's opener tests no panel at all, it pushes the dialog over any mode but a second dialog (that refusal is silent and nothing asks the call again,
        // the event answers 1 at once, NK1), so a conversation a call asked for is never lost to a panel. The viewer's panels outside the stack (ProgrammaticOpenBlocked) are its own: the talk waits for them, where a
        // dropped one (1697 and 1699 queue nothing again) would be lost. A conversation already open still drops the next one, as in the original.
        // A talk belongs to the map and the session it was asked on (its speaker is looked up on the shown map): one held across a load or a map change is dropped, not opened with another world's speaker.
        var here = (Map: CurrentAreaMap, Session: _areaSession);
        if (_callDialogsHeldAt is { } was && (was.Map != here.Map || !ReferenceEquals(was.Session, here.Session)))
        {
            GD.Print($"ARC-SCRIPT-2966 held conversation dropped: the map or the session changed (queued {_callDialogs.Count})");
            _callDialogs.Clear(); _callDialogsHeldAt = null;
        }
        if (_callDialogs.Count > 0 && ProgrammaticOpenBlocked)
        {
            if (_callDialogsHeldAt is null) GD.Print($"ARC-SCRIPT-2966 conversation a deferred call asked for held: a panel is open (queued {_callDialogs.Count})");
            _callDialogsHeldAt ??= here;
            return false;
        }
        _callDialogsHeldAt = null;
        var asked = false;
        while (_callDialogs.TryDequeue(out var dialog)) { BeginScriptedConversation(dialog); asked = true; }
        return asked;
    }

    /// <summary>The actor stands on the same-map arrival of <paramref name="transfer"/> (the session, when there is one, placed it).</summary>
    private void MoveOnThisMap(AreaMapTransfer transfer, AreaGridSession session)
    {
        var map = _mapTransfers!.Map;
        _areaRoofDeparture = session.Chart.ToWorld(session.State.CommittedCell);
        // ARC-WORLD-032: a walk to talk does not survive the move (the actor stands in a new grid session).
        CancelTalkApproach("a transfer moved the actor");
        ConfigureAreaActor(map, map.Chart.ToChart(transfer.Arrival), session.State.Facing);
        _mapEntered.Clear();
        // ARC-DEV-351 (TG9, RL21, RL24): the relocation's notification runs the arrival cell's script for the hero inside the change of place, where its requests are refused.
        _mapEntered.Enqueue(new(transfer.Arrival, transfer.Arrival, RequestsRefused: true));
        _worldFitView = false; _camera!.ResetWorld(WorldAnchor, WorldViewport, _worldPreferredZoom);
        PublishWorldSelection();
        _areaUseStatus = $"moved on this map to ({transfer.Arrival.X},{transfer.Arrival.Y})";
        GD.Print("ARC-WORLD-031 transfer same-map " + System.Text.Json.JsonSerializer.Serialize(new { transfer.FromMap, transfer.Arrival, Trigger = transfer.Site.Trigger.ToString() }));
        RefreshAreaStatus();
    }

    /// <summary>Starts the load of another map. ARC-DEV-113: with <paramref name="moveList"/> it is the session's change of place readying
    /// its destination: the move list is the session's, and the arrival resumes the change (<see cref="ResumeMapChange"/>).</summary>
    private void BeginMapLoadTransfer(AreaMapTransfer transfer, AreaGridSession session, SessionMoveList? moveList = null)
    {
        var origin = _arguments!;
        // ARC-DEV-204 (B16): the old map is closed and the new one opens sector by sector: black with the original's clock until it is there.
        BeginTransitionLoad();
        if (transfer.ByTalkScript) CarryMenuSurfacesAcrossLoad();
        var leaving = moveList is null ? LeavingCompanions() : (LeavingCompanions(moveList), MoveList: null);
        LeaveFollowersCombatMode(moveList ?? leaving.MoveList);
        _mapHandoff = new(_areaSession, transfer.FromMap, transfer.To.Name, session.State.Facing, origin, session.Chart.ToWorld(session.State.CommittedCell), transfer.To.Name,
            Companions: leaving.Companions, MoveList: leaving.MoveList, ChangeOfPlace: moveList is not null, Bodyless: BodylessFollowers(moveList ?? leaving.MoveList));
        // The destination opens at the arrival: an opening sector of this map (a window move or --area-map-sector) is not its.
        var next = origin with { AreaMapName = transfer.To.Name, AreaMapArrival = new(transfer.Arrival.X, transfer.Arrival.Y), AreaMapSector = null };
        _areaUseStatus = $"loading '{transfer.To.Name}' ({transfer.To.Catalogue})";
        GD.Print("ARC-WORLD-031 transfer load " + System.Text.Json.JsonSerializer.Serialize(new { transfer.FromMap, To = transfer.To, transfer.Arrival, Trigger = transfer.Site.Trigger.ToString() }));
        _lastLoad = LoadTransferAsync(next);
    }

    private async Task LoadTransferAsync(TerrainViewerArguments next)
    {
        _arguments = next; _lastPublishedFailure = null;
        var started = _mapHandoff;
        await StartLoadAsync(next, false);
        if (_mapHandoff is null && started?.Previous is { } previous)
        {
            // ARC-WORLD-038: the destination consumed the handoff. With the loaded session in place the running one ends;
            // otherwise publishing it failed after the handoff was taken (a binding refused the loaded session), and the
            // origin is loaded again with the running session.
            if (ReferenceEquals(_areaSession, started.Session) && _readyMapName == next.AreaMapName) { previous.Dispose(); return; }
            // Another load published meanwhile and released both sessions (StartMapTransfers): nothing falls back.
            if (_lastPublishedFailure is null) return;
            _mapHandoff = started;
        }
        if (_mapHandoff is not { } handoff) return;
        if (_exiting || handoff.Fallback)
        {
            // Exiting, or the origin did not load again either: the carried sessions end here.
            if (handoff.Fallback) GD.Print("ARC-WORLD-031 transfer fallback failed " + _lastPublishedFailure);
            ClearTransition();
            if (MenuSurfacesCarried) DropCarriedMenuSurfaces("the map did not load");
            _mapHandoff = null; handoff.Session?.Dispose(); handoff.Previous?.Dispose();
            return;
        }
        // The destination did not publish: the origin map is loaded again with the actor where the transfer started.
        var failure = _lastPublishedFailure ?? "not published";
        GD.Print($"ARC-WORLD-031 {handoff.Kind} failed to={handoff.To} failure={failure}; reloading the origin");
        if (handoff.Kind == MapHandoffKind.QuickLoad)
        {
            SetQuickStatus($"F8 quick load FAILED: '{handoff.To}' did not load ({failure}); the running game is kept");
            PostLoadMessages(false, handoff.LoadMessages);
        }
        var origin = handoff.Origin with { AreaMapArrival = new(handoff.OriginCell.X, handoff.OriginCell.Y) };
        _mapHandoff = handoff with { Loading = handoff.Origin.AreaMapName!, Failure = failure };
        _arguments = origin;
        await StartLoadAsync(origin, false);
        if (_mapHandoff is { } failed) { ClearTransition(); if (MenuSurfacesCarried) DropCarriedMenuSurfaces("the map did not load"); _mapHandoff = null; failed.Session?.Dispose(); failed.Previous?.Dispose(); }
    }

    /// <summary>Per advance in map mode: every step the actor started into a tile, in order, for the jump point and tile
    /// script check of the next frame.</summary>
    private void NoteMapEntries(GridAdvance advance)
    {
        if (_mapTransfers is null) return;
        foreach (var evidence in advance.AreaEvidence)
            if ((evidence.Live?.Disposition ?? evidence.Assessment.Disposition) == Arcanum.Data.Traversal.CardinalTraversalDisposition.Open)
                _mapEntered.Enqueue(new(_mapTransfers.Map.Chart.ToWorld(evidence.Key.From), _mapTransfers.Map.Chart.ToWorld(evidence.Key.To)));
    }

    // Native observation (ARC-WORLD-031, map mode, after the resource stages): stand next to an exit object whose
    // destination map mode opens, click an opaque pixel of its sprite through the production ground-click seam, let the
    // frames apply the transfer and, for another map, await its load; the actor stands on the authored arrival and the
    // carried session records it there. Then, when the arrival map has a jump point, walk onto it by a ground click.
    // ARC-WORLD-038 (with a session): F7 next to the exit and F8 a step away come back to the saved cell on this map; after
    // a transfer to another map (and its jump smoke), F8 loads the saved map again with the actor on the saved cell. Uses a
    // temporary slot.
    private async Task RunAreaMapTransferSmokeAsync()
    {
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime;
        _worldFocusSimulationForSelfTest = true;
        string? quickDirectory = null;
        try
        {
            _worldFocused = true; SelectSimulatedPadForSelfTest();
            if (_mapTransfers is not { } transfers) { GD.Print("ARC-WORLD-031 native-smoke transfer NONE " + _areaUseStatus); return; }
            var exits = transfers.Triggers.Where(key => transfers.Refusal(transfers.Site(key)!) is null).ToArray();
            // Prefer another map, then a move on this one.
            var key = exits.OrderBy(k => transfers.Site(k)!.DestinationRuntime == transfers.Map.RuntimeMap ? 1 : 0)
                .Select(k => (Key: k, Cell: UsableCell(transfers.Map, k))).FirstOrDefault(p => p.Cell is not null);
            var exit = key.Key;
            if (key.Cell is not { } near) { GD.Print($"ARC-WORLD-031 native-smoke transfer NO-EXIT map={_readyMapName} objects={transfers.Triggers.Count} opened={exits.Length}"); await RunAreaMapJumpSmokeAsync(); return; }
            var map = transfers.Map; var row = transfers.Object(exit); var site = transfers.Site(exit)!;
            var from = _readyMapName;
            AreaSmokePlace(map, near);
            // ARC-WORLD-038: F7 next to the exit, a step away, F8 back onto the saved cell under a new session.
            object? sameMapLoad = null;
            if (_areaSession is not null)
            {
                quickDirectory = System.IO.Directory.CreateTempSubdirectory("arc-world-038-").FullName;
                _saveLibraryForSelfTest = new(quickDirectory);
                QuickKey(Key.F7);
                if (_quickSaveStatus?.StartsWith("F7 quick saved", StringComparison.Ordinal) != true) throw new InvalidOperationException("AREA_MAP_QUICK_SAVE " + _quickSaveStatus);
                var away = Enum.GetValues<NeighborDirection>().Select(d => RoutePlanner.Neighbor(near, d))
                    .First(c => map.Chart.Contains(c) && map.Steps.IsAdmitted(map.Chart.ToWorld(c)));
                AreaSmokePlace(map, away);
                if (((AreaGridSession)_worldActor.Session!).State.CommittedCell != away) throw new InvalidOperationException("AREA_MAP_QUICK_SAVE_NOT_MOVED");
                var running = _areaSession;
                for (var i = 0; i < 3; i++) AreaSmokeFrame();
                QuickKey(Key.F8);
                if (_quickSaveStatus?.StartsWith("F8 quick loaded", StringComparison.Ordinal) != true || ReferenceEquals(running, _areaSession)
                    || ((AreaGridSession)_worldActor.Session!).State.CommittedCell != near || !SameMapName(_readyMapName, from))
                    throw new InvalidOperationException("AREA_MAP_QUICK_LOAD_SAME_MAP " + _quickSaveStatus);
                sameMapLoad = new { Map = from, Cell = map.Chart.ToWorld(near), Away = map.Chart.ToWorld(away) };
                for (var i = 0; i < 3; i++) AreaSmokeFrame();
            }
            var session = _areaSession;
            var command = _readyArea!.Plan.Commands.Single(c => c.Identity == exit);
            var loadScreensBefore = _transitionLoads;
            AreaSmokeClick(await AreaSmokeTriggerPointAsync(command));
            for (var wait = 0; wait < 40 && transfers.Pending is null; wait++) AreaSmokeFrame(); // ARC-DEV-174: the click starts the use goal; its last node asks for the use within a few table steps
            if (transfers.Pending is not { } pending) throw new InvalidOperationException("AREA_MAP_TRANSFER_USE_NOT_ACCEPTED " + _areaUseStatus);
            AreaSmokeFrame();
            if (!pending.SameMap)
            {
                if (_mapHandoff is null && SameMapName(_readyMapName, from)) throw new InvalidOperationException("AREA_MAP_TRANSFER_LOAD_NOT_STARTED " + _areaUseStatus);
                // ARC-DEV-204 (B16): the load screen as the player sees it, while the destination loads (when named).
                await CaptureLoadScreenAsync();
                await (_lastLoad ?? Task.CompletedTask);
            }
            if (!SameMapName(_readyMapName, pending.To.Name) || _worldActor.Session is not AreaGridSession arrived) throw new InvalidOperationException("AREA_MAP_TRANSFER_NOT_PUBLISHED " + _areaUseStatus);
            var at = arrived.Chart.ToWorld(arrived.State.CommittedCell);
            if (at != pending.Arrival) throw new InvalidOperationException($"AREA_MAP_TRANSFER_ARRIVAL {at} {pending.Arrival}");
            if (session is not null && (!ReferenceEquals(_areaSession, session) || _areaSession.QueryActor().Map.RuntimeMap != pending.To.Runtime
                || _areaSession.QueryActor().Cell.X != pending.Arrival.X || _areaSession.QueryActor().Cell.Y != pending.Arrival.Y))
                throw new InvalidOperationException("AREA_MAP_TRANSFER_SESSION_NOT_CARRIED");
            // ARC-DEV-204 (B16, SM13): a change to another map showed the load screen (black with the clock) and the clock is gone with the map there.
            if (!pending.SameMap && (_transitionLoads <= loadScreensBefore || _transitionScreen.Loading))
                throw new InvalidOperationException($"AREA_MAP_TRANSFER_LOAD_SCREEN loads={_transitionLoads - loadScreensBefore} loading={_transitionScreen.Loading}");
            GD.Print($"ARC-DEV-204 load screen loads={_transitionLoads - loadScreensBefore} clockFramesDrawn={_transitionClockFramesDrawn} shade={_transitionScreen.Shade}");
            for (var frame = 0; frame < 3; frame++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            }
            if (_canvas!.AreaVisibleCount == 0) throw new InvalidOperationException("AREA_MAP_TRANSFER_NOTHING_DRAWN");
            var capture = System.Environment.GetEnvironmentVariable("ARC_AREA_MAP_TRANSFER_CAPTURE");
            if (!string.IsNullOrWhiteSpace(capture))
            {
                using var image = GetViewport().GetTexture().GetImage();
                if (image.SavePng(capture) != Error.Ok) throw new InvalidOperationException("AREA_MAP_TRANSFER_CAPTURE_FAILED");
            }
            GD.Print("ARC-WORLD-031 native-smoke transfer PASS " + System.Text.Json.JsonSerializer.Serialize(new {
                From = from, To = pending.To.Name, pending.To.Catalogue, site.Script, Arrival = pending.Arrival, SameMap = pending.SameMap,
                Session = _areaSession?.Version.Revision, Carried = session is not null, Exits = exits.Length, Visible = _canvas.AreaVisibleCount }));
            ReportAreaMapCarry(from!, pending.SameMap);
            if (_areaSession is not null && !pending.SameMap) RunAreaTransitionFadeSmoke(pending);
            await RunAreaMapJumpSmokeAsync();
            // ARC-DEV-116 (MIG11 S5, B09): only when named, the companion carried here is released and goes home on the fold's forced pass.
            // ARC-DEV-351: the return trip puts the hero back on the origin map, so the quick load below (made for a hero on the destination) is not run after it.
            var returnedHome = false;
            if (MapSmokeStages()?.Contains("follower-home") == true) { SendAreaMapFormerFollowerHome(); returnedHome = await RunFormerFollowerReturnSmokeAsync(); }
            // ARC-WORLD-038: on the destination (after its jump smoke), F8 loads the save's map again and stands the actor on
            // the saved cell.
            if (returnedHome) GD.Print("ARC-WORLD-038 native-smoke quickload SKIPPED (the follower-home return trip brought the hero back to the origin map)");
            else if (sameMapLoad is not null && !pending.SameMap && _areaSession is { } carried)
            {
                for (var i = 0; i < 3; i++) AreaSmokeFrame();
                var quickLoadScreens = _transitionLoads;
                QuickKey(Key.F8);
                if (_mapHandoff is null) throw new InvalidOperationException("AREA_MAP_QUICK_LOAD_NOT_STARTED " + _quickSaveStatus);
                // ARC-UI-1362: a load that opens another map shows the load screen (black with the clock) from the key until the map is there.
                if (_transitionLoads != quickLoadScreens + 1 || !_transitionScreen.Loading || _transitionScreen.Alpha < 1)
                    throw new InvalidOperationException($"AREA_MAP_QUICK_LOAD_SCREEN_NOT_SHOWN loads={_transitionLoads - quickLoadScreens} loading={_transitionScreen.Loading} alpha={_transitionScreen.Alpha}");
                await (_lastLoad ?? Task.CompletedTask);
                if (_transitionScreen.Covering || _transitionScreen.Loading)
                    throw new InvalidOperationException($"AREA_MAP_QUICK_LOAD_SCREEN_STAYED shade={_transitionScreen.Shade} loading={_transitionScreen.Loading}");
                // The saved cell in world cells: a window map (ARC-RENDER-024) loads again around the saved cell, on its own chart.
                if (!SameMapName(_readyMapName, from) || _worldActor.Session is not AreaGridSession back || back.Chart.ToWorld(back.State.CommittedCell) != map.Chart.ToWorld(near)
                    || _areaSession is null || ReferenceEquals(_areaSession, carried) || _areaSession.QueryActor().Map.RuntimeMap != map.RuntimeMap
                    || _areaSession.QueryActor().Cell.X != map.Chart.ToWorld(near).X || _areaSession.QueryActor().Cell.Y != map.Chart.ToWorld(near).Y)
                    throw new InvalidOperationException($"AREA_MAP_QUICK_LOAD_OTHER_MAP map={_readyMapName} status={_quickSaveStatus} use={_areaUseStatus}");
                // ARC-WORLD-037: a companion the follow smoke joined comes back with the save.
                if (_smokeCompanion is { } joined && _areaCompanions?.Companions.Any(c => c.Entity == joined) != true)
                    throw new InvalidOperationException("AREA_MAP_QUICK_LOAD_COMPANION_MISSING " + _areaCompanions?.Status());
                GD.Print("ARC-WORLD-038 native-smoke quickload PASS " + System.Text.Json.JsonSerializer.Serialize(new {
                    SameMap = sameMapLoad, OtherMap = new { From = pending.To.Name, To = from, Cell = map.Chart.ToWorld(near) }, Session = _areaSession.Version.Revision,
                    Companions = _areaCompanions?.Companions.Count ?? 0 }));
            }
            else GD.Print($"ARC-WORLD-038 native-smoke quickload {(sameMapLoad is null ? "NONE (no session)" : "SAME-MAP-ONLY " + System.Text.Json.JsonSerializer.Serialize(sameMapLoad))}");
        }
        finally
        {
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus;
            _worldFocused = focused; RestoreWorldTestTime(testTime);
            _saveLibraryForSelfTest = null; _quickKeys.Reset();
            if (quickDirectory is not null) try { System.IO.Directory.Delete(quickDirectory, recursive: true); } catch (System.IO.IOException) { }
        }
    }

    // ARC-DEV-204 (B16, SM13): a script's fade-and-teleport on the shown map (the flags 0x6: the fade-out and the fade-in), made from the transfer
    // just taken but to the map shown, so it is a relocation onto the arrival cell: the fade-out starts at the request and holds the change
    // for its 2 s (20 smoke frames), the screen is black when it runs, the fade-in takes 2 s more, and nothing else of the hero moves meanwhile.
    private void RunAreaTransitionFadeSmoke(AreaMapTransfer taken)
    {
        static void Require(bool value, string why) { if (value) return; GD.Print("ARC-DEV-204 fade smoke: FAIL " + why); throw new InvalidOperationException("ARC-DEV-204 fade smoke: " + why); }
        for (var i = 0; i < 3; i++) AreaSmokeFrame();
        var owner = _areaSession!; var grid = (AreaGridSession)_worldActor.Session!;
        var transfer = taken with { FromMap = taken.To.Runtime, Fade = new Arcanum.Scripting.Scr.ScrTeleportFade(0, InterfaceSoundIds[0], 1) };
        var soundsBefore = _transitionSoundsPlayed; var moviesBefore = _transitionMoviesSkipped;
        Require(transfer.SameMap && owner.QueryChangeOfPlace() is null && !_transitionScreen.Covering, "a clean start");
        Require(RequestMapChange(owner, transfer, grid), "the request was taken");
        Require(_transitionScreen.FadingOut && TransitionFadePending && AreaTransferPending, "the fade-out started and holds the change");
        Require(owner.QueryChangeOfPlace() is null, "the session has no request while the fade-out runs");
        var held = 0;
        while (TransitionFadePending && held < 40) { AreaSmokeFrame(); held++; }
        Require(!TransitionFadePending && held is >= 19 and <= 21, $"the change ran when the screen was black, after {held} frames (about 20)");
        Require(owner.QueryChangeOfPlace() is null && !owner.ChangeOfPlaceInProgress, "the change ran to its end");
        // The sound plays on the hero at its departure point after the fade-out (SN29); the movie is NOT READY and says so once.
        Require(_audio is null || _transitionSoundsPlayed == soundsBefore + 1, "the teleport sound played on the hero: " + _cueNotice);
        Require(_transitionMoviesSkipped == moviesBefore + 1, "the movie step was met once and not shown");
        Require(_transitionScreen.Shade == AreaTransitionShade.FadingIn, "the fade-in runs after the change: " + _transitionScreen.Shade);
        var fadeIn = 0;
        while (_transitionScreen.Covering && fadeIn < 40) { AreaSmokeFrame(); fadeIn++; }
        Require(!_transitionScreen.Covering && fadeIn is >= 19 and <= 21, $"the fade-in took {fadeIn} frames (about 20)");
        GD.Print($"ARC-DEV-204 native-smoke fade PASS held={held} fadeIn={fadeIn} sounds={_transitionSoundsPlayed} movies={_transitionMoviesSkipped}");
    }

    // ARC-DEV-204 (B16): one drawn frame of the load screen (black with the clock in the top-right corner) to ARC_AREA_LOAD_SCREEN_CAPTURE, when set
    // and the load is still going; the clock's frame number is printed with it.
    private async Task CaptureLoadScreenAsync()
    {
        var path = System.Environment.GetEnvironmentVariable("ARC_AREA_LOAD_SCREEN_CAPTURE");
        if (string.IsNullOrWhiteSpace(path) || !_transitionScreen.Loading) return;
        for (var frame = 0; frame < 2; frame++)
        {
            TickTransitionScreen(400);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        }
        if (!_transitionScreen.Loading) { GD.Print("ARC-DEV-204 load screen capture skipped: the load was over"); return; }
        using var image = GetViewport().GetTexture().GetImage();
        GD.Print($"ARC-DEV-204 load screen capture {(image.SavePng(path) == Error.Ok ? "saved" : "FAILED")} clockFrame={_transitionPanel?.ClockFrame} alpha={_transitionPanel?.VeilAlpha}");
    }

    // Map folder names compare without case: a destination spells its folder as the catalogue does, the command line as
    // the user typed it (ARC-RENDER-024: the main map, Arcanum1-024-fixed, comes back as arcanum1-024-fixed).
    private static bool SameMapName(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    // On the map shown, a jump point reachable from the actor: a ground click on its tile walks there, and entering it moves
    // the actor to the jump point's arrival.
    private async Task RunAreaMapJumpSmokeAsync()
    {
        if (_mapTransfers is not { } transfers || _worldActor.Session is not AreaGridSession session) return;
        var map = transfers.Map;
        var routes = new AreaRouteSource(map.Steps, map.Chart);
        var start = session.State.CommittedCell;
        var seen = new Dictionary<CellCoord, CellCoord> { [start] = start }; var queue = new Queue<CellCoord>([start]);
        CellCoord? goal = null;
        while (queue.TryDequeue(out var cell) && seen.Count < 50000)
        {
            if (cell != start && transfers.CellSite(map.Chart.ToWorld(cell)) is { Trigger: Arcanum.Data.Maps.MapTransitionTrigger.JumpPoint } jumpSite
                && transfers.Refusal(jumpSite) is null)
            { goal = cell; break; }
            foreach (var direction in Enum.GetValues<NeighborDirection>())
            {
                var next = RoutePlanner.Neighbor(cell, direction);
                if (seen.ContainsKey(next) || !routes.Contains(next) || routes.Assess(cell, direction) != RouteStepVerdict.Open) continue;
                seen.Add(next, cell); queue.Enqueue(next);
            }
        }
        if (goal is not { } jump) { GD.Print($"ARC-WORLD-031 native-smoke jump NONE map={_readyMapName} jump-cells={transfers.TriggerCells.Count}"); return; }
        // A fresh session on the smoke's test clock, a few open steps before the jump point on the found path (within the
        // click route's reach).
        var near = jump;
        for (var back = 0; back < 6 && seen[near] != near; back++) near = seen[near];
        AreaSmokePlace(map, near);
        session = (AreaGridSession)_worldActor.Session!;
        var site = transfers.CellSite(map.Chart.ToWorld(jump))!;
        if (WorldRoute(session) is not { } route) throw new InvalidOperationException("AREA_MAP_JUMP_NO_ROUTE");
        route.SetTarget(jump, WorldTime);
        var frames = 0;
        while (frames < 600 && _readyMapName is not null && _worldActor.Session is AreaGridSession walking
            && walking.Chart.ToWorld(walking.State.CommittedCell) != new AreaStepCell(site.Arrival.X, site.Arrival.Y)) { AreaSmokeFrame(); frames++; }
        if (_mapHandoff is not null) await (_lastLoad ?? Task.CompletedTask);
        if (_worldActor.Session is not AreaGridSession landed || landed.Chart.ToWorld(landed.State.CommittedCell) != new AreaStepCell(site.Arrival.X, site.Arrival.Y))
        {
            GD.Print($"ARC-WORLD-031 smoke detail jump goal={map.Chart.ToWorld(jump)} arrival={site.Arrival} frames={frames} at={(_worldActor.Session as AreaGridSession)?.State.CommittedCell} route={_worldRouteDiagnostic} status={_areaUseStatus}");
            throw new InvalidOperationException("AREA_MAP_JUMP_NOT_APPLIED");
        }
        GD.Print("ARC-WORLD-031 native-smoke jump PASS " + System.Text.Json.JsonSerializer.Serialize(new {
            Map = _readyMapName, From = map.Chart.ToWorld(jump), site.Arrival, site.DestinationCatalogue, Frames = frames }));
        // ARC-WORLD-037: a follower the follow smoke joined jumps with the PC.
        if (_smokeCompanion is not null)
        {
            for (var frame = 0; frame < 3; frame++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            }
            ReportAreaMapCarry(_readyMapName!, site.DestinationRuntime == map.RuntimeMap);
        }
    }

    // A cell reachable from the chart's start from which the use rule accepts a use of the trigger.
    private CellCoord? UsableCell(AreaMapRuntime map, AreaObjectKey trigger)
    {
        var usable = UsableFrom(trigger);
        var routes = new AreaRouteSource(map.Steps, map.Chart);
        var start = map.Chart.Spawn;
        var seen = new HashSet<CellCoord> { start }; var queue = new Queue<CellCoord>([start]);
        while (queue.TryDequeue(out var cell))
        {
            if (usable(cell)) return cell;
            foreach (var direction in Enum.GetValues<NeighborDirection>())
            {
                var next = RoutePlanner.Neighbor(cell, direction);
                if (seen.Contains(next) || !routes.Contains(next) || routes.Assess(cell, direction) != RouteStepVerdict.Open) continue;
                seen.Add(next); queue.Enqueue(next);
            }
        }
        return null;
    }
}
