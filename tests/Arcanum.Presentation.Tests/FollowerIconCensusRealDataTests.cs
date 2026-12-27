using Arcanum.Data.Area;
using Arcanum.Simulation.Magic;
using Arcanum.World.Tests;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>Opt-in (<c>DAT_ROOT</c>, the game folder): which installed companions store no portrait, and the icon their follower frame shows. Script names, prototype numbers and icon numbers only.</summary>
[TestClass]
public sealed class FollowerIconCensusRealDataTests
{
    [TestMethod, TestCategory("RealData")]
    public void Installed_companions_without_a_portrait_all_have_an_icon()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required."); return; }
        var installed = InstalledCompanions.Read(root);
        var all = installed.All;
        var without = all.Where(c => AreaPortraits.Stored(c.Row!) is null).Select(c => (c.Who, Icon: AreaHoverWindow.CritterIcon(null, c.Row!))).ToArray();
        Console.WriteLine($"companions={all.Count} without={without.Length}");
        foreach (var (who, icon) in without) Console.WriteLine($"{who} -> {icon}");
        // First observation 2026-12-27: 38 companions, two of them without a portrait (an undead one and a monster).
        CollectionAssert.AreEquivalent(new int?[] { 384, 383 }, without.Select(c => c.Icon).ToArray());

        // What the summon spells make joins the caster's party: none of them stores a portrait, and each has an icon.
        var summoned = Enumerable.Range(0, SummonLists.Count).SelectMany(SummonLists.EntriesOf).Select(e => e.Prototype + 20).Distinct().Order()
            .Select(number => (number, Row: installed.Made(number)!)).ToArray();
        foreach (var (number, row) in summoned)
        {
            Console.WriteLine($"summon {number}: portrait {AreaPortraits.Stored(row)} -> {AreaHoverWindow.CritterIcon(null, row)}");
            Assert.IsNull(AreaPortraits.Stored(row), $"summon {number}");
            Assert.IsNotNull(AreaHoverWindow.CritterIcon(null, row), $"summon {number}");
        }
    }
}
