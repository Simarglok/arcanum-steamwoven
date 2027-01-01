using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace Arcanum.Data.Hd;

/// <summary>What an archive says of itself, read from its first kilobytes.</summary>
/// <param name="Created">When it was made: the date of the HD that the player sees.</param>
/// <param name="ManifestSha256">The identity of the pack in it.</param>
/// <param name="KitSha256">The identity of the baked kit in it.</param>
/// <param name="Files">How many files it unpacks to, without the two descriptions.</param>
/// <param name="Bytes">Their bytes.</param>
public sealed record HdArchiveDescription(DateTimeOffset Created, string PackId, string ManifestSha256, string? FontsSha256, string KitSha256, int Files, long Bytes)
{
    internal long ListBytes { get; init; }
    internal string ListSha256 { get; init; } = "";
    /// <summary>The description as it stands in the archive, kept as the note of what is installed.</summary>
    internal byte[] Raw { get; init; } = [];
}

public enum HdArchiveHead { Read, NotAnArchive, OtherVersion, Empty }

/// <summary>What an archive may hold; the numbers are several times those of the pack of 2026-12.</summary>
public sealed record HdArchiveLimits
{
    public int Files { get; init; } = 200_000;
    public long Bytes { get; init; } = 16L * 1024 * 1024 * 1024;
    public long ListBytes { get; init; } = 64L * 1024 * 1024;
}

/// <summary>
/// The archive of one device's HD for another (docs/formats/hd-pack.md, "Archive of the installed HD"): the installed pack, its fonts and the baked kit in one zip,
/// with a description and the list of files as the first two entries. The archive is untrusted: only files the list names are ever written, under portable
/// names, and every violation is a refusal before anything of the installed HD is touched. (ARC-DEV-6658)
/// </summary>
public static class HdArchive
{
    public const string Kind = "arcanum-steamwoven-hd-archive", ListKind = Kind + "-files", NoteKind = Kind + "-note";
    public const string HeadFile = "steamwoven-hd.json", ListFile = "steamwoven-hd-files.json";
    /// <summary>The two folders in the archive and in the game's user folder.</summary>
    public const string PacksFolder = "hd-packs", KitFolder = "steamwoven-ui/baked";
    /// <summary>The baked sets, one folder each.</summary>
    public static readonly IReadOnlyList<string> Steps = ["x1", "x1-2", "x1-3", "x2-3"];
    /// <summary>The newest description this build reads. Version 2 says that the pack or the kit in the archive is of version 2, so a build that cannot read them refuses the archive at its head.</summary>
    public const int NewestSchema = 2;
    internal const int MaxHeadBytes = 64 * 1024;

    internal sealed record Entry(string File, long Bytes, string Sha256);

    /// <summary>Reads the description from the first 64 KB of the file, without the zip's directory at its end.</summary>
    public static (HdArchiveHead Status, HdArchiveDescription? Description) ReadDescription(string archive, HdArchiveLimits? limits = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(archive);
        using var file = new FileStream(archive, FileMode.Open, FileAccess.Read, FileShare.Read);
        return ReadDescription(file, limits ?? new());
    }

    internal static (HdArchiveHead Status, HdArchiveDescription? Description) ReadDescription(Stream file, HdArchiveLimits limits)
    {
        const int header = 30; // a zip's local file header: marks, method at 8, unpacked size at 22, lengths of the name and of the extra field at 26 and 28
        var start = new byte[MaxHeadBytes];
        var read = file.ReadAtLeast(start, start.Length, throwOnEndOfStream: false);
        if (read == 0) return (HdArchiveHead.Empty, null);
        var name = Encoding.ASCII.GetBytes(HeadFile);
        if (read < header || !start.AsSpan(0, 4).SequenceEqual("PK\u0003\u0004"u8) || BinaryPrimitives.ReadUInt16LittleEndian(start.AsSpan(8)) != 0
            || BinaryPrimitives.ReadUInt16LittleEndian(start.AsSpan(26)) != name.Length || !start.AsSpan(header, name.Length).SequenceEqual(name)) return (HdArchiveHead.NotAnArchive, null);
        var at = header + name.Length + BinaryPrimitives.ReadUInt16LittleEndian(start.AsSpan(28));
        var size = BinaryPrimitives.ReadUInt32LittleEndian(start.AsSpan(22));
        if (at + (long)size > read) return (HdArchiveHead.NotAnArchive, null);
        var raw = start.AsSpan(at, (int)size).ToArray();
        try
        {
            using var document = JsonDocument.Parse(raw, HdJson.Options);
            return (HdArchiveHead.Read, Parse(document.RootElement, limits) with { Raw = raw });
        }
        catch (JsonException) { return (HdArchiveHead.NotAnArchive, null); }
        catch (HdFormatException error) { return (error.Error == HdFormatError.UnsupportedSchema ? HdArchiveHead.OtherVersion : HdArchiveHead.NotAnArchive, null); }
    }

