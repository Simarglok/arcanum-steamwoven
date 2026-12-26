using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Arcanum.Presentation;

/// <summary>One whole-session watchdog finding: the rule, its severity, how often the pattern occurred, what it was about and when it
/// was first and last seen.</summary>
public sealed record WatchdogEntry(string Rule, string Severity, long Count, string Subject, DateTime FirstUtc, DateTime LastUtc);

/// <summary>What the counters hold at one moment: the findings (rules in file order), the lines read since the game started and the
/// objects or reasons that did not fit the bounded tables.</summary>
public sealed record WatchdogSnapshot(IReadOnlyList<WatchdogEntry> Entries, long LinesRead, long Overflow);

/// <summary>ARC-DEV-4315: the log watchdog's line patterns, thresholds and severities, read from <c>log_watchdog_rules.json</c> (embedded
/// from <c>tools/local_dev/</c>), the same file <c>log_watchdog.py</c> reads: one source for the game and the triage command.</summary>
public sealed class WatchdogRules
{
    public const string ResourceName = "log_watchdog_rules.json";

    public sealed record Pattern(Regex Regex, IReadOnlyList<string> Contains)
    {
        /// <summary>The cheap prefilter: a line that holds none of the literals cannot match the regex.</summary>
        public Match? Match(string line)
        {
            foreach (var literal in Contains)
                if (line.Contains(literal, StringComparison.Ordinal)) { var m = Regex.Match(line); return m.Success ? m : null; }
            return null;
        }
    }

    public sealed record Rule(string Name, string Severity, int Threshold, string Doc);

    public IReadOnlyDictionary<string, Pattern> Patterns { get; }
    public IReadOnlyList<Rule> Rules { get; }
    public IReadOnlyList<string> DestructiveChanges { get; }
    public int MaxWidth { get; }

    private WatchdogRules(JsonElement root)
    {
        MaxWidth = root.GetProperty("maxWidth").GetInt32();
        DestructiveChanges = root.GetProperty("destructiveChanges").EnumerateArray().Select(e => e.GetString()!).ToArray();
        Patterns = root.GetProperty("patterns").EnumerateObject().ToDictionary(p => p.Name, p => new Pattern(
            new Regex(p.Value.GetProperty("regex").GetString()!, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50)),
            p.Value.GetProperty("contains").EnumerateArray().Select(e => e.GetString()!).ToArray()));
        Rules = root.GetProperty("rules").EnumerateArray().Select(r => new Rule(r.GetProperty("name").GetString()!, r.GetProperty("severity").GetString()!,
            r.GetProperty("threshold").GetInt32(), r.GetProperty("doc").GetString()!)).ToArray();
    }

    public static WatchdogRules Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return new WatchdogRules(document.RootElement);
    }

    /// <summary>The rules file embedded in this assembly.</summary>
    public static WatchdogRules Embedded()
    {
        using var stream = typeof(WatchdogRules).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException("The log watchdog's rules file is not embedded.");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    public Rule RuleNamed(string name) => Rules.First(r => r.Name == name);
}

/// <summary>
/// ARC-DEV-4315: the log watchdog's rules (see <c>tools/local_dev/log_watchdog.py</c>) as counters over the whole session. Every line the
/// bug report's log takes is fed here as well, so a report taken late names a pattern whose lines left the 120 s window long ago. It keeps
/// counts, the first and last time and a short subject per key, never the lines; the tables are bounded (<see cref="MaxKeys"/>), what does
/// not fit is counted in <see cref="WatchdogSnapshot.Overflow"/>. A line is matched only after a literal prefilter, so an ordinary line costs
/// a few substring searches. Thread-safe. The pattern memory is reset, like the Python rules, at a process start or a built AI host line (a
/// save load is not one: an object destroyed before a load and alive after it is a known limit).
/// </summary>
public sealed class SessionWatchdog
{
    public const int MaxKeys = 4096;

    private sealed class Tally
    {
        public long Count;
        public DateTime First, Last;
        public string Subject = "";
        public void Add(DateTime at) { if (Count++ == 0) First = at; Last = at; }
    }

