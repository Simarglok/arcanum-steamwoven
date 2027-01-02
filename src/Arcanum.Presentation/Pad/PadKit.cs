using System.Globalization;
using System.Text.Json;
using Arcanum.Data.Hd;

namespace Arcanum.Presentation.Pad;

/// <summary>The names of the themes of the pad's interface, as their folders in <c>assets/pad-kit/themes</c> are called.</summary>
public static class PadThemes
{
    public const string Wood = "wood", Glass = "glass";
    public static IReadOnlyList<string> All { get; } = [Wood, Glass];
    /// <summary>The theme of a player who chose none.</summary>
    public const string Usual = Wood;
}

/// <summary>How a part fills its place: drawn as it is, brought to the size of the place (one cell of a bag), laid side by side, in three pieces whose middle repeats, beside each other or one over the other (a thin line keeps its width to the pixel), or in nine.</summary>
public enum PadStretch { Fixed, Fit, Tile, Three, Upright, Nine }

/// <summary>A part of the kit, a row of <c>parts.json</c>. All lengths are units of 1920 × 1080.</summary>
/// <param name="Cut">The corners: how far they reach from the left, above, the right and below, inside the place of the element.</param>
/// <param name="Out">How far the part reaches over the place of its element, with its shadow or its frame.</param>
/// <param name="Width">Of the whole picture, what reaches out included.</param>
public sealed record PadPart(string Name, PadStretch Stretch, (double Left, double Top, double Right, double Bottom) Cut, double Out, int Width, int Height)
{
    /// <summary>The pixels of a picture for one unit: the size of 3840 × 2160.</summary>
    public const int Master = 2;
}

/// <summary>A part that is laid for an element, and how far inside its box.</summary>
public readonly record struct PadLaid(PadPart Part, double Inset);

/// <summary>
/// The parts the pad's interface is drawn with (<c>assets/pad-kit</c>, docs/ui/console-interface/look.md): which parts a kind and state has, for which layers, and the inks of one theme. Needs neither Godot, a game nor a page, so the
/// launcher can read it too. What is missing or broken is told once, and the element that wanted it is drawn plainly.
/// </summary>
public sealed class PadKit
{
    /// <summary>The files of the style: what many screens share, and one for each group of screens.</summary>
    public static IReadOnlyList<string> Groups { get; } = ["base", "hud", "round", "pages", "talk", "things", "sheets", "rest", "hours", "launcher"];
    private const int MostParts = 256, LongestSide = 2048;
    /// <summary>The largest file of a kit that is read.</summary>
    public const int MostBytes = 16 * 1024 * 1024;

    private readonly Dictionary<string, PadPart> _parts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PadLaid[]> _style = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _groupOf = new(StringComparer.Ordinal);
    private readonly HashSet<string> _layers = new(StringComparer.Ordinal), _lost = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PadColour> _inks = new(StringComparer.Ordinal), _colours = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PadHair> _hairs = new(StringComparer.Ordinal);
    private readonly Func<string, byte[]?> _read;
    private readonly Action<string> _say;

    private PadKit(string theme, Func<string, byte[]?> read, Action<string> say) => (Theme, _read, _say) = (theme, read, say);

    public string Theme { get; }
    /// <summary>A panel with a side under this is drawn as a plate: the corners of a panel have no room.</summary>
    public double PanelFrom { get; private set; } = 240;
    /// <summary>The light lower edge of letters that are cut into metal; null: the theme has none.</summary>
    public PadColour? Edge { get; private set; }
    public IReadOnlyCollection<PadPart> Parts => _parts.Values;
    /// <summary>Every kind and state the style names, with the file it stands in.</summary>
    public IReadOnlyDictionary<string, string> Kinds => _groupOf;
    public IReadOnlyCollection<string> Inks => _inks.Keys;

    /// <summary>Reads the kit in one theme; null when there is none to draw with. Every fault is one line of <paramref name="say"/>.</summary>
    /// <param name="read">A file of the kit by its name there, such as <c>style/base.json</c>; null when it is missing.</param>
    public static PadKit? Read(string theme, Func<string, byte[]?> read, Action<string> say)
    {
        ArgumentNullException.ThrowIfNull(theme);
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(say);
        var kit = new PadKit(theme, read, say);
        if (!kit.File("parts.json", kit.ReadParts) || !kit.File($"themes/{theme}/theme.json", kit.ReadTheme)) return null;
        foreach (var group in Groups) kit.File($"style/{group}.json", root => kit.ReadStyle(group, root));
        return kit;
    }

