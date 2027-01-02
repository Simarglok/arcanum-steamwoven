using Arcanum.Data.Area;
using Arcanum.Input;
using Arcanum.Input.Godot;
using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Arcanum.Scripting.Dialog;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>What <see cref="ViewerPad"/> asks of the client.</summary>
internal interface IViewerPadPort : IViewerPadMenuHost, IPadWorldHost, IPadNotePort, IViewerPadSlotsPort, IViewerPadTurnPort, IViewerPadCompanionsHost
{
    ControlSchemeSettings Controls { get; }
    /// <summary>The main menu, with the windows and movies that belong to it: the player has no game yet.</summary>
    bool BeforeGame { get; }
    bool AutomatedVisualRun { get; }
    bool WindowFocused { get; }
    void ConnectionChanged(long id, bool connected);
    void EndStickFollow();
    /// <summary>An event the game does not see was the player's: the frame rate does not rest.</summary>
    void PlayerActs();

    /// <summary>The screen the game shows now, as <see cref="PadPages"/> names it.</summary>
    string Screen { get; }
    /// <summary>The window of the open talk.</summary>
    AreaConversationPanel? Talk { get; }
    /// <summary>What the map calls the one who speaks in the open talk; null without a name.</summary>
    string? TalkName { get; }
    /// <summary>Where the hero and the one who speaks in the open talk stand, in pixels of the view; null when they are not both on the shown map.</summary>
    (Vector2 Hero, Vector2 Speaker)? TalkFeet { get; }
    /// <summary>How far the picture of the world stands higher than the view says, in pixels, and how far it can.</summary>
    double WorldLift { get; set; }
    double WorldLiftRoom { get; }
    /// <summary>Drops the choice of a target or of an order.</summary>
    void LeaveChoice();

    PadPauseSurface PauseSurfaces { get; }
    bool InTurnBasedRound { get; }
    bool WorldMenuPause { get; }
    void RecordPadPause(bool on);

    AreaTextFonts? TextFonts();
    AreaGameBarPanel? GameBar { get; }
    /// <summary>The quantity question stands where the prompt line would.</summary>
    bool QuantityAskedInStrip { get; }
    float RestCover { get; }
    Vector2 ViewSize { get; }
    void AddLayer(CanvasLayer layer);
    /// <summary>The canvas came or went: the pointer goes with it.</summary>
    void SyncPointer();
}

/// <summary>
/// The pad in the client: which device is in hand, the pad's layers (<see cref="PadStack"/>) and the prompt line. Every input event of any pad (never assumed to
/// be device 0), the mouse, the keyboard and the touch screen goes to the active-device tracker ("last meaningful input wins", 250 ms hysteresis). While the
/// mouse or keyboard is in hand the line is empty and the layers get nothing, so the original controls are unchanged (KM-01). With a pad in hand the layers
/// take its presses, unless the line Controls of the Options window keeps the original's windows (docs/input/controller-schemes.md); a screen without a layer of its own
/// leaves them to the original's window. What has a layer is drawn by <see cref="PadCanvas"/>.
/// </summary>
internal sealed class ViewerPad
{
    private readonly ViewerScene _scene;
    private readonly IViewerPadPort _client;
    private readonly ViewerPadMenu _menu;
    internal readonly ViewerPadPages _pages;
    internal readonly ViewerPadWorld _world;
    private readonly PadWorldPage _worldPage;
    private readonly PadTypingPage _typing;
    private readonly ViewerPadTalk _talk;
    internal ViewerPadTalk Talk => _talk;
    internal readonly ViewerPadChoice _choice;
    private readonly PadChoicePage _choicePage;
    private readonly PadNamesPage _names;
    internal readonly ViewerPadSlots _bar;
    private readonly PadSlotsPage _slots;
    private readonly PadTurnPage _turnPage;
    private readonly PadCompanionsPage _companionsPage;
    internal readonly ViewerPadActiveSpells _activeSpells;
    private readonly PadActiveSpellsPage _activePage;

