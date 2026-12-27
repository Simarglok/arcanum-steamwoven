using Arcanum.Data.Combat;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Simulation.Magic;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>Opt-in census (<c>DAT_ROOT</c>, the game folder): which weapons with item spells a player can hold at all: those that lie or are carried on an installed map.</summary>
[TestClass]
public sealed class SpelledWeaponCensusRealDataTests
{
    [TestMethod, TestCategory("RealData")]
    public void Weapons_with_item_spells_stand_on_the_installed_maps()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var spelled = catalog.PrototypeNumbers.Where(number => CombatFieldReader.ReadPrototype(catalog.Prototypes.Read, number).Fields is { Weapon: not null, Item: { } item } && item.Spells[0] != ItemSpellTriggerRules.NoSpell).ToHashSet();
        var placed = catalog.Maps.SelectMany(map => catalog.ReadMobiles(map).Objects.Where(thing => thing.PrototypeNumber is { } number && spelled.Contains(number)).Select(thing => (Number: thing.PrototypeNumber!.Value, map.Name)))
            .GroupBy(thing => thing.Number).OrderBy(group => group.Key).ToDictionary(group => group.Key, group => group.Count());
        Assert.AreEqual("6085 6130 6132 6133 6134 6175 6179", string.Join(" ", spelled.Order()), "the weapons whose first slot holds a spell");
        Assert.AreEqual("6085x5 6130x1 6132x9 6133x9 6134x16", string.Join(" ", placed.Select(pair => $"{pair.Key}x{pair.Value}")), "and those the maps hold, on the ground or carried");
    }
}