    /// <summary>The picture of a part as its file is; null, and told, when it is missing or has another size than the manifest says.</summary>
    public byte[]? Picture(PadPart part)
    {
        ArgumentNullException.ThrowIfNull(part);
        var png = _read($"themes/{Theme}/{part.Name}.png");
        if (png is null) { Lose(part.Name, "its picture is missing"); return null; }
        if (HdPng.ReadHeader(png).Header is { } header && header.Width == part.Width * PadPart.Master && header.Height == part.Height * PadPart.Master) return png;
        Lose(part.Name, "its picture is broken or has another size than the manifest says");
        return null;
    }

    /// <summary>The part cannot be drawn: what wanted it is drawn plainly from now on. Told once.</summary>
    public void Lose(string part, string why)
    {
        lock (_lost) if (!_lost.Add(part)) return;
        _say($"the part '{part}' of the theme '{Theme}' is not drawn: {why}");
    }

    /// <summary>A group of the style names the layer; every other one is drawn plainly.</summary>
    public bool Dresses(string layer) => _layers.Contains(layer);

    /// <summary>The parts of a kind in a state (<c>.focus</c>, <c>.held</c>, <c>.marked</c>, <c>.grey</c>), from the lowest up; a state without an entry takes that of its kind. Null: it is drawn plainly.</summary>
    public IReadOnlyList<PadLaid>? For(string kind, string state = "")
    {
        for (var name = kind + state; ; name = name[..name.LastIndexOf('.')])
        {
            if (_style.TryGetValue(name, out var laid))
            {
                lock (_lost) { if (_lost.Count == 0) return laid; foreach (var one in laid) if (_lost.Contains(one.Part.Name)) return null; }
                return laid;
            }
            if (name.Length <= kind.Length) return null;
        }
    }

    /// <summary>The style has an entry of its own for this kind and state.</summary>
    public bool Names(string kind) => _style.ContainsKey(kind);

    /// <summary>The colour of a kind of text; a state without one takes that of its kind, a kind without one the usual ink.</summary>
    public PadColour Ink(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        for (var of = name; ; of = of[..of.LastIndexOf('.')])
        {
            if (_inks.TryGetValue(of, out var ink)) return ink;
            if (!of.Contains('.')) return _inks["text"];
        }
    }

    /// <summary>The thin line of a part that is laid by geometry; null: the part is its picture alone.</summary>
    public PadHair? Hair(string part) => _hairs.GetValueOrDefault(part);
    /// <summary>The parts whose lines are laid by geometry.</summary>
    public IReadOnlyCollection<string> Hairs => _hairs.Keys;

    /// <summary>What becomes of a colour a page chose itself, such as the blue of an open quest.</summary>
    public PadColour Of(PadColour own) => _colours.TryGetValue($"#{own.R:x2}{own.G:x2}{own.B:x2}", out var colour) ? colour with { A = own.A } : own;

    /// <summary>The colour of what code draws on the ground, <c>ground</c> or <c>ring</c>.</summary>
    public PadColour Mark(string name, PadColour plain) => _colours.TryGetValue(name, out var colour) ? colour with { A = plain.A } : plain;

    // A file with a fault is left out whole; what it would have said is not known then.
    private bool File(string name, Action<JsonElement> take)
    {
        try
        {
            if (_read(name) is not { } bytes) { _say($"the file '{name}' of the gamepad's kit is missing"); return false; }
            using var json = JsonDocument.Parse(bytes.AsMemory(bytes is [0xef, 0xbb, 0xbf, ..] ? 3 : 0));
            take(json.RootElement);
            return true;
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or FormatException or KeyNotFoundException or ArgumentException or IndexOutOfRangeException)
        {
            _say($"the file '{name}' of the gamepad's kit was not read: {error.Message}");
            return false;
        }
    }

    private void ReadParts(JsonElement root)
    {
        foreach (var row in root.EnumerateObject())
        {
            if (_parts.Count == MostParts) throw new FormatException("too many parts");
            if (row.Name.Length is 0 or > 64 || row.Name.Any(letter => !char.IsAsciiLetterLower(letter) && letter is not ('.' or '-'))) throw new FormatException($"'{row.Name}' is no name of a part");
            var (value, size) = (row.Value, row.Value.GetProperty("size"));
            var (width, height, beyond) = (size[0].GetInt32(), size[1].GetInt32(), value.GetProperty("out").GetDouble());
            var cut = value.GetProperty("cut");
            double Side(int side) => cut.ValueKind == JsonValueKind.Array ? cut[side].GetDouble() : cut.GetDouble();
            var part = new PadPart(row.Name, Enum.Parse<PadStretch>(value.GetProperty("stretch").GetString() ?? "", true), (Side(0), Side(1), Side(2), Side(3)), beyond, width, height);
            if (Fault(part) is { } fault) throw new FormatException($"'{row.Name}' {fault}");
            _parts.Add(row.Name, part);
        }
    }

