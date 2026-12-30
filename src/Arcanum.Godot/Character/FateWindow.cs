using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>What the Fate Point window asks of the client around it. The client is the one that answers.</summary>
internal interface IFateWindowPort
{
    /// <summary>The self-test runs without a game folder, so no art is read.</summary>
    bool SelfTest { get; }
    bool HeroDead { get; }
    /// <summary>A key of the game view reaches the world: the window has the focus and no palette, dialog, window or other control owns the input.</summary>
    bool WorldTakesKeys { get; }
    bool SaveListOpen { get; }
    bool QuitAsking { get; }
    bool HeroDeathCovering { get; }
    bool OptionsOpen { get; }
    /// <summary>The mark of the game that a running load brings to the map it opens; null while no load carries one.</summary>
    ObjectMark? CarriedGame { get; }
    /// <summary>Any other window, the menu or a talk is open.</summary>
    bool OtherWindowOpen { get; }
    void AddLayer(CanvasLayer layer);
    void PlayBarSound(int id, string what);
    /// <summary>The line the bars show about the last press.</summary>
    void ShowBarNotice(string text);
    void RefreshStatus();
}

/// <summary>
/// The Fate Point window over a running game (original 0x56FC70, art 292; docs/rendering/terrain-viewer.md#fate-point-window-arc-ui-1112, ledger FW1–FW6). The
/// bar's Fate Points button and the key F run one function (0x56FBF0): an open window closes, otherwise it opens for a living hero. The window has twelve toggle
/// buttons, one for each fate kind: a press that turns one on arms the kind (GameSessionOwner.ArmHeroFate: a point is spent; the full heal is applied at once),
/// turning it off undoes it (UndoHeroFate: the point comes back). The buttons follow the hero's armed kinds after each answer and each frame, so a refused press
/// pops back and a kind used by an event (or the full heal) pops up. Space closes the window (0x56FE70). The window is no interface mode of the stack (the
/// original's modes are the 21 of SA37): it stays while the world runs and over every other window, the dialog, the Esc menu, a map change and a teleport (FW5),
/// also while the next map loads and the scene holds no game.
/// It closes on the button, F and Space, when the Options window, a Load or Save screen or the quit question comes up, five seconds after the hero died (the
/// death screen), when a save is loaded and when the session is replaced.
/// </summary>
internal sealed class FateWindow(ViewerScene scene, IFateWindowPort port) : IViewerWindow
{
    private readonly ViewerScene _scene = scene;
    private readonly IFateWindowPort _port = port;
    private CanvasLayer? _layer;
    private Task<AreaFateContent>? _contentTask;
    private string? _module;
    private ObjectMark? _session;
    private string? _notice;
    private bool _othersWereOpen;

    /// <summary>The drawn window; null until the first opening.</summary>
    internal AreaFateView? View { get; private set; }
    /// <summary>The art and the lines; null while they read.</summary>
    internal AreaFateContent? Content { get; private set; }
    /// <summary>The arm and undo calls and their answers, newest last, for the self-test and the smoke.</summary>
    internal List<(int Kind, bool Arm, GameSessionDisposition Disposition, GameSessionFailure Failure)> Log { get; } = [];
    /// <summary>The window lies above every other one, so Space closes it.</summary>
    internal bool OnTop { get; set; } = true;

    public bool IsOpen => View is { Visible: true };
    /// <summary>There is a game on a shown map, so the button and the key belong to the window.</summary>
    public bool Active => _scene.Session is not null && _scene.Mode == TerrainViewerMode.Area;

    /// <summary>Closes for every reason but another window: that one opens beside it (FW5).</summary>
    public void Close(WindowCloseReason reason)
    {
        if (reason != WindowCloseReason.OtherWindowOpens) CloseFate();
    }

    /// <summary>Nothing at once: a load leaves the scene without a game, and <see cref="Sync"/> closes the window in the next frame, unless the load carries the game to another map.</summary>
    public void SceneClosed() { }

    /// <summary>Nothing at once: <see cref="Sync"/> closes it in the next frame, as it sees another game than the one it was opened in.</summary>
    public void SessionReplaced() { }

