using System.Buffers.Binary;
using Arcanum.Data.Area;
using Arcanum.Data.Content;

namespace Arcanum.Data.Lighting;

/// <summary>One picture of an object's shadow: the visual record and frame key it is drawn under and its pixels (grey levels, the empty ones transparent).</summary>
public sealed record ObjectShadowFrame(AreaVisualRecord Visual, AreaFrameKeyParts Parts, byte[] Rgba);

/// <summary>What names the picture in the frame repository of a map.</summary>
public readonly record struct AreaFrameKeyParts(int Number, int Rotation, int Distance);

public sealed record ObjectShadowArtResult(LightingFailure Failure, ObjectShadowArt? Art);

/// <summary>
/// The pictures of the shadows under critters and the map that says which one a light casts (ledger R6237-2, R6237-5). A shadow ART is a light ART id (type 9) with bit 0 set: its name in <c>art/light/light.mes</c> plus <c>_s0</c> to
/// <c>_s3</c>, a quarter of the 32 directions each (0x4ED250), eight directions a file and one frame a distance. <c>art/light/shadowmap.bmp</c> holds for each pixel around an object which direction and distance a light there gives.
/// All is read at once; what does not read is a typed failure, and no shadow is drawn then.
/// </summary>
public sealed class ObjectShadowArt
{
    public const string Policy = "steamwoven-object-shadow-v1", MapPath = "art/light/shadowmap.bmp";
    /// <summary>The light ART every installed critter has for its shadow (<c>med_critter</c>, field 5 = 0x90300001).</summary>
    public const int CritterNumber = 6;
    /// <summary>The directions of a shadow, of them in one file, and the distances used.</summary>
    public const int Rotations = 32, FileRotations = 8, Distances = 7;
    /// <summary>The size of the shadow map, the reach of a light's shadow around the object.</summary>
    public const int MapWidth = 383, MapHeight = 183;
    private const int MaxSide = 1024;

    private readonly IReadOnlyDictionary<AreaFrameKeyParts, ObjectShadowFrame> _frames;
    private readonly byte[] _map;

    /// <param name="frames">The pictures, every one of the critters' ART.</param>
    /// <param name="map">The shadow map's values, the top row first.</param>
    public ObjectShadowArt(IEnumerable<ObjectShadowFrame> frames, byte[] map)
    {
        ArgumentNullException.ThrowIfNull(frames); ArgumentNullException.ThrowIfNull(map);
        if (map.Length != MapWidth * MapHeight) throw new ArgumentException("The shadow map has another size.", nameof(map));
        _frames = frames.ToDictionary(frame => frame.Parts); _map = map;
    }

    /// <summary>Whether the map has pictures for this light ART number.</summary>
    public bool Has(int number) => _frames.ContainsKey(new(number, 0, 0));

    /// <summary>The picture for a direction (0 to 31) and a distance (0 to 6).</summary>
    public ObjectShadowFrame Frame(int number, int rotation, int distance) => _frames[new(number, rotation, distance)];

    /// <summary>The map's value for a light this far right of and below the object's anchor; 0 for one out of reach.</summary>
    public int MapAt(long right, long below)
    {
        long x = right + MapWidth / 2, y = below + MapHeight / 2;
        return x is < 0 or >= MapWidth || y is < 0 or >= MapHeight ? 0 : _map[y * MapWidth + x];
    }

