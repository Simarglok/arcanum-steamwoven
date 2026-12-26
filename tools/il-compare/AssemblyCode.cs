using System.Collections.Immutable;
using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;

namespace Arcanum.IlCompare;

/// <summary>The static fields of its assembly that a piece of code reads and writes, and the methods of it that may run with it.</summary>
internal sealed record Touched(HashSet<FieldDefinitionHandle> Reads, HashSet<FieldDefinitionHandle> Writes, HashSet<MethodDefinitionHandle> Runs);

/// <summary>One statement of a constructor's initialisers or of a Godot member table: its text, its source file and what it touches.</summary>
internal sealed record Statement(string Text, string? File, TypeDefinitionHandle Type, Touched Touched);

/// <summary>A type, field, property or method as text. Two members with equal text are the same code.</summary>
internal sealed record Member(string Key, string Text, MethodDefinitionHandle Method = default, string Type = "", string Name = "", Action<StringBuilder>? Write = null);

/// <summary>
/// The code of one assembly as text per member, with every token replaced by what it refers to. What the compiler numbers
/// (<see cref="GeneratedNames"/>) is written out behind the member that uses it, as #0, #1 ... in the order of use.
/// </summary>
internal sealed partial class AssemblyCode : IDisposable
{
    private static readonly Dictionary<ushort, OpCode> OpCodesByValue = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(f => (OpCode)f.GetValue(null)!).ToDictionary(o => unchecked((ushort)o.Value));

    private readonly PEReader _pe;
    private readonly MetadataReaderProvider _pdbProvider;
    private readonly MetadataReader _md, _pdb;
    private readonly Names _names;
    private readonly IReadOnlyDictionary<string, string> _scripts;
    private readonly Dictionary<string, TypeDefinitionHandle> _typesByReflectionName = [];
    private readonly ILookup<EntityHandle, CustomAttributeHandle> _attributes;
    private readonly HashSet<EntityHandle> _written = [];
    private readonly HashSet<TypeDefinitionHandle> _ambiguous;
    private readonly Dictionary<MethodDefinitionHandle, Touched> _touched = [];
    private readonly MoveMap _map;
    private readonly bool _isBase;
    private Walk _walk = new();

    /// <summary>The generated types, methods and fields one text refers to, in the order of use.</summary>
    private sealed class Walk
    {
        public List<EntityHandle> Order { get; } = [];
        private readonly Dictionary<EntityHandle, int> _index = [];
        public int Reach(EntityHandle handle)
        {
            if (!_index.TryGetValue(handle, out var index)) { _index[handle] = index = Order.Count; Order.Add(handle); }
            return index;
        }
    }

    /// <param name="scripts">Godot script paths that moved: the path in this assembly and the path to read it as.</param>
    /// <param name="map">What the change moved; `isBase` says on which side of it this build stands.</param>
    public AssemblyCode(Stream assembly, Stream pdb, IReadOnlyDictionary<string, string>? scripts = null, MoveMap? map = null, bool isBase = false)
    {
        (_map, _isBase) = (map ?? new MoveMap([]), isBase);
        _pe = new PEReader(assembly);
        _md = _pe.GetMetadataReader();
        _pdbProvider = MetadataReaderProvider.FromPortablePdbStream(pdb);
        _pdb = _pdbProvider.GetMetadataReader();
        if (_pdb.MethodDebugInformation.Count != _md.MethodDefinitions.Count) throw new InvalidDataException("the PDB does not belong to the assembly");
        _scripts = scripts ?? new Dictionary<string, string>();
        _names = new Names(this);
        _attributes = _md.CustomAttributes.ToLookup(h => _md.GetCustomAttribute(h).Parent);
        foreach (var handle in _md.TypeDefinitions) _typesByReflectionName[ReflectionName(handle)] = handle;
        // File-local types of one name in several files: the name does not say which one is meant.
        _ambiguous = [.. _md.TypeDefinitions.Where(h => GeneratedNames.IsFileLocal(S(_md.GetTypeDefinition(h).Name)) && !Numbered(h)).GroupBy(_names.Definition).Where(g => g.Count() > 1).SelectMany(g => g)];
        Members = Read();
    }

    public IReadOnlyList<Member> Members { get; }
    public int Methods => _md.MethodDefinitions.Count;

    public void Dispose()
    {
        _pdbProvider.Dispose();
        _pe.Dispose();
    }

    private string S(StringHandle handle) => _md.GetString(handle);

    private List<Member> Read()
    {
        var members = new List<Member>();
        void Add(string key, Action<StringBuilder> write, MethodDefinitionHandle method = default, string type = "", string member = "") =>
            members.Add(new(GeneratedNames.WithoutPlaces(key), Text(write), method, type, member, write));
        Add("assembly", text =>
        {
            text.AppendJoin('\n', _md.AssemblyReferences.Select(_md.GetAssemblyReference).Select(r => $"reference {S(r.Name)} {r.Version}").Order(StringComparer.Ordinal));
            Attributes(EntityHandle.AssemblyDefinition, text);
        });
        Add("module", text => Attributes(EntityHandle.ModuleDefinition, text));
        var numbered = new List<MethodDefinitionHandle>();
        foreach (var handle in _md.TypeDefinitions)
        {
            var type = _md.GetTypeDefinition(handle);
            if (Numbered(handle)) { numbered.AddRange(type.GetMethods()); continue; }
            var name = _names.Definition(handle);
            var shared = GeneratedNames.IsSharedContainer(S(type.Name));
            if (!shared)
            {
                Add($"{name} (type)", text => TypeHeader(handle, text));
                foreach (var field in type.GetFields()) Add($"{name}.{S(_md.GetFieldDefinition(field).Name)}", text => Field(field, text), default, name, S(_md.GetFieldDefinition(field).Name));
                foreach (var property in type.GetProperties()) Add($"{name}.{S(_md.GetPropertyDefinition(property).Name)} (property)", text => Property(property, text), default, name, S(_md.GetPropertyDefinition(property).Name));
                foreach (var @event in type.GetEvents()) Add($"{name}.{S(_md.GetEventDefinition(@event).Name)} (event)", text => Event(@event, text), default, name, S(_md.GetEventDefinition(@event).Name));
            }
            foreach (var method in type.GetMethods())
                if (shared || GeneratedNames.IsNumberedMethod(S(_md.GetMethodDefinition(method).Name))) numbered.Add(method);
                else Add(_names.MethodName(method), text => Method(method, text), method, name, S(_md.GetMethodDefinition(method).Name));
        }
        // Every method is in a text: what no member uses (the constructor of <>c, code after a throw) is a member of its own.
        foreach (var method in numbered.Where(m => !_written.Contains(m)).ToArray())
            if (!_written.Contains(method)) Add($"{_names.Outer(method)} (generated, unused)", text => text.Append('#').Append(_walk.Reach(method)));
        return members;
    }