    /// <summary>Stays open: the hero walks on, and the window shows nothing of the map.</summary>
    public void MapWindowMoved() { }

    /// <summary>Starts reading the window's art and lines for this module (once; a reload, the cave or a map transfer reuses them).</summary>
    public void Bind(TerrainViewerArguments arguments)
    {
        if (_module == arguments.ModulePath && _contentTask is not null) return;
        _module = arguments.ModulePath; Content = null;
        View?.CloseView();
        View?.ClearArt();
        var module = arguments.ModulePath;
        _contentTask = _port.SelfTest || module is null ? Task.FromResult(AreaFateContent.Empty("self-test: no game folder"))
            : Task.Run(() => AreaFateContent.Load(module));
    }

    internal AreaFateContent? AdoptContent()
    {
        if (Content is null && _contentTask is { IsCompleted: true } task)
        {
            Content = task.IsCompletedSuccessfully ? task.Result : AreaFateContent.Empty("load threw " + (task.Exception?.GetBaseException().GetType().Name ?? "cancelled"));
            GD.Print($"ARC-UI-1112 fate window art ready={Content.Ready} {Content.Detail}");
            if (View is not null) View.CloseView();
        }
        return Content;
    }

    /// <summary>The view, made on first use and given its art once it has read; null while it has not (or did not).</summary>
    private AreaFateView? ViewOrNull()
    {
        if (AdoptContent() is not { Ready: true } content) return null;
        if (View is null)
        {
            _layer = new CanvasLayer { Layer = 4, Name = "FateLayer" };
            View = new AreaFateView();
            _layer.AddChild(View);
            _port.AddLayer(_layer);
            View.KindToggled += OnKindToggled;
            View.SoundRequested += id => _port.PlayBarSound(id, "fate button");
        }
        if (!View.ArtSet)
        {
            var frames = AreaFateLayout.ArtNumbers.Where(number => number != AreaFateLayout.FontArt)
                .ToDictionary(number => number, number => content.Art[number].Frames.Select(frame => (Texture2D)InterfaceHd.Texture(frame, premultipliedAlpha: true)).ToArray());
            View.SetArt(frames, new AreaArtFontFace(content.Art[AreaFateLayout.FontArt].Frames), content.Texts);
        }
        return View;
    }

    /// <summary>The Fate Points button and the key F (0x56FBF0): closes an open window; otherwise opens it for the living hero.</summary>
    public void Toggle(string source)
    {
        var toggle = AreaFateWindowRules.Decide(IsOpen, _scene.Session?.QueryHero() is not null, _port.HeroDead);
        GD.Print($"ARC-UI-1112 fate window {source} {toggle}");
        switch (toggle)
        {
            case AreaFateWindowRules.Toggle.Closed: CloseFate(); return;
            case AreaFateWindowRules.Toggle.RefusedNoHero: _notice = "fate points: needs a hero"; break;
            case AreaFateWindowRules.Toggle.RefusedDead: _notice = "fate points: not for a dead hero"; break;
            default:
                if (ViewOrNull() is not { } view)
                {
                    _notice = Content is null ? "fate points: the window's art is still reading" : "fate points: the window's art did not read";
                    break;
                }
                _notice = null;
                _session = ObjectMark.Of(_scene.Session);
                view.Open();
                OnTop = true; _othersWereOpen = _port.OtherWindowOpen;
                ApplyStacking();
                view.Follow(_scene.Session!.QueryHeroFate());
                break;
        }
        if (_notice is not null) _port.ShowBarNotice(_notice);
        _port.RefreshStatus();
    }

    /// <summary>The hero's points and armed kinds while the window is open.</summary>
    public FateState? Fate => IsOpen ? _scene.Session?.QueryHeroFate() : null;

    /// <summary>A press on the button of a kind, as a click on it.</summary>
    public void Press(FateKind kind)
    {
        if (Fate is not { } fate) return;
        View!.Follow(fate);
        View.Press((int)kind);
    }

    private void CloseFate()
    {
        View?.CloseView();
        _session = null;
        _notice = null;
    }

