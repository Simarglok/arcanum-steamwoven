using System.Globalization;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Arcanum.IlCompare;

/// <summary>One thing a method does: a call, a write, or the place where a condition, a loop or a try begins or ends.</summary>
/// <param name="Field">The field it writes.</param>
/// <param name="Event">The event or signal it subscribes to or leaves.</param>
/// <param name="Handler">For a subscription, the method its delegate names, which is what decides whether `-=` finds it, and the one that runs.</param>
/// <param name="Callee">The method it calls; `On` is the object the call or the write goes to.</param>
/// <param name="Jump">A jump over the steps that follow without a condition.</param>
internal sealed record Step(string Text, string? Field = null, string? Event = null, (string Named, string Runs)? Handler = null, bool Mark = false, bool Jump = false, string? Callee = null, string? On = null);

/// <summary>The steps of a method in the order of its code, its subscriptions with those of its lambdas, the methods of its assembly that may run with it, and what its lambdas do.</summary>
internal sealed record Steps(IReadOnlyList<Step> All, IReadOnlyList<Step> Subscriptions, IReadOnlySet<MethodDefinitionHandle> Calls, IReadOnlyList<Step> InLambdas);

/// <summary>
/// Reads a method as its steps. A method that only passes on, one that exists on one side of the comparison alone and a local function are
/// read as if they stood in the caller, so a call that became a forwarder, or lines that became a method, are the same steps.
/// </summary>
internal sealed partial class AssemblyCode
{
    private readonly Dictionary<MethodDefinitionHandle, Steps> _steps = [];
    private ILookup<MethodDefinitionHandle, MethodDefinitionHandle>? _runs;

    /// <summary>The members of the other side, by their names after the move: what is not among them exists here alone.</summary>
    public IReadOnlySet<string> OtherSide { get; set; } = new HashSet<string>();
    /// <summary>For the port report: a method that only calls another is named itself, not what it calls.</summary>
    public bool KeepCalls { get; set; }
    /// <summary>The methods that were read inside a caller.</summary>
    public HashSet<MethodDefinitionHandle> ReadInCallers { get; } = [];

    public string PlacedName(MethodDefinitionHandle handle) => AsMoved(() => Written(handle));

    public HashSet<string> PlacedNames() => AsMoved(() => _md.MethodDefinitions.Select(h => Written(h)).Concat(_md.FieldDefinitions.Select(h => Written(h))).ToHashSet(StringComparer.Ordinal));

    /// <summary>A member as the steps name it: a property's own field is the property.</summary>
    private string Written(EntityHandle handle)
    {
        var text = Bare(_names.Member(handle));
        if (text.IndexOf("::<", StringComparison.Ordinal) is var at and >= 0 && text.IndexOf(">k__BackingField", at, StringComparison.Ordinal) is var end and >= 0) text = $"{text[..(at + 2)]}{text[(at + 3)..end]}{text[(end + ">k__BackingField".Length)..]}";
        return text;
    }

    private bool OnlyHere(EntityHandle handle) => !OtherSide.Contains(Written(handle));

    public Steps StepsOf(MethodDefinitionHandle handle)
    {
        if (_steps.TryGetValue(handle, out var known)) return known;
        var walk = _walk;
        _walk = new Walk();
        try
        {
            var reading = new Reading(this);
            AsMoved(() => reading.Run(handle, reading.OwnArguments(handle, "this"), reading.All));
            static Step Clean(Step step) => step with { Text = GeneratedNames.WithoutPlaces(NamedBy().Replace(step.Text, "")), Handler = step.Event is not null && NamedBy().Match(step.Text) is { Success: true } by ? (by.Groups[1].Value, by.Groups[2].Value) : null };
            return _steps[handle] = new(reading.All.ConvertAll(Clean), reading.Subscriptions.ConvertAll(Clean), reading.Calls, reading.InLambdas);
        }
        finally { _walk = walk; }
    }

    /// <summary>Behind the method a delegate runs, the one it names: a forwarder is another delegate than the method it calls.</summary>
    [GeneratedRegex("\u0001([^\u0002]*)\u0002([^\u0003]*)\u0003")]
    private static partial Regex NamedBy();

    /// <summary>For an interface method or a virtual one, the methods of this assembly that may answer a call of it.</summary>
    private ILookup<MethodDefinitionHandle, MethodDefinitionHandle> Runs() => _runs ??= Implementations().Distinct().ToLookup(p => p.Item1, p => p.Item2);