    /// <summary>Runs `write` with a walk of its own and appends all generated code it refers to.</summary>
    private string Text(Action<StringBuilder> write)
    {
        var outer = _walk;
        _walk = new Walk();
        try
        {
            var text = new StringBuilder();
            write(text);
            for (var i = 0; i < _walk.Order.Count; i++)
            {
                text.Append("\n== #").Append(i).Append(' ');
                _written.Add(_walk.Order[i]);
                switch (_walk.Order[i].Kind)
                {
                    case HandleKind.MethodDefinition: Method((MethodDefinitionHandle)_walk.Order[i], text); break;
                    case HandleKind.FieldDefinition: Field((FieldDefinitionHandle)_walk.Order[i], text); break;
                    default: NumberedTypeText((TypeDefinitionHandle)_walk.Order[i], text); break;
                }
            }
            return text.ToString();
        }
        finally { _walk = outer; }
    }

    private bool Numbered(TypeDefinitionHandle handle)
    {
        var type = _md.GetTypeDefinition(handle);
        return GeneratedNames.IsNumberedType(S(type.Name)) || (type.GetDeclaringType() is { IsNil: false } outer && Numbered(outer));
    }

    private bool Ambiguous(TypeDefinitionHandle handle) =>
        _ambiguous.Contains(handle) || (_ambiguous.Count > 0 && _md.GetTypeDefinition(handle).GetDeclaringType() is { IsNil: false } outer && Ambiguous(outer));

    private bool Shared(TypeDefinitionHandle handle) => GeneratedNames.IsSharedContainer(S(_md.GetTypeDefinition(handle).Name));

    private void NumberedTypeText(TypeDefinitionHandle handle, StringBuilder text)
    {
        var type = _md.GetTypeDefinition(handle);
        TypeHeader(handle, text);
        foreach (var field in type.GetFields()) { text.Append("\nfield ").Append(S(_md.GetFieldDefinition(field).Name)).Append(' '); Field(field, text); }
        foreach (var property in type.GetProperties()) { text.Append("\nproperty ").Append(S(_md.GetPropertyDefinition(property).Name)).Append(' '); Property(property, text); }
        foreach (var method in type.GetMethods()) text.Append("\nmethod #").Append(_walk.Reach(method));
        foreach (var nested in type.GetNestedTypes()) text.Append("\ntype #").Append(_walk.Reach(nested));
    }

    private void TypeHeader(TypeDefinitionHandle handle, StringBuilder text)
    {
        var type = _md.GetTypeDefinition(handle);
        var layout = type.GetLayout();
        text.Append(GeneratedNames.WithoutNumbers(MovedName(handle))).Append(' ').Append(type.Attributes).Append(" : ").Append(type.BaseType.IsNil ? "" : _names.Type(type.BaseType))
            .Append(layout.IsDefault ? "" : $" pack {layout.PackingSize} size {layout.Size}");
        Generics(type.GetGenericParameters(), text);
        foreach (var line in type.GetInterfaceImplementations().Select(i => _names.Type(_md.GetInterfaceImplementation(i).Interface) + Attributes(i)).Order(StringComparer.Ordinal))
            text.Append("\ninterface ").Append(line);
        foreach (var line in type.GetMethodImplementations().Select(_md.GetMethodImplementation).Select(i => $"{_names.Member(i.MethodDeclaration)} by {_names.Member(i.MethodBody)}").Order(StringComparer.Ordinal))
            text.Append("\noverride ").Append(line);
        // The order of a struct's fields is its layout (and what ValueType.GetHashCode reads first).
        if (!type.BaseType.IsNil && _names.Type(type.BaseType).EndsWith("System.ValueType", StringComparison.Ordinal))
            text.Append("\nfields ").AppendJoin(' ', type.GetFields().Select(_md.GetFieldDefinition).Where(f => (f.Attributes & FieldAttributes.Static) == 0).Select(f => S(f.Name)));
        Attributes(handle, text);
    }

    /// <summary>The names of a type's instance properties and fields in the order reflection (a JSON writer) sees them.</summary>
    public IReadOnlyDictionary<string, string> MemberOrder() => _md.TypeDefinitions.Where(h => !Numbered(h) && !Shared(h)).GroupBy(_names.Definition).ToDictionary(g => g.Key, g =>
        string.Join(' ', g.SelectMany(h => _md.GetTypeDefinition(h).GetProperties()).Select(p => S(_md.GetPropertyDefinition(p).Name))
            .Concat(g.SelectMany(h => _md.GetTypeDefinition(h).GetFields()).Select(_md.GetFieldDefinition).Where(f => (f.Attributes & FieldAttributes.FieldAccessMask) == FieldAttributes.Public).Select(f => S(f.Name)))));

