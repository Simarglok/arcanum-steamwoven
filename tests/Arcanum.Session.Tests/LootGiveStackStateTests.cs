using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// What the hero gives in the loot window (0x575360 → 0x5788C0 → 0x578EA0, ledger R5773): coins and ammunition by the count into a container or a body, and coins, ammunition and items into a junk pile
// the session made. The half-elf hero holds 385 coins, 30 bullets (made:2) and three kit items. Entities and numbers are invented.
[TestClass]
public sealed class LootGiveStackStateTests
{
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;
    private static readonly SessionInsertCheck Refuse = _ => SessionInsertVerdict.NoRoom;
    private static readonly SessionItemKind GoldPile = new(SessionItemType.Gold, 9056, 3200, 33200);
    private static readonly SessionItemKind Bullets = new(SessionItemType.Ammo, 7059, 3301, 33301);
    private static readonly RuleMode[] Modes = [RuleMode.Original, RuleMode.Steamwoven];

    private static SessionItemFacts Stack(SessionItemKind kind, int units, int? ammoType = null) =>
        InventoryStateTests.Facts(kind.Type, kind.Prototype) with { Kind = kind, Quantity = units, AmmoType = ammoType };

    private static SessionMapInventorySeed Seed() => new(
        [new("virgil", SessionHolderKind.Npc, false, false, [], []), new("body", SessionHolderKind.Npc, true, false, [], ["purse"]),
            new("chest", SessionHolderKind.Container, false, false, [], ["chest-coins", "chest-shells"]), new("crate", SessionHolderKind.Container, false, false, [], [])],
        [new("purse", Stack(GoldPile, 7), null), new("chest-coins", Stack(GoldPile, 40), null), new("chest-shells", Stack(Bullets, 12, 1), null)]);

