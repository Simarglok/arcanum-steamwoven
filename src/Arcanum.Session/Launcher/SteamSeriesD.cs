using System.Security.Cryptography;
using System.Text;
using Arcanum.Data;
using Arcanum.Data.Characters;
using Arcanum.Data.Content;
using Arcanum.Data.Hd;

namespace Arcanum.Session.Launcher;

/// <summary>The PNG files of one series of Steam pictures on this device.</summary>
/// <param name="Tall">The tall cover, 600 × 900.</param>
/// <param name="Wide">The wide cover, 920 × 430.</param>
/// <param name="Hero">The background, 3840 × 1240, without text.</param>
/// <param name="Logo">The name on clear ground, 1280 × 450.</param>
public sealed record SteamPictureFiles(string Tall, string Wide, string Hero, string Logo);

public enum SteamSeriesDStatus
{
    /// <summary>The files of an earlier call still fit the game and the HD pack.</summary>
    Found,
    Made,
    /// <summary>A picture of the game that is needed is missing or broken; the series is not offered.</summary>
    NoSource,
    /// <summary>The folder of the pictures could not be written; the series is not offered.</summary>
    NotWritten,
}

/// <param name="Files">The four files; null when the series is not offered.</param>
/// <param name="Detail">Words for the log: names of the game's files and of failures, never a path of the player.</param>
public sealed record SteamSeriesDResult(SteamSeriesDStatus Status, SteamPictureFiles? Files, string Detail);

/// <summary>
/// Series D of the Steam pictures: cut from the menu and the first start-up picture of the player's own game, or from their redraws in the HD pack, with our name and the app icon over
/// them, by the rule of docs/ui/steam-library-pictures.md. The game and the pack are only read. The files show original art: they stay in the player's folder and are never packed,
/// logged or sent. (ARC-DEV-7058)
/// </summary>
public static class SteamSeriesD
{
    /// <summary>Counted up when the rule or the drawing changes, so that older files are made again.</summary>
    private const int Recipe = 1;
    private const string MenuPath = "art/interface/mainmenuback.art", SplashPath = "art/splash/splash1.bmp", SplashStem = "splash1";
    private const string ManifestName = "made.txt";
    private const int MaxSourceBytes = 8 * 1024 * 1024, MaxSide = 2048, MinHeight = 300;
    private const double Edge = .005;
    private static readonly Lock Gate = new();

    /// <summary>One picture of the game: the game's own file, and its redraw in the HD pack when there is one.</summary>
    /// <param name="Narrowest">The least width for its height that still holds every cut; the widest is 2:1.</param>
    private sealed record Source(string Path, double Narrowest, byte[]? Game, string? HdFile, Func<HdPack, HdWidePlateRead> ReadHd, Func<byte[], HdPngImage?> Decode);

