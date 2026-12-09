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
    private const string UseHost = "src/Arcanum.World/AreaUseScripts.cs";
    private const string ExeSha256 = "9bd80511f8663a41a25a20a701959e394e0065e4ffc68a8dc69fe19c23678d52";
    private const uint ObjectEntry = 0x441980, Interpreter = 0x4449B0;

    // The thin wrappers: their callers are rows too. The deferred call's handler (0x445140) is reached through the event table only.
    private static readonly uint[] Wrappers = [0x4C0980, 0x4F2330, 0x44B170, 0x44B030, 0x4BCB00, 0x569720];

    // Dispatch calls that are plumbing of a host, not a moment of the game: the host methods that hand a point to the dispatcher (their
    // callers are what the census names), and the interface declarations of one executor hook.
    private static readonly string[] Plumbing =
    [
        "src/Arcanum.Scripting/Scr/ScrDispatcher.cs#RunSector>RunPlaced",
        "src/Arcanum.Scripting/Scr/ScrDispatcher.cs#RunTile>RunPlaced",
        "src/Arcanum.Session/GameSessionItemScripts.cs#Run>ScrDispatcher.RunObject",
        "src/Arcanum.Simulation/Ai/ExecutorTypes.cs#>RunUseScript",
        "src/Arcanum.World/AreaMapTransfers.cs#EnterSector>RunPlaced",
        "src/Arcanum.World/AreaThrownItemScripts.cs#RunCore>ScrDispatcher.RunObject",
        "src/Arcanum.World/AreaUseScripts.cs#ProbeExamine>ScrDispatcher.RunObject",
        "src/Arcanum.World/AreaUseScripts.cs#Run>RunUse",
        // ARC-SCRIPT-4298: the headless quest kit's twins of the viewer's hooks (QuestWorldHooks.cs); the census rows name the viewer's methods, the doc lists the twins (docs/workflow/quest-scenarios.md).
        "tools/terrain-viewer/Core/Scenario/QuestWorldHooks.cs#AiCombatScript>RunCombatPassPoint",
        "tools/terrain-viewer/Core/Scenario/QuestWorldHooks.cs#AiHeartbeat>RunHeartbeat",
        "tools/terrain-viewer/Core/Scenario/QuestWorldHooks.cs#DoorUseStops>RunUseScript",
        "tools/terrain-viewer/Core/Scenario/QuestWorldHooks.cs#DyingGoesOn>RunDying",
        "tools/terrain-viewer/Core/Scenario/QuestWorldHooks.cs#RunDangerHook>RunDangerPoint",
        "tools/terrain-viewer/Core/Scenario/QuestWorldHooks.cs#UnlockRefused>RunUnlock",
    ];

    private static readonly string[] HostEntries =
    [
        "RunExamine", "RunUse", "RunUseScript", "RunItemUse", "RunBed", "RunCatchingThief", "RunCaughtThief", "RunHeartbeat", "RunWillKos",
        "RunTakingDamage", "RunCombatPoint", "RunItemDrop", "RunArmourCritical", "RunLeaderSleeping", "RunNewSector", "RunDying",
        "RunDangerPoint", "RunCombatPassPoint", "RunLeaderKilling", "RunUnlock", "RunRaise", "RunBust", "RunDestroyPoint", "RunTrapScript",
        "RunSlideScript", "RunPlaced", "RunItemExamine", "RunCall", "RunRemovalScript", "RunRemovalScripts", "RunPileInserts",
        "RunHeroThrowScripts", "RunNpcThrowScripts",
    ];

    private sealed record Row(string Site, string Entry, string Function, string Point, string Status, string[] Counterparts, string[] Issues, string Note);

    private sealed record Source(string Path, string[] Lines, string[] Methods);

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
        var sources = Sources().ToDictionary(s => s.Path);
        var broken = new List<string>();
        foreach (var counterpart in Rows().SelectMany(r => r.Counterparts).Distinct())
        {
            var (path, method, token) = Split(counterpart);
            if (!sources.TryGetValue(path, out var source)) { broken.Add($"{counterpart}: no such source file"); continue; }
            var body = Enumerable.Range(0, source.Lines.Length).Where(i => source.Methods[i] == method).Select(i => source.Lines[i]).ToList();
            if (body.Count == 0) broken.Add($"{counterpart}: no such method");
            else if (token.Length > 0 && !body.Any(line => Regex.IsMatch(line, @"(?<!\w)" + Regex.Escape(token) + (char.IsLetterOrDigit(token[^1]) && !token.Contains("SessionScriptPoint", StringComparison.Ordinal) ? @"(?!\w)" : ""))))
                broken.Add($"{counterpart}: the method no longer calls it");
        }
        Assert.AreEqual(0, broken.Count, string.Join(Environment.NewLine, broken));
    }

    [TestMethod]
    public void EveryScriptDispatchIsInTheCensus()
    {
        var named = Rows().SelectMany(r => r.Counterparts).Concat(Plumbing).ToHashSet(StringComparer.Ordinal);
        var dispatch = new Regex(@"(?<!\w)(?:(?:" + string.Join('|', HostEntries) + @")(?=(?:<[^<>()]*>)?\()|ScrDispatcher\.Run(?:Object|Tile|Sector|Call)(?=\()|Run\(SessionScriptPoint\.\w+|host\.Run(?=\(row))");
        var found = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var source in Sources())
            for (var i = 0; i < source.Lines.Length; i++)
                foreach (Match match in dispatch.Matches(source.Lines[i]))
                {
                    var token = match.Value == "host.Run" ? "host.Run(row" : match.Value;
                    var declared = Declaration().Match(source.Lines[i]);
                    if (declared.Success && declared.Groups[1].Value == token) continue;
                    found.Add($"{source.Path}#{source.Methods[i]}>{token}");
                }
        // A host entry's own call of the dispatcher is plumbing too: the entry's callers are what the census names.
        var unnamed = found.Where(f => !named.Contains(f) && !(Split(f) is var (path, method, token) && path == UseHost && token == "ScrDispatcher.RunObject" && HostEntries.Contains(method))).ToList();
        Assert.AreEqual(0, unnamed.Count, $"a script dispatch no row of {Census} names:{Environment.NewLine}{string.Join(Environment.NewLine, unnamed)}");
        var gone = Plumbing.Where(p => !found.Contains(p)).ToList();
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

    private static (string Path, string Method, string Token) Split(string counterpart)
    {
        var hash = counterpart.IndexOf('#', StringComparison.Ordinal);
        var mark = counterpart.IndexOf('>', StringComparison.Ordinal);
        return (counterpart[..hash], mark < 0 ? counterpart[(hash + 1)..] : counterpart[(hash + 1)..mark], mark < 0 ? "" : counterpart[(mark + 1)..]);
    }

    // Production sources with comments cut and, for each line, the last declared method with an access modifier at or before it.
    private static IEnumerable<Source> Sources()
    {
        var root = Root();
        foreach (var folder in new[] { "src", "tools/terrain-viewer" })
            foreach (var file in Directory.EnumerateFiles(Path.Combine(root, folder), "*.cs", SearchOption.AllDirectories))
            {
                var path = Path.GetRelativePath(root, file).Replace('\\', '/');
                if (Excluded().IsMatch(path)) continue;
                var lines = File.ReadAllLines(file);
                var methods = new string[lines.Length];
                var current = "";
                for (var i = 0; i < lines.Length; i++)
                {
                    var comment = lines[i].IndexOf("//", StringComparison.Ordinal);
                    if (comment >= 0) lines[i] = lines[i][..comment];
                    var declared = Declaration().Match(lines[i]);
                    if (declared.Success) current = declared.Groups[1].Value;
                    methods[i] = current;
                }
                yield return new(path, lines, methods);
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

    [GeneratedRegex("(^|/)(obj|bin)/|Smoke|Tests")]
    private static partial Regex Excluded();

    [GeneratedRegex("^0x00[0-9A-F]{6}$")]
    private static partial Regex Address();

    [GeneratedRegex("^([0-9]|[12][0-9]|3[0-5]|operand|slot|deferred|call|trap|tile|sector|slide)$")]
    private static partial Regex Point();

    [GeneratedRegex("^#[0-9]+$")]
    private static partial Regex Issue();
}
