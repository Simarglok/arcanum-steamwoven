using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Session.Tests.Verification;

/// <summary>
/// ARC-RES-4148: the script call-site census (<c>docs/verification/script-call-sites.csv</c>) maps every place the original runs a
/// script to the Steamwoven method that runs the same point, or to the issue that follows the gap. A row whose method lost its call,
/// and a script dispatch in Steamwoven that no row names, both fail here. The viewer is not in the root solution, so the check reads
/// source text.
/// </summary>
[TestClass]
public sealed partial class ScriptCallSiteCensusTests
{
    private const string Census = "docs/verification/script-call-sites.csv";
    private const string Header = "site,entry,function,point,status,counterparts,issues,note";
    private const string Ledger = "docs/research/ledger/scripts.md", Section = "## Script call-site census (ARC-RES-4148)";
    private const string UseHost = "Arcanum.World", UseHostType = "AreaUseScriptHost";
    private const string ExeSha256 = "9bd80511f8663a41a25a20a701959e394e0065e4ffc68a8dc69fe19c23678d52";
    private const uint ObjectEntry = 0x441980, Interpreter = 0x4449B0;

    // The thin wrappers: their callers are rows too. The deferred call's handler (0x445140) is reached through the event table only.
    private static readonly uint[] Wrappers = [0x4C0980, 0x4F2330, 0x44B170, 0x44B030, 0x4BCB00, 0x569720];

    // Dispatch calls that are plumbing of a host, not a moment of the game: the host methods that hand a point to the dispatcher (their
    // callers are what the census names), and the interface declarations of one executor hook.
    private static readonly string[] Plumbing =
    [
        "Arcanum.Scripting#RunSector>RunPlaced",
        "Arcanum.Scripting#RunTile>RunPlaced",
        "Arcanum.Session#Run>ScrDispatcher.RunObject",
        "Arcanum.Simulation#>RunUseScript",
        "Arcanum.World#EnterSector>RunPlaced",
        "Arcanum.World/Combat/AreaThrownItemScripts#RunCore>ScrDispatcher.RunObject",
        "Arcanum.World#ProbeExamine>ScrDispatcher.RunObject",
        "Arcanum.World#Run>RunUse",
    ];

    private static readonly string[] HostEntries =
    [
        "RunExamine", "RunUse", "RunUseScript", "RunItemUse", "RunBed", "RunCatchingThief", "RunCaughtThief", "RunHeartbeat", "RunWillKos",
        "RunTakingDamage", "RunCombatPoint", "RunItemDrop", "RunArmourCritical", "RunLeaderSleeping", "RunNewSector", "RunDying",
        "RunDangerPoint", "RunCombatPassPoint", "RunLeaderKilling", "RunUnlock", "RunRaise", "RunBust", "RunDestroyPoint", "RunTrapScript",
        "RunSlideScript", "RunPlaced", "RunItemExamine", "RunCall", "RunPileInserts",
        "RunHeroThrowScripts", "RunNpcThrowScripts",
    ];

    private sealed record Row(string Site, string Entry, string Function, string Point, string Status, string[] Counterparts, string[] Issues, string Note);

    private sealed record Line(SourceMember Method, string Text);

