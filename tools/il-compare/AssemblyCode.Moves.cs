using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Text;
using System.Text.RegularExpressions;

namespace Arcanum.IlCompare;

/// <summary>A method that does nothing but pass its arguments on, in their order, to the last instruction: a call, or the read or write of a field.</summary>
/// <param name="Path">The fields between `this` and what is called, such as `this._sound`.</param>
internal sealed record Forwarder(string Path, OpCode Op, EntityHandle To);

/// <summary>The second way to write a member, for code that moved: every name at its place after the move, and no trace of the class it stands in.</summary>
internal sealed partial class AssemblyCode
{
    private readonly Dictionary<MethodDefinitionHandle, Forwarder?> _forwarders = [];
    private bool _moved, _unmoved;
    private (string Old, string New)? _home;

    /// <summary>A member with its names after the move. `home` is its class before and after, when the member itself moved.</summary>
    public string MovedText(Member member, (string, string)? home = null) => AsMoved(() => Text(member.Write!), home);

    private T AsMoved<T>(Func<T> read, (string, string)? home = null)
    {
        var before = (_moved, _home);
        (_moved, _home) = (true, home);
        try { return read(); }
        finally { (_moved, _home) = before; }
    }

    public (IReadOnlyList<Statement> Statements, string Tail, bool GodotTable)? MovedSplit(MethodDefinitionHandle handle) => AsMoved(() => Split(handle));

    private string Renamed(string type) => _isBase && !_unmoved ? _map.Type(type) : type;

    /// <summary>The class that generated code belongs to: it goes with the member that uses it.</summary>
    private string Home(TypeDefinitionHandle type) => _names.Definition(type) is var name && _home is { } home && home.Old == name ? home.New : name;

    private string MovedName(TypeDefinitionHandle handle) => !_isBase || _map.IsEmpty || Numbered(handle) || Shared(handle) ? S(_md.GetTypeDefinition(handle).Name) : _names.Definition(handle).Split('.', '/')[^1];

    private string MovedName(MethodDefinitionHandle handle)
    {
        var (method, name) = (_md.GetMethodDefinition(handle), S(_md.GetMethodDefinition(handle).Name));
        return _moved && _isBase && _map.Moved(_names.Definition(method.GetDeclaringType()), name, _names.Signature(method.DecodeSignature(_names, null))) is { } to ? to.Name : name;
    }

    /// <summary>The type of a field. What a closure or a state machine calls `this` is the class it is written in.</summary>
    private string FieldType(FieldDefinitionHandle handle)
    {
        var type = _md.GetFieldDefinition(handle).DecodeSignature(_names, null);
        return _home is { } home && type == home.Old && S(_md.GetFieldDefinition(handle).Name) == "<>4__this" ? home.New : type;
    }

    /// <summary>What a reference to a member reads as: in moved code its place after the move.</summary>
    private string Placed(string parent, string name, string rest)
    {
        if (!_moved || _map.IsEmpty) return $"{parent}::{name}{rest}";
        var type = Bare(parent);
        rest = Bare(rest);
        var to = _isBase ? _map.Moved(type, name, rest) : _map.Forwarders.TryGetValue($"{type}::{name}{rest}", out var link) ? link : _map.Stands(type, name);
        return to is { } place ? $"{place.Type}::{place.Name}{rest}" : $"{type}::{name}{rest}";
    }

    [GeneratedRegex(@"\[Arcanum\.[\w.]+\]")]
    private static partial Regex OwnAssembly();

    /// <summary>A text without the assemblies of this repository its types come from.</summary>
    internal static string Bare(string text) => text.Contains("[Arcanum.", StringComparison.Ordinal) ? OwnAssembly().Replace(text, "") : text;

