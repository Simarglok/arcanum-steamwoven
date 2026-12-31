using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in scenario (<c>DAT_ROOT</c>, the game folder) of ledger R6326: the hero with two installed swords (two technological weapons for the wall) strikes an installed NPC of flesh (which wears no blade), a wall or doors and containers, through the viewer's own blow (<see cref="AreaHeroBlows"/>), until its own critical
/// miss takes the sword in its hand. The other one is wielded in its place when "auto switch weapons" is on, and stays in the pack when it is off.
/// </summary>
[TestClass]
public sealed class QuestScenarioOwnMissSwitchRealDataTests
{
    public enum Struck { Critter, Wall, Object }

    private const int Rounds = 3000, Sword = 6082;

    [TestMethod, TestCategory("RealData")]
    [DataRow(true, Struck.Critter)]
    [DataRow(false, Struck.Critter)]
    [DataRow(true, Struck.Wall)]
    [DataRow(false, Struck.Wall)]
    [DataRow(true, Struck.Object)]
    [DataRow(false, Struck.Object)]
    public void The_heros_own_critical_miss_takes_its_sword(bool autoSwitch, Struck struck)
    {
        var wall = struck != Struck.Critter; // a wall and an object alike: neither is ever missed
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, wall ? default : new(92958, 82592), sector: wall ? new(1409, 1314) : null);
        world.StartAi();
        world.Frames(3);
        world.AutoSwitchWeapons = autoSwitch;
        var session = world.Session;
        var npc = world.Area.Snapshot.Objects.Where(row => row.Type == 16 && row.WorldX is not null)
            .Select(row => world.Combat.Target(session, world.MapNumber, row.Key)).First(t => t is { Dead: false, Follower: false, Build.Combat: not null })!;
        var goal = new AreaHeroAttackGoal(npc, npc.Build.Combat!, null);
        var shield = world.Area.Snapshot.Objects.FirstOrDefault(row => row.Type == 0 && row.WorldX is not null); // the wall the line of fire strikes instead of the NPC
        string? Wielded() => session.QueryEquipment().Worn.FirstOrDefault(item => item.Slot == EquipmentSlot.Weapon)?.Entity;

        if (Wielded() is not null) session.Unequip(session.Version, EquipmentSlot.Weapon, _ => SessionInsertVerdict.Accepted);
        // A blow on a wall or an object never misses: its only critical miss is a technological weapon that fails in magickal hands (0x461700), here the clearly technological melee weapon of the least damage the hero can hold (it strikes the hero itself) on ground that is all magick.
        if (wall) session.HeroGround = () => new(100);
        var prototypes = wall
            ? Enumerable.Range(6029, 171).Where(number => world.Barter.Prototype(number) is { Weapon: { AmmoType: not (>= 0 and <= 3), MissileArt: -1 }, Item.MagickTechComplexity: <= -20 })
                .OrderBy(number => world.Barter.Prototype(number)!.Weapon!.Damage.Sum(range => range.Maximum)).ToArray()
            : [Sword];
        string Make(int prototype)
        {
            var fields = world.Barter.Prototype(prototype)!;
            return session.CreateItemForHero(session.Version, new(SessionItemType.Weapon, prototype, fields.Object.Name, fields.Object.Description), _ => SessionInsertVerdict.Accepted).Item!;
        }
        string? taken = null;
        var held = 0;
        foreach (var prototype in prototypes)
        {
            held = prototype;
            var made = Make(prototype);
            if (session.Equip(session.Version, made, EquipmentSlot.Weapon, world.Inventory.Wearable(session, made, null)!, (_, _) => true, _ => SessionInsertVerdict.Accepted).Disposition != GameSessionDisposition.Changed) continue;
            taken = made;
            break;
        }
        Assert.IsNotNull(taken, "a weapon the hero can hold");
        var spare = Make(held);

        var live = (IHeroStrikeLive)world.HeroPorts;
        var objects = new Queue<Arcanum.Data.Area.AreaObjectRecord>(world.Area.Snapshot.Objects.Where(row => row.Type is 1 or 2 && row.WorldX is not null));
        var round = 0;
        for (; round < Rounds && Wielded() == taken; round++)
        {
            if (struck == Struck.Object)
            {
                // The next door or container once one is broken.
                while (objects.Count > 0 && live.ObjectTargets!.Target(session, objects.Peek().Key, live.Trapped) is not { Refusal: null }) objects.Dequeue();
                Assert.IsTrue(objects.Count > 0, "an unbroken door or container is left");
                var thing = live.ObjectTargets!.Target(session, objects.Peek().Key, live.Trapped)!;
                AreaHeroBlows.Object(live, session, new AreaHeroAttackGoal(thing, null), thing, 1);
            }
            else if (wall) AreaHeroBlows.Wall(live, session, goal, shield!, 1); else AreaHeroBlows.Critter(live, session, goal, goal, 1, null);
            foreach (var life in new[] { SessionLifeTarget.Hero, npc.Build.Combat!.Target })
            {
                session.ClearStun(session.Version, life);
                session.Heal(session.Version, life, new LifeHeal { Full = true, Fatigue = 1000 });
            }
        }
        Console.WriteLine($"own miss struck={struck} prototype={held} complexity={world.Barter.Prototype(held)!.Item!.MagickTechComplexity} switch={autoSwitch} rounds={round} taken={taken} spare={spare} wielded={Wielded()} lying={session.QueryPlacedItems().Any(item => item.Entity == taken)}");
        Assert.IsFalse(session.QueryLife(SessionLifeTarget.Hero).View!.Status.IsDead, "the hero lives");
        Assert.IsTrue(round < Rounds, "a critical miss took the sword within the bounded run");
        Assert.AreEqual(autoSwitch, Wielded() is not null, "the next weapon only with the setting on");
        Assert.AreNotEqual(taken, Wielded());
        Assert.AreEqual(1, session.QueryMadeItems().Count(item => item.Entity == spare), "the spare is held once");
    }
}