    private IEnumerable<(MethodDefinitionHandle, MethodDefinitionHandle)> Implementations()
    {
        string Shape(MethodDefinitionHandle m) => $"{S(_md.GetMethodDefinition(m).Name)}{_names.Signature(_md.GetMethodDefinition(m).DecodeSignature(_names, null))}";
        bool Virtual(MethodDefinitionHandle m) => (_md.GetMethodDefinition(m).Attributes & System.Reflection.MethodAttributes.Virtual) != 0;
        foreach (var handle in _md.TypeDefinitions)
        {
            var type = _md.GetTypeDefinition(handle);
            foreach (var pair in type.GetMethodImplementations().Select(_md.GetMethodImplementation))
                if (_names.OwnMethod(pair.MethodDeclaration) is { } declared && _names.OwnMethod(pair.MethodBody) is { } body) yield return (declared, body);
            var own = type.GetMethods().Where(Virtual).ToLookup(Shape);
            if (own.Count == 0) continue;
            var above = type.GetInterfaceImplementations().Select(i => _md.GetInterfaceImplementation(i).Interface).ToList();
            for (var up = type.BaseType; !up.IsNil && up.Kind == HandleKind.TypeDefinition; up = _md.GetTypeDefinition((TypeDefinitionHandle)up).BaseType) above.Add(up);
            foreach (var parent in above.Where(p => p.Kind == HandleKind.TypeDefinition))
                foreach (var method in _md.GetTypeDefinition((TypeDefinitionHandle)parent).GetMethods().Where(Virtual))
                    foreach (var answer in own[Shape(method)]) yield return (method, answer);
        }
    }

    private MethodDefinitionHandle? StateMachine(MethodDefinitionHandle handle)
    {
        foreach (var attribute in _attributes[handle].Select(_md.GetCustomAttribute).Where(a => _names.Member(a.Constructor).Contains("StateMachineAttribute::", StringComparison.Ordinal)))
        {
            var value = _md.GetBlobReader(attribute.Value);
            value.ReadUInt16();
            if (_typesByReflectionName.TryGetValue(value.ReadSerializedString() ?? "", out var machine)) return _md.GetTypeDefinition(machine).GetMethods().First(m => S(_md.GetMethodDefinition(m).Name) == "MoveNext");
        }
        return null;
    }

    /// <summary>Follows the code of one method with the stack as texts: what is called, on what and with what.</summary>
    private sealed class Reading(AssemblyCode owner)
    {
        private const string Cached = "(cached)", Closure = "(closure)";
        private readonly HashSet<MethodDefinitionHandle> _inside = [];
        private readonly Dictionary<string, EntityHandle> _pointers = [];
        /// <summary>The jumps that leave out the code being read.</summary>
        private readonly List<Step> _left = [];

        public List<Step> All { get; } = [];
        public List<Step> Subscriptions { get; } = [];
        public HashSet<MethodDefinitionHandle> Calls { get; } = [];
        public List<Step> InLambdas { get; } = [];

        public string[] OwnArguments(MethodDefinitionHandle handle, string self)
        {
            var method = owner._md.GetMethodDefinition(handle);
            var signature = method.DecodeSignature(owner._names, null);
            var names = method.GetParameters().Select(owner._md.GetParameter).ToDictionary(p => p.SequenceNumber, p => owner.S(p.Name));
            var given = signature.ParameterTypes.Select((_, i) => names.GetValueOrDefault(i + 1, $"argument {i}"));
            return [.. signature.Header.IsInstance ? given.Prepend(self) : given];
        }

