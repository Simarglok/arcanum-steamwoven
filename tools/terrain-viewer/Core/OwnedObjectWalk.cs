using System.Diagnostics;
using System.Reflection;

namespace Arcanum.TerrainViewer.Core;

/// <summary>One reference to an object that was looked for: the way to it from the root, and its type.</summary>
public sealed record HeldObject(string Path, object Value);

/// <summary>What a walk found (<see cref="OwnedObjectWalk.MaxHeld"/> at most, the shortest way first), and what it cost.</summary>
public sealed record OwnedObjectReport(IReadOnlyList<HeldObject> Held, int Objects, double Milliseconds)
{
    public string Paths => Held.Count == 0 ? "none" : string.Join(',', Held.Select(held => $"{held.Path}:{held.Value.GetType().Name}")) + (Held.Count == OwnedObjectWalk.MaxHeld ? ",(more not looked for)" : "");
}

/// <summary>
/// Finds who holds an object: walks from a root through every object of the project it owns, at any depth, by the instance fields of the objects
/// (a base class's included), the elements of arrays and of the runtime's collections, tuples, lazies and tasks, and the targets of delegates
/// (what a lambda captured lies there). So a guard against a held map still sees its field when the field moves into another class.
/// It reads fields only and runs no code of the objects. An object met twice is looked into once, under the first way to it.
/// A value in a weak table (ConditionalWeakTable) lives as long as its key: it is looked into when the walk has looked into the key.
/// <para>Not looked into: static fields; objects of Godot and of the runtime outside those listed (a Godot node's children, signals and
/// metadata, a Godot collection, a Callable, a CancellationToken's registrations, a timer, a thread, an execution context); weak references, which
/// hold nothing; and a type no field of which can lead to what is looked for, by its declared types.</para>
/// </summary>
public sealed class OwnedObjectWalk
{
    public const int MaxHeld = 500;
    private const BindingFlags Declared = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
    private static readonly string[] RuntimeNamespaces = ["System.Collections", "System.Linq", "System.Threading.Tasks", "System.Runtime.CompilerServices"];

    private readonly Func<Assembly, bool> _project;
    private readonly Type[] _wanted;
    private readonly Dictionary<Type, FieldInfo[]> _fields = [];
    private readonly Dictionary<Type, bool> _leads = [];

    /// <param name="project">Whether an assembly is the project's own.</param>
    /// <param name="wanted">The types of the objects looked for.</param>
    /// <remarks><see cref="Allowed"/> names the fields that may hold them.</remarks>
    public OwnedObjectWalk(Func<Assembly, bool> project, params Type[] wanted) => (_project, _wanted) = (project, wanted);

    /// <summary>The fields (their class and name) that may hold what is looked for by design; they are not read.</summary>
    public IReadOnlySet<(Type Owner, string Field)> Allowed { get; init; } = new HashSet<(Type, string)>();

    private readonly record struct Node(object Value, int Parent, FieldInfo? Field, int Index);

    /// <summary>Every reference to an object of the wanted types that <paramref name="counts"/> (all when null). A found object is not looked into.</summary>
    public OwnedObjectReport Find(object root, Func<object, bool>? counts = null)
    {
        var started = Stopwatch.GetTimestamp();
        var held = new List<HeldObject>(); var visited = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var nodes = new List<Node> { new(root, -1, null, -1) };
        visited.Add(root);
        var weak = new List<(object Key, object? Value, int At)>();
        for (var at = 0; held.Count < MaxHeld; at++)
        {
            while (at == nodes.Count && weak.FindIndex(pair => visited.Contains(pair.Key)) is >= 0 and var next)
            {
                Meet(weak[next].Value, new(null!, weak[next].At, null, 0)); weak.RemoveAt(next);
            }
            if (at == nodes.Count) break;
            var value = nodes[at].Value;
            if (value is Array array)
            {
                var index = 0;
                foreach (var element in array) Meet(element, new(null!, at, null, index++));
            }
            else if (value is MulticastDelegate handler)
            {
                var calls = handler.HasSingleTarget ? [handler] : handler.GetInvocationList();
                for (var i = 0; i < calls.Length; i++) Meet(calls[i].Target, new(null!, at, null, i));
            }
            else if (IsWeakTable(value.GetType()))
            {
                foreach (var pair in (System.Collections.IEnumerable)value) weak.Add((pair.GetType().GetProperty("Key")!.GetValue(pair)!, pair.GetType().GetProperty("Value")!.GetValue(pair), at));
            }
            else foreach (var field in LeadingFields(value.GetType())) Meet(field.GetValue(value), new(null!, at, field, -1));
        }
        return new(held, nodes.Count, Stopwatch.GetElapsedTime(started).TotalMilliseconds);

        void Meet(object? value, Node way)
        {
            if (value is null || held.Count >= MaxHeld) return;
            var type = value.GetType();
            if (IsWanted(type) && (counts is null || counts(value))) { held.Add(new(Path(nodes, way), value)); return; }
            if (!Leads(type) || !type.IsValueType && !visited.Add(value)) return;
            nodes.Add(way with { Value = value });
        }
    }

