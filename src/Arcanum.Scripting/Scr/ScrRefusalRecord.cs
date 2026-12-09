using Arcanum.Data.Scripts;

namespace Arcanum.Scripting.Scr;

/// <summary>What a run-time record entry is (ARC-SCRIPT-3555).</summary>
public enum ScrRecordKind
{
    /// <summary>ARC-SCRIPT-3527: a line failed alone (a command outside the host's admission set, a case the interpreter does not model, or, ARC-SCRIPT-4058,
    /// a question the host left unanswered).</summary>
    LineFailed,
    /// <summary>The run finished, but the host could not apply its effects, and says why.</summary>
    EffectsRejected,
}

/// <summary>One distinct refusal of the run-time record: script, line, point, command, host and the reason.</summary>
/// <param name="Count">How often the same entry happened.</param>
public sealed record ScrRefusalEntry(ScrRecordKind Kind, int Script, int? Line, int? Point, string? Command, string Host, string Reason, int Count)
{
    /// <summary>One log line: <c>ARC-SCRIPT-3555 refusal kind=… script=… line=… point=… command=… host=… reason=…</c>.</summary>
    public string Format() =>
        $"ARC-SCRIPT-3555 refusal kind={Kind} script={Script} line={Line?.ToString() ?? "-"} point={Point?.ToString() ?? "-"} command={Command ?? "-"} host={Host} reason={Reason}";
}

/// <summary>
/// The one run-time record of script refusals (ARC-SCRIPT-3555, epic #3523): every failed line, every
/// host rejection of a run's effects, once per distinct entry with a count.
/// The record is bounded (<see cref="MaxEntries"/>); an entry past the bound only counts in <see cref="Dropped"/>.
/// The dispatcher writes the failed lines itself; a host names itself with <see cref="ForHost"/> around its calls and notes a
/// rejection with <see cref="RejectEffects"/>. Thread-safe.
/// </summary>
public sealed class ScrRefusalRecord
{
    /// <summary>Distinct entries kept.</summary>
    public const int MaxEntries = 512;
    /// <summary>The label of a dispatch no host named.</summary>
    public const string UnnamedHost = "unnamed";

    /// <summary>The process-wide record the viewer prints and the Ctrl+B report reads.</summary>
    public static ScrRefusalRecord Shared { get; } = new();

    [ThreadStatic] private static string? _host;

    private readonly object _gate = new();
    private readonly List<ScrRefusalEntry> _entries = [];
    private readonly Dictionary<(ScrRecordKind, int, int?, int?, string?, string, string), int> _index = [];
    private int _dropped;
    /// <summary>The longest reason kept (ARC-SCRIPT-4217); the Ctrl+B report's cell takes as much.</summary>
    public const int MaxReasonChars = 1_000;
    // ARC-SCRIPT-4217: an object's entity id (a hash) does not make an entry of its own either.
    private static readonly System.Text.RegularExpressions.Regex EntityIds = new("oid:[0-9a-f]{16,}", System.Text.RegularExpressions.RegexOptions.Compiled);
    private static readonly System.Text.RegularExpressions.Regex Digits = new("[0-9]+", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>Raised once for each new entry (not for a repeat), on the thread that noted it.</summary>
    public event Action<ScrRefusalEntry>? Added;

    /// <summary>The host label of the dispatches this thread runs now.</summary>
    public static string CurrentHost => _host ?? UnnamedHost;

    /// <summary>Names the host for the dispatches the calling thread runs until the scope is disposed (an inner scope wins).</summary>
    public static IDisposable ForHost(string host)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(host);
        var before = _host;
        _host = host;
        return new Scope(before);
    }

    private sealed class Scope(string? before) : IDisposable
    {
        private bool _done;
        public void Dispose() { if (_done) return; _done = true; _host = before; }
    }

    /// <summary>Notes the failed lines of a dispatcher run; the first entry that is new, if any.</summary>
    public ScrRefusalEntry? NoteRun(ScrRunResult result, int point)
    {
        ArgumentNullException.ThrowIfNull(result);
        ScrRefusalEntry? first = null;
        foreach (var failure in result.LineFailures)
        {
            var added = Note(ScrRecordKind.LineFailed, failure.Script, failure.Line, point, failure.Command, failure.Refusal.Code.ToString());
            first ??= added;
        }
        return first;
    }

    /// <summary>Notes that a host could not apply the effects of a finished run, with the reason it knows and, when it knows which request it
    /// refused, the line that made it (ARC-SCRIPT-4217; <paramref name="script"/> is then that line's script).</summary>
    public ScrRefusalEntry? RejectEffects(int script, int? point, string host, string reason, ScrRequestOrigin? origin = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(host);
        return Note(ScrRecordKind.EffectsRejected, origin?.Script ?? script, origin?.Line, point, origin?.Command, reason, host);
    }

    private ScrRefusalEntry? Note(ScrRecordKind kind, int script, int? line, int? point, string? command, string reason, string? host = null)
    {
        host ??= CurrentHost;
        reason = reason.Length > MaxReasonChars ? reason[..MaxReasonChars] : reason;
        ScrRefusalEntry? added = null;
        lock (_gate)
        {
            // Entity ids and digit runs of the reason (object ids, counts) do not make an entry of their own: the first wording is kept.
            var key = (kind, script, line, point, command, host, Digits.Replace(EntityIds.Replace(reason, "oid:#"), "#"));
            if (_index.TryGetValue(key, out var at))
            {
                _entries[at] = _entries[at] with { Count = _entries[at].Count + 1 };
                return null;
            }
            if (_entries.Count >= MaxEntries) { _dropped++; return null; }
            added = new ScrRefusalEntry(kind, script, line, point, command, host, reason, 1);
            _index[key] = _entries.Count;
            _entries.Add(added);
        }
        Added?.Invoke(added);
        return added;
    }

    /// <summary>A copy of the entries in the order they first happened.</summary>
    public IReadOnlyList<ScrRefusalEntry> Entries() { lock (_gate) return _entries.ToArray(); }

    /// <summary>Entries that did not fit under <see cref="MaxEntries"/>.</summary>
    public int Dropped { get { lock (_gate) return _dropped; } }

    /// <summary>Empties the record (a test, or a new game).</summary>
    public void Clear() { lock (_gate) { _entries.Clear(); _index.Clear(); _dropped = 0; } }
}
