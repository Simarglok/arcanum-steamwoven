using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-381 (O1 of the load-time diagnosis): the main menu opens as soon as the menu art is read, while the start map loads behind
// it, instead of after the whole map is published. The menu that opens early is the same one (the same window, texts and art); what
// differs is that no scene exists yet, so
//  - a button that opens a window the menu itself draws works at once (the single player and new game windows, the pre-made hero
//    browser, the options window, Exit);
//  - a choice that needs the scene (Start in the browser, Accept in the New Character window) is held: the menu shows that it
//    waits, takes no other input except Escape or Back, which take the choice back, and runs the choice when the scene is published;
//  - when the scene is published the menu attaches to it as the one that opened over a ready scene does (the new game answer from
//    the scene, the menu's soundtrack), and a held choice runs.
// A start scene that cannot load closes the menu, so the failure's own screen shows as before. Later openings (after a quit, a death
// or in play) are unchanged: they open over a published scene.
//
// ARC-DEV-387 (follow-up of O1, owner objection): in map mode the start map is not loaded at the start. It begins to load when the
// player enters the New Game window (the pre-made browser and the new character are one press from there, the way a new game goes;
// <see cref="AreaMainMenu.NeedsStartScene"/>), so that only a new game waits for it. Last Save, and a save chosen in the load window,
// need no start map: the save is read for the map it was made on and that map loads at once as the scene the load runs on
// (<see cref="AreaSaveLaunch"/>, a <see cref="SceneFlowKind.LoadSave"/> flow), one load instead of the start map's and then the save's;
// the window the save was chosen in stays and goes when the save is in, or tells the failure. A load that began while the start map was loading replaces it.
// The exterior mode (no --area-map) keeps the start at once and the hold of every choice that needs the scene (ARC-DEV-381).
public partial class TerrainViewerApp
{
    /// <summary>The menu is open and the start scene is still loading behind it.</summary>
    private protected bool _menuAwaitsScene;
    /// <summary>The choice that waits for the scene (set only while <see cref="_menuAwaitsScene"/>).</summary>
    private protected AreaMenuCommand? _menuDeferred;
    /// <summary>For the smoke and the timing probe: the menu opened before the scene was published, and how the attach went.</summary>
    private protected EarlyMenuRecord? _earlyMenuRecord;
    /// <summary>ARC-DEV-387: the start map's load has not begun (it begins when a new game's way does, or a save's map loads instead).</summary>
    private protected bool _startLoadPending;
    /// <summary>ARC-DEV-387: this run's start is the lazy one (map mode with the menu): Last Save and Load Game need no scene.</summary>
    private protected bool _startLoadLazy;
    /// <summary>ARC-DEV-387: a save chosen in the menu loads its own map; the menu waits, saying so, and takes no input.</summary>
    private protected bool _menuLoadingSave;
    /// <summary>For the smoke: runs the read of a save chosen before any scene, so a stage decides when it ends (null in play: a worker thread runs it).</summary>
    private protected Func<Func<AreaSaveLaunchResult>, Task<AreaSaveLaunchResult>>? _saveReadForSelfTest;
    /// <summary>For the smoke: it opened the New Game window itself (the route of a player's first press) to start the lazy load, and the menu goes back to the main window once the scene is there.</summary>
    private bool _smokeStartedLoadFromMenu;

    private protected sealed record EarlyMenuRecord(ulong OpenedMsec)
    {
        public bool Attached { get; set; }
        public ulong AttachedMsec { get; set; }
        public AreaMenuCommandKind? Held { get; set; }
        public string? Refusal { get; set; }
    }

    /// <summary>The choices that need the scene: the start of a new game (as a hero or as the new character), the character editor
    /// (its draft session needs the scene's new-game recipe) and the two loads of a save.</summary>
    /// <remarks>ARC-DEV-387: in the lazy start the two loads of a save are not among them (they need no start map).
    /// ARC-UI-2282: the New Character window itself is not among them: it needs only the generic hero read from the module (and starts the
    /// shop map's own load), so it opens at once, as in the original; its Accept (the editor) is the first step that waits for the scene.</remarks>
    private bool DefersUntilScene(AreaMenuCommandKind kind)
        => kind is AreaMenuCommandKind.StartNewGame or AreaMenuCommandKind.OpenCharacterEditor
            || (!_startLoadLazy && kind is AreaMenuCommandKind.LoadGame or AreaMenuCommandKind.LastSave);

