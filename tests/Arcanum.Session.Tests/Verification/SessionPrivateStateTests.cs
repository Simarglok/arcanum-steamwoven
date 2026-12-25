using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Session.Tests.Verification;

/// <summary>
/// ARC-DEV-5898: no test reaches the session's private state by reflection; it uses the named members of <c>GameSessionTestSeams.cs</c>, so a
/// field can move without breaking a test. Read from the source: a hidden field or property lookup (<c>GetField</c>, <c>GetProperty</c> and
/// their plurals, with <c>NonPublic</c> written in the call or in flags declared in the same file) names its type by <c>typeof</c>, and that
/// type is none of <c>Arcanum.Session</c>. In the tools a lookup on a type named otherwise (their windows) is let through.
/// </summary>
[TestClass]
public sealed partial class SessionPrivateStateTests
{
    // Lookups on a type held in a variable that is known not to be the session's.
    private static readonly string[] UnnamedTypeAllowed =
    [
        "tests/Arcanum.Data.Tests/Area/AreaBudgetTests.cs", // a type of Arcanum.Data found by its name
        "tests/Arcanum.Presentation.Tests/HdOriginalFrameArtsTests.cs", // the static art lists of every type of Arcanum.Presentation
    ];

    private static readonly HashSet<string> SessionTypes = [.. typeof(GameSessionOwner).Assembly.GetTypes().Select(t => t.Name.Split('`')[0])];

    [TestMethod]
    public void No_test_reads_a_private_field_or_property_of_the_session_by_reflection()
    {
        var root = Root();
        var files = new[] { "tests", "tools" }.SelectMany(folder => Directory.EnumerateFiles(Path.Combine(root, folder), "*.cs", SearchOption.AllDirectories))
            .Select(file => Path.GetRelativePath(root, file).Replace('\\', '/'))
            .Where(file => !BuildOutput().IsMatch(file) && !file.EndsWith($"/{nameof(SessionPrivateStateTests)}.cs", StringComparison.Ordinal)).ToArray();
        Assert.IsTrue(files.Contains("tests/Arcanum.World.Tests/AreaAiHeroTurnTests.cs"), "the scan reaches the other test projects");
        Assert.AreEqual(0, UnnamedTypeAllowed.Except(files).Count(), "the exceptions still exist");
        var found = files.SelectMany(file => HiddenLookups(File.ReadAllText(Path.Combine(root, file)), file.StartsWith("tests/", StringComparison.Ordinal) && !UnnamedTypeAllowed.Contains(file))
            .Select(lookup => $"{file}: {lookup}")).ToArray();
        Assert.AreEqual(0, found.Length, "use or add a named member in GameSessionTestSeams.cs:\n" + string.Join('\n', found));
    }

    [TestMethod]
    [DataRow("typeof(GameSessionOwner).GetField(\"_x\", BindingFlags.Instance | BindingFlags.NonPublic)", true)]
    [DataRow("typeof(Arcanum.Session.GameSessionOwner)\n    .GetFields(System.Reflection.BindingFlags.NonPublic)", true)]
    [DataRow("typeof(DurabilityDomain).GetProperty(\"Records\", BindingFlags.NonPublic)", true)]
    [DataRow("const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic; typeof(GameSessionOwner).GetField(name, Hidden)", true)]
    [DataRow("var hidden = BindingFlags.Instance | BindingFlags.NonPublic; typeof(GameSessionOwner).GetField(\"_x\", hidden)", true)]
    [DataRow("static BindingFlags Hidden => (BindingFlags.Instance | BindingFlags.NonPublic); typeof(GameSessionOwner).GetField(\"_x\", Hidden)", true)]
    [DataRow("owner.GetType().GetField(Name(1), BindingFlags.NonPublic)", true)]
    [DataRow("typeof(GameSessionOwner).GetProperties(BindingFlags.Public | BindingFlags.Instance)", false)]
    [DataRow("typeof(GameSessionOwner).GetProperty(\"Version\")", false)]
    [DataRow("typeof(string).GetField(\"_x\", BindingFlags.NonPublic)", false)]
    public void The_scan_finds_a_hidden_lookup_on_a_session_type(string source, bool found) =>
        Assert.AreEqual(found ? 1 : 0, HiddenLookups(source, unnamedToo: true).Count());

    private static IEnumerable<string> HiddenLookups(string source, bool unnamedToo)
    {
        if (!source.Contains("NonPublic", StringComparison.Ordinal)) yield break;
        var hidden = new HashSet<string>(HiddenFlags().Matches(source).Select(m => m.Groups[1].Value)) { "NonPublic" };
        foreach (Match lookup in Lookup().Matches(source))
        {
            if (!Word().Matches(lookup.Groups["arguments"].Value).Any(word => hidden.Contains(word.Value))) continue;
            var type = lookup.Groups["type"];
            if (type.Success ? SessionTypes.Contains(type.Value.Split('.')[^1]) : unnamedToo) yield return lookup.Value;
        }
    }

    private static string Root()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "Arcanum.Steamwoven.sln"))) return directory.FullName;
        throw new InvalidOperationException("repository root (Arcanum.Steamwoven.sln) not found");
    }

    // The arguments run to the call's own closing bracket (nested calls one level deep).
    [GeneratedRegex(@"(?:typeof\((?<type>[\w.]+)(?:<[^()]*>)?\)\s*)?[!?]?\.\s*Get(?:Field|Property|Fields|Properties)\((?<arguments>(?:[^()]|\([^()]*\))*)\)")]
    private static partial Regex Lookup();

    [GeneratedRegex(@"(?:BindingFlags|var)\s+(\w+)\s*=>?[\w\s.|()]*\bNonPublic\b")]
    private static partial Regex HiddenFlags();

    [GeneratedRegex(@"\w+")]
    private static partial Regex Word();

    [GeneratedRegex("(^|/)(obj|bin|artifacts)/")]
    private static partial Regex BuildOutput();
}