    private readonly object _gate = new();
    private readonly WatchdogRules _rules;
    private readonly HashSet<string> _destroyedObjects = new();
    private readonly Dictionary<string, Tally> _afterDestroy = new();
    private readonly Dictionary<(string What, string Asker, string Obj), Tally> _repeatedDestroy = new();
    private readonly Dictionary<(string Reason, string Script), Tally> _refused = new();
    private readonly Dictionary<(string Hook, string Caller, string Error, string At), Tally> _hostErrors = new();
    private readonly Tally _dialog = new();
    private long _lines, _overflow;

    public SessionWatchdog(WatchdogRules? rules = null) => _rules = rules ?? WatchdogRules.Embedded();

    /// <summary>The process's counters, fed by <see cref="BugReportLog.Process"/>; null when the rules file could not be read (the report then has no
    /// section, and the log buffer and Ctrl+B work as before).</summary>
    public static SessionWatchdog? Process { get; } = TryCreate();

    private static SessionWatchdog? TryCreate()
    {
        try { return new SessionWatchdog(); }
        catch (Exception e) when (e is InvalidOperationException or JsonException or KeyNotFoundException or ArgumentException) { return null; }
    }

    private Tally? Slot<TKey>(Dictionary<TKey, Tally> table, TKey key) where TKey : notnull
    {
        if (table.TryGetValue(key, out var tally)) return tally;
        if (table.Count >= MaxKeys) { _overflow++; return null; }
        return table[key] = new Tally();
    }

    private string Short(string text) => text.Length <= _rules.MaxWidth ? text : text[..(_rules.MaxWidth - 3)] + "...";

    /// <summary>Reads one line (as the viewer wrote it, with or without a report's stamp) at <paramref name="atUtc"/>.</summary>
    public void Feed(string line, DateTime atUtc)
    {
        ArgumentNullException.ThrowIfNull(line);
        var p = _rules.Patterns;
        Match? start = null, destroyed = null, beat = null, refused = null, opened = null, hostError = null;
        try
        {
            // A host error's message is free text and may quote another line: such a line counts for its own rule only.
            hostError = p["hostError"].Match(line);
            if (hostError is null)
            {
                start = p["processStart"].Match(line);
                if (start is null)
                {
                    destroyed = p["destroyed"].Match(line);
                    if (destroyed is null) beat = p["heartbeat"].Match(line);
                }
                refused = p["refusedTalk"].Match(line);
                opened = p["conversationOpened"].Match(line);
            }
        }
        catch (RegexMatchTimeoutException) { lock (_gate) { _lines++; _overflow++; } return; } // a line that cannot be read is counted as not fitting
        lock (_gate)
        {
            _lines++;
            if (start is not null) { _destroyedObjects.Clear(); _afterDestroy.Clear(); _repeatedDestroy.Clear(); }
            if (destroyed is not null)
            {
                var obj = destroyed.Groups[1].Value;
                if (_destroyedObjects.Contains(obj) || _destroyedObjects.Count < MaxKeys) _destroyedObjects.Add(obj); else _overflow++;
                Slot(_repeatedDestroy, ("object-destroyed", "", obj))?.Add(atUtc);
            }
            else if (beat is not null)
            {
                var npc = beat.Groups[1].Value;
                if (_destroyedObjects.Contains(npc)) Slot(_afterDestroy, npc)?.Add(atUtc);
                foreach (var state in beat.Groups[4].Value.Split(','))
                {
                    var colon = state.IndexOf(':', StringComparison.Ordinal);
                    if (colon <= 0 || colon == state.Length - 1) continue;
                    var change = state[..colon];
                    if (_rules.DestructiveChanges.Contains(change)) Slot(_repeatedDestroy, (change, npc, state[(colon + 1)..]))?.Add(atUtc);
                }
            }
            if (refused is not null)
            {
                var tally = Slot(_refused, (refused.Groups[1].Value, refused.Groups[2].Success ? refused.Groups[2].Value : "-"));
                tally?.Add(atUtc);
            }
            if (hostError is not null) Slot(_hostErrors, (hostError.Groups[1].Value, hostError.Groups[2].Value, hostError.Groups[3].Value, hostError.Groups[4].Value))?.Add(atUtc);
            if (opened is not null && opened.Groups[1].Value == "Started" && opened.Groups[3].Value is "Ended" or "Failed")
            {
                if (_dialog.Count == 0) _dialog.Subject = $"dialog window opened with phase {opened.Groups[3].Value} ({Short(opened.Groups[2].Value)})";
                _dialog.Add(atUtc);
            }
        }
    }