    public ViewerPad(ViewerScene scene, IViewerPadPort client, ViewerPadWorld world, ViewerPadChoiceAsks choice, ViewerPadHud hud, ViewerPadPages pages)
    {
        (_scene, _client, _world, Hud, _pages) = (scene, client, world, hud, pages);
        _slots = new(_bar = new(scene, client, choice.Client, choice, this, world), () => Layers!, () => Controllers.Settings.Preferences.Holds);
        Turn = new(scene, client, choice.Client, world);
        _companionsPage = new(Companions = new(scene, client, client, choice.Client, this), () => Layers!);
        _choicePage = new(_choice = new(choice, world, Turn), _slots);
        _menu = new(client);
        _typing = new([.. _menu.Fields, new PadNoteText(client)]);
        _pages.PartOf(this);
        (Hud.Marks, Hud.Sees, Hud.Faces, Hud.Parts) = (() => client.FightMarks, who => who.IsHero || hud.Accompanies(who) || hud.KeyOf(who) is { } key && _world.Sees(key), hud.FacesIn(_world), _parts);
        _sheet = new(scene, pages.InterfacePicture, hud.FacesIn(_world));
        Hud.Picture = name => PadFaces.Read(name) is null ? _pages.Picture(name) : Hud.Faces!.Picture(name);
        _world.PartOf(this);
        Put = new(new ViewerPadPut(scene, client, choice.Client, _bar, this), () => Layers!, () => Controllers.Settings.Preferences.Holds);
        Papers = new(scene, choice.Client, this, world);
        _activePage = new(_activeSpells = new(scene, choice.Client, this, pages, () => client.FightMarks), () => Layers!);
        _worldPage = new(_world, client, _gait, () => Controllers.Settings.Preferences.Gait, _slots, _activePage);
        _names = new(_world, _worldPage, () => Layers!.Held(PadNamesPage.Id), id => Layers!.SetFocus(id), () => Layers!.Close(PadNamesPage.Id));
        _turnPage = new(Turn, _world, client, _worldPage, _slots);
        Layers = new(PadOriginalPage.Pages(() => _client.LeaveChoice(), _pages.Frame, [_worldPage, _turnPage, _choicePage, new PadTalkPage(_talk = new(this, client), id => Layers!.SetFocus(id), () => Layers!.Held(PadPages.Of(InterfaceMode.Dialog))), .. _menu.Pages, .. _pages.Pages]))
        {
            Menu = client.PressMenu, OpenPages = _pages.Frame.Open, Notice = () => _pages.Frame.Notice, Type = Type,
        };
    }

    internal ViewerScene Scene => _scene;
    internal IViewerPadPort Client => _client;
    internal void EndStickFollow() => _client.EndStickFollow();

    /// <summary>The finger on the layers; null until they were shown.</summary>
    internal ViewerPadTouch? Touch { get; private set; }

    private readonly PadGait _gait = new();

    /// <inheritdoc cref="PadGait.Chosen"/>
    internal bool? StickRuns(double tilt, double seconds = 0) { StickPushed = tilt > 0; return _gait.Chosen(tilt, Controllers.Settings, seconds); }

    /// <summary>A pad's stick moves the hero in this frame, not the keyboard.</summary>
    internal bool StickPushed { get; private set; }

    /// <summary>The line the stick keeps in this frame (the option Stick Walks, outside a round): true when it does, and then <paramref name="direction"/> is the direction he faces on it.</summary>
    internal bool KeepsCourse(HeldStickWalk walk, DiagnosticGridActor hero, Vec2 stick, bool inRound, ref NeighborDirection? direction)
    {
        var keeps = direction is not null && StickPushed && !inRound && Controllers.Settings is { Choice: ControlChoice.Gamepad, Preferences.AnyAngle: true };
        if (keeps) direction = walk.Course.Aim(stick.X, stick.Y); else walk.Course.Forget();
        hero.KeepFacing(keeps ? walk.Course.Facing : null);
        return keeps;
    }

    /// <summary>The option of the body that glides is on and the pad's interface chosen.</summary>
    internal bool Glides => Controllers.Settings is { Choice: ControlChoice.Gamepad, Preferences.Glides: true };

    /// <summary>The stick at a door.</summary>
    internal StickDoorPush Doors { get; } = new();

    /// <summary>The hero's turn of a round.</summary>
    internal ViewerPadTurn Turn { get; }

    /// <summary>Those who follow the hero, and the orders to them.</summary>
    internal ViewerPadCompanions Companions { get; }

    /// <summary>The written things that come to the hero.</summary>
    internal ViewerPadPapers Papers { get; }

    /// <summary>The layers of the pad's interface.</summary>
    public PadStack Layers { get; }

    /// <summary>Lays a thing, a spell or a skill on one of the ten buttons: <see cref="PadPutPage.Open"/> with its entry, from any page.</summary>
    public PadPutPage Put { get; }

    /// <summary>The values of the hero over the world.</summary>
    public ViewerPadHud Hud { get; }

    // The pad's frames since the last step, one for each change of its buttons, so a press shorter than a frame is not lost.
    private const int MostFrames = 32;
    private readonly GodotInputAdapter _adapter = new();
    private readonly List<PadFrame> _frames = [];
    private PadFrame _now;
    private int _pad = -1;
    private bool _played;
    private double _stepped;

    internal ControllerFoundation? _controllers;
    internal CanvasLayer? _promptLayer;
    internal PanelContainer? _promptPanel;
    // ARC-UI-2968: the strip's text is drawn in the original's text font (art 229) like the hover text; without the font (no game folder) it draws nothing.
    internal AreaArtTextBlock? _promptArt;
    private static readonly (byte R, byte G, byte B) PromptColour = (232, 232, 232);
    internal string _promptShown = string.Empty;
    internal AreaTextFonts? _promptFonts;
    /// <summary>
    /// A test's clock in seconds (the hysteresis and the pointer-from-pad windows need time to pass). Whatever value it begins at, <see cref="ControllerNow"/> goes on from where it stood, also when the test gives the clock back:
    /// a time some part of the pad still waits for would lie hours ahead otherwise.
    /// </summary>
    internal Func<double>? _controllerClockForSelfTest
    {
        get;
        set { var was = ControllerNow; field = value; _clockAhead += Math.Max(0, was - ControllerNow); }
    }
    private double _clockAhead; // zero in a game: only a test changes the clock
    internal Func<int, PadIdentity>? _padIdentityForSelfTest;

