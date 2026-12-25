using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Microsoft.CodeAnalysis;

namespace Arcanum.IlCompare.Tests;

[TestClass]
public sealed class ComparisonTests
{
    private const string M = Fixture.Main, O = Fixture.Other, Greeting = "private static readonly string Greeting = \"hail\"";

    /// <summary>One change of behaviour each: the file, the text, what it becomes, and the member that must be reported.</summary>
    private static readonly (string Name, string File, string Old, string New, string Member)[] Seeds =
    [
        ("two calls swapped", M, "{ Refresh(); Redraw(); }", "{ Redraw(); Refresh(); }", "World.Walk"),
        ("a constant changed", M, "Limit() => 25", "Limit() => 26", "World.Limit"),
        ("a zero with a sign", M, "Factor() => 0.0", "Factor() => -0.0", "World.Factor"),
        ("a text changed", M, "\"sword\"", "\"Sword\"", "World.Title"),
        ("a subscription dropped", M, "other.Changed += Redraw;", "", "World.Bind"),
        ("a subscription removed instead of added", M, "other.Changed += Redraw;", "other.Changed -= Redraw;", "World.Bind"),
        ("initialisers of one file reordered", M, "private readonly int _first = Log.Next(\"first\");\n    private readonly int _second = Log.Next(\"second\");",
            "private readonly int _second = Log.Next(\"second\");\n    private readonly int _first = Log.Next(\"first\");", "World..ctor"),
        ("static initialisers of one file reordered", M, "private static readonly int Base = 10;\n    private static readonly int Twice = Base * 2;",
            "private static readonly int Twice = Base * 2;\n    private static readonly int Base = 10;", "World..cctor"),
        ("two initialisers of one file reordered that do not touch each other", Fixture.Second, "private readonly int _third = \"third\".Length; private readonly string _name = \"world\";",
            "private readonly string _name = \"world\"; private readonly int _third = \"third\".Length;", "World..ctor"),
        ("an initialiser dropped", M, "_second = Log.Next(\"second\")", "_second", "World..ctor"),
        ("another overload", M, "Log.Put(1); Walk();", "Log.Put(1L); Walk();", "World.Speak"),
        ("an interface override removed", M, "public int Cost() => 5; ", "", "Sword.Cost"),
        ("an interface no longer implemented", M, "class Sword : IRule", "class Sword", "Sword (type)"),
        ("a changed catch type", M, "catch (InvalidOperationException)", "catch (ArgumentException)", "World.Load"),
        ("a call moved into a try", M, "Refresh(); try { Redraw(); }", "try { Refresh(); Redraw(); }", "World.Load"),
        ("a finally turned into code after it", M, "finally { Log.Put(3); }", "Log.Put(3);", "World.Load"),
        ("a changed default argument", M, "int steps = 3", "int steps = 4", "World.Walk"),
        ("a renamed parameter", M, "int steps = 3", "int count = 3", "World.Walk"),
        ("a changed attribute argument", M, "Mark(\"walk\", Order = 1)", "Mark(\"walk\", Order = 2)", "World.Walk"),
        ("an attribute removed", M, "[Mark(\"walk\", Order = 1)]", "", "World.Walk"),
        ("a comparison", M, "a < 4", "a <= 4", "World.Near"),
        ("checked arithmetic", M, "=> a + b", "=> checked(a + b)", "World.Sum"),
        ("array data", M, "3, 4, 5, 6 }", "3, 4, 6, 5 }", "World.Costs"),
        ("a switch arm", M, "Kind.Fire => 2", "Kind.Fire => 3", "World.Pick"),
        ("an enum value", M, "Fire = 4", "Fire = 5", "Kind.Fire"),
        ("the fields of a struct reordered", M, "public int X; public int Y;", "public int Y; public int X;", "Cell (type)"),
        ("virtual removed", M, "protected virtual void Hook", "protected void Hook", "World.Hook"),
        ("a method made public", M, "private void Redraw", "public void Redraw", "World.Redraw"),
        ("readonly removed", M, "private readonly Func", "private Func", "World._plus"),
        ("a generic constraint removed", M, "Get<TKey>(TKey key) where TKey : struct", "Get<TKey>(TKey key) where TKey : notnull", "Box`1.Get"),
        ("the body of a lambda in an initialiser", M, "v => v + 7", "v => v + 8", "World..ctor"),
        ("the body of a closure", M, "sum += i;", "sum -= i;", "World.Closure"),
        ("another captured variable", M, "if (i > low)", "if (i > high)", "World.Closure"),
        ("two lambdas swapped", M, "Select(i => i * 2).Where(i => i > 3)", "Where(i => i > 3).Select(i => i * 2)", "World.Lambdas"),
        ("the body of a closure in a generic class", M, "var copy = _value; return copy;", "_value = null; return _value;", "Box`1.Reader"),
        ("the body of a closure in a generic method", M, "\"k\"", "\"q\"", "Box`1.Get"),
        ("an iterator", M, "yield return n; for (var i = 0;", "yield return n; for (var i = 1;", "World.Steps"),
        ("the order of two awaits", M, "var x = await a; var y = await b;", "var y = await b; var x = await a;", "World.Wait"),
        ("a local function", M, "=> v * v + n", "=> v * n + n", "World.Local"),
        ("another method in a delegate", M, "Action Group() => Tick", "Action Group() => new World().Walks", "World.Group"),
        ("the properties of an anonymous type", M, "Name = \"a\", Size = 3", "Title = \"a\", Size = 3", "World.Anonymous"),
        ("a lambda in a nested type", M, "i == 6", "i != 6", "World/Nested.Deep"),
        ("a script path that is not in the map", O, "ScriptPath(\"res://Node.cs\")", "ScriptPath(\"res://Moved/Node.cs\")", "Node (type)"),
        ("a method added", M, "private void Refresh() { }", "private void Refresh() { } private void More() { }", "World.More"),
        ("a generated regex", Fixture.Regexes, "s.Length + 1", "s.Length + 2", "Patterns.Number"),
        ("a statement of a Godot table", Fixture.Table, "list.Add(\"Stop\")", "list.Add(\"stop\")", "Node.Methods"),
    ];

