using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerAreaSaveList.cs; the game names none of them.
public partial class ViewerToolsApp
{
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
        var art = _saveListPanel!._art;
        var mode = _saveList!.Mode;
        await HdSmokeFrames(2);
        await HdInterfaceForSmoke("save list " + mode, () => (art.ScreenPointForSelfTest(0, 0), art.ScreenPointForSelfTest(800, 600)), async _ =>
        {
            require(art._art.Count > 0, "the window holds its art");
            foreach (var (number, frames) in art._art)
                require(frames.Length > 0 && frames.All(frame => frame is HdInterfaceTexture { IsHd: true }),
                    $"ARC-UI-115: save/load art {number}, {frames.Length} frames resolve HD");
            await check();
            GD.Print($"ARC-UI-115 native-smoke save/load HD PASS {mode} part={part}");
        }, require);
    }

    /// <summary>ARC-UI-2968: the notice and the question of an open save or load window are the original's text font and dialog box, not Godot's
    /// font or buttons: the auto-save is asked for and kept without a word, a load that fails shows the original's message with its icon, and a question is the dialog box with its text and no Godot button;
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
            require(list.Prompt == AreaSavePrompt.ConfirmDelete, "a delete of the auto-save asks first");
            SaveListCommand(() => list.Answer(true));
            await frames(2);
            require(list.Selected == auto && panel.ArtNoticeForSelfTest().Length == 0 && !panel._dialog.Visible && SaveLibrary.AutoSlot.Exists,
                "the auto-save is kept and nothing is written: " + panel.ArtNoticeForSelfTest());
        }
        // A save that is not there: the load fails, the window stays with its selection and says it as the original (5001, icon 442).
        if (list.Mode == AreaSaveListMode.Load && !_menuAwaitsScene)
        {
            var selected = list.Selected;
            SaveListCommand(() => new AreaSaveCommand(AreaSaveCommandKind.Load, "slot9998", ""));
            await frames(2);
            var told = AreaSaveMessages.LoadResult(SaveMessageTexts(), false);
            require(SaveListOpen && list.Selected == selected && panel.FailureForSelfTest() == told.Title && AreaMessageLayout.Draw(told).Icon == 442
                && panel._messageView._icon.IsVisibleInTree() && panel.ArtNoticeForSelfTest().Length == 0, "a failed load is told by the original's message: " + panel.FailureForSelfTest());
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_SAVE_CAPTURE") is { Length: > 0 } capture)
            {
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                SaveSmokeReadback(System.IO.Path.ChangeExtension(capture, null) + "-" + list.Mode.ToString().ToLowerInvariant() + "-failed.png", require);
            }
            panel._message.Reset(); // the hints checked next are held back for three seconds after a stored message
        }
        // A question to ask: an overwrite of a listed save in the save window, a delete of a listed save that is not the auto-save in the load window.
        var saving = list.Mode == AreaSaveListMode.Save;
        var askable = rows.ToList().FindIndex(row => row.Entry is { } entry && (saving || !entry.IsAuto));
        GD.Print($"ARC-UI-2968 save list art texts mode={list.Mode} rows={rows.Count} auto={auto} askable={askable} dialogArt={panel._dialog.HasArt}");
        if (askable >= 0)
        {
            var (prompt, word) = saving ? (AreaSavePrompt.ConfirmOverwrite, "Overwrite") : (AreaSavePrompt.ConfirmDelete, "Delete");
            SaveListCommand(() => { list.Select(askable); return AreaSaveCommand.Nothing; });
            SaveListCommand(() => saving ? list.Confirm() : list.RequestDelete());
            await frames(2);
            var asked = panel._dialog.TextForSelfTest();
            require(list.Prompt == prompt && (panel._dialog.HasArt
                ? panel._dialog.Visible && asked.StartsWith(word, StringComparison.Ordinal) && panel._noticeArt.Text.Length == 0
                : panel._noticeArt.Text.StartsWith(word, StringComparison.Ordinal)),
                "the question is the original's dialog box: " + asked);
            SaveListCommand(() => list.Answer(false));
            await frames(2);
            require(list.Prompt == AreaSavePrompt.None && !panel._dialog.Visible && panel._noticeArt.Text.Length == 0, "No closes the question box");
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
        var art = panel._art;
        var list = _saveList!;
        require(panel.ArtMode && _saveListArtContent is { ArtReady: true }, "the save window shows the game's art: " + _saveListArtContent?.Detail);
        var shown = art.ShownRowsForSelfTest();
        var font = _saveListArtContent!.Font!;
        var expected = list.Rows().Skip(art._top).Take(AreaSaveListArtLayout.ShownRows)
            .Select(row => AreaSaveListArtLayout.Fit(font, row.Entry?.DisplayDescription ?? panel.NewSaveRow(list.Description), AreaSaveListArtLayout.Row(0).Width)).ToArray();
        require(shown.Count > 0 && shown.SequenceEqual(expected), $"the rows show the descriptions: {string.Join(" | ", shown)}");
        require(panel.HintForSelfTest().Length == 0, "ARC-UI-3503: the message box is blank with nothing under the pointer: " + panel.HintForSelfTest());
        require(list.Selected < 0 || (list.Selected >= art._top && list.Selected < art._top + AreaSaveListArtLayout.ShownRows), "the selected row is shown");
        // ARC-UI-3511: both windows draw the scroll bar (also with a few saves): its rectangle, a range of the rows less eleven and the arts loaded.
        require(art._bar is { } bar && (bar.X, bar.Y, bar.Width, bar.Height) == AreaSaveListArtLayout.ScrollBar && bar.Maximum == AreaSaveListArtLayout.MaxScrollTop(list.Rows().Count)
            && bar.Value == art._top, "ARC-UI-3511: the save window shows the scroll bar at the scroll top");
        await SaveListArtTextsForSmoke(require, Frames);
        require(list.SelectedEntry is not null || art.InfoTextsForSelfTest().Count == 0, "ARC-UI-067: with no save selected the preview shows no info");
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
        require(panel.HintForSelfTest() == hintTexts.Original(AreaMainMenuTexts.ButtonHintTitle) + "\n" + hintTexts.Original(AreaSaveListArtLayout.Hint(AreaSaveListArtButton.Confirm, list.Mode)),
            "ARC-UI-3503: the confirm button's hint: " + panel.HintForSelfTest().Replace('\n', '|'));
        var toggleAt = art.ScreenPointForSelfTest(AreaSaveListArtLayout.Toggle.X + 16, AreaSaveListArtLayout.Toggle.Y + 16);
        Motion(toggleAt);
        require(panel.HintForSelfTest().EndsWith("\n" + hintTexts.Original(AreaSaveListArtLayout.ToggleHint), StringComparison.Ordinal),
            "ARC-UI-3503: the info toggle's hint: " + panel.HintForSelfTest().Replace('\n', '|'));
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
            Mode = list.Mode.ToString(), _saveListArtContent!.Detail, Rows = shown, Top = art._top, list.Selected }));
    }

    /// <summary>ARC-UI-067: the smokes' info display part on a selected save with details: its texts at the exe's places (MW24) and
    /// its portrait; a click on the toggle hides them with the button down and the next shows them again (MW25).
    /// ARC_AREA_SAVE_CAPTURE adds "-info" before the extension.</summary>
    // ARC-UI-3137: the question of a long description with the dialog art and with it dropped; saved as PREFIX-question-dialog.png and -noart.png when a prefix is given.
    private async Task CaptureSaveQuestionAsync(Action<bool, string> require, string? prefix)
    {
        var shown = _saveList!.SelectedEntry!;
        var longEntry = shown with { Summary = shown.Summary! with { Description = "Crossing the bridge at dawn before the long march to the northern gate of Tarant, where the caravan master waits with the letters for the harbour and the old clockmaker of the lower quarter" } };
        var list = new AreaSaveList(AreaSaveListMode.Save, [longEntry]);
        list.Select(1);
        list.Confirm();
        require(list.Prompt == AreaSavePrompt.ConfirmOverwrite, "the long-description question opened");
        foreach (var (name, art) in new[] { ("dialog", true), ("noart", false) })
        {
            var saved = _saveListPanel!._dialog._art;
            if (!art) _saveListPanel._dialog._art = null;
            _saveListPanel.Render(list, null);
            for (var i = 0; i < 3; i++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            }
            var (row, panel, textBottom, textTop) = _saveListPanel.QuestionLayoutForSelfTest();
            if (art) require(row is null && _saveListPanel._dialog.Visible, "with the dialog art the box answers and no Yes/No row shows");
            else
                require(row is { } r && panel.Encloses(r) && r.Position.Y >= textBottom - 0.5f && textTop >= panel.Position.Y + 4 && r.End.Y <= panel.End.Y - 4,
                    $"without the dialog art the text starts below the frame's top and the Yes/No row lies inside the panel under it, with a margin: row {row} panel {panel} text {textTop}..{textBottom}");
            if (prefix is { Length: > 0 })
            {
                using var shot = GetViewport().GetTexture().GetImage();
                var path = System.IO.Path.GetFullPath(prefix) + $"-question-{name}.png";
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
                require(shot.SavePng(path) == Error.Ok, "question capture saved " + path);
            }
            _saveListPanel!._dialog._art = saved;
        }
        list.Cancel();
        _saveListPanel!.Render(_saveList, null);
    }

    private Task SaveInfoForSmoke(Action<bool, string> require, Func<Vector2, Task> click) =>
        SaveWindowHdForSmoke("info", () => SaveInfoForSmokeCore(require, click), require);

    private async Task SaveInfoForSmokeCore(Action<bool, string> require, Func<Vector2, Task> click)
    {
        var art = _saveListPanel!._art;
        var content = _saveListArtContent!;
        var entry = _saveList!.SelectedEntry;
        var info = entry is null ? null : AreaSaveListArtLayout.Info(entry, content.StoryTexts);
        require(info is not null, $"the selected save has details: {entry?.Name} {entry?.Details}");
        var order = AreaSaveListArtLayout.DateOrder(System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.ShortDatePattern);
        var expected = AreaSaveListArtLayout.InfoTexts(content.Font!, info!, content.Messages, order);
        string Shown() => string.Join(" | ", art.InfoTextsForSelfTest().Select(text => $"{text.Text}@{text.X},{text.Y}"));
        require(art._infoShown && art.InfoTextsForSelfTest().SequenceEqual(expected), "the info texts show at the exe's places: " + Shown());
        require(info!.Portrait > 0 && art.PortraitDrawnForSelfTest(), $"the save's portrait {info.Portrait} is drawn");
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
        require(!art._infoShown && art.ToggleFrameForSelfTest() == 1 && art.InfoTextsForSelfTest().Count == 0,
            $"a click on the toggle hid the info, the button down: frame {art.ToggleFrameForSelfTest()} texts {Shown()}");
        await click(toggle);
        require(art._infoShown && art.ToggleFrameForSelfTest() == 0 && art.InfoTextsForSelfTest().SequenceEqual(expected),
            $"the next click showed it again, the button up: frame {art.ToggleFrameForSelfTest()}");
        GD.Print("ARC-UI-067 native-smoke save info PASS " + System.Text.Json.JsonSerializer.Serialize(new {
            entry!.Name, info.Portrait, Story = info.StoryText, Order = order.ToString(), Texts = expected.Select(text => $"{text.Text}@{text.X},{text.Y}") }));
    }
}
