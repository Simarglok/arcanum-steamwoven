using System.Text.Json.Nodes;
using Arcanum.Data.Characters;
using Arcanum.Data.Hd;
using Arcanum.Presentation;
using Arcanum.Presentation.Steamwoven;
using Godot;

namespace Arcanum.TerrainViewer;

public static partial class TerrainViewerSelfTest
{
    // An HD pack and a kit part as WebP, with the decoder the game uses: the pixels of a lossless picture are those of the PNG, a lossy one is close, damaged data gives no frame,
    // the tiles of a town that share a file share a texture, the texture cache makes one entry for a shared file, and the kit takes a lossless part only. Synthetic pictures.
    private static void AssertHdWebp()
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("HD WebP self-test: " + why); }
        const int Scale = 4, Width = 64, Height = 32;
        static byte[] Bmp(int seed)
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            writer.Write((byte)'B'); writer.Write((byte)'M'); writer.Write(54 + Width * 3 * Height); writer.Write(0); writer.Write(54);
            foreach (var value in new[] { 40, Width, Height, 1 | 24 << 16, 0, Width * 3 * Height, 0, 0, 0, 0 }) writer.Write(value);
            for (var i = 0; i < Width * Height; i++) { writer.Write((byte)(i % Width * 3)); writer.Write((byte)(i / Width * 7)); writer.Write((byte)seed); }
            return stream.ToArray();
        }
        static byte[] Redraw(byte[] legacy)
        {
            var hd = new byte[Width * Scale * Height * Scale * 4];
            for (var i = 0; i < hd.Length / 4; i++)
            {
                var from = (i / (Width * Scale) / Scale * Width + i % (Width * Scale) / Scale) * 4;
                (hd[i * 4], hd[i * 4 + 1], hd[i * 4 + 2], hd[i * 4 + 3]) = ((byte)(255 - legacy[from]), legacy[from + 1], legacy[from + 2], 255);
            }
            return hd;
        }
        static byte[] Webp(byte[] rgba, int width, int height, bool lossy)
        {
            using var image = Image.CreateFromData(width, height, false, Image.Format.Rgba8, rgba);
            return image.SaveWebpToBuffer(lossy, 0.95f);
        }

        // A lossless file whose data ends after some bytes, with sizes that say so.
        static byte[] Cut(byte[] webp, int data)
        {
            var cut = webp[..(20 + data)];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(cut.AsSpan(4), cut.Length - 8);
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(cut.AsSpan(16), data);
            return cut;
        }

        byte[][] tiles = [Bmp(90), Bmp(90), Bmp(90), Bmp(160)];
        var legacy = tiles.Select(tile => PortraitBitmap.Decode(tile)!.Rgba).ToArray();
        string[] paths = [.. Enumerable.Range(1, 4).Select(i => $"townmap/ashbury/ashbury00000{i}.bmp")];
        var portraits = new[] { "portrait/one.bmp", "portrait/two.bmp" };
        var root = ViewerAutomatedStorage.TempFolder("arc-hd-webp-selftest-");
        var (oldPack, oldEnabled) = (InterfaceHd.Pack, InterfaceHd.Enabled);
        try
        {
            var folder = System.IO.Path.Combine(root, "pack");
            var written = HdInterfacePackWriter.Write(folder, "webp-selftest", Scale, [], DateTimeOffset.UnixEpoch,
                [.. portraits.Select(path => new HdBuiltPortrait(path, Width, Height, legacy[0], Redraw(legacy[0])))],
                townTiles: [.. paths.Select((path, i) => new HdBuiltTownTile(path, Width, Height, legacy[i], () => Redraw(legacy[i])))]);
            Require(written.Status == HdInterfaceWriteStatus.Written, "the PNG pack is written: " + written.Detail);
            var png = HdPack.Open(folder, GodotWebp.Pack).Pack!;

            // The same pack as the form for other devices: tiles 1 and 2 and both portraits are one lossless file, tile 3 is lossy, tile 4 lossless.
            HdPack Converted(string name, Func<int, byte[], byte[]>? spoil = null)
            {
                var to = System.IO.Path.Combine(root, name);
                System.IO.Directory.CreateDirectory(System.IO.Path.Combine(to, "interface"));
                System.IO.File.Copy(System.IO.Path.Combine(folder, png.RecipeFile), System.IO.Path.Combine(to, png.RecipeFile));
                var manifest = JsonNode.Parse(System.IO.File.ReadAllBytes(System.IO.Path.Combine(folder, HdPack.ManifestFile)))!;
                manifest["schema"] = 2;
                foreach (var entry in manifest["entries"]!.AsArray())
                {
                    var tile = Array.IndexOf(paths, (string?)entry!["townmap"]?["path"]);
                    var (picture, lossy) = (tile == 3 ? 3 : 0, tile == 2);
                    var webp = Webp(Redraw(legacy[picture]), Width * Scale, Height * Scale, lossy);
                    if (spoil is not null) webp = spoil(tile, webp);
                    var file = $"interface/{(lossy ? "lossy" : "lossless")}-{picture}.webp";
                    System.IO.File.WriteAllBytes(System.IO.Path.Combine(to, file), webp);
                    (entry["file"], entry["sha256"], entry["bytes"]) = (file, Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(webp)), webp.Length);
                }
                System.IO.File.WriteAllText(System.IO.Path.Combine(to, HdPack.ManifestFile), manifest.ToJsonString());
                var opened = HdPack.Open(to, GodotWebp.Pack);
                return opened.Pack ?? throw new InvalidOperationException($"HD WebP self-test: the pack does not open: {opened.Status} {opened.Detail}");
            }
            var pack = Converted("webp");
            Require(pack.VerifyIntegrity().Intact && System.IO.Directory.GetFiles(System.IO.Path.Combine(pack.Directory, "interface")).Length == 3, "six entries, three files, all whole");
            var queries = paths.Select((path, i) => HdTownMapKey.Query(path, Width, Height, legacy[i])).ToArray();
            for (var i = 0; i < paths.Length; i++)
            {
                var (own, theirs) = (pack.ResolveSprite(queries[i], legacy[i]), png.ResolveSprite(queries[i], legacy[i]));
                Require(own.Status == HdFrameStatus.Hd && theirs.Status == HdFrameStatus.Hd, $"tile {i + 1} binds: {own.Status} {own.Invalid}");
                var far = own.Rgba!.Zip(theirs.Rgba!, (a, b) => Math.Abs(a - b)).Max();
                Require(i == 2 ? far is > 0 and < 40 : far == 0, $"tile {i + 1} is {far} away from the PNG");
            }

            InterfaceHd.Configure(pack, true);
            var shared = new TownMapSharedTiles();
            var textures = paths.Select((path, i) => TownMapHd.Texture(path, tiles[i], shared)).ToArray();
            Require(textures.All(texture => texture is HdInterfaceTexture { IsHd: true }), "every tile draws its redraw");
            Require(ReferenceEquals(textures[0], textures[1]) && textures.Distinct().Count() == 3, "the two tiles of one file are one texture, the others have their own");
            Require(textures.Select(texture => shared.IsNew((HdInterfaceTexture)texture!)).SequenceEqual([true, false, true, true]), "a shared texture is new to the town once");
            Require(TownMapHd.Check(textures[1], pack).Ok && !shared.Stale, "the shared texture passes the smoke's check");
            InterfaceHd.Configure(png, true);
            Require(shared.Stale && shared.Find(queries[0]) is null, "with another pack the shared textures are not used any more");
            Require(TownMapHd.Texture(paths[0], tiles[0], new()) is { } one && TownMapHd.Texture(paths[1], tiles[1], new()) is { } two && !ReferenceEquals(one, two), "a PNG pack shares nothing");
            InterfaceHd.Configure(null, false);
            foreach (var texture in textures.Distinct().OfType<HdInterfaceTexture>()) texture.Release();

            var cache = new HdOptimizedCache(System.IO.Path.Combine(root, "cache"));
            HdOptimizedStore.Convert(pack, cache, default, 0);
            Require(System.IO.Directory.GetFiles(cache.Root, "*" + HdOptimizedCache.Extension, System.IO.SearchOption.AllDirectories).Length == 1, "two portraits of one file are one entry of the texture cache");
            var portrait = pack.InterfaceSprites.First();
            Require(cache.TryRead(portrait.Sha256, Width * Scale, Height * Scale) is { } chain && chain.AsSpan(0, Width * Scale * Height * Scale * 4).SequenceEqual(Redraw(legacy[0])), "the entry holds the picture's pixels");

            // The head is right and the data behind it is not: a refusal, and the frame draws the original.
            var spoilt = Converted("spoilt", (tile, webp) => tile == 3 ? Cut(webp, 24) : webp);
            var damaged = spoilt.ResolveSprite(queries[3], legacy[3]);
            Require(spoilt.VerifyIntegrity().Intact && (damaged.Status, damaged.Invalid) == (HdFrameStatus.Invalid, HdInvalidReason.WebpMalformed), $"damaged data gives no frame: {damaged.Status} {damaged.Invalid}");
            Require(spoilt.ResolveSprite(queries[0], legacy[0]).Status == HdFrameStatus.Hd, "and the other frames are as they were");

            var (wide, tall) = (Width * Scale, Height * Scale);
            var file = System.IO.Path.Combine(root, "part.webp");
            string Part(byte[] webp, int width)
            {
                System.IO.File.WriteAllBytes(file, webp);
                using var image = GodotWebp.KitPart(file, new("part", width, tall, true), out var problem);
                if (image is null) return problem;
                return image.GetData().AsSpan().SequenceEqual(Redraw(legacy[0])) ? "" : "other pixels";
            }
            Require(Part(Webp(Redraw(legacy[0]), wide, tall, lossy: false), wide).Length == 0, "a lossless kit part has the pixels of its PNG");
            Require(Part(Webp(Redraw(legacy[0]), wide, tall, lossy: true), wide).Contains("not lossless", StringComparison.Ordinal), "a lossy kit part is refused");
            Require(Part(Webp(Redraw(legacy[0]), wide, tall, lossy: false), wide + 1).Contains("the file is not", StringComparison.Ordinal), "a kit part of another size is refused");
            Require(Part(HdPng.EncodeRgba(wide, tall, Redraw(legacy[0])), wide).Contains("Malformed", StringComparison.Ordinal), "a PNG named .webp is refused");
        }
        finally
        {
            InterfaceHd.Configure(oldPack, oldEnabled);
            System.IO.Directory.Delete(root, recursive: true);
        }
        GD.Print("ARC-DEV-7068 self-test HD WebP PASS");
    }
}
