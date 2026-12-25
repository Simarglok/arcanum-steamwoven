using Arcanum.Data.Area;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Data.Tests.Area;

/// <summary>ARC-DEV-370 (E1-c2): the file a critter, monster or unique NPC art id names for a critter no map row carries (invented name tables).</summary>
[TestClass]
public sealed class AreaCritterArtPathTests
{
    private static string? Name(AreaMappingRole role, int key) => (role, key) switch
    {
        (AreaMappingRole.MonsterNames, 5) => "lz1",
        (AreaMappingRole.UniqueNpcNames, 3) => "dgn",
        (AreaMappingRole.MonsterNames, 6) => "bad/name",
        _ => null,
    };

    [TestMethod]
    public void ACritterArtIsNamedByBodyGenderArmorShieldWeaponAndAnimation()
    {
        // Human female, no armour, stand (animation 0), weapon 0: the file the viewer's T0 loader names for a map NPC of the same art id.
        Assert.AreEqual("art/critter/HMF/HMFUWXAa.art", AreaDataOwner.CritterArtPath(0x20002000u, Name));
        // Dwarf male (body 1, gender 1), armour 1, shield, animation 1 (walk), weapon 3: the shield and weapon the rules keep.
        var art = (2u << 28) | (1u << 27) | (1u << 24) | (1u << 20) | (1u << 19) | (1u << 6) | 3u;
        Assert.AreEqual("art/critter/DFM/DFMV1XDb.art", AreaDataOwner.CritterArtPath(art, Name), "animation 1 clears the shield");
        Assert.AreEqual("art/critter/DFM/DFMV1SDa.art", AreaDataOwner.CritterArtPath(art & ~(31u << 6), Name), "a stand keeps the shield");
    }

    [TestMethod]
    public void AMonsterAndAUniqueNpcTakeTheirNamesFromTheTables()
    {
        Assert.AreEqual("art/monster/lz1/lz1UWXAa.art", AreaDataOwner.CritterArtPath((12u << 28) | (5u << 23), Name));
        Assert.AreEqual("art/unique_npc/dgn/dgnXAa.art", AreaDataOwner.CritterArtPath((13u << 28) | (3u << 20), Name));
    }

    [TestMethod]
    public void ANumberWithNoRowAnUnsafeNameAndAnotherClassAreRefused()
    {
        Assert.ThrowsExactly<AreaException>(() => AreaDataOwner.CritterArtPath((12u << 28) | (7u << 23), Name), "no row for monster 7");
        Assert.ThrowsExactly<AreaException>(() => AreaDataOwner.CritterArtPath((12u << 28) | (6u << 23), Name), "a name with a path character");
        Assert.ThrowsExactly<AreaException>(() => AreaDataOwner.CritterArtPath(0x40000000u, Name), "a scenery art id is no critter");
        Assert.ThrowsExactly<AreaException>(() => AreaDataOwner.CritterArtPath(0x20000000u | (25u << 6), Name), "animation 25 does not exist");
    }

    [TestMethod]
    public void TheMonsterAndUniqueNpcTablesHaveTheirPaths()
    {
        Assert.AreEqual("art/monster/monster.mes", AreaObjectArt.MappingPath(AreaMappingRole.MonsterNames));
        Assert.AreEqual("art/unique_npc/unique_npc.mes", AreaObjectArt.MappingPath(AreaMappingRole.UniqueNpcNames));
    }

    // ARC-RENDER-5618 (MA1, 0x41DA40): the art id after the missing-art repair, as its animation and weapon part.
    private static (int Animation, int Weapon) Repaired(int animation, int weapon, params string[] held)
    {
        var aid = (12u << 28) | (5u << 23) | (2u << 20) | (3u << 11) | (1u << 4) | ((uint)animation << 6) | (uint)weapon;
        var art = AreaDataOwner.RepairedCritterArt(aid, Name, path => held.Contains(path["art/monster/lz1/lz1".Length..^4], StringComparer.OrdinalIgnoreCase));
        Assert.AreEqual(aid & ~((31u << 6) | 15u), art & ~((31u << 6) | 15u), "only the animation and the weapon part change");
        return ((int)(art >> 6 & 31), (int)(art & 15));
    }

    [TestMethod]
    public void AMissingArtIsRepairedAsTheOriginalsTableSays()
    {
        Assert.AreEqual((0, 1), Repaired(0, 0, "UWXBa"), "the stand without a weapon becomes the unarmed one");
        Assert.AreEqual((0, 0), Repaired(0, 0, "UWXAa"), "the mask is of the body without armour: an armoured stand is not looked at");
        Assert.AreEqual((0, 2), Repaired(0, 2), "a stand with a weapon is not repaired");
        Assert.AreEqual((1, 0), Repaired(1, 1, "UWXAb"), "the walk with part 1 becomes the walk without");
        Assert.AreEqual((1, 1), Repaired(1, 1, "UWXBb"));
        Assert.AreEqual((1, 0), Repaired(6, 0), "the run becomes the walk");
        Assert.AreEqual((0, 1), Repaired(23, 1), "the stunned animation becomes the stand");
        Assert.AreEqual((20, 4), Repaired(21, 4), "a low attack becomes the attack");
        Assert.AreEqual((21, 9), Repaired(21, 9), "but not with a weapon the table lacks");
        Assert.AreEqual((7, 0), Repaired(17, 0), "a bloody death becomes the fall");
        Assert.AreEqual((1, 0), Repaired(3, 0), "the stealth walk becomes the walk");
        Assert.AreEqual((14, 0), Repaired(14, 0), "the throw has no entry");
        var unnamed = (12u << 28) | (7u << 23);
        Assert.AreEqual(unnamed, AreaDataOwner.RepairedCritterArt(unnamed, Name, _ => false), "a number outside the list is left as it is");
    }
}
