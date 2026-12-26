using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-010: the save and load windows of the save list in crash-site-area (exterior, cave and map mode, each mode with its own
// folder as the quick save). The palette opens them, and the in-play menu's Save Game and Load Game (ARC-UI-012), as the original's; the
// window is modal like the logbook (gate closed, clock paused, a walk stopped) and owns the keys: Up/Down select, Return saves or
// loads, Delete or Backspace asks to delete, Escape answers no or closes, as the original's save window keys (U3). A save writes the
// game as it was when the window opened (the actor does not move while it is open) with the preview taken just before the window
// was drawn; a new save takes the next number, saving onto a listed save asks first and keeps its description, the auto-save
// cannot be deleted, a delete clears the selection (ledger SL3–SL6). A save or load that succeeds closes the window, as the
// original; a failed one keeps it open with the reason. The description is typed on the new-save row only. ARC-UI-062: with a game
// folder the window shows the original's look (AreaSaveListArtView; ledger MW11–MW15), the art read once a module; without one (the
// synthetic self-tests) it keeps the diagnostic window.
public partial class TerrainViewerApp
{
    private protected AreaSaveListPanel? _saveListPanel;
    private protected AreaSaveList? _saveList;
    // PNG bytes live in a holder only while the window is open (the ready app keeps no byte arrays: ARC-RENDER-003 self-test).
    private protected sealed record SavePicture(byte[] Png);
    private SavePicture? _saveListThumbnail;
    private (string Name, DateTime Saved, SavePicture? Picture)? _saveListPreview;
    private protected string? _saveListStatus;
    private protected bool SaveListOpen => _saveListPanel?.IsOpen == true;

    private void PaletteSaveGame() => PaletteOpenSaveList(AreaSaveListMode.Save);
    private void PaletteLoadGame() => PaletteOpenSaveList(AreaSaveListMode.Load);

    private void PaletteOpenSaveList(AreaSaveListMode mode)
    {
        if (!QuickKeysActive) { _worldPanel?.SetActionStatus("Save list: no AREA game session"); return; }
        if (PaletteOpen) ToggleWorldSettings();
        OpenSaveListAfterDraw(mode);
    }

    /// <summary>The palette (or the in-play menu, ARC-UI-012) is gone from the screen only once the next frame is drawn; the window
    /// opens and takes its preview then (a headless run draws no frame and takes no preview, so it waits for the next process frame).</summary>
    private async void OpenSaveListAfterDraw(AreaSaveListMode mode)
    {
        if (DisplayServer.GetName() == "headless") await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        else await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        if (_exiting) return;
        OpenSaveList(mode);
        // A window that could not open gives the waiting menu back with the reason.
        if (!SaveListOpen && _mainMenu is not null && !MainMenuOpen && QuickKeysActive)
        {
            _mainMenu.Resume("the save list could not open: " + _saveListStatus);
            QuarantineWorld(); _quickKeys.Reset();
            RenderMainMenu(); RefreshReadyStatus();
        }
    }

    private protected void OpenSaveList(AreaSaveListMode mode)
    {
        // ARC-DEV-111: the menu Escape opens over a window that stays, so a window under the save list does not refuse it.
        // ARC-DEV-387: the menu's load window opens before any scene stands (the lazy start: a save needs no start map).
        if ((!QuickKeysActive && !(_menuAwaitsScene && _startLoadLazy)) || SaveListOpen || PanelOutsideStackOpen) return;
        using var span = PerfProbe.Span("window.open.SaveList");
        var list = SaveLibrary.List();
        if (list.Failure != GameSaveFailure.None)
        {
            _saveListStatus = $"the save folder could not be listed ({list.Failure} {list.Detail})";
            GD.Print($"ARC-UI-010 save list refused={list.Failure} detail={list.Detail}");
            RefreshAreaStatus();
            return;
        }
        _saveListThumbnailStale = false;
        var lensView = CaptureSaveLens(); // ARC-UI-3510: taken before the window stands over the world
        _saveListThumbnail = mode == AreaSaveListMode.Save && CaptureSaveThumbnail() is { } png ? new(png) : null;
        if (_saveListPanel is null)
        {
            _saveListPanel = new AreaSaveListPanel(); AddChild(_saveListPanel);
            _saveListPanel.HeldListPressRepeats = () => (_areaSession?.Rules ?? GameRules.For(_ruleMode)).Interface.HeldListPressRepeats;
            _saveListPanel.RowRequested += row => SaveListCommand(() => { _saveList!.Select(row); return AreaSaveCommand.Nothing; });
            _saveListPanel.RowActivated += row => SaveListCommand(() => _saveList!.Activate(row));
            _saveListPanel.ConfirmRequested += () => SaveListCommand(() => _saveList!.Confirm());
            _saveListPanel.DeleteRequested += () => SaveListCommand(() => _saveList!.RequestDelete());
            _saveListPanel.AnswerRequested += yes => SaveListCommand(() => _saveList!.Answer(yes));
            _saveListPanel.CloseRequested += () => { if (!SaveListInputBlocked) EndSaveList(); };
            _saveListPanel.DescriptionChanged += text =>
            {
                if (_saveList is null) return;
                _saveList.Description = text;
                // The original's look draws the typed description in the new-save row.
                if (_saveListPanel.ArtMode) _saveListPanel.Render(_saveList, SelectedPreview());
            };
            _saveListPanel.SoundRequested += id => PlayBarSound(id, "save window button");
            _saveListPanel.HintRequested += ShowSaveListHint;
        }
        AttachSaveListArt(_saveListPanel);
        // ARC-UI-2968: the overwrite and delete questions are the original's dialog box.
        if (DialogBoxArt() is { } dialogArt) _saveListPanel.SetDialogArt(dialogArt); else _saveListPanel.ClearDialogArt();
        // A quick key held across the window must not act on its release afterwards (its press predates the window).
        QuarantineWorld(); _quickKeys.Reset();
        StopWorldRoute("SAVE_LIST");
        // ARC-UI-3503 (MW34): from the main menu there is no game behind the window: its lens is black.
        var lensBlack = _mainMenu is { Root: AreaMenuWindow.Main } || _menuAwaitsScene;
        _saveListPanel.SetLensBlack(lensBlack);
        _saveListPanel.SetLensView(lensBlack ? null : lensView);
        _saveList = new AreaSaveList(mode, list.Entries);
        // Same layer as the windows: the last child draws on top, so the list is above a window under the menu.
        if (_saveListPanel.GetParent() == this) MoveChild(_saveListPanel, GetChildCount() - 1);
        _saveListPanel.Open(_saveList, SelectedPreview());
        _saveListStatus = null;
        GD.Print($"ARC-UI-010 save list open mode={mode} saves={list.Entries.Count} truncated={list.Truncated} thumbnail={_saveListThumbnail?.Png.Length ?? 0}");
        RefreshReadyStatus();
    }

    /// <summary>ARC-UI-3510 (MW34): the game view's square around the hero (the same source as the windows' round view, <see cref="AreaInventoryHole.Source"/>) taken at
    /// half size as the lens circle's picture; null when there is no hero view or the frame cannot be read (a headless run).</summary>
    private protected Texture2D? CaptureSaveLens()
    {
        if (DisplayServer.GetName() == "headless" || InventoryHolderView() is not { } holder) return null;
        using var hidden = HideViewerOverlaysForCapture(); // ARC-UI-5327: the lens holds the world only
        using var frame = GetViewport().GetTexture()?.GetImage();
        if (frame is null || frame.IsEmpty()) return null;
        if (frame.GetFormat() != Image.Format.Rgba8) frame.Convert(Image.Format.Rgba8); // BlitRect needs equal formats
        var (x, y, side) = AreaInventoryHole.Source(holder.Foot.X, holder.Foot.Y, holder.Zoom);
        var size = Math.Max(1, (int)Math.Round(side));
        var square = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        square.Fill(Colors.Black);
        var from = new Vector2I((int)Math.Round(x), (int)Math.Round(y));
        square.BlitRect(frame, new Rect2I(from, new Vector2I(size, size)), Vector2I.Zero);
        square.Resize(AreaInventoryHole.Side, AreaInventoryHole.Side, Image.Interpolation.Bilinear);
        var half = AreaInventoryHole.Side / 2f;
        for (var py = 0; py < AreaInventoryHole.Side; py++)
            for (var px = 0; px < AreaInventoryHole.Side; px++)
            {
                var dx = px + .5f - half; var dy = py + .5f - half;
                if (dx * dx + dy * dy > (half + 1) * (half + 1)) square.SetPixel(px, py, new Color(0, 0, 0, 0));
            }
        return ImageTexture.CreateFromImage(square);
    }

    /// <summary>The selected save's preview, read once per save and file date.</summary>
    private protected byte[]? SelectedPreview()
    {
        if (_saveList?.SelectedEntry is not { HasThumbnail: true } entry) return null;
        if (_saveListPreview is { } cached && cached.Name == entry.Name && cached.Saved == entry.SavedAtUtc) return cached.Picture?.Png;
        var png = SaveLibrary.ReadThumbnail(entry.Name);
        _saveListPreview = (entry.Name, entry.SavedAtUtc, png is null ? null : new(png));
        return png;
    }

    // ARC-UI-1504, ARC-UI-3512: the window takes no input, closing included, while a fade waits or its load waits for the screen.
    private bool SaveListInputBlocked => MenuInputBlockedByFade || _pendingLoad is not null;

    /// <summary>Runs one step of the window (a selection, a confirm, an answer) and then the command it returns.</summary>
    private protected void SaveListCommand(Func<AreaSaveCommand> step)
    {
        if (!SaveListOpen || _saveList is null || SaveListInputBlocked) return;
        var command = step();
        switch (command.Kind)
        {
            case AreaSaveCommandKind.SaveNew:
            case AreaSaveCommandKind.Overwrite:
                var name = command.Kind == AreaSaveCommandKind.SaveNew ? null : command.Name;
                RefreshSaveListThumbnail();
                // As the original, a save that succeeded closes the window (SL5); a failure keeps it with the reason.
                if (SaveGame(name, command.Description, _saveListThumbnail?.Png, "Save ", AreaSaveMessageRoute.Window) is not null) EndSaveList(finished: true);
                else RefreshSaveList(command.Name, _quickSaveStatus);
                return;
            case AreaSaveCommandKind.Load:
                // A load replaces the session (or starts its map's load); the window then closes, a failed load keeps it.
                var slot = SaveLibrary.Slot(command.Name!);
                // From the main menu the placeholder has no hero tables; from play (ARC-UI-012) the running session's are kept, as F8's.
                // ARC-DEV-387: no scene yet (the start map is not loaded): the save's own map loads and the save loads into it; the menu comes back
                // under the window, saying so.
                if (_menuAwaitsScene && _mainMenu is { Root: AreaMenuWindow.Main })
                {
                    if (BeginSaveSceneFlow(command.Name!, "Load ", AreaLoadPicture.FrozenWindow) is { } sceneRefused) { RefreshSaveList(command.Name, sceneRefused); return; }
                    EndSaveList(finished: false);
                    ShowSaveLoadingMenu();
                    return;
                }
                // ARC-UI-1504: the load shows the load screen first; the window closes with a load that began and stays, with the reason, when it was refused.
                var loadName = command.Name;
                // ARC-UI-3503 (LS6): the original's load window stands on screen while its save loads, from the main menu and from play alike.
                LoadGameShown(slot, "Load ", _mainMenu is { Root: AreaMenuWindow.Main } ? MainMenuTables() : null, AreaLoadMessageRoute.Result,
                    ok => { if (ok) EndSaveList(finished: true); else RefreshSaveList(loadName, _quickSaveStatus); }, AreaLoadPicture.FrozenWindow);
                return;
            case AreaSaveCommandKind.Delete:
                var deleted = SaveLibrary.Delete(command.Name!);
                GD.Print($"ARC-UI-010 save delete name={command.Name} failure={deleted.Failure} warning={deleted.Warning ?? "none"} detail={deleted.Detail ?? "none"}");
                RefreshSaveList(null, deleted.Deleted ? "deleted" + (deleted.Warning is null ? "" : $" (warning: {deleted.Warning})")
                    : $"delete FAILED ({deleted.Failure} {deleted.Detail})", clearSelection: deleted.Deleted);
                return;
        }
        _saveListPanel!.Render(_saveList, SelectedPreview());
    }

    private void RefreshSaveList(string? select, string? notice, bool clearSelection = false)
    {
        if (!SaveListOpen || _saveList is null) return;
        var list = SaveLibrary.List();
        _saveList.Refresh(list.Entries, select, list.Failure == GameSaveFailure.None ? notice : $"the save folder could not be listed ({list.Failure})", clearSelection);
        _saveListPanel!.Render(_saveList, SelectedPreview());
        RefreshAreaStatus();
    }

    /// <param name="finished">True when a load or a save closes it (ARC-UI-011, ARC-UI-012: the menu waiting under it then ends).</param>
    private protected void EndSaveList(bool finished = false)
    {
        if (_saveListPanel is null || !_saveListPanel.IsOpen) return;
        GD.Print("ARC-UI-010 save list closed");
        _saveListPanel.CloseView(); _saveList = null; _saveListThumbnail = null; _saveListPreview = null;
        QuarantineWorld(); RefreshReadyStatus();
        SaveListClosedUnderMainMenu(finished);
    }

    /// <summary>Per frame while open: a session that is gone (map mode left, a reset) closes the window.</summary>
    private void SyncAreaSaveList()
    {
        if (SaveListOpen && !QuickKeysActive && !_menuAwaitsScene) EndSaveList();
    }

    /// <summary>While the window is open it owns the keys; false lets a typed key reach the description field.</summary>
    private protected bool HandleSaveListKey(InputEventKey key)
    {
        // ARC-UI-3512: a release the block swallows ends its press, so no later release acts for it.
        if (SaveListInputBlocked) { _saveListKeysArmed.Clear(); return true; }
        var routed = key.Keycode != Key.None ? key.Keycode : key.PhysicalKeycode;
        var typing = _saveListPanel!.TypingDescription;
        // ARC-INPUT-2647 (save and load lists are the menu handler's windows 7 and 8, 0x546EE0, ledger SF6): Escape acts on the
        // release; its press does nothing.
        if (routed == Key.Escape)
        {
            if (key.Pressed || key.Echo) return true;
            if (!_saveList!.Cancel()) EndSaveList();
            else _saveListPanel.Render(_saveList, SelectedPreview());
            return true;
        }
        // ARC-INPUT-2648 (same handler 0x546EE0, ledger SF6): Up, Down, Enter, Delete and Backspace are key events too, so they act on the
        // release of a press this window saw (echoes ignored, no repeat); the press does nothing. The release of a press made before the
        // window was there (Enter that chose Save in the menu) finds nothing armed, so one physical press never acts twice.
        if (!ReferenceEquals(_saveListKeysFor, _saveList)) { _saveListKeysFor = _saveList; _saveListKeysArmed.Clear(); }
        var listKey = routed is Key.Up or Key.Down or Key.Enter or Key.KpEnter || routed is Key.Delete or Key.Backspace && !typing;
        if (!listKey || key.Echo) return listKey || !typing;
        if (key.Pressed) { _saveListKeysArmed.Add(routed); return true; }
        if (!_saveListKeysArmed.Remove(routed)) return !typing;
        switch (routed)
        {
            case Key.Up: SaveListCommand(() => { _saveList!.Move(-1); return AreaSaveCommand.Nothing; }); break;
            case Key.Down: SaveListCommand(() => { _saveList!.Move(1); return AreaSaveCommand.Nothing; }); break;
            case Key.Enter or Key.KpEnter: SaveListCommand(() => _saveList!.Confirm()); break;
            default: SaveListCommand(() => _saveList!.RequestDelete()); break;
        }
        return true;
    }

    private AreaSaveList? _saveListKeysFor;
    private readonly HashSet<Key> _saveListKeysArmed = [];

    private void HandleSaveListPulse(IntentFrame intent)
    {
        if (MenuInputBlockedByFade) return;
        // ARC-UI-3512: only Cancel is checked here (this runs every frame); confirm and movement go through SaveListCommand.
        if (intent.Cancel) { if (_pendingLoad is not null) return; if (!_saveList!.Cancel()) EndSaveList(); else _saveListPanel!.Render(_saveList, SelectedPreview()); }
        else if (intent.Confirm) SaveListCommand(() => _saveList!.Confirm());
        else if (intent.MenuPressedDirection != 0) SaveListCommand(() => { _saveList!.Move(intent.MenuPressedDirection); return AreaSaveCommand.Nothing; });
    }

    private string AreaSaveListStatus() => !QuickKeysActive ? "" : SaveListOpen ? " | save list open: Escape closes"
        : _saveListStatus is null ? "" : " | save list: " + _saveListStatus;

    private protected AreaSaveListArtContent? _saveListArtContent;
    private string? _saveListArtModule;

    /// <summary>ARC-UI-3503 (MW33): a button's hint in the window's message window: <c>MainMenu.mes</c> 6999 as the title and the hint under it; leaving
    /// the button blanks the window. With no game text nothing is posted.</summary>
    private void ShowSaveListHint(int? message)
    {
        if (_saveListPanel is null) return;
        var texts = SaveMessageTexts();
        var entry = message is { } number && texts.Original(AreaMainMenuTexts.ButtonHintTitle) is { } title && texts.Original(number) is { } hint
            ? AreaMessageEntry.Text(AreaMessageKind.Hover, title + "\n" + hint) : null;
        _saveListPanel.ShowHint(entry, MessageLogNow);
    }

    /// <summary>ARC-UI-062: gives the window the current module's art, read on first use; nothing when it did not read.</summary>
    private void AttachSaveListArt(AreaSaveListPanel panel)
    {
        var module = _arguments?.ModulePath;
        if (_saveListArtContent is not null && module == _saveListArtModule) return;
        _saveListArtModule = module;
        var started = Time.GetTicksMsec();
        _saveListArtContent = SelfTestBootstrap || module is null ? AreaSaveListArtContent.Empty("self-test: no game folder") : AreaSaveListArtContent.Load(module);
        if (_saveListArtContent.Font is null)
        {
            panel.ClearArt();
            GD.Print($"ARC-UI-062 save window art not ready: {_saveListArtContent.Detail}");
            return;
        }
        var art = AreaSaveListArtLayout.ArtNumbers.Where(number => number is not (AreaSaveListArtLayout.FontArt or AreaSaveListArtLayout.TitleFontArt)
                && !AreaSaveListArtLayout.MessageArtNumbers.Contains(number))
            .ToDictionary(number => number, number => _saveListArtContent.Art[number].Frames.Select(frame => InterfaceHd.Texture(frame, premultipliedAlpha: true)).ToArray());
        var font = new AreaArtFontFace(_saveListArtContent.Art[AreaSaveListArtLayout.FontArt].Frames);
        // The message window draws its art without the premultiplied text material.
        panel.SetMessageArt(AreaSaveListArtLayout.MessageArtNumbers.ToDictionary(number => number,
            number => _saveListArtContent.Art[number].Frames.Select(frame => InterfaceHd.Texture(frame)).ToArray()));
        panel.SetArt(art, font, _saveListArtContent.NewSaveLabel, _saveListArtContent.Messages,
            AreaSaveListArtLayout.DateOrder(System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.ShortDatePattern), _saveListArtContent.StoryTexts,
            new AreaArtFontFace(_saveListArtContent.Art[AreaSaveListArtLayout.TitleFontArt].Frames));
        panel.PortraitSource = SavePortrait;
        GD.Print($"ARC-UI-062 save window art ready {_saveListArtContent.Detail}; glyphs={font.Frames.Count}; ms={Time.GetTicksMsec() - started}");
    }
}
