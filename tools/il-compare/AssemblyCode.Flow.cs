using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Text.RegularExpressions;

namespace Arcanum.IlCompare;

internal sealed partial class AssemblyCode
{
    /// <summary>
    /// Says what a method may change, by following where every value came from: through locals, closures, lists, results and calls, in any order of
    /// the code. A value is the set of its possible roots. In doubt a value has a root and a call changes what it was given.
    /// </summary>
    /// <param name="focus">The class whose fields are told apart.</param>
    public sealed partial class Flow(IReadOnlyList<AssemblyCode> all, string focus)
    {
        /// <summary>Where a value came from: the receiver ("0"), an argument ("1"..), "static", or something made here (a local "L..", an object "N..").</summary>
        /// <param name="Deep">Not the thing itself but something reached through it.</param>
        /// <param name="Name">The field of the class in focus that it was reached through last.</param>
        public readonly record struct Root(string At, bool Deep = false, string? Name = null)
        {
            public bool Made => At[0] is 'L' or 'N' or 'F' or 'P';
        }

        /// <summary>What a method may change, what it returns, and what is in a new object that it returns.</summary>
        public sealed class Summary { public HashSet<Root> Changes { get; } = []; public HashSet<Root> Returned { get; } = []; public HashSet<Root> Inside { get; } = []; public bool Fresh { get; set; }
            /// <summary>What it puts into an argument or into its receiver.</summary>
            public HashSet<(string Into, Root What)> Kept { get; } = [];
            /// <summary>What still stands in its receiver ("0") or a static field of the class in focus when it is over, by the field of the class in focus when it is known. <see cref="Kept"/> also has what a finally takes out again.</summary>
            public HashSet<(string Into, string? Field, Root What, bool Late)> Left { get; } = [];
        }

        public readonly record struct Method(AssemblyCode Code, MethodDefinitionHandle Handle);

        private sealed record Callee(string Type, string Name, string[] Parameters, bool[] Carrying, bool Void, bool ResultCarries, bool ByReference, bool Instance, Method? Own, bool Changing, bool WritesArguments);

        /// <param name="Type">Empty for a field of generated code: a captured local, a part of a state machine, a cached delegate.</param>
        private sealed record Used(string Type, string Name, bool Carries);

        /// <param name="Moves">For an async or iterator method, the one that holds its code.</param>
        private sealed record Body(Code Code, bool Instance, bool[] Carrying, MethodDefinitionHandle? Moves);

        private readonly Dictionary<Method, Summary> _known = [];
        private readonly Dictionary<Method, HashSet<Method>> _users = [];
        private readonly Queue<Method> _todo = [];
        private readonly HashSet<Method> _waiting = [];
        private readonly Dictionary<Method, Body> _code = [];
        private readonly Dictionary<(AssemblyCode, EntityHandle), Used> _fields = [];
        private readonly Dictionary<(AssemblyCode, EntityHandle), Callee> _callees = [];
        private readonly Dictionary<string, bool> _carries = [];
        private readonly HashSet<string> _asked = [];
        private bool _leaned;
        private readonly Dictionary<Method, Method[]> _bodies = [];
        private readonly Dictionary<string, (AssemblyCode Code, TypeDefinitionHandle Type)> _types = all.SelectMany(c => c._md.TypeDefinitions.Where(t => !c.Numbered(t)).Select(t => (Name: c._names.Definition(t), At: (c, t)))).GroupBy(t => t.Name).ToDictionary(g => g.Key, g => g.First().At, StringComparer.Ordinal);
        private ILookup<string, (AssemblyCode Code, TypeDefinitionHandle Type)>? _below;
        private HashSet<string>? _bases;

        /// <summary>The classes the class in focus is derived from, whose members it has too.</summary>
        private HashSet<string> Bases => _bases ??= [.. Above(focus).Where(n => !n.EndsWith("]System.Object", StringComparison.Ordinal))];

        private IEnumerable<string> Above(string name)
        {
            while (_types.TryGetValue(name, out var at) && at.Code._md.GetTypeDefinition(at.Type).BaseType is { IsNil: false } up) yield return name = NameOnly(at.Code._names.Type(up));
        }

        public Summary Of(Method method)
        {
            var summary = Ask(method, null);
            Settle();
            return summary;
        }

        /// <summary>Reads again what was read while something it calls was not yet known: methods that call each other in a circle.</summary>
        private void Settle()
        {
            while (_todo.TryDequeue(out var next))
            {
                _waiting.Remove(next);
                Solve(next);
            }
        }

        /// <summary>The parameters that a method keeps: puts, itself or by what it calls, into its object, another object of its class that it is given or a static field of its class, also something that the parameter hands out. What a finally takes out of its own object or a static field again is not kept. In doubt all is: by a method without code here, and what goes into the other object, whatever the field and even when a finally takes it out.</summary>
        public IReadOnlyList<string> KeptOf(Method method)
        {
            var kept = LeftBy(method);
            if (_excused.Count == 0 || _checked) return kept;
            // A finally was trusted: does any method of the class copy such a field? Then all is read again without that trust.
            _checked = true;
            var (code, type) = _types[focus];
            foreach (var one in code._md.MethodDefinitions.Where(m => code._md.GetMethodDefinition(m) is { RelativeVirtualAddress: not 0 } d && code.Outermost(d.GetDeclaringType()) == code.Outermost(type) && !code.IsNumbered(m))) Of(new(code, one));
            if (!_copied.Overlaps(_excused)) return kept;
            _known.Clear();
            _users.Clear();
            return LeftBy(method);
        }
        private bool _checked;

        private IReadOnlyList<string> LeftBy(Method method) => method.Code._md.GetMethodDefinition(method.Handle).RelativeVirtualAddress == 0
            ? [.. method.Code.ParametersOf(method.Handle).Select((_, i) => method.Code.ParameterName(method.Handle, i + 1))]
            : [.. Of(method) is var of ? of.Left.Select(k => k.What.At).Concat(of.Kept.Where(k => Number(k.Into) is > 0 and var into && IsOne(method, method.Code.ParametersOf(method.Handle)[into - 1])).Select(k => k.What.At))
                .Select(Number).Where(n => n > 0).Distinct().Select(n => method.Code.ParameterName(method.Handle, n)) : []];

