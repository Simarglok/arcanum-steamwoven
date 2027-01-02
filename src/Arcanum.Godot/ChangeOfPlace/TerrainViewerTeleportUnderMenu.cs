using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-SCRIPT-3630 (owner decision 2026-12-02, ledger IV64-IV69): a script's hero teleport applies under the Esc menu, the options screen and the save and load lists, as the
// original's ping does from the menu loop 0x541590 (MT1), and the screen stays open over the new place (MT4, MT5). It waits under the confirm boxes (MT2) and under the viewer's own
// surfaces (palette, bug report, QA overlay, close question, death cover, movies).
public partial class TerrainViewerApp
{
    /// <summary>The session whose menu and save list are put aside while a script teleport or a load of a save opens another map; null: none.</summary>
    private ObjectMark? _menuCarriedSession;
    private bool _menuCarried, _saveListCarried;
    /// <summary>The hero was teleported since the open save window took its preview: the preview is taken again at the save (MT6).</summary>
    private protected bool _saveListThumbnailStale;

    private protected bool MenuSurfacesCarried => _menuCarriedSession is not null;

    /// <summary>What holds a script's teleport of the hero: the viewer's own surfaces, and a menu state in which the original runs no ping or the viewer's menu is no in-play window.</summary>
    private bool ScriptTeleportHeld => AreaHeroTeleportInterface.Held(new(
        PaletteOpen: PaletteOpen, ReportModalOpen: ReportModalOpen, HeroDeathCovering: HeroDeathCovering, MovieCovering: MovieCovering, LoadPending: _pendingLoad is not null,
        MainMenuOpen: MainMenuOpen, SaveListOpen: SaveListOpen, SaveListAsksQuestion: _saveList is { Prompt: not AreaSavePrompt.None },
        MenuExists: _mainMenu is not null, MenuOnMainRoot: _mainMenu?.Root == AreaMenuWindow.Main, QuitQuestionPending: _mainMenu?.QuitPending == true,
        MenuAwaitsScene: _menuAwaitsScene, MenuLoadingSave: _menuLoadingSave, MenuDeferred: _menuDeferred is not null));

    /// <summary>A teleport was taken with the menu or a save list up, and its fades may still run.</summary>
    private bool _teleportUnderMenu;

    /// <summary>The menu and the save list take no input while a fade-out waits, nor while the load screen or the fade-in of a teleport taken under them covers the frame: the original's fades block (CP1).</summary>
    private bool MenuInputBlockedByFade
    {
        get
        {
            if (TransitionFadePending) return true;
            if (_teleportUnderMenu && _mapHandoff is null && !_transitionScreen.Covering) _teleportUnderMenu = false;
            return _teleportUnderMenu;
        }
    }

    /// <summary>A save made from the window does not wait for a script's teleport that its overwrite question held: the original saves and the pending request is in no save (MT2, MT3).</summary>
    private bool SaveGoesBeforeTeleport(QuickBusy busy, AreaSaveMessageRoute messages) => busy == QuickBusy.TransferPending && messages == AreaSaveMessageRoute.Window
        && !TransitionFadePending && _mapHandoff is null && _areaTransitions?.Pending is null && _mapTransfers?.Pending is { ByTalkScript: true };

    /// <summary>The map is about to load for a script's teleport or a save chosen in them: the open menu and save list are put aside, not ended, and come back over the new map (MT5), after a load only when it failed. Their state, the selected row and the typed name stay.</summary>
    private protected void CarryMenuSurfacesAcrossLoad()
    {
        if (_areaSession is not { } session || !AreaHeroTeleportInterface.CarriesAcrossLoad(MainMenuOpen, SaveListOpen)) return;
        _menuCarriedSession = ObjectMark.Of(session);
        _menuCarried = MainMenuOpen;
        _saveListCarried = SaveListOpen;
        _mainMenuPanel?.CloseView();
        _saveListPanel?.CloseView();
        GD.Print($"ARC-SCRIPT-3630 the open screens are put aside over the map load: menu={_menuCarried} saveList={_saveListCarried}");
    }