    [TestMethod]
    public void The_same_files_show_no_difference()
    {
        foreach (var level in new[] { OptimizationLevel.Debug, OptimizationLevel.Release })
        {
            var report = Fixture.Compare(Fixture.Files, Fixture.Files, level: level);
            Assert.IsEmpty(report.Differences);
            Assert.IsEmpty(report.Tolerated);
        }
    }

    [TestMethod]
    public void Every_seeded_change_is_reported_at_its_member()
    {
        var wrong = new List<string>();
        foreach (var (name, file, old, now, member) in Seeds)
            foreach (var level in new[] { OptimizationLevel.Debug, OptimizationLevel.Release })
            {
                var files = Fixture.With(file, old, now);
                if (now.Contains("Walks", StringComparison.Ordinal)) files[M] = files[M].Replace("protected virtual void Hook", "public void Walks() { } protected virtual void Hook", StringComparison.Ordinal);
                var report = Fixture.Compare(Fixture.Files, files, level: level);
                if (!report.Differences.Any(d => d.Contains($".{member}", StringComparison.Ordinal))) wrong.Add($"{name} ({level}): {string.Join(" | ", report.Differences.Concat(report.Tolerated))}");
                if (report.Differences.Count > 3) wrong.Add($"{name} ({level}): reported at {report.Differences.Count} places");
            }
        Assert.IsEmpty(wrong, string.Join('\n', wrong));
    }

    [TestMethod]
    public void Code_that_moves_between_files_is_the_same_whatever_number_the_compiler_gives_it()
    {
        // The second part of World goes to a new file that compiles first: every closure, iterator and cached delegate gets another number.
        var files = Moved(out var part);
        KeyValuePair<string, string>[] order = [new("A.cs", part), .. files];
        Assert.AreNotEqual(string.Join(' ', GeneratedTypes(Fixture.Files)), string.Join(' ', GeneratedTypes(order)), "the move must change the compiler's numbers");
        foreach (var level in new[] { OptimizationLevel.Debug, OptimizationLevel.Release })
        {
            var report = Fixture.Compare(Fixture.Files, order, level: level);
            Assert.IsEmpty(report.Differences, string.Join('\n', report.Differences));
            Assert.IsEmpty(report.Tolerated, string.Join('\n', report.Tolerated));
        }
    }

    [TestMethod]
    public void The_generated_regexes_may_change_their_numbers()
    {
        var files = new Dictionary<string, string>(Fixture.Files);
        files[Fixture.Regexes] = files[Fixture.Regexes].Replace("Word_0", "Word_7", StringComparison.Ordinal).Replace("Number_1", "Number_0", StringComparison.Ordinal);
        Assert.IsEmpty(Fixture.Compare(Fixture.Files, files).Differences);
    }

