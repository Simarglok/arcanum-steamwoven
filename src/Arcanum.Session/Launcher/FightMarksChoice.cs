using System.Text.Json.Nodes;

namespace Arcanum.Session.Launcher;

/// <summary>How the marks of a fight move: whole, by one change of brightness, or not at all.</summary>
public enum FightMarksMotion { Full, Calm, Off }

/// <summary>An element of a fight that has a style of its own.</summary>
public enum FightMark { Reach, Way, Target, Area, Spell, Shot, Order, Points }

/// <summary>
/// How a fight with the gamepad looks: a style for each element, the motion, and the ready set it began from. A style is the number of the look (<c>21</c>), for the older ones with the letter of its finish:
/// a see-through, b worn, c broken (<c>6c</c>). In the order of turns a letter names the variant that is not the usual one: a has a picture of everybody, b of the first alone (<c>36b</c>, <c>37a</c>), and in the points b gives the hero his own places in a larger row (<c>38b</c>). What the numbers look like is the table of the presentation (<c>PadFightTable</c>). A general setting of the player, never in a save.
/// </summary>
public sealed record FightMarksChoice
{
    public const string WorkshopName = "workshop", ClockworkName = "clockwork", WatchName = "watch", MapName = "map";

    private static readonly string[][] Known =
    [
        ["1a", "1b", "1c", "2a", "2b", "2c", "21", "22"],
        ["1a", "1b", "1c", "3a", "3b", "3c", "5a", "5b", "5c", "6a", "6b", "6c", "23", "24"],
        ["25", "26", "27", "28", "29"],
        ["1a", "1b", "1c", "30", "31"],
        ["32", "33"],
        ["34", "35"],
        ["36", "36b", "37", "37a"],
        ["38", "38b", "39"],
    ];

    private readonly string[] _styles;

    private FightMarksChoice(string set, FightMarksMotion motion, params string[] styles) => (Set, Motion, _styles) = (set, motion, styles);

    /// <summary>The set of a player who chose none. What is missing or unknown in the settings is taken from it.</summary>
    public static FightMarksChoice Workshop { get; } = new(WorkshopName, FightMarksMotion.Full, "21", "6c", "25", "1a", "33", "35", "36", "38");

    /// <summary>The ready sets, the usual one first.</summary>
    public static IReadOnlyList<FightMarksChoice> Sets { get; } =
    [
        Workshop,
        new(ClockworkName, FightMarksMotion.Full, "21", "24", "29", "31", "32", "34", "36", "38"),
        new(WatchName, FightMarksMotion.Calm, "22", "6c", "28", "1a", "33", "34", "37", "39"),
        new(MapName, FightMarksMotion.Calm, "2a", "3b", "27", "30", "32", "35", "36", "39"),
    ];

    /// <summary>The ready set the choice began from; single elements may differ from it.</summary>
    public string Set { get; }

    public FightMarksMotion Motion { get; init; }

    public string this[FightMark mark] => _styles[(int)mark];

    /// <summary>The styles an element has.</summary>
    public static IReadOnlyList<string> StylesOf(FightMark mark) => Known[(int)mark];

    /// <summary>The same with another style for one element; a style it does not have throws.</summary>
    public FightMarksChoice With(FightMark mark, string style)
    {
        if (!Known[(int)mark].Contains(style, StringComparer.Ordinal)) throw new ArgumentException($"{mark} has no style '{style}'.", nameof(style));
        var styles = (string[])_styles.Clone();
        styles[(int)mark] = style;
        return new(Set, Motion, styles);
    }

    public bool Equals(FightMarksChoice? other) => other is not null && Set == other.Set && Motion == other.Motion && _styles.AsSpan().SequenceEqual(other._styles);
    public override int GetHashCode() => HashCode.Combine(Set, Motion, string.Join(' ', _styles));
    public override string ToString() => $"{Set} {NameOf(Motion)} {string.Join(' ', _styles)}";

    private static string NameOf(Enum value) => value.ToString().ToLowerInvariant();

    /// <summary>The choice of a stored object and the names in it that this build does not know or cannot use; those and the missing ones are as in <see cref="Workshop"/>.</summary>
    internal static (FightMarksChoice Choice, IReadOnlyList<string> Faults) Read(JsonNode? node)
    {
        if (node is not JsonObject stored) return (Workshop, [string.Empty]);
        List<string> faults = [];
        T Of<T>(string name, T usual, Func<string, T?> read) where T : class
        {
            if (!stored.TryGetPropertyValue(name, out var value)) return usual;
            if (value is JsonValue text && text.TryGetValue<string>(out var said) && read(said) is { } found) return found;
            faults.Add(name);
            return usual;
        }
        var set = Of("set", Workshop, name => Sets.FirstOrDefault(ready => ready.Set == name)).Set;
        var motion = Of("motion", NameOf(Workshop.Motion), name => Enum.GetValues<FightMarksMotion>().Any(motion => NameOf(motion) == name) ? name : null);
        var styles = Enum.GetValues<FightMark>().Select(mark => Of(NameOf(mark), Workshop[mark], style => Known[(int)mark].Contains(style, StringComparer.Ordinal) ? style : null)).ToArray();
        return (new(set, Enum.Parse<FightMarksMotion>(motion, ignoreCase: true), styles), faults);
    }

    internal JsonObject ToJson()
    {
        var stored = new JsonObject { ["set"] = Set, ["motion"] = NameOf(Motion) };
        foreach (var mark in Enum.GetValues<FightMark>()) stored[NameOf(mark)] = this[mark];
        return stored;
    }
}
