namespace Arcanum.IlCompare.Tests;

/// <summary>The port report: what counts as a way back, that no regrouping makes it fewer, and what a planned slice uses outside itself.</summary>
[TestClass]
public sealed class PortsTests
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
        public record Limits(int Most, int Least); public sealed class Peer { public void Work() { } public Action? Hook; }

        """;

    private static IReadOnlyList<string> Class(string members)
    {
        using var code = Fixture.Code([new("A.cs", $"{Ports}public sealed class Part {{ {members} }}")]);
        return new Ports([code], Path.GetTempPath()).Report("Game.Part", 10);
    }

    private static int Sum(string members) => int.Parse(Class(members)[0].Split(": ")[1].Split(' ')[0]);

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
    public void Regrouping_does_not_lower_the_number(string members) => Assert.IsGreaterThanOrEqualTo(5, Sum(members), string.Join('\n', Class(members)));

    [TestMethod]
    public void Plain_data_counts_in_a_record_and_a_class_with_methods_is_named_whole()
    {
        Assert.AreEqual(2, Sum("public Part(Limits limits, int one, string two) { }"));
        var report = Class("public Part(Peer peer) { } private Func<int>? _own; public static void Help(Action a) { }");
        Assert.StartsWith("class Game.Part: 0 ways back", report[0]);
        Assert.Contains("also given, whole classes: Peer", report[^1]);
        Assert.StartsWith("class Game.Part: 6 ways back (limit 5, 1 over)", Fixtured("public Part(IPort port, Bundle rest, Action more) { }"));
        static string Fixtured(string members) { using var code = Fixture.Code([new("A.cs", $"{Ports}public sealed class Part {{ {members} }}")]); return new Ports([code], Path.GetTempPath()).Report("Game.Part", 5)[0]; }
    }

    [TestMethod]
    public void The_open_side_of_a_shared_class_is_counted()
    {
        using var code = Fixture.Code([new("A.cs", "namespace Game; public sealed class Core { public int Revision { get; private set; } internal int Rules { get; set; } public void Revise() { Revision++; } private int _own; public int Own() => _own; }")]);
        var ports = new Ports([code], Path.GetTempPath());
        Assert.StartsWith("shared Game.Core: 5 open members (1 of them", ports.Size("Game.Core"));
        Assert.EndsWith("not there yet", ports.Size("Game.Scene"));
        Assert.EndsWith("not there yet", ports.Report("Game.Scene", 10).Single());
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
            Assert.StartsWith("slice flights: 8 members outside itself, 3 read and 5 that change state (limit 5, 3 over); 2 members and 2 fields of its own, 1 of them used by the rest", report[0], string.Join('\n', report));
            Assert.AreEqual("  change: Far, Name, _bag.Put, _marks.Clear, _seen", report[1]);
            Assert.AreEqual("  read: Deep, _bag, _marks", report[2]);
            Assert.EndsWith(": Revise", report[3]);
            Assert.EndsWith(": Half", report[4]);
            // From a method on: Launch is outside, and so is what only it uses.
            Assert.AreEqual("  read: _bag, _marks", ports.Report(new("late", "Game.Owner", 5, ["Flights.cs:Note"], new HashSet<string>()))[2]);
            Assert.ThrowsExactly<InvalidDataException>(() => ports.Report(new("late", "Game.Owner", 5, ["Flights.cs:Gone"], new HashSet<string>())));
            Assert.ThrowsExactly<InvalidDataException>(() => ports.Report(new("late", "Game.Owner", 5, ["Gone.cs"], new HashSet<string>())));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
