using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Locks;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Skills;
using Arcanum.Simulation.Traps;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.InventoryStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// The chance of an action asked of the session: it is the attempt's own check, it takes nothing, and it tells nothing the hero does not know. Entities and values are invented.
[TestClass]
public sealed class ActionChancesStateTests
{
    private const string Picks = "kit:4", Bandage = "kit:5", Sword = "kit:6", Virgil = "virgil";
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;
    private static readonly ItemCondition Sound = new(10, 0, 0, false), Damaged = new(40, 10, 30, false);
    private static readonly SessionPickLockTarget Lock = new(new(Exterior, "door:1"), new(OpenableKind.Portal, LockRules.LockedBit, 0, 0), 25, SessionPickLockTarget.FullLight);
    private static readonly SessionTrapped Chest = new(Exterior, "oid:chest");
    private static readonly SessionTrapBaseline Unknown = new(TrapCarrier.TrappedObject, 30001, TrapRules.NonmagicalFlag | TrapRules.AutoRemoveFlag, 0, 0);
    private static readonly SessionTrapBaseline Known = Unknown with { ObjectFlags = TrapRules.SpottedFlag };
    private static readonly SessionPickPocketVictim Victim = new(Virgil) { Perception = 8 };
    private static readonly SessionHealingItem Salve = new(Bandage, SessionHealingItem.HealingFlag, 5, 5, Sound, []);

    private static SessionLockpick Lockpick(string entity = Picks, int bonus = 10) => new(entity, SessionLockpick.LockpickFlag, bonus, Sound, []);

    private static GameSessionOwner Owner(RuleMode rules = RuleMode.Steamwoven, GameDifficulty difficulty = GameDifficulty.Normal, ulong seed = 7)
    {
        var stats = Defaults();
        for (var i = 0; i < 8; i++) stats[i] = 12;
        int[] basic = new int[12], tech = new int[4];
        foreach (var skill in new[] { Skill.PickPocket, Skill.Heal, Skill.Gambling }) basic[(int)skill] = 2;
        foreach (var skill in new[] { Skill.PickLocks, Skill.DisarmTraps, Skill.Repair }) tech[SkillRules.FamilyIndex(skill)] = 2;
        SessionHeroKitItem Extra(int prototype, SessionItemType type = SessionItemType.Generic) => new(new(type, prototype, 6000, 6001));
        var hero = HalfElf(stats) with
        {
            Kit = [.. Kit, Extra(15200), Extra(15179), Extra(4027, SessionItemType.Weapon)],
            Advancement = SessionHeroAdvancement.None with { BasicSkills = [.. basic], TechSkills = [.. tech] },
        };
        var created = GameSessionOwner.Create(Descriptor() with { Hero = hero, RandomSeed = seed, Rules = rules, Difficulty = difficulty });
        Assert.AreEqual(GameSessionFailure.None, created.Failure);
        Assert.AreEqual(GameSessionFailure.None, created.Owner!.AttachMapInventory(Exterior, Seed()).Failure);
        return created.Owner!;
    }

    private static SessionCritterCombat Rat() => SessionCritterCombat.From("oid:rat", AttackStateTests.Npc(hpAdjustment: 5000)).Combat!;

    private static SessionHeroThrow AtPlace(GameSessionOwner owner) =>
        new("kit:2", new(Kit[1].Kind, false, []), new(owner.QueryActor().Cell.X + 3, owner.QueryActor().Cell.Y));

    private static SessionHeroThrow AtRat(GameSessionOwner owner) => AtPlace(owner) with { Struck = Rat(), StruckCell = AtPlace(owner).Target };

