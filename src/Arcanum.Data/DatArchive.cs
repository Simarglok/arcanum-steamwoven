using System.Buffers.Binary;
using ICSharpCode.SharpZipLib;
using ICSharpCode.SharpZipLib.Zip.Compression;

namespace Arcanum.Data;

/// <summary>Reader for the evidence-bounded 1TAD DAT subset. It never normalizes entry names.</summary>
public sealed class DatArchive : IDisposable
{
    private const int FooterSize = 28;
    private const int EntryFixedSize = 20;
    private const uint PlainFlag = 0x001;
    private const uint ZlibFlag = 0x002;
    private const uint DirectoryFlag = 0x400;
    private readonly Stream _stream;
    private readonly bool _ownsStream;
    private readonly DatReaderOptions _options;
    private readonly object _readGate = new();
    private bool _disposed;

    private readonly DatDirectory _directory;

    private DatArchive(Stream stream, bool ownsStream, DatReaderOptions options, DatDirectory directory)
    {
        _stream = stream;
        _ownsStream = ownsStream;
        _options = options;
        _directory = directory;
        Footer = directory.Footer;
        Entries = directory.Entries;
    }

    /// <summary>The parsed directory this archive reads through; archives opened from the same unchanged file may share it (ARC-WORLD-3459).</summary>
    internal DatDirectory Directory => _directory;

    public DatFooter Footer { get; }
    public IReadOnlyList<DatEntry> Entries { get; }

    public static DatArchive Open(string path, DatReaderOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(path);
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            return OpenCore(stream, true, options ?? new DatReaderOptions(), null);
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    /// <summary>ARC-WORLD-3459: opens a file like <see cref="Open(string, DatReaderOptions?)"/>, but a file whose platform identity (the
    /// <see cref="Area.FileStamp"/> read from the open handle: device, inode, size, modification and change times) is the one of an earlier
    /// shared open, and whose parsed directory the given limits admit, reuses that directory instead of parsing the index again. The entries
    /// are immutable and the payload is still read from this archive's own handle. A file that was written, replaced or renamed over since
    /// has another stamp and is parsed afresh; where the system gives no stamp nothing is shared.</summary>
    public static DatArchive OpenShared(string path, DatReaderOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(path);
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            var key = Area.AreaPathStream.TryStamp(stream.SafeFileHandle, out var stamp) ? DatDirectory.Key(Path.GetFullPath(path), stamp) : null;
            return OpenCore(stream, true, options ?? new DatReaderOptions(), key);
        }
        catch { stream.Dispose(); throw; }
    }

    /// <summary>The same for a stream the caller holds on a bound file: <paramref name="path"/> and <paramref name="stamp"/> are its binding.</summary>
    internal static DatArchive OpenBound(Stream stream, DatReaderOptions options, bool leaveOpen, string path, Area.FileStamp stamp)
    {
        try
        {
            if (!stream.CanRead || !stream.CanSeek) throw new ArgumentException("The DAT stream must be readable and seekable.", nameof(stream));
            return OpenCore(stream, !leaveOpen, options, DatDirectory.Key(Path.GetFullPath(path), stamp));
        }
        catch { if (!leaveOpen) stream.Dispose(); throw; }
    }

    /// <summary>Drops every shared directory, so the next open parses again (a smoke that compares a cold load with a reload; a host that changed what is mounted).</summary>
    public static void ForgetSharedDirectories() => DatDirectory.Forget();

    public static DatArchive Open(Stream stream, DatReaderOptions? options = null, bool leaveOpen = false)
    {
        ArgumentNullException.ThrowIfNull(stream);
        try
        {
            if (!stream.CanRead || !stream.CanSeek)
            {
                throw new ArgumentException("The DAT stream must be readable and seekable.", nameof(stream));
            }
            return OpenCore(stream, !leaveOpen, options ?? new DatReaderOptions(), null);
        }
        catch
        {
            if (!leaveOpen)
            {
                stream.Dispose();
            }
            throw;
        }
    }

    /// <summary>The stamp of the file behind the handle the entries are read from; false for a stream that is no file.</summary>
    internal bool TryStamp(out Area.FileStamp stamp)
    {
        lock (_readGate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            stamp = default;
            return _stream is FileStream file && Area.AreaPathStream.TryStamp(file.SafeFileHandle, out stamp);
        }
    }

    public byte[] ReadEntry(DatEntry entry) => ReadEntryCore(entry, null, default);

    internal byte[] ReadEntry(DatEntry entry, IDatEntryAdmission admission, CancellationToken token = default)
        => ReadEntryCore(entry, admission, token);

