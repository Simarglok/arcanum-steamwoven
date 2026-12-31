using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;

[assembly: Parallelize(Scope = ExecutionScope.MethodLevel)]

namespace Arcanum.IlCompare.Tests;

/// <summary>A small program in several files, compiled in memory like the project's Debug build, with one of every kind of code the comparison must see.</summary>
internal static class Fixture
{
    public const string Main = "Main.cs", Second = "Second.cs", Other = "Other.cs";
    public const string Table = "obj/Godot.SourceGenerators/Godot.SourceGenerators.ScriptMethodsGenerator/Node_ScriptMethods.generated.cs", Regexes = "obj/RegexGenerator.g.cs";

    /// <summary>The files with the line end the tests look for: a raw string has that of its checkout, and on Windows that is CRLF.</summary>
    public static readonly IReadOnlyDictionary<string, string> Files = new Dictionary<string, string>
    {
        [Main] = """
            using System; using System.Collections.Generic; using System.Linq; using System.Threading.Tasks;
            namespace Game;
            public static class Log { public static int Count; public static List<string> Lines = new(); public static int Next(string s) { Lines.Add(s); return ++Count; } public static void Put(int v) { } public static void Put(long v) { } }
            public interface IRule { int Cost() => 1; int Range(); }
            public sealed class Sword : IRule { public int Cost() => 5; public int Range() => 2; }
            public class Mark : Attribute { public Mark(string name) { Name = name; } public string Name { get; } public int Order { get; set; } }
            public enum Kind : byte { None = 0, Fire = 4 }
            public struct Cell { public int X; public int Y; }
            public partial class World
            {
                private readonly int _first = Log.Next("first");
                private readonly int _second = Log.Next("second");
                private static readonly int Base = 10;
                private static readonly int Twice = Base * 2;
                private readonly Func<int, int> _plus = v => v + 7;
                public event Action? Changed;
                private void Refresh() { }
                private void Redraw() { }
                [Mark("walk", Order = 1)]
                public void Walk(int steps = 3) { Refresh(); Redraw(); }
                public void Bind(World other) { other.Changed += Refresh; other.Changed += Redraw; }
                public int Limit() => 25;
                public double Factor() => 0.0;
                public string Title() => "sword";
                public bool Near(int a) => a < 4;
                public int Sum(int a, int b) => a + b;
                public void Speak() { Log.Put(1); Walk(); }
                public void Load() { Refresh(); try { Redraw(); } catch (InvalidOperationException) { Log.Put(2); } finally { Log.Put(3); } }
                public static int[] Costs() => new[] { 1, 2, 3, 4, 5, 6 };
                public int Pick(Kind kind) => kind switch { Kind.None => 1, Kind.Fire => 2, _ => 3 };
                protected virtual void Hook() { }
            }
            public partial class World
            {
                public int Closure(List<int> items, int low, int high) { var sum = 0; items.ForEach(i => { if (i > low) sum += i; }); return sum + high; }
                public int Lambdas(List<int> items) => items.Select(i => i * 2).Where(i => i > 3).Sum();
                public IEnumerable<int> Steps(int n) { yield return n; for (var i = 0; i < n; i++) yield return i; }
                public async Task<int> Wait(Task<int> a, Task<int> b) { var x = await a; var y = await b; return x - y; }
                public int Local(int n) { return Inner(n) + 1; int Inner(int v) => v * v + n; }
                public Action Group() => Tick;
                public object Anonymous() => new { Name = "a", Size = 3 }.Size;
                private static void Tick() { }
                public sealed class Nested { public int Deep(int[] v) => v.Count(i => i == 6); }
            }
            public class Box<T> where T : class { private T? _value; public Func<T?> Reader(T value) { _value = value; return () => { var copy = _value; return copy; }; } public T? Get<TKey>(TKey key) where TKey : struct { Func<string> f = () => key.ToString() + "k"; return f() == "" ? null : _value; } }
            """,
        [Second] = """
            using System;
            namespace Game;
            public partial class World { private readonly int _third = "third".Length; private readonly string _name = "world"; private static readonly string Greeting = "hail"; public Func<int> Far() => () => 11; }
            """,
        [Other] = """
            using System;
            namespace Godot { [AttributeUsage(AttributeTargets.Class)] public class ScriptPathAttribute : Attribute { public ScriptPathAttribute(string path) { } } public class AssemblyHasScriptsAttribute : Attribute { public AssemblyHasScriptsAttribute(Type[] types) { } } }
            namespace Game { [Godot.ScriptPath("res://Node.cs")] public partial class Node { public int Id { get; set; } public int Age { get; set; } public string Own() => "res://Node.cs"; public void Run() { } public void Stop() { } } }
            """,
        [Table] = """
            [assembly: Godot.AssemblyHasScriptsAttribute(new System.Type[] { typeof(Game.Node), typeof(Game.World) })]
            namespace Game;
            public partial class Node
            {
                public System.Collections.Generic.List<string> Methods() { var list = new System.Collections.Generic.List<string>(2); list.Add("Run"); list.Add("Stop"); return list; }
                public bool Invoke(string method, int count, out int ret)
                {
                    if (method == "Run" && count == 0) { Run(); ret = 0; return true; }
                    if (method == "Stop" && count == 0) { Stop(); ret = 0; return true; }
                    return Missing(method, out ret);
                }
                private bool Missing(string method, out int ret) { ret = method.Length; return false; }
            }
            """,
        [Regexes] = """
            namespace Game;
            file sealed class Word_0 { public static readonly Word_0 Instance = new(); public int Match(string s) => s.Length; }
            file sealed class Number_1 { public static readonly Number_1 Instance = new(); public int Match(string s) => s.Length + 1; }
            public static class Patterns { public static int Word(string s) => Word_0.Instance.Match(s); public static int Number(string s) => Number_1.Instance.Match(s); }
            """,
    }.ToDictionary(file => file.Key, file => file.Value.ReplaceLineEndings("\n"));

