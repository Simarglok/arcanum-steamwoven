using Arcanum.Session;
using Arcanum.TerrainViewer.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-2190 (owner QA epic #2185, slice 5): the owner-checks overlay. Ctrl+Q (Q has no binding in the original's WORLD and a Ctrl
// letter is silenced, ARC-INPUT-004) opens it over the game in the AREA and WORLD modes, in play, in the main menu and over any other
// window, but only when the owner-QA flag or marker is on and the QA folder is found (OwnerQaFiles.FindFolder): a normal player build
// has neither, so the key stays free and nothing is drawn. It lists the steps of local/qa/checks.json (the page's snapshot of the
// owner list), the current step first; Same / Differs / Cannot test and a note are appended to local/qa/results.jsonl (the format of
// ARC-DEV-2187, with the build's commit), and `./arcanum qa sync` or the running page turns a new differs into an issue. Send report
// writes the Ctrl+B report of the moment the key was pressed (screenshot, last 120 s of the log, a save), tagged with the step
// (ARC-DEV-2189 `Check:` line), and records its folder name in the step's result. The current step is also written to
// active-check.txt, so the page and Ctrl+B follow it. Ctrl+Shift+Q hides or shows the read-only plate that keeps the current step
// on screen (it draws no original art and takes no click). The window is modal like the bug report's (the game clock pauses).
public partial class TerrainViewerApp
{
    private AreaOwnerQaPanel? _ownerQaPanel;
    private AreaOwnerQaPlate? _ownerQaPlate;
    private OwnerQaSession? _ownerQa;
    private BugReportMoment? _ownerQaMoment;
    private bool _ownerQaPlateOn = true;
    private bool _ownerQaChecked;
    private ulong _ownerQaPollMs;
    private readonly OwnerQaInputRouter _ownerQaRouter = new();
    private Control? _ownerQaFocus;
    private bool OwnerQaOpen => _ownerQaPanel?.IsOpen == true;
    // ARC-DEV-3835: one line, letters of any alphabet kept as they are (the owner reads the note back from the log).
    private static readonly System.Text.Json.JsonSerializerOptions ReadableJson = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The QA folder when the overlay is on for this run, else null (a normal player build: always null).</summary>
    private static string? OwnerQaFolderNow()
    {
        try
        {
            return OwnerQaFiles.FindFolder([BugReportLocation.LaunchFolder(OS.GetExecutablePath()), ProjectSettings.GlobalizePath("res://")],
                ViewerAutomatedStorage.Automated, System.Environment.GetEnvironmentVariable(OwnerQaFiles.FolderVariable),
                System.Environment.GetEnvironmentVariable(OwnerQaFiles.EnabledVariable));
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>The session over the QA folder (made once per folder); false when the overlay is off. ARC-DEV-2236: the flag and the marker
    /// are read every time, so turning the overlay off drops the session and hides the plate, and turning it on shows the plate.</summary>
    private bool EnsureOwnerQa()
    {
        var folder = OwnerQaFolderNow();
        if (folder is null)
        {
            if (_ownerQa is not null && !OwnerQaOpen) { _ownerQa = null; _ownerQaPlate?.Set(null, false, false); }
            return false;
        }
        if (_ownerQa is null || _ownerQa.Folder != folder)
        {
            var build = ViewerBuild.Current;
            _ownerQa = new OwnerQaSession(folder, build.Commit ?? build.Text);
        }
        if (_ownerQaPlate is null) { _ownerQaPlate = new AreaOwnerQaPlate(); AddChild(_ownerQaPlate); }
        UpdateOwnerQaPlate();
        return true;
    }

    private void UpdateOwnerQaPlate() => _ownerQaPlate?.Set(_ownerQa?.Current, _ownerQaPlateOn, _ownerQa?.CurrentPicked ?? false);

    /// <summary>Per frame in a game: every two seconds the flag, the marker and the folder are read again (a marker added or removed while
    /// the game runs shows or hides the plate), a list that passed the age limit is dropped (ARC-DEV-3859), and the plate follows the step
    /// of the QA page.</summary>
    private void SyncOwnerQa()
    {
        if (OwnerQaOpen) return;
        var now = Time.GetTicksMsec();
        if (_ownerQaChecked && now < _ownerQaPollMs) return;
        _ownerQaChecked = true;
        _ownerQaPollMs = now + 2000;
        if (!EnsureOwnerQa()) return;
        if (_ownerQa!.Poll(DateTime.UtcNow)) UpdateOwnerQaPlate();
    }

    /// <summary>After the bug report in the WORLD input route: Ctrl+Q opens the overlay (only when it is on), the open overlay owns every
    /// event, Ctrl+Shift+Q hides or shows the plate. True when the event is the overlay's.</summary>
    private bool RouteOwnerQaInput(InputEvent input)
    {
        var key = input is InputEventKey code
            ? new OwnerQaKey((int)(code.Keycode != Key.None ? code.Keycode : code.PhysicalKeycode), code.Keycode == Key.Q || code.PhysicalKeycode == Key.Q,
                (code.Keycode != Key.None ? code.Keycode : code.PhysicalKeycode) == Key.Escape, code.Pressed, code.Echo, code.CtrlPressed, code.ShiftPressed,
                code.AltPressed, code.MetaPressed)
            : null;
        var wasOpen = OwnerQaOpen;
        switch (_ownerQaRouter.Route(key, wasOpen, EnsureOwnerQa))
        {
            case OwnerQaRoute.PassThrough: return false;
            // Open: the overlay owns the event (its text field may take it). Closed: the release of the key that closed it, swallowed.
            case OwnerQaRoute.Consumed: if (!wasOpen) GetViewport().SetInputAsHandled(); break;
            case OwnerQaRoute.Open: GetViewport().SetInputAsHandled(); OpenOwnerQa(); break;
            case OwnerQaRoute.TogglePlate: GetViewport().SetInputAsHandled(); _ownerQaPlateOn = !_ownerQaPlateOn; UpdateOwnerQaPlate(); break;
            case OwnerQaRoute.Close: GetViewport().SetInputAsHandled(); EndOwnerQa(); break;
        }
        return true;
    }

    private void OpenOwnerQa()
    {
        if (OwnerQaOpen || _exiting || _ownerQa is null) return;
        _ownerQa.Reload(); _ownerQa.TouchActive();
        // The key's moment, as Ctrl+B keeps it: the screen as drawn (the plate included), the log of the last 120 s and the facts. The save
        // and the companion record wait for Send (ARC-DEV-2236): an overlay opened for a step and closed again changes nothing in the game.
        var moment = CaptureBugReportMoment(withSave: false);
        _ownerQaMoment = moment;
        UpdateOwnerQaPlate();   // ARC-DEV-3246: the reload may have dropped the list the plate shows
        if (_ownerQaPanel is null)
        {
            _ownerQaPanel = new AreaOwnerQaPanel(); AddChild(_ownerQaPanel);
            _ownerQaPanel.MarkRequested += MarkOwnerQa;
            _ownerQaPanel.NextRequested += () =>
            {
                var before = _ownerQa!.CurrentId;
                if (!_ownerQa.AdvanceToNextOpen(out var problem)) _ownerQaPanel!.ShowNotice("No other step is open.");
                else if (_ownerQa.CurrentId != before) AfterOwnerQaStepChange(problem);
            };
            _ownerQaPanel.ReopenRequested += () =>
            {
                var id = _ownerQa!.CurrentId;
                var problem = _ownerQa.Reopen(DateTime.UtcNow);
                GD.Print($"ARC-DEV-2768 owner checks reopen step={id ?? "none"} problem={problem ?? "none"}");
                _ownerQaPanel!.Refresh(problem is null ? $"{id}: reopened (answer and report mark cleared)" : "Not written: " + problem);
                UpdateOwnerQaPlate();
            };
            _ownerQaPanel.StepChosen += PickOwnerQaStep;
            _ownerQaPanel.FilterChanged += () => _ownerQaPanel!.Refresh(null);
            _ownerQaPanel.SendRequested += SendOwnerQaReport;
            _ownerQaPanel.CloseRequested += EndOwnerQa;
        }
        _ownerQaFocus = GetViewport().GuiGetFocusOwner();
        QuarantineWorld(); _quickKeys.Reset();
        StopWorldRoute("OWNER_QA");
        _ownerQaPanel.Open(_ownerQa, moment.ScreenshotMissing is null ? "" : "No screenshot: " + moment.ScreenshotMissing + ".");
        GD.Print($"ARC-DEV-2190 owner checks open steps={_ownerQa.Steps.Count} current={_ownerQa.CurrentId ?? "none"} problem={_ownerQa.Problem ?? "none"}");
        RefreshReadyStatus();
    }

    /// <summary>ARC-DEV-3245: a row of the list was chosen: the owner's pick. Choosing the row of an offered current step picks it and
    /// keeps the typed note.</summary>
    private void PickOwnerQaStep(string id)
    {
        if (id != _ownerQa!.CurrentId) AfterOwnerQaStepChange(_ownerQa.SetCurrent(id));
        else if (!_ownerQa.CurrentPicked)
        {
            var problem = _ownerQa.SetCurrent(id);
            _ownerQaPanel!.Refresh(problem is null ? "" : "The current step could not be written for Ctrl+B: " + problem, rebuild: false);
            UpdateOwnerQaPlate();
        }
    }

    private void AfterOwnerQaStepChange(string? problem)
    {
        _ownerQaPanel!.ClearNote();
        // The list keeps its order (a click or an arrow key only moves the current mark), so keyboard browsing goes on from the row.
        _ownerQaPanel.Refresh(problem is null ? "" : "The current step could not be written for Ctrl+B: " + problem, rebuild: false);
        UpdateOwnerQaPlate();
    }

    private void MarkOwnerQa(string status)
    {
        var id = _ownerQa?.CurrentId;
        var problem = _ownerQa!.Mark(status, _ownerQaPanel!.Note, DateTime.UtcNow);
        GD.Print($"ARC-DEV-2190 owner checks mark step={id ?? "none"} status={status} problem={problem ?? "none"}");
        _ownerQaPanel.Refresh(problem is null ? $"{id}: {status} (written to local/qa/results.jsonl; ./arcanum qa sync creates the issue of a difference)" : "Not written: " + problem);
        UpdateOwnerQaPlate();
    }

    private void SendOwnerQaReport()
    {
        if (_ownerQa?.CurrentId is not { } id) { _ownerQaPanel!.ShowNotice("Pick a step first: a report is tagged with it."); return; }
        if (_ownerQaMoment is not { } moment) { _ownerQaPanel!.ShowNotice("This moment is already sent: close the window and open it again for a new report."); return; }
        var note = _ownerQaPanel!.Note;
        // The save at Send: the world is paused and quarantined under the overlay, so it is the game as at the key.
        var (save, saveMissing) = CaptureBugReportSave(moment.Thumbnail, moment.TakenLocal);
        var result = WriteBugReportMoment(moment with { Save = save, SaveMissing = saveMissing }, note, id);
        _hud?.SetNotice(result.Status);
        if (result.Folder is null) { _ownerQaPanel.ShowNotice("The report could not be written (press Send report to try again): " + string.Join("; ", result.Failed)); return; }
        _ownerQaMoment = null;
        _ownerQa.TouchActive();
        var name = System.IO.Path.GetFileName(result.Folder.TrimEnd('/', '\\'));
        var problem = _ownerQa.RecordReport(name, note, DateTime.UtcNow);
        // ARC-DEV-2797: the session moved on to the next unanswered step; the sent note belongs to the one before it.
        var moved = _ownerQa.CurrentId != id;
        if (moved) { _ownerQaPanel.ClearNote(); UpdateOwnerQaPlate(); }
        GD.Print($"ARC-DEV-2797 owner checks sent step={id} current={_ownerQa.CurrentId ?? "none"} problem={problem ?? "none"}");
        _ownerQaPanel.Refresh((result.Saved ? "Report saved in " : "Report INCOMPLETE in ") + result.Folder
            + (problem is null ? ", its folder name recorded for " + id + "." : ". Not fully written: " + problem)
            + (moved && problem is null ? _ownerQa.MovedNotice(id) : "")
            + (result.Failed.Count == 0 ? "" : " Not written: " + string.Join("; ", result.Failed)));
    }

    /// <summary>ARC-DEV-2797: a Ctrl+B report was recorded for <paramref name="check"/> in <paramref name="folder"/>: the overlay's
    /// session over that folder moves on from it, and the plate (and the window under the report, when open) follow.</summary>
    private void MoveOwnerQaOnAfterReport(string folder, string check)
    {
        if (_ownerQa is null || !string.Equals(System.IO.Path.GetFullPath(_ownerQa.Folder), System.IO.Path.GetFullPath(folder), StringComparison.Ordinal)) return;
        var before = _ownerQa.CurrentId;
        _ownerQa.MoveOnAfterReport(check, out var problem);
        GD.Print($"ARC-DEV-2797 owner checks tagged report step={check} current={_ownerQa.CurrentId ?? "none"} problem={problem ?? "none"}");
        if (OwnerQaOpen)
        {
            var unsent = "";
            if (_ownerQa.CurrentId != before)
            {
                // The note typed in this window was not sent with the report: it is not carried to the next step, but it is shown
                // (ARC-DEV-3835: a bounded line; a longer one whole in the log).
                unsent = _ownerQa.UnsentNote(before, _ownerQaPanel!.Note, _ownerQaPanel.PrefilledNote);
                if (OwnerQaSession.NoticeText(unsent) != unsent)
                    GD.Print($"ARC-DEV-3835 owner checks unsent note step={before ?? "none"} note={System.Text.Json.JsonSerializer.Serialize(unsent, ReadableJson)}");
                _ownerQaPanel.ClearNote();
            }
            _ownerQaPanel!.Refresh(_ownerQa.ReportMovedNotice(check, before, unsent, problem));
        }
        UpdateOwnerQaPlate();
    }

    private void EndOwnerQa()
    {
        if (_ownerQaPanel is null || !_ownerQaPanel.IsOpen) return;
        GD.Print("ARC-DEV-2190 owner checks closed");
        _ownerQaPanel.CloseView(); _ownerQaMoment = null;
        if (_ownerQaFocus is { } focus && IsInstanceValid(focus) && focus.IsVisibleInTree()) focus.GrabFocus();
        _ownerQaFocus = null;
        UpdateOwnerQaPlate();
        QuarantineWorld(); _quickKeys.Reset(); RefreshReadyStatus();
    }

    // Native observation (ARC-DEV-2190, ARC_AREA_MAP_SMOKE_ONLY=report): with a synthetic QA folder (three steps in two sections, the run's
    // isolated storage) Ctrl+Q opens the modal overlay with the first open step current; picking a step writes active-check.txt and moves
    // the plate; Send report writes a report whose report.md carries `Check:` and records its folder name; Same / Differs append results
    // with the build; the plate takes no click and hides on Ctrl+Shift+Q; Escape closes; with the flag off Ctrl+Q does nothing. ARC-DEV-2797:
    // after Send and after a tagged Ctrl+B report the next unanswered step is current. ARC-DEV-3245: a step the session chose itself is
    // not in active-check.txt and Ctrl+B offers no check for it until the owner picks it.
    private async Task RunAreaOwnerQaSmokeAsync()
    {
        static void Require(bool value, string why) { if (value) return; GD.Print("ARC-DEV-2190 owner checks smoke FAIL: " + why); throw new InvalidOperationException("ARC-DEV-2190 owner checks smoke: " + why); }
        if (_areaSession is null) { GD.Print("ARC-DEV-2190 native-smoke owner-qa NONE (no game session)"); return; }
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused;
        _worldFocusSimulationForSelfTest = true;
        var folder = System.IO.Path.Combine(ViewerAutomatedStorage.Folder(), "owner-qa-smoke");
        Button? focusProbe = null;
        try
        {
            _worldFocused = true;
            if (WorldModal && PaletteOpen) ToggleWorldSettings();
            Require(!WorldModal, "no window is open before the overlay: " + BugReportWindows());
            System.IO.Directory.CreateDirectory(folder);
            System.IO.File.WriteAllText(System.IO.Path.Combine(folder, OwnerQaFiles.ChecksFile), System.Text.Json.JsonSerializer.Serialize(new
            {
                version = 1, commit = "smoke123",
                steps = new[]
                {
                    new { id = "ARC-DEV-9001#1", section = "ARC-DEV-9001 - first", step = "Open the first door", expected = "It opens", status = "open" },
                    new { id = "ARC-DEV-9001#2", section = "ARC-DEV-9001 - first", step = "Close the door", expected = "It closes", status = "open" },
                    new { id = "ARC-DEV-9002#1", section = "ARC-DEV-9002 - second", step = "Walk to the well", expected = "The hero walks", status = "same" },
                },
            }));
            var reports = BugReportPlacesNow().Fallback;
            var before = System.IO.Directory.Exists(reports) ? System.IO.Directory.GetDirectories(reports).Length : 0;
            void Press(Key key, bool ctrl = false, bool shift = false)
            {
                InputWorld(new InputEventKey { Keycode = key, PhysicalKeycode = key, CtrlPressed = ctrl, ShiftPressed = shift, Pressed = true });
                InputWorld(new InputEventKey { Keycode = key, PhysicalKeycode = key, CtrlPressed = ctrl, ShiftPressed = shift, Pressed = false });
            }
            async Task Frames(int count)
            {
                for (var i = 0; i < count; i++)
                {
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    if (DisplayServer.GetName() != "headless") await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                }
            }
            string[] ResultLines() => System.IO.File.Exists(System.IO.Path.Combine(folder, OwnerQaFiles.ResultsFile))
                ? System.IO.File.ReadAllLines(System.IO.Path.Combine(folder, OwnerQaFiles.ResultsFile)) : [];
            await Frames(3);
            // ARC_OWNER_QA_CAPTURE: a folder for pictures of the window (before = the game with the flag off, overlay, plate), for a look at it.
            var capture = System.Environment.GetEnvironmentVariable("ARC_OWNER_QA_CAPTURE");
            async Task Shot(string name)
            {
                if (string.IsNullOrEmpty(capture) || DisplayServer.GetName() == "headless") return;
                await Frames(2);
                System.IO.Directory.CreateDirectory(capture);
                GetViewport().GetTexture().GetImage()?.SavePng(System.IO.Path.Combine(capture, name + ".png"));
            }
            await Shot("before");
            // The flag is off: the key stays free (no folder is named, the run is automated).
            Press(Key.Q, ctrl: true);
            await Frames(1);
            Require(!OwnerQaOpen && !WorldModal, "Ctrl+Q does nothing while the owner-QA flag is off");
            System.Environment.SetEnvironmentVariable(OwnerQaFiles.FolderVariable, folder);
            // ARC-DEV-2236: a control that has the keyboard under the overlay gets it back when the overlay closes.
            focusProbe = new Button { FocusMode = Control.FocusModeEnum.All, Position = new(-100, -100), Size = new(1, 1) };
            AddChild(focusProbe); focusProbe.GrabFocus();
            var revisionBefore = _areaSession.Version.Revision;
            Press(Key.Q, ctrl: true);
            await Frames(2);
            Require(OwnerQaOpen && WorldModal && !_worldGate.IsOpen, "Ctrl+Q opened the modal overlay and closed the actor gate");
            var panel = _ownerQaPanel!;
            Require(GetViewport().GetVisibleRect().Encloses(panel.PanelRectForSelfTest), $"the overlay fits the screen: {panel.PanelRectForSelfTest}");
            Require(_ownerQa!.CurrentId == "ARC-DEV-9001#1" && panel.RowCountForSelfTest == 2, $"the first open step is current, open rows only: {_ownerQa.CurrentId} rows={panel.RowCountForSelfTest}");
            Require(panel.RowTextForSelfTest(0).StartsWith("> ARC-DEV-9001#1", StringComparison.Ordinal) && panel.DetailForSelfTest.Contains("Expected: It opens", StringComparison.Ordinal), "the current step is listed first with its text");
            // ARC-DEV-2236: opening records nothing in the game (no save, no companion record, no placement): the revision is the same.
            Require(_areaSession.Version.Revision == revisionBefore && _ownerQaMoment is { Save: null, SaveMissing: null }, $"opening the overlay left the session alone: {revisionBefore} -> {_areaSession.Version.Revision}");
            // Ctrl+B over the open overlay opens the bug report above it (it comes first in the route); Escape closes only the report, the
            // overlay stays open and takes the next Escape.
            // ARC-DEV-3245: the first open step is the session's own choice: nothing is written and the report offers no check.
            var activePath = System.IO.Path.Combine(folder, BugReportCheck.FileName);
            System.Environment.SetEnvironmentVariable(BugReportCheck.FileVariable, activePath);
            Require(!_ownerQa.CurrentPicked && !System.IO.File.Exists(activePath) && panel.DetailForSelfTest.Contains("Not tagged on Ctrl+B", StringComparison.Ordinal),
                $"the step the session chose is not written for Ctrl+B: picked={_ownerQa.CurrentPicked} file={System.IO.File.Exists(activePath)}");
            Press(Key.B, ctrl: true);
            await Frames(1);
            Require(OwnerQaOpen && BugReportOpen, "Ctrl+B over the overlay opened the bug report above it");
            Require(!_bugReportPanel!.CheckRowVisibleForSelfTest && _bugReportPanel.CheckText.Length == 0, "Ctrl+B offers no check for a step the owner did not pick: " + _bugReportPanel.CheckText);
            Press(Key.Escape);
            await Frames(1);
            Require(OwnerQaOpen && !BugReportOpen, "Escape closed the bug report and kept the overlay");
            Require(_ownerQaPlate!.TextForSelfTest.Contains(AreaOwnerQaPlate.NotTagged, StringComparison.Ordinal), "the plate says the step is not tagged: " + _ownerQaPlate.TextForSelfTest);
            await Shot("overlay-offered");
            // Choosing the row of that step picks it: written for Ctrl+B, the typed note kept.
            panel.SetNoteForSelfTest("typed before the pick");
            panel.ChooseRowForSelfTest(0);
            Require(_ownerQa.CurrentPicked && System.IO.File.ReadAllText(activePath).Trim() == "ARC-DEV-9001#1" && panel.Note == "typed before the pick"
                && !_ownerQaPlate.TextForSelfTest.Contains(AreaOwnerQaPlate.NotTagged, StringComparison.Ordinal), $"choosing the row picked the step: {_ownerQa.CurrentPicked} note={panel.Note}");
            panel.SetNoteForSelfTest("");
            Press(Key.B, ctrl: true);
            await Frames(1);
            Require(BugReportOpen && _bugReportPanel!.CheckText == "ARC-DEV-9001#1", "Ctrl+B offers the picked step: " + (BugReportOpen ? _bugReportPanel!.CheckText : "closed"));
            Press(Key.Escape);
            await Frames(1);
            System.Environment.SetEnvironmentVariable(BugReportCheck.FileVariable, null);
            Require(_ownerQaPlate!.IsShown && _ownerQaPlate.TextForSelfTest.Contains("ARC-DEV-9001#1", StringComparison.Ordinal), "the plate shows the current step");
            Require(_ownerQaPlate.MouseFilterForSelfTest == Control.MouseFilterEnum.Ignore, "the plate takes no click");
            await Shot("overlay");
            // A step picked in the list becomes current: Ctrl+B and the page follow active-check.txt.
            panel.PressForSelfTest("all");
            Require(panel.RowCountForSelfTest == 2, "the All filter lists the unanswered steps (the third is `same` in the list, so it sits in the collapsed group): " + panel.RowCountForSelfTest);
            panel.PressForSelfTest("answered");
            Require(panel.RowCountForSelfTest == 3, "the answered group lists the third step: " + panel.RowCountForSelfTest);
            panel.PressForSelfTest("answered");
            Require(panel.RowCountForSelfTest == 2, "the answered group collapses: " + panel.RowCountForSelfTest);
            AfterOwnerQaStepChange(_ownerQa.SetCurrent("ARC-DEV-9001#2"));
            Require(System.IO.File.ReadAllText(System.IO.Path.Combine(folder, BugReportCheck.FileName)).Trim() == "ARC-DEV-9001#2", "the current step is written to active-check.txt");
            Require(_ownerQaPlate.TextForSelfTest.Contains("ARC-DEV-9001#2", StringComparison.Ordinal), "the plate follows the current step");
            // Send: the Ctrl+B report of the key's moment tagged with the step, its folder name recorded.
            panel.SetNoteForSelfTest("Smoke: the door stays open");
            panel.PressForSelfTest("send");
            await Frames(1);
            Require(_bugReportResult is { Saved: true, Fallback: false } && _bugReportResult.Folder!.StartsWith(reports, StringComparison.Ordinal), "Send wrote the report into the isolated reports folder: " + _bugReportResult?.Status);
            var sent = _bugReportResult!.Folder!;
            // ARC-DEV-2236: the save is taken at Send: the report holds a save the ordinary save list lists.
            Require(new GameSaveLibrary(System.IO.Path.Combine(sent, BugReportWriter.SaveFolder)).List().Entries.SingleOrDefault() is { Details: GameSaveDetails.Present }, "Send took the save: the report's save folder lists one save");
            var report = System.IO.File.ReadAllText(System.IO.Path.Combine(sent, BugReportWriter.ReportFile));
            Require(BugReportCheck.ReadReportLine(report) == "ARC-DEV-9001#2" && report.Contains("> Smoke: the door stays open", StringComparison.Ordinal), "report.md carries the Check line and the note");
            var recorded = ResultLines().LastOrDefault() ?? "";
            Require(recorded.Contains("\"step\":\"ARC-DEV-9001#2\"", StringComparison.Ordinal) && recorded.Contains("\"report\":\"" + System.IO.Path.GetFileName(sent) + "\"", StringComparison.Ordinal)
                && recorded.Contains("\"status\":\"open\"", StringComparison.Ordinal), "the report folder name is recorded in the step's result: " + recorded);
            // ARC-DEV-2797: after Send the next unanswered step is current in the same run: the window and the plate; ARC-DEV-3245: not
            // picked, so active-check.txt is cleared.
            Require(_ownerQa.CurrentId == "ARC-DEV-9001#1" && !_ownerQa.CurrentPicked && !System.IO.File.Exists(activePath) && _ownerQaPlate.TextForSelfTest.Contains("ARC-DEV-9001#1", StringComparison.Ordinal)
                && _ownerQaPlate.TextForSelfTest.Contains(AreaOwnerQaPlate.NotTagged, StringComparison.Ordinal) && panel.RowTextForSelfTest(0).StartsWith("> ARC-DEV-9001#1", StringComparison.Ordinal) && panel.RowCountForSelfTest == 1,
                $"Send moved on to the next unanswered step: {_ownerQa.CurrentId} file={System.IO.File.Exists(activePath)} rows={panel.RowCountForSelfTest} plate={_ownerQaPlate.TextForSelfTest}");
            Require(panel.Note.Length == 0, "the sent note does not stay on the next step: " + panel.Note);
            // The answered step is picked again from the Answered group. Differs keeps the report; Same writes its own line; both carry the build.
            AfterOwnerQaStepChange(_ownerQa.SetCurrent("ARC-DEV-9001#2"));
            panel.SetNoteForSelfTest("Smoke: the door stays open");
            panel.PressForSelfTest("differs");
            var differs = ResultLines().Last();
            Require(differs.Contains("\"status\":\"differs\"", StringComparison.Ordinal) && differs.Contains("\"report\":\"" + System.IO.Path.GetFileName(sent) + "\"", StringComparison.Ordinal)
                && differs.Contains("\"build\":", StringComparison.Ordinal) && differs.Contains("\"note\":\"Smoke: the door stays open\"", StringComparison.Ordinal), "Differs is recorded with the note, the report and the build: " + differs);
            _ownerQa.SetCurrent("ARC-DEV-9001#1");
            panel.PressForSelfTest("same");
            var all = ResultLines();
            Require(all.Length == 3 && all[^1].Contains("\"step\":\"ARC-DEV-9001#1\"", StringComparison.Ordinal) && all[^1].Contains("\"status\":\"same\"", StringComparison.Ordinal), "Same is one more line: " + all.Length);
            Require(_ownerQa.ResultOf("ARC-DEV-9001#2")?.Status == "differs", "the latest event of a step wins");
            panel.PressForSelfTest("open");
            Require(panel.RowCountForSelfTest == 1, "the Open filter hides the marked steps (only the current one stays first): " + panel.RowCountForSelfTest);
            // ARC-DEV-2768: the answered steps are a collapsed group at the end; the Answered button expands it and Reopen clears the answer.
            panel.PressForSelfTest("answered");
            Require(panel.RowCountForSelfTest == 3 && panel.RowTextForSelfTest(1).Contains("[differs 20", StringComparison.Ordinal), "the answered group lists the answered steps with their day: " + panel.RowCountForSelfTest + " " + panel.RowTextForSelfTest(1));
            panel.PressForSelfTest("answered");
            Require(panel.RowCountForSelfTest == 1, "the answered group collapses again: " + panel.RowCountForSelfTest);
            panel.PressForSelfTest("reopen");
            Require(!_ownerQa.IsAnswered(_ownerQa.Current!) && ResultLines().Last().Contains("\"status\":\"open\"", StringComparison.Ordinal) && ResultLines().Last().Contains("\"report\":null", StringComparison.Ordinal), "Reopen writes an open result without a report: " + ResultLines().Last());
            panel.PressForSelfTest("same");
            // Escape closes; the plate stays, hides on Ctrl+Shift+Q and shows again.
            Press(Key.Escape);
            await Frames(1);
            Require(!OwnerQaOpen && !WorldModal, "Escape closed the overlay");
            Require(GetViewport().GuiGetFocusOwner() == focusProbe, "closing the overlay gave the keyboard back to the control that had it: " + GetViewport().GuiGetFocusOwner());
            focusProbe.ReleaseFocus();   // a focused control would make the logbook key below "UI focus owns input"
            Require(_ownerQaPlate.IsShown, "the plate stays after the overlay closes");
            await Shot("plate");
            Press(Key.Q, ctrl: true, shift: true);
            Require(!_ownerQaPlate.IsShown, "Ctrl+Shift+Q hides the plate");
            Press(Key.Q, ctrl: true, shift: true);
            Require(_ownerQaPlate.IsShown, "Ctrl+Shift+Q shows the plate again");
            // Over another window (the logbook): the overlay opens above it and Ctrl+Q closes only the overlay.
            Press(Key.L);
            await Frames(1);
            Require(LogbookOpen, "L opened the logbook: " + _logbookStatus);
            Press(Key.Q, ctrl: true);
            await Frames(1);
            Require(OwnerQaOpen && LogbookOpen, "Ctrl+Q opened the overlay over the logbook");
            Press(Key.Q, ctrl: true);
            await Frames(1);
            Require(!OwnerQaOpen && LogbookOpen, "Ctrl+Q closed the overlay and kept the logbook");
            Press(Key.L);
            await Frames(1);
            Require(!LogbookOpen && !WorldModal, "L then closed the logbook");
            // ARC-DEV-2236: the flag is read while the game runs. Off: the plate goes at the next check and the key is free; on again: the plate returns.
            var revisionAfter = _areaSession.Version.Revision;
            System.Environment.SetEnvironmentVariable(OwnerQaFiles.FolderVariable, null);
            _ownerQaPollMs = 0; SyncOwnerQa();
            Require(_ownerQa is null && !_ownerQaPlate.IsShown, "with the flag off the plate is hidden and the session dropped");
            Press(Key.Q, ctrl: true);
            await Frames(1);
            Require(!OwnerQaOpen && !WorldModal, "Ctrl+Q does nothing once the flag is off");
            System.Environment.SetEnvironmentVariable(OwnerQaFiles.FolderVariable, folder);
            _ownerQaPollMs = 0; SyncOwnerQa();
            Require(_ownerQa is not null && _ownerQaPlate.IsShown, "with the flag on again the plate returns");
            // ARC-DEV-3859: a list that passes the age limit under the running game is dropped by the frame's own poll, the overlay closed.
            var checksPath = System.IO.Path.Combine(folder, OwnerQaFiles.ChecksFile);
            var freshList = System.IO.File.ReadAllText(checksPath);
            var heldStep = _ownerQa!.CurrentId ?? "ARC-DEV-9001#1";
            var ageing = System.Text.Json.Nodes.JsonNode.Parse(freshList)!.AsObject();
            ageing["ts"] = (DateTime.UtcNow - OwnerQaFiles.MaxListAge + TimeSpan.FromSeconds(4)).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture);
            System.IO.File.WriteAllText(checksPath, ageing.ToJsonString());
            _ownerQa!.Reload();
            AfterOwnerQaStepChange(_ownerQa.SetCurrent("ARC-DEV-9001#1"));
            Require(_ownerQaPlate.IsShown && System.IO.File.Exists(activePath), "a list just inside the limit shows its picked step: " + _ownerQa.Problem);
            var expiryWait = Time.GetTicksMsec() + 20_000;
            while (_ownerQaPlate.IsShown && Time.GetTicksMsec() < expiryWait) await Frames(1);
            Require(!_ownerQaPlate.IsShown && _ownerQa is { Steps.Count: 0 } && !System.IO.File.Exists(activePath),
                $"the poll dropped the expired list: plate={_ownerQaPlate.TextForSelfTest} file={System.IO.File.Exists(activePath)}");
            System.IO.File.WriteAllText(checksPath, freshList);
            _ownerQa!.Reload();
            AfterOwnerQaStepChange(_ownerQa.SetCurrent(heldStep));   // every step may be answered by now: pick the one held before
            Require(_ownerQaPlate.IsShown && _ownerQa.CurrentId == heldStep, "the fresh list brings the plate back: " + _ownerQa.Problem);
            Press(Key.Q, ctrl: true);
            await Frames(1);
            Require(OwnerQaOpen && _areaSession.Version.Revision == revisionAfter, "the overlay opens again and still records nothing");
            // ARC-DEV-2797: a Ctrl+B report tagged with the current step moves it on too, in the same run.
            OwnerQaFiles.AppendResult(folder, "ARC-DEV-9001#1", "open", "", null, "smoke", DateTime.UtcNow);
            OwnerQaFiles.AppendResult(folder, "ARC-DEV-9001#2", "open", "", null, "smoke", DateTime.UtcNow);
            _ownerQa!.Reload();
            AfterOwnerQaStepChange(_ownerQa.SetCurrent("ARC-DEV-9001#1"));
            Press(Key.Escape);
            await Frames(1);
            Require(!OwnerQaOpen && !WorldModal, "Escape closed the overlay again");
            System.Environment.SetEnvironmentVariable(BugReportCheck.FileVariable, System.IO.Path.Combine(folder, BugReportCheck.FileName));
            Press(Key.B, ctrl: true);
            await Frames(1);
            Require(BugReportOpen && _bugReportPanel!.CheckText == "ARC-DEV-9001#1", "Ctrl+B offers the current step: " + (BugReportOpen ? _bugReportPanel!.CheckText : "closed"));
            _bugReportPanel!.SetTextForSelfTest("Smoke: tagged report");
            _bugReportPanel.PressSendForSelfTest();
            await Frames(1);
            Require(_ownerQa.CurrentId == "ARC-DEV-9001#2" && !_ownerQa.CurrentPicked && !System.IO.File.Exists(activePath) && _ownerQaPlate.TextForSelfTest.Contains("ARC-DEV-9001#2", StringComparison.Ordinal)
                && _ownerQaPlate.TextForSelfTest.Contains(AreaOwnerQaPlate.NotTagged, StringComparison.Ordinal),
                $"a tagged Ctrl+B report moved on to the next unanswered step: {_ownerQa.CurrentId} file={System.IO.File.Exists(activePath)} plate={_ownerQaPlate.TextForSelfTest}");
            Press(Key.Escape);
            await Frames(1);
            Require(!BugReportOpen && !WorldModal, "Escape closed the sent report");
            await Shot("plate-offered");
            Press(Key.B, ctrl: true);
            await Frames(1);
            Require(BugReportOpen && _bugReportPanel!.CheckText.Length == 0, "the next Ctrl+B carries no check: " + (BugReportOpen ? _bugReportPanel!.CheckText : "closed"));
            Press(Key.Escape);
            await Frames(1);
            Require(System.IO.Directory.GetDirectories(reports).Length == before + 2, "one report folder for the one Send and one for the tagged Ctrl+B");
            // ARC-DEV-3863: a fresh list without steps replaces the list under the open overlay; Send's notice still ends in a sentence.
            Press(Key.Q, ctrl: true);
            await Frames(1);
            Require(OwnerQaOpen && _ownerQa!.CurrentId is not null, "the overlay opens once more with a current step");
            // ARC-DEV-3835: a tagged Ctrl+B report moves the open window on: a long unsent note is shown bounded, a saved one is not unsent.
            async Task<string> TaggedReportUnderTheWindow(string step)
            {
                Press(Key.B, ctrl: true);
                await Frames(1);
                Require(BugReportOpen && _bugReportPanel!.CheckText == step, "Ctrl+B over the window offers " + step);
                _bugReportPanel!.SetTextForSelfTest("Smoke: tagged report under the window");
                _bugReportPanel.PressSendForSelfTest();
                await Frames(1);
                Press(Key.Escape);
                await Frames(1);
                Require(OwnerQaOpen && !BugReportOpen && _ownerQa!.CurrentId != step, "the open window moved on from " + step);
                return _ownerQaPanel!.NoticeForSelfTest;
            }
            OwnerQaFiles.AppendResult(folder, "ARC-DEV-9001#1", "open", "", null, "smoke", DateTime.UtcNow);
            OwnerQaFiles.AppendResult(folder, "ARC-DEV-9001#2", "open", "Smoke: saved before", null, "smoke", DateTime.UtcNow);
            OwnerQaFiles.AppendResult(folder, "ARC-DEV-9002#1", "open", "", null, "smoke", DateTime.UtcNow);
            _ownerQa!.Reload();
            AfterOwnerQaStepChange(_ownerQa.SetCurrent("ARC-DEV-9001#1"));
            _ownerQaPanel!.SetNoteForSelfTest(string.Concat(Enumerable.Repeat("typed and not sent\n", 100)));
            var movedNotice = await TaggedReportUnderTheWindow("ARC-DEV-9001#1");
            Require(movedNotice.Contains("Unsent note of ARC-DEV-9001#1: typed and not sent typed", StringComparison.Ordinal) && movedNotice.Length < 600 && !movedNotice.Contains('\n'),
                "the long unsent note is shown bounded: " + movedNotice);
            Require(GetViewport().GetVisibleRect().Encloses(_ownerQaPanel.PanelRectForSelfTest), $"the window with the notice fits the screen: {_ownerQaPanel.PanelRectForSelfTest}");
            AfterOwnerQaStepChange(_ownerQa.SetCurrent("ARC-DEV-9001#2"));
            Require(_ownerQaPanel.Note == "Smoke: saved before", "the box is prefilled with the saved note: " + _ownerQaPanel.Note);
            movedNotice = await TaggedReportUnderTheWindow("ARC-DEV-9001#2");
            Require(movedNotice.StartsWith("A report was recorded for ARC-DEV-9001#2", StringComparison.Ordinal) && !movedNotice.Contains("Unsent", StringComparison.Ordinal),
                "the saved note is not called unsent: " + movedNotice);
            // ARC-DEV-3925: a saved note of the longest length with many line breaks: the detail shows it bounded, the box holds it whole.
            var longSaved = string.Concat(Enumerable.Repeat("saved line\n", OwnerQaFiles.MaxNote))[..OwnerQaFiles.MaxNote].Trim();
            var refused = OwnerQaFiles.AppendResult(folder, "ARC-DEV-9002#1", "open", longSaved, null, "smoke", DateTime.UtcNow);
            Require(refused is null, "the long note was saved: " + refused);
            _ownerQa!.Reload();
            AfterOwnerQaStepChange(_ownerQa.SetCurrent("ARC-DEV-9002#1"));
            await Frames(2);
            Require(GetViewport().GetVisibleRect().Encloses(_ownerQaPanel.PanelRectForSelfTest), $"the window with the long saved note fits the screen: {_ownerQaPanel.PanelRectForSelfTest}");
            Require(_ownerQaPanel!.Note == longSaved, $"the box holds the whole saved note: {_ownerQaPanel.Note.Length} of {longSaved.Length}");
            Require(_ownerQaPanel.DetailForSelfTest.Contains("\nNote: " + OwnerQaSession.NoticeText(longSaved), StringComparison.Ordinal) && _ownerQaPanel.DetailForSelfTest.Length < 600,
                "the detail shows the long saved note bounded: " + _ownerQaPanel.DetailForSelfTest.Length);
            await Shot("long-note");
            System.IO.File.WriteAllText(checksPath, "{\"version\":1,\"commit\":\"empty123\",\"steps\":[]}");
            _ownerQaPanel!.PressForSelfTest("send");
            Require(_ownerQa!.CurrentId is null && _ownerQaPanel.NoticeForSelfTest.Contains("No step is listed now: the list has no steps.", StringComparison.Ordinal),
                "the Send notice says the list has no steps: " + _ownerQaPanel.NoticeForSelfTest);
            await Frames(1);
            GD.Print("ARC-DEV-2190 native-smoke owner-qa PASS " + System.Text.Json.JsonSerializer.Serialize(new { Map = CurrentAreaMap, Results = all.Length }));
        }
        finally
        {
            if (OwnerQaOpen) EndOwnerQa();
            focusProbe?.QueueFree();
            System.Environment.SetEnvironmentVariable(OwnerQaFiles.FolderVariable, null);
            if (BugReportOpen) EndBugReport("closed by the smoke");
            System.Environment.SetEnvironmentVariable(BugReportCheck.FileVariable, null);
            _ownerQa = null; _ownerQaPlate?.Set(null, false, false);
            try { if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, recursive: true); } catch (System.IO.IOException) { }
            _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused;
        }
    }
}