    [TestMethod]
    public void RowsAreWellFormed()
    {
        var rows = Rows();
        // The call sites of the retail 1.0.7.4 executable: 72 of the object script entry, 7 direct calls of the interpreter, 9 of the thin wrappers.
        Assert.AreEqual(72, rows.Count(r => r.Entry == "object"), "object entry sites");
        Assert.AreEqual(7, rows.Count(r => r.Entry == "runner"), "interpreter sites");
        Assert.AreEqual(9, rows.Count(r => r.Entry == "wrapper"), "wrapper sites");
        Assert.AreEqual(rows.Count, rows.Select(r => r.Site).Distinct().Count(), "one row per call site");
        foreach (var row in rows)
        {
            Assert.IsTrue(Address().IsMatch(row.Site) && Address().IsMatch(row.Function), $"{row.Site}: address form");
            Assert.IsTrue(Point().IsMatch(row.Point), $"{row.Site}: point '{row.Point}'");
            foreach (var issue in row.Issues) Assert.IsTrue(Issue().IsMatch(issue), $"{row.Site}: issue '{issue}'");
            switch (row.Status)
            {
                case "built": Assert.IsTrue(row.Counterparts.Length > 0 && row.Issues.Length == 0, $"{row.Site}: built names a counterpart and no issue"); break;
                case "partial": Assert.IsTrue(row.Counterparts.Length > 0 && row.Issues.Length > 0, $"{row.Site}: partial names a counterpart and an issue"); break;
                case "missing": Assert.IsTrue(row.Counterparts.Length == 0 && row.Issues.Length > 0, $"{row.Site}: missing names an issue and no counterpart"); break;
                case "unreachable": Assert.IsTrue(row.Counterparts.Length == 0 && row.Issues.Length == 0 && row.Note.Length > 0, $"{row.Site}: unreachable says why"); break;
                default: Assert.Fail($"{row.Site}: status '{row.Status}'"); break;
            }
        }
    }

    [TestMethod]
    public void EveryNamedCounterpartStillMakesItsCall()
    {
        var lines = SourceLines().ToLookup(l => l.Method with { Type = "" });
        var broken = Rows().SelectMany(r => r.Counterparts).Concat(Plumbing).Distinct().Select(c => Broken(c, lines)).OfType<string>().ToList();
        Assert.AreEqual(0, broken.Count, string.Join(Environment.NewLine, broken));
    }

    [TestMethod]
    public void ACounterpartNamesOneTypeThatMakesTheCall()
    {
        static string Fault(string counterpart, params (string Type, string Text)[] lines) =>
            Broken(counterpart, lines.Select(l => new Line(new("P", l.Type, "Step"), l.Text)).ToLookup(l => l.Method with { Type = "" })) ?? "";
        Assert.AreEqual("", Fault("P#Step>RunUse", ("A", "RunUse(x);"), ("B", "Other(x);")));
        Assert.AreEqual("", Fault("P/A#Step>RunUse", ("A", "RunUse(x);"), ("B", "RunUse(x);")));
        Assert.AreEqual("", Fault("P#Step", ("A", "")));
        StringAssert.Contains(Fault("P#Step>RunUse", ("A", "RunUse(x);"), ("B", "RunUse(x);")), "A, B");
        StringAssert.Contains(Fault("P#Step", ("A", ""), ("B", "")), "A, B");
        StringAssert.Contains(Fault("P#Step>RunUse", ("A", "RunUseScript(x);")), "no longer calls");
        StringAssert.Contains(Fault("P/B#Step>RunUse", ("A", "RunUse(x);"), ("B", "Other(x);")), "no longer calls");
        StringAssert.Contains(Fault("P/C#Step", ("A", "")), "no such method");
        StringAssert.Contains(Fault("Q#Step", ("A", "")), "no such method");
    }

    // Why the counterpart does not name one type of the project whose method makes the call, or null when it does.
    private static string? Broken(string counterpart, ILookup<SourceMember, Line> lines)
    {
        var (name, token) = Split(counterpart);
        var body = lines[name with { Type = "" }].Where(l => name.Type.Length == 0 || l.Method.Type == name.Type).ToList();
        if (body.Count == 0) return $"{counterpart}: no such method";
        var call = @"(?<!\w)" + Regex.Escape(token) + (token.Length > 0 && char.IsLetterOrDigit(token[^1]) && !token.Contains("SessionScriptPoint", StringComparison.Ordinal) ? @"(?!\w)" : "");
        var types = body.Where(l => token.Length == 0 || Regex.IsMatch(l.Text, call)).Select(l => l.Method.Type).Distinct().Order(StringComparer.Ordinal).ToList();
        return types.Count switch
        {
            0 => $"{counterpart}: the method no longer calls it",
            1 => null,
            _ => $"{counterpart}: more than one type of the project has it, name each as project/type#method: {string.Join(", ", types)}",
        };
    }

