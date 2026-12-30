using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace Arcanum.Data.Hd;

public enum HdArchiveStatus
{
    Installed,
    /// <summary>The file is empty: a download that has only begun.</summary>
    Empty,
    NotAnArchive,
    /// <summary>Made by a newer or older command than this build reads.</summary>
    OtherVersion,
    /// <summary>The end is missing, or a file in it is not the one its list names.</summary>
    Damaged,
    /// <summary>It holds what no archive of the HD holds: a foreign file, a link, a name that leads elsewhere.</summary>
    Refused,
    /// <summary>Whole, but this build of the game does not read the pack or the kit in it.</summary>
    DoesNotFit,
    Unreadable, NoSpace, CannotWrite, Cancelled,
    /// <summary>Another copy of the game installs, or the last try still waits for its file.</summary>
    Busy,
    /// <summary>The pack on this computer is maintained by the project's own tools, whose work a whole new folder would drop.</summary>
    KeptByTools,
    /// <summary>The old folders could not be moved (a program uses them); they are as they were.</summary>
    InUse,
    /// <summary>The exchange broke off and could not be undone yet; the next start does it, and until then no installed HD is read.</summary>
    HalfDone,
}

/// <param name="Detail">For the log: what was refused, never a path of the player.</param>
/// <param name="Needed">The bytes a <see cref="HdArchiveStatus.NoSpace"/> asks for.</param>
public sealed record HdArchiveResult(HdArchiveStatus Status, HdArchiveDescription? Archive = null, string? Detail = null, long Needed = 0);

/// <summary>What <see cref="HdArchiveInstaller.Repair"/> found of an exchange that a killed game left half done.</summary>
public enum HdArchiveRepair { Nothing, Restored, NotYet }

/// <summary>
/// Installs an <see cref="HdArchive"/> into the game's user folder: everything is unpacked into a work folder beside the installed HD, each file hashed once while it
/// is written, and checked there; only then the pack, the kit and the note of what is installed change places by renames on one disk. A mark lies in the
/// work folder while they do: whoever finds it puts the old folders back, so pack and kit are always of one kind. The archive is only read. (ARC-DEV-6658)
/// </summary>
/// <param name="userFolder">The game's user folder.</param>
/// <param name="freeSpace">The free bytes of the disk of a folder, null when unknown.</param>
/// <param name="kitProblem">Reads the baked sets in a folder as the game would; the reason when this build cannot use them.</param>
public sealed class HdArchiveInstaller(string userFolder, Func<string, long?> freeSpace, Func<string, string?> kitProblem)
{
    public const string WorkName = ".hd-install", LockName = ".hd-install.lock", NoteName = "hd-installed.json";
    /// <summary>Made by <c>tools/hd_pack</c> beside a pack it changes entry by entry.</summary>
    internal const string ToolBackups = "hd-pack-backups";
    private const string MarkName = "exchange";
    private const long SpareBytes = 256L * 1024 * 1024;
    private const int ClusterBytes = 4096;
    private static readonly TimeSpan RepairWait = TimeSpan.FromSeconds(1); // on the main thread of a start

    private sealed record Place(string Target, string Fresh, string Old);

    private readonly string _user = Path.GetFullPath(userFolder);
    private string Work => Path.Combine(_user, WorkName);
    private string Mark => Path.Combine(Work, MarkName);
    private string Fresh => Path.Combine(Work, "new");

    public HdArchiveLimits Limits { get; init; } = new();
    public HdPackOptions PackOptions { get; init; } = new();
    /// <summary>How long a move waits for a program that looks into a folder (a virus scanner).</summary>
    public TimeSpan MoveWait { get; init; } = TimeSpan.FromSeconds(5);
    /// <summary>Tests: called before each step of the exchange with its number.</summary>
    internal Action<int>? Step { get; init; }

    /// <summary>Whether an exchange is half done: the pack and the kit must not be read until <see cref="Repair"/> has put them back.</summary>
    public bool HalfDone => File.Exists(Mark);