    /// <summary>
    /// The four files of the series in <paramref name="folder"/>: those that lie there when they still fit the game and the pack, else newly made ones (a second or two: call it on a
    /// worker). When the series cannot be made, files of an earlier call are removed and the result says why. A failure is a result, not an exception.
    /// </summary>
    /// <param name="stack">The installed game's files.</param>
    /// <param name="pack">The HD pack in use, or null. A picture the pack lacks or that is broken there is taken from the game.</param>
    /// <param name="folder">A folder of the player's data that holds nothing else.</param>
    public static SteamSeriesDResult FindOrMake(ContentStack stack, HdPack? pack, string folder)
    {
        ArgumentNullException.ThrowIfNull(stack);
        ArgumentException.ThrowIfNullOrEmpty(folder);
        var files = new SteamPictureFiles(Path.Combine(folder, "tall.png"), Path.Combine(folder, "wide.png"), Path.Combine(folder, "hero.png"), Path.Combine(folder, "logo.png"));
        lock (Gate)
        {
            try
            {
                // The menu's art is read after the module is mounted, the start-up picture before.
                var menu = new Source(MenuPath, 4 / 3.0, Read(stack, MenuPath, ContentLoadPhase.ModuleLoaded), HdPack.MainMenuBackdropFile, hd => hd.ReadMainMenuBackdropReport(), DecodeArt);
                var splash = new Source(SplashPath, 16 / 9.0, Read(stack, SplashPath, ContentLoadPhase.GameStart), HdPack.StartupPictureFile(SplashStem), hd => hd.ReadStartupPictureReport(SplashStem), DecodeBitmap);
                var stamp = Stamp(pack, menu, splash);
                if (StillHolds(files, folder, stamp)) return new(SteamSeriesDStatus.Found, files, "as made before");

                var (menuPicture, menuHd) = Open(menu, pack);
                var (splashPicture, splashHd) = Open(splash, pack);
                var missing = new[] { (menu, menuPicture), (splash, splashPicture) }.Where(pair => pair.Item2 is null).Select(pair => $"{pair.Item1.Path} {(pair.Item1.Game is null ? "missing" : "broken")}").ToArray();
                if (missing.Length > 0) return NotOffered(folder, files, SteamSeriesDStatus.NoSource, string.Join(", ", missing));

                var logoBytes = Resource("steam-logo.png");
                var (logo, icon) = (Ours(logoBytes), Ours(Resource("app-icon.png")));
                var made = new (string Path, byte[] Png)[]
                {
                    (files.Tall, Png(Tall(menuPicture!, menuHd, logo, icon))), (files.Wide, Png(Wide(splashPicture!, logo))), (files.Hero, Png(Hero(splashPicture!))), (files.Logo, logoBytes),
                };
                Write(folder, stamp, made);
                return new(SteamSeriesDStatus.Made, files, $"menu from {From(menuHd)}, start-up picture from {From(splashHd)}");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return NotOffered(folder, files, SteamSeriesDStatus.NotWritten, error.GetType().Name);
            }
        }

        static string From(bool hd) => hd ? "the HD pack" : "the game";
    }

    /// <summary>The whole height of the menu around its empty frame, with the icon and the name in the frame; the lamp at the right falls into the dark.</summary>
    private static HdPngImage Tall(HdPngImage menu, bool hd, HdPngImage logo, HdPngImage icon)
    {
        var part = menu.Height * 2 / 3.0;
        var cover = SteamPictureCanvas.Cut(menu, menu.Width * (hd ? .519 : .515) - part / 2, 0, part, 600, 900);
        SteamPictureCanvas.Dim(cover, (x, _) => (x - .945) / .02, .93);
        var middle = hd ? 286 : 300;
        SteamPictureCanvas.Put(cover, SteamPictureCanvas.Trim(icon), 262, middle, 300);
        SteamPictureCanvas.Put(cover, logo, 344, middle, 552);
        return cover;
    }

    private static HdPngImage Wide(HdPngImage splash, HdPngImage logo)
    {
        var cover = SteamPictureCanvas.Cut(splash, splash.Width * Edge, 0, splash.Height * .72 * 920 / 430, 920, 430);
        SteamPictureCanvas.Dim(cover, (x, y) => Math.Clamp((x - .35) / .25, 0, 1) * Math.Clamp((.62 - y) / .3, 0, 1), .66);
        SteamPictureCanvas.Put(cover, logo, 430, 672, 104);
        return cover;
    }

    private static HdPngImage Hero(HdPngImage splash) => SteamPictureCanvas.Cut(splash, splash.Width * Edge, splash.Height * .10, splash.Width * (1 - 2 * Edge), 3840, 1240);

    /// <summary>The picture of the pack, else of the game; null when neither can be used.</summary>
    private static (HdPngImage? Picture, bool Hd) Open(Source source, HdPack? pack)
    {
        if (pack is not null && source.ReadHd(pack).Image is { } redrawn && Fits(redrawn)) return (redrawn, true);
        return source.Game is { } bytes && source.Decode(bytes) is { } own && Fits(own) ? (own, false) : (null, false);

        bool Fits(HdPngImage picture) => picture.Height >= MinHeight && picture.Width >= (int)(picture.Height * source.Narrowest) && picture.Width <= picture.Height * 2;
    }

