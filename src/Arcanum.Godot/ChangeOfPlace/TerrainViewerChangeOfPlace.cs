using Arcanum.Session;
using Arcanum.Simulation.ChangeOfPlace;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-113 (MIG11 slice S2, TM12): the hero's transfers are the session's change of place. A transfer the viewer queued (a jump
// point, a tile or sector script's teleport, a use, the Crash Site cave's endpoints) becomes the session's request once the actor is
// settled, and the same frame's ping (ProcessChangeOfPlace; MIG12 moves it into the frame step) runs its plan: the session advances the
// clock, builds the move list and writes the payload, and the hosts below carry out the viewer's part of each step. The viewer draws no
// fade, plays no transfer sound or movie and has no pre-cache, wall-check or magic-and-technology AI table to reset: those steps answer
// yes and do nothing (FR-WORLD-015). Another map of map mode is readied by loading its scene, so the change waits for the arrival
// (ResumeMapChange) and writes none of its payload when the load fails (GI7; a fade-and-teleport's clock advance on the old map
// stays, as in the original, and the companions' places recorded on leaving stay recorded).
public partial class TerrainViewerApp
{
    // A settled map-mode transfer: the session's request, then this frame's ping. True when the actor moved or a load started.
    private protected bool RequestMapChange(GameSessionOwner owner, AreaMapTransfer transfer, AreaGridSession grid)
    {
        // ARC-DEV-204 (B16, CP1): a request with the fade-out flag starts the fade at once, and the original's fade blocks, so the change
        // itself (the request and its ping) waits for the black screen; nothing else of the hero's moves meanwhile (AreaTransferPending).
        if ((AreaChangeOfPlace.Flags(transfer.Fade).Flags & ChangeOfPlaceFlags.FadeOut) != 0)
        {
            _transitionScreen.BeginFadeOut();
            DrawTransitionScreen();
            _fadingOwner = ObjectMark.Of(owner); _fadingGrid = grid;
            _fadingChange = () => SubmitMapChange(owner, transfer, grid);
            return true;
        }
        return SubmitMapChange(owner, transfer, grid);
    }

    // The request of a settled map-mode transfer and this frame's ping (after the fade-out, when it has one).
    private bool SubmitMapChange(GameSessionOwner owner, AreaMapTransfer transfer, AreaGridSession grid)
    {
        if (transfer.BeyondWindow) return SubmitBeyondWindow(owner, transfer, grid);
        var interfaceClosed = false;
        var result = AreaMapChange.Submit(owner, transfer, _worldActor.StandingDirection, map => _mapTransfers?.Destinations.ContainsKey(map) == true,
            MapLive((request, destination, moveList) =>
            {
                if (!interfaceClosed) { interfaceClosed = true; AfterScriptTeleportAccepted(transfer); }
                BeginMapLoadTransfer(transfer, grid, moveList); return ChangeOfPlaceReadiness.Pending;
            }, transfer.Fade),
            effects => { if ((effects & ChangeOfPlaceRequestEffects.BlankScreen) != 0) { _transitionScreen.Blank(); DrawTransitionScreen(); } }, LogChangeOfPlace);
        if (result.Status == AreaMapChange.SubmitStatus.Refused) return RefuseMapChange(transfer, result.Refusal!);
        if (result.Status == AreaMapChange.SubmitStatus.Awaiting) return true;
        if (!interfaceClosed) AfterScriptTeleportAccepted(transfer);
        MoveOnThisMap(transfer, grid, result.Travelled);
        // The ping gives the draw back after the change (CP2); a fade-in goes on.
        ReleaseTransition();
        return true;
    }

    /// <summary>
    /// ARC-SCRIPT-3633 (ledger IV59-IV63): the interface's part of a script's hero teleport, run once the session accepted the request (a refusal leaves every window as it was) and, with a fade-out, once the screen is black: the
    /// original's preparation closes the windows there (0x4D3E20 → 0x4601D0), after the fade that blocks. Before the old host, session and companions are replaced by the load.
    /// Every change of place of the hero, a jump point's and a door's too, puts the item on the game cursor back (0x4D3D60; ARC-UI-6493).
    /// </summary>
    private void AfterScriptTeleportAccepted(AreaMapTransfer transfer)
    {
        PutBackGameCursorItem("the hero was teleported");
        if (!transfer.ByTalkScript) return;
        LeaveInterfaceForHeroTeleport(transfer.SameMap && !transfer.BeyondWindow);
        NoteTeleportUnderSaveList();
    }

    // A teleport to a place of this map outside the shown window goes as a landing does: the session writes the hero there, then the window around him loads and stands him and the followers. The windows close, as the scene under them is replaced.
    private bool SubmitBeyondWindow(GameSessionOwner owner, AreaMapTransfer transfer, AreaGridSession grid)
    {
        var landed = AreaMapChange.Land(owner, transfer, _worldActor.StandingDirection, MapLive(fade: transfer.Fade),
            effects => { if ((effects & ChangeOfPlaceRequestEffects.BlankScreen) != 0) { _transitionScreen.Blank(); DrawTransitionScreen(); } }, LogChangeOfPlace);
        if (landed.Status != AreaMapChange.SubmitStatus.Completed) return RefuseMapChange(transfer, landed.Refusal ?? landed.Status.ToString());
        AfterScriptTeleportAccepted(transfer);
        if (transfer.ByTalkScript) CarryMenuSurfacesAcrossLoad();
        var origin = _arguments!;
        BeginLandingLoad(grid, origin, origin with { AreaMapArrival = new(transfer.Arrival.X, transfer.Arrival.Y), AreaMapSector = null }, _readyMapName!, landed.Leaving, changeOfPlace: false, bodyless: landed.Bodyless, travelled: landed.Travelled);
        return true;
    }

    /// <summary>
    /// ARC-DEV-115 (MIG11 slice S4, RL24, RL29, ledger WT12): the world-map landing is the session's change of place for the start map: the
    /// request is the hero's (caller <see cref="ChangeOfPlaceCaller.WorldMapLanding"/>, blank-screen flag alone), pinged in this frame.
    /// The viewer opens the start map by loading its scene around the landing, as before; the session's part is the move list and the
    /// payload. On the start map (<paramref name="sameMap"/>) the plan is a relocation: the session writes the hero on the landing cell (the
    /// original places it without a passability check, W9) and the followers' wait orders, then the window loads around the landing and
    /// stands the actor and the followers on the cell it admits, as a window move does (CD8's rule; a failed load puts the hero back on its
    /// origin cell and leaves the followers where they were). On another map (a debug teleport) the plan writes the travellers there: the
    /// scene load is the destination readied (CD6) and the arrival resumes the change, as a jump point's does. The sector cache the original
    /// empties before the request (RL24) is not here: the viewer opens none (K1 §3.3), so there is nothing to empty; the session's cache
    /// is emptied by the first host that opens one. The blanking, the pre-cache and the other presentation are NOT READY (B16).
    /// </summary>
    private void RequestWorldMapLanding(GameSessionOwner owner, AreaGridSession grid, TerrainViewerArguments origin, TerrainViewerArguments next,
        string target, int startRuntime, CellCoord landing, bool sameMap, ChangeOfPlaceCaller caller = ChangeOfPlaceCaller.WorldMapLanding,
        ChangeOfPlaceFlags flags = AreaChangeOfPlace.LandingFlags, bool keepCombatMode = false)
    {
        // ARC-MAGIC-038 (CP10, ledger TP4): the area portal is a teleport spell's request (flags 0x120: no wait orders, blank screen), the world map's landing the blank screen alone.
        // ARC-DEV-4527: the request, the ping and the followers' split are Arcanum.World's AreaMapChange.Land (the quest kit lands by the same call).
        var landed = AreaMapChange.Land(owner, caller, flags, startRuntime, landing, _worldActor.StandingDirection, MapLive(), keepCombatMode ? _ => { } : LeaveFollowersCombatMode,
            effects =>
            {
                // ARC-DEV-204 (B16, CP1): the landing's request blanks the screen at once; the ping or the load's end gives the draw back.
                if ((effects & ChangeOfPlaceRequestEffects.BlankScreen) != 0) { _transitionScreen.Blank(); DrawTransitionScreen(); }
                GD.Print("ARC-DEV-115 landing request " + System.Text.Json.JsonSerializer.Serialize(new { To = startRuntime, Cell = new { landing.X, landing.Y }, Effects = effects.ToString(), SameMap = sameMap }));
            },
            LogChangeOfPlace,
            (leaving, bodyless) =>
            {
                BeginLandingLoad(grid, origin, next, target, leaving, changeOfPlace: true, bodyless: bodyless);
                return ChangeOfPlaceReadiness.Pending;
            });
        if (landed.Status == AreaMapChange.SubmitStatus.Refused) { RefuseLanding(landed.Refusal!); return; }
        if (landed.Status == AreaMapChange.SubmitStatus.Awaiting) return;
        // The start map is the map shown: the session wrote the landing; the window loads around it (the viewer's stand-up, CD8).
        BeginLandingLoad(grid, origin, next, target, landed.Leaving, changeOfPlace: false, bodyless: landed.Bodyless, travelled: landed.Travelled);
    }

    /// <summary>
    /// ARC-DEV-116 (MIG11 slice S5, RL21, FM10, ledger WS6): the ping of an NPC's change of place. ARC-DEV-124 (MIG12 S5): it is the frame step's
    /// <c>placePing</c> (<see cref="PingNpcChangeOfPlace"/>), the first thing of each frame (TM12), so the request a tick or a goal step made in the
    /// last frame is carried out on the frame after the request, as the original's teleport ping does, outside any pass. The host first makes the next
    /// request it holds (Steamwoven; <see cref="AreaAiHost.FlushHomecomings"/>); a pending request that is not the hero's runs through
    /// <see cref="HomecomingHost"/>: a former follower on a map that is not its teleport map is moved there (its placement edits, the away change, its
    /// events and links through the session's mover payload) and leaves the shown scene when the group is bound again.
    /// </summary>
    private void PingNpcChangeOfPlace()
    {
        // Not while a transfer is in flight (the frames of a transfer are its own, as ProcessAreaAi's were).
        if (!AreaTransferPending && AreaAiHostNow() is { } host) ProcessNpcChangeOfPlace(host);
    }

    private protected void ProcessNpcChangeOfPlace(AreaAiHost host)
    {
        // A script may send the critter it made to another map in the same run: it gets its goods first (ARC-WORLD-6874).
        if (host.NpcChangeOfPlaceWaits) TakeCreatedInventories(host.Session, now: true);
        // ARC-DEV-4418: the decision is Arcanum.World's AreaMapChange.ProcessNpc (the quest kit pings the same); the viewer binds the group and refreshes after it.
        var change = AreaMapChange.ProcessNpc(MapLive(), host, MapListedNow, LogChangeOfPlace);
        var request = change.Request;
        switch (change.Kind)
        {
            case AreaMapChange.NpcChangeKind.NotDone:
                GD.Print($"ARC-DEV-116 homecoming of {request!.Entity} not done: {change.Run!.Status} {change.Run.Failure} at {change.Run.StoppedAt}");
                return;
            case AreaMapChange.NpcChangeKind.DepartedByScript:
                GD.Print($"ARC-WORLD-2039 script-teleport-departed npc={request!.Entity} map={request.DestinationMap} cell={request.Destination.X},{request.Destination.Y}");
                // The windows first: a visiting companion's dialog is named through the group the rebind drops it from.
                CloseWindowsOfDeparted(change.Departed ?? [request.Entity]);
                if (change.GroupBody) BindAreaCompanions();
                RefreshAreaStatus();
                return;
            case AreaMapChange.NpcChangeKind.PlacedByScript:
                GD.Print($"ARC-WORLD-1837 script-teleport-done npc={request!.Entity} cell={request.Destination.X},{request.Destination.Y} placed={change.Placed}");
                if (change.LeftWindow) RebindAreaCompanions("a companion was sent out of the window");
                RefreshAreaStatus();
                return;
            case AreaMapChange.NpcChangeKind.Homecoming:
                GD.Print($"ARC-DEV-116 homecoming of {request!.Entity} to map {request.DestinationMap} cell {request.Destination.X},{request.Destination.Y}");
                BindAreaCompanions();
                RefreshAreaStatus();
                return;
        }
    }

    /// <summary>
    /// ARC-SCRIPT-3631 (ledger IV60, IV62): an NPC a script moved to another map alone leaves the windows it is a party of: the inventory family (its own list, a loot or steal window of it, its barter and item-service window),
    /// then the dialog it speaks in (<see cref="AreaNpcDepartureInterface"/>). The Fate window and the other windows stay.
    /// </summary>
    private protected void CloseWindowsOfDeparted(IReadOnlyCollection<string> departed)
    {
        var open = new NpcDeparturePartiesOpen(
            InventoryOpen ? _inventoryPanel?.Holder : null,
            BarterOpen ? _barter?.Merchant.Entity : null,
            ItemServiceOpen ? _itemService?.Merchant.Entity : null,
            ConversationOpen && _conversationSpeaker is { } speaker ? TalkTargetOf(speaker) : null);
        var closing = AreaNpcDepartureInterface.Closing(departed, open);
        if (closing.Count == 0) return;
        var had = StackText();
        foreach (var surface in closing) CloseForHeroTeleport(surface);
        GD.Print($"ARC-SCRIPT-3631 an NPC left the map alone and closed the windows it is a party of (stack {had} -> {StackText()})");
    }

    // Whether the viewer can name a map: the shown one, a map of the transfer table (map mode) or one of the Crash Site's pair.
    private bool MapListedNow(int map) =>
        map == CurrentAreaMap || _mapTransfers?.Destinations.ContainsKey(map) == true || _areaTransitions?.Maps.Contains(map) == true;

    private void RefuseLanding(string why)
    {
        ClearTransition();
        _worldMapStatus = $"landing refused by the session ({why})";
        GD.Print("ARC-DEV-115 landing refused " + why);
        _sound.ResumeAfterRefusedLanding();
        RefreshAreaStatus();
    }

    // The load of the start map around the landing. With changeOfPlace the session's change waits for it (the arrival resumes it,
    // ResumeMapChange); without, the change already ran on this map and the load stands the actor on the cell the window admits.
    private void BeginLandingLoad(AreaGridSession grid, TerrainViewerArguments origin, TerrainViewerArguments next, string target,
        IReadOnlyList<(AreaCompanionTemplate Template, NeighborDirection Facing)>? companions, bool changeOfPlace, IReadOnlyList<AreaBodylessFollower>? bodyless = null,
        IReadOnlyList<string>? travelled = null)
    {
        // A change that has run began its fade-in; the load blacks the screen again, and the fade-in goes when the window is there.
        var fadesIn = !changeOfPlace && _transitionScreen.FadingIn;
        PutBackGameCursorItem("the hero was teleported"); // the area portal opens no window that would have done it
        BeginTransitionLoad();
        _mapHandoff = new(_areaSession, CurrentAreaMap, target, _worldActor.StandingDirection, origin, grid.Chart.ToWorld(grid.State.CommittedCell), target,
            Companions: companions, MoveList: null, ChangeOfPlace: changeOfPlace, WithinMap: !changeOfPlace, Bodyless: bodyless, Travelled: travelled, FadesIn: fadesIn);
        _lastLoad = LoadTransferAsync(next);
    }

    private bool RefuseMapChange(AreaMapTransfer transfer, string why)
    {
        ClearTransition();
        _areaUseStatus = $"transfer to '{transfer.To.Name}' refused by the session ({why})";
        GD.Print("ARC-DEV-113 change of place refused " + why);
        RefreshAreaStatus();
        return false;
    }

    private static void LogChangeOfPlace(ChangeOfPlaceRun run) =>
        GD.Print("ARC-DEV-113 change of place " + System.Text.Json.JsonSerializer.Serialize(new {
            Status = run.Status.ToString(), Caller = run.Request?.Caller.ToString(), To = run.Request?.DestinationMap, Flags = run.Request?.Flags.ToString(),
            Steps = run.Ran.Select(step => step.ToString()).ToArray(), StoppedAt = run.StoppedAt?.ToString(), Failure = run.Failure.ToString(), run.RestoreDraw }));

    // ARC-DEV-4418: the resume, the arrival placement and the leaving companions are Arcanum.World's AreaMapChange (the kit calls the same).
    private GameSessionMutationResult? ResumeMapChange(GameSessionOwner session, MapTransferHandoff handoff, SessionMapId here, CellCoord cell) =>
        AreaMapChange.ResumeMapChange(MapLive(), session, handoff.Carry, here, cell, LogChangeOfPlace);

    private static GameSessionMutationResult PlaceArrival(GameSessionOwner session, MapTransferHandoff handoff, SessionMapId here, CellCoord cell) =>
        AreaMapChange.PlaceArrival(session, handoff.Carry, handoff.MoveList, here, cell);

    private IReadOnlyList<(AreaCompanionTemplate Template, NeighborDirection Facing)> LeavingCompanions(SessionMoveList moveList) => AreaMapChange.LeavingCompanions(MapLive(), moveList);

    // The Crash Site's exterior and cave are both loaded: the destination is always ready, the open switches the coordinator's map, and
    // the payload carries the companions that follow (ARC-WORLD-017) and leaves the others where they stand.
    private sealed class CaveChangeHost(TerrainViewerApp app) : IChangeOfPlaceHost
    {
        public IReadOnlyList<AreaCompanion>? Carried { get; private set; }

        public bool DestinationListed(int map) => app._areaTransitions?.Maps.Contains(map) == true;

        public SessionTransferFacts TransferFacts(ChangeOfPlaceRequest request) => app.TransferFacts();

        // The followers' interrupt and combat-mode exit (0x4D3E20) come before the payload, whose map change ends their runs.
        public ChangeOfPlaceReadiness ReadyDestination(ChangeOfPlaceRequest request, SessionMapId destination, SessionMoveList moveList)
        {
            app.LeaveFollowersCombatMode(moveList);
            return ChangeOfPlaceReadiness.Ready;
        }

        public ChangeOfPlaceArrival Arrive(ChangeOfPlaceRequest request, SessionMapId destination, SessionMoveList moveList)
        {
            if (app._areaCompanions is not { } group) return new(request.Destination, app._worldActor.StandingDirection, []);
            var carry = group.Carry(destination, request.Destination, moveList);
            Carried = carry.Carried;
            return new(request.Destination, app._worldActor.StandingDirection, [.. carry.Changes, .. app.BodylessFollowers(moveList).SelectMany(f => AreaCompanionGroup.Arrive(f, group.Map, destination, request.Destination))]);
        }

        // The open is the coordinator's map switch; the scene swap follows once the run returns (ProcessAreaTransition). No step fails, so
        // a change that wrote its payload always runs to its end and the coordinator follows the session.
        public bool Run(ChangeOfPlaceStep step, ChangeOfPlaceRequest request)
        {
            if (step == ChangeOfPlaceStep.OpenDestination) app._areaTransitions?.Complete();
            return true;
        }

        public void CarrySpellRuns(SessionMoveList moveList) => app.EndSpellRunsLeavingMap(moveList);
    }

    // ARC-DEV-4418: the viewer's live side of Arcanum.World's map change (IMapChangeLive); the load of another map is the viewer's, the rest is the shared decisions.
    private sealed class MapChangeLive(TerrainViewerApp app, Func<ChangeOfPlaceRequest, SessionMapId, SessionMoveList, ChangeOfPlaceReadiness>? ready, Arcanum.Scripting.Scr.ScrTeleportFade? fade) : IMapChangeLive
    {
        public GameSessionOwner? Session => app._areaSession;
        public AreaCombatHost? Combat => app._combatHost;
        public AreaInventoryHost? Inventory => app._inventoryHost;
        public AreaCompanionGroup? Group => app._areaCompanions;
        public AreaAiHost? Ai => app.AreaAiHostNow();
        public int CurrentMap => app.CurrentAreaMap;
        public void RecordCompanions(string reason) => app.RecordAreaCompanions(reason);
        public bool RunStep(ChangeOfPlaceStep step, Arcanum.Scripting.Scr.ScrTeleportFade? stepFade) => app.RunTransitionStep(step, stepFade ?? fade);
        public void CarrySpellRuns(SessionMoveList moveList) => app.EndSpellRunsLeavingMap(moveList);
        public ChangeOfPlaceReadiness ReadyDestination(ChangeOfPlaceRequest request, SessionMapId destination, SessionMoveList moveList) =>
            ready?.Invoke(request, destination, moveList) ?? ChangeOfPlaceReadiness.Ready;
        public void Log(string line) => GD.Print(line);
    }

    private IMapChangeLive MapLive(Func<ChangeOfPlaceRequest, SessionMapId, SessionMoveList, ChangeOfPlaceReadiness>? ready = null, Arcanum.Scripting.Scr.ScrTeleportFade? fade = null) => new MapChangeLive(this, ready, fade);
}
