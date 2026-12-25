using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;

namespace Arcanum.IlCompare;

/// <summary>One use of a member of a class by code of the same class.</summary>
internal sealed record Use(string FromFile, int FromLine, string FromMember, string Member, bool Write, bool Static, MethodDefinitionHandle Method);

/// <summary>What the port report asks: which members a class uses of itself and where they stand, and what a class can reach through what it is given.</summary>
internal sealed partial class AssemblyCode
{
    public MethodDefinitionHandle? Find(string placed) => (_byName ??= _md.MethodDefinitions.GroupBy(PlacedName).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal)).TryGetValue(placed, out var found) ? found : null;
    private Dictionary<string, MethodDefinitionHandle>? _byName;

    public string NameOf(MethodDefinitionHandle handle) => S(_md.GetMethodDefinition(handle).Name);

    public IReadOnlyList<MethodDefinitionHandle> Answers(MethodDefinitionHandle handle) => [.. Runs()[handle]];

    /// <summary>The named type a type is written in, and itself when it is not nested.</summary>
    private TypeDefinitionHandle Outermost(TypeDefinitionHandle type)
    {
        while (_md.GetTypeDefinition(type).GetDeclaringType() is { IsNil: false } outer) type = outer;
        return type;
    }

    /// <summary>The file and the first line of a method, or null for one that the compiler wrote.</summary>
    public (string File, int Line)? Place(MethodDefinitionHandle handle) =>
        _pdb.GetMethodDebugInformation(handle.ToDebugInformationHandle()).GetSequencePoints().Where(p => !p.IsHidden).Select(p => (_pdb.GetString(_pdb.GetDocument(p.Document).Name), p.StartLine)).Cast<(string, int)?>().FirstOrDefault();

    /// <summary>The methods and fields a class declares itself, without what the compiler numbers.</summary>
    public (IReadOnlyList<(string Name, MethodDefinitionHandle Method)> Methods, IReadOnlyList<string> Fields) Declared(string type)
    {
        var handle = _typesByReflectionName[type];
        return ([.. _md.GetTypeDefinition(handle).GetMethods().Where(m => !GeneratedNames.IsNumberedMethod(NameOf(m))).Select(m => (MoveMap.Property(NameOf(m)).Name, m))],
            [.. _md.GetTypeDefinition(handle).GetFields().Select(f => S(_md.GetFieldDefinition(f).Name)).Where(n => n[0] != '<')]);
    }

    /// <summary>Every use of a member of the class in the class, its closures and its nested types.</summary>
    public IEnumerable<Use> UsesInside(string type)
    {
        var owner = _typesByReflectionName[type];
        foreach (var handle in _md.MethodDefinitions)
        {
            var method = _md.GetMethodDefinition(handle);
            if (method.RelativeVirtualAddress == 0 || Outermost(method.GetDeclaringType()) != owner || Place(handle) is not { } place) continue;
            foreach (var (_, op, operand) in Decode(handle).Il)
            {
                if (operand is not EntityHandle to) continue;
                if (op.OperandType is OperandType.InlineField or OperandType.InlineTok && to.Kind is HandleKind.FieldDefinition or HandleKind.MemberReference && _names.OwnField(to) is { } field && _md.GetFieldDefinition(field).GetDeclaringType() == owner)
                    yield return new(place.File, place.Line, NameOf(handle), MoveMap.Property(S(_md.GetFieldDefinition(field).Name)).Name, op == OpCodes.Stfld || op == OpCodes.Stsfld, false, default);
                else if (op.OperandType == OperandType.InlineMethod && _names.OwnMethod(to) is { } called && _md.GetMethodDefinition(called).GetDeclaringType() == owner && !GeneratedNames.IsNumberedMethod(NameOf(called)))
                    yield return new(place.File, place.Line, NameOf(handle), MoveMap.Property(NameOf(called)).Name, NameOf(called).StartsWith("set_", StringComparison.Ordinal), (_md.GetMethodDefinition(called).Attributes & MethodAttributes.Static) != 0, called);
            }
        }
    }

    public bool HasType(string type) => _typesByReflectionName.ContainsKey(type);

    /// <summary>What a type is for the port report.</summary>
    public enum Shape { Data, Delegate, Port, Record, Class }

    /// <summary>The kind of a type of this assembly, by its name in the texts.</summary>
    public Shape? ShapeOf(string name)
    {
        if (!(_shapes ??= _md.TypeDefinitions.GroupBy(_names.Definition).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal)).TryGetValue(name, out var handle)) return null;
        var type = _md.GetTypeDefinition(handle);
        if ((type.Attributes & TypeAttributes.Interface) != 0) return Shape.Port;
        var parent = type.BaseType.IsNil ? "" : _names.Type(type.BaseType);
        if (parent.EndsWith("System.MulticastDelegate", StringComparison.Ordinal)) return Shape.Delegate;
        if (parent.EndsWith("System.Enum", StringComparison.Ordinal)) return Shape.Data;
        return parent.EndsWith("System.ValueType", StringComparison.Ordinal) || type.GetMethods().Any(m => NameOf(m) == "<Clone>$") ? Shape.Record : Shape.Class;
    }
    private Dictionary<string, TypeDefinitionHandle>? _shapes;

    /// <summary>The members of a type that others can use, each with the types that it hands in or out: a method with its parameters and result, a property, a field, an event.</summary>
    /// <param name="given">For what a class is given: with its constructors, and without static methods, which hold nothing.</param>
    public IEnumerable<(string Name, bool Settable, bool Method, IReadOnlyList<(string Name, string Type)> Types)> Open(string name, bool given)
    {
        ShapeOf(name);
        if (!_shapes!.TryGetValue(name, out var handle)) yield break;
        var type = _md.GetTypeDefinition(handle);
        static bool Closed(MethodAttributes a) => (a & MethodAttributes.MemberAccessMask) is MethodAttributes.Private or MethodAttributes.PrivateScope;
        foreach (var h in type.GetProperties())
        {
            var (property, accessors) = (_md.GetPropertyDefinition(h), _md.GetPropertyDefinition(h).GetAccessors());
            bool Can(MethodDefinitionHandle m) => !m.IsNil && !Closed(_md.GetMethodDefinition(m).Attributes);
            if ((Can(accessors.Getter) || Can(accessors.Setter)) && S(property.Name) != "EqualityContract") yield return (S(property.Name), Can(accessors.Setter), false, [(S(property.Name), property.DecodeSignature(_names, null).ReturnType)]);
        }
        foreach (var h in type.GetFields())
            if (_md.GetFieldDefinition(h) is var field && (field.Attributes & FieldAttributes.FieldAccessMask) is not (FieldAttributes.Private or FieldAttributes.PrivateScope))
                yield return (S(field.Name), (field.Attributes & (FieldAttributes.InitOnly | FieldAttributes.Literal)) == 0, false, [(S(field.Name), field.DecodeSignature(_names, null))]);
        foreach (var h in type.GetEvents())
            if (_md.GetEventDefinition(h) is var @event && !Closed(_md.GetMethodDefinition(@event.GetAccessors().Adder).Attributes)) yield return (S(@event.Name), true, false, [(S(@event.Name), _names.Type(@event.Type))]);
        foreach (var h in type.GetMethods())
        {
            var method = _md.GetMethodDefinition(h);
            var special = S(method.Name) is ".ctor";
            if (Closed(method.Attributes) || _attributes[h].Any(a => _names.Member(_md.GetCustomAttribute(a).Constructor).Contains("CompilerGeneratedAttribute", StringComparison.Ordinal)) || (method.Attributes & MethodAttributes.SpecialName) != 0 && !(special && given)) continue;
            var signature = method.DecodeSignature(_names, null);
            if (given && !signature.Header.IsInstance) continue;
            var names = method.GetParameters().Select(_md.GetParameter).Where(p => p.SequenceNumber > 0).ToDictionary(p => p.SequenceNumber, p => S(p.Name));
            yield return (special ? "constructor" : S(method.Name), false, true, [.. signature.ParameterTypes.Select((p, i) => (names.GetValueOrDefault(i + 1, $"parameter {i + 1}"), p))]);
        }
        foreach (var h in type.GetInterfaceImplementations().Select(i => _md.GetInterfaceImplementation(i).Interface).Where(_ => (type.Attributes & TypeAttributes.Interface) != 0))
            yield return ("", false, false, [("", _names.Type(h))]);
    }
}
