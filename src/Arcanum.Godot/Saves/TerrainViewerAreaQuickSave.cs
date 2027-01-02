using Arcanum.Data.Traversal;
using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-WORLD-011: quick save and quick load on the original F7 and F8 (docs/requirements/original-keyboard-mouse.md:
// both act on key release), one slot, no save list. They act only while an AREA game session exists; elsewhere the
// keys stay reserved. A key acts on its release when its fresh press and its release both came under the world
// guards (focused window, no palette, no UI focus); otherwise it is ignored and the HUD says so (an open dialog takes
// every key first, so there F7/F8 do nothing). A save
// records the actor's committed cell and facing in the session, captures the whole session and writes it atomically
// (GameSessionSaveSlot); the in-flight step, click route and walk-to-use/talk are host state and are not saved. A
// load reads, decodes and restores a new session before anything here changes; a refused load keeps the running
// session and scene. A successful load replaces the session, drops host state (route, approaches, a queued transfer)
// and stands the actor settled on the saved map and cell, as a transfer does; the dialog host moves to the loaded
// session (ARC-SCRIPT-006), so quests, rumors, flags and NPC dialog state come back with it. Domains that live in the session are
// carried by the snapshot without changes here.
// ARC-WORLD-038: map mode (--area-map) has its own slot (user://saves/map), so the Crash Site slot is never touched. A
// save there records the map's runtime number; a load onto the map shown is adopted in place, and a load whose actor
// stands on another map that map mode can open loads that map through the ordinary load path, carrying the loaded
// session and standing the actor on the saved cell (the running session is kept until the map is published with the
// loaded one, and comes back with the origin map when the destination does not load or refuses the loaded session; the
// saved cell and that map's inventory seed can only be checked once it is loaded). ARC-WORLD-120: a save on the shown map whose
// cell lies beyond the shown window of a map too large to load whole (the main map, ARC-RENDER-024) loads the same way, the
// window opening around the saved cell; it was refused as not admitted before (bug report triage D1).
// ARC-UI-010: the slot is the save list's auto slot (the original's SlotAuto "Auto-Save"): F7 writes it with its details and a
// preview, and F8 loads the newest save of the list by file date, which is the auto slot only when it is the newest (ledger
// SL1, SL2). The save and load window (TerrainViewerAreaSaveList) writes, loads and deletes the other saves of the same folder.
public partial class TerrainViewerApp
{
    private const string QuickSaveDirectory = "user://saves";
    private const string MapQuickSaveDirectory = "user://saves/map";
    private GameSaveLibrary? _saveLibrary;
    private GameSaveLibrary? _mapSaveLibrary;
    // The native smoke writes to its own temporary folder, never to the player's saves.
    private protected GameSaveLibrary? _saveLibraryForSelfTest;
    private protected readonly QuickKeyGate _quickKeys = new();
    private protected string? _quickSaveStatus;
    private protected readonly QuickSaveAfterLanding _landingSave = new();
    private const string LandingSaveWaits = "F7 quick save waits for the landing";

    // ARC-DEV-407: the folder follows the launch map, so the menu's Load Game before the start map has loaded reads the map saves.
    private protected GameSaveLibrary SaveLibrary => _saveLibraryForSelfTest ?? (AreaSaveFolder.UsesMapFolder(_readyMapName, _launchArguments?.AreaMapName)
        ? _mapSaveLibrary ??= new(SaveDirectory(MapQuickSaveDirectory))
        : _saveLibrary ??= new(SaveDirectory(QuickSaveDirectory)));

    private GameSessionSaveSlot QuickSaveSlot => SaveLibrary.AutoSlot;

    // ARC-DEV-032: an automated run keeps its quick saves in its isolated folder, never in the player's saves.
    private static string SaveDirectory(string user) => ViewerAutomatedStorage.Automated
        ? System.IO.Path.Combine(ViewerAutomatedStorage.Folder(), ViewerStoragePaths.RelativeUserPath(user)) : ProjectSettings.GlobalizePath(user);

    // Map mode (ARC-RENDER-017) never touches the player's Crash Site quick save slot: it has its own (ARC-WORLD-038).
    private protected bool QuickKeysActive => _areaSession is not null && _readyMode == TerrainViewerMode.Area;

    /// <summary>Routes F7/F8 while quick save/load is available (<see cref="QuickKeyGate"/>). Returns true when the
    /// key belongs to it, so it is not reported as a reserved, unimplemented original key. An open dialog takes every
    /// key before this route, so F7/F8 do nothing while a conversation is open.</summary>
    private bool RouteQuickKey(WorldKeyDecision decision)
    {
        if (!QuickKeysActive) return false;
        var action = _quickKeys.Route(decision.Key, decision.Pressed, decision.Echo, _worldFocused && !WorldModal && !WorldUiFocus);
        switch (action)
        {
            case QuickKeyAction.NotQuickKey: return false;
            case QuickKeyAction.Ignored:
                SetQuickStatus((decision.Key == WorldKey.F7 ? "F7 quick save" : "F8 quick load") + " ignored: palette, dialog or UI focus owns input");
                break;
            case QuickKeyAction.Save: QuickSaveByPlayer(); break;
            case QuickKeyAction.Load: QuickLoad(); break;
        }
        return true;
    }

    /// <summary>F7 with a window open that lets the key through (SL12, R6914-1, R6918-1), with or without a cursor or a question over it. The key acts on its release as everywhere
    /// (<see cref="QuickKeyGate"/>); the window is no text focus, as the original's F7 has no such guard.</summary>
    private void RouteQuickSaveOverWindow(WorldKeyDecision decision)
    {
        if (!QuickKeysActive) return;
        var action = _quickKeys.Route(WorldKey.F7, decision.Pressed, decision.Echo, _worldFocused);
        if (action == QuickKeyAction.Ignored) SetQuickStatus("F7 quick save ignored: the window is not focused");
        else if (action == QuickKeyAction.Save) QuickSaveByPlayer();
    }

    /// <summary>
    /// The player's quick save, by F7 or by the pad's line of the in-play menu: the refusals, then the open modes close, then the save (R6914-1, R6914-6). A refusal
    /// leaves every window and cursor open, but for the world map in Original on another's turn (R6918-5); one inside the save itself comes after the close, as the original closes before
    /// it saves. A journey that ends by the close lands first (<see cref="SyncLandingSave"/>).
    /// </summary>
    private void QuickSaveByPlayer(bool landed = false)
    {
        if (_landingSave.Waits) { SetQuickStatus(LandingSaveWaits); return; }
        var busy = QuickBusyReason();
        var refusal = AreaQuickSave.KeyRefusal(HeroDownState().Dead, AnotherHasTheTurn, busy);
        if (refusal != QuickSaveRefusal.None)
        {
            SetQuickStatus("F7 save refused: " + AreaQuickSave.Describe(refusal, busy));
            if (refusal == QuickSaveRefusal.AnotherTurn) PostMessage(AreaSaveMessages.Note(SaveMessageTexts(), AreaSaveMessages.SaveRefusedInRound), "save note");
            if (refusal == QuickSaveRefusal.AnotherTurn && _areaSession!.Rules.Interface.RefusedQuickSaveClosesMap) CloseWorldMapByPlayer();
            return;
        }
        var session = _areaSession!; // a landing puts it away at once
        CloseModesForQuickSave(landed);
        // Nothing was under way before the close (the refusals), so this is the landing the close asked for.
        if (AreaTransferPending) { _landingSave.Ask(session); SetQuickStatus(LandingSaveWaits); return; }
        QuickSave();
    }

    /// <summary>Per frame: the quick save that ended a journey is made in the first frame the party stands on the start map (R6918-3), or where it set out when the map did not load.</summary>
    private void SyncLandingSave()
    {
        switch (_landingSave.Take(_areaSession, AreaTransferPending || _mapHandoff is not null))
        {
            case LandingSaveStep.Drop: SetQuickStatus("F7 quick save dropped: the game it was asked in is no longer shown"); return;
            case not LandingSaveStep.Save: return;
        }
        // An arrival's script may have begun a talk; it is kept and the save dropped, where the original's pops would end the talk (docs/research/ledger/ARC-UI-6918.md).
        if (ConversationOpen) { SetQuickStatus("F7 save refused: " + AreaQuickSave.TileScriptOpenedConversation); return; }
        QuickSaveByPlayer(landed: true);
    }

    /// <summary>What the original's two mode pops take off: a window with what stands over it, or a target cursor over the world. Each window ends by its own close: a journey lands where the
    /// party is, a rest ends with the hours that passed, points spent on the sheet stay spent (R6918-3, R6918-6, R6918-7), an open question moves nothing, finished trades stay, the lid of a
    /// container closes and a theft that walks goes on (<see cref="EndInventory"/>). An item held in a window never left its holder; one on the game cursor goes back in the save
    /// (<see cref="SaveGame"/>). The windows are not saved.</summary>
    /// <param name="landed">The frame on screen still shows the landing's black screen.</param>
    private void CloseModesForQuickSave(bool landed)
    {
        var window = _interfaceWindows.QuickSaveCloses || landed;
        if (InventoryOpen) EndInventory();
        if (BarterOpen) EndBarter();
        if (ItemServiceOpen) EndItemService();
        if (SheetOpen) EndSheet();
        if (LogbookOpen) CloseLogbookByPlayer();
        if (SchematicsOpen) CloseSchematicsByPlayer();
        if (ReadingOpen) CloseReadingByPlayer();
        if (SleepOpen) EndSleep();
        if (WorldMapOpen) CloseWorldMapByPlayer();
        CloseTargetCursor("a quick save");
        // The save's preview is the game view (SL8): the frame on screen still shows the closed window.
        if (window && DisplayServer.GetName() != "headless") RenderingServer.ForceDraw(false);
    }

    private protected QuickBusy QuickBusyReason() => AreaQuickSave.Busy(new(
        HasActor: _worldActor.Session is AreaGridSession && _readyArea is not null,
        Lifecycle: _worldLifecycleSession is not null || _worldResetPending || _worldReloadPending,
        MapLoading: _mapHandoff is not null, LoadPending: _pendingLoad is not null, TransferPending: AreaTransferPending));

    private protected static string Describe(QuickBusy busy) => AreaQuickSave.Describe(busy);

    private protected int CurrentAreaMap => _scene.CurrentMap;

    /// <summary>F7: the auto slot, described "Auto-Save" as the original's F7 save, with a preview of the screen as it is.</summary>
    private protected void QuickSave()
    {
        RecordEvidence(EvidenceCommand.QuickSave); // ARC-GPAD-1376
        SaveGame(GameSaveLibrary.AutoName, GameSaveLibrary.AutoDescription, CaptureSaveThumbnail(), "F7 ", AreaSaveMessageRoute.QuickKey);
    }

    /// <summary>The in-play menu's line for the pad: the menu waits, unseen, until a frame is drawn without it for the preview, and ends with the save.</summary>
    private async void QuickSaveAfterDraw()
    {
        await NextDrawnFrame();
        if (_exiting || !QuickKeysActive || _mainMenu is null) return;
        EndMainMenu("quick save");
        QuickSaveByPlayer();
    }

    /// <summary>Saves the session into the save list: <paramref name="name"/> is the save to write, or null for a new numbered save.
    /// The HUD and the log say what happened; the written save's name, or null when nothing was saved.</summary>
    /// <param name="messages">ARC-DEV-168: the original's messages in the message window (F7's notes, the save window's result);
    /// none for a save that is not a player's (a smoke, a test). A refusal of the viewer's own posts none: the original has none.</param>
    private protected string? SaveGame(string? name, string description, byte[]? thumbnail, string prefix, AreaSaveMessageRoute messages = AreaSaveMessageRoute.None)
    {
        var busy = QuickBusyReason();
        if (busy != QuickBusy.None && !SaveGoesBeforeTeleport(busy, messages)) { SetQuickStatus(prefix + "save refused: " + Describe(busy)); return null; }
        if (messages == AreaSaveMessageRoute.QuickKey && !GameCursorThrowPending) PutBackGameCursorItem("the quick save"); // 0x401560: before the save, also before one that then fails
        // ARC-DEV-321: an attempt goal 86 or 67 asked for in the last frame waits for the next frame's safe point, after its run popped; it is made now, so the save holds its outcome instead of losing it.
        ProcessPickPocketPending(); ProcessLockpickPending(); ProcessItemUsePending();
        // ARC-SCRIPT-3599, ARC-SCRIPT-3613: what script runs (this input batch's, or the attempt's) left for a later frame is done first; no save holds it.
        var unsettled = SettleScriptWorkForSave();
        // The attempt may run a caught-thief script, and an item run's hand-up a teleport, that starts a transfer: the busy check again.
        if ((busy = QuickBusyReason()) != QuickBusy.None && !SaveGoesBeforeTeleport(busy, messages)) { SetQuickStatus(prefix + "save refused: " + Describe(busy)); return null; }
        if (unsettled is not null) { SetQuickStatus(prefix + "save refused: " + unsettled); return null; }
        // ARC-UI-1542: a light the session's changes of this frame (an input handler, the attempt just made) cause is recorded before the capture, or a load would take the new stamps as its baseline and lose it.
        SyncBarLights();
        SyncSpellCollege(); // ARC-MAGIC-5785
        AreaHeroOffset.Record(_areaSession!, _worldActor, ShownKnockbackHost); // ARC-WORLD-5697
        // ARC-DEV-318 (MIG14 S9c): the hero's casting goal and the casts queued beneath it are saved with their runs (the gate ARC-MAGIC-015 set is gone).
        var grid = (AreaGridSession)_worldActor.Session!;
        var cell = grid.Chart.ToWorld(grid.State.CommittedCell);
        var placement = new ActorPlacement(new(CurrentAreaMap), new(checked((int)cell.X), checked((int)cell.Y)), _worldActor.StandingDirection);
        // ARC-WORLD-016: the companions' cells are session state too; a refused placement refuses the save.
        if (!RecordAreaCompanions("save")) { SetQuickStatus(prefix + "save refused: " + _companionNotice); return null; }
        // ARC-DEV-168 (B34): F7 says it is saving before the save is made (0x5496E0, message 5060).
        if (messages == AreaSaveMessageRoute.QuickKey) PostMessage(AreaSaveMessages.Note(SaveMessageTexts(), AreaSaveMessages.Saving), "save note");
        var result = AreaQuickSave.Save(_areaSession!, placement, SaveLibrary, name, session => AreaSaveList.Summary(session, description, SaveLocation()), thumbnail);
        GD.Print("ARC-WORLD-011 quick-save " + System.Text.Json.JsonSerializer.Serialize(new {
            result.Saved, Name = result.Library?.Name, Failure = result.Library?.Failure.ToString(), Snapshot = result.Write?.Failure.ToString(), result.Write?.Detail,
            result.Write?.Bytes, result.Library?.Warning, Place = result.PlaceFailure.ToString(), Map = placement.Map.RuntimeMap, placement.Cell,
            Thumbnail = thumbnail?.Length ?? 0, Revision = _areaSession!.Version.Revision }));
        SetQuickStatus(prefix + result.Status);
        // ARC-DEV-168 (B34): F7 says it completed (5062) and the save window says it saved or failed (5002, 5003).
        if (messages == AreaSaveMessageRoute.QuickKey) PostMessage(AreaSaveMessages.QuickSaveAfter(SaveMessageTexts(), result.Saved), "save result");
        else if (messages == AreaSaveMessageRoute.Window) PostMessage(AreaSaveMessages.SaveWindowResult(SaveMessageTexts(), result.Saved), "save result");
        return result.Saved ? result.Library!.Name : null;
    }

    /// <summary>ARC-SCRIPT-3599, ARC-SCRIPT-3613: the frame's own steps for what script runs left for a later frame run before a save is captured: the session's item hand-ups and awards, the inventories
    /// of created critters, the NPC teleports waiting for the change-of-place slot and the tile scripts of created or teleported critters. Null when nothing is left; otherwise why the save is
    /// refused.</summary>
    private string? SettleScriptWorkForSave()
    {
        if (_areaSession is not { } session) return null;
        var conversing = ConversationOpen;
        // Also takes the generator-made critters the session holds for the frame into the inventory queue.
        TakeCreatedInventories(session, now: true);
        var waiting = AreaQuickSave.SettleHeldWork(session, () =>
        {
            // The inventory of a critter a pass created is generated in the same pass: wielding its gear may run item scripts that leave a hand-up or an award again.
            SyncItemScriptHandUps(); SyncAreaAwards(); TakeCreatedInventories(session, now: true);
            SettleNpcTeleportsForSave();
            SettleTileScriptsForSave();
        }, () => HostHeldScriptWork(session));
        if (waiting is null && !conversing && ConversationOpen) waiting = AreaQuickSave.TileScriptOpenedConversation;
        return waiting;
    }

    // What the viewer and its AI host still hold for a later frame, or null.
    private string? HostHeldScriptWork(GameSessionOwner session) => AreaQuickSave.HostWaiting(
        createdInventory: _createdInventoryPending.Count > 0,
        npcTeleport: (_scriptTeleportQueue is { } teleports && ReferenceEquals(teleports.Session, ObjectMark.Of(session)) && teleports.Map == CurrentAreaMap && teleports.Queue.Count > 0)
            || (_homecomingQueue is { } homecomings && ReferenceEquals(homecomings.Session, ObjectMark.Of(session)) && homecomings.Map == CurrentAreaMap && homecomings.Queue.Count > 0), // ARC-SCRIPT-3721
        // An automated run without its AI never runs the notices.
        tileScript: AiEnabled && (_npcTilePending.Pending.Any(n => n.Held) || (_arrivalTilePending.Count > 0 && _mapTransfers is not null) || (_aiHost is { } host && ReferenceEquals(host.Session, session) && host.HasEnteredNotices)));

    // One NPC change of place per request, as the frames' pings make them (a teleport's seconds advance the clocks the same way).
    private void SettleNpcTeleportsForSave()
    {
        for (var made = 0; made < AreaQuickSave.MaxChangesOfPlacePerPass && AreaAiHostNow() is { NpcChangeOfPlaceWaits: true } host; made++)
            ProcessNpcChangeOfPlace(host);
    }

    // The tile scripts of the creations and placements, in order, as the next AI frame runs them (none while a conversation is open).
    private void SettleTileScriptsForSave()
    {
        if (!AiEnabled) return;
        // Without a map-transfer table the notices are taken all the same, as a frame discards them.
        if (AreaAiHostNow() is { } host)
            foreach (var notice in host.TakeEnteredNotices())
                if (notice.Cell is { } cell && _mapTransfers is not null) QueueNpcTileNotice(notice.Npc, CompanionHomeMap(notice.Npc), new(cell.X, cell.Y), held: true, body: notice.Body);
        // ARC-SCRIPT-3721: the notices of the objects the map's open marked wait for the first AI frame, which a save may come before; they run here as that frame would (no load marks them again).
        if (_mapTransfers is not null)
        {
            foreach (var (entity, homeMap, cell) in _arrivalTilePending) _npcTilePending.Queue(entity, homeMap, cell, held: true);
            _arrivalTilePending.Clear();
        }
        if (_npcTilePending.Count == 0 || !RunNpcTilePending()) return;
        _canvas?.SetAreaMovingBodies(AreaMovingCommands());
        RefreshAreaStatus();
    }

    /// <summary>ARC-DEV-168: the texts of the save and load messages, read from the game's <c>MainMenu.mes</c> once a run.</summary>
    private protected AreaMainMenuTexts SaveMessageTexts() => MainMenuTexts(_arguments ?? _launchArguments!);

    /// <summary>ARC-DEV-168 (B35): a load's messages (<see cref="AreaSaveMessages"/>): its result, then for F8 the completion note.
    /// A load that read hands the message window to the loaded session first, so the replaced session's entries go and the result stays; a failed one empties the window first only when <paramref name="emptyHistory"/> (a save that does not read, ARC-UI-4870), which also drops the running session's queued level-up entries.</summary>
    private void PostLoadMessages(bool loaded, AreaLoadMessageRoute route, bool emptyHistory = false)
    {
        if (route == AreaLoadMessageRoute.None) return;
        var texts = SaveMessageTexts();
        if (loaded) SyncLevelMessageSession();
        else if (emptyHistory && route != AreaLoadMessageRoute.NotesOnly) ClearLevelMessages(); // ARC-UI-4870: a save that does not read empties the history first
        if (route != AreaLoadMessageRoute.NotesOnly) PostMessage(AreaSaveMessages.LoadResult(texts, loaded), "load result");
        if (route is AreaLoadMessageRoute.QuickKey or AreaLoadMessageRoute.NotesOnly) PostMessage(AreaSaveMessages.Note(texts, AreaSaveMessages.LoadCompleted), "load note");
    }

    /// <summary>The location a save names: the map mode's map, else the Crash Site or its cave.</summary>
    // ARC-DEV-050: a save made in debug mode says so in its location.
    private protected string SaveLocation() => ViewerDebugMode.MarkLocation(_readyMapName ?? (InCave ? "Crash Site cave" : "Crash Site"), DebugMode);

    /// <summary>A PNG of the frame on screen fitted into the original's fixed 468×300 preview (SL8), or null when the frame cannot be
    /// read (a headless run).</summary>
    private protected byte[]? CaptureSaveThumbnail()
    {
        if (DisplayServer.GetName() == "headless") return null;
        using var hidden = HideSourceOverlayForCapture(); // ARC-UI-4215: the debug overlay is not part of a save's preview
        using var clear = HideRestCoverForCapture();
        var image = GetViewport().GetTexture()?.GetImage();
        return image is null || image.IsEmpty() ? null : SaveThumbnail(image);
    }

    /// <summary>The preview PNG of a frame (ARC-DEV-051 takes it from the frame it keeps; the image is resized in place), or null when
    /// it breaks the save list's limit.</summary>
    private byte[]? SaveThumbnail(Image image)
    {
        var scale = Math.Min(468.0 / image.GetWidth(), 300.0 / image.GetHeight());
        image.Resize(Math.Max(1, (int)(image.GetWidth() * scale)), Math.Max(1, (int)(image.GetHeight() * scale)), Image.Interpolation.Bilinear);
        var png = image.SavePngToBuffer();
        return png is { Length: > 0 } && png.Length <= SaveLibrary.Limits.MaxThumbnailBytes ? png : null;
    }

    /// <summary>F8: the newest save of the list (the original's latest-save helper), the auto slot only when it is the newest.</summary>
    // ARC-DEV-168: with no save listed the original's quick load returns before the load function, so F8 posts its two notes and no result.
    private protected void QuickLoad()
    {
        RecordEvidence(EvidenceCommand.QuickLoad); // ARC-GPAD-1376
        LoadGameShown(SaveLibrary.Latest() is { } latest ? SaveLibrary.Slot(latest.Name) : QuickSaveSlot, "F8 ", null,
            SaveLibrary.Latest() is null ? AreaLoadMessageRoute.NotesOnly : AreaLoadMessageRoute.QuickKey, done: null, AreaLoadPicture.FrozenWindow); // ARC-UI-3505 (LS7): F8 fills nothing black, the old map stays
    }

    // ARC-UI-1504: the original shows the load screen for every successful load of a save, the map already open too (ledger LS4: every map open closes the map
    // and reloads its sectors through the clock-ticking loader). A same-map load is one synchronous step, so the screen is raised first and the load runs on
    // a later frame, after the screen was drawn at least once; the load then ends the screen (a save on another map keeps it until that map is there).
    private protected sealed class PendingLoad(GameSessionSaveSlot slot, string prefix, AreaHeroLoad? heroTables, AreaLoadMessageRoute messages, Action<bool>? done)
    {
        public GameSessionSaveSlot Slot { get; } = slot;
        public string Prefix { get; } = prefix;
        public AreaHeroLoad? HeroTables { get; } = heroTables;
        public AreaLoadMessageRoute Messages { get; } = messages;
        public Action<bool>? Done { get; } = done;
        /// <summary>The frames the screen has been up for (the load runs on the second tick, so a frame was drawn before it).</summary>
        public int Ticks { get; set; }
    }

    private protected PendingLoad? _pendingLoad;

    // An automated run (self-test, smoke) loads at once, as every smoke that loads expects its result in the same step; the smoke of this change turns the screen on.
    private protected bool _loadScreenDeferForSelfTest;
    /// <summary>ARC-UI-1574: the self-test makes the pending load throw, as a faulty load would.</summary>
    private protected Action? _pendingLoadFaultForSelfTest;
    private bool LoadScreenDeferred => !ViewerAutomatedStorage.Automated || _loadScreenDeferForSelfTest;

    /// <summary>The player's load of a save (F8, the load window, the menu's Last Save): like <see cref="LoadGame"/> but behind the load screen. The result goes to
    /// <paramref name="done"/>: at once when the load is refused before anything shows (busy, no save listed, a fade waits) or runs immediately, else on the frame
    /// that runs it. A refused load clears the screen and keeps the running game.</summary>
    /// <param name="picture">ARC-UI-3503: what the load screen shows behind the clock (<see cref="AreaLoadPicture"/>).</param>
    private void LoadGameShown(GameSessionSaveSlot slot, string prefix, AreaHeroLoad? heroTables, AreaLoadMessageRoute messages, Action<bool>? done, AreaLoadPicture picture = AreaLoadPicture.Black)
    {
        // With no save listed the original's quick load returns before its load function (no load, no screen); a busy viewer refuses in LoadGame.
        // A queued transfer is superseded by the load at once (LoadGame), as before, so it shows no screen of its own.
        var showable = QuickBusyReason() == QuickBusy.None && !TransitionFadePending && slot.Exists;
        // ARC-UI-1574: a player's load refuses while another waits for its screen (it must not drop the first); only a load that is not a player's supersedes it.
        if (!LoadScreenDeferred || !showable) { var ok = LoadGame(slot, prefix, heroTables, messages, supersedePending: false); done?.Invoke(ok); return; }
        BeginTransitionLoad(picture);
        _pendingLoad = new(slot, prefix, heroTables, messages, done);
    }

    /// <summary>Per frame of the load screen: the load that waited for the screen runs once the screen has been drawn.</summary>
    private void TickPendingLoad()
    {
        if (_pendingLoad is not { } pending || pending.Ticks++ < 1) return;
        WorldObservation(RunPendingLoad);
    }

    private protected void RunPendingLoad()
    {
        if (_pendingLoad is not { } pending) return;
        _pendingLoad = null;
        var ok = false;
        try { _pendingLoadFaultForSelfTest?.Invoke(); ok = LoadGame(pending.Slot, pending.Prefix, pending.HeroTables, pending.Messages, supersedePending: false); }
        // ARC-UI-1574: a load that threw ends as a refused one for its window or menu (the notice, the callback); the world fault is still the observation's.
        catch (Exception error) { SetQuickStatus(pending.Prefix + "load FAILED: " + error.GetType().Name); throw; }
        finally
        {
            // A refusal clears the screen and keeps the game; a load that opens another map keeps it until that map is there (StartMapTransfers).
            // (a transfer that began meanwhile owns the screen: only the load's own is cleared)
            if (!ok) { if (_mapHandoff is null && !TransitionFadePending) ClearTransition(); }
            else if (_mapHandoff is null) ReleaseTransition();
            pending.Done?.Invoke(ok);
        }
    }

    /// <summary>ARC-UI-1574: a load that is not a player's (the death reload, a smoke, the menu's save choice) lands inside the window of a pending load: the pending one is
    /// superseded, as a queued transfer is, not the reason to refuse it: its screen goes, its window or menu is told it did not load.</summary>
    private void SupersedePendingLoad(string prefix)
    {
        if (_pendingLoad is not { } stale) return;
        _pendingLoad = null;
        GD.Print("ARC-UI-1574 pending load superseded by " + prefix.Trim());
        if (_mapHandoff is null && !TransitionFadePending) ClearTransition();
        SetQuickStatus(stale.Prefix + "load superseded");
        stale.Done?.Invoke(false);
    }

    /// <summary>Loads one save of the list. True when the loaded session was adopted or its map load started; on false the running
    /// session and scene are unchanged and the HUD says why.</summary>
    /// <param name="heroTables">ARC-UI-011: a load from the main menu, whose placeholder session has no hero: the game-wide hero
    /// tables a hero save takes (<see cref="AreaQuickSave.Load"/>), and the loaded hero's own tables are adopted with it.</param>
    /// <param name="messages">ARC-DEV-168: the original's messages in the message window (F8's notes around the result, or the result alone
    /// for the load window and the main menu's last save); none for a load that is not a player's (a smoke, the death reload).</param>
    private protected bool LoadGame(GameSessionSaveSlot slot, string prefix, AreaHeroLoad? heroTables = null, AreaLoadMessageRoute messages = AreaLoadMessageRoute.None, bool supersedePending = true)
    {
        using var span = PerfProbe.Span("game.load");
        if (supersedePending) SupersedePendingLoad(prefix);
        // A load supersedes a queued transfer; it waits only for a reset/reload.
        var busy = QuickBusyReason();
        if (busy is QuickBusy.NoActor or QuickBusy.Lifecycle or QuickBusy.MapLoading or QuickBusy.LoadPending) { SetQuickStatus(prefix + "quick load refused: " + Describe(busy)); return false; }
        // ARC-UI-5101 (FW5): every load closes the Fate Point window first, a failed one too (0x542200, the first line of 0x5432B0).
        if (messages != AreaLoadMessageRoute.NotesOnly) _windows.Close(WindowCloseReason.GameLoads); // NotesOnly: F8 with no save listed returns before the loader (no load)
        // ARC-DEV-168 (B35): F8 says it is loading before it reads (0x549770, message 5061).
        if (messages is AreaLoadMessageRoute.QuickKey or AreaLoadMessageRoute.NotesOnly) PostMessage(AreaSaveMessages.Note(SaveMessageTexts(), AreaSaveMessages.Loading), "load note");
        var maps = AreaRuntimes();
        // ARC-WORLD-038: in map mode a save on another map is loaded with that map, where its cell is placed. ARC-WORLD-120: so is
        // a save on the shown map beyond its window (a map too large to load whole), the window then opening around the saved cell.
        AreaMapDestination? elsewhere = null;
        string? Refusal(ActorPlacement placement)
        {
            if (_readyMapName is null || (maps.TryGetValue(placement.Map.RuntimeMap, out var shown) && (_mapWindowCentre is null
                || AreaQuickSave.InShownSectors(shown.Snapshot.Sectors.Where(s => s.Scope == Arcanum.Data.Area.AreaScope.Core && s.Present).Select(s => s.Coordinate), placement.Cell))))
                return PlacementRefusal(maps, placement);
            if (_mapTransfers?.Destinations.TryGetValue(placement.Map.RuntimeMap, out var destination) != true) return "map mode cannot open that map";
            elsewhere = destination; return null;
        }
        var result = AreaQuickSave.Load(slot, _areaSession!, Refusal, MapSoundDefault, heroTables);
        GD.Print("ARC-WORLD-011 quick-load " + System.Text.Json.JsonSerializer.Serialize(new {
            Slot = System.IO.Path.GetFileName(slot.Path), Loaded = result.Owner is not null, Read = result.Read?.Failure.ToString(), Decode = result.Read?.DecodeFailure.ToString(),
            result.Read?.DecodePath, Restore = result.RestoreFailure.ToString() }));
        if (result.Owner is null) { SetQuickStatus(prefix + result.Status); PostLoadMessages(false, messages, AreaSaveMessages.LoadFailureEmptiesHistory(result.Read)); return false; }
        // ARC-UI-004: the loaded maps' inventory seeds are attached to the restored session before anything changes; a
        // save whose taken items disagree with them is refused (the item would be lost or duplicated).
        // ARC-SCRIPT-006: the dialog host reads its state from the session, so it moves to the loaded one; a session whose dialog values it cannot read is refused here, before anything changes.
        // ARC-SCRIPT-4323: both steps are the shared adoption of Arcanum.World (the kit's load attaches its inventory through it too).
        var adopted = WorldAssembly.AdoptLoaded(_inventoryHost, _conversationHost, result.Owner);
        if (adopted.Refusal != WorldAssembly.LoadRefusal.None)
        {
            result.Owner.Dispose();
            SetQuickStatus(adopted.Refusal == WorldAssembly.LoadRefusal.InventoryMismatch
                ? $"{prefix}quick load REFUSED: the save's inventory does not match the loaded maps ({adopted.Inventory})"
                : prefix + "quick load REFUSED: the save's dialog state is not readable");
            PostLoadMessages(false, messages);
            return false;
        }
        var talk = adopted.Talk;
        // A creature of the save that stands in the shown window without a row there (its first cell is far away) needs the window opened for this game, as a save beyond it does.
        if (elsewhere is null && _readyMapName is not null && AreaRecordedPlaces.Missing(_readyArea!.Snapshot, result.Owner)
            && _mapTransfers?.Destinations.TryGetValue(result.Owner.QueryActor().Map.RuntimeMap, out var again) == true) elsewhere = again;
        // The shown map's seeds and dialog state are checked above; the other map binds its own when it is published.
        var from = " from " + System.IO.Path.GetFileNameWithoutExtension(slot.Path);
        if (heroTables is not null) AdoptHeroTables(LoadedMenuHero(result.Owner));
        // ARC-UI-036: a new character's save loaded in play brings its own kit (the opening shop's, by background and gender): its tables
        // are rebuilt from the loaded session, not kept from the running one.
        else if (result.Owner.QueryHero()?.Prototype == AreaStartingHero.GenericPrototype + Arcanum.Data.Characters.PremadeHeroReader.PrototypeOffset)
            AdoptHeroTables(LoadedMenuHero(result.Owner));
        // ARC-MAGIC-1724: a save of schema 98 or before has no stored age for the hero; it is still its prototype's, read from the hero's tables (only then are they looked up).
        if (result.Owner.QueryHero() is not null && result.Owner.QueryHeroStoredAge() is null &&
            AreaQuickSave.FillHeroAge(result.Owner, LoadedMenuHero(result.Owner)) is { } ageStatus) GD.Print("ARC-MAGIC-1724 " + ageStatus);
        // The other map's load is asynchronous: its messages wait for the map (StartMapTransfers, the failure in the transfer's fallback).
        if (elsewhere is { } map) { QuickLoadOtherMap(result.Owner, map, prefix + result.Status + from, messages); return true; }
        AdoptLoadedSession(result.Owner, maps, talk);
        SetQuickStatus(prefix + result.Status + from);
        PostLoadMessages(true, messages);
        return true;
    }

    /// <summary>ARC-WORLD-038: the loaded session goes with a load of its map (a pending transfer is dropped, the actor's host
    /// state is cleared, and the scene is cleared as the load starts); the running session is kept until the map is published
    /// with the loaded one, and comes back with the shown map when it is not.</summary>
    private void QuickLoadOtherMap(GameSessionOwner loaded, AreaMapDestination map, string status, AreaLoadMessageRoute messages = AreaLoadMessageRoute.None)
    {
        if (messages == AreaLoadMessageRoute.Result) CarryMenuSurfacesAcrossLoad(); // the load window or the menu ends once the map is there, or comes back with the failure (ARC-UI-6272)
        StopWorldRoute("QUICK_LOAD");
        CancelAreaUseApproach("quick load"); CancelTalkApproach("quick load"); CancelInventoryApproach("quick load"); CancelAreaAttack("quick load");
        ClearAreaProjectiles("quick load");
        if (_mapTransfers?.Clear() is { } dropped) GD.Print("ARC-WORLD-038 quick load dropped the queued transfer to=" + dropped.To.Name);
        var grid = (AreaGridSession)_worldActor.Session!;
        var actor = loaded.QueryActor();
        var origin = _arguments!;
        AreaHeroOffset.Record(_areaSession!, _worldActor, ShownKnockbackHost); // ARC-WORLD-5697: the running game comes back with it when the other map does not load
        _mapHandoff = new(loaded, _readyArea!.Snapshot.RuntimeMap, map.Name, actor.Facing, origin, grid.Chart.ToWorld(grid.State.CommittedCell), map.Name,
            Previous: _areaSession, Kind: MapHandoffKind.QuickLoad, OriginFacing: _worldActor.StandingDirection, LoadMessages: messages);
        var next = origin with { AreaMapName = map.Name, AreaMapArrival = new(actor.Cell.X, actor.Cell.Y), AreaMapSector = null };
        GD.Print("ARC-WORLD-038 quick-load map " + System.Text.Json.JsonSerializer.Serialize(new { From = _readyArea.Snapshot.RuntimeMap, To = map, actor.Cell }));
        SetQuickStatus($"{status}; loading '{map.Name}'");
        // ARC-UI-1362: a load that opens another map shows the load screen (black with the clock) until that map is there, as a change of place does (PS29, LS4).
        if (!_transitionScreen.Loading) BeginTransitionLoad();
        _lastLoad = LoadTransferAsync(next);
    }

    /// <summary>The maps this run has loaded, by runtime map.</summary>
    private protected Dictionary<int, AreaMapRuntime> AreaRuntimes() => _areaTransitions is { } transitions
        ? transitions.Maps.ToDictionary(map => map, transitions.Map)
        : new() { [_readyArea!.Snapshot.RuntimeMap] = new(_readyArea.Snapshot, ((AreaGridSession)_worldActor.Session!).Snapshot, ((AreaGridSession)_worldActor.Session!).Chart) };

    private static string? PlacementRefusal(IReadOnlyDictionary<int, AreaMapRuntime> maps, ActorPlacement placement)
    {
        if (!maps.TryGetValue(placement.Map.RuntimeMap, out var map)) return "that map is not loaded in this run";
        var world = new AreaStepCell(placement.Cell.X, placement.Cell.Y);
        if (!map.Steps.IsAdmitted(world)) return "the cell is not admitted for movement";
        var chart = map.Chart.ToChart(world);
        if (!map.Chart.Contains(chart)) return "the cell is outside the map chart";
        return null;
    }

    /// <param name="reason">What brings the session, for the log (ARC-UI-011: a new game adopts its session the same way).</param>
    private void AdoptLoadedSession(GameSessionOwner loaded, IReadOnlyDictionary<int, AreaMapRuntime> maps, AreaConversationHost? talk, string reason = "quick load")
    {
        StopWorldRoute("QUICK_LOAD");
        CancelAreaUseApproach(reason); CancelTalkApproach(reason); CancelInventoryApproach(reason); CancelAreaAttack(reason);
        // ARC-COMBAT-016: the flights of the replaced session are given up.
        ClearAreaProjectiles(reason); _maintainMark.Clear();
        if (_areaTransitions?.Cancel() is { } dropped) GD.Print($"ARC-WORLD-011 {reason} dropped the queued transfer to=" + dropped.ToMap);
        if (_mapTransfers?.Clear() is { } queued) GD.Print($"ARC-WORLD-038 {reason} dropped the queued transfer to=" + queued.To.Name);
        var actor = loaded.QueryActor();
        ReplaceAreaSession(loaded, maps, actor.Map.RuntimeMap, talk);
        var runtime = maps[actor.Map.RuntimeMap];
        _readyArea = _caveLoad is { } cave && runtime.RuntimeMap == cave.Area.Snapshot.RuntimeMap ? cave.Area : _exteriorArea ?? _readyArea;
        ConfigureAreaActor(runtime, runtime.Chart.ToChart(new AreaStepCell(actor.Cell.X, actor.Cell.Y)), actor.Facing);
        AreaHeroOffset.Restore(loaded, _worldActor); // ARC-WORLD-5697
        _windows.SessionReplaced();
        // ARC-DEV-351: a game loaded on this map opens it again (a quick load to another map goes through StartMapTransfers): marks the save holds here are taken.
        if (_mapTransfers is not null) TakeTeleportedMarks(loaded, actor.Map);
        _camera!.SetAreaPlan(_readyArea!.Plan, WorldViewport, window: _mapWindowCentre is not null, _mapOverview);
        StopAreaWalls(); // a loaded game starts the wall check afresh (ARC-RENDER-011)
        ResetAreaRoofs(); // and the roofs from the map's stored state (ARC-RENDER-022)
        _mapEntered.Clear(); // tiles the replaced actor stepped into fire nothing (ARC-WORLD-038)
        RebindAreaMapAmbient();
        RebindAreaSound();
        _worldFitView = false; _camera.ResetWorld(WorldAnchor, WorldViewport, _worldPreferredZoom);
        _camera.TravelFollow = AreaHeroRunsHost.TravelFollows(loaded); // ARC-WORLD-4875: the loaded walk run carries the town travel's follow (0x80000)
        PublishWorldSelection();
        if (_areaTransitions is not null)
            _areaUseStatus = InCave ? "in the cave: click the exit within 2 cells to return" : "cave: click the entrance within 2 cells";
        GD.Print((reason == "quick load" ? "ARC-WORLD-011 quick-load" : "ARC-UI-011 " + reason) + " adopted " + System.Text.Json.JsonSerializer.Serialize(new {
            Map = actor.Map.RuntimeMap, actor.Cell, Facing = actor.Facing.ToString(), Revision = loaded.Version.Revision }));
    }

    /// <summary>The one place a running area session is replaced by another (today: quick load). Everything that
    /// uses the session reads <c>_areaSession</c> when it needs it and must not keep the owner, its clock or its flags
    /// across calls: the previous owner is disposed here. A component that mirrors session state rebinds here.</summary>
    private protected void ReplaceAreaSession(GameSessionOwner session, IReadOnlyDictionary<int, AreaMapRuntime> maps, int currentMap,
        AreaConversationHost? talk)
    {
        // Every refusal comes first, then the day/night driver is built: if either refuses, nothing has been swapped.
        if (_conversationHost is not null && talk is null) throw new InvalidOperationException("AREA_CONVERSATION_REBIND_REQUIRED");
        RebindAreaAmbient(session);
        // ARC-WORLD-092: the AI host belongs to the replaced session; the next frame builds the new one's.
        DropReplacedAiHost();
        var previous = _areaSession;
        _areaSession = session;
        // The loaded game can give the created critters' numbers to others: their rows are its own from here on, the old group records no cell in it, the lines over the old bodies and the shadows hidden ones kept go.
        GiveCreatedCritters(session, currentMap); CompanionBodies.Unbind(); ForgetFloaterScene(); _canvas?.ForgetShadows();
        // ARC-DEV-354: the carried items this host has no row for (taken in a window of the main map it never showed) are read once the session is the
        // running one (the record source's callbacks read it) and before the item art sizes, which read those rows.
        _inventoryHost?.ReadCarriedRows(session, retryUnread: true);
        AttachAreaEncumbranceEffect();
        AttachAreaDyingScript(); AttachAreaHeroGround();
        AttachAreaItemArtSizes();
        // ARC-DEV-099: the attachment is not saved; the restored session gets the prototypes' script arrays again.
        AttachAreaPrototypeScripts(session);
        SyncTurnBasedSetting(session);
        ApplySessionSettings(session);
        // The dialog host borrows the session (ARC-SCRIPT-006): it is swapped with it, before the old one is disposed.
        if (_conversationHost is not null) _conversationHost = talk!;
        // ARC-DEV-081: a walk-to-talk names a speaker of the replaced host (its index is that host's).
        DropAskedTalks();
        if (_areaTransitions is not null) _areaTransitions = new(maps.Values, currentMap, session);
        // ARC-SCRIPT-017: the cached use-script host kept the previous owner.
        _useScriptHost = null;
        // ARC-COMBAT-016: the replaced session's flights end while it still lives.
        ClearAreaProjectiles("session replaced");
        // ARC-SCRIPT-4351: the end of the rebinding is the shared one (the quest kit's load ends with it too).
        WorldAssembly.ReleaseReplaced(previous);
    }

    private void SetQuickStatus(string status)
    {
        _quickSaveStatus = status;
        RefreshAreaStatus();
    }

    private string QuickSaveStatus() => !QuickKeysActive ? ""
        : " | F7 auto-save / F8 load the newest save (" + (AreaSaveFolder.UsesMapFolder(_readyMapName, _launchArguments?.AreaMapName) ? MapQuickSaveDirectory : QuickSaveDirectory) + "; save list in the palette)"
            + (_quickSaveStatus is null ? "" : ": " + _quickSaveStatus);
}