    private void Generics(GenericParameterHandleCollection parameters, StringBuilder text)
    {
        foreach (var handle in parameters)
        {
            var parameter = _md.GetGenericParameter(handle);
            text.Append("\ngeneric ").Append(S(parameter.Name)).Append(' ').Append(parameter.Attributes);
            foreach (var constraint in parameter.GetConstraints().Select(c => _names.Type(_md.GetGenericParameterConstraint(c).Type) + Attributes(c)).Order(StringComparer.Ordinal))
                text.Append(" : ").Append(constraint);
            Attributes(handle, text);
        }
    }

    private void Field(FieldDefinitionHandle handle, StringBuilder text)
    {
        var field = _md.GetFieldDefinition(handle);
        text.Append(field.Attributes).Append(' ').Append(FieldType(handle)).Append(Constant(field.GetDefaultValue())).Append(Blob(" marshal ", field.GetMarshallingDescriptor()));
        if (field.GetOffset() >= 0) text.Append(" offset ").Append(field.GetOffset());
        if (field.GetRelativeVirtualAddress() is var rva and > 0)
            text.Append(" data ").Append(Convert.ToHexString(SHA256.HashData(_pe.GetSectionData(rva).GetContent(0, field.DecodeSignature(new DataSize(_md), null)).AsSpan())));
        Attributes(handle, text);
    }

    private void Property(PropertyDefinitionHandle handle, StringBuilder text)
    {
        var (property, signature) = (_md.GetPropertyDefinition(handle), _md.GetPropertyDefinition(handle).DecodeSignature(_names, null));
        text.Append(property.Attributes).Append(' ').Append(signature.Header).Append(' ').Append(signature.ReturnType).Append('(').AppendJoin(", ", signature.ParameterTypes).Append(')').Append(Constant(property.GetDefaultValue()));
        var accessors = property.GetAccessors();
        foreach (var accessor in new[] { accessors.Getter, accessors.Setter }.Concat(accessors.Others)) text.Append("\naccessor ").Append(accessor.IsNil ? "none" : _names.Member(accessor));
        Attributes(handle, text);
    }

    private void Event(EventDefinitionHandle handle, StringBuilder text)
    {
        var @event = _md.GetEventDefinition(handle);
        var accessors = @event.GetAccessors();
        text.Append(@event.Attributes).Append(' ').Append(_names.Type(@event.Type));
        foreach (var accessor in new[] { accessors.Adder, accessors.Remover, accessors.Raiser }.Concat(accessors.Others)) text.Append("\naccessor ").Append(accessor.IsNil ? "none" : _names.Member(accessor));
        Attributes(handle, text);
    }

    private string Constant(ConstantHandle handle) => handle.IsNil ? "" : $" = {_md.GetConstant(handle).TypeCode} {Blob("", _md.GetConstant(handle).Value)}";

    private string Blob(string label, BlobHandle handle) => handle.IsNil ? "" : label + Convert.ToHexString(_md.GetBlobBytes(handle));

    private string Attributes(EntityHandle parent)
    {
        var text = new StringBuilder();
        Attributes(parent, text);
        return text.ToString();
    }

    /// <summary>All attributes, sorted: one that only the compiler reads is compared too. A value is its bytes, except a type or a script path.</summary>
    private void Attributes(EntityHandle parent, StringBuilder text)
    {
        foreach (var line in _attributes[parent].Select(_md.GetCustomAttribute).Select(a => $"{_names.Member(a.Constructor)} {AttributeValue(a)}").Order(StringComparer.Ordinal))
            // How a compiler shortens the notes on null depends on the class around the member; nothing runs by them.
            if (_home is null || !line.Contains("System.Runtime.CompilerServices.Nullable", StringComparison.Ordinal)) text.Append("\nattribute ").Append(line);
    }

    private string AttributeValue(CustomAttribute attribute)
    {
        var constructor = _names.Member(attribute.Constructor);
        var value = _md.GetBlobReader(attribute.Value);
        value.ReadUInt16(); // the prolog
        if (constructor.Contains(".ScriptPathAttribute::", StringComparison.Ordinal)) return Script(value.ReadSerializedString() ?? "");
        if (constructor.Contains("StateMachineAttribute::", StringComparison.Ordinal)) return SerializedType(value.ReadSerializedString() ?? "");
        // Godot's list of all script classes follows the order of the files: a set.
        if (constructor.Contains(".AssemblyHasScriptsAttribute::", StringComparison.Ordinal) && constructor.Contains("[]", StringComparison.Ordinal) && value.ReadInt32() is var count and >= 0)
            return string.Join(' ', Enumerable.Range(0, count).Select(_ => SerializedType(value.ReadSerializedString() ?? "")).Order(StringComparer.Ordinal));
        var bytes = _md.GetBlobBytes(attribute.Value);
        return $"{Convert.ToHexString(bytes)} {new string([.. bytes.Where(b => b is >= 0x20 and < 0x7F).Select(b => (char)b)])}";
    }

    private string Script(string value) => _scripts.TryGetValue(value, out var moved) ? moved : value;

    private string SerializedType(string name) => _typesByReflectionName.TryGetValue(name, out var handle) ? _names.Type(handle) : name;

    private string ReflectionName(TypeDefinitionHandle handle)
    {
        var type = _md.GetTypeDefinition(handle);
        if (type.GetDeclaringType() is { IsNil: false } outer) return $"{ReflectionName(outer)}+{S(type.Name)}";
        return type.Namespace.IsNil ? S(type.Name) : $"{S(type.Namespace)}.{S(type.Name)}";
    }