    /// <summary>The description that lies beside an archive (<see cref="HeadFile"/> in the same folder) and the size of the archive it speaks of; null without a readable one.
    /// It is untrusted like the archive and only a hint: an install reads the archive's own. (ARC-DEV-6659)</summary>
    public static (HdArchiveDescription Description, long ArchiveBytes)? ReadBeside(string archive, HdArchiveLimits? limits = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(archive);
        try
        {
            var note = new FileInfo(Path.Combine(Path.GetDirectoryName(archive) ?? "", HeadFile));
            if (!note.Exists || note.LinkTarget is not null || note.Length is 0 or > MaxHeadBytes) return null;
            var raw = new byte[MaxHeadBytes + 1]; // the file may be another one by now
            int read;
            using (var file = new FileStream(note.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 1)) read = file.ReadAtLeast(raw, raw.Length, throwOnEndOfStream: false);
            if (read > MaxHeadBytes) return null;
            using var document = JsonDocument.Parse(raw.AsMemory(0, read), HdJson.Options);
            var root = HdJson.Object(document.RootElement, "note", ["schema", "kind", "archive", "description"]);
            HdJson.Schema(root, NoteKind);
            var described = HdJson.Object(root["archive"], "note.archive", ["file", "bytes"]);
            if (HdJson.String(described["file"], "note.archive.file") != Path.GetFileName(archive)) return null;
            return (Parse(root["description"], limits ?? new()), HdJson.Long(described["bytes"], "note.archive.bytes", 1, long.MaxValue));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or HdFormatException) { return null; }
    }

    /// <summary>The note of the installed HD, or null when it does not read.</summary>
    internal static HdArchiveDescription? ParseNote(byte[] raw)
    {
        try
        {
            using var document = JsonDocument.Parse(raw, HdJson.Options);
            return Parse(document.RootElement, new());
        }
        catch (Exception error) when (error is JsonException or HdFormatException) { return null; }
    }

    private static HdArchiveDescription Parse(JsonElement element, HdArchiveLimits limits)
    {
        // The version first: a later one may have other fields.
        if (element.ValueKind != JsonValueKind.Object) throw HdJson.Invalid("archive", "is no description");
        var named = HdJson.Properties(element, "archive").DistinctBy(p => p.Name).ToDictionary(p => p.Name, p => p.Value, StringComparer.Ordinal);
        if (!named.ContainsKey("kind") || !named.ContainsKey("schema")) throw HdJson.Invalid("archive", "is no description");
        HdJson.Schema(named, Kind, NewestSchema);
        var root = HdJson.Object(element, "archive", ["schema", "kind", "createdUtc", "pack", "kit", "files"]);
        var pack = HdJson.Object(root["pack"], "archive.pack", ["id", "manifestSha256", "fontsSha256"]);
        var kit = HdJson.Object(root["kit"], "archive.kit", ["sha256", "steps"]);
        var steps = HdJson.Array(kit["steps"], "archive.kit.steps", Steps.Count, Steps.Count);
        for (var i = 0; i < steps.Length; i++)
        {
            var step = HdJson.Object(steps[i], "archive.kit.steps", ["step", "manifestSha256"]);
            if (HdJson.String(step["step"], "archive.kit.steps.step") != Steps[i]) throw HdJson.Invalid("archive.kit.steps", "is not the list of steps");
            HdJson.Digest(step["manifestSha256"], "archive.kit.steps.manifestSha256");
        }
        var files = HdJson.Object(root["files"], "archive.files", ["list", "listBytes", "listSha256", "count", "bytes"]);
        if (HdJson.String(files["list"], "archive.files.list") != ListFile) throw HdJson.Invalid("archive.files.list", "must be " + ListFile);
        var id = HdJson.Matching(pack["id"], "archive.pack.id", HdJson.IdPattern());
        if (!HdPackPath.IsValid(id)) throw HdJson.Invalid("archive.pack.id", "is no folder name"); // a Windows device name matches the pattern
        return new(HdJson.Utc(root["createdUtc"], "archive.createdUtc"), id, HdJson.Digest(pack["manifestSha256"], "archive.pack.manifestSha256"),
            pack["fontsSha256"].ValueKind == JsonValueKind.Null ? null : HdJson.Digest(pack["fontsSha256"], "archive.pack.fontsSha256"),
            HdJson.Digest(kit["sha256"], "archive.kit.sha256"), HdJson.Int(files["count"], "archive.files.count", 1, limits.Files), HdJson.Long(files["bytes"], "archive.files.bytes", 1, limits.Bytes))
        {
            ListBytes = HdJson.Long(files["listBytes"], "archive.files.listBytes", 1, limits.ListBytes),
            ListSha256 = HdJson.Digest(files["listSha256"], "archive.files.listSha256"),
        };
    }