    /// <summary>The access to a field that moved, said the same way whether it is direct or through a property.</summary>
    private string? FieldAccess(OpCode op, EntityHandle handle)
    {
        if (_map.Fields.Count == 0 || op.OperandType is not (OperandType.InlineField or OperandType.InlineMethod)) return null;
        var text = _names.Member(handle);
        var (at, end) = (text.IndexOf("::", StringComparison.Ordinal), text.IndexOfAny(['(', ' '], text.IndexOf("::", StringComparison.Ordinal)));
        var (prefix, name, _) = MoveMap.Property(text[(at + 2)..end]);
        if (!_map.Fields.ContainsKey($"{text[..at]}.{name}")) return null;
        if (op.OperandType == OperandType.InlineField || op == OpCodes.Ldflda) return $"{(op == OpCodes.Ldfld || op == OpCodes.Ldsfld ? "read" : op == OpCodes.Stfld || op == OpCodes.Stsfld ? "write" : op.Name)} {text[..at]}::{name}";
        return prefix is "get_" or "set_" && (op == OpCodes.Call || op == OpCodes.Callvirt) ? $"{(prefix == "get_" ? "read" : "write")} {text[..at]}::{name}" : null;
    }

    /// <summary>
    /// A property makes the compiler copy where a field needs none. Where the property is a field that moved and the copy is used once, the
    /// longer form is written as the shorter one: `_mode++` (this, get, stloc, this, ldloc), and a struct whose member is used at once: a field of it
    /// (get, ldfld), or a method without arguments of a readonly struct or of a nullable value (get, stloc, ldloca, call), which cannot tell the copy from the field.
    /// `?.` on a nullable value is that too: it asks the copy twice (get, stloc, ldloca, dup, is there one, the value). So is the empty struct that is set (ldloca, initobj, ldloc, set).
    /// </summary>
    /// <param name="empties">Whether to shorten the setting of an empty struct too; the steps read it as it stands.</param>
    private void WithoutCopies(Code code, bool empties = true)
    {
        if (_map.Fields.Count == 0) return;
        var il = code.Il;
        for (var i = il.Count - 2; i >= 0; i--)
        {
            if (il[i] is not { Op.OperandType: OperandType.InlineMethod or OperandType.InlineField, Operand: EntityHandle get }) continue;
            if (empties && FieldAccess(il[i].Op, get) is ['w', 'r', 'i', 't', 'e', ' ', ..] && i > 2 && il[i - 2].Op == OpCodes.Initobj && Reading.Slot(il[i - 1], "ldloc") is >= 0 and var empty && Reading.Slot(il[i - 3], "ldloca") == empty && OnlyEmpty(empty))
            {
                il[i - 3] = il[i - 3] with { Op = OpCodes.Ldflda, Operand = get };
                Remove(i - 1, 2);
                i -= 2;
                continue;
            }
            if (FieldAccess(il[i].Op, get) is not ['r', 'e', 'a', 'd', ' ', .. var place]) continue;
            var isReadonly = false;
            var isStruct = _map.Fields.TryGetValue(place.Replace("::", ".", StringComparison.Ordinal), out var type)
                && (_map.Structs.TryGetValue(type, out isReadonly) || (isReadonly = type[(type.IndexOf(']') + 1)..].StartsWith("System.Nullable`1<", StringComparison.Ordinal)));
            // Of a field itself only the copy that the compiler makes of a nullable value (`_mode == Mode.Area`) is written shorter.
            if (il[i].Op.OperandType == OperandType.InlineField && !(isStruct && isReadonly)) continue;
            if (isStruct && il[i + 1].Op == OpCodes.Ldfld) { il[i] = il[i] with { Op = OpCodes.Ldflda }; continue; }
            if (i + 3 >= il.Count || Reading.Slot(il[i + 1], "stloc") is not (>= 0 and var copy) || !OnlyCopies(copy)) continue;
            if (isReadonly && Reading.Slot(il[i + 2], "ldloca") == copy && il[i + 3] is { Op.OperandType: OperandType.InlineMethod, Operand: EntityHandle used } && _names.Shape(used).Arguments == 0)
            {
                il[i] = il[i] with { Op = OpCodes.Ldflda };
                Remove(i + 1, 2);
            }
            else if (isReadonly && Reading.Slot(il[i + 2], "ldloca") == copy && il[i + 3].Op == OpCodes.Dup && AsksForNull(i + 4))
            {
                il[i] = il[i] with { Op = OpCodes.Ldflda };
                Remove(i + 1, 2);
            }
            else if (i > 0 && il[i - 1].Op == OpCodes.Ldarg_0 && il[i + 2].Op == OpCodes.Ldarg_0 && Reading.Slot(il[i + 3], "ldloc") == copy)
            {
                (il[i], il[i + 2]) = (il[i + 2], il[i]);
                (il[i + 1], il[i + 2]) = (il[i + 2], il[i + 1]);
                Remove(i + 2, 2);
            }
        }

        // The `?.` of a nullable value: is there one, and where there is, the value at once. Nothing runs between the two questions, and neither can change it.
        bool AsksForNull(int at) => at + 2 < il.Count && Asks(at, "get_HasValue") && (il[at + 1].Op == OpCodes.Brtrue || il[at + 1].Op == OpCodes.Brtrue_S)
            && il[at + 2].Op == OpCodes.Pop && code.At((int)il[at + 1].Operand!) is var there && there < il.Count && Asks(there, "GetValueOrDefault");

        bool Asks(int at, string question) => il[at] is { Op.OperandType: OperandType.InlineMethod, Operand: EntityHandle asked } && _names.Shape(asked).Arguments == 0
            && _names.Member(asked) is var name && name.Contains("System.Nullable`1<", StringComparison.Ordinal) && name.Contains($"::{question}(", StringComparison.Ordinal);

        // The compiler takes one local for several copies: each must be set and used once, side by side.
        bool OnlyCopies(int slot)
        {
            var uses = Enumerable.Range(0, il.Count).Where(at => new[] { "stloc", "ldloc", "ldloca" }.Any(kind => Reading.Slot(il[at], kind) == slot)).ToArray();
            return uses.Length % 2 == 0 && uses.Chunk(2).All(pair => Reading.Slot(il[pair[0]], "stloc") == slot && Reading.Slot(il[pair[1]], "stloc") < 0 && pair[1] - pair[0] <= 2);
        }

        // The same for a local that only ever is the empty value: each time emptied, and given on two instructions later.
        bool OnlyEmpty(int slot)
        {
            var uses = Enumerable.Range(0, il.Count).Where(at => new[] { "stloc", "ldloc", "ldloca" }.Any(kind => Reading.Slot(il[at], kind) == slot)).ToArray();
            return uses.Length % 2 == 0 && uses.Chunk(2).All(pair => Reading.Slot(il[pair[0]], "ldloca") == slot && Reading.Slot(il[pair[1]], "ldloc") == slot && pair[1] - pair[0] == 2 && il[pair[0] + 1].Op == OpCodes.Initobj);
        }

        void Remove(int from, int count)
        {
            il.RemoveRange(from, count);
            foreach (var (offset, at) in code.IndexByOffset.ToArray()) if (at >= from) code.IndexByOffset[offset] = Math.Max(from, at - count);
        }
    }

