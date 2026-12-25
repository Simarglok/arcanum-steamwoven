namespace Arcanum.IlCompare;

/// <summary>What two builds of one assembly do not share: differences, and the named ones a move of code may cause.</summary>
internal sealed record Report(IReadOnlyList<string> Differences, IReadOnlyList<string> Tolerated, int Members, int Methods);

internal static class Comparison
{
    public static Report Compare(AssemblyCode before, AssemblyCode after)
    {
        var (differences, tolerated) = (new List<string>(), new List<string>());
        var (left, right) = (ByKey(before), ByKey(after));
        var gone = left.Keys.Except(right.Keys).Concat(right.Keys.Except(left.Keys)).Where(k => k.EndsWith(" (type)", StringComparison.Ordinal)).Select(k => k[..^" (type)".Length]).ToArray();
        foreach (var key in left.Keys.Union(right.Keys).Order(StringComparer.Ordinal))
        {
            var (l, r) = (left.GetValueOrDefault(key), right.GetValueOrDefault(key));
            if (l is null || r is null)
            {
                // A type that is missing as a whole is one line, not one for each member.
                if (!gone.Any(t => key.StartsWith($"{t}.", StringComparison.Ordinal) || key.StartsWith($"{t}/", StringComparison.Ordinal)))
                    differences.Add($"only in {(l is null ? "head" : "base")}: {key}");
                continue;
            }
            if (l.Select(m => m.Text).SequenceEqual(r.Select(m => m.Text), StringComparer.Ordinal)) continue;
            var (order, detail) = l.Length == 1 && r.Length == 1 ? Reordered(before, l[0], after, r[0]) : (null, null);
            if (order is not null) tolerated.Add($"{order}: {key}");
            else differences.Add($"changed: {key}{detail ?? FirstDifference(string.Join('\n', l.Select(m => m.Text)), string.Join('\n', r.Select(m => m.Text)))}");
        }
        var (orderBefore, orderAfter) = (before.MemberOrder(), after.MemberOrder());
        foreach (var (type, order) in orderBefore)
            if (orderAfter.TryGetValue(type, out var other) && order != other && order.Split(' ').Order(StringComparer.Ordinal).SequenceEqual(other.Split(' ').Order(StringComparer.Ordinal)))
                tolerated.Add($"properties and public fields declared in another order (only reflection sees it, such as a JSON writer): {type}");
        return new(differences, tolerated, Math.Max(before.Members.Count, after.Members.Count), Math.Max(before.Methods, after.Methods));
    }

    /// <summary>Two types may share a key (file-local types of one name): their members are compared as a set.</summary>
    private static Dictionary<string, Member[]> ByKey(AssemblyCode code) =>
        code.Members.GroupBy(m => m.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.OrderBy(m => m.Text, StringComparer.Ordinal).ToArray(), StringComparer.Ordinal);

    /// <summary>
    /// Whether two texts of a method are the same statements in an order that moving code between files may change. The compiler runs the
    /// field initialisers of a partial class file by file. So two initialisers may swap when they do not stand in one file on both sides
    /// and neither sets a static field that the other one reads or sets. Returns the name of the tolerated order, or what is different where that is known better.
    /// </summary>
    private static (string? Order, string? Detail) Reordered(AssemblyCode before, Member left, AssemblyCode after, Member right)
    {
        if (left.Method.IsNil || Head(left.Text) != Head(right.Text) || before.Split(left.Method) is not { } l || after.Split(right.Method) is not { } r) return default;
        var places = r.Statements.Select((s, i) => (s.Text, i)).GroupBy(p => p.Text, StringComparer.Ordinal).ToDictionary(g => g.Key, g => new Queue<int>(g.Select(p => p.i)), StringComparer.Ordinal);
        var place = l.Statements.Select(s => places.TryGetValue(s.Text, out var queue) && queue.TryDequeue(out var at) ? at : -1).ToArray();
        var added = places.Values.SelectMany(q => q).Order().Select(i => r.Statements[i].Text).ToArray();
        if (Array.IndexOf(place, -1) is var lost && (lost >= 0 || added.Length > 0))
        {
            var (none, gone) = ("(no such statement)", lost < 0 ? [] : l.Statements[lost].Text.Split('\n'));
            return (null, $" (statements of {place.Length} and {r.Statements.Count})" + FirstDifference(lost < 0 ? none : l.Statements[lost].Text, added.MaxBy(a => a.Split('\n').Intersect(gone).Count()) ?? none));
        }
        if (l.Tail != r.Tail) return (null, FirstDifference(l.Tail, r.Tail));
        if (l.GodotTable && r.GodotTable) return ("Godot member table in another order", null);
        for (var i = 0; i < place.Length; i++)
            for (var j = i + 1; j < place.Length; j++)
            {
                if (place[i] < place[j]) continue;
                var (first, second) = (l.Statements[i], l.Statements[j]);
                if (first.File == second.File && r.Statements[place[i]].File == r.Statements[place[j]].File) return (null, Swap("one file", first, second));
                var (a, b) = (before.Effects(first), before.Effects(second));
                if (a.Writes.Overlaps(b.Reads) || a.Reads.Overlaps(b.Writes) || a.Writes.Overlaps(b.Writes)) return (null, Swap("different files, and one uses a static field the other one sets", first, second));
            }
        return ("initialisers of several files in another order", null);

        static string Swap(string where, Statement first, Statement second) => $" (initialisers in another order, of {where})\n    base first: {Target(first)}\n    head first: {Target(second)}";
        static string Target(Statement s) => s.Text.Split('\n').Last(line => line.StartsWith("stfld ", StringComparison.Ordinal) || line.StartsWith("stsfld ", StringComparison.Ordinal) || line == s.Text);
    }

    /// <summary>A method's text before its code: signature, attributes, parameters, and whether its locals start at zero.</summary>
    private static string Head(string text) => text.IndexOf("\nlocals ", StringComparison.Ordinal) is var at and >= 0 ? text[..at] + text.AsSpan(at).StartsWith("\nlocals init ") : text;

    private static string FirstDifference(string before, string after)
    {
        var (l, r) = (before.TrimStart('\n').Split('\n'), after.TrimStart('\n').Split('\n'));
        var at = 0;
        while (at < l.Length && at < r.Length && l[at] == r[at]) at++;
        static string Line(string[] lines, int at) => at >= lines.Length ? "(end)" : lines[at].Length > 200 ? $"{lines[at][..200]}..." : lines[at];
        return $"\n    base: {Line(l, at)}\n    head: {Line(r, at)}";
    }
}