    public static ObjectShadowArtResult Load(ContentStack stack, int number = CritterNumber)
    {
        ArgumentNullException.ThrowIfNull(stack);
        var files = new AreaLightingReader.StackFiles(stack);
        var failure = files.Read("art/light/light.mes", ContentLoadPhase.GameStart, out var namesBytes);
        if (failure != LightingFailure.None) return new(failure, null);
        failure = LightingMes.TryParse(namesBytes, out var names);
        if (failure != LightingFailure.None) return new(failure, null);
        if (!names.TryGetValue(number, out var raw)) return new(LightingFailure.LightArtNotCatalogued, null);
        if (AreaLightingReader.SafeName(raw) is not { } file) return new(LightingFailure.UnsafeResourceName, null);
        failure = files.Read(MapPath, ContentLoadPhase.GameStart, out var bitmap);
        if (failure != LightingFailure.None) return new(failure, null);
        if (ReadMap(bitmap) is not { } map) return new(LightingFailure.LightArtUnsupported, null);
        var frames = new List<ObjectShadowFrame>(Rotations * Distances);
        for (var part = 0; part < Rotations / FileRotations; part++)
        {
            var name = $"art/light/{file.ToLowerInvariant()}_s{part}.art";
            failure = files.Read(name, ContentLoadPhase.ModuleLoaded, out var bytes);
            if (failure != LightingFailure.None) return new(failure, null);
            if (!Decode(number, part, name, bytes, frames)) return new(LightingFailure.LightArtUnsupported, null);
        }
        return new(LightingFailure.None, new(frames, map));
    }

    private static bool Decode(int number, int part, string name, byte[] bytes, List<ObjectShadowFrame> frames)
    {
        try
        {
            var header = ArtDecoder.Inspect(bytes).Header;
            if (header.PhysicalGroupCount != FileRotations || header.FramesPerGroup < 1) return false;
            var payload = LightingMes.Hash(bytes);
            var entry = new AreaEntryIdentity(new(AreaSourceRole.Loose, -1), 0, 0, 0, 0, 0, LightingMes.Hash(System.Text.Encoding.ASCII.GetBytes(name)));
            for (var group = 0; group < FileRotations; group++)
                for (var distance = 0; distance < Distances; distance++)
                {
                    // A frame past the ART's last is its first (0x502C40).
                    var frame = distance < header.FramesPerGroup ? distance : 0;
                    var decoded = ArtDecoder.Decode(bytes, new ArtFrameSelection(group, frame, 0));
                    if (decoded.Width is <= 0 or > MaxSide || decoded.Height is <= 0 or > MaxSide) return false;
                    var rotation = part * FileRotations + group;
                    var rgba = decoded.Rgba.ToArray();
                    var id = 9u << 28 | (uint)number << 19 | (uint)frame << 12 | (uint)group << 9 | (uint)rotation << 4 | 1;
                    var visual = new AreaVisualRecord(new(AreaSourceKind.Static, new("object-shadow", 0, 0), (number * Rotations + rotation) * Distances + distance, Policy), id, id, entry, payload, bytes.Length, group,
                        group, group, frame, 0, decoded.EffectivePaletteSlot, false, decoded.Width, decoded.Height, decoded.Frame.HotX, decoded.Frame.HotY, decoded.Frame.OffsetX, decoded.Frame.OffsetY, 0, 0, 100,
                        decoded.Frame.EncodedPayloadLength, rgba.Length, LightingMes.Hash(rgba), Policy);
                    frames.Add(new(visual, new(number, rotation, distance), rgba));
                }
            return true;
        }
        catch (Exception error) when (error is ArtException or ArgumentException) { return false; }
    }

    // An uncompressed Windows bitmap of 8 bits: the values themselves, not the colours of its palette.
    private static byte[]? ReadMap(ReadOnlySpan<byte> file)
    {
        if (file.Length < 54 || file[0] != (byte)'B' || file[1] != (byte)'M') return null;
        int Int(ReadOnlySpan<byte> from, int at) => BinaryPrimitives.ReadInt32LittleEndian(from[at..]);
        int data = Int(file, 10), width = Int(file, 18), height = Int(file, 22);
        const int stride = (MapWidth + 3) / 4 * 4;
        if (width != MapWidth || Math.Abs((long)height) != MapHeight || BinaryPrimitives.ReadInt16LittleEndian(file[28..]) != 8 || Int(file, 30) != 0
            || data < 54 || (long)data + stride * MapHeight > file.Length) return null;
        var map = new byte[MapWidth * MapHeight];
        for (var row = 0; row < MapHeight; row++)
            file.Slice(data + stride * (height < 0 ? row : MapHeight - 1 - row), MapWidth).CopyTo(map.AsSpan(row * MapWidth));
        return map;
    }
}
