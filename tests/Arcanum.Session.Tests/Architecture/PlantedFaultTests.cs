using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Session.Tests.Architecture;

/// <summary>Shows that each rule turns red: a small program with the class names of the game fits its baseline, and one planted fault does not.</summary>
[TestClass]
public sealed class PlantedFaultTests
{
    private static readonly Dictionary<string, string> Clean = new()
    {
        ["Arcanum.Session/Rules.cs"] = """
            namespace Arcanum.Session;
            public enum RuleMode { Steamwoven, Original }
            public sealed record CombatProfile { public static CombatProfile Steamwoven { get; } = new(); }
            public sealed class GameRules { public RuleMode Mode { get; } public CombatProfile Combat { get; } = CombatProfile.Steamwoven; public string Name => ""; }
            """,
        ["Arcanum.Session/Owner.cs"] = """
            namespace Arcanum.Session;
            public sealed partial class GameSessionOwner
            {
                private readonly PartyDomain _party = new();
                private readonly SessionCore _core = new();
                private int _luck { get => _core.Random; set => _core.Random = value; }
                private int _gold;
                public int Step { get; private set; }
                public void Pay(int gold) => _gold -= gold;
                public void Walk(int to) { _core.Actor = to; _luck = to; }
            }
            internal sealed class SessionCore { internal int Random { get; set; } internal int Actor { get; set; } internal void Revise() { } }
            """,
        ["Arcanum.Session/Party.cs"] = """
            namespace Arcanum.Session;
            internal sealed class PartyDomain
            {
                private readonly List<string> _order = [];
                internal IReadOnlyList<string> Order => _order;
                internal int Size { get; set; }
                internal void Join(string who) { _order.Add(who); Size++; }
            }
            public sealed partial class GameSessionOwner { public void Join(string who) => _party.Join(who); }
            """,
        ["Arcanum.World/Ports.cs"] = """
            using Arcanum.Session;
            namespace Arcanum.World;
            public sealed record AreaScriptWorld(Func<int> Cell);
            public sealed record AreaAiScene { public required int Map { get; init; } }
            public sealed record AreaAiSharedPorts { public required int Group { get; init; } }
            public static class Fight { public static void Hit(CombatProfile rules, int times = 1) { } }
            """,
        ["Arcanum.Godot/App.cs"] = """
            namespace Arcanum.TerrainViewer;
            public partial class TerrainViewerApp : Godot.Node3D
            {
                private int _frame;
                private readonly ViewerScene _scene = new();
                private string? _mapName { get => _scene.MapName; set => _scene.MapName = value; }
                public override void _Process(double delta) => _frame++;
                private void Leave() { _mapName = null; _scene.MapName = null; _scene.Kit.Take(null); }
            }
            internal sealed class ViewerScene { public string? MapName { get; internal set; } public HeroKitTables Kit { get; } = new(); }
            internal sealed class HeroKitTables { public string? Wear { get; internal set; } internal void Take(string? wear) => Wear = wear; internal string? Worn() => Wear; }
            """,
    };

    private static readonly IReadOnlyList<Allowed> Fits = new Measures(Program([])).All().Select(one => new Allowed(one.Rule, one.Name, one.Count, "")).ToList();

    [TestMethod]
    public void TheCleanProgramHasOnlyItsSize() =>
        CollectionAssert.AreEquivalent(new[] { "lines", "lines", "files", "files" }, Fits.Select(line => line.Rule).ToArray());

