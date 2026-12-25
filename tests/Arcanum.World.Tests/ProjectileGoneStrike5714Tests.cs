using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.World.Tests.CreatedCritterFlight5631Tests;
using Flown = Arcanum.World.Tests.CreatedCritterFlight5631Tests.World;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-MAGIC-5714 (ledger PF16): the whole flight of shots the session holds (the hero's arrow, thrown dagger and boomerang, an NPC's arrow and dagger) at a target switched off or destroyed on the way: what is struck,
/// where a thrown item lands, that a boomerang comes back, and that every shot ends once. Synthetic rows on invented cells.
/// </summary>
[TestClass]
public sealed class ProjectileGoneStrike5714Tests
{
    public enum Arm { Bow, BowPair, Dagger, Boomerang }
    private const uint Art = 0x10000;
    private static readonly CellCoord Spot = new(10, 20);
    private static readonly SessionItemKind Kind = new(SessionItemType.Weapon, 10073, 7013, 10073);

    // The hero's shot at NPC A of the map, decided a hit and launched.
    private static (Flown World, AreaCombatTarget Aimed) Hero(Arm arm, RuleMode mode)
    {
        for (var attempt = 0; attempt < 300; attempt++)
        {
            var world = new Flown(AreaAiHostRebindTests.Open(heroEdit: hero => hero with
            {
                Kit = [new SessionHeroKitItem(Kind) { Weight = new(150) }],
                // A master of the bow looses two arrows (PS1).
                Advancement = arm == Arm.BowPair ? SessionHeroAdvancement.None with { BasicSkills = [4 | (int)SkillTraining.Master << 6, .. new int[11]] } : hero.Advancement,
            }));
            var session = world.Session;
            session.SelectRules(mode);
            world.Live.UseScripts = new AreaUseScriptHost(session, 1, [], [], null, null);
            var weapon = new EquipmentItem
            {
                Kind = EquipmentItemKind.Weapon, HitPoints = 1000, MaxHitPoints = 1000,
                Weapon = new EquipmentWeapon
                {
                    Skill = arm switch { Arm.Bow or Arm.BowPair => CombatSkill.Bow, Arm.Dagger => CombatSkill.Melee, _ => CombatSkill.Throwing },
                    Range = arm == Arm.Boomerang ? 8 : 15, Damage = DamageRanges.None with { Normal = new(2, 2) }, SpeedFactor = 15,
                },
            };
            Assert.AreEqual(GameSessionDisposition.Changed,
                session.Equip(session.Version, "kit:1", EquipmentSlot.Weapon, new SessionWearableItem(Kind, [], false, weapon), (_, _) => true, AreaInventoryHost.DiagnosticInsertCheck).Disposition);
            world.Cells[world.Fixture.A] = Spot;
            var aimed = world.Fixture.Combat.Target(session, world.Fixture.A)!;
            // The dagger leaves the hand with the throw, so each attempt spends one more roll of the session's die before its one shot.
            for (var spent = 0; spent < attempt; spent++) session.Roll("test.spend", 1, 100);
            var result = session.AttackCritter(session.Version, new(aimed.Build.Combat!)
            {
                Distance = 3, Flight = true, LineOfFire = new(0, false), Throw = arm == Arm.Dagger ? new(15) { Target = Spot } : null,
            });
            Assert.AreEqual(GameSessionFailure.None, result.Failure);
            if (result.Resolution!.Outcome == AttackOutcome.Hit)
            {
                foreach (var shot in result.Shots) world.Flights.FlyHeroShot(shot, Spot, Art, false, 10, true, aimed.Row, new HeroShotCritter(aimed, null), null, false);
                Assert.AreEqual(arm == Arm.BowPair ? 2 : 1, world.Host.Count, "launched");
                return (world, aimed);
            }
            world.Dispose();
        }
        throw new AssertFailedException("no hit within the bounded run");
    }

    private static int HitPoints(Flown world, AreaCombatTarget npc) => world.Session.QueryLife(npc.Build.Combat!.Target).View!.Status.HitPoints;
    private static void SwitchOff(Flown world, string entity) => Assert.AreEqual(GameSessionDisposition.Changed,
        world.Session.WriteObjectFlag(world.Session.Version, entity, SessionObjectFlagField.Object, 0x2, true, dataHas: false).Disposition);
    private static void Destroy(Flown world, string entity) => Assert.AreEqual(GameSessionDisposition.Changed,
        world.Session.ApplyChanges(world.Session.Version, null, [new(new(1), MapChangeKey.ForEntity(entity, AreaUseScriptHost.DestroyedProperty), 1)]).Disposition);

