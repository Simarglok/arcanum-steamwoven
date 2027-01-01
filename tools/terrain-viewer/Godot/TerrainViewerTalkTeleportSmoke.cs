using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-WORLD-2261 (ledger TT20, tail of ARC-WORLD-2038) native observation (stage "talk-teleport", only when named, map mode with --hero, the town on the main map):
    // the hero's teleport a script run of the talk and deferred-call host asks for is queued as the map transfer and applies at the viewer's next safe point.
    // (1) With a conversation open (a free speaker of the town), the installed script 2591 (the door script of K'na Tha: the hero to a cell of map 5067, then "run default") is run
    // as a deferred call: the transfer queues as a script one (`ByTalkScript`), the original's ping (0x4D3330) does not wait for the dialog, so the next frame changes the map and the
    // change ends the dialog (0x4D3E20 → 0x4601D0 → 0x568830 → 0x5678D0). (2) With no window open, the installed script 2595 (a door script of map 5068: the hero to the main map)
    // is run the same way from the new map and brings the hero back. Both moves must land the hero on the pending transfer's arrival cell with no transfer left pending.
    // Viewer lines: `ARC-WORLD-2038 script-teleport hero outcome=...` (the queue) and the PASS line below.
    private const int TalkTeleportToKnaTha = 2591, TalkTeleportToMain = 2595, TalkTeleportOnKnaTha = 2563;

    private async Task RunAreaTalkTeleportSmokeAsync()
    {
        if (_areaSession is not { } session || session.QueryHero() is null || _readyArea is not { } area || _conversationHost is not { } conversation || _conversationPanel is null || _mapTransfers is null)
        { GD.Print($"ARC-WORLD-2261 native-smoke talk-teleport NONE map={_readyMapName} (needs --hero, an area session, the conversation host and the map's transfers)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-WORLD-2261 talk-teleport smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_TALK_TELEPORT_SMOKE_FAILED");
        }
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var takesScripted = _smokeTakesScriptedConversations;
        _worldFocusSimulationForSelfTest = true; _smokeTakesScriptedConversations = true;
        try
        {
            _worldFocused = true; SelectSimulatedPadForSelfTest();
            var map = _mapTransfers.Map;
            var template = _companionTemplates.FirstOrDefault(t => t.Home.RuntimeMap == CurrentAreaMap && !SpeakerDead(t.Speaker) && session.QueryCompanion(t.Entity).Standing == CompanionStanding.Free);
            if (template is null) { GD.Print($"ARC-WORLD-2261 native-smoke talk-teleport NO-SPEAKER map={map.RuntimeMap}"); return; }
            var from = _readyMapName;
            // (0) ARC-WORLD-2358 (first, while the hero stands in the town with its speakers): a deferred call whose run starts a conversation opens it at the next frame (the speaker rules of a scripted start apply). The speaker's own dialog script, run from line 0 as a deferred call with the hero as the
            // triggerer, asks for its conversation when its first line's guards hold (the town's speakers do at the first meeting); a script that starts none is logged and not failed.
            var withCall = RunCallDialog(template);
            AreaSmokePlace(map, AreaSmokeStandable(map, template.HomeOrigin, 2));
            BeginConversation(template.Speaker);
            AreaSmokeFramesUntilConversation();
            Require(ConversationOpen, "a conversation with the speaker opened: " + _conversationNotice);
            var withDialog = await RunTalkTeleportAsync(conversation, TalkTeleportToKnaTha, Require);
            Require(!ConversationOpen && conversation.ReactionOpen is null, "the change of map ended the open conversation and closed its reaction slot");
            // The hero is on another map now: the second move runs from its host, with no window open.
            Require(_conversationHost is { } arrivedHost && _mapTransfers is not null, "the new map has a conversation host and transfers");
            var beyondWindow = await RunBeyondWindowAsync(Require);
            var withoutDialog = await RunFateOverMapChangeAsync(() => RunTalkTeleportAsync(_conversationHost!, TalkTeleportToMain, Require), Require);
            // ARC-SCRIPT-3603 (ledger IV59-IV61): the hero stands on the main map again: the same teleports with the inventory, barter and loot windows open.
            var windows = await RunWindowTeleportsAsync(Require);
            // ARC-SCRIPT-3630: under the Esc menu, the options screen and the save and load lists.
            var menus = await RunMenuTeleportsAsync(Require);
            // ARC-SCRIPT-3631 (ledger IV60, IV62): a script's teleport of the speaker alone to another map ends the dialog it is a party of; the hero stays.
            var departure = await RunNpcDepartureAsync(Require);
            // The teleports above end in the wild: the kill needs the town's people.
            await ReturnToSmokeBaselineWindowAsync("talk-teleport by a kill");
            var onTheWalk = await RunDyingTeleportOnTheWalkAsync(Require);
            await ReturnToSmokeBaselineWindowAsync("talk-teleport by the hero's blow");
            var byKill = await RunDyingTeleportAsync(Require);
            GD.Print("ARC-WORLD-2261 native-smoke talk-teleport PASS " + System.Text.Json.JsonSerializer.Serialize(new { From = from, WithDialog = withDialog, BeyondWindow = beyondWindow, WithoutDialog = withoutDialog, CallDialog = withCall, Windows = windows, Menus = menus, NpcDeparture = departure, ByKill = byKill, OnTheWalk = onTheWalk }));
        }
        finally { _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused; _smokeTakesScriptedConversations = takesScripted; }
    }

    /// <summary>
    /// K'na Tha is shown as a window (ARC-WORLD-6436): a script takes the hero to a cell of the same map outside of it. The window around the arrival loads under the same session, the inventory open before closes, and the hero stands there.
    /// </summary>
    private async Task<object> RunBeyondWindowAsync(Action<bool, string> require)
    {
        var session = _areaSession!; var map = _mapTransfers!.Map; var from = _mapWindowCentre;
        require(from is not null, $"{_readyMapName} is shown as a window");
        var sent = await FollowerSentAloneAsync(session, map.RuntimeMap, require);
        for (long until = 0; !InventoryActive && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        OpenInventory();
        require(WindowOpen(InterfaceMode.Inventory), $"the inventory opened: {StackText()}");
        var left = ((AreaGridSession)_worldActor.Session!).Chart.ToWorld(((AreaGridSession)_worldActor.Session!).State.CommittedCell);
        var pc = new SessionScriptRole(new SessionMapId(map.RuntimeMap), SessionEventKinds.PlayerEntity);
        require(_conversationHost!.RunCall(new(TalkTeleportOnKnaTha, 0, pc, pc), out var detail), $"script {TalkTeleportOnKnaTha} ran as a deferred call: {detail}");
        require(_mapTransfers.Pending is { SameMap: true, BeyondWindow: true }, $"its teleport queued to a cell of this map outside the window around {from} ({detail})");
        var arrival = _mapTransfers.Pending!.Arrival;
        AreaSmokeFrame();
        await (_lastLoad ?? Task.CompletedTask);
        require(ReferenceEquals(_areaSession, session) && _mapTransfers is { Pending: null } && _mapTransfers.Map.RuntimeMap == map.RuntimeMap, $"the same session on the same map: {_readyMapName} {_areaUseStatus}");
        require(_mapWindowCentre is { } centre && centre != from && centre.X == arrival.X >> 6 && centre.Y == arrival.Y >> 6, $"the window opened around the arrival {arrival}: {_mapWindowCentre}");
        var grid = (AreaGridSession)_worldActor.Session!;
        require(grid.Chart.ToWorld(grid.State.CommittedCell) == arrival && session.QueryActor().Cell == new CellCoord(checked((int)arrival.X), checked((int)arrival.Y)), $"the hero stands on the arrival cell {arrival}: {grid.Chart.ToWorld(grid.State.CommittedCell)}");
        var to = _mapWindowCentre;
        require(!AnyWindowOpen && WindowPanelsMatchStack, $"the inventory closed with the scene under it: {StackText()}");
        // The way back, with the options screen up and a fade: the screen is put aside over the load and stays, and the new place fades in.
        OpenMainMenu(MainMenuTexts(_arguments ?? _launchArguments!), AreaMenuWindow.InPlay);
        MainMenuCommand(() => _mainMenu!.Activate(2));
        require(MainMenuOpen && _mainMenu!.Window == AreaMenuWindow.Options, "the options screen is open");
        var back = _mapTransfers.QueueScriptTeleport(new(new(map.RuntimeMap, SessionEventKinds.PlayerEntity), 4998, checked((int)left.X), checked((int)left.Y), new(0, 0, 0)));
        require(_mapTransfers.Pending is { BeyondWindow: true, Fade: not null }, $"a fading teleport back to {left} queued: {back.Outcome} {back.Reason}");
        for (long until = 0; _mapHandoff is null && SmokeWaiting(ref until);) { AreaSmokeFrame(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        await (_lastLoad ?? Task.CompletedTask);
        require(_transitionScreen.FadingIn, $"the new place fades in: {_transitionScreen.Shade}");
        var home = (AreaGridSession)_worldActor.Session!;
        require(home.Chart.ToWorld(home.State.CommittedCell) == left, $"the hero is back on {left}: {home.Chart.ToWorld(home.State.CommittedCell)}");
        require(MainMenuOpen && _mainMenu is { Window: AreaMenuWindow.Options }, $"the options screen stays open over the new place: {_mainMenu?.Window}");
        await SettleAfterTeleportAsync();
        MainMenuCommand(() => { _mainMenu!.Back(); return AreaMenuCommand.Nothing; });
        EndMainMenu("the beyond-window step is done");
        require(!AnyWindowOpen && !MainMenuOpen, $"the menu closed: {StackText()}");
        return new { Script = TalkTeleportOnKnaTha, From = from, To = to, Arrival = arrival, FollowerSent = sent, OptionsScreenKept = true, FadedIn = true };
    }

    /// <summary>The same script takes a follower alone: his body leaves the shown window, the session has him on the script's cell while he waits there, and once he follows again he is stood beside the hero.</summary>
    private async Task<object> FollowerSentAloneAsync(GameSessionOwner session, int runtimeMap, Action<bool, string> require)
    {
        bool GroupHolds(string entity) => _areaCompanions?.Companions.Any(c => c.Entity == entity) == true;
        // The AI host the script teleport asks is off in a smoke run: on for this step only.
        _aiForSmoke = true;
        try
        {
            var host = AreaAiHostNow();
            require(host is not null, "the AI host of the shown map");
            var who = host!.Scene.Npcs.Select(n => n.Entity).FirstOrDefault(n => host.Tile(n) is not null && !session.QueryNpcDeadByLife(n) && session.QueryCompanion(n).Standing == CompanionStanding.Free);
            require(who is not null, "somebody lives near the way in");
            require(session.ForceJoinParty(session.Version, who!).Disposition == GameSessionDisposition.Changed, $"{who} joined");
            for (long until = 0; !GroupHolds(who!) && SmokeWaiting(ref until);) { AreaSmokeFrame(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
            require(GroupHolds(who!), $"{who} has a body of the group");
            var npc = new SessionScriptRole(new SessionMapId(runtimeMap), who!);
            require(_conversationHost!.RunCall(new(TalkTeleportOnKnaTha, 0, npc, npc), out var detail), $"script {TalkTeleportOnKnaTha} ran for him: {detail}");
            // He waits there, or the catch-up brings him back within the frame that sends him.
            require(session.WaitParty(session.Version, who!).Disposition == GameSessionDisposition.Changed, "he was told to wait");
            // A smoke's own frames leave out the ping of an NPC's change of place, so it is asked here.
            for (long until = 0; GroupHolds(who!) && SmokeWaiting(ref until);) { ProcessNpcChangeOfPlace(AreaAiHostNow()!); AreaSmokeFrame(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
            var place = AreaCompanionPlacement.Where(session, new(runtimeMap), who!).Placement?.World;
            var grid = (AreaGridSession)_worldActor.Session!;
            require(!GroupHolds(who!) && place is { } cell && !grid.Chart.Contains(grid.Chart.ToChart(new(cell.X, cell.Y))), $"his body left the window, the session has him on {place}");
            require(_areaCompanions!.Absent.Any(key => "oid:" + key.ObjectIdSha256 == who), "and his map row in the shown window is no second body of him");
            // Freed there he is the map's again. The AI host is asked first, over the group from before, as each frame of play asks it.
            require(session.LeaveParty(session.Version, who!, new PartyLeave(Force: true)).Disposition == GameSessionDisposition.Changed, "he left the hero there");
            _ = AreaAiHostNow();
            AreaSmokeFrame();
            require(AreaAiHostNow()!.Scene.Npcs.Any(n => n.Entity == who) && AreaAiHostNow()!.Tile(who!) is { } free && place is { } sentTo && (free.X, free.Y) == (sentTo.X, sentTo.Y), $"the AI host has him on {place}: {AreaAiHostNow()!.Tile(who!)}");
            require(session.ForceJoinParty(session.Version, who!).Disposition == GameSessionDisposition.Changed, "he follows again");
            for (long until = 0; !GroupHolds(who!) && SmokeWaiting(ref until);) { AreaSmokeFrame(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
            grid = (AreaGridSession)_worldActor.Session!;
            var body = _areaCompanions?.Companions.FirstOrDefault(c => c.Entity == who);
            require(body is not null && Arcanum.Simulation.Party.FollowDistanceRules.Distance(body.Grid.State.CommittedCell, grid.State.CommittedCell) <= 1, $"he is back beside the hero: {body?.Grid.State.CommittedCell} {grid.State.CommittedCell}");
            require(session.LeaveParty(session.Version, who!, new PartyLeave(Force: true)).Disposition == GameSessionDisposition.Changed, "he left the party");
            return new { Who = who, Sent = place };
        }
        finally { _aiForSmoke = false; RetireAiHost(); _aiHostStamp = null; }
    }

    /// <summary>
    /// ARC-SCRIPT-3631: with a conversation open with a free speaker of the town, the speaker's script teleport to a cell of another listed map is requested in the AI host and carried out by the frame's ping: the speaker leaves the shown map, the dialog it is a party of
    /// ends, and the hero stays where it is with no transfer pending.
    /// </summary>
    private async Task<object> RunNpcDepartureAsync(Action<bool, string> require)
    {
        var session = _areaSession!;
        var map = _mapTransfers!.Map;
        require(!AnyWindowOpen, $"the main map is shown with no window: {StackText()}");
        // The AI host the script teleport asks is off in a smoke run: on for this step only.
        _aiForSmoke = true;
        try { return await RunNpcDepartureWithAiAsync(session, require); }
        finally { _aiForSmoke = false; RetireAiHost(); _aiHostStamp = null; }
    }

    private async Task<object> RunNpcDepartureWithAiAsync(GameSessionOwner session, Action<bool, string> require)
    {
        for (var i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var template = _companionTemplates.FirstOrDefault(t => t.Home.RuntimeMap == CurrentAreaMap && !SpeakerDead(t.Speaker) && session.QueryCompanion(t.Entity).Standing == CompanionStanding.Free);
        var destination = _mapTransfers!.Destinations.Keys.FirstOrDefault(m => m != CurrentAreaMap);
        require(template is not null && destination != 0 && AreaAiHostNow() is not null, "a free speaker, a listed other map and the AI host for the NPC departure step");
        var ai = AreaAiHostNow()!;
        BeginConversation(template!.Speaker);
        AreaSmokeFramesUntilConversation();
        require(ConversationOpen, "a conversation with the speaker opened: " + _conversationNotice);
        var hero = session.QueryActor().Cell;
        var entity = template.Entity;
        var (flags, seconds) = AreaChangeOfPlace.Flags(null);
        var requested = ai.RequestScriptTeleport(entity, destination, new(500, 500), flags, seconds);
        // The request is queued one per frame; the frame's ping carries it out (the smoke's frames may not step the AI's frame while a dialog is open, so the ping is asked here too).
        // frames: six AI passes are the bound of the speaker's departure, a count of the passes and not a wait
        for (var i = 0; i < 6 && ConversationOpen; i++) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); ProcessNpcChangeOfPlace(ai); }
        var away = session.QueryMapChange(new SessionMapId(CurrentAreaMap), AreaCompanionPlacement.MapKey(entity));
        GD.Print($"ARC-SCRIPT-3631 npc-departure npc={entity} to={destination} request={requested} away={away} conversationOpen={ConversationOpen} stack={StackText()}");
        require(away == destination, $"the speaker stands on map {destination} ({away}: {requested})");
        require(!ConversationOpen && !AnyWindowOpen, $"the dialog of the departed speaker ended ({StackText()})");
        require(session.QueryActor().Cell == hero && !AreaTransferPending, "the hero stayed and no transfer is pending");
        return new { Npc = entity, Destination = destination, DialogEnded = true };
    }

    /// <summary>Runs <paramref name="script"/> as a deferred call of the hero, requires the script transfer to queue, the next frames to apply it (waiting for the map load) and the hero to stand on its arrival cell.</summary>
    private async Task<object> RunTalkTeleportAsync(AreaConversationHost host, int script, Action<bool, string> require)
    {
        var transfers = _mapTransfers!;
        var map = transfers.Map;
        var before = _readyMapName;
        var pc = new SessionScriptRole(new SessionMapId(map.RuntimeMap), SessionEventKinds.PlayerEntity);
        var withDialog = ConversationOpen;
        require(transfers.Pending is null, "no transfer is pending before the run");
        var ran = host.RunCall(new(script, 0, pc, pc), out var detail);
        require(ran, $"script {script} ran as a deferred call: {detail}");
        require(transfers.Pending is { ByTalkScript: true } && transfers.Pending.To.Runtime != map.RuntimeMap, $"script {script}'s teleport queued as a script transfer to another map ({detail})");
        var pending = transfers.Pending!;
        AreaSmokeFrame();
        require(_mapHandoff is not null || !SameMapName(_readyMapName, before), $"the transfer is taken at the next frame{(withDialog ? " with the dialog open" : "")}: {_areaUseStatus}");
        await (_lastLoad ?? Task.CompletedTask);
        require(SameMapName(_readyMapName, pending.To.Name) && _worldActor.Session is AreaGridSession, $"the destination map is shown: {_readyMapName} {_areaUseStatus}");
        var arrived = (AreaGridSession)_worldActor.Session!;
        var at = arrived.Chart.ToWorld(arrived.State.CommittedCell);
        require(at == pending.Arrival, $"the hero stands on the arrival cell {pending.Arrival}: {at}");
        require(_mapTransfers is { Pending: null }, "no transfer is left pending");
        return new { Script = script, WithDialog = withDialog, From = before, To = pending.To.Name, Arrival = pending.Arrival };
    }

    /// <summary>ARC-SCRIPT-3603: the hero's script teleport with the inventory, barter and loot windows open (and an item held on the game cursor): on the same map the window stays and the held item goes back; to another map every window closes.</summary>
    private async Task<object> RunWindowTeleportsAsync(Action<bool, string> require)
    {
        require(_areaSession is { } && _inventoryHost is not null && !AnyWindowOpen, $"the main map is shown with no window: {StackText()}");
        // The hero holds an item to put on a cursor: a copy of a town holder's plain item, laid next to the hero and picked up, and some gold for the junk pile.
        var owned = _areaSession!;
        require(owned.GiveGoldToHero(owned.Version, 5).Disposition == GameSessionDisposition.Changed, "the hero got the gold");
        var kind = owned.QueryMapInventory(new SessionMapId(CurrentAreaMap))!.Holders.SelectMany(h => h.Items)
            .First(i => !i.Facts.Worn && i.Facts.ScriptPoints.Count == 0 && i.Facts.Kind.Type is SessionItemType.Weapon or SessionItemType.Food or SessionItemType.Generic).Facts.Kind;
        var made = owned.CreateGroundItem(owned.Version, kind, new SessionMapId(AreaRuntimes()[CurrentAreaMap].RuntimeMap), owned.QueryActor().Cell, AreaDropMapNow()!, DropOwner.PcSide);
        require(made.Disposition == GameSessionDisposition.Changed && AreaInventoryHost.Moved(_inventoryHost!.PickUp(owned, made.Item!)), $"the hero picked up a created item: {made.Failure}");
        var plain = made.Item!;
        var results = new List<object>();
        // ARC-DEV-4447: one window kind; the table of the other kinds (barter, loot, the rest) is AreaHeroTeleportInterfaceTests.
        foreach (var window in new[] { "inventory" })
        {
            var session = _areaSession!;
            for (long until = 0; !InventoryActive && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            // The same map: the window stays open and its held item goes back.
            Open(window, require);
            var stack = StackText();
            var grid0 = _inventoryPanel!._area;
            grid0.Hold(new(plain, null, 0));
            require(grid0.Held is not null, $"{window}: an item is held on the window's cursor");
            var map = _mapTransfers!.Map;
            var grid = (AreaGridSession)_worldActor.Session!;
            var target = map.Chart.ToWorld(AreaSmokeStandable(map, grid.State.CommittedCell, 4));
            if (target == map.Chart.ToWorld(grid.State.CommittedCell)) target = map.Chart.ToWorld(AreaSmokeStandable(map, new(grid.State.CommittedCell.X + 3, grid.State.CommittedCell.Y), 4));
            await ApplyScriptTeleportAsync(new(new(map.RuntimeMap, SessionEventKinds.PlayerEntity), 4998, checked((int)target.X), checked((int)target.Y)), require);
            require(WindowShown(window) && StackText() == stack && WindowPanelsMatchStack, $"{window}: the window stays open on the same map ({stack} -> {StackText()})");
            require(grid0.Held is null, $"{window}: no item stays on the window's cursor");
            // Another map: every window closes.
            var conversation = _conversationHost!;
            await RunTalkTeleportAsync(conversation, TalkTeleportToKnaTha, require);
            require(!AnyWindowOpen && !WindowShown(window) && WindowPanelsMatchStack && TargetsMatchStack, $"{window}: the change of map closed the window ({StackText()})");
            await RunTalkTeleportAsync(_conversationHost!, TalkTeleportToMain, require);
            results.Add(new { Window = window, SameMapKept = stack, OtherMapClosed = true });
        }
        // ARC-SCRIPT-3638: the item service window's own cursor (0x575770): the held item goes back on the same map and the window stays.
        results.Add(await RunServiceHeldReturnAsync(require));
        // ARC-SCRIPT-3633 (IV58-IV60): a fade-and-teleport with the inventory open: the window stays open and takes no input while the fade-out runs, and closes (on another map only) once the screen is black.
        results.Add(await RunFadeTeleportWindowAsync(require));
        // An item on the game cursor (no window): a same-map teleport puts it back.
        var refusedLift = HoldItemOnGameCursor(plain, "talk-teleport smoke");
        require(refusedLift is null && GameCursorItemForSelfTest == plain, "an item of the hero's is on the game cursor: " + refusedLift);
        _itemSounds.Clear();
        var here = _mapTransfers!.Map;
        var at = here.Chart.ToWorld(AreaSmokeStandable(here, ((AreaGridSession)_worldActor.Session!).State.CommittedCell, 4));
        await ApplyScriptTeleportAsync(new(new(here.RuntimeMap, SessionEventKinds.PlayerEntity), 4998, checked((int)at.X), checked((int)at.Y)), require);
        require(GameCursorItemForSelfTest is null, "the item on the game cursor went back");
        RequireHeardItemSounds("a teleport with an item on the game cursor", $"drop {plain}");
        results.Add(new { Window = "game cursor", PutBack = true });
        return results;

        bool WindowShown(string window) => WindowOpen(InterfaceMode.Inventory);

        void Open(string window, Action<bool, string> need)
        {
            OpenInventory();
            need(WindowShown(window), $"the {window} window opened: {StackText()}");
        }
    }

    /// <summary>
    /// ARC-SCRIPT-3638 (ledger IV59): the item identify or repair window with an item held on its cursor, then the hero's script teleport on the same map: the item is back where it came from (none held) and the window stays open.
    /// The held item is one the window itself lists, so a re-render of the window cannot clear the cursor on its own (the control).
    /// </summary>
    private async Task<object> RunServiceHeldReturnAsync(Action<bool, string> require)
    {
        require(!AnyWindowOpen && _conversationHost is not null, $"no window is open before the item service window: {StackText()}");
        SteamwovenOpenService(ItemServiceKind.Repair);
        if (!ItemServiceOpen) SteamwovenOpenService(ItemServiceKind.Identify);
        require(ItemServiceOpen && _servicePanel?.View is not null, $"an item service window opened: {StackText()}");
        var panel = _servicePanel!;
        var entity = panel.View!.Items.FirstOrDefault()?.Entity;
        require(entity is not null, "the item service window lists an item of the hero's");
        var stack = StackText();
        panel._area.Hold(new(entity!, null, 0));
        require(panel._area.Held is not null, "service: an item is held on the window's cursor");
        var map = _mapTransfers!.Map;
        var grid = (AreaGridSession)_worldActor.Session!;
        var target = map.Chart.ToWorld(AreaSmokeStandable(map, grid.State.CommittedCell, 4));
        if (target == map.Chart.ToWorld(grid.State.CommittedCell)) target = map.Chart.ToWorld(AreaSmokeStandable(map, new(grid.State.CommittedCell.X + 3, grid.State.CommittedCell.Y), 4));
        await ApplyScriptTeleportAsync(new(new(map.RuntimeMap, SessionEventKinds.PlayerEntity), 4998, checked((int)target.X), checked((int)target.Y)), require);
        require(ItemServiceOpen && StackText() == stack && WindowPanelsMatchStack, $"service: the window stays open on the same map ({stack} -> {StackText()})");
        require(panel._area.Held is null, "service: no item stays on the window's cursor");
        // Leave the window as the dialog's end would, so the next case starts with none.
        EndItemService();
        require(!AnyWindowOpen, $"the item service window closed: {StackText()}");
        return new { Window = "item service", PutBack = true };
    }

    /// <summary>
    /// ARC-SCRIPT-3633: the hero's script teleport with a fade-out and the inventory window open. On the same map the window stays whatever the fade; to another map (a Kna-Tha one, as the dialog smoke) the window is still open while the screen
    /// fades, a key pressed meanwhile reaches nothing, and the window closes only once the change runs (the screen black). The refusal path has no smoke: nothing a script asks refuses at this point on the installed maps.
    /// </summary>
    private async Task<object> RunFadeTeleportWindowAsync(Action<bool, string> require)
    {
        OpenInventory();
        require(WindowOpen(InterfaceMode.Inventory), $"the inventory window opened: {StackText()}");
        // The polled path (a pad's B is a Cancel pulse, no input event): outside a fade it closes the window (the control), during the fade-out it does not.
        static IntentFrame CancelPulse() => new(default, default, false, true, false, false, false, false, false, 0, 0, InputMethod.Gamepad, true, "ARC-SCRIPT-3633 smoke");
        HandleWorldPulse(CancelPulse(), false);
        require(!WindowOpen(InterfaceMode.Inventory), "control: a cancel pulse closes the inventory outside a fade");
        OpenInventory();
        require(WindowOpen(InterfaceMode.Inventory), $"the inventory window opened again: {StackText()}");
        var stack = StackText();
        var map = _mapTransfers!.Map;
        var grid = (AreaGridSession)_worldActor.Session!;
        var at = map.Chart.ToWorld(AreaSmokeStandable(map, grid.State.CommittedCell, 4));
        if (at == map.Chart.ToWorld(grid.State.CommittedCell)) at = map.Chart.ToWorld(AreaSmokeStandable(map, new(grid.State.CommittedCell.X + 3, grid.State.CommittedCell.Y), 4));
        var queued = _mapTransfers.QueueScriptTeleport(new(new(map.RuntimeMap, SessionEventKinds.PlayerEntity), 4998, checked((int)at.X), checked((int)at.Y), new(0, 0, 0)));
        require(_mapTransfers.Pending is { ByTalkScript: true, Fade: not null }, $"a fading script teleport queued: {queued.Outcome} {queued.Reason}");
        var arrival = _mapTransfers.Pending!.Arrival;
        var frames = 0;
        for (long until = 0; !TransitionFadePending && SmokeWaiting(ref until); frames++) { AreaSmokeFrame(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        require(TransitionFadePending, "the fade-out started and holds the change");
        require(WindowOpen(InterfaceMode.Inventory), "the window is still open while the fade-out runs");
        // A key pressed during the fade-out reaches no window and no focused control (the original's fade blocks); it goes through the viewport's own dispatch.
        GetViewport().PushInput(new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = true });
        GetViewport().PushInput(new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = false });
        HandleWorldPulse(CancelPulse(), false);
        require(WindowOpen(InterfaceMode.Inventory) && !MainMenuOpen && StackText() == stack, $"a key during the fade-out reached nothing ({stack} -> {StackText()})");
        for (long until = 0; (_mapTransfers.Pending is not null || AreaTransferPending) && SmokeWaiting(ref until);) { AreaSmokeFrame(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        var after = (AreaGridSession)_worldActor.Session!;
        require(after.Chart.ToWorld(after.State.CommittedCell) == arrival, $"the hero stands on {arrival} after the fade");
        require(WindowOpen(InterfaceMode.Inventory), "a same-map teleport keeps the window open after the fade");
        // Another map: the window closes only once the change runs. The destination is the one script 2591 asks for; its request is dropped and asked again with the fade-out.
        var pc = new SessionScriptRole(new SessionMapId(map.RuntimeMap), SessionEventKinds.PlayerEntity);
        var ranCall = _conversationHost!.RunCall(new(TalkTeleportToKnaTha, 0, pc, pc), out var detail);
        var askedOrNull = _mapTransfers.Pending;
        require(ranCall && askedOrNull is not null, $"script {TalkTeleportToKnaTha} queued its teleport: {detail}");
        var asked = askedOrNull!;
        _mapTransfers.Clear();
        var origin = _readyMapName;
        var toOther = _mapTransfers.QueueScriptTeleport(new(new(map.RuntimeMap, SessionEventKinds.PlayerEntity), asked.To.Catalogue, checked((int)asked.Arrival.X), checked((int)asked.Arrival.Y), new(0, 0, 0)));
        require(_mapTransfers.Pending is { ByTalkScript: true, Fade: not null }, $"a fading teleport to another map queued: {toOther.Outcome} {toOther.Reason}");
        AreaSmokeFrame();
        require(TransitionFadePending && WindowOpen(InterfaceMode.Inventory), "the fade-out holds the change and the window is open");
        var fadeFrames = 0;
        while (TransitionFadePending && fadeFrames < 40)
        {
            require(WindowOpen(InterfaceMode.Inventory), $"the window stays open while the screen fades (frame {fadeFrames})");
            AreaSmokeFrame(); fadeFrames++;
        }
        require(!TransitionFadePending && fadeFrames is >= 15 and <= 25, $"the change ran when the screen was black, after {fadeFrames} frames (about 20)");
        require(!AnyWindowOpen && WindowPanelsMatchStack, $"the window closed when the change ran ({StackText()})");
        await (_lastLoad ?? Task.CompletedTask);
        require(SameMapName(_readyMapName, asked.To.Name) && !SameMapName(_readyMapName, origin), $"the destination map is shown: {_readyMapName}");
        await RunTalkTeleportAsync(_conversationHost!, TalkTeleportToMain, require);
        return new { Window = "inventory", FadeKeptOpen = true, FadeInputBlocked = true, OtherMapClosedAfterFade = true };
    }

    /// <summary>ARC-SCRIPT-3603: queues <paramref name="teleport"/> as a script transfer and requires the next frames to apply it and the hero to stand on its arrival cell (a same-map one).</summary>
    private async Task ApplyScriptTeleportAsync(Arcanum.Scripting.Scr.ScrTeleport teleport, Action<bool, string> require)
    {
        var queued = _mapTransfers!.QueueScriptTeleport(teleport);
        require(_mapTransfers.Pending is { ByTalkScript: true }, $"a same-map script teleport queued: {queued.Outcome} {queued.Reason}");
        var arrival = _mapTransfers.Pending!.Arrival;
        for (long until = 0; (_mapTransfers.Pending is not null || AreaTransferPending) && SmokeWaiting(ref until);) { AreaSmokeFrame(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        var grid = (AreaGridSession)_worldActor.Session!;
        require(_mapTransfers.Pending is null && grid.Chart.ToWorld(grid.State.CommittedCell) == arrival, $"the hero stands on {arrival}: {grid.Chart.ToWorld(grid.State.CommittedCell)} {_areaUseStatus}");
    }

    /// <summary>ARC-WORLD-2358: runs the speaker's dialog script as a deferred call through the viewer's event world and requires the conversation its run starts to open at the next frame; the speaker is looked up on the shown map's host.</summary>
    private object RunCallDialog(AreaCompanionTemplate template)
    {
        var map = _mapTransfers!.Map;
        var host = _conversationHost!;
        var speaker = host.Speakers.FirstOrDefault(s => s.ScriptId == template.Speaker.ScriptId);
        if (speaker is null) return new { Script = template.Speaker.ScriptId, Result = "NO-SPEAKER" };
        AreaSmokePlace(map, AreaSmokeStandable(map, template.HomeOrigin, 2));
        AreaSmokeFrame();
        var pc = new SessionScriptRole(new SessionMapId(map.RuntimeMap), SessionEventKinds.PlayerEntity);
        var talker = new SessionScriptRole(new SessionMapId(map.RuntimeMap), AreaConversationState.EntityId(speaker.Row));
        var ran = AreaEvents.RunScriptCall(new(speaker.ScriptId, 0, pc, talker));
        var offered = host.LastCallDialog;
        GD.Print($"ARC-WORLD-2358 call-dialog ran={ran} script={speaker.ScriptId} offered={(offered is null ? "none" : offered.Script + ":" + offered.Node)} detail={AreaEvents.LastCallRefusal}");
        if (!ran || offered is null) return new { Script = speaker.ScriptId, Result = ran ? "NO-DIALOG" : "REFUSED" };
        // The start is tested as the call's script asks (0x567460): the NPC is the hero's partner before the window opens.
        if (DialogFlow.AcceptedPartner != talker.Entity) { GD.Print($"ARC-WORLD-2358 talk-teleport smoke FAIL: the call's talk was not tested at once (partner {DialogFlow.AcceptedPartner ?? "none"}): " + _conversationNotice); throw new InvalidOperationException("AREA_TALK_TELEPORT_SMOKE_FAILED"); }
        AreaSmokeFrame();
        if (!ConversationOpen) { GD.Print("ARC-WORLD-2358 talk-teleport smoke FAIL: the deferred call's conversation did not open: " + _conversationNotice); throw new InvalidOperationException("AREA_TALK_TELEPORT_SMOKE_FAILED"); }
        // ARC-SCRIPT-2966 (0x567460): a second call that asks for a conversation while one is open is refused silently and nothing asks again (the original refuses at its dialog mode 3), the open one stays.
        var secondRan = AreaEvents.RunScriptCall(new(speaker.ScriptId, 0, pc, talker)) && host.LastCallDialog is not null;
        AreaSmokeFrame();
        if (!secondRan || !ConversationOpen || DialogFlow.HeartbeatDialog is not null) { GD.Print($"ARC-SCRIPT-2966 talk-teleport smoke FAIL: a call met an open conversation (ran {secondRan}, open {ConversationOpen}, asked {DialogFlow.HeartbeatDialog is not null})"); throw new InvalidOperationException("AREA_TALK_TELEPORT_SMOKE_FAILED"); }
        EndConversation();
        // ARC-SCRIPT-2966: a talk a call asked for behind a panel of the viewer (the Esc menu here; the original has none, it opens the dialog over any mode) waits for the panel and opens when it is gone.
        var heldRan = AreaEvents.RunScriptCall(new(speaker.ScriptId, 0, pc, talker)) && host.LastCallDialog is not null;
        OpenMainMenu(MainMenuTexts(_arguments ?? _launchArguments!), AreaMenuWindow.InPlay);
        AreaSmokeFrame();
        var heldBehind = heldRan && MainMenuOpen && !ConversationOpen && DialogFlow.HeartbeatDialog is not null;
        EndMainMenu("call-dialog smoke");
        AreaSmokeFrame();
        if (!heldBehind || !ConversationOpen || DialogFlow.HeartbeatDialog is not null) { GD.Print($"ARC-SCRIPT-2966 talk-teleport smoke FAIL: a call's talk behind the Esc menu (held {heldBehind}, open {ConversationOpen}, asked {DialogFlow.HeartbeatDialog is not null}): " + _conversationNotice); throw new InvalidOperationException("AREA_TALK_TELEPORT_SMOKE_FAILED"); }
        EndConversation();
        return new { Script = speaker.ScriptId, Result = "OPENED", Node = offered.Node, SecondDropped = true, HeldBehindMenu = true };
    }
}
