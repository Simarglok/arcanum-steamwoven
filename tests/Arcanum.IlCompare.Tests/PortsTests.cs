namespace Arcanum.IlCompare.Tests;

/// <summary>The port report: what counts as a way back, that no regrouping makes it fewer, and what a planned slice uses outside itself.</summary>
[TestClass]
public sealed partial class PortsTests
{
    private const string Ports = """
        using System; using System.Collections.Generic;
        namespace Game;
        public interface IPort { int Cell { get; } void Revise(); void Say(string text); }
        public interface ILook { int Cell { get; } } public interface IDo { void Revise(); void Say(string text); }
        public interface IOuter { IPort Port { get; } Func<int> Count { get; } Action Done { get; } }
        public record Bundle(Func<int> Count, Action Done); public record Everything(IPort Port, Bundle Rest);
        public sealed class Options { public required IPort Port { get; init; } public Func<int>? Count { get; set; } public Action? Done { get; set; } }
        public readonly record struct Pair(Func<int> Count, Action Done);
        public record Limits(int Most, int Least); public sealed class Peer { public void Work() { } } public sealed class Later { private Action? _a; public void Set(IPort p) => _a = () => p.Revise(); public void Go() => _a?.Invoke(); } public sealed class Job(IPort port, Limits limits) { public Limits Limits { get; private set; } = limits; public void Do() { port.Revise(); Limits = new(port.Cell, 1); } }
        public record Upper(IPort Port, Func<int> Count); public record Lower(IPort Port, Func<int> Count, Action Done) : Upper(Port, Count);
        public class OptionsBase { public IPort? Port { get; set; } public Func<int>? Count { get; set; } } public sealed class OptionsBelow : OptionsBase { public Action? Done { get; set; } }
        public sealed class OptionsThatWork { public IPort? Port { get; set; } public Func<int>? Count { get; set; } public Action? Done { get; set; } public bool Ready() => Port != null; }
        public interface IGiver { IPort Port(); Func<int> Count(); Action Done(); } public delegate IPort GivePort();
        public abstract class PortClass { public abstract int Cell { get; } public abstract void Revise(); public abstract void Say(string text); }
        public class PartBase { protected IPort? Port { get; set; } protected Func<int>? Count; public void Attach(Action done) { } }
        public readonly struct Hidden { private readonly IPort _port; private readonly Func<int> _count; private readonly Action _done; public Hidden(IPort p, Func<int> c, Action d) { _port = p; _count = c; _done = d; } public void Do() { _port.Revise(); _done(); _count(); } }
        public sealed class Hooks { public Func<int>? Count { get; set; } public Action? Done { get; set; } public IPort? Port { get; set; } }
        public sealed class Flagged { public Func<int>? Count { get; set; } public event Action? Done; public bool On { get; set; } public void Run() => Done?.Invoke(); } public record Loose { public Func<int>? Count { get; set; } public IPort? Port { get; set; } public Action? Done { get; set; } }
        public interface IAttach { void Attach(IPort port, Func<int> count, Action done); } public record Mixed(int A, int B, int C, int D); public record MixedOut(Mixed M);
        public record OldBox(Peer Owner); public interface IOldBox { Peer Owner { get; } } public readonly struct OldStruct { private readonly Peer _old; public OldStruct(Peer old) { _old = old; } public void Do() => _old.Work(); }

        """;

    private static IReadOnlyList<string> Class(string members)
    {
        using var code = Fixture.Code([new("A.cs", $"{Ports}public sealed class Part {{ {members} }}")]);
        return new Ports([code], Path.GetTempPath()).Report("Game.Part", 10);
    }