    /// <summary>The Deck runs the Windows package under Proton with its own Steam Input pad, so a host flag decides its glyphs (concept §0.3).</summary>
    private static bool HostIsSteamDeck => OS.GetEnvironment("SteamDeck") == "1";

    internal double ControllerNow => (_controllerClockForSelfTest?.Invoke() ?? Time.GetTicksMsec() / 1000.0) + _clockAhead;

    /// <summary>The foundation, made at first use (a start, a launcher test or a self-test with no start all reach it) from the settings the host holds.</summary>
    internal ControllerFoundation Controllers
    {
        get
        {
            if (_controllers is not null) return _controllers;
            _controllers = new ControllerFoundation(PadIdentityOf, HostIsSteamDeck, _client.Controls);
            GD.Print($"ARC-GPAD-1374 controllers controls={_controllers.Settings.Choice} prompts={_controllers.Settings.Prompts} steamDeckHost={HostIsSteamDeck}");
            return _controllers;
        }
    }

    /// <summary>Applies the settings the host holds (a start, a read of the settings file, a run-time switch).</summary>
    internal void ConfigureControllers() => Controllers.Apply(_client.Controls);

    // The six other slots stop a fight, and calm play goes on under them.
    internal bool PadPauseHeld => Controllers.HoldsPause(_client.PauseSurfaces | (Plays && (Layers.StopsWorld || _slots.IsOpen && _client.WeaponReady) ? PadPauseSurface.Radial : PadPauseSurface.None), _client.InTurnBasedRound);

    // The option that chooses the interface cannot be reached without a pad that works in the main menu.
    private bool LayersRule => Controllers.Settings.Choice == ControlChoice.Gamepad || _client.BeforeGame;

    /// <summary>The pad plays by the layers: a pad is in hand, and the original's windows are not chosen or the game has not begun.</summary>
    public bool Plays => Controllers.Device == ActiveDevice.Pad && LayersRule;

    /// <summary>The layers had the pad in the last frame too: the press that takes it in hand is not theirs.</summary>
    internal bool Played => _played;

    private readonly PadWindow _window = new();

    // The kit both canvases draw with: one theme at the size of the window.
    private readonly PadKitPictures _parts = new();
    private readonly ViewerPadSheetPictures _sheet;

    /// <summary>The game takes the whole window, never a 4:3 picture: the layers play, and have for as long as <see cref="PadWindow.Settles"/>.</summary>
    public bool WholeWindow => _window.Whole;

    /// <summary>What the original's windows still get of a pulse: all of the keyboard's, and of the pad's what no layer takes, in the world all but the layer's own buttons, never its Menu
    /// button, which the layers have on every screen, nor B at the first window of the main menu, where Escape may end the program; a show over that window has it. Null when nothing is left.</summary>
    public IntentFrame? Left(IntentFrame intent) => intent.SourceDeviceId < 0 || !LayersRule ? intent
        : !Plays && Types ? null // the letters come back, whatever is pressed
        : !Plays ? intent with { Settings = false, Confirm = intent.Confirm && !OnlyWakes, Cancel = intent.Cancel && !(Screen == PadPages.Menu && _menu.Menu is { Window: AreaMenuWindow.Main }) } // the press that takes the pad in hand
        : Layers.Top == _worldPage ? intent with { Settings = false, Confirm = false, Cancel = false }
        : !Layers.LeavesInputToOriginal ? null : intent with { Settings = false, Confirm = intent.Confirm && !Layers.RefusesA, Cancel = intent.Cancel && !Layers.TakesBack };

    // With LT the world goes on under the slots.
    private bool InWorld => (Layers.Top == _worldPage || Layers.Top == _slots) && !InTurn;
    // The left stick moves the marker there and never walks, not under the slots either.
    private bool InTurn => Layers.Layers[0] == _turnPage;

    // The mouse or a key is in hand and the box on screen asks for something that would be lost, or a talk waits for an answer: A by habit is no answer, it only
    // takes the pad in hand.
    private bool OnlyWakes => !Plays && LayersRule && (_menu.Question is { } question ? question.FirstLoses : TalkWaits);
    private bool Types => _menu.Question is null && _pages.Amount is null && _typing.Asked;
    private bool TalkWaits => Screen == PadPages.Of(InterfaceMode.Dialog) && _client.Talk is { IsOpen: true, Conversation.Phase: DialogConversationPhase.AwaitingSelection };

    // A stick pushed while a layer lay over the world does nothing there until it was let go.
    private bool _stickWaits, _viewWaits;

