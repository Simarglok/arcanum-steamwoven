using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Session.Tests.Architecture;

/// <summary>
/// Finds the ways around the function that applies an option of the rules: a call of the formula it wraps, and a percentage taken anywhere else. The function
/// is marked with <c>AppliesRuleOption</c>, which names the option and the formula of the same class.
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
        var words = applying.Select(one => one.Formula).OfType<string>().Append("Percent").ToHashSet(StringComparer.Ordinal);
        foreach (var file in model.Files)
            foreach (var word in file.Nodes<IdentifierNameSyntax>().Where(word => words.Contains(word.Identifier.Text)))
            {
                // nameof(formula) calls nothing.
                if (word.Ancestors().OfType<InvocationExpressionSyntax>().Any(call => call.Expression is IdentifierNameSyntax { Identifier.Text: "nameof" })) continue;
                var meaning = model.Meaning(file).GetSymbolInfo(word);
                if ((meaning.Symbol ?? meaning.CandidateSymbols.FirstOrDefault()) is not IMethodSymbol called) continue;
                var around = word.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault() is { } method ? Name((IMethodSymbol)model.Meaning(file).GetDeclaredSymbol(method)!) : "";
                var name = Name(called);
                if (name == Options + ".Percent" ? !functions.Contains(around) : formulas.Contains(name) && !formulas[name].Contains(around))
                    yield return $"{file.At(word)} calls {called.Name} past the option; call {string.Join(" or ", formulas[name].Select(function => function.Split('.')[^1]).DefaultIfEmpty("a function marked AppliesRuleOption"))}";
            }
    }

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
            public sealed class RuleOptions { public static RuleOption Jump { get; } = new("jump"); internal int Percent(RuleOption option, int amount) => amount; }
            public sealed class AppliesRuleOptionAttribute(string option, string? formula = null) : Attribute;
        }
        namespace Arcanum.Session
        {
            using Arcanum.Simulation.Settings;
            public static class Jumps
            {
                public static int Height(int strength) => strength / 2;
                [AppliesRuleOption(nameof(RuleOptions.Jump), nameof(Height))]
                public static int TunedHeight(int strength, RuleOptions options) => options.Percent(RuleOptions.Jump, Height(strength));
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
    public void AWayAroundIsNamed(string other)
    {
        var faults = Faults(Rules, other);
        Assert.AreEqual(1, faults.Count, string.Join('\n', faults));
        StringAssert.StartsWith(faults[0], "Arcanum.World/Body.cs:1 calls ");
    }

    [TestMethod]
    public void AnOptionThatNothingAppliesIsNamed()
    {
        var faults = Faults(Rules.Replace("[AppliesRuleOption(nameof(RuleOptions.Jump), nameof(Height))]", ""));
        CollectionAssert.Contains(faults, "Jump is applied nowhere: mark the function beside its formula with AppliesRuleOption");
        Assert.AreEqual(1, Faults(Rules.Replace("nameof(RuleOptions.Jump), ", "\"Fly\", ")).Count(fault => fault == "TunedHeight applies Fly, which is no option"));
    }
}
