using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Text.RegularExpressions;

namespace Arcanum.IlCompare;

/// <summary>One use of a member of a class by code of the same class.</summary>
/// <param name="Building">The class's own constructor uses it.</param>
internal sealed record Use(string FromFile, int FromLine, bool Building, string Member, bool Write, bool Static, MethodDefinitionHandle Method);

/// <summary>What the port report asks: which members a class uses of itself and where they stand, and what a class can reach through what it is given.</summary>
internal sealed partial class AssemblyCode
{
    public MethodDefinitionHandle? Find(string placed) => (_byName ??= _md.MethodDefinitions.GroupBy(PlacedName).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal)).TryGetValue(placed, out var found) ? found : null;
    private Dictionary<string, MethodDefinitionHandle>? _byName;

    public string NameOf(MethodDefinitionHandle handle) => S(_md.GetMethodDefinition(handle).Name);

    public IReadOnlyList<string> ParametersOf(MethodDefinitionHandle handle) => _md.GetMethodDefinition(handle).DecodeSignature(_names, null).ParameterTypes;

    /// <summary>The named type a type is written in, and itself when it is not nested.</summary>
    private TypeDefinitionHandle Outermost(TypeDefinitionHandle type)
    {
        while (_md.GetTypeDefinition(type).GetDeclaringType() is { IsNil: false } outer) type = outer;
        return type;
    }

    /// <summary>The file and the first line of a method, or null for one that the compiler wrote.</summary>
    public (string File, int Line)? Place(MethodDefinitionHandle handle) =>
        StateMachine(handle) is { } moves ? Place(moves) : _pdb.GetMethodDebugInformation(handle.ToDebugInformationHandle()).GetSequencePoints().Where(p => !p.IsHidden).Select(p => (_pdb.GetString(_pdb.GetDocument(p.Document).Name), p.StartLine)).Cast<(string, int)?>().FirstOrDefault();

    /// <summary>The methods and fields a class declares itself, without what the compiler numbers.</summary>
    public (IReadOnlyList<(string Name, MethodDefinitionHandle Method)> Methods, IReadOnlyList<string> Fields) Declared(string type)
    {
        var handle = _typesByReflectionName[type];
        return ([.. _md.GetTypeDefinition(handle).GetMethods().Where(m => !GeneratedNames.IsNumberedMethod(NameOf(m))).Select(m => (MoveMap.Property(NameOf(m)).Name, m))],
            [.. _md.GetTypeDefinition(handle).GetFields().Select(f => S(_md.GetFieldDefinition(f).Name)).Where(n => n[0] != '<')]);
    }

    /// <summary>The methods of a class and its nested types, without lambdas and local functions.</summary>
    public IReadOnlyList<MethodDefinitionHandle> MethodsIn(string type) => _typesByReflectionName[type] is var owner
        ? [.. _md.MethodDefinitions.Where(m => _md.GetMethodDefinition(m) is { RelativeVirtualAddress: not 0 } d && Outermost(d.GetDeclaringType()) == owner && !IsNumbered(m) && !Shared(d.GetDeclaringType()))] : [];

    public bool IsConstructorOf(MethodDefinitionHandle method, string type) => NameOf(method) is ".ctor" or ".cctor" && _md.GetMethodDefinition(method).GetDeclaringType() == _typesByReflectionName[type];

    private bool IsStruct(TypeDefinition type) => !type.BaseType.IsNil && _names.Type(type.BaseType).EndsWith("System.ValueType", StringComparison.Ordinal);

    /// <summary>Every use of a member of the class in the class, its closures and its nested types.</summary>
    public IEnumerable<Use> UsesInside(string type)
    {
        var owner = _typesByReflectionName[type];
        foreach (var handle in _md.MethodDefinitions)
        {
            var method = _md.GetMethodDefinition(handle);
            if (method.RelativeVirtualAddress == 0 || Outermost(method.GetDeclaringType()) != owner || Place(handle) is not { } place) continue;
            var building = IsConstructorOf(handle, type);
            foreach (var (_, op, operand) in Decode(handle).Il)
            {
                if (operand is not EntityHandle to) continue;
                if (op.OperandType is OperandType.InlineField or OperandType.InlineTok && to.Kind is HandleKind.FieldDefinition or HandleKind.MemberReference && _names.OwnField(to) is { } field && _md.GetFieldDefinition(field).GetDeclaringType() == owner)
                    yield return new(place.File, place.Line, building, MoveMap.Property(S(_md.GetFieldDefinition(field).Name)).Name, op == OpCodes.Stfld || op == OpCodes.Stsfld, false, default);
                else if (op.OperandType == OperandType.InlineMethod && _names.OwnMethod(to) is { } called && _md.GetMethodDefinition(called).GetDeclaringType() == owner && !GeneratedNames.IsNumberedMethod(NameOf(called)))
                    yield return new(place.File, place.Line, building, MoveMap.Property(NameOf(called)).Name, NameOf(called).StartsWith("set_", StringComparison.Ordinal), (_md.GetMethodDefinition(called).Attributes & MethodAttributes.Static) != 0, called);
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
        if ((type.Attributes & (TypeAttributes.Abstract | TypeAttributes.Sealed)) == TypeAttributes.Abstract && type.GetMethods().Any(m => (_md.GetMethodDefinition(m).Attributes & MethodAttributes.Abstract) != 0 && S(_md.GetMethodDefinition(m).Name) != "<Clone>$")) return Shape.Port;
        return IsStruct(type) || type.GetMethods().Any(m => NameOf(m) == "<Clone>$") ? Shape.Record : Shape.Class;
    }
    private Dictionary<string, TypeDefinitionHandle>? _shapes;

    /// <summary>The class of this repository a type of this assembly is derived from.</summary>
    public string? BaseOf(string name) => ShapeOf(name) is not null && _md.GetTypeDefinition(_shapes![name]).BaseType is { IsNil: false } up && Flow.NameOnly(_names.Type(up)) is var parent && parent[0] != '[' ? parent : null;

    /// <summary>The types of what an object of a type of this assembly holds.</summary>
    public IReadOnlyList<string> FieldTypes(string name) => ShapeOf(name) is null ? [] : [.. _md.GetTypeDefinition(_shapes![name]).GetFields().Select(_md.GetFieldDefinition).Where(f => (f.Attributes & FieldAttributes.Static) == 0).Select(f => f.DecodeSignature(_names, null)), .. BaseOf(name) is { } up ? FieldTypes(up) : []];

    /// <summary>A member of a type that others can use.</summary>
    /// <param name="Types">The types that it hands in: those of its parameters, or its own.</param>
    /// <param name="Back">The types that a method hands out.</param>
    /// <param name="Hidden">A field that nobody else can use, which a record or struct brings along.</param>
    /// <param name="At">The method, to ask what it keeps of its parameters.</param>
    internal sealed record OpenMember(string Name, bool Settable, bool Method, IReadOnlyList<(string Name, string Type)> Types, IReadOnlyList<string> Back, bool Hidden = false, Flow.Method? At = null);

    /// <summary>Before the name of a static method that makes an object of its class.</summary>
    internal const string Making = "static ";

    public string ParameterName(MethodDefinitionHandle method, int number) => _md.GetMethodDefinition(method).GetParameters().Select(_md.GetParameter).Where(p => p.SequenceNumber == number).Select(p => S(p.Name)).FirstOrDefault() ?? $"parameter {number}";

    /// <summary>The members of a type that others can use: its methods, properties, fields and events, and as one without a name each interface it extends.</summary>
    /// <param name="given">For what a class is given: with its constructors, and without static methods, which hold nothing.</param>
    /// <param name="opened">Private methods and fields that others use all the same: a planned cut would have to open them.</param>
    public IEnumerable<OpenMember> Open(string name, bool given, (IReadOnlySet<MethodDefinitionHandle> Methods, IReadOnlySet<string> Fields)? opened = null)
    {
        ShapeOf(name);
        if (!_shapes!.TryGetValue(name, out var handle)) yield break;
        var type = _md.GetTypeDefinition(handle);
        // What implements a member of an interface for that interface alone is private, but others can use it.
        bool Closed(MethodDefinitionHandle h) => opened?.Methods.Contains(h) != true && _md.GetMethodDefinition(h) is var m && (m.Attributes & MethodAttributes.MemberAccessMask) is MethodAttributes.Private or MethodAttributes.PrivateScope && S(m.Name).LastIndexOf('.') <= 0;
        // A constructor that only the class itself calls, when it has no other: the class is made by a method of its own.
        var closed = given && !type.GetMethods().Any(m => NameOf(m) == ".ctor" && !Closed(m));
        string[] Bounds(GenericParameterHandleCollection of, string sign, string text) => [.. of.Select(_md.GetGenericParameter).Where(p => Regex.IsMatch(text, $"(?<!!){sign}{p.Index}(?!\\d)")).SelectMany(p => p.GetConstraints()).Select(c => _names.Type(_md.GetGenericParameterConstraint(c).Type))];
        (string, string)[] Typed(string member, string text, GenericParameterHandleCollection own) => [(member, text), .. Bounds(type.GetGenericParameters(), "!", text).Concat(Bounds(own, "!!", text)).Select(b => (member, b))];
        var shown = new HashSet<string>();
        foreach (var h in type.GetProperties())
        {
            var (property, accessors) = (_md.GetPropertyDefinition(h), _md.GetPropertyDefinition(h).GetAccessors());
            bool Can(MethodDefinitionHandle m) => !m.IsNil && !Closed(m);
            if (!Can(accessors.Getter) && !Can(accessors.Setter) || S(property.Name) == "EqualityContract") continue;
            shown.Add(S(property.Name));
            yield return new(S(property.Name), Can(accessors.Setter), false, Typed(S(property.Name), property.DecodeSignature(_names, null).ReturnType, default), []);
        }
        foreach (var h in type.GetEvents())
            if (_md.GetEventDefinition(h) is var @event && !Closed(@event.GetAccessors().Adder) && shown.Add(S(@event.Name))) yield return new(S(@event.Name), true, false, [(S(@event.Name), _names.Type(@event.Type))], []);
        foreach (var h in type.GetFields())
        {
            var field = _md.GetFieldDefinition(h);
            var hidden = (field.Attributes & FieldAttributes.FieldAccessMask) is FieldAttributes.Private or FieldAttributes.PrivateScope && opened?.Fields.Contains(S(field.Name)) != true;
            if (hidden && (given || (field.Attributes & FieldAttributes.Static) != 0 || shown.Contains(MoveMap.Property(S(field.Name)).Name))) continue;
            yield return new(S(field.Name), (field.Attributes & (FieldAttributes.InitOnly | FieldAttributes.Literal)) == 0 && !hidden, false, Typed(S(field.Name), field.DecodeSignature(_names, null), default), [], hidden);
        }
        foreach (var h in type.GetMethods())
        {
            var method = _md.GetMethodDefinition(h);
            var special = S(method.Name) is ".ctor";
            if (Closed(h) && !(special && closed) || _attributes[h].Any(a => _names.Member(_md.GetCustomAttribute(a).Constructor).Contains("CompilerGeneratedAttribute", StringComparison.Ordinal)) || (method.Attributes & MethodAttributes.SpecialName) != 0 && !(special && given)) continue;
            var signature = method.DecodeSignature(_names, null);
            var makes = given && !signature.Header.IsInstance && signature.ReturnType.TrimEnd('&') is var made && (made == name || made.StartsWith($"{name}<", StringComparison.Ordinal));
            if (given && !signature.Header.IsInstance && !makes) continue;
            yield return new(special ? "constructor" : makes ? $"{Making}{S(method.Name)}" : S(method.Name), false, true, [.. signature.ParameterTypes.SelectMany((p, i) => Typed(ParameterName(h, i + 1), p, method.GetGenericParameters()))],
                [.. signature.ParameterTypes.Where(p => p.EndsWith('&')).Prepend(signature.ReturnType).SelectMany(p => Typed("", p, method.GetGenericParameters())).Select(p => p.Item2)], At: new(this, h));
        }
        foreach (var h in type.GetInterfaceImplementations().Select(i => _md.GetInterfaceImplementation(i).Interface).Where(_ => (type.Attributes & TypeAttributes.Interface) != 0))
            yield return new("", false, false, [("", _names.Type(h))], []);
    }
}