    /// <summary>The names of all types and members, as a move map writes them; a field, or a property with a field of its own, once more after the word `field`.</summary>
    public IEnumerable<string> AllNames()
    {
        _unmoved = true;
        string[] types = [.. _md.TypeDefinitions.Where(h => !Numbered(h)).Select(_names.Definition)];
        _unmoved = false;
        var fields = Members.Where(m => m.Key == $"{m.Type}.{m.Name}").Select(m => $"field {m.Type}.{MoveMap.Property(m.Name).Name}");
        return Members.Where(m => m.Name.Length > 0).SelectMany(m => new[] { $"{m.Type}.{m.Name}", m.Key[..(m.Key.LastIndexOf(") : ", StringComparison.Ordinal) + 1)] }).Concat(types).Concat(fields);
    }

    /// <summary>Tells the map which moved members were fields (the base), or which methods still stand at the old place and call the new one (the head).</summary>
    public void Fill()
    {
        if (_isBase)
        {
            foreach (var handle in _md.FieldDefinitions)
                if (_md.GetFieldDefinition(handle) is var field && S(field.Name) is [not '<', ..] name && _map.Moved(_names.Definition(field.GetDeclaringType()), name) is { } to)
                    lock (_map) _map.Fields[$"{to.Type}.{to.Name}"] = Bare(field.DecodeSignature(_names, null));
            foreach (var handle in _md.TypeDefinitions.Where(h => !Numbered(h) && _md.GetTypeDefinition(h).BaseType is { IsNil: false } parent && _names.Type(parent).EndsWith("System.ValueType", StringComparison.Ordinal)))
                lock (_map) _map.Structs[_names.Definition(handle)] = Attributes(handle).Contains("IsReadOnlyAttribute::", StringComparison.Ordinal);
            return;
        }
        foreach (var member in Members.Where(m => !m.Method.IsNil && (_md.GetMethodDefinition(m.Method).Attributes & MethodAttributes.Virtual) == 0))
        {
            var signature = _md.GetMethodDefinition(member.Method).DecodeSignature(_names, null);
            if (ForwarderOf(member.Method) is not { } forwarder || TypeAndName(forwarder.To) is not { } to || _map.Moved(member.Type, member.Name, _names.Signature(signature)) is not { } expected) continue;
            // The whole signature: a cast to the parameter of another overload leaves no instruction. A field must have the type that its accessor gives or takes.
            var same = forwarder.Op.OperandType == OperandType.InlineField
                ? to.Type == expected.Type && MoveMap.Property(to.Name).Name == MoveMap.Property(expected.Name).Name && _md.GetFieldDefinition(_names.OwnField(forwarder.To)!.Value).DecodeSignature(_names, null) == (signature.ParameterTypes is [var given] ? given : signature.ReturnType)
                : to == expected && _names.Signature(_md.GetMethodDefinition(_names.OwnMethod(forwarder.To)!.Value).DecodeSignature(_names, null)) == _names.Signature(signature);
            if (same) lock (_map) _map.Forwarders[Bare(_names.Member(member.Method))] = expected;
        }
    }