    [TestMethod]
    [DataRow(Arm.Bow)]
    [DataRow(Arm.BowPair)]
    [DataRow(Arm.Dagger)]
    [DataRow(Arm.Boomerang)]
    public void The_heros_hit_on_a_switched_off_npc_hurts_it_in_original_only(Arm arm)
    {
        foreach (var mode in Enum.GetValues<RuleMode>())
        {
            var (world, npc) = Hero(arm, mode);
            using var _ = world;
            var before = HitPoints(world, npc);
            SwitchOff(world, npc.Entity);
            world.Fly();
            Assert.AreEqual(mode == RuleMode.Original, HitPoints(world, npc) < before, $"{mode}");
            Assert.AreEqual((0, 0), (world.Host.Count, world.Session.QueryShotsInFlight().Count));
        }
    }

    [TestMethod]
    [DataRow(Arm.Bow)]
    [DataRow(Arm.BowPair)]
    [DataRow(Arm.Dagger)]
    [DataRow(Arm.Boomerang)]
    public void The_heros_shot_ends_once_on_a_destroyed_npc_in_original_and_flies_past_in_steamwoven(Arm arm)
    {
        foreach (var mode in Enum.GetValues<RuleMode>())
        {
            var original = mode == RuleMode.Original;
            var (world, npc) = Hero(arm, mode);
            using var _ = world;
            var before = HitPoints(world, npc);
            Destroy(world, npc.Entity);
            // The host has forgotten where it stood: the shot remembers it from the launch.
            world.Cells[npc.Entity] = new(1, 1);
            world.Fly();
            Assert.AreEqual(before, HitPoints(world, npc), $"{mode}: no damage");
            Assert.AreEqual((0, 0, false), (world.Host.Count, world.Session.QueryShotsInFlight().Count, world.Session.QueryBoomerangInFlight()), $"{mode}: nothing is left in the air");
            var strikes = world.Flights.Ends.Where(e => e.Strike == ProjectileStrikeKind.Target).ToArray();
            var shots = arm == Arm.BowPair ? 2 : 1;
            Assert.AreEqual(original ? shots : 0, strikes.Length);
            if (original) Assert.AreEqual(npc.Entity, strikes[0].Struck);

            // The weapon's hit script point runs once at the strike (a thrown item's through its own host), its miss point when the shot flew past its range (none when it left the small map first).
            var points = arm == Arm.Dagger ? world.Live.ThrownScripts.Select(s => s.Point).ToArray() : world.Flights.ShotEndScripts.SelectMany(s => s.Points).ToArray();
            if (original) Assert.AreEqual(ScrPoint.Hit, points[0]);
            else Assert.AreEqual(0, points.Take(1).Count(p => p != ScrPoint.Miss));
            if (arm != Arm.Boomerang && original) Assert.AreEqual(shots, points.Length);
            // ARC-MAGIC-5736 (PF17): each arrow asks the target's taking-damage script, then its hit sounds.
            CollectionAssert.AreEqual(original ? Enumerable.Repeat(new[] { $"damage {npc.Entity} {SessionSpellCaster.Hero}", $"sound {npc.Entity}" }, shots).SelectMany(x => x).ToArray() : [], world.Live.Asked);
            Assert.AreEqual(arm == Arm.Dagger ? 1 : 0, world.Flights.ThrownLandings.Count);
            if (arm == Arm.Dagger && original) Assert.AreEqual((Spot, GameSessionDisposition.Changed), (world.Flights.ThrownLandings[0].Tile, world.Flights.ThrownLandings[0].Disposition));
            Assert.AreEqual(arm == Arm.Boomerang ? 1 : 0, world.Flights.BoomerangTurns.Count);
            if (arm == Arm.Boomerang && original) Assert.AreEqual(Spot, world.Flights.BoomerangTurns[0].Item2);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void An_npcs_arrow_or_dagger_ends_once_on_a_destroyed_created_critter_in_original_and_flies_past_in_steamwoven(bool thrown)
    {
        foreach (var mode in Enum.GetValues<RuleMode>())
        {
            var (world, attacker, target, shot) = Decided("map", "made", thrown);
            using var _ = world;
            world.Session.SelectRules(mode);
            Assert.IsTrue(Launch(world, attacker, target, shot, thrown));
            Assert.AreEqual(GameSessionDisposition.Changed, world.Session.DestroyCreatedObject(world.Session.Version, target).Disposition);
            world.Sync();
            world.Fly();
            var ends = world.Flights.Ends.ToArray();
            Assert.AreEqual((1, mode == RuleMode.Original), (ends.Length, ends[0].Strike == ProjectileStrikeKind.Target), $"{mode}");
            if (mode == RuleMode.Original) Assert.AreEqual(target, ends[0].Struck);
            CollectionAssert.AreEqual(mode == RuleMode.Original ? new[] { $"damage {target} {attacker}", $"sound {target}" } : [], world.Live.Asked, "ARC-UI-5858: an NPC's hit sounds as the hero's");
            Assert.AreEqual((0, 0, thrown ? 1 : 0), (world.Host.Count, world.Session.QueryShotsInFlight().Count, world.Flights.ThrownLandings.Count));
        }
    }
}