        /// <summary>Whether an argument is an object of the class in focus, by its own type, one above or below it or the bound of a type parameter, or a list of them.</summary>
        private bool IsOne(Method method, string type, HashSet<string>? asked = null)
        {
            var (name, parts) = Ports.Parts(Bare(type));
            asked ??= [];
            // A type parameter may be bound by itself.
            if (name.StartsWith("!!", StringComparison.Ordinal))
                return asked.Add(name) && method.Code._md.GetMethodDefinition(method.Handle).GetGenericParameters().Select(method.Code._md.GetGenericParameter).Where(p => name == $"!!{p.Index}")
                    .SelectMany(p => p.GetConstraints()).Any(c => IsOne(method, method.Code._names.Type(method.Code._md.GetGenericParameterConstraint(c).Type), asked));
            return name == focus || _types.ContainsKey(name) && Bases.Contains(name) || (_family ??= [.. AllBelow(focus)]).Contains(name) || parts.Any(p => IsOne(method, p, asked));
        }
        private HashSet<string>? _family;

        private static int Number(string at) => int.TryParse(at, out var number) ? number : 0;

        /// <summary>The types of this repository that are, at any depth, below a class or an interface.</summary>
        public IReadOnlyList<string> AllBelow(string type)
        {
            var (found, open) = (new List<string>(), new Queue<string>([type]));
            while (open.TryDequeue(out var up))
                foreach (var name in Below[up].Select(t => t.Code._names.Definition(t.Type)).Order(StringComparer.Ordinal))
                    if (!found.Contains(name)) { found.Add(name); open.Enqueue(name); }
            return found;
        }

        /// <summary>A part of the class in focus: what its methods find is named as it looks from there.</summary>
        /// <param name="Methods">The methods of the class and its nested types that stand in the part.</param>
        /// <param name="NameOf">The name of a method of the class: what one outside of the part hands out goes by that, not by the fields it took it from.</param>
        public sealed record Part(IReadOnlySet<MethodDefinitionHandle> Methods, Func<MethodDefinitionHandle, string> NameOf)
        {
            public Dictionary<Method, Summary> Known { get; } = [];
            public Summary Of(Method method) => Known.TryGetValue(method, out var known) ? known : Known[method] = new();
        }

        /// <summary>Tells every use of what the class in focus holds: its field with what is done to it, an inherited member, the object itself given away.</summary>
        public void Read(AssemblyCode code, Part part, Action<string, bool> say)
        {
            Method[] methods = [.. part.Methods.Select(m => new Method(code, m))];
            foreach (var method in methods) Of(method);
            for (var more = true; more;)
            {
                more = false;
                foreach (var method in methods) more |= new Reader(this, method, null, part).Run();
                Settle();
            }
            foreach (var method in methods) new Reader(this, method, say, part).Run();
        }

        private Summary Ask(Method method, Method? user)
        {
            if (!_known.TryGetValue(method, out var summary))
            {
                (_known[method], _users[method]) = (summary = new(), []);
                Solve(method); // what is called comes first
            }
            if (user is { } by) _users[method].Add(by);
            return summary;
        }

        private void Solve(Method method)
        {
            if (!new Reader(this, method, null).Run()) return;
            foreach (var user in _users[method]) if (_waiting.Add(user)) _todo.Enqueue(user);
        }

        /// <summary>A type without its assembly, when it is one of this repository, and without its type arguments.</summary>
        public static string NameOnly(string type)
        {
            var bare = Bare(type);
            return bare.IndexOf('`') is var tick and > 0 && bare.IndexOf('<', tick) is var at and > 0 ? bare[..at] : bare;
        }

        private Callee CalleeOf(AssemblyCode code, EntityHandle handle)
        {
            if (_callees.TryGetValue((code, handle), out var known)) return known;
            var (md, names, arguments, inner) = (code._md, code._names, Array.Empty<string>(), handle);
            if (handle.Kind == HandleKind.MethodSpecification)
            {
                var spec = md.GetMethodSpecification((MethodSpecificationHandle)handle);
                (arguments, inner) = ([.. spec.DecodeSignature(names, null)], spec.Method);
            }
            var (type, name, signature) = inner.Kind == HandleKind.MethodDefinition
                ? md.GetMethodDefinition((MethodDefinitionHandle)inner) is var m ? (names.Type(m.GetDeclaringType()), code.S(m.Name), m.DecodeSignature(names, null)) : default
                : md.GetMemberReference((MemberReferenceHandle)inner) is var r && r.Parent.Kind == HandleKind.MethodDefinition ? ("", code.S(r.Name), r.DecodeMethodSignature(names, null)) : (names.Type(r.Parent), code.S(r.Name), r.DecodeMethodSignature(names, null));
            var ofType = Ports.Parts(type).Parts;
            string Given(string text) => Generic().Replace(text, p => (p.Groups[1].Length > 0 ? arguments : ofType).ElementAtOrDefault(int.Parse(p.Groups[2].Value)) ?? p.Value);
            string[] parameters = [.. signature.ParameterTypes.Select(Given)];
            Method? own = names.OwnMethod(handle) is { } here ? new(code, here) : null;
            if (own is null && _types.TryGetValue(NameOnly(type), out var at) && at.Code != code)
                own = at.Code._md.GetTypeDefinition(at.Type).GetMethods().Where(h => at.Code.NameOf(h) == name && at.Code._md.GetMethodDefinition(h).DecodeSignature(at.Code._names, null) is var s && s.ParameterTypes.Length == signature.ParameterTypes.Length
                    && s.GenericParameterCount == signature.GenericParameterCount).OrderByDescending(h => at.Code._md.GetMethodDefinition(h).DecodeSignature(at.Code._names, null).ParameterTypes.Select(Bare).SequenceEqual(signature.ParameterTypes.Select(Bare))).Select(h => (Method?)new Method(at.Code, h)).FirstOrDefault();
            var (home, result) = (NameOnly(type), Given(signature.ReturnType));
            var isVoid = result.StartsWith("Void", StringComparison.Ordinal);
            return _callees[(code, handle)] = new(home, name, parameters, [.. parameters.Select(Carries)], isVoid, !isVoid && Carries(result), result.EndsWith('&'), signature.Header.IsInstance, own, Changing(home, name, isVoid), Writing().IsMatch(name) || isVoid && !Harmless().IsMatch(name));
        }

        [GeneratedRegex(@"!(!?)(\d+)")]
        private static partial Regex Generic();

