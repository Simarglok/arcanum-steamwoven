using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

// A release on a slot of the hero's doll in the shop before a new game: tested, worn and told as in play (0x574BF7, ledger IW35, R6514-1).
public sealed partial class AreaShopMerchantTests
{
    private static readonly SessionItemKind Sword = new(SessionItemType.Weapon, KitSword, 4100, 34100);

    private static void OnShopDoll(Action<AreaShopSession, AreaHeroDoll> test)
    {
        var map = Shop();
        var owner = Session(map);
        using var shop = AreaShopSession.Open(owner, map, Data(), (entity, _) => entity, "Smith", out var refused) ?? throw new AssertFailedException(refused ?? "refused");
        test(shop, shop.HeroDoll([SessionEquipmentFacts.Wearable(Sword, Weapon(KitSword, 100))], null)!);
    }

    private static int[] Told(AreaShopSession shop) => [.. shop.Owner!.TakeItemRefusalReceipts().Select(receipt => receipt.Message)];

    private static EquipmentSlot[] OtherSlots => [.. Enum.GetValues<EquipmentSlot>().Where(slot => slot != EquipmentSlot.Weapon)];

    [TestMethod]
    public void In_the_opening_shop_what_the_wear_test_refuses_goes_back_with_its_line_once() => OnShopDoll((shop, doll) =>
    {
        var owner = shop.Owner!;
        var axe = shop.Barter.View().Wares.Single(line => line.Kind.Prototype == Axe);
        foreach (var mode in new[] { RuleMode.Original, RuleMode.Steamwoven })
        {
            owner.SelectRules(mode);
            foreach (var slot in OtherSlots)
            {
                Told(shop);
                var before = (owner.Version, owner.QueryGold(), shop.Barter.View().Wares.Count);
                Assert.AreEqual(EquipmentRefusal.WrongType, doll.Refusal(shop.Owner!, axe.Entity, axe.Kind, slot), $"{mode} the ware on {slot}");
                CollectionAssert.AreEqual(new[] { 103 }, Told(shop), $"{mode} the ware on {slot}: the line, once");
                foreach (var (own, kind) in new[] { ("kit:1", Sword), (SessionHeroGrid.GoldEntity, SessionHeroGrid.GoldKind) })
                {
                    var result = doll.Wear(shop.Owner!, own, kind, slot)!.Value;
                    Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.WearRefused, EquipmentRefusal.WrongType), (result.Disposition, result.Failure, result.Refusal), $"{mode} {own} on {slot}");
                    CollectionAssert.AreEqual(new[] { 103 }, Told(shop), $"{mode} {own} on {slot}: the line, once");
                }
                Assert.AreEqual(before, (owner.Version, owner.QueryGold(), shop.Barter.View().Wares.Count), "nothing moved and nothing was paid");
            }
        }
        Assert.AreEqual(0, owner.QueryEquipment().Worn.Count);
    });

    [TestMethod]
    public void In_the_opening_shop_the_line_of_a_refused_wear_comes_with_the_menu_s_own_messages() => OnShopDoll((shop, doll) =>
    {
        Told(shop);
        doll.Wear(shop.Owner!, "kit:1", Sword, EquipmentSlot.Helmet);
        Assert.AreEqual(1, AreaScriptMessages.ShopEntries(shop.Owner!, [], () => null).Count);
        Assert.AreEqual(0, AreaScriptMessages.ShopEntries(shop.Owner!, [], () => null).Count, "once");
    });

    [TestMethod]
    public void In_the_opening_shop_the_hero_wears_its_own_thing_and_the_start_keeps_it() => OnShopDoll((shop, doll) =>
    {
        var owner = shop.Owner!;
        Assert.IsFalse(doll.Taken(shop.Owner!, EquipmentSlot.Weapon));
        Assert.AreEqual(GameSessionDisposition.Changed, doll.Wear(shop.Owner!, "kit:1", Sword, EquipmentSlot.Weapon)!.Value.Disposition);
        Assert.IsTrue(doll.Taken(shop.Owner!, EquipmentSlot.Weapon));
        Assert.AreEqual(1000, owner.QueryGold(), "a wear costs nothing");
        // The start wields its best only into an empty slot, so what the player chose stays.
        var axe = shop.Barter.View().Wares.Single(line => line.Kind.Prototype == Axe);
        Assert.IsTrue(shop.Barter.Buy(axe.Entity).Moved);
        Assert.IsNull(shop.Start([SessionEquipmentFacts.Wearable(Sword, Weapon(KitSword, 100))], new(1), new(500, 600)));
        Assert.AreEqual("kit:1", owner.QueryEquipment().Worn.Single().Entity);
    });

    [TestMethod]
    public void In_the_opening_shop_a_ware_that_fits_an_empty_slot_is_bought_and_worn() => OnShopDoll((shop, doll) =>
    {
        var owner = shop.Owner!;
        var axe = shop.Barter.View().Wares.Single(line => line.Kind.Prototype == Axe);
        Told(shop);
        Assert.AreEqual(EquipmentRefusal.None, doll.Refusal(shop.Owner!, axe.Entity, axe.Kind, EquipmentSlot.Weapon));
        Assert.IsTrue(shop.Barter.Buy(axe.Entity).Moved);
        var worn = doll.Wear(shop.Owner!, axe.Entity, axe.Kind, EquipmentSlot.Weapon)!.Value;
        Assert.AreEqual((GameSessionDisposition.Changed, (string?)null), (worn.Disposition, worn.Displaced));
        Assert.AreEqual((axe.Entity, 1000 - axe.Quote.Price), (owner.QueryEquipment().Worn.Single().Entity, owner.QueryGold()));
        // The hero's own thing then changes places with it, as in play.
        Assert.AreEqual(axe.Entity, doll.Wear(shop.Owner!, "kit:1", Sword, EquipmentSlot.Weapon)!.Value.Displaced);
        Assert.AreEqual(0, Told(shop).Length, "nothing was refused");
        shop.Take().Dispose();
        Assert.IsNull(shop.HeroDoll(null, null), "a shop whose session is gone has no doll");
    });

    /// <summary>Opt-in (DAT_ROOT = the game folder): what the shop of the installed game sells that a hero can wear reads its wear facts. An item with spells is not worn there, as no spell runs before the game has a map; the count says whether a ware meets that.</summary>
    [TestMethod, TestCategory("RealData")]
    public void Original_wares_of_the_opening_shop_have_wear_facts_and_the_plain_ones_are_worn()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        var module = Path.Combine(root, "modules", "Arcanum.dat");
        var load = AreaShopMap.Load(TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", module, "--resource", Path.Combine(root, "arcanum2.dat"),
            "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", "Arcanum1-024-fixed"]));
        var data = AreaBarterData.Load(module).Data!;
        var scripts = AreaContentRoot.OpenScripts(module);
        using var content = scripts.Content;
        Assert.IsNotNull(content, scripts.Detail);
        var hero = AreaStartingHero.Load(module, AreaStartingHero.NewCharacter);
        Assert.IsNotNull(hero.Effects, hero.Detail);
        var (seen, spelled, scripted, worn, unread) = (new SortedSet<int>(), new SortedSet<int>(), new SortedSet<int>(), 0, new SortedSet<int>());
        var refusals = new SortedSet<string>();
        for (var opening = 0; opening < 12; opening++)
        {
            var owner = Session(load.Map!);
            using var shop = AreaShopSession.Open(owner, load.Map!, data, (entity, _) => entity, "merchant", out var refused, effects: hero.Effects, scriptContent: () => content) ?? throw new AssertFailedException(refused ?? "refused");
            var doll = shop.HeroDoll(null, null)!;
            foreach (var ware in shop.Barter.View().Wares.Where(line => line.Kind.Type is SessionItemType.Weapon or SessionItemType.Armor or SessionItemType.Generic))
            {
                seen.Add(ware.Kind.Prototype);
                if (shop.Inventory.HolderItemWearable(owner, ware.Entity, ware.Kind) is not { } facts) { unread.Add(ware.Kind.Prototype); continue; }
                if (facts.HasItemSpells) spelled.Add(ware.Kind.Prototype);
                if (facts.ScriptPoints.Count > 0) scripted.Add(ware.Kind.Prototype);
                foreach (var slot in AreaInventoryHost.WearSlots(facts).Take(1))
                {
                    if (doll.Taken(shop.Owner!, slot) || doll.Refusal(shop.Owner!, ware.Entity, ware.Kind, slot) != EquipmentRefusal.None || !shop.Barter.Buy(ware.Entity).Moved) continue;
                    var result = doll.Wear(shop.Owner!, ware.Entity, ware.Kind, slot)!.Value;
                    if (result is { Disposition: GameSessionDisposition.Changed, Failure: GameSessionFailure.None }) worn++;
                    else refusals.Add($"{ware.Kind.Prototype} on {slot}: {result.Failure} {result.Refusal} {result.Verdict} spells {facts.HasItemSpells} scripts {string.Join(',', facts.ScriptPoints)}");
                }
            }
        }
        Console.WriteLine($"wares {seen.Count}; worn {worn}; unread {string.Join(' ', unread)}; with spells {string.Join(' ', spelled)}; with scripts {string.Join(' ', scripted)}");
        Console.WriteLine("bought and not worn: " + string.Join("; ", refusals));
        Assert.AreEqual(0, refusals.Count, "what is bought for a slot is worn, and its item scripts run to their end");
        Assert.AreEqual(0, unread.Count, "every ware's facts read");
        Assert.IsTrue(worn > 0);
    }
}
