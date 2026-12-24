using Arcanum.Data.Characters;
using Arcanum.Data.Content;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>Opt-in ARC-DEV-5576 check (<c>DAT_ROOT</c>, the game folder): the effect rules the hero's load hands out are the kept ones and equal
/// a fresh reading of the installed tables for every number. Counts only, never original text.</summary>
[TestClass]
public sealed class LoadedEffectRulesRealDataTests
{
    [TestMethod, TestCategory("RealData")]
    public void Kept_effect_rules_equal_a_fresh_reading_of_the_installed_tables()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) { Assert.Inconclusive("DAT_ROOT is required."); return; }
        var modulePath = Path.Combine(root, "modules", "Arcanum.dat");
        var hero = AreaStartingHero.Load(modulePath, AreaStartingHero.Find("half-elf-male")!);
        Assert.AreEqual(AreaHeroStatus.Ready, hero.Status, hero.Detail);
        var found = AreaContentRoot.Discover(modulePath);
        Assert.AreEqual(AreaContentRootStatus.Ready, found.Status, found.Detail);
        var opened = ContentStack.OpenShared(found.Plan!);
        Assert.AreEqual(ContentStackStatus.Ready, opened.Status);
        using var stack = opened.Stack!;
        var effects = AreaStartingHero.Table(stack, AreaStartingHero.EffectsPath, ContentLoadPhase.GameStart, required: true, out var detail);
        Assert.IsNotNull(effects, detail);
        var module = AreaStartingHero.Table(stack, AreaStartingHero.ModuleEffectsPath, ContentLoadPhase.ModuleLoaded, required: false, out detail);
        Assert.IsNull(detail);

        var defined = 0;
        for (var number = -1; number <= EffectRules.LastNumber + 1; number++)
        {
            var fresh = EffectRules.ReadLoaded(effects, module, number);
            var kept = hero.Effects!(number);
            Assert.AreEqual((fresh?.Number, fresh?.Defined), (kept?.Number, kept?.Defined), $"{number}");
            CollectionAssert.AreEqual(fresh?.Changes.ToArray(), kept?.Changes.ToArray(), $"{number}");
            Assert.AreSame(kept, hero.Effects(number), $"{number} is read once");
            if (fresh is { Defined: true }) defined++;
        }
        Assert.AreEqual(310, defined);
        Console.WriteLine($"ARC-DEV-5576 effect rules defined={defined}");
    }
}