        /// <summary>The bodies that may answer a call: the method's own, and those of every type of this repository below its type.</summary>
        private Method[] Bodies(Method method)
        {
            if (_bodies.TryGetValue(method, out var known)) return known;
            var (code, definition) = (method.Code, method.Code._md.GetMethodDefinition(method.Handle));
            var found = new List<Method>();
            if (definition.RelativeVirtualAddress != 0) found.Add(method);
            if ((definition.Attributes & MethodAttributes.Virtual) != 0)
            {
                var (name, count) = (code.NameOf(method.Handle), definition.DecodeSignature(code._names, null).ParameterTypes.Length);
                var (seen, open) = (new HashSet<string>(), new Stack<string>([code._names.Definition(definition.GetDeclaringType())]));
                while (open.TryPop(out var up))
                    foreach (var (c, t) in Below[up])
                    {
                        if (!seen.Add(c._names.Definition(t))) continue;
                        open.Push(c._names.Definition(t));
                        // The class may have the method from its own base.
                        foreach (var (at, type) in Above(c._names.Definition(t)).Where(_types.ContainsKey).Select(n => _types[n]).Prepend((c, t)))
                            found.AddRange(at._md.GetTypeDefinition(type).GetMethods().Where(h => at._md.GetMethodDefinition(h) is { RelativeVirtualAddress: not 0 } d && at.NameOf(h) is var n && (n == name || n.EndsWith($".{name}", StringComparison.Ordinal)) && d.DecodeSignature(at._names, null).ParameterTypes.Length == count).Select(h => new Method(at, h)));
                    }
            }
            return _bodies[method] = [.. found.Distinct()];
        }

        /// <summary>Whether a field of the class in focus has a place for a way back, at any depth: a delegate, an interface, an abstract class, an object of any type. In doubt it has.</summary>
        private bool Holds(string field)
        {
            if (_holds.TryGetValue(field, out var known)) return known;
            var types = Above(focus).Prepend(focus).Where(_types.ContainsKey).Select(n => _types[n]).SelectMany(t => t.Code._md.GetTypeDefinition(t.Type).GetFields().Select(t.Code._md.GetFieldDefinition).Where(f => MoveMap.Property(t.Code.S(f.Name)).Name == field).Select(f => f.DecodeSignature(t.Code._names, null))).ToArray();
            var asked = new HashSet<string>();
            return _holds[field] = types.Length == 0 || types.Any(Can);

            bool Can(string type)
            {
                var (name, parts) = Ports.Parts(Bare(type));
                if (parts.Any(Can)) return true;
                if (!_types.TryGetValue(name, out var at)) return !IsPlain(name) && (parts.Length == 0 || Ports.Delegate().IsMatch(name)); // a list holds what its parts are
                if (at.Code.ShapeOf(name) is Shape.Port or Shape.Delegate) return true;
                return asked.Add(name) && at.Code.ShapeOf(name) != Shape.Data && AllBelow(name).Prepend(name).Any(n => _types[n].Code.FieldTypes(n).Any(Can));
            }
        }
        private readonly Dictionary<string, bool> _holds = [];

        /// <summary>The fields of the class in focus that a piece of code sets to null whatever happens, itself or by a method of the class: as far as it runs without a condition.</summary>
        private HashSet<string> Nulls(Method method, int from = 0)
        {
            var (found, il) = (new HashSet<string>(), CodeOf(method).Code.Il);
            for (var i = from; i < il.Count && il[i].Op.FlowControl is FlowControl.Next or FlowControl.Call; i++)
                if (i > from && il[i - 1].Op == OpCodes.Ldnull && (il[i].Op == OpCodes.Stfld && i > from + 1 && OnThis(i - 2) || il[i].Op == OpCodes.Stsfld) && FieldOf(method.Code, (EntityHandle)il[i].Operand!) is var field && field.Type == focus) found.Add(field.Name);
                else if (il[i].Op == OpCodes.Call && _nulling.Add(method) && CalleeOf(method.Code, (EntityHandle)il[i].Operand!) is { Own: { } own } callee)
                {
                    if (callee.Type == focus && (!callee.Instance || callee.Parameters.Length == 0 && i > from && OnThis(i - 1)) && own.Code._md.GetMethodDefinition(own.Handle).RelativeVirtualAddress != 0) found.UnionWith(Nulls(own));
                    _nulling.Remove(method);
                }
            return found;
            bool OnThis(int at) => CodeOf(method).Instance && il[at].Op == OpCodes.Ldarg_0;
        }
        private readonly HashSet<Method> _nulling = [];
        /// <summary>The fields of the class in focus whose value is also put somewhere else, and those that a finally was trusted with.</summary>
        private readonly HashSet<string> _copied = [], _excused = [];

        /// <summary>The types right below a class or an interface.</summary>
        private ILookup<string, (AssemblyCode Code, TypeDefinitionHandle Type)> Below => _below ??= _types.SelectMany(t => Lines(t.Value.Code, t.Value.Type).Select(up => (up, t.Value))).ToLookup(p => p.up, p => p.Value);

        private static IEnumerable<string> Lines(AssemblyCode c, TypeDefinitionHandle t) => c._md.GetTypeDefinition(t) is var d
                ? d.GetInterfaceImplementations().Select(i => c._md.GetInterfaceImplementation(i).Interface).Concat(d.BaseType.IsNil ? [] : [d.BaseType]).Select(h => NameOnly(c._names.Type(h))) : [];

        /// <summary>Whether something can be changed through a value of this type. Text, numbers and types that hold nothing else, unwritable, cannot.</summary>
        private bool Carries(string type)
        {
            if (type.EndsWith('&')) return true;
            type = Bare(type);
            if (_carries.TryGetValue(type, out var known)) return known;
            if (!_asked.Add(type)) { _leaned = true; return false; } // a type that holds itself: the others decide
            if (_asked.Count == 1) _leaned = false;
            var (name, parts) = Ports.Parts(type);
            bool carries;
            if (type.EndsWith("[]", StringComparison.Ordinal) || type.EndsWith(']')) carries = true;
            else if (Plain().IsMatch(name)) carries = false;
            else if (Unwritable().IsMatch(name)) carries = parts.Any(Carries);
            else if (_types.TryGetValue(name, out var at) && at.Code._md.GetTypeDefinition(at.Type) is var definition && at.Code.ShapeOf(name) is var shape && (shape is Shape.Data or Shape.Record || shape == Shape.Class && (definition.Attributes & TypeAttributes.Sealed) != 0))
                carries = shape != Shape.Data && (parts.Any(Carries) || Above(name).Any(up => _types.ContainsKey(up) && Carries(up)) || definition.GetFields().Select(at.Code._md.GetFieldDefinition).Where(f => (f.Attributes & FieldAttributes.Static) == 0)
                    .Any(f => (f.Attributes & FieldAttributes.InitOnly) == 0 && !at.Code.IsStruct(definition) || Carries(f.DecodeSignature(at.Code._names, null))));
            else carries = true;
            _asked.Remove(type);
            if (carries || !_leaned || _asked.Count == 0) _carries[type] = carries;
            return carries;
        }

