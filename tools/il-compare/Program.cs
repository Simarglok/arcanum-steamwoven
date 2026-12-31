using Arcanum.IlCompare;

// Arcanum.IlCompare BASE HEAD [--script-map FILE] [--require NAME,...] [--move-map FILE] [--order METHOD,...] [--resets METHOD,...]
//   BASE and HEAD are folders with the built assemblies and their PDBs; every Arcanum.*.dll of either is compared.
//   FILE has one moved Godot script per line: the old and the new res:// path, with a tab between them.
//   The move map names what went to another class (MoveMap). A method, Namespace.Type.Name, is one whose steps, or the fields written from it, stay.
//   A required assembly that is missing on both sides is an error. Exit code: 0 the same code, 1 differences, 2 not compared.
//
// Arcanum.IlCompare ports BUILD PLAN SOURCE [NAME ...]
//   Says how much the planned slices and the classes of the file PLAN reach back, by what they keep and what is passed with calls (Ports); names pick some of its lines. Exit code: 0 said, 2 not measured.
try
{
    if (args is ["ports", var build, var plan, var source, .. var chosen]) return PortReport(build, plan, source, chosen);
    if (args.Length < 2) throw new ArgumentException("give the folders of the base and the head build");
    string? Option(string name) => Array.IndexOf(args, name) is var at and >= 0 ? at + 1 < args.Length ? args[at + 1] : throw new ArgumentException($"{name} needs a value") : null;
    var scripts = Option("--script-map") is { } file
        ? File.ReadLines(file).Where(l => l.Length > 0).Select(l => l.Split('\t')).ToDictionary(p => p.Length == 2 ? p[0] : throw new InvalidDataException($"{file}: a line is not OLD<tab>NEW"), p => p[1])
        : [];
    var names = args[..2].SelectMany(folder => Directory.EnumerateFiles(folder, "Arcanum.*.dll")).Select(Path.GetFileName).OfType<string>().Distinct().Order(StringComparer.Ordinal).ToArray();
    if (names.Length == 0) throw new InvalidDataException("no Arcanum.*.dll in the folders");
    if (Option("--require")?.Split(',').FirstOrDefault(n => !names.Contains($"{n}.dll")) is { } missing) throw new InvalidDataException($"{missing}.dll is in neither build");
    var map = Option("--move-map") is { } moves ? MoveMap.Read(moves) : new MoveMap([]);
    string[] Methods(string option) => Option(option)?.Split(',', StringSplitOptions.RemoveEmptyEntries) ?? [];
    var roots = new PinRoots(Methods("--order"), Methods("--resets"));
    var pairs = names.AsParallel().AsOrdered().WithDegreeOfParallelism(names.Length).Select(name => Pair.Open(args[0], args[1], name, scripts, map)).ToArray();
    try
    {
        if (!map.IsEmpty)
        {
            map.Check(pairs.SelectMany(p => p.Base?.AllNames() ?? []).ToHashSet(), pairs.SelectMany(p => p.Head?.AllNames() ?? []).ToHashSet());
            pairs.AsParallel().ForAll(p => { p.Base?.Fill(); p.Head?.Fill(); });
        }
        if (roots.Order.Concat(roots.Resets).FirstOrDefault(root => !pairs.Any(p => p.Base is { } code && Pins.Has(code, root))) is { } unknown) throw new InvalidDataException($"no method {unknown} in the base");
        return Say(pairs.AsParallel().AsOrdered().Select(pair => (pair.Name, Report: pair.Compare(map, roots))).ToArray());
    }
    finally { foreach (var pair in pairs) pair.Dispose(); }
}
catch (Exception error) when (error is ArgumentException or IOException or InvalidDataException or BadImageFormatException or AggregateException)
{
    Console.Error.WriteLine($"il-compare: not compared: {(error is AggregateException { InnerException: { } inner } ? inner : error).Message}");
    return 2;
}

