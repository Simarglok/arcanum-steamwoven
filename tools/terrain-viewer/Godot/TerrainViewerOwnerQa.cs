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
    private protected AreaOwnerQaPanel? _ownerQaPanel;
    private protected AreaOwnerQaPlate? _ownerQaPlate;
    private protected OwnerQaSession? _ownerQa;
    private protected BugReportMoment? _ownerQaMoment;
    private bool _ownerQaPlateOn = true;
    private bool _ownerQaChecked;
    private protected ulong _ownerQaPollMs;
    private readonly OwnerQaInputRouter _ownerQaRouter = new();
    private Control? _ownerQaFocus;
    private protected bool OwnerQaOpen => _ownerQaPanel?.IsOpen == true;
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
    private protected void SyncOwnerQa()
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

    private protected void AfterOwnerQaStepChange(string? problem)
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

    private protected void EndOwnerQa()
    {
        if (_ownerQaPanel is null || !_ownerQaPanel.IsOpen) return;
        GD.Print("ARC-DEV-2190 owner checks closed");
        _ownerQaPanel.CloseView(); _ownerQaMoment = null;
        if (_ownerQaFocus is { } focus && IsInstanceValid(focus) && focus.IsVisibleInTree()) focus.GrabFocus();
        _ownerQaFocus = null;
        UpdateOwnerQaPlate();
        QuarantineWorld(); _quickKeys.Reset(); RefreshReadyStatus();
    }
}
