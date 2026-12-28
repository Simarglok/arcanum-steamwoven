using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Combat;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-RENDER-5417 (ledger BA6, WA8, IW3): the hero's wears ask the wear check's art test against its own body and what it wears (invented items and file sets, no original data).</summary>
[TestClass]
public sealed class AreaHeroWearArtTests
{
    private const uint ItemArt = 6u << 28;
    private const string Sword = "kit:1", Axe = "kit:2", Shield = "kit:3", Mail = "kit:4";

    private static SessionWearableItem Item(int number, SessionItemType type, EquipmentItem item, int part, int worth = 1) =>
        new(new(type, 4000 + number, 2000 + number, 32000 + number), [], false, item) { UseArt = ItemArt | ((uint)part << 6), Worth = worth };

    private static EquipmentItem Weapon(int damage) => new()
    {
        Kind = EquipmentItemKind.Weapon, HitPoints = 10, MaxHitPoints = 10,
        Weapon = new EquipmentWeapon { Damage = DamageRanges.None with { Normal = new(damage, damage) } },
    };

    // A weak sword (part 2), a strong axe (part 6), a shield and a mail (armour part 3), all wearable by a half-ogre by the rules alone.
    private static readonly IReadOnlyList<SessionWearableItem?> Facts =
    [
        Item(1, SessionItemType.Weapon, Weapon(1), 2), Item(2, SessionItemType.Weapon, Weapon(9), 6),
        Item(3, SessionItemType.Armor, new() { Kind = EquipmentItemKind.Armor, HitPoints = 10, MaxHitPoints = 10, Armor = new() { Coverage = ArmorCoverage.Shield } }, 0),
        Item(4, SessionItemType.Armor, new() { Kind = EquipmentItemKind.Armor, HitPoints = 10, MaxHitPoints = 10, Armor = new() { Coverage = ArmorCoverage.Torso, Sizes = ArmorSizes.Large } }, 3),
    ];

    private static SessionWearableItem? Lookup(string entity) => AreaStartingHero.KitIndex(entity) is { } index && index < Facts.Count ? Facts[index] : null;

    private static AreaHeroLoad Load(string premade) => new(AreaHeroStatus.Ready, AreaStartingHero.Find(premade)!,
        new SessionHeroDefinition(16090, CharacterRace.HalfOgre, CharacterGender.Male, [20, 8, 8, 8, 8, 8, 8, 8, 0, 0], 1, 0, 0, null, null, 385, [.. Facts.Select(item => new SessionHeroKitItem(item!.Kind))]),
        2352, 0, null, "synthetic", KitWear: Facts);

    private static GameSessionOwner HalfOgre(Func<uint, bool>? files = null, bool dressed = false)
    {
        var load = Load("half-ogre-male");
        return AreaTransitionCoordinator.CreateSession(ConversationSessionFixture.Clock, Guid.NewGuid(), Guid.NewGuid(), AreaGridSession.Cell(AreaGridSession.Spawn), 1,
            dressed ? load : load with { KitWear = null }, artExists: files).Owner!;
    }

    // The files of a critter by weapon part, shield bit and armour part: the attack (20) of the listed parts, the stand of every armour part but 3.
    private static Func<uint, bool> Files(params (int Weapon, int Shield)[] attacks) => art =>
    {
        Assert.AreEqual((2u, 3u, 1u), (art >> 28, (art >> 24) & 7, (art >> 27) & 1), "the half-ogre man's body");
        return WeaponArtRules.AnimationOf(art) == WeaponArtRules.AttackAnimation ? attacks.Contains(WeaponArtRules.ShownParts(art)) : ((art >> 20) & 15) != 3;
    };

    private static EquipmentMutationResult Wear(GameSessionOwner session, string entity, EquipmentSlot slot, Func<uint, bool>? files) =>
        session.Equip(session.Version, entity, slot, Lookup(entity)!, AreaHeroWearArt.Wear(session, Lookup, files), _ => SessionInsertVerdict.Accepted);

    private static string? Worn(GameSessionOwner session, EquipmentSlot slot) => session.QueryEquipment().Worn.FirstOrDefault(item => item.Slot == slot)?.Entity;

