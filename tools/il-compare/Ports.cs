using System.Reflection.Metadata;
using System.Text;
using System.Text.RegularExpressions;

namespace Arcanum.IlCompare;

/// <summary>A planned cut: the files of a class that would become a class of their own. A file may begin at a method: File.cs:Method.</summary>
internal sealed record Slice(string Name, string Owner, int Limit, IReadOnlyList<string> Files, IReadOnlySet<string> Shared);

/// <summary>
/// How much a class reaches back into the classes around it (docs/workflow/port-report.md). For a class that exists it is what it is given;
/// for a planned one, the members of the old class that its files use and do not hold themselves.
/// </summary>
internal sealed partial class Ports
{
    private readonly IReadOnlyList<AssemblyCode> _all;
    private readonly string _source;

    /// <param name="source">The folder of the source, to find in which file of a partial class a field stands.</param>
    public Ports(IReadOnlyList<AssemblyCode> all, string source)
    {
        (_all, _source) = (all, source);
    }

    [GeneratedRegex(@"^\s*(\[[^\]]*\]\s*)*(public|private|protected|internal)\b(?<before>.*)$")]
    private static partial Regex Declaration();

    public IReadOnlyList<string> Report(Slice slice)
    {
        var code = _all.Single(c => c.HasType(slice.Owner));
        var (methods, fields) = code.Declared(slice.Owner);
        var texts = slice.Files.Select(f => f.Split(':')).ToDictionary(f => f[0], f => (Lines: Source(f[0]), From: f.Length > 1 ? f[1] : null));
        static string Bare(string file) => Path.GetFileName(file.Replace('\\', '/'));
        var from = texts.ToDictionary(t => t.Key, t => t.Value.From is not { } name ? 1
            : methods.Where(m => m.Name == name).Select(m => code.Place(m.Method)).Where(p => p is { } at && Bare(at.File) == t.Key).Select(p => p!.Value.Line).DefaultIfEmpty(0).Min() is var at and > 0 ? at : throw new InvalidDataException($"{t.Key} has no method {name}"));
        bool Inside(string file, int line) => from.TryGetValue(Bare(file), out var first) && line >= first;

        var uses = code.UsesInside(slice.Owner).ToArray();
        var held = methods.Where(m => code.Place(m.Method) is { } at && Inside(at.File, at.Line)).ToArray();
        var declared = texts.ToDictionary(t => t.Key, t => fields.Where(f => Own(t.Value.Lines, slice.Owner.Split('.', '+')[^1], t.Key).Skip(from[t.Key] - 1).Any(l => Declares(l, f))).ToArray());
        var state = declared.Values.SelectMany(f => f).ToHashSet();
        if (texts.Keys.FirstOrDefault(f => declared[f].Length == 0 && !held.Any(m => Bare(code.Place(m.Method)!.Value.File) == f)) is { } foreign) throw new InvalidDataException($"{foreign} holds nothing of {slice.Owner}");
        if (slice.Shared.FirstOrDefault(m => !fields.Contains(m) && !methods.Any(o => o.Name == m)) is { } gone) throw new InvalidDataException($"{slice.Owner} has no member {gone}");
        var handles = held.Select(m => m.Method).ToHashSet();
        bool Mine(Use use) => use.Method.IsNil ? state.Contains(use.Member) || held.Any(m => m.Name == use.Member) : handles.Contains(use.Method);

        if (!_flows.TryGetValue(slice.Owner, out var flow)) _flows[slice.Owner] = flow = new(_all, slice.Owner.Replace('+', '/'));
        var (read, change, helpers) = (new SortedSet<string>(StringComparer.Ordinal), new SortedSet<string>(StringComparer.Ordinal), new SortedSet<string>(StringComparer.Ordinal));
        foreach (var use in uses.Where(u => Inside(u.FromFile, u.FromLine) && !Mine(u) && !u.Building && u.Member[0] != '.'))
            (use.Static ? helpers : use.Write || !use.Method.IsNil && flow.Of(new(code, use.Method)).Changes.Any(c => c.At is "0" or "static") ? change : read).Add(use.Member);
        // An object that the old class holds and the slice changes: every way it does so would be a member of the port. So are inherited members and the class itself, given away.
        foreach (var method in code.MethodsIn(slice.Owner).Where(m => !code.IsConstructorOf(m, slice.Owner) && code.Place(m) is { } at && Inside(at.File, at.Line)))
            flow.Read(new(code, method), (member, changes) => { if (member.Split('.')[0] is var first && !state.Contains(first) && !held.Any(m => m.Name == first)) (changes ? change : read).Add(member); }, own => !handles.Contains(own));
        read.ExceptWith(change);

        var shared = read.Concat(change).Where(m => slice.Shared.Contains(m.Split('.')[0])).ToArray();
        string[] Port(IEnumerable<string> of) => [.. of.Except(shared)];
        var (reads, changes) = (Port(read), Port(change));
        var outside = uses.Where(u => !Inside(u.FromFile, u.FromLine) && !u.Building && Mine(u)).Select(u => u.Member).Distinct().Count();
        var sum = reads.Length + changes.Length;
        return
        [
            $"slice {slice.Name}: {sum} members outside itself, {reads.Length} read and {changes.Length} that change state (limit {slice.Limit}{(sum > slice.Limit ? $", {sum - slice.Limit} over" : "")}); {held.Select(m => m.Name).Distinct().Count()} members and {state.Count} fields of its own, {outside} of them used by the rest of the class",
            $"  change: {string.Join(", ", changes)}", $"  read: {string.Join(", ", reads)}", $"  from what all share, not counted: {string.Join(", ", shared)}", $"  static methods, not counted: {string.Join(", ", helpers)}",
        ];
    }

