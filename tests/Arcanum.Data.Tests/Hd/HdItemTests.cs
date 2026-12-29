using Arcanum.Data.Hd;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Data.Tests.Hd;

/// <summary>Item pictures in an HD pack: the key with its palette, the import plan's checks, the entries written beside the pack's others and the lookup. Synthetic pixels only. (ARC-UI-6180)</summary>
[TestClass]
public sealed class HdItemTests
{
    private const int Scale = 4;
    private string _root = null!;

    [TestInitialize]
    public void Create() => Directory.CreateDirectory(_root = Path.Combine(Path.GetTempPath(), "arc-hdi-" + Guid.NewGuid().ToString("N")));

    [TestCleanup]
    public void Remove() => Directory.Delete(_root, recursive: true);

    // A disc of one colour on a transparent ground: the palettes of one file share its bytes and its outline, not its colours.
    private static HdItemLegacy Legacy(string path, int palette, byte red, int file = 1)
    {
        const int width = 12, height = 10;
        var rgba = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
            if ((x - 6) * (x - 6) + (y - 5) * (y - 5) <= 9) (rgba[(y * width + x) * 4], rgba[(y * width + x) * 4 + 3]) = (red, 255);
        return new(HdInterfaceKey.Identity(path, [.. Enumerable.Repeat((byte)file, 160)]), palette, width, height, rgba);
    }

