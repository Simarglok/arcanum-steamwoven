using Arcanum.Data.Area;
using Arcanum.Data.Terrain;
using Arcanum.World;

namespace Arcanum.World;

/// <summary>Pre-composed terrain for the area compositor: square world-aligned chunks
/// whose texels are exactly what the per-command terrain draws select under the
/// nearest-sampling rule. Built only when every terrain command is drawn 1:1, opaque
/// (alpha 255, not additive, no Y reflection), in phase 0/1 and samples only fully
/// transparent or fully opaque source texels; otherwise <see cref="TryCreate"/>
/// returns null and the caller keeps per-command drawing.</summary>
public sealed class AreaTerrainChunks
{
    public const int ChunkSize = 512;
    public const int MaxLevel = 3;
    /// <summary>ARC-RENDER-3451: the texels a drawn chunk texture holds past each side of its square (<see cref="ComposePadded"/>); as many as the relit look reads away (ARC-RENDER-2208, <see cref="RelitSurface.Reach"/>).</summary>
    public const int Apron = 2;
    private readonly IReadOnlyList<AreaDrawCommand> _terrain;
    private readonly IReadOnlyDictionary<AreaFrameKey, DecodedAreaFrame> _frames;
    private readonly Dictionary<(int X, int Y), int[]> _chunks;

    private AreaTerrainChunks(IReadOnlyList<AreaDrawCommand> terrain, IReadOnlyDictionary<AreaFrameKey, DecodedAreaFrame> frames,
        Dictionary<(int X, int Y), int[]> chunks)
    { _terrain = terrain; _frames = frames; _chunks = chunks; }

    /// <summary>Chunks that contain terrain.</summary>
    public IReadOnlyCollection<(int X, int Y)> Chunks => _chunks.Keys;
    public int TerrainCommandCount => _terrain.Count;

    // ARC-RENDER-3129: the build (the binary-alpha scan of every distinct terrain crop, about 120 ms on the main map's window) is
    // prepared on the load's worker and found again by the plan's command list, which a plan with a moved spawn shares.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, PreparedChunks> Prepared = new();
    private sealed record PreparedChunks(IReadOnlyDictionary<AreaFrameKey, DecodedAreaFrame> Frames, AreaTerrainChunks? Chunks);

    /// <summary>Builds the chunks now (on any thread) for <see cref="TryCreate(AreaScenePlan, IReadOnlyDictionary{AreaFrameKey, DecodedAreaFrame})"/> to hand back later.</summary>
    public static void Prepare(AreaScenePlan plan, IReadOnlyDictionary<AreaFrameKey, DecodedAreaFrame> frames)
    {
        ArgumentNullException.ThrowIfNull(plan); ArgumentNullException.ThrowIfNull(frames);
        Prepared.AddOrUpdate(plan.Commands, new(frames, TryCreate(plan.Commands, frames)));
    }

    public static AreaTerrainChunks? TryCreate(AreaScenePlan plan, IReadOnlyDictionary<AreaFrameKey, DecodedAreaFrame> frames)
    {
        ArgumentNullException.ThrowIfNull(plan);
        // The prepared build answers for its own frames and for an overlay over them (the overlay only adds frames of other keys).
        if (Prepared.TryGetValue(plan.Commands, out var prepared)
            && (ReferenceEquals(prepared.Frames, frames) || frames is AreaFrameOverlay overlay && ReferenceEquals(overlay.Map, prepared.Frames)))
            return prepared.Chunks;
        return TryCreate(plan.Commands, frames);
    }