    [TestMethod]
    public void A_wear_without_its_art_file_is_not_wieldable_and_leaves_the_worn_item()
    {
        using var session = HalfOgre();
        var files = Files((2, 0), (1, 1));
        Assert.AreEqual(GameSessionDisposition.Changed, Wear(session, Sword, EquipmentSlot.Weapon, files).Disposition);
        foreach (var (entity, slot) in new[] { (Axe, EquipmentSlot.Weapon), (Shield, EquipmentSlot.Shield), (Mail, EquipmentSlot.Armor) })
        {
            var refused = Wear(session, entity, slot, files);
            Assert.AreEqual((GameSessionFailure.WearRefused, EquipmentRefusal.NotWieldable), (refused.Failure, refused.Refusal), entity);
            Assert.AreEqual(EquipmentRefusal.NotWieldable, session.QueryWearRefusal(Lookup(entity)!, slot, AreaHeroWearArt.Wear(session, Lookup, files)), entity);
            Assert.AreEqual(EquipmentRefusal.None, session.QueryWearRefusal(Lookup(entity)!, slot), "the rules alone allow it");
        }
        Assert.AreEqual(Sword, Worn(session, EquipmentSlot.Weapon));
        Assert.AreEqual(1, session.QueryEquipment().Worn.Count);
        // The attack art has the shield beside bare hands, not beside the sword (WA7: what the hero holds then).
        Assert.AreEqual(GameSessionDisposition.Changed, session.Unequip(session.Version, EquipmentSlot.Weapon, _ => SessionInsertVerdict.Accepted).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, Wear(session, Shield, EquipmentSlot.Shield, files).Disposition);
        Assert.AreEqual(EquipmentRefusal.NotWieldable, Wear(session, Sword, EquipmentSlot.Weapon, files).Refusal, "no sword attack with the shield");
        Assert.AreEqual(GameSessionDisposition.Changed, Wear(session, Mail, EquipmentSlot.Armor, null).Disposition, "without art files only the parts are asked");
    }

    [TestMethod]
    public void The_attack_art_is_the_one_of_the_worn_body_armour()
    {
        using var session = HalfOgre();
        Assert.AreEqual(GameSessionDisposition.Changed, Wear(session, Mail, EquipmentSlot.Armor, null).Disposition);
        var asked = new List<uint>();
        Assert.AreEqual(GameSessionDisposition.Changed, Wear(session, Axe, EquipmentSlot.Weapon, art => { asked.Add(art); return true; }).Disposition);
        Assert.AreEqual((3u, 6), ((asked.Single() >> 20) & 15, WeaponArtRules.Weapon(asked.Single())));
    }

    [TestMethod]
    public void The_best_items_wields_pass_over_an_item_without_its_art_file()
    {
        // The pre-made start: the weapon first, then the shield beside the weapon chosen in the same call.
        using (var plain = HalfOgre(Files((2, 0), (6, 0), (6, 1)), dressed: true))
            Assert.AreEqual((Axe, Shield, null), (Worn(plain, EquipmentSlot.Weapon), Worn(plain, EquipmentSlot.Shield), Worn(plain, EquipmentSlot.Armor)));
        using (var dressed = HalfOgre(Files((2, 0), (6, 1)), dressed: true))
            Assert.AreEqual((Sword, null, null), (Worn(dressed, EquipmentSlot.Weapon), Worn(dressed, EquipmentSlot.Shield), Worn(dressed, EquipmentSlot.Armor)));

        // The new character's start (weapon and body armour).
        using var session = HalfOgre();
        Assert.IsNull(AreaNewCharacter.WieldStart(session, Facts, artExists: Files((2, 0))));
        Assert.AreEqual((Sword, null), (Worn(session, EquipmentSlot.Weapon), Worn(session, EquipmentSlot.Armor)));

        // The auto switch: an axe worn before the test asked (an old save) comes off, as an item that fails the wear check does (WB1).
        Assert.AreEqual(GameSessionDisposition.Changed, Wear(session, Axe, EquipmentSlot.Weapon, null).Disposition);
        session.WieldBestWeapon(session.Version, Lookup, AreaHeroWearArt.Wield(session, Files((2, 0))), _ => SessionInsertVerdict.Accepted, null);
        Assert.AreEqual(Sword, Worn(session, EquipmentSlot.Weapon));
    }

    [TestMethod]
    public void A_save_with_such_an_item_worn_loads_as_it_is()
    {
        using var session = HalfOgre();
        Assert.AreEqual(GameSessionDisposition.Changed, Wear(session, Axe, EquipmentSlot.Weapon, null).Disposition);
        using var loaded = ConversationSessionFixture.SaveAndLoad(session);
        Assert.AreEqual(Axe, Worn(loaded, EquipmentSlot.Weapon));
    }

