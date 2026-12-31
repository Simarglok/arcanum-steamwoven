using Arcanum.Scripting.Dialog;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.InventoryStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-SCRIPT-6944 (ledger DAC5, 0x415BA0): the dialog's negative IN of an NPC with a shop container. The merchant of InventoryStateTests' seed carries a locket 5700 here and its chest two more, a bell 5701 whose
// remove-item and insert-item scripts run, and a no-drop relic 5702. Entities and numbers are invented.
[TestClass]
public sealed class ShopContainerGift6944Tests
{
    private const int Locket = 5700, Bell = 5701, Relic = 5702, Nowhere = 9999;
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;
    private static readonly DialogParticipantId Pc = new(1), Npc = new(2);

    private static GameSessionOwner Stocked()
    {
        var owner = HeroStateTests.CreateWith(HeroStateTests.HalfElf());
        var seed = Seed();
        SessionSeedItem Held(string entity, SessionItemFacts facts) => new(entity, facts, null);
        var stocked = seed with
        {
            Holders = [.. seed.Holders.Select(holder => holder.Entity switch
            {
                "merchant" => holder with { Items = [.. holder.Items, "locket-own"] },
                "chest" => holder with { Items = ["locket-1", "locket-2", "bell", "relic"] },
                _ => holder,
            })],
            Items = [.. seed.Items, Held("locket-own", Facts(SessionItemType.Generic, Locket)), Held("locket-1", Facts(SessionItemType.Generic, Locket)), Held("locket-2", Facts(SessionItemType.Generic, Locket, location: 1)),
                Held("bell", Facts(SessionItemType.Generic, Bell, location: 2, scripts: [SessionScriptPoint.RemoveItem, SessionScriptPoint.InsertItem])), Held("relic", Facts(SessionItemType.Generic, Relic, location: 3) with { NoDrop = true })],
        };
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, stocked).Failure);
        return owner;
    }

    private static SessionDialogInventoryPort Port(GameSessionOwner owner, string? container = "chest", SessionInsertCheck? check = null, ISessionItemScriptHost? scripts = null) =>
        new(owner, Pc, id => id == Npc ? "merchant" : null, check ?? Accept, scripts, substituteOf: npc => npc == "merchant" ? container : null);

    private static DialogCommandResult Give(SessionDialogInventoryPort port, int name) => port.Execute(new GiveItemCommand(Npc, Pc, name));
    private static string[] Hero(GameSessionOwner owner) => [.. owner.QueryPcInventory().Select(item => item.Entity)];
    private static string[] Chest(GameSessionOwner owner) => [.. owner.QueryHolderItems("chest")!.Select(item => item.Entity)];

    [TestMethod]
    public void The_npcs_own_item_goes_first_then_the_containers_in_list_order_then_nothing_happens()
    {
        using var owner = Stocked();
        var port = Port(owner);
        foreach (var expected in new[] { "locket-own", "locket-1", "locket-2" })
        {
            Assert.AreEqual(DialogCommandResult.Applied, Give(port, Locket));
            Assert.AreEqual(expected, port.LastResult!.Value.Item);
        }
        CollectionAssert.AreEqual(new[] { "locket-own", "locket-1", "locket-2" }, Hero(owner));
        CollectionAssert.AreEqual(new[] { "bell", "relic" }, Chest(owner));
        var before = owner.Version;
        Assert.AreEqual(DialogCommandResult.Applied, Give(port, Locket), "the hero has them all: the talk goes on");
        Assert.AreEqual(GameSessionDisposition.NoChange, port.LastResult!.Value.Disposition);
        Assert.AreEqual(before, owner.Version);
        // What the condition says and what the action does agree.
        Assert.IsFalse(new SessionDialogItemHoldPort(owner, Pc, _ => "merchant", _ => "chest").NpcHolds(new(Npc, Pc, Locket)));
    }

    [TestMethod]
    [DataRow(null, DisplayName = "no container in reach")]
    [DataRow("nobody", DisplayName = "a container the session does not list")]
    [DataRow("virgil", DisplayName = "an NPC is no container")]
    public void Without_a_container_of_this_map_nothing_changes_and_the_talk_goes_on(string? container)
    {
        using var owner = Stocked();
        foreach (var name in new[] { Bell, 2000, Nowhere })
            Assert.AreEqual(DialogCommandResult.Applied, Give(Port(owner, container), name));
        Assert.AreEqual(0L, owner.Version.Revision);
        Assert.AreEqual(0, Hero(owner).Length);
    }

    [TestMethod]
    public void An_item_the_hero_cannot_take_leaves_the_container_and_lies_at_his_feet()
    {
        using var owner = Stocked();
        var port = Port(owner, check: _ => SessionInsertVerdict.TooHeavy);
        Give(port, Locket);
        Assert.AreEqual(DialogCommandResult.Applied, Give(port, Locket));
        Assert.AreEqual(("locket-1", (SessionInsertVerdict?)SessionInsertVerdict.TooHeavy), (port.LastResult!.Value.Item, port.LastResult.Value.Verdict));
        // The remove check's refusal (the no-drop flag) ends the same way, with its message.
        Assert.AreEqual(DialogCommandResult.Applied, Give(Port(owner), Relic));
        Assert.AreEqual(0, Hero(owner).Length);
        CollectionAssert.AreEquivalent(new[] { "locket-own", "locket-1", "relic" }, owner.QueryPlacedItems().Select(item => item.Entity).ToArray());
        Assert.IsTrue(owner.QueryPlacedItems().All(item => item.Cell == owner.QueryActor().Cell));
        CollectionAssert.AreEqual(new[] { "locket-2", "bell" }, Chest(owner));
    }

    [TestMethod]
    public void The_scripts_of_the_item_and_of_the_hero_run_as_for_an_item_of_the_npc()
    {
        using var owner = Stocked();
        const int removed = 602, inserted = 603;
        var host = new RemoveItemScriptTests.Host(owner);
        host.Slots[("bell", SessionScriptPoint.RemoveItem)] = removed;
        host.Slots[("bell", SessionScriptPoint.InsertItem)] = inserted;
        host.Programs[removed] = host.Programs[inserted] = InsertItemScriptTests.Program(InsertItemScriptTests.C(ScrCatalogue.Action.ReturnSkipDefault));
        var port = Port(owner, scripts: host);
        Assert.AreEqual(DialogCommandResult.Applied, Give(port, Bell));
        CollectionAssert.AreEqual(new[] { "bell" }, Hero(owner));
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.Transfer, SessionEventKinds.PlayerEntity), (SessionScriptPoint.RemoveItem, "bell"), (SessionScriptPoint.InsertItem, "bell") }, port.LastResult!.Value.Scripts.Select(run => (run.Point, run.Attachee)).ToArray());
    }

    [TestMethod]
    public void An_item_sold_into_the_container_comes_back_as_a_gift()
    {
        using var owner = Stocked();
        Give(Port(owner), Locket);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.TransferNamedItem(owner.Version, null, "chest", Locket, Accept).Disposition);
        CollectionAssert.AreEqual(new[] { "locket-1", "locket-2", "bell", "relic", "locket-own" }, Chest(owner));
        var port = Port(owner);
        foreach (var _ in new[] { 1, 2, 3 }) Give(port, Locket);
        Assert.AreEqual("locket-own", port.LastResult!.Value.Item);
        CollectionAssert.AreEquivalent(new[] { "locket-own", "locket-1", "locket-2" }, Hero(owner));
    }
}