    /// <summary>The files the list names, checked: portable names under the two folders, no two that are one on Windows, the sums of the description.</summary>
    internal static Dictionary<string, Entry> ParseList(byte[] raw, HdArchiveDescription description)
    {
        using var document = JsonDocument.Parse(raw, HdJson.Options);
        var root = HdJson.Object(document.RootElement, "files", ["schema", "kind", "files"]);
        HdJson.Schema(root, ListKind);
        var listed = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long bytes = 0;
        foreach (var item in HdJson.Array(root["files"], "files.files", description.Files, description.Files))
        {
            var row = HdJson.Object(item, "files.files", ["file", "bytes", "sha256"]);
            var file = HdJson.String(row["file"], "files.files.file");
            if (!IsPlace(file, description.PackId)) throw new HdFormatException(HdFormatError.InvalidPath, "a file outside the two folders or with a name that is not portable");
            var entry = new Entry(file, HdJson.Long(row["bytes"], "files.files.bytes", 0, description.Bytes), HdJson.Digest(row["sha256"], "files.files.sha256"));
            if (!listed.TryAdd(file, entry)) throw new HdFormatException(HdFormatError.DuplicateFile, "two names that are one file on Windows");
            for (var slash = file.LastIndexOf('/'); slash > 0 && folders.Add(file[..slash]); slash = file.LastIndexOf('/', slash - 1)) { }
            bytes += entry.Bytes;
        }
        if (bytes != description.Bytes) throw HdJson.Invalid("files.files", "have another size than the description says");
        if (folders.FirstOrDefault(listed.ContainsKey) is not null) throw new HdFormatException(HdFormatError.DuplicateFile, "a name that is a file and a folder");
        return listed;
    }

    private static bool IsPlace(string file, string packId)
    {
        var pack = $"{PacksFolder}/{packId}/";
        if (file.StartsWith(pack, StringComparison.Ordinal)) return IsPortable(file[pack.Length..]);
        return Steps.FirstOrDefault(step => file.StartsWith($"{KitFolder}/{step}/", StringComparison.Ordinal)) is { } own && IsPortable(file[(KitFolder.Length + own.Length + 2)..]);
    }

    // The pack's portable names, with capitals (INDEX.md). ASCII first: lowering maps some other letters to ASCII ones.
    private static bool IsPortable(string relative) => Ascii.IsValid(relative) && HdPackPath.IsValid(relative.ToLowerInvariant());

    /// <summary>Compares the zip's own directory with the count of the description before it is read as a whole: a made-up one with millions of entries would fill the memory.</summary>
    internal static void CheckDirectory(Stream file, int entries)
    {
        const int end = 22, locator = 20, end64 = 56, entryBytes = 1024; // an entry's header with a name of 200 characters is far smaller
        byte[] At(long position, int size)
        {
            var bytes = new byte[size];
            if (position < 0 || position > file.Length - size) throw new InvalidDataException("no directory at the end");
            file.Position = position;
            return file.ReadAtLeast(bytes, size, throwOnEndOfStream: false) == size ? bytes : throw new InvalidDataException("no directory at the end");
        }
        var last = file.Length - end;
        var record = At(last, end);
        // The command writes no comment, so the record is the file's last bytes, and one disk: other disk numbers lead the zip reader to a directory that is not looked at here.
        if (!record.AsSpan(0, 4).SequenceEqual("PK\u0005\u0006"u8) || BinaryPrimitives.ReadUInt32LittleEndian(record.AsSpan(4)) != 0) throw new InvalidDataException("no directory at the end");
        ulong count = BinaryPrimitives.ReadUInt16LittleEndian(record.AsSpan(10)), start = BinaryPrimitives.ReadUInt32LittleEndian(record.AsSpan(16));
        if (count == ushort.MaxValue || start == uint.MaxValue || BinaryPrimitives.ReadUInt32LittleEndian(record.AsSpan(12)) == uint.MaxValue)
        {
            var where = At(last - locator, locator);
            if (!where.AsSpan(0, 4).SequenceEqual("PK\u0006\u0007"u8)) throw new InvalidDataException("no Zip64 directory");
            var large = At((long)Math.Min(BinaryPrimitives.ReadUInt64LittleEndian(where.AsSpan(8)), long.MaxValue), end64);
            if (!large.AsSpan(0, 4).SequenceEqual("PK\u0006\u0006"u8)) throw new InvalidDataException("no Zip64 directory");
            (count, start) = (BinaryPrimitives.ReadUInt64LittleEndian(large.AsSpan(32)), BinaryPrimitives.ReadUInt64LittleEndian(large.AsSpan(48)));
        }
        // Whatever the count says, no more entries can be read than lie between the directory's start and the end of the file.
        if (count > (ulong)entries + 1 || start > (ulong)last || (ulong)last - start > (ulong)entries * entryBytes + 4096) throw new HdFormatException(HdFormatError.TooManyEntries, "more entries than the description says");
    }

    /// <summary>The upper half of an entry's attributes is its Unix mode; a link could lead a later entry out of the folder.</summary>
    public static bool IsLink(ZipArchiveEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return (entry.ExternalAttributes >> 16 & 0xF000) == 0xA000;
    }
}