    /// <summary>Tests: another way to the archive's bytes.</summary>
    internal Func<string, Stream> Open { get; init; } = path => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);

    private Place[] Places(string packId) =>
    [
        new(Path.Combine(_user, HdArchive.PacksFolder, packId), Path.Combine(Fresh, HdArchive.PacksFolder, packId), Path.Combine(Work, "old", "pack")),
        new(HdPackPath.Full(_user, HdArchive.KitFolder), HdPackPath.Full(Fresh, HdArchive.KitFolder), Path.Combine(Work, "old", "kit")),
        new(Path.Combine(_user, NoteName), Path.Combine(Fresh, NoteName), Path.Combine(Work, "old", "note")),
    ];

    /// <summary>Installs <paramref name="archive"/>; blocks, so it belongs on a worker. A cancel is heard until the exchange begins.</summary>
    /// <param name="progress">The bytes unpacked so far, and all.</param>
    /// <param name="exchanging">Called once when everything is checked and the folders change places.</param>
    public HdArchiveResult Install(string archive, Action<long, long>? progress = null, Action? exchanging = null, CancellationToken cancel = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(archive);
        HdArchiveDescription? description = null;
        try
        {
            if (Directory.Exists(Path.Combine(_user, ToolBackups))) return new(HdArchiveStatus.KeptByTools);
            Stream file;
            // Held open for reading only until the end: no other program can write into it between the check and the unpacking.
            try { file = Open(archive); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return new(HdArchiveStatus.Unreadable, null, error.GetType().Name); }
            using (file)
            {
                (var head, description) = HdArchive.ReadDescription(new Reading(file), Limits);
                if (description is null) return new(head switch { HdArchiveHead.Empty => HdArchiveStatus.Empty, HdArchiveHead.OtherVersion => HdArchiveStatus.OtherVersion, _ => HdArchiveStatus.NotAnArchive });
                Directory.CreateDirectory(_user);
                if (TakeLock() is not { } own) return new(HdArchiveStatus.Busy, description);
                using (own)
                {
                    if (HalfDone && !PutBack(MoveWait)) return new(HdArchiveStatus.HalfDone, description);
                    try { return Install(file, description, progress, exchanging, cancel); }
                    finally { if (!HalfDone) Delete(Work); }
                }
            }
        }
        catch (OperationCanceledException) { return new(HdArchiveStatus.Cancelled, description); }
        catch (InvalidDataException error) { return new(HdArchiveStatus.Damaged, description, error.Message); }
        catch (HdFormatException error) { return new(error.Error == HdFormatError.UnsupportedSchema ? HdArchiveStatus.OtherVersion : HdArchiveStatus.Refused, description, error.Message); }
        catch (JsonException) { return new(HdArchiveStatus.Damaged, description, "the list is not JSON"); }
        catch (ReadFailedException error) { return new(HdArchiveStatus.Unreadable, description, error.Message); }
        catch (IOException error) when (IsFull(error)) { return new(HdArchiveStatus.NoSpace, description, Needed: Needed(description)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return new(HdArchiveStatus.CannotWrite, description, error.GetType().Name); }
    }

    private HdArchiveResult Install(Stream file, HdArchiveDescription description, Action<long, long>? progress, Action? exchanging, CancellationToken cancel)
    {
        Delete(Work); // what an interrupted install left
        if (Directory.Exists(Work)) return new(HdArchiveStatus.CannotWrite, description, "the work folder cannot be cleared");
        var places = Places(description.PackId);
        foreach (var path in places.SelectMany(place => new[] { place.Target, Path.GetDirectoryName(place.Target)! }))
            if (IsLinked(path)) return new(HdArchiveStatus.CannotWrite, description, Path.GetFileName(path) + " is a link");
        if (freeSpace(_user) is { } free && free < Needed(description)) return new(HdArchiveStatus.NoSpace, description, $"{free} bytes free", Needed(description));
        cancel.ThrowIfCancellationRequested();
        Directory.CreateDirectory(Fresh);
        var files = Unpack(file, description, progress, cancel);
        File.WriteAllBytes(Path.Combine(Fresh, NoteName), description.Raw);
        if (Misfit(Path.GetDirectoryName(places[0].Fresh)!, places[1].Fresh, description, files) is { } problem) return new(HdArchiveStatus.DoesNotFit, description, problem);
        cancel.ThrowIfCancellationRequested();
        exchanging?.Invoke();
        return Exchange(places, description);
    }

    // The files, half a cluster lost with each, and room to spare. The old HD stays until the end, so its bytes do not count.
    private static long Needed(HdArchiveDescription? description) => description is null ? 0 : description.Bytes + (long)description.Files * ClusterBytes + SpareBytes;

    private static bool IsFull(IOException error) => (error.HResult & 0xFFFF) is 112 or 39 && OperatingSystem.IsWindows() || !OperatingSystem.IsWindows() && error.HResult == 28;

    /// <summary>Writes every file of the list under <see cref="Fresh"/>, and none that the list does not name.</summary>
    private Dictionary<string, HdArchive.Entry> Unpack(Stream file, HdArchiveDescription description, Action<long, long>? progress, CancellationToken cancel)
    {
        var reading = new Reading(file);
        HdArchive.CheckDirectory(reading, description.Files + 2);
        reading.Position = 0;
        using var zip = new ZipArchive(reading, ZipArchiveMode.Read, leaveOpen: true);
        var entries = zip.Entries;
        if (entries.Count < 2 || entries[0].FullName != HdArchive.HeadFile || entries[1].FullName != HdArchive.ListFile || entries[1].Length != description.ListBytes)
            throw new InvalidDataException("no list of files");
        var listed = HdArchive.ParseList(ReadList(entries[1], description), description);
        // Every entry is looked at before the first one is written.
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries.Skip(2))
        {
            if (HdArchive.IsLink(entry) || !listed.TryGetValue(entry.FullName, out var row) || row.File != entry.FullName || !seen.Add(entry.FullName))
                throw new HdFormatException(HdFormatError.InvalidPath, "an entry that the list does not name");
            if (entry.Length != row.Bytes) throw new InvalidDataException("an entry of another size than the list says");
        }
        if (seen.Count != listed.Count) throw new InvalidDataException($"{listed.Count - seen.Count} files of the list are missing");
        long done = 0;
        var buffer = new byte[128 * 1024];
        var folders = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in entries.Skip(2))
        {
            var row = listed[entry.FullName];
            var path = HdPackPath.Full(Fresh, row.File);
            if (Path.GetDirectoryName(path) is { } folder && folders.Add(folder)) Directory.CreateDirectory(folder);
            using var source = entry.Open();
            using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 0);
            if (!HdPackImport.CopyChecked(source, output, row.Bytes, row.Sha256, buffer, read => progress?.Invoke(done += read, description.Bytes), cancel))
                throw new InvalidDataException("a file that is not the one the list names");
        }
        return listed;
    }

    private static byte[] ReadList(ZipArchiveEntry entry, HdArchiveDescription description)
    {
        var raw = new byte[description.ListBytes];
        using var stream = entry.Open();
        if (stream.ReadAtLeast(raw, raw.Length, throwOnEndOfStream: false) != raw.Length || HdPackPath.Sha256(raw) != description.ListSha256) throw new InvalidDataException("the list of files is damaged");
        return raw;
    }

    /// <summary>Why this build cannot use the unpacked HD, or null. The files are those of the list, so nothing is hashed again: the manifests only have to name the same ones.</summary>
    private string? Misfit(string packs, string kit, HdArchiveDescription description, Dictionary<string, HdArchive.Entry> files)
    {
        var folder = $"{HdArchive.PacksFolder}/{description.PackId}/";
        var opened = HdPack.Open(Path.Combine(packs, description.PackId), PackOptions);
        if (opened.Pack is not { } pack) return $"pack {opened.Status}: {opened.Detail}";
        if (pack.Id != description.PackId || pack.Identity.ManifestSha256 != description.ManifestSha256) return "another pack than the description names";
        bool Listed(string file, long bytes, string sha) => files.TryGetValue(folder + file, out var row) && row.Bytes == bytes && row.Sha256 == sha;
        if (pack.Entries.FirstOrDefault(entry => !Listed(entry.File, entry.Bytes, entry.Sha256)) is { } missing) return "the pack's manifest names another " + missing.File;
        var fonts = HdPackFonts.Open(pack);
        if (fonts.Status is not (HdPackFontStatus.Found or HdPackFontStatus.NoList or HdPackFontStatus.PackRejected)) return "fonts " + fonts.Status;
        if (fonts.Fonts.FirstOrDefault(font => !Listed(font.File, font.Bytes, font.Sha256)) is { } font) return "the list of fonts names another " + font.File;
        return kitProblem(kit) is { } problem ? "kit " + problem : null;
    }

    /// <summary>The three things change places. Until the mark is gone again, whoever comes next puts the old ones back.</summary>
    private HdArchiveResult Exchange(Place[] places, HdArchiveDescription description)
    {
        Directory.CreateDirectory(Path.Combine(Work, "old"));
        using (var mark = new FileStream(Mark + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
        {
            mark.Write(Encoding.ASCII.GetBytes(description.PackId));
            mark.Flush(flushToDisk: true);
        }
        File.Move(Mark + ".tmp", Mark);
        try
        {
            var step = 0;
            foreach (var place in places)
            {
                Step?.Invoke(step++);
                if (Path.Exists(place.Target)) Move(place.Target, place.Old, MoveWait);
                Step?.Invoke(step++);
                Directory.CreateDirectory(Path.GetDirectoryName(place.Target)!);
                Move(place.Fresh, place.Target, MoveWait);
            }
            Step?.Invoke(step);
            File.Delete(Mark);
            return new(HdArchiveStatus.Installed, description);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new(PutBack(MoveWait) ? HdArchiveStatus.InUse : HdArchiveStatus.HalfDone, description, error.GetType().Name);
        }
    }

    /// <summary>Undoes a half-done exchange from any point of it: what is new and in place goes back to the work folder, what is old comes back. True when the old state is whole again.</summary>
    private bool PutBack(TimeSpan wait)
    {
        try
        {
            using (var mark = File.OpenText(Mark))
            {
                var id = mark.ReadLine() ?? "";
                if (!HdPackPath.IsValid(id) || id.Contains('/')) return false;
                foreach (var place in Places(id).Reverse())
                {
                    if (!Path.Exists(place.Fresh) && Path.Exists(place.Target)) Move(place.Target, place.Fresh, wait);
                    if (Path.Exists(place.Old) && !Path.Exists(place.Target)) Move(place.Old, place.Target, wait);
                    if (Path.Exists(place.Old)) return false; // something else took the place meanwhile
                }
            }
            File.Delete(Mark);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    private static void Move(string from, string to, TimeSpan wait)
    {
        var limit = DateTime.UtcNow + wait;
        while (true)
        {
            try
            {
                if (Directory.Exists(from)) Directory.Move(from, to); else File.Move(from, to);
                return;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException && DateTime.UtcNow < limit && Path.Exists(from) && !Path.Exists(to)) { Thread.Sleep(100); }
        }
    }

    /// <summary>For a start of the game, before it reads the installed HD: puts the old folders back after an exchange that was cut off. Without one it looks for a single file.</summary>
    public HdArchiveRepair Repair()
    {
        if (!HalfDone) return HdArchiveRepair.Nothing;
        try
        {
            using var own = TakeLock();
            if (own is null) return HdArchiveRepair.NotYet; // the exchange is under way in another copy of the game
            return !HalfDone ? HdArchiveRepair.Nothing : PutBack(MoveWait < RepairWait ? MoveWait : RepairWait) ? HdArchiveRepair.Restored : HdArchiveRepair.NotYet;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return HdArchiveRepair.NotYet; }
    }

    /// <summary>Removes the work folder of an install that was cut off. Gigabytes: it belongs on a worker.</summary>
    public void Sweep()
    {
        try
        {
            if (!Directory.Exists(Work)) return;
            using var own = TakeLock();
            if (own is not null && !HalfDone) Delete(Work);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The HD an archive installed here, and why this build cannot use it. A pack changed since, or put there by hand, has no note.</summary>
    public (HdArchiveDescription? Installed, string? Problem) Inspect()
    {
        try
        {
            var note = new FileInfo(Path.Combine(_user, NoteName));
            if (HalfDone || !note.Exists || note.Length > HdArchive.MaxHeadBytes || HdArchive.ParseNote(File.ReadAllBytes(note.FullName)) is not { } description) return (null, null);
            var pack = Places(description.PackId)[0].Target;
            if (!Directory.Exists(pack)) return (null, null);
            var opened = HdPack.Open(pack, PackOptions);
            if (opened.Pack is null) return (description, $"pack {opened.Status}: {opened.Detail}");
            if (opened.Pack.Identity.ManifestSha256 != description.ManifestSha256) return (null, null);
            return (description, kitProblem(Places(description.PackId)[1].Target) is { } problem ? "kit " + problem : null);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return (null, null); }
    }

    private FileStream? TakeLock()
    {
        try { return new FileStream(Path.Combine(_user, LockName), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) { return null; }
    }

    private static bool IsLinked(string path) => (Directory.Exists(path) ? new DirectoryInfo(path) : (FileSystemInfo)new FileInfo(path)).LinkTarget is not null;

    private static void Delete(string folder)
    {
        try { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private sealed class ReadFailedException(string message) : Exception(message);

    /// <summary>The archive's own stream: a read that fails is told apart from a write that does.</summary>
    private sealed class Reading(Stream file) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => file.Length;
        public override long Position { get => file.Position; set => file.Position = value; }
        public override long Seek(long offset, SeekOrigin origin) => file.Seek(offset, origin);
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> buffer)
        {
            try { return file.Read(buffer); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw new ReadFailedException(error.GetType().Name); }
        }
        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