        [GeneratedRegex(@"^(Void|Boolean|Char|String|S?Byte|U?Int(16|32|64|Ptr)|Single|Double)$|\]System\.(DateTime|DateTimeOffset|TimeSpan|Guid|Decimal|Half|Range|Index|Version|Type|Threading\.CancellationToken)$|\]Godot\.(Vector\w+|Color|Rect2I?|Transform2D|StringName|NodePath|Rid|Key)$")]
        private static partial Regex Plain();

        [GeneratedRegex(@"\]System\.(Nullable|ValueTuple|Tuple)(`\d+)?$|\]System\.Collections\.(Immutable|Frozen)\.(?!.*Builder)|\]System\.Collections\.Generic\.(IReadOnly\w+|IEnumerable|KeyValuePair)`|\]System\.Linq\.I\w+`|\]System\.ReadOnly(Span|Memory)`")]
        private static partial Regex Unwritable();

        public static bool IsUnwritable(string name) => Unwritable().IsMatch(name);

        /// <summary>A type of another library that holds no state one could share.</summary>
        public static bool IsPlain(string type) => !type.EndsWith(']') && Ports.Parts(type).Name is var name && (Plain().IsMatch(name) || Unwritable().IsMatch(name));

        /// <summary>Code of other libraries, by its name: what returns nothing or is named after a change.</summary>
        private static bool Changing(string type, string name, bool isVoid) => !type.EndsWith("System.Linq.Enumerable", StringComparison.Ordinal) && (!type.Contains("]System.Collections.Immutable.", StringComparison.Ordinal) || type.Contains("Builder", StringComparison.Ordinal))
            && !Harmless().IsMatch(name) && name != "CopyTo" && (isVoid || Change().IsMatch(name) || type.EndsWith("]System.Random", StringComparison.Ordinal));

        private Body CodeOf(Method method)
        {
            if (_code.TryGetValue(method, out var known)) return known;
            var signature = method.Code._md.GetMethodDefinition(method.Handle).DecodeSignature(method.Code._names, null);
            return _code[method] = new(method.Code.Decode(method.Handle), signature.Header.IsInstance, [.. signature.ParameterTypes.Select(Carries)], method.Code.StateMachine(method.Handle));
        }

        private Used FieldOf(AssemblyCode code, EntityHandle handle)
        {
            if (_fields.TryGetValue((code, handle), out var known)) return known;
            if (code._names.OwnField(handle) is { } own && code._md.GetFieldDefinition(own) is var field)
                return _fields[(code, handle)] = new(code.Numbered(field.GetDeclaringType()) || code.Shared(field.GetDeclaringType()) ? "" : code._names.Definition(field.GetDeclaringType()), MoveMap.Property(code.S(field.Name)).Name, Carries(field.DecodeSignature(code._names, null)));
            var reference = code._md.GetMemberReference((MemberReferenceHandle)handle);
            return _fields[(code, handle)] = new(NameOnly(code._names.Type(reference.Parent)), MoveMap.Property(code.S(reference.Name)).Name, Carries(reference.DecodeFieldSignature(code._names, null)));
        }

        [GeneratedRegex(@"^(Throw|Assert|Fail|Print|WriteLine|Dispose$|SetEquals$|get_|GetHashCode$|Equals$)")]
        private static partial Regex Harmless();

        [GeneratedRegex(@"^(set_|add_|remove_|Try)?(Add|Remove|Insert|Push|Pop|Enqueue|Dequeue|Clear|Exchange|CompareExchange|Increment|Decrement|Take|Set|Append|Sort|Reset|Start|Stop|Cancel|Release|Emit|Queue|Restart|Trim|Ensure|Write|Call|Play)(?![a-z])|^(set_|add_|remove_)|OrAdd|^Next")]
        private static partial Regex Change();

        /// <summary>What writes into an array or a span that it is given.</summary>
        [GeneratedRegex("^(Read|Copy|TryCopy|TryWrite|TryFormat|GetBytes|GetChars|GetItems|Receive|Decode|TryDecode|Encode|TryEncode|Fill|Shuffle)")]
        private static partial Regex Writing();

        [GeneratedRegex(@"\[\]$|\]System\.(Span|Memory|ArraySegment)`")]
        private static partial Regex Block();

        /// <summary>What makes a new thing out of what it is given.</summary>
        [GeneratedRegex(@"^(To[A-Z]|Create|Clone|GetEnumerator|New)")]
        private static partial Regex Making();

        [GeneratedRegex("^(First|Last|Single|ElementAt|Max|Min|Aggregate)")]
        private static partial Regex Picking();

        private sealed class Reader(Flow flow, Method start, Action<string, bool>? say, Part? part = null)
        {
            private static readonly HashSet<Root> None = [];
            private readonly Dictionary<string, Dictionary<string, HashSet<Root>>> _cells = [];
            private readonly Dictionary<(Method, int), HashSet<Root>> _arguments = [];
            private readonly Dictionary<Method, HashSet<Root>> _results = [];
            private readonly Dictionary<string, (Callee Runs, HashSet<Root> On)> _functions = [];
            private readonly Dictionary<string, Method> _machines = [];
            /// <summary>Read in this round: lambdas in lambdas would be read again and again.</summary>
            private readonly HashSet<Method> _read = [];
            private readonly HashSet<string> _launched = [];
            private readonly Summary _summary = part?.Of(start) ?? flow._known[start];
            private readonly bool _inFocus = start.Code._names.Definition(start.Code._md.GetMethodDefinition(start.Handle).GetDeclaringType()) == flow.Focus;
            private bool _grew;
            /// <summary>The instruction of the method itself that is read now. What a lambda or a state machine does may happen at any time: after all.</summary>
            private int _here;

            /// <summary>Reads until nothing new comes up. Returns whether the summary grew.</summary>
            public bool Run()
            {
                int Size() => _summary.Changes.Count + _summary.Returned.Count + _summary.Inside.Count + _summary.Kept.Count + _summary.Left.Count + (_summary.Fresh ? 1 : 0);
                var before = Size();
                if (start.Code._md.GetMethodDefinition(start.Handle).RelativeVirtualAddress == 0) return false;
                var method = flow.CodeOf(start);
                if (method.Instance) _arguments[(start, 0)] = [new("0")];
                for (var i = 0; i < method.Carrying.Length; i++) if (method.Carrying[i]) _arguments[(start, i + 1)] = [new($"{i + 1}")];
                do { _grew = false; _read.Clear(); Enter(start); } while (_grew);
                foreach (var root in _results.GetValueOrDefault(start, None))
                    if (!root.Made) _summary.Returned.Add(root);
                    else { _summary.Fresh = true; _summary.Inside.UnionWith(Reached([root])); }
                return Size() > before;
            }

