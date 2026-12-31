using System.Xml.Linq;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Session.Tests.Architecture;

/// <summary>
/// Keeps the code structure from tangling again: which project may use which, and numbers that may only fall. The rules and what to do about a red test:
/// docs/architecture/code-structure.md.
/// </summary>
[TestClass]
public sealed class CodeStructureTests
{
    private const string BaselineFile = "tests/Arcanum.Session.Tests/Architecture/code-structure.tsv";

    // Every project under src, each after those it uses, with all it may refer to.
    private static readonly (string Folder, string[] Projects, string[] Packages)[] Allowed =
    [
        ("Arcanum.Data", [], ["SharpZipLib"]),
        ("Arcanum.Simulation", [], []),
        ("Arcanum.Executable", [], []),
        ("Arcanum.Input", [], []),
        ("Arcanum.Scripting", ["Arcanum.Data"], []),
        ("Arcanum.Session", ["Arcanum.Executable", "Arcanum.Scripting", "Arcanum.Simulation"], []),
        ("Arcanum.World", ["Arcanum.Data", "Arcanum.Input", "Arcanum.Session", "Arcanum.Simulation"], []),
        ("Arcanum.Presentation", ["Arcanum.Data", "Arcanum.Input", "Arcanum.Scripting", "Arcanum.Session", "Arcanum.Simulation", "Arcanum.World"], []),
        ("Arcanum.Godot", ["Arcanum.Presentation"], []),
    ];

    internal static readonly Lazy<SourceModel> Game = new(() => new(Allowed.Select(project => new SourceProject(project.Folder, Files(project.Folder), project.Projects)).ToList()));

    [TestMethod]
    public void AProjectRefersOnlyToWhatItMay()
    {
        var found = Directory.GetFiles(Path.Combine(Root, "src"), "*.csproj", SearchOption.AllDirectories).Select(file => (Folder: Path.GetFileName(Path.GetDirectoryName(file)!), Text: File.ReadAllText(file))).ToList();
        CollectionAssert.AreEquivalent(Allowed.Select(project => project.Folder).ToList(), found.Select(project => project.Folder).ToList(), "a project was added or removed: say here what it may refer to");
        var faults = found.SelectMany(project => ReferenceFaults(project.Folder, project.Text)).ToList();
        Assert.AreEqual(0, faults.Count, string.Join('\n', faults));
    }

    [TestMethod]
    [DataRow("Arcanum.Session", """<Project Sdk="Microsoft.NET.Sdk"><ProjectReference Include="../Arcanum.World/Arcanum.World.csproj" /></Project>""", DisplayName = "a project above")]
    [DataRow("Arcanum.World", """<Project Sdk="Microsoft.NET.Sdk"><PackageReference Include="GodotSharp" /></Project>""", DisplayName = "the Godot package")]
    [DataRow("Arcanum.World", """<Project Sdk="Microsoft.NET.Sdk"><Reference Include="lib/GodotSharp.dll" /></Project>""", DisplayName = "the Godot library")]
    [DataRow("Arcanum.Presentation", """<Project Sdk="Godot.NET.Sdk/4.7.2"></Project>""", DisplayName = "the Godot SDK")]
    public void AReferenceThatIsNotAllowedIsFound(string folder, string project) => Assert.AreEqual(1, ReferenceFaults(folder, project).Count(fault => fault.StartsWith("NEW", StringComparison.Ordinal)));

    [TestMethod]
    public void OnlyTheClientNamesGodot()
    {
        var faults = GodotNames(Game.Value).ToList();
        Assert.AreEqual(0, faults.Count, string.Join('\n', faults));
        Assert.IsTrue(Game.Value.Files.Count(file => file.Project == "Arcanum.Godot") > 0);
    }

    [TestMethod]
    public void AnOptionOfTheRulesIsAppliedInOnePlace()
    {
        var faults = RuleOptionPlaces.Faults(Game.Value).ToList();
        Assert.AreEqual(0, faults.Count, string.Join('\n', faults));
        Assert.IsTrue(RuleOptionPlaces.Applying(Game.Value).Count >= Arcanum.Simulation.Settings.RuleOptions.All.Count);
    }