    [TestMethod]
    public void Initialisers_of_different_files_may_change_their_order_and_the_report_says_so()
    {
        var report = Fixture.Compare(Fixture.Files, Order(Fixture.Second, M));
        Assert.IsEmpty(report.Differences, string.Join('\n', report.Differences));
        Assert.HasCount(2, report.Tolerated.Where(t => t.StartsWith("initialisers of several files in another order: Game.World..", StringComparison.Ordinal)));
    }

    [TestMethod]
    [DataRow(Greeting, "private static readonly int Greeting = Base + 1", "World..cctor", DisplayName = "a static field of the other file, read directly")]
    [DataRow(Greeting, "private static readonly int Greeting = Of(); private static int Of() => Base", "World..cctor", DisplayName = "a static field of the other file, read in a method")]
    [DataRow(Greeting, "private static readonly int Greeting = Later.Value; private static class Later { public static readonly int Value = Base + 1; }", "World..cctor", DisplayName = "a static field of the other file, read in another type's static constructor")]
    [DataRow(Greeting, "private static System.Collections.Generic.IEnumerable<int> Rows() { yield return Base; } private static readonly int Greeting = System.Linq.Enumerable.Sum(Rows())", "World..cctor", DisplayName = "a static field of the other file, read in an iterator")]
    [DataRow(Greeting, "private static async System.Threading.Tasks.Task<int> Later() { await System.Threading.Tasks.Task.Yield(); return Base; } private static readonly int Greeting = Later().Result", "World..cctor", DisplayName = "a static field of the other file, read in an async method")]
    [DataRow(Greeting, "private static readonly int Greeting = Run(() => Base); private static int Run(Func<int> f) => f()", "World..cctor", DisplayName = "a static field of the other file, read in a lambda")]
    [DataRow("_third = \"third\".Length", "_third = Log.Next(\"third\")", "World..ctor", DisplayName = "a counter both files count up")]
    public void Initialisers_of_different_files_that_depend_on_each_other_may_not(string old, string now, string member)
    {
        var files = Fixture.With(Fixture.Second, old, now);
        var report = Fixture.Compare(files, Order(Fixture.Second, M, files));
        Assert.IsTrue(report.Differences.Any(d => d.Contains($"{member}(", StringComparison.Ordinal) && d.Contains("uses a static field the other one sets", StringComparison.Ordinal)), string.Join('\n', report.Differences));
    }

    [TestMethod]
    [DataRow("System.Threading.Interlocked.Increment(ref Shared.Counter)", true, DisplayName = "both count the same field up by reference")]
    [DataRow("Shared.Table.Length", false, DisplayName = "both only read a type whose static constructor sets its fields")]
    public void Two_initialisers_with_the_same_code_in_two_files(string code, bool reported)
    {
        KeyValuePair<string, string>[] files =
        [
            new("A.cs", $"public partial class Pair {{ public readonly int First = {code}; }} public static class Shared {{ public static int Counter; public static readonly int[] Table = new int[Counter + 2]; }}"),
            new("B.cs", $"public partial class Pair {{ public readonly int Second = {code}; }}"),
        ];
        var report = Fixture.Compare(files, files.Reverse());
        Assert.AreEqual((reported ? 1 : 0, reported ? 0 : 1), (report.Differences.Count, report.Tolerated.Count(t => t.StartsWith("initialisers", StringComparison.Ordinal))));
    }

    [TestMethod]
    public void A_read_only_field_can_be_written_by_reference_in_its_own_static_constructor()
    {
        const string count = "System.Threading.Interlocked.Increment(ref s_next)";
        KeyValuePair<string, string>[] files =
        [
            new("A.cs", $"public static partial class Pair {{ private static readonly int s_next; public static readonly int First = {count}; }}"),
            new("B.cs", $"public static partial class Pair {{ public static readonly int Second = {count}; }}"),
        ];
        Assert.Contains("Pair..cctor", Fixture.Compare(files, files.Reverse()).Differences.Single());
    }

    [TestMethod]
    public void A_script_path_must_be_the_one_the_map_gives()
    {
        var files = Fixture.With(O, "ScriptPath(\"res://Node.cs\")", "ScriptPath(\"res://Ui/Node.cs\")");
        files[O] = files[O].Replace("Own() => \"res://Node.cs\"", "Own() => \"res://Ui/Node.cs\"", StringComparison.Ordinal);
        var map = new Dictionary<string, string> { ["res://Node.cs"] = "res://Ui/Node.cs" };
        Assert.IsEmpty(Fixture.Compare(Fixture.Files, files, map).Differences);
        Assert.HasCount(2, Fixture.Compare(Fixture.Files, files).Differences, "without a map both places differ");
        Assert.HasCount(2, Fixture.Compare(Fixture.Files, Fixture.Files, map).Differences, "a path in the map that did not move");
    }