    [TestMethod]
    [DataRow("lines GameSessionOwner", "Arcanum.Session/Owner.cs", "\n// more\n")]
    [DataRow("files TerrainViewerApp", "Arcanum.Godot/More.cs", "namespace Arcanum.TerrainViewer; public partial class TerrainViewerApp { }")]
    [DataRow("field-written-elsewhere GameSessionOwner._gold", "Arcanum.Session/Party.cs", "public sealed partial class GameSessionOwner { public void Rob() => _gold = 0; }")]
    [DataRow("field-written-elsewhere GameSessionOwner._gold", "Arcanum.Session/Party.cs", "public sealed partial class GameSessionOwner { public void Read(string text) => int.TryParse(text, out _gold); }")]
    [DataRow("field-written-elsewhere GameSessionOwner.Step", "Arcanum.Session/Party.cs", "public sealed partial class GameSessionOwner { public void Next() => Step++; }")]
    [DataRow("field-written-elsewhere TerrainViewerApp._frame", "Arcanum.Godot/More.cs", "namespace Arcanum.TerrainViewer; public partial class TerrainViewerApp { public void Reset() => (_frame, _) = (0, 1); }")]
    [DataRow("field-written-elsewhere TerrainViewerApp._mapName", "Arcanum.Godot/More.cs", "namespace Arcanum.TerrainViewer; public partial class TerrainViewerApp { public void Reset() => _mapName = null; }")]
    [DataRow("scene-write Arcanum.Godot/More.cs", "Arcanum.Godot/More.cs", "namespace Arcanum.TerrainViewer; internal sealed class Sound(ViewerScene scene) { public void Stop() => scene.MapName = null; }")]
    [DataRow("scene-write Arcanum.Godot/More.cs", "Arcanum.Godot/More.cs", "namespace Arcanum.TerrainViewer; internal sealed class Doll(ViewerScene scene) { public void Strip() => scene.Kit.Wear = null; }")]
    [DataRow("scene-write Arcanum.Godot/More.cs", "Arcanum.Godot/More.cs", "namespace Arcanum.TerrainViewer; internal sealed class Doll(ViewerScene scene) { public void Strip() => scene.Kit.Take(null); }")]
    [DataRow("scene-write Arcanum.Godot/More.cs", "Arcanum.Godot/More.cs", "namespace Arcanum.TerrainViewer; internal sealed class Doll(ViewerScene scene) { public void Strip() { var clear = scene.Kit.Take; clear(null); } }")]
    [DataRow("scene-write Arcanum.Godot/More.cs", "Arcanum.Godot/More.cs", "namespace Arcanum.TerrainViewer; internal sealed class Doll(ViewerScene? scene) { public void Strip() => scene?.Kit.Take(null); }")]
    [DataRow("state-write PartyDomain from Arcanum.Session/Owner.cs", "Arcanum.Session/Owner.cs", "public sealed class Thief { internal void Take(PartyDomain party) => party.Size = 0; }")]
    [DataRow("open-collection PartyDomain.Led", "Arcanum.Session/Party.cs", "", "internal IReadOnlyList<string> Order", "internal Dictionary<string, int> Led { get; } = []; internal IReadOnlyList<string> Order")]
    [DataRow("open-collection WeatherDomain.Winds", "Arcanum.Session/Party.cs", "internal sealed class WeatherDomain { internal readonly int[] Winds = []; }")]
    [DataRow("state-write WeatherDomain from Arcanum.Session/Party.cs", "Arcanum.Session/Party.cs", "internal sealed class WeatherDomain { internal List<string> Winds { get; } = []; } internal static class Storm { internal static void Blow(WeatherDomain sky) => sky.Winds.Add(\"n\"); }")]
    [DataRow("state-write WeatherDomain from Arcanum.Session/Party.cs", "Arcanum.Session/Party.cs", "internal sealed class WeatherDomain { internal List<string>? Winds { get; } } internal static class Storm { internal static void Blow(WeatherDomain? sky) => sky?.Winds?.Add(\"n\"); }")]
    [DataRow("open-collection WeatherDomain.Winds", "Arcanum.Session/Party.cs", "internal sealed class Gusts : SortedDictionary<int, int> { } internal sealed class WeatherDomain { internal Gusts Winds { get; } = []; }")]
    [DataRow("open-collection WeatherDomain.Of", "Arcanum.Session/Party.cs", "internal sealed class WeatherDomain { private readonly List<string> _winds = [], _rains = []; internal List<string> Of(int kind) => kind switch { 0 => _winds, _ => _rains }; }")]
    [DataRow("optional-port AreaScriptWorld.Kill", "Arcanum.World/Ports.cs", "", "Func<int> Cell", "Func<int> Cell, Func<bool>? Kill = null")]
    [DataRow("optional-port AreaAiScene.Doors", "Arcanum.World/Ports.cs", "", "public required int Map", "public Func<int>? Doors { get; init; } public required int Map")]
    [DataRow("optional-port AreaAiSharedPorts.Traps", "Arcanum.World/Ports.cs", "", "public required int Group", "public Func<int>? Traps { get; init; } public required int Group")]
    [DataRow("defaulted-rules Fight.Hit(rules)", "Arcanum.World/Ports.cs", "", "CombatProfile rules,", "CombatProfile? rules = null,")]
    [DataRow("defaulted-rules Blow..ctor(Mode)", "Arcanum.World/Ports.cs", "public sealed record Blow(RuleMode Mode = RuleMode.Steamwoven);")]
    [DataRow("defaulted-rules Blow.Rules", "Arcanum.World/Ports.cs", "public sealed class Blow { public CombatProfile Rules { get; init; } = CombatProfile.Steamwoven; }")]
    [DataRow("holds-large-class Host holds GameSessionOwner", "Arcanum.World/Ports.cs", "public sealed class Host(GameSessionOwner session) { public int Step => session.Step; }")]
    [DataRow("holds-large-class Host holds GameSessionOwner", "Arcanum.World/Ports.cs", "public sealed class Host { private readonly Func<GameSessionOwner?> _session = () => null; }")]
    [DataRow("holds-large-class Host holds TerrainViewerApp", "Arcanum.Godot/More.cs", "namespace Arcanum.TerrainViewer; public sealed class Host { private TerrainViewerApp? _app; }")]
    public void APlantedFaultIsNamed(string fault, string file, string added, string from = "", string to = "")
    {
        var said = Baseline.Differences(new Measures(Program(new() { [file] = (from.Length == 0 ? Clean.GetValueOrDefault(file, "") : Clean[file].Replace(from, to)) + added })).All(), Fits);
        Assert.IsTrue(said.Any(line => line.StartsWith($"MORE {fault}:", StringComparison.Ordinal)), string.Join('\n', said));
    }

