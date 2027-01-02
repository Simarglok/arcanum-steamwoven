using System.Globalization;
using System.Text.Json;
using Arcanum.Session.Launcher;

namespace Arcanum.Presentation.Pad;

/// <summary>The motion of a style in milliseconds.</summary>
/// <param name="Enter">The element opens.</param>
/// <param name="Change">It shows another cell or foe while it is open.</param>
/// <param name="Exit">It closes and nothing opens in its place.</param>
public sealed record PadFightMotion(double Enter, double Change, double Exit, string Easing);

/// <param name="AccentFrom">The opacity an accent starts from, so that the first frame can be read.</param>
/// <param name="RestartGap">A change sooner than this after the last one starts no new accent.</param>
public sealed record PadFightMotions(double AccentFrom, PadFightCalm Calm, double RestartGap, IReadOnlyDictionary<string, double[]> Easing, string Glow);
public sealed record PadFightCalm(double Enter, double Exit, double From);

/// <summary>A line that is laid over the ground.</summary>
public sealed record PadFightLineLook(string Colour, double Width, double Opacity);

/// <summary>Reach 21: where a blow is left the ground is lit, where only the step is paid it is dark with fine lines.</summary>
public sealed record PadLanternLook(PadFightMotion Motion, PadLanternNear Near, PadLanternFar Far, double OpenFrom, double OpenRadius, double FarFrom, double ChangeLight, PadFightLineLook QuietEdge);
public sealed record PadLanternNear(string Light, string Warmth, double WarmthOpacity, double WarmthX, double WarmthY);
public sealed record PadLanternFar(string Dark, double DarkOpacity, string Line, double LineWidth, double LineOpacity, double LineStep);

/// <summary>Way 24: a scale with a long tick at every cell.</summary>
public sealed record PadEscapementLook(PadFightMotion Motion, double Every, double Flat, double Tick, double PointTick, double ShadowWidth, double ShadowOpacity, double Width, double PointWidth, string Colour, string PointColour,
    double Opacity, PadEscapementUnpaid Unpaid, PadEscapementBar Bar, PadEscapementGlint Glint);
public sealed record PadEscapementUnpaid(string Colour, double Opacity);
public sealed record PadEscapementBar(double Half, double ShadowWidth, double Width, string Colour, string Glint, double GlintWidth, double GlintAside, double GlintShorter);
public sealed record PadEscapementGlint(double Length, string Colour, double Opacity);

/// <summary>How a finish of the older styles lies in the ground.</summary>
/// <param name="Shadow">The opacity of the soft shadow under the mark.</param>
/// <param name="Mark">The opacity of the mark itself.</param>
/// <param name="Blur">How soft the shadow is, in units.</param>
public sealed record PadFightFinish(double Shadow, double Mark, double Blur);

/// <summary>Way 6: the dashes of a route on an old map and a cross where it ends. The finish c, broken, has dashes and a cross of its own.</summary>
public sealed record PadRouteLook(PadFightMotion Motion, double ShadowWidth, double Width, double[] Dash, double BrokenWidth, double[] BrokenDash, PadRouteCross Cross, PadFightUnpaid Unpaid);
public sealed record PadRouteCross(double X, double Y, double Width, double BrokenWidth, double ShadowWidth);

/// <summary>The part of a way the points do not pay for.</summary>
/// <param name="Shadow">How much wider its dark edge is.</param>
public sealed record PadFightUnpaid(string Colour, double Width, double[] Dash, double Shadow, double ShadowOpacity);

/// <summary>The hero's last cell in the ways 23 and 24.</summary>
public sealed record PadFightStop(string Shape, string Shadow, double ShadowWidth, double ShadowOpacity, string Colour, double Bead, double BeadAt, string BeadColour, double Scale, double ScaleShort);

/// <summary>The cell that was asked for and is not reached.</summary>
public sealed record PadFightRequest(double Size, string Shadow, double ShadowWidth, string Colour, double Width, double Opacity);

/// <summary>
/// The look of the marks of a fight, every number of it: <c>fight-marks.json</c>. A unit is a pixel of the world at its usual zoom, where a cell is 80 by 40; times are milliseconds. A colour is a name of the theme or <c>#rrggbb</c>.
/// The file is made from the table of the prototype (<c>tools/pad_kit/fight_marks.js</c>), so nothing is written into it by hand. It holds the styles that are not drawn yet too.
/// </summary>
public sealed class PadFightTable
{
    private static readonly JsonSerializerOptions Strict = new(JsonSerializerDefaults.Web) { RespectRequiredConstructorParameters = true };
    private static readonly Lazy<PadFightTable> Read = new(() =>
    {
        using var file = typeof(PadFightTable).Assembly.GetManifestResourceStream("fight-marks.json") ?? throw new InvalidOperationException("The table of the marks of a fight is not in the program.");
        return new(JsonDocument.Parse(file).RootElement);
    });

    private readonly JsonElement _root;

