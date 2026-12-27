using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.CreatedItemScriptTests;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.InsertItemScriptTests;
using static Arcanum.Session.Tests.InventoryStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-SCRIPT-3232 (ledger NT1, NT2; exe 0x4658E0 → 0x465A40, 0x4617F0 → 0x461810): the hero's new ammunition stack of a unit move is made on the hero's tile and moved in; when its get script skips the default or the insert check refuses,
// the stack stays on the tile and the call reports success with the units out of the source, whichever path made the move: an NPC's stack, a container's, a junk pile's, the barter's purchase from an NPC or a container. Synthetic seed; numbers and scripts are invented.
[TestClass]
public sealed class HeroRefusedStackPathTests
{
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;
    private static readonly SessionItemKind Bullets = new(SessionItemType.Ammo, AmmoProto, 3301, 33301);
    private static readonly SessionItemKind Coins = new(SessionItemType.Gold, 9099, 3200, 33200);

    private static readonly Func<int, IReadOnlyList<SessionPrototypeScript>?> Prototypes = prototype =>
        prototype == AmmoProto ? new SessionPrototypeScript[] { new(SessionScriptPoint.Get, GetScript, 0, 0), new(SessionScriptPoint.InsertItem, InsertScript, 0, 0) } : null;

    private static GameSessionOwner Hero()
    {
        var owner = CreateWith(HalfElf());
        var seed = Seed();
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, seed with
        {
            Holders = [.. seed.Holders.Where(holder => holder.Entity != "chest"), new("chest", SessionHolderKind.Container, false, false, [], ["carrows"]), new("archer", SessionHolderKind.Npc, false, false, [], ["arrows"])],
            Items = [.. seed.Items, new SessionSeedItem("arrows", Facts(SessionItemType.Ammo, 3300, quantity: 30) with { AmmoType = 0 }, null), new SessionSeedItem("carrows", Facts(SessionItemType.Ammo, 3300, quantity: 30) with { AmmoType = 0 }, null)],
        }).Failure);
        owner.AttachItemScripts(Prototypes);
        return owner;
    }

    private static void SkipGet(Host host) => host.Programs[GetScript] = Program(C(ScrCatalogue.Action.SetGlobalFlag, (Number, 3)), C(ScrCatalogue.Action.ReturnSkipDefault));

    // The new stack lies on the hero's tile with its units, the hero holds none, the result carries the tile flag and the refusal.
    private static void AssertOnTile(GameSessionOwner owner, InventoryMutationResult result, int units, SessionInsertVerdict? verdict, int? declinedBy)
    {
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, verdict, declinedBy, true), (result.Disposition, result.Failure, result.Verdict, result.DeclinedBy, result.OnTile));
        var lying = owner.QueryPlacedItems().Single(item => item.Entity == result.Item);
        Assert.AreEqual(owner.QueryActor().Cell, lying.Cell, "on the hero's tile");
        Assert.AreEqual(units, owner.QueryAmmo(result.Item!)!.Value.Units, "with its units");
        Assert.AreEqual(0, owner.QueryHeroAmmo().Count(stack => stack.Entity == result.Item), "not in the hero's list");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void An_npcs_stack_refused_by_the_hero_lies_on_the_tile_and_the_npc_loses_the_units(bool getSkips)
    {
        using var owner = Hero();
        var host = new Host(owner);
        if (getSkips) SkipGet(host);
        var taken = owner.TakeAmmoFromNpc(owner.Version, "archer", "arrows", 12, Bullets, getSkips ? Accept : _ => SessionInsertVerdict.TooHeavy, host);
        AssertOnTile(owner, taken, 12, getSkips ? null : SessionInsertVerdict.TooHeavy, getSkips ? SessionScriptPoint.Get : null);
        Assert.AreEqual(18, owner.QueryAmmo("arrows")!.Value.Units, "the units are out of the source");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_containers_stack_bought_and_refused_by_the_hero_lies_on_the_tile(bool getSkips)
    {
        using var owner = Hero();
        var host = new Host(owner);
        if (getSkips) SkipGet(host);
        var taken = owner.BarterBuy(owner.Version, "merchant", "carrows", 12, 0, Bullets, Coins, getSkips ? Accept : _ => SessionInsertVerdict.NoRoom, Accept, host, container: "chest");
        AssertOnTile(owner, taken, 12, getSkips ? null : SessionInsertVerdict.NoRoom, getSkips ? SessionScriptPoint.Get : null);
        Assert.AreEqual(18, owner.QueryAmmo("carrows")!.Value.Units);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_barter_purchase_of_units_refused_by_the_hero_lies_on_the_tile_and_is_paid_for(bool getSkips)
    {
        using var owner = Hero();
        var host = new Host(owner);
        if (getSkips) SkipGet(host);
        var gold = owner.QueryGold();
        var bought = owner.BarterBuy(owner.Version, "archer", "arrows", 10, 3, Bullets, Coins, getSkips ? Accept : _ => SessionInsertVerdict.NoRoom, Accept, host);
        AssertOnTile(owner, bought, 10, getSkips ? null : SessionInsertVerdict.NoRoom, getSkips ? SessionScriptPoint.Get : null);
        Assert.AreEqual(gold - 30, owner.QueryGold(), "the call reported success, so the units are paid for");
        Assert.AreEqual(20, owner.QueryAmmo("arrows")!.Value.Units);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_junk_piles_stack_refused_by_the_hero_lies_on_the_tile_and_the_rest_stays_in_the_pile(bool getSkips)
    {
        using var owner = Hero();
        var host = new Host(owner);
        // Two drops of the hero's stack (one stack on the ground) and a gold pile make a junk pile on the tile; the hero then holds no stack.
        var stack = owner.TakeAmmoFromNpc(owner.Version, "archer", "arrows", 30, Bullets, Accept, host).Item!;
        var dropped = owner.DropHeroAmmo(owner.Version, stack, 10, Bullets).Item!;
        Assert.AreEqual(GameSessionFailure.None, owner.DropHeroGold(owner.Version, 40, Coins).Failure);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.DropHeroAmmo(owner.Version, stack, 20, Bullets).Disposition);
        var pile = owner.QueryJunkPiles().Single().Entity;
        if (getSkips) SkipGet(host);
        var taken = owner.TakeAmmoFromJunkPile(owner.Version, pile, dropped, 4, Bullets, getSkips ? Accept : _ => SessionInsertVerdict.TechnologyRefused, host);
        AssertOnTile(owner, taken, 4, getSkips ? null : SessionInsertVerdict.TechnologyRefused, getSkips ? SessionScriptPoint.Get : null);
        Assert.AreEqual(26, owner.QueryAmmo(dropped)!.Value.Units, "the rest stays in the pile");
    }

    [TestMethod]
    public void An_insert_check_refusal_leaves_the_originals_message_for_the_hero_and_a_get_skip_none()
    {
        using var owner = Hero();
        var host = new Host(owner);
        owner.TakeAmmoFromNpc(owner.Version, "archer", "arrows", 5, Bullets, _ => SessionInsertVerdict.NoRoom, host);
        CollectionAssert.AreEqual(new[] { new SessionItemRefusalReceipt(GameSessionOwner.NoRoomMessage) }, owner.TakeItemRefusalReceipts().ToArray());
        SkipGet(host);
        owner.TakeAmmoFromNpc(owner.Version, "archer", "arrows", 5, Bullets, _ => SessionInsertVerdict.NoRoom, host);
        Assert.AreEqual(0, owner.TakeItemRefusalReceipts().Count);
    }
}