            private HashSet<Root> Cell(string at, string field)
            {
                if (field.Length == 0 && at.LastIndexOf('|') is var bar and > 0) (at, field) = (at[..bar], at[(bar + 1)..]);
                if (!_cells.TryGetValue(at, out var fields)) _cells[at] = fields = [];
                return fields.TryGetValue(field, out var cell) ? cell : fields[field] = [];
            }

            /// <summary>The address of a field, or of any element, of something made here. A struct in a struct in a struct is one thing: it could go on for ever.</summary>
            private static Root Spot(Root root, string field) => root.At[0] is 'L' or 'N' && root.At.Count(c => c == '|') < 3 ? new($"{root.At}|{field}") : root;

            private void Put(HashSet<Root> to, IEnumerable<Root> what) { foreach (var root in what.ToArray()) _grew |= to.Add(root); }

            /// <summary>Everything that can be reached from a value: what is made here is opened, of anything else it is something behind it. What a lambda does was told where it was made.</summary>
            private HashSet<Root> Closure(IEnumerable<Root> value)
            {
                var (seen, todo) = (new HashSet<Root>(), new Stack<Root>(value.Select(r => r.Made ? r : r with { Deep = true })));
                while (todo.TryPop(out var root))
                {
                    if (!seen.Add(root) || !root.Made) continue;
                    foreach (var next in Cell(root.At, "").ToArray()) todo.Push(next);
                    if (_cells.TryGetValue(root.At, out var fields)) foreach (var next in fields.Values.SelectMany(v => v).ToArray()) todo.Push(next);
                }
                return seen;
            }

            /// <summary>What a list or an object of another library may give of what it holds: the things in it, not what those hold themselves.</summary>
            private HashSet<Root> Within(IEnumerable<Root> value)
            {
                var (found, todo) = (new HashSet<Root>(), new Stack<Root>(value));
                while (todo.TryPop(out var root))
                    if (!found.Add(root.Made ? root : root with { Deep = true }) || root.At[0] is not ('L' or 'N')) continue;
                    else if (root.At[0] == 'L' || root.At.Contains('|')) { foreach (var next in Cell(root.At, "")) todo.Push(next); foreach (var next in Cell(root.At, "*")) todo.Push(next); }
                    else { Cell(root.At, ""); foreach (var cell in _cells[root.At].Values) found.UnionWith(cell); }
                found.RemoveWhere(r => r.At[0] == 'L');
                return found;
            }

            /// <summary>What stands in a variable or a field whose address this is.</summary>
            private HashSet<Root> Behind(IEnumerable<Root> address)
            {
                var found = new HashSet<Root>();
                foreach (var root in address)
                    if (!root.Made) found.Add(root with { Deep = true });
                    else { found.UnionWith(Cell(root.At, "")); found.UnionWith(Cell(root.At, "*")); if (_cells[root.At.Split('|')[0]].Any(f => f.Key.Length > 0 && f.Key != "*" && f.Value.Count > 0)) found.Add(root); }
                return found;
            }

            private bool Tells(Callee callee, HashSet<Root> on) => callee.Type == flow.Focus && on.Contains(new("0"));

            /// <summary>
            /// Whether a finally of this method sets the field to null again whatever happens after the instruction that is read now: this stands in its try, or before it with no call and no way out in between.
            /// </summary>
            private bool Cleared(string? field)
            {
                if (field is null || flow._copied.Contains(field)) return false;
                var code = flow.CodeOf(start).Code;
                return code.Body.ExceptionRegions.Any(r => r.Kind == ExceptionRegionKind.Finally && _here < code.At(r.HandlerOffset)
                    && code.Il.Skip(_here + 1).Take(code.At(r.TryOffset) - _here - 1).All(i => i.Op.FlowControl == FlowControl.Next)
                    && flow.Nulls(new(start.Code, start.Handle), code.At(r.HandlerOffset)).Contains(field) && flow._excused.Add(field) is var _);
            }

            /// <summary>Puts values into what is made here, and tells the caller of those that go into something it gave.</summary>
            private void Keep(IEnumerable<Root> into, IEnumerable<Root> what, bool told = false)
            {
                Root[] kept = [.. what.Where(r => r.At[0] != 'L')];
                foreach (var root in into)
                    if (root.Made) { if (root.At[0] is 'L' or 'N') Put(Cell(root.At, root.At[0] == 'L' || root.At.Contains('|') ? "" : "*"), kept.Where(r => r != root)); }
                    else
                    {
                        foreach (var one in Reached(kept)) if (one.At != root.At) _summary.Kept.Add((root.At, one));
                        // A method of the class itself says what it leaves there.
                        if ((root.At == "0" || root is { At: "static", Name: not null }) && !(told && root == new Root("0"))) Leave(root.At, root.Deep ? null : root.Name, what, _here == int.MaxValue);
                    }
            }

            /// <summary>What was not made here among these and in the objects and lambdas made here, with what a lambda took along.</summary>
            private HashSet<Root> Reached(IEnumerable<Root> what)
            {
                var (found, seen, todo) = (new HashSet<Root>(), new HashSet<Root>(), new Stack<Root>(what));
                while (todo.TryPop(out var one))
                    if (!one.Made) found.Add(one);
                    else if (seen.Add(one)) foreach (var inside in Closure([one]).Concat(_functions.TryGetValue(one.At, out var function) ? function.On : None).ToArray()) todo.Push(inside);
                return found;
            }

            /// <summary>Notes what is left in the object or a static field.</summary>
            /// <param name="late">It may be put there after the call: by a lambda or an async method.</param>
            private void Leave(string into, string? field, IEnumerable<Root> what, bool late)
            {
                if (field is not null && !flow.Holds(field)) return;
                var reached = Reached(what);
                // A copy of a field outlives the field.
                foreach (var one in reached) if (one.Name is { } from && from != field) flow._copied.Add(from);
                if (!late && Cleared(field)) return;
                foreach (var one in reached) if (one.At != into) _summary.Left.Add((into, field, one with { Name = null }, late));
            }

            private void Change(IEnumerable<Root> value, string what, bool deep)
            {
                foreach (var root in deep ? Closure(value) : value)
                {
                    if (root.Made) continue;
                    _summary.Changes.Add(new(root.At, deep || root.Deep));
                    if (root.Name is { } name) say?.Invoke(deep || root.Deep ? $"{name}.{what}" : name, true);
                }
            }

