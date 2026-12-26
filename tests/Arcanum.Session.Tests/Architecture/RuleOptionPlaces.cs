using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Session.Tests.Architecture;

/// <summary>
/// Finds the ways around the function that applies an option of the rules: a call of the formula it wraps, an option read or scaled by in the rules, the session or
/// the world outside such a function, and an award scaled twice. The function is marked with <c>AppliesRuleOption</c>, which names the option and the formula of the
/// same class. It does not see a function given options other than those of the session.
/// </summary>
internal static class RuleOptionPlaces
{
    private const string Options = "Arcanum.Simulation.Settings.RuleOptions";

    /// <summary>Lists each function that applies an option: the option and the formula it wraps, if it names one.</summary>
    public static IReadOnlyList<(IMethodSymbol Function, string Option, string? Formula)> Applying(SourceModel model) =>
        (from file in model.Files
         from method in file.Nodes<MethodDeclarationSyntax>()
         where method.AttributeLists.SelectMany(list => list.Attributes).Any(mark => mark.Name.ToString().Contains("AppliesRuleOption", StringComparison.Ordinal))
         let function = (IMethodSymbol)model.Meaning(file).GetDeclaredSymbol(method)!
         from mark in function.GetAttributes()
         where mark.AttributeClass?.Name == "AppliesRuleOptionAttribute"
         select (function, (string)mark.ConstructorArguments[0].Value!, (string?)mark.ConstructorArguments[1].Value)).ToList();

    public static IEnumerable<string> Faults(SourceModel model)
    {
        var applying = Applying(model);
        var options = model.Type(Options)!.GetMembers().OfType<IPropertySymbol>().Where(member => member is { IsStatic: true, Type.Name: "RuleOption" }).Select(member => member.Name).ToList();
        foreach (var option in options.Except(applying.Select(one => one.Option))) yield return $"{option} is applied nowhere: mark the function beside its formula with AppliesRuleOption";
        foreach (var one in applying.Where(one => !options.Contains(one.Option))) yield return $"{one.Function.Name} applies {one.Option}, which is no option";
        foreach (var one in applying.Where(one => one.Formula is not null && one.Function.ContainingType.GetMembers(one.Formula).IsEmpty)) yield return $"{one.Function.Name} wraps {one.Formula}, which its class does not have";
        var functions = applying.Select(one => Name(one.Function)).ToHashSet(StringComparer.Ordinal);
        var formulas = applying.Where(one => one.Formula is not null).ToLookup(one => $"{one.Function.ContainingType.ToDisplayString()}.{one.Formula}", one => Name(one.Function));
        // A function without a formula scales what another one of the same option gives it.
        var inner = applying.Where(one => one.Formula is null).ToDictionary(one => Name(one.Function), one => applying.Where(other => other.Option == one.Option && other.Formula is not null).Select(other => Name(other.Function)).ToHashSet(StringComparer.Ordinal));
        var words = applying.Select(one => one.Formula ?? one.Function.Name).Append("Percent").ToHashSet(StringComparer.Ordinal);
        foreach (var read in Reads(model, functions)) yield return read;
        foreach (var file in model.Files)
            foreach (var word in file.Nodes<IdentifierNameSyntax>().Where(word => words.Contains(word.Identifier.Text)))
            {
                // nameof(formula) calls nothing.
                if (word.Ancestors().OfType<InvocationExpressionSyntax>().Any(call => call.Expression is IdentifierNameSyntax { Identifier.Text: "nameof" })) continue;
                var meaning = model.Meaning(file).GetSymbolInfo(word);
                if ((meaning.Symbol ?? meaning.CandidateSymbols.FirstOrDefault()) is not IMethodSymbol called) continue;
                var around = Around(model, file, word);
                var name = Name(called);
                if (inner.TryGetValue(name, out var outer) && !outer.Contains(around)) yield return $"{file.At(word)} calls {called.Name}, which only {string.Join(" and ", outer.Select(function => function.Split('.')[^1]))} may";
                if (name == Options + ".Percent" ? !functions.Contains(around) : formulas.Contains(name) && !formulas[name].Contains(around))
                    yield return $"{file.At(word)} calls {called.Name} past the option; call {string.Join(" or ", formulas[name].Select(function => function.Split('.')[^1]).DefaultIfEmpty("a function marked AppliesRuleOption"))}";
            }
    }

