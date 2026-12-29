using Arcanum.Data.Area;
using Arcanum.Data.Terrain;
using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Arcanum.Simulation.Hotkeys;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// The client's side of the pad: what ViewerPad asks back, and the old names, which only pass on to it. New code goes into that class or into a page of Arcanum.Presentation.Pad.
public partial class TerrainViewerApp : IViewerPadPort, IViewerPadWorldPort
{
    ControlSchemeSettings IViewerPadPort.Controls => _gameSettings.Controls;
    bool IViewerPadPort.AutomatedVisualRun => AutomatedVisualRun;
    bool IViewerPadPort.WindowFocused => _worldFocused;
    void IViewerPadPort.ConnectionChanged(long id, bool connected) => WorldConnectionChanged(id, connected);
    void IViewerPadPort.EndStickFollow() => _camera?.EndStickFollow(); // the walk it orders is not followed
    // A change of place that waits for its fade takes no press either, as HandleWorldPulse has it.
    string IViewerPadPort.Screen => !IsWorld || TransitionFadePending || PanelOutsideStackOpen || QuitAsking || _hdPackProblemPanel is { IsOpen: true } ? PadPages.OutsidePanel : PadPages.Of(_interfaceWindows.Stack.Current);
    bool IViewerPadPort.DialogLetsOut => _conversationPanel is { LeaveOffered: true };
    void IViewerPadPort.LeaveChoice() => CancelTargetModes("the pad went back");
    void IPadWorldHost.Prowl() => UseSkillPane(SkillBarButton.Prowling);
    void IPadWorldHost.CentreView() { if (OrderInputOpen && _areaSession?.QueryHero() is not null) CentreGameViewOnHolder(); }
    void IPadWorldHost.NextZoom()
    {
        if (_camera is null) return;
        var steps = SteamwovenWorldZoomActive ? SteamwovenWorldZoom.Steps(SteamwovenWorldScale()) : WorldZoomPolicy.PadSteps;
        if (WorldZoomPolicy.NextStep(_camera.State.Zoom, steps, _camera.ZoomFloor(WorldViewport) / _camera.ZoomScale) is { } zoom) SetPreferredWorldZoom(zoom);
    }
    PadPauseSurface IViewerPadPort.PauseSurfaces => AreaPadPause.Surfaces(_interfaceWindows.Stack.Current, AnyWindowOpen || MainMenuOpen || FateOpen,
        worldGoesOn: _restFlow?.Run is { Pending: true } || WorldMapTravelling || _pickPocketTrying || HeroDeathCovering);
    bool IViewerPadPort.InTurnBasedRound => InTurnBasedRound;
    bool IViewerPadPort.WorldMenuPause => WorldMenuPause;
    void IViewerPadPort.RecordPadPause(bool on) => RecordPadPause(on);
    bool IViewerPadPort.WindowOverWorld => !IsWorld || WorldModal;
    AreaTextFonts? IViewerPadPort.TextFonts() => TextFonts();
    AreaGameBarPanel? IViewerPadPort.GameBar => _gameBarPanel;
    bool IViewerPadPort.QuantityAskedInStrip => (_gameBarPanel is { Visible: true } || _barterInShop) && AskingQuantityHost is { Quantity: not null };
    float IViewerPadPort.RestCover => RestCover;
    Vector2 IViewerPadPort.ViewSize => GetViewport().GetVisibleRect().Size;
    void IViewerPadPort.AddLayer(CanvasLayer layer) => AddChild(layer);
    void IViewerPadPort.SyncPointer() => SyncPointer();