    private string[] Source(string file) => Directory.EnumerateFiles(_source, file, SearchOption.AllDirectories).Where(p => !p.Contains("/obj/", StringComparison.Ordinal) && !p.Contains("/.godot/", StringComparison.Ordinal)).ToArray() is [var only] ? File.ReadAllLines(only) : throw new InvalidDataException($"no single file {file} in the source");

    /// <summary>Whether a line declares the field: its name, before any `=` that is not part of a type, and no list of parameters behind it.</summary>
    private static bool Declares(string line, string field) => Declaration().Match(line) is { Success: true } m && Regex.IsMatch(m.Groups["before"].Value, $@"^[^=;]*[\s,]{Regex.Escape(field)}\s*(=(?!>)|;|,)");

    /// <summary>The lines of a file that stand in the class itself, not in one of its methods or nested types; the others are empty.</summary>
    private static IEnumerable<string> Own(string[] lines, string type, string file)
    {
        var (depth, inside, raw) = (0, -1, false);
        var found = new List<string>();
        foreach (var line in lines)
        {
            var quotes = Regex.Count(line, "\"{3,}");
            var bare = raw ? "" : Quoted().Replace(line, "");
            if (quotes % 2 == 1) { bare = raw ? line[(line.LastIndexOf("\"\"\"", StringComparison.Ordinal) + 3)..] : line[..line.IndexOf("\"\"\"", StringComparison.Ordinal)]; raw = !raw; }
            if (inside < 0 && Regex.IsMatch(bare, $@"\b(class|struct|record)\s+{Regex.Escape(type.Split('`')[0])}\b")) inside = depth + 1;
            var own = new StringBuilder();
            foreach (var c in bare)
            {
                if (c == '}' && depth-- == inside) inside = -1;
                if (depth == inside && c != '}') own.Append(c);
                if (c == '{') depth++;
            }
            found.Add(own.ToString());
        }
        return depth == 0 && !raw ? found : throw new InvalidDataException($"{file}: the braces could not be followed");
    }

