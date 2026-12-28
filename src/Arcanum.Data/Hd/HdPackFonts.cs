using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Arcanum.Data.Hd;

/// <summary>A text of the font's terms kept beside it in the pack (never read by the game).</summary>
public sealed record HdFontTerms(string File, string Sha256, long Bytes);
/// <summary>One font file of the player's own in the pack: the interface ARTs (numbers of <c>interface.mes</c>) it is drawn for, the file and where it comes from.</summary>
public sealed record HdPackFont(IReadOnlyList<int> Arts, string File, string Sha256, long Bytes, string Name, string Version, string Author, string Source, string Terms,
    IReadOnlyList<HdFontTerms> TermsFiles);

/// <summary>Why a pack gives a font or none. Every value but <see cref="Found"/> means "draw the fallback"; none of them concerns the rest of the pack.</summary>
public enum HdPackFontStatus
{
    Found, PackRejected, NoList, ListUnreadable, ListInvalid, NoEntry, FileMissing, FileUnreadable, TooLarge, SizeMismatch, HashMismatch, NotAFont,
}
/// <param name="Data">The whole font file, checked; null unless <see cref="HdPackFontStatus.Found"/>.</param>
public sealed record HdPackFontRead(HdPackFontStatus Status, HdPackFont? Font = null, byte[]? Data = null);

/// <summary>The font files of the player's own in a pack (ARC-UI-6531), listed in <c>fonts/fonts.json</c> beside the manifest (docs/formats/hd-pack.md, Font
/// files), so a pack without them and an older reader are as before. List, paths and files are untrusted: every refusal is a status, nothing is thrown for
/// pack content, and a font is checked only as far as its table directory (the text engine parses it).</summary>
public sealed partial class HdPackFonts
{
    public const string ListFile = "fonts/fonts.json";
    public const string Kind = "arcanum-steamwoven-hd-pack-fonts";
    public const long MaxListBytes = 256 * 1024, MaxFontBytes = 8 * 1024 * 1024, MaxTermsBytes = 1024 * 1024;
    public const int MaxFonts = 32, MaxArts = 16, MaxTermsFiles = 8;
    private const string Folder = "fonts/";

    private readonly string _directory;

    private HdPackFonts(string directory, HdPackFontStatus status, IReadOnlyList<HdPackFont> fonts, string? detail = null)
    { _directory = directory; Status = status; Fonts = fonts; Detail = detail; }

    /// <summary><see cref="HdPackFontStatus.Found"/> when the list was read, else why there is none.</summary>
    public HdPackFontStatus Status { get; }
    public string? Detail { get; }
    public IReadOnlyList<HdPackFont> Fonts { get; }