    [TestMethod]
    public void AChangeOfAPartThatAStateClassHoldsIsAWrite() => APlantedFaultIsNamed("state-write WeatherDomain from Arcanum.Session/Party.cs", "Arcanum.Session/Party.cs",
        "internal sealed class Drops { private int _fell; internal void AddPool(int size) => _fell += size; } internal sealed class WeatherDomain { internal Drops Rain { get; } = new(); } " +
        "internal static class Storm { internal static void Burst(WeatherDomain sky) => sky.Rain.AddPool(1); }");

    [TestMethod]
    public void AListMadeForTheCallerIsNoOpenCollection() => Assert.IsFalse(new Measures(Program(new() { ["Arcanum.Session/Sky.cs"] =
        "namespace Arcanum.Session; internal sealed class WeatherDomain { private readonly List<string> _winds = []; internal string[] Capture() => _winds.ToArray(); internal List<string> Copy() { return new(_winds); } }" })).All().Any(one => one.Rule == "open-collection"));

    [TestMethod]
    public void ReadingTheSceneIsNoWrite() => Assert.IsFalse(new Measures(Program(new() { ["Arcanum.Godot/More.cs"] =
        "namespace Arcanum.TerrainViewer; internal sealed class Doll(ViewerScene scene) { public string? Worn() => scene.Kit.Worn() ?? scene.MapName; }" })).All().Any(one => one.Rule == "scene-write"));

    [TestMethod]
    [DataRow("field-written-elsewhere GameSessionOwner._luck", "Arcanum.Session/Party.cs", "public sealed partial class GameSessionOwner { public void Roll() => _luck = 6; }")]
    [DataRow("core-write Arcanum.Session/Party.cs", "Arcanum.Session/Party.cs", "internal sealed class Flights(SessionCore core) { internal void Land() => core.Actor = 0; }")]
    [DataRow("core-write Arcanum.Session/Party.cs", "Arcanum.Session/Party.cs", "internal sealed class Flights(SessionCore? core) { internal void Land() { if (core is not null) (core.Actor, _) = (1, 2); } }")]
    [DataRow("core-write Arcanum.Session/Party.cs", "Arcanum.Session/Party.cs", "internal sealed class Flights(SessionCore core) { internal void Land() => ((core.Actor, _), _) = ((1, 2), 3); }")]
    [DataRow("core-reaches PartyDomain", "Arcanum.Session/Owner.cs", "", "internal void Revise()", "internal Dictionary<int, PartyDomain>.ValueCollection? Guests { get; } internal void Revise()")]
    [DataRow("core-reaches PartyDomain", "Arcanum.Session/Owner.cs", "", "internal void Revise()", "internal PartyDomain? Party { get; } internal void Revise()")]
    [DataRow("core-reaches PartyDomain", "Arcanum.Session/Owner.cs", "internal interface IRoom { Func<IReadOnlyList<PartyDomain>> Guests(); }", "internal void Revise()", "internal IRoom? Room { get; } internal void Revise()")]
    [DataRow("core-reaches GameSessionOwner", "Arcanum.Session/Owner.cs", "", "internal void Revise()", "internal void Revise(GameSessionOwner owner)")]
    public void APlantedFaultAtTheCoreIsNamed(string fault, string file, string added, string from = "", string to = "") => APlantedFaultIsNamed(fault, file, added, from, to);

    [TestMethod]
    public void APartMayUseTheCore() => Assert.IsFalse(new Measures(Program(new() { ["Arcanum.Session/Sky.cs"] =
        "namespace Arcanum.Session; internal sealed class Flights(SessionCore core) { internal int Launch() { core.Random = 4; core.Revise(); return core.Actor; } }" })).All().Any(one => one.Rule.StartsWith("core-", StringComparison.Ordinal)));

