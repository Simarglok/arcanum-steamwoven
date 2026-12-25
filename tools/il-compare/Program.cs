using Arcanum.IlCompare;

// Arcanum.IlCompare BASE HEAD [--script-map FILE] [--require NAME,...]
//   BASE and HEAD are folders with the built assemblies and their PDBs; every Arcanum.*.dll of either is compared.
//   FILE has one moved Godot script per line: the old and the new res:// path, with a tab between them.
//   A required assembly that is missing on both sides is an error. Exit code: 0 the same code, 1 differences, 2 not compared.
try
{
    if (args.Length < 2) throw new ArgumentException("give the folders of the base and the head build");
    string? Option(string name) => Array.IndexOf(args, name) is var at and >= 0 ? at + 1 < args.Length ? args[at + 1] : throw new ArgumentException($"{name} needs a value") : null;
    var scripts = Option("--script-map") is { } file
        ? File.ReadLines(file).Where(l => l.Length > 0).Select(l => l.Split('\t')).ToDictionary(p => p.Length == 2 ? p[0] : throw new InvalidDataException($"{file}: a line is not OLD<tab>NEW"), p => p[1])
        : [];
    var names = args[..2].SelectMany(folder => Directory.EnumerateFiles(folder, "Arcanum.*.dll")).Select(Path.GetFileName).OfType<string>().Distinct().Order(StringComparer.Ordinal).ToArray();
    if (names.Length == 0) throw new InvalidDataException("no Arcanum.*.dll in the folders");
    if (Option("--require")?.Split(',').FirstOrDefault(n => !names.Contains($"{n}.dll")) is { } missing) throw new InvalidDataException($"{missing}.dll is in neither build");
    var reports = names.AsParallel().AsOrdered().Select(name => (Name: name[..^4], Report: One(args[0], args[1], name, scripts))).ToArray();
    foreach (var (name, report) in reports)
    {
        Console.WriteLine($"{(report.Differences.Count == 0 ? "same" : "DIFFERENT")} {name}: {report.Methods} methods, {report.Members} members, {report.Differences.Count} differences, {report.Tolerated.Count} tolerated");
        foreach (var line in report.Differences) Console.WriteLine($"  {line}");
        foreach (var line in report.Tolerated) Console.WriteLine($"  tolerated, {line}");
    }
    var differences = reports.Sum(r => r.Report.Differences.Count);
    Console.WriteLine($"il-compare {(differences == 0 ? "PASS" : "FAIL")}: {reports.Sum(r => r.Report.Methods)} methods in {reports.Length} assemblies, {differences} differences, {reports.Sum(r => r.Report.Tolerated.Count)} tolerated");
    return differences == 0 ? 0 : 1;
}
catch (Exception error) when (error is ArgumentException or IOException or InvalidDataException or BadImageFormatException or AggregateException)
{
    Console.Error.WriteLine($"il-compare: not compared: {(error is AggregateException { InnerException: { } inner } ? inner : error).Message}");
    return 2;
}

static Report One(string before, string after, string name, IReadOnlyDictionary<string, string> scripts)
{
    if (new[] { before, after }.FirstOrDefault(folder => !File.Exists(Path.Combine(folder, name))) is { } folder) return new([$"the assembly is not in {folder}"], [], 0, 0);
    using var left = Open(Path.Combine(before, name), scripts);
    using var right = Open(Path.Combine(after, name), new Dictionary<string, string>());
    return Comparison.Compare(left, right);
}

static AssemblyCode Open(string path, IReadOnlyDictionary<string, string> scripts) => new(File.OpenRead(path), File.OpenRead(Path.ChangeExtension(path, ".pdb")), scripts);
