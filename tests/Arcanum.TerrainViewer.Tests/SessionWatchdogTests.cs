using System.Text.Json;
using Arcanum.TerrainViewer.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-DEV-4315: the game's whole-session watchdog counters judge the same synthetic sessions as <c>tools/local_dev/log_watchdog.py</c>
/// (the vectors file both read), and a report taken late names a hit whose lines left the 120 s log window.</summary>
[TestClass]
public sealed class SessionWatchdogTests
{
    private static readonly DateTime Start = new(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);
    private const string Obj = "oid:a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1";

    private static string Repo()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "tools", "local_dev", "log_watchdog_vectors.json"))) directory = directory.Parent;
        return directory?.FullName ?? throw new AssertFailedException("repository root not found");
    }

    private static string Destroyed(string obj = Obj) => $"ARC-SCRIPT-2514 object-destroyed object={obj} runs-ended=False spell-runs-told=True";
    private static string Heartbeat(string npc = Obj) => $"ARC-WORLD-114 heartbeat npc={npc} point=19 script=2749 outcome=RunDefault states=Destroy:{npc}";

    [TestMethod]
    public void The_game_and_the_python_watchdog_judge_the_shared_sessions_alike()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(Repo(), "tools", "local_dev", "log_watchdog_vectors.json")));
        var sessions = document.RootElement.GetProperty("sessions").EnumerateArray().ToArray();
        Assert.IsTrue(sessions.Length >= 8);
        foreach (var session in sessions)
        {
            var watchdog = new SessionWatchdog();
            var at = Start;
            foreach (var line in session.GetProperty("lines").EnumerateArray()) watchdog.Feed(line.GetString()!, at = at.AddMilliseconds(10));
            var got = watchdog.Snapshot().Entries.Select(e => (e.Rule, e.Severity, e.Count)).Distinct().OrderBy(t => t.Rule).ThenBy(t => t.Count).ToArray();
            var expected = session.GetProperty("expect").EnumerateArray().Select(e => (e.GetProperty("rule").GetString()!, e.GetProperty("severity").GetString()!,
                e.GetProperty("count").GetInt64())).OrderBy(t => t.Item1).ThenBy(t => t.Item3).ToArray();
            CollectionAssert.AreEqual(expected, got, session.GetProperty("name").GetString());
        }
    }

    [TestMethod]
    public void The_embedded_rules_are_the_python_rules_file_and_every_rule_has_a_counter()
    {
        var embedded = WatchdogRules.Embedded();
        var onDisk = WatchdogRules.Parse(File.ReadAllText(Path.Combine(Repo(), "tools", "local_dev", "log_watchdog_rules.json")));
        CollectionAssert.AreEqual(onDisk.Rules.ToArray(), embedded.Rules.ToArray());
        var watchdog = new SessionWatchdog(embedded);
        Assert.AreEqual(0, watchdog.Snapshot().Entries.Count, "Snapshot throws for a rule without a counter");
    }

    [TestMethod]
    public void A_report_taken_late_names_a_hit_whose_lines_left_the_log_window()
    {
        var now = Start;
        var watchdog = new SessionWatchdog();
        var log = new BugReportLog(monotonicMilliseconds: () => (long)(now - Start).TotalMilliseconds, utcNow: () => now, watchdog: watchdog);
        log.Add(BugReportLineKind.Log, Destroyed());
        foreach (var _ in Enumerable.Range(0, 5)) { now = now.AddSeconds(1); log.Add(BugReportLineKind.Log, Heartbeat()); }
        now = now.AddMinutes(30); // the hit's lines are long out of the 120 s window
        log.Add(BugReportLineKind.Log, "ARC-WORLD-011 quick-save {}");
        Assert.AreEqual(1, log.Recent().Count);
        var snapshot = watchdog.Snapshot();
        Assert.AreEqual(7, snapshot.LinesRead);
        var hit = snapshot.Entries.Single(e => e.Rule == "heartbeat-after-destroy");
        Assert.AreEqual(5, hit.Count);
        Assert.AreEqual(Start.AddSeconds(1), hit.FirstUtc);
        Assert.AreEqual(Start.AddSeconds(5), hit.LastUtc);
        var content = new BugReportContent("", new("b", "r", "m", "h", "c", []), log.Recent(), 0, now, now, null, null, null, null, Watchdog: snapshot);
        var report = BugReportWriter.Markdown(content, null, ["report.md"], [], null);
        StringAssert.Contains(report, "## Log watchdog (whole session)");
        StringAssert.Contains(report, "| heartbeat-after-destroy | fail | 5 | heartbeat of oid:a1a1a1a1a1a1a1a1a1a1... ran 5 times after its object-destroyed line | 2026-12-09T10:00:01.000Z | 2026-12-09T10:00:05.000Z |");
    }

    [TestMethod]
    public void A_clean_session_says_so_and_a_report_without_counters_has_no_section()
    {
        var clean = new SessionWatchdog();
        clean.Feed("ARC-WORLD-011 quick-save {}", Start);
        var content = new BugReportContent("", new("b", "r", "m", "h", "c", []), [], 0, Start, Start, null, null, null, null, Watchdog: clean.Snapshot());
        StringAssert.Contains(BugReportWriter.Markdown(content, null, ["report.md"], [], null), "over all 1 log lines since the game started");
        StringAssert.Contains(BugReportWriter.Markdown(content, null, ["report.md"], [], null), "No hit.");
        Assert.IsFalse(BugReportWriter.Markdown(content with { Watchdog = null }, null, ["report.md"], [], null).Contains("Log watchdog", StringComparison.Ordinal));
    }

    [TestMethod]
    public void A_process_start_resets_the_memory_and_the_tables_are_bounded()
    {
        var watchdog = new SessionWatchdog();
        watchdog.Feed(Destroyed(), Start);
        watchdog.Feed("ARC-DEV-047 build x", Start);
        watchdog.Feed(Heartbeat(), Start); watchdog.Feed(Heartbeat(), Start);
        Assert.AreEqual(0, watchdog.Snapshot().Entries.Count);
        foreach (var i in Enumerable.Range(0, SessionWatchdog.MaxKeys + 50)) watchdog.Feed(Destroyed($"oid:{i}"), Start);
        var snapshot = watchdog.Snapshot();
        Assert.IsTrue(snapshot.Overflow > 0);
    }
}
