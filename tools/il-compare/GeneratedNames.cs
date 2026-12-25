using System.Text.RegularExpressions;

namespace Arcanum.IlCompare;

/// <summary>
/// Which names the compiler makes up with a running number. The number changes when an unrelated member moves, so such a type, method or
/// field is compared by its content at the place that uses it. A name that no rule here knows is compared as it is: at worst a move is
/// reported as a difference, never the other way round.
/// </summary>
internal static partial class GeneratedNames
{
    /// <summary>Lambdas (&lt;M&gt;b__1_0), local functions (&lt;M&gt;g__Name|1_0) and base calls made from a lambda (&lt;&gt;n__0).</summary>
    [GeneratedRegex(@"^(<.*>(b__\d+(_\d+)*|g__.*\|\d+(_\d+)*)|<>n__\d+)$")]
    private static partial Regex NumberedMethod();

    /// <summary>Closures, state machines, dynamic call sites, anonymous types and delegates.</summary>
    [GeneratedRegex(@"^(<>c__DisplayClass\d+(_\d+)*|<.*>d(__\d+)?|<>o__\d+|<>f__Anonymous(Type|Delegate)\d+)(#\d+)?(`\d+)?$")]
    private static partial Regex NumberedType();

    /// <summary>The types the regular expression generator numbers over the whole assembly.</summary>
    [GeneratedRegex(@"^<RegexGenerator_g>F[0-9A-F]{64}__\w+_\d+$")]
    private static partial Regex NumberedRegex();

    /// <summary>One class for the lambdas without captures (&lt;&gt;c) or the method group delegates (&lt;&gt;O) of a whole type: its members belong to their users.</summary>
    [GeneratedRegex(@"^(<>c(__\d+)?|<>O|<.*>O__\d+(_\d+)*)(`\d+)?$")]
    private static partial Regex SharedContainer();

    [GeneratedRegex(@"^<[^<>]*>F[0-9A-F]{64}__")]
    private static partial Regex FileLocal();

    [GeneratedRegex(@"(?<=__|\||Class|Type|Delegate)\d+(_\d+)*|^<\d+>|(?<=^<RegexGenerator_g>F[0-9A-F]{64}__\w+_)\d+$")]
    private static partial Regex Number();

    public static bool IsNumberedMethod(string name) => name[0] == '<' && NumberedMethod().IsMatch(name);

    public static bool IsNumberedType(string name) => name[0] == '<' && (NumberedType().IsMatch(name) || NumberedRegex().IsMatch(name));

    public static bool IsSharedContainer(string name) => name[0] == '<' && SharedContainer().IsMatch(name);

    public static bool IsFileLocal(string name) => name[0] == '<' && FileLocal().IsMatch(name);

    /// <summary>The name without its running numbers.</summary>
    public static string WithoutNumbers(string name) => FileScoped(Number().Replace(name, "#"));

    [GeneratedRegex(@"#\d+")]
    private static partial Regex Place();

    /// <summary>A type text without the places its generated types have in one member (#0, #1 ...).</summary>
    public static string WithoutPlaces(string type) => Place().Replace(type, "#");

    /// <summary>A file-local type carries a hash of its file's path; the path is not part of the code.</summary>
    public static string FileScoped(string name) => name.Length > 0 && name[0] == '<' ? FileLocal().Replace(name, "<file>") : name;
}
