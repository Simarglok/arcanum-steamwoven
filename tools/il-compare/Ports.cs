using System.Reflection.Metadata;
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

    /// <summary>What a method may change: the object it is called on, anything else.</summary>
    [Flags]
    private enum Effect { None = 0, Own = 1, Other = 2 }

    private readonly Dictionary<(AssemblyCode, MethodDefinitionHandle), Effect> _effects = [];

    /// <param name="source">The folder of the source, to find in which file of a partial class a field stands.</param>
    public Ports(IReadOnlyList<AssemblyCode> all, string source)
    {
        (_all, _source) = (all, source);
        foreach (var code in all) (code.OtherSide, code.KeepCalls) = (code.PlacedNames(), true); // no other side: every method is read by itself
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

        var held = methods.Where(m => code.Place(m.Method) is { } at && Inside(at.File, at.Line)).ToArray();
        var state = fields.Where(f => texts.Any(t => t.Value.Lines.Skip(from[t.Key] - 1).Any(l => Declares(l, f)))).ToHashSet();
        var handles = held.Select(m => m.Method).ToHashSet();
        bool Mine(Use use) => use.Method.IsNil ? state.Contains(use.Member) || held.Any(m => m.Name == use.Member) : handles.Contains(use.Method);

        var uses = code.UsesInside(slice.Owner).ToArray();
        var (read, change, helpers) = (new SortedSet<string>(StringComparer.Ordinal), new SortedSet<string>(StringComparer.Ordinal), new SortedSet<string>(StringComparer.Ordinal));
        foreach (var use in uses.Where(u => Inside(u.FromFile, u.FromLine) && !Mine(u) && u.FromMember is not (".ctor" or ".cctor") && u.Member[0] != '.'))
            (use.Static ? helpers : use.Write || (!use.Method.IsNil && Of(code, use.Method) != Effect.None) ? change : read).Add(use.Member);
        // A state object of the old class that the slice changes: every way it does so would be a member of the port.
        foreach (var step in held.SelectMany(m => code.StepsOf(m.Method) is var s ? s.All.Concat(s.InLambdas) : []))
            if (step.On is { } on && Through().Match(on) is { Success: true } path && path.Groups["type"].Value == slice.Owner.Replace('+', '/') && path.Groups["field"].Value is var field && step.Field?.EndsWith($"::{field}", StringComparison.Ordinal) != true && fields.Contains(field) && !state.Contains(field) && Changes(step) != Effect.None)
                change.Add($"{field}.{(step.Callee is { } callee ? MoveMap.Property(callee.Split("::")[1].Split('(', '<')[0]).Name : step.Field!.Split("::")[^1])}");
        read.ExceptWith(change);

        var shared = read.Concat(change).Where(m => slice.Shared.Contains(m.Split('.')[0])).ToArray();
        string[] Port(IEnumerable<string> of) => [.. of.Except(shared)];
        var (reads, changes) = (Port(read), Port(change));
        var outside = uses.Where(u => !Inside(u.FromFile, u.FromLine) && u.FromMember is not (".ctor" or ".cctor") && Mine(u)).Select(u => u.Member).Distinct().Count();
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

    [GeneratedRegex(@"^(ref )?this->(?<type>[^:]+)::(?<field>\w+)")]
    private static partial Regex Through();

    /// <summary>What a method may change, through everything it calls in this repository. In doubt it changes something.</summary>
    private Effect Of(AssemblyCode code, MethodDefinitionHandle handle)
    {
        if (_effects.TryGetValue((code, handle), out var known)) return known;
        // All methods reached and not yet known, until nothing is added: calls may go round in circles.
        var (reached, todo) = (new List<(AssemblyCode Code, MethodDefinitionHandle Method, Step[] Steps)>(), new Stack<(AssemblyCode, MethodDefinitionHandle)>([(code, handle)]));
        while (todo.TryPop(out var next))
        {
            if (!_effects.TryAdd(next, Effect.None)) continue;
            var (at, method) = next;
            var steps = at.StepsOf(method) is var s ? s.All.Concat(s.InLambdas).Where(x => !x.Mark).ToArray() : [];
            reached.Add((at, method, steps));
            foreach (var answer in at.Answers(method)) todo.Push((at, answer));
            foreach (var step in steps) if (step.Callee is { } callee && Where(callee) is { } to) todo.Push(to);
        }
        for (var more = true; more;)
        {
            more = false;
            foreach (var (at, method, steps) in reached)
            {
                var effect = _effects[(at, method)];
                foreach (var answer in at.Answers(method)) effect |= _effects[(at, answer)];
                foreach (var step in steps) effect |= Changes(step);
                if (at.NameOf(method) == ".ctor") effect &= ~Effect.Own; // it fills the new object
                if (effect != _effects[(at, method)]) (_effects[(at, method)], more) = (effect, true);
            }
        }
        return _effects[(code, handle)];
    }

    private readonly Dictionary<string, (AssemblyCode, MethodDefinitionHandle)?> _where = [];

    private (AssemblyCode, MethodDefinitionHandle)? Where(string callee)
    {
        if (_where.TryGetValue(callee, out var known)) return known;
        var name = callee.Split(" with <")[0];
        return _where[callee] = _all.Select(c => c.Find(name) is { } m ? ((AssemblyCode, MethodDefinitionHandle)?)(c, m) : null).FirstOrDefault(f => f is not null);
    }

    private Effect Changes(Step step)
    {
        var target = Target(step.On);
        if (step.Field is not null) return target;
        if (step.Callee is not { } callee) return step.On is null ? Effect.None : target;
        if (Where(callee) is { } own)
        {
            var effect = _effects.TryGetValue(own, out var known) ? known : Of(own.Item1, own.Item2);
            return (effect & Effect.Other) | ((effect & Effect.Own) != 0 ? target : Effect.None);
        }
        // Code of another library: what returns nothing, or is named after a change, changes the object it is called on.
        var name = callee.Split("::")[1];
        return step.On is not null && (name.Contains(") : Void", StringComparison.Ordinal) || Changing().IsMatch(name) || step.On.StartsWith("ref ", StringComparison.Ordinal) && callee.EndsWith(" static", StringComparison.Ordinal)) ? target : Effect.None;
    }

    [GeneratedRegex("^(set_|add_|remove_|Try)?(Add|Remove|Insert|Push|Pop|Enqueue|Dequeue|Clear|Exchange|Increment|Take|Set|Union|Except)[A-Za-z]*[(<]|^(set_|add_|remove_)")]
    private static partial Regex Changing();

    private static Effect Target(string? on)
    {
        if (on is null) return Effect.Other;
        var place = on.StartsWith("ref ", StringComparison.Ordinal) ? on[4..] : on;
        if (place.StartsWith("new", StringComparison.Ordinal) || place.StartsWith("local ", StringComparison.Ordinal) && on != place || place.Contains("<Clone>$()", StringComparison.Ordinal) || Fresh().IsMatch(place)) return Effect.None;
        return place.StartsWith("this", StringComparison.Ordinal) ? Effect.Own : Effect.Other;
    }

    /// <summary>A list that was just made.</summary>
    [GeneratedRegex(@"::(ToList|ToArray|ToDictionary|ToHashSet|Create\w*)[^>]*\)$")]
    private static partial Regex Fresh();

    /// <summary>What a class that exists is given to reach back with, and how large its open side is.</summary>
    public IReadOnlyList<string> Report(string type, int limit)
    {
        if (!_all.Any(c => c.ShapeOf(type) is not null)) return [$"class {type}: not there yet"];
        var (lines, peers, seen, sum) = (new List<string>(), new SortedSet<string>(StringComparer.Ordinal), new HashSet<string>(), 0);
        foreach (var (name, settable, method, types) in Open(type, given: true))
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
        ? Open(type, given: false).Where(m => m.Name.Length > 0).ToArray() is var open ? $"shared {type}: {open.Length + open.Count(m => m.Settable)} open members ({open.Count(m => m.Settable)} of them can be set and count twice)" : ""
        : $"shared {type}: not there yet";

    private IEnumerable<(string Name, bool Settable, bool Method, IReadOnlyList<(string Name, string Type)> Types)> Open(string type, bool given) => _all.SelectMany(c => c.Open(type, given));

    /// <summary>
    /// The ways back a type gives: a delegate is one, an interface has as many as it has members, a record or struct too, and so has a class that only holds such things.
    /// Tuples, lists and other generic types have those of their parts. The same type given twice counts once.
    /// </summary>
    /// <param name="whole">Whether plain data counts too: a record given to a constructor has all its members counted.</param>
    private int Weigh(string type, HashSet<string> seen, SortedSet<string> peers, bool whole, bool inside = false)
    {
        var (name, parts) = Parts(AssemblyOf().Replace(type, m => m.Value.StartsWith("[Arcanum.", StringComparison.Ordinal) ? "" : m.Value));
        var inner = parts.Sum(p => Weigh(p, seen, peers, whole: false, inside));
        if (Delegate().IsMatch(name)) return 1 + inner;
        if (_all.Select(c => c.ShapeOf(name)).FirstOrDefault(s => s is not null) is not { } shape || shape == AssemblyCode.Shape.Data) return inner;
        if (shape == AssemblyCode.Shape.Delegate) return 1 + inner;
        if (!seen.Add(name)) return inner;
        var open = Open(name, given: false).ToArray();
        // Inside a port, a record or a bundle only another way back is opened again: a class that a member hands out is what the port's member stands for.
        int Deep((string Name, bool Settable, bool Method, IReadOnlyList<(string Name, string Type)> Types) m) => m.Method ? 0 : m.Types.Sum(t => Weigh(t.Type, seen, [], whole: false, inside: true));
        if (shape == AssemblyCode.Shape.Port) return inner + open.Sum(m => Math.Max(m.Name.Length > 0 ? 1 : 0, Deep(m)));
        if (shape == AssemblyCode.Shape.Record) return inner + open.Where(m => !m.Method).Sum(m => Math.Max(whole ? 1 : 0, Deep(m)));
        // A class of members only is a bundle like a record; one with methods is a class of its own, which the order of the classes allows or not.
        if (open.All(m => !m.Method) && open.Sum(Deep) is > 0 and var bundle) return inner + bundle;
        if (!inside) peers.Add(name);
        return inner;
    }

    [GeneratedRegex(@"\[[\w.]+\](?=[A-Za-z_<])")]
    private static partial Regex AssemblyOf();

    [GeneratedRegex(@"System\.(Func|Action|Predicate|Comparison|Converter|EventHandler|Delegate|MulticastDelegate)(`\d+)?$")]
    private static partial Regex Delegate();

    /// <summary>`Ns.T`2[](A, B)` as its name and its parts.</summary>
    private static (string Name, string[] Parts) Parts(string type)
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