            /// <summary>The method itself, or a lambda, a local function or a state machine where it is made or called.</summary>
            private HashSet<Root> Enter(Method method)
            {
                if (!_results.TryGetValue(method, out var result)) _results[method] = result = [];
                if (method.Code._md.GetMethodDefinition(method.Handle).RelativeVirtualAddress == 0 || !_read.Add(method)) return result;
                if (flow.CodeOf(method).Moves is { } moves)
                {
                    var machine = $"N{MetadataTokens.GetToken(moves):X}";
                    _machines[machine] = method;
                    Put(Cell(machine, "<>4__this"), _arguments.GetValueOrDefault((method, 0), None));
                    foreach (var parameter in method.Code._md.GetMethodDefinition(method.Handle).GetParameters().Select(method.Code._md.GetParameter))
                        foreach (var field in new[] { method.Code.S(parameter.Name), $"<>3__{method.Code.S(parameter.Name)}" }) Put(Cell(machine, field), _arguments.GetValueOrDefault((method, parameter.SequenceNumber), None));
                    var moving = new Method(method.Code, moves);
                    if (!_arguments.ContainsKey((moving, 0))) _arguments[(moving, 0)] = [new(machine)];
                    Enter(moving);
                    Put(result, Cell(machine, "<>2__current"));
                }
                else Follow(method, result);
                return result;
            }

            private void Follow(Method method, HashSet<Root> result)
            {
                var (code, instance, _, _) = flow.CodeOf(method);
                var (il, owner) = (code.Il, method.Code);
                var place = $"{MetadataTokens.GetToken(method.Handle):X}";
                var self = instance ? 0 : 1;
                var (stack, incoming, falls, constrained) = (new List<HashSet<Root>>(), new Dictionary<int, List<HashSet<Root>>>(), true, false);

                HashSet<Root> Pop() { if (stack.Count == 0) return None; var top = stack[^1]; stack.RemoveAt(stack.Count - 1); return top; }
                HashSet<Root>[] Take(int count) { var taken = new HashSet<Root>[count]; while (count > 0) taken[--count] = Pop(); return taken; }
                void Jump(int to) => incoming[to] = incoming.TryGetValue(to, out var other) && other.Count == stack.Count ? [.. other.Zip(stack, (a, b) => a.SetEquals(b) ? a : [.. a, .. b])] : [.. stack];

                var outer = _here;
                for (var i = 0; i < il.Count; i++)
                {
                    _here = method == start ? i : int.MaxValue;
                    if (incoming.Remove(i, out var from)) stack = !falls ? from : from.Count == stack.Count ? [.. from.Zip(stack, (a, b) => a.SetEquals(b) ? a : [.. a, .. b])] : stack;
                    else if (!falls) stack = [];
                    falls = true;
                    var (offset, op, operand) = il[i];
                    var name = op.Name!.EndsWith(".s", StringComparison.Ordinal) ? op.Name[..^2] : op.Name;
                    string Local(int slot) => $"L{place}.{slot}";
                    if (Reading.Slot(il[i], "ldarg") is var argument and >= 0) { stack.Add(_arguments.GetValueOrDefault((method, argument + self), None)); continue; }
                    if (Reading.Slot(il[i], "starg") is var set and >= 0) { Give(method, set + self, Pop()); continue; }
                    if (Reading.Slot(il[i], "ldloca") is var address and >= 0) { stack.Add([new(Local(address))]); continue; }
                    if (Reading.Slot(il[i], "ldloc") is var load and >= 0) { stack.Add(Cell(Local(load), "") is var held && _cells[Local(load)].Any(f => f.Key.Length > 0 && f.Value.Count > 0) ? [.. held, new(Local(load))] : held); continue; }
                    if (Reading.Slot(il[i], "stloc") is var store and >= 0) { Put(Cell(Local(store), ""), Pop()); continue; }
                    var to = operand is EntityHandle h ? h : default;
                    switch (name)
                    {
                        case "ldarga":
                            var copy = $"L{place}.a{operand}";
                            Put(Cell(copy, ""), _arguments.GetValueOrDefault((method, (int)operand! + self), None));
                            stack.Add([new(copy)]);
                            continue;
                        case "dup": stack.Add(stack.Count > 0 ? stack[^1] : None); continue;
                        case "castclass" or "isinst" or "box" or "unbox" or "unbox.any" or "volatile." or "readonly." or "tail." or "unaligned.": continue;
                        case "constrained.": constrained = true; continue;
                        case "ret": if (stack.Count > 0) Put(result, Pop()); falls = false; continue;
                        case "throw" or "rethrow" or "endfinally" or "endfilter": falls = false; continue;
                        case "br" or "leave": if (name == "leave") stack.Clear(); Jump(code.At((int)operand!)); falls = false; continue;
                        case "switch": Pop(); foreach (var target in (int[])operand!) Jump(code.At(target)); continue;
                        case "ldftn" or "ldvirtftn":
                            if (name == "ldvirtftn") Pop();
                            var function = $"P{MetadataTokens.GetToken(owner._md, to):X}.{owner._md.GetHashCode()}";
                            _functions.TryAdd(function, (flow.CalleeOf(owner, to), None));
                            stack.Add([new(function)]);
                            continue;
                        case "ldfld" or "ldflda" or "ldsfld" or "ldsflda": stack.Add(Field(owner, to, name[2] == 's' ? null : Pop(), name[^1] == 'a')); continue;
                        case "stfld" or "stsfld":
                            var value = Pop();
                            Store(Field(owner, to, name == "stsfld" ? null : Pop(), address: true), value, flow.FieldOf(owner, to).Name, inside: flow.FieldOf(owner, to).Type.Length > 0);
                            continue;
                        case "stobj" or "cpobj" or ['s', 't', 'i', 'n', 'd', ..]: var stored = Pop(); Store(Pop(), stored, "Value"); continue;
                        case "initobj": Store(Pop(), None, "Value"); continue;
                        case "ldobj" or ['l', 'd', 'i', 'n', 'd', ..]: stack.Add(name == "ldobj" ? flow.Carries(owner._names.Type(to)) ? Behind(Pop()) : Drop(Pop()) : name == "ldind.ref" ? Behind(Pop()) : Drop(Pop())); continue;
                        case "ldelema": Pop(); stack.Add([.. Pop().Select(r => r.Made ? Spot(r, "*") : r with { Deep = true })]); continue;
                        case ['s', 't', 'e', 'l', 'e', 'm', ..]:
                            var (element, _, list) = (Pop(), Pop(), Pop());
                            Store([.. list.Select(r => r.Made ? Spot(r, "*") : r with { Deep = true })], element, "Item", inside: true);
                            continue;
                        case ['l', 'd', 'e', 'l', 'e', 'm', '.', 'r', ..] or "ldelem": Pop(); stack.Add([.. Pop().SelectMany(r => r.Made ? Closure([r]) : [r with { Deep = true }])]); continue;
                        case "newarr": Pop(); stack.Add([new($"N{place}.{offset}")]); continue;
                        case "call" or "callvirt" or "newobj":
                            Call(flow.CalleeOf(owner, to), name == "newobj", constrained, $"N{place}.{offset}");
                            constrained = false;
                            continue;
                        case "calli": foreach (var given in Take(owner._md.GetStandaloneSignature((StandaloneSignatureHandle)to).DecodeMethodSignature(owner._names, null).ParameterTypes.Length + 1)) Change(given, "Invoke", deep: true); stack.Add(None); continue;
                    }
                    if (op.FlowControl == FlowControl.Cond_Branch) { Take(Reading.Count(op.StackBehaviourPop)); Jump(code.At((int)operand!)); continue; }
                    Take(Reading.Count(op.StackBehaviourPop));
                    for (var n = Reading.Count(op.StackBehaviourPush); n > 0; n--) stack.Add(None);
                }
                _here = outer;

                static HashSet<Root> Drop(HashSet<Root> _) => None;

                void Call(Callee callee, bool made, bool byConstraint, string site)
                {
                    var given = Take(callee.Parameters.Length);
                    if (made && given.Length == 2 && given[1].FirstOrDefault(r => r.At[0] == 'P') is { At: not null } pointer)
                    {
                        var value = $"F{pointer.At}@{site}";
                        if (!_functions.TryGetValue(value, out var known)) _functions[value] = known = (_functions[pointer.At].Runs, []);
                        Put(known.On, given[0]);
                        Put(Cell(value, "*"), Launch(value, [.. known.Runs.Parameters.Select(_ => None)], site).Where(r => r.At[0] is not ('F' or 'P'))); // it runs at some time
                        stack.Add([new(value)]);
                        return;
                    }
                    var on = made ? [new(site)] : callee.Instance ? Pop() : None;
                    if (byConstraint) on = [.. on, .. Behind(on)];
                    Handed(callee, given);
                    var back = Launch(callee, on, given, site);
                    if (made) { foreach (var one in given) Put(Cell(site, "*"), one); stack.Add(on); }
                    else if (!callee.Void) stack.Add(callee.ResultCarries ? back : None);
                }
            }