    // Command-list seam for synthetic equivalence tests; production passes the plan.
    internal static AreaTerrainChunks? TryCreate(IReadOnlyList<AreaDrawCommand> commands, IReadOnlyDictionary<AreaFrameKey, DecodedAreaFrame> frames)
    {
        ArgumentNullException.ThrowIfNull(commands); ArgumentNullException.ThrowIfNull(frames);
        var terrain = SizedFilter.Kept(commands, command => command.Identity is null);
        // Terrain must precede every body: chunks are drawn first.
        var lastTerrain = -1; var firstBody = int.MaxValue;
        for (var i = 0; i < commands.Count; i++)
            if (commands[i].Identity is null) lastTerrain = i; else firstBody = Math.Min(firstBody, i);
        if (lastTerrain > firstBody) return null;
        var checkedCrops = new HashSet<(AreaFrameKey, TerrainRect)>();
        foreach (var command in terrain)
        {
            if (command.Phase is not (0 or 1) || command.Blended || command.FlipY
                || command.Source.Width != command.Destination.Width || command.Source.Height != command.Destination.Height
                || command.Source.Width <= 0 || command.Source.Height <= 0
                || !frames.TryGetValue(command.Frame, out var frame)
                || frame.Width <= 0 || frame.Height <= 0 || frame.Rgba.Length != (long)frame.Width * frame.Height * 4
                || command.Source.X < 0 || command.Source.Y < 0
                || (long)command.Destination.X + command.Destination.Width > int.MaxValue || (long)command.Destination.Y + command.Destination.Height > int.MaxValue
                || (long)command.Source.X + command.Source.Width > frame.Width || (long)command.Source.Y + command.Source.Height > frame.Height)
                return null;
            if (checkedCrops.Add((command.Frame, command.Source)) && !BinaryAlpha(frame, command.Source)) return null;
        }
        var chunks = new Dictionary<(int X, int Y), List<int>>();
        for (var index = 0; index < terrain.Length; index++)
        {
            var d = terrain[index].Destination;
            for (var cy = FloorDiv(d.Y, ChunkSize); cy <= FloorDiv(checked(d.Y + d.Height - 1), ChunkSize); cy++)
            for (var cx = FloorDiv(d.X, ChunkSize); cx <= FloorDiv(checked(d.X + d.Width - 1), ChunkSize); cx++)
            {
                if (!chunks.TryGetValue((cx, cy), out var list)) chunks.Add((cx, cy), list = []);
                list.Add(index);
            }
        }
        return new(terrain, frames, chunks.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray()));
    }

    /// <summary>The terrain commands composed into one chunk, in plan order (ARC-RENDER-010
    /// uses it to give a chunk its single ambient channel).</summary>
    public IEnumerable<AreaDrawCommand> CommandsIn((int X, int Y) chunk) =>
        _chunks.TryGetValue(chunk, out var indices) ? indices.Select(index => _terrain[index]) : throw new ArgumentOutOfRangeException(nameof(chunk));

    /// <summary>ARC-RENDER-3438: the light channels of one chunk's terrain commands, in enum order. A chunk with more than
    /// one is drawn as one texture per channel (<see cref="Compose"/> with that channel's commands shown).</summary>
    public AreaAmbientChannel[] ChannelsIn((int X, int Y) chunk, IReadOnlyDictionary<AreaVisualKey, AreaAmbientChannel> channels)
    {
        ArgumentNullException.ThrowIfNull(channels);
        return CommandsIn(chunk).Select(command => channels.TryGetValue(command.Visual, out var found)
            ? found : throw new InvalidOperationException("AREA_AMBIENT_VISUAL_REQUIRED")).Distinct().Order().ToArray();
    }

    /// <summary>Terrain chunks whose world square intersects the half-open world rectangle.</summary>
    public IEnumerable<(int X, int Y)> Intersecting(double x, double y, double width, double height)
    {
        if (!(width > 0) || !(height > 0)) yield break;
        var x0 = (int)Math.Floor(x / ChunkSize); var x1 = (int)Math.Floor((x + width) / ChunkSize);
        var y0 = (int)Math.Floor(y / ChunkSize); var y1 = (int)Math.Floor((y + height) / ChunkSize);
        for (var cy = y0; cy <= y1; cy++)
        for (var cx = x0; cx <= x1; cx++)
            if (_chunks.ContainsKey((cx, cy))) yield return (cx, cy);
    }

    /// <summary>Texture side for a decimation level: level k keeps world texels
    /// ≡ 2^(k-1) (mod 2^k), which are the only ones sampled at zoom 2^-k with an integer
    /// raster origin.</summary>
    public static int Side(int level)
    {
        if (level is < 0 or > MaxLevel) throw new ArgumentOutOfRangeException(nameof(level));
        return ChunkSize >> level;
    }

    /// <summary>ARC-RENDER-3451: the side of the texture <see cref="ComposePadded"/> makes: <see cref="Side"/> and the apron on both sides.</summary>
    public static int PaddedSide(int level) => Side(level) + 2 * Apron;

    /// <summary>The draw command for a chunk texture: its world square as destination and
    /// the whole (possibly decimated) texture as source, drawn 1:1 per level.</summary>
    public static AreaDrawCommand Command((int X, int Y) chunk, int level)
    {
        var side = Side(level);
        return new(default, default!, null, new TerrainRect(0, 0, side, side),
            new TerrainRect(checked(chunk.X * ChunkSize), checked(chunk.Y * ChunkSize), ChunkSize, ChunkSize), false, false, 0, 0, 0, 0, 0, 255, false);
    }

    /// <summary>RGBA of one chunk: for each kept world texel, the last terrain command
    /// in plan order whose source texel there is opaque; transparent elsewhere. With
    /// <paramref name="shown"/> (ARC-RENDER-3438) a texel whose last opaque command is not shown is
    /// transparent too, so layers of disjoint command sets share no texel and together make the whole chunk.</summary>
    public byte[] Compose((int X, int Y) chunk, int level, Func<AreaDrawCommand, bool>? shown = null)
    {
        if (!_chunks.TryGetValue(chunk, out var indices)) throw new ArgumentOutOfRangeException(nameof(chunk));
        return Paint(chunk, level, 0, indices, shown);
    }

    /// <summary>ARC-RENDER-3451: the texture a chunk (or one of its channel layers) is drawn from, <see cref="PaddedSide"/> texels a side: <see cref="Compose"/>'s
    /// texels in the middle, with the same alpha, plus what the relit look's neighbourhood reads past a border. A texel that is not drawn from this texture
    /// but has ground (the apron round the square, taken from the neighbouring chunks, and in a layer a texel of another channel) holds that ground's colour
    /// at alpha 0, so no drawn pixel changes; a black one is given blue 1, because colour 0,0,0 at alpha 0 means no ground.</summary>
    public byte[] ComposePadded((int X, int Y) chunk, int level, Func<AreaDrawCommand, bool>? shown = null)
    {
        if (!_chunks.TryGetValue(chunk, out var own)) throw new ArgumentOutOfRangeException(nameof(chunk));
        // The commands that reach the apron, in plan order: the chunk's own and the neighbours' that touch the widened square (one level texel is 2^level world pixels).
        var reach = Apron << level;
        long left = (long)chunk.X * ChunkSize - reach, top = (long)chunk.Y * ChunkSize - reach, size = ChunkSize + 2L * reach;
        var indices = new List<int>(own);
        for (var y = -1; y <= 1; y++)
        for (var x = -1; x <= 1; x++)
        {
            if ((x == 0 && y == 0) || !_chunks.TryGetValue((chunk.X + x, chunk.Y + y), out var beside)) continue;
            foreach (var index in beside)
            {
                var d = _terrain[index].Destination;
                if (d.X < left + size && d.X + (long)d.Width > left && d.Y < top + size && d.Y + (long)d.Height > top) indices.Add(index);
            }
        }
        // A command that crosses a border is listed by both chunks: once is enough.
        indices.Sort();
        var kept = 0;
        for (var i = 0; i < indices.Count; i++)
            if (kept == 0 || indices[kept - 1] != indices[i]) indices[kept++] = indices[i];
        indices.RemoveRange(kept, indices.Count - kept);
        return Paint(chunk, level, Apron, indices, shown);
    }

    // The texels of one chunk, widened by pad texels on every side, painted by the commands of indices in their (plan) order.
    private byte[] Paint((int X, int Y) chunk, int level, int pad, IReadOnlyList<int> indices, Func<AreaDrawCommand, bool>? shown)
    {
        var inner = Side(level); var side = inner + 2 * pad; var step = 1 << level; var phase = level == 0 ? 0 : step >> 1;
        var originX = checked(chunk.X * ChunkSize); var originY = checked(chunk.Y * ChunkSize);
        var rgba = new byte[checked(side * side * 4)];
        foreach (var index in indices)
        {
            var command = _terrain[index]; var frame = _frames[command.Frame];
            var d = command.Destination; var s = command.Source;
            var keep = shown is null || shown(command);
            // Kept texel j covers world originX + j*step + phase (j from -pad to inner + pad - 1); intersect with [d.X, d.X + d.Width).
            var j0 = Math.Max(-pad, CeilDiv(d.X - originX - phase, step)); var j1 = Math.Min(inner + pad, CeilDiv(d.X + d.Width - originX - phase, step));
            var i0 = Math.Max(-pad, CeilDiv(d.Y - originY - phase, step)); var i1 = Math.Min(inner + pad, CeilDiv(d.Y + d.Height - originY - phase, step));
            for (var i = i0; i < i1; i++)
            {
                var sy = s.Y + (originY + i * step + phase - d.Y);
                var row = sy * frame.Width;
                for (var j = j0; j < j1; j++)
                {
                    var offset = originX + j * step + phase - d.X;
                    var sx = command.FlipX ? s.X + s.Width - 1 - offset : s.X + offset;
                    var at = (row + sx) * 4;
                    if (frame.Rgba[at + 3] != 255) continue;
                    var to = ((i + pad) * side + j + pad) * 4;
                    var drawn = keep && (uint)i < (uint)inner && (uint)j < (uint)inner;
                    // A command of another layer covers what this layer had there; a padded texture keeps its colour for the neighbourhood.
                    if (!drawn && pad == 0) { rgba.AsSpan(to, 4).Clear(); continue; }
                    rgba[to] = frame.Rgba[at]; rgba[to + 1] = frame.Rgba[at + 1]; rgba[to + 2] = frame.Rgba[at + 2]; rgba[to + 3] = drawn ? (byte)255 : (byte)0;
                    if (!drawn && (rgba[to] | rgba[to + 1] | rgba[to + 2]) == 0) rgba[to + 2] = 1;
                }
            }
        }
        return rgba;
    }

    private static bool BinaryAlpha(DecodedAreaFrame frame, TerrainRect crop)
    {
        for (var y = crop.Y; y < crop.Y + crop.Height; y++)
        for (var x = crop.X; x < crop.X + crop.Width; x++)
        {
            var alpha = frame.Rgba[(y * frame.Width + x) * 4 + 3];
            if (alpha is not (0 or 255)) return false;
        }
        return true;
    }
    private static int FloorDiv(int value, int divisor) => (int)Math.Floor((double)value / divisor);
    private static int CeilDiv(int value, int divisor) => (int)Math.Ceiling((double)value / divisor);
}