    /// <summary>The first <paramref name="count"/> bytes of an entry (all of a shorter one), without reading or inflating the rest: for a file whose header alone is asked for. What lies after them is not checked.</summary>
    public byte[] ReadEntryStart(DatEntry entry, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        lock (_readGate)
        {
            CheckReadable(entry);
            var output = new byte[Math.Min(count, (int)entry.DeclaredOutputSize)];
            _stream.Seek(entry.Offset, SeekOrigin.Begin);
            if (entry.Flags == PlainFlag)
            {
                ReadExactly(_stream, output, "entry payload");
                return output;
            }
            var inflater = _inflater ??= new Inflater(noHeader: false);
            inflater.Reset();
            var left = (int)entry.StoredSize; var written = 0;
            try
            {
                while (written < output.Length)
                {
                    var got = inflater.Inflate(output, written, output.Length - written);
                    written += got;
                    if (got > 0) continue;
                    if (!inflater.IsNeedingInput || left == 0) throw new DatFormatException("Zlib stream ends before the bytes asked for.");
                    var piece = new byte[Math.Min(left, StartPieceBytes)];
                    ReadExactly(_stream, piece, "entry payload");
                    left -= piece.Length;
                    inflater.SetInput(piece);
                }
            }
            catch (SharpZipBaseException exception)
            {
                throw new DatFormatException("Zlib stream is malformed.", exception);
            }
            return output;
        }
    }

    private const int StartPieceBytes = 1024;

    private byte[] ReadEntryCore(DatEntry entry, IDatEntryAdmission? admission, CancellationToken token)
    {
        lock (_readGate)
        {
            token.ThrowIfCancellationRequested();
            CheckReadable(entry);

            admission?.Admit(checked(entry.StoredSize + 32L));
            var stored = new byte[(int)entry.StoredSize];
            _stream.Seek(entry.Offset, SeekOrigin.Begin);
            ReadExactly(_stream, stored, "entry payload", token);
            if (entry.Flags == PlainFlag) return stored;
            if (admission is not null)
            {
                // Projection has fixed stack workspace and a bounded sanitized
                // failure envelope. Admit it before traversing untrusted input.
                admission.Admit(DatInflateProjection.BaseEnvelope);
                var envelope = DatInflateProjection.Measure(stored, checked((int)entry.DeclaredOutputSize), token);
                admission.Admit(envelope - DatInflateProjection.BaseEnvelope);
            }
            token.ThrowIfCancellationRequested();
            return InflateExact(stored, checked((int)entry.DeclaredOutputSize), token);
        }
    }