    /// <summary>What the world gets of the pad's sticks: nothing while a layer of the pad lies over it, such as a question, whose focus they move, or while a page is open, also the pane of spells, which leaves the world free.</summary>
    public IntentFrame Sticks(IntentFrame intent)
    {
        if (intent.SourceDeviceId < 0) return intent;
        if (Plays && !InWorld && (!Layers.LeavesInputToOriginal || PadPageFrame.TabOf(Layers.Top.Layer.Id) is not null)) (_stickWaits, _viewWaits) = (true, Layers.Top != _names && Layers.Top != _choicePage && Layers.Top != _turnPage && !(InTurn && Layers.Top == _slots));
        else if (!Plays || intent.SourceDeviceId == _pad && !intent.ActorActive && !(_viewWaits && intent.CameraActive)) (_stickWaits, _viewWaits) = (false, false);
        // Under the names the right stick still moves the view, and they go with it; so it does over the choice of a target, who may stand out of the view. It goes on when they close.
        return !_stickWaits ? intent : !_viewWaits ? intent with { Movement = default, StickTilt = 0, ActorActive = false }
            : intent with { Movement = default, StickTilt = 0, CameraPan = default, ActorActive = false, CameraActive = false };
    }

    /// <summary>A test's stand-in for the pads connected to the machine.</summary>
    internal int[]? _hostPadsForSelfTest;

    /// <summary>The pads connected to the machine.</summary>
    private IEnumerable<int> HostPads() => _hostPadsForSelfTest ?? ConnectedPads.Ids;

    /// <summary>ARC-DEV-3487: the pads the world reads. An automated run reads none of the machine's: its pads are the simulated ones its test
    /// selects. A connected pad otherwise becomes the reducer's active device, a test frame (simulated sticks only) is then incomplete and the
    /// safety gate never opens.</summary>
    internal IEnumerable<int> LivePads() => _client.AutomatedVisualRun ? [] : HostPads();

    /// <summary>ARC-DEV-3487: an event of a pad of the machine, in an automated run. ARC-DEV-3675: told by the id's range, not by the pads
    /// connected now, so a late event of an unplugged pad is dropped too; a test's events carry the simulated ids above the range.</summary>
    internal bool IgnoredHostPadEvent(InputEvent input)
        => _client.AutomatedVisualRun && input is InputEventJoypadButton or InputEventJoypadMotion && input.Device < TerrainViewerApp.MachinePadIdCount;

    /// <summary>ARC-DEV-3675: the engine's notification that a pad of the machine came or went; an automated run reads none of them. A test
    /// tells the world of its simulated pads through <c>WorldConnectionChanged</c> itself.</summary>
    internal void MachinePadConnectionChanged(long id, bool connected)
    {
        if (!connected && id == _pad) ForgetPad(); // no release comes for what it held
        if (!_client.AutomatedVisualRun) _client.ConnectionChanged(id, connected);
    }

    private PadIdentity PadIdentityOf(int device)
        => _padIdentityForSelfTest?.Invoke(device) ?? new PadIdentity(global::Godot.Input.GetJoyName(device), global::Godot.Input.GetJoyGuid(device));

    /// <summary>One event of any device to the tracker. Only meaningful input counts: a pad button press, a pad axis (the tracker drops drift), a
    /// key press, a mouse click or motion, a touch.</summary>
    internal void ObserveControllerInput(InputEvent input)
    {
        var controllers = Controllers;
        var now = ControllerNow;
        if (input is InputEventMouseButton { Pressed: true } or InputEventScreenTouch { Pressed: true }) _client.EndStickFollow();
        // The engine's own mouse of a finger comes before the finger itself, which tells what is needed.
        if (input is InputEventMouse && input.Device == InputEvent.DeviceIdEmulation) return;
        switch (input)
        {
            case InputEventJoypadButton { Pressed: true } button: controllers.Observe(DeviceSignal.PadButton(now, button.Device)); break;
            case InputEventJoypadMotion motion: controllers.Observe(DeviceSignal.PadAxis(now, motion.AxisValue, motion.Device)); break;
            case InputEventKey { Pressed: true, Echo: false }: controllers.Observe(DeviceSignal.Key(now)); break;
            case InputEventMouseMotion motion: controllers.Observe(DeviceSignal.MouseMotion(now, new Vec2(motion.Position.X, motion.Position.Y), new Vec2(motion.Relative.X, motion.Relative.Y))); break;
            case InputEventMouseButton { Pressed: true } click: controllers.Observe(DeviceSignal.MouseClick(now, new Vec2(click.Position.X, click.Position.Y))); break;
            // A finger uses the layers as they stand there and takes the pad from nobody's hand.
            case InputEventScreenTouch touch when Plays: controllers.Touched(now, new Vec2(touch.Position.X, touch.Position.Y)); break;
            case InputEventScreenDrag drag when Plays: controllers.Touched(now, new Vec2(drag.Position.X, drag.Position.Y)); break;
            case InputEventScreenTouch { Pressed: true } touch: controllers.Observe(DeviceSignal.Touch(now, new Vec2(touch.Position.X, touch.Position.Y))); break;
            case InputEventScreenDrag drag: controllers.Observe(DeviceSignal.Touch(now, new Vec2(drag.Position.X, drag.Position.Y))); break;
        }
        ObservePad(input);
    }