static int PortReport(string build, string plan, string source, string[] chosen)
{
    var rows = File.ReadLines(plan).Where(l => l.Trim().Length > 0 && l[0] != '#').Select(l => l.Split('\t')).ToArray();
    if (rows.FirstOrDefault(r => r is not (["slice", _, _, _, _] or ["class", _, _] or ["shared", _] or ["core" or "view", _, _])) is { } wrong) throw new InvalidDataException($"{plan}: a line is not slice, class, shared, core or view: {string.Join(' ', wrong)}");
    if (chosen.FirstOrDefault(name => rows.All(r => r[1] != name)) is { } unknown) throw new InvalidDataException($"{plan} has no line for {unknown}");
    if (rows.FirstOrDefault(r => r[0] is "slice" or "class" && !int.TryParse(r[^(r[0] == "slice" ? 2 : 1)], out _)) is { } odd) throw new InvalidDataException($"{plan}: the limit of {odd[1]} is no number");
    var named = rows.Where(r => r[0] is "core" or "view").ToDictionary(r => (r[0], r[1]), r => r[2].Split(' ').ToHashSet());
    var owners = rows.Where(r => r[0] is "core" or "view").Select(r => r[1]).Concat(rows.Where(r => r[0] == "slice").Select(r => r[2])).Distinct().ToArray();
    var said = new IReadOnlyList<string>[rows.Length];
    var failures = new System.Collections.Concurrent.ConcurrentQueue<Exception>();
    // Each owner is read by itself, side by side. Calls are followed as deep as they go: more than the stack of a usual thread.
    var threads = Enumerable.Range(0, rows.Length).Where(i => rows[i][0] is not ("core" or "view") && (chosen.Length == 0 || chosen.Contains(rows[i][1]))).GroupBy(i => rows[i][0] == "slice" ? rows[i][2] : "").Select(group => new Thread(() =>
    {
        var all = Directory.EnumerateFiles(build, "Arcanum.*.dll").Order(StringComparer.Ordinal).Select(file => new AssemblyCode(File.OpenRead(file), File.OpenRead(Path.ChangeExtension(file, ".pdb")))).ToArray();
        try
        {
            var ports = new Ports(all, source) { Owners = owners };
            foreach (var i in group)
                said[i] = rows[i] switch
                {
                    ["slice", var name, var owner, var limit, var files] => ports.Report(new(name, owner, int.Parse(limit), files.Split(' '), named.GetValueOrDefault(("core", owner), [])) { Views = named.GetValueOrDefault(("view", owner), []) }),
                    ["class", var type, var limit] => ports.Report(type, int.Parse(limit)),
                    _ => [ports.Size(rows[i][1])],
                };
        }
        catch (Exception error) { failures.Enqueue(error); }
        finally { foreach (var code in all) code.Dispose(); }
    }, 1 << 30)).ToArray();
    foreach (var thread in threads) thread.Start();
    foreach (var thread in threads) thread.Join();
    if (failures.TryDequeue(out var failed)) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failed);
    foreach (var line in said.Where(s => s is not null).SelectMany(s => s)) Console.WriteLine(line);
    return 0;
}

static int Say((string Name, Report Report)[] reports)
{
    foreach (var (name, report) in reports)
    {
        Console.WriteLine($"{(report.Differences.Count == 0 ? "same" : "DIFFERENT")} {name}: {report.Methods} methods, {report.Members} members, {report.Differences.Count} differences, {report.Tolerated.Count} tolerated");
        if (report.Pins.Length > 0) Console.WriteLine($"  {report.Pins}");
        foreach (var line in report.Differences) Console.WriteLine($"  {line}");
        foreach (var line in report.Tolerated) Console.WriteLine($"  tolerated, {line}");
    }
    var differences = reports.Sum(r => r.Report.Differences.Count);
    Console.WriteLine($"il-compare {(differences == 0 ? "PASS" : "FAIL")}: {reports.Sum(r => r.Report.Methods)} methods in {reports.Length} assemblies, {differences} differences, {reports.Sum(r => r.Report.Tolerated.Count)} tolerated");
    return differences == 0 ? 0 : 1;
}

/// <summary>One assembly of both builds; a side is null when that build does not have it.</summary>
internal sealed record Pair(string Name, AssemblyCode? Base, AssemblyCode? Head, string? Missing) : IDisposable
{
    public static Pair Open(string before, string after, string name, IReadOnlyDictionary<string, string> scripts, MoveMap map)
    {
        if (new[] { before, after }.FirstOrDefault(folder => !File.Exists(Path.Combine(folder, name))) is { } folder) return new(name[..^4], null, null, $"the assembly is not in {folder}");
        // Read whole: an assembly that is refused, or its other side, would else keep the files open, and Windows deletes no open file.
        static MemoryStream Bytes(string file) => new(File.ReadAllBytes(file));
        AssemblyCode Code(string side, bool isBase) => new(Bytes(Path.Combine(side, name)), Bytes(Path.ChangeExtension(Path.Combine(side, name), ".pdb")), isBase ? scripts : null, map, isBase);
        var sides = new[] { true, false }.AsParallel().AsOrdered().WithDegreeOfParallelism(2).Select(isBase => Code(isBase ? before : after, isBase)).ToArray();
        return new(name[..^4], sides[0], sides[1], null);
    }

    public Report Compare(MoveMap map, PinRoots roots) => Base is null || Head is null ? new([Missing!], [], 0, 0, "") : Comparison.Compare(Base, Head, map, roots);

    public void Dispose()
    {
        Base?.Dispose();
        Head?.Dispose();
    }
}
