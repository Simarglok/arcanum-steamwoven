using Arcanum.Input;
using Arcanum.Session;
using Arcanum.TerrainViewer.Core;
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
    private AreaSaveListPanel? _saveListPanel;
    private AreaSaveList? _saveList;
    // PNG bytes live in a holder only while the window is open (the ready app keeps no byte arrays: ARC-RENDER-003 self-test).
    private sealed record SavePicture(byte[] Png);
    private SavePicture? _saveListThumbnail;
    private (string Name, DateTime Saved, SavePicture? Picture)? _saveListPreview;
    private string? _saveListStatus;
    private bool SaveListOpen => _saveListPanel?.IsOpen == true;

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

    private void OpenSaveList(AreaSaveListMode mode)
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
        _saveListThumbnail = mode == AreaSaveListMode.Save && CaptureSaveThumbnail() is { } png ? new(png) : null;
        if (_saveListPanel is null)
        {
            _saveListPanel = new AreaSaveListPanel(); AddChild(_saveListPanel);
            _saveListPanel.RowRequested += row => SaveListCommand(() => { _saveList!.Select(row); return AreaSaveCommand.Nothing; });
            _saveListPanel.RowActivated += row => SaveListCommand(() => _saveList!.Activate(row));
            _saveListPanel.ConfirmRequested += () => SaveListCommand(() => _saveList!.Confirm());
            _saveListPanel.DeleteRequested += () => SaveListCommand(() => _saveList!.RequestDelete());
            _saveListPanel.AnswerRequested += yes => SaveListCommand(() => _saveList!.Answer(yes));
            _saveListPanel.CloseRequested += () => { if (!MenuInputBlockedByFade) EndSaveList(); };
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
        if (DialogBoxArt() is { } dialogArt) _saveListPanel.SetDialogArt(dialogArt);
        // A quick key held across the window must not act on its release afterwards (its press predates the window).
        QuarantineWorld(); _quickKeys.Reset();
        StopWorldRoute("SAVE_LIST");
        // ARC-UI-3503 (MW34): from the main menu there is no game behind the window: its lens is black.
        _saveListPanel.SetLensBlack(_mainMenu is { Root: AreaMenuWindow.Main } || _menuAwaitsScene);
        _saveList = new AreaSaveList(mode, list.Entries);
        // Same layer as the windows: the last child draws on top, so the list is above a window under the menu.
        if (_saveListPanel.GetParent() == this) MoveChild(_saveListPanel, GetChildCount() - 1);
        _saveListPanel.Open(_saveList, SelectedPreview());
        _saveListStatus = null;
        GD.Print($"ARC-UI-010 save list open mode={mode} saves={list.Entries.Count} truncated={list.Truncated} thumbnail={_saveListThumbnail?.Png.Length ?? 0}");
        RefreshReadyStatus();
    }

    /// <summary>The selected save's preview, read once per save and file date.</summary>
    private byte[]? SelectedPreview()
    {
        if (_saveList?.SelectedEntry is not { HasThumbnail: true } entry) return null;
        if (_saveListPreview is { } cached && cached.Name == entry.Name && cached.Saved == entry.SavedAtUtc) return cached.Picture?.Png;
        var png = SaveLibrary.ReadThumbnail(entry.Name);
        _saveListPreview = (entry.Name, entry.SavedAtUtc, png is null ? null : new(png));
        return png;
    }

    /// <summary>Runs one step of the window (a selection, a confirm, an answer) and then the command it returns.</summary>
    private void SaveListCommand(Func<AreaSaveCommand> step)
    {
        if (!SaveListOpen || _saveList is null || _pendingLoad is not null || MenuInputBlockedByFade) return; // ARC-UI-1504: the window takes no input while its load waits for the screen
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
    private void EndSaveList(bool finished = false)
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
    private bool HandleSaveListKey(InputEventKey key)
    {
        if (MenuInputBlockedByFade) return true;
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
        if (intent.Cancel) { if (!_saveList!.Cancel()) EndSaveList(); else _saveListPanel!.Render(_saveList, SelectedPreview()); }
        else if (intent.Confirm) SaveListCommand(() => _saveList!.Confirm());
        else if (intent.MenuPressedDirection != 0) SaveListCommand(() => { _saveList!.Move(intent.MenuPressedDirection); return AreaSaveCommand.Nothing; });
    }

    private string AreaSaveListStatus() => !QuickKeysActive ? "" : SaveListOpen ? " | save list open: Escape closes"
        : _saveListStatus is null ? "" : " | save list: " + _saveListStatus;

    private AreaSaveListArtContent? _saveListArtContent;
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

    /// <summary>The smokes' art part of an open save or load window: the original's look with its rows at the exe's places (MW13),
    /// the selected row in view; the pointer over the confirm button lights it (frame 2, GB4). ARC_AREA_SAVE_CAPTURE saves an in-app
    /// readback of the window to the caller's ignored path (the mode's name is added before the extension).</summary>
    private Task SaveListArtForSmoke(Action<bool, string> require) =>
        SaveWindowHdForSmoke("art", () => SaveListArtForSmokeCore(require), require);

    // ARC-UI-115, ARC-DEV-2293: ARC_SAVE_HD_VERIFY=1 (with ARC_HD_PACK) runs the window's part with the HD interface switched on, never persisted, so the
    // ARC_AREA_SAVE_CAPTURE pictures are HD; restored even after a failed assertion.
    private async Task SaveWindowHdForSmoke(string part, Func<Task> check, Action<bool, string> require)
    {
        if (!HdVerifyOn("ARC_SAVE_HD_VERIFY"))
        {
            await check();
            return;
        }
        var art = _saveListPanel!.ArtForSelfTest;
        var mode = _saveList!.Mode;
        await HdSmokeFrames(2);
        await HdInterfaceForSmoke("save list " + mode, () => (art.ScreenPointForSelfTest(0, 0), art.ScreenPointForSelfTest(800, 600)), async _ =>
        {
            require(art.TexturesForSelfTest.Count > 0, "the window holds its art");
            foreach (var (number, frames) in art.TexturesForSelfTest)
                require(frames.Length > 0 && frames.All(frame => frame is HdInterfaceTexture { IsHd: true }),
                    $"ARC-UI-115: save/load art {number}, {frames.Length} frames resolve HD");
            await check();
            GD.Print($"ARC-UI-115 native-smoke save/load HD PASS {mode} part={part}");
        }, require);
    }

    /// <summary>ARC-UI-2968: the notice and the question of an open save or load window are the original's text font and dialog box, not Godot's
    /// font or buttons: a refusal's notice is an art paragraph, and a question is the dialog box with its text and no Godot button;
    /// the selection is put back at the end.</summary>
    private async Task SaveListArtTextsForSmoke(Action<bool, string> require, Func<int, Task> frames)
    {
        var panel = _saveListPanel!;
        var list = _saveList!;
        var kept = list.Selected;
        var rows = list.Rows();
        var auto = rows.ToList().FindIndex(row => row.Entry is { IsAuto: true });
        if (auto >= 0)
        {
            SaveListCommand(() => { list.Select(auto); return AreaSaveCommand.Nothing; });
            SaveListCommand(() => list.RequestDelete());
            await frames(2);
            require(panel.ArtNoticeForSelfTest == "the auto-save cannot be deleted" && panel.NoticeArtForSelfTest.Items.Count > 0 && !panel.DialogForSelfTest.Visible,
                "a refusal's notice is art text in the message box: " + panel.ArtNoticeForSelfTest);
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_SAVE_CAPTURE") is { Length: > 0 } capture)
            {
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                SaveSmokeReadback(System.IO.Path.ChangeExtension(capture, null) + "-" + list.Mode.ToString().ToLowerInvariant() + "-notice.png", require);
            }
        }
        // A question to ask: an overwrite of a listed save in the save window, a delete of a listed save that is not the auto-save in the load window.
        var saving = list.Mode == AreaSaveListMode.Save;
        var askable = rows.ToList().FindIndex(row => row.Entry is { } entry && (saving || !entry.IsAuto));
        GD.Print($"ARC-UI-2968 save list art texts mode={list.Mode} rows={rows.Count} auto={auto} askable={askable} dialogArt={panel.DialogForSelfTest.HasArt}");
        if (askable >= 0)
        {
            var (prompt, word) = saving ? (AreaSavePrompt.ConfirmOverwrite, "Overwrite") : (AreaSavePrompt.ConfirmDelete, "Delete");
            SaveListCommand(() => { list.Select(askable); return AreaSaveCommand.Nothing; });
            SaveListCommand(() => saving ? list.Confirm() : list.RequestDelete());
            await frames(2);
            var asked = panel.DialogForSelfTest.TextForSelfTest;
            require(list.Prompt == prompt && (panel.DialogForSelfTest.HasArt
                ? panel.DialogForSelfTest.Visible && asked.StartsWith(word, StringComparison.Ordinal) && panel.NoticeArtForSelfTest.Text.Length == 0
                : panel.NoticeArtForSelfTest.Text.StartsWith(word, StringComparison.Ordinal)),
                "the question is the original's dialog box: " + asked);
            SaveListCommand(() => list.Answer(false));
            await frames(2);
            require(list.Prompt == AreaSavePrompt.None && !panel.DialogForSelfTest.Visible && panel.NoticeArtForSelfTest.Text.Length == 0, "No closes the question box");
        }
        if (kept >= 0) SaveListCommand(() => { list.Select(kept); return AreaSaveCommand.Nothing; });
        await frames(1);
    }

    private async Task SaveListArtForSmokeCore(Action<bool, string> require)
    {
        async Task Frames(int count)
        {
            for (var i = 0; i < count; i++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            }
        }
        var panel = _saveListPanel!;
        var art = panel.ArtForSelfTest;
        var list = _saveList!;
        require(panel.ArtMode && _saveListArtContent is { ArtReady: true }, "the save window shows the game's art: " + _saveListArtContent?.Detail);
        var shown = art.ShownRowsForSelfTest;
        var font = _saveListArtContent!.Font!;
        var expected = list.Rows().Skip(art.TopForSelfTest).Take(AreaSaveListArtLayout.ShownRows)
            .Select(row => AreaSaveListArtLayout.Fit(font, row.Entry?.DisplayDescription ?? panel.NewSaveRow(list.Description), AreaSaveListArtLayout.Row(0).Width)).ToArray();
        require(shown.Count > 0 && shown.SequenceEqual(expected), $"the rows show the descriptions: {string.Join(" | ", shown)}");
        require(panel.HintForSelfTest.Length == 0, "ARC-UI-3503: the message box is blank with nothing under the pointer: " + panel.HintForSelfTest);
        require(list.Selected < 0 || (list.Selected >= art.TopForSelfTest && list.Selected < art.TopForSelfTest + AreaSaveListArtLayout.ShownRows), "the selected row is shown");
        await SaveListArtTextsForSmoke(require, Frames);
        require(list.SelectedEntry is not null || art.InfoTextsForSelfTest.Count == 0, "ARC-UI-067: with no save selected the preview shows no info");
        await Frames(2);
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_SAVE_CAPTURE") is { Length: > 0 } capture)
        {
            SaveSmokeReadback(System.IO.Path.ChangeExtension(capture, null) + "-" + list.Mode.ToString().ToLowerInvariant() + System.IO.Path.GetExtension(capture), require);
        }
        // ARC-UI-2891: the same window in the column mode of the Steamwoven layout (opt-in, ARC_AREA_MENU_COLUMN).
        if (ColumnMenuSmokeOn()) await SaveListColumnForSmoke(require, Frames);
        var (_, cx, cy) = AreaSaveListArtLayout.Button(AreaSaveListArtButton.Confirm);
        var over = art.ScreenPointForSelfTest(cx + 30, cy + 30);
        var away = art.ScreenPointForSelfTest(400, 20);
        // ARC-UI-3888: a smoke window is a real window, and its engine can take a view's hover away at any frame (see BarSmokePointer): each motion and what it lights and
        // writes have no frame between them. The pointer comes from off the buttons, so each hover is a real entry (it posts the hint).
        void Motion(Vector2 at) => GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at });
        Motion(away);
        Motion(over);
        require(art.FrameForSelfTest(AreaSaveListArtButton.Confirm) == 2 && art.FrameForSelfTest(AreaSaveListArtButton.Back) == 0,
            "the pointer over the confirm button lights it: " + art.FrameForSelfTest(AreaSaveListArtButton.Confirm));
        // ARC-UI-3503 (MW33): and posts its hint under the title; the toggle's hint too.
        var hintTexts = SaveMessageTexts();
        require(panel.HintForSelfTest == hintTexts.Original(AreaMainMenuTexts.ButtonHintTitle) + "\n" + hintTexts.Original(AreaSaveListArtLayout.Hint(AreaSaveListArtButton.Confirm, list.Mode)),
            "ARC-UI-3503: the confirm button's hint: " + panel.HintForSelfTest.Replace('\n', '|'));
        var toggleAt = art.ScreenPointForSelfTest(AreaSaveListArtLayout.Toggle.X + 16, AreaSaveListArtLayout.Toggle.Y + 16);
        Motion(toggleAt);
        require(panel.HintForSelfTest.EndsWith("\n" + hintTexts.Original(AreaSaveListArtLayout.ToggleHint), StringComparison.Ordinal),
            "ARC-UI-3503: the info toggle's hint: " + panel.HintForSelfTest.Replace('\n', '|'));
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_SAVE_CAPTURE") is { Length: > 0 } hintCapture)
        {
            Motion(away);
            Motion(toggleAt);
            await Frames(1);
            SaveSmokeReadback(System.IO.Path.ChangeExtension(hintCapture, null) + $"-{list.Mode}-hint.png", require);
        }
        // Capture both bottom arrows idle, hovered and held, without releasing over a button (which would act).
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_SAVE_CAPTURE") is { Length: > 0 } stateCapture)
        {
            // The window's GUI routes the pointer to both arrows: hover, press and a release off every button (which acts on nothing).
            foreach (var button in new[] { AreaSaveListArtButton.Confirm, AreaSaveListArtButton.Back })
            {
                var (_, x, y) = AreaSaveListArtLayout.Button(button);
                var point = art.ScreenPointForSelfTest(x + 30, y + 30);
                Motion(away);
                Motion(point);
                require(art.FrameForSelfTest(button) == 2, "routed arrow hover: " + button);
                foreach (var pressed in new[] { true, false })
                {
                    var at = pressed ? point : away;
                    GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed,
                        Position = at, GlobalPosition = at, ButtonMask = pressed ? MouseButtonMask.Left : 0 });
                    require(art.FrameForSelfTest(button) == (pressed ? 1 : 0), "routed arrow held/idle: " + button);
                }
            }
            // ARC-UI-3888: the captured looks outlive frames, so the engine's GUI input is off meanwhile (it drops its hover at once and routes nothing to the view) and the
            // view takes the pointer itself, at its own coordinates.
            GetViewport().GuiDisableInput = true;
            try
            {
                foreach (var button in new[] { AreaSaveListArtButton.Confirm, AreaSaveListArtButton.Back })
                {
                    var (_, x, y) = AreaSaveListArtLayout.Button(button);
                    var point = new Vector2(x + 30, y + 30);
                    art._GuiInput(new InputEventMouseMotion { Position = point });
                    require(art.FrameForSelfTest(button) == 2, "arrow hover: " + button);
                    await Frames(1);
                    SaveSmokeReadback(System.IO.Path.ChangeExtension(stateCapture, null) + $"-{list.Mode}-{button}-hover.png", require);
                    foreach (var pressed in new[] { true, false })
                    {
                        art._GuiInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed,
                            Position = pressed ? point : new Vector2(400, 20), ButtonMask = pressed ? MouseButtonMask.Left : 0 });
                        require(art.FrameForSelfTest(button) == (pressed ? 1 : 0), "arrow held/idle: " + button);
                        await Frames(1);
                        SaveSmokeReadback(System.IO.Path.ChangeExtension(stateCapture, null) + $"-{list.Mode}-{button}-{(pressed ? "down" : "idle")}.png", require);
                    }
                }
            }
            finally { GetViewport().GuiDisableInput = false; }
        }
        Motion(away);
        await Frames(1);
        GD.Print("ARC-UI-062 native-smoke save window art PASS " + System.Text.Json.JsonSerializer.Serialize(new {
            Mode = list.Mode.ToString(), _saveListArtContent!.Detail, Rows = shown, Top = art.TopForSelfTest, list.Selected }));
    }

    /// <summary>ARC-UI-067: the smokes' info display part on a selected save with details: its texts at the exe's places (MW24) and
    /// its portrait; a click on the toggle hides them with the button down and the next shows them again (MW25).
    /// ARC_AREA_SAVE_CAPTURE adds "-info" before the extension.</summary>
    private Task SaveInfoForSmoke(Action<bool, string> require, Func<Vector2, Task> click) =>
        SaveWindowHdForSmoke("info", () => SaveInfoForSmokeCore(require, click), require);

    private async Task SaveInfoForSmokeCore(Action<bool, string> require, Func<Vector2, Task> click)
    {
        var art = _saveListPanel!.ArtForSelfTest;
        var content = _saveListArtContent!;
        var entry = _saveList!.SelectedEntry;
        var info = entry is null ? null : AreaSaveListArtLayout.Info(entry, content.StoryTexts);
        require(info is not null, $"the selected save has details: {entry?.Name} {entry?.Details}");
        var order = AreaSaveListArtLayout.DateOrder(System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.ShortDatePattern);
        var expected = AreaSaveListArtLayout.InfoTexts(content.Font!, info!, content.Messages, order);
        string Shown() => string.Join(" | ", art.InfoTextsForSelfTest.Select(text => $"{text.Text}@{text.X},{text.Y}"));
        require(art.InfoShownForSelfTest && art.InfoTextsForSelfTest.SequenceEqual(expected), "the info texts show at the exe's places: " + Shown());
        require(info!.Portrait > 0 && art.PortraitDrawnForSelfTest, $"the save's portrait {info.Portrait} is drawn");
        for (var i = 0; i < 2; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        }
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_SAVE_CAPTURE") is { Length: > 0 } capture)
        {
            SaveSmokeReadback(System.IO.Path.ChangeExtension(capture, null) + "-info" + System.IO.Path.GetExtension(capture), require);
        }
        var toggle = art.ScreenPointForSelfTest(AreaSaveListArtLayout.Toggle.X + 16, AreaSaveListArtLayout.Toggle.Y + 16);
        await click(toggle);
        require(!art.InfoShownForSelfTest && art.ToggleFrameForSelfTest == 1 && art.InfoTextsForSelfTest.Count == 0,
            $"a click on the toggle hid the info, the button down: frame {art.ToggleFrameForSelfTest} texts {Shown()}");
        await click(toggle);
        require(art.InfoShownForSelfTest && art.ToggleFrameForSelfTest == 0 && art.InfoTextsForSelfTest.SequenceEqual(expected),
            $"the next click showed it again, the button up: frame {art.ToggleFrameForSelfTest}");
        GD.Print("ARC-UI-067 native-smoke save info PASS " + System.Text.Json.JsonSerializer.Serialize(new {
            entry!.Name, info.Portrait, Story = info.StoryText, Order = order.ToString(), Texts = expected.Select(text => $"{text.Text}@{text.X},{text.Y}") }));
    }
}