    private static HdPngImage Redraw(HdItemLegacy legacy, byte green, int stray = 0)
    {
        int width = legacy.Width * Scale, height = legacy.Height * Scale;
        var rgba = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var from = (y / Scale * legacy.Width + x / Scale) * 4; var to = (y * width + x) * 4;
            if (legacy.Rgba[from + 3] != 0) (rgba[to], rgba[to + 1], rgba[to + 3]) = (legacy.Rgba[from], green, 255);
        }
        for (var i = 0; i < stray; i++) rgba[i * 4 + 3] = 40; // the first row, far from the disc
        return new(width, height, rgba);
    }

    private static HdItemBuild Build(HdItemLegacy?[] game, params (HdItemPlanItem Item, HdPngImage? Image)[] items) =>
        HdItemImport.Build(new("items-test", Scale, [.. items.Select(i => i.Item)]), (path, palette) => game.FirstOrDefault(l => l is not null && l.Identity.NameSha256 == HdInterfaceKey.NameSha256(path) && l.Palette == palette),
            image => items.First(i => i.Item.Image == image).Image);

    private static HdFrameResult Resolve(HdPack pack, HdItemLegacy legacy) =>
        pack.ResolveSprite(HdInterfaceKey.Query(legacy.Identity, 0, legacy.Width, legacy.Height, legacy.Rgba, legacy.Palette), legacy.Rgba);

    [TestMethod]
    public void ThePathIsALowercaseFileOfTheItemFolder()
    {
        Assert.IsTrue(HdItemKey.TryPath("I_Sword.ART", out var path));
        Assert.AreEqual("art/item/i_sword.art", path);
        Assert.IsTrue(HdItemKey.TryPath("art\\item\\I_Sword.ART", out path));
        Assert.AreEqual("art/item/i_sword.art", path);
        foreach (var bad in new[] { "", " ", "i_sword.bmp", ".art", "../i_sword.art", "art/interface/i_sword.art", "sub/i_sword.art", "a:b.art" }) Assert.IsFalse(HdItemKey.TryPath(bad, out _), bad);
        Assert.IsTrue(HdItemKey.IsPackFile("interface/items/pictures/item-i_sword-f000.png"));
        Assert.IsTrue(HdItemKey.IsPackFile("interface/item-i_sword-f0-12345678.png"));
        Assert.IsFalse(HdItemKey.IsPackFile("interface/inventory/panels/item_window-f000.png"));
    }

    [TestMethod]
    public void EachPaletteOfOneFileHasItsOwnPicture()
    {
        HdItemLegacy plain = Legacy("art/item/i_a.art", 0, 200), blue = Legacy("art/item/i_a.art", 2, 90), other = Legacy("art/item/i_a.art", 1, 30);
        var built = Build([plain, blue], (new("i_a.art", 0, "a"), Redraw(plain, 10)), (new("I_A.ART", 2, "b"), Redraw(blue, 20)));
        Assert.IsTrue(built.Ok, string.Join("; ", built.Problems));
        var written = HdInterfacePackWriter.Write(_root, "items-test", Scale, [], DateTimeOffset.UnixEpoch, items: built.Items);
        Assert.AreEqual(HdInterfaceWriteStatus.Written, written.Status, written.Detail);
        var pack = HdPack.Open(_root).Pack!;
        Assert.AreEqual(2, pack.ItemPictureCount);
        CollectionAssert.AreEqual(Redraw(plain, 10).Rgba, Resolve(pack, plain).Rgba);
        CollectionAssert.AreEqual(Redraw(blue, 20).Rgba, Resolve(pack, blue).Rgba);
        // A palette the pack has no picture of, and a file whose pixels a mod changed, draw the original.
        Assert.AreNotEqual(HdFrameStatus.Hd, Resolve(pack, other).Status);
        Assert.AreNotEqual(HdFrameStatus.Hd, Resolve(pack, Legacy("art/item/i_a.art", 0, 201)).Status);
        Assert.AreNotEqual(HdFrameStatus.Hd, Resolve(pack, Legacy("art/item/i_a.art", 0, 200, file: 9)).Status);
        Assert.IsEmpty(pack.InterfaceSprites.ToArray(), "the device cache of window art leaves them out");
    }

    [TestMethod]
    public void AWriteReplacesOnlyThePicturesItNamesAndLeavesTheOtherEntries()
    {
        HdItemLegacy a = Legacy("art/item/i_a.art", 0, 200), b = Legacy("art/item/i_b.art", 0, 100, file: 2);
        var art = new HdInterfaceArt("panel.art", HdInterfaceKey.Identity("panel.art", new byte[160]), [new HdLegacyRaster(a.Width, a.Height, a.Rgba)]);
        var frame = new HdBuiltInterfaceFrame(art, 0, a.Width, a.Height, Redraw(a, 5).Rgba, new(1, 1, 0, 0, 1), Masked: true);
        HdInterfacePackWriter.Write(_root, "items-test", Scale, [frame], DateTimeOffset.UnixEpoch);
        HdInterfacePackWriter.Write(_root, "items-test", Scale, [], DateTimeOffset.UnixEpoch, items: Build([a, b], (new("i_a.art", 0, "a"), Redraw(a, 10)), (new("i_b.art", 0, "b"), Redraw(b, 20))).Items);
        var again = HdInterfacePackWriter.Write(_root, "items-test", Scale, [], DateTimeOffset.UnixEpoch, items: Build([a], (new("i_a.art", 0, "a"), Redraw(a, 77))).Items);
        Assert.AreEqual((HdInterfaceWriteStatus.Written, 1, 1), (again.Status, again.Entries, again.Replaced), again.Detail);
        var pack = HdPack.Open(_root).Pack!;
        Assert.HasCount(3, pack.Entries);
        CollectionAssert.AreEqual(Redraw(a, 77).Rgba, Resolve(pack, a).Rgba);
        CollectionAssert.AreEqual(Redraw(b, 20).Rgba, Resolve(pack, b).Rgba);
        // A write of window art replaces the window art and leaves the item pictures.
        HdInterfacePackWriter.Write(_root, "items-test", Scale, [frame], DateTimeOffset.UnixEpoch);
        Assert.AreEqual(2, HdPack.Open(_root).Pack!.ItemPictureCount);
    }

    [TestMethod]
    public void ThePlanIsCheckedAgainstTheGame()
    {
        var a = Legacy("art/item/i_a.art", 0, 200);
        void Refused(string words, params (HdItemPlanItem, HdPngImage?)[] items)
        {
            var built = Build([a], items);
            Assert.IsFalse(built.Ok, words);
            Assert.Contains(words, string.Join("; ", built.Problems));
        }
        Refused("not an item picture", (new("a/b.art", 0, "a"), Redraw(a, 1)));
        Refused("not an item picture", (new("i_a.art", 4, "a"), Redraw(a, 1)));
        Refused("listed twice", (new("i_a.art", 0, "a"), Redraw(a, 1)), (new("I_A.art", 0, "a"), Redraw(a, 1)));
        Refused("not in the game", (new("i_gone.art", 0, "a"), Redraw(a, 1)));
        Refused("not read", (new("i_a.art", 0, "a"), null));
        Refused("expected 48x40", (new("i_a.art", 0, "a"), new HdPngImage(12, 10, new byte[480])));
        Refused("is empty", (new("i_a.art", 0, "a"), new HdPngImage(48, 40, new byte[48 * 40 * 4])));
        Refused("outside the original's outline", (new("i_a.art", 0, "a"), Redraw(a, 1, stray: 40)));
        Assert.ThrowsExactly<FormatException>(() => HdItemPlan.Parse("{\"kind\":\"other\"}"u8));
        Assert.HasCount(1, HdItemPlan.Parse("{\"schema\":1,\"kind\":\"arcanum-steamwoven-hd-item-plan\",\"packId\":\"x\",\"scale\":4,\"items\":[{\"art\":\"i_a.art\",\"palette\":3,\"image\":\"a.png\"}]}"u8).Items);
    }

    [TestMethod]
    public void AFewStrayPixelsAreClearedAndTwoNamesOfOneFileAreWrittenOnce()
    {
        HdItemLegacy a = Legacy("art/item/i_a.art", 0, 200), twin = Legacy("art/item/p_a.art", 0, 200);
        var built = Build([a, twin], (new("i_a.art", 0, "a"), Redraw(a, 1, stray: 3)), (new("p_a.art", 0, "b"), Redraw(a, 1)));
        Assert.IsTrue(built.Ok, string.Join("; ", built.Problems));
        Assert.HasCount(1, built.Items);
        Assert.AreEqual(3, built.Items[0].Cut);
        CollectionAssert.AreEqual(Redraw(a, 1).Rgba, built.Items[0].Rgba);
        Assert.HasCount(1, built.Notes);
        Assert.IsFalse(Build([a, twin], (new("i_a.art", 0, "a"), Redraw(a, 1)), (new("p_a.art", 0, "b"), Redraw(a, 2))).Ok, "one file with two pictures");
    }

    // A square of 12x12 original pixels (3..14), and a redraw that covers it with further ink given by `also` in picture pixels.
    private static (HdItemLegacy Legacy, HdPngImage Image) Square(Func<int, int, byte> also)
    {
        const int side = 20;
        var small = new byte[side * side * 4];
        for (var y = 3; y < 15; y++)
        for (var x = 3; x < 15; x++) small[(y * side + x) * 4 + 3] = 255;
        var rgba = new byte[side * Scale * side * Scale * 4];
        for (var y = 0; y < side * Scale; y++)
        for (var x = 0; x < side * Scale; x++)
            rgba[(y * side * Scale + x) * 4 + 3] = small[(y / Scale * side + x / Scale) * 4 + 3] != 0 ? (byte)255 : also(x, y);
        return (new(HdInterfaceKey.Identity("art/item/i_square.art", new byte[160]), 0, side, side, small), new(side * Scale, side * Scale, rgba));
    }

    [TestMethod]
    public void ACutThatWouldShowAsAStepIsRefusedWithItsPlaceAndLength()
    {
        // The rule keeps ink up to picture column 63 and row 63 (one original pixel round the square).
        // A slanted edge that leans one picture pixel over the limit, for 8 of its rows.
        var (legacy, image) = Square((x, y) => y is >= 12 and < 36 && x >= 60 && x <= 62 + (y - 12) / 8 ? (byte)255 : (byte)0);
        var built = Build([legacy], (new("i_square.art", 0, "a"), image));
        Assert.IsFalse(built.Ok);
        Assert.Contains("i_square.art palette 0: the cut at the original's outline would leave a step of 8 picture pixels at original pixel 16,7", built.Problems.Single());
        // A tip two picture pixels wide that ends 5 beyond the limit.
        (legacy, image) = Square((x, y) => x is 20 or 21 && y is >= 60 and < 69 ? (byte)255 : (byte)0);
        built = Build([legacy], (new("i_square.art", 0, "a"), image));
        Assert.Contains("a step of 5 picture pixels at original pixel 5,16", built.Problems.Single());
    }

    [TestMethod]
    public void APictureInsideTheOutlineKeepsItsBytesAndFaintInkOutsideIsCleared()
    {
        var (legacy, inside) = Square((x, y) => y is >= 12 and < 36 && x is >= 60 and < 64 ? (byte)255 : (byte)0);
        var built = Build([legacy], (new("i_square.art", 0, "a"), inside));
        Assert.IsTrue(built.Ok, string.Join("; ", built.Problems));
        Assert.AreEqual(0, built.Items[0].Cut);
        CollectionAssert.AreEqual(inside.Rgba, built.Items[0].Rgba);
        // The same edge with a soft fringe over the limit: under half opaque, so it goes and the picture is taken.
        var (_, soft) = Square((x, y) => y is >= 12 and < 20 && x is >= 60 and < 65 ? x < 64 ? (byte)255 : (byte)127 : (byte)0);
        built = Build([legacy], (new("i_square.art", 0, "a"), soft));
        Assert.IsTrue(built.Ok, string.Join("; ", built.Problems));
        Assert.AreEqual(8, built.Items[0].Cut);
    }
}