        /// <summary>Adds the steps of a method and returns what it returns.</summary>
        public string Run(MethodDefinitionHandle handle, string[] arguments, List<Step> steps)
        {
            if (owner.StateMachine(handle) is { } machine) { Run(machine, [Closure], steps); return Cap($"{owner.Written(handle)}({string.Join(", ", arguments)})"); }
            if (owner._md.GetMethodDefinition(handle).RelativeVirtualAddress == 0) return "";
            _inside.Add(handle);
            var code = owner.Decode(handle);
            var (il, regions) = (code.Il, code.Body.ExceptionRegions);
            var (stack, incoming, open) = (new List<string>(), new Dictionary<int, List<string>>(), new List<(int To, Step Step, string End)>());
            var (locals, result, falls) = (new Dictionary<int, string>(), new HashSet<string>(), true);
            var changing = il.Where(i => Slot(i, "stloc") >= 0).GroupBy(i => Slot(i, "stloc")).Where(g => g.Count() > 1).Select(g => g.Key).Concat(il.Select(i => Slot(i, "ldloca"))).ToHashSet();
            var loops = il.SelectMany((x, i) => Targets(code, x).Where(t => t <= i)).ToHashSet();
            var handlers = regions.Where(r => r.Kind is ExceptionRegionKind.Catch or ExceptionRegionKind.Filter).SelectMany(r => new[] { code.At(r.HandlerOffset), r.Kind == ExceptionRegionKind.Filter ? code.At(r.FilterOffset) : -1 }).ToHashSet();

            for (var i = 0; i <= il.Count; i++)
            {
                Arrive(i);
                if (i == il.Count) break;
                Do(i, il[i]);
            }
            _inside.Remove(handle);
            return result.Count == 1 ? result.Single() : $"(result of {owner.Written(handle)})";

            void Arrive(int at)
            {
                if (incoming.Remove(at, out var from)) stack = !falls ? from : [.. stack.Zip(from, (a, b) => a == b || b == Cached ? a : a == Cached ? b : Cap($"({a} or {b})"))];
                else if (!falls) stack = handlers.Contains(at) ? ["(exception)"] : [];
                if (loops.Contains(at) || !falls || from is not null) foreach (var slot in changing) locals.Remove(slot);
                falls = true;
                foreach (var jump in open.Where(o => o.To == at).ToArray())
                {
                    open.Remove(jump);
                    _left.Remove(jump.Step);
                    if (jump.Step.Jump && ReferenceEquals(steps.LastOrDefault(), jump.Step)) steps.RemoveAt(steps.Count - 1); // over nothing
                    else steps.Add(new(jump.End, Mark: true));
                }
                foreach (var region in regions)
                {
                    var kind = region.Kind == ExceptionRegionKind.Catch ? $"catch {owner._names.Type(region.CatchType)}" : region.Kind.ToString().ToLowerInvariant();
                    if (code.At(region.HandlerOffset + region.HandlerLength) == at) steps.Add(new($"end of {kind}", Mark: true));
                    if (code.At(region.TryOffset) == at) steps.Add(new($"try, with {kind}", Mark: true));
                    if (code.At(region.HandlerOffset) == at) steps.Add(new(kind, Mark: true));
                }
                if (loops.Contains(at)) steps.Add(new("loop", Mark: true));
            }

            string Pop()
            {
                if (stack.Count == 0) return "(unknown)";
                var top = stack[^1];
                stack.RemoveAt(stack.Count - 1);
                return top;
            }

            string[] Take(int count)
            {
                var taken = new string[count];
                while (count > 0) taken[--count] = Pop();
                return taken;
            }

            void Jump(int from, int to, string? condition)
            {
                incoming[to] = incoming.TryGetValue(to, out var other) && other.Count == stack.Count ? [.. other.Zip(stack, (a, b) => a == b ? a : Cap($"({a} or {b})"))] : [.. stack];
                if (condition is not null && condition.Contains(Cached, StringComparison.Ordinal)) return; // the compiler's cache of a delegate
                if (to <= from) { steps.Add(new(condition is null ? "repeat" : $"repeat if {condition}", Mark: true)); return; }
                var step = new Step(condition is null ? "skip" : $"skip if {condition}", Mark: true, Jump: condition is null);
                steps.Add(step);
                _left.Add(step);
                open.Add((to, step, condition is null ? "end of skip" : $"end of skip if {condition}"));
            }

            void Write(string place, string field, string value) => steps.Add(new(Cap($"{place} = {value}"), field, On: place));

            void Do(int at, Instruction instruction)
            {
                var (_, op, operand) = instruction;
                var name = op.Name!.EndsWith(".s", StringComparison.Ordinal) ? op.Name[..^2] : op.Name;
                if (Slot(instruction, "ldarg") is var argument and >= 0) { stack.Add(arguments.ElementAtOrDefault(argument) ?? "(unknown)"); return; }
                if (Slot(instruction, "starg") is var set and >= 0) { arguments = [.. arguments]; arguments[set] = Pop(); return; }
                if (Slot(instruction, "ldloca") is var address and >= 0) { stack.Add($"ref local {GeneratedNames.WithoutPlaces(code.Locals[address])}"); return; }
                if (Slot(instruction, "ldloc") is var load and >= 0) { stack.Add(locals.GetValueOrDefault(load, $"local {GeneratedNames.WithoutPlaces(code.Locals[load])}")); return; }
                if (Slot(instruction, "stloc") is var store and >= 0) { locals[store] = Pop(); return; }
                switch (name)
                {
                    case "ldarga": stack.Add($"ref {arguments[(int)operand!]}"); return;
                    case "dup": stack.Add(stack.Count > 0 ? stack[^1] : "(unknown)"); return;
                    case "pop": Pop(); return;
                    case "ldstr": stack.Add($"\"{owner.Script(owner._md.GetUserString((UserStringHandle)operand!))}\""); return;
                    case "ldnull": stack.Add("null"); return;
                    case ['l', 'd', 'c', '.', 'i', ..]: stack.Add(operand is null ? name[7..].Replace('m', '-') : $"{operand}"); return;
                    case "ret":
                        if (stack.Count > 0) result.Add(Pop());
                        // Inside a caller only the lines of this method are left out, not the rest of the caller.
                        if (at < il.Count - 1 && _inside.Count > 1) Jump(at, il.Count, null);
                        else if (at < il.Count - 1) { steps.Add(new("return", Mark: true)); _left.Add(steps[^1]); }
                        falls = false;
                        return;
                    case "throw" or "rethrow": steps.Add(new(name == "throw" ? $"throw {Pop()}" : name, Mark: true)); falls = false; return;
                    case "br" or "leave": if (name == "leave") stack.Clear(); Jump(at, code.At((int)operand!), null); falls = false; return;
                    case "endfinally" or "endfilter": stack.Clear(); falls = false; return;
                    case "switch":
                        var on = Pop();
                        foreach (var (target, index) in ((int[])operand!).Select((t, k) => (t, k))) Jump(at, code.At(target), $"{on} is {index}");
                        return;
                    case "ldfld" or "ldflda" or "ldsfld" or "ldsflda": Read((EntityHandle)operand!, name[2] == 's' ? null : Pop(), name[^1] == 'a'); return;
                    case "stfld" or "stsfld":
                        var value = Pop();
                        var target2 = name == "stfld" ? Pop() : null;
                        if (Generated((EntityHandle)operand!)) return; // a captured local or a cached delegate
                        var field = Field((EntityHandle)operand!);
                        Write(target2 is null ? field : $"{Plain(target2)}->{field}", field, value);
                        return;
                    case "initobj": Through(Pop(), "default"); return;
                    case "ldftn" or "ldvirtftn":
                        if (name == "ldvirtftn") Pop();
                        var pointer = $"&{owner._names.Member((EntityHandle)operand!)}";
                        _pointers[pointer] = (EntityHandle)operand!;
                        stack.Add(pointer);
                        return;
                    case "call" or "callvirt" or "newobj": Call(name, (EntityHandle)operand!); return;
                }
                if (op.FlowControl == FlowControl.Cond_Branch) { Jump(at, code.At((int)operand!), $"{name}({string.Join(", ", Take(Count(op.StackBehaviourPop)))})"); return; }
                var taken = Take(op == OpCodes.Calli ? owner._md.GetStandaloneSignature((StandaloneSignatureHandle)(EntityHandle)operand!).DecodeMethodSignature(owner._names, null).ParameterTypes.Length + 1 : Count(op.StackBehaviourPop));
                if (name.StartsWith("stind", StringComparison.Ordinal) || name == "stobj") Through(taken[0], taken[1]);
                else if (name.StartsWith("stelem", StringComparison.Ordinal)) steps.Add(new(Cap($"{taken[0]}[{taken[1]}] = {taken[2]}")));
                else if (op == OpCodes.Calli) { steps.Add(new(Cap($"calli({string.Join(", ", taken)})"))); stack.Add("(result of calli)"); }
                else if (Count(op.StackBehaviourPush) > 0)
                {
                    var with = operand switch { null => "", EntityHandle h => $" {owner._names.Any(h)}", IFormattable f => $" {f.ToString(null, CultureInfo.InvariantCulture)}", _ => $" {operand}" };
                    stack.Add(Cap(taken.Length == 0 ? $"{name}{with}" : $"{name}{with}({string.Join(", ", taken)})"));
                }
            }

            void Through(string address, string value)
            {
                if (address.StartsWith("ref local ", StringComparison.Ordinal)) return; // a local, like stloc
                var place = Plain(address);
                Write(place, place.Split("->")[^1], value);
            }

            void Read(EntityHandle handle, string? on, bool address)
            {
                if (Generated(handle))
                {
                    var name = Short(owner._names.Member(handle));
                    stack.Add(name is "<>4__this" or "<>9" ? "this" : on is null ? Cached : $"{(address ? "ref " : "")}{GeneratedNames.WithoutNumbers(name)}");
                    return;
                }
                // A part of the class that exists on this side only is the class itself: `this._sound.Stop()` is what `this.Stop()` was.
                if (on is not null && owner._names.OwnField(handle) is { } own && owner.OnlyHere(own) && owner.IsOwnType(own)) { stack.Add(Plain(on)); return; }
                var field = Field(handle);
                stack.Add(Cap($"{(address ? "ref " : "")}{(on is null ? "" : $"{Plain(on)}->")}{field}"));
            }

            void Call(string op, EntityHandle handle)
            {
                var (count, instance, isVoid) = owner._names.Shape(handle);
                var given = Take(count);
                var name = owner.Written(handle);
                var method = owner._names.OwnMethod(handle);
                if (op == "newobj")
                {
                    if (given is [var target, ['&', ..] pointer] && _pointers.TryGetValue(pointer, out var points)) { stack.Add(Cap(Handler(points, target))); return; }
                    if (method is { } made && count == 0 && owner.Numbered(owner._md.GetMethodDefinition(made).GetDeclaringType())) { stack.Add(Closure); return; }
                    var text = Cap($"new {name.Split("::")[0]}({string.Join(", ", given)})");
                    if (method is { } constructor) Calls.Add(constructor);
                    steps.Add(new(text, Callee: name, On: "new"));
                    stack.Add($"new {name.Split("::")[0]}({(count > 0 ? ".." : "")})");
                    return;
                }
                var on = instance ? Pop() : null;
                if (method is { } called)
                {
                    if (owner.Runs()[called].ToArray() is [var only] && (owner._md.GetTypeDefinition(owner._md.GetMethodDefinition(called).GetDeclaringType()).Attributes & System.Reflection.TypeAttributes.Interface) != 0) (called, name) = (only, owner.Written(only));
                    if (Inlined(called))
                    {
                        owner.ReadInCallers.Add(called);
                        Calls.Add(called);
                        var returned = Run(called, on is null ? given : [Plain(on), .. given], steps);
                        if (!isVoid) stack.Add(returned);
                        return;
                    }
                    Calls.Add(called);
                    Calls.UnionWith(owner.Runs()[called]);
                }
                var subject = Short(name);
                var accessor = name[(name.IndexOf("::", StringComparison.Ordinal) + 2)..];
                Step step;
                if (count == 1 && isVoid && (accessor.StartsWith("add_", StringComparison.Ordinal) || accessor.StartsWith("remove_", StringComparison.Ordinal)))
                    step = new(Cap($"{(on is null ? "" : $"{Plain(on)}->")}{name.Split("::")[0]}::{subject} {(accessor[0] == 'a' ? "+=" : "-=")} {given[0]}"), Event: $"{name.Split("::")[0]}::{subject}", Callee: name, On: on);
                else
                {
                    var text = Cap($"{(on is null ? "" : $"{Plain(on)}->")}{name.Split('(')[0]}({string.Join(", ", given)})");
                    step = new(text, Event: accessor.StartsWith("Connect(", StringComparison.Ordinal) || accessor.StartsWith("Disconnect(", StringComparison.Ordinal) ? $"signal {given.FirstOrDefault()}" : null, Callee: name, On: on ?? given.FirstOrDefault(g => g.StartsWith("ref ", StringComparison.Ordinal)));
                }
                steps.Add(step);
                if (step.Event is not null) Subscriptions.Add(step with { Text = _left.Count == 0 ? step.Text : $"{step.Text}, left out by: {string.Join("; ", _left.Select(s => s.Text))}" });
                // As a value a call is its name: what it was given stands in its own step, unless it is short. A handler stays visible: `Connect("done", Callable.From(Stop))`.
                if (!isVoid) stack.Add($"{(on is null || count > 0 ? "" : $"{Plain(on)}->")}{name.Split('(')[0]}({(given.Sum(g => g.Length) <= 60 || given.Any(g => g.Contains('\u0001') || g.StartsWith("{ ", StringComparison.Ordinal)) ? string.Join(", ", given) : "..")})");
            }
        }

        private bool Inlined(MethodDefinitionHandle method)
        {
            var definition = owner._md.GetMethodDefinition(method);
            if (definition.RelativeVirtualAddress == 0 || _inside.Contains(method) || owner.S(definition.Name)[0] == '.' || owner.Runs()[method].Any()) return false;
            return owner.ForwarderOf(method) is { } forwarder && (!owner.KeepCalls || forwarder.Op.OperandType == OperandType.InlineField) || GeneratedNames.IsNumberedMethod(owner.S(definition.Name)) || owner.OnlyHere(method);
        }

        /// <summary>What a delegate runs: the method behind every forwarder, or the steps of a lambda.</summary>
        private string Handler(EntityHandle handle, string on)
        {
            on = on is Closure or Cached ? "this" : Plain(on);
            if (owner._names.OwnMethod(handle) is not { } method) return $"{owner.Written(handle)} of {on}";
            var named = $"{owner._names.Definition(owner._md.GetMethodDefinition(method).GetDeclaringType())}::{owner.S(owner._md.GetMethodDefinition(method).Name)}";
            while (owner.ForwarderOf(method) is { } forwarder && !owner.Runs()[method].Any() && owner._names.OwnMethod(forwarder.To) is { } next && next != method) { owner.ReadInCallers.Add(method); method = next; }
            Calls.Add(method);
            if (!Inlined(method)) return $"{owner.Written(method)}\u0001{named}\u0002{owner.Written(method)}\u0003 of {on}";
            owner.ReadInCallers.Add(method);
            var steps = new List<Step>();
            var result = Run(method, OwnArguments(method, on), steps);
            InLambdas.AddRange(steps);
            return $"{{ {string.Join("; ", steps.Select(s => s.Text).Append(result))} }}";
        }

        /// <summary>A field of generated code: a captured local, a part of a state machine, a cached delegate.</summary>
        private bool Generated(EntityHandle handle) => owner._names.OwnField(handle) is { } field && owner._md.GetFieldDefinition(field).GetDeclaringType() is var type && (owner.Numbered(type) || owner.Shared(type));

        private string Field(EntityHandle handle) => owner.Written(handle).Split(" : ")[0];

        private static string Plain(string value) => value.StartsWith("ref ", StringComparison.Ordinal) ? value[4..] : value;

        private static IEnumerable<int> Targets(Code code, Instruction i) => i.Op.OperandType switch
        {
            OperandType.InlineSwitch => ((int[])i.Operand!).Select(code.At),
            OperandType.InlineBrTarget or OperandType.ShortInlineBrTarget => [code.At((int)i.Operand!)],
            _ => [],
        };

        /// <summary>The number of the local or argument an instruction of this kind names, or -1.</summary>
        public static int Slot(Instruction i, string kind) =>
            i.Op.Name is { } name && (name == kind || (name.StartsWith(kind, StringComparison.Ordinal) && name[kind.Length] == '.')) ? i.Operand as int? ?? name[^1] - '0' : -1;

        /// <summary>How many values an instruction takes or gives: Popref_popi_pop1 is three.</summary>
        private static int Count(StackBehaviour behaviour) => behaviour is StackBehaviour.Pop0 or StackBehaviour.Push0 ? 0 : behaviour.ToString().Split('_').Length;

        /// <summary>A long text as its beginning and a number that stands for the whole.</summary>
        private static string Cap(string text)
        {
            if (text.Length <= 300) return text;
            text = GeneratedNames.WithoutPlaces(NamedBy().Replace(text, "")); // before it is cut: a place of two digits would move the cut
            return text.Length <= 300 ? text : $"{text[..200]}... #{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..8]}";
        }
    }

    private bool IsOwnType(FieldDefinitionHandle field)
    {
        _ownTypes ??= _md.TypeDefinitions.Select(_names.Definition).ToHashSet(StringComparer.Ordinal);
        return _ownTypes.Contains(_md.GetFieldDefinition(field).DecodeSignature(_names, null));
    }
    private HashSet<string>? _ownTypes;
}