    private void Method(MethodDefinitionHandle handle, StringBuilder text)
    {
        _written.Add(handle);
        var method = _md.GetMethodDefinition(handle);
        text.Append(GeneratedNames.WithoutNumbers(MovedName(handle))).Append(' ').Append(method.Attributes).Append(' ').Append(method.ImplAttributes).Append(' ').Append(_names.Signature(method.DecodeSignature(_names, null)));
        if (method.GetImport() is { Module.IsNil: false } import) text.Append(" import ").Append(S(_md.GetModuleReference(import.Module).Name)).Append(' ').Append(S(import.Name)).Append(' ').Append(import.Attributes);
        Generics(method.GetGenericParameters(), text);
        Attributes(handle, text);
        foreach (var parameterHandle in method.GetParameters())
        {
            var parameter = _md.GetParameter(parameterHandle);
            text.Append("\nparameter ").Append(parameter.SequenceNumber).Append(' ').Append(S(parameter.Name)).Append(' ').Append(parameter.Attributes).Append(Constant(parameter.GetDefaultValue())).Append(Blob(" marshal ", parameter.GetMarshallingDescriptor()));
            Attributes(parameterHandle, text);
        }
        if (method.RelativeVirtualAddress == 0) return;
        var code = Decode(handle);
        if (_moved)
        {
            WithoutCopies(code);
            text.Append("\nlocals ").Append(code.Body.LocalVariablesInitialized || code.Locals.Length == 0 ? "" : "not set to zero ");
        }
        else text.Append("\nlocals ").Append(code.Body.LocalVariablesInitialized ? "init " : "").AppendJoin(", ", code.Locals);
        Instructions(code, 0, code.Il.Count, text, _moved ? [] : null);
    }

    private sealed record Instruction(int Offset, OpCode Op, object? Operand);

    private sealed record Code(MethodBodyBlock Body, ImmutableArray<string> Locals, List<Instruction> Il, Dictionary<int, int> IndexByOffset)
    {
        public int At(int offset) => IndexByOffset[offset];
    }

    private Code Decode(MethodDefinitionHandle handle)
    {
        var body = _pe.GetMethodBody(_md.GetMethodDefinition(handle).RelativeVirtualAddress);
        var locals = body.LocalSignature.IsNil ? [] : _md.GetStandaloneSignature(body.LocalSignature).DecodeLocalSignature(_names, null);
        var (il, index, reader) = (new List<Instruction>(), new Dictionary<int, int>(), body.GetILReader());
        while (reader.RemainingBytes > 0)
        {
            var offset = reader.Offset;
            ushort value = reader.ReadByte();
            if (value == 0xFE) value = (ushort)(0xFE00 | reader.ReadByte());
            if (!OpCodesByValue.TryGetValue(value, out var op)) throw new InvalidDataException($"unknown IL opcode {value:X} at {offset}");
            object? operand = op.OperandType switch
            {
                OperandType.InlineNone => null,
                OperandType.ShortInlineBrTarget => reader.ReadSByte() + reader.Offset,
                OperandType.InlineBrTarget => reader.ReadInt32() + reader.Offset,
                OperandType.ShortInlineI => (long)reader.ReadSByte(),
                OperandType.InlineI => (long)reader.ReadInt32(),
                OperandType.InlineI8 => reader.ReadInt64(),
                OperandType.ShortInlineVar => (int)reader.ReadByte(),
                OperandType.InlineVar => (int)reader.ReadUInt16(),
                OperandType.ShortInlineR => $"r{reader.ReadInt32():X8}", // the bits: -0 and a NaN's payload count
                OperandType.InlineR => $"r{reader.ReadInt64():X16}",
                OperandType.InlineSwitch => Targets(ref reader),
                OperandType.InlineString => MetadataTokens.UserStringHandle(reader.ReadInt32()),
                OperandType.InlineSig or OperandType.InlineField or OperandType.InlineMethod or OperandType.InlineTok or OperandType.InlineType => MetadataTokens.EntityHandle(reader.ReadInt32()),
                _ => throw new InvalidDataException($"unhandled operand type {op.OperandType}"),
            };
            index[offset] = il.Count;
            if (_moved && op == OpCodes.Nop) continue;
            il.Add(new(offset, op, operand));
            // Roslyn writes the number of a local above 255 with four bytes, not two: the rest reads as two nops that say only how high it is.
            if ((op == OpCodes.Ldloc || op == OpCodes.Stloc || op == OpCodes.Ldloca) && reader.RemainingBytes >= 2 && reader.ReadUInt16() is var rest && rest != 0) reader.Offset -= 2;
        }
        index[reader.Offset] = il.Count; // the end of the last clause
        return new(body, locals, il, index);

        static int[] Targets(ref BlobReader reader)
        {
            var targets = new int[reader.ReadInt32()];
            for (var i = 0; i < targets.Length; i++) targets[i] = reader.ReadInt32();
            for (var i = 0; i < targets.Length; i++) targets[i] += reader.Offset;
            return targets;
        }
    }