    /// <summary>Text, characters and comments, whose braces mean nothing.</summary>
    [GeneratedRegex(@"@""([^""]|"""")*""|""(\\.|[^""\\])*""|'(\\.|[^'\\])+'|//.*|/\*.*?\*/")]
    private static partial Regex Quoted();

    private readonly Dictionary<string, AssemblyCode.Flow> _flows = [];

    /// <summary>What a class that exists is given to reach back with, and how large its open side is.</summary>
    public IReadOnlyList<string> Report(string type, int limit)
    {
        if (!_all.Any(c => c.ShapeOf(type) is not null)) throw new InvalidDataException($"there is no class {type}");
        var (lines, peers, seen, sum) = (new List<string>(), new SortedSet<string>(StringComparer.Ordinal), new HashSet<string>(), 0);
        foreach (var (name, settable, method, types, _, _) in Open(type, given: true))
            foreach (var (parameter, given) in types.Where(_ => method || settable))
            {
                if (Weigh(given, seen, peers, whole: name == "constructor") is not (> 0 and var weight)) continue;
                sum += weight;
                lines.Add($"  {weight} by {(method ? $"{name}({parameter})" : name)}: {AssemblyCode.Readable(given)}");
            }
        return [$"class {type}: {sum} ways back (limit {limit}{(sum > limit ? $", {sum - limit} over" : "")})", .. lines, .. peers.Count == 0 ? [] : new[] { $"  also given, whole classes: {string.Join(", ", peers.Select(AssemblyCode.Readable))}" }];
    }

    /// <summary>The open side of a class that all share: members, and those that can be set once more.</summary>
    public string Size(string type) => _all.Any(c => c.ShapeOf(type) is not null)
        ? Open(type, given: false).Where(m => m.Name.Length > 0 && !m.Hidden).ToArray() is var open ? $"shared {type}: {open.Length + open.Count(m => m.Settable)} open members ({open.Count(m => m.Settable)} of them can be set and count twice)" : ""
        : $"shared {type}: not there yet";

    /// <summary>The members of a type that are not private, with those of its base classes.</summary>
    private AssemblyCode.OpenMember[] Open(string type, bool given)
    {
        var own = _all.SelectMany(c => c.Open(type, given)).ToArray();
        return _all.Select(c => c.BaseOf(type)).FirstOrDefault(b => b is not null) is { } up ? [.. own, .. Open(up, given).Where(m => m.Name != "constructor" && !own.Any(o => o.Name == m.Name && o.Types.SequenceEqual(m.Types)))] : own;
    }

    /// <summary>
    /// The ways back a type gives: a delegate is one, a port (an interface or an abstract class) has as many as it has members, a record or struct too, and so has a class that holds nothing else.
    /// Any other class is named, as a whole. Tuples, lists and other generic types have those of their parts. The same type given twice counts once.
    /// </summary>
    /// <param name="whole">Whether plain data counts too: a record given to a constructor has all its members counted.</param>
    private int Weigh(string type, HashSet<string> seen, SortedSet<string> peers, bool whole)
    {
        var (name, parts) = Parts(AssemblyOf().Replace(type, m => m.Value.StartsWith("[Arcanum.", StringComparison.Ordinal) ? "" : m.Value));
        var inner = parts.Sum(p => Weigh(p, seen, peers, whole: false));
        if (Delegate().IsMatch(name)) return 1 + inner;
        if (_all.Select(c => c.ShapeOf(name)).FirstOrDefault(s => s is not null) is not { } shape || shape == AssemblyCode.Shape.Data) return inner;
        var open = Open(name, given: false);
        int Behind(AssemblyCode.OpenMember m) => (m.Method ? [] : m.Types.Select(t => t.Type)).Concat(m.Back).Sum(t => Weigh(t, seen, peers, whole: false));
        if (shape == AssemblyCode.Shape.Delegate) return 1 + inner + open.Where(m => m.Name == "Invoke").Sum(Behind);
        if (shape == AssemblyCode.Shape.Class && !_all.SelectMany(c => c.FieldTypes(name)).DefaultIfEmpty("").All(IsWayBack)) { peers.Add(name); return inner; }
        if (!seen.Add(name)) return inner;
        return inner + shape switch
        {
            AssemblyCode.Shape.Port => open.Where(m => !m.Hidden).Sum(m => Math.Max(m.Name.Length > 0 ? 1 : 0, Behind(m))),
            AssemblyCode.Shape.Record => open.Sum(m => Math.Max(whole && !m.Method && !m.Hidden ? 1 : 0, Behind(m))),
            _ => open.Where(m => !m.Method).Sum(Behind),
        };
    }

    private bool IsWayBack(string type) => Parts(AssemblyOf().Replace(type, m => m.Value.StartsWith("[Arcanum.", StringComparison.Ordinal) ? "" : m.Value)) is var (name, parts)
        && (Delegate().IsMatch(name) || parts.Any(IsWayBack) || _all.Select(c => c.ShapeOf(name)).FirstOrDefault(s => s is not null) is { } shape
            && (shape is AssemblyCode.Shape.Delegate or AssemblyCode.Shape.Port || shape == AssemblyCode.Shape.Record && _all.SelectMany(c => c.FieldTypes(name)).Any(IsWayBack)));

    [GeneratedRegex(@"\[[\w.]+\](?=[A-Za-z_<])")]
    private static partial Regex AssemblyOf();

    [GeneratedRegex(@"System\.(Func|Action|Predicate|Comparison|Converter|EventHandler|Delegate|MulticastDelegate)(`\d+)?$")]
    public static partial Regex Delegate();

    /// <summary>`Ns.T`2[](A, B)` as its name and its parts.</summary>
    public static (string Name, string[] Parts) Parts(string type)
    {
        type = type.TrimEnd('&', '*');
        while (type.EndsWith("[]", StringComparison.Ordinal)) type = type[..^2];
        var at = type.IndexOf('<');
        if (at <= 0 || !type.EndsWith('>')) return (type, []);
        var (parts, depth, start) = (new List<string>(), 0, at + 1);
        for (var i = at + 1; i < type.Length; i++)
            if (depth == 0 && type[i] is ',' or '>' && depth == 0) { parts.Add(type[start..i].Trim()); start = i + 1; }
            else if (type[i] is '<' or '(') depth++;
            else if (type[i] is '>' or ')') depth--;
        return (type[..at], [.. parts]);
    }
}
