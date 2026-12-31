using System.Security.Cryptography;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Fixes;

namespace Arcanum.Data.Scripts;

public enum ScriptContentStatus
{
    Read,
    /// <summary>The original has no name for the number (<see cref="ScriptNameIndex.Find"/>).</summary>
    NoName,
    /// <summary>The number has a name, but no source holds the derived DLG file.</summary>
    NotFound,
    /// <summary>The winning copy could not be read within the stack's limits.</summary>
    Unreadable,
    /// <summary>The bytes are not a script (<see cref="ScrProgram.Read"/>) or a dialog (<see cref="DlgReader"/>).</summary>
    Invalid,
    /// <summary>The winning copy's bytes differ from the first read of the same path through this object.</summary>
    Changed,
    /// <summary>ARC-SCRIPT-012: the DLG holds no record the original keeps (0x412E10 then refuses the
    /// file, so the game shows nothing from it).</summary>
    Empty,
}

/// <summary>A script read: the program when <see cref="Status"/> is <see cref="ScriptContentStatus.Read"/>.
/// <see cref="Detail"/> names a status or a virtual path, never an absolute path or payload bytes.</summary>
public sealed record ScriptRead(ScriptContentStatus Status, ScriptName? Name, ScrProgram? Program, string Detail);

/// <summary>A dialog read: the document when <see cref="Status"/> is <see cref="ScriptContentStatus.Read"/>, and the data
/// fixes (ARC-DATA-022) that matched the file, applied or refused.</summary>
public sealed record DialogRead(ScriptContentStatus Status, ScriptName? Name, DlgDocument? Document, string Detail)
{
    public IReadOnlyList<DlgFixAttempt> Fixes { get; init; } = Array.Empty<DlgFixAttempt>();
}

/// <summary>The opened content or why the stack could not be opened; <see cref="Detail"/> is the stack's own detail,
/// which names the failing source path.</summary>
public sealed record ScriptContentOpenResult(ContentStackStatus Status, ScriptContent? Content, string? Detail = null);

/// <summary>What a <see cref="ScriptContent"/> has done so far: files read from the stack (each also hashed), their bytes, and scripts parsed.</summary>
public readonly record struct ScriptContentCost(long Reads, long Bytes, long ScriptsParsed);

/// <summary>
/// Script and dialog files by script number for any map (ARC-SCRIPT-011, docs/scripting/script-content.md): the
/// <see cref="ScriptNameIndex"/> picks the name, the content stack's winning copy of that path is read, as the original
/// opens it. The first bytes read for a path are remembered by SHA-256, and a later read that differs is
/// <see cref="ScriptContentStatus.Changed"/>, so one object never mixes two versions of a file. A script is parsed once and its immutable
/// program shared (the original keeps loaded scripts in a cache too, 0x44C390); each call compares the file's stamp (size, times, identity)
/// and reads the bytes again only when it moved. A dialog is read at each call.
/// Dialogs are read as the original reads them (<see cref="DlgReadMode.Original"/>, ARC-SCRIPT-012) unless the caller
/// passes other reader options. Thread-safe for reads.
/// </summary>
public sealed class ScriptContent : IDisposable
{
    private readonly ContentStack _stack;
    private readonly bool _ownsStack;
    private readonly ScrReaderOptions _scripts;
    private readonly DlgReaderOptions _dialogs;
    /// <summary>A file written this shortly before it was read may be written again without a new time (coarse file system clocks), so its stamp is not trusted.</summary>
    private static readonly TimeSpan Settled = TimeSpan.FromSeconds(3);
    private readonly Dictionary<string, SeenFile> _seen = new(StringComparer.Ordinal);
    private readonly object _gate = new();
    private int _changed;
    private long _reads, _bytes, _parsed;

    private readonly DlgDataFixCatalogue _fixes;

    /// <summary>A path read before: the digest of its first bytes, the stamp of the file while it held them (null: compare the bytes), and the script parsed from them. Guarded by <see cref="_gate"/>.</summary>
    private sealed class SeenFile(byte[] digest)
    {
        public byte[] Digest { get; } = digest;
        public FileStamp? Stamp;
        public ScriptRead? Script;
    }