    // The windows and the settings file show and keep the numbers; a rule applies them.
    private static IEnumerable<string> Reads(SourceModel model, HashSet<string> functions) =>
        from file in model.Files
        where file.Project is "Arcanum.Simulation" or "Arcanum.Session" or "Arcanum.World" && Path.GetFileName(file.Path) is not ("RuleOptions.cs" or "LauncherSettings.cs")
        from read in file.Nodes<ElementAccessExpressionSyntax>()
        where model.Meaning(file).GetSymbolInfo(read).Symbol is IPropertySymbol { IsIndexer: true } symbol && symbol.ContainingType.ToDisplayString() == Options && !functions.Contains(Around(model, file, read))
        select $"{file.At(read)} reads an option itself; call a function marked AppliesRuleOption";

    private static string Around(SourceModel model, SourceFile file, SyntaxNode node) =>
        node.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault() is { } method ? Name((IMethodSymbol)model.Meaning(file).GetDeclaredSymbol(method)!) : "";

    private static string Name(IMethodSymbol method) => $"{method.ContainingType.ToDisplayString()}.{method.Name}";
}

/// <summary>Shows each way around an option with a planted fault.</summary>
[TestClass]
public sealed class RuleOptionPlacesTests
{
    private const string Rules = """
        namespace Arcanum.Simulation.Settings
        {
            public sealed record RuleOption(string Name);
            public sealed class RuleOptions { public static RuleOption Jump { get; } = new("jump"); internal int Percent(RuleOption option, int amount) => amount; public int this[RuleOption option] => 100; }
            public sealed class AppliesRuleOptionAttribute(string option, string? formula = null) : Attribute;
        }
        namespace Arcanum.Session
        {
            using Arcanum.Simulation.Settings;
            public static class Jumps
            {
                public static int Height(int strength) => strength / 2;
                [AppliesRuleOption(nameof(RuleOptions.Jump), nameof(Height))]
                public static int TunedHeight(int strength, RuleOptions options) => Scaled(Height(strength), options);
                [AppliesRuleOption(nameof(RuleOptions.Jump))]
                public static int Scaled(int height, RuleOptions options) => options.Percent(RuleOptions.Jump, height);
            }
        }
        """;

    private static List<string> Faults(string rules, string other = "") => RuleOptionPlaces.Faults(PlantedFaultTests.Program(new()
    {
        ["Arcanum.Session/Jumps.cs"] = rules,
        ["Arcanum.World/Body.cs"] = "using Arcanum.Session; using Arcanum.Simulation.Settings; namespace Arcanum.World; public static class Body { " + other + " }",
    })).ToList();

    [TestMethod]
    public void TheMarkedFunctionIsTheOneWay() =>
        Assert.AreEqual("", string.Join('\n', Faults(Rules, "public static int Leap(RuleOptions options) => Jumps.TunedHeight(8, options); public static string Named => nameof(Jumps.Height); public static int Height() => 1; public static int Own => Height();")));

    [TestMethod]
    [DataRow("public static int Leap() => Jumps.Height(8);", DisplayName = "a call")]
    [DataRow("public static readonly Func<int, int> Leap = Jumps.Height;", DisplayName = "the function handed on")]
    [DataRow("public static int Leap(RuleOptions options) => options.Percent(RuleOptions.Jump, 8);", DisplayName = "a percentage of its own")]
    [DataRow("public static int Leap(RuleOptions options) => 8 * options[RuleOptions.Jump] / 100;", DisplayName = "the number read")]
    [DataRow("public static int Leap(RuleOptions options) => Jumps.Scaled(8, options);", DisplayName = "scaled once more")]
    public void AWayAroundIsNamed(string other)
    {
        var faults = Faults(Rules, other);
        Assert.AreEqual(1, faults.Count, string.Join('\n', faults));
        StringAssert.StartsWith(faults[0], "Arcanum.World/Body.cs:1 ");
    }

    [TestMethod]
    public void AnOptionThatNothingAppliesIsNamed()
    {
        var faults = Faults(Rules.Replace("[AppliesRuleOption(nameof(RuleOptions.Jump), nameof(Height))]", "").Replace("[AppliesRuleOption(nameof(RuleOptions.Jump))]", ""));
        CollectionAssert.Contains(faults, "Jump is applied nowhere: mark the function beside its formula with AppliesRuleOption");
        Assert.AreEqual(1, Faults(Rules.Replace("nameof(RuleOptions.Jump), ", "\"Fly\", ")).Count(fault => fault == "TunedHeight applies Fly, which is no option"));
    }
}
