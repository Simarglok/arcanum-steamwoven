using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-WORLD-009: the Crash Site cave and the way back in crash-site-area. A left click on the visible
// entrance or exit object is the original use action (research T3): it reaches here through the ground-click
// path (_UnhandledInput, so never through the HUD or palette) under the same focus, modal, gate and lifecycle
// guards; it is accepted within Chebyshev distance 2, queued, and applied once when the actor is settled.
// A reset or reload takes precedence over a queued transfer. The area scene, its step evidence and chart are
// swapped as a whole; the session records the actor on the destination map at the authored arrival.
// ARC-WORLD-017: the companions that follow the PC go with it onto the arrival cell in the same session step.
// Every other click is left to its existing handling.
public partial class TerrainViewerApp
{
    private protected AreaTransitionCoordinator? _areaTransitions;
    private protected GameSessionOwner? _areaSession;

    /// <summary>ARC-DEV-080 (GI6): the gameplay generator's seed for a session the player starts, taken from the clock as the original
    /// does at its start-up (<see cref="AreaRandomSeed"/>); an explicit test or smoke launch keeps seed 0, which its checks rely on.</summary>
    private ulong NewSessionSeed() => AreaRandomSeed.ForNewSession(SelfTestBootstrap || _nativeSmoke, DateTimeOffset.UtcNow);

    /// <summary>ARC-UI-1807: a session the player starts throws the first gambling roll as its first draw (the original's skill module init
    /// right after the clock seed); an explicit test or smoke launch keeps its generator untouched, as with the seed.</summary>
    private bool NewSessionThrowsGamblingRoll() => !(SelfTestBootstrap || _nativeSmoke);
    private protected AreaLoadResult? _exteriorArea;
    private protected AreaCaveLoad? _caveLoad;
    private protected string _areaUseStatus = "cave: not loaded";
    // A use clicked from too far: the click-to-move route walks within range first (the source use goal's
    // move-near step), then the same use is requested once on arrival.
    // ARC-DEV-174: the use goal 38's last node asked for the use of this object; applied at the frame's next safe point (ProcessUsePending).
    private AreaObjectKey? _useOpenPending;

    private protected bool InCave => _readyArea is not null && _caveLoad is not null && ReferenceEquals(_readyArea, _caveLoad.Area);