    private ScriptContent(ContentStack stack, bool ownsStack, ScrReaderOptions? scripts, DlgReaderOptions? dialogs, DlgDataFixCatalogue? fixes)
    {
        _stack = stack; _ownsStack = ownsStack; _scripts = scripts ?? new(); _dialogs = dialogs ?? OriginalDialogs;
        _fixes = fixes ?? DlgDataFixCatalogue.Installed;
        Names = ScriptNameIndex.Build(stack);
    }

    /// <summary>The default dialog reading: the original's (ARC-DATA-017), with the default limits.</summary>
    public static DlgReaderOptions OriginalDialogs { get; } = new() { Mode = DlgReadMode.Original };

    public ScriptNameIndex Names { get; }
    /// <summary>The mount plan the files come from.</summary>
    public ContentMountPlan Plan => _stack.Plan;
    /// <summary>True once any read found bytes different from the first read of its path.</summary>
    public bool Changed => Volatile.Read(ref _changed) != 0;

    /// <summary>The reads and parses so far.</summary>
    public ScriptContentCost Cost => new(Interlocked.Read(ref _reads), Interlocked.Read(ref _bytes), Interlocked.Read(ref _parsed));

    /// <summary>Opens a stack over <paramref name="plan"/> and owns it.</summary>
    public static ScriptContentOpenResult Open(ContentMountPlan plan, ContentStackOptions? options = null, ScrReaderOptions? scripts = null, DlgReaderOptions? dialogs = null,
        DlgDataFixCatalogue? fixes = null)
    {
        var opened = ContentStack.OpenShared(plan, options);
        if (opened.Status != ContentStackStatus.Ready) return new(opened.Status, null, opened.Detail);
        try { return new(ContentStackStatus.Ready, new ScriptContent(opened.Stack!, true, scripts, dialogs, fixes)); }
        catch { opened.Stack!.Dispose(); throw; }
    }

    /// <summary>Reads through a stack the caller keeps open and disposes.</summary>
    public static ScriptContent Over(ContentStack stack, ScrReaderOptions? scripts = null, DlgReaderOptions? dialogs = null, DlgDataFixCatalogue? fixes = null)
    {
        ArgumentNullException.ThrowIfNull(stack);
        return new(stack, false, scripts, dialogs, fixes);
    }

    /// <summary>
    /// Checks every path read so far against its first bytes, reading again those whose file stamp moved: false (and <see cref="Changed"/> from then
    /// on) when one differs or can no longer be read. A caller that applies effects of several files calls it first, so
    /// a file changed since an earlier run is caught before anything runs, not only when it is read again.
    /// </summary>
    public bool VerifySeen()
    {
        string[] paths;
        lock (_gate) paths = _seen.Keys.ToArray();
        foreach (var path in paths)
        {
            if (Changed) break;
            if (Unmoved(path, out _)) continue;
            var (status, _, _) = ReadWinner(path);
            if (status != ScriptContentStatus.Read) Volatile.Write(ref _changed, 1);
        }
        return !Changed;
    }

    /// <summary>The script numbered <paramref name="number"/>, framed strictly.</summary>
    public ScriptRead Script(int number)
    {
        if (Names.Find(number) is not { } name) return new(ScriptContentStatus.NoName, null, null, $"script {number} has no name");
        if (Unmoved(name.ScriptPath, out var kept) && kept is not null) return kept;
        var (status, bytes, detail) = ReadWinner(name.ScriptPath);
        if (status != ScriptContentStatus.Read) return new(status, name, null, detail);
        // The bytes are the first ones (ReadWinner), so a script parsed from them stands.
        lock (_gate) if (_seen[name.ScriptPath].Script is { } parsed) return parsed;
        Interlocked.Increment(ref _parsed);
        var read = ScrProgram.Read(bytes, _scripts);
        var script = read.Status == ScrReadStatus.Read
            ? new ScriptRead(ScriptContentStatus.Read, name, read.Program, name.ScriptPath)
            : new(ScriptContentStatus.Invalid, name, null, $"{name.ScriptPath}: {read.Status}");
        lock (_gate) return _seen[name.ScriptPath].Script ??= script;
    }