    private static readonly (string Name, FateKind Fate, Func<GameSessionOwner, SessionActionChance?> Ask, Func<GameSessionOwner, SkillCheck> Try)[] Attempts =
    [
        ("lock", FateKind.PickLocks, o => o.Chances.PickLock(null, Lock, Lockpick()), o => o.PickLock(o.Version, Lock, Lockpick()).Check!.Check),
        ("trap", FateKind.DisarmTraps, o => o.Chances.DisarmTrap(null, Chest, Known), o => o.RollHeroDisarmTrap(o.Version, Chest, Known).Check!.Check),
        ("pocket", FateKind.PickPocket, o => o.Chances.PickPocket(Victim, PickPocketDirection.Steal, "sword", open: true), o => o.PickPocket(o.Version, Victim, PickPocketDirection.Steal, "sword", default, Accept).Check!.Check),
        ("heal", FateKind.Heal, o => o.Chances.Heal(SessionLifeTarget.Hero, Salve), o => o.HealWithItem(o.Version, SessionLifeTarget.Hero, Salve).Check!.Check),
        ("stake", FateKind.Gambling, o => o.Chances.Stake(6), o => o.ThrowGamblingBet(o.Version, 6).Check!.Check),
        ("blow", FateKind.CriticalHit, o => o.Chances.Blow(new(Rat()) { Aim = HitLocation.Head }), o => o.AttackCritter(o.Version, new(Rat()) { Aim = HitLocation.Head }).Resolution!.AttackCheck!),
        ("throw", FateKind.CriticalHit, o => o.Chances.Throw(AtRat(o)), o => o.ThrowHeroItem(o.Version, AtRat(o)).Attack!.Resolution!.AttackCheck!),
        ("throw at a place", FateKind.CriticalHit, o => o.Chances.Throw(AtPlace(o)), o => o.ThrowHeroItem(o.Version, AtPlace(o)).Attack!.Resolution!.AttackCheck!),
    ];

    private static int Number(ActionChance chance) => chance.Percent ?? (chance.Word is ActionChanceWord.Sure ? 100 : 0);

    [TestMethod]
    public void Each_answer_is_the_check_the_attempt_then_makes_and_takes_nothing()
    {
        foreach (var difficulty in Enum.GetValues<GameDifficulty>())
            foreach (var (name, _, ask, attempt) in Attempts)
            {
                using var owner = Owner(difficulty: difficulty);
                owner.EnsureGamblingRoll(owner.Version);
                Assert.AreEqual(GameSessionDisposition.Changed, owner.GrantHeroFatePoint(owner.Version).Disposition);
                var before = (owner.Version, owner.QueryRandom(), owner.QueryGamblingRoll(), owner.QueryHeroFate());
                var answer = ask(owner)!;
                Assert.AreEqual(GameSessionFailure.None, answer.Cannot, name);
                Assert.AreEqual(before, (owner.Version, owner.QueryRandom(), owner.QueryGamblingRoll(), owner.QueryHeroFate()), $"{name}: seed, draws, saved roll, fate and revision");
                Assert.AreEqual(answer, ask(owner), $"{name}: the same when asked again");
                var check = attempt(owner);
                Assert.AreEqual(Math.Clamp(check.Effectiveness - check.Difficulty, 0, 100), Number(answer.Chance!), $"{name}, {difficulty}");
                Assert.AreEqual(name == "pocket", answer.Noticed is not null, name);
            }
    }

    [TestMethod]
    public void An_armed_fate_point_is_told_and_not_used()
    {
        foreach (var (name, fate, ask, _) in Attempts)
        {
            using var owner = Owner();
            owner.GrantHeroFatePoint(owner.Version);
            Assert.AreEqual(GameSessionDisposition.Changed, owner.ArmHeroFate(owner.Version, fate).Disposition, name);
            Assert.AreEqual(new ActionChance(ActionChanceWord.SureWithFate), ask(owner)!.Chance, name);
            Assert.IsTrue(owner.HeroFateArmed(fate), name);
        }
    }

    [TestMethod]
    public void The_stake_is_the_same_whatever_roll_is_saved_and_throws_none()
    {
        var saved = new HashSet<int?>();
        var answers = new HashSet<SessionActionChance?>();
        for (ulong seed = 0; seed < 20; seed++)
        {
            using var owner = Owner(seed: seed);
            answers.Add(owner.Chances.Stake(6));
            Assert.IsNull(owner.QueryGamblingRoll(), "asking throws no first roll");
            owner.EnsureGamblingRoll(owner.Version);
            saved.Add(owner.QueryGamblingRoll());
            answers.Add(owner.Chances.Stake(6));
        }
        Assert.IsTrue(saved.Count > 5);
        Assert.AreEqual(1, answers.Count);
    }

    [TestMethod]
    public void Under_the_Original_rules_only_the_number_of_the_combat_panel_is_told()
    {
        Assert.IsTrue(GameRules.Original.Interface.ActionChancesHidden);
        Assert.IsFalse(GameRules.Steamwoven.Interface.ActionChancesHidden);
        using var owner = Owner(RuleMode.Original);
        foreach (var (name, _, ask, _) in Attempts.Where(a => a.Name != "blow")) Assert.IsNull(ask(owner), name);
        Assert.IsNull(owner.Chances.Repair(Sword, Damaged));
        var panel = owner.QueryHeroAttackChance(Rat(), 1, null)!.Percent;
        Assert.AreEqual(new SessionActionChance(new(ActionChanceWord.Percent, panel)), owner.Chances.Blow(new(Rat()) { Aim = HitLocation.Head }), "no aim, as on the panel");
        using var steamwoven = Owner();
        Assert.AreEqual(panel, steamwoven.QueryHeroAttackChance(Rat(), 1, null)!.Percent, "the panel itself is the same in both");
        Assert.AreEqual(Math.Clamp(panel, 0, 100), Number(steamwoven.Chances.Blow(new(Rat()))!.Chance!));
        Assert.IsTrue(Number(steamwoven.Chances.Blow(new(Rat()) { Aim = HitLocation.Head })!.Chance!) < panel, "the aimed part makes it harder");
    }

