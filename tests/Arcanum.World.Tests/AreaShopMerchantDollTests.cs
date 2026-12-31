using Arcanum.Data.Combat;
using Arcanum.Data.Maps;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

// A release on a slot of the merchant's figure in the shop before a new game: sold and worn, or put back, as in play (0x574BF7, 0x575360, ledger IW35, R6767-1). No map is shown there and no AI host is asked.
public sealed partial class AreaShopMerchantTests
{
    private static void OnMerchantDoll(Action<AreaShopSession, SessionWearableItem> test)
    {
        var map = AreaShopMap.From(new MapListEntry(5013, "ShopMap", new(31, 29)) { Type = MapListType.Shopping }, Map(readableMerchant: true), Read).Map!;
        using var shop = AreaShopSession.Open(Session(map, swords: 2), map, Data("{5}{4010 4020}"), (entity, _) => entity, "Smith", out var refused) ?? throw new AssertFailedException(refused ?? "refused");
        test(shop, SessionEquipmentFacts.Wearable(Sword, Weapon(KitSword, 100))!);
    }

    private static object StateOf(AreaShopSession shop) => (shop.Owner!.Version, shop.Owner.QueryGold(), shop.Owner.QueryNpcGold(shop.Map.Merchant), string.Join(' ', shop.Barter.View().Hero.Select(line => line.Entity)),
        string.Join(' ', shop.Owner.QueryNpcWorn(shop.Map.Merchant)?.Worn.Select(worn => worn.Item) ?? []));

    [TestMethod]
    public void In_the_opening_shop_a_thing_that_fits_an_empty_slot_of_the_merchant_is_sold_at_its_price_and_worn() => OnMerchantDoll((shop, sword) =>
    {
        var owner = shop.Owner!;
        foreach (var mode in new[] { RuleMode.Original, RuleMode.Steamwoven })
        {
            owner.SelectRules(mode);
            Assert.AreEqual(EquipmentRefusal.None, shop.Barter.MerchantWearRefusal(sword, EquipmentSlot.Weapon), mode.ToString());
        }
        var price = shop.Barter.View().Hero.Single(line => line.Entity == "kit:1").Quote.Price;
        var coins = owner.QueryNpcGold(shop.Map.Merchant)!.Value;
        var paid = TradeRules.SalePayment(price, coins);
        Assert.IsTrue(paid > 0, $"{shop.Barter.View().Hero.Single(line => line.Entity == "kit:1").Quote} coins {coins}");
        var sold = shop.Barter.SellOnSlot("kit:1", EquipmentSlot.Weapon, sword);
        Assert.IsTrue(sold.Moved, $"{sold.Text} {sold.Result.Failure}");
        Assert.AreEqual((1000 + paid, coins - paid), (owner.QueryGold(), owner.QueryNpcGold(shop.Map.Merchant)!.Value));
        CollectionAssert.AreEqual(new[] { (EquipmentSlot.Weapon, "kit:1") }, owner.QueryNpcWorn(shop.Map.Merchant)!.Worn.Select(worn => (worn.Slot, worn.Item)).ToArray());
        Assert.AreEqual("kit:1", shop.Barter.View().WornWares.Single().Entity, "the figure shows it");
        Assert.IsFalse(shop.Barter.View().Hero.Any(line => line.Entity == "kit:1"));
    });

    [TestMethod]
    public void In_the_opening_shop_what_the_merchant_cannot_wear_goes_back_silently() => OnMerchantDoll((shop, sword) =>
    {
        foreach (var slot in OtherSlots)
        {
            var before = StateOf(shop);
            var back = shop.Barter.SellOnSlot("kit:1", slot, sword);
            Assert.AreEqual((false, "", (string?)null), (back.Moved, back.Text, back.Line), slot.ToString());
            Assert.AreEqual(before, StateOf(shop), slot.ToString());
        }
    });

    [TestMethod]
    public void In_the_opening_shop_a_taken_slot_of_the_merchant_puts_the_thing_back_silently() => OnMerchantDoll((shop, sword) =>
    {
        Assert.IsTrue(shop.Barter.SellOnSlot("kit:1", EquipmentSlot.Weapon, sword).Moved);
        var before = StateOf(shop);
        var back = shop.Barter.SellOnSlot("kit:2", EquipmentSlot.Weapon, sword);
        Assert.AreEqual((false, "", (string?)null), (back.Moved, back.Text, back.Line));
        Assert.AreEqual(before, StateOf(shop));
    });

