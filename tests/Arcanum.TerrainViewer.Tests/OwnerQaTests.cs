using System.Text.Json;
using Arcanum.TerrainViewer.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-DEV-2190: the files and the model behind the in-game owner-checks overlay (synthetic folders only).</summary>
[TestClass]
public sealed class OwnerQaTests
{
    private static readonly DateTime Now = new(2026, 11, 15, 12, 0, 0, DateTimeKind.Utc);
    private const string NowTs = "2026-11-15T12:00:00Z";
    private string _folder = null!;

    [TestInitialize]
    public void CreateFolder() => _folder = Directory.CreateTempSubdirectory("arc-owner-qa-").FullName;

    [TestCleanup]
    public void DeleteFolder()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private void WriteChecks(string commit = "abc1234", DateTime? written = null)
    {
        var steps = new[]
        {
            new { id = "ARC-DEV-100#1", section = "ARC-DEV-100 - First", step = "Cast the spell.", expected = "A flash.", status = "open" },
            new { id = "ARC-DEV-100#2", section = "ARC-DEV-100 - First", step = "Walk.", expected = "No block.", status = "same" },
            new { id = "ARC-UI-200#1", section = "ARC-UI-200 - Second", step = "Open the window.", expected = "It opens.", status = "open" },
            new { id = "not-an-id", section = "x", step = "x", expected = "x", status = "open" },
        };
        File.WriteAllText(Path.Combine(_folder, OwnerQaFiles.ChecksFile), written is { } at
            ? JsonSerializer.Serialize(new { version = 1, commit, ts = at.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture), steps })
            : JsonSerializer.Serialize(new { version = 1, commit, steps }));
    }

    private string[] ResultLines() => File.ReadAllLines(Path.Combine(_folder, OwnerQaFiles.ResultsFile));

    [TestMethod]
    public void The_checks_snapshot_is_read_and_a_bad_id_is_skipped()
    {
        WriteChecks("def5678");
        var (steps, commit, problem) = OwnerQaFiles.ReadChecks(_folder);
        Assert.IsNull(problem);
        Assert.AreEqual("def5678", commit);
        CollectionAssert.AreEqual(new[] { "ARC-DEV-100#1", "ARC-DEV-100#2", "ARC-UI-200#1" }, steps.Select(step => step.Id).ToArray());
        Assert.AreEqual("It opens.", steps[2].Expected);
    }

    [TestMethod]
    public void A_list_older_than_the_limit_is_refused_with_its_age_and_the_command_that_rebuilds_it()
    {
        WriteChecks("old1234", Now.AddDays(-10));
        var (steps, commit, problem) = OwnerQaFiles.ReadChecks(_folder, Now);
        Assert.AreEqual(0, steps.Count);
        Assert.AreEqual("old1234", commit);
        StringAssert.Contains(problem, "10 days old");
        StringAssert.Contains(problem, "./arcanum qa refresh");
        Assert.IsNull(OwnerQaFiles.ReadChecks(_folder, Now.AddDays(-10).AddHours(1)).Problem, "a list inside the limit reads");
        Assert.IsNull(OwnerQaFiles.ReadChecks(_folder).Problem, "without a clock there is no age rule");
        // a list with no ts is aged by its file time
        WriteChecks("nots123");
        File.SetLastWriteTimeUtc(Path.Combine(_folder, OwnerQaFiles.ChecksFile), Now.AddDays(-5));
        StringAssert.Contains(OwnerQaFiles.ReadChecks(_folder, Now).Problem, "5 days old");
    }

    [TestMethod]
    public void A_stale_list_gives_no_current_step_and_clears_the_file_ctrl_b_reads()
    {
        WriteChecks("old1234", DateTime.UtcNow.AddDays(-10));
        var active = Path.Combine(_folder, BugReportCheck.FileName);
        File.WriteAllText(active, "ARC-DEV-100#1\n");
        var session = new OwnerQaSession(_folder, "b");
        StringAssert.Contains(session.Problem, "days old");
        Assert.AreEqual(0, session.Steps.Count);
        Assert.IsNull(session.CurrentId);
        Assert.IsFalse(File.Exists(active), "a step of an old list is not left for Ctrl+B");
        Assert.IsNotNull(session.SetCurrent("ARC-DEV-100#1"), "an unknown step: the list is empty");
        Assert.IsFalse(File.Exists(active));
        // a fresh list brings the steps back
        WriteChecks("new1234", DateTime.UtcNow);
        session.Reload();
        Assert.IsNull(session.Problem);
        Assert.AreEqual("ARC-DEV-100#1", session.CurrentId);
    }

    [TestMethod]
    public void A_list_that_turns_stale_under_a_running_session_drops_its_steps_and_clears_the_file_on_the_next_reload()
    {
        var active = Path.Combine(_folder, BugReportCheck.FileName);
        WriteChecks("abc1234", DateTime.UtcNow);
        var session = new OwnerQaSession(_folder, "b");
        Assert.IsNull(session.SetCurrent("ARC-UI-200#1"));
        Assert.IsTrue(File.Exists(active));
        // the same list, now older than the limit
        WriteChecks("abc1234", DateTime.UtcNow - OwnerQaFiles.MaxListAge - TimeSpan.FromHours(1));
        session.Reload();
        StringAssert.Contains(session.Problem, "3 days old");
        Assert.AreEqual(0, session.Steps.Count);
        Assert.AreEqual(0, session.Rows().Count);
        Assert.IsNull(session.CurrentId);
        Assert.IsFalse(session.CurrentPicked);
        Assert.IsFalse(File.Exists(active));
        session.TouchActive();
        Assert.IsFalse(File.Exists(active), "nothing is written again for a dropped step");
    }

    [TestMethod]
    public void The_poll_drops_a_list_that_passes_the_limit_and_clears_the_file_without_a_reload()
    {
        var active = Path.Combine(_folder, BugReportCheck.FileName);
        var written = DateTime.UtcNow;
        WriteChecks("abc1234", written);
        var session = new OwnerQaSession(_folder, "b");
        Assert.IsNull(session.SetCurrent("ARC-UI-200#1"));
        Assert.IsFalse(session.Poll(written + OwnerQaFiles.MaxListAge - TimeSpan.FromMinutes(1)), "inside the limit nothing changes");
        Assert.AreEqual("ARC-UI-200#1", session.CurrentId);
        Assert.IsTrue(File.Exists(active));
        var late = written + OwnerQaFiles.MaxListAge + TimeSpan.FromMinutes(1);
        Assert.IsTrue(session.Poll(late));
        StringAssert.Contains(session.Problem, "3 days old");
        Assert.AreEqual(0, session.Steps.Count);
        Assert.IsNull(session.CurrentId);
        Assert.IsFalse(session.CurrentPicked);
        Assert.IsFalse(File.Exists(active));
        Assert.IsFalse(session.Poll(late.AddSeconds(2)), "a dropped list is not dropped again");
    }

    [TestMethod]
    public void The_poll_takes_a_list_written_since_when_the_one_in_hand_expired()
    {
        var written = DateTime.UtcNow;
        WriteChecks("abc1234", written);
        var session = new OwnerQaSession(_folder, "b");
        Assert.IsNull(session.SetCurrent("ARC-UI-200#1"));
        var late = written + OwnerQaFiles.MaxListAge + TimeSpan.FromMinutes(1);
        WriteChecks("new5678", late);
        Assert.IsTrue(session.Poll(late));
        Assert.IsNull(session.Problem);
        Assert.AreEqual("new5678", session.ListCommit);
        Assert.AreEqual("ARC-UI-200#1", session.CurrentId);
    }

    [TestMethod]
    public void The_poll_takes_a_list_written_after_it_dropped_the_expired_one()
    {
        var active = Path.Combine(_folder, BugReportCheck.FileName);
        var written = DateTime.UtcNow;
        WriteChecks("abc1234", written);
        var session = new OwnerQaSession(_folder, "b");
        Assert.IsNull(session.SetCurrent("ARC-UI-200#1"));
        var late = written + OwnerQaFiles.MaxListAge + TimeSpan.FromMinutes(1);
        Assert.IsTrue(session.Poll(late));
        Assert.AreEqual(0, session.Steps.Count);
        WriteChecks("new5678", late);
        Assert.IsTrue(session.Poll(late.AddSeconds(2)));
        Assert.IsNull(session.Problem);
        Assert.AreEqual("new5678", session.ListCommit);
        Assert.AreEqual("ARC-DEV-100#1", session.CurrentId);
        Assert.IsFalse(session.CurrentPicked, "the owner picked nothing");
        Assert.IsFalse(File.Exists(active));
        Assert.IsFalse(session.Poll(late.AddSeconds(4)), "the taken list is not taken again");
        Assert.IsTrue(session.Poll(late + OwnerQaFiles.MaxListAge + TimeSpan.FromMinutes(1)), "and it expires like any list");
        Assert.AreEqual(0, session.Steps.Count);
    }

    [TestMethod]
    [DataRow("stale")]
    [DataRow("missing")]
    [DataRow("unreadable")]
    public void The_poll_takes_a_fresh_list_after_a_start_without_one_and_writes_nothing_until_then(string start)
    {
        var active = Path.Combine(_folder, BugReportCheck.FileName);
        var checks = Path.Combine(_folder, OwnerQaFiles.ChecksFile);
        var now = DateTime.UtcNow;
        if (start == "stale") WriteChecks("old1234", now.AddDays(-10));
        if (start == "unreadable") File.WriteAllText(checks, "{ half");
        var session = new OwnerQaSession(_folder, "b");
        Assert.AreEqual(0, session.Steps.Count);
        // a pick made on the page while the game still has no list is not erased by the looks that find none
        File.WriteAllText(active, "ARC-UI-200#1\n");
        Assert.IsFalse(session.Poll(now));
        Assert.IsTrue(File.Exists(active));
        WriteChecks("new5678", now);
        Assert.IsTrue(session.Poll(now.AddSeconds(2)));
        Assert.IsNull(session.Problem);
        Assert.AreEqual("new5678", session.ListCommit);
        Assert.AreEqual("ARC-UI-200#1", session.CurrentId);
        Assert.IsTrue(session.CurrentPicked, "the page's pick is followed");
        Assert.AreEqual("ARC-UI-200#1\n", File.ReadAllText(active));
    }

    [TestMethod]
    public void The_poll_that_takes_a_list_keeps_the_page_pick_of_an_answered_step()
    {
        var active = Path.Combine(_folder, BugReportCheck.FileName);
        var now = DateTime.UtcNow;
        var session = new OwnerQaSession(_folder, "b");
        WriteChecks("new5678", now);
        File.WriteAllText(active, "ARC-DEV-100#2\n");
        Assert.IsTrue(session.Poll(now));
        Assert.AreEqual("ARC-DEV-100#2", session.CurrentId);
        Assert.IsTrue(session.CurrentPicked);
        Assert.AreEqual("ARC-DEV-100#2\n", File.ReadAllText(active));
    }

    [TestMethod]
    public void The_poll_after_an_empty_list_does_not_take_an_answered_step_the_file_was_left_with_as_a_new_pick()
    {
        var active = Path.Combine(_folder, BugReportCheck.FileName);
        var now = DateTime.UtcNow;
        File.WriteAllText(Path.Combine(_folder, OwnerQaFiles.ChecksFile), JsonSerializer.Serialize(new { version = 1, commit = "none000", steps = Array.Empty<object>() }));
        File.WriteAllText(active, "ARC-DEV-100#2\n");
        var session = new OwnerQaSession(_folder, "b");
        Assert.IsNull(session.Problem);
        WriteChecks("new5678", now);
        Assert.IsTrue(session.Poll(now));
        Assert.AreEqual("ARC-DEV-100#1", session.CurrentId);
        Assert.IsFalse(session.CurrentPicked);
        Assert.IsFalse(File.Exists(active));
    }

    [TestMethod]
    public void The_poll_drops_an_expired_list_even_when_the_file_cannot_be_read()
    {
        var active = Path.Combine(_folder, BugReportCheck.FileName);
        var written = DateTime.UtcNow;
        WriteChecks("abc1234", written);
        var session = new OwnerQaSession(_folder, "b");
        Assert.IsNull(session.SetCurrent("ARC-UI-200#1"));
        File.WriteAllText(Path.Combine(_folder, OwnerQaFiles.ChecksFile), "{ half");
        Assert.IsFalse(session.Poll(written.AddHours(1)), "the poll does not read an unexpired list again");
        Assert.AreEqual(3, session.Steps.Count);
        Assert.IsTrue(session.Poll(written + OwnerQaFiles.MaxListAge + TimeSpan.FromMinutes(1)));
        StringAssert.Contains(session.Problem, "cannot be read");
        Assert.AreEqual(0, session.Steps.Count);
        Assert.IsNull(session.CurrentId);
        Assert.IsFalse(File.Exists(active));
    }

    [TestMethod]
    public void A_list_that_turns_stale_during_a_send_records_the_report_and_leaves_no_step()
    {
        WriteChecks("abc1234", DateTime.UtcNow);
        var session = new OwnerQaSession(_folder, "b");
        Assert.IsNull(session.SetCurrent("ARC-DEV-100#1"));
        WriteChecks("abc1234", DateTime.UtcNow.AddDays(-10));
        Assert.IsNull(session.RecordReport("2026-11-15_10-00-00", "", DateTime.UtcNow));
        Assert.AreEqual("2026-11-15_10-00-00", OwnerQaFiles.ReadResults(_folder)["ARC-DEV-100#1"].Report);
        Assert.IsNull(session.CurrentId);
        Assert.AreEqual(0, session.Steps.Count);
        Assert.IsFalse(File.Exists(Path.Combine(_folder, BugReportCheck.FileName)));
    }

    [TestMethod]
    public void A_list_dated_ahead_of_the_clock_beyond_the_skew_is_refused()
    {
        WriteChecks("fut1234", Now.AddMinutes(10));
        Assert.IsNull(OwnerQaFiles.ReadChecks(_folder, Now).Problem, "within the clock skew");
        WriteChecks("fut1234", Now.AddDays(2));
        var (steps, _, problem) = OwnerQaFiles.ReadChecks(_folder, Now);
        Assert.AreEqual(0, steps.Count);
        StringAssert.Contains(problem, "dated in the future");
        StringAssert.Contains(problem, "./arcanum qa refresh");
        // a list with no ts is judged by its file time the same way
        WriteChecks("nots123");
        File.SetLastWriteTimeUtc(Path.Combine(_folder, OwnerQaFiles.ChecksFile), Now.AddDays(2));
        StringAssert.Contains(OwnerQaFiles.ReadChecks(_folder, Now).Problem, "dated in the future");
        // a running session drops such a list too
        var active = Path.Combine(_folder, BugReportCheck.FileName);
        WriteChecks("abc1234", DateTime.UtcNow);
        var session = new OwnerQaSession(_folder, "b");
        Assert.IsNull(session.SetCurrent("ARC-DEV-100#1"));
        WriteChecks("fut1234", DateTime.UtcNow.AddDays(2));
        session.Reload();
        Assert.AreEqual(0, session.Steps.Count);
        Assert.IsFalse(File.Exists(active));
    }

    [TestMethod]
    public void A_report_is_tagged_only_with_a_live_unanswered_step_of_a_fresh_list()
    {
        var active = Path.Combine(_folder, BugReportCheck.FileName);
        var now = DateTime.UtcNow;
        File.WriteAllText(active, "ARC-DEV-100#1\n");
        Assert.AreEqual("ARC-DEV-100#1", OwnerQaFiles.CheckForReport(active, now), "a bare file with no list beside it: nothing to judge by");
        WriteChecks("abc1234", now);
        Assert.AreEqual("ARC-DEV-100#1", OwnerQaFiles.CheckForReport(active, now), "fresh list, open step");
        // an answer of the last 12 hours still tags (mark, then describe with Ctrl+B); one of an earlier day does not
        Assert.IsNull(OwnerQaFiles.RecordReportFor(_folder, "ARC-DEV-100#1", "2026-11-15_10-00-00", "", "b", now));
        Assert.AreEqual("ARC-DEV-100#1", OwnerQaFiles.CheckForReport(active, now), "answered a moment ago");
        Assert.IsNull(OwnerQaFiles.CheckForReport(active, now.AddHours(13)), "answered by a report 13 hours ago");
        Assert.IsNull(OwnerQaFiles.AppendResult(_folder, "ARC-DEV-100#1", "open", "", null, "b", now), "reopened");
        Assert.AreEqual("ARC-DEV-100#1", OwnerQaFiles.CheckForReport(active, now));
        Assert.IsNull(OwnerQaFiles.AppendResult(_folder, "ARC-DEV-100#1", "same", "", null, "b", now.AddDays(-2)));
        Assert.IsNull(OwnerQaFiles.CheckForReport(active, now), "answered by a mark two days ago");
        // answered in the list itself
        File.WriteAllText(active, "ARC-DEV-100#2\n");
        Assert.IsNull(OwnerQaFiles.CheckForReport(active, now), "`same` in the list");
        // a step the list does not have (an earlier list's step)
        File.WriteAllText(active, "ARC-DEV-352#2\n");
        Assert.IsNull(OwnerQaFiles.CheckForReport(active, now), "not in the list");
        // a stale list
        File.WriteAllText(active, "ARC-UI-200#1\n");
        Assert.AreEqual("ARC-UI-200#1", OwnerQaFiles.CheckForReport(active, now));
        WriteChecks("old1234", now.AddDays(-10));
        Assert.IsNull(OwnerQaFiles.CheckForReport(active, now), "stale list");
        // an unreadable list and a file of the day before
        File.WriteAllText(Path.Combine(_folder, OwnerQaFiles.ChecksFile), "{ not json");
        Assert.IsNull(OwnerQaFiles.CheckForReport(active, now), "unreadable list");
        WriteChecks("abc1234", now);
        File.SetLastWriteTimeUtc(active, now.AddHours(-13));
        Assert.IsNull(OwnerQaFiles.CheckForReport(active, now), "the active file is older than 12 hours");
        Assert.IsNull(OwnerQaFiles.CheckForReport(null, now));
        Assert.IsNull(OwnerQaFiles.CheckForReport(Path.Combine(_folder, "missing.txt"), now));
    }

    [TestMethod]
    public void A_missing_or_broken_snapshot_is_a_message_not_an_exception()
    {
        Assert.IsNotNull(OwnerQaFiles.ReadChecks(_folder).Problem);
        File.WriteAllText(Path.Combine(_folder, OwnerQaFiles.ChecksFile), "{ not json");
        var (steps, _, problem) = OwnerQaFiles.ReadChecks(_folder);
        Assert.AreEqual(0, steps.Count);
        StringAssert.Contains(problem, "cannot be read");
    }

    [TestMethod]
    public void A_result_is_one_line_in_the_page_format_with_the_build_and_the_latest_event_wins()
    {
        Assert.IsNull(OwnerQaFiles.AppendResult(_folder, "ARC-DEV-100#1", "same", "fine", null, "abc1234567", Now));
        Assert.IsNull(OwnerQaFiles.AppendResult(_folder, "ARC-DEV-100#1", "differs", "no flash \"here\"\nline two", "2026-11-15_10-00-00", "abc1234567", Now));
        Assert.AreEqual(2, ResultLines().Length);
        using var line = JsonDocument.Parse(ResultLines()[1]);
        var root = line.RootElement;
        Assert.AreEqual("result", root.GetProperty("kind").GetString());
        Assert.AreEqual("2026-11-15T12:00:00Z", root.GetProperty("ts").GetString());
        Assert.AreEqual("abc1234567", root.GetProperty("build").GetString());
        Assert.AreEqual("game", root.GetProperty("src").GetString());
        var results = OwnerQaFiles.ReadResults(_folder);
        Assert.AreEqual(new OwnerQaResult("differs", "no flash \"here\"\nline two", "2026-11-15_10-00-00", NowTs), results["ARC-DEV-100#1"]);
    }

    [TestMethod]
    public void A_cut_last_line_is_closed_before_the_next_and_bad_lines_are_skipped()
    {
        File.WriteAllText(Path.Combine(_folder, OwnerQaFiles.ResultsFile), "{\"kind\":\"result\",\"step\":\"ARC-DEV-100#2\",\"status\":\"same\"}\n{\"kind\":\"res");
        Assert.IsNull(OwnerQaFiles.AppendResult(_folder, "ARC-UI-200#1", "cannot-test", "no room", null, "b", Now));
        var results = OwnerQaFiles.ReadResults(_folder);
        Assert.AreEqual("same", results["ARC-DEV-100#2"].Status);
        Assert.AreEqual("cannot-test", results["ARC-UI-200#1"].Status);
        Assert.AreEqual(2, results.Count);
    }

    [TestMethod]
    public void Invalid_input_writes_nothing()
    {
        Assert.IsNotNull(OwnerQaFiles.AppendResult(_folder, "ARC-DEV-100", "same", "", null, "b", Now));
        Assert.IsNotNull(OwnerQaFiles.AppendResult(_folder, "ARC-DEV-100#1", "broken", "", null, "b", Now));
        Assert.IsNotNull(OwnerQaFiles.AppendResult(_folder, "ARC-DEV-100#1", "same", new string('x', OwnerQaFiles.MaxNote + 1), null, "b", Now));
        Assert.IsFalse(File.Exists(Path.Combine(_folder, OwnerQaFiles.ResultsFile)));
    }

    [TestMethod]
    public void The_active_step_is_one_whole_line_and_null_clears_it()
    {
        Assert.IsNull(OwnerQaFiles.WriteActive(_folder, "ARC-UI-200#1"));
        var path = Path.Combine(_folder, BugReportCheck.FileName);
        Assert.AreEqual("ARC-UI-200#1", BugReportCheck.ReadActive(path, DateTime.UtcNow));
        Assert.IsNotNull(OwnerQaFiles.WriteActive(_folder, "nonsense"));
        Assert.AreEqual("ARC-UI-200#1", BugReportCheck.ReadActive(path, DateTime.UtcNow));
        Assert.IsNull(OwnerQaFiles.WriteActive(_folder, null));
        Assert.IsFalse(File.Exists(path));
        Assert.AreEqual(0, Directory.GetFiles(_folder, ".active-*").Length);
    }

    [TestMethod]
    public void The_overlay_is_on_only_with_the_flag_or_the_marker_and_never_beside_an_automated_run()
    {
        var root = Directory.CreateTempSubdirectory("arc-owner-qa-root-").FullName;
        try
        {
            var qa = Path.Combine(root, "local", "qa");
            Directory.CreateDirectory(qa);
            var start = Path.Combine(root, "artifacts", "packages", "macos");
            Directory.CreateDirectory(start);
            string?[] starts = [start];
            Assert.IsNull(OwnerQaFiles.FindFolder(starts, false, null, null), "no flag, no marker: a normal build");
            Assert.IsNull(OwnerQaFiles.FindFolder(starts, false, null, "0"));
            Assert.AreEqual(qa, OwnerQaFiles.FindFolder(starts, false, null, "1"));
            File.WriteAllText(Path.Combine(qa, OwnerQaFiles.MarkerFile), "on");
            Assert.AreEqual(qa, OwnerQaFiles.FindFolder(starts, false, null, null));
            Assert.IsNull(OwnerQaFiles.FindFolder(starts, true, null, "1"), "an automated run never looks beside the game");
            Assert.AreEqual(qa, OwnerQaFiles.FindFolder(starts, true, qa, null), "an automated run takes only the folder it is given");
            Assert.IsNull(OwnerQaFiles.FindFolder(starts, true, Path.Combine(root, "missing"), null));
            Assert.IsNull(OwnerQaFiles.FindFolder([null, ""], false, null, "1"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [TestMethod]
    public void The_current_step_is_first_and_the_filters_choose_the_rest()
    {
        WriteChecks();
        OwnerQaFiles.AppendResult(_folder, "ARC-DEV-100#1", "same", "", null, "b", Now);
        var session = new OwnerQaSession(_folder, "b");
        Assert.AreEqual("ARC-UI-200#1", session.CurrentId, "the first open step: the first is marked, the second is `same` in the list");
        Assert.AreEqual("ARC-UI-200#1", session.Rows().Single().Id);
        session.Filter = OwnerQaFilter.All;
        CollectionAssert.AreEqual(new[] { "ARC-UI-200#1" }, session.Rows().Select(step => step.Id).ToArray(), "the answered group is collapsed");
        session.AnsweredShown = true;
        CollectionAssert.AreEqual(new[] { "ARC-UI-200#1", "ARC-DEV-100#1", "ARC-DEV-100#2" }, session.Rows().Select(step => step.Id).ToArray());
        Assert.IsNull(session.SetCurrent("ARC-DEV-100#2"));
        session.Filter = OwnerQaFilter.Section;
        session.AnsweredShown = false;
        CollectionAssert.AreEqual(new[] { "ARC-DEV-100#2" }, session.Rows().Select(step => step.Id).ToArray());
        session.AnsweredShown = true;
        CollectionAssert.AreEqual(new[] { "ARC-DEV-100#2", "ARC-DEV-100#1" }, session.Rows().Select(step => step.Id).ToArray());
        Assert.AreEqual("ARC-DEV-100#2", BugReportCheck.ReadActive(Path.Combine(_folder, BugReportCheck.FileName), DateTime.UtcNow));
        Assert.IsNotNull(session.SetCurrent("ARC-NOPE-1#1"));
    }

    [TestMethod]
    public void A_mark_keeps_the_report_of_the_step_and_a_report_keeps_its_status()
    {
        WriteChecks();
        var session = new OwnerQaSession(_folder, "abc1234567");
        Assert.IsNull(session.RecordReport("2026-11-15_10-00-00", "note", Now));
        Assert.AreEqual("open", session.ResultOf("ARC-DEV-100#1")!.Status);
        Assert.IsNull(session.SetCurrent("ARC-DEV-100#1"));   // picked again: Send moved on (ARC-DEV-2797)
        Assert.IsNull(session.Mark("differs", "no flash", Now));
        var result = session.ResultOf("ARC-DEV-100#1")!;
        Assert.AreEqual(new OwnerQaResult("differs", "no flash", "2026-11-15_10-00-00", NowTs), result);
        Assert.IsNull(session.SetCurrent("ARC-DEV-100#1"));
        Assert.IsNull(session.RecordReport("2026-11-15_10-05-00", "", Now));
        Assert.AreEqual(new OwnerQaResult("differs", "no flash", "2026-11-15_10-05-00", NowTs), session.ResultOf("ARC-DEV-100#1"));
        Assert.IsNotNull(session.Mark("open", "", Now));
        Assert.IsTrue(ResultLines().All(line => line.Contains("\"build\":\"abc1234567\"", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void A_step_with_a_sent_report_is_answered_leaves_the_active_list_and_a_reopen_brings_it_back()
    {
        WriteChecks();
        var session = new OwnerQaSession(_folder, "b");
        Assert.AreEqual("ARC-DEV-100#1", session.CurrentId);
        Assert.IsFalse(session.IsAnswered(session.Steps[0]));
        Assert.AreEqual(1, session.AnsweredCount, "`same` in the list counts as answered");
        // the report path keeps the shown status (open) yet the step is answered (ARC-DEV-2768)
        Assert.IsNull(session.RecordReport("2026-11-15_10-00-00", "works", Now));
        Assert.AreEqual("open", session.ResultOf("ARC-DEV-100#1")!.Status);
        Assert.IsTrue(session.IsAnswered(session.Steps[0]));
        Assert.AreEqual("2026-11-15", session.AnsweredDate(session.Steps[0]));
        Assert.AreEqual(2, session.AnsweredCount);
        // a fresh overlay starts on the next unanswered step, not on the answered one
        var next = new OwnerQaSession(_folder, "b");
        Assert.AreEqual("ARC-UI-200#1", next.CurrentId);
        Assert.IsFalse(next.AdvanceToNextOpen(out _), "no other unanswered step");
        Assert.AreEqual("ARC-UI-200#1", next.CurrentId);
        next.Filter = OwnerQaFilter.All;
        Assert.AreEqual(1, next.Rows().Count, "answered steps are in the collapsed group");
        next.AnsweredShown = true;
        CollectionAssert.AreEqual(new[] { "ARC-UI-200#1", "ARC-DEV-100#1", "ARC-DEV-100#2" }, next.Rows().Select(step => step.Id).ToArray(), "the group is at the end");
        // reopen: an open result without a report (the note stays); the step is active again, also when the list said `same`
        Assert.IsNull(next.SetCurrent("ARC-DEV-100#1"));
        Assert.IsNull(next.Reopen(Now));
        Assert.AreEqual(new OwnerQaResult("open", "works", null, NowTs), next.ResultOf("ARC-DEV-100#1"));
        Assert.IsFalse(next.IsAnswered(next.Steps[0]));
        Assert.IsNull(next.SetCurrent("ARC-DEV-100#2"));
        Assert.IsNull(next.Reopen(Now));
        Assert.IsFalse(next.IsAnswered(next.Steps[1]), "reopening clears an answer taken from the list");
        Assert.AreEqual("open", next.EffectiveStatus(next.Steps[1]));
    }

    [TestMethod]
    public void After_a_send_the_next_unanswered_step_is_current_but_not_tagged_until_picked()
    {
        WriteChecks();
        var session = new OwnerQaSession(_folder, "b");
        string? Active() => BugReportCheck.ReadActive(Path.Combine(_folder, BugReportCheck.FileName), DateTime.UtcNow);
        Assert.IsNull(session.SetCurrent("ARC-DEV-100#1"));
        Assert.AreEqual("ARC-DEV-100#1", Active());
        Assert.IsNull(session.RecordReport("2026-11-15_10-00-00", "works", Now));
        Assert.AreEqual("ARC-UI-200#1", session.CurrentId, "ARC-DEV-100#2 is `same` in the list");
        Assert.IsFalse(session.CurrentPicked);
        session.TouchActive();
        Assert.IsNull(Active(), "neither the answered step nor the offered one is tagged");
        Assert.AreEqual("ARC-UI-200#1", session.Rows()[0].Id);
        // the answered step can be picked again
        Assert.IsNull(session.SetCurrent("ARC-DEV-100#1"));
        Assert.AreEqual("ARC-DEV-100#1", Active());
        // nothing unanswered is left after the last send: that step stays
        Assert.IsNull(session.SetCurrent("ARC-UI-200#1"));
        Assert.IsNull(session.RecordReport("2026-11-15_10-05-00", "", Now));
        Assert.AreEqual("ARC-UI-200#1", session.CurrentId);
        Assert.AreEqual("ARC-UI-200#1", Active());
    }

    [TestMethod]
    public void The_notice_after_a_send_is_a_whole_sentence_when_a_list_without_steps_replaced_the_list()
    {
        WriteChecks();
        var session = new OwnerQaSession(_folder, "b");
        Assert.IsNull(session.SetCurrent("ARC-DEV-100#1"));
        File.WriteAllText(Path.Combine(_folder, OwnerQaFiles.ChecksFile), JsonSerializer.Serialize(new { version = 1, commit = "def5678", steps = Array.Empty<object>() }));
        Assert.IsNull(session.RecordReport("2026-11-15_10-00-00", "", Now));
        Assert.IsNull(session.CurrentId);
        Assert.IsNull(session.Problem, "the empty list was read");
        Assert.AreEqual(" No step is listed now: the list has no steps.", session.MovedNotice("ARC-DEV-100#1"));
    }

    [TestMethod]
    public void The_notice_after_a_send_says_so_when_a_fresh_list_holds_only_answered_steps()
    {
        WriteChecks();
        var session = new OwnerQaSession(_folder, "b");
        Assert.IsNull(session.SetCurrent("ARC-DEV-100#1"));
        var steps = new[] { new { id = "ARC-DEV-300#1", section = "s", step = "x", expected = "x", status = "same" } };
        File.WriteAllText(Path.Combine(_folder, OwnerQaFiles.ChecksFile), JsonSerializer.Serialize(new { version = 1, commit = "def5678", steps }));
        Assert.IsNull(session.RecordReport("2026-11-15_10-00-00", "", Now));
        Assert.IsNull(session.CurrentId);
        Assert.AreEqual(1, session.Steps.Count);
        Assert.AreEqual(" No step is listed now: every step of the list is answered.", session.MovedNotice("ARC-DEV-100#1"));
    }

    [TestMethod]
    public void The_notice_after_a_send_names_why_no_step_is_listed_or_the_step_it_moved_to()
    {
        WriteChecks();
        var session = new OwnerQaSession(_folder, "b");
        Assert.IsNull(session.SetCurrent("ARC-DEV-100#1"));
        Assert.IsNull(session.RecordReport("2026-11-15_10-00-00", "", Now));
        Assert.AreEqual(" Now on ARC-UI-200#1 (not tagged on Ctrl+B until you pick it); to mark ARC-DEV-100#1, pick it in the Answered group.", session.MovedNotice("ARC-DEV-100#1"));
        Assert.IsNull(session.SetCurrent("ARC-UI-200#1"));
        Assert.AreEqual(" Now on ARC-UI-200#1; to mark ARC-DEV-100#1, pick it in the Answered group.", session.MovedNotice("ARC-DEV-100#1"));
        WriteChecks("old1234", DateTime.UtcNow.AddDays(-10));
        session.Reload();
        Assert.AreEqual($" No step is listed now: {session.Problem}.", session.MovedNotice("ARC-UI-200#1"));
        StringAssert.Contains(session.Problem, "days old");
    }

    [TestMethod]
    [DataRow("{ half", true, DisplayName = "the read error ends in a period")]
    [DataRow(null, false, DisplayName = "the read problem has no period")]
    public void The_notice_after_a_send_ends_in_one_period_after_a_read_problem(string? broken, bool problemHasPeriod)
    {
        var written = DateTime.UtcNow;
        WriteChecks("abc1234", written);
        var session = new OwnerQaSession(_folder, "b");
        var list = Path.Combine(_folder, OwnerQaFiles.ChecksFile);
        if (broken is null) File.Delete(list);
        else File.WriteAllText(list, broken);
        Assert.IsTrue(session.Poll(written + OwnerQaFiles.MaxListAge + TimeSpan.FromMinutes(1)));
        Assert.IsNull(session.CurrentId);
        var problem = session.Problem!;
        Assert.AreEqual(problemHasPeriod, problem.EndsWith('.'), problem);
        Assert.AreEqual($" No step is listed now: {problem}{(problemHasPeriod ? "" : ".")}", session.MovedNotice("ARC-DEV-100#1"));
    }

    [TestMethod]
    public void A_tagged_report_moves_on_only_from_the_current_step()
    {
        WriteChecks();
        var session = new OwnerQaSession(_folder, "b");
        string? Active() => BugReportCheck.ReadActive(Path.Combine(_folder, BugReportCheck.FileName), DateTime.UtcNow);
        void Report(string step) => Assert.IsNull(OwnerQaFiles.RecordReportFor(_folder, step, "2026-11-18_22-02-38", "", "b", Now));
        // a report typed for another step leaves the current one
        Report("ARC-UI-200#1");
        Assert.IsFalse(session.MoveOnAfterReport("ARC-UI-200#1", out var problem));
        Assert.IsNull(problem);
        Assert.AreEqual("ARC-DEV-100#1", session.CurrentId);
        Assert.IsNull(session.Reopen(Now));
        Assert.IsNull(session.SetCurrent("ARC-UI-200#1"));
        Assert.IsNull(session.Reopen(Now));
        Assert.IsNull(session.SetCurrent("ARC-DEV-100#1"));
        // the current step: on to the next unanswered one
        Report("ARC-DEV-100#1");
        Assert.IsTrue(session.MoveOnAfterReport("ARC-DEV-100#1", out problem));
        Assert.IsNull(problem);
        Assert.AreEqual("ARC-UI-200#1", session.CurrentId);
        Assert.IsNull(Active(), "ARC-DEV-3245: the offered step is not written");
        // the page opened a step the session has not polled yet: a report tagged with it moves on from it
        Assert.IsNull(session.SetCurrent("ARC-DEV-100#1"));
        Assert.IsNull(session.Reopen(Now));
        Assert.IsNull(session.SetCurrent("ARC-UI-200#1"));
        OwnerQaFiles.WriteActive(_folder, "ARC-DEV-100#2");
        Report("ARC-DEV-100#2");
        Assert.IsTrue(session.MoveOnAfterReport("ARC-DEV-100#2", out _));
        Assert.AreEqual("ARC-UI-200#1", session.CurrentId, "the next unanswered step after the reported one");
        Assert.IsNull(Active());
        // the page chose another step after the report was tagged: it stays
        OwnerQaFiles.WriteActive(_folder, "ARC-DEV-100#2");
        Assert.IsFalse(session.MoveOnAfterReport("ARC-DEV-100#1", out _));
        Assert.AreEqual("ARC-DEV-100#2", session.CurrentId);
    }

    [TestMethod]
    public void The_notice_of_a_move_shows_only_a_note_no_result_holds_bounded()
    {
        WriteChecks();
        Assert.IsNull(OwnerQaFiles.AppendResult(_folder, "ARC-DEV-100#1", "open", "saved before", null, "b", Now));
        var session = new OwnerQaSession(_folder, "b");
        // the box prefilled with the saved note is not unsent, also when the file's note changed under the open window
        Assert.AreEqual("", session.UnsentNote("ARC-DEV-100#1", "saved before\n", "saved before"));
        Assert.AreEqual("", session.UnsentNote("ARC-DEV-100#1", "older prefill", "older prefill"));
        // a note typed and then recorded by a mark is not unsent either
        Assert.AreEqual("", session.UnsentNote("ARC-DEV-100#1", " saved before ", ""));
        Assert.AreEqual("saved before, and more", session.UnsentNote("ARC-DEV-100#1", "saved before, and more", "saved before"));
        Assert.IsNull(OwnerQaFiles.RecordReportFor(_folder, "ARC-DEV-100#1", "report-1", "", "b", Now));
        Assert.IsTrue(session.MoveOnAfterReport("ARC-DEV-100#1", out _));
        var now = session.CurrentId;
        Assert.AreEqual($"A report was recorded for ARC-DEV-100#1; now on {now}.", session.ReportMovedNotice("ARC-DEV-100#1", "ARC-DEV-100#1", "", null));
        Assert.AreEqual($"A report was recorded for ARC-DEV-100#1; now on {now}. Unsent note of ARC-DEV-100#1: short one",
            session.ReportMovedNotice("ARC-DEV-100#1", "ARC-DEV-100#1", "short one", null));
        // the tag could not be cleared after the step moved: the problem and the note are both there
        Assert.AreEqual($"A report was recorded for ARC-DEV-100#1; now on {now}. The Ctrl+B tag could not be cleared: denied. Unsent note of ARC-DEV-100#1: short one",
            session.ReportMovedNotice("ARC-DEV-100#1", "ARC-DEV-100#1", "short one", "denied."));
        // nothing moved: only a problem is worth saying
        Assert.IsNull(session.ReportMovedNotice("ARC-DEV-100#1", now, "", null));
        Assert.AreEqual("The Ctrl+B tag could not be cleared: denied", session.ReportMovedNotice("ARC-DEV-100#1", now, "", "denied"));
        // free text is one bounded line
        var longNote = string.Concat(Enumerable.Repeat("line\n", 800));
        var notice = session.ReportMovedNotice("ARC-DEV-100#1", "ARC-DEV-100#1", longNote, new string('p', 5000))!;
        Assert.IsFalse(notice.Contains('\n'));
        Assert.IsTrue(notice.Length < 2 * OwnerQaSession.MaxNoticeText + 250, notice.Length.ToString());
        StringAssert.Contains(notice, "Unsent note of ARC-DEV-100#1: line line");
        StringAssert.EndsWith(notice, "... (the whole note is in the log)");
        Assert.AreEqual(OwnerQaSession.MaxNoticeText, OwnerQaSession.NoticeText(longNote).Length);
        var pairs = OwnerQaSession.NoticeText(string.Concat(Enumerable.Repeat("\U0001F600", 300)));
        Assert.IsFalse(char.IsHighSurrogate(pairs[^4]), "a surrogate pair is not cut");
    }

    [TestMethod]
    public void A_tagged_report_is_recorded_with_the_status_the_step_shows()
    {
        WriteChecks();
        Assert.IsNull(OwnerQaFiles.RecordReportFor(_folder, "ARC-DEV-100#2", "2026-11-18_22-02-38", "works correctly", "b", Now));
        Assert.AreEqual(new OwnerQaResult("same", "works correctly", "2026-11-18_22-02-38", NowTs), OwnerQaFiles.ReadResults(_folder)["ARC-DEV-100#2"]);
        Assert.IsNull(OwnerQaFiles.RecordReportFor(_folder, "ARC-DEV-100#1", "2026-11-18_22-03-00", "", "b", Now));
        Assert.AreEqual("open", OwnerQaFiles.ReadResults(_folder)["ARC-DEV-100#1"].Status);
        Assert.IsNotNull(OwnerQaFiles.RecordReportFor(_folder, "bad", "2026-11-18_22-03-00", "", "b", Now));
    }

    [TestMethod]
    public void Next_open_wraps_and_the_session_follows_the_page()
    {
        WriteChecks();
        var session = new OwnerQaSession(_folder, "b");
        Assert.AreEqual("ARC-DEV-100#1", session.CurrentId);
        Assert.IsTrue(session.AdvanceToNextOpen(out var problem));
        Assert.IsNull(problem);
        Assert.AreEqual("ARC-UI-200#1", session.CurrentId, "ARC-DEV-100#2 is `same` in the list");
        Assert.IsTrue(session.AdvanceToNextOpen(out _));
        Assert.AreEqual("ARC-DEV-100#1", session.CurrentId, "wraps around");
        Assert.IsNull(session.Mark("same", "", Now));
        OwnerQaFiles.AppendResult(_folder, "ARC-UI-200#1", "same", "", null, "b", Now);
        session.Reload();
        Assert.IsFalse(session.AdvanceToNextOpen(out _), "nothing open is left");
        // the page opens another step: the file changes the current one
        OwnerQaFiles.WriteActive(_folder, "ARC-DEV-100#2");
        Assert.IsTrue(session.FollowActive());
        Assert.AreEqual("ARC-DEV-100#2", session.CurrentId);
        Assert.IsFalse(session.FollowActive());
    }

    [TestMethod]
    public void A_report_keeps_the_status_the_step_shows_and_a_mark_sees_the_pages_change()
    {
        WriteChecks();
        var session = new OwnerQaSession(_folder, "b");
        Assert.IsNull(session.SetCurrent("ARC-DEV-100#2"));              // `same` in the list, never marked
        Assert.IsNull(session.RecordReport("2026-11-15_10-00-00", "", Now));
        Assert.AreEqual("same", session.ResultOf("ARC-DEV-100#2")!.Status);
        Assert.IsNull(session.SetCurrent("ARC-DEV-100#2"));
        // the page changes the note and the report of the step while the window is open: the game's mark keeps them
        OwnerQaFiles.AppendResult(_folder, "ARC-DEV-100#2", "same", "page note", "2026-11-15_11-00-00", "page", Now);
        Assert.IsNull(session.Mark("differs", "game note", Now));
        Assert.AreEqual(new OwnerQaResult("differs", "game note", "2026-11-15_11-00-00", NowTs), session.ResultOf("ARC-DEV-100#2"));
    }

    [TestMethod]
    public void A_read_problem_keeps_the_list_and_the_current_step_and_a_picked_step_is_written_again()
    {
        WriteChecks();
        var session = new OwnerQaSession(_folder, "b");
        Assert.IsNull(session.SetCurrent("ARC-DEV-100#1"));
        File.WriteAllText(Path.Combine(_folder, OwnerQaFiles.ChecksFile), "");
        session.Reload();
        Assert.IsNotNull(session.Problem);
        Assert.AreEqual(3, session.Steps.Count);
        Assert.AreEqual("ARC-DEV-100#1", session.CurrentId);
        File.Delete(Path.Combine(_folder, BugReportCheck.FileName));
        session.TouchActive();
        Assert.AreEqual("ARC-DEV-100#1", BugReportCheck.ReadActive(Path.Combine(_folder, BugReportCheck.FileName), DateTime.UtcNow));
    }

    [TestMethod]
    public void A_step_the_owner_did_not_pick_is_not_tagged_on_a_report()
    {
        WriteChecks();
        var active = Path.Combine(_folder, BugReportCheck.FileName);
        string? Tag() => OwnerQaFiles.CheckForReport(active, DateTime.UtcNow);
        // the session's own choice at its start: current for the window, nothing for Ctrl+B, also after the overlay opens
        var session = new OwnerQaSession(_folder, "b");
        Assert.AreEqual("ARC-DEV-100#1", session.CurrentId);
        Assert.IsFalse(session.CurrentPicked);
        session.Reload();
        session.TouchActive();
        Assert.IsFalse(File.Exists(active));
        // picking the current step tags it, and a later session reads the pick
        Assert.IsNull(session.SetCurrent("ARC-DEV-100#1"));
        Assert.AreEqual("ARC-DEV-100#1", Tag());
        Assert.IsTrue(new OwnerQaSession(_folder, "b").CurrentPicked);
        // the page opens the step the session had only offered
        File.Delete(active);
        var offered = new OwnerQaSession(_folder, "b");
        OwnerQaFiles.WriteActive(_folder, "ARC-DEV-100#1");
        Assert.IsTrue(offered.FollowActive());
        Assert.IsTrue(offered.CurrentPicked);
        // a mark, Reopen and Next open are picks
        File.Delete(active);
        var marked = new OwnerQaSession(_folder, "b");
        Assert.IsNull(marked.Mark("same", "", DateTime.UtcNow));
        Assert.AreEqual("ARC-DEV-100#1", Tag());
        File.Delete(active);
        var reopened = new OwnerQaSession(_folder, "b");
        Assert.IsFalse(reopened.CurrentPicked);
        Assert.IsNull(reopened.Reopen(DateTime.UtcNow));
        Assert.AreEqual(reopened.CurrentId, Tag());
        File.Delete(active);
        Assert.IsNull(OwnerQaFiles.AppendResult(_folder, "ARC-DEV-100#1", "open", "", null, "b", DateTime.UtcNow));
        var next = new OwnerQaSession(_folder, "b");
        Assert.IsTrue(next.AdvanceToNextOpen(out _));
        Assert.AreEqual(next.CurrentId, Tag());
    }

    [TestMethod]
    public void A_file_the_page_cleared_ends_the_pick()
    {
        WriteChecks();
        var active = Path.Combine(_folder, BugReportCheck.FileName);
        var session = new OwnerQaSession(_folder, "b");
        Assert.IsNull(session.SetCurrent("ARC-DEV-100#1"));
        File.Delete(active);
        Assert.IsTrue(session.FollowActive());
        Assert.IsFalse(session.CurrentPicked);
        session.TouchActive();
        Assert.IsFalse(File.Exists(active));
        Assert.IsFalse(session.FollowActive());
    }

    [TestMethod]
    [DataRow("ARC-DEV-100#1", DisplayName = "the page picks the offered step")]
    [DataRow("ARC-UI-200#1", DisplayName = "the page picks another step")]
    [DataRow(null, DisplayName = "the page clears the file")]
    public void A_failed_clear_is_no_longer_reported_once_the_page_changes_the_file(string? pagePick)
    {
        if (OperatingSystem.IsWindows()) { Assert.Inconclusive("needs a folder that refuses a delete (Unix modes)"); return; }
        WriteChecks();
        var active = Path.Combine(_folder, BugReportCheck.FileName);
        OwnerQaFiles.WriteActive(_folder, "ARC-DEV-100#2");   // an answered step: the session offers another one and clears the file
        File.SetLastWriteTimeUtc(active, DateTime.UtcNow.AddMinutes(-1));
        OwnerQaSession session = null!;
        WithStuckTag(() => session = new OwnerQaSession(_folder, "b"));
        Assert.IsNotNull(session.TagProblem);
        // ARC-DEV-3904: the leftover is not followed, and the message about it stays
        Assert.IsFalse(session.FollowActive());
        Assert.IsFalse(session.CurrentPicked);
        Assert.IsNotNull(session.TagProblem);

        Assert.IsNull(OwnerQaFiles.WriteActive(_folder, pagePick));

        Assert.IsTrue(session.FollowActive());
        Assert.IsNull(session.TagProblem);
        Assert.AreEqual(pagePick is not null, session.CurrentPicked);
    }

    [TestMethod]
    public void A_failed_clear_of_a_file_nothing_follows_is_dropped_when_the_page_removes_it()
    {
        if (OperatingSystem.IsWindows()) { Assert.Inconclusive("needs a folder that refuses a delete (Unix modes)"); return; }
        WriteChecks();
        var active = Path.Combine(_folder, BugReportCheck.FileName);
        File.WriteAllText(active, "ARC-GONE-1#1\n");   // a step the list does not have
        OwnerQaSession session = null!;
        WithStuckTag(() => session = new OwnerQaSession(_folder, "b"));
        Assert.IsNotNull(session.TagProblem);
        Assert.IsFalse(session.FollowActive());

        File.Delete(active);

        Assert.IsTrue(session.FollowActive(), "the overlay redraws without the message");
        Assert.IsNull(session.TagProblem);
    }

    [TestMethod]
    public void A_leftover_of_a_failed_clear_is_not_taken_as_a_pick_by_the_poll_or_a_reload()
    {
        if (OperatingSystem.IsWindows()) { Assert.Inconclusive("needs a folder that refuses a delete (Unix modes)"); return; }
        WriteChecks();
        var active = Path.Combine(_folder, BugReportCheck.FileName);
        var session = new OwnerQaSession(_folder, "b");
        Assert.IsNull(session.SetCurrent("ARC-DEV-100#1"));
        Assert.IsNull(OwnerQaFiles.RecordReportFor(_folder, "ARC-DEV-100#1", "report-1", "", "b", DateTime.UtcNow));
        WithStuckTag(() =>
        {
            Assert.IsTrue(session.MoveOnAfterReport("ARC-DEV-100#1", out var problem));
            Assert.IsNotNull(problem);
        });

        Assert.IsFalse(session.Poll(DateTime.UtcNow));
        Assert.AreEqual("ARC-UI-200#1", session.CurrentId);
        Assert.IsFalse(session.CurrentPicked);
        Assert.IsNotNull(session.TagProblem);

        // a list that no longer has the current step: the reload offers another one and does not take the leftover either
        File.WriteAllText(Path.Combine(_folder, OwnerQaFiles.ChecksFile), JsonSerializer.Serialize(new
        {
            version = 1,
            commit = "new1234",
            steps = new[]
            {
                new { id = "ARC-DEV-100#2", section = "s", step = "x", expected = "x", status = "open" },
                new { id = "ARC-DEV-100#1", section = "s", step = "x", expected = "x", status = "open" },
            },
        }));
        session.Reload();
        Assert.AreEqual("ARC-DEV-100#2", session.CurrentId);
        Assert.IsFalse(session.CurrentPicked);
        Assert.IsFalse(File.Exists(active), "the offer cleared the leftover now that it can");
        Assert.IsNull(session.TagProblem);

        // a file the page writes afterwards is followed as before
        Assert.IsNull(OwnerQaFiles.WriteActive(_folder, "ARC-DEV-100#1"));
        Assert.IsTrue(session.FollowActive());
        Assert.AreEqual("ARC-DEV-100#1", session.CurrentId);
        Assert.IsTrue(session.CurrentPicked);
    }

    [TestMethod]
    public void A_leftover_of_a_failed_clear_of_a_dropped_list_is_not_a_pick_when_a_fresh_list_arrives()
    {
        if (OperatingSystem.IsWindows()) { Assert.Inconclusive("needs a folder that refuses a delete (Unix modes)"); return; }
        WriteChecks("old1234", DateTime.UtcNow.AddDays(-10));
        var active = Path.Combine(_folder, BugReportCheck.FileName);
        File.WriteAllText(active, "ARC-DEV-100#1\n");
        OwnerQaSession session = null!;
        WithStuckTag(() => session = new OwnerQaSession(_folder, "b"));
        Assert.IsNotNull(session.TagProblem);

        WriteChecks("new1234", DateTime.UtcNow);
        session.Reload();
        Assert.AreEqual("ARC-DEV-100#1", session.CurrentId);
        Assert.IsFalse(session.CurrentPicked);
        Assert.IsNull(session.TagProblem);
        Assert.IsFalse(File.Exists(active));
    }

    [TestMethod]
    public void Ctrl_B_carries_no_check_from_the_leftover_of_a_failed_clear()
    {
        if (OperatingSystem.IsWindows()) { Assert.Inconclusive("needs a folder that refuses a delete (Unix modes)"); return; }
        WriteChecks();
        var active = Path.Combine(_folder, BugReportCheck.FileName);
        string? Tag() => OwnerQaFiles.CheckForReport(active, DateTime.UtcNow);
        var session = new OwnerQaSession(_folder, "b");
        Assert.IsNull(session.SetCurrent("ARC-DEV-100#1"));
        // the step just reported: its answer is recent, so only the leftover rule keeps it off the next report
        Assert.IsNull(OwnerQaFiles.RecordReportFor(_folder, "ARC-DEV-100#1", "report-1", "", "b", DateTime.UtcNow));
        Assert.AreEqual("ARC-DEV-100#1", Tag());
        WithStuckTag(() =>
        {
            Assert.IsTrue(session.MoveOnAfterReport("ARC-DEV-100#1", out var problem));
            Assert.IsNotNull(problem);
            Assert.IsNull(Tag(), "while the file cannot be written");
        });
        Assert.AreEqual("ARC-DEV-100#1", File.ReadAllText(active).Trim());
        Assert.IsNull(Tag(), "the unchanged leftover, writable again");
        Assert.IsFalse(new OwnerQaSession(_folder, "b").CurrentPicked, "another session of the same run");

        // the page writes the file afterwards: tagged as before
        Assert.IsNull(OwnerQaFiles.WriteActive(_folder, "ARC-DEV-100#1"));
        Assert.AreEqual("ARC-DEV-100#1", Tag());
    }

    [TestMethod]
    public void A_file_that_cannot_be_written_is_not_a_pick_for_a_new_run()
    {
        if (OperatingSystem.IsWindows()) { Assert.Inconclusive("needs Unix modes"); return; }
        WriteChecks();
        var active = Path.Combine(_folder, BugReportCheck.FileName);
        File.WriteAllText(active, "ARC-DEV-100#1\n");   // as an earlier run left it: this run never tried to clear it
        var mode = File.GetUnixFileMode(active);
        try
        {
            File.SetUnixFileMode(active, UnixFileMode.UserRead);
            Assert.IsNull(OwnerQaFiles.CheckForReport(active, DateTime.UtcNow));
        }
        finally { File.SetUnixFileMode(active, mode); }
        OwnerQaSession session = null!;
        WithStuckTag(() =>
        {
            session = new OwnerQaSession(_folder, "b");
            Assert.IsFalse(session.CurrentPicked);
            Assert.IsNull(OwnerQaFiles.CheckForReport(active, DateTime.UtcNow));
        });
    }

    [TestMethod]
    public void A_file_the_folder_will_not_delete_is_emptied_and_tags_nothing_in_any_run()
    {
        if (OperatingSystem.IsWindows()) { Assert.Inconclusive("needs a folder that refuses a delete (Unix modes)"); return; }
        WriteChecks();
        var active = Path.Combine(_folder, BugReportCheck.FileName);
        var session = new OwnerQaSession(_folder, "b");
        Assert.IsNull(session.SetCurrent("ARC-DEV-100#1"));
        Assert.IsNull(OwnerQaFiles.RecordReportFor(_folder, "ARC-DEV-100#1", "report-1", "", "b", DateTime.UtcNow));
        var mode = File.GetUnixFileMode(_folder);
        try
        {
            File.SetUnixFileMode(_folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            Assert.IsTrue(session.MoveOnAfterReport("ARC-DEV-100#1", out var problem));
            Assert.IsNull(problem);
        }
        finally { File.SetUnixFileMode(_folder, mode); }
        Assert.IsNull(session.TagProblem);
        Assert.AreEqual(0, new FileInfo(active).Length);
        Assert.IsNull(OwnerQaFiles.CheckForReport(active, DateTime.UtcNow));
        Assert.IsFalse(new OwnerQaSession(_folder, "b").CurrentPicked);
    }

    [TestMethod]
    public void An_emptied_file_ends_the_pick()
    {
        WriteChecks();
        var session = new OwnerQaSession(_folder, "b");
        Assert.IsNull(session.SetCurrent("ARC-DEV-100#1"));
        File.WriteAllText(Path.Combine(_folder, BugReportCheck.FileName), "");
        Assert.IsTrue(session.FollowActive());
        Assert.IsFalse(session.CurrentPicked);
    }

    /// <summary>Runs <paramref name="act"/> while the active file can be neither removed nor written, then restores both modes.</summary>
    private void WithStuckTag(Action act)
    {
        if (OperatingSystem.IsWindows()) return;
        var active = Path.Combine(_folder, BugReportCheck.FileName);
        var folderMode = File.GetUnixFileMode(_folder);
        var fileMode = File.GetUnixFileMode(active);
        try
        {
            File.SetUnixFileMode(active, UnixFileMode.UserRead);
            File.SetUnixFileMode(_folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            act();
        }
        finally
        {
            File.SetUnixFileMode(_folder, folderMode);
            File.SetUnixFileMode(active, fileMode);
        }
    }

    [TestMethod]
    public void A_pick_that_cannot_be_written_is_not_shown_as_tagged()
    {
        WriteChecks();
        var active = Path.Combine(_folder, BugReportCheck.FileName);
        var session = new OwnerQaSession(_folder, "b");
        Directory.CreateDirectory(active);   // a folder where the file goes: the write fails
        Assert.IsNotNull(session.SetCurrent("ARC-DEV-100#1"));
        Assert.IsFalse(session.CurrentPicked);
        Directory.Delete(active);
        Assert.IsNull(session.SetCurrent("ARC-DEV-100#1"));
        Assert.IsTrue(session.CurrentPicked);
    }

    [TestMethod]
    public void An_answered_step_left_in_the_file_is_cleared_when_the_session_offers_another()
    {
        WriteChecks();
        var active = Path.Combine(_folder, BugReportCheck.FileName);
        OwnerQaFiles.WriteActive(_folder, "ARC-DEV-100#2");   // `same` in the list
        var session = new OwnerQaSession(_folder, "b");
        Assert.AreEqual("ARC-DEV-100#1", session.CurrentId);
        Assert.IsFalse(session.CurrentPicked);
        Assert.IsFalse(File.Exists(active));
    }

    [TestMethod]
    public void An_append_waits_for_the_pages_lock_and_gives_up_with_a_message()
    {
        using (new FileStream(Path.Combine(_folder, ".lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            var problem = OwnerQaFiles.AppendResult(_folder, "ARC-DEV-100#1", "same", "", null, "b", Now);
            StringAssert.Contains(problem, "busy");
            Assert.IsFalse(File.Exists(Path.Combine(_folder, OwnerQaFiles.ResultsFile)));
        }
        Assert.IsNull(OwnerQaFiles.AppendResult(_folder, "ARC-DEV-100#1", "same", "", null, "b", Now));
    }

    [TestMethod]
    public void A_nearer_qa_folder_that_is_not_the_owners_is_passed_over_not_taken()
    {
        // ARC-DEV-2236: the first `local/qa` going up used to win even when it had neither marker nor list.
        var root = Directory.CreateTempSubdirectory("arc-owner-qa-root-").FullName;
        try
        {
            var outer = Path.Combine(root, "local", "qa");
            var start = Path.Combine(root, "worktree", "artifacts");
            var inner = Path.Combine(root, "worktree", "local", "qa");
            Directory.CreateDirectory(outer); Directory.CreateDirectory(inner); Directory.CreateDirectory(start);
            string?[] starts = [start];
            Assert.IsNull(OwnerQaFiles.FindFolder(starts, false, null, null), "no marker anywhere: off");
            Assert.AreEqual(inner, OwnerQaFiles.FindFolder(starts, false, null, "1"), "flag on, no list anywhere: the nearest");
            File.WriteAllText(Path.Combine(outer, OwnerQaFiles.ChecksFile), "{}");
            Assert.AreEqual(outer, OwnerQaFiles.FindFolder(starts, false, null, "1"), "flag on: the one with the list beats a bare nearer one");
            File.WriteAllText(Path.Combine(outer, OwnerQaFiles.MarkerFile), "on");
            Assert.AreEqual(outer, OwnerQaFiles.FindFolder(starts, false, null, null), "the marker of the outer folder turns the overlay on, the bare inner folder is skipped");
            File.Delete(Path.Combine(outer, OwnerQaFiles.MarkerFile));
            Assert.IsNull(OwnerQaFiles.FindFolder(starts, false, null, null), "the marker removed: off again at the next read");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static OwnerQaKey Key(char name, bool pressed = true, bool ctrl = false, bool shift = false, bool echo = false, bool alt = false, bool meta = false) =>
        new(name, name == 'Q', name == 'E', pressed, echo, ctrl, shift, alt, meta);   // 'E' stands for Escape

    private static readonly Func<bool> On = () => true;
    private static readonly Func<bool> Off = () => false;

    [TestMethod]
    public void Ctrl_Q_opens_and_Ctrl_Shift_Q_toggles_only_for_the_exact_chord_and_only_when_available()
    {
        var router = new OwnerQaInputRouter();
        Assert.AreEqual(OwnerQaRoute.Open, router.Route(Key('Q', ctrl: true), false, On));
        Assert.AreEqual(OwnerQaRoute.TogglePlate, router.Route(Key('Q', ctrl: true, shift: true), false, On));
        Assert.AreEqual(OwnerQaRoute.PassThrough, router.Route(Key('Q', ctrl: true), false, Off), "the overlay is off: the key stays the game's");
        Assert.AreEqual(OwnerQaRoute.PassThrough, router.Route(Key('Q'), false, On), "Q alone");
        Assert.AreEqual(OwnerQaRoute.PassThrough, router.Route(Key('Q', ctrl: true, echo: true), false, On), "a held key repeats nothing");
        Assert.AreEqual(OwnerQaRoute.PassThrough, router.Route(Key('Q', ctrl: true, alt: true), false, On));
        Assert.AreEqual(OwnerQaRoute.PassThrough, router.Route(Key('Q', ctrl: true, meta: true), false, On));
        Assert.AreEqual(OwnerQaRoute.PassThrough, router.Route(Key('Q', pressed: false, ctrl: true), false, On), "a release opens nothing");
        Assert.AreEqual(OwnerQaRoute.PassThrough, router.Route(null, false, On), "a mouse or other event");
        var asked = 0;
        router.Route(Key('W', ctrl: true), false, () => { asked++; return true; });
        Assert.AreEqual(0, asked, "availability (a folder search) is asked only for the chord");
    }

    [TestMethod]
    public void An_open_overlay_owns_every_event_and_Escape_or_Ctrl_Q_closes_it()
    {
        var router = new OwnerQaInputRouter();
        Assert.AreEqual(OwnerQaRoute.Consumed, router.Route(Key('B', ctrl: true), true, On), "Ctrl+B over the overlay is not the game's");
        Assert.AreEqual(OwnerQaRoute.Consumed, router.Route(Key('W'), true, On));
        Assert.AreEqual(OwnerQaRoute.Consumed, router.Route(null, true, On), "a mouse event");
        Assert.AreEqual(OwnerQaRoute.Consumed, router.Route(Key('Q', ctrl: true, shift: true), true, On), "Ctrl+Shift+Q does not close it");
        Assert.AreEqual(OwnerQaRoute.Consumed, router.Route(Key('E', echo: true), true, On), "a held Escape closes nothing");
        Assert.AreEqual(OwnerQaRoute.Consumed, router.Route(Key('E', pressed: false), true, On), "a release closes nothing");
        Assert.AreEqual(OwnerQaRoute.Close, router.Route(Key('E'), true, On));
        router.Reset();
        Assert.AreEqual(OwnerQaRoute.Close, router.Route(Key('Q', ctrl: true), true, Off), "Ctrl+Q closes it even when the flag went off meanwhile");
    }

    [TestMethod]
    public void The_release_of_the_closing_key_is_swallowed_once_and_any_other_press_forgets_it()
    {
        var router = new OwnerQaInputRouter();
        Assert.AreEqual(OwnerQaRoute.Close, router.Route(Key('E'), true, On));
        Assert.AreEqual((int)'E', router.ClosingCode);
        Assert.AreEqual(OwnerQaRoute.PassThrough, router.Route(null, false, On), "a mouse event does not forget it");
        Assert.AreEqual(OwnerQaRoute.PassThrough, router.Route(Key('W', pressed: false), false, On), "the release of another key passes");
        Assert.AreEqual(OwnerQaRoute.Consumed, router.Route(Key('E', pressed: false), false, On), "the closing key's release is the overlay's");
        Assert.IsNull(router.ClosingCode);
        Assert.AreEqual(OwnerQaRoute.PassThrough, router.Route(Key('E', pressed: false), false, On), "only once");
        router.Route(Key('Q', ctrl: true), true, On);                       // closes with Ctrl+Q: its code is Q
        Assert.AreEqual(OwnerQaRoute.PassThrough, router.Route(Key('W'), false, Off), "a new press forgets the pending release ...");
        Assert.IsNull(router.ClosingCode);
        Assert.AreEqual(OwnerQaRoute.PassThrough, router.Route(Key('Q', pressed: false), false, On), "... so the old key's release is no longer swallowed");
    }
}
