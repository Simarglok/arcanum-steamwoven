namespace Arcanum.World;

/// <summary>Which decimation level the terrain chunks of a view are drawn at, and the limits of their textures (ARC-RENDER-6722).
/// A view that fits at no level is drawn tile by tile, which at a far zoom is tens of thousands of items: on macOS one such frame
/// outlasts the second the engine waits for the GPU, and the engine then writes over uploads the GPU has not read yet (torn ground).</summary>
public static class AreaChunkLevels
{
    public const long MaxBytes = 192L * 1024 * 1024;
    /// <summary>Enough for a 3840 × 2160 view at the smallest zoom, 1/8, also with some chunks split by light; the bytes stay the real limit.</summary>
    public const int MaxChunks = 4096;

    /// <summary>The bytes of one texture of a level, the apron included (ARC-RENDER-3451).</summary>
    public static long TextureBytes(int level) => (long)AreaTerrainChunks.PaddedSide(level) * AreaTerrainChunks.PaddedSide(level) * 4;

    /// <summary>Whether this many textures of one level fit the limits at all.</summary>
    public static bool Fits(int textures, int level) => textures <= MaxChunks && textures * TextureBytes(level) <= MaxBytes;

    /// <summary>The level a view of <paramref name="textures"/> chunk textures is drawn at: <paramref name="exact"/> when it fits, because it
    /// shows the pixels of the tiles themselves; else the coarsest level whose texel is not larger than a screen pixel (a pixel then shows
    /// ground less than one pixel away), or a coarser one if only that fits. Null when none fits.</summary>
    public static int? For(int textures, int exact, double zoom)
    {
        if (Fits(textures, exact)) return exact;
        var level = 1;
        while (level < AreaTerrainChunks.MaxLevel && zoom * (2 << level) <= 1 + 1e-6) level++;
        for (level = Math.Max(level, exact + 1); level <= AreaTerrainChunks.MaxLevel; level++)
            if (Fits(textures, level)) return level;
        return null;
    }
}