            /// <summary>The object of the class in focus itself given to other code: a way back that has all its members.</summary>
            private void Handed(Callee callee, HashSet<Root>[] given)
            {
                if (!_inFocus || say is null || callee.Own is { } own && own.Code.IsNumbered(own.Handle)) return;
                for (var i = 0; i < given.Length; i++) if (given[i].Contains(new("0"))) say($"this to {callee.Type.Split('.', '/')[^1]}{(callee.Name == ".ctor" ? "" : $".{MoveMap.Property(callee.Name).Name}")}", true);
            }

            private void Give(Method method, int index, IEnumerable<Root> value)
            {
                if (!_arguments.TryGetValue((method, index), out var known)) _arguments[(method, index)] = known = [];
                Put(known, value);
            }

            private HashSet<Root> Launch(string function, HashSet<Root>[] given, string site)
            {
                if (!_launched.Add(function)) return None; // a delegate that runs itself
                try { return Launch(_functions[function].Runs, _functions[function].On, given, site); }
                finally { _launched.Remove(function); }
            }

            private HashSet<Root> Launch(Callee callee, HashSet<Root> on, HashSet<Root>[] given, string site)
            {
                var label = MoveMap.Property(callee.Name).Name;
                if (callee.Name == ".ctor") label = "new";
                if (callee.Own is { } inline && inline.Code.IsNumbered(inline.Handle))
                {
                    if (callee.Instance) Give(inline, 0, on);
                    for (var i = 0; i < given.Length; i++) Give(inline, i + 1, given[i]);
                    return Enter(inline);
                }
                var functions = given.SelectMany(g => g).Where(r => r.At[0] == 'F').Select(r => r.At).Distinct().ToArray();
                var others = given.Where(g => !g.Any(r => r.At[0] == 'F')).ToArray();
                var back = new HashSet<Root>();
                // What a lambda is given by the one that runs it is unknown: anything in reach of the call.
                foreach (var function in functions)
                {
                    HashSet<Root> any = [.. Closure(on.Concat(others.SelectMany(o => o))).Where(r => r.At[0] is not ('F' or 'P'))];
                    back.UnionWith(Launch(function, [.. _functions[function].Runs.Carrying.Select(carries => carries ? any : None)], site));
                }
                if (callee.Name == "Invoke" && (Ports.Delegate().IsMatch(callee.Type) || flow._types.TryGetValue(callee.Type, out var at) && at.Code.ShapeOf(callee.Type) == Shape.Delegate))
                {
                    foreach (var root in on.Where(r => r.At[0] == 'F')) back.UnionWith(Launch(root.At, given, site));
                    if (on.Any(r => r.At[0] != 'F'))
                    {
                        Change(on.Where(r => r.At[0] != 'F'), label, deep: true);
                        foreach (var one in others) Change(one, label, deep: true);
                        back.UnionWith(Closure(on.Where(r => r.At[0] != 'F')));
                    }
                    return back;
                }
                var inherited = flow.Bases.Contains(callee.Type) && (callee.Own is not null || _inFocus && on.Contains(new("0")));
                if (callee.Own is { } own)
                {
                    var bodies = flow.Bodies(own);
                    if (bodies.Length == 0) // an interface that nothing here answers
                    {
                        Change(on, label, deep: true);
                        foreach (var one in given) { Change(one, label, deep: true); Keep(one, given.Append(on).Where(g => !ReferenceEquals(g, one)).SelectMany(g => g)); }
                        Keep(on, given.SelectMany(g => g));
                        back.UnionWith(Closure(given.Append(on).SelectMany(g => g)));
                    }
                    var changes = bodies.Length == 0;
                    foreach (var body in bodies)
                    {
                        var here = part is not null && body.Code == start.Code && part.Methods.Contains(body.Handle);
                        var summary = here ? part!.Of(body) : flow.Ask(body, start);
                        var source = part is not null && !here && callee.Type == flow.Focus ? part.NameOf(own.Handle) : null;
                        // The fields of the class that other code took it from are its affair too.
                        var other = part is not null && !here && callee.Type != flow.Focus ? $"{callee.Type.Split('.', '/')[^1]}.{label}" : null;
                        IEnumerable<Root> Named(Root root) => source is not null && root.At is ("0" or "static") ? on.Where(r => !r.Made).DefaultIfEmpty(new("static")).Select(r => new Root(r.At, true, source)) : root.At == "static" ? [other is null ? root : root with { Name = null }] : (root.At == "0" ? on : given.ElementAtOrDefault(int.Parse(root.At) - 1) ?? None) is var value && !root.Deep && root.Name is null ? value
                            : root.Name is null ? Closure(value) : value.Where(r => !r.Made).Select(r => new Root(r.At, root.Deep, r.Name ?? other ?? root.Name)).Concat(Closure(value.Where(r => r.Made)));
                        foreach (var change in summary.Changes.ToArray())
                        {
                            if (change.At == "static") { _summary.Changes.Add(change); changes = true; continue; }
                            changes |= change.At == "0";
                            var value = change.At == "0" ? on : given.ElementAtOrDefault(int.Parse(change.At) - 1) ?? None;
                            Change(value, label, change.Deep);
                        }
                        foreach (var kept in summary.Kept.ToArray().GroupBy(k => k.Into).Where(k => k.Key != "static")) Keep(kept.Key == "0" ? on : given.ElementAtOrDefault(int.Parse(kept.Key) - 1) ?? None, kept.SelectMany(k => Named(k.What)), told: kept.Key == "0" && Tells(callee, on));
                        foreach (var (into, field, what, late) in summary.Left.ToArray().Where(l => l.Into == "static" ? callee.Type == flow.Focus || flow.Bases.Contains(callee.Type) : Tells(callee, on)))
                            Leave(into, field, Named(what), late || _here == int.MaxValue);
                        back.UnionWith(summary.Returned.ToArray().SelectMany(Named));
                        if (summary.Fresh) { back.Add(new(site)); Put(Cell(site, "*"), summary.Inside.ToArray().SelectMany(Named)); }
                    }
                    // Its own members by way of an interface.
                    if (inherited || _inFocus && callee.Type != flow.Focus && on.Count == 1 && on.Contains(new("0")) && !bodies.Any(b => part is not null && b.Code == start.Code && part.Methods.Contains(b.Handle))) say?.Invoke(label, changes);
                    return back;
                }
                // Another library.
                var changing = callee.Changing;
                if (inherited || _inFocus && on.Count == 1 && on.Contains(new("0")) && !callee.Type.EndsWith("]System.Object", StringComparison.Ordinal)) say?.Invoke(label, changing || !inherited);
                if (callee.Name == "SetResult") foreach (var root in on) if (_machines.TryGetValue(root.At.Split('|')[0], out var machine) && given.Length > 0) Put(_results[machine], given[0]);
                if (callee.Name == ".ctor") Keep(on.Where(r => r.Made), given.SelectMany(g => g)); // a tuple or another struct made in its place
                else if (changing)
                {
                    if (callee.Instance) Change(on, label, deep: false); else foreach (var one in given) Change(one, label, deep: false);
                    Keep(on, given.SelectMany(g => g));
                }
                if (callee.WritesArguments) for (var i = 0; i < given.Length; i++) if (Block().IsMatch(callee.Parameters[i])) { Change(given[i], label, deep: false); Keep(given[i], Closure(on)); }
                var reach = Within(given.Append(on).SelectMany(g => g));
                for (var i = 0; i < given.Length; i++)
                {
                    if (!callee.Parameters[i].EndsWith('&')) continue;
                    Change(given[i], label, deep: false);
                    if (flow.Carries(callee.Parameters[i][..^1])) Keep(given[i], reach);
                }
                if (!callee.ResultCarries) return back;
                if (callee.ByReference) return [.. given.Append(on).SelectMany(g => g).Concat(Behind(on.Where(r => r.At[0] == 'L'))).Where(r => r.At[0] is not ('F' or 'P')).Select(r => r.Made ? r : r with { Deep = true })]; // a place in what it was given, or behind it when that is a span
                var content = reach.Concat(back).ToArray();
                if (callee.Type.EndsWith("System.Linq.Enumerable", StringComparison.Ordinal) && !Picking().IsMatch(callee.Name) || Making().IsMatch(callee.Name)) { Put(Cell(site, "*"), content.Where(r => r.At != site)); return [new(site)]; }
                return [.. content, .. on.Where(r => r.Made)];
            }

