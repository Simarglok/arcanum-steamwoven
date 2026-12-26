using System.Text.RegularExpressions;

namespace Arcanum.IlCompare;

/// <summary>What two builds of one assembly do not share: differences, and the named ones a move of code may cause.</summary>
internal sealed record Report(IReadOnlyList<string> Differences, IReadOnlyList<string> Tolerated, int Members, int Methods, string Pins);

internal static partial class Comparison
{
    public static Report Compare(AssemblyCode before, AssemblyCode after, MoveMap? map = null, PinRoots? roots = null)
    {
        map ??= new MoveMap([]);
        var (differences, tolerated) = (new List<string>(), new List<string>());
        var (left, right) = (ByKey(before), ByKey(after));
        if (!map.IsEmpty) Moved(before, after, map, left, right, differences, tolerated);
        var again = 0;
        // Of a class that members moved to, what did not come from the old one is named member by member; the constructor of its cached lambdas is no code of its own.
        var gone = left.Keys.Except(right.Keys).Concat(right.Keys.Except(left.Keys)).Where(k => k.EndsWith(" (type)", StringComparison.Ordinal)).Select(k => k[..^" (type)".Length]).Where(t => !map.Targets.Contains(t)).ToArray();
        foreach (var key in right.Keys.Where(k => map.Targets.Any(t => k.StartsWith($"{t}/<>c..", StringComparison.Ordinal)) && !left.ContainsKey(k)).ToArray()) right.Remove(key);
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
            var (one, moved) = (l.Length == 1 && r.Length == 1, !map.IsEmpty && l.Concat(r).All(m => m.Write is not null));
            var (order, detail) = one ? Reordered(before, l[0], after, r[0]) : (null, null);
            if (order is not null) { tolerated.Add($"{order}: {key}"); continue; }
            string[] Texts(AssemblyCode code, Member[] members) => [.. members.Select(m => moved ? code.MovedText(m) : m.Text).Order(StringComparer.Ordinal)];
            var (a, b) = (Texts(before, l), Texts(after, r));
            if (moved && a.SequenceEqual(b, StringComparer.Ordinal)) again++;
            else if (moved && one && key.Contains("..c", StringComparison.Ordinal) && Initialisers(before, l[0], after, r[0], map, differences, tolerated)) { }
            else differences.Add($"changed: {key}{(moved ? null : detail) ?? FirstDifference(string.Join('\n', a), string.Join('\n', b))}");
        }
        if (again > 0) tolerated.Add($"the same but for reaching a moved member through what stands at its old place: {again} members");
        var (orderBefore, orderAfter) = (before.MemberOrder(), after.MemberOrder());
        foreach (var (type, order) in orderBefore)
            if (orderAfter.TryGetValue(type, out var other) && order != other && order.Split(' ').Order(StringComparer.Ordinal).SequenceEqual(other.Split(' ').Order(StringComparer.Ordinal)))
                tolerated.Add($"properties and public fields declared in another order (only reflection sees it, such as a JSON writer): {type}");
        var pins = Pins.Compare(before, after, roots ?? PinRoots.None);
        return new([.. differences, .. pins.Differences], tolerated, Math.Max(before.Members.Count, after.Members.Count), Math.Max(before.Methods, after.Methods), pins.Summary);
    }

    /// <summary>
    /// Takes the members the map names out of both sides: each must be the same code at its new place, and what still stands at the old place
    /// must do nothing but pass on to it. All that is left is compared as ever.
    /// </summary>
    private static void Moved(AssemblyCode before, AssemblyCode after, MoveMap map, Dictionary<string, Member[]> left, Dictionary<string, Member[]> right, List<string> differences, List<string> tolerated)
    {
        var (moves, paths) = (new Dictionary<string, (int Count, int Access)>(), new Dictionary<string, int>());
        foreach (var (key, members) in left.ToArray())
        {
            if (members is not [{ Name.Length: > 0, Write: not null } member]) continue;
            var tail = key[(member.Type.Length + 1 + member.Name.Length)..];
            if (map.Moved(member.Type, member.Name, tail) is not { } to) continue;
            left.Remove(key);
            var place = $"{to.Type}.{to.Name}{tail}";
            // The signature of the new place is the one of the old place after the move.
            var there = right.GetValueOrDefault(place)?.Single();
            if (there is null && tail.Length == 0 && right.GetValueOrDefault($"{place} (property)")?.Single() is { } property)
            {
                // A field that became a property: only a plain one is the same thing.
                var backing = right.GetValueOrDefault($"{to.Type}.<{to.Name}>k__BackingField")?.Single();
                foreach (var part in right.Keys.Where(k => k == $"{place} (property)" || k == $"{to.Type}.<{to.Name}>k__BackingField" || k.StartsWith($"{to.Type}.get_{to.Name}(", StringComparison.Ordinal) || k.StartsWith($"{to.Type}.set_{to.Name}(", StringComparison.Ordinal)).ToArray())
                {
                    if (right[part].Single() is { Method.IsNil: false } accessor && (after.ForwarderOf(accessor.Method) is not { Path: "this" or "" } plain || after.TypeAndName(plain.To) != (to.Type, $"<{to.Name}>k__BackingField")))
                        differences.Add($"moved, but not to a plain property: {key} -> {part}");
                    right.Remove(part);
                }
                if (backing is null || FieldKind(member) != FieldKind(backing, property)) differences.Add($"moved, but to a property of another kind: {key} -> {property.Key}{FirstDifference(FieldKind(member), backing is null ? "(no field)" : FieldKind(backing, property))}");
                Count(member.Type, to.Type, access: false);
            }
            else if (there is null) differences.Add($"moved, but not there: {key} -> {place}");
            else
            {
                right.Remove(place);
                var (a, b) = (before.MovedText(member, (member.Type, to.Type)).Replace($"<{member.Name}>", $"<{to.Name}>", StringComparison.Ordinal), after.MovedText(there, (to.Type, to.Type)));
                var same = Access().Replace(a, "", 1) == Access().Replace(b, "", 1);
                if (!same) differences.Add($"changed in its move: {key} -> {place}{FirstDifference(Access().Replace(a, "", 1), Access().Replace(b, "", 1))}");
                else Count(member.Type, to.Type, Access().Match(a).Value != Access().Match(b).Value);
            }
            foreach (var old in new[] { key }.Concat(tail.Length > 0 ? [] : right.Keys.Where(k => k == $"{key} (property)" || k.StartsWith($"{member.Type}.get_{member.Name}(", StringComparison.Ordinal) || k.StartsWith($"{member.Type}.set_{member.Name}(", StringComparison.Ordinal))).ToArray())
            {
                if (!right.Remove(old, out var rest) || (old.EndsWith(" (property)", StringComparison.Ordinal) || old.EndsWith(" (event)", StringComparison.Ordinal))) continue;
                if (rest.Single() is { Method.IsNil: false } still && after.IsForwarder(still.Method) && (old != key || Signature(member) == Signature(still)))
                {
                    var path = $"{member.Type} to {to.Type} through {after.ForwarderOf(still.Method)!.Path}";
                    paths[path] = paths.GetValueOrDefault(path) + 1;
                }
                else differences.Add($"moved, but what stands at the old place does more than pass on: {old}{(rest.Single().Method.IsNil ? "" : FirstDifference("only a call of the new place", rest.Single().Text[(rest.Single().Text.IndexOf("\nlocals ", StringComparison.Ordinal) + 1)..]))}");
            }
        }
        foreach (var (now, old) in map.Same)
        {
            // A property has a field of its own, which is readonly when nothing but the constructor sets it.
            Member? Field(string name) => MoveMap.Parts(name) is var (type, bare) ? after.Members.FirstOrDefault(m => m.Key == name || m.Key == $"{type}.<{bare}>k__BackingField") : null;
            if (Field(now) is not { } field) continue;
            // The new class takes the object once: when either field can be set again, the two may come to hold different ones.
            if (new[] { field, Field(old) }.Any(f => f?.Text.Split('\n')[0].Contains("InitOnly", StringComparison.Ordinal) != true))
                differences.Add($"not always the same: {now} stands for {old}, and one of them is not a readonly field");
            else tolerated.Add($"in moved code {now} stands for {old}: its constructor must be given that");
        }
        tolerated.AddRange(moves.Select(m => $"moved from {m.Key}: {m.Value.Count} members{(m.Value.Access > 0 ? $", {m.Value.Access} with another access (private, internal ...)" : "")}"));
        tolerated.AddRange(paths.Select(p => $"forwarders from {p.Key}: {p.Value} members"));

        void Count(string from, string to, bool access) => moves[$"{from} to {to}"] = moves.GetValueOrDefault($"{from} to {to}") is var n ? (n.Count + 1, n.Access + (access ? 1 : 0)) : default;
        // What a caller sees: the parameters with their defaults. The attributes went with the code.
        static string Signature(Member m) => string.Join('\n', m.Text.Split("\nlocals ")[0].Split('\n').Where(l => !l.StartsWith("attribute ", StringComparison.Ordinal)));
        // What a field is besides its access and `readonly`: static or not, its type, and the attributes that the compiler does not write itself.
        static string FieldKind(params Member[] parts) => string.Join('\n', new[] { $"{(Attributes().Match(parts[0].Text).Value.Contains("Static", StringComparison.Ordinal) ? "static " : "")}{Attributes().Replace(parts[0].Text.Split('\n')[0], "")}" }
            .Concat(parts.SelectMany(p => p.Text.Split('\n')).Where(l => l.StartsWith("attribute ", StringComparison.Ordinal) && !Written().IsMatch(l)).Distinct().Order(StringComparer.Ordinal)));
    }

    [GeneratedRegex(@"^(clause |[a-z.]+( (exit\+)?\d+)+$)")]
    private static partial Regex Place();

    [GeneratedRegex(@"\b(PrivateScope|Private|FamANDAssem|Assembly|Family|FamORAssem|Public)\b")]
    private static partial Regex Access();

    [GeneratedRegex("Nullable|CompilerGeneratedAttribute|DebuggerBrowsableAttribute")]
    private static partial Regex Written();

    /// <summary>The attributes a field's text begins with: words with a comma after them, and the last one.</summary>
    [GeneratedRegex(@"^(\w+, )*\w+ ")]
    private static partial Regex Attributes();

    /// <summary>
    /// A constructor whose class gave fields away: an initialiser that stands in the constructor of the new class is moved, and every other one that is gone or
    /// new is a line of its own. False when the rest differs too, or the initialisers that stayed are in another order.
    /// </summary>
    private static bool Initialisers(AssemblyCode before, Member left, AssemblyCode after, Member right, MoveMap map, List<string> differences, List<string> tolerated)
    {
        if (before.MovedSplit(left.Method) is not { } l || after.MovedSplit(right.Method) is not { } r || Head(before.MovedText(left)) != Head(after.MovedText(right))) return false;
        var (was, now) = (l.Statements.Select(s => s.Text).ToList(), r.Statements.Select(s => s.Text).ToList());
        foreach (var text in was.ToArray()) if (now.Remove(text)) was.Remove(text);
        if (!l.Statements.Select(s => s.Text).Where(t => !was.Contains(t)).SequenceEqual(r.Statements.Select(s => s.Text).Where(t => !now.Contains(t)))) return false;
        var elsewhere = after.Members.Where(m => !m.Method.IsNil && map.Targets.Contains(m.Type) && m.Name == right.Name)
            .SelectMany(m => after.MovedSplit(m.Method) is { } s ? s.Statements.Select(x => x.Text).Append(s.Tail).Select((text, at) => (m.Type, At: at, Text: text)) : []).ToList();
        var reached = new Dictionary<string, int>();
        foreach (var text in was)
            if (elsewhere.FindIndex(e => e.Text == text || e.Text.StartsWith($"{text}\n", StringComparison.Ordinal)) is var found and >= 0)
            {
                var (type, at, _) = elsewhere[found];
                elsewhere.RemoveAt(found);
                if (at < reached.GetValueOrDefault(type)) differences.Add($"changed: the initialisers that moved from {left.Key} to {type} stand there in another order\n    base last: {Target(text)}");
                else tolerated.Add($"an initialiser that moved with its field: {left.Key}: {Target(text)}");
                reached[type] = Math.Max(at, reached.GetValueOrDefault(type));
            }
            else differences.Add($"changed: {left.Key} no longer has the initialiser\n    base: {Target(text)}");
        if (l.Tail != r.Tail) differences.Add($"changed: {left.Key} after its initialisers{FirstDifference(l.Tail, r.Tail)}");
        differences.AddRange(now.Select(text => $"changed: {left.Key} has a new initialiser\n    head: {Target(text)}"));
        return true;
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

        static string Swap(string where, Statement first, Statement second) => $" (initialisers in another order, of {where})\n    base first: {Target(first.Text)}\n    head first: {Target(second.Text)}";
    }

    private static string Target(string statement) => statement.Split('\n').LastOrDefault(line => line.StartsWith("stfld ", StringComparison.Ordinal) || line.StartsWith("stsfld ", StringComparison.Ordinal) || line.StartsWith("write ", StringComparison.Ordinal), statement);

    /// <summary>A method's text before its code: signature, attributes, parameters, and whether its locals start at zero.</summary>
    private static string Head(string text) => text.IndexOf("\nlocals ", StringComparison.Ordinal) is var at and >= 0 ? text[..at] + text.AsSpan(at).StartsWith("\nlocals init ") : text;

    private static string FirstDifference(string before, string after)
    {
        var (l, r) = (before.TrimStart('\n').Split('\n'), after.TrimStart('\n').Split('\n'));
        var at = 0;
        // Where a jump or a clause goes moves with every line before its target: what moved it says more.
        static bool Code(string line) => !Place().IsMatch(line);
        var more = !l.Where(Code).SequenceEqual(r.Where(Code), StringComparer.Ordinal);
        while (at < l.Length && at < r.Length && (l[at] == r[at] || (more && !Code(l[at]) && !Code(r[at])))) at++;
        static string Line(string[] lines, int at) => at >= lines.Length ? "(end)" : lines[at].Length > 200 ? $"{lines[at][..200]}..." : lines[at];
        return $"\n    base: {Line(l, at)}\n    head: {Line(r, at)}";
    }
}