    /// <summary>The instructions from..to-1 and the exception clauses inside, positions counted from `from`. With `locals`, a local is
    /// its type and its place in the order of use, so that a statement reads the same wherever it stands; a jump to `exit` or behind it is a jump out.</summary>
    private void Instructions(Code code, int from, int to, StringBuilder text, List<int>? locals, int exit = int.MaxValue)
    {
        string Target(int offset) => code.At(offset) is var at && at > to && at >= exit ? $"exit+{at - exit}" : (at - from).ToString(CultureInfo.InvariantCulture);
        string Local(int slot)
        {
            if (locals is null) return $"local{slot}";
            if (!locals.Contains(slot)) locals.Add(slot);
            return $"local{locals.IndexOf(slot)}:{GeneratedNames.WithoutPlaces(code.Locals[slot])}"; // the content of a closure comes with its use
        }
        foreach (var region in code.Body.ExceptionRegions.Where(r => code.At(r.TryOffset) is var at && at >= from && at < to))
            text.Append("\nclause ").Append(region.Kind).Append(" try ").Append(Target(region.TryOffset)).Append('+').Append(code.At(region.TryOffset + region.TryLength) - code.At(region.TryOffset))
                .Append(" handler ").Append(Target(region.HandlerOffset)).Append('+').Append(code.At(region.HandlerOffset + region.HandlerLength) - code.At(region.HandlerOffset))
                .Append(region.Kind switch { ExceptionRegionKind.Catch => $" {_names.Type(region.CatchType)}", ExceptionRegionKind.Filter => $" filter {Target(region.FilterOffset)}", _ => "" });
        for (var i = from; i < to; i++)
        {
            var (_, op, operand) = code.Il[i];
            var name = op.Name!;
            if (name.StartsWith("ldloc", StringComparison.Ordinal) || name.StartsWith("stloc", StringComparison.Ordinal))
            {
                var slot = operand as int? ?? name[^1] - '0';
                text.Append('\n').Append(name, 0, 5).Append(name.Contains("loca", StringComparison.Ordinal) ? "a " : " ").Append(Local(slot));
                continue;
            }
            if (_moved && operand is EntityHandle member && FieldAccess(op, member) is { } access) { text.Append('\n').Append(access); continue; }
            // The short form of a jump is only its distance.
            text.Append('\n').Append(op.OperandType == OperandType.ShortInlineBrTarget ? name[..^".s".Length] : name);
            switch (operand)
            {
                case null: break;
                case int[] targets: text.Append(' ').AppendJoin(' ', targets.Select(Target)); break;
                case int target when op.OperandType is OperandType.InlineBrTarget or OperandType.ShortInlineBrTarget: text.Append(' ').Append(Target(target)); break;
                case UserStringHandle s: text.Append(" \"").Append(Script(_md.GetUserString(s)).Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal).Replace("\r", "\\r", StringComparison.Ordinal)).Append('"'); break;
                case EntityHandle { Kind: HandleKind.StandaloneSignature } h: text.Append(' ').Append(_names.Signature(_md.GetStandaloneSignature((StandaloneSignatureHandle)h).DecodeMethodSignature(_names, null))); break;
                case EntityHandle h: text.Append(' ').Append(_names.Any(h)); break;
                default: text.Append(' ').Append(CultureInfo.InvariantCulture, $"{operand}"); break;
            }
        }
    }

    private static bool Godot(string? file) => file is not null && file.Contains("Godot.SourceGenerators", StringComparison.Ordinal) && file.EndsWith(".generated.cs", StringComparison.Ordinal);

    /// <summary>
    /// A constructor as its field initialisers, each with the file it is written in, and the rest (its own code) as one text; a table the
    /// Godot generator writes as its statements. Null for any other method: its order is its code.
    /// </summary>
    public (IReadOnlyList<Statement> Statements, string Tail, bool GodotTable)? Split(MethodDefinitionHandle handle)
    {
        var method = _md.GetMethodDefinition(handle);
        if (method.RelativeVirtualAddress == 0) return null;
        var code = Decode(handle);
        var points = _pdb.GetMethodDebugInformation(handle.ToDebugInformationHandle()).GetSequencePoints().Where(p => !p.IsHidden)
            .Select(p => (At: code.At(p.Offset), File: _pdb.GetString(_pdb.GetDocument(p.Document).Name))).ToArray();
        var table = points.Length > 0 && points.All(p => Godot(p.File));
        var (name, end) = (S(method.Name), code.Il.Count - 1);
        if (name == ".ctor")
        {
            var type = _md.GetTypeDefinition(method.GetDeclaringType());
            var baseType = type.BaseType.IsNil ? "" : _names.Type(type.BaseType);
            end = code.Il.FindIndex(i => i.Op == OpCodes.Call && i.Operand is EntityHandle h && _names.Member(h).StartsWith($"{baseType}::.ctor", StringComparison.Ordinal));
            if (end < 0) return null; // a struct, or a constructor that calls another one of its class
        }
        else if (name != ".cctor" && !table) return null;
        var starts = new List<int> { 0 };
        starts.AddRange(points.Select(p => p.At).Where(at => at > 0 && at <= end && (name[0] == '.' ? code.Il[at - 1].Op == OpCodes.Stfld || code.Il[at - 1].Op == OpCodes.Stsfld : true)).Distinct().Order());
        // The compiler's own end of a constructor has no source position: the return, or the call of a base constructor without arguments.
        var own = name == ".ctor" ? end - 1 : end;
        if (own > 0 && (code.Il[own - 1].Op == OpCodes.Stfld || code.Il[own - 1].Op == OpCodes.Stsfld) && !starts.Contains(own)) starts.Add(own);
        var last = table && name[0] != '.' ? starts[^1] : int.MaxValue; // where every `return` of a table jumps to
        // A jump into another statement joins the two and all between them; a `return` of a table does not.
        var jumps = Enumerable.Range(0, code.Il.Count).SelectMany(i => code.Il[i] is { Op.OperandType: OperandType.InlineSwitch, Operand: int[] many } ? many.Select(t => (i, code.At(t)))
                : code.Il[i] is { Op.OperandType: OperandType.InlineBrTarget or OperandType.ShortInlineBrTarget, Operand: int one } ? [(i, code.At(one))] : [])
            .Where(j => j.Item2 < last || (code.Il[j.Item1].Op != OpCodes.Br && code.Il[j.Item1].Op != OpCodes.Br_S)).Concat(code.Body.ExceptionRegions.Select(r => (code.At(r.TryOffset), code.At(r.HandlerOffset + r.HandlerLength))));
        foreach (var (from, to) in jumps) starts.RemoveAll(s => s > Math.Min(from, to) && s <= Math.Max(from, to) && !(to > from && s == to));
        var statements = new List<Statement>();
        for (var i = 0; i + 1 < starts.Count; i++) statements.Add(Part(starts[i], starts[i + 1]));
        var tail = starts[^1];
        // The last piece holds the base call or the final return: a constructor's last initialiser may be in it when nothing separates them.
        return (statements, Part(tail, code.Il.Count).Text, table);

        Statement Part(int from, int to)
        {
            var file = points.LastOrDefault(p => p.At <= from).File ?? points.FirstOrDefault(p => p.At < to).File;
            var part = code.Il[from..to];
            return new(Text(text => Instructions(code, from, to, text, [], last)), file, method.GetDeclaringType(), Touch(part, name == ".cctor" ? method.GetDeclaringType() : default));
        }
    }

    /// <summary>What the instructions touch. A delegate made here counts as run here, and so does the static constructor of every type used.</summary>
    /// <param name="constructed">The type whose static constructor this is: there its read-only fields can be written by reference.</param>
    private Touched Touch(IEnumerable<Instruction> il, TypeDefinitionHandle constructed)
    {
        var touched = new Touched([], [], []);
        void Use(TypeDefinitionHandle type) => touched.Runs.UnionWith(_md.GetTypeDefinition(type).GetMethods().Where(m => _md.StringComparer.Equals(_md.GetMethodDefinition(m).Name, ".cctor")));
        foreach (var (_, op, operand) in il)
        {
            if (operand is not EntityHandle handle) continue;
            if (op.OperandType == OperandType.InlineMethod && _names.OwnMethod(handle) is { } method)
            {
                touched.Runs.Add(method);
                Use(_md.GetMethodDefinition(method).GetDeclaringType());
            }
            else if ((op == OpCodes.Ldsfld || op == OpCodes.Ldsflda || op == OpCodes.Stsfld) && _names.OwnField(handle) is { } field)
            {
                var definition = _md.GetFieldDefinition(field);
                Use(definition.GetDeclaringType());
                if (S(definition.Name) is ['<', ..] name && !name.EndsWith(">k__BackingField", StringComparison.Ordinal)) continue; // the compiler's cached delegates
                if (op != OpCodes.Stsfld) touched.Reads.Add(field);
                // A reference to a field may be written through, unless the field is read-only here.
                if (op == OpCodes.Stsfld || (op == OpCodes.Ldsflda && ((definition.Attributes & FieldAttributes.InitOnly) == 0 || definition.GetDeclaringType() == constructed))) touched.Writes.Add(field);
            }
        }
        return touched;
    }

    private Touched Touch(MethodDefinitionHandle handle)
    {
        if (_touched.TryGetValue(handle, out var touched)) return touched;
        var method = _md.GetMethodDefinition(handle);
        touched = method.RelativeVirtualAddress == 0 ? new([], [], []) : Touch(Decode(handle).Il, S(method.Name) == ".cctor" ? method.GetDeclaringType() : default);
        // The body of an iterator or an async method is in its state machine.
        foreach (var attribute in _attributes[handle].Select(_md.GetCustomAttribute).Where(a => _names.Member(a.Constructor).Contains("StateMachineAttribute::", StringComparison.Ordinal)))
        {
            var value = _md.GetBlobReader(attribute.Value);
            value.ReadUInt16();
            if (_typesByReflectionName.TryGetValue(value.ReadSerializedString() ?? "", out var machine)) touched.Runs.UnionWith(_md.GetTypeDefinition(machine).GetMethods());
        }
        // A static constructor runs once, whoever comes first: that it sets its own type's fields makes no two users depend on each other.
        if (S(method.Name) == ".cctor") touched.Writes.RemoveWhere(f => _md.GetFieldDefinition(f).GetDeclaringType() == method.GetDeclaringType());
        return _touched[handle] = touched;
    }

    /// <summary>The static fields of this assembly that a statement reads and writes, itself or through what it runs (a virtual call: the named method).
    /// The static constructor of the statement's own type is left out: it is the one that runs, or it has run.</summary>
    public (HashSet<FieldDefinitionHandle> Reads, HashSet<FieldDefinitionHandle> Writes) Effects(Statement statement)
    {
        var (reads, writes) = (new HashSet<FieldDefinitionHandle>(statement.Touched.Reads), new HashSet<FieldDefinitionHandle>(statement.Touched.Writes));
        var (seen, todo) = (new HashSet<MethodDefinitionHandle>(), new Stack<MethodDefinitionHandle>(statement.Touched.Runs));
        while (todo.TryPop(out var handle))
        {
            var method = _md.GetMethodDefinition(handle);
            if (!seen.Add(handle) || (method.GetDeclaringType() == statement.Type && _md.StringComparer.Equals(method.Name, ".cctor"))) continue;
            var touched = Touch(handle);
            reads.UnionWith(touched.Reads);
            writes.UnionWith(touched.Writes);
            foreach (var next in touched.Runs) todo.Push(next);
        }
        return (reads, writes);
    }

    /// <summary>The size in bytes of the data behind a field with an address in the file.</summary>
    private sealed class DataSize(MetadataReader md) : ISignatureTypeProvider<int, object?>
    {
        public int GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) => md.GetTypeDefinition(handle).GetLayout().Size;
        public int GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode switch
        {
            PrimitiveTypeCode.Boolean or PrimitiveTypeCode.Byte or PrimitiveTypeCode.SByte => 1,
            PrimitiveTypeCode.Char or PrimitiveTypeCode.Int16 or PrimitiveTypeCode.UInt16 => 2,
            PrimitiveTypeCode.Int32 or PrimitiveTypeCode.UInt32 or PrimitiveTypeCode.Single => 4,
            PrimitiveTypeCode.Int64 or PrimitiveTypeCode.UInt64 or PrimitiveTypeCode.Double => 8,
            _ => throw Unknown(),
        };
        private static InvalidDataException Unknown() => new("file data behind a field of an unexpected type");
        public int GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) => throw Unknown();
        public int GetTypeFromSpecification(MetadataReader reader, object? context, TypeSpecificationHandle handle, byte rawTypeKind) => throw Unknown();
        public int GetSZArrayType(int elementType) => throw Unknown();
        public int GetArrayType(int elementType, ArrayShape shape) => throw Unknown();
        public int GetByReferenceType(int elementType) => throw Unknown();
        public int GetGenericInstantiation(int genericType, ImmutableArray<int> typeArguments) => throw Unknown();
        public int GetPointerType(int elementType) => throw Unknown();
        public int GetFunctionPointerType(MethodSignature<int> signature) => throw Unknown();
        public int GetGenericMethodParameter(object? context, int index) => throw Unknown();
        public int GetGenericTypeParameter(object? context, int index) => throw Unknown();
        public int GetModifiedType(int modifier, int unmodifiedType, bool isRequired) => unmodifiedType;
        public int GetPinnedType(int elementType) => elementType;
    }

    /// <summary>What a token refers to, as text.</summary>
    private sealed class Names(AssemblyCode owner) : ISignatureTypeProvider<string, object?>
    {
        private MetadataReader Md => owner._md;

        /// <summary>The key of a type of this assembly that has a name of its own.</summary>
        public string Definition(TypeDefinitionHandle handle)
        {
            var type = Md.GetTypeDefinition(handle);
            var name = GeneratedNames.IsSharedContainer(Md.GetString(type.Name)) ? GeneratedNames.WithoutNumbers(Md.GetString(type.Name)) : GeneratedNames.FileScoped(Md.GetString(type.Name));
            if (type.GetDeclaringType() is { IsNil: false } outer) return owner.Renamed($"{(owner.Shared(handle) ? owner.Home(outer) : Definition(outer))}/{name}");
            return owner.Renamed(type.Namespace.IsNil ? name : $"{Md.GetString(type.Namespace)}.{name}");
        }

        public string Outer(MethodDefinitionHandle handle)
        {
            var type = Md.GetMethodDefinition(handle).GetDeclaringType();
            while (owner.Numbered(type) && Md.GetTypeDefinition(type).GetDeclaringType() is { IsNil: false } outer) type = outer;
            return owner.Numbered(type) ? "generated" : Definition(type);
        }

        public string MethodName(MethodDefinitionHandle handle)
        {
            var method = Md.GetMethodDefinition(handle);
            return $"{Definition(method.GetDeclaringType())}.{Md.GetString(method.Name)}{Signature(method.DecodeSignature(this, null))}";
        }

        public string Signature(MethodSignature<string> s) =>
            $"{(s.GenericParameterCount > 0 ? $"<{s.GenericParameterCount}>" : "")}({string.Join(", ", s.ParameterTypes.Select((p, i) => i == s.RequiredParameterCount ? $"... {p}" : p))}) : {s.ReturnType}{(s.Header.IsInstance ? "" : " static")}{(s.Header.CallingConvention == SignatureCallingConvention.Default ? "" : $" {s.Header.CallingConvention}")}";

        public string Type(EntityHandle handle) => handle.Kind switch
        {
            HandleKind.TypeDefinition => GetTypeFromDefinition(Md, (TypeDefinitionHandle)handle, 0),
            HandleKind.TypeReference => GetTypeFromReference(Md, (TypeReferenceHandle)handle, 0),
            HandleKind.TypeSpecification => GetTypeFromSpecification(Md, null, (TypeSpecificationHandle)handle, 0),
            _ => "",
        };

        public string Any(EntityHandle handle) => handle.Kind is HandleKind.TypeDefinition or HandleKind.TypeReference or HandleKind.TypeSpecification ? Type(handle) : Member(handle);

        public string Member(EntityHandle handle)
        {
            switch (handle.Kind)
            {
                case HandleKind.MethodSpecification:
                    var spec = Md.GetMethodSpecification((MethodSpecificationHandle)handle);
                    return $"{Member(spec.Method)} with <{string.Join(", ", spec.DecodeSignature(this, null))}>";
                case HandleKind.MethodDefinition:
                    var method = Md.GetMethodDefinition((MethodDefinitionHandle)handle);
                    var home = GeneratedNames.IsNumberedMethod(Md.GetString(method.Name)) && !owner.Numbered(method.GetDeclaringType()) && !owner.Shared(method.GetDeclaringType());
                    return owner.Placed(home ? owner.Home(method.GetDeclaringType()) : Type(method.GetDeclaringType()), Own(handle, method.Name, method.GetDeclaringType()), Signature(method.DecodeSignature(this, null)));
                case HandleKind.FieldDefinition:
                    var field = Md.GetFieldDefinition((FieldDefinitionHandle)handle);
                    return owner.Placed(Type(field.GetDeclaringType()), Own(handle, field.Name, field.GetDeclaringType()), $" : {owner.FieldType((FieldDefinitionHandle)handle)}");
                case HandleKind.MemberReference:
                    var reference = Md.GetMemberReference((MemberReferenceHandle)handle);
                    var (own, type) = Resolve(reference);
                    var name = own.IsNil ? Md.GetString(reference.Name) : Own(own, reference.Name, type);
                    var parent = reference.Parent.Kind == HandleKind.MethodDefinition ? Member(reference.Parent) : Type(reference.Parent);
                    return reference.GetKind() == MemberReferenceKind.Method ? owner.Placed(parent, name, Signature(reference.DecodeMethodSignature(this, null))) : owner.Placed(parent, name, $" : {reference.DecodeFieldSignature(this, null)}");
                default:
                    throw new InvalidDataException($"unexpected token kind {handle.Kind}");
            }
        }

        /// <summary>The name of a member of this assembly; a numbered one gets its place in the walk, which brings its content into the text.</summary>
        private string Own(EntityHandle handle, StringHandle nameHandle, TypeDefinitionHandle type)
        {
            var name = Md.GetString(nameHandle);
            if (owner.Numbered(type)) return handle.Kind == HandleKind.MethodDefinition ? $"{GeneratedNames.WithoutNumbers(name)}#{owner._walk.Reach(handle)}" : name;
            if (owner.Shared(type) ? name is "<>9" or ".ctor" or ".cctor" : !(handle.Kind == HandleKind.MethodDefinition && GeneratedNames.IsNumberedMethod(name))) return name;
            return $"{GeneratedNames.WithoutNumbers(name)}#{owner._walk.Reach(handle)}";
        }

        /// <summary>The definition behind a reference to a member of a generic type of this assembly.</summary>
        private (EntityHandle Member, TypeDefinitionHandle Type) Resolve(MemberReference reference)
        {
            if (reference.Parent.Kind != HandleKind.TypeSpecification) return default;
            var blob = Md.GetBlobReader(Md.GetTypeSpecification((TypeSpecificationHandle)reference.Parent).Signature);
            if (blob.ReadSignatureTypeCode() != SignatureTypeCode.GenericTypeInstance) return default;
            blob.ReadCompressedInteger(); // class or value type
            if (blob.ReadTypeHandle() is not { Kind: HandleKind.TypeDefinition } typeHandle) return default;
            var (handle, name, signature) = ((TypeDefinitionHandle)typeHandle, Md.GetString(reference.Name), Md.GetBlobBytes(reference.Signature));
            var type = Md.GetTypeDefinition(handle);
            if (reference.GetKind() == MemberReferenceKind.Method)
                foreach (var h in type.GetMethods()) { var m = Md.GetMethodDefinition(h); if (Md.StringComparer.Equals(m.Name, name) && Md.GetBlobBytes(m.Signature).AsSpan().SequenceEqual(signature)) return (h, handle); }
            else
                foreach (var h in type.GetFields()) if (Md.StringComparer.Equals(Md.GetFieldDefinition(h).Name, name)) return (h, handle);
            throw new InvalidDataException($"no member {name} in {Definition(handle)}");
        }

        /// <summary>How many arguments a method takes, whether it needs an instance, and whether it returns nothing.</summary>
        public (int Arguments, bool Instance, bool Void) Shape(EntityHandle handle)
        {
            if (handle.Kind == HandleKind.MethodSpecification) return Shape(Md.GetMethodSpecification((MethodSpecificationHandle)handle).Method);
            var signature = handle.Kind == HandleKind.MethodDefinition ? Md.GetMethodDefinition((MethodDefinitionHandle)handle).DecodeSignature(this, null) : Md.GetMemberReference((MemberReferenceHandle)handle).DecodeMethodSignature(this, null);
            return (signature.ParameterTypes.Length, signature.Header.IsInstance, signature.ReturnType == "Void" || signature.ReturnType.StartsWith("Void modreq", StringComparison.Ordinal)); // an init accessor
        }

        public MethodDefinitionHandle? OwnMethod(EntityHandle handle) => handle.Kind switch
        {
            HandleKind.MethodDefinition => (MethodDefinitionHandle)handle,
            HandleKind.MethodSpecification => OwnMethod(Md.GetMethodSpecification((MethodSpecificationHandle)handle).Method),
            HandleKind.MemberReference when Resolve(Md.GetMemberReference((MemberReferenceHandle)handle)).Member is { Kind: HandleKind.MethodDefinition, IsNil: false } own => (MethodDefinitionHandle)own,
            _ => null,
        };

        public FieldDefinitionHandle? OwnField(EntityHandle handle) => handle.Kind switch
        {
            HandleKind.FieldDefinition => (FieldDefinitionHandle)handle,
            HandleKind.MemberReference when Resolve(Md.GetMemberReference((MemberReferenceHandle)handle)).Member is { Kind: HandleKind.FieldDefinition, IsNil: false } own => (FieldDefinitionHandle)own,
            _ => null,
        };

        public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind)
        {
            if (owner.Ambiguous(handle)) return $"{Definition(handle)}#{owner._walk.Reach(handle)}";
            if (!owner.Numbered(handle)) return Definition(handle);
            return $"{GeneratedNames.WithoutNumbers(Md.GetString(Md.GetTypeDefinition(handle).Name))}#{owner._walk.Reach(handle)}";
        }

        public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
        {
            var type = reader.GetTypeReference(handle);
            var name = GeneratedNames.FileScoped(reader.GetString(type.Name));
            return type.ResolutionScope.Kind switch
            {
                HandleKind.TypeReference => Type(type.ResolutionScope) is var outer && outer.IndexOf(']') is var at ? $"{outer[..(at + 1)]}{owner.Renamed($"{outer[(at + 1)..]}/{name}")}" : "",
                HandleKind.AssemblyReference => $"[{reader.GetString(reader.GetAssemblyReference((AssemblyReferenceHandle)type.ResolutionScope).Name)}]{owner.Renamed($"{reader.GetString(type.Namespace)}.{name}")}",
                _ => $"{reader.GetString(type.Namespace)}.{name}",
            };
        }

        public string GetTypeFromSpecification(MetadataReader reader, object? context, TypeSpecificationHandle handle, byte rawTypeKind) => reader.GetTypeSpecification(handle).DecodeSignature(this, context);
        public string GetSZArrayType(string elementType) => $"{elementType}[]";
        public string GetArrayType(string elementType, ArrayShape shape) => $"{elementType}[rank {shape.Rank} sizes {string.Join(' ', shape.Sizes)} bounds {string.Join(' ', shape.LowerBounds)}]";
        public string GetByReferenceType(string elementType) => $"{elementType}&";
        public string GetPointerType(string elementType) => $"{elementType}*";
        public string GetPinnedType(string elementType) => $"pinned {elementType}";
        public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode.ToString();
        public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments) => $"{genericType}<{string.Join(", ", typeArguments)}>";
        public string GetGenericMethodParameter(object? genericContext, int index) => $"!!{index}";
        public string GetGenericTypeParameter(object? genericContext, int index) => $"!{index}";
        public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired) => $"{unmodifiedType} {(isRequired ? "modreq" : "modopt")}({modifier})";
        public string GetFunctionPointerType(MethodSignature<string> signature) => $"method {Signature(signature)}";
    }
}