    // Before anything is laid out with it, so that no part of a frame has the colours of the other theme.
    private void FollowTheme()
    {
        if (!PadKitFiles.Follow(Controllers.Settings.Preferences.Theme)) return;
        _client.MenuThemeChanged();
        if (_parts.Count > 0) _parts.Fit(PadPicture.Place(_client.ViewSize.X, _client.ViewSize.Y).Scale);
    }

    /// <summary>Once a frame: a device change that stood for the hysteresis shows, and the prompt line follows the device in hand.</summary>
    internal void SyncControllerPrompts()
    {
        var controllers = Controllers;
        controllers.Update(ControllerNow);
        FollowTheme();
        // The parts are ready before the first press, so taking the pad in hand does not wait for them.
        if (_parts.Count == 0 && ConnectedPads.Ids.Length > 0) _parts.Fit(PadPicture.Place(_client.ViewSize.X, _client.ViewSize.Y).Scale, ahead: true);
        _window.Update(Plays, ControllerNow);
        _pages.Follow();
        PlayLayers();
        _client.PadPlays(Plays);
        // Set before a talk opens too, so with the pad in hand it is never seen in the original's window first. Behind a screen without a layer that window stands there.
        if (_client.Talk is { } talk) talk.StandsBack = Plays && (!talk.IsOpen || Layers.Layers[0] is PadTalkPage);
        _pages.StandBack(Plays, Layers.Layers[0]);
        if (_pages.Reading is { } document) document.StandsBack = Plays && (!document.IsOpen || Layers.Layers[0] is PadReadingPage { ShowsPicture: false });
        if (controllers.PauseChanged(PadPauseHeld && !_client.WorldMenuPause) is { } paused) _client.RecordPadPause(paused);
        // A press of this frame may have chosen another one.
        FollowTheme();
        var text = ShowCanvas() ? string.Empty : LayerPrompts();
        PlacePromptStrip();
        // The fonts are read once a module and only when a strip shows (a start with the mouse in hand reads nothing).
        var fonts = text.Length == 0 ? null : _client.TextFonts();
        if (text == _promptShown && ReferenceEquals(fonts, _promptFonts)) return;
        (_promptShown, _promptFonts) = (text, fonts);
        if (text.Length == 0) { if (_promptPanel is not null) _promptPanel.Visible = false; return; }
        EnsurePromptStrip();
        if (fonts is null) { _promptArt!.Set([]); _promptPanel!.Visible = false; return; }
        var (placed, _, _) = AreaTextFontLayout.Block(fonts.Text.Font, fonts.TextLineHeight, text);
        _promptArt!.Set([new(fonts.Text, fonts.TextLineHeight, placed.Lines, 0, 0, PromptColour)]);
        _promptPanel!.Visible = true;
        PlacePromptStrip();
    }

    // The state of the pad in hand, from its events. Another one takes its place by a press or a clear move, as the tracker has it; its drift does nothing.
    private void ObservePad(InputEvent input)
    {
        if (input is not (InputEventJoypadButton or InputEventJoypadMotion)) return;
        if (Controllers.PadDeviceId != _pad) { ForgetPad(); _pad = Controllers.PadDeviceId; }
        if (input.Device != _pad) return;
        var raw = _adapter.Map(input, true);
        var frame = new PadFrame(raw.ControllerButtons, raw.LeftTrigger, raw.RightTrigger) { LeftStick = raw.LeftStick, RightStick = raw.RightStick };
        if ((frame.Buttons != _now.Buttons || Pull(frame) != Pull(_now)) && _frames.Count < MostFrames) _frames.Add(frame);
        _now = frame;
    }

    // How far the triggers are pulled as far as a press goes by it, so a short pull between two frames is not lost.
    private static (int, int) Pull(PadFrame frame)
    {
        static int Of(double trigger) => trigger >= PadActions.TriggerPress ? 2 : trigger >= PadActions.TriggerRelease ? 1 : 0;
        return (Of(frame.LeftTrigger), Of(frame.RightTrigger));
    }

    // Without a running game there is no world to play in, only the menus.
    private string Screen => _pages.Frame.Screen(_client.Screen) is var screen && (_scene.Session is not null || screen is PadPages.Menu or PadPages.Saves or PadPages.NewCharacter or PadPages.Movie or PadPages.Slides)
        ? screen == PadLayer.World && Turn.InRound ? PadPages.Turn : screen : PadPages.OutsidePanel;

    /// <summary>What the game waits for now: the answer to a box of the menu, else how many of a pile go, else a text.</summary>
    private IPadPage? Question => (IPadPage?)_menu.Question ?? (IPadPage?)_pages.Amount ?? (Types ? _typing : null);

    /// <summary>A box that owns every button gives the pad's to the layers, which show its question. False: the box is the one on screen and answers by itself, but for an A that would lose something.</summary>
    internal bool TakesPress(InputEvent input)
    {
        if (!Plays && !(OnlyWakes && input is InputEventJoypadButton { ButtonIndex: JoyButton.A })) return false;
        if (!IgnoredHostPadEvent(input)) ObserveControllerInput(input);
        return true;
    }