    [GeneratedRegex("^https://[!-~]{1,292}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex SourcePattern();

    /// <summary>Reads the list of an opened pack; no font file is touched.</summary>
    public static HdPackFonts Open(HdPack pack)
    {
        ArgumentNullException.ThrowIfNull(pack);
        if (pack.Review == HdReviewStatus.Rejected) return new(pack.Directory, HdPackFontStatus.PackRejected, []);
        var raw = HdPack.ReadFile(pack.Directory, ListFile, MaxListBytes, out var status);
        if (raw is null)
            return new(pack.Directory, status switch
            {
                HdPackOpenStatus.NotFound => HdPackFontStatus.NoList,
                HdPackOpenStatus.TooLarge => HdPackFontStatus.TooLarge,
                _ => HdPackFontStatus.ListUnreadable,
            }, []);
        try
        {
            using var document = JsonDocument.Parse(raw, HdJson.Options);
            return new(pack.Directory, HdPackFontStatus.Found, Parse(document.RootElement));
        }
        catch (JsonException) { return new(pack.Directory, HdPackFontStatus.ListInvalid, [], "not JSON"); }
        catch (HdFormatException error) { return new(pack.Directory, HdPackFontStatus.ListInvalid, [], error.Message); }
    }

    /// <summary>The font of one interface ART with its bytes, or the reason there is none.</summary>
    public HdPackFontRead Read(int art)
    {
        if (Status != HdPackFontStatus.Found) return new(Status);
        if (Fonts.FirstOrDefault(f => f.Arts.Contains(art)) is not { } font) return new(HdPackFontStatus.NoEntry);
        var data = HdPack.ReadFile(_directory, font.File, MaxFontBytes, out var status);
        if (data is null)
            return new(status switch
            {
                HdPackOpenStatus.NotFound => HdPackFontStatus.FileMissing,
                HdPackOpenStatus.TooLarge => HdPackFontStatus.TooLarge,
                _ => HdPackFontStatus.FileUnreadable,
            }, font);
        if (data.LongLength != font.Bytes) return new(HdPackFontStatus.SizeMismatch, font);
        if (HdPackPath.Sha256(data) != font.Sha256) return new(HdPackFontStatus.HashMismatch, font);
        return IsFont(data) ? new(HdPackFontStatus.Found, font, data) : new(HdPackFontStatus.NotAFont, font);
    }

    /// <summary>A single TrueType or OpenType font (no collection, no web font) whose tables all lie inside the file: the rules of <c>pack_fonts.sfnt_problem</c>.</summary>
    internal static bool IsFont(ReadOnlySpan<byte> data)
    {
        if (data.Length < 12) return false;
        if (!data[..4].SequenceEqual("\0\u0001\0\0"u8) && !data[..4].SequenceEqual("true"u8) && !data[..4].SequenceEqual("OTTO"u8)) return false;
        var count = BinaryPrimitives.ReadUInt16BigEndian(data[4..]);
        var start = 12 + 16 * count;
        if (count is 0 or > 64 || start > data.Length) return false;
        var tables = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < count; i++)
        {
            var row = data.Slice(12 + 16 * i, 16);
            var (offset, length) = (BinaryPrimitives.ReadUInt32BigEndian(row[8..]), BinaryPrimitives.ReadUInt32BigEndian(row[12..]));
            if (offset < start || (long)offset + length > data.Length) return false;
            var tag = Encoding.Latin1.GetString(row[..4]);
            if (!tables.TryAdd(tag, (int)offset)) return false;
            if (tag == "head" && (length < 54 || BinaryPrimitives.ReadUInt32BigEndian(data[((int)offset + 12)..]) != 0x5F0F3CF5)) return false;
        }
        string[] needed = ["cmap", "head", "hhea", "hmtx", "maxp"];
        return needed.All(tables.ContainsKey)
            && (tables.ContainsKey("glyf") && tables.ContainsKey("loca") || tables.ContainsKey("CFF ") || tables.ContainsKey("CFF2"));
    }

    private static List<HdPackFont> Parse(JsonElement element)
    {
        var root = HdJson.Object(element, "fonts", ["schema", "kind", "fonts"]);
        HdJson.Schema(root, Kind);
        var (fonts, arts, files) = (new List<HdPackFont>(), new HashSet<int>(), new HashSet<string>(StringComparer.Ordinal) { ListFile });
        foreach (var (item, index) in HdJson.Array(root["fonts"], "fonts.fonts", 0, MaxFonts).Select((item, index) => (item, index)))
        {
            var path = $"fonts.fonts[{index}]";
            var f = HdJson.Object(item, path, ["arts", "file", "sha256", "bytes", "name", "version", "author", "source", "terms", "termsFiles"]);
            var own = HdJson.Array(f["arts"], path + ".arts", 1, MaxArts).Select(a => HdJson.Int(a, path + ".arts", 0, 65535)).ToArray();
            if (own.Any(a => !arts.Add(a))) throw HdJson.Invalid(path + ".arts", "names an art that has a font already");
            var (file, sha, bytes) = FileOf(f, path, [".ttf", ".otf"], MaxFontBytes, files);
            var terms = HdJson.Array(f["termsFiles"], path + ".termsFiles", 0, MaxTermsFiles).Select((t, i) =>
            {
                var at = $"{path}.termsFiles[{i}]";
                var (name, digest, size) = FileOf(HdJson.Object(t, at, ["file", "sha256", "bytes"]), at, [".txt", ".html"], MaxTermsBytes, files);
                return new HdFontTerms(name, digest, size);
            }).ToArray();
            fonts.Add(new(own, file, sha, bytes, Line(f["name"], path + ".name", 128), Line(f["version"], path + ".version", 128), Line(f["author"], path + ".author", 200),
                HdJson.Matching(f["source"], path + ".source", SourcePattern()), Line(f["terms"], path + ".terms", 1000), terms));
        }
        return fonts;
    }

    private static (string File, string Sha256, long Bytes) FileOf(Dictionary<string, JsonElement> row, string path, string[] types, long limit, HashSet<string> files)
    {
        var file = HdJson.String(row["file"], path + ".file");
        if (!HdPackPath.IsValid(file) || !file.StartsWith(Folder, StringComparison.Ordinal) || !types.Any(t => file.EndsWith(t, StringComparison.Ordinal)))
            throw new HdFormatException(HdFormatError.InvalidPath, $"{path}.file must be a portable path under {Folder} ending in {string.Join(" or ", types)}");
        if (!files.Add(file)) throw new HdFormatException(HdFormatError.DuplicateFile, path + ".file");
        return (file, HdJson.Digest(row["sha256"], path + ".sha256"), HdJson.Long(row["bytes"], path + ".bytes", 1, limit));
    }

    private static string Line(JsonElement element, string path, int max)
    {
        var value = HdJson.String(element, path);
        if (value.Length == 0 || value.Length > max || value.Any(c => c is < ' ' or > '~') || value != value.Trim())
            throw HdJson.Invalid(path, $"must be 1..{max} printable ASCII characters without outer spaces");
        return value;
    }
}