    /// <summary>What is wrong with a row of the manifest: a piece that repeats has to be left between the corners.</summary>
    internal static string? Fault(PadPart part)
    {
        if (!Enum.IsDefined(part.Stretch)) return "has no known way to stretch";
        if (part.Width is < 1 or > LongestSide || part.Height is < 1 or > LongestSide) return "has no possible size";
        var (left, top, right, bottom) = part.Cut;
        if (!(part.Out >= 0 && left >= 0 && top >= 0 && right >= 0 && bottom >= 0)) return "has a length under nothing";
        if (part.Stretch is PadStretch.Three or PadStretch.Nine && left + right + 2 * part.Out >= part.Width || part.Stretch is PadStretch.Upright or PadStretch.Nine && top + bottom + 2 * part.Out >= part.Height) return "is smaller than its corners";
        return null;
    }

    private void ReadStyle(string group, JsonElement root)
    {
        var (rows, absent) = (new Dictionary<string, PadLaid[]>(StringComparer.Ordinal), new List<string>());
        foreach (var row in root.GetProperty("parts").EnumerateObject())
        {
            if (_style.ContainsKey(row.Name) || rows.ContainsKey(row.Name)) throw new FormatException($"'{row.Name}' stands in the style already");
            var laid = new List<PadLaid>();
            foreach (var one in row.Value.EnumerateArray())
            {
                var (name, inset) = one.ValueKind == JsonValueKind.String ? (one.GetString()!, 0) : (one.GetProperty("part").GetString()!, one.TryGetProperty("inset", out var by) ? by.GetDouble() : 0);
                if (name is null) throw new FormatException($"'{row.Name}' wants a part without a name");
                // Only what wants it is drawn plainly, as when its picture is missing.
                if (!_parts.TryGetValue(name, out var part))
                {
                    part = new(name, PadStretch.Fixed, default, 0, 1, 1);
                    absent.Add(name);
                }
                laid.Add(new(part, inset));
            }
            rows.Add(row.Name, [.. laid]);
        }
        string[] layers = root.TryGetProperty("layers", out var named) ? [.. named.EnumerateArray().Select(layer => layer.GetString() ?? throw new FormatException("a layer has no name"))] : [];
        if (root.TryGetProperty("panel_from", out var from)) PanelFrom = from.GetDouble();
        foreach (var (name, laid) in rows) (_style[name], _groupOf[name]) = (laid, group);
        _layers.UnionWith(layers);
        foreach (var name in absent) Lose(name, "the manifest does not have it");
    }

    private void ReadTheme(JsonElement root)
    {
        foreach (var ink in root.GetProperty("ink").EnumerateObject()) _inks[ink.Name] = Colour(ink.Value.GetString());
        if (!_inks.ContainsKey("text")) throw new FormatException("the theme has no ink 'text'");
        if (root.TryGetProperty("colours", out var colours)) foreach (var colour in colours.EnumerateObject()) _colours[colour.Name] = Colour(colour.Value.GetString());
        if (root.TryGetProperty("cut", out var edge)) Edge = Colour(edge.GetString()) with { A = 120 };
        // A part the manifest does not know is missing for itself and takes nothing else of the kit with it.
        if (root.TryGetProperty("hair", out var hairs)) foreach (var hair in hairs.EnumerateObject().Where(hair => _parts.ContainsKey(hair.Name))) _hairs[hair.Name] = ReadHair(hair.Name, hair.Value);
    }

    private PadHair ReadHair(string name, JsonElement row)
    {
        double Number(string key) => row.TryGetProperty(key, out var value) ? value.GetDouble() : 0;
        PadColour? Shade(string key) => row.TryGetProperty(key, out var value) ? Colour(value[0].GetString()) with { A = (byte)Math.Round(255 * Math.Clamp(value[1].GetDouble(), 0, 1)) } : null;
        var hair = new PadHair(Number("line"), Number("own"), Shade("colour") ?? throw new FormatException($"the line of '{name}' has no colour"), row.TryGetProperty("sides", out var sides) ? sides.GetString()! : PadHair.All)
        {
            Under = Shade("under"), Fade = Number("fade"), Beside = Shade("beside"),
        };
        var part = _parts[name];
        // The picture has to keep something of its corners, and only these ways of stretching know how to leave its edge out.
        if (hair.Line is not (> 0 and <= 6) || hair.Own < 0 || hair.Fade < 0 || hair.Fade == 0 && (part.Out != 0 || part.Stretch is not (PadStretch.Nine or PadStretch.Fit) || hair.Own > 0 && part.Stretch == PadStretch.Nine && hair.Own >= Math.Min(Math.Min(part.Cut.Left, part.Cut.Top), Math.Min(part.Cut.Right, part.Cut.Bottom))))
            throw new FormatException($"the line of '{name}' does not fit its part");
        return hair;
    }

    private static PadColour Colour(string? text) => text is { Length: 7 } && text[0] == '#' && uint.TryParse(text.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var rgb)
        ? new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb) : throw new FormatException($"'{text}' is no colour");
}