    // ARC-SCRIPT-006: the area's game session exists with or without the cave; dialogs keep their consequences in it.
    // Its clock profile comes from the area lighting source, or for a map drawn unlit from the module's start clock alone
    // (ARC-WORLD-057; the module id is the snapshot's module input, as the lighting source's). A synthetic self-test
    // publication has no lighting and gets an invented synthetic profile instead (never used for original data).
    private void StartAreaTransitions(TerrainViewerArguments arguments, TerrainLoadResult result)
    {
        // ARC-DEV-372: the steps of the session's start print as transitions.NAME next to the publication's own laps.
        using var lap = PerfProbe.Lap("transitions");
        lap.Step("stop");
        StopAreaTransitions();
        _exteriorArea = result.Area;
        if (result.Area is not { } area) return;
        lap.Step("companion-templates");
        // ARC-RENDER-017: a whole interior (--area-map) has its own chart and none of the Crash Site roster.
        var mapMode = arguments.AreaMapName is not null;
        // ARC-WORLD-017: the roster companions are exterior NPCs; their T0 bodies can stand on any loaded map.
        _companionTemplates = mapMode ? MapCompanionTemplates(arguments, area) : AreaCompanionTemplate.From(AreaConversationHost.FindSpeakers(area.Snapshot), area.Plan, area.Snapshot.Visuals,
            AreaChart.Exterior, new(area.Snapshot.RuntimeMap));
        lap.Step("clock");
        var moduleSha = area.Lighting?.Source.ModuleSha256 ?? area.Snapshot.Inputs.Single(input => input.Key.Role == AreaSourceRole.Module).Sha256;
        // ARC-WORLD-057: an unlit map's session starts from the module's clock alone.
        ProfileBinding? clock = area.Lighting is { } lighting
            ? AreaAmbientDriver.ClockProfile(lighting.Source)
            : result.UnlitSessionStartup is { } startup ? AreaAmbientDriver.ClockProfile(moduleSha, startup)
            : SelfTestBootstrap ? new(1, AreaAmbientDriver.ClockPolicy, AreaAmbientDriver.ClockSourceRevision, moduleSha, moduleSha, 1885, 15) : null;
        // ARC-WORLD-031: a map reached by a transfer keeps the game session it carried.
        var carried = mapMode ? AdoptHandoffSession(arguments) : null;
        if (carried is null && clock is null)
        {
            if (mapMode) StartMapTransfers(arguments, result);
            _areaUseStatus = mapMode ? $"map {arguments.AreaMapName}: drawn unlit ({area.UnlitReason}), no session clock ({result.UnlitSessionStartupFailure}); " + _areaUseStatus
                : "cave: not loaded (no session clock)";
            return;
        }
        // A map the map list does not name has no runtime number, hence no session (and no dialogs, transfers or saves); ARC-RENDER-027
        // found the session refusing it (AREA_SESSION_InvalidActor) since unlit maps get a clock (ARC-WORLD-057).
        if (carried is null && mapMode && area.Snapshot.RuntimeMap < 1)
        {
            StartMapTransfers(arguments, result);
            _areaUseStatus = $"map {arguments.AreaMapName}: not in the map list (no runtime number), no session; " + _areaUseStatus;
            return;
        }
        // ARC-UI-036: a carried new character's kit tables come from the session's own kit (the load read the generic start again).
        var heroTables = carried is null ? result.Hero : SessionKitTables(result.Hero, carried);
        _areaEffectRules = heroTables?.Effects;
        _areaKitHealing = heroTables?.KitHealing;
        _areaKitLockpicks = heroTables?.KitLockpicks;
        _areaKitDurability = heroTables?.KitDurability;
        _areaKitWear = heroTables?.KitWear;
        _areaKitGridMove = heroTables?.KitGridMove;
        _areaKitArt = heroTables?.KitArt;
        _areaKitMissileArt = heroTables?.KitMissileArt;
        _areaKitThrowWeight = heroTables?.KitThrowWeight;
        _areaKitItemSpells = heroTables?.KitItemSpells;
        _areaKitUse = heroTables?.KitUse;
        if (carried is not null) { _areaSession = carried; AttachAreaEncumbranceEffect(); AttachAreaDyingScript(); AttachAreaHeroGround(); SyncTurnBasedSetting(carried); }
        else
        {
            // The game-generated object file carries an empty module GUID here, so the session's module id is
            // project-defined: the first 16 bytes of the authenticated module SHA-256. The world id is this session's.
            var header = Convert.FromHexString(moduleSha)[..16];
            // ARC-WORLD-044: the module's reputation table, read through the game folder's content stack.
            lap.Step("reputations");
            var reputations = AreaReputations.Load(arguments.ModulePath);
            lap.Step("session");
            GD.Print($"ARC-WORLD-044 reputations status={reputations.Status} detail={reputations.Detail}");
            var created = AreaTransitionCoordinator.CreateSession(clock!.Value, Guid.NewGuid(), new Guid(header), area.Plan.Chart.ToWorld(area.Plan.Chart.Spawn), area.Snapshot.RuntimeMap,
                result.Hero, reputations.Catalog, NewSessionSeed(), NewSessionThrowsGamblingRoll());
            _areaSession = created.Owner ?? throw new InvalidOperationException("AREA_SESSION_" + created.Failure);
            AttachAreaEncumbranceEffect();
            AttachAreaDyingScript(); AttachAreaHeroGround();
            ApplySessionSettings(_areaSession);
            // ARC-UI-011: the main menu's new game makes its session the same way, with the hero the player picks.
            _newGameRecipe = new(clock!.Value, new Guid(header), area.Plan.Chart.ToWorld(area.Plan.Chart.Spawn), area.Snapshot.RuntimeMap, reputations.Catalog);
        }
        // ARC-DEV-099: a session built here, or carried from the map before, answers the prototypes' script arrays for the items it creates.
        lap.Step("prototype-scripts");
        AttachAreaPrototypeScripts(_areaSession!);
        lap.Step("inventory");
        BindAreaInventory(arguments, result, keepLeft: carried is not null && _mapHandoff is { Kind: not MapHandoffKind.QuickLoad });
        // ARC-DEV-368 (O3): the hero's body reads on a worker while the rest of the publication binds its hosts.
        PrefetchHeroBody();
        // ARC-UI-055: the inventory art sizes read the seeds' rows, so they are attached once the seeds are.
        lap.Step("item-art-sizes");
        AttachAreaItemArtSizes();
        lap.Step("sound");
        // ARC-UI-041: the map opens: its default music and ambient pair plays. ARC-WORLD-038: a session a quick load (or its
        // fallback) brings keeps the sound state it holds, as a same-map quick load does.
        if (_mapHandoff is { Kind: MapHandoffKind.Stream } && ReferenceEquals(carried, _areaSession) && _schemePlayer is not null) KeepAreaSoundAcrossWindowMove();
        else if (_mapHandoff is { Kind: MapHandoffKind.QuickLoad or MapHandoffKind.Stream } && ReferenceEquals(carried, _areaSession)) RebindAreaSound();
        else EnterAreaMapSound(area.Snapshot.CatalogueMap);
        lap.Step("transfers");
        if (mapMode)
        {
            StartMapTransfers(arguments, result);
            if (area.UnlitLightsReason is { } lights) _areaUseStatus += $"; stationary lights not drawn ({lights})";
            return;
        }
        if (result.Cave is not { } cave) { _areaUseStatus = "cave: not loaded (no --area-cave-mobile)"; return; }
        // The cave draws a visiting companion from its own frame repository: the companions' T0 frames are added once.
        _caveLoad = _companionTemplates.Count == 0 ? cave
            : cave with { Area = cave.Area with { Frames = AreaCompanionTemplate.Frames(cave.Area.Frames, _companionTemplates, area.Frames) } };
        _areaTransitions = new([new(result.Area.Snapshot, result.AreaStepSnapshot!, AreaChart.Exterior), new(_caveLoad.Area.Snapshot, cave.Steps, cave.Chart)],
            area.Snapshot.RuntimeMap, _areaSession);
        _areaUseStatus = "cave: click the entrance within 2 cells";
        GD.Print("ARC-WORLD-009 transition-ready " + System.Text.Json.JsonSerializer.Serialize(new {
            Maps = _areaTransitions.Maps, Endpoints = _areaTransitions.Triggers().Select(t => t.Endpoint).ToArray(), CaveWalls = cave.Steps.WallEdges }));
    }

