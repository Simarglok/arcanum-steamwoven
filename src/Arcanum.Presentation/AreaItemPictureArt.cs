using Arcanum.Data;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Hd;

namespace Arcanum.Presentation;

/// <summary>
/// Reads one item picture (<c>art/item/&lt;file&gt;</c>, its only frame) in one palette, with the identity an HD pack knows it by. The client and the importer of HD item pictures read it here, so both make
/// the same key. (ARC-UI-6180)
/// </summary>
public static class AreaItemPictureArt
{
    /// <summary>The largest file read.</summary>
    public const int MaxFileBytes = 4 * 1048576;

    /// <summary>The picture, or null with the reason. <paramref name="palette"/> is the slot of the art id; the picture carries the slot in effect (a file without that slot is drawn with slot 0).</summary>
    public static (HdItemLegacy? Picture, string Detail) Read(ContentStack stack, string path, int palette, int maxFileBytes, long maxRgbaBytes = long.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(stack); ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var winner = stack.Resolve(path).Winner;
        if (winner is null && AreaObjectArt.CorrectedItemFile(path) is { } corrected) (path, winner) = (corrected, stack.Resolve(corrected).Winner);
        if (winner is null) return (null, $"{path} missing");
        if (winner.Length > maxFileBytes) return (null, $"{path} {winner.Length} bytes");
        var read = stack.Read(winner);
        if (read.Status != ContentReadStatus.Read || read.Bytes is not { } bytes) return (null, $"{path} {read.Status}");
        try
        {
            var options = new ArtDecoderOptions { MaxInputBytes = maxFileBytes, MaxEncodedFrameBytes = maxFileBytes, AllowTrailingBytes = true };
            var decoded = ArtDecoder.Decode(bytes, new ArtFrameSelection(0, 0, palette), options);
            if (decoded.Rgba.Count > maxRgbaBytes) return (null, $"{path}: no room left for its pixels");
            return (new(HdInterfaceKey.Identity(path, bytes), decoded.EffectivePaletteSlot, decoded.Width, decoded.Height, [.. decoded.Rgba]), $"{path} {decoded.Width}×{decoded.Height}");
        }
        catch (Exception error) when (error is ArtException or ArgumentException)
        {
            return (null, $"{path} {error.GetType().Name}");
        }
    }
}
