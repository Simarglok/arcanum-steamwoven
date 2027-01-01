using System.Buffers.Binary;
using Arcanum.Data.Content;
using Arcanum.Data.Hd;
using Arcanum.Data.Tests.Hd;
using Arcanum.Session.Launcher;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Session.Tests;

/// <summary>Series D of the Steam pictures (docs/ui/steam-library-pictures.md): which file, which cut, when it is made again. Every picture here is made up.</summary>
[TestClass]
public sealed class SteamSeriesDTests
{
    private const string Menu = "data/art/interface/mainmenuback.art", Splash = "data/art/splash/splash1.bmp";
    private static readonly (byte R, byte G, byte B) Red = (200, 40, 40), Green = (40, 200, 40), Blue = (40, 40, 200), Grey = (120, 120, 120);

    private string _root = null!, _game = null!, _out = null!;

    [TestInitialize]
    public void Create()
    {
        Directory.CreateDirectory(_root = Path.Combine(Path.GetTempPath(), "arc-steam-d-" + Guid.NewGuid().ToString("N")));
        (_game, _out) = (Path.Combine(_root, "game"), Path.Combine(_root, "user", "series-d"));
        Directory.CreateDirectory(Path.Combine(_game, "modules"));
        foreach (var name in new[] { "tig.dat", "arcanum1.dat", "arcanum2.dat", "modules/Arcanum.dat" }) File.WriteAllBytes(Path.Combine(_game, name), EmptyDat());
        Write(Menu, Art(800, 600, Red));
        Write(Splash, Bitmap(800, 400, (x, y) => x < 4 ? Blue : y < 40 ? Grey : Green));
    }

    [TestCleanup]
    public void Remove() => Directory.Delete(_root, recursive: true);

    [TestMethod]
    public void Without_a_pack_the_four_pictures_come_from_the_games_own_files()
    {
        var made = Make();
        Assert.AreEqual(SteamSeriesDStatus.Made, made.Status, made.Detail);
        Assert.AreEqual("menu from the game, start-up picture from the game", made.Detail);
        HdPngImage tall = Picture(made.Files!.Tall), wide = Picture(made.Files.Wide), hero = Picture(made.Files.Hero), logo = Picture(made.Files.Logo);
        Assert.AreEqual((600, 900), (tall.Width, tall.Height));
        Assert.AreEqual((920, 430), (wide.Width, wide.Height));
        Assert.AreEqual((3840, 1240), (hero.Width, hero.Height));
        Assert.AreEqual((1280, 450), (logo.Width, logo.Height));
        Near(Red, tall, 20, 20);
        Near(Mix(Red, .93), tall, 599, 450);
        Assert.AreNotEqual(At(tall, 20, 300), At(tall, 300, 300), "the icon stands in the middle");
        // The dark strip at the left of the start-up picture is cut off, and the background begins under its first tenth.
        Near(Grey, wide, 5, 5);
        Near(Green, wide, 20, 420);
        Near(Mix(Grey, .66), wide, 919, 5);
        Near(Green, hero, 1920, 200);
        Near(Green, hero, 3839, 1239);
    }

    [TestMethod]
    public void The_packs_redraws_are_used_and_a_broken_one_gives_way_to_the_game()
    {
        var pack = Pack();
        Assert.AreEqual("menu from the HD pack, start-up picture from the HD pack", Make(pack).Detail);
        Near(Blue, Picture(Path.Combine(_out, "tall.png")), 20, 20);
        Near(Grey, Picture(Path.Combine(_out, "hero.png")), 1920, 600);
        File.WriteAllBytes(Path.Combine(pack.Directory, "splash", "splash1-16x9.png"), [1, 2, 3]);
        var mended = Make(pack);
        Assert.AreEqual((SteamSeriesDStatus.Made, "menu from the HD pack, start-up picture from the game"), (mended.Status, mended.Detail));
        // The pack alone is enough.
        File.Delete(Path.Combine(_game, Menu));
        Assert.AreEqual(SteamSeriesDStatus.Made, Make(pack).Status);
    }

