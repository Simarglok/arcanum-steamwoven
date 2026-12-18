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
/// file through <see cref="DatArchive.OpenShared"/> (ARC-WORLD-3459). A bounded process-wide table keeps the latest directories; what
/// callers derive from a directory (name indexes, entry identities) hangs on <see cref="Derived"/> and goes with it.</summary>
internal sealed class DatDirectory
{
    internal sealed class Slot { public volatile DatDirectory? Directory; }
    private const int MaxShared = 16;
    private static readonly object Gate = new();
    private static readonly Dictionary<string, Slot> Slots = [];
    private static readonly Queue<string> Order = new();

    internal DatDirectory(DatFooter footer, IReadOnlyList<DatEntry> entries, long fileLength) { Footer = footer; Entries = entries; FileLength = fileLength; }
    public DatFooter Footer { get; }
    public IReadOnlyList<DatEntry> Entries { get; }
    public long FileLength { get; }
    /// <summary>Values other layers derived from this directory, by their own key.</summary>
    internal System.Collections.Concurrent.ConcurrentDictionary<object, object> Derived { get; } = new();

    internal static string Key(string content, long length, long stamp, DatReaderOptions o) =>
        $"{content}|{length}|{stamp}|{o.MaxArchiveBytes}/{o.MaxIndexBytes}/{o.MaxEntryCount}/{o.MaxNameBytes}/{o.MaxTotalNameBytes}/{o.MaxStoredEntryBytes}/{o.MaxDecodedEntryBytes}";

    internal static void Forget() { lock (Gate) { Slots.Clear(); Order.Clear(); } }

    internal static Slot Shared(string key)
    {
        lock (Gate)
        {
            if (Slots.TryGetValue(key, out var slot)) return slot;
            if (Order.Count >= MaxShared) Slots.Remove(Order.Dequeue());
            Slots[key] = slot = new(); Order.Enqueue(key);
            return slot;
        }
    }
}
