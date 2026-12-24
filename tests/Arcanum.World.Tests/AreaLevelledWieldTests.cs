using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Skills;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-AI-5508 (0x4C5EB0, 0x465170): a levelled follower's best-items choice scores its weapons by the skills of its saved sheet, through the reading the session's own attack uses (<see cref="GameSessionOwner.Levelled"/>).
/// Invented values, no original data: a guard without a skill, a sword (melee, damage 2 to 4) and a boomerang (throwing, damage 8 to 12) in its pack.
/// </summary>
[TestClass]
public sealed class AreaLevelledWieldTests
{
    private static readonly SessionMapId Map = new(1);
    private static readonly string Guard = Entity(0), Sword = Entity(1), Boomerang = Entity(2);

    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);
    private static string Entity(int index) => "oid:" + Key(index).ObjectIdSha256;
    private static AreaFieldValue Field(int slot, long value) => new(slot, AreaPresence.Value, AreaValueOrigin.Instance, value, [], null);
    private static AreaFieldValue Array(int slot, params long[] values) =>
        new(slot, AreaPresence.Array, AreaValueOrigin.Instance, null, [.. values.Select((value, key) => new AreaSparseElement(key, [value]))], null);
    private static AreaFieldValue Empty(int slot) => new(slot, AreaPresence.Empty, AreaValueOrigin.Instance, null, [], null);

    // A weapon in the pack that uses no ammunition (field 72: 10000).
    private static AreaObjectRecord Weapon(int index, CombatWeaponFlags flags, int minimum, int maximum) => new(Key(index), 0, 5, 6000 + index, "p", "p", "r", "s",
        AreaScope.Core, null, null, null, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [],
        [
            Field(0, 0x60000000), Field(18, 0), Field(19, 0), Field(21, 1), Field(22, 2), Field(25, 0), Field(26, 10), Field(27, 0), Field(28, 0), Field(29, 4),
            Array(30), Empty(31),
            Field(36, 0), Field(38, 15), Field(39, 0), Field(40, 1), Field(41, 0), Field(42, 0x60000000), Field(43, -1), Field(44, 0x60000000), Field(45, 0),
            Field(46, 0), Field(49, 10000), Field(50, 10000), Field(51, 10000), Field(52, 10000), Field(53, 10000), Field(54, 0), Field(55, 0),
            Field(59, (uint)flags), Field(61, 0), Field(62, 0), Array(63, minimum, 0, 0, 0, 0), Array(64, maximum, 0, 0, 0, 0), Array(65, 0, 0, 0, 0, 0),
            Field(66, 10), Field(67, 0), Field(68, 1), Field(69, 0), Field(70, 0), Field(71, 0), Field(72, 10000), Field(73, 0), Field(74, 0x20000),
            Field(76, 0), Field(77, 0), Field(78, 0), Field(79, 0), Field(80, 0), Field(81, 0),
        ], true, true, true);

    // A human NPC (type 16) with stats 20, level 1, no skills, 20 hit points.
    private static AreaObjectRecord Npc(int index) => new(Key(index), 0, 16, 28359, "p", "p", "r", "s", AreaScope.Core, null, 10, 20,
        Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [],
        [
            Field(0, 0x60000000), Field(18, 0), Field(19, 0), Field(21, 1), Field(22, 2), Field(25, 0), Field(26, 20), Field(27, 0), Field(28, 0), Field(29, 4),
            Array(30), Empty(31),
            Field(36, 0), Field(37, 0), Array(38, 20, 20, 20, 20, 20, 20, 20, 20, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 20, 1, 0),
            Array(39), Array(40), Array(41), Field(42, 10), Field(43, 0), Field(44, 0), Field(45, 0), Empty(46), Empty(47), Field(57, 0), Field(63, 0),
            Field(69, 0), Field(71, 0), Field(74, 10), Field(75, 10), Field(81, 0), Field(82, 0), Field(84, 0), Field(85, 0), Field(89, 0), Array(92),
        ], true, true, true);

    private sealed class Screen : IAreaRestockScreen
    {
        public int? ShownMap => 1;
        public AreaPixelRect? GameWindow => null;
        public (double Width, double Height) WindowSize => (800, 600);
        public AreaPixelRect? BodyRect(AreaObjectKey key) => null;
    }

    private static (GameSessionOwner Session, AreaRestockHost Restock, AreaCombatHost Combat, AreaEventWorld World) Setup()
    {
        var session = ConversationSessionFixture.Create();
        static SessionSeedItem Seed(int index) => new(Entity(index), new(new(SessionItemType.Weapon, 6000 + index, 4100, 4101), 15, 0, -1, null, []), null);
        var map = new AreaInventoryMap(1, new([new(Guard, SessionHolderKind.Npc, false, false, [], [Sword, Boomerang])], [Seed(1), Seed(2)]),
            new[] { Npc(0), Weapon(1, 0, 2, 4), Weapon(2, CombatWeaponFlags.Boomerangs | CombatWeaponFlags.Throwable, 8, 12) }.ToDictionary(row => Entity(row.Key.SourceIndex)));
        var inventory = new AreaInventoryHost([map]);
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        var combat = new AreaCombatHost(inventory, session: () => session);
        var restock = new AreaRestockHost(session, inventory, null, new Screen());
        return (session, restock, combat, new AreaEventWorld(() => combat, () => null, restock: () => restock));
    }

    // The saved record of the guard with this many throwing points (the scheme write stores the record as given).
    private static void Record(GameSessionOwner session, int throwing, int scheme, int dexterity = 20)
    {
        var skills = new int[12];
        skills[(int)Skill.Throwing] = throwing;
        var sheet = new AdvancementSheet(CharacterRace.Human, false, [20, dexterity, 20, 20, 20, 20, 20, 20], 0, 0, 9, 0, [.. skills], [.. new int[4]], [.. new int[16]], [.. new int[8]], 0, 0, 0, 0);
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetAutoLevelScheme(session.Version, SessionSchemeTarget.ForNpc(new SessionNpcAdvancement(Guard, sheet, 0)), scheme).Disposition);
    }

    [TestMethod]
    public void A_levelled_companion_chooses_its_weapon_by_the_skill_of_its_saved_sheet_and_keeps_it()
    {
        var (session, restock, combat, world) = Setup();
        using var _ = session;
        string? Wields() => session.QueryNpcWorn(Guard)?.Worn.Where(worn => worn.Slot == EquipmentSlot.Weapon).Select(worn => worn.Item).SingleOrDefault();
        EquipBestResult Rewield() => session.RewieldNpc(session.Version, Guard, allSlots: false, world);

        Assert.AreEqual(GameSessionFailure.None, Rewield().Failure);
        Assert.AreEqual(Sword, Wields(), "the recruit cannot throw");

        Record(session, throwing: 5, scheme: 5);
        Assert.AreEqual((0, 20), (restock.Wielder(Map, Guard, combat.Critter(Guard))!.Chooser.MeleeLevel, restock.Wielder(Map, Guard, combat.Critter(Guard))!.Chooser.ThrowingLevel));
        Assert.AreEqual(Sword, Wields(), "a level step alone changes no weapon");
        Assert.AreEqual(GameSessionFailure.None, Rewield().Failure);
        Assert.AreEqual(Boomerang, Wields(), "the levelled throwing skill wins");
        for (var again = 0; again < 3; again++)
        {
            Assert.AreEqual(GameSessionDisposition.NoChange, Rewield().Disposition, "the same sheet and items choose the same weapon");
            Assert.AreEqual(Boomerang, Wields());
        }
    }

    [TestMethod]
    public void The_levelled_build_is_kept_until_the_record_changes()
    {
        var (session, _, combat, _) = Setup();
        using var owned = session;
        var build = combat.Critter(Guard)!;
        Assert.AreSame(build, session.Levelled(build), "no record, no effects: the build itself");
        Record(session, throwing: 1, scheme: 5);
        var levelled = session.Levelled(build);
        Assert.AreEqual((4, 9), (levelled.SkillValues(CombatSkill.Throwing, LifeState.Unharmed).Level, levelled.Level));
        Assert.AreSame(levelled, session.Levelled(build), "asked at every AI tick: no new build");
        Assert.AreSame(levelled, session.Levelled(levelled));
        session.NpcSectorAptitude = _ => -20;
        Assert.AreSame(session.Levelled(build), session.Levelled(session.WithNpcSector(build)), "the AI host gives the sector's build, the walk pace the raw one: one kept build");
        Assert.AreNotSame(levelled, session.Levelled(build));
        session.NpcSectorAptitude = null;
        Assert.AreEqual(GameSessionDisposition.Changed, session.WriteNpcAdvancementStat(session.Version, Map, Guard, 17, 12).Disposition);
        Assert.AreEqual(12, session.Levelled(build).Level, "a changed record is read at once");
    }

    /// <summary>ARC-COMBAT-5590: the turn-based round and the life timers read the saved sheet too: the sheet's dexterity gives the speed (its action points) and its points and level the maxima.</summary>
    [TestMethod]
    public void The_round_and_the_life_timers_read_the_saved_sheet()
    {
        var (session, _, combat, world) = Setup();
        using var owned = session;
        SessionCombatantFacts Round() => AreaRoundScan.Facts(session, combat, null, _ => false, Guard)!;
        var recruit = Round();
        Record(session, throwing: 0, scheme: 5, dexterity: 13);
        var levelled = Round();
        Assert.AreEqual((25, 13), (recruit.Speed, levelled.Speed), "dexterity 20 (its bonus of 5) and the sheet's 13");
        Assert.AreEqual(session.Levelled(combat.Critter(Guard)!).EffectiveStat(CharacterStat.Speed, LifeState.Unharmed), levelled.Speed);
        Assert.AreEqual(13, TurnBasedRules.ActionPointGrant(levelled.Speed));
        // 4 × 0 + 0 + 20 + 2 × (20 + 9) + 4, for the round, the timers' facts and the life alike.
        Assert.AreEqual(82, LifeRules.MaxHitPoints(levelled.Life, 0));
        Assert.AreEqual(82, LifeRules.MaxHitPoints(world.CritterFacts(Map, Guard)!, 0));
        Assert.AreEqual(82, session.QueryLife(combat.Critter(Guard)!.Target).View!.Status.MaxHitPoints);
    }
}