    [TestMethod]
    public void The_files_are_made_again_only_when_something_they_come_from_changed()
    {
        var pack = Pack();
        Assert.AreEqual(SteamSeriesDStatus.Made, Make().Status);
        Assert.AreEqual(SteamSeriesDStatus.Found, Make().Status);
        Write(Menu, Art(800, 600, Green));
        Assert.AreEqual(SteamSeriesDStatus.Made, Make().Status, "the game's file");
        Assert.AreEqual(SteamSeriesDStatus.Made, Make(pack).Status, "a pack");
        Assert.AreEqual(SteamSeriesDStatus.Found, Make(pack).Status);
        File.WriteAllBytes(Path.Combine(pack.Directory, "main-menu-16x9.png"), Plate(Red));
        Assert.AreEqual(SteamSeriesDStatus.Made, Make(pack).Status, "a picture the manifest does not list");
        File.WriteAllBytes(Path.Combine(_out, "wide.png"), [0]);
        Assert.AreEqual(SteamSeriesDStatus.Made, Make(pack).Status, "a damaged result");
        Assert.AreEqual(SteamSeriesDStatus.Made, Make().Status, "no pack any more");
    }

    [TestMethod]
    [DataRow(Menu, null, "art/interface/mainmenuback.art missing")]
    [DataRow(Menu, 40, "art/interface/mainmenuback.art broken")]
    [DataRow(Splash, null, "art/splash/splash1.bmp missing")]
    [DataRow(Splash, 900, "art/splash/splash1.bmp broken")]
    public void A_missing_or_broken_source_offers_nothing_and_leaves_no_old_picture(string file, int? kept, string detail)
    {
        Make();
        var path = Path.Combine(_game, file);
        var bytes = File.ReadAllBytes(path);
        File.Delete(path);
        if (kept is { } length) File.WriteAllBytes(path, bytes[..length]);
        var made = Make();
        Assert.AreEqual((SteamSeriesDStatus.NoSource, null, detail), (made.Status, made.Files, made.Detail));
        Assert.IsEmpty(Directory.GetFiles(_out));
    }

    [TestMethod]
    public void A_source_of_another_shape_is_broken()
    {
        Write(Splash, Bitmap(400, 400, (_, _) => Green));
        Assert.AreEqual("art/splash/splash1.bmp broken", Make().Detail);
        Write(Splash, Bitmap(40, 20, (_, _) => Green));
        Assert.AreEqual("art/splash/splash1.bmp broken", Make().Detail);
    }

