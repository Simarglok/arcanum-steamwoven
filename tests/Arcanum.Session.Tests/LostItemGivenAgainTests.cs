using Arcanum.Scripting.Dialog;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.InventoryStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// The dialog's negative IN of a speaker who gives a lost item once more. The merchant of InventoryStateTests' seed carries one locket 5700. Entities and numbers are invented (ledger R6942-7).
[TestClass]
public sealed class LostItemGivenAgainTests
{
    private const int Locket = 5700, Other = 5701;
    private static readonly SessionItemKind Again = new(SessionItemType.Generic, 990_100, Locket, 30_000);
    private static readonly DialogParticipantId Pc = new(1), Npc = new(2);

    private static GameSessionOwner Stocked()
    {
        var owner = HeroStateTests.CreateWith(HeroStateTests.HalfElf());
        var seed = Seed();
        var stocked = seed with
        {
            Holders = [.. seed.Holders.Select(holder => holder.Entity == "merchant" ? holder with { Items = [.. holder.Items, "locket-own"] } : holder)],
            Items = [.. seed.Items, new SessionSeedItem("locket-own", Facts(SessionItemType.Generic, Locket), null)],
        };
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, stocked).Failure);
        return owner;
    }

    private static SessionDialogInventoryPort Port(GameSessionOwner owner, bool again = true, SessionInsertVerdict verdict = SessionInsertVerdict.Accepted) =>
        new(owner, Pc, id => id == Npc ? "merchant" : null, _ => verdict, givenAgain: name => again && name == Locket ? Again : null);

    private static DialogCommandResult Give(SessionDialogInventoryPort port, int name = Locket) => port.Execute(new GiveItemCommand(Npc, Pc, name));
    private static int Made(GameSessionOwner owner) => owner.QueryMadeItems().Count(item => item.Kind == Again);

    [TestMethod]
    public void His_own_goes_first_a_held_one_stops_the_gift_and_a_lost_one_is_made()
    {
        using var owner = Stocked();
        var port = Port(owner);
        Assert.AreEqual(DialogCommandResult.Applied, Give(port));
        Assert.AreEqual("locket-own", port.LastResult!.Value.Item);
        var version = owner.Version;
        Assert.AreEqual(DialogCommandResult.Applied, Give(port));
        Assert.AreEqual((version, 0), (owner.Version, Made(owner)), "the hero holds it");
        Assert.AreEqual(GameSessionDisposition.Changed, owner.DestroyNamedItem(owner.Version, null, Locket).Disposition);
        for (var time = 0; time < 2; time++)
        {
            Assert.AreEqual(DialogCommandResult.Applied, Give(port));
            Assert.AreEqual(1, Made(owner), $"time {time}");
        }
    }

    [TestMethod]
    public void Another_item_and_a_host_without_the_rule_make_none()
    {
        using var owner = Stocked();
        Give(Port(owner, again: false));
        owner.DestroyNamedItem(owner.Version, null, Locket);
        var version = owner.Version;
        Assert.AreEqual(DialogCommandResult.Applied, Give(Port(owner, again: false)));
        Assert.AreEqual(DialogCommandResult.Applied, Give(Port(owner), Other));
        Assert.AreEqual((version, 0), (owner.Version, Made(owner)));
    }

    [TestMethod]
    public void A_hero_without_room_finds_it_on_his_tile()
    {
        using var owner = Stocked();
        Give(Port(owner));
        owner.DestroyNamedItem(owner.Version, null, Locket);
        Assert.AreEqual(DialogCommandResult.Applied, Give(Port(owner, verdict: SessionInsertVerdict.NoRoom)));
        Assert.AreEqual(0, Made(owner));
        Assert.AreEqual(owner.QueryActor().Cell, owner.QueryPlacedItems().Single(item => item.Kind == Again).Cell);
    }
}