    [TestMethod]
    public void The_order_of_a_table_that_Godot_generates_is_tolerated_and_named()
    {
        var files = Fixture.With(Fixture.Table, "list.Add(\"Run\"); list.Add(\"Stop\");", "list.Add(\"Stop\"); list.Add(\"Run\");");
        const string run = "        if (method == \"Run\" && count == 0) { Run(); ret = 0; return true; }\n", stop = "        if (method == \"Stop\" && count == 0) { Stop(); ret = 0; return true; }\n";
        Assert.Contains(run + stop, files[Fixture.Table]);
        files[Fixture.Table] = files[Fixture.Table].Replace(run + stop, stop + run, StringComparison.Ordinal).Replace("typeof(Game.Node), typeof(Game.World)", "typeof(Game.World), typeof(Game.Node)", StringComparison.Ordinal);
        var report = Fixture.Compare(Fixture.Files, files);
        Assert.IsEmpty(report.Differences, string.Join('\n', report.Differences));
        Assert.HasCount(2, report.Tolerated.Where(t => t.StartsWith("Godot member table in another order: Game.Node.", StringComparison.Ordinal)));

        // The same two statements in a file of our own are code.
        static Dictionary<string, string> Own(Dictionary<string, string> of) => of.ToDictionary(f => f.Key == Fixture.Table ? "Node.Table.cs" : f.Key, f => f.Value);
        Assert.HasCount(2, Fixture.Compare(Own(new(Fixture.Files)), Own(files)).Differences);
    }

    [TestMethod]
    public void A_file_local_type_is_known_by_its_content_when_two_files_have_one_of_its_name()
    {
        static KeyValuePair<string, string>[] Files(string first, string second) =>
        [
            new("A.cs", $"namespace Game; file static class Helper {{ public static int V() => 1; }} public static partial class Use {{ public static int One() => Helper.V(); {first} }}"),
            new("B.cs", $"namespace Game; file static class Helper {{ public static int V() => 2; }} public static partial class Use {{ public static int Two() => Helper.V(); {second} }}"),
        ];
        const string method = "public static int Moved() => Helper.V();";
        Assert.IsEmpty(Fixture.Compare(Files(method, ""), Files(method, "")).Differences);
        Assert.Contains("Game.Use.Moved", Fixture.Compare(Files(method, ""), Files("", method)).Differences.Single());

        // Records have themselves in their signatures; the order of the files is no difference.
        KeyValuePair<string, string>[] records = [new("A.cs", "file sealed record H(int X); class A { object O() => new H(1); }"), new("B.cs", "file sealed record H(string Y); class B { object O() => new H(\"\"); }")];
        var report = Fixture.Compare(records, records.Reverse());
        Assert.IsEmpty(report.Differences, string.Join('\n', report.Differences));
    }

    [TestMethod]
    public void A_table_may_be_long_and_its_last_statement_may_move()
    {
        // Above 255 locals and 127 bytes the compiler writes longer instructions, and the last `if` jumps to the end of the method.
        static KeyValuePair<string, string>[] Table(IEnumerable<int> order, string file = Fixture.Table) => [new(file, $$"""
            public class Node
            {
                public int A;
                public bool Has(string name)
                {
            {{string.Join('\n', order.Select(i => $"        if (name == \"M{i}\")\n        {{\n            return true;\n        }}"))}}
                    return name == "";
                }
                public void Restore(System.Collections.Generic.Dictionary<string, int> all)
                {
            {{string.Join('\n', order.Select(i => $"        if (all.TryGetValue(\"P{i}\", out var v{i}))\n            this.A = v{i} + {i};"))}}
                }
            }
            """)];
        var forward = Enumerable.Range(0, 300).ToArray();
        var report = Fixture.Compare(Table(forward), Table(forward.Reverse()));
        Assert.IsEmpty(report.Differences, string.Join('\n', report.Differences));
        Assert.HasCount(2, report.Tolerated);
        Assert.HasCount(2, Fixture.Compare(Table(forward), Table(forward.Skip(1).Append(300))).Differences, "one statement replaced");
        Assert.HasCount(2, Fixture.Compare(Table(forward), Table(forward.Skip(1))).Differences, "one statement less");
    }