    // What every read of an entry checks before its payload: the archive is open and the entry's own, of a known kind and inside the limits. Called under _readGate.
    private void CheckReadable(DatEntry entry)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(entry);
        if (!ReferenceEquals(entry.Owner, _directory))
        {
            throw new ArgumentException("The entry belongs to a different archive.", nameof(entry));
        }
        if (entry.Flags == DirectoryFlag)
        {
            throw new DatUnsupportedEntryException("Directory metadata records have no supported payload read.");
        }
        if (entry.Flags != PlainFlag && entry.Flags != ZlibFlag)
        {
            throw new DatUnsupportedEntryException($"Unsupported DAT entry flags 0x{entry.Flags:x8}.");
        }
        ValidatePayloadBounds(entry);
        CheckLimit(entry.StoredSize, _options.MaxStoredEntryBytes, "Stored entry size");
        CheckLimit(entry.DeclaredOutputSize, _options.MaxDecodedEntryBytes, "Decoded entry size");
        if (entry.StoredSize > int.MaxValue || entry.DeclaredOutputSize > int.MaxValue)
        {
            throw new DatLimitExceededException("Entry size exceeds the supported in-memory array range.");
        }
        if (entry.Flags == PlainFlag && entry.StoredSize != entry.DeclaredOutputSize)
        {
            throw new DatFormatException("Plain entry stored and declared sizes differ.");
        }
    }

    public void Dispose()
    {
        lock (_readGate)
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true; _inflater = null;
            if (_ownsStream)
            {
                _stream.Dispose();
            }
        }
    }

    // A shared slot holds the directory once some open has parsed it; a later open of the same file takes it without reading the index.
    private static DatArchive OpenCore(Stream stream, bool ownsStream, DatReaderOptions options, string? sharedKey)
    {
        options.Validate();
        if (sharedKey is not null && DatDirectory.Find(sharedKey) is { } known && known.FileLength == stream.Length && known.Admits(options))
            return new(stream, ownsStream, options, known);
        var directory = ParseDirectory(stream, options);
        if (sharedKey is not null) DatDirectory.Add(sharedKey, directory);
        return new(stream, ownsStream, options, directory);
    }

    private static DatDirectory ParseDirectory(Stream stream, DatReaderOptions options)
    {
        var fileLength = stream.Length;
        if (fileLength < FooterSize)
        {
            throw new DatFormatException("DAT footer is truncated.");
        }
        if (fileLength > options.MaxArchiveBytes)
        {
            throw new DatLimitExceededException("Archive exceeds MaxArchiveBytes.");
        }

        Span<byte> footerBytes = stackalloc byte[FooterSize];
        stream.Seek(-FooterSize, SeekOrigin.End);
        ReadExactly(stream, footerBytes, "footer");
        var opaque = footerBytes[..16].ToArray();
        var marker = footerBytes.Slice(16, 4).ToArray();
        if (!marker.AsSpan().SequenceEqual("1TAD"u8))
        {
            throw new DatUnsupportedFormatException("DAT marker is not the supported 1TAD variant.");
        }
        var nameBytesHint = BinaryPrimitives.ReadUInt32LittleEndian(footerBytes.Slice(20, 4));
        var tailBytes = BinaryPrimitives.ReadUInt32LittleEndian(footerBytes.Slice(24, 4));
        if (tailBytes < FooterSize || tailBytes > fileLength)
        {
            throw new DatFormatException("DAT tail-region size is out of bounds.");
        }
        var indexStart = checked(fileLength - tailBytes);
        var indexEnd = checked(fileLength - FooterSize);
        var indexBytes = checked(indexEnd - indexStart);
        if (indexBytes > options.MaxIndexBytes)
        {
            throw new DatLimitExceededException("Index exceeds MaxIndexBytes.");
        }
        if (indexBytes < sizeof(uint))
        {
            throw new DatFormatException("DAT index has no entry count.");
        }

        stream.Seek(indexStart, SeekOrigin.Begin);
        Span<byte> u32 = stackalloc byte[4];
        ReadExactly(stream, u32, "entry count");
        var count = BinaryPrimitives.ReadUInt32LittleEndian(u32);
        if (count > int.MaxValue || count > options.MaxEntryCount)
        {
            throw new DatLimitExceededException("Entry count exceeds reader limits.");
        }
        var minimumEntriesBytes = checked((long)count * 25L);
        if (minimumEntriesBytes > indexEnd - stream.Position)
        {
            throw new DatFormatException("Entry count is physically unreachable from the index.");
        }

        var footer = new DatFooter(opaque, marker, nameBytesHint, tailBytes, indexStart);
        var entries = new List<DatEntry>();
        long totalNameBytes = 0; uint longestName = 0;
        Span<byte> fixedBytes = stackalloc byte[EntryFixedSize];
        for (var ordinal = 0; ordinal < (int)count; ordinal++)
        {
            EnsureRemaining(stream, indexEnd, 4, "entry name length");
            ReadExactly(stream, u32, "entry name length");
            var nameLength = BinaryPrimitives.ReadUInt32LittleEndian(u32);
            if (nameLength == 0)
            {
                throw new DatFormatException("Entry name has zero length.");
            }
            CheckLimit(nameLength, options.MaxNameBytes, "Entry name size");
            totalNameBytes = checked(totalNameBytes + nameLength); if (nameLength > longestName) longestName = nameLength;
            if (totalNameBytes > options.MaxTotalNameBytes)
            {
                throw new DatLimitExceededException("Total entry-name bytes exceed MaxTotalNameBytes.");
            }
            if (nameLength > int.MaxValue)
            {
                throw new DatLimitExceededException("Entry name does not fit in memory.");
            }
            EnsureRemaining(stream, indexEnd, checked((long)nameLength + EntryFixedSize), "entry");
            var rawName = new byte[(int)nameLength];
            ReadExactly(stream, rawName, "entry name");
            if (rawName[^1] != 0)
            {
                throw new DatFormatException("Entry name has no terminal NUL byte.");
            }
            ReadExactly(stream, fixedBytes, "entry fields");
            var entryOpaque = fixedBytes[..4].ToArray();
            var flags = BinaryPrimitives.ReadUInt32LittleEndian(fixedBytes.Slice(4, 4));
            var declaredSize = BinaryPrimitives.ReadUInt32LittleEndian(fixedBytes.Slice(8, 4));
            var storedSize = BinaryPrimitives.ReadUInt32LittleEndian(fixedBytes.Slice(12, 4));
            var offset = BinaryPrimitives.ReadUInt32LittleEndian(fixedBytes.Slice(16, 4));
            if ((flags & DirectoryFlag) == 0)
            {
                var end = checked((long)offset + storedSize);
                if (end > indexStart)
                {
                    throw new DatFormatException("Entry payload intersects the index.");
                }
            }
            entries.Add(new DatEntry(null, ordinal, rawName, entryOpaque, flags, declaredSize, storedSize, offset));
        }
        if (stream.Position != indexEnd)
        {
            throw new DatFormatException("DAT index has trailing bytes.");
        }

        var directory = new DatDirectory(footer, entries.AsReadOnly(), fileLength, indexBytes, (int)count, longestName, totalNameBytes);
        foreach (var entry in entries)
        {
            entry.Owner = directory;
        }
        return directory;
    }

    // ARC-DEV-383: one inflater per archive, reset for each entry. A new Inflater allocates its 32 KiB window and code tables (about 90 KiB
    // with the output scratch), which was most of the 276 MiB the strict build's editor-record pass allocated; reads are serialized by _readGate.
    private Inflater? _inflater;
    private byte[] InflateExact(byte[] stored, int declaredSize, CancellationToken token)
    {
        try
        {
            var inflater = _inflater ??= new Inflater(noHeader: false);
            inflater.Reset();
            inflater.SetInput(stored);
            var output = new byte[declaredSize];
            var scratch = new byte[1];
            var writtenTotal = 0;
            while (writtenTotal < output.Length)
            {
                token.ThrowIfCancellationRequested();
                var written = inflater.Inflate(output, writtenTotal, output.Length - writtenTotal);
                if (written > 0)
                {
                    writtenTotal += written;
                    continue;
                }
                if (inflater.IsFinished)
                {
                    break;
                }
                if (inflater.IsNeedingDictionary)
                {
                    throw new DatFormatException("Zlib stream requires an unsupported dictionary.");
                }
                if (inflater.IsNeedingInput)
                {
                    throw new DatFormatException("Zlib stream is truncated.");
                }
                throw new DatFormatException("Zlib stream made no progress.");
            }

            // A positive-capacity probe drains the trailer and detects output beyond the
            // declared bound without allocating a declaredSize + 1 destination buffer.
            if (writtenTotal == output.Length)
            {
                token.ThrowIfCancellationRequested();
                if (inflater.Inflate(scratch, 0, 1) > 0)
                {
                    throw new DatFormatException("Zlib output exceeds declared length.");
                }
                if (!inflater.IsFinished)
                {
                    if (inflater.IsNeedingDictionary)
                    {
                        throw new DatFormatException("Zlib stream requires an unsupported dictionary.");
                    }
                    if (inflater.IsNeedingInput)
                    {
                        throw new DatFormatException("Zlib stream is truncated.");
                    }
                    throw new DatFormatException("Zlib stream made no progress.");
                }
            }
            if (!inflater.IsFinished || inflater.TotalOut != declaredSize || writtenTotal != declaredSize)
            {
                throw new DatFormatException("Zlib output length differs from declared length.");
            }
            if (inflater.RemainingInput != 0)
            {
                throw new DatFormatException("Zlib stream has trailing data.");
            }
            return output;
        }
        catch (SharpZipBaseException exception)
        {
            throw new DatFormatException("Zlib stream is malformed.", exception);
        }
    }

    private void ValidatePayloadBounds(DatEntry entry)
    {
        var end = checked((long)entry.Offset + entry.StoredSize);
        if (end > Footer.IndexOffset)
        {
            throw new DatFormatException("Entry payload is outside the payload area.");
        }
    }

    private static void EnsureRemaining(Stream stream, long end, long needed, string label)
    {
        if (needed < 0 || stream.Position > end || needed > end - stream.Position)
        {
            throw new DatFormatException($"DAT {label} is truncated.");
        }
    }

    private static void CheckLimit(uint value, uint limit, string label)
    {
        if (value > limit)
        {
            throw new DatLimitExceededException($"{label} exceeds its configured limit.");
        }
    }

    private static void ReadExactly(Stream stream, Span<byte> destination, string label, CancellationToken token = default)
    {
        while (!destination.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var read = stream.Read(destination);
            if (read == 0)
            {
                throw new DatFormatException($"DAT {label} is truncated.");
            }
            destination = destination[read..];
        }
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(DatArchive));
        }
    }
}