    [TestMethod]
    public void NothingGrowsAboveTheBaseline()
    {
        var path = Path.Combine(Root, BaselineFile);
        var text = File.ReadAllText(path);
        var found = new Measures(Game.Value).All();
        if (Environment.GetEnvironmentVariable("ARC_STRUCTURE_UPDATE") == "1")
        {
            var (lines, refused) = Baseline.Update(found, Baseline.Read(text));
            Assert.IsNotNull(lines, "the baseline only falls: " + string.Join("; ", refused));
            File.WriteAllText(path, string.Concat(text.Split('\n').Where(line => line.StartsWith('#')).Concat(lines.Select(line => line.ToString())).Select(line => line + "\n")));
            return;
        }
        var said = Baseline.Differences(found, Baseline.Read(text));
        Assert.AreEqual(0, said.Count, $"docs/architecture/code-structure.md says what to do; after LESS or a rename run the update it names.\n{string.Join('\n', said)}");
    }

    internal static IEnumerable<string> GodotNames(SourceModel model) => model.Files.Where(file => file.Project != "Arcanum.Godot")
        .SelectMany(file => file.Nodes<IdentifierNameSyntax>().Where(name => name.Identifier.Text is "Godot" or "GodotSharp" && First(name)).Select(name => $"{file.At(name)} names Godot; only src/Arcanum.Godot may"));

    // Godot.Node and global::Godot.Node, not Arcanum.Godot.
    private static bool First(IdentifierNameSyntax name) => name.Parent switch
    {
        QualifiedNameSyntax pair => pair.Left == name,
        MemberAccessExpressionSyntax pair => pair.Expression == name,
        AliasQualifiedNameSyntax => true,
        UsingDirectiveSyntax => true,
        _ => false,
    };

    private static IEnumerable<string> ReferenceFaults(string folder, string text)
    {
        var (_, projects, packages) = Allowed.Single(project => project.Folder == folder);
        var read = XDocument.Parse(text);
        List<string> Named(string kind) => read.Descendants(kind).Select(node => node.Attribute("Include")!.Value).ToList();
        var used = Named("ProjectReference").Select(path => path.Replace('\\', '/').Split('/')[^2]).ToList();
        foreach (var more in used.Except(projects).Concat(Named("PackageReference").Except(packages)).Concat(Named("Reference"))) yield return $"NEW reference: {folder} may not refer to {more}";
        foreach (var less in projects.Except(used).Concat(packages.Except(Named("PackageReference")))) yield return $"gone: {folder} no longer refers to {less}; take it off the list";
        var sdk = read.Root!.Attribute("Sdk")!.Value;
        if (folder != "Arcanum.Godot" && sdk != "Microsoft.NET.Sdk") yield return $"NEW reference: {folder} may not be built with {sdk}";
    }

    private static List<(string, string)> Files(string project)
    {
        var folder = Path.Combine(Root, "src", project);
        var files = Directory.GetFiles(folder, "*.cs", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(folder, file).Replace('\\', '/'))
            .Where(file => file.Split('/')[0] is not ("obj" or "bin" or ".godot")).Order(StringComparer.Ordinal).Select(file => (file, File.ReadAllText(Path.Combine(folder, file)))).ToList();
        // The client compiles this one file of another folder.
        if (project == "Arcanum.Godot") files.Add(("GodotInputAdapter.cs", File.ReadAllText(Path.Combine(Root, "src/Arcanum.Input.Godot/GodotInputAdapter.cs"))));
        return files;
    }

    private static readonly string Root = FindRoot();

    private static string FindRoot()
    {
        var folder = AppContext.BaseDirectory;
        while (folder is not null && !File.Exists(Path.Combine(folder, "Arcanum.Steamwoven.sln"))) folder = Path.GetDirectoryName(folder);
        return folder ?? throw new DirectoryNotFoundException("no checkout above the tests");
    }
}
