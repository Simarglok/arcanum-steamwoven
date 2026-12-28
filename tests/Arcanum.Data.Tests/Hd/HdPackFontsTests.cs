using System.Buffers.Binary;
using System.Text;
using System.Text.Json.Nodes;
using Arcanum.Data.Hd;

namespace Arcanum.Data.Tests.Hd;

/// <summary>The player's font files in a pack (ARC-UI-6531), on a synthetic table directory (no real font).</summary>
[TestClass]
public sealed class HdPackFontsTests
{
    private string _root = "";

    [TestInitialize]
    public void Start() => _root = Directory.CreateTempSubdirectory("hd-fonts-").FullName;

    [TestCleanup]
    public void Stop() => Directory.Delete(_root, true);

    /// <summary>A file with the shape of a font: the needed tables, a head magic, zero bytes for the rest.</summary>
    private static byte[] Sfnt(string version = "\0\u0001\0\0", string outline = "glyf,loca", uint magic = 0x5F0F3CF5, int extra = 0)
    {
        var tags = ("cmap,head,hhea,hmtx,maxp," + outline).Split(',');
        var (start, size) = (12 + 16 * tags.Length, 56);
        var data = new byte[start + size * tags.Length + extra];
        Encoding.Latin1.GetBytes(version).CopyTo(data, 0);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(4), (ushort)tags.Length);
        foreach (var (tag, i) in tags.Select((t, i) => (t, i)))
        {
            var row = data.AsSpan(12 + 16 * i, 16);
            var offset = start + size * i;
            Encoding.Latin1.GetBytes(tag).CopyTo(row);
            BinaryPrimitives.WriteUInt32BigEndian(row[8..], (uint)offset);
            BinaryPrimitives.WriteUInt32BigEndian(row[12..], (uint)size);
            if (tag == "head") BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(offset + 12), magic);
        }
        return data;
    }

    private static JsonObject Entry(byte[] font, string file = "fonts/x/x.ttf", params int[] arts) => new()
    {
        ["arts"] = new JsonArray([.. arts.Select(a => (JsonNode)a)]), ["file"] = file, ["sha256"] = SyntheticHdPack.Sha(font), ["bytes"] = font.Length,
        ["name"] = "Synthetic", ["version"] = "1/2", ["author"] = "Nobody", ["source"] = "https://example.org/x", ["terms"] = "none", ["termsFiles"] = new JsonArray(),
    };

    private SyntheticHdPack Pack(byte[]? font, params JsonNode[] entries)
    {
        var pack = new SyntheticHdPack(_root);
        pack.Add(SyntheticHdPack.Legacy("a", 4, 4, 1));
        pack.Write();
        if (font is not null) pack.WriteFile("fonts/x/x.ttf", font);
        WriteList(pack, new JsonObject { ["schema"] = 1, ["kind"] = HdPackFonts.Kind, ["fonts"] = new JsonArray(entries) });
        return pack;
    }

    private static void WriteList(SyntheticHdPack pack, JsonNode list) => pack.WriteFile(HdPackFonts.ListFile, Encoding.UTF8.GetBytes(list.ToJsonString()));

    /// <summary>The font answer for ART 27; the rest of the pack must be whole whatever it is.</summary>
    private HdPackFontRead Read(int art = 27)
    {
        var opened = HdPack.Open(_root);
        Assert.AreEqual(HdPackOpenStatus.Opened, opened.Status);
        Assert.IsTrue(opened.Pack!.VerifyIntegrity().Intact);
        return HdPackFonts.Open(opened.Pack).Read(art);
    }

    [TestMethod]
    public void AFontIsGivenForEachOfItsArtsAndNoneForAnother()
    {
        var font = Sfnt();
        var entry = Entry(font, arts: [27, 327]);
        entry["termsFiles"]!.AsArray().Add(new JsonObject { ["file"] = "fonts/x/readme.txt", ["sha256"] = new string('0', 64), ["bytes"] = 5 }); // a missing text does not matter to the game
        Pack(font, entry);
        foreach (var art in new[] { 27, 327 })
        {
            var read = Read(art);
            Assert.AreEqual(HdPackFontStatus.Found, read.Status);
            CollectionAssert.AreEqual(font, read.Data);
            Assert.AreEqual(("Synthetic", "1/2", "https://example.org/x"), (read.Font!.Name, read.Font.Version, read.Font.Source));
        }
        Assert.AreEqual(new HdPackFontRead(HdPackFontStatus.NoEntry), Read(171));
    }

    [TestMethod]
    public void APackWithoutAListHasNoFontAndTheSameIdentity()
    {
        var pack = Pack(null);
        var with = HdPack.Open(_root).Pack!.Identity;
        File.Delete(Path.Combine(pack.Directory, "fonts", "fonts.json"));
        Assert.AreEqual(HdPackFontStatus.NoList, Read().Status);
        Assert.AreEqual(with, HdPack.Open(_root).Pack!.Identity);
    }

    [TestMethod]
    public void AFileThatIsGoneChangedTooLargeOrNoFontIsNamed()
    {
        var font = Sfnt();
        Pack(null, Entry(font, arts: 27));
        Assert.AreEqual(HdPackFontStatus.FileMissing, Read().Status);
        Pack([.. font, 0], Entry(font, arts: 27));
        Assert.AreEqual(HdPackFontStatus.SizeMismatch, Read().Status);
        Pack(Sfnt(magic: 1), Entry(font, arts: 27));
        Assert.AreEqual(HdPackFontStatus.HashMismatch, Read().Status);
        Pack(new byte[HdPackFonts.MaxFontBytes + 1], Entry(font, arts: 27));
        Assert.AreEqual(HdPackFontStatus.TooLarge, Read().Status);
        var text = Encoding.ASCII.GetBytes(new string('#', 400));
        Pack(text, Entry(text, arts: 27));
        var read = Read();
        Assert.AreEqual((HdPackFontStatus.NotAFont, true), (read.Status, read.Data is null));
    }

    [TestMethod]
    public void ALinkedFontOrListIsRefused()
    {
        if (OperatingSystem.IsWindows()) Assert.Inconclusive("links need a privilege on Windows");
        var font = Sfnt();
        var pack = Pack(font, Entry(font, arts: 27));
        var (file, list) = (Path.Combine(pack.Directory, "fonts", "x", "x.ttf"), Path.Combine(pack.Directory, "fonts", "fonts.json"));
        File.Move(file, file + ".real"); File.CreateSymbolicLink(file, file + ".real");
        Assert.AreEqual(HdPackFontStatus.FileUnreadable, Read().Status);
        File.Move(list, list + ".real"); File.CreateSymbolicLink(list, list + ".real");
        Assert.AreEqual(HdPackFontStatus.ListUnreadable, Read().Status);
    }

    [TestMethod]
    [DataRow("/fonts/x.ttf")] [DataRow("fonts/../x.ttf")] [DataRow("../x.ttf")] [DataRow("fonts\\x.ttf")] [DataRow("c:/fonts/x.ttf")]
    [DataRow("x.ttf")] [DataRow("fonts/X.ttf")] [DataRow("fonts/con.ttf")] [DataRow("fonts/x.woff")] [DataRow("fonts/")] [DataRow("")]
    public void ABadPathInvalidatesTheListOnly(string file)
    {
        var font = Sfnt();
        Pack(font, Entry(font, file, 27));
        Assert.AreEqual(HdPackFontStatus.ListInvalid, Read().Status);
    }

    [TestMethod]
    public void ABadListInvalidatesTheListOnly()
    {
        var font = Sfnt();
        Action<JsonObject>[] changes =
        [
            e => e["bytes"] = HdPackFonts.MaxFontBytes + 1, e => e["bytes"] = 0, e => e["sha256"] = "x", e => e["arts"] = new JsonArray(), e => e["arts"] = new JsonArray(27, 27),
            e => e["name"] = "a\nb", e => e["source"] = "file:///etc/passwd", e => e["source"] = "https://example.org/x\n", e => e["unknown"] = 1, e => e.Remove("terms"),
            e => e["termsFiles"] = new JsonArray(new JsonObject { ["file"] = "fonts/x/x.ttf", ["sha256"] = new string('0', 64), ["bytes"] = 1 }),
            e => e["termsFiles"] = new JsonArray(new JsonObject { ["file"] = HdPackFonts.ListFile, ["sha256"] = new string('0', 64), ["bytes"] = 1 }),
        ];
        foreach (var change in changes)
        {
            var entry = Entry(font, arts: 27);
            change(entry);
            Pack(font, entry);
            Assert.AreEqual(HdPackFontStatus.ListInvalid, Read().Status, entry.ToJsonString());
        }
        Pack(font, Entry(font, arts: 27), Entry(font, "fonts/y.ttf", 27)); // two fonts for one art
        Assert.AreEqual(HdPackFontStatus.ListInvalid, Read().Status);
        var pack = Pack(font);
        WriteList(pack, new JsonObject { ["schema"] = 2, ["kind"] = HdPackFonts.Kind, ["fonts"] = new JsonArray() });
        Assert.AreEqual(HdPackFontStatus.ListInvalid, Read().Status);
        pack.WriteFile(HdPackFonts.ListFile, Encoding.ASCII.GetBytes("{\"schema\":1"));
        Assert.AreEqual(HdPackFontStatus.ListInvalid, Read().Status);
        pack.WriteFile(HdPackFonts.ListFile, new byte[HdPackFonts.MaxListBytes + 1]);
        Assert.AreEqual(HdPackFontStatus.TooLarge, Read().Status);
    }

    [TestMethod]
    public void ARejectedPackGivesNoFont()
    {
        var font = Sfnt();
        var pack = Pack(font, Entry(font, arts: 27));
        pack.Manifest["review"] = "rejected";
        pack.Write();
        Assert.AreEqual(HdPackFontStatus.PackRejected, Read().Status);
    }

    [TestMethod]
    public void OnlyAWholeSingleFontPasses()
    {
        Assert.IsTrue(HdPackFonts.IsFont(Sfnt()));
        Assert.IsTrue(HdPackFonts.IsFont(Sfnt("OTTO", "CFF ")));
        foreach (var version in new[] { "ttcf", "wOF2", "MZ\0\0" }) Assert.IsFalse(HdPackFonts.IsFont(Sfnt(version)));
        Assert.IsFalse(HdPackFonts.IsFont(Sfnt(outline: "glyf")));
        Assert.IsFalse(HdPackFonts.IsFont(Sfnt(outline: "glyf,loca,glyf")));
        Assert.IsFalse(HdPackFonts.IsFont(Sfnt(magic: 0)));
        Assert.IsFalse(HdPackFonts.IsFont(Sfnt()[..^1])); // the last table ends outside
        var huge = Sfnt();
        BinaryPrimitives.WriteUInt32BigEndian(huge.AsSpan(12 + 12), uint.MaxValue);
        Assert.IsFalse(HdPackFonts.IsFont(huge));
        Assert.IsFalse(HdPackFonts.IsFont(Sfnt()[..20]));
        Assert.IsFalse(HdPackFonts.IsFont([]));
    }
}
