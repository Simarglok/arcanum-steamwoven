using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Shot = Arcanum.Presentation.Tests.QuestScenarioHeroShotRealDataTests;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in scenario (<c>DAT_ROOT</c>, the game folder) of ledger PF1, PF2: the hero shoots every installed ranged weapon it was given, from 3 to 6 cells, through the quest kit's attack goal and with nothing lent but the
/// ammunition: one with a projectile art flies and hurts nobody before it arrives, one without strikes at the action frame.
/// </summary>
[TestClass]
public sealed class QuestScenarioHeroShotOriginRealDataTests
{
    private const int FirstWeapon = 6000, LastWeapon = 6999;

    [TestMethod, TestCategory("RealData")]
    public void Every_installed_ranged_weapon_the_hero_was_given_flies_when_it_has_a_projectile_art()
    {
        if (Shot.Open(spells: true, lendBow: false) is not { } scene) return;
        var (world, _, hero) = scene;
        var session = world.Session;
        var seen = new Dictionary<(CombatSkill Skill, bool Flies), int>();
        var (scripts, triggers) = (world.Inventory.ItemScripts(session), world.HeroPorts.ItemTriggers());
        string? last = null;
        for (var prototype = FirstWeapon; prototype <= LastWeapon; prototype++)
        {
            if (world.Barter.Prototype(prototype) is not { Weapon: { } weapon } fields) continue;
            // A critical miss of the weapon before may have stunned, crippled or killed the hero.
            session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
            session.ClearStun(session.Version, SessionLifeTarget.Hero);
            Shot.Heal(scene);
            Shot.Stand(scene, hero);
            // The last weapon goes, or the hero's grid would be full before the end of the list.
            if (last is not null && !session.IsItemDestroyed(last)) Assert.AreNotEqual(GameSessionDisposition.Rejected, session.DestroyItem(session.Version, last, new(100, 0, 0, false)).Disposition);
            last = null;
            if (session.QueryEquipment().Worn.Any(w => w.Slot == EquipmentSlot.Weapon))
                Assert.AreNotEqual(GameSessionDisposition.Rejected, session.Unequip(session.Version, EquipmentSlot.Weapon, _ => SessionInsertVerdict.Accepted, scripts, triggers).Disposition);
            var item = session.CreateItemForHero(session.Version, new(SessionItemType.Weapon, prototype, fields.Object.Name, fields.Object.Description), _ => SessionInsertVerdict.Accepted).Item!;
            last = item;
            var wearable = world.Inventory.Wearable(session, item, null);
            Assert.IsNotNull(wearable, $"{prototype}: the hero holds it ({item})");
            if (wearable.Item.Weapon is not { } own) continue;
            var worn = session.Equip(session.Version, item, EquipmentSlot.Weapon, wearable with { Item = wearable.Item with { Weapon = own with { AmmoType = null, AmmoConsumption = 0 } } }, (_, _) => true,
                _ => SessionInsertVerdict.Accepted, scripts, triggers);
            Assert.AreEqual(GameSessionDisposition.Changed, worn.Disposition, $"{prototype} {worn.Failure} {worn.Verdict}");
            // A blade, and a gun too short for the hero's cell, is no shot from here.
            if (session.QueryHeroAttack() is not { Supported: true } attack || !AreaHeroBlows.RangedPath(attack) || attack.Range < 6) continue;
            var art = weapon.MissileArt != CombatWeaponFields.NoMissileArt;
            world.Flights.Ends.Clear();
            world.Flights.HeroShotLaunches.Clear();
            var throws = world.HeroThrows.Count;
            if (weapon.Flags.HasFlag(CombatWeaponFlags.DefaultThrows))
            {
                Assert.IsNull(world.AttackCritter(scene.Target), "the throw goal starts instead of the attack goal");
                for (var frames = 0; frames < 400 && world.HeroThrows.Count == throws; frames++) world.Frames(1);
            }
            else
            {
                var result = Shot.ShootOnce(scene)!;
                Assert.AreEqual(AttackRefusal.None, result.Resolution!.Refusal, $"{prototype}");
                Assert.AreEqual(art, result.Shot is not null, $"{prototype} {attack.Skill} art 0x{weapon.MissileArt:X8}: {result.Resolution.Outcome}");
                if (art && result.Resolution.Outcome is AttackOutcome.Hit or AttackOutcome.CriticalHit) Assert.IsNull(result.Life, $"{prototype}: nobody is hurt at the shot");
            }
            Assert.AreEqual(art, world.Flights.HeroShotLaunches.Count > 0, $"{prototype}: launched");
            Shot.Fly(world, 1500);
            Assert.AreEqual((0, 0), (world.ProjectilesInFlight, session.QueryShotsInFlight().Count), $"{prototype}: every flight ends");
            Assert.AreEqual(art, world.Flights.Ends.Count > 0, $"{prototype}: ended");
            world.CancelAttack();
            seen[(attack.Skill, art)] = seen.GetValueOrDefault((attack.Skill, art)) + 1;
        }
        Console.WriteLine(string.Join(", ", seen.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key.Skill} {(pair.Key.Flies ? "flies" : "at once")} x{pair.Value}")));
        Assert.IsTrue(seen.GetValueOrDefault((CombatSkill.Bow, true)) > 0 && seen.Keys.Any(key => key.Skill != CombatSkill.Bow && key.Flies) && seen.Keys.Any(key => !key.Flies), "bows, other weapons with an art and guns without one were shot");
    }
}
