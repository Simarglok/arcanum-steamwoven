using Arcanum.Data.Area;
using Arcanum.Data.Lighting;
using Arcanum.Simulation;

namespace Arcanum.World;

/// <summary>
/// ARC-RENDER-5680 (ledger WO5, WO11): the pixel offsets a moved body's light was last sampled at. The original keeps an object's colour (flag 0x2000000) while a walk only writes its
/// offsets (0x444270 mode 0 with the setting "object lighting" at its default 1) and samples it again at the first draw after a change of tile, after a light that reaches its tile moved,
/// took its next frame or was switched (0x43A6D0), and after a change of the ambient (0x4DDD90). So a walking critter has the colour of the edge it entered its tile at, also when it stops
/// in the tile. The colour itself is not kept: with the same tile, lights and ambient the same offsets give the same colour.
/// </summary>
public sealed class AreaHeldLight
{
    private readonly record struct Held(long CellX, long CellY, AmbientPair Pair, int Lights, int OffsetX, int OffsetY);
    private readonly Dictionary<AreaObjectKey, Held> _held = new();

    public int Count => _held.Count;
    /// <summary>How often new offsets were taken, for a check of how often a body is lit anew.</summary>
    public long Samples { get; private set; }

    /// <summary>The offsets the body is lit at now, standing on the world cell with <paramref name="offsetX"/> and <paramref name="offsetY"/>: these when something asked for a new
    /// colour since the last call (or the body is new), else the ones of the last sample.</summary>
    [OriginalFunction(0x444270, OriginalFunctionScope.Partial)]
    public (int X, int Y) Offsets(AreaObjectKey body, long cellX, long cellY, int offsetX, int offsetY, AreaLocalLighting lighting, AmbientPair pair)
    {
        ArgumentNullException.ThrowIfNull(lighting);
        var now = new Held(cellX, cellY, pair, lighting.LightsNear(cellX, cellY), offsetX, offsetY);
        if (_held.TryGetValue(body, out var last) && last with { OffsetX = offsetX, OffsetY = offsetY } == now) return (last.OffsetX, last.OffsetY);
        _held[body] = now; Samples++;
        return (offsetX, offsetY);
    }

    /// <summary>Forgets every body <paramref name="keep"/> refuses.</summary>
    public void Prune(Func<AreaObjectKey, bool> keep)
    {
        ArgumentNullException.ThrowIfNull(keep);
        foreach (var body in _held.Keys.Where(body => !keep(body)).ToArray()) _held.Remove(body);
    }

    public void Clear() => _held.Clear();
}
