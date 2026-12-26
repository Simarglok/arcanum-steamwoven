using System.Reflection.Metadata;
using System.Text;
using System.Text.RegularExpressions;

namespace Arcanum.IlCompare;

/// <summary>A planned cut: the files of a class that would become a class of their own. A part of a file stands from one member up to another: File.cs:First..Next.</summary>
internal sealed record Slice(string Name, string Owner, int Limit, IReadOnlyList<string> Files, IReadOnlySet<string> Shared)
{
    /// <summary>What will be a class of its own below the planned one: reading it is no way back then, changing it is.</summary>
    public IReadOnlySet<string> Views { get; init; } = new HashSet<string>();
}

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
        var code = _all.FirstOrDefault(c => c.HasType(slice.Owner)) ?? throw new InvalidDataException($"there is no class {slice.Owner}");
        var (methods, fields) = code.Declared(slice.Owner);
        static string Bare(string file) => Path.GetFileName(file.Replace('\\', '/'));
        var texts = slice.Files.Select(f => f.Split(':')[0]).Distinct().ToDictionary(f => f, f => Own(Source(f), slice.Owner.Split('.', '+')[^1], f).ToArray());
        // Where a member begins in a file: its field's line, or the first line of a method's code.
        int At(string file, string name) => methods.Where(m => m.Name == name).Select(m => code.Place(m.Method)).Where(p => p is { } at && Bare(at.File) == file).Select(p => p!.Value.Line)
            .Concat(fields.Contains(name) ? Enumerable.Range(1, texts[file].Length).Where(l => Declares(texts[file][l - 1], name)) : []).DefaultIfEmpty(0).Min() is var at and > 0 ? at : throw new InvalidDataException($"{file} has no member {name}");
        if (slice.Files.FirstOrDefault(f => f.Count(c => c == ':') > 1 || Regex.Count(f, @"\.\.") > 1 || f[^1] is ':' or '.') is { } unread) throw new InvalidDataException($"{unread} is not File.cs, File.cs:First, File.cs:First..Next or File.cs:..Next");
        var parts = slice.Files.Select(f => (Text: f, File: f.Split(':')[0], Ends: f.Split(':') is [_, var span] ? span.Split("..") : []))
            .Select(f => (f.Text, f.File, From: f.Ends is ["", _] or [] ? 1 : At(f.File, f.Ends[0]), Until: f.Ends is [_, var next] ? At(f.File, next) : int.MaxValue)).ToArray();
        bool Inside(string file, int line) => Bare(file) is var bare && parts.Any(p => p.File == bare && line >= p.From && line < p.Until);

        var uses = code.UsesInside(slice.Owner).ToArray();
        var held = methods.Where(m => code.Place(m.Method) is { } at && Inside(at.File, at.Line)).ToArray();
        var declared = parts.Select(p => fields.Where(f => texts[p.File].Take(p.Until - 1).Skip(p.From - 1).Any(l => Declares(l, f))).ToArray()).ToArray();
        var state = declared.SelectMany(f => f).ToHashSet();
        if (parts.Where((p, i) => declared[i].Length == 0 && !held.Any(m => code.Place(m.Method)!.Value is var at && Bare(at.File) == p.File && at.Line >= p.From && at.Line < p.Until)).Select(p => p.Text).FirstOrDefault() is { } foreign) throw new InvalidDataException($"{foreign} holds nothing of {slice.Owner}");
        if (slice.Shared.Concat(slice.Views).FirstOrDefault(m => !fields.Contains(m) && !methods.Any(o => o.Name == m)) is { } gone) throw new InvalidDataException($"{slice.Owner} has no member {gone}");
        var handles = held.Select(m => m.Method).ToHashSet();
        bool Mine(Use use) => use.Method.IsNil ? state.Contains(use.Member) || held.Any(m => m.Name == use.Member) : handles.Contains(use.Method);

        // A name that several methods have gets its parameters.
        var many = methods.GroupBy(m => m.Name).Where(g => g.Count(m => MoveMap.Property(code.NameOf(m.Method)).Prefix.Length == 0) > 1).Select(g => g.Key).ToHashSet();
        string Label(string name, MethodDefinitionHandle method) => method.IsNil || !many.Contains(name) ? name : $"{name}({string.Join(", ", code.ParametersOf(method).Select(p => Parts(p).Name.Split('.', '/', ']')[^1]))})";
        var ownNames = held.Select(m => Label(m.Name, m.Method)).Concat(state).ToHashSet();
        if (!_flows.TryGetValue(slice.Owner, out var flow)) _flows[slice.Owner] = flow = new(_all, slice.Owner.Replace('+', '/'));
        var (read, change, helpers) = (new SortedSet<string>(StringComparer.Ordinal), new SortedSet<string>(StringComparer.Ordinal), new SortedSet<string>(StringComparer.Ordinal));
        foreach (var use in uses.Where(u => Inside(u.FromFile, u.FromLine) && !Mine(u) && !u.Building && u.Member[0] != '.'))
            (use.Static ? helpers : use.Write || !use.Method.IsNil && flow.Of(new(code, use.Method)).Changes.Any(c => c.At is "0" or "static") ? change : read).Add(Label(use.Member, use.Method));
        // An object that the old class holds and the slice changes: every way it does so would be a member of the port. So are inherited members and the class itself, given away.
        var bodies = code.MethodsIn(slice.Owner).Where(m => !code.IsConstructorOf(m, slice.Owner) && code.Place(m) is { } at && Inside(at.File, at.Line)).ToHashSet();
        flow.Read(code, new(bodies, own => Label(MoveMap.Property(code.NameOf(own)).Name, own)), (member, changes) => { if (!ownNames.Contains(First().Match(member).Value)) (changes ? change : read).Add(member); });
        read.ExceptWith(change);

        var shared = read.Concat(change).Where(m => slice.Shared.Contains(m.Split('.', '(')[0])).ToArray();
        string[] Port(IEnumerable<string> of) => [.. of.Except(shared)];
        var (reads, changes) = (Port(read), Port(change));
        var outside = uses.Where(u => !Inside(u.FromFile, u.FromLine) && !u.Building && Mine(u)).Select(u => u.Member).Distinct().Order(StringComparer.Ordinal).ToArray();
        // What it is given itself, counted as for a class: hooks that others set and parameters it keeps are ways back too, the other parameters are passed.
        var usedOutside = uses.Where(u => !Inside(u.FromFile, u.FromLine) && !u.Building && Mine(u)).ToArray();
        var open = code.Open(slice.Owner, given: true, (usedOutside.Where(u => !u.Method.IsNil).Select(u => u.Method).ToHashSet(), usedOutside.Where(u => u.Method.IsNil && u.Write).Select(u => u.Member).ToHashSet()))
            .Where(m => m.Name != "constructor" && (m.At is { } at ? handles.Contains(at.Handle) : state.Contains(m.Name) || held.Any(h => h.Name == m.Name)));
        var (kept, passed) = Given(open, flow, new HashSet<string> { slice.Owner.Replace('+', '/') }, new SortedSet<string>(StringComparer.Ordinal));
        var sum = reads.Length + changes.Length + kept.Sum(g => g.Names.Count);
        var views = reads.Where(m => slice.Views.Contains(m.Split('.', '(')[0])).ToArray();
        return
        [
            $"slice {slice.Name}: {Numbers(sum, slice.Limit, passed)}; outside itself {reads.Length} read and {changes.Length} that change state; {held.Select(m => m.Name).Distinct().Count()} members and {state.Count} fields of its own, {outside.Length} of them used by the rest of the class",
            $"  change: {string.Join(", ", changes)}", $"  read: {string.Join(", ", reads)}", .. Lines(kept, passed), $"  from what all share, not counted: {string.Join(", ", shared)}", $"  static methods, not counted: {string.Join(", ", helpers)}", $"  its own that the rest uses: {string.Join(", ", outside)}",
            .. slice.Views.Count == 0 ? Array.Empty<string>() : [$"  once the classes of the view row are there: {sum - views.Length} (limit {slice.Limit}{(sum - views.Length > slice.Limit ? $", {sum - views.Length - slice.Limit} over" : "")}); read as a view then: {string.Join(", ", views)}"],
        ];
    }

    private string[] Source(string file) => Directory.EnumerateFiles(_source, file, SearchOption.AllDirectories).Where(p => !p.Contains("/obj/", StringComparison.Ordinal) && !p.Contains("/.godot/", StringComparison.Ordinal)).ToArray() is [var only] ? File.ReadAllLines(only) : throw new InvalidDataException($"no single file {file} in the source");

    /// <summary>Whether a line declares the field: its name, before any `=` that is not part of a type, and no list of parameters behind it.</summary>
    private static bool Declares(string line, string field) => Declaration().Match(line) is { Success: true } m && Regex.IsMatch(m.Groups["before"].Value, $@"^[^=;]*[\s,]{Regex.Escape(field)}\s*(=(?!>)|;|,)");

    /// <summary>The member of the class at the start of a name: `Find(Int32).Put` is something done to what Find gave.</summary>
    [GeneratedRegex(@"^[^.(]+(\([^)]*\))?")]
    private static partial Regex First();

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
        if (!_flows.TryGetValue(type, out var flow)) _flows[type] = flow = new(_all, type.Replace('+', '/'));
        var peers = new SortedSet<string>(StringComparer.Ordinal);
        var (kept, passed) = Given(Open(type, given: true), flow, Owners.Where(o => o != type).Select(o => o.Replace('+', '/')).ToHashSet(), peers);
        var sum = kept.Sum(g => g.Names.Count);
        string Named(string what, bool own) => string.Join(", ", peers.Where(p => (p[0] != '[' && !p.EndsWith(']')) == own).Select(AssemblyCode.Readable)) is { Length: > 0 } names ? $"  also given, {what}: {names}" : "";
        return [$"class {type}: {Numbers(sum, limit, passed)}", .. Lines(kept, passed), .. new[] { Named("whole classes", true), Named("state of other libraries", false) }.Where(l => l.Length > 0)];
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
    /// <param name="label">What a delegate, which has no members, goes by: the parameter or the member that gives it.</param>
    /// <returns>The ways back by their names.</returns>
    private List<string> Weigh(string label, string type, HashSet<string> seen, SortedSet<string> peers, bool whole)
    {
        var (name, parts) = Parts(AssemblyOf().Replace(type, m => m.Value.StartsWith("[Arcanum.", StringComparison.Ordinal) ? "" : m.Value));
        if (Delegate().IsMatch(name)) return [label, .. parts.SelectMany(p => Weigh(label, p, seen, peers, whole: false))];
        // Plain data in a tuple counts as in a record.
        var inner = parts.SelectMany(p => OrItself(whole && name.Contains("]System.ValueTuple", StringComparison.Ordinal), label, Weigh(label, p, seen, peers, whole))).ToList();
        if (_all.Select(c => c.ShapeOf(name)).FirstOrDefault(s => s is not null) is not { } shape)
        {
            if (inner.Count == 0 && (name[0] == '[' || type.EndsWith(']')) && !AssemblyCode.Flow.IsPlain(type)) peers.Add(type.EndsWith(']') ? type : name);
            return inner;
        }
        if (shape == AssemblyCode.Shape.Data) return inner;
        var open = Open(name, given: false);
        static List<string> OrItself(bool counts, string own, List<string> behind) => counts && behind.Count == 0 ? [own] : behind;
        List<string> Behind(AssemblyCode.OpenMember m) => [.. (m.Method ? [] : m.Types.Select(t => t.Type)).Concat(m.Back).SelectMany(t => Weigh(m.Name.Length > 0 ? m.Name : label, t, seen, peers, whole && !m.Method && shape is AssemblyCode.Shape.Record or AssemblyCode.Shape.Class))];
        if (shape == AssemblyCode.Shape.Delegate) return [label, .. inner, .. open.Where(m => m.Name == "Invoke").SelectMany(Behind)];
        if (shape == AssemblyCode.Shape.Class && !_all.SelectMany(c => c.FieldTypes(name)).DefaultIfEmpty("").All(IsWayBack)) { peers.Add(name); return inner; }
        // Given to the constructor a record counts with its data, elsewhere without.
        if (seen.Contains($"{name} whole") || !seen.Add(whole && shape == AssemblyCode.Shape.Record ? $"{name} whole" : name)) return inner;
        return [.. inner, .. shape switch
        {
            AssemblyCode.Shape.Port => open.Where(m => !m.Hidden).SelectMany(m => OrItself(m.Name.Length > 0, m.Name, Behind(m))),
            AssemblyCode.Shape.Record => open.SelectMany(m => OrItself(whole && !m.Method && !m.Hidden, m.Name, Behind(m))),
            _ => open.Where(m => !m.Method).SelectMany(Behind),
        }];
    }

    /// <summary>An object that is only handed out, but that others can put ways back into: a list of them, or an object with a member of that kind that can be set.</summary>
    private bool Fillable(string type, HashSet<string> asked) => asked.Add(type) && Parts(type) is var (name, parts) && !AssemblyCode.Flow.IsUnwritable(name)
        && (name[0] == '[' && !name.StartsWith("[Arcanum.", StringComparison.Ordinal) || type.EndsWith(']') ? !Delegate().IsMatch(name) && parts.Any(IsWayBack) || type.EndsWith("[]", StringComparison.Ordinal) && IsWayBack(type[..^2])
            : !Delegate().IsMatch(name) && AssemblyOf().Replace(name, "") is var own && _all.Select(c => c.ShapeOf(own)).FirstOrDefault(s => s is not null) is AssemblyCode.Shape.Class or AssemblyCode.Shape.Record
                && Open(own, given: false).Any(m => !m.Method && !m.Hidden && m.Types.Any(t => m.Settable && IsWayBack(t.Type) || Fillable(t.Type, asked))));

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
