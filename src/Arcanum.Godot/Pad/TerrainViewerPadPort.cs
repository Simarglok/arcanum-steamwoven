using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Pad;
using Arcanum.Simulation.Hotkeys;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// The client's side of the pad: what ViewerPad asks back, and the old names, which only pass on to it. New code goes into that class or into a page of Arcanum.Presentation.Pad.
public partial class TerrainViewerApp : IViewerPadPort
{
    ControlSchemeSettings IViewerPadPort.Controls => _gameSettings.Controls;
    bool IViewerPadPort.AutomatedVisualRun => AutomatedVisualRun;
    bool IViewerPadPort.WindowFocused => _worldFocused;
    void IViewerPadPort.ConnectionChanged(long id, bool connected) => WorldConnectionChanged(id, connected);
    void IViewerPadPort.EndStickFollow() => _camera?.EndStickFollow(); // the walk it orders is not followed
    // A change of place that waits for its fade takes no press either, as HandleWorldPulse has it.
    string IViewerPadPort.Screen => !IsWorld || TransitionFadePending || HeroDeathCovering || MovieCovering || ReportWindowOpen || PaletteOpen ? PadPages.OutsidePanel
        : SaveListOpen ? PadPages.Saves : _mainMenu is { } menu ? MainMenuOpen && PadMenuPage.Shows(menu.Window) ? PadPages.Menu : PadPages.OutsidePanel : PadPages.Of(_interfaceWindows.Stack.Current);
    // The menu and the list behind them ask the pad nothing.
    private bool ReportWindowOpen => BugReportOpen || OwnerQaOpen;
    AreaMainMenu? IViewerPadMenuHost.Menu => MainMenuOpen && !ReportWindowOpen ? _mainMenu : null;
    AreaSaveList? IViewerPadMenuHost.Saves => SaveListOpen && !ReportWindowOpen ? _saveList : null;
    void IViewerPadMenuHost.RunMenu(Func<AreaMenuCommand> step) => MainMenuCommand(step);
    void IViewerPadMenuHost.RunSaves(Func<AreaSaveCommand> step) => SaveListCommand(step);
    void IViewerPadMenuHost.LeaveSaves() => CancelSaveList();
    MapNoteEntry? IPadNotePort.Note => WorldMapOpen && _mapNote.IsOpen && _worldMapPanel is { EditingNote: true } && !MainMenuOpen && !SaveListOpen && !ReportWindowOpen ? _mapNote : null;
    void IPadNotePort.EndNote(bool accept) => EndMapNote(accept);
    AreaQuitPanel? IViewerPadMenuHost.QuitBox => _quitPanel;
    HdPackProblemPanel? IViewerPadMenuHost.HdPackBox => _hdPackProblemPanel;

    void IViewerPadMenuHost.PressMenu()
    {
        if (_mainMenu is null && !SaveListOpen) { if (InPlayMenuMayOpen("the Menu button")) OpenInPlayMenuOverWindows(optionsWindow: false); return; }
        if (SaveListInputBlocked || _mainMenu is { Root: AreaMenuWindow.Main }) return;
        if (SaveListOpen) EndSaveList();
        EndMainMenu("the Menu button");
    }

    void IViewerPadMenuHost.PadPlays(bool on)
    {
        if (_quitPanel is { } quit) quit.StandsBack = on;
        if (_hdPackProblemPanel is { } hd) hd.StandsBack = on;
        if (_saveListPanel is { } saves) saves.QuestionStandsBack = on && !ReportWindowOpen;
        if (_mainMenuPanel is { } panel) panel.QuestionStandsBack = on && !ReportWindowOpen;
        if (_mainMenu is not { } menu || menu.PadInHand == on) return;
        menu.PadInHand = on;
        if (MainMenuOpen) RenderMainMenu();
    }

    AreaConversationPanel? IViewerPadPort.Talk => _conversationPanel;
    Vector2? IViewerPadPort.TalkSpeaker => DialogBubbleOwner() is { } speaker && TextAnchor(speaker) is { } at ? at - new Vector2(0, TextBubbleRules.OverHead * AreaGameBarPanel.ScreenScale(GetViewport().GetVisibleRect().Size)) : null;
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
