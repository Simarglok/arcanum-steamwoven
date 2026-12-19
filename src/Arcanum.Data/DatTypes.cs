namespace Arcanum.Data;

public sealed class DatReaderOptions
{
    public uint MaxArchiveBytes { get; init; } = uint.MaxValue;
    public uint MaxIndexBytes { get; init; } = 64 * 1024 * 1024;
    public int MaxEntryCount { get; init; } = 1_000_000;
    public uint MaxNameBytes { get; init; } = 64 * 1024;
    public uint MaxTotalNameBytes { get; init; } = 64 * 1024 * 1024;
    public uint MaxStoredEntryBytes { get; init; } = 256 * 1024 * 1024;
    public uint MaxDecodedEntryBytes { get; init; } = 512 * 1024 * 1024;

    internal void Validate()
    {
        if (MaxArchiveBytes == 0 || MaxIndexBytes == 0 || MaxEntryCount <= 0 ||
            MaxNameBytes == 0 || MaxTotalNameBytes == 0 ||
            MaxStoredEntryBytes == 0 || MaxDecodedEntryBytes == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(DatReaderOptions), "All reader limits must be positive.");
        }
    }
}

public class DatException : Exception
{
    public DatException(string message) : base(message) { }
    public DatException(string message, Exception innerException) : base(message, innerException) { }
}

public class DatFormatException : DatException
{
    public DatFormatException(string message) : base(message) { }
    public DatFormatException(string message, Exception innerException) : base(message, innerException) { }
}

public sealed class DatUnsupportedFormatException : DatFormatException
{
    public DatUnsupportedFormatException(string message) : base(message) { }
}

public sealed class DatLimitExceededException : DatException
{
    public DatLimitExceededException(string message) : base(message) { }
}

public sealed class DatUnsupportedEntryException : DatException
{
    public DatUnsupportedEntryException(string message) : base(message) { }
}

public sealed class DatFooter
{
    internal DatFooter(byte[] opaqueBytes, byte[] markerBytes, uint nameBytesHint, uint tailRegionBytes, long indexOffset)
    {
        OpaqueBytes = Array.AsReadOnly(opaqueBytes);
        MarkerBytes = Array.AsReadOnly(markerBytes);
        NameBytesHint = nameBytesHint;
        TailRegionBytes = tailRegionBytes;
        IndexOffset = indexOffset;
    }

    public IReadOnlyList<byte> OpaqueBytes { get; }
    public IReadOnlyList<byte> MarkerBytes { get; }
    public uint NameBytesHint { get; }
    public uint TailRegionBytes { get; }
    public long IndexOffset { get; }
}

public sealed class DatEntry
{
    internal DatEntry(DatDirectory? owner, int ordinal, byte[] rawNameBytes, byte[] opaqueBytes, uint flags, uint declaredOutputSize, uint storedSize, uint offset)
    {
        Owner = owner;
        Ordinal = ordinal;
        RawNameBytes = Array.AsReadOnly(rawNameBytes);
        OpaqueBytes = Array.AsReadOnly(opaqueBytes);
        Flags = flags;
        DeclaredOutputSize = declaredOutputSize;
        StoredSize = storedSize;
        Offset = offset;
    }

    internal DatDirectory? Owner { get; set; }
    public int Ordinal { get; }
    public IReadOnlyList<byte> RawNameBytes { get; }
    public IReadOnlyList<byte> OpaqueBytes { get; }
    public uint Flags { get; }
    public uint DeclaredOutputSize { get; }
    public uint StoredSize { get; }
    public uint Offset { get; }
}

/// <summary>The parsed index of one archive file: immutable entries shared by every <see cref="DatArchive"/> opened from the same unchanged
/// file through <see cref="DatArchive.OpenShared"/> (ARC-WORLD-3459). A process-wide table keeps the most recently used directories, at most
/// <see cref="MaxShared"/> files and <see cref="MaxEntries"/> entries in all (about the main archives of a game folder), and evicts the least
/// recently used; what callers derive from a directory (name indexes, entry identities) hangs on <see cref="Derived"/> and goes with it.
/// A file is keyed by its identity (path and the handle's stamp), never by the limits it was opened with: a later open shares the
/// directory only when <see cref="Admits"/> says its limits would have accepted the same file.</summary>
internal sealed class DatDirectory
{
    private const int MaxShared = 16;
    private const long MaxEntries = 600_000;
    private static readonly object Gate = new();
    private static readonly Dictionary<string, LinkedListNode<(string Key, DatDirectory Directory)>> Nodes = new(StringComparer.Ordinal);
    private static readonly LinkedList<(string Key, DatDirectory Directory)> Recent = new();
    private static long _held;

    private readonly long _indexBytes; private readonly int _count; private readonly uint _longestName; private readonly long _totalNameBytes;
    internal DatDirectory(DatFooter footer, IReadOnlyList<DatEntry> entries, long fileLength, long indexBytes, int count, uint longestName, long totalNameBytes)
    { Footer = footer; Entries = entries; FileLength = fileLength; _indexBytes = indexBytes; _count = count; _longestName = longestName; _totalNameBytes = totalNameBytes; }
    public DatFooter Footer { get; }
    public IReadOnlyList<DatEntry> Entries { get; }
    public long FileLength { get; }
    /// <summary>Values other layers derived from this directory, by their own key. Each value must be immutable once published.</summary>
    internal System.Collections.Concurrent.ConcurrentDictionary<object, object> Derived { get; } = new();

    /// <summary>True when these limits would have accepted the file this directory was parsed from.</summary>
    internal bool Admits(DatReaderOptions o) =>
        FileLength <= o.MaxArchiveBytes && _indexBytes <= o.MaxIndexBytes && _count <= o.MaxEntryCount && _longestName <= o.MaxNameBytes && _totalNameBytes <= o.MaxTotalNameBytes;

    internal static string Key(string fullPath, Area.FileStamp stamp) => $"{fullPath}|{stamp}";

    internal static DatDirectory? Find(string key)
    {
        lock (Gate)
        {
            if (!Nodes.TryGetValue(key, out var node)) return null;
            Recent.Remove(node); Recent.AddFirst(node);
            return node.Value.Directory;
        }
    }

    internal static void Add(string key, DatDirectory directory)
    {
        lock (Gate)
        {
            if (Nodes.Remove(key, out var old)) { Recent.Remove(old); _held -= old.Value.Directory._count; }
            Nodes[key] = Recent.AddFirst((key, directory)); _held += directory._count;
            while (Recent.Count > 1 && (Recent.Count > MaxShared || _held > MaxEntries))
            {
                var last = Recent.Last!; Recent.RemoveLast(); Nodes.Remove(last.Value.Key); _held -= last.Value.Directory._count;
            }
        }
    }

    internal static void Forget() { lock (Gate) { Nodes.Clear(); Recent.Clear(); _held = 0; } }

    /// <summary>Entries and files held now (tests, the probe).</summary>
    internal static (int Files, long Entries) Held() { lock (Gate) return (Recent.Count, _held); }
}
