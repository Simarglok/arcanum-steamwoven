using System.Collections.Concurrent;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Arcanum.Session.Tests.Architecture;

/// <summary>One project to read: its name, its files (name and text) and the projects it refers to.</summary>
internal sealed record SourceProject(string Name, IReadOnlyList<(string File, string Text)> Files, IReadOnlyList<string> Uses);

/// <summary>
/// The source of the game's projects as the compiler understands it: what a name means, who writes it and in which file it stands. Read from the
/// files, not from a build. Types of packages (Godot, SharpZipLib) stay unknown, so the measures give the same numbers on every machine.
/// </summary>
internal sealed class SourceModel
{
    private const string ImplicitUsings = "global using System; global using System.Collections.Generic; global using System.IO; global using System.Linq; "
        + "global using System.Net.Http; global using System.Threading; global using System.Threading.Tasks;";

    private readonly Dictionary<string, CSharpCompilation> _compilations = new(StringComparer.Ordinal);

    public IReadOnlyList<SourceFile> Files { get; }

    /// <param name="projects">Each project after those it uses.</param>
    public SourceModel(IReadOnlyList<SourceProject> projects)
    {
        var parse = new CSharpParseOptions(LanguageVersion.Latest, DocumentationMode.Parse, preprocessorSymbols: ["DEBUG", "TRACE", "NET", "NET10_0", "NET10_0_OR_GREATER"]);
        var platform = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(path => Path.GetFileName(path) is var name && (name.StartsWith("System.", StringComparison.Ordinal) || name is "netstandard.dll" or "mscorlib.dll"))
            .Select(path => MetadataReference.CreateFromFile(path)).ToArray();
        var files = new List<SourceFile>();
        foreach (var project in projects)
        {
            var trees = project.Files.AsParallel().AsOrdered().Select(file => CSharpSyntaxTree.ParseText(file.Text, parse, file.File)).ToArray();
            var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true, nullableContextOptions: NullableContextOptions.Enable,
                metadataImportOptions: MetadataImportOptions.All);
            _compilations[project.Name] = CSharpCompilation.Create(project.Name, [CSharpSyntaxTree.ParseText(ImplicitUsings, parse), .. trees],
                [.. platform, .. Closure(project, projects).Select(used => _compilations[used].ToMetadataReference())], options);
            files.AddRange(trees.Select(tree => new SourceFile(project.Name, tree.FilePath, tree)));
        }
        Files = files;
    }

    public SemanticModel Meaning(SourceFile file) => _meanings.GetOrAdd(file.Tree, tree => _compilations[file.Project].GetSemanticModel(tree));
    private readonly ConcurrentDictionary<SyntaxTree, SemanticModel> _meanings = new();

    /// <summary>Finds a class by its full name, or null.</summary>
    public INamedTypeSymbol? Type(string name) => _compilations.Values.Select(compilation => compilation.Assembly.GetTypeByMetadataName(name)).FirstOrDefault(type => type is not null);

    private static IEnumerable<string> Closure(SourceProject project, IReadOnlyList<SourceProject> all) =>
        project.Uses.SelectMany(name => Closure(all.Single(other => other.Name == name), all).Prepend(name)).Distinct();
}

/// <summary>One source file: the project, the file name with its folders under the project, and what the compiler read.</summary>
internal sealed record SourceFile(string Project, string Path, SyntaxTree Tree)
{
    /// <summary>The project and the bare file name: a move into another folder does not change it.</summary>
    public string Key => $"{Project}/{System.IO.Path.GetFileName(Path)}";

    public string At(SyntaxNode node) => $"{Project}/{Path}:{Tree.GetLineSpan(node.Span).StartLinePosition.Line + 1}";

    public IEnumerable<T> Nodes<T>() where T : SyntaxNode => Tree.GetRoot().DescendantNodes().OfType<T>();
}
