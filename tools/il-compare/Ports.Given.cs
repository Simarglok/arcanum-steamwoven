namespace Arcanum.IlCompare;

/// <summary>What a class is given, told apart: what it keeps, and what a caller passes with a call and the class has only while the call runs.</summary>
internal sealed partial class Ports
{
    /// <summary>The large classes that are cut up. A passed interface that one of them answers, itself or through another class, is marked.</summary>
    public IReadOnlyList<string> Owners { get; init; } = [];

    /// <summary>Ways back that come in at one place, by their names.</summary>
    private sealed record Way(string By, string Type, IReadOnlyList<string> Names, string Mark = "");

    /// <summary>The same two numbers for a planned cut and for a class that exists; the limit is for the first.</summary>
    private static string Numbers(int kept, int limit, IReadOnlyList<Way> passed) => $"{kept} ways back kept (limit {limit}{(kept > limit ? $", {kept - limit} over" : "")}), {passed.Sum(g => g.Names.Count)} passed with calls";

    private static IEnumerable<string> Lines(IReadOnlyList<Way> kept, IReadOnlyList<Way> passed) =>
        kept.Select(g => (Word: "kept", Way: g)).Concat(passed.Select(g => (Word: "passed", Way: g))).Select(l => $"  {l.Word}, {l.Way.Names.Count} by {l.Way.By}: {AssemblyCode.Readable(l.Way.Type)}{l.Way.Mark}: {string.Join(", ", l.Way.Names)}");

    /// <summary>
    /// Constructors, members that can be set and lists that others can fill are kept. So is a parameter that its method, static or not, puts into an object or a static field of the class, itself or by
    /// what it calls, and what such a parameter hands out when the class has a place for it. Every other parameter is passed. What is both counts as kept.
    /// </summary>
    /// <param name="old">The classes that a passed interface may lead back to.</param>
    private (List<Way> Kept, List<Way> Passed) Given(IEnumerable<AssemblyCode.OpenMember> members, AssemblyCode.Flow flow, IReadOnlySet<string> old, SortedSet<string> peers)
    {
        var open = members.ToArray();
        static bool Makes(AssemblyCode.OpenMember m) => m.Name == "constructor" || m.Name.StartsWith(AssemblyCode.Making, StringComparison.Ordinal);
        // How it is made: by its constructors, or by its own methods that make one, whichever is given more.
        var (kept, seen) = new[] { open.Where(m => m.Name == "constructor"), open.Where(m => Makes(m) && m.Name != "constructor") }.Select(by => Count(by, [], (_, _) => true)).MaxBy(m => m.Ways.Sum(g => g.Names.Count));
        var rest = open.Where(m => !Makes(m)).ToArray();
        foreach (var m in rest.Where(m => m.At is not null)) flow.KeptOf(m.At!.Value); // what one method shows of a field may change the answer for another
        var keeps = rest.Where(m => m.At is not null).ToDictionary(m => m, m => flow.KeptOf(m.At!.Value).ToHashSet());
        bool Keeps(AssemblyCode.OpenMember m, string parameter) => m.At is null || keeps[m].Contains(parameter);
        kept.AddRange(Count(rest, seen, Keeps).Ways);
        var passed = Count(rest, seen, (m, parameter) => !Keeps(m, parameter)).Ways;
        return (kept, [.. passed.Select(g => g with { Mark = Back(g.Type, old, flow) })]);

        (List<Way> Ways, HashSet<string> Seen) Count(IEnumerable<AssemblyCode.OpenMember> of, HashSet<string> seen, Func<AssemblyCode.OpenMember, string, bool> counts)
        {
            var ways = new List<Way>();
            foreach (var m in of)
                foreach (var (parameter, given) in m.Types.Where(t => (m.Method || m.Settable || Fillable(t.Type, [])) && counts(m, t.Name)))
                    if (Weigh(m.Method ? parameter : m.Name, given, seen, peers, whole: Makes(m)) is { Count: > 0 } names) ways.Add(new(m.Method ? $"{m.Name}({parameter})" : m.Name, given, names));
            return (ways, seen);
        }
    }

    /// <summary>Whether what answers an interface is one of the large classes or holds one, by the shortest way through fields.</summary>
    private string Back(string type, IReadOnlySet<string> owners, AssemblyCode.Flow flow)
    {
        var (seen, todo) = (new HashSet<string>(), new Queue<(string Name, string Way)>());
        foreach (var name in Named(type)) Ask(name, "");
        while (todo.TryDequeue(out var at))
        {
            var way = at.Way.Length == 0 ? at.Name : $"{at.Way}, {at.Name}";
            if (owners.Contains(at.Name)) return $" (leads back to {AssemblyCode.Readable(at.Name)}{(at.Way.Length == 0 ? "" : $" through {AssemblyCode.Readable(at.Way)}")})";
            foreach (var name in _all.SelectMany(c => c.FieldTypes(at.Name)).SelectMany(Named)) Ask(name, way);
        }
        return "";

        // An interface stands for all that answer it.
        void Ask(string name, string way) { foreach (var one in flow.AllBelow(name).Prepend(name)) if (seen.Add(one)) todo.Enqueue((one, way)); }
        IEnumerable<string> Named(string text) => Parts(AssemblyCode.Bare(text)) is var (name, parts) ? parts.SelectMany(Named).Prepend(name) : [];
    }
}
