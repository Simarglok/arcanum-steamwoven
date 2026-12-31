using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Session.Tests.Architecture;

/// <summary>
/// The hero's effective stats are asked in one class (<see cref="HeroStatDomain"/>), which knows the ground, the hour and the light under the hero. A reader that asks the character owner with a context of its
/// own forgets them, and a background of the place then counts on the sheet and not in the fight.
/// </summary>
[TestClass]
public sealed class HeroStatReadTests
{
    // Who may ask a character owner directly, and why it cannot forget the hero's place.
    private static readonly Dictionary<string, string> Allowed = new(StringComparer.Ordinal)
    {
        ["HeroStatDomain.Of"] = "the one read",
        ["HeroStatDomain.Placeless"] = "compares what was written, not what the stats are",
        ["LifeDomain.HeroFacts"] = "is given the place",
        ["AdvancementDomain.HeroModifiers"] = "is given the place",
        ["GameSessionOwner.QueryHeroStats"] = "the caller's own context, a what-if question of the tests",
        ["AreaPremadeBrowserArtLayout.StatValues"] = "a character not made yet, on the creation's ground",
        ["SessionCritterCombat.WithLifeStats"] = "an NPC", ["SessionCritterCombat.SectorValues"] = "an NPC", ["SessionCritterCombat.ClonedStats"] = "an NPC", ["SessionCritterCombat.FromWorn"] = "an NPC",
        ["SessionCritterCombat.Chooser"] = "an NPC", ["SessionCritterCombat.EffectiveStat"] = "an NPC", ["SessionCritterCombat.Stats"] = "an NPC", ["SessionCritterCombat.EffectiveStats"] = "an NPC",
        ["SessionCritterCombat.AttackValues"] = "an NPC", ["SessionCritterCombat.MaxFollowers"] = "an NPC", ["SessionCritterCombat.Combatant"] = "an NPC", ["SessionCritterCombat.DollValues"] = "an NPC", ["SessionCritterCombat.DisplayResistances"] = "an NPC", ["SessionCritterCombat.SkillValues"] = "an NPC",
        ["GameSessionOwner.QueryNpcEffectiveStat"] = "an NPC", ["GameSessionOwner.WithStatEffects"] = "an NPC", ["GameSessionOwner.NpcScriptSnapshot"] = "an NPC", ["GameSessionOwner.NpcCarryStats"] = "an NPC",
    };

    [TestMethod]
    public void TheHerosStatsAreAskedWithItsPlace()
    {
        var model = CodeStructureTests.Game.Value;
        var faults = Faults(model, Allowed).ToList();
        Assert.AreEqual(0, faults.Count, "ask QueryHeroStats() or HeroStatDomain, which know the hero's place:\n" + string.Join('\n', faults));
        var seen = Reads(model).Select(read => read.By).ToHashSet();
        Assert.AreEqual("", string.Join(' ', Allowed.Keys.Where(name => !seen.Contains(name))), "named above, but asks no more: take it off the list");
    }

    [TestMethod]
    public void TheToolsAskTheHerosStatsWithItsPlace()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Arcanum.Steamwoven.sln"))) root = root.Parent;
        var bare = Directory.GetFiles(Path.Combine(root!.FullName, "tools", "terrain-viewer"), "*.cs", SearchOption.AllDirectories)
            .Where(file => System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(file), @"\.QueryHeroStats\((?!\))|\.HeroStatContext\(")).Select(Path.GetFileName).ToList();
        Assert.AreEqual(0, bare.Count, string.Join('\n', bare));
    }

    [TestMethod]
    [DataRow("internal sealed class Reader { int Level(HeroDomain hero) => hero.Stats.Query(new(0)); }", DisplayName = "the character owner with a bare context")]
    [DataRow("internal sealed class Reader { int Level(GameSessionOwner session) => session.QueryHeroStats(new(0)); }", DisplayName = "the session with a bare context")]
    [DataRow("internal sealed class Reader { CharacterStatContext Level(GameSessionOwner session) => session.HeroStatContext(); }", DisplayName = "a context to ask with")]
    public void AReaderThatForgetsThePlaceIsFound(string reader) => Assert.AreEqual(1, Faults(Program(reader), Allowed).Count());

    [TestMethod]
    public void AReaderThatAsksHereAndNowIsNoFault() =>
        Assert.AreEqual(0, Faults(Program("internal sealed class Reader { int Level(GameSessionOwner session) => session.QueryHeroStats(); }"), Allowed).Count());

    private static SourceModel Program(string reader) => new([new("Arcanum.Session", [("Stats.cs", """
        namespace Arcanum.Session;
        public readonly record struct CharacterStatContext(int Sector);
        public sealed class CharacterStatsOwner { public int Query(CharacterStatContext context) => context.Sector; }
        internal sealed class HeroDomain { internal CharacterStatsOwner Stats { get; } = new(); }
        public sealed class GameSessionOwner
        {
            public int QueryHeroStats() => 0;
            public int QueryHeroStats(CharacterStatContext context) => 0;
            public CharacterStatContext HeroStatContext() => default;
        }
        """), ("Reader.cs", "namespace Arcanum.Session;\n" + reader)], [])]);

    private static IEnumerable<string> Faults(SourceModel model, IReadOnlyDictionary<string, string> allowed) =>
        Reads(model).Where(read => read.Bare || !allowed.ContainsKey(read.By)).Select(read => $"{read.At} {read.By}");

    // Every call that asks a character owner, or the session with a context the caller brings.
    private static IEnumerable<(string By, string At, bool Bare)> Reads(SourceModel model)
    {
        foreach (var file in model.Files)
            foreach (var call in file.Tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                var name = call.Expression switch { MemberAccessExpressionSyntax member => member.Name.Identifier.Text, MemberBindingExpressionSyntax member => member.Name.Identifier.Text, IdentifierNameSyntax plain => plain.Identifier.Text, _ => "" };
                if (name is not ("Query" or "QueryHeroStats" or "HeroStatContext") || model.Meaning(file).GetSymbolInfo(call).Symbol is not IMethodSymbol asked) continue;
                var session = asked.ContainingType.Name == "GameSessionOwner" && (name == "HeroStatContext" || name == "QueryHeroStats" && asked.Parameters.Length > 0);
                if (!session && !(asked.ContainingType.Name == "CharacterStatsOwner" && name == "Query")) continue;
                var by = call.Ancestors().OfType<MemberDeclarationSyntax>().First();
                var holder = by.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault()?.Identifier.Text;
                yield return ($"{holder}.{(by as MethodDeclarationSyntax)?.Identifier.Text ?? (by as PropertyDeclarationSyntax)?.Identifier.Text}", file.At(call), session);
            }
    }
}