    private static byte[]? Read(ContentStack stack, string path, ContentLoadPhase phase) =>
        ContentPhase.Candidate(stack, path, phase) is { } found && found.Length <= MaxSourceBytes && stack.Read(found) is { Status: ContentReadStatus.Read } read ? read.Bytes : null;

    private static HdPngImage? DecodeArt(byte[] file)
    {
        try
        {
            var frame = ArtDecoder.Decode(file, new ArtFrameSelection(0, 0, 0), new ArtDecoderOptions { AllowTrailingBytes = true, MaxDimension = MaxSide });
            return new(frame.Width, frame.Height, [.. frame.Rgba]);
        }
        catch (Exception error) when (error is ArtException or ArgumentOutOfRangeException) { return null; }
    }

    private static HdPngImage? DecodeBitmap(byte[] file) => PortraitBitmap.Decode(file) is { } picture ? new(picture.Width, picture.Height, picture.Rgba) : null;

    /// <summary>What the files are made from: the rule, the pack and the bytes of every picture it or the game has.</summary>
    private static string Stamp(HdPack? pack, params Source[] sources)
    {
        var text = new StringBuilder().Append(Recipe).Append(' ').Append(pack?.Identity.ManifestSha256 ?? "-");
        foreach (var source in sources)
            text.Append(' ').Append(source.Game is { } own ? Sha(own) : "-").Append(' ').Append(pack is not null && source.HdFile is { } name ? FileSha(Path.Combine([pack.Directory, .. name.Split('/')])) : "-");
        return Sha(Encoding.ASCII.GetBytes(text.ToString()));
    }

    private static bool StillHolds(SteamPictureFiles files, string folder, string stamp)
    {
        var manifest = new FileInfo(Path.Combine(folder, ManifestName));
        if (!manifest.Exists || manifest.Length > 4096) return false;
        return File.ReadAllText(manifest.FullName) == Manifest(stamp, All(files).Select(file => (file, FileSha(file))));
    }

    /// <summary>Writes the files one by one; the manifest goes first and comes last, so a start that died half-way leaves nothing that counts.</summary>
    private static void Write(string folder, string stamp, (string Path, byte[] Png)[] made)
    {
        Directory.CreateDirectory(folder);
        var manifest = Path.Combine(folder, ManifestName);
        File.Delete(manifest);
        foreach (var (path, png) in made) File.WriteAllBytes(path, png);
        File.WriteAllText(manifest, Manifest(stamp, made.Select(file => (file.Path, Sha(file.Png)))));
    }

    private static string Manifest(string stamp, IEnumerable<(string Path, string Sha)> files) => string.Concat(files.Select(file => $"{Path.GetFileName(file.Path)} {file.Sha}\n").Prepend(stamp + "\n"));

    private static SteamSeriesDResult NotOffered(string folder, SteamPictureFiles files, SteamSeriesDStatus status, string detail)
    {
        // An old set would show another game or pack than the one that is here.
        try { foreach (var file in All(files).Prepend(Path.Combine(folder, ManifestName))) if (File.Exists(file)) File.Delete(file); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { detail += ", old files left"; }
        return new(status, null, detail);
    }

    private static string[] All(SteamPictureFiles files) => [files.Tall, files.Wide, files.Hero, files.Logo];
    private static byte[] Png(HdPngImage picture) => HdPng.EncodeRgba(picture.Width, picture.Height, picture.Rgba);
    private static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    private static string FileSha(string path)
    {
        if (!File.Exists(path)) return "-";
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static HdPngImage Ours(byte[] png) => HdPng.Decode(png, 1024 * 1024).Image ?? throw new InvalidOperationException("our own picture does not decode");

    private static byte[] Resource(string name)
    {
        using var stream = typeof(SteamSeriesD).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException("no resource " + name);
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }
}