    private PadFightTable(JsonElement root)
    {
        _root = root;
        Motion = Part<PadFightMotions>("motion");
        Lantern = Part<PadLanternLook>("reach", "21");
        Escapement = Part<PadEscapementLook>("way", "24");
        Route = Part<PadRouteLook>("way", "6");
        Stop = Part<PadFightStop>("way", "stop");
        Request = Part<PadFightRequest>("way", "request");
        Foil = Part<PadFoilLook>("target", "25");
        Burnt = Part<PadBurntLook>("target", "26");
        Tintype = Part<PadTintypeLook>("target", "27");
        Darkroom = Part<PadDarkroomLook>("target", "28");
        Blade = Part<PadBladeLook>("target", "29");
        Sigils = Part<PadSigilsLook>("spell", "32");
        Transfer = Part<PadTransferLook>("spell", "33");
        Hand = Part<PadFightHand>("shot", "from");
        (SpellFriend, SpellFoe, SignShadow) = (Part<PadSpellSide>("spell", "friend"), Part<PadSpellSide>("spell", "foe"), At("spell", "signShadow").GetDouble());
        LightUnderDarkroom = At("quarrels", "lightUnderDarkroom").GetDouble();
        QuietRest = At("quarrels", "rest").GetDouble();
        (HalfWidth, HalfHeight) = (At("cell", "width").GetDouble() / 2, At("cell", "height").GetDouble() / 2);
    }

    public static PadFightTable Standard => Read.Value;

    public double HalfWidth { get; }
    public double HalfHeight { get; }
    public PadFightMotions Motion { get; }
    public PadLanternLook Lantern { get; }
    public PadEscapementLook Escapement { get; }
    public PadRouteLook Route { get; }
    public PadFightStop Stop { get; }
    public PadFightRequest Request { get; }
    public PadFoilLook Foil { get; }
    public PadBurntLook Burnt { get; }
    public PadTintypeLook Tintype { get; }
    public PadDarkroomLook Darkroom { get; }
    public PadBladeLook Blade { get; }
    public PadSigilsLook Sigils { get; }
    public PadTransferLook Transfer { get; }
    /// <summary>Where the hand of the hero is, from the middle of his cell.</summary>
    public PadFightHand Hand { get; }
    public PadSpellSide SpellFriend { get; }
    public PadSpellSide SpellFoe { get; }
    public double SignShadow { get; }
    /// <summary>What is left of the light of reach 21 while target 28 darkens the ground.</summary>
    public double LightUnderDarkroom { get; }
    /// <summary>What is left of the reach in the cells where another mark lies over it.</summary>
    public double QuietRest { get; }

    /// <param name="finish">a, b or c.</param>
    public PadFightFinish Finish(string finish) => Part<PadFightFinish>("finishes", finish);

    /// <summary>A colour as a style names it, in a theme.</summary>
    public PadColour Colour(string theme, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var said = name.StartsWith('#') ? name : At("themes", theme, name).GetString()!;
        var value = int.Parse(said.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return new((byte)(value >> 16), (byte)(value >> 8), (byte)value);
    }

    /// <summary>How strongly reach 21 lights the ground in a theme.</summary>
    public double LightOfGround(string theme) => At("themes", theme, "lightGround").GetDouble();

    /// <summary>The reach of this style steps back in the cells of a way or an area of that one.</summary>
    public bool StepsBack(string reach, FightMark under, string style)
    {
        var rule = under switch { FightMark.Way => "reachUnderWay", FightMark.Area => "reachUnderArea", _ => throw new ArgumentOutOfRangeException(nameof(under)) };
        return At("quarrels", rule).TryGetProperty(Number(reach), out var list) && list.EnumerateArray().Any(one => one.GetInt32().ToString(CultureInfo.InvariantCulture) == Number(style));
    }

    /// <summary>How strong the style of a target is beside another action.</summary>
    public double Strength(string target, PadFightAside aside) => aside == PadFightAside.None ? 1 : At("target", aside == PadFightAside.Action ? "underAction" : "underArea", target).GetDouble();

    /// <summary>A ready set as the table has it: the style of each element, in the order of <see cref="FightMark"/>.</summary>
    internal (string Motion, string[] Styles) SetOf(string name) => (At("sets", name, "motion").GetString()!, [.. Enum.GetNames<FightMark>().Select(mark => At("sets", name, mark.ToLowerInvariant()).GetString()!)]);

    /// <summary>The numbers of the styles an element has in the table.</summary>
    internal IEnumerable<string> NumbersOf(FightMark mark) => At(mark.ToString().ToLowerInvariant()).EnumerateObject().Select(one => one.Name).Where(name => char.IsAsciiDigit(name[0]));

    internal bool HasFinishes(FightMark mark, string number) => At(mark.ToString().ToLowerInvariant(), number).TryGetProperty("finishes", out var has) && has.GetBoolean();

    /// <summary>The letter that names the variant of a style that is not its usual one; null: the style has no variants.</summary>
    internal string? OtherVariant(FightMark mark, string number) => At(mark.ToString().ToLowerInvariant(), number) is var style && style.TryGetProperty("variants", out var variants)
        ? variants.EnumerateObject().Single(one => one.Name != style.GetProperty("usual").GetString()).Name : null;

    /// <summary>A style without its finish.</summary>
    internal static string Number(string style) => style.TrimEnd('a', 'b', 'c');

    private JsonElement At(params ReadOnlySpan<string> names)
    {
        var here = _root;
        foreach (var name in names) here = here.GetProperty(name);
        return here;
    }

    /// <summary>A part of the table by its names, from the outside in.</summary>
    internal T Part<T>(params ReadOnlySpan<string> names) => At(names).Deserialize<T>(Strict)!;
}