    [TestMethod]
    public void A_refused_wear_of_the_player_s_shows_the_original_s_item_message()
    {
        using var session = HalfOgre();
        foreach (var refusal in Enum.GetValues<EquipmentRefusal>()) session.NoteWearRefused(refusal);
        CollectionAssert.AreEqual(new[] { 109, 118, 107, 103, 104, 105, 108, 110, 111 }, Messages(session));

        // The window shows every refusal, the item hotkey all but the no-drop flag's, the item-and-spell hotkey none.
        var files = Files((2, 0));
        int[] Asked(HeroWearMessages messages, string entity, SessionWearableItem facts)
        {
            var result = AreaHeroWear.Equip(session, entity, EquipmentSlot.Weapon, facts, AreaHeroWearArt.Wear(session, Lookup, files), _ => SessionInsertVerdict.Accepted, null, null, messages);
            Assert.AreEqual(GameSessionFailure.WearRefused, result.Failure);
            return Messages(session);
        }
        var stuck = Facts[0]! with { Item = Facts[0]!.Item with { NoDrop = true } };
        CollectionAssert.AreEqual(new[] { 109 }, Asked(HeroWearMessages.Window, Axe, Facts[1]!));
        CollectionAssert.AreEqual(new[] { 109 }, Asked(HeroWearMessages.Hotkey, Axe, Facts[1]!));
        Assert.AreEqual(0, Asked(HeroWearMessages.None, Axe, Facts[1]!).Length);
        CollectionAssert.AreEqual(new[] { 111 }, Asked(HeroWearMessages.Window, Sword, stuck));
        Assert.AreEqual(0, Asked(HeroWearMessages.Hotkey, Sword, stuck).Length);

        // Another holder's item released on the doll.
        var art = AreaHeroWearArt.Wear(session, Lookup, files);
        Assert.AreEqual(EquipmentRefusal.NotWieldable, AreaHeroWear.Refusal(session, Facts[1]!, EquipmentSlot.Weapon, art));
        Assert.AreEqual(EquipmentRefusal.WrongType, AreaHeroWear.Refusal(session, Facts[1]!, EquipmentSlot.Helmet, art));
        Assert.AreEqual(EquipmentRefusal.None, AreaHeroWear.Refusal(session, Facts[0]!, EquipmentSlot.Weapon, art));
        CollectionAssert.AreEqual(new[] { 109, 103 }, Messages(session));
    }

    // Ledger R6261-3 (0x574DD9): the occupant's want of room is told to the player.
    [TestMethod]
    public void An_occupant_the_pack_cannot_take_back_tells_the_player()
    {
        using var session = HalfOgre();
        SessionWearArtCheck art = (_, _) => true;
        EquipmentMutationResult Swap(string entity, HeroWearMessages messages, SessionInsertVerdict verdict, ISessionItemScriptHost? scripts = null) =>
            AreaHeroWear.Equip(session, entity, EquipmentSlot.Weapon, Lookup(entity)!, art, _ => verdict, scripts, null, messages);
        Swap(Sword, HeroWearMessages.Window, SessionInsertVerdict.NoRoom);
        Assert.AreEqual(Sword, Worn(session, EquipmentSlot.Weapon));
        Assert.AreEqual(0, Messages(session).Length, "an empty slot asks no room");
        foreach (var scripts in new ISessionItemScriptHost?[] { null, new AreaItemScriptHost(session, [], null!) })
        {
            Swap(Axe, HeroWearMessages.Window, SessionInsertVerdict.NoRoom, scripts: scripts);
            Assert.AreEqual(Sword, Worn(session, EquipmentSlot.Weapon));
            CollectionAssert.AreEqual(new[] { 102 }, Messages(session));
            Swap(Axe, HeroWearMessages.Hotkey, SessionInsertVerdict.NoRoom, scripts: scripts);
            Assert.AreEqual(0, Messages(session).Length, "the hotkey's silence stays");
        }
        Assert.AreEqual(EquipmentRefusal.None, AreaHeroWear.Refusal(session, Facts[1]!, EquipmentSlot.Weapon, art));
        Assert.AreEqual(0, Messages(session).Length, "another holder's item on a worn slot says nothing");
    }

    private static int[] Messages(GameSessionOwner session) => session.TakeItemRefusalReceipts().Select(receipt => receipt.Message).ToArray();

    // The auto switch's and the Trait restore's path: with a script host each move is made before the next slot is chosen.
    [TestMethod]
    public void The_moves_made_one_by_one_ask_with_what_the_earlier_ones_left()
    {
        foreach (var (files, weapon, shield) in new[] { (Files((2, 0), (6, 0), (6, 1)), Axe, Shield), (Files((2, 1), (6, 0)), Axe, null), (Files((2, 0), (2, 1)), Sword, Shield) })
        {
            using var session = HalfOgre();
            var result = session.EquipBest(session.Version, Lookup, AreaHeroWearArt.Wield(session, files), _ => SessionInsertVerdict.Accepted, new AreaItemScriptHost(session, [], null!));
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure));
            Assert.AreEqual((weapon, shield, null), (Worn(session, EquipmentSlot.Weapon), Worn(session, EquipmentSlot.Shield), Worn(session, EquipmentSlot.Armor)));
        }
    }

    [TestMethod]
    public void The_restore_of_a_trait_body_passes_over_an_item_without_its_art_file()
    {
        using var session = HalfOgre();
        var inventory = new AreaInventoryHost([]);
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        var trait = new AreaTraitEquipment();
        Assert.IsFalse(trait.Take(new SpellCastEvent(SpellCastEventKind.TraitRestored, 1, Object: SessionSpellCaster.Hero)));
        trait.Drain(session, inventory, Facts, _ => { }, _ => { }, Files((2, 0)));
        Assert.AreEqual((Sword, null, null), (Worn(session, EquipmentSlot.Weapon), Worn(session, EquipmentSlot.Shield), Worn(session, EquipmentSlot.Armor)), trait.Result);
    }
}