    /// <summary>Whether the method stands at an old place of the map and only calls its new one (in the base it is still the code itself).</summary>
    public bool IsForwarder(MethodDefinitionHandle handle) => !_isBase && _map.Forwarders.ContainsKey(Bare(_names.Member(handle)));

    /// <summary>The method that a forwarder calls.</summary>
    public MethodDefinitionHandle Target(MethodDefinitionHandle handle) => ForwarderOf(handle) is { } forwarder && _names.OwnMethod(forwarder.To) is { } to ? to : handle;

    /// <summary>The class and the name of a member of this assembly that a token refers to.</summary>
    public (string Type, string Name)? TypeAndName(EntityHandle handle)
    {
        if (_names.OwnMethod(handle) is { } method) return (_names.Definition(_md.GetMethodDefinition(method).GetDeclaringType()), S(_md.GetMethodDefinition(method).Name));
        return _names.OwnField(handle) is { } field ? (_names.Definition(_md.GetFieldDefinition(field).GetDeclaringType()), S(_md.GetFieldDefinition(field).Name)) : null;
    }

    public Forwarder? ForwarderOf(MethodDefinitionHandle handle)
    {
        if (_forwarders.TryGetValue(handle, out var known)) return known;
        _forwarders[handle] = null; // a property that reads itself
        return _forwarders[handle] = Find();

        Forwarder? Find()
        {
            var method = _md.GetMethodDefinition(handle);
            if (method.RelativeVirtualAddress == 0 || S(method.Name)[0] == '.') return null;
            var signature = method.DecodeSignature(_names, null);
            var code = Decode(handle);
            var il = code.Il.Where(i => i.Op != OpCodes.Nop).ToList();
            // An unoptimized `return` goes through a local: stloc.0, a jump to the next instruction, ldloc.0, ret.
            if (il.Count > 4 && il[^4].Op == OpCodes.Stloc_0 && il[^3].Op == OpCodes.Br_S && (int)il[^3].Operand! == il[^2].Offset && il[^2].Op == OpCodes.Ldloc_0) il.RemoveRange(il.Count - 4, 3);
            var (own, count) = (signature.Header.IsInstance ? 1 : 0, signature.ParameterTypes.Length);
            if (code.Body.ExceptionRegions.Length > 0 || il.Count < count + 2 || il[^1].Op != OpCodes.Ret) return null;
            var last = il[^2];
            if (last.Operand is not EntityHandle to || !(last.Op == OpCodes.Call || last.Op == OpCodes.Callvirt || last.Op == OpCodes.Ldfld || last.Op == OpCodes.Ldsfld || last.Op == OpCodes.Stfld || last.Op == OpCodes.Stsfld)) return null;
            for (var i = 0; i < count; i++) if (Argument(il[il.Count - 2 - count + i]) != own + i) return null;
            if (to.Kind == HandleKind.MethodSpecification
                && !_md.GetMethodSpecification((MethodSpecificationHandle)to).DecodeSignature(_names, null).SequenceEqual(Enumerable.Range(0, signature.GenericParameterCount).Select(i => $"!!{i}"))) return null;
            // What stands before the arguments is what the member is reached on; a static call that is given a field is more than passing on.
            if (il.Count > count + 2 && (last.Op == OpCodes.Ldsfld || last.Op == OpCodes.Stsfld || (last.Op.OperandType == OperandType.InlineMethod && !_names.Shape(to).Instance))) return null;
            var path = own == 1 ? "this" : "";
            for (var i = 0; i < il.Count - 2 - count; i++)
            {
                if (i == 0 && own == 1 ? Argument(il[0]) == 0 : false) continue;
                if (il[i] is not { Operand: EntityHandle step, Op: var op }) return null;
                if (i == 0 ? op != OpCodes.Ldsfld : op != OpCodes.Ldfld && !((op == OpCodes.Call || op == OpCodes.Callvirt) && _names.OwnMethod(step) is { } getter && S(_md.GetMethodDefinition(getter).Name).StartsWith("get_", StringComparison.Ordinal)
                    && IsRead(getter))) return null;
                path += $".{Short(_names.Member(step))}";
            }
            return new(path, last.Op, to);
        }

        bool IsRead(MethodDefinitionHandle getter) => ForwarderOf(getter) is { } read && (read.Op == OpCodes.Ldfld || (_names.OwnMethod(read.To) is { } next && next != getter && IsRead(next)));

        static int? Argument(Instruction i) => i.Op == OpCodes.Ldarg_S || i.Op == OpCodes.Ldarg ? (int)i.Operand! : i.Op.Name is ['l', 'd', 'a', 'r', 'g', '.', >= '0' and <= '3'] name ? name[^1] - '0' : null;
    }

    /// <summary>The name of a member alone.</summary>
    private static string Short(string member) => MoveMap.Property(member[(member.IndexOf("::", StringComparison.Ordinal) + 2)..].Split('(', ' ')[0]).Name;

    [GeneratedRegex(@"(\[[\w.]+\])?\b([A-Z]\w*\.)+(?=[A-Za-z_<])")]
    private static partial Regex Namespace();

    /// <summary>A text for people: without namespaces and assemblies.</summary>
    public static string Readable(string text) => Namespace().Replace(text, "");
}
