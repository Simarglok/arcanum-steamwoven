using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-1112: the Fate Point window (original 0x56FC70, art 292; docs/rendering/terrain-viewer.md#fate-point-window-arc-ui-1112, ledger FW1–FW6) over an
// AREA session. The bar's Fate Points button and the key F run one function (0x56FBF0): an open window closes, otherwise it opens for a living hero. The
// window has twelve toggle buttons, one for each fate kind: a press that turns one on arms the kind (GameSessionOwner.ArmHeroFate: a point is spent; the
// full heal is applied at once), turning it off undoes it (UndoHeroFate: the point comes back). The buttons follow the hero's armed kinds after each
// answer and each frame, so a refused press pops back and a kind used by an event (or the full heal) pops up. Space closes the window (0x56FE70). The window
// is no interface mode of the stack (the original's modes are the 21 of SA37): it stays while the world runs and over every other window, the dialog, the Esc menu, a map
// change and a teleport (ARC-UI-5101, FW5). It closes on the button, F and Space, when the Options window, a Load or Save screen or the quit question comes up, five seconds
// after the hero died (the death screen) and when the session is replaced.
public partial class TerrainViewerApp
{
    private CanvasLayer? _fateLayer;
    private protected AreaFateView? _fateView;
    private Task<AreaFateContent>? _fateContentTask;
    private protected AreaFateContent? _fateContent;
    private string? _fateModule;
    private ObjectMark? _fateSession;
    private string? _fateNotice;
    // Native observation (self-test and smoke): the arm and undo calls and their answers, newest last.
    private protected readonly List<(int Kind, bool Arm, GameSessionDisposition Disposition, GameSessionFailure Failure)> _fateLog = [];

    private protected bool FateOpen => _fateView is { Visible: true };
    private bool FateActive => _areaSession is not null && _readyMode == TerrainViewerMode.Area;

    /// <summary>Starts reading the window's art and lines for this module (once; a reload, the cave or a map transfer reuses them).</summary>
    private void BindAreaFate(TerrainViewerArguments arguments)
    {
        if (_fateModule == arguments.ModulePath && _fateContentTask is not null) return;
        _fateModule = arguments.ModulePath; _fateContent = null;
        _fateView?.CloseView();
        _fateView?.ClearArt();
        var module = arguments.ModulePath;
        _fateContentTask = SelfTestBootstrap || module is null ? Task.FromResult(AreaFateContent.Empty("self-test: no game folder"))
            : Task.Run(() => AreaFateContent.Load(module));
    }

    private protected AreaFateContent? AdoptFateContent()
    {
        if (_fateContent is null && _fateContentTask is { IsCompleted: true } task)
        {
            _fateContent = task.IsCompletedSuccessfully ? task.Result : AreaFateContent.Empty("load threw " + (task.Exception?.GetBaseException().GetType().Name ?? "cancelled"));
            GD.Print($"ARC-UI-1112 fate window art ready={_fateContent.Ready} {_fateContent.Detail}");
            if (_fateView is not null) _fateView.CloseView();
        }
        return _fateContent;
    }

    /// <summary>The view, made on first use and given its art once it has read; null while it has not (or did not).</summary>
    private AreaFateView? FateViewOrNull()
    {
        if (AdoptFateContent() is not { Ready: true } content) return null;
        if (_fateView is null)
        {
            _fateLayer = new CanvasLayer { Layer = 4, Name = "FateLayer" };
            _fateView = new AreaFateView();
            _fateLayer.AddChild(_fateView);
            AddChild(_fateLayer);
            _fateView.KindToggled += FateToggled;
            _fateView.SoundRequested += id => PlayBarSound(id, "fate button");
        }
        if (!_fateView.ArtSet)
        {
            var frames = AreaFateLayout.ArtNumbers.Where(number => number != AreaFateLayout.FontArt)
                .ToDictionary(number => number, number => content.Art[number].Frames.Select(frame => (Texture2D)InterfaceHd.Texture(frame, premultipliedAlpha: true)).ToArray());
            _fateView.SetArt(frames, new AreaArtFontFace(content.Art[AreaFateLayout.FontArt].Frames), content.Texts);
        }
        return _fateView;
    }

    /// <summary>The Fate Points button and the key F (0x56FBF0): closes an open window; otherwise opens it for the living hero.</summary>
    private protected void ToggleFate(string source)
    {
        var (dead, _) = HeroDownState();
        var toggle = AreaFateWindowRules.Decide(FateOpen, _areaSession?.QueryHero() is not null, dead);
        GD.Print($"ARC-UI-1112 fate window {source} {toggle}");
        switch (toggle)
        {
            case AreaFateWindowRules.Toggle.Closed: CloseFate(); return;
            case AreaFateWindowRules.Toggle.RefusedNoHero: _fateNotice = "fate points: needs a hero"; break;
            case AreaFateWindowRules.Toggle.RefusedDead: _fateNotice = "fate points: not for a dead hero"; break;
            default:
                if (FateViewOrNull() is not { } view)
                {
                    _fateNotice = _fateContent is null ? "fate points: the window's art is still reading" : "fate points: the window's art did not read";
                    break;
                }
                _fateNotice = null;
                _fateSession = ObjectMark.Of(_areaSession);
                view.Open();
                _fateOnTop = true; _fateOthersWereOpen = FateOthersOpen;
                ApplyFateStacking();
                view.Follow(_areaSession!.QueryHeroFate());
                break;
        }
        if (_fateNotice is not null) _gameBarNotice = _fateNotice;
        RefreshAreaStatus();
    }

    private void CloseFate()
    {
        _fateView?.CloseView();
        _fateSession = null;
        _fateNotice = null;
    }

    /// <summary>A button was turned on (arms the kind) or off (undoes it, 0x56FE70); the buttons then follow the hero's fate, which pops a refused press back.</summary>
    private void FateToggled(int kind, bool on)
    {
        if (_areaSession is not { } session || _fateView is null) return;
        var result = on ? session.ArmHeroFate(session.Version, (FateKind)kind) : session.UndoHeroFate(session.Version, (FateKind)kind);
        _fateLog.Add((kind, on, result.Disposition, result.Failure));
        GD.Print($"ARC-UI-1112 fate {(on ? "arm" : "undo")} kind={kind} {result.Disposition} {result.Failure} points={session.QueryHeroFate()?.Points}");
        _fateView.Follow(session.QueryHeroFate());
        RefreshAreaStatus();
    }

    /// <summary>
    /// Per frame: the open window follows the hero's fate (a kind an event used pops up) and closes only on the original's close paths (ARC-UI-5101, ledger FW5):
    /// a replaced session or a world without the hero, the Options window, a Load or Save screen, the quit question, and the death reset (the death screen
    /// covers the game five seconds after the PC died, UI event 10, TerrainViewerHeroDeath). Every other window, the dialog, the Esc menu, a map change and a
    /// teleport leave it open; a dead hero keeps it for those five seconds.
    /// </summary>
    private void SyncAreaFate()
    {
        if (!FateOpen) return;
        if (_areaSession is not { } session || !ReferenceEquals(_fateSession, ObjectMark.Of(session)) || session.QueryHero() is null || FateScreenTakesOver)
        {
            CloseFate();
            return;
        }
        SyncFateStacking();
        _fateView!.Place();
        _fateView.Follow(session.QueryHeroFate());
    }

    /// <summary>FW5: the Options, Load and Save screens, the quit question and the death screen close the window (0x541D40, 0x542200, 0x541710, 0x57D410 event 10).</summary>
    private bool FateScreenTakesOver => SaveListOpen || QuitAsking || HeroDeathCovering || _mainMenu is { Window: AreaMenuWindow.Options };

    // ARC-UI-5101 (PROJECT, owner choice pending): the original's windows stack in creation order, so a window opened while the Fate window is up covers it, and the
    // Fate window opened over another window covers that. The viewer follows: the Fate layer is the topmost window layer when it was opened last and goes under the
    // windows when another one opens after it. A Space press belongs to the topmost window, so it closes the Fate window only while that is it.
    private protected bool _fateOnTop = true;
    private bool _fateOthersWereOpen;

    private bool FateOthersOpen => AnyWindowOpen || MainMenuOpen || ConversationOpen || BarterOpen || ItemServiceOpen || ReadingOpen || WorldMapOpen;

    private void SyncFateStacking()
    {
        var others = FateOthersOpen;
        if (others && !_fateOthersWereOpen) _fateOnTop = false;
        else if (!others) _fateOnTop = true; // nothing is above it any more
        _fateOthersWereOpen = others;
        ApplyFateStacking();
    }

    private protected void ApplyFateStacking()
    {
        if (_fateLayer is null) return;
        _fateLayer.Layer = _fateOnTop ? 4 : 3;
        if (_fateOnTop && _fateLayer.GetParent() is { } parent) parent.MoveChild(_fateLayer, parent.GetChildCount() - 1);
    }

    /// <summary>The original key F (both cases) of the in-game key filter calls the same function as the bar's button (K3 0x54B5D0). True when the key belongs to it.</summary>
    private bool RouteFateKey(WorldKeyDecision decision)
    {
        if (!FateActive || decision.Key != WorldKey.F) return false;
        if (!decision.Pressed || decision.Echo) return true;
        if (!_worldFocused || WorldModal || WorldUiFocus) { _fateNotice = "F ignored: palette, dialog, window or UI focus owns input"; _gameBarNotice = _fateNotice; RefreshAreaStatus(); return true; }
        ToggleFate("key F");
        return true;
    }

    /// <summary>While the window is open, a fresh press of Space closes it and the key goes no further (the window's own handler takes scan code 0x39, 0x56FE70).</summary>
    private bool HandleFateKey(InputEventKey key)
    {
        if (!FateOpen || !_fateOnTop || !key.Pressed || key.Echo) return false;
        var routed = key.Keycode != Key.None ? key.Keycode : key.PhysicalKeycode;
        if (routed != Key.Space) return false;
        CloseFate();
        return true;
    }
}