    private static GameSessionOwner Hero(RuleMode rules = RuleMode.Steamwoven)
    {
        var owner = HeroStateTests.CreateWith(HeroStateTests.HalfElf());
        owner.SelectRules(rules);
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, Seed()).Failure);
        var npcStack = owner.AddItemToNpc(owner.Version, "virgil", Bullets, Accept, (1, 30)).Item!;
        Assert.AreEqual("made:2", owner.TakeAmmoFromNpc(owner.Version, "virgil", npcStack, 30, Bullets, Accept).Item);
        return owner;
    }

    private static InventoryMutationResult Changed(InventoryMutationResult result)
    {
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure));
        return result;
    }

    private static string Holds(GameSessionOwner owner, string holder) =>
        string.Join(" ", owner.QueryHolderItems(holder)!.Select(item => $"{item.Entity}={item.Facts.Quantity}"));

    private static string Piled(GameSessionOwner owner) =>
        string.Join(" ", owner.QueryMapInventory(Exterior)!.JunkPiles.Single().Items.Select(item => $"{item.Entity}={item.Facts.Quantity}"));

    // A pile with two kit items on the hero's cell; the hero then stands elsewhere, as a window opened from a step away.
    private static string Pile(GameSessionOwner owner)
    {
        foreach (var item in new[] { "kit:1", "kit:2" }) Changed(owner.DropHeroItem(owner.Version, item, Facts(owner, item)));
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ApplyChanges(owner.Version, Start with { Cell = new(Start.Cell.X + 1, Start.Cell.Y) }, []).Disposition);
        return owner.QueryJunkPiles().Single().Entity;
    }

    private static SessionGridMoveItem Facts(GameSessionOwner owner, string kit) => new(owner.QueryHeroKit().Single(item => item.Entity == kit).Kind, false, []);

    [TestMethod]
    public void Coins_and_ammunition_join_the_stacks_of_a_container_in_both_modes()
    {
        foreach (var rules in Modes)
        {
            using var owner = Hero(rules);
            var revision = owner.Version.Revision;
            Changed(owner.GiveGoldToNpc(owner.Version, "chest", 100, GoldPile, Refuse));
            Assert.AreEqual(revision + 1, owner.Version.Revision);
            Changed(owner.GiveAmmoToNpc(owner.Version, "chest", "made:2", 10, Bullets, Refuse));
            Assert.AreEqual("chest-coins=140 chest-shells=22", Holds(owner, "chest"), $"{rules}: a stack that is there needs no place");
            Assert.AreEqual((285, 20), (owner.QueryGold(), owner.QueryAmmo("made:2")!.Value.Units), rules.ToString());
            Changed(owner.GiveAmmoToNpc(owner.Version, "chest", "made:2", 20, Bullets, Refuse));
            Assert.AreEqual("chest-coins=140 chest-shells=42", Holds(owner, "chest"), rules.ToString());
            Assert.IsTrue(owner.IsItemDestroyed("made:2"), "the last unit takes the hero's stack with it");
        }
    }

    [TestMethod]
    public void An_empty_container_gets_new_stacks_that_grow_come_back_and_survive_a_save()
    {
        using var owner = Hero(RuleMode.Original);
        var coins = Changed(owner.GiveGoldToNpc(owner.Version, "crate", 385, GoldPile, Accept)).Item!;
        var shells = Changed(owner.GiveAmmoToNpc(owner.Version, "crate", "made:2", 1, Bullets, Accept)).Item!;
        Changed(owner.GiveAmmoToNpc(owner.Version, "crate", "made:2", 4, Bullets, Accept));
        Assert.AreEqual($"{coins}=385 {shells}=5", Holds(owner, "crate"));
        Assert.AreEqual(0, owner.QueryGold());
        var text = GameSessionSnapshotCodec.Encode(owner.Capture());
        using var restored = Restore(Decode(text), RestoreOptions());
        Assert.AreEqual(GameSessionFailure.None, restored.AttachMapInventory(Exterior, Seed()).Failure);
        Assert.AreEqual(text, GameSessionSnapshotCodec.Encode(restored.Capture()));
        Changed(restored.TakeGoldFromNpc(restored.Version, "crate", 385, coins));
        Changed(restored.TakeAmmoFromNpc(restored.Version, "crate", shells, 5, Bullets, Accept));
        Assert.AreEqual((385, 30), (restored.QueryGold(), restored.QueryAmmo("made:2")!.Value.Units), "nothing is lost or doubled");
    }

    [TestMethod]
    public void A_give_that_cannot_be_made_changes_nothing()
    {
        using var owner = Hero();
        var before = owner.Version;
        Assert.AreEqual(GameSessionFailure.GoldShort, owner.GiveGoldToNpc(before, "chest", 386, GoldPile, Accept).Failure);
        Assert.AreEqual(GameSessionFailure.AmmoShort, owner.GiveAmmoToNpc(before, "chest", "made:2", 31, Bullets, Accept).Failure);
        Assert.AreEqual(GameSessionFailure.UnknownHolder, owner.GiveGoldToNpc(before, "nowhere", 1, GoldPile, Accept).Failure);
        Assert.AreEqual(GameSessionFailure.UnknownHolder, owner.GiveAmmoToNpc(before, "nowhere", "made:2", 1, Bullets, Accept).Failure);
        Assert.AreEqual(GameSessionDisposition.NoChange, owner.GiveGoldToNpc(before, "chest", 0, GoldPile, Accept).Disposition);
        Assert.AreEqual(GameSessionDisposition.NoChange, owner.GiveAmmoToNpc(before, "chest", "made:2", 0, Bullets, Accept).Disposition);
        Assert.AreEqual(before, owner.Version);
    }

    [TestMethod]
    public void A_refused_new_stack_lies_on_the_containers_tile_and_a_body_with_a_purse_asks_nothing()
    {
        using var owner = Hero();
        var tile = new CellCoord(92, 200);
        owner.AttachHolderCells(_ => tile);
        var given = Changed(owner.GiveGoldToNpc(owner.Version, "crate", 85, GoldPile, Refuse));
        Assert.IsTrue(given.OnTile);
        Assert.AreEqual(("", tile, 300), (Holds(owner, "crate"), owner.QueryPlacedItems().Single().Cell, owner.QueryGold()));
        Assert.AreEqual(85, owner.QueryMapInventory(Exterior)!.Ground.Single(lying => lying.Item.Entity == given.Item).Item.Facts.Quantity);
        Changed(owner.GiveGoldToNpc(owner.Version, "body", 300, GoldPile, Refuse));
        Assert.AreEqual("purse=307", Holds(owner, "body"));
    }

    [TestMethod]
    public void Coins_and_ammunition_given_to_a_junk_pile_are_one_stack_each_and_decay_by_mode()
    {
        foreach (var rules in Modes)
        {
            using var owner = Hero(rules);
            var pile = Pile(owner);
            var coins = Changed(owner.DropHeroGold(owner.Version, 100, GoldPile, intoPile: pile)).Item!;
            var shells = Changed(owner.DropHeroAmmo(owner.Version, "made:2", 10, Bullets, intoPile: pile)).Item!;
            Assert.AreEqual(rules == RuleMode.Original ? 2 : 4, owner.QueryItemDecays().Count, $"{rules}: the original schedules no decay for a stack given to a pile (R5773-2)");
            Changed(owner.DropHeroGold(owner.Version, 285, GoldPile, intoPile: pile));
            Changed(owner.DropHeroAmmo(owner.Version, "made:2", 20, Bullets, intoPile: pile));
            Assert.AreEqual($"kit:1= kit:2= {coins}=385 {shells}=30", Piled(owner), rules.ToString());
            Assert.AreEqual((0, false), (owner.QueryGold(), owner.QueryAmmo("made:2") is { Units: > 0 }), rules.ToString());
            Assert.AreEqual(rules == RuleMode.Original ? 2 : 4, owner.QueryItemDecays().Count, rules.ToString());
            Changed(owner.TakeGoldFromJunkPile(owner.Version, pile, coins, 385));
            Assert.AreEqual(385, owner.QueryGold(), "nothing is lost or doubled");
        }
    }

    [TestMethod]
    public void An_item_given_to_a_junk_pile_enters_that_pile_and_decays_two_days_on()
    {
        using var owner = Hero();
        var pile = Pile(owner);
        var kit = Facts(owner, "kit:3");
        // A drop script has no say in a give; the insert-item script needs a host.
        Assert.AreEqual(GameSessionFailure.ItemScriptUnsupported, owner.DropHeroItem(owner.Version, "kit:3", kit with { ScriptPoints = [SessionScriptPoint.InsertItem] }, intoPile: pile).Failure);
        Assert.AreEqual(GameSessionFailure.ItemNotDroppable, owner.DropHeroItem(owner.Version, "kit:3", kit with { NoDrop = true }, intoPile: pile).Failure);
        Assert.AreEqual(GameSessionFailure.UnknownHolder, owner.DropHeroItem(owner.Version, "kit:3", kit, intoPile: "junk:99").Failure);
        Changed(owner.DropHeroItem(owner.Version, "kit:3", kit with { ScriptPoints = [SessionScriptPoint.Drop] }, intoPile: pile));
        Assert.AreEqual("kit:1= kit:2= kit:3=", Piled(owner));
        Assert.AreEqual(3, owner.QueryItemDecays().Count);
        Assert.AreEqual(Start.Cell, owner.QueryPlacedItems().Single(item => item.Entity == "kit:3").Cell, "the pile's cell, not the hero's");
        Changed(owner.LootItem(owner.Version, pile, "kit:3", Accept));
        Assert.AreEqual("kit:1= kit:2=", Piled(owner));
    }

    [TestMethod]
    public void A_full_junk_pile_refuses_an_item_and_leaves_new_coins_beside_it()
    {
        using var owner = Hero();
        owner.AttachItemArtSizes((entity, _) => entity is "kit:1" or "kit:2" ? (320u, 1536u) : (32u, 32u));
        var pile = Pile(owner);
        Assert.AreEqual((GameSessionFailure.InsertRefused, (SessionInsertVerdict?)SessionInsertVerdict.NoRoom),
            (owner.DropHeroItem(owner.Version, "kit:3", Facts(owner, "kit:3"), intoPile: pile) is var refused ? refused.Failure : default, refused.Verdict));
        Assert.AreEqual("kit:3", owner.QueryHeroKit().Single().Entity);
        var coins = Changed(owner.DropHeroGold(owner.Version, 85, GoldPile, intoPile: pile)) is { OnTile: true } beside ? beside.Item! : "in the pile";
        Assert.AreEqual("kit:1= kit:2=", Piled(owner));
        Assert.AreEqual(85, owner.QueryMapInventory(Exterior)!.Ground.Single(lying => lying.Item.Entity == coins).Item.Facts.Quantity);
    }

    // The remove-item script (28) of the stack given whole destroys one of the pile's two items while the window shows the pile.
    [TestMethod]
    public void A_script_that_empties_the_pile_during_the_give_loses_no_coin_and_no_unit()
    {
        foreach (var gold in new[] { true, false })
        {
            using var owner = Hero();
            var pile = Pile(owner);
            var host = new RemoveItemScriptTests.Host(owner);
            const int script = 791;
            owner.AttachItemScripts(prototype => prototype == (gold ? SessionHeroGrid.GoldPrototype : Bullets.Prototype) ? [new(SessionScriptPoint.RemoveItem, script, 0, 0)] : null);
            host.Slots[(gold ? SessionHeroGrid.GoldEntity : "made:2", SessionScriptPoint.RemoveItem)] = script;
            host.OnScript = () => { if (!owner.IsItemDestroyed("kit:1")) owner.DestroyObject("kit:1"); };
            host.Programs[script] = InsertItemScriptTests.Program(InsertItemScriptTests.C(Arcanum.Data.Scripts.ScrCatalogue.Action.ReturnRunDefault));
            var given = gold ? owner.DropHeroGold(owner.Version, 385, GoldPile, host, pile) : owner.DropHeroAmmo(owner.Version, "made:2", 30, Bullets, host, pile);
            Assert.AreEqual((GameSessionDisposition.Changed, false), (given.Disposition, given.OnTile), "the shown pile stands");
            Assert.AreEqual($"kit:2= {given.Item}={(gold ? 385 : 30)}", Piled(owner));
        }
    }
}