    private void StopAreaTransitions()
    {
        EndSheet(); _sheetStatus = null;
        EndLogbook(); _logbookStatus = null;
        EndSchematics(); _schematicsStatus = null; _schematicScriptOpen = null;
        EndBarter(); EndItemService(); _serviceStatus = null; _servicePending = null; _barterStatus = null; _barterPending = null; _npcSheetPending = null; _identifySheetPending = null;
        EndReading(); _readingStatus = null; _readingScriptOpen = null;
        _restDark = false; _restFade.Reset(); EndSleep(); _sleepStatus = null; _sleepPanel?.SetFade(0);
        EndWorldMap(); _worldMapStatus = null;
        EndMainMenuForTeardown();
        EndSaveList();
        UnbindAreaInventory();
        UnbindAreaCompanions();
        // A session a map transfer carries outlives the scene it leaves (ARC-WORLD-031).
        if (!ReferenceEquals(_areaSession, _mapHandoff?.Session) && !ReferenceEquals(_areaSession, _mapHandoff?.Previous))
        {
            // ARC-UI-046: a session that ends takes its level-up messages with it.
            EndLevelMessages(_areaSession);
            _areaSession?.Dispose();
        }
        _newGameRecipe = null; _heroBodyPrefetch = null;
        _areaTransitions = null; _areaSession = null; _useOpenPending = null; _useTargets.Clear(); _mapTransfers = null; _mapEntered.Clear(); _useScriptHost = null;
        _exteriorArea = null; _caveLoad = null; _areaUseStatus = "cave: not loaded"; _companionTemplates = [];
        // ARC-RENDER-3129: a window move under the same session (the swap callback, `_streamSwapActive`) is no map change; the song and the sector it follows go on (KeepAreaSoundAcrossWindowMove).
        if (!_streamSwapActive || _schemePlayer is null)
        {
            StopAllSounds(); _schemePlayer = null; _schemeVoices.Clear(); _combatStinger = _combatLoop = null; _soundSector = null;
            StopPositionalSound();
        }
        _tileArt = null; // the scene's terrain must not outlive it (reload retention check)
    }

    /// <summary>A guarded left press (see <c>WorldRouteClick</c>) on a trigger sprite: the hero's use goal 38 (ARC-DEV-174, <see cref="StartUseClick"/>).
    /// Returns true when the click was a use.</summary>
    private bool TryAreaUse(Vector2 screen, bool shift = false)
    {
        if (_mapTransfers is not null) return TryAreaMapUse(screen, shift);
        if (_areaTransitions is null || _readyArea is null || _worldActor.Session is not AreaGridSession) return false;
        var hit = AreaTriggerAt(screen);
        if (hit is null) return false;
        CancelTalkApproach("a use click replaced it"); CancelInventoryApproach("a use click replaced it");
        return StartUseClick(hit.Value, shift);
    }

