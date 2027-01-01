using System.Buffers.Binary;
using System.Text;
using System.Text.Json.Nodes;
using Arcanum.Data.Hd;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Data.Tests.Hd;

/// <summary>Packs of version 2: WebP pictures beside PNG and one file for several entries. The pictures here have real heads and no pixels; a stand-in decoder knows them by their hash,
/// and the engine's own decoder is tried in the viewer's self-test.</summary>
[TestClass]
public sealed class HdWebpTests
{
    private string _root = null!;
    private readonly Dictionary<string, byte[]> _pixels = [];
    private int _decoded;

    [TestInitialize]
    public void Create() => Directory.CreateDirectory(_root = Path.Combine(Path.GetTempPath(), "arc-hd-webp-" + Guid.NewGuid().ToString("N")));

    [TestCleanup]
    public void Remove() => Directory.Delete(_root, recursive: true);

    private static byte[] Chunk(string name, byte[] data)
    {
        var size = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(size, data.Length);
        return [.. Encoding.ASCII.GetBytes(name), .. size, .. data, .. new byte[data.Length & 1]];
    }

    private static byte[] Riff(params byte[][] chunks)
    {
        byte[] body = [.. "WEBP"u8, .. chunks.SelectMany(c => c)];
        return [.. Chunk("RIFF", body)];
    }