            private HashSet<Root> Field(AssemblyCode code, EntityHandle handle, HashSet<Root>? on, bool address)
            {
                var (type, name, carries) = flow.FieldOf(code, handle);
                var (own, inherited) = (type == flow.Focus, flow.Bases.Contains(type));
                if (on is null) return type.Length == 0 ? address ? [new($"Nshared|{name}")] : Cell("Nshared", name) : !address && !carries ? None : [new("static", !address, own || inherited ? name : null)];
                if (inherited && _inFocus) say?.Invoke(name, false);
                if (!address && !carries) return None;
                var (found, seen, todo) = (new HashSet<Root>(), new HashSet<Root>(), new Stack<Root>(on));
                while (todo.TryPop(out var root))
                    if (!seen.Add(root)) continue; // two references may hold each other
                    else if (!root.Made) found.Add(new(root.At, root.Deep || !address, own || inherited ? name : root.Name));
                    else if (address) found.Add(Spot(root, name));
                    else
                    {
                        found.UnionWith(Cell(root.At, name));
                        found.UnionWith(Cell(root.At, "*"));
                        foreach (var inside in Cell(root.At, "")) todo.Push(inside);
                    }
                return found;

            }

            /// <param name="inside">Into a field or an element of an object, also of one made here.</param>
            private void Store(HashSet<Root> address, HashSet<Root> value, string what, bool inside = false)
            {
                foreach (var root in address.Where(r => r.Made)) Put(Cell(root.At, ""), value);
                Keep(address.Where(r => !r.Made), value);
                Change(address, what, deep: false);
                if (_inFocus && value.Contains(new("0")) && address.Any(r => !r.Made || inside)) say?.Invoke($"this to {what}", true);
            }
        }

        public string Focus => focus;

    }

    /// <summary>A lambda or a local function, which is read where it is made or called.</summary>
    private bool IsNumbered(MethodDefinitionHandle handle) => GeneratedNames.IsNumberedMethod(NameOf(handle)) || Numbered(_md.GetMethodDefinition(handle).GetDeclaringType());
}