    private void ForgetPad() { _adapter.Clear(); _frames.Clear(); _now = default; Layers.Changed(); }

    // Once a frame: the layers follow the screen of the game and get what the pad did since the last frame.
    private void PlayLayers()
    {
        var now = ControllerNow;
        var seconds = Math.Clamp(now - _stepped, 0, .25);
        _stepped = now;
        var plays = Plays && _client.WindowFocused;
        if (plays != _played) { _played = plays; if (plays) { Layers.Changed(); _frames.Clear(); } else ForgetPad(); }
        // Without the window's focus or with the mouse in hand nothing is pressed, but the layers still follow the screen and the question of the game, so a new
        // question never meets the focus of the last one.
        if (!plays) Touch?.Forget();
        if (!plays) { _frames.Clear(); if (LayersRule) Layers.Follow(Screen, Question); return; }
        Layers.Play(Screen, _frames, _now, Controllers.Settings.Preferences.Holds, seconds, Question);
        _frames.Clear();
        Layers.Follow(Screen, Question);
        if (Touch is null) _client.AddLayer(Touch = new(this));
        Touch.Play(now);
        Layers.Follow(Screen, Question);
    }

    /// <summary>The world has moved in this frame: the target in it is read, and its name stands where the target is drawn now.</summary>
    internal void FollowWorld(double seconds)
    {
        Papers.Step(seconds);
        FollowLateWindow();
        var world = Plays && Layers.Layers[0] == _worldPage;
        var turn = Plays && InTurn;
        _world.Update(world || turn, InWorld, (_now.Buttons & ControllerButtons.A) != 0, ControllerNow, seconds, turn);
        Turn.Update(turn, ControllerNow);
        // Another one's turn, or the hero acts: what was open for an order goes.
        if (turn && !Turn.Acts) { _world.Ask(null); OpenTargetMenu(false); Layers.Close(PadNamesPage.Id); Layers.Close(PadActiveSpellsPage.Id); }
        if (Layers.Top == _worldPage.Question && !_worldPage.Question.Asked) _world.Ask(null);
        if (TargetMenuOpen && _world.Target is null) OpenTargetMenu(false);
        // With the mouse or a key in hand the player goes on without them.
        if (!Plays) { Layers.Close(PadNamesPage.Id); Layers.Close(PadSlotsPage.Id); Layers.Close(PadCompanionsPage.Id); Layers.Close(PadActiveSpellsPage.Id); }
        if (!_choice.Opens) _bar.ChoiceClosed();
        var choice = Plays && Layers.Layers[0] == _choicePage;
        _choice.Update(choice, ControllerNow);
        if (world || choice || turn) ShowCanvas();
    }

    // A window the game itself opened in this frame, after the layers were played (a talk that ended for a trade, a map whose files are read now): its page stands there in the same frame.
    // Else the original's window would be drawn first, and for as long as the opening takes.
    private void FollowLateWindow()
    {
        if (!LayersRule || Screen is var screen && screen == Layers.Layers[0].Layer.Id) return;
        Layers.Follow(screen, Question);
        ShowCanvas();
    }

    /// <summary>The object the pad means in the world now, for the ring and the light it gets there; null without one and at a cell of the ground.</summary>
    internal AreaObjectKey? MarkedTarget => _choice.Marked ?? _world.Target?.Key;

    /// <summary>The same for the ring and the light alone: one that the marks of a fight show at its own picture has neither, while anything of that picture is seen.</summary>
    internal AreaObjectKey? RingedTarget(TerrainCanvas? canvas) => (_choice.View is { } choice ? choice.Target : Turn.View?.Target) is { Marked: true } && !TargetCovered(canvas) ? null : MarkedTarget;

    /// <summary>What is drawn over that object hides it, the hero too, or did a moment ago.</summary>
    internal bool TargetCovered(TerrainCanvas? canvas) => _ringCover.Over(MarkedTarget, ControllerNow, key => canvas?.AreaBodyHidden(key) == true);
    private readonly PadRingCover _ringCover = new();

    /// <summary>The scene on screen goes away, for another window of the same map or for another map.</summary>
    internal void LeaveMap(bool windowMove)
    {
        if (windowMove) { _world.WindowMoved(); _choice.WindowMoved(); Turn.WindowMoved(); return; }
        _world.Ask(null); OpenTargetMenu(false); Layers.Close(PadNamesPage.Id); Layers.Close(PadCompanionsPage.Id); Layers.Close(PadActiveSpellsPage.Id); _world.Clear(); Turn.Clear(); _choice.Close();
    }

    /// <summary>The question before an attack is open.</summary>
    internal bool AsksAttack => Layers.Layers.Contains(_worldPage.Question);

    /// <summary>The question before an attack on somebody who is no foe comes or goes.</summary>
    internal void AskAttack(bool open) => Ask(_worldPage.Question, open);

