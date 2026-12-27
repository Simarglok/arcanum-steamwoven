using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in scenario (<c>DAT_ROOT</c>, the game folder) of ledger R6325: a long fight of the hero in an installed sword and plate it was given with an installed NPC in the quest kit's world, both sides through the hosts' own
/// attack requests. It prints how many hit points the gear lost, in both rule modes.
/// </summary>
[TestClass]
public sealed class QuestScenarioWornGearFightRealDataTests
{
    private const int Rounds = 100, Sword = 6082, Plate = 8095;

    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Original, ObjectMaterial.Flesh, 0, 92958, 82592)]
    [DataRow(RuleMode.Steamwoven, ObjectMaterial.Flesh, 0, 92958, 82592)]
    [DataRow(RuleMode.Original, ObjectMaterial.Stone, 28405, 95940, 92294)]
    [DataRow(RuleMode.Steamwoven, ObjectMaterial.Stone, 28405, 95940, 92294)]
    [DataRow(RuleMode.Original, ObjectMaterial.Metal, 28343, 61978, 65717)]
    [DataRow(RuleMode.Steamwoven, ObjectMaterial.Metal, 28343, 61978, 65717)]
    [DataRow(RuleMode.Original, ObjectMaterial.Fire, 28332, 28398, 31156)]
    [DataRow(RuleMode.Steamwoven, ObjectMaterial.Fire, 28332, 28398, 31156)]
    public void A_long_fight_wears_the_gear_the_hero_was_given(RuleMode mode, ObjectMaterial material, int opponent, int x, int y)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, new(x, y));
        world.StartAi();
        world.UseRules(mode);
        world.Frames(3);
        var session = world.Session;
        var npc = world.Area.Snapshot.Objects.Where(row => row.Type == 16 && row.WorldX is not null && (opponent == 0 || row.PrototypeNumber == opponent))
            .Select(row => world.Combat.Target(session, world.MapNumber, row.Key)).First(t => t is { Dead: false, Follower: false, Build.Combat: not null })!;
        var gear = Gear(world);
        var before = Condition(world, gear);
        int hits = 0, suffered = 0, dropped = 0;
        var wear = new Dictionary<SessionWearStepKind, int>();
        var round = 0;
        for (; round < Rounds && gear.All(item => session.QueryEquipment().Worn.Any(worn => worn.Entity == item)); round++)
        {
            var blow = session.AttackCritter(session.Version, AreaHeroAttackRequests.Critter(world.HeroPorts, session, npc, null, 1, null));
            Assert.AreNotEqual(GameSessionDisposition.Rejected, blow.Disposition, $"{blow.Failure}");
            if (blow.Recipient == DamageRecipient.Target) hits++;
            var answer = session.AttackByNpc(session.Version, new SessionNpcAttack(npc.Build.Combat!)
                { Distance = 1, AttackerWorn = world.Combat.WornItems(session, npc.Entity), TargetWorn = world.Combat.HeroWornNow(session, null) });
            Assert.AreNotEqual(GameSessionDisposition.Rejected, answer.Disposition, $"{answer.Failure}");
            if (answer.Recipient == DamageRecipient.Target) suffered++;
            foreach (var step in new[] { blow, answer }.SelectMany(result => result.Wear?.Steps ?? []))
            {
                Assert.AreNotEqual(SessionWearSkip.ItemsUnknown, step.Skip, $"{step.Kind}");
                if (step.Entity is not null && gear.Contains(step.Entity)) wear[step.Kind] = wear.GetValueOrDefault(step.Kind) + 1;
            }
            // A weapon a critical miss took out of the hand is picked up and wielded again.
            foreach (var lying in session.QueryPlacedItems().Where(item => gear.Contains(item.Entity)).ToArray())
            {
                dropped++;
                Assert.AreEqual(GameSessionDisposition.Changed, session.PickUpItem(session.Version, lying.Entity, _ => SessionInsertVerdict.Accepted).Disposition);
                Hold(world, lying.Entity, EquipmentSlot.Weapon);
            }
            foreach (var life in new[] { SessionLifeTarget.Hero, npc.Build.Combat!.Target })
            {
                session.ClearStun(session.Version, life);
                session.Heal(session.Version, life, new LifeHeal { Full = true });
            }
        }
        Console.WriteLine($"{mode} {material}: {hits} hits given, {suffered} taken in {round} rounds, {dropped} drops; steps {string.Join(", ", wear.Select(pair => $"{pair.Key} x{pair.Value}"))}");
        Console.WriteLine($"  before {before}");
        Console.WriteLine($"  after  {Condition(world, gear)}");
        Assert.IsTrue(hits > 0, "the hero hits");
        Assert.AreEqual(material != ObjectMaterial.Flesh, wear.ContainsKey(SessionWearStepKind.AttackerWeapon), "a sword wears on stone, metal and fire and not on flesh");
    }

    // The installed long sword and plate armour, made for the hero and worn.
    private static string[] Gear(QuestWorld world) => [Wear(world, SessionItemType.Weapon, Sword, EquipmentSlot.Weapon), Wear(world, SessionItemType.Armor, Plate, EquipmentSlot.Armor)];

    private static string Wear(QuestWorld world, SessionItemType type, int prototype, EquipmentSlot slot)
    {
        var session = world.Session;
        if (session.QueryEquipment().Worn.Any(item => item.Slot == slot)) session.Unequip(session.Version, slot, _ => SessionInsertVerdict.Accepted);
        var fields = world.Barter.Prototype(prototype)!;
        var made = session.CreateItemForHero(session.Version, new(type, prototype, fields.Object.Name, fields.Object.Description), _ => SessionInsertVerdict.Accepted).Item!;
        Hold(world, made, slot);
        return made;
    }

    private static void Hold(QuestWorld world, string item, EquipmentSlot slot)
    {
        var worn = world.Session.Equip(world.Session.Version, item, slot, world.Inventory.Wearable(world.Session, item, null)!, (_, _) => true, _ => SessionInsertVerdict.Accepted);
        Assert.AreEqual(GameSessionDisposition.Changed, worn.Disposition, $"{item} {worn.Failure} {worn.Verdict}");
    }

    private static string Condition(QuestWorld world, string[] gear) => string.Join("; ", gear.Select(item =>
        world.Inventory.RepairBaseline(world.Session, item, null) is { } baseline && world.Session.QueryItemCondition(item, baseline) is { } now
            ? $"{item} prototype {world.Session.QueryMadeItems().FirstOrDefault(made => made.Entity == item).Kind.Prototype}: {now.Points + now.Adjustment - now.Damage} of {now.Points + now.Adjustment}{(now.Broken ? " broken" : "")}"
            : $"{item} gone"));
}