    [TestMethod]
    public void EveryScriptDispatchIsInTheCensus()
    {
        var named = Rows().SelectMany(r => r.Counterparts).Concat(Plumbing).ToHashSet(StringComparer.Ordinal);
        var dispatch = new Regex(@"(?<!\w)(?:(?:" + string.Join('|', HostEntries) + @")(?=(?:<[^<>()]*>)?\()|ScrDispatcher\.Run(?:Object|Tile|Sector|Call)(?=\()|Run\(SessionScriptPoint\.\w+|host\.Run(?=\(row))");
        var found = new HashSet<(SourceMember Method, string Token)>();
        foreach (var line in SourceLines())
            foreach (Match match in dispatch.Matches(line.Text))
            {
                var token = match.Value == "host.Run" ? "host.Run(row" : match.Value;
                var declared = Declaration().Match(line.Text);
                if (declared.Success && declared.Groups[1].Value == token) continue;
                found.Add((line.Method, token));
            }
        // A host entry's own call of the dispatcher is plumbing too: the entry's callers are what the census names.
        // A name without a type covers one type only: the test above fails when two types answer to it.
        var unnamed = found.Where(f => !named.Contains($"{f.Method}>{f.Token}") && !named.Contains($"{f.Method with { Type = "" }}>{f.Token}")
            && !(f.Method.Project == UseHost && f.Method.Type == UseHostType && f.Token == "ScrDispatcher.RunObject" && HostEntries.Contains(f.Method.Member)))
            .Select(f => $"{f.Method}>{f.Token}").Order(StringComparer.Ordinal).ToList();
        Assert.AreEqual(0, unnamed.Count, $"a script dispatch no row of {Census} names:{Environment.NewLine}{string.Join(Environment.NewLine, unnamed)}");
        var gone = Plumbing.Where(p => Split(p) is var (name, token) && !found.Any(f => f.Token == token && (f.Method == name || f.Method with { Type = "" } == name))).ToList();
        Assert.AreEqual(0, gone.Count, "a plumbing entry that no longer exists: " + string.Join(" ", gone));
    }

    [TestMethod]
    public void TheLedgerNamesEveryFunctionOfTheCensus()
    {
        var ledger = File.ReadAllText(Path.Combine(Root(), Ledger));
        var start = ledger.IndexOf(Section, StringComparison.Ordinal);
        Assert.IsTrue(start >= 0, "the ledger section is there");
        var end = ledger.IndexOf("\n## ", start + Section.Length, StringComparison.Ordinal);
        ledger = ledger[start..(end < 0 ? ledger.Length : end)];
        var absent = Rows().Select(r => r.Function).Distinct().Where(f => !ledger.Contains(f, StringComparison.Ordinal)).ToList();
        Assert.AreEqual(0, absent.Count, "functions without a ledger row: " + string.Join(" ", absent));
    }