    [TestMethod]
    public void A_new_order_of_properties_is_named()
    {
        var files = Fixture.With(O, "public int Id { get; set; } public int Age { get; set; }", "public int Age { get; set; } public int Id { get; set; }");
        var report = Fixture.Compare(Fixture.Files, files);
        Assert.IsEmpty(report.Differences);
        Assert.Contains("Game.Node", report.Tolerated.Single());
    }

    [TestMethod]
    public void A_type_that_is_gone_is_one_line()
    {
        var files = Fixture.With(M, "public sealed class Nested { public int Deep(int[] v) => v.Count(i => i == 6); }", "");
        Assert.AreEqual("only in base: Game.World/Nested (type)", Fixture.Compare(Fixture.Files, files).Differences.Single());
    }

    [TestMethod, DoNotParallelize]
    public void The_program_says_pass_fail_or_not_compared()
    {
        var root = Directory.CreateTempSubdirectory("arc-il-compare-").FullName;
        try
        {
            string Folder(string name, IReadOnlyDictionary<string, string> files)
            {
                var folder = Directory.CreateDirectory(Path.Combine(root, name)).FullName;
                var (assembly, pdb) = Fixture.Build(files);
                File.WriteAllBytes(Path.Combine(folder, "Arcanum.Fixture.dll"), assembly);
                File.WriteAllBytes(Path.Combine(folder, "Arcanum.Fixture.pdb"), pdb);
                return folder;
            }
            var (first, second, changed) = (Folder("first", Fixture.Files), Folder("second", Fixture.Files), Folder("changed", Fixture.With(M, "=> 25", "=> 26")));
            var missing = Directory.CreateDirectory(Path.Combine(root, "missing")).FullName;
            Assert.AreEqual((0, "PASS"), Run(first, second, "--require", "Arcanum.Fixture"));
            Assert.AreEqual((1, "FAIL"), Run(first, changed));
            Assert.AreEqual((1, "FAIL"), Run(first, missing), "an assembly that one build does not have");
            Assert.AreEqual(2, Run(first, second, "--require", "Arcanum.Session").Code);
            Assert.AreEqual(2, Run(missing, missing).Code);
            File.Copy(Path.Combine(changed, "Arcanum.Fixture.dll"), Path.Combine(second, "Arcanum.Fixture.dll"), overwrite: true);
            File.WriteAllBytes(Path.Combine(second, "Arcanum.Fixture.pdb"), Fixture.Build([new("Empty.cs", "class Empty { }")]).Pdb);
            Assert.AreEqual(2, Run(first, second).Code, "a PDB of another build");
        }
        finally { Directory.Delete(root, recursive: true); }

        static (int Code, string Word) Run(params string[] arguments)
        {
            var (console, output) = (Console.Out, new StringWriter());
            Console.SetOut(output);
            try
            {
                var code = (int)typeof(Report).Assembly.EntryPoint!.Invoke(null, [arguments])!;
                return (code, output.ToString().Split("il-compare ")[^1].Split(':')[0]);
            }
            finally { Console.SetOut(console); }
        }
    }

    private static IEnumerable<KeyValuePair<string, string>> Order(string first, string second, IReadOnlyDictionary<string, string>? files = null)
    {
        files ??= Fixture.Files;
        return new[] { first, second }.Concat(files.Keys.Except([first, second])).Select(k => new KeyValuePair<string, string>(k, files[k]));
    }

    /// <summary>The fixture without the part of World that holds the lambdas, and that part as a file.</summary>
    private static Dictionary<string, string> Moved(out string part)
    {
        var files = new Dictionary<string, string>(Fixture.Files);
        var pieces = files[M].Split("public partial class World\n");
        Assert.HasCount(3, pieces);
        var end = pieces[2].IndexOf("public class Box", StringComparison.Ordinal);
        part = $"using System; using System.Collections.Generic; using System.Linq; using System.Threading.Tasks;\nnamespace Game;\npublic partial class World\n{pieces[2][..end]}";
        files[M] = $"{pieces[0]}public partial class World\n{pieces[1]}{pieces[2][end..]}";
        return files;
    }

    private static string[] GeneratedTypes(IEnumerable<KeyValuePair<string, string>> files)
    {
        using var pe = new PEReader(new MemoryStream(Fixture.Build(files).Assembly));
        var metadata = pe.GetMetadataReader();
        return [.. metadata.MethodDefinitions.Select(h => metadata.GetString(metadata.GetMethodDefinition(h).Name)).Concat(metadata.TypeDefinitions.Select(h => metadata.GetString(metadata.GetTypeDefinition(h).Name))).Where(n => n.StartsWith('<')).Order(StringComparer.Ordinal)];
    }
}
