using Arcanum.Data.Content;
using Arcanum.Data.Messages;
using Arcanum.Session;
using Arcanum.Presentation.Scenario;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// ARC-WORLD-4191 opt-in check (<c>DAT_ROOT</c>, the game folder): the Hexed Dagger of Bessie Toone's mine is a plain dagger prototype whose map instance is hexed and magickal with an unknown description of its own; the session
/// keeps both facts with the item's weight row when the hero takes it, through a save and a load. Ids and numbers only; no game text is read or printed.
/// </summary>
[TestClass]
public sealed class MineHexedDaggerRealDataTests
{
    private const string Mine = "bessietoonesmine-fixed";
    private const int DaggerPrototype = 6049;

    [TestMethod, TestCategory("RealData")]
    public void The_hexed_dagger_keeps_its_traits_when_the_hero_takes_it()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in check; this is not a synthetic pass."); return; }
        var world = QuestWorld.Open(root, Mine, QuestWorld.MapStart(root, Mine));
        // The mine holds one dagger of this prototype whose instance sets item flag 0x40 (hexed), complexity 20 and its own unknown description (30688).
        var row = world.Area.Snapshot.Objects.Single(r => r.PrototypeNumber == DaggerPrototype);
        var entity = "oid:" + row.Key.ObjectIdSha256;
        var seeded = world.Session.QueryMapInventory(new(world.MapNumber))! is { } inventory
            ? inventory.Ground.Select(g => g.Item).Concat(inventory.Holders.SelectMany(h => h.Items)).Single(item => item.Entity == entity) : throw new AssertFailedException("no map inventory");
        Assert.IsTrue(seeded.Facts.Hexed);
        Assert.AreEqual(20, seeded.Facts.Complexity);
        Assert.AreEqual(30688, seeded.Facts.UnknownDescription);
        var holder = world.Session.QueryMapInventory(new(world.MapNumber))!.Holders.SingleOrDefault(h => h.Items.Any(item => item.Entity == entity));
        var taken = holder is null ? world.Session.PickUpItem(world.Session.Version, entity, _ => SessionInsertVerdict.Accepted)
            : world.Session.LootItem(world.Session.Version, holder.Entity, entity, _ => SessionInsertVerdict.Accepted);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (taken.Disposition, taken.Failure));
        var kept = world.Session.QueryItemWeight(entity);
        Assert.IsTrue(kept is { Hexed: true, Complexity: 20, UnknownDescription: 30688 }, "the pack keeps the instance's facts: " + kept);
    }
}
