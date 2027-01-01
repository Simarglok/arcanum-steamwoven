using Arcanum.Data.Characters;
using Arcanum.Data.Hd;
using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-RENDER-3106: the texture of a town-map tile the viewer read from the game (<c>townmap/&lt;town&gt;/&lt;town&gt;NNNNNN.bmp</c>, 64 × 32). The tile's pixels are decoded by
/// <see cref="PortraitBitmap"/> (the pixels the HD pack's <c>townmap</c> entries are bound to), the texture keeps the tile's own size, so the grid of the town map (<c>AreaTownMapPlan</c>,
/// the scroll, <c>ToPixel</c>, the fog cell, the clicks) stays in the original's coordinates whatever the pack holds, and with the HD setting on and a pack entry for that tile
/// (<see cref="HdTownMapKey"/>) the same texture draws the pack's redraw into the same 64 × 32 rectangle, from the area copy of the window's device scale
/// (<see cref="HdInterfaceTexture.AreaFirst"/>): the redraw is 256 × 128 and a 1:1 draw of it on a 1080p screen (0.45 device pixels per picture pixel) rings. A tile the pack has no usable redraw
/// for draws as it always did; a tile the reader does not take, or one that is not 64 × 32 (a mod's), is decoded by Godot as before and has no HD question.
/// </summary>
public static class TownMapHd
{
    /// <summary>The texture of a read tile (<paramref name="path"/> is its <c>townmap/&lt;town&gt;/&lt;town&gt;NNNNNN.bmp</c>, null when unknown), or null when it did not decode.</summary>
    /// <param name="shared">The textures of the town's tiles so far: a tile that looks like one of them, and whose redraw is the same file of the pack, gets that one.</param>
    internal static Texture2D? Texture(string? path, byte[] bytes, TownMapSharedTiles? shared = null)
    {
        if (path is not null && HdTownMapKey.TryPath(path, out _) && PortraitBitmap.Decode(bytes) is { Width: HdTownMapKey.TileWidth, Height: HdTownMapKey.TileHeight } bitmap)
        {
            var query = HdTownMapKey.Query(path, bitmap.Width, bitmap.Height, bitmap.Rgba);
            if (shared?.Find(query) is { } same) return same;
            if (InterfaceHd.Texture(UiSourceArtNames.Note(new AreaInterfaceFrame(bitmap.Width, bitmap.Height, bitmap.Rgba, Hd: query), System.IO.Path.GetFileName(path))) is { } texture)
            {
                if (texture is HdInterfaceTexture hd) { hd.AreaFirst = true; shared?.Keep(query, hd); }
                return texture;
            }
        }
        using HeldImage image = new Image();
        if (image.Value.LoadBmpFromBuffer(bytes) != Error.Ok || image.Value.IsEmpty()) return null;
        image.Value.Convert(Image.Format.Rgba8);
        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>The smoke's check of one drawn town-map tile against <paramref name="pack"/>: the texture keeps 64 × 32, and when the pack holds an entry for exactly this tile (same path key
    /// and Legacy pixels) the texture draws HD (from the pack's redraw or the area copy of the scale it claims now: while that pends an earlier scale's copy keeps drawing, ARC-DEV-3698). A texture with no HD question, or a tile the pack has no entry for, is fine and says so.</summary>
    internal static (bool Ok, string Detail) Check(Texture2D? texture, HdPack pack)
    {
        if (texture is not HdInterfaceTexture hd || hd.FrameForBoard?.Hd is not { } query) return (true, "no HD question for this tile");
        if (hd.GetWidth() != HdTownMapKey.TileWidth || hd.GetHeight() != HdTownMapKey.TileHeight) return (false, $"size {hd.GetWidth()}x{hd.GetHeight()}, expected {HdTownMapKey.TileWidth}x{HdTownMapKey.TileHeight}");
        if (!pack.Entries.Any(e => e.Kind == HdEntryKind.TownMap && e.Key == query.Key && e.Legacy == query.Legacy)) return (true, "the pack has no entry for this tile: Legacy");
        if (!hd.IsHd) return (false, "the pack holds an entry for this tile but the texture does not draw HD");
        if (!hd.IsAreaResampled) return hd.HdScale == pack.Scale ? (true, "HD") : (false, "the pack holds an entry for this tile but the texture does not draw HD");
        var claimed = hd.ScaleSource is { } source ? InterfaceHd.DirectScaleFirst(source(), pack.Scale) : null;
        return hd.AreaScale == claimed ? (true, "HD") : (false, $"the tile draws the area copy of scale {hd.AreaScale}, its window claims {claimed}");
    }
}

/// <summary>The tiles of one town that one file of the HD pack redraws (the same black, sea or forest tile many times): one texture for all of them, so the file is read, decoded and
/// resampled once. It speaks for the pack it was asked with; with another one (<see cref="Stale"/>) the town's textures are made anew. Main thread.</summary>
internal sealed class TownMapSharedTiles
{
    private readonly Dictionary<(string File, string Legacy), HdInterfaceTexture> _held = [];
    private readonly HashSet<HdInterfaceTexture> _seen = new(ReferenceEqualityComparer.Instance);
    private HdPack? _pack;

    /// <summary>A texture held here stands for tiles of a pack that is no longer the active one.</summary>
    internal bool Stale => _held.Count > 0 && !ReferenceEquals(_pack, InterfaceHd.Pack);

    internal HdInterfaceTexture? Find(HdSpriteQuery query) => !Stale && Key(query) is { } key ? _held.GetValueOrDefault(key) : null;

    internal void Keep(HdSpriteQuery query, HdInterfaceTexture texture)
    {
        if (Stale || Key(query) is not { } key) return;
        _pack = InterfaceHd.Pack;
        _held[key] = texture;
    }

    /// <summary>True the first time the town takes this texture, for what is done once to each.</summary>
    internal bool IsNew(HdInterfaceTexture texture) => _seen.Add(texture);

    internal void Clear() { _held.Clear(); _seen.Clear(); }

    private static (string File, string Legacy)? Key(HdSpriteQuery query) => InterfaceHd.Pack?.SharedFile(query) is { } file ? (file, query.Legacy.RgbaSha256) : null;
}