    /// <summary>The trigger object that is the frontmost pickable object under the screen point, if any (ARC-UI-005 pick).</summary>
    private protected AreaObjectKey? AreaTriggerAt(Vector2 screen)
    {
        if ((_areaTransitions is null && _mapTransfers is null) || AreaObjectAtScreen(screen) is not { } hit) return null;
        return IsAreaTrigger(hit) ? hit : null;
    }

    /// <summary>A standable cell within use range of the trigger, nearest the actor: admitted, and entered Open from
    /// some neighbour over the same step evidence the route and the session use.</summary>
    private CellCoord? UseApproach(AreaGridSession session, AreaObjectKey trigger)
    {
        var target = _areaTransitions!.Current.Snapshot.Objects.Single(o => o.Key == trigger);
        return ApproachCell(session, target.WorldX!.Value, target.WorldY!.Value, AreaTransitionCoordinator.UseRange);
    }

    /// <summary>A reachable, minimum-cost cell within <paramref name="range"/> of a world cell, shared by walk-to-use,
    /// pickup/loot and other object approaches.</summary>
    private protected CellCoord? ApproachCell(AreaGridSession session, long worldX, long worldY, int range, Func<CellCoord, bool>? accept = null)
        => Arcanum.World.HeroAdapter.ApproachCell(session, RouteSourceFor(session), _areaSession?.Rules.Navigation.FarClickDoesNotMove != true, worldX, worldY, range, accept);

    /// <summary>The hero's use goal ends (a quick load, a downed hero, the stick, a reset, a round's start): the run is killed and its walk stops; a use still asked for is dropped.</summary>
    private void CancelAreaUseApproach(string why)
    {
        var ended = ShownHeroRunsHost?.EndUse(why) == true;
        if (_useOpenPending is null && !ended) return;
        _useOpenPending = null; _areaUseStatus = "walk to use cancelled: " + why;
    }