    private static string Path(List<Node> nodes, Node last)
    {
        var steps = new List<string>();
        for (var node = last; ; node = nodes[node.Parent])
        {
            if (node.Parent < 0) break;
            var owner = nodes[node.Parent].Value;
            steps.Add(node.Field is { } field ? "." + Name(field) : owner is Delegate ? ".Target" : $"[{node.Index}]");
        }
        steps.Reverse();
        return string.Concat(steps).TrimStart('.');
    }

    // <Area>k__BackingField is the property Area.
    private static string Name(FieldInfo field) => field.Name[0] == '<' && field.Name.IndexOf('>') is > 1 and var end ? field.Name[1..end] : field.Name;

    private static bool IsWeakTable(Type type) => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(System.Runtime.CompilerServices.ConditionalWeakTable<,>);

    private bool IsWanted(Type type) => _wanted.Any(wanted => wanted.IsAssignableFrom(type));

    private bool LooksInto(Type type) => _project(type.Assembly)
        || type.Namespace is { } space && (RuntimeNamespaces.Any(name => space == name || space.StartsWith(name + ".", StringComparison.Ordinal))
            || space == "System" && (type.Name.StartsWith("ValueTuple`", StringComparison.Ordinal) || type.Name.StartsWith("Tuple`", StringComparison.Ordinal)
                || type.Name is "Nullable`1" or "Lazy`1" or "Memory`1" or "ReadOnlyMemory`1" or "ArraySegment`1"));

    // The fields of an object of exactly this type that may lead to a wanted object.
    private FieldInfo[] LeadingFields(Type type)
    {
        if (!_fields.TryGetValue(type, out var fields)) _fields[type] = fields = [.. Fields(type).Where(field => MayLead(field.FieldType))];
        return fields;
    }

    private IEnumerable<FieldInfo> Fields(Type type)
    {
        for (var level = type; level is not null; level = level.BaseType)
            if (LooksInto(level))
                foreach (var field in level.GetFields(Declared))
                    if (!Allowed.Contains((level, field.Name))) yield return field;
    }

    // Whether an object of exactly this type may lead to a wanted one.
    private bool Leads(Type type) => type.IsArray ? MayLead(type.GetElementType()!) : typeof(Delegate).IsAssignableFrom(type) || LeadingFields(type).Length > 0;

    // Whether a field of this declared type may hold a wanted object or lead to one. A type another can derive from may hold anything.
    private bool MayLead(Type declared)
    {
        if (_leads.TryGetValue(declared, out var known)) return known;
        var seen = new HashSet<Type> { declared }; var open = new Queue<Type>([declared]);
        while (open.TryDequeue(out var type))
        {
            if (type.IsPointer || type.IsFunctionPointer || type.IsByRefLike) continue;
            if (!type.IsValueType && !type.IsSealed || IsWanted(type) || typeof(Delegate).IsAssignableFrom(type) || _leads.GetValueOrDefault(type))
                return _leads[declared] = true;
            foreach (var next in type.IsArray ? [type.GetElementType()!] : type.IsPrimitive || type.IsEnum ? [] : Fields(type).Select(field => field.FieldType))
                if (seen.Add(next)) open.Enqueue(next);
        }
        foreach (var type in seen) _leads[type] = false;
        return false;
    }
}