    [TestMethod]
    public void Nothing_is_told_of_an_unfound_trap_a_closed_pocket_or_a_throw_at_a_thing()
    {
        using var owner = Owner();
        Assert.IsNull(owner.Chances.DisarmTrap(null, Chest, Unknown));
        Assert.IsNull(owner.Chances.DisarmTrap(Companion(led: false), Chest, Unknown), "a companion who knows of it by himself does not tell");
        Assert.IsNull(owner.Chances.DisarmTrap(null, Chest, Unknown with { Script = 0 }));
        Assert.IsNull(owner.Chances.PickPocket(Victim, PickPocketDirection.Steal, "sword", open: false));
        Assert.IsNull(owner.Chances.Throw(AtPlace(owner) with { StruckObject = new() { Wall = true } }));
    }

    private static SessionNpcSkillUser Companion(bool led = true)
    {
        int[] tech = new int[4];
        tech[SkillRules.FamilyIndex(Skill.PickLocks)] = tech[SkillRules.FamilyIndex(Skill.DisarmTraps)] = 5;
        var sheet = new SessionNpcAdvancement("oid:friend", new(CharacterRace.Human, false, [20, 20, 20, 20, 20, 20, 20, 20], 0, 0, 1, 0,
            [.. new int[12]], [.. tech], [.. new int[16]], [.. new int[8]], 0, 0, 0, 0), 0);
        return new(SessionLifeTarget.Critter("oid:friend", new LifeFacts { HitPointPoints = 10 }, new LifeState(0, 0, 0, LifeConditions.None, 0)), sheet, AdvancementModifiers.None, led);
    }

    [TestMethod]
    public void A_companion_is_asked_with_his_own_skill_and_his_own_lockpicks()
    {
        using var owner = Owner();
        var (friend, own) = (Companion(), Lockpick("oid:picks", bonus: -15));
        var version = owner.Version;
        var (pick, trap) = (owner.Chances.PickLock(friend, Lock, own)!, owner.Chances.DisarmTrap(friend, Chest, Known)!);
        Assert.AreEqual(version, owner.Version);
        Assert.AreEqual(GameSessionFailure.ItemNotAvailable, owner.Chances.PickLock(friend, Lock, Lockpick())!.Cannot, "the hero's lockpicks are not his");
        var check = owner.PickLockByNpc(owner.Version, friend, Lock, own).Check!.Check;
        Assert.AreEqual(check.Effectiveness - check.Difficulty, Number(pick.Chance!));
        check = owner.RollNpcDisarmTrap(owner.Version, friend, Chest, Known).Check!.Check;
        Assert.AreEqual(check.Effectiveness - check.Difficulty, Number(trap.Chance!));
        Assert.AreNotEqual(owner.Chances.PickLock(null, Lock, Lockpick())!.Chance, pick.Chance);
    }