    /// <summary>ARC-DEV-387: whether this start leaves the start map unloaded until the player needs it: the menu in map mode, in a
    /// player's run, a smoke (which opens the New Game window itself) or a self-test not included.</summary>
    private bool DefersStartLoad(TerrainViewerArguments arguments)
        => arguments is { MainMenu: true, Mode: TerrainViewerMode.Area, AreaMapName: not null } && !SelfTestBootstrap && _sceneFlow is null;

    /// <summary>ARC-DEV-387: starts the start map's load behind the open menu (once).</summary>
    private void BeginStartLoad(string reason)
    {
        if (!_startLoadPending || _arguments is null) return;
        _startLoadPending = false;
        GD.Print($"ARC-DEV-387 start map load begins: {reason} (ms since start {Time.GetTicksMsec()})");
        _lastLoad = StartLoadAsync(_arguments);
    }

    /// <summary>Opens the main menu over the start map's load, right after the load began (the launch's first load only; area mode with
    /// the menu asked for). Does nothing when the load already ended (it failed at once, or a self-test publishes it).</summary>
    private protected void OpenEarlyMainMenu()
    {
        if (_arguments is not { MainMenu: true, Mode: TerrainViewerMode.Area } arguments || SelfTestBootstrap || _mainMenuShown || _sceneFlow is not null
            || (!_startLoadPending && (_lastLoad is null || _lastLoad.IsCompleted))) return;
        var texts = MainMenuTexts(arguments);
        _menuAwaitsScene = true;
        OpenMainMenu(texts, early: true);
        if (_mainMenu is null) { _menuAwaitsScene = false; return; }
        // The first scene's own opening is this one: its publication attaches the menu, it does not open another (MaybeOpenMainMenu).
        _mainMenuShown = true;
        _earlyMenuRecord = new(Time.GetTicksMsec());
        GD.Print($"ARC-DEV-381 early main menu open, the start scene {(_startLoadPending ? "is not loaded yet (ARC-DEV-387)" : "loads behind it")} (ms since start {Time.GetTicksMsec()})");
        // A smoke runs its stages on the published scene, so it takes the player's route to the load: Single Player, New Game.
        if (_startLoadPending && _nativeSmoke && !_smokeHoldsStartLoad) Callable.From(SmokeOpenNewGameWindow).CallDeferred();
        Callable.From(SoakOpenWindow).CallDeferred();
    }

    /// <summary>A stage looks at the first menu before any map loads and opens the New Game window itself.</summary>
    private protected bool _smokeHoldsStartLoad;

    private protected void SmokeOpenNewGameWindow()
    {
        if (_mainMenu is null || !_startLoadPending) return;
        foreach (var message in new[] { 10, 50 })
        {
            var index = _mainMenu.Shown.ToList().FindIndex(button => button.Message == message);
            if (index < 0) { BeginStartLoad("the smoke found no button " + message); return; }
            var button = index;
            MainMenuCommand(() => _mainMenu!.Activate(button));
        }
        _smokeStartedLoadFromMenu = true;
        if (_startLoadPending) BeginStartLoad("the smoke's New Game window did not start it");
    }

    /// <summary>Holds a choice that needs the scene and tells the player.</summary>
    private void DeferMenuCommand(AreaMenuCommand command)
    {
        _menuDeferred = command;
        if (_earlyMenuRecord is { } record) record.Held = command.Kind;
        if (_mainMenu is { } menu) menu.Notice = "the world is still loading; the choice goes on when it is ready (Escape takes it back)";
        GD.Print($"ARC-DEV-381 menu choice held until the scene is published kind={command.Kind}");
        RenderMainMenu();
    }

    private void CancelDeferredMenuCommand()
    {
        GD.Print($"ARC-DEV-381 menu choice taken back kind={_menuDeferred?.Kind}");
        _menuDeferred = null;
        if (_earlyMenuRecord is { } record) record.Held = null;
        if (_mainMenu is { } menu) menu.Notice = null;
        RenderMainMenu();
    }