    [TestMethod]
    public void OverloadsThatShareANameCountTogether() => Assert.AreEqual(2, new Measures(Program(new() { ["Arcanum.World/Two.cs"] =
        "using Arcanum.Session; public static class Two { public static void Hit(CombatProfile? rules = null) { } public static void Hit(int times, CombatProfile? rules = null) { } }" })).All().Single(one => one.Rule == "defaulted-rules").Count);

    [TestMethod]
    [DataRow(1000, 0)]
    [DataRow(1001, 1)]
    public void AFileOverAThousandLinesIsNamed(int lines, int faults) => Assert.AreEqual(faults,
        Baseline.Differences(new Measures(Program(new() { ["Arcanum.World/Long.cs"] = string.Concat(Enumerable.Repeat("//\n", lines)) })).All(), Fits).Count(line => line.StartsWith("MORE long-file Arcanum.World/Long.cs", StringComparison.Ordinal)));

    [TestMethod]
    [DataRow("using Godot;")]
    [DataRow("namespace Arcanum.World; public sealed class Body { private global::Godot.Node? _node; }")]
    public void GodotBelowTheClientIsNamed(string text)
    {
        Assert.AreEqual(1, CodeStructureTests.GodotNames(Program(new() { ["Arcanum.World/Body.cs"] = text })).Count());
        Assert.AreEqual(0, CodeStructureTests.GodotNames(Program([])).Count(), "the client may");
    }

    [TestMethod]
    public void ANumberFollowsWhenItFalls()
    {
        Measured Wrote(string rule, string name, int count) => new(rule, name, count, []);
        Allowed Line(string rule, string name, int count) => new(rule, name, count, "");
        Assert.AreEqual(1, Baseline.Differences([Wrote("state-write", "A", 2)], [Line("state-write", "A", 3)]).Count, "less has to be written down");
        Assert.AreEqual(1, Baseline.Differences([], [Line("open-collection", "A.B", 1)]).Count, "so has nothing");
        Assert.AreEqual(0, Baseline.Differences([Wrote("lines", "A", 750)], [Line("lines", "A", 1000)]).Count);
        Assert.AreEqual(1, Baseline.Differences([Wrote("lines", "A", 749)], [Line("lines", "A", 1000)]).Count);
        // Two tasks lowered one number, and the merge kept both lines.
        var both = new[] { Line("state-write", "A", 9), Line("state-write", "A", 7) };
        Assert.AreEqual(2, Baseline.Differences([Wrote("state-write", "A", 6)], both).Count, "twice, and less");
        Assert.AreEqual("state-write\tA\t6", Baseline.Update([Wrote("state-write", "A", 6)], both).Lines!.Single().ToString());
    }

    [TestMethod]
    public void TheUpdateNeverRaises()
    {
        Allowed[] before = [new("open-collection", "A.Old", 1, "why"), new("lines", "A", 10, ""), new("lines", "B", 10, ""), new("long-file", "a.cs", 1, "")];
        List<Measured> Now(string collection, int lines, string file) => [new("open-collection", collection, 1, []), new("lines", "A", lines, []), new("lines", "B", 1, []), new("long-file", file, 1, [])];
        Assert.AreEqual("why", Baseline.Update(Now("A.Old", 10, "a.cs"), before).Lines![^1].Reason);
        Assert.IsNotNull(Baseline.Update(Now("A.New", 10, "a.cs"), before).Lines, "a rename");
        Assert.IsNull(Baseline.Update([.. Now("A.Old", 10, "a.cs"), new("open-collection", "A.New", 1, [])], before).Lines, "one more");
        Assert.IsNull(Baseline.Update(Now("A.Old", 11, "a.cs"), before).Lines, "one class grows while the other shrinks");
        Assert.IsNull(Baseline.Update(Now("A.Old", 10, "b.cs"), before).Lines, "another long file");
    }

    internal static SourceModel Program(Dictionary<string, string> changed)
    {
        var files = Clean.Where(file => !changed.ContainsKey(file.Key)).Concat(changed).ToLookup(file => file.Key.Split('/')[0], file => (file.Key.Split('/')[1], file.Value));
        return new([new("Arcanum.Session", files["Arcanum.Session"].ToList(), []), new("Arcanum.World", files["Arcanum.World"].ToList(), ["Arcanum.Session"]), new("Arcanum.Godot", files["Arcanum.Godot"].ToList(), ["Arcanum.World", "Arcanum.Session"])]);
    }
}