    /// <summary>After a scene is published: the screens put aside come back over it. True when they did.</summary>
    private protected bool RestoreCarriedMenuSurfaces()
    {
        if (_menuCarriedSession is not { } session) return false;
        var (menu, list) = (_menuCarried, _saveListCarried);
        _menuCarriedSession = null; _menuCarried = _saveListCarried = false;
        if (!QuickKeysActive || !ReferenceEquals(ObjectMark.Of(_areaSession), session))
        {
            // The publication's own menu logic runs: nothing was brought back.
            DropCarriedMenuSurfaces("the session ended in the map load");
            return false;
        }
        // A key held across the load must not act on its release afterwards.
        QuarantineWorld(); _quickKeys.Reset();
        if (menu && _mainMenu is not null && _mainMenuPanel is { } menuPanel)
        {
            AttachMenuArt(menuPanel); AttachMenuDialogArt(menuPanel);
            MoveChild(menuPanel, GetChildCount() - 1);
            RenderMainMenu();
        }
        if (list && _saveList is { } saves && _saveListPanel is { } listPanel)
        {
            AttachSaveListArt(listPanel);
            if (DialogBoxArt() is { } dialogArt) listPanel.SetDialogArt(dialogArt); else listPanel.ClearDialogArt();
            MoveChild(listPanel, GetChildCount() - 1);
            listPanel.SetLensBlack(_mainMenu is { Root: AreaMenuWindow.Main }); // no game behind the main menu's window (MW34)
            // MT6: the rows listed before are not read again.
            listPanel.Open(saves, SelectedPreview());
            _saveListThumbnailStale = saves.Mode == AreaSaveListMode.Save;
        }
        RefreshReadyStatus();
        GD.Print($"ARC-SCRIPT-3630 the screens are back over the new map: menu={MainMenuOpen} saveList={SaveListOpen}");
        return true;
    }

    /// <summary>The screens put aside cannot come back (the load ended the session): they end.</summary>
    private void DropCarriedMenuSurfaces(string why)
    {
        _menuCarriedSession = null; _menuCarried = _saveListCarried = false;
        _saveList = null; _saveListThumbnail = null; _saveListPreview = null; _saveListThumbnailStale = false;
        EndMainMenu(why);
    }

    /// <summary>The hero was moved on the shown map or to another: an open save window's preview shows the place left.</summary>
    private void NoteTeleportUnderSaveList()
    {
        var note = AreaHeroTeleportInterface.NoteUnderMenu(MainMenuOpen, SaveListOpen, _saveList is { Mode: AreaSaveListMode.Save });
        if (note.TeleportUnderMenu) _teleportUnderMenu = true;
        if (note.SaveThumbnailStale) _saveListThumbnailStale = true;
    }

    /// <summary>MT6: the original takes the preview at the save (0x403DD0). After a teleport the one taken at the window's open is of the place left, so a new one is taken now, with the menu and the window off the frame.</summary>
    private void RefreshSaveListThumbnail()
    {
        if (!_saveListThumbnailStale) return;
        _saveListThumbnailStale = false;
        if (DisplayServer.GetName() == "headless") { _saveListThumbnail = null; return; }
        var menuShown = _mainMenuPanel?.Visible == true;
        var (listShown, padShown) = (_saveListPanel?.Visible == true, _pad.Canvas is { Visible: true });
        if (menuShown) _mainMenuPanel!.Visible = false;
        if (listShown) _saveListPanel!.Visible = false;
        if (padShown) _pad.Canvas!.Visible = false; // the pad's page of the saves covers the world
        try
        {
            // ARC-SCRIPT-3642 (gameplay): ForceDraw emits FramePostDraw inside this input handler. Nothing is resumed that matters: the save window is open, so no OpenSaveListAfterDraw waits (it waits only before the
            // window opens), and the other listeners are the one-shot perf mark and the game bar's synchronous down-feedback recorder, which only note a draw that did happen. No await resumes here.
            RenderingServer.ForceDraw(false);
            _saveListThumbnail = CaptureSaveThumbnail() is { } png ? new(png) : null;
        }
        finally
        {
            if (menuShown) _mainMenuPanel!.Visible = true;
            if (listShown) _saveListPanel!.Visible = true;
            if (padShown) _pad.Canvas!.Visible = true;
        }
        GD.Print($"ARC-SCRIPT-3630 save window preview taken again at the save: {_saveListThumbnail?.Png.Length ?? 0} bytes");
    }
}
