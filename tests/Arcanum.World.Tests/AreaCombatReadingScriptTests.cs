using Arcanum.Data.Area;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Equipment;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-SCRIPT-3528 (ledger MSC3–MSC6): what the use-script host answers to get weapon type (70) and get armor coverage (111). Synthetic rows and invented art ids only.
/// </summary>
[TestClass]
public sealed class AreaCombatReadingScriptTests
{
    private static uint WeaponArt(int type) => (6u << 28) | ((uint)type << 6);
    private static uint CoverageArt(int coverage) => (6u << 28) | ((uint)coverage << 14);

    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);
    private static ScrObjectRef Ref(AreaObjectRecord row) => new(1, "oid:" + row.Key.ObjectIdSha256);
    private static AreaFieldValue Field(int slot, long value) => new(slot, AreaPresence.Value, AreaValueOrigin.Instance, value, [], null);

    private static AreaObjectRecord Row(int index, int type, params AreaFieldValue[] fields) => new(Key(index), 0, type, 15199, "p", "p", "r", "s", AreaScope.Core, null, 10 + index, 20,
        Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], fields, true, true, true);

    // An armour row: the common, item and armour blocks, its inventory art (field 0x5D, slot 42) of the given coverage.
    private static AreaObjectRecord Armour(int index, int coverage)
    {
        AreaFieldValue Array(int slot, params long[] values) => new(slot, AreaPresence.Array, AreaValueOrigin.Instance, null, [.. values.Select((value, key) => new AreaSparseElement(key, [value]))], null);
        AreaFieldValue Empty(int slot) => new(slot, AreaPresence.Empty, AreaValueOrigin.Instance, null, [], null);
        return Row(index, 7,
        [
            Field(0, 0x60000000), Field(18, 0), Field(19, 0), Field(21, 1), Field(22, 2), Field(25, 0), Field(26, 10), Field(27, 0), Field(28, 0), Field(29, 4), Array(30), Empty(31),
            Field(36, 0x1), Field(38, 1), Field(39, 0), Field(40, 1), Field(41, 0), Field(42, CoverageArt(coverage)), Field(43, 1006), Field(44, 0x60000000), Field(45, 0), Field(46, 0),
            Field(49, 10000), Field(50, 10000), Field(51, 10000), Field(52, 10000), Field(53, 10000), Field(54, 0), Field(55, 0),
            Field(59, 0x7), Field(61, 0), Field(62, 0), Array(63, 20, 0, 0, 0, 0), Array(64), Field(65, 0), Field(66, 0), Field(67, 0),
        ]);
    }

    internal static GameSessionOwner HeroWithKit()
    {
        var hero = new SessionHeroDefinition(16089, CharacterRace.HalfElf, CharacterGender.Male, [8, 8, 8, 8, 8, 8, 8, 8, 0, 0], 1, 0, 0, null, null, 385,
            [new(new(SessionItemType.Weapon, 6049, 4021, 101)), new(new(SessionItemType.Armor, 8188, 4022, 102))]);
        var load = new AreaHeroLoad(AreaHeroStatus.Ready, AreaStartingHero.Find("half-elf-male")!, hero, 2352, 0, null, "synthetic");
        return AreaTransitionCoordinator.CreateSession(ConversationSessionFixture.Clock, Guid.NewGuid(), Guid.NewGuid(), AreaGridSession.Cell(AreaGridSession.Spawn), 1, load).Owner
            ?? throw new InvalidOperationException("SESSION_HERO");
    }

    private static AreaScriptWorld World(Func<int, AreaPrototypeItem?>? item = null, Func<uint?>? heroWeapon = null, Func<string, AreaScriptWielded?>? npcWeapon = null) =>
        AreaScriptEmptyWorld.World with { Item = item ?? AreaScriptEmptyWorld.World.Item, HeroWeaponUseArt = heroWeapon ?? AreaScriptEmptyWorld.World.HeroWeaponUseArt, NpcWeapon = npcWeapon ?? AreaScriptEmptyWorld.World.NpcWeapon };

    [TestMethod]
    public void Get_weapon_type_of_the_hero_is_1_without_a_weapon_and_the_type_of_the_worn_use_art_with_one()
    {
        using var session = HeroWithKit();
        uint? use = null;
        var host = new AreaUseScriptHost(session, 1, [], [], null, World(heroWeapon: () => use));
        Assert.AreEqual(1, host.WeaponType(host.Pc), "MSC3: nothing on the weapon location");
        var sword = new EquipmentItem { Kind = EquipmentItemKind.Weapon, Weapon = new EquipmentWeapon() };
        Assert.AreEqual(GameSessionFailure.None, session.Equip(session.Version, "kit:1", EquipmentSlot.Weapon, new(session.QueryHeroKit()[0].Kind, [], false, sword), (_, _) => true, _ => SessionInsertVerdict.Accepted).Failure);
        Assert.IsNull(host.WeaponType(host.Pc), "armed, the use art is not read: not modelled");
        use = WeaponArt(7);
        Assert.AreEqual(7, host.WeaponType(host.Pc));
        use = (7u << 28) | (7u << 6);
        Assert.AreEqual(0, host.WeaponType(host.Pc), "an art that is no item art");
    }

    [TestMethod]
    public void Get_weapon_type_of_an_npc_reads_what_it_holds_and_is_not_modelled_for_other_objects()
    {
        using var session = ConversationSessionFixture.CreateWithHero(1);
        var npc = Row(0, 16, Field(0, 0x20000000));
        var chest = Row(1, 2, Field(0, 0));
        AreaScriptWielded? held = null;
        var host = new AreaUseScriptHost(session, 1, [npc, chest], [], null, World(npcWeapon: _ => held));
        Assert.IsNull(host.WeaponType(Ref(npc)), "an NPC the world does not know");
        held = new(false, null);
        Assert.AreEqual(1, host.WeaponType(Ref(npc)));
        held = new(true, WeaponArt(13));
        Assert.AreEqual(13, host.WeaponType(Ref(npc)));
        held = new(true, null);
        Assert.IsNull(host.WeaponType(Ref(npc)), "the weapon's use art is not read");
        Assert.IsNull(host.WeaponType(Ref(chest)), "a container: not modelled");
        Assert.IsNull(host.WeaponType(new ScrObjectRef(1, "oid:nobody")));
        Assert.IsNull(new AreaUseScriptHost(session, 1, [npc], [], null, null).WeaponType(Ref(npc)));
    }

    [TestMethod]
    public void Get_armor_coverage_is_the_inventory_art_of_armour_and_minus_1_for_everything_else()
    {
        using var session = HeroWithKit();
        uint? art = CoverageArt(2);
        AreaPrototypeItem? Prototype(int number) => new(new SessionItemKind(SessionItemType.Armor, number + AreaPrototypeItems.PrototypeOffset, 4022, 102), 0x60000000, new SessionItemWeight(1, 0, 0)) { InventoryArt = art };
        var helm = Armour(0, 4);
        var npc = Row(1, 16, Field(0, 0x20000000));
        var host = new AreaUseScriptHost(session, 1, [helm, npc], [], null, World(Prototype));
        Assert.AreEqual(4, host.ArmorCoverage(Ref(helm)), "MSC5: a row reads its own inventory art");
        Assert.AreEqual(-1, host.ArmorCoverage(Ref(npc)));
        Assert.AreEqual(-1, host.ArmorCoverage(host.Pc));
        Assert.AreEqual(-1, host.ArmorCoverage(new ScrObjectRef(1, "kit:1")), "a weapon of the kit");
        Assert.AreEqual(2, host.ArmorCoverage(new ScrObjectRef(1, "kit:2")), "MSC6: a kit item reads its prototype's inventory art");
        art = 0x20000000;
        Assert.AreEqual(0, host.ArmorCoverage(new ScrObjectRef(1, "kit:2")), "an art that is no item art");
        art = null;
        Assert.IsNull(host.ArmorCoverage(new ScrObjectRef(1, "kit:2")), "not read: not modelled");
        Assert.IsNull(host.ArmorCoverage(new ScrObjectRef(1, "oid:nobody")));
        Assert.IsTrue(AreaUseScriptHost.Admission.Actions.Contains(ScrCatalogue.Action.GetArmorCoverage) && AreaScriptHost.SkillTalkAdmission.Actions.Contains(ScrCatalogue.Action.GetWeaponType));
    }

    [TestMethod]
    public void Get_armor_coverage_of_an_item_carried_from_another_map_reads_its_home_row()
    {
        var ring = Armour(0, 5);
        var entity = "oid:" + ring.Key.ObjectIdSha256;
        var facts = new SessionItemFacts(new(SessionItemType.Armor, 15199, 1, 1), 1, 0, 0, null, []);
        var home = new AreaInventoryMap(1, new([], [new SessionSeedItem(entity, facts, new Arcanum.Simulation.Movement.CellCoord(16, 20))]), new Dictionary<string, AreaObjectRecord> { [entity] = ring });
        using var session = ConversationSessionFixture.CreateWithHero(1);
        var inventory = new AreaInventoryHost([home]);
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        Assert.AreEqual(GameSessionDisposition.Changed, inventory.PickUp(session, entity).Disposition);
        var item = new ScrObjectRef(2, entity);
        Assert.IsNull(new AreaUseScriptHost(session, 2, [], [], null, null).ArmorCoverage(item), "no reader of the other map: not modelled");
        var host = new AreaUseScriptHost(session, 2, [], [], null, null) { OtherMapRow = obj => home.TryGetRow(obj.Code, out var row) ? row : null };
        Assert.AreEqual(5, host.ArmorCoverage(item));
    }
}