    private static readonly MetadataReference[] References = [.. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
        .Where(p => Path.GetFileName(p) is "System.Private.CoreLib.dll" or "System.Runtime.dll" or "System.Linq.dll" or "System.Collections.dll").Select(p => MetadataReference.CreateFromFile(p))];

    /// <summary>The files with one text replaced, which must stand there exactly once.</summary>
    public static Dictionary<string, string> With(string file, string old, string now)
    {
        var files = new Dictionary<string, string>(Files);
        Assert.HasCount(2, files[file].Split(old), $"'{old}' must stand in {file} once");
        files[file] = files[file].Replace(old, now, StringComparison.Ordinal);
        return files;
    }

    /// <summary>The compiled files, in the given order: the order decides how the parts of a partial class follow each other.</summary>
    public static (byte[] Assembly, byte[] Pdb) Build(IEnumerable<KeyValuePair<string, string>> files, OptimizationLevel level = OptimizationLevel.Debug)
    {
        var trees = files.Select(f => CSharpSyntaxTree.ParseText(f.Value, path: f.Key, encoding: System.Text.Encoding.UTF8));
        var compilation = CSharpCompilation.Create("Arcanum.Fixture", trees, References, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: level, nullableContextOptions: NullableContextOptions.Enable, deterministic: true));
        using var assembly = new MemoryStream();
        using var pdb = new MemoryStream();
        var result = compilation.Emit(assembly, pdb, options: new EmitOptions(debugInformationFormat: DebugInformationFormat.PortablePdb));
        Assert.IsTrue(result.Success, string.Join('\n', result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        return (assembly.ToArray(), pdb.ToArray());
    }

    public static Report Compare(IEnumerable<KeyValuePair<string, string>> before, IEnumerable<KeyValuePair<string, string>> after, IReadOnlyDictionary<string, string>? scripts = null, OptimizationLevel level = OptimizationLevel.Debug,
        MoveMap? map = null, PinRoots? roots = null)
    {
        map ??= new MoveMap([]);
        using var left = Open(before, scripts, level, map, isBase: true);
        using var right = Open(after, null, level, map, isBase: false);
        if (!map.IsEmpty)
        {
            map.Check(left.AllNames().ToHashSet(), right.AllNames().ToHashSet());
            left.Fill();
            right.Fill();
        }
        return Comparison.Compare(left, right, map, roots);
    }

    public static AssemblyCode Code(IEnumerable<KeyValuePair<string, string>> files) => Open(files, null, OptimizationLevel.Debug, new MoveMap([]), isBase: false);

    private static AssemblyCode Open(IEnumerable<KeyValuePair<string, string>> files, IReadOnlyDictionary<string, string>? scripts, OptimizationLevel level, MoveMap map, bool isBase)
    {
        var (assembly, pdb) = Build(files, level);
        return new(new MemoryStream(assembly), new MemoryStream(pdb), scripts, map, isBase);
    }
}
