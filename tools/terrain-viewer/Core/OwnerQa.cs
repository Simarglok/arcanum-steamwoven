using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Arcanum.TerrainViewer.Core;

/// <summary>One owner check as the QA page writes it into <c>checks.json</c> (ARC-DEV-2186 step format).</summary>
public sealed record OwnerQaStep(string Id, string Section, string Step, string Expected, string ListStatus);

/// <summary>The latest recorded result of a step in <c>results.jsonl</c> (status, note, report folder name, the UTC time of the event).</summary>
public sealed record OwnerQaResult(string Status, string Note, string? Report, string? Ts = null);

/// <summary>Which steps the overlay lists.</summary>
public enum OwnerQaFilter { Open, Section, All }

/// <summary>
/// ARC-DEV-2190 (owner QA epic #2185, slice 5): the files behind the in-game owner-check overlay. The QA folder (<c>local/qa</c> of the
/// main checkout, git-ignored) holds <c>checks.json</c> (the steps, written by <c>./arcanum qa</c> from the list on origin/main),
/// <c>results.jsonl</c> (append-only events of ARC-DEV-2187, the latest event of a step wins) and <c>active-check.txt</c> (the open
/// step, read by Ctrl+B, ARC-DEV-2189). The overlay is on only when the QA folder is found and the owner-QA flag or marker is on:
/// the environment variable <see cref="EnabledVariable"/> = 1 or the file <see cref="MarkerFile"/> in the folder
/// (<c>./arcanum qa overlay on</c>); an automated run needs <see cref="FolderVariable"/> (the isolated folder of a smoke) and never
/// looks beside the game. A normal player build has neither, so it is unchanged. No Godot; every failure is a message, not an exception.
/// </summary>
public static class OwnerQaFiles
{
    public const string EnabledVariable = "ARC_OWNER_QA";
    public const string FolderVariable = "ARC_OWNER_QA_DIR";
    public const string MarkerFile = "owner-qa.on";
    public const string ChecksFile = "checks.json";
    public const string ResultsFile = "results.jsonl";
    public const int MaxNote = 4000;
    private const int MaxLevels = 8;
    private const long MaxFileBytes = 16 * 1024 * 1024;
    /// <summary>ARC-DEV-3130: a <c>checks.json</c> older than this is a list of an earlier build, not the owner's current list: the overlay
    /// shows no steps (and says why), Ctrl+B tags no report with a step of it. The page and <c>./arcanum qa refresh</c> write a fresh one
    /// (keep the number in step with <c>LIST_MAX_AGE_HOURS</c> of <c>tools/local_dev/qa.py</c>).</summary>
    public static readonly TimeSpan MaxListAge = TimeSpan.FromDays(3);
    /// <summary>ARC-DEV-3246: how far ahead of the clock a list's date may be (clock skew); one dated further ahead has no age to trust
    /// and is refused like an old one (keep in step with <c>LIST_MAX_AHEAD_HOURS</c> of <c>tools/local_dev/qa.py</c>).</summary>
    public static readonly TimeSpan MaxListAhead = TimeSpan.FromHours(1);
    /// <summary>The statuses the overlay can record (the page's <c>open</c> is only ever the default).</summary>
    public static readonly string[] Marks = ["same", "differs", "cannot-test"];