    /// <summary>A question of the pad's own comes over the page on screen or goes. The harmless answer has the focus.</summary>
    internal void Ask(PadQuestionPage question, bool open)
    {
        if (!open) { Layers.Close(question.Layer.Id); return; }
        Layers.Open(question);
        Layers.SetFocus(PadQuestionPage.Second);
    }

    /// <summary>The menu of the target is open, also under the question before an attack.</summary>
    internal bool TargetMenuOpen => Layers.Layers.Contains(_worldPage.Menu);

    /// <summary>The menu of the target comes or goes.</summary>
    internal void OpenTargetMenu(bool open)
    {
        if (open) Layers.Open(_worldPage.Menu); else Layers.Close(_worldPage.Menu.Layer.Id);
    }

    /// <summary>The names of what is near while they lie over the world; null otherwise.</summary>
    internal PadNamesPage? Names => Layers.Layers.Contains(_names) ? _names : null;

    /// <summary>What the slots cover that LT brought.</summary>
    internal IEnumerable<PadBox> SlotBoxes => _slots.IsOpen ? _slots.Elements().Select(element => element.Box) : [];

    /// <summary>The message the log told last.</summary>
    internal object? LastPosted => _pages.LastPosted;

    /// <summary>Says something beside the prompts for some seconds.</summary>
    internal void Tell(string text) => _pages.Frame.Tell(text);

    /// <summary>Whether the pad's notice tells what came of this attempt at a pocket, so nothing else has to; asked once, when it was made. With another device in hand by then the pad tells nothing.</summary>
    internal bool TellsPocket(string item, bool plant) => _pages.TellsPocket(item, plant, Plays);

    /// <summary>The bag's page ordered the repair being made, and its notice tells what came of it.</summary>
    internal bool TellsRepair => _pages.TellsRepair;

    /// <summary>The names come, with the focus on the target.</summary>
    internal void OpenNames(AreaObjectKey? target)
    {
        Layers.Open(_names);
        _names.Begin(target);
    }

    /// <summary>The companions and their orders come.</summary>
    /// <param name="who">Whom the orders are for at first; null: everyone.</param>
    internal void OpenCompanions(string? who)
    {
        if (!Companions.Any) return;
        _companionsPage.Begin(who);
        Layers.Open(_companionsPage);
        Layers.SetFocus(PadCompanionsPage.First);
    }

    private PadLook? _look;
    private PadPreferences? _lookOf;
    private PadType? _type;

    /// <summary>The size of the text and the margin the player chose. It counts at once.</summary>
    internal PadLook Look
    {
        get
        {
            var chosen = Controllers.Settings.Preferences;
            if (_look is null || !ReferenceEquals(_lookOf, chosen)) (_look, _lookOf) = (PadLook.Of(chosen), chosen);
            return _look;
        }
    }

    /// <summary>How wide a text of this usual size is in the look.</summary>
    internal double Measure(string text, double size, bool heavy) => EnsureCanvas().Measure(text, size * Look.Text, heavy);

    private PadType Type() => _type is { } type && type.Look == Look && type.Family == Controllers.PadFamily ? type : _type = new(Look, EnsureCanvas().Measure, Controllers.PadFamily);

    /// <summary>What the pad's layers are drawn on; null until the first one is.</summary>
    internal PadCanvas? Canvas { get; private set; }

    internal PadCanvas EnsureCanvas()
    {
        if (Canvas is null) _client.AddLayer(Canvas = new() { Parts = _parts, Picture = name => Turn.Marks.Picture(name) ?? _sheet.Picture(name, ControllerNow, PadPicture.Place(_client.ViewSize.X, _client.ViewSize.Y).Scale) ?? _pages.Picture(name), Land = _pages.TownMap.Draw });
        return Canvas;
    }

