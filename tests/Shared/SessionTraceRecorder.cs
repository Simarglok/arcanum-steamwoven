using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Arcanum.Session;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Tests.Shared;

/// <summary>
/// Writes how every session of a test run ended: its test, final revision, random draws and the hash of its snapshot
/// (ARC-DEV-5901, docs/workflow/session-trace.md). It runs only with the environment variable <see cref="Variable"/>, a folder that gets one file per
/// test process; `./arcanum session-trace` compares the files of two commits. A session is written when it is disposed, or at the end of the
/// run when its test never disposes it, so until then the recorder keeps it alive.
/// </summary>
internal sealed class SessionTraceRecorder : IGameSessionRecorder
{
    internal const string Variable = "ARCANUM_SESSION_TRACE";
    internal const string OutsideTests = "(outside a test)";

    /// <summary>Tests that check that nothing holds their session: the recorder does not hold it either, and writes that it was collected.</summary>
    private static readonly HashSet<string> NotHeld = new(StringComparer.Ordinal)
    {
        "Arcanum.World.Tests.AreaLedMapNpcBodiesTests.A_forgotten_set_holds_no_session",
    };

    private static SessionTraceRecorder? _running;

    private sealed record Entry(string Test, string Start, WeakReference<GameSessionOwner> Session, GameSessionOwner? Held);

    private readonly Lock _gate = new();
    private readonly List<Entry> _open = [];
    private readonly List<string> _lines = [];
    private readonly Func<string> _test;
    private int _opened;

    internal SessionTraceRecorder(Func<string> test) => _test = test;

    /// <summary>For the project's AssemblyInitialize.</summary>
    internal static void Start()
    {
        if (Environment.GetEnvironmentVariable(Variable) is not { Length: > 0 }) return;
        GameSessionTrace.Recorder = _running = new(CurrentTest);
    }

    /// <summary>For the project's AssemblyCleanup: writes the sessions still open and the file of this process.</summary>
    internal static void Finish(string project)
    {
        if (_running is not { } recorder) return;
        GameSessionTrace.Recorder = _running = null;
        var folder = Directory.CreateDirectory(Environment.GetEnvironmentVariable(Variable)!);
        File.WriteAllLines(Path.Combine(folder.FullName, $"{project}-{Environment.ProcessId}-{Guid.NewGuid():N}.tsv"), recorder.End());
    }

    public void Opened(GameSessionOwner session, bool restored)
    {
        var test = _test();
        lock (_gate)
        {
            _opened++;
            _open.Add(new(test, restored ? "restored" : "created", new(session), NotHeld.Contains(test) ? null : session));
        }
    }

    public void Closing(GameSessionOwner session)
    {
        lock (_gate)
        {
            // From the end: the session just opened is the one most often closed.
            var index = _open.FindLastIndex(e => e.Session.TryGetTarget(out var open) && ReferenceEquals(open, session));
            if (index < 0) return; // opened before the recorder started
            var entry = _open[index];
            _open.RemoveAt(index);
            _lines.Add(Line(entry, session));
        }
    }

    /// <summary>The lines in order, then the counts of opened and written sessions.</summary>
    internal IReadOnlyList<string> End()
    {
        lock (_gate)
        {
            foreach (var entry in _open) _lines.Add(Line(entry, entry.Session.TryGetTarget(out var session) ? session : null));
            _open.Clear();
            _lines.Sort(StringComparer.Ordinal);
            return [.. _lines, string.Create(CultureInfo.InvariantCulture, $"end\t{_opened}\t{_lines.Count}")];
        }
    }

    private static string Line(Entry entry, GameSessionOwner? session) => $"session\t{entry.Test}\t{entry.Start}\t{Outcome(session)}";

    // Revision, draws, hash. A session that cannot be captured or encoded has the failure in place of the hash.
    private static string Outcome(GameSessionOwner? session)
    {
        if (session is null) return "-\t-\tcollected";
        GameSessionSnapshot? snapshot = null;
        string state;
        try
        {
            snapshot = session.Capture();
            state = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(WithoutIdentity(snapshot))));
        }
        catch (Exception error)
        {
            state = $"{(snapshot is null ? "capture" : "encode")} failed: {error.GetType().Name}";
        }
        return string.Create(CultureInfo.InvariantCulture, $"{snapshot?.Revision.ToString(CultureInfo.InvariantCulture) ?? "-"}\t{snapshot?.Random.Draws.ToString(CultureInfo.InvariantCulture) ?? "-"}\t{state}");
    }

    // Tests make up the world and module of their sessions anew in every run.
    private static string WithoutIdentity(GameSessionSnapshot snapshot) => GameSessionSnapshotCodec.Encode(snapshot)
        .Replace(snapshot.Identity.World.Value.ToString("D"), "world", StringComparison.Ordinal)
        .Replace(snapshot.Identity.Module.Value.ToString("D"), "module", StringComparison.Ordinal);

#pragma warning disable MSTESTEXP // TestContext.Current is marked as an experiment; a hook before every test would be the other way
    private static string CurrentTest() => TestContext.Current is { TestName: { Length: > 0 } name } context
        ? OneLine(context.TestDisplayName is { Length: > 0 } shown && shown != name ? $"{context.FullyQualifiedTestClassName}.{name} {shown}" : $"{context.FullyQualifiedTestClassName}.{name}")
        : OutsideTests;
#pragma warning restore MSTESTEXP

    private static string OneLine(string text) => text.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
}