    /// <summary>The QA folder when the overlay is on, else null. <paramref name="folderVariable"/> names it directly (any run);
    /// otherwise not an <paramref name="automated"/> run, with the flag or the marker, finds a <c>local/qa</c> above one of the
    /// start folders: the nearest one with the marker, else (flag on) the nearest with a <c>checks.json</c>, else (flag on) the nearest.</summary>
    public static string? FindFolder(IEnumerable<string?> startFolders, bool automated, string? folderVariable, string? enabledVariable)
    {
        ArgumentNullException.ThrowIfNull(startFolders);
        if (!string.IsNullOrEmpty(folderVariable)) return Directory.Exists(folderVariable) ? folderVariable : null;
        if (automated) return null;
        string? firstBare = null;
        foreach (var start in startFolders)
        {
            if (string.IsNullOrEmpty(start)) continue;
            try
            {
                var folder = Path.GetFullPath(start);
                for (var level = 0; level <= MaxLevels && !string.IsNullOrEmpty(folder); level++, folder = Path.GetDirectoryName(folder))
                {
                    var candidate = Path.Combine(folder, "local", "qa");
                    if (!Directory.Exists(candidate)) continue;
                    // ARC-DEV-2236: a nearer `local/qa` that is not the owner's (no marker, no list) is passed over, not taken: the folder is the
                    // first one with the marker, else (flag on) the first one with a list, else (flag on) the first one found.
                    if (File.Exists(Path.Combine(candidate, MarkerFile))) return candidate;
                    if (enabledVariable != "1") continue;
                    if (File.Exists(Path.Combine(candidate, ChecksFile))) return candidate;
                    firstBare ??= candidate;
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                // an unusable start folder is skipped
            }
        }
        return firstBare;
    }

    /// <summary>The steps of <c>checks.json</c> and the commit of the list; an empty list and a message when it cannot be read.
    /// ARC-DEV-3130: with <paramref name="nowUtc"/> given, a list older than <see cref="MaxListAge"/> (its <c>ts</c>, else the file time) is
    /// refused the same way: no steps, the message says the age and the command that rebuilds it. ARC-DEV-3246: so is a list dated more
    /// than <see cref="MaxListAhead"/> ahead of <paramref name="nowUtc"/>.</summary>
    public static (IReadOnlyList<OwnerQaStep> Steps, string Commit, string? Problem) ReadChecks(string folder, DateTime? nowUtc = null)
    {
        var (steps, commit, problem, _, _) = ReadList(folder, nowUtc);
        return (steps, commit, problem);
    }

    /// <summary><see cref="ReadChecks"/>, whether the list was read and refused for its date (not a read problem that may pass), and the
    /// date of a list that gave its steps (null without a clock or when no list was taken).</summary>
    internal static (IReadOnlyList<OwnerQaStep> Steps, string Commit, string? Problem, bool Refused, DateTime? Dated) ReadList(string folder, DateTime? nowUtc)
    {
        var path = Path.Combine(folder, ChecksFile);
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists) return ([], "", "no checks.json: run ./arcanum qa once", false, null);
            if (info.Length > MaxFileBytes) return ([], "", "checks.json is too large", false, null);
            using var document = JsonDocument.Parse(File.ReadAllBytes(path));
            var root = document.RootElement;
            var commitText = root.TryGetProperty("commit", out var listCommit) && listCommit.ValueKind == JsonValueKind.String ? listCommit.GetString() ?? "" : "";
            DateTime? dated = null;
            if (nowUtc is { } now)
            {
                var age = ListAge(root, info, now);
                dated = now - age;
                var from = commitText.Length > 0 ? commitText : "an unknown commit";
                if (age > MaxListAge) return ([], commitText, $"the list is {(int)age.TotalDays} days old (from {from}): run ./arcanum qa refresh", true, null);
                if (age < -MaxListAhead) return ([], commitText, $"the list is dated in the future (from {from}): check the clock, then run ./arcanum qa refresh", true, null);
            }
            var steps = new List<OwnerQaStep>();
            foreach (var item in root.GetProperty("steps").EnumerateArray())
            {
                string Text(string name) => item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
                var id = Text("id");
                if (BugReportCheck.Normalize(id) is null) continue;
                steps.Add(new(id, Text("section"), Text("step"), Text("expected"), Text("status")));
            }
            return (steps, commitText, null, false, dated);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return ([], "", "checks.json cannot be read: " + error.Message, false, null);
        }
    }

    /// <summary>Whether a list of this age is refused: older than <see cref="MaxListAge"/>, or dated more than <see cref="MaxListAhead"/>
    /// ahead of the clock.</summary>
    internal static bool IsOutOfDate(TimeSpan age) => age > MaxListAge || age < -MaxListAhead;

    /// <summary>The age of the list: the time since its <c>ts</c> (the page writes it), else since the file was last written; negative when
    /// that date is ahead of the clock.</summary>
    private static TimeSpan ListAge(JsonElement root, FileInfo info, DateTime nowUtc)
    {
        var written = info.LastWriteTimeUtc;
        if (root.TryGetProperty("ts", out var ts) && ts.ValueKind == JsonValueKind.String
            && DateTime.TryParse(ts.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var parsed))
            written = parsed;
        return nowUtc - written;
    }

    /// <summary>ARC-DEV-2768 rule: a step is answered when it has a status other than open (recorded, else the list's own) or a report
    /// folder recorded for it.</summary>
    public static bool IsAnswered(OwnerQaStep step, OwnerQaResult? result)
    {
        ArgumentNullException.ThrowIfNull(step);
        var status = result?.Status ?? (step.ListStatus is "same" or "differs" or "cannot-test" ? step.ListStatus : "open");
        return status != "open" || result?.Report is not null;
    }

    /// <summary>ARC-DEV-3130: the owner check a new Ctrl+B report may carry: the step of <paramref name="activeFile"/>
    /// (<see cref="BugReportCheck.ReadActive"/>: not older than 12 hours) that is still a live check of the QA folder beside it. Null when
    /// that folder's list is older than <see cref="MaxListAge"/> or cannot be read, does not list the step any more, or the step was answered
    /// more than 12 hours ago (a check settled on an earlier day must not tag today's reports; a mark or report of the last 12 hours still does). A folder without a list (an
    /// automated run's bare file) has nothing to judge by, so the step stays.</summary>
    public static string? CheckForReport(string? activeFile, DateTime nowUtc)
    {
        var step = BugReportCheck.ReadActive(activeFile, nowUtc);
        if (step is null || activeFile is null) return null;
        var folder = Path.GetDirectoryName(Path.GetFullPath(activeFile));
        if (string.IsNullOrEmpty(folder) || !File.Exists(Path.Combine(folder, ChecksFile))) return step;
        var (steps, _, problem) = ReadChecks(folder, nowUtc);
        if (problem is not null) return null;
        var listed = steps.FirstOrDefault(item => item.Id == step);
        if (listed is null) return null;
        var result = ReadResults(folder).GetValueOrDefault(step);
        // An answer of the last 12 hours (the owner marked the step or sent a report for it a moment ago and now describes it with Ctrl+B)
        // still tags; an older one settled the check on an earlier day.
        var recent = result?.Ts is { } ts && DateTime.TryParse(ts, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var at)
            && nowUtc - at <= BugReportCheck.MaxAge;
        return IsAnswered(listed, result) && !recent ? null : step;
    }

    /// <summary>The latest recorded result of every step (the page's rule: the last valid <c>result</c> event wins; a line that cannot be
    /// read is skipped).</summary>
    public static Dictionary<string, OwnerQaResult> ReadResults(string folder)
    {
        var results = new Dictionary<string, OwnerQaResult>(StringComparer.Ordinal);
        try
        {
            var path = Path.Combine(folder, ResultsFile);
            if (!File.Exists(path) || new FileInfo(path).Length > MaxFileBytes) return results;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            while (reader.ReadLine() is { } line)
            {
                if (line.Length == 0) continue;
                try
                {
                    using var document = JsonDocument.Parse(line);
                    var root = document.RootElement;
                    if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("kind", out var kind) || kind.GetString() != "result") continue;
                    var step = root.GetProperty("step").GetString();
                    var status = root.GetProperty("status").GetString();
                    if (step is null || status is not ("open" or "same" or "differs" or "cannot-test")) continue;
                    var note = root.TryGetProperty("note", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() ?? "" : "";
                    var report = root.TryGetProperty("report", out var r) && r.ValueKind == JsonValueKind.String && r.GetString() is { Length: > 0 } text ? text : null;
                    var ts = root.TryGetProperty("ts", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
                    results[step] = new(status, note, report, ts);
                }
                catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException) { }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        return results;
    }

    /// <summary>One <c>result</c> event as one line at the end of <c>results.jsonl</c> (a single append, a cut last line closed first):
    /// the format of ARC-DEV-2187 plus <c>build</c> (the build's commit) and <c>src</c> = game. Null when written, else the reason.</summary>
    public static string? AppendResult(string folder, string step, string status, string note, string? report, string build, DateTime utcNow)
    {
        var line = BuildLine(step, status, note, report, build, utcNow, out var problem);
        if (line is null) return problem;
        try
        {
            Directory.CreateDirectory(folder);
            using var guard = TakeLock(folder);
            if (guard is null) return "results.jsonl is busy (the QA page holds its lock), try again";
            WriteLine(folder, line);
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return error.Message;
        }
    }

    private static string? BuildLine(string step, string status, string note, string? report, string build, DateTime utcNow, out string? problem)
    {
        problem = null;
        if (BugReportCheck.Normalize(step) is null) { problem = "not a step id"; return null; }
        if (status is not ("open" or "same" or "differs" or "cannot-test")) { problem = "unknown status"; return null; }
        if (note.Length > MaxNote) { problem = $"the note is longer than {MaxNote} characters"; return null; }
        return JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["kind"] = "result", ["ts"] = utcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture), ["step"] = step, ["status"] = status,
            ["note"] = note.Trim(), ["report"] = string.IsNullOrEmpty(report) ? null : report, ["build"] = build, ["src"] = "game",
        }) + "\n";
    }

    /// <summary>One line at the end of <c>results.jsonl</c>, a cut last line closed first (the caller holds the lock).</summary>
    private static void WriteLine(string folder, string line)
    {
        var path = Path.Combine(folder, ResultsFile);
        var prefix = "";
        if (File.Exists(path))
        {
            using var existing = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            if (existing.Length > 0) { existing.Seek(-1, SeekOrigin.End); if (existing.ReadByte() != '\n') prefix = "\n"; }
        }
        using var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
        var bytes = Encoding.UTF8.GetBytes(prefix + line);
        stream.Write(bytes, 0, bytes.Length);
        stream.Flush(flushToDisk: true);
    }

    /// <summary>ARC-DEV-2768: records the folder name of a report sent for <paramref name="step"/> (the overlay's Send and a Ctrl+B report
    /// tagged with the step), keeping the status the step shows (recorded, else the list's, else open) and its note, so the step counts as
    /// answered. Null when written, else the reason.</summary>
    public static string? RecordReportFor(string folder, string step, string reportFolder, string note, string build, DateTime utcNow)
    {
        if (BugReportCheck.Normalize(step) is null) return "not a step id";
        try
        {
            Directory.CreateDirectory(folder);
            // The read of the status and the append are one step under the page's lock: a mark of the page in between is not overwritten.
            using var guard = TakeLock(folder);
            if (guard is null) return "results.jsonl is busy (the QA page holds its lock), try again";
            var result = ReadResults(folder).GetValueOrDefault(step);
            var status = result?.Status;
            if (status is null)
            {
                var listed = ReadChecks(folder).Steps.FirstOrDefault(item => item.Id == step)?.ListStatus;   // no age rule: a report still records
                status = listed is "same" or "differs" or "cannot-test" ? listed : "open";
            }
            var kept = note.Trim().Length > 0 ? note.Trim() : result?.Note ?? "";
            if (kept.Length > MaxNote) kept = kept[..MaxNote];          // a long report text must not keep the step from counting as answered
            var line = BuildLine(step, status, kept, reportFolder, build, utcNow, out var problem);
            if (line is null) return problem;
            WriteLine(folder, line);
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return error.Message;
        }
    }

    /// <summary>The page's write lock (<c>.lock</c> in the QA folder, an flock of the Python page): a .NET open with FileShare.None takes
    /// the same advisory lock on Unix, so an append of the game and one of the page never overlap (the game writes at its own offset, not
    /// with O_APPEND). Null when it stays held for about two seconds.</summary>
    private static FileStream? TakeLock(string folder)
    {
        for (var attempt = 0; attempt < 40; attempt++)
        {
            try { return new FileStream(Path.Combine(folder, ".lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException) { Thread.Sleep(50); }
        }
        return null;
    }

    /// <summary>The step the owner has open (<c>active-check.txt</c>, replaced whole), so Ctrl+B tags its report; null clears it.
    /// ARC-DEV-3913: a file that cannot be removed is emptied in place; when that fails too, the reason is returned and the file is
    /// remembered as a leftover (<see cref="BugReportCheck.RememberLeftover"/>) that tags nothing.</summary>
    public static string? WriteActive(string folder, string? step)
    {
        try
        {
            var path = Path.Combine(folder, BugReportCheck.FileName);
            if (step is null) return RemoveActive(path);
            if (BugReportCheck.Normalize(step) is null) return "not a step id";
            var temporary = Path.Combine(folder, $".active-{Guid.NewGuid():N}.tmp");
            File.WriteAllText(temporary, step + "\n");
            File.Move(temporary, path, overwrite: true);
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return error.Message;
        }
    }

    private static string? RemoveActive(string path)
    {
        if (!File.Exists(path)) return null;
        try { File.Delete(path); return null; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A folder that refuses the delete may still let the file be written: an empty file names no step for any reader or run.
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                stream.SetLength(0);
                return null;
            }
            catch (Exception second) when (second is IOException or UnauthorizedAccessException)
            {
                BugReportCheck.RememberLeftover(path);
                return error.Message;
            }
        }
    }
}

/// <summary>
/// ARC-DEV-2190: what the overlay shows and does, without Godot: the list, the results, the current step and the filter. The current
/// step is the open step of the QA folder (<c>active-check.txt</c>; the page and the overlay share it) or, with none, the first open step;
/// it is listed first. Every change of a result or of a picked step goes through the files, so the page sees it. ARC-DEV-3245: only a
/// step the owner picked (the page, a row of the list, Next open, Reopen, a mark) is written to <c>active-check.txt</c>; a step the
/// session chose itself (at its start, or after a report) is current for the window and the plate only, and the file is cleared.
/// </summary>
public sealed class OwnerQaSession
{
    private IReadOnlyList<OwnerQaStep> _steps = [];
    private DateTime? _listDated;   // the date of the list in hand, so the poll sees it expire without reading the file
    private Dictionary<string, OwnerQaResult> _results = new(StringComparer.Ordinal);
    public OwnerQaSession(string folder, string build) { Folder = folder; Build = build; Reload(); }
    public string Folder { get; }
    public string Build { get; }
    public string ListCommit { get; private set; } = "";
    public string? Problem { get; private set; }
    public string? CurrentId { get; private set; }
    /// <summary>ARC-DEV-3245: whether the owner picked the current step; only then is it written for Ctrl+B.</summary>
    public bool CurrentPicked { get; private set; }
    /// <summary>ARC-DEV-3245: why the file could not be cleared for a step the session offered or a list it dropped (an old tag may still be
    /// in it; it is a leftover that neither the overlay nor Ctrl+B reads, ARC-DEV-3913), or null.</summary>
    public string? TagProblem { get; private set; }
    public OwnerQaFilter Filter { get; set; } = OwnerQaFilter.Open;
    /// <summary>ARC-DEV-2768: whether the collapsed "answered" group at the end of the list is expanded.</summary>
    public bool AnsweredShown { get; set; }
    public IReadOnlyList<OwnerQaStep> Steps => _steps;

    /// <summary>Reads the list and the results again; the current step stays when it is still in the list.</summary>
    public void Reload() => Reload(DateTime.UtcNow);

    private void Reload(DateTime utcNow) => Take(OwnerQaFiles.ReadList(Folder, utcNow), utcNow);

    private void Take((IReadOnlyList<OwnerQaStep> Steps, string Commit, string? Problem, bool Refused, DateTime? Dated) list, DateTime utcNow, bool pickedSince = false)
    {
        var (steps, commit, problem, refused, dated) = list;
        Problem = problem;
        // A transient read problem keeps the list in hand; ARC-DEV-3246: a list refused for its date (it aged past the limit while the
        // game ran) does not, so its steps are dropped and the file is cleared below. ARC-DEV-3859: neither is a list in hand that has
        // itself passed the limit.
        if (problem is null || refused || _steps.Count == 0 || HeldListExpired(utcNow)) { _steps = steps; ListCommit = commit; _listDated = dated; }
        _results = OwnerQaFiles.ReadResults(Folder);
        // ARC-DEV-3130: with no list to trust (stale, missing, unreadable) no step is current and the file Ctrl+B reads is cleared, so a
        // step of an old list is not offered, written fresh at every start of the game and stamped on the next report.
        if (_steps.Count == 0) { CurrentId = null; CurrentPicked = false; if (problem is not null) ClearTag(); return; }
        if (CurrentId is null || _steps.All(step => step.Id != CurrentId))
        {
            DropOutdatedTagProblem();
            var active = BugReportCheck.ReadActive(ActivePath, utcNow);
            // ARC-DEV-2768: an active step that is already answered (its report was sent in an earlier run) is not offered again: the next
            // unanswered step is current, when there is one; the answered one stays reachable in the collapsed group.
            var firstOpen = _steps.FirstOrDefault(step => !IsAnswered(step))?.Id;
            var activeStep = active is not null ? _steps.FirstOrDefault(step => step.Id == active) : null;
            if (activeStep is not null && (pickedSince || !IsAnswered(activeStep) || firstOpen is null)) { CurrentId = active; CurrentPicked = true; }
            else Offer(firstOpen);
        }
    }

    /// <summary>Writes a picked current step again (a fresh file time: Ctrl+B ignores a file older than 12 hours, and the page clears it at its start).</summary>
    public void TouchActive() { if (CurrentPicked && CurrentId is not null) OwnerQaFiles.WriteActive(Folder, CurrentId); }

    /// <summary>ARC-DEV-3245: makes a step current without the owner picking it: nothing may be tagged with it, so the file is cleared.
    /// Null when done, else the reason.</summary>
    private string? Offer(string? id)
    {
        CurrentId = id;
        CurrentPicked = false;
        return ClearTag();
    }

    private string? ClearTag()
    {
        TagProblem = OwnerQaFiles.WriteActive(Folder, null);
        return TagProblem;
    }

    /// <summary>ARC-DEV-3844: drops <see cref="TagProblem"/> once the file that could not be cleared is gone or written again.</summary>
    private bool DropOutdatedTagProblem()
    {
        if (TagProblem is null || BugReportCheck.IsLeftover(ActivePath)) return false;
        TagProblem = null;
        return true;
    }

    private string ActivePath => Path.Combine(Folder, BugReportCheck.FileName);

    public OwnerQaStep? Current => _steps.FirstOrDefault(step => step.Id == CurrentId);
    public OwnerQaResult? ResultOf(string id) => _results.GetValueOrDefault(id);
    /// <summary>The recorded status, else the list's own (open when neither is a status).</summary>
    public string EffectiveStatus(OwnerQaStep step) => _results.TryGetValue(step.Id, out var result) ? result.Status : step.ListStatus is "same" or "differs" or "cannot-test" ? step.ListStatus : "open";

    /// <summary>ARC-DEV-2768: a step is answered when it has a status other than open (marked here, on the page or in the list) or a report
    /// folder recorded for it (a Ctrl+B report tagged with the step counts). Reopening it writes open without a report.</summary>
    public bool IsAnswered(OwnerQaStep step) => OwnerQaFiles.IsAnswered(step, ResultOf(step.Id));

    /// <summary>The UTC day (yyyy-MM-dd) of the step's latest recorded event, or "" when it has none (an answer taken from the list).</summary>
    public string AnsweredDate(OwnerQaStep step) => ResultOf(step.Id)?.Ts is { Length: >= 10 } ts ? ts[..10] : "";

    public int AnsweredCount => _steps.Count(IsAnswered);

    /// <summary>The listed steps: the current one first, then the unanswered others of the filter in list order, then (only while
    /// <see cref="AnsweredShown"/>) the answered others of the filter: the "answered" group is collapsed at the end.</summary>
    public IReadOnlyList<OwnerQaStep> Rows()
    {
        var current = Current;
        bool Shown(OwnerQaStep step) => Filter != OwnerQaFilter.Section || (current is not null && step.Section == current.Section);
        var rows = new List<OwnerQaStep>();
        if (current is not null) rows.Add(current);
        var others = _steps.Where(step => step.Id != CurrentId && Shown(step)).ToList();
        rows.AddRange(others.Where(step => !IsAnswered(step)));
        if (AnsweredShown) rows.AddRange(others.Where(IsAnswered));
        return rows;
    }

    /// <summary>Clears the answer of the current step (and picks it): an <c>open</c> result with no report (the note stays). Null when done,
    /// else the reason.</summary>
    public string? Reopen(DateTime utcNow)
    {
        if (CurrentId is not { } id) return "no current step";
        _results = OwnerQaFiles.ReadResults(Folder);
        return OwnerQaFiles.AppendResult(Folder, id, "open", ResultOf(id)?.Note ?? "", null, Build, utcNow) ?? ReloadAndPick(id);
    }

    /// <summary>After the owner acted on <paramref name="id"/>: reads the files again and keeps it picked while the list still has it.</summary>
    private string? ReloadAndPick(string id)
    {
        Reload();
        if (CurrentId != id) return null;
        return SetCurrent(id) is { } problem ? "the result is recorded, but the step could not be written for Ctrl+B: " + problem : null;
    }

    /// <summary>The owner picks a step: it becomes the current one (the page and Ctrl+B follow). Null when done, else the reason.</summary>
    public string? SetCurrent(string id)
    {
        if (_steps.All(step => step.Id != id)) return "unknown step";
        CurrentId = id;
        var problem = OwnerQaFiles.WriteActive(Folder, id);
        CurrentPicked = problem is null;   // not written is not tagged: choosing the row again retries
        if (problem is null) TagProblem = null;
        return problem;
    }

    private bool HeldListExpired(DateTime utcNow) => _steps.Count > 0 && _listDated is { } dated && OwnerQaFiles.IsOutOfDate(utcNow - dated);

    /// <summary>ARC-DEV-3859: the running game's periodic look at the folder. When the list in hand has passed the age limit, the files
    /// are read again: a list written since is taken, else the steps are dropped and <c>active-check.txt</c> is cleared. ARC-DEV-3885:
    /// with no steps in hand (dropped, or refused or unreadable before) the list is read at every look and taken once it gives steps;
    /// until then no file is written. When that list was refused or unreadable, the session cleared the file then, so a step it names
    /// when the new list is taken was picked since and is followed even when answered. Then follows the page (<see cref="FollowActive()"/>). True when what the plate shows may have
    /// changed.</summary>
    public bool Poll(DateTime utcNow)
    {
        if (_steps.Count > 0 && !HeldListExpired(utcNow)) return FollowActive(utcNow);
        var list = OwnerQaFiles.ReadList(Folder, utcNow);
        var heldNone = _steps.Count == 0;
        if (heldNone && list.Steps.Count == 0) return FollowActive(utcNow);
        Take(list, utcNow, pickedSince: heldNone && Problem is not null);
        FollowActive(utcNow);
        return true;
    }

    /// <summary>Follows the page: when <c>active-check.txt</c> names a step of the list, it becomes the current, picked one; when the file
    /// is gone or empty (cleared), the current step is no longer picked. Nothing is written. ARC-DEV-3844: once the file that could
    /// not be cleared is gone or written again, <see cref="TagProblem"/> is dropped; the unchanged leftover keeps it and
    /// (ARC-DEV-3904) is not followed. True when the current step, its pick or that message changed.</summary>
    public bool FollowActive() => FollowActive(DateTime.UtcNow);

    private bool FollowActive(DateTime utcNow)
    {
        var unstuck = DropOutdatedTagProblem();
        var active = BugReportCheck.ReadActive(ActivePath, utcNow);
        if (active is null && CurrentPicked && IsCleared(ActivePath)) { CurrentPicked = false; return true; }
        if (active is null || (active == CurrentId && CurrentPicked) || _steps.All(step => step.Id != active)) return unstuck;
        CurrentId = active;
        CurrentPicked = true;
        return true;
    }

    private static bool IsCleared(string path)
    {
        var file = new FileInfo(path);
        return !file.Exists || file.Length == 0;
    }

    /// <summary>Next open (the owner's pick): the next open step after the current one becomes current; false when none is open.</summary>
    public bool AdvanceToNextOpen(out string? problem)
    {
        problem = null;
        if (NextOpenId() is not { } next) return false;
        problem = SetCurrent(next);
        return true;
    }

    /// <summary>The next unanswered step after the current one (in list order, wrapping), or null.</summary>
    private string? NextOpenId()
    {
        var start = _steps.ToList().FindIndex(step => step.Id == CurrentId);
        for (var offset = 1; offset <= _steps.Count; offset++)
        {
            var step = _steps[(start + offset + _steps.Count) % _steps.Count];
            if (step.Id != CurrentId && !IsAnswered(step)) return step.Id;
        }
        return null;
    }

    /// <summary>Records a mark for the current step (which picks it): the note, and the report folder name of the last report sent for it.</summary>
    public string? Mark(string status, string note, DateTime utcNow)
    {
        if (CurrentId is not { } id || status is not ("same" or "differs" or "cannot-test")) return "no current step or a wrong mark";
        _results = OwnerQaFiles.ReadResults(Folder);   // the page may have changed the step since the window opened
        return OwnerQaFiles.AppendResult(Folder, id, status, note, ResultOf(id)?.Report, Build, utcNow) ?? ReloadAndPick(id);
    }

    /// <summary>Records the folder name of a report sent for the current step, keeping the status the step shows (recorded, else the list's,
    /// else open), and moves on (<see cref="MoveOnAfterReport"/>). Null when both are written, else the reason.</summary>
    public string? RecordReport(string folderName, string note, DateTime utcNow)
    {
        if (Current is not { } step) return "no current step";
        _results = OwnerQaFiles.ReadResults(Folder);
        var problem = OwnerQaFiles.RecordReportFor(Folder, step.Id, folderName, note, Build, utcNow);
        if (problem is not null) return problem;
        MoveOnAfterReport(step.Id, out var moveProblem);
        return moveProblem is null ? null : "the report is recorded, but the Ctrl+B tag could not be cleared: " + moveProblem;
    }

    /// <summary>The Send notice's sentence about where the session went after the report of <paramref name="sent"/> moved it off that
    /// step. ARC-DEV-3863: a fresh list without steps, or one with only answered steps and not the sent one, leaves no current step and
    /// no <see cref="Problem"/>, so the sentence says that itself. ARC-DEV-3900: a read problem ends with the exception's own text, so
    /// its closing period is dropped before the sentence's.</summary>
    public string MovedNotice(string sent) => CurrentId is null
        ? $" No step is listed now: {Problem?.TrimEnd('.') ?? (_steps.Count == 0 ? "the list has no steps" : "every step of the list is answered")}."
        : $" Now on {CurrentId}{(CurrentPicked ? "" : " (not tagged on Ctrl+B until you pick it)")}; to mark {sent}, pick it in the Answered group.";

    /// <summary>ARC-DEV-3835: the longest piece of free text (a note, a write problem) the window's notice, and its detail text for
    /// the saved note (ARC-DEV-3925), carry.</summary>
    public const int MaxNoticeText = 200;

    /// <summary>ARC-DEV-3835: <paramref name="text"/> as one line of at most <see cref="MaxNoticeText"/> characters, a cut one ending in
    /// <c>...</c>.</summary>
    public static string NoticeText(string text)
    {
        var line = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (line.Length <= MaxNoticeText) return line;
        var cut = MaxNoticeText - 3;
        if (char.IsHighSurrogate(line[cut - 1])) cut--;
        return line[..cut] + "...";
    }

    /// <summary>ARC-DEV-3835: the note typed into the window for step <paramref name="id"/> that no result holds, trimmed, or "". The box
    /// is prefilled with the step's saved note (<paramref name="prefilled"/>), which is not unsent, and neither is a note a mark or a
    /// report has recorded since.</summary>
    public string UnsentNote(string? id, string typed, string prefilled)
    {
        var note = typed.Trim();
        return note == prefilled.Trim() || (id is not null && note == ResultOf(id)?.Note.Trim()) ? "" : note;
    }

    /// <summary>ARC-DEV-3835: the notice of the open window after a tagged Ctrl+B report of <paramref name="reported"/>, or null when
    /// there is nothing to say (the current step stayed <paramref name="before"/> and <paramref name="problem"/> is null).
    /// <paramref name="unsent"/> is the note the move took out of the box (<see cref="UnsentNote"/>); it is shown also when the tag could
    /// not be cleared, and both free texts are bounded (<see cref="NoticeText"/>).</summary>
    public string? ReportMovedNotice(string reported, string? before, string unsent, string? problem)
    {
        var failed = problem is null ? null : "The Ctrl+B tag could not be cleared: " + NoticeText(problem);
        if (CurrentId == before) return failed;
        var moved = $"A report was recorded for {reported}; {(CurrentId is { } next ? "now on " + next : "no step is listed now")}.";
        var shown = NoticeText(unsent);
        var lost = unsent.Length == 0 ? "" : $" Unsent note{(before is null ? "" : " of " + before)}: {shown}{(shown == unsent ? "" : " (the whole note is in the log)")}";
        return moved + (failed is null ? "" : " " + failed.TrimEnd('.') + ".") + lost;
    }

    /// <summary>ARC-DEV-2797: after a report was recorded for <paramref name="reported"/> (the overlay's Send or a tagged Ctrl+B report):
    /// when it is still the current step (the one <c>active-check.txt</c> names counts), the next unanswered step becomes current but not
    /// picked (ARC-DEV-3245: the file is cleared, so the answered step and the offered one both stay off the next Ctrl+B); with none
    /// left, or when the owner or the page already chose another step, that one stays. True when it moved on from the reported step;
    /// <paramref name="problem"/> says why the file could not be cleared.</summary>
    public bool MoveOnAfterReport(string reported, out string? problem)
    {
        problem = null;
        Reload();
        FollowActive();
        if (CurrentId != reported || NextOpenId() is not { } next) return false;
        problem = Offer(next);
        return true;
    }
}

/// <summary>One input event as the overlay's router needs it (the viewer maps a Godot event to it; a non-key event is null).</summary>
public sealed record OwnerQaKey(int Code, bool IsQ, bool IsEscape, bool Pressed, bool Echo, bool Ctrl, bool Shift, bool Alt, bool Meta);

/// <summary>What the router decided for one event.</summary>
public enum OwnerQaRoute
{
    /// <summary>Not the overlay's: the event goes on to the game (and to Ctrl+B and the windows).</summary>
    PassThrough,
    /// <summary>The overlay's: the viewer marks the event handled and does nothing else.</summary>
    Consumed,
    /// <summary>Ctrl+Q with the overlay available: the viewer marks the event handled and opens the overlay.</summary>
    Open,
    /// <summary>Ctrl+Shift+Q with the overlay available: the viewer marks the event handled and hides or shows the plate.</summary>
    TogglePlate,
    /// <summary>Escape or Ctrl+Q over the open overlay: the viewer marks the event handled and closes it; the key's release is swallowed.</summary>
    Close,
}

/// <summary>
/// ARC-DEV-2236: the routing of the overlay's keys, without Godot (it was in the viewer and only the <c>report</c> smoke stage saw it).
/// An open overlay owns every event (a Ctrl+B or a game key does nothing); the release of the key that closed it is swallowed (Escape
/// acts on release in the windows below); a press of any other key forgets that key; Ctrl+Q and Ctrl+Shift+Q (no Alt, no Meta, no echo)
/// act only when the overlay is available, asked only when the chord was pressed.
/// </summary>
public sealed class OwnerQaInputRouter
{
    private int? _closingCode;

    /// <summary>The key whose release is still to be swallowed, if any.</summary>
    public int? ClosingCode => _closingCode;

    /// <summary>The chord for <paramref name="shift"/> false = Ctrl+Q, true = Ctrl+Shift+Q.</summary>
    public static bool IsChord(OwnerQaKey key, bool shift)
    {
        ArgumentNullException.ThrowIfNull(key);
        return key is { Pressed: true, Echo: false, Ctrl: true, Alt: false, Meta: false, IsQ: true } && key.Shift == shift;
    }

    /// <summary>Decides one event. <paramref name="available"/> is asked only for a Ctrl+Q or Ctrl+Shift+Q press with the overlay closed.</summary>
    public OwnerQaRoute Route(OwnerQaKey? key, bool overlayOpen, Func<bool> available)
    {
        ArgumentNullException.ThrowIfNull(available);
        if (overlayOpen)
        {
            if (key is { Pressed: true, Echo: false } && (key.IsEscape || IsChord(key, shift: false)))
            {
                _closingCode = key.Code;
                return OwnerQaRoute.Close;
            }
            return OwnerQaRoute.Consumed;
        }
        if (_closingCode is { } closing && key is { Pressed: false } release && release.Code == closing)
        {
            _closingCode = null;
            return OwnerQaRoute.Consumed;
        }
        if (key is null) return OwnerQaRoute.PassThrough;
        if (key.Pressed) _closingCode = null;
        var open = IsChord(key, shift: false);
        if ((!open && !IsChord(key, shift: true)) || !available()) return OwnerQaRoute.PassThrough;
        return open ? OwnerQaRoute.Open : OwnerQaRoute.TogglePlate;
    }

    /// <summary>Forgets a pending release (the viewer's overlay closed some other way).</summary>
    public void Reset() => _closingCode = null;
}
