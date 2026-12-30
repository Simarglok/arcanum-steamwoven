using Arcanum.Data.Characters;
using Arcanum.Data.Combat;
using Arcanum.Data.Content;
using Arcanum.Data.Messages;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>Opt-in (DAT_ROOT = the game folder): every installed item prototype has one name in the text lines and under the pointer, identified or not (ARC-WORLD-6682). Counts and numbers only; no game text is printed.</summary>
[TestClass]
public sealed class AreaItemNamesOriginalTests
{
    [TestMethod, TestCategory("RealData")]
    public void EveryItemPrototypeIsNamedInTheLinesAsUnderThePointer()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in name check; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = ObjectDescriptionCatalog.Load(stack).Catalog!;
        var prototypes = ContentPrototypes.Open(stack);
        var rows = new AreaGroundRows(() => prototypes.Read);
        var items = 0;
        var renamed = new List<int>();
        var unnamed = new List<int>();
        foreach (var number in Enumerable.Range(1, 40000))
        {
            if (CombatFieldReader.ReadPrototype(prototypes.Read, number).Fields is not { Item: not null } fields) continue;
            items++;
            var kind = new SessionItemKind((SessionItemType)fields.Object.Type, number, fields.Object.Name, fields.Object.Description);
            var row = rows.Item("made:1", kind, 1, new CellCoord(9, 9));
            foreach (var marked in new[] { false, true })
            {
                var pointed = AreaHoverIndex.Text(row, catalog, markedIdentified: marked);
                if (pointed is null) unnamed.Add(number);
                Assert.AreEqual(pointed ?? $"[{AreaHoverIndex.TypeName(row.Type)}: unnamed]", AreaItemNames.Of(kind, fields, null, marked, catalog), $"prototype {number}, marked {marked}");
            }
            if (AreaHoverIndex.Text(row, catalog) != AreaHoverIndex.Text(row, catalog, markedIdentified: true)) renamed.Add(number);
        }
        Console.WriteLine($"item prototypes {items}, another name once identified {renamed.Count} (from {string.Join(',', renamed.Take(12))}), without a name {string.Join(',', unnamed.Distinct())}");
        Assert.IsTrue(items > 500 && renamed.Count > 50, $"{items} item prototypes, {renamed.Count} with another name");
    }
}
