namespace Arcanum.IlCompare;

/// <summary>
/// Which types and members a change moved, one line each with tabs between the words (docs/workflow/il-compare.md#a-change-that-moves-members-to-another-class):
/// `type OLD NEW`, `member OLD NEW`, or `same OLD NEW` for a field of the new class that holds what a field of the old one holds.
/// A member is Namespace.Type.Name, all its overloads, or one of them as Namespace.Type.Name(Int32, String).
/// </summary>
internal sealed class MoveMap
{
    private readonly Dictionary<string, string> _types = [], _members = [], _same = [], _sameBack = [];

    public static MoveMap Read(string path) => new(File.ReadLines(path));

    public MoveMap(IEnumerable<string> lines)
    {
        foreach (var line in lines.Where(l => l.Trim().Length > 0 && l[0] != '#'))
        {
            var kinds = new Dictionary<string, Dictionary<string, string>> { ["type"] = _types, ["member"] = _members, ["same"] = _same };
            if (line.TrimEnd().Split('\t') is not [var kind, var old, var now] || !kinds.TryGetValue(kind, out var map)) throw new InvalidDataException($"move map: a line is not type|member|same<tab>OLD<tab>NEW: {line}");
            if (old == now || map.ContainsKey(old) || (map != _same && (map.ContainsValue(now) || _same.ContainsKey(old)))) throw new InvalidDataException($"move map: {old} or {now} stands there twice");
            map[old] = now;
        }
        foreach (var (old, now) in _same)
            if (!_sameBack.TryAdd(now, old)) throw new InvalidDataException($"move map: {now} stands there twice");
    }

    public bool IsEmpty => _types.Count + _members.Count + _same.Count == 0;
    /// <summary>The classes that members moved to.</summary>
    public IReadOnlySet<string> Targets => _targets ??= [.. _members.Values.Select(n => Parts(n).Type)];
    private HashSet<string>? _targets;
    /// <summary>Moved members (their new names) that were fields, and the type of each: reading one through a property of the new class is the same read.</summary>
    public Dictionary<string, string> Fields { get; } = new(StringComparer.Ordinal);
    /// <summary>The structs of this repository, and whether each is readonly.</summary>
    public Dictionary<string, bool> Structs { get; } = new(StringComparer.Ordinal);
    /// <summary>What stayed at the old place in the head: a method that only calls its moved self, by its whole name; and the member it reaches.</summary>
    public Dictionary<string, (string Type, string Name)> Forwarders { get; } = new(StringComparer.Ordinal);

    /// <summary>The fields of new classes and the old fields they stand for.</summary>
    public IReadOnlyDictionary<string, string> Same => _sameBack;

    public string Type(string name) => _types.GetValueOrDefault(name, name);

    /// <summary>The new place of a base member, or null. An accessor or a backing field goes with its property or event.</summary>
    public (string Type, string Name)? Moved(string type, string name, string signature = "") => Find(_members, type, name, signature);

    /// <summary>The old field that a field of a new class stands for.</summary>
    public (string Type, string Name)? Stands(string type, string name) => Find(_sameBack, type, name, "");

    /// <summary>Every line must name something: a stale map would call a difference explained.</summary>
    public void Check(IReadOnlySet<string> before, IReadOnlySet<string> after)
    {
        if (_types.Keys.Concat(_members.Keys).Concat(_same.Keys).FirstOrDefault(n => !before.Contains(n)) is { } old) throw new InvalidDataException($"move map: {old} is not in the base");
        if ((_same.Keys.FirstOrDefault(n => !before.Contains($"field {n}")) ?? _same.Values.FirstOrDefault(n => after.Contains(n) && !after.Contains($"field {n}"))) is { } other) throw new InvalidDataException($"move map: {other} is no field, and only a field can stand for another");
        if (_same.Values.Concat(_types.Values).FirstOrDefault(n => !after.Contains(n)) is { } now) throw new InvalidDataException($"move map: {now} is not in the head");
        if (_members.Values.Concat(_types.Values).FirstOrDefault(before.Contains) is { } taken) throw new InvalidDataException($"move map: {taken} is already in the base");
    }

    private (string Type, string Name)? Find(Dictionary<string, string> map, string type, string name, string signature)
    {
        if (map.Count == 0) return null;
        var (prefix, bare, suffix) = Property(name);
        var at = signature.LastIndexOf(") : ", StringComparison.Ordinal);
        var overload = at < 0 ? "" : $"{type}.{bare}{signature[..(at + 1)]}";
        if (!map.TryGetValue(overload, out var now) && !map.TryGetValue($"{type}.{bare}", out now)) return null;
        var (newType, newName) = Parts(now);
        return (newType, $"{prefix}{newName}{suffix}");
    }

    public static (string Type, string Name) Parts(string member) => member.Split('(')[0].LastIndexOf('.') is var at and > 0 ? (member[..at], member[(at + 1)..]) : throw new InvalidDataException($"move map: {member} is not Type.Name");

    /// <summary>An accessor or a backing field as the name of its property and what stands around it.</summary>
    public static (string Prefix, string Name, string Suffix) Property(string name)
    {
        foreach (var prefix in new[] { "get_", "set_", "add_", "remove_" })
            if (name.StartsWith(prefix, StringComparison.Ordinal)) return (prefix, name[prefix.Length..], "");
        const string backing = ">k__BackingField";
        return name[0] == '<' && name.EndsWith(backing, StringComparison.Ordinal) ? ("<", name[1..^backing.Length], backing) : ("", name, "");
    }
}