    /// <summary>The dialog of script <paramref name="number"/>: the script's name with <c>dlg</c> folder and extension. A
    /// document whose original read stopped early keeps the records before the stop, as the game does
    /// (<see cref="DlgDocument.StopReason"/>). <paramref name="rules"/> chooses the data fixes (ARC-DATA-022) by rule mode;
    /// without it the file is read as the retail game reads it, with no fix (<see cref="DataFixProfile.Original"/> still has the fixes of <see cref="DataFixProfile.BothModesRows"/>). A caller in a game
    /// session passes the session's current rules at each read.</summary>
    [OriginalFunction(0x412E10, OriginalFunctionScope.Partial)]
    public DialogRead Dialog(int number, DataFixProfile? rules = null)
    {
        if (Names.Find(number) is not { } name) return new(ScriptContentStatus.NoName, null, null, $"script {number} has no name");
        var (status, bytes, detail) = ReadWinner(name.DialogPath);
        if (status != ScriptContentStatus.Read) return new(status, name, null, detail);
        // Change detection is on the file as stored; the fixes edit a copy.
        var fixedBytes = rules is null ? new DlgFixResult(bytes, []) : _fixes.Apply(name.DialogPath, bytes, rules);
        DlgDocument document;
        try { document = DlgReader.Read(fixedBytes.Bytes, _dialogs); }
        catch (DlgException exception) { return new(ScriptContentStatus.Invalid, name, null, $"{name.DialogPath}: {exception.GetType().Name}") { Fixes = fixedBytes.Attempts }; }
        return document.Records.Count == 0
            ? new(ScriptContentStatus.Empty, name, null, $"{name.DialogPath}: no record the original keeps ({document.StopReason})") { Fixes = fixedBytes.Attempts }
            : new(ScriptContentStatus.Read, name, document, name.DialogPath) { Fixes = fixedBytes.Attempts };
    }

    /// <summary>Whether the file of a path read before still has the stamp it had then, so its bytes are the first ones; <paramref name="script"/> is the script parsed from them, if any.</summary>
    private bool Unmoved(string path, out ScriptRead? script)
    {
        FileStamp? stamp;
        lock (_gate)
        {
            script = null;
            if (!_seen.TryGetValue(path, out var seen)) return false;
            stamp = seen.Stamp; script = seen.Script;
        }
        return stamp is { } then && Stamp(path) == then;
    }

    private FileStamp? Stamp(string path) => _stack.Resolve(path).Winner is { } winner && _stack.TryStamp(winner, out var stamp) ? stamp : null;

    private (ScriptContentStatus, byte[], string) ReadWinner(string path)
    {
        var before = Stamp(path);
        var asked = DateTime.UtcNow;
        var resolution = _stack.Resolve(path);
        if (resolution.Winner is not { } winner) return (ScriptContentStatus.NotFound, [], $"{path}: not in the content stack");
        var read = _stack.Read(winner);
        if (read.Status != ContentReadStatus.Read) return (ScriptContentStatus.Unreadable, [], $"{path}: {read.Status}");
        Interlocked.Increment(ref _reads); Interlocked.Add(ref _bytes, read.Bytes!.Length);
        var digest = SHA256.HashData(read.Bytes!);
        // The stamp stands for these bytes only when the file kept it over the read and was not written just before.
        var stamp = before is { } then && AreaPathStream.WrittenUtc(then) < asked - Settled && Stamp(path) == then ? before : null;
        lock (_gate)
        {
            if (!_seen.TryGetValue(path, out var seen)) _seen[path] = seen = new(digest);
            var same = seen.Digest.AsSpan().SequenceEqual(digest);
            seen.Stamp = same ? stamp : null;
            if (!same)
            {
                Volatile.Write(ref _changed, 1);
                return (ScriptContentStatus.Changed, [], $"{path}: changed since it was first read");
            }
        }
        return (ScriptContentStatus.Read, read.Bytes!, path);
    }

    public void Dispose()
    {
        if (_ownsStack) _stack.Dispose();
    }
}