    [TestMethod]
    public void In_the_opening_shop_the_merchant_is_asked_whether_it_can_carry_the_thing() => OnMerchantDoll((shop, _) =>
    {
        var check = shop.Inventory.NpcSlotInsertCheck!(shop.Map.Merchant)!;
        SessionInventoryItem Of(int weight) => new("kit:1", new(Sword, weight, 0, 0, null, []));
        Assert.AreEqual((SessionInsertVerdict.Accepted, SessionInsertVerdict.TooHeavy), (check(Of(10) with { Entity = "x:1" }), check(Of(900_000) with { Entity = "x:1" })));
        Assert.IsNull(shop.Inventory.NpcSlotInsertCheck!("nobody"));
    });

    /// <summary>Opt-in (DAT_ROOT = the game folder): the merchant of the installed game's shop is known as a wearer, and what the hero buys there and gives back onto a fitting empty slot is worn by it. It deals in none of the wares with item scripts.</summary>
    [TestMethod, TestCategory("RealData")]
    public void The_original_merchant_of_the_opening_shop_wears_what_the_hero_sells_onto_its_figure()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        var module = Path.Combine(root, "modules", "Arcanum.dat");
        var load = AreaShopMap.Load(TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", module, "--resource", Path.Combine(root, "arcanum2.dat"),
            "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", "Arcanum1-024-fixed"]));
        var data = AreaBarterData.Load(module).Data!;
        using var content = AreaContentRoot.OpenScripts(module).Content;
        var hero = AreaStartingHero.Load(module, AreaStartingHero.NewCharacter);
        Assert.IsNotNull(hero.Effects, hero.Detail);
        var tests = new SortedSet<string>();
        var (worn, refusals, faults, scripted) = (new SortedSet<int>(), new SortedSet<string>(), new SortedSet<string>(), new SortedSet<string>());
        for (var opening = 0; opening < 12; opening++)
        {
            var owner = Session(load.Map!, gold: 100_000);
            using var shop = AreaShopSession.Open(owner, load.Map!, data, (entity, _) => entity, "merchant", out var refused, effects: hero.Effects, scriptContent: () => content) ?? throw new AssertFailedException(refused ?? "refused");
            Assert.IsNotNull(shop.Inventory.NpcSlotInsertCheck!(shop.Map.Merchant), "its carry weight is known");
            var doll = shop.HeroDoll(null, null)!;
            foreach (var ware in shop.Barter.View().Wares.Where(line => line.Kind.Type is SessionItemType.Weapon or SessionItemType.Armor or SessionItemType.Generic)
                .OrderByDescending(line => shop.Inventory.HolderItemWearable(owner, line.Entity, line.Kind)?.ScriptPoints.Count ?? 0))
            {
                if (shop.Inventory.HolderItemWearable(owner, ware.Entity, ware.Kind) is { ScriptPoints: { Count: > 0 } points }) scripted.Add($"{ware.Kind.Prototype}: {string.Join(',', points)}");
                if (!shop.Barter.Buy(ware.Entity).Moved || doll.Host.Wearable(owner, ware.Entity, null) is not { } facts) continue;
                foreach (var slot in AreaInventoryHost.WearSlots(facts).Take(1))
                {
                    var test = shop.Barter.MerchantWearRefusal(facts, slot);
                    tests.Add($"{ware.Kind.Prototype} {slot} {test}");
                    if (test is null) faults.Add($"{ware.Kind.Prototype} on {slot}: the merchant is not known");
                    var taken = AreaHolderWear.Filled(owner, shop.Map.Merchant, slot);
                    var sold = shop.Barter.SellOnSlot(ware.Entity, slot, facts, doll.Triggers, doll.Scripts);
                    if (sold.Moved) worn.Add(ware.Kind.Prototype);
                    else if (test is EquipmentRefusal.None && !taken) refusals.Add($"{ware.Kind.Prototype} on {slot}: '{sold.Text}' {sold.Result.Failure}");
                    if (sold.Moved == (taken || test is not EquipmentRefusal.None) && sold.Moved) faults.Add($"{ware.Kind.Prototype} on {slot}: moved over {test}");
                }
            }
        }
        Console.WriteLine($"worn {string.Join(' ', worn)}\ntests {string.Join("; ", tests)}\nscripts {string.Join("; ", scripted)}\nrefused by the sale {string.Join("; ", refusals)}");
        Assert.AreEqual("", string.Join("; ", faults));
        Assert.IsFalse(refusals.Any(line => line.Contains("Unsupported", StringComparison.Ordinal)), "no thing of the shop meets a move that is not built");
        Assert.IsTrue(worn.Count > 0);
    }
}
