using System.Buffers.Binary;
using System.Text;
using Arcanum.Data;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// Public synthetic 1TAD/ART producer for exercising the production actor
/// source boundary. It deliberately creates real archives rather than a parser
/// double: the resource has the human profile's idle and walk ordinals (2667/2668).
/// </summary>
internal sealed class SyntheticActorSourceFixture : IDisposable
{
    private readonly byte[] _resourceBytes;
    private readonly DatReaderOptions? _resourceOptions;
    private TrackingMemoryStream? _openedResource;

    private SyntheticActorSourceFixture(byte[] resourceBytes, DatReaderOptions? resourceOptions)
    {
        _resourceBytes = resourceBytes;
        _resourceOptions = resourceOptions;
    }

    public int ResourceDisposeCount => _openedResource?.DisposeCount ?? 0;

    private static ActorDiagnosticResource Idle => ActorDiagnosticProfile.HumanFixed.Idle;
    private static ActorDiagnosticResource Walk => ActorDiagnosticProfile.HumanFixed.Walk;

    public static SyntheticActorSourceFixture Create(bool invalidIdleArt = false, bool missingIdle = false, int? idleFrames = null,
        int? walkFrames = null, int? idleFps = null, int? walkFps = null, int? resourceEntryCount = null, bool missingWalk = false,
        bool swapActionPayloads = false, int? physicalGroupCount = null, bool absentPalette = false,
        bool invalidPalette = false, int? substituteIdleResourceOrdinal = null, DatReaderOptions? resourceOptions = null)
    {
        var groups = physicalGroupCount ?? Idle.PhysicalGroups;
        var idle = (Frames: idleFrames ?? Idle.FramesPerGroup, Fps: idleFps ?? Idle.RawFramesPerSecond);
        var walk = (Frames: walkFrames ?? Walk.FramesPerGroup, Fps: walkFps ?? Walk.RawFramesPerSecond);
        if (swapActionPayloads) (idle, walk) = (walk, idle);
        var defaultResourceEntryCount = substituteIdleResourceOrdinal is int substitute ? substitute + 1
            : missingIdle ? Idle.Ordinal : missingWalk ? Walk.Ordinal : Walk.Ordinal + 1;
        var resource = Dat(resourceEntryCount ?? defaultResourceEntryCount, ordinal =>
        {
            if (ordinal == Idle.Ordinal && !missingIdle && substituteIdleResourceOrdinal is null)
                return invalidIdleArt ? [1] : Art(idle.Frames, idle.Fps, groups, absentPalette, invalidPalette);
            if (ordinal == Walk.Ordinal && !missingWalk)
                return Art(walk.Frames, walk.Fps, groups, absentPalette, invalidPalette);
            if (ordinal == substituteIdleResourceOrdinal)
                return Art(idle.Frames, idle.Fps, groups, absentPalette, invalidPalette);
            return Array.Empty<byte>();
        });
        return new SyntheticActorSourceFixture(resource, resourceOptions);
    }

    public ActorDiagnosticSourceOperation CreateOperation()
        => new(() =>
        {
            _openedResource = new TrackingMemoryStream(_resourceBytes);
            return DatArchive.Open(_openedResource, _resourceOptions);
        });

    public ActorDiagnosticPlacementInput Input(ActorDiagnosticAction action = ActorDiagnosticAction.Idle, int facing = 0, int frame = 0)
        => new(0, 0, 0, 0, 0, 0, ActorDiagnosticRenderBranch.NormalUncached, 100, false, action, facing, frame,
            1, 1, 0, 0, 0, 0);

    public void Dispose() { }

    private static byte[] Art(int framesPerGroup, int fps, int physicalGroupCount, bool absentPalette, bool invalidPalette)
    {
        const int headerBytes = 132;
        const int paletteBytes = 1024;
        const int frameHeaderBytes = 28;
        if (physicalGroupCount != 1 && physicalGroupCount != Idle.PhysicalGroups) throw new ArgumentOutOfRangeException(nameof(physicalGroupCount));
        if (invalidPalette) return new byte[headerBytes + 16];
        var total = physicalGroupCount * framesPerGroup;
        var table = headerBytes + (absentPalette ? 0 : paletteBytes);
        var payload = table + (total * frameHeaderBytes);
        var bytes = new byte[payload + total];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, physicalGroupCount == 1 ? 1u : 0u);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), fps);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8), 8);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12 + Idle.Palette * 4), absentPalette ? 0u : 1u);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(32), framesPerGroup);
        if (!absentPalette)
        {
            bytes[headerBytes + 4] = 255;
            bytes[headerBytes + 5] = 255;
            bytes[headerBytes + 6] = 255;
            bytes[headerBytes + 7] = 255;
        }
        for (var index = 0; index < total; index++)
        {
            var frame = table + (index * frameHeaderBytes);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(frame), 1);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(frame + 4), 1);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(frame + 8), 1);
            bytes[payload + index] = 1;
        }
        return bytes;
    }

    private static byte[] Dat(int entryCount, Func<int, byte[]> payloadFor)
    {
        var payloads = Enumerable.Range(0, entryCount).Select(payloadFor).ToArray();
        using var output = new MemoryStream();
        var offsets = new uint[entryCount];
        for (var index = 0; index < entryCount; index++)
        {
            offsets[index] = checked((uint)output.Position);
            output.Write(payloads[index]);
        }
        using var table = new MemoryStream();
        WriteU32(table, checked((uint)entryCount));
        for (var ordinal = 0; ordinal < entryCount; ordinal++)
        {
            var name = Encoding.ASCII.GetBytes($"f{ordinal}\0");
            WriteU32(table, checked((uint)name.Length));
            table.Write(name);
            table.Write(new byte[4]);
            WriteU32(table, 1);
            WriteU32(table, checked((uint)payloads[ordinal].Length));
            WriteU32(table, checked((uint)payloads[ordinal].Length));
            WriteU32(table, offsets[ordinal]);
        }
        table.Position = 0;
        table.CopyTo(output);
        output.Write(new byte[16]);
        output.Write("1TAD"u8);
        WriteU32(output, checked((uint)entryCount));
        WriteU32(output, checked((uint)(table.Length + 28)));
        return output.ToArray();
    }

    private static void WriteU32(Stream stream, uint value)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        stream.Write(bytes);
    }

    private sealed class TrackingMemoryStream(byte[] bytes) : MemoryStream(bytes, writable: false)
    {
        public int DisposeCount { get; private set; }
        protected override void Dispose(bool disposing)
        {
            if (disposing) DisposeCount++;
            base.Dispose(disposing);
        }
    }
}

internal static class ActorSourceOperationSeam
{
    /// <summary>The production entry (<c>ExecuteWithBudget</c>) under the default load budget, on the human profile; the synthetic
    /// ARTs cannot match its original metadata commitment.</summary>
    internal static ActorDiagnosticLoad Execute(this ActorDiagnosticSourceOperation operation, ActorDiagnosticPlacementInput input,
        int alreadyRetainedCount, long alreadyCheckedRgbaBytes, TerrainViewerProgress progress, CancellationToken cancellationToken,
        Action<int>? retainedFrameCheckpoint = null)
        => operation.ExecuteWithBudget(input, alreadyRetainedCount, alreadyCheckedRgbaBytes, progress, cancellationToken,
            TerrainLoadBudget.Default, point => retainedFrameCheckpoint?.Invoke(point.RetainedCount),
            ActorDiagnosticProfile.HumanFixed, authenticateOriginalMetadata: false);
}
