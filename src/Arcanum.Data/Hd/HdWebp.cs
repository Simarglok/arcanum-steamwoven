using System.Buffers.Binary;

namespace Arcanum.Data.Hd;

/// <param name="Lossless">A VP8L picture: its pixels are exactly those it was made from.</param>
public sealed record HdWebpHeader(int Width, int Height, bool Lossless);
public sealed record HdWebpHeaderResult(HdPngStatus Status, HdWebpHeader? Header, string? Detail = null);

/// <summary>Turns a whole WebP file whose header <see cref="HdWebp.ReadHeader"/> has accepted into straight RGBA of that size, row by row; null when the data is damaged.
/// The program gives it (the game: the engine's own libwebp), so this project needs no codec. It is called from several threads at once.</summary>
public delegate byte[]? HdWebpDecoder(byte[] webp);

/// <summary>The WebP profile an HD pack of version 2 may store (docs/formats/hd-pack.md, "Frame files"): one still picture, lossy or lossless, and nothing else. The file
/// is untrusted, and the decoder behind <see cref="HdWebpDecoder"/> takes its size from the same bytes, so everything that says a size is read here first: the RIFF size is the
/// file's, the chunks fill it exactly, and the canvas and the picture in it agree. Animation, colour profiles, metadata and unknown chunks are refused.</summary>
public static class HdWebp
{
    /// <summary>The longest side the format can hold; a bigger picture stays a PNG.</summary>
    public const int MaxSide = 16383;
    private const int ChunkHeader = 8, CanvasBytes = 10, AlphaFlag = 0x10;

    /// <summary>Checks the container and the head of the picture; no pixel is decoded and nothing is allocated for the picture.</summary>
    public static HdWebpHeaderResult ReadHeader(ReadOnlySpan<byte> webp)
    {
        if (webp.Length < 12 + ChunkHeader || !webp[..4].SequenceEqual("RIFF"u8) || !webp[8..12].SequenceEqual("WEBP"u8)) return Malformed("signature");
        if (BinaryPrimitives.ReadUInt32LittleEndian(webp[4..]) + 8L != webp.Length) return Malformed("the file is longer or shorter than it says");
        var at = 12;
        if (!Chunk(webp, ref at, out var name, out var data)) return Malformed("chunk length");
        (int Width, int Height)? canvas = null;
        var (wantsAlpha, hasAlpha) = (false, false);
        if (name.SequenceEqual("VP8X"u8))
        {
            if (data.Length != CanvasBytes) return Malformed("VP8X length");
            if ((data[0] & ~AlphaFlag) != 0 || data[1] != 0 || data[2] != 0 || data[3] != 0) return Unsupported("animation, colour profile or metadata");
            (wantsAlpha, canvas) = (data[0] != 0, (1 + Int24(data[4..]), 1 + Int24(data[7..])));
            if (!Chunk(webp, ref at, out name, out data)) return Malformed("no picture");
            if (name.SequenceEqual("ALPH"u8))
            {
                // Two reserved bits, then how the alpha was prepared, filtered and packed (0 raw, 1 lossless).
                if (!wantsAlpha || data.Length < 2 || (data[0] & 0xC0) != 0 || (data[0] & 0x03) > 1) return Malformed("ALPH");
                hasAlpha = true;
                if (!Chunk(webp, ref at, out name, out data)) return Malformed("no picture");
            }
        }
        HdWebpHeader header;
        if (name.SequenceEqual("VP8L"u8))
        {
            if (hasAlpha) return Malformed("ALPH beside a lossless picture");
            if (data.Length < 6 || data[0] != 0x2F) return Malformed("VP8L signature");
            var bits = BinaryPrimitives.ReadUInt32LittleEndian(data[1..]);
            if (bits >> 29 != 0) return Unsupported("VP8L version");
            header = new((int)(bits & 0x3FFF) + 1, (int)(bits >> 14 & 0x3FFF) + 1, true);
        }
        else if (name.SequenceEqual("VP8 "u8))
        {
            if (wantsAlpha != hasAlpha) return Malformed("the alpha it promises is missing");
            // A key frame that is shown: 3 bytes with the size of the first partition, the start code, and the two sides of 14 bits each.
            if (data.Length < 11 || data[3] != 0x9D || data[4] != 0x01 || data[5] != 0x2A) return Malformed("VP8 start code");
            var tag = data[0] | data[1] << 8 | data[2] << 16;
            if ((tag & 1) != 0 || (tag >> 1 & 7) > 3 || (tag >> 4 & 1) == 0 || tag >> 5 > data.Length - 10) return Malformed("VP8 frame tag");
            int width = BinaryPrimitives.ReadUInt16LittleEndian(data[6..]), height = BinaryPrimitives.ReadUInt16LittleEndian(data[8..]);
            if (width >> 14 != 0 || height >> 14 != 0) return Unsupported("VP8 scaling");
            header = new(width, height, false);
        }
        else return Unsupported("a chunk that is no picture");
        if (at != webp.Length) return Unsupported("chunks after the picture");
        if (header.Width == 0 || header.Height == 0) return Malformed("no size");
        if (canvas is { } size && size != (header.Width, header.Height)) return Malformed("the picture has another size than its canvas");
        return new(HdPngStatus.Decoded, header);
    }

    /// <summary>One chunk and the zero byte that fills an odd one; false when it does not lie inside the file.</summary>
    private static bool Chunk(ReadOnlySpan<byte> webp, ref int at, out ReadOnlySpan<byte> name, out ReadOnlySpan<byte> data)
    {
        name = data = default;
        if (webp.Length - at < ChunkHeader) return false;
        var length = BinaryPrimitives.ReadUInt32LittleEndian(webp[(at + 4)..]);
        if (at + ChunkHeader + (long)length + (length & 1) > webp.Length) return false;
        name = webp.Slice(at, 4);
        data = webp.Slice(at + ChunkHeader, (int)length);
        at += ChunkHeader + (int)length;
        return (length & 1) == 0 || webp[at++] == 0;
    }

    private static int Int24(ReadOnlySpan<byte> data) => data[0] | data[1] << 8 | data[2] << 16;
    private static HdWebpHeaderResult Malformed(string detail) => new(HdPngStatus.Malformed, null, detail);
    private static HdWebpHeaderResult Unsupported(string detail) => new(HdPngStatus.Unsupported, null, detail);
}