    /// <summary>Applies a pending transfer once the actor is settled; a walk-to-use asks for its use on arrival.
    /// A reset or reload in progress drops both first. Returns true when the map changed.</summary>
    private bool ProcessAreaTransition()
    {
        if (_mapTransfers is not null || _mapHandoff is not null) return ProcessAreaMapTransfer();
        if (_areaTransitions is null) return false;
        if (_worldLifecycleSession is not null || _worldResetPending || _worldReloadPending)
        {
            CancelAreaUseApproach("reset/reload"); CancelTalkApproach("reset/reload"); CancelInventoryApproach("reset/reload"); CancelAreaAttack("reset/reload");
            if (_areaTransitions.Cancel() is { } dropped)
            {
                _areaUseStatus = $"transfer to map {dropped.ToMap} cancelled by reset/reload";
                GD.Print("ARC-WORLD-009 transition cancelled by lifecycle to=" + dropped.ToMap);
                RefreshAreaStatus();
            }
            return false;
        }
        // A queued transfer waits while the palette is open.
        if (_areaTransitions.Pending is null || WorldModal || _worldActor.Session is not AreaGridSession session || session.State.Phase != MovementPhase.Settled) return false;
        // ARC-WORLD-017 (research C15, V4): every following companion goes with the PC onto the arrival cell, every other
        // one stays where it stands; one atomic session step with the PC's placement. ARC-DEV-113 (MIG11 S2): the step is the payload
        // of the session's change of place, requested here (an endpoint's use is its script's teleport, flags 0, ledger TR1) and run by
        // this frame's ping.
        var pending = _areaTransitions.Pending!;
        var owner = _areaSession!;
        var submitted = owner.RequestHeroChangeOfPlace(Arcanum.Simulation.ChangeOfPlace.ChangeOfPlaceCaller.Script, pending.ToMap,
            new(checked((int)pending.Arrival.X), checked((int)pending.Arrival.Y)), Arcanum.Simulation.ChangeOfPlace.ChangeOfPlaceFlags.None, 0,
            map => _areaTransitions.Maps.Contains(map));
        var host = new CaveChangeHost(this, session);
        var run = submitted.Accepted ? owner.ProcessChangeOfPlace(host) : null;
        if (run is not null) LogChangeOfPlace(run);
        if (run?.Status != ChangeOfPlaceRunStatus.Completed)
        {
            // The session refused the step (nothing applied): the PC stays on this map and may use the endpoint again.
            _areaTransitions.Cancel();
            var why = run is null ? $"{submitted.Status} {submitted.Failure}" : run.Failure.ToString();
            _areaUseStatus = $"transfer to map {pending.ToMap} refused by the session ({why})";
            GD.Print("ARC-WORLD-017 transfer refused " + why);
            RefreshAreaStatus();
            return false;
        }
        var transition = pending;
        // ARC-COMBAT-004: the source's teleport leaves combat mode.
        LeaveCombatModeForMapChange();
        LeaveFollowersCombatMode(host.MoveList);
        // ARC-DEV-351: the Crash Site pair is no map mode (no tile script runs for anyone there), but the open of the arrival map still takes the carried followers' marks off.
        owner.TakeTeleportedMarks(owner.Version, new(transition.ToMap));
        if (host.Carried is { } carried)
            GD.Print("ARC-WORLD-017 companions carried " + System.Text.Json.JsonSerializer.Serialize(new {
                transition.FromMap, transition.ToMap, transition.Arrival, Carried = carried.Select(c => c.Speaker.ScriptId).ToArray(),
                Stayed = _areaCompanions!.Companions.Except(carried).Select(c => c.Speaker.ScriptId).ToArray() }));
        var target = _areaTransitions.Current;
        var area = transition.ToMap == _caveLoad!.Area.Snapshot.RuntimeMap ? _caveLoad.Area : _exteriorArea!;
        _readyArea = area;
        ConfigureAreaActor(target, transition.ArrivalChartCell, session.State.Facing);
        _camera!.SetAreaPlan(area.Plan, WorldViewport, window: false); // the pinned Crash Site and cave (not map mode)
        RebindAreaMapAmbient();
        EnterAreaMapSound(area.Snapshot.CatalogueMap);
        // The camera centres on the arrival first, then the scene is published at that view.
        _worldFitView = false; _camera.ResetWorld(WorldAnchor, WorldViewport, _worldPreferredZoom);
        PublishWorldSelection();
        _areaUseStatus = InCave ? "in the cave: click the exit within 2 cells to return" : "back outside at the authored return cell";
        var placed = _areaSession!.QueryActor();
        GD.Print("ARC-WORLD-009 transition " + System.Text.Json.JsonSerializer.Serialize(new {
            transition.FromMap, transition.ToMap, transition.Arrival, Chart = transition.ArrivalChartCell,
            Session = new { Map = placed.Map.RuntimeMap, placed.Cell, Revision = _areaSession.Version.Revision } }));
        RefreshAreaStatus();
        return true;
    }

    // A new authoritative session on the map's chart; input observation restarts with it (a queue never
    // observes a retired session) and the safety gate waits for a neutral frame.
    private protected void ConfigureAreaActor(AreaMapRuntime map, CellCoord start, NeighborDirection facing)
    {
        _worldActor.Configure(map.Steps, WorldTime, chart: map.Chart, start: start, facing: facing);
        _worldGridInput = new(); _worldGate.Close();
        BindAreaCompanions();
        // ARC-DEV-150: a new grid actor stands somewhere at once; the session learns it now, not with the next advance.
        WriteHeroLocation(_worldActor.Session!);
    }

    private string AreaTransitionStatus()
    {
        if (_areaTransitions is null)
            return _areaSession?.QueryActor() is { } actor && _readyMapName is not null
                ? $" | session actor map {actor.Map.RuntimeMap} cell ({actor.Cell.X},{actor.Cell.Y}) rev {_areaSession.Version.Revision} | {_areaUseStatus}"
                : " | " + _areaUseStatus;
        var placed = _areaSession!.QueryActor();
        return $" | map {(InCave ? "Crash Site cave (5078/79)" : "Crash Site exterior (5000/1)")} | session actor map {placed.Map.RuntimeMap} cell ({placed.Cell.X},{placed.Cell.Y}) rev {_areaSession.Version.Revision} | {_areaUseStatus}";
    }

    // Native observation (ARC-WORLD-009): stand within use range of each trigger, click an opaque pixel of its
    // sprite through the production ground-click seam (_UnhandledInput and its guards), let the frames apply the
    // transfer, and observe the other map drawn. Frames run on simulated focus and test time, as the route matrix does.
    private protected int _areaSmokeTime;
}