    /// <summary>A button was turned on (arms the kind) or off (undoes it, 0x56FE70); the buttons then follow the hero's fate, which pops a refused press back.</summary>
    private void OnKindToggled(int kind, bool on)
    {
        if (_scene.Session is not { } session || View is null) return;
        var result = on ? session.ArmHeroFate(session.Version, (FateKind)kind) : session.UndoHeroFate(session.Version, (FateKind)kind);
        Log.Add((kind, on, result.Disposition, result.Failure));
        GD.Print($"ARC-UI-1112 fate {(on ? "arm" : "undo")} kind={kind} {result.Disposition} {result.Failure} points={session.QueryHeroFate()?.Points}");
        View.Follow(session.QueryHeroFate());
        _port.RefreshStatus();
    }

    /// <summary>
    /// Per frame: the open window follows the hero's fate (a kind an event used pops up) and closes only on the original's close paths (ARC-UI-5101, ledger FW5):
    /// a replaced session or a world without the hero, the Options window, a Load or Save screen, the quit question, and the death reset (the death screen
    /// covers the game five seconds after the PC died, UI event 10, TerrainViewerHeroDeath). Every other window, the dialog, the Esc menu, a map change and a
    /// teleport leave it open; a dead hero keeps it for those five seconds.
    /// </summary>
    public void Sync()
    {
        if (!IsOpen || BetweenMaps && !ScreenTakesOver) return;
        if (_scene.Session is not { } session || !ReferenceEquals(_session, ObjectMark.Of(session)) || session.QueryHero() is null || ScreenTakesOver)
        {
            CloseFate();
            return;
        }
        SyncStacking();
        View!.Place();
        View.Follow(session.QueryHeroFate());
    }

    /// <summary>The scene is empty while a load carries the window's own game to the next map: the window keeps its state, there is nothing to follow and it takes no key.</summary>
    private bool BetweenMaps => _scene.Session is null && _session is not null && ReferenceEquals(_session, _port.CarriedGame);

    /// <summary>FW5: the Options, Load and Save screens, the quit question and the death screen close the window (0x541D40, 0x542200, 0x541710, 0x57D410 event 10).</summary>
    private bool ScreenTakesOver => _port.SaveListOpen || _port.QuitAsking || _port.HeroDeathCovering || _port.OptionsOpen;

    // ARC-UI-5101 (PROJECT, owner choice pending): the original's windows stack in creation order, so a window opened while the Fate window is up covers it, and the
    // Fate window opened over another window covers that. The viewer follows: the Fate layer is the topmost window layer when it was opened last and goes under the
    // windows when another one opens after it. A Space press belongs to the topmost window, so it closes the Fate window only while that is it.
    private void SyncStacking()
    {
        var others = _port.OtherWindowOpen;
        if (others && !_othersWereOpen) OnTop = false;
        else if (!others) OnTop = true; // nothing is above it any more
        _othersWereOpen = others;
        ApplyStacking();
    }

    internal void ApplyStacking()
    {
        if (_layer is null) return;
        _layer.Layer = OnTop ? 4 : 3;
        if (OnTop && _layer.GetParent() is { } parent) parent.MoveChild(_layer, parent.GetChildCount() - 1);
    }

    /// <summary>The original key F (both cases) of the in-game key filter calls the same function as the bar's button (K3 0x54B5D0). True when the key belongs to it.</summary>
    public bool RouteKey(WorldKeyDecision decision)
    {
        if (!Active || decision.Key != WorldKey.F) return false;
        if (!decision.Pressed || decision.Echo) return true;
        if (!_port.WorldTakesKeys) { _notice = "F ignored: palette, dialog, window or UI focus owns input"; _port.ShowBarNotice(_notice); _port.RefreshStatus(); return true; }
        Toggle("key F");
        return true;
    }

    /// <summary>While the window is open, a fresh press of Space closes it and the key goes no further (the window's own handler takes scan code 0x39, 0x56FE70).</summary>
    public bool HandleKey(InputEventKey key)
    {
        if (!IsOpen || BetweenMaps || !OnTop || !key.Pressed || key.Echo) return false;
        var routed = key.Keycode != Key.None ? key.Keycode : key.PhysicalKeycode;
        if (routed != Key.Space) return false;
        CloseFate();
        return true;
    }
}