    /// <summary>The start scene is published under the open menu: the menu takes the scene's answer for a new game, plays its
    /// soundtrack and runs the choice it held.</summary>
    private protected void AttachEarlyMenuToScene()
    {
        _menuAwaitsScene = false;
        var held = _menuDeferred; _menuDeferred = null;
        if (_mainMenu is not { } menu) return;
        if (!QuickKeysActive)
        {
            // A first scene without a game session shows no menu (as a menu that opens over a published scene), and nothing runs.
            _mainMenuStatus = "not opened: the first scene has no game session"; GD.Print("ARC-UI-011 main menu not opened: no game session");
            menu.DropEditor(); CloseCharacterEditor(); _mainMenuPanel?.CloseView(); _mainMenu = null;
            return;
        }
        var refusal = NewGameRefusal();
        menu.NewGameRefusal = refusal;
        // A scene that is not a start scene a new game can use: the browser the player sits in cannot start, so the window goes back.
        // ARC-UI-2282: the New Character window can be open at the attach too (it needs no scene): it goes back as the browser does.
        var creating = menu.Window == AreaMenuWindow.NewCharacter;
        if (refusal is not null) while (menu.Window is AreaMenuWindow.PickCharacter or AreaMenuWindow.NewCharacter && menu.Back()) { }
        var needsNewGame = creating || held?.Kind is AreaMenuCommandKind.StartNewGame or AreaMenuCommandKind.OpenCharacterEditor;
        // Only the hold's own note (or a refusal) is replaced: a note an option change left (the HD pack source's) stays.
        if (refusal is not null && needsNewGame) menu.Notice = "new game refused: " + refusal;
        else if (held is not null) menu.Notice = null;
        // The smoke took the player's route to the New Game window to start the load; its stages begin at the main window.
        if (_smokeStartedLoadFromMenu) { _smokeStartedLoadFromMenu = false; while (menu.Window != AreaMenuWindow.Main && menu.Back()) { } }
        // ARC-UI-139: the menu's song keeps playing across the attach (it belongs to the menu, not to the scene).
        if (_earlyMenuRecord is { } record) { record.Attached = true; record.AttachedMsec = Time.GetTicksMsec(); record.Refusal = refusal; }
        GD.Print($"ARC-DEV-381 early main menu attached to the scene newGame={refusal ?? "ready"} held={held?.Kind.ToString() ?? "none"}");
        // ARC-DEV-387: the load window may be open over the hidden menu (the start map loaded while a save was being chosen): the menu comes back with it.
        if (!SaveListOpen) RenderMainMenu();
        RefreshReadyStatus();
        // A held Accept runs only while its window still stands (the editor opens from the New Character window alone).
        if (held is { } command && !(needsNewGame && refusal is not null)
            && !(command.Kind == AreaMenuCommandKind.OpenCharacterEditor && (menu.Window != AreaMenuWindow.NewCharacter || menu.Creation is null))) MainMenuCommand(() => command);
    }

    /// <summary>ARC-DEV-387: a save chosen in the menu (Last Save, a row of the load window) while no scene stands: the save is read for
    /// its map and that map loads as the scene the load runs on (<see cref="AreaSaveLaunch"/>); the menu or the load window stays and takes no
    /// input (<see cref="_menuLoadingSave"/>) until <see cref="FinishSaveSceneFlow"/>. Null when it began, else why nothing changed.</summary>
    private string? BeginSaveSceneFlow(string saveName, string prefix, AreaLoadPicture picture)
    {
        if (_sceneFlow is not null) return "a scene is loading";
        if (_launchArguments is not { } launch) return "the launch arguments are not known";
        var flow = new SceneFlowRequest(SceneFlowKind.LoadSave, -1, null, SaveName: saveName, SavePrefix: prefix);
        _sceneFlow = flow; _menuLoadingSave = true;
        // A start map load already in flight is given up now, not when the save's map begins (the save is resolved first): its publication must not attach the menu.
        _startLoadPending = false;
        _loadCancellation?.Cancel();
        _generation = _coordinator.BeginGeneration();
        GD.Print($"ARC-DEV-387 save chosen before any scene: its own map loads, not the start map save={saveName} startLoadInFlight={!_startLoadPending} (ms since start {Time.GetTicksMsec()})");
        // ARC-UI-1362: the original closes the map and opens the saved one with the clock turning: black with the clock from the choice until the save is in.
        // ARC-UI-3503: "Last Save" says a save is loading; the load window's save loads behind the window as it stands.
        BeginTransitionLoad(picture);
        _lastLoad = LoadSaveSceneFlowAsync(flow, launch, SaveLibrary.Slot(saveName));
        return null;
    }