    [TestMethod]
    public void A_folder_that_cannot_be_written_is_a_result_without_a_path()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_out)!);
        File.WriteAllBytes(_out, [1]);
        var made = Make();
        Assert.AreEqual((SteamSeriesDStatus.NotWritten, null), (made.Status, made.Files));
        Assert.DoesNotContain(_root, made.Detail);
    }

    /// <summary>With <c>ARC_STEAM_D_OUT</c> the pictures are kept there for the eye, else they go; with <c>ARC_STEAM_D_PACK</c> they come from that HD pack.</summary>
    [TestMethod, TestCategory("RealData")]
    public void The_installed_game_gives_all_four_and_is_only_read()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        var pack = Environment.GetEnvironmentVariable("ARC_STEAM_D_PACK") is { Length: > 0 } folder ? HdPack.Open(folder).Pack : null;
        var target = Environment.GetEnvironmentVariable("ARC_STEAM_D_OUT") is { Length: > 0 } kept ? kept : _out;
        var before = State(root, pack);
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var made = SteamSeriesD.FindOrMake(stack, pack, target);
        Console.WriteLine($"{made.Status} {made.Detail} ms={clock.ElapsedMilliseconds}");
        Assert.IsNotNull(made.Files, made.Detail);
        var sizes = new[] { made.Files.Tall, made.Files.Wide, made.Files.Hero, made.Files.Logo }.Select(file => HdPng.ReadHeader(File.ReadAllBytes(file)).Header!).Select(header => (header.Width, header.Height));
        CollectionAssert.AreEqual(new[] { (600, 900), (920, 430), (3840, 1240), (1280, 450) }, sizes.ToArray());
        Assert.AreEqual(SteamSeriesDStatus.Found, SteamSeriesD.FindOrMake(stack, pack, target).Status);
        Assert.AreEqual(before, State(root, pack), "a source was written to");

        static string State(string game, HdPack? pack) => string.Join('\n', new[] { game, pack?.Directory }.OfType<string>()
            .SelectMany(folder => new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories)).Select(file => $"{file.FullName} {file.Length} {file.LastWriteTimeUtc.Ticks}").Order(StringComparer.Ordinal));
    }

    private SteamSeriesDResult Make(HdPack? pack = null)
    {
        using var stack = ContentStack.Open(ContentMountPlan.Discover(_game).Plan!).Stack!;
        return SteamSeriesD.FindOrMake(stack, pack, _out);
    }

    private HdPack Pack()
    {
        var made = new SyntheticHdPack(Path.Combine(_root, "pack"));
        made.WriteFile("main-menu-16x9.png", Plate(Blue));
        made.WriteFile("splash/splash1-16x9.png", Plate(Grey));
        var opened = HdPack.Open(made.Write());
        Assert.AreEqual(HdPackOpenStatus.Opened, opened.Status, opened.Detail);
        return opened.Pack!;
    }

    private static byte[] Plate((byte R, byte G, byte B) colour)
    {
        var rgba = new byte[640 * 360 * 4];
        for (var at = 0; at < rgba.Length; at += 4) (rgba[at], rgba[at + 1], rgba[at + 2], rgba[at + 3]) = (colour.R, colour.G, colour.B, 255);
        return HdPng.EncodeRgba(640, 360, rgba);
    }

    private static HdPngImage Picture(string path) => HdPng.Decode(File.ReadAllBytes(path), 3840 * 1240).Image!;
    private static (byte R, byte G, byte B) At(HdPngImage picture, int x, int y) => (picture.Rgba[(y * picture.Width + x) * 4], picture.Rgba[(y * picture.Width + x) * 4 + 1], picture.Rgba[(y * picture.Width + x) * 4 + 2]);
    private static (byte R, byte G, byte B) Mix((byte R, byte G, byte B) from, double force) => ((byte)(from.R * (1 - force) + 8 * force + .5), (byte)(from.G * (1 - force) + 4 * force + .5), (byte)(from.B * (1 - force) + 2 * force + .5));

    private static void Near((byte R, byte G, byte B) expected, HdPngImage picture, int x, int y)
    {
        var got = At(picture, x, y);
        Assert.IsTrue(Math.Abs(expected.R - got.R) <= 2 && Math.Abs(expected.G - got.G) <= 2 && Math.Abs(expected.B - got.B) <= 2, $"({x}, {y}): {got}, expected {expected}");
    }

    private void Write(string relative, byte[] bytes)
    {
        var path = Path.Combine(_game, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    private static byte[] EmptyDat()
    {
        using var stream = new MemoryStream();
        void I32(int value) { Span<byte> bytes = stackalloc byte[4]; BinaryPrimitives.WriteInt32LittleEndian(bytes, value); stream.Write(bytes); }
        I32(0); stream.Write(new byte[16]); stream.Write("1TAD"u8); I32(0); I32(4 + 28);
        return stream.ToArray();
    }

    /// <summary>An interface art of one frame (flag 1: one group) in one colour, stored without compression.</summary>
    private static byte[] Art(int width, int height, (byte R, byte G, byte B) colour)
    {
        const int header = 132, palette = 1024, frame = 28;
        var bytes = new byte[header + palette + frame + width * height];
        void I32(int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(at), value);
        I32(0, 1); I32(4, 10); I32(8, 8); I32(12, 1); I32(32, 1);
        (bytes[header + 4], bytes[header + 5], bytes[header + 6]) = (colour.B, colour.G, colour.R);
        I32(header + palette, width); I32(header + palette + 4, height); I32(header + palette + 8, width * height);
        bytes.AsSpan(header + palette + frame).Fill(1);
        return bytes;
    }

    private static byte[] Bitmap(int width, int height, Func<int, int, (byte R, byte G, byte B)> colour)
    {
        var stride = (width * 3 + 3) / 4 * 4;
        var file = new byte[54 + stride * height];
        (file[0], file[1]) = ((byte)'B', (byte)'M');
        void I32(int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(at), value);
        I32(10, 54); I32(14, 40); I32(18, width); I32(22, height);
        (file[26], file[28]) = (1, 24);
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var at = 54 + (height - 1 - y) * stride + x * 3;
                (file[at + 2], file[at + 1], file[at]) = colour(x, y);
            }
        return file;
    }
}