    // The picture follows the device in hand: with the pad the layers stand there, with the mouse or a key the original interface (a finger keeps the pad in hand), and so it does on a
    // screen without a layer of its own. Nothing opens or closes by it. True while the layers are drawn, with their prompts.
    private bool ShowCanvas()
    {
        var shows = Plays && !Layers.LeavesInputToOriginal;
        Canvas?.InGame(Arcanum.World.ObjectMark.Of(_scene.Session));
        var near = Plays && (Layers.Top == _worldPage || Layers.Top == _turnPage);
        if (Plays) _bar.Empty.Step(Controllers.Settings.Preferences.EmptySlots, _scene.Session is { } session ? Arcanum.World.ObjectMark.Of(session) : null, _bar.Slots, Layers.Screen, Layers.Top.Layer.Id, near && _bar.NearShown && Hud.Stands, ControllerNow);
        if (Plays) _activeSpells.Step(near && Hud.Stands, Layers.IsOpen(PadActiveSpellsPage.Id));
        Hud.Sync(Plays, Layers, ControllerNow, 1 - _client.RestCover, Layers.Notice?.Invoke(), near ? NearSlots() : [], _bar.Empty.Strength, Controllers.PadFamily, Look,
            Turn.Lamps is { Cue: null } own && _choice.View is not null ? own with { Takes = _choice.Points, Way = _choice.Way, Act = _choice.Act } : Turn.Lamps,
            _activeSpells.Active, near && _world.Holds && Layers.Top.Can(PadWorldPage.Active, null));
        _talk.LiftWorld(Plays, shows && Layers.Layers[0] is PadTalkPage);
        (Layers.LineFrom, Layers.LineRaise) = (Hud.LineEnd(Look), Hud.Stands ? Look.Raise : 0);
        if (shows) { EnsureCanvas().Below = Hud.Stands ? Hud.Canvas : null; Canvas!.Show(Layers, Controllers.PadFamily, Controllers.Settings.Preferences.Holds, Layers.Question is null && !Layers.IsOpen(PadRestPassing.Id) ? 1 - _client.RestCover : 1); }
        else Canvas?.Clear();
        var choosing = Layers.Layers[0] == _choicePage;
        Turn.Marks.Show(!shows ? null : choosing ? _choice.View?.Marks : Layers.Layers.Contains(_turnPage) ? Turn.View?.Marks : null, shows && (choosing ? _choice.View?.Marks is not null : Layers.Layers.Contains(_turnPage)),
            choosing ? _choicePage.Blade : _turnPage.Blade, ControllerNow);
        _pages.LandMap.StandBack(shows && Layers.Layers[0] is PadLandMapPage or PadTownMapPage);
        var hides = shows && Layers.Top != _worldPage || (shows || Hud.Stands) && !Controllers.CursorVisible(ControllerNow);
        if (HidesPointer != hides) { HidesPointer = hides; _client.SyncPointer(); }
        return shows;
    }

    private (IReadOnlyList<PadSlot> Of, bool Shown, bool Empty, GlyphFamily Family, PadLook Look, IReadOnlyList<PadElement> Elements)? _near;

    // Laid out anew only when the slots were read again.
    private IReadOnlyList<PadElement> NearSlots()
    {
        var (slots, shown, empty, family) = (_bar.Slots, _bar.NearShown, _bar.EmptyShown, _bar.Family);
        if (_near is not { } near || !ReferenceEquals(near.Of, slots) || near.Shown != shown || near.Empty != empty || near.Family != family || near.Look != Look) _near = near = (slots, shown, empty, family, Look, _slots.Near);
        return near.Elements;
    }

    /// <summary>The pointer belongs to the mouse: over a layer there is none, and in the world and beside the HUD only while a trackpad or the gyro moves it. By the last frame.</summary>
    internal bool HidesPointer { get; private set; }

    // The prompts of the top layer as the line of the original's font; empty when the layers do not play or name no button.
    private string LayerPrompts() => !Plays ? string.Empty
        : string.Join(" | ", Layers.Prompts(Controllers.PadFamily, Controllers.Settings.Preferences.Holds).Select(prompt => prompt.Line).Prepend(Layers.Notice?.Invoke() ?? string.Empty).Where(line => line.Length > 0));

    /// <summary>ARC-UI-2615: while the bars show, the line lies inside the bottom strip's message window, along its lower edge (not across the window's frame), and is unseen while the quantity window asks
    /// there or in the opening shop; without the bars it stands at the screen's bottom.</summary>
    private void PlacePromptStrip()
    {
        if (_promptPanel is null) return;
        var bar = _client.GameBar is { Visible: true } shown ? shown : null;
        var (shift, bottom) = (0f, -6f);
        if (bar is not null)
        {
            var view = _client.ViewSize;
            var (origin, scale) = bar.ScreenFrame(view);
            var (x, y, width, height) = AreaMessageLayout.Window;
            (shift, bottom) = (origin.X + (x + width / 2f) * scale - view.X / 2, origin.Y + (y + height - 1) * scale - view.Y);
        }
        _promptPanel.OffsetLeft = _promptPanel.OffsetRight = shift;
        _promptPanel.OffsetTop = _promptPanel.OffsetBottom = bottom;
        _promptPanel.Modulate = _client.QuantityAskedInStrip ? new Color(1, 1, 1, 0)
            : new Color(1, 1, 1, 1 - _client.RestCover); // ARC-UI-5434: the line stands on layer 90, above the rest's cover
    }

    internal void EnsurePromptStrip()
    {
        if (_promptLayer is not null) return;
        _promptLayer = new CanvasLayer { Name = "ControllerPrompts", Layer = 90 };
        _promptPanel = new PanelContainer { Name = "PromptStrip", MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        _promptPanel.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
        _promptPanel.GrowHorizontal = Control.GrowDirection.Both;
        _promptPanel.GrowVertical = Control.GrowDirection.Begin;
        _promptPanel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(14 / 255f, 16 / 255f, 22 / 255f, .82f),
            ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 3, ContentMarginBottom = 3,
        });
        _promptArt = new AreaArtTextBlock { Name = "PromptText", FitContent = true };
        _promptPanel.AddChild(_promptArt); _promptLayer.AddChild(_promptPanel); _client.AddLayer(_promptLayer);
    }
}
