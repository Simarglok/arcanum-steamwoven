using Arcanum.Data.Hd;
using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>The WebP decoder of the game: the libwebp the engine itself carries (BSD licence, docs/formats/hd-pack.md), so the readers in <c>Arcanum.Data</c> need none.
/// Everything that opens an HD pack in the game passes <see cref="Pack"/>.</summary>
internal static class GodotWebp
{
    /// <summary>The options a pack is opened with.</summary>
    internal static HdPackOptions Pack { get; } = new() { Webp = Decode };

    /// <summary>The straight RGBA of a WebP file whose header was checked before; null when the engine cannot decode it. Any thread.</summary>
    internal static byte[]? Decode(byte[] webp)
    {
        using var image = Load(webp);
        return image?.GetData();
    }

    /// <summary>A part of the baked kit stored as WebP, as RGBA8; null with <paramref name="problem"/>. Only the lossless kind is taken, because a part is drawn pixel by pixel,
    /// and its size is compared with the manifest before anything is decoded.</summary>
    internal static Image? KitPart(string path, SteamwovenKitPart part, out string problem)
    {
        problem = "";
        var limit = 4L * part.Width * part.Height + 4096; // a lossless picture is never bigger than its pixels
        if (new System.IO.FileInfo(path).Length > limit) { problem = "the file is bigger than its pixels"; return null; }
        var bytes = System.IO.File.ReadAllBytes(path);
        var (status, header, detail) = HdWebp.ReadHeader(bytes);
        if (header is null) { problem = $"WebP {status}: {detail}"; return null; }
        if (!header.Lossless) { problem = "the WebP is not lossless"; return null; }
        if (header.Width != part.Width || header.Height != part.Height) { problem = $"the file is not {part.Width} x {part.Height}"; return null; }
        if (Load(bytes) is { } image) return image;
        problem = "the WebP does not decode";
        return null;
    }

    private static Image? Load(byte[] webp)
    {
        var image = new Image();
        if (image.LoadWebpFromBuffer(webp) == Error.Ok && !image.IsEmpty())
        {
            if (image.GetFormat() != Image.Format.Rgba8) image.Convert(Image.Format.Rgba8);
            return image;
        }
        image.Dispose();
        return null;
    }
}