    [TestMethod]
    public void What_cannot_be_tried_says_why_as_the_attempt_does()
    {
        using var owner = Owner();
        void Same(GameSessionFailure expected, SessionActionChance? answer, GameSessionFailure attempt)
        {
            Assert.AreEqual((expected, expected, (ActionChance?)null), (answer!.Cannot, attempt, answer.Chance));
        }
        Same(GameSessionFailure.InvalidLockpick, owner.Chances.PickLock(null, Lock, Lockpick() with { Flags = 0 }), owner.PickLock(owner.Version, Lock, Lockpick() with { Flags = 0 }).Failure);
        Same(GameSessionFailure.ItemNotAvailable, owner.Chances.PickLock(null, Lock, Lockpick("oid:other")), owner.PickLock(owner.Version, Lock, Lockpick("oid:other")).Failure);
        Same(GameSessionFailure.ItemNotAvailable, owner.Chances.Heal(SessionLifeTarget.Hero, Salve with { Entity = "oid:other" }), owner.HealWithItem(owner.Version, SessionLifeTarget.Hero, Salve with { Entity = "oid:other" }).Failure);
        Same(GameSessionFailure.ItemNotAvailable, owner.Chances.PickPocket(Victim, PickPocketDirection.Steal, "oid:other", true), owner.PickPocket(owner.Version, Victim, PickPocketDirection.Steal, "oid:other", default, Accept).Failure);
        Same(GameSessionFailure.InvalidItem, owner.Chances.Stake(99), owner.ThrowGamblingBet(owner.Version, 99).Failure);
        var stuck = AtRat(owner) with { Facts = new(Kit[1].Kind, true, []) };
        Same(GameSessionFailure.ItemNotDroppable, owner.Chances.Throw(stuck), owner.ThrowHeroItem(owner.Version, stuck).Failure);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ApplyDamage(owner.Version, SessionLifeTarget.Hero, new LifeDamage { HitPoints = 5000 }).Disposition);
        foreach (var (name, _, ask, _) in Attempts) Assert.AreNotEqual(GameSessionFailure.None, ask(owner)!.Cannot, $"{name}: a dead hero");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_repair_tells_what_it_mends_and_what_is_lost_for_good(bool fated)
    {
        using var owner = Owner();
        owner.GrantHeroFatePoint(owner.Version);
        if (fated) owner.ArmHeroFate(owner.Version, FateKind.Repair);
        var before = (owner.Version, owner.QueryRandom(), owner.QueryHeroFate());
        var told = owner.Chances.Repair(Sword, Damaged)!;
        Assert.AreEqual(before, (owner.Version, owner.QueryRandom(), owner.QueryHeroFate()));
        var done = owner.RepairWithSkill(owner.Version, Sword, Damaged).Condition!.Value;
        Assert.AreEqual(new SessionRepairForecast(GameSessionFailure.None, ItemRepairStatus.Repaired, Damaged.Damage - done.Damage, Damaged.Adjustment - done.Adjustment, fated), told);
        Assert.IsTrue(told.Mends > 0 && told.Loses > 0);
        Assert.AreEqual(ItemRepairStatus.NothingToRepair, owner.Chances.Repair("kit:1", Sound)!.Status);
        Assert.AreEqual(GameSessionFailure.ItemNotAvailable, owner.Chances.Repair("oid:other", Damaged)!.Cannot);
    }

    [TestMethod]
    public void A_boomerang_is_told_for_a_corpse_as_it_flies_at_one_and_not_while_it_is_away()
    {
        using var owner = BoomerangStateTests.Owner();
        var corpse = SessionCritterCombat.From("oid:rat", AttackStateTests.Npc(hpAdjustment: 0, hpDamage: 5000)).Combat!;
        var told = owner.Chances.Blow(new(corpse) { Distance = 3, Flight = true })!;
        Assert.AreEqual(GameSessionFailure.None, told.Cannot);
        var shot = owner.AttackCritter(owner.Version, new(corpse) { Distance = 3, Flight = true });
        var check = shot.Resolution!.AttackCheck!;
        Assert.AreEqual(Math.Clamp(check.Effectiveness - check.Difficulty, 0, 100), Number(told.Chance!));
        // Away on its shot, it can be neither wielded nor thrown.
        var item = new EquipmentItem
        {
            Kind = EquipmentItemKind.Weapon, HitPoints = 20, MaxHitPoints = 20,
            Weapon = new EquipmentWeapon { Skill = CombatSkill.Throwing, Damage = DamageRanges.None with { Normal = new(2, 6) }, SpeedFactor = 10, Range = 8 },
        };
        var request = new SessionHeroThrow("kit:1", new(Kit[0].Kind, false, []), AtPlace(owner).Target) { Combat = item };
        Assert.AreEqual(GameSessionFailure.WeaponInFlight, owner.ThrowHeroItem(owner.Version, request).Failure);
        Assert.AreEqual(GameSessionFailure.WeaponInFlight, owner.Chances.Throw(request)!.Cannot);
        Assert.AreEqual(GameSessionFailure.WeaponInFlight, owner.Chances.Blow(new(Rat()) { Distance = 3, Flight = true })!.Cannot);
        Assert.IsTrue(owner.EndShot(shot.Shot!.Value));
        Assert.AreEqual(GameSessionFailure.None, owner.Chances.Throw(request)!.Cannot);
        // A weapon that stays in the hand is not swung at a corpse.
        using var fighter = Owner();
        Assert.AreEqual(GameSessionFailure.InvalidLifeTarget, fighter.Chances.Blow(new(corpse))!.Cannot);
    }
}