    [TestMethod, TestCategory("RealData")]
    public void TheSitesAreTheCallsOfTheInstalledExecutable()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required; this is not a synthetic pass."); return; }
        var exe = File.ReadAllBytes(Path.Combine(root, "Arcanum.exe"));
        Assert.AreEqual(ExeSha256, Convert.ToHexString(SHA256.HashData(exe)).ToLowerInvariant(), "the retail 1.0.7.4 executable");
        var header = BinaryPrimitives.ReadInt32LittleEndian(exe.AsSpan(0x3C));
        var sections = BinaryPrimitives.ReadUInt16LittleEndian(exe.AsSpan(header + 6));
        var table = header + 24 + BinaryPrimitives.ReadUInt16LittleEndian(exe.AsSpan(header + 20));
        var imageBase = BinaryPrimitives.ReadUInt32LittleEndian(exe.AsSpan(header + 52));
        var targets = Wrappers.Append(ObjectEntry).Append(Interpreter).ToHashSet();
        var calls = new SortedSet<string>(StringComparer.Ordinal);
        for (var section = 0; section < sections; section++)
        {
            var entry = exe.AsSpan(table + section * 40, 40);
            if ((BinaryPrimitives.ReadUInt32LittleEndian(entry[36..]) & 0x20) == 0) continue;   // not code
            var address = imageBase + BinaryPrimitives.ReadUInt32LittleEndian(entry[12..]);
            var size = BinaryPrimitives.ReadInt32LittleEndian(entry[16..]);
            var offset = BinaryPrimitives.ReadInt32LittleEndian(entry[20..]);
            for (var i = 0; i + 5 <= size; i++)
            {
                if (exe[offset + i] != 0xE8) continue;
                var target = unchecked((uint)(address + i + 5 + BinaryPrimitives.ReadInt32LittleEndian(exe.AsSpan(offset + i + 1))));
                if (targets.Contains(target)) calls.Add("0x" + (address + (uint)i).ToString("X8", CultureInfo.InvariantCulture));
            }
        }
        CollectionAssert.AreEqual(Rows().Select(r => r.Site).Order(StringComparer.Ordinal).ToList(), calls.ToList(), string.Join(" ", calls));
    }

    private static List<Row> Rows()
    {
        var lines = File.ReadAllLines(Path.Combine(Root(), Census));
        Assert.AreEqual(Header, lines[0]);
        return lines.Skip(1).Select(line =>
        {
            var cells = line.Split(',');
            Assert.AreEqual(8, cells.Length, line);
            return new Row(cells[0], cells[1], cells[2], cells[3], cells[4], cells[5].Split(';', StringSplitOptions.RemoveEmptyEntries),
                cells[6].Split(' ', StringSplitOptions.RemoveEmptyEntries), cells[7]);
        }).ToList();
    }

    // project#method>call, or project/type#method>call where two types of the project have the same method and call.
    private static (SourceMember Name, string Token) Split(string counterpart)
    {
        var parts = Counterpart().Match(counterpart);
        Assert.IsTrue(parts.Success, $"counterpart '{counterpart}' is project#method>call or project/type#method>call");
        return (new(parts.Groups["project"].Value, parts.Groups["type"].Value, parts.Groups["method"].Value), parts.Groups["token"].Value);
    }

    // The lines of the production sources with comments cut, each with its type and the last method with an access modifier declared in
    // that type at or before it.
    private static IEnumerable<Line> SourceLines()
    {
        var root = Root();
        foreach (var folder in new[] { "src", "tools/terrain-viewer" })
            foreach (var file in Directory.EnumerateFiles(Path.Combine(root, folder), "*.cs", SearchOption.AllDirectories))
            {
                var path = Path.GetRelativePath(root, file).Replace('\\', '/');
                if (Excluded().IsMatch(path)) continue;
                var project = SourceMembers.Project(root, path);
                var lines = File.ReadAllLines(file);
                var types = SourceMembers.EnclosingTypes(lines);
                var current = new Dictionary<string, string>();
                for (var i = 0; i < lines.Length; i++)
                {
                    var comment = lines[i].IndexOf("//", StringComparison.Ordinal);
                    var text = comment >= 0 ? lines[i][..comment] : lines[i];
                    var declared = Declaration().Match(text);
                    if (declared.Success) current[types[i]] = declared.Groups[1].Value;
                    yield return new(new(project, types[i], current.GetValueOrDefault(types[i], "")), text);
                }
            }
    }

    private static string Root()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "Arcanum.Steamwoven.sln"))) return directory.FullName;
        throw new InvalidOperationException("repository root (Arcanum.Steamwoven.sln) not found");
    }

    [GeneratedRegex(@"^\s{4,12}(?:\[[^\]]*\]\s*)?(?:public|private|internal|protected)\s[^={;]*?(?<![\w.])(\w+)(?:<[^<>()]*>)?\(")]
    private static partial Regex Declaration();

    [GeneratedRegex("^(?<project>[^/#>]+)(?:/(?<type>[^/#>]+))?#(?<method>[^#>]*)(?:>(?<token>.+))?$")]
    private static partial Regex Counterpart();

    [GeneratedRegex("(^|/)(obj|bin)/|Smoke|Tests")]
    private static partial Regex Excluded();

    [GeneratedRegex("^0x00[0-9A-F]{6}$")]
    private static partial Regex Address();

    [GeneratedRegex("^([0-9]|[12][0-9]|3[0-5]|operand|slot|deferred|call|trap|tile|sector|slide)$")]
    private static partial Regex Point();

    [GeneratedRegex("^#[0-9]+$")]
    private static partial Regex Issue();
}