    /// <summary>A save chosen in the main menu did not load. Its load window stays and says so; after "Last Save" the menu comes back with the same message (5001) and
    /// sound, where the original leaves its black loading screen up. The log says why; <paramref name="posts"/> is the game log's count before the attempt. (ARC-UI-6158)</summary>
    private void MenuLoadFailed(string? reason, int posts)
    {
        if (_menuLoadingSave) { _menuLoadingSave = false; ClearTransition(); }
        var told = AreaSaveMessages.LoadResult(SaveMessageTexts(), false);
        if (SaveListOpen || _mainMenu is not { } menu) { SaveListFailed(told, reason, posts); return; }
        GD.Print($"ARC-UI-6158 last save failed: {reason}");
        if (_messageLog.Posts == posts && AreaMessageLog.Sound(told.Kind) is { } sound) PlayInterfaceSound(sound, "last save failure");
        menu.Notice = told.Title; RenderMainMenu(); RefreshAreaStatus();
    }

    private async Task LoadSaveSceneFlowAsync(SceneFlowRequest flow, TerrainViewerArguments launch, GameSessionSaveSlot slot)
    {
        AreaSaveLaunchResult resolved;
        AreaSaveLaunchResult Read() => AreaSaveLaunch.Resolve(launch, slot);
        // A small damaged save can be refused before this await: the rest then runs inside the press that chose it.
        try { resolved = await (_saveReadForSelfTest is { } read ? read(Read) : Task.Run(Read)); }
        catch (Exception error) when (error is not OutOfMemoryException) { resolved = new(null, "the save's map could not be found: " + error.GetType().Name); }
        if (_exiting || !ReferenceEquals(_sceneFlow, flow)) return;
        if (resolved.Arguments is not { } next)
        {
            _sceneFlow = null;
            // The start map's load that the save flow gave up is owed again: the next New Game window begins it.
            _startLoadPending = true;
            MenuLoadFailed(resolved.Refusal, _messageLog.Posts);
            return;
        }
        GD.Print($"ARC-DEV-387 save's map found: {next.AreaMapName} (runtime map {resolved.RuntimeMap}) loads now");
        _sceneFlow = flow with { Map = next.AreaMapName, Places = resolved.Places };
        await LoadSceneFlowAsync(next);
    }

    /// <summary>The save's scene is published under the waiting menu or load window: the save loads into it. A load that did not take gives
    /// the window back with the original's message.</summary>
    private void FinishSaveSceneFlow(SceneFlowRequest flow)
    {
        _menuAwaitsScene = false; _menuLoadingSave = false;
        if (_mainMenu is null) { ClearTransition(); return; } // ARC-UI-1362: the screen never outlives the menu it began for
        var name = flow.SaveName!; var posts = _messageLog.Posts;
        if (QuickKeysActive && LoadGame(SaveLibrary.Slot(name), flow.SavePrefix ?? "Load ", MainMenuTables(), AreaLoadMessageRoute.Result, supersedePending: false))
        {
            GD.Print($"ARC-DEV-387 save loaded on its own map save={name} (ms since start {Time.GetTicksMsec()})");
            EndMainMenu("save " + name); EndSaveList(finished: true);
            // ARC-UI-1362: the save is in: the clock goes and the black gives the game back (a save that sent the hero to another map keeps it until that map is there).
            if (_mapHandoff is not { Kind: not MapHandoffKind.Stream }) ReleaseTransition();
            return;
        }
        ClearTransition();
        var why = QuickKeysActive ? _quickSaveStatus : "the save's scene has no game session";
        // The menu comes back over the scene the save opened on, as an early menu attaches to its scene.
        _menuAwaitsScene = true;
        AttachEarlyMenuToScene();
        MenuLoadFailed(why, posts);
    }

    /// <summary>The start scene failed to load under the early menu: the menu closes and the failure's screen is shown.</summary>
    private void EarlyMenuSceneFailed()
    {
        // ARC-DEV-387: the save's map did not load: the menu or the load window stays, saying so (the player can choose again, or start a new game, whose
        // start map is owed again); the failure's screen is shown under it.
        if (_menuLoadingSave)
        {
            _startLoadPending = true;
            MenuLoadFailed("the save's map did not load (" + _lastPublishedFailure + ")", _messageLog.Posts);
            return;
        }
        if (!_menuAwaitsScene) return;
        _menuAwaitsScene = false; _menuDeferred = null; _menuLoadingSave = false;
        GD.Print("ARC-DEV-381 early main menu closed: the start scene did not load");
        if (_mainMenu is not null) { _mainMenu.DropEditor(); _mainMenuPanel?.CloseView(); _mainMenu = null; }
        _mainMenuStatus = "closed: the start scene did not load";
        // The first opening is still owed: a later successful publication of the start scene opens the menu as before.
        _mainMenuShown = false;
    }
}