    /// <summary>What it keeps and what is passed to it with calls.</summary>
    private static (int Kept, int Passed) Both(IReadOnlyList<string> report) => Numbers().Match(report[0]) is { Success: true } m ? (int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value)) : throw new AssertFailedException(report[0]);

    [System.Text.RegularExpressions.GeneratedRegex(@": (\d+) ways back kept \(limit [^)]*\), (\d+) passed with calls")]
    private static partial System.Text.RegularExpressions.Regex Numbers();

    private static int Sum(string members) => Both(Class(members)) is var (kept, passed) ? kept + passed : 0;

    [TestMethod]
    [DataRow("public Part(IPort port, Func<int> count, Action done) { }", DisplayName = "a port of three members and two delegates")]
    [DataRow("public Part(IPort port, Bundle rest) { }", DisplayName = "the delegates in a record")]
    [DataRow("public Part(IPort port, Pair rest) { }", DisplayName = "the delegates in a struct")]
    [DataRow("public Part(Everything all) { }", DisplayName = "all of it in a record of records")]
    [DataRow("public Part(ILook look, IDo act, Func<int> count, Action done) { }", DisplayName = "the port cut in two")]
    [DataRow("public Part(IOuter port) { }", DisplayName = "a port that hands out the port")]
    [DataRow("public Part(Options options) { }", DisplayName = "a class of settable members")]
    [DataRow("public Part((IPort Port, Func<int> Count, Action Done) all) { }", DisplayName = "a tuple")]
    [DataRow("public Part(Lazy<IPort> port, IReadOnlyList<Func<int>> counts, Action[] done) { }", DisplayName = "behind other types")]
    [DataRow("public Part(Func<IPort> port, Func<int> count) { }", DisplayName = "a delegate that returns the port: one more for itself")]
    [DataRow("public IPort? Port { get; set; } internal Func<int>? Count; public required Action Done { private get; init; }", DisplayName = "set from outside instead of given")]
    [DataRow("public void Attach(IPort port, Func<int> count) { } public event Action? Done;", DisplayName = "handed to a method, and an event")]
    [DataRow("public Part(Lower all) { }", DisplayName = "a record that inherits them")]
    [DataRow("public Part(OptionsBelow options) { }", DisplayName = "a class that inherits them")]
    [DataRow("public Part(OptionsThatWork options) { }", DisplayName = "a class of them with a method")]
    [DataRow("public Part(IGiver port) { }", DisplayName = "methods that hand them out")]
    [DataRow("public Part(GivePort port, Func<int> count, Action done) { }", DisplayName = "a named delegate that hands out the port")]
    [DataRow("public Part(PortClass port, Func<int> count, Action done) { }", DisplayName = "an abstract class as the port")]
    [DataRow("public void Attach<T>(T port, Func<int> count, Action done) where T : IPort { }", DisplayName = "a type parameter bound to the port")]
    [DataRow("public Hooks Hooks { get; } = new();", DisplayName = "an object of them that others fill")]
    [DataRow("public Loose Hooks { get; } = new();", DisplayName = "a record of them that others fill")]
    [DataRow("public List<Action> A { get; } = []; public Dictionary<int, IPort> B { get; } = []; internal readonly Func<int>[] C = [];", DisplayName = "lists that others fill")]
    [DataRow("private Part(IPort port, Func<int> count, Action done) { } public static Part Create(Everything all) => new(all.Port, all.Rest.Count, all.Rest.Done);", DisplayName = "a private constructor")]
    [DataRow("private IPort? _p; public static Part Create(IPort port, Func<int> count, Action done) => new() { _p = port };", DisplayName = "a method that makes one")]
    [DataRow("public Part(Hidden all) { }", DisplayName = "a struct that keeps them to itself")]
    public void Regrouping_does_not_lower_the_number(string members) => Assert.IsGreaterThanOrEqualTo(5, Sum(members), string.Join('\n', Class(members)));

    private const string Kept = "Cell, Revise, Say";

    [TestMethod]
    [DataRow("private readonly IPort _p; public Part(IPort port) { _p = port; }", "constructor(port)", DisplayName = "given to the constructor")]
    [DataRow("public IPort? Port { private get; set; }", "Port", DisplayName = "a member that is set")]
    [DataRow("private IPort? _p; public void Attach(IPort port) { _p = port; }", "Attach(port)", DisplayName = "put into a field")]
    [DataRow("private static IPort? _p; public void Attach(IPort port) { _p = port; }", "Attach(port)", DisplayName = "put into a static field")]
    [DataRow("private static IPort? _p; public void Attach(IPort port) => Put(port); private static void Put(IPort port) => _p = port;", "Attach(port)", DisplayName = "put into a static field by a static method")]
    [DataRow("private IPort? _p; public void Attach(IPort port) => Put(port); private void Put(IPort port) => _p = port;", "Attach(port)", DisplayName = "by a method it calls")]
    [DataRow("private readonly List<object> _all = []; public void Attach(IPort port) => _all.Add(port);", "Attach(port)", DisplayName = "in a list")]
    [DataRow("private Action? _later; public void Attach(IPort port) => _later = () => port.Revise();", "Attach(port)", DisplayName = "in a lambda")]
    [DataRow("private Action? _later; public void Attach(IPort port) => Put(() => port.Revise()); private void Put(Action later) => _later = later;", "Attach(port)", DisplayName = "in a lambda given to another method")]
    [DataRow("private Upper? _box; public void Attach(IPort port) => Put(new Upper(port, () => 1)); private void Put(Upper box) => _box = box;", "Attach(port)", DisplayName = "in an object given to another method")]
    [DataRow("private readonly List<Action> _all = []; public void Attach(IPort port) { var made = new List<Action> { port.Revise }; _all.AddRange(made); }", "Attach(port)", DisplayName = "as a method of it, in a list made here")]
    [DataRow("private (int N, IPort P)? _pair; public void Attach(IPort port) { var pair = (1, port); _pair = pair; }", "Attach(port)", DisplayName = "in a tuple")]
    [DataRow("private IPort? _p; public void Attach(IPort port) { _p = port; try { port.Revise(); } catch { _p = null; } }", "Attach(port)", DisplayName = "taken out only when the call fails")]
    [DataRow("private IPort? _p; public async System.Threading.Tasks.Task Attach(IPort port) { await System.Threading.Tasks.Task.Yield(); _p = port; }", "Attach(port)", DisplayName = "in an async method")]
    [DataRow("private readonly Later _l = new(); public void Attach(IPort port) => _l.Set(port);", "Attach(port)", DisplayName = "in a lambda that a helper object makes")]
    [DataRow("private Action? _a; public void Attach(IPort port) => _a = Wrap(port); private static Action Wrap(IPort p) => () => p.Revise();", "Attach(port)", DisplayName = "in a lambda that a method hands out")]
    [DataRow("private readonly List<Action> _q = []; public void Attach(IPort port) => Queue(_q, port); private static void Queue(List<Action> q, IPort p) => q.Add(() => p.Revise());", "Attach(port)", DisplayName = "in a lambda put into a list by a method")]
    [DataRow("private IPort? _t, _k; public void Run(IPort port) { _t = port; try { _k = _t; } finally { _t = null; } }", "Run(port)", DisplayName = "copied to a second field before the finally")]
    [DataRow("private IPort? _t, _k; public void Run(IPort port) { _t = port; try { Go(); } finally { _t = null; } } private void Go() => _k = _t;", "Run(port)", DisplayName = "copied by a method called in the try")]
    [DataRow("private IPort? _t, _k; public void Run(IPort port) { _t = port; try { Go(); } finally { _t = null; } } private IPort? Now() => _t; private void Go() => _k = Now();", "Run(port)", DisplayName = "copied by way of a method that hands it out")]
    [DataRow("private IPort? _t; public void Run(IPort port) { try { _ = Go(port); } finally { _t = null; } } private async System.Threading.Tasks.Task Go(IPort p) { await System.Threading.Tasks.Task.Yield(); _t = p; }", "Run(port)", DisplayName = "put in by an async method after the finally")]
    [DataRow("private IPort? _t; public void Run(IPort port, Part o) { _t = port; try { port.Revise(); } finally { o._t = null; } }", "Run(port)", DisplayName = "taken out of another object")]
    [DataRow("private IPort? _t; public void Run(IPort port) { _t = port; port.Revise(); try { port.Revise(); } finally { _t = null; } }", "Run(port)", DisplayName = "a call before the try that may fail")]
    [DataRow("private IPort? _p; public void Attach(IPort port) { Run(port); _p = port; } public void Run(IPort port) => port.Revise();", "Attach(port)", DisplayName = "kept by one method and passed to another: kept")]
    [DataRow("private IPort? _p; public void Run(IPort port) { _p = port; port.Revise(); _p = null; }", "Run(port)", DisplayName = "taken out again, but not when the call fails")]
    [DataRow("private IPort? _p; public void Run(IPort port) { try { port.Revise(); } finally { _p = null; } _p = port; }", "Run(port)", DisplayName = "put in after the finally")]
    [DataRow("private IPort? _p; public void Run(IPort port, int n) { _p = port; if (n > 1) return; try { port.Revise(); } finally { _p = null; } }", "Run(port)", DisplayName = "a way out before the try")]
    [DataRow("private IPort? _p; public void Run(IPort port, int n) { _p = port; try { port.Revise(); } finally { if (n > 1) _p = null; } }", "Run(port)", DisplayName = "taken out on a condition only")]
    [DataRow("private IPort? _p, _q; public void Run(IPort port) { _p = port; _q = port; try { port.Revise(); } finally { _p = null; } }", "Run(port)", DisplayName = "taken out of one of two fields")]
    public void What_a_class_keeps_counts_against_the_limit(string members, string by)
    {
        var report = Class(members);
        Assert.AreEqual((3, 0), Both(report), string.Join('\n', report));
        Assert.AreEqual($"  kept, 3 by {by}: IPort: {Kept}", report[1]);
    }

    [TestMethod]
    [DataRow("public void Run(IPort port) => port.Revise();", DisplayName = "used by the call")]
    [DataRow("private int _n; public void Run(IPort port) => _n = port.Cell;", DisplayName = "an answer of it is kept, not itself")]
    [DataRow("private Limits? _l; public void Run(IPort port) { var made = new Job(port, new(1, 2)); made.Do(); _l = made.Limits; }", DisplayName = "data of an object that had it")]
    [DataRow("public void Run(IPort port) => Go(port); private static void Go(IPort port) { var all = new List<IPort> { port }; all[0].Revise(); }", DisplayName = "in a list made by the call")]
    [DataRow("private IPort? _p; public void Run(IPort port) { _p = port; try { Go(); } finally { _p = null; } } private void Go() => _p!.Revise();", DisplayName = "in a field that a finally sets back")]
    [DataRow("private IPort? _p; public void Run(IPort port) { Begin(port); try { Go(); } finally { End(); } } private void Begin(IPort port) => _p = port; private void End() => _p = null; private void Go() => _p!.Revise();", DisplayName = "the same by methods of its own")]
    public void What_is_only_passed_with_a_call_is_printed_beside_the_limit(string members)
    {
        var report = Class(members);
        Assert.AreEqual((0, 3), Both(report), string.Join('\n', report));
        Assert.AreEqual($"  passed, 3 by Run(port): IPort: {Kept}", report[1]);
    }

    [TestMethod]
    [DataRow("private static IPort? _s; public static void Run(IPort port) => _s = port;", DisplayName = "in a static field of the base")]
    [DataRow("private static IPort? _s; public static void Run(IPort port) => Put(port); private static void Put(IPort port) => _s = port;", DisplayName = "in a static field of the base by a method it calls")]
    [DataRow("private int _n; private IPort? _o; public static void Run(Up up, IPort port) => up._o = port;", DisplayName = "in an object by the type of the base")]
    public void What_a_static_method_of_the_base_class_keeps_counts(string members)
    {
        using var code = Fixture.Code([new("A.cs", $"{Ports}public class Up {{ {members} }} public sealed class Part : Up {{ }}")]);
        var report = new Ports([code], Path.GetTempPath()).Report("Game.Part", 10);
        Assert.AreEqual((3, 0), Both(report), string.Join('\n', report));
    }

    [TestMethod]
    [DataRow("public interface INode<T> { void Hold(IPort p); }", "public static void Run<T>(T node, IPort port) where T : INode<T> => node.Hold(port);", DisplayName = "a type parameter bound by itself")]
    [DataRow("", "public static void Run(System.IO.MemoryStream node, IPort port) => node.BeginRead([], 0, 0, _ => port.Revise(), null);", DisplayName = "an object of a base class of another library")]
    public void What_goes_into_an_object_of_another_class_is_passed(string others, string members)
    {
        using var code = Fixture.Code([new("A.cs", $"{Ports}{others} public class Part : System.IO.MemoryStream {{ {members} }}")]);
        var report = new Ports([code], Path.GetTempPath()).Report("Game.Part", 10);
        Assert.Contains($"  passed, 3 by Run(port): IPort: {Kept}", report, string.Join('\n', report));
    }

    /// <summary>A static class is never made: all it is given comes with calls of its static methods.</summary>
    [TestMethod]
    [DataRow("static", "public static void Run(IPort port, Func<int> count) { port.Revise(); count(); }", 0, 4, DisplayName = "used by the call")]
    [DataRow("static", "private static IPort? _p; private static Func<int>? _c; public static void Run(IPort port, Func<int> count) { _p = port; _c = count; }", 4, 0, DisplayName = "put into static fields")]
    [DataRow("static", "private static Action? _a; public static void Run(IPort port, Func<int> count) => _a = () => { port.Revise(); count(); };", 4, 0, DisplayName = "in a lambda in a static field")]
    [DataRow("static", "private static IPort? _p; public static void Run(IPort port, Func<int> count) { _p = port; try { count(); } finally { _p = null; } }", 0, 4, DisplayName = "in a static field that a finally sets back")]
    [DataRow("static", "private static void Run(IPort port, Func<int> count) { port.Revise(); count(); }", 0, 0, DisplayName = "a private one is nobody's to call")]
    [DataRow("sealed", "public static void Run(IPort port, Func<int> count) { port.Revise(); count(); }", 0, 4, DisplayName = "a static method of a class that is made")]
    [DataRow("sealed", "private int _n; private IPort? _p; private Func<int>? _c; public static void Run(Part part, IPort port, Func<int> count) { part._p = port; part._c = count; }", 4, 0, DisplayName = "put into an object of the class that it is given")]
    [DataRow("sealed", "private int _n; private IPort? _p; private Func<int>? _c; public static void Run(IReadOnlyList<Part> parts, IPort port, Func<int> count) { parts[0]._p = port; parts[0]._c = count; }", 4, 0, DisplayName = "put into one of a list of them")]
    [DataRow("sealed", "private int _n; private IPort? _p; private Func<int>? _c; public static void Run(Part[] parts, IPort port, Func<int> count) { parts[0]._p = port; parts[0]._c = count; }", 4, 0, DisplayName = "put into one of an array of them")]
    [DataRow("", "private int _n; private IPort? _p; private Func<int>? _c; public sealed class Sub : Part { } public static void Run(Sub part, IPort port, Func<int> count) { ((Part)part)._p = port; ((Part)part)._c = count; }", 4, 0, DisplayName = "put into an object of a class below")]
    [DataRow("", "private int _n; private IPort? _p; private Func<int>? _c; public static void Run<T>(T part, IPort port, Func<int> count) where T : Part { part._p = port; part._c = count; }", 4, 0, DisplayName = "put into an object by a type parameter")]
    [DataRow("sealed", "private int _n; private IPort? _p; private Func<int>? _c; public static void Run(Part part, IPort port, Func<int> count) { part._p = port; part._c = count; try { port.Revise(); } finally { part._p = null; part._c = null; } }", 4, 0, DisplayName = "taken out of the given object by a finally: kept, in doubt")]
    public void What_a_static_method_is_given_counts(string kind, string members, int kept, int passed)
    {
        using var code = Fixture.Code([new("A.cs", $"{Ports}public {kind} class Part {{ {members} }}")]);
        var report = new Ports([code], Path.GetTempPath()).Report("Game.Part", 10);
        Assert.AreEqual((kept, passed), Both(report), string.Join('\n', report));
        if (kept + passed > 0) Assert.AreEqual($"  {(kept > 0 ? "kept" : "passed")}, 3 by Run(port): IPort: {Kept}", report[1]);
    }

    [TestMethod]
    [DataRow("public sealed class Old : IPort { public int Cell => 1; public void Revise() { } public void Say(string text) { } }", " (leads back to Old)", DisplayName = "the old class answers it")]
    [DataRow("public sealed class Old { } public interface IOld { } public sealed class Mid(Old old) : IOld { public Old O => old; } public sealed class Host(IOld mid) : IPort { public int Cell => mid.GetHashCode(); public void Revise() { } public void Say(string text) { } }", " (leads back to Old through Host, Mid)", DisplayName = "through what answers it")]
    [DataRow("public sealed class Old { } public sealed class Host : IPort { public int Cell => 1; public void Revise() { } public void Say(string text) { } }", "", DisplayName = "another class answers it")]
    public void A_passed_interface_that_leads_back_to_the_old_class_is_marked(string others, string mark)
    {
        using var code = Fixture.Code([new("A.cs", $"{Ports}{others} public sealed class Part {{ public void Run(IPort port) => port.Revise(); }}")]);
        Assert.AreEqual($"  passed, 3 by Run(port): IPort{mark}: {Kept}", new Ports([code], Path.GetTempPath()) { Owners = ["Game.Old"] }.Report("Game.Part", 10)[1]);
    }

    [TestMethod]
    public void A_planned_cut_says_the_same_two_numbers_as_the_class_it_becomes()
    {
        const string port = "public interface IHost { int Cell { get; } void Say(); } public interface IWorld { void Go(); void Stay(); void Leave(); }";
        const string body = "private IHost? _kept; public System.Action? Hook { get; set; } public void Attach(IHost host) => _kept = host; private void Run(IWorld world) { world.Go(); _kept?.Say(); Hook?.Invoke(); } private void Alone(IOther other) => other.Do();";
        const string main = $"namespace Game; {port} public interface IOther {{ void Do(); }} public partial class Owner : IWorld {{ public void Go() {{ }} public void Stay() {{ }} public void Leave() {{ }} public void Use() => Run(this); }}";
        var folder = Directory.CreateTempSubdirectory("arc-ports-").FullName;
        try
        {
            string part = $"namespace Game; public partial class Owner {{\n{body.Replace("; ", ";\n")}\n}}";
            File.WriteAllText(Path.Combine(folder, "Part.cs"), part);
            using var code = Fixture.Code([new("Main.cs", main), new("Part.cs", part)]);
            var slice = new Ports([code], folder).Report(new("part", "Game.Owner", 10, ["Part.cs"], new HashSet<string>()));
            Assert.AreEqual((3, 3), Both(slice), string.Join('\n', slice));
            string[] given = ["  kept, 1 by Hook: Action: Hook", "  kept, 2 by Attach(host): IHost: Cell, Say", "  passed, 3 by Run(world): IWorld (leads back to Owner): Go, Stay, Leave"];
            Assert.AreEqual(string.Join('\n', given), string.Join('\n', slice.Skip(3).Take(3)));
            using var cut = Fixture.Code([new("Main.cs", main.Replace("Run(this)", "GetHashCode()")), new("Cut.cs", $"namespace Game; public sealed class Cut {{ {body.Replace("private void Run", "internal void Run")} }}")]);
            var made = new Ports([cut], folder) { Owners = ["Game.Owner"] }.Report("Game.Cut", 10);
            Assert.AreEqual(Both(slice), Both(made));
            Assert.AreEqual(string.Join('\n', given), string.Join('\n', made.Skip(1).Take(3)));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [TestMethod]
    public void Plain_data_counts_in_a_record_and_a_class_with_methods_is_named_whole()
    {
        Assert.AreEqual(2, Sum("public Part(Limits limits, int one, string two) { }"));
        var report = Class("public Part(Peer peer) { } private Func<int>? _own; public static void Help(Action a) { }");
        Assert.StartsWith("class Game.Part: 0 ways back kept", report[0]);
        Assert.Contains("also given, whole classes: Peer", report[^1]);
        Assert.StartsWith("class Game.Part: 6 ways back kept (limit 5, 1 over), 0 passed with calls", Fixtured("public Part(IPort port, Bundle rest, Action more) { }"));
        static string Fixtured(string members) { using var code = Fixture.Code([new("A.cs", $"{Ports}public sealed class Part {{ {members} }}")]); return new Ports([code], Path.GetTempPath()).Report("Game.Part", 5)[0]; }
    }

    [TestMethod]
    public void A_member_of_an_interface_alone_counts()
    {
        using var code = Fixture.Code([new("A.cs", $"{Ports}public sealed class Part : IAttach {{ void IAttach.Attach(IPort port, Func<int> count, Action done) {{ }} }}")]);
        Assert.StartsWith("class Game.Part: 0 ways back kept (limit 10), 5 passed with calls", new Ports([code], Path.GetTempPath()).Report("Game.Part", 10)[0]);
    }

    [TestMethod]
    [DataRow("public Part(Mixed m) { }")]
    [DataRow("public Part(MixedOut m) { }")]
    [DataRow("public Part((int A, int B, int C, int D) m) { }")]
    [DataRow("public Part(Lazy<Mixed> m) { }")]
    [DataRow("public Part(Mixed m) { } public Mixed? Now { get; set; }")]
    public void Plain_data_given_to_the_constructor_counts_however_it_is_wrapped(string members) => Assert.AreEqual(4, Sum(members));

    [TestMethod]
    public void A_class_with_state_that_others_can_put_a_way_back_into_is_named()
    {
        Assert.AreEqual("  also given, whole classes: Flagged", Class("public Flagged Hooks { get; } = new();")[^1]);
        Assert.HasCount(1, Class("public Peer Peer { get; } = new(); public Limits Limits { get; } = new(1, 2); public Action? Done { get; } public IPort? Port { get; }"));
    }

    [TestMethod]
    public void State_of_other_libraries_is_named()
    {
        var report = Class("public Part(List<int> a, int[] b, System.Text.StringBuilder c, IProgress<int> d, IReadOnlyList<int> e, string f) { }");
        Assert.StartsWith("class Game.Part: 0 ways back kept", report[0]);
        Assert.AreEqual("  also given, state of other libraries: Int32[], List`1, IProgress`1, StringBuilder", report[^1]);
    }

    [TestMethod]
    public void What_the_base_class_is_given_counts()
    {
        using var code = Fixture.Code([new("A.cs", $"{Ports}public sealed class Part : PartBase {{ }}")]);
        Assert.StartsWith("class Game.Part: 4 ways back kept (limit 10), 1 passed with calls", new Ports([code], Path.GetTempPath()).Report("Game.Part", 10)[0]);
    }

    [TestMethod]
    [DataRow("public Part(OldBox box) { }")]
    [DataRow("public Part(IOldBox box) { }")]
    [DataRow("public Part(OldStruct box) { }")]
    [DataRow("public Part(IOldBox box, Peer direct) { }")]
    [DataRow("public Part(System.Func<OldBox> box) { }")]
    public void A_whole_class_is_named_however_it_is_wrapped(string members) => Assert.Contains("whole classes: ", Class(members)[^1].Contains("Peer") ? Class(members)[^1] : "", string.Join('\n', Class(members)));

    [TestMethod]
    public void The_open_side_of_a_shared_class_is_counted()
    {
        using var code = Fixture.Code([new("A.cs", "namespace Game; public sealed class Core { public int Revision { get; private set; } internal int Rules { get; set; } public void Revise() { Revision++; } private int _own; public int Own() => _own; }")]);
        var ports = new Ports([code], Path.GetTempPath());
        Assert.StartsWith("shared Game.Core: 5 open members (1 of them", ports.Size("Game.Core"));
        Assert.EndsWith("not there yet", ports.Size("Game.Scene"));
    }

    [TestMethod]
    public void A_slice_names_what_it_uses_outside_its_files_and_whether_that_changes_state()
    {
        const string main = """
            using System.Collections.Generic; namespace Game;
            public sealed class Bag { private readonly List<int> _all = new(); public int Count => _all.Count; public void Put(int n) => _all.Add(n); public int Twice() { var made = new List<int>(); made.Add(Count); return made.Count * 2; } }
            public partial class Owner
            {
                private long _revision; private readonly Bag _bag = new(); private int _mode; private int _seen; private readonly List<int> _marks = new();
                private void Revise() { _revision++; }
                private int Mode() => _mode;
                private int Deep() => Mode() + _bag.Twice();
                private void Far() { if (_mode > 1) Revise(); }
                private static int Half(int n) => n / 2;
                private int Name { get; set; }
                public void Use() { Launch(1); }
            }
            """;
        const string flights = """
            using System; using System.Collections.Generic; namespace Game;
            public partial class Owner
            {
                private readonly Dictionary<(int X, int Y), int?> _shots = [];
                private int _next;
                public void Launch(int n) { _shots[(n, _next++)] = Deep(); Far(); _seen = Half(n); Note(n); }
                private void Note(int n) { Action later = () => { _bag.Put(n); _marks.Clear(); Name = 4; }; later(); if (_bag.Count > 2) Revise(); }
            }
            """;
        var folder = Directory.CreateTempSubdirectory("arc-ports-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, "Main.cs"), main);
            File.WriteAllText(Path.Combine(folder, "Flights.cs"), flights);
            using var code = Fixture.Code([new("Main.cs", main), new("Flights.cs", flights)]);
            var ports = new Ports([code], folder);
            var report = ports.Report(new("flights", "Game.Owner", 5, ["Flights.cs"], new HashSet<string> { "Revise" }));
            Assert.StartsWith("slice flights: 8 ways back kept (limit 5, 3 over), 0 passed with calls; outside itself 3 read and 5 that change state; 2 members and 2 fields of its own, 1 of them used by the rest", report[0], string.Join('\n', report));
            Assert.AreEqual("  change: Far, Name, _bag.Put, _marks.Clear, _seen", report[1]);
            Assert.AreEqual("  read: Deep, _bag, _marks", report[2]);
            Assert.EndsWith(": Revise", report[3]);
            Assert.EndsWith(": Half", report[4]);
            // From a method on: Launch is outside, and so is what only it uses.
            Assert.AreEqual("  read: _bag, _marks", ports.Report(new("late", "Game.Owner", 5, ["Flights.cs:Note"], new HashSet<string>()))[2]);
            Assert.ThrowsExactly<InvalidDataException>(() => ports.Report(new("late", "Game.Owner", 5, ["Flights.cs:Gone"], new HashSet<string>())));
            // Up to a member, which stays outside; a field may be the end too, and one file may give several parts.
            Assert.AreEqual("  change: Far, Note, _next, _seen", ports.Report(new("early", "Game.Owner", 5, ["Flights.cs:.._next", "Flights.cs:Launch..Note"], new HashSet<string> { "Revise" }))[1]);
            Assert.AreEqual("  its own that the rest uses: Launch", ports.Report(new("whole", "Game.Owner", 5, ["Flights.cs:..Note", "Flights.cs:Note"], new HashSet<string>()))[5]);
            Assert.ThrowsExactly<InvalidDataException>(() => ports.Report(new("late", "Game.Owner", 5, ["Flights.cs:Launch..Gone"], new HashSet<string>())));
            Assert.ThrowsExactly<InvalidDataException>(() => ports.Report(new("none", "Game.Owner", 5, ["Flights.cs:Note..Launch"], new HashSet<string>())), "a part that holds nothing");
            foreach (var unread in new[] { "Flights.cs:Launch..Note.._next", "Flights.cs:Launch:Note", "Flights.cs:", "Flights.cs:Launch.." })
                Assert.Contains("is not File.cs, File.cs:First", Assert.ThrowsExactly<InvalidDataException>(() => ports.Report(new("late", "Game.Owner", 5, [unread], new HashSet<string>()))).Message, unread);
            // What will be a class below the planned one: reading it is no way back then, changing it still is.
            var view = ports.Report(new("flights", "Game.Owner", 5, ["Flights.cs"], new HashSet<string> { "Revise" }) { Views = new HashSet<string> { "_bag", "_marks" } });
            Assert.AreEqual(report[0], view[0]);
            Assert.AreEqual("  once the classes of the view row are there: 6 (limit 5, 1 over); read as a view then: _bag, _marks", view[^1]);
            Assert.ThrowsExactly<InvalidDataException>(() => ports.Report(new("flights", "Game.Owner", 5, ["Flights.cs"], new HashSet<string>()) { Views = new HashSet<string> { "_gone" } }));
            Assert.ThrowsExactly<InvalidDataException>(() => ports.Report(new("late", "Game.Owner", 5, ["Gone.cs"], new HashSet<string>())));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    private const string Old = """
        using System; using System.Collections.Generic; using System.Linq; using System.Threading.Tasks; namespace Game;
        public record Arrow(int Cell) { public bool Returning { get; init; } }
        public sealed class Bag { private readonly List<int> _all = new(); public Bag? Inner; public int Count => _all.Count; public void Put(int n) => _all.Add(n); public void Hold(Arrow a) => _all.Add(a.Cell); public bool Has(int n) => _all.Contains(n); }
        public interface IStore { void Save(int n); int Read(); } public sealed class Disk : IStore { private int _n; public void Save(int n) => _n = n; public int Read() => _n; }
        public class Base { protected int _low; protected void Lower() { _low++; } protected int Look() => _low; }
        public interface IDoer { void Do(); } public sealed class Node(Link link) { public readonly Link Link = link; public int N; } public sealed class Link(Node node) { public readonly Node Node = node; }
        public sealed class Holder { public object? Owner; public Bag? Held; public void Go() => Held!.Put(1); }
        public static class Filler { public static void All(object[] all) { } public static void One(Holder h) { } public static void Fill(Bag b) => b.Put(1); public static int Peek(Bag b) => b.Count; public static void Old(Owner o) { } public static int Sum(IEnumerable<Bag> all) { var made = new List<int>(); foreach (var b in all) made.Add(b.Count); return made.Count; } }
        public partial class Owner : Base, IDoer
        {
            void IDoer.Do() => _next = 5; private readonly Node _node = new(null!);
            private bool TryBag(out Bag b) { b = _bag; return true; } private void Collect(List<Bag> all) => all.Add(_bag); private void Lend(Holder h) { h.Held = _bag; }
            private Func<Bag> Giver() => () => _bag; private Bag Two(int n) => _bag; private Bag Two(string s) => _bag;
            private readonly Bag _bag = new(); private readonly Bag[] _bags = []; private readonly Dictionary<int, Bag> _byId = []; private readonly Dictionary<int, Arrow> _arrows = []; private readonly int[] _cells = new int[4];
            private int _count; private readonly Func<int, int> _spend = n => n; private readonly IStore _store = new Disk(); private readonly List<int> _marks = []; private int _next;
            private Bag Auto { get; } = new(); private event Action? Changed;
            private Bag Give() => _bag;
            private void MarkCell(int i) { _cells[i] = 1; }
            private int Spend() => _spend(1);
            private void PutAll() { foreach (var b in _bags) b.Put(1); }
            private int Ask() => _bags.Where(b => b.Has(1)).Select(b => b.Count).ToList().Count;
            private void Raise() { _next = 1; Changed?.Invoke(); }
        }

        """;

    /// <summary>The report of a slice that holds one method with this body, and what else is given.</summary>
    private static IReadOnlyList<string> Slice(string body, string more = "")
    {
        var part = $$"""
            using System; using System.Collections.Generic; using System.Linq; using System.Threading; using System.Threading.Tasks; namespace Game;
            public partial class Owner
            {
                private readonly List<Bag> _mine = [];
                public void Run(int n, Bag given) { {{body}} }
                {{more}}
            }
            """;
        var folder = Directory.CreateTempSubdirectory("arc-ports-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, "Old.cs"), Old);
            File.WriteAllText(Path.Combine(folder, "Part.cs"), part);
            using var code = Fixture.Code([new("Old.cs", Old), new("Part.cs", part)]);
            return new Ports([code], folder).Report(new("part", "Game.Owner", 5, ["Part.cs"], new HashSet<string>()));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [TestMethod]
    [DataRow("_arrows[n] = _arrows[n] with { Returning = true };", "_arrows.Item", DisplayName = "a record written back with a change")]
    [DataRow("_bag.Hold(_arrows[n] with { Returning = true });", "_bag.Hold", DisplayName = "a record with a change given to a call")]
    [DataRow("_cells[1] = 4;", "_cells.Item", DisplayName = "an array")]
    [DataRow("MarkCell(1);", "MarkCell", DisplayName = "a method that writes an array")]
    [DataRow("foreach (var b in _bags) b.Put(1);", "_bags.Put", DisplayName = "each of an array")]
    [DataRow("foreach (var b in _byId.Values) b.Put(1);", "_byId.Put", DisplayName = "each of a dictionary")]
    [DataRow("PutAll();", "PutAll", DisplayName = "a method that changes each")]
    [DataRow("_bags[0].Put(1);", "_bags.Put", DisplayName = "an element")]
    [DataRow("_bags.ToList()[0].Put(1);", "_bags.Put", DisplayName = "an element of a copy")]
    [DataRow("_bags.First(b => b.Count > n).Put(1);", "_bags.Put", DisplayName = "an element that was searched")]
    [DataRow("_bags.ToList().ForEach(b => b.Put(1));", "_bags.Put", DisplayName = "in a lambda that is given the elements")]
    [DataRow("if (_byId.TryGetValue(1, out var b)) b.Put(1);", "_byId.Put", DisplayName = "out of a dictionary")]
    [DataRow("Auto.Put(1);", "Auto.Put", DisplayName = "behind an automatic property")]
    [DataRow("Give().Put(1);", "Give.Put", DisplayName = "what a method hands out")]
    [DataRow("var b = given; if (n > 1) b = _bag; b.Put(1);", "_bag.Put", DisplayName = "a local with two values")]
    [DataRow("var b = _bag; Action later = () => b.Put(1); later();", "_bag.Put", DisplayName = "a captured local")]
    [DataRow("void Now() => _bag.Put(1); Now();", "_bag.Put", DisplayName = "a local function")]
    [DataRow("Filler.Fill(_bag);", "_bag.Fill", DisplayName = "a method that changes its argument")]
    [DataRow("var made = new List<Bag> { _bag }; made[0].Put(1);", "_bag.Put", DisplayName = "through a list made here")]
    [DataRow("ref var r = ref _count; r = 4;", "_count", DisplayName = "a reference to a field")]
    [DataRow("Interlocked.Increment(ref _count);", "_count", DisplayName = "a field given by reference")]
    [DataRow("var made = new Dictionary<int, Bag>(); foreach (var b in _bags) { ref var slot = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(made, n, out _); slot = b; slot.Put(1); }", "_bags.Put", DisplayName = "a reference into a dictionary made here")]
    [DataRow("var made = new Dictionary<int, (int A, Bag B)>(); foreach (var b in _bags) { ref var slot = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(made, n, out _); if (slot.A == 0) slot = (n, b); slot.B.Put(1); }", "_bags.Put", DisplayName = "a pair behind such a reference")]
    [DataRow("Array.Sort(_cells);", "_cells.Sort", DisplayName = "a library method that changes its argument")]
    [DataRow("_spend(1);", "_spend.Invoke", DisplayName = "a delegate that returns a value")]
    [DataRow("Spend();", "Spend", DisplayName = "a method that runs such a delegate")]
    [DataRow("Changed += Raise;", "Changed, Raise", DisplayName = "a subscription")]
    [DataRow("((IDoer)this).Do();", "Do", DisplayName = "its own member by way of an interface")]
    [DataRow("Filler.All(new object[] { this });", "this to Item", DisplayName = "the class itself in an array")]
    [DataRow("var h = new Holder(); h.Owner = this; Filler.One(h);", "this to Owner", DisplayName = "the class itself in an object")]
    [DataRow("TryBag(out var b); b.Put(1);", "TryBag.Put", DisplayName = "an out value")]
    [DataRow("var all = new List<Bag>(); Collect(all); all[0].Put(1);", "Collect.Put", DisplayName = "a list that a method fills")]
    [DataRow("var h = new Holder(); Lend(h); h.Go();", "Lend.Go", DisplayName = "an object that a method fills")]
    [DataRow("Giver()().Put(1);", "Giver.Invoke, Giver.Put", DisplayName = "a lambda that a method hands out")]
    [DataRow("n = _node.N; _node.Link.Node.N = 4;", "_node.N", DisplayName = "types that hold each other")]
    [DataRow("_cells.AsSpan()[1] = 3;", "_cells.Value", DisplayName = "a span")]
    [DataRow("_marks.CopyTo(_cells);", "_cells.CopyTo", DisplayName = "a copy into an array")]
    [DataRow("Random.Shared.Shuffle(_cells);", "_cells.Shuffle", DisplayName = "a shuffled array")]
    [DataRow("new System.IO.MemoryStream().ReadExactly(System.Runtime.InteropServices.MemoryMarshal.AsBytes(_cells.AsSpan()));", "_cells.ReadExactly", DisplayName = "an array that is read into")]
    [DataRow("Two(3).Put(1); Two(\"\").Put(1);", "Two(Int32).Put, Two(String).Put", DisplayName = "two methods of one name")]
    [DataRow("Action a = () => { }; for (var i = 0; i < n; i++) a = new Action(a.Invoke); a(); _count = 1;", "_count", DisplayName = "a delegate that runs itself")]
    [DataRow("_store.Save(1);", "_store.Save", DisplayName = "an interface")]
    [DataRow("Lower(); _low = 3;", "Lower, _low", DisplayName = "inherited members")]
    [DataRow("Filler.Old(this);", "this to Filler.Old", DisplayName = "the class itself given away")]
    [DataRow("_bag.Inner!.Inner = given;", "_bag.Inner", DisplayName = "a field of an object")]
    public void A_change_is_named_whatever_it_goes_through(string body, string change) => Assert.AreEqual($"  change: {change}", Slice(body)[1]);

    [TestMethod]
    [DataRow("async Task Later() { await Task.Yield(); _bag.Put(1); }", DisplayName = "an async method")]
    [DataRow("IEnumerable<int> Each() { yield return 1; _bag.Put(1); }", DisplayName = "an iterator")]
    [DataRow("sealed class Shot { public Shot(Owner o) { o._bag.Put(1); } }", DisplayName = "the constructor of a nested class")]
    [DataRow("sealed class Shot(Owner o) { private readonly Owner _o = o; public void Fly() { _o._bag.Put(1); } }", DisplayName = "a nested class that keeps the old one")]
    [DataRow("private void Give(int n) { } public void Now() { Two(3).Put(1); } private Bag Two(long n) => _bag; public void Then() => Two(3L).Put(1);", "Two(Int32).Put, _bag.Put", DisplayName = "beside a method of its own with that name")]
    [DataRow("private Bag Hand() => _bag; public void Now() { Hand().Put(1); }", DisplayName = "what a method of its own hands out")]
    public void A_change_is_named_wherever_in_the_slice_it_stands(string member, string change = "_bag.Put") => Assert.AreEqual($"  change: {change}", Slice("", member)[1]);

    [TestMethod]
    [DataRow("n = _bag.Count + Filler.Peek(_bag) + Ask() + Look();", "Ask, Look, _bag", DisplayName = "questions")]
    [DataRow("var made = new List<int>(_cells); made.Add(n); made.Sort();", "_cells", DisplayName = "a copy")]
    [DataRow("_mine.Add(given); given.Put(1); Filler.Fill(given);", "", DisplayName = "its own state and what it was given")]
    [DataRow("var all = new List<Shot>(); all.Add(new Shot()); foreach (var s in all) n += s.Far(); n += ((IStep)all[0]).Steps();", "", DisplayName = "an object of its own in a list")]
    [DataRow("n = _bags.Where(b => b.Has(n)).OrderBy(b => b.Count).Count() + Filler.Sum(_bags) + _store.Read();", "_bags, _store", DisplayName = "a search")]
    [DataRow("if (_arrows.TryGetValue(n, out var a)) n = a.Cell; var b = a! with { Returning = true };", "_arrows", DisplayName = "a changed copy of a record")]
    public void What_only_looks_is_a_read(string body, string read)
    {
        var report = Slice(body, "interface IStep { int Steps(); } sealed class Shot : IStep { private int _n; public int Far() => _n++; public int Steps() => _n; }");
        Assert.AreEqual("  change: ", report[1]);
        Assert.AreEqual($"  read: {read}", report[2]);
    }

    [TestMethod]
    public void A_field_of_a_nested_class_with_the_same_name_is_not_the_old_one()
    {
        Assert.AreEqual("  change: _next", Slice("_next = 1;", "sealed class Shot { private int _next; public int Next() => _next++; }")[1]);
        Assert.AreEqual("  change: Raise, _next", Slice("", "sealed class Shot { public Shot(Owner o) { o.Raise(); o._next = 3; } }")[1]);
    }

    [TestMethod]
    public void A_file_without_the_class_and_an_unknown_class_are_errors()
    {
        var folder = Directory.CreateTempSubdirectory("arc-ports-").FullName;
        try
        {
            const string other = "namespace Game; public class Other { private int _x; public int X() => _x; }";
            File.WriteAllText(Path.Combine(folder, "Other.cs"), other);
            using var code = Fixture.Code([new("Old.cs", Old), new("Other.cs", other)]);
            var ports = new Ports([code], folder);
            Assert.Contains("holds nothing of", Assert.ThrowsExactly<InvalidDataException>(() => ports.Report(new("part", "Game.Owner", 5, ["Other.cs"], new HashSet<string>()))).Message);
            Assert.ThrowsExactly<InvalidDataException>(() => ports.Report("Game.Typo", 5));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
