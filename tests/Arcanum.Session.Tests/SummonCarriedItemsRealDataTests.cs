using Arcanum.Data.Combat;
using Arcanum.Data.Content;
using Arcanum.Data.Magic;
using Arcanum.Simulation.Magic;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Session.Tests;

/// <summary>
/// ARC-MAGIC-1834 (ledger SUM3, RK13, VP24): which critter prototypes the installed Summon components make carry an inventory source, so that the summon's whole-inventory mark (0x463630) has items to mark.
/// Opt-in (<c>DAT_ROOT</c> = the game folder); numbers only.
/// </summary>
[TestClass]
public sealed class SummonCarriedItemsRealDataTests
{
    [TestMethod, TestCategory("RealData")]
    public void Five_summoned_critter_prototypes_carry_an_inventory_source()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required for the opt-in summon census; this is not a synthetic pass.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var spells = SpellData.Open(stack, SpellRecordMode.LikeOriginal, Arcanum.Data.Fixes.DataFixProfile.Original);
        Assert.AreEqual(SpellDataStatus.Read, spells.Status, $"{spells.Refusal}");
        var prototypes = ContentPrototypes.Open(stack);
        var files = new SortedSet<int>();
        for (var number = 0; number < SpellRecord.Count; number++)
            foreach (var component in spells.Data!.Records[number].Components)
                if (component.Data is SummonData summon)
                {
                    if (summon.List >= 0) foreach (var entry in SummonLists.EntriesOf(summon.List)) files.Add(entry.Prototype);
                    else if (summon.Prototype > 0) files.Add(summon.Prototype + 20);
                }
        var withSource = files.Where(file => CombatFieldReader.ReadPrototype(prototypes.Read, file).Fields?.Critter is { InventorySource: not 0 }).ToArray();
        CollectionAssert.AreEqual(new[] { 17306, 28463, 28468, 28469, 28470 }, withSource, "the summoned critters that carry generated goods");
    }
}