    private static byte[] Lossless(int width, int height, byte seed = 0, int version = 0)
    {
        var bits = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bits, (uint)(width - 1) | (uint)(height - 1) << 14 | 1u << 28 | (uint)version << 29);
        return Chunk("VP8L", [0x2F, .. bits, seed, 1, 2]);
    }

    private static byte[] Lossy(int width, int height, int tag = 0x10 | 2 << 5) =>
        Chunk("VP8 ", [(byte)tag, (byte)(tag >> 8), (byte)(tag >> 16), 0x9D, 0x01, 0x2A, (byte)width, (byte)(width >> 8), (byte)height, (byte)(height >> 8), 5, 6, 7]);

    private static byte[] Canvas(int width, int height, byte flags) =>
        Chunk("VP8X", [flags, 0, 0, 0, (byte)(width - 1), (byte)(width - 1 >> 8), (byte)(width - 1 >> 16), (byte)(height - 1), (byte)(height - 1 >> 8), (byte)(height - 1 >> 16)]);

    private static readonly byte[] Alpha = Chunk("ALPH", [1, 9, 9]);

    [TestMethod]
    public void A_still_picture_gives_its_size_from_its_head()
    {
        void Is(int width, int height, bool lossless, byte[] webp) => Assert.AreEqual(new HdWebpHeaderResult(HdPngStatus.Decoded, new(width, height, lossless)), HdWebp.ReadHeader(webp));
        Is(256, 128, true, Riff(Lossless(256, 128)));
        Is(16383, 1, true, Riff(Lossless(16383, 1)));
        Is(3200, 2400, false, Riff(Lossy(3200, 2400)));
        Is(300, 200, false, Riff(Canvas(300, 200, 0x10), Alpha, Lossy(300, 200)));
        Is(300, 200, false, Riff(Canvas(300, 200, 0), Lossy(300, 200)));
        Is(300, 200, true, Riff(Canvas(300, 200, 0x10), Lossless(300, 200)));
    }

    [TestMethod]
    public void Everything_else_is_refused_at_the_head()
    {
        void Refused(HdPngStatus status, byte[] webp, string why)
        {
            var read = HdWebp.ReadHeader(webp);
            Assert.AreEqual((status, (HdWebpHeader?)null), (read.Status, read.Header), why + ": " + read.Detail);
        }
        var good = Riff(Canvas(300, 200, 0x10), Alpha, Lossy(300, 200));
        for (var length = 0; length < good.Length; length++) Refused(HdPngStatus.Malformed, good[..length], "cut off at " + length);
        Refused(HdPngStatus.Malformed, [.. good, 0], "a byte more");
        Refused(HdPngStatus.Malformed, HdPng.EncodeRgba(2, 2, new byte[16]), "a PNG");
        foreach (var flag in new byte[] { 0x02, 0x04, 0x08, 0x20, 0x01, 0x40, 0x80 }) Refused(HdPngStatus.Unsupported, Riff(Canvas(300, 200, flag), Lossy(300, 200)), $"canvas flag {flag:x}");
        Refused(HdPngStatus.Malformed, Riff(Canvas(301, 200, 0), Lossy(300, 200)), "a canvas of another size");
        Refused(HdPngStatus.Malformed, Riff(Canvas(300, 201, 0x10), Lossless(300, 200)), "a canvas of another height");
        Refused(HdPngStatus.Malformed, Riff(Canvas(300, 200, 0x10), Lossy(300, 200)), "alpha promised and missing");
        Refused(HdPngStatus.Malformed, Riff(Canvas(300, 200, 0), Alpha, Lossy(300, 200)), "alpha not promised");
        Refused(HdPngStatus.Malformed, Riff(Canvas(300, 200, 0x10), Alpha, Lossless(300, 200)), "alpha beside a lossless picture");
        Refused(HdPngStatus.Malformed, Riff(Canvas(300, 200, 0x10), Chunk("ALPH", [2, 9]), Lossy(300, 200)), "an unknown alpha packing");
        Refused(HdPngStatus.Unsupported, Riff(Chunk("ANIM", [0, 0, 0, 0, 0, 0]), Lossy(300, 200)), "an animation");
        Refused(HdPngStatus.Unsupported, Riff(Canvas(300, 200, 0), Chunk("ICCP", [1, 2]), Lossy(300, 200)), "a colour profile");
        Refused(HdPngStatus.Unsupported, Riff(Lossless(300, 200), Chunk("EXIF", [1, 2])), "a chunk after the picture");
        Refused(HdPngStatus.Unsupported, Riff(Lossless(300, 200), Lossless(300, 200)), "two pictures");
        Refused(HdPngStatus.Unsupported, Riff(Lossless(300, 200, version: 1)), "a later lossless version");
        Refused(HdPngStatus.Malformed, Riff(Lossy(300, 200, 0x11 | 2 << 5)), "no key frame");
        Refused(HdPngStatus.Malformed, Riff(Lossy(300, 200, 2 << 5)), "a frame that is not shown");
        Refused(HdPngStatus.Malformed, Riff(Lossy(300, 200, 0x10 | 4 << 5)), "a partition longer than the data");
        Refused(HdPngStatus.Malformed, Riff(Lossy(0, 200)), "no width");
        Refused(HdPngStatus.Unsupported, Riff(Lossy(300 | 1 << 14, 200)), "scaling");
        var start = Riff(Lossy(300, 200)); start[23] ^= 1;
        Refused(HdPngStatus.Malformed, start, "another start code");
        var padding = Riff(Lossy(300, 200)); padding[^1] = 1;
        Refused(HdPngStatus.Malformed, padding, "a filling byte that is not zero");
        var huge = (byte[])good.Clone(); BinaryPrimitives.WriteUInt32LittleEndian(huge.AsSpan(16), uint.MaxValue);
        Refused(HdPngStatus.Malformed, huge, "a chunk of 4 GB");
    }

    private HdPackOptions Options => new() { Webp = bytes => { Interlocked.Increment(ref _decoded); return _pixels.GetValueOrDefault(SyntheticHdPack.Sha(bytes)); } };

    private SyntheticHdPack NewPack(string name)
    {
        var pack = new SyntheticHdPack(Path.Combine(_root, name), 2);
        pack.Manifest["schema"] = 2;
        return pack;
    }

    /// <summary>A picture that decodes to the frame's redraw.</summary>
    private byte[] Picture(SyntheticHdPack.Frame frame, byte seed)
    {
        var webp = Riff(Lossless(frame.Width * 2, frame.Height * 2, seed));
        _pixels[SyntheticHdPack.Sha(webp)] = SyntheticHdPack.Hd(frame, 2, tint: 40);
        return webp;
    }

    /// <summary>An entry whose file is <paramref name="webp"/>.</summary>
    private static JsonObject Add(SyntheticHdPack pack, SyntheticHdPack.Frame frame, byte[] webp, string file)
    {
        var entry = pack.Add(frame, file: "frames/unused.png");
        (entry["file"], entry["sha256"], entry["bytes"]) = (file, SyntheticHdPack.Sha(webp), webp.Length);
        pack.WriteFile(file, webp);
        return entry;
    }

    private HdPack Opened(SyntheticHdPack pack, HdPackOptions? options = null)
    {
        var result = HdPack.Open(pack.Write(), options ?? Options);
        Assert.AreEqual(HdPackOpenStatus.Opened, result.Status, result.Detail);
        return result.Pack!;
    }

    [TestMethod]
    public void A_webp_frame_is_checked_and_bound_like_a_png_one()
    {
        var pack = NewPack("frames");
        var (png, webp, other) = (SyntheticHdPack.Legacy("png", 6, 4, seed: 2), SyntheticHdPack.Legacy("webp", 6, 4, seed: 3), SyntheticHdPack.Legacy("alpha", 6, 4, seed: 4));
        pack.Add(png, file: "frames/a.png");
        Add(pack, webp, Picture(webp, 1), "frames/b.webp");
        Add(pack, other, Picture(webp, 2), "frames/c.webp"); // the redraw of another frame: its holes are elsewhere
        var opened = Opened(pack);
        Assert.AreEqual(2, opened.Schema);
        Assert.IsTrue(opened.VerifyIntegrity().Intact);
        Assert.AreEqual(0, _decoded, "a check of the files decodes nothing");
        foreach (var frame in new[] { png, webp })
            CollectionAssert.AreEqual(SyntheticHdPack.Hd(frame, 2, tint: 40), opened.ResolveSprite(frame.Query, frame.Rgba).Rgba, frame.Name);
        Assert.AreEqual(HdInvalidReason.AlphaMismatch, opened.ResolveSprite(other.Query, other.Rgba).Invalid);
        Assert.IsNotNull(opened.DecodeFrame(opened.Entries[1], out _));

        // A program without a decoder can still check and copy the pack; its WebP frames draw the original.
        var bare = Opened(pack, new());
        Assert.IsTrue(bare.VerifyIntegrity().Intact);
        Assert.AreEqual(HdInvalidReason.WebpUnsupported, bare.ResolveSprite(webp.Query, webp.Rgba).Invalid);
        Assert.AreEqual(HdFrameStatus.Hd, bare.ResolveSprite(png.Query, png.Rgba).Status);
    }

    [TestMethod]
    public void A_damaged_webp_is_refused_before_the_decoder_sees_it()
    {
        var pack = NewPack("damaged");
        var cases = new List<(SyntheticHdPack.Frame Frame, HdInvalidReason Reason, int Decoded)>();
        void Case(string name, HdInvalidReason reason, byte[] webp, int decoded = 0)
        {
            var frame = SyntheticHdPack.Legacy(name, 6, 5, seed: 2);
            Add(pack, frame, webp, $"frames/{name}.webp");
            cases.Add((frame, reason, decoded));
        }
        Case("size", HdInvalidReason.SizeMismatch, Riff(Lossless(12, 11)));
        Case("huge", HdInvalidReason.SizeMismatch, Riff(Lossless(16383, 16383)));
        Case("png", HdInvalidReason.WebpMalformed, HdPng.EncodeRgba(12, 10, new byte[480]));
        Case("animated", HdInvalidReason.WebpUnsupported, Riff(Canvas(12, 10, 2), Lossy(12, 10)));
        Case("undecodable", HdInvalidReason.WebpMalformed, Riff(Lossless(12, 10, seed: 77)), 1);
        var few = Riff(Lossless(12, 10, seed: 78));
        _pixels[SyntheticHdPack.Sha(few)] = new byte[12 * 9 * 4];
        Case("few", HdInvalidReason.WebpMalformed, few, 1);
        var opened = Opened(pack);
        foreach (var (frame, reason, decoded) in cases)
        {
            _decoded = 0;
            Assert.AreEqual((HdFrameStatus.Invalid, reason), (opened.ResolveSprite(frame.Query, frame.Rgba).Status, opened.ResolveSprite(frame.Query, frame.Rgba).Invalid), frame.Name);
            Assert.AreEqual(2 * decoded, _decoded, frame.Name);
        }
        Assert.AreEqual(4, opened.VerifyIntegrity().ProblemCounts.Values.Sum());
        var limited = Opened(pack, new() { Webp = Options.Webp, MaxHdFramePixels = 100 });
        Assert.AreEqual(HdInvalidReason.TooLarge, limited.ResolveSprite(cases[0].Frame.Query, cases[0].Frame.Rgba).Invalid);
    }

    [TestMethod]
    public void Several_entries_share_a_file_when_they_say_the_same_of_it()
    {
        var pack = NewPack("shared");
        var frame = SyntheticHdPack.Legacy("one", 6, 4, seed: 2);
        var twin = frame with { Name = "two" };
        var webp = Picture(frame, 1);
        Add(pack, frame, webp, "frames/same.webp");
        var second = Add(pack, twin, webp, "frames/same.webp");
        var alone = SyntheticHdPack.Legacy("alone", 6, 4, seed: 5);
        pack.Add(alone, file: "frames/alone.png");
        File.Delete(Path.Combine(pack.Directory, "frames", "unused.png"));
        var opened = Opened(pack);
        Assert.AreEqual(HdFrameStatus.Hd, opened.ResolveSprite(frame.Query, frame.Rgba).Status);
        Assert.AreEqual(HdFrameStatus.Hd, opened.ResolveSprite(twin.Query, twin.Rgba).Status);
        Assert.AreEqual(("frames/same.webp", "frames/same.webp", null), (opened.SharedFile(frame.Query), opened.SharedFile(twin.Query), opened.SharedFile(alone.Query)));
        Assert.AreEqual((3, 3), (opened.VerifyIntegrity().Entries, opened.VerifyIntegrity().Valid));

        var collection = Path.Combine(_root, "collection");
        var imported = HdPackImport.Import(pack.Directory, collection, Options);
        Assert.AreEqual(HdImportStatus.Imported, imported.Status, imported.Detail);
        Assert.AreEqual(HdFrameStatus.Hd, imported.Pack!.ResolveSprite(twin.Query, twin.Rgba).Status);

        HdPackOpenStatus With(string field, JsonNode value, int schema = 2)
        {
            var before = second[field]!.DeepClone();
            (second[field], pack.Manifest["schema"]) = (value, schema);
            var status = HdPack.Open(pack.Write(), Options).Status;
            (second[field], pack.Manifest["schema"]) = (before, 2);
            return status;
        }
        Assert.AreEqual(HdPackOpenStatus.DuplicateFile, With("sha256", new string('0', 64)));
        Assert.AreEqual(HdPackOpenStatus.DuplicateFile, With("bytes", webp.Length + 1));
        Assert.AreEqual(HdPackOpenStatus.DuplicateFile, With("legacy", new JsonObject { ["width"] = 4, ["height"] = 6, ["rgbaSha256"] = frame.RgbaSha256 }));
        Assert.AreEqual(HdInterfaceWriteStatus.InvalidPack, HdInterfacePackWriter.Write(pack.Write(), "synthetic-pack", 2, [], DateTimeOffset.UnixEpoch).Status, "the writer changes PNG packs only");
        Assert.AreEqual(HdPackOpenStatus.InvalidPath, With("review", "unreviewed", schema: 1), "version 1 has no WebP");
        File.Delete(Path.Combine(pack.Directory, "frames", "same.webp"));
        Assert.AreEqual(2, Opened(pack).VerifyIntegrity().ProblemCounts[HdInvalidReason.FileMissing], "both entries are without their file");
    }

    [TestMethod]
    public void A_wide_picture_may_be_webp_and_a_png_beside_it_goes_first()
    {
        var pack = NewPack("wide");
        byte[] lossy = Riff(Lossy(16, 9)), pixels = new byte[16 * 9 * 4];
        Array.Fill(pixels, (byte)255);
        _pixels[SyntheticHdPack.Sha(lossy)] = pixels;
        pack.WriteFile("main-menu-16x9.webp", lossy);
        pack.WriteFile("splash/splash1-16x9.webp", lossy);
        var opened = Opened(pack);
        Assert.AreEqual(("Used", "main-menu-16x9.webp", 16), (opened.ReadMainMenuBackdropReport().Status, opened.ReadMainMenuBackdropReport().File, opened.ReadMainMenuBackdropReport().Width));
        Assert.AreEqual(("Used", "splash/splash1-16x9.webp"), (opened.ReadStartupPictureReport("splash1").Status, opened.ReadStartupPictureReport("splash1").File));
        pack.WriteFile("main-menu-16x9.png", HdPng.EncodeRgba(16, 9, pixels));
        Assert.AreEqual(("Used", "main-menu-16x9.png"), (opened.ReadMainMenuBackdropReport().Status, opened.ReadMainMenuBackdropReport().File));
        pack.WriteFile("splash/splash1-16x9.webp", Riff(Lossy(16, 10)));
        Assert.AreEqual("WrongSize", opened.ReadStartupPictureReport("splash1").Status);
        pack.WriteFile("splash/splash1-16x9.webp", Riff(Lossy(16, 9, 0x10 | 1 << 5)));
        Assert.AreEqual("BadImage", opened.ReadStartupPictureReport("splash1").Status);

        pack.Manifest["schema"] = 1;
        Assert.AreEqual("NoFile", Opened(pack).ReadStartupPictureReport("splash1").Status, "version 1 has no WebP");
    }
}