    AreaHoverIndex? IViewerPadWorldPort.HoverIndex() => HoverIndex();
    TerrainCanvas? IViewerPadWorldPort.WorldCanvas => _canvas;
    IAreaPickLive IViewerPadWorldPort.Pick => new PickLive(this);
    IReadOnlyList<AreaDrawCommand>? IViewerPadWorldPort.AreaMovingCommands() => AreaMovingCommands();
    byte IViewerPadWorldPort.AreaAlphaAt(AreaDrawCommand body, Transform2D transform, int x, int y) => AreaAlphaAt(body, AreaFrames(), transform, x, y);
    bool IViewerPadWorldPort.InPick(AreaDrawCommand body) => !AreaTakenByPc(body) && _areaCompanions?.Absent.Contains(body.Identity!.Value) != true && _canvas?.AreaWallFadeOf(body) is null or AreaWallFade.None;
    bool IViewerPadWorldPort.AreaRoofHit(Vector2 screen) => AreaRoofHit(screen);
    bool IViewerPadWorldPort.AcceptsCreature(AreaObjectKey creature, ulong mask) => AreaPointerPick.Settle(creature, _areaSession, ShownCastMapNow(), null, mask, _ => false) is not null;
    (long X, long Y)? IViewerPadWorldPort.ActorCell() => _areaSession is null ? null : ActorCell();
    int IViewerPadWorldPort.HeroFacing => _worldActor.State.Facing;
    TerrainRect? IViewerPadWorldPort.HeroBody => _readyActor?.Destination;
    PadHeroMotion IViewerPadWorldPort.HeroMotion => _stickHeld ? PadHeroMotion.Steered : HeroWalking ? PadHeroMotion.Sent : PadHeroMotion.Stands;
    ObjectPressAnswer IViewerPadWorldPort.WouldDo(AreaObjectKey key, ObjectPressKeys keys) => _objectPress.WouldDo(key, keys);
    ObjectPressOutcome IViewerPadWorldPort.PressByKey(AreaObjectKey key, ObjectPressKeys keys) => _objectPress.PressByKey(key, keys);
    bool IViewerPadWorldPort.PressHeld => _worldActor.Session is null || !WorldClickInputOpen || AreaTransferPending || TargetChoiceOpen || _followerPortraits is { MenuShown: true };
    bool IViewerPadWorldPort.AnotherHasTheTurn => HeroCombat.AnotherHasTheTurn;
    bool IViewerPadWorldPort.IsOpenDoor(AreaObjectKey key) => _areaPortals is { } portals && _areaSession is { } session && portals.TryGet(key, out var portal) && portals.Frame(session, portal) != 0;
    bool IViewerPadWorldPort.IsFoe(AreaObjectKey key) => _areaSession is { } session && ((IObjectPressPort)this).Foe(key) is { } target && (AreaHeroAttackerClick.AttacksHero(session, target.Entity) || _aiHost?.HostileToHero(target.Entity) == true);
    bool IViewerPadWorldPort.Examine(AreaObjectKey key)
    {
        if (_hoverIndex is not { } index || !index.Contains(key) || !ExamineObjectAllows(key, index.Row(key))) return false;
        if (AreaHoverWindow.Kind(index.Row(key).Type) == AreaHoverWindowKind.Scenery && index.Name(key) is { Length: > 0 } name) MarkTownMapByScenery(index.Row(key), name);
        return true;
    }
    (AreaMessageEntry, (AreaLife, bool)?)? IViewerPadWorldPort.ObjectText(AreaObjectKey key) =>
        _hoverIndex is { } index && index.Contains(key) && AreaHoverWindow.Kind(index.Row(key).Type) is not AreaHoverWindowKind.None and var kind && index.Name(key) is { Length: > 0 } name
            && ObjectWindow(key, index.Row(key), kind, name) is { Entry: { } entry } window ? (entry, kind == AreaHoverWindowKind.Critter && !window.Dead ? HoverLife(key) : null) : null;
    void IViewerPadWorldPort.StopHero() { HeroRequests.Apply(new StopRequest(null)); RefreshAreaStatus(); }
    IEnumerable<Rect2> IViewerPadWorldPort.SpeechBoxes() => _floaters is { Bubbles.Count: > 0 } layer ? layer.LayOutBubbles().Select(bubble => bubble.Rect) : [];
    Rect2 IViewerPadWorldPort.WorldView() => GetViewport().GetVisibleRect() is var view && _gameBarPanel is { Visible: true } ? AreaGameBarPanel.FreeRect(view.Size) : view;

    /// <summary>The only place that hides the system's pointer: under the black cover of a rest and over the pad's canvas.</summary>
    private protected void SyncPointer() => Godot.Input.MouseMode = _restHidesCursor || _pad.HidesPointer ? Godot.Input.MouseModeEnum.Hidden : Godot.Input.MouseModeEnum.Visible;

    private protected ControllerFoundation? _controllers { get => _pad._controllers; set => _pad._controllers = value; }
    private protected CanvasLayer? _promptLayer => _pad._promptLayer;
    private protected PanelContainer? _promptPanel => _pad._promptPanel;
    private protected AreaArtTextBlock? _promptArt => _pad._promptArt;
    private protected string _promptShown { get => _pad._promptShown; set => _pad._promptShown = value; }
    private protected AreaTextFonts? _promptFonts { set => _pad._promptFonts = value; }
    private protected Func<double>? _controllerClockForSelfTest { set => _pad._controllerClockForSelfTest = value; }
    private protected Func<int, PadIdentity>? _padIdentityForSelfTest { set => _pad._padIdentityForSelfTest = value; }
    private protected int[]? _hostPadsForSelfTest { get => _pad._hostPadsForSelfTest; set => _pad._hostPadsForSelfTest = value; }
    private protected ControllerFoundation Controllers => _pad.Controllers;
    private protected void ConfigureControllers() => _pad.ConfigureControllers();
    private protected bool PadPauseHeld => _pad.PadPauseHeld;
    private IEnumerable<int> LivePads() => _pad.LivePads();
    private protected bool IgnoredHostPadEvent(InputEvent input) => _pad.IgnoredHostPadEvent(input);
    private void MachinePadConnectionChanged(long id, bool connected) => _pad.MachinePadConnectionChanged(id, connected);
    private protected void ObserveControllerInput(InputEvent input) => _pad.ObserveControllerInput(input);
    private protected void SyncControllerPrompts() => _pad.SyncControllerPrompts();
    private protected void EnsurePromptStrip() => _pad.EnsurePromptStrip();
}