    /// <summary>The findings so far: every table's keys at or over their rule's threshold, in the rules' order.</summary>
    public WatchdogSnapshot Snapshot()
    {
        lock (_gate)
        {
            var entries = new List<WatchdogEntry>();
            string Id(string text) => text.Length <= 24 ? text + "..." : text[..24] + "...";
            foreach (var rule in _rules.Rules)
            {
                switch (rule.Name)
                {
                    case "heartbeat-after-destroy":
                        entries.AddRange(_afterDestroy.Where(kv => kv.Value.Count >= rule.Threshold).Select(kv => new WatchdogEntry(rule.Name, rule.Severity,
                            kv.Value.Count, $"heartbeat of {Id(kv.Key)} ran {kv.Value.Count} times after its object-destroyed line", kv.Value.First, kv.Value.Last)));
                        break;
                    case "repeated-destroy":
                        entries.AddRange(_repeatedDestroy.Where(kv => kv.Value.Count >= rule.Threshold).Select(kv => new WatchdogEntry(rule.Name, rule.Severity,
                            kv.Value.Count, $"{kv.Key.What} asked {kv.Value.Count} times for {Id(kv.Key.Obj)}" + (kv.Key.Asker.Length > 0 ? $" by {Id(kv.Key.Asker)}" : ""),
                            kv.Value.First, kv.Value.Last)));
                        break;
                    case "repeated-refused-talk":
                        entries.AddRange(_refused.Where(kv => kv.Value.Count >= rule.Threshold).Select(kv => new WatchdogEntry(rule.Name, rule.Severity,
                            kv.Value.Count, $"dialog start refused {kv.Value.Count} times ({Short(kv.Key.Reason)}) for script {kv.Key.Script}", kv.Value.First, kv.Value.Last)));
                        break;
                    case "dialog-without-node":
                        if (_dialog.Count >= rule.Threshold)
                            entries.Add(new WatchdogEntry(rule.Name, rule.Severity, _dialog.Count, _dialog.Subject, _dialog.First, _dialog.Last));
                        break;
                    case "swallowed-host-error":
                        entries.AddRange(_hostErrors.Where(kv => kv.Value.Count >= rule.Threshold).Select(kv => new WatchdogEntry(rule.Name, rule.Severity, kv.Value.Count,
                            Short($"{kv.Key.Error} at {kv.Key.At} caught {kv.Value.Count} times (hook {kv.Key.Hook} in {kv.Key.Caller})"), kv.Value.First, kv.Value.Last)));
                        break;
                    default: throw new InvalidOperationException($"The watchdog rule '{rule.Name}' has no counter.");
                }
            }
            return new WatchdogSnapshot(entries, _lines, _overflow);
        }
    }

    /// <summary>The section of report.md: a heading <c>log_watchdog.py</c> looks for, the totals and one table row per finding.</summary>
    public static string MarkdownSection(WatchdogSnapshot snapshot, Func<string, string> cell)
    {
        var builder = new System.Text.StringBuilder();
        builder.Append("\n## Log watchdog (whole session)\n\n")
            .Append(string.Create(CultureInfo.InvariantCulture, $"The log watchdog's rules (`tools/local_dev/log_watchdog.py`) counted over all {snapshot.LinesRead} log lines since the game started, not only the last window of `log.txt`"));
        builder.Append(snapshot.Overflow > 0 ? string.Create(CultureInfo.InvariantCulture, $" ({snapshot.Overflow} keys did not fit the bounded tables)") : "").Append(". ");
        if (snapshot.Entries.Count == 0) return builder.Append("No hit.\n").ToString();
        builder.Append(string.Create(CultureInfo.InvariantCulture, $"{snapshot.Entries.Count} hit(s); `./arcanum watchdog` reads this table.\n\n"))
            .Append("| Rule | Severity | Count | Subject | First (UTC) | Last (UTC) |\n| --- | --- | ---: | --- | --- | --- |\n");
        foreach (var e in snapshot.Entries)
            builder.Append("| ").Append(cell(e.Rule)).Append(" | ").Append(cell(e.Severity)).Append(" | ").Append(e.Count.ToString(CultureInfo.InvariantCulture)).Append(" | ")
                .Append(cell(e.Subject)).Append(" | ").Append(e.FirstUtc.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture)).Append(" | ")
                .Append(e.LastUtc.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture)).Append(" |\n");
        return builder.ToString();
    }
}
