using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ScrPoint = Arcanum.Scripting.Scr.ScrPoint;
using Shot = Arcanum.Presentation.Tests.QuestScenarioHeroShotRealDataTests;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-DEV-4777 scenarios (<c>DAT_ROOT</c>, the game folder; viewer rules slice S3): the "default throws" and game-cursor throws of the windowed smoke stage <c>ranged</c> (ARC-COMBAT-017, ARC-COMBAT-018,
/// ARC-COMBAT-2524, ARC-COMBAT-2735, ARC-COMBAT-3862, ARC-COMBAT-3981, ARC-DEV-140, ARC-UI-063, ARC-COMBAT-2425, ARC-COMBAT-2435), headless. The decisions are the viewer's own
/// (<see cref="AreaDefaultThrow"/>, <see cref="AreaProjectileFlights"/>, <see cref="AreaHeroAttackBack"/>); as in the smoke the wielded kit weapon is lent a throwing dagger's values (melee, "default throws",
/// the installed 6072's weight 15). What stays windowed: the inventory lift, the cursor art, the weapon's swing effect and the drawn item.
/// </summary>
[TestClass]
public sealed class QuestScenarioDefaultThrowRealDataTests
{
    private const int DaggerWeight = 15;
    private const int LocationTrigger = 0x800000; // the grenade's attacks-a-location item trigger
    private const int MaxThrows = 40;

    private sealed record Thrown(Shot.Scene Scene, string Entity, SessionItemKind Kind, EquipmentItem Lent)
    {
        public QuestWorld World => Scene.World;
        public GameSessionOwner Session => Scene.World.Session;
        public AreaObjectRecord Row => Scene.Target.Row;
    }

    // The scene of the shot scenarios (3..6 cells from a living NPC with a clear shot) in combat mode, the wielded kit weapon with its values changed as the smoke lends them.
    private static Thrown? Open(Func<EquipmentWeapon, EquipmentWeapon>? change, bool spells = false)
    {
        if (Shot.Open(spells, lendBow: false) is not { } scene) return null;
        var session = scene.World.Session;
        var worn = session.QueryEquipment().Worn.Single(w => w.Slot == EquipmentSlot.Weapon);
        var kit = session.QueryHeroKit().Single(k => k.Entity == worn.Entity);
        var lent = change is null ? worn.Item : worn.Item with { Weapon = change(worn.Item.Weapon!) };
        Assert.AreNotEqual(GameSessionDisposition.Rejected, session.Unequip(session.Version, EquipmentSlot.Weapon, _ => SessionInsertVerdict.Accepted).Disposition);
        var thrown = new Thrown(scene, worn.Entity!, kit.Kind, lent);
        Wield(thrown);
        session.SetCombatMode(session.Version, SessionCombatant.Hero, true, SessionCombatModeContext.RealTime);
        Ready(thrown);
        return thrown;
    }

    private static Thrown? OpenDagger(bool spells = false)
    {
        var thrown = Open(weapon => weapon with { Skill = CombatSkill.Melee, Range = Shot.BowRange, MagicRange = 0, AmmoType = null, AmmoConsumption = 0 }, spells);
        if (thrown is not null) { thrown.World.LentThrowWeight = DaggerWeight; thrown.World.LentMissileArt = Shot.MissileArt; }
        return thrown;
    }

    private static void Wield(Thrown thrown) =>
        Assert.AreEqual(GameSessionDisposition.Changed, thrown.Session.Equip(thrown.Session.Version, thrown.Entity, EquipmentSlot.Weapon, new(thrown.Kind, [], false, thrown.Lent), (_, _) => true,
            _ => SessionInsertVerdict.Accepted, null, thrown.World.HeroPorts.ItemTriggers()).Disposition, "the weapon is wielded");

    private static void PickUpAndWield(Thrown thrown)
    {
        Assert.AreEqual(GameSessionDisposition.Changed, thrown.Session.PickUpItem(thrown.Session.Version, thrown.Entity, _ => SessionInsertVerdict.Accepted).Disposition, "the thrown weapon is picked up");
        Wield(thrown);
    }

    private static void Ready(Thrown thrown)
    {
        Shot.Heal(thrown.Scene);
        thrown.World.CancelAttack();
        Shot.Stand(thrown.Scene, thrown.Scene.Hero);
    }

    private static bool Wields(Thrown thrown) => thrown.Session.QueryEquipment().Worn.Any(w => w.Slot == EquipmentSlot.Weapon);

    // The throw goal plays to its action frame, then the session's answer; a critical miss stuns the hero, so the stun run is cut for the next throw.
    private static AreaHeroThrowOutcome Await(Thrown thrown, int before)
    {
        var world = thrown.World;
        for (var frames = 0; frames < 4000 && world.HeroThrows.Count == before; frames++) world.Frames(1);
        Assert.AreEqual(before + 1, world.HeroThrows.Count, "the throw goal threw");
        var outcome = world.HeroThrows[^1];
        Assert.AreEqual(AreaHeroThrowRefusal.None, outcome.Refusal);
        Assert.AreEqual(GameSessionFailure.None, outcome.Result!.Failure);
        world.Actions.Runs.LoseAll("TEST_STUN_CUT");
        return outcome;
    }

    private static void AssertNothingStarted(Thrown thrown, string why)
    {
        var world = thrown.World;
        Assert.IsNull(world.HeroAttack, why);
        Assert.IsTrue(world.Actions.Runs is { ThrowRun: null, AttackRun: null }, why);
        Assert.IsNull(world.CursorItem, why);
        Assert.IsTrue(Wields(thrown), why);
    }

    // The thrown item landed: it lies where the flight ended, drawn again (not in flight) and without decay; the end asked no hit or miss script (the thrown-item host's).
    private static (ProjectileStrikeKind Strike, CellCoord Tile) Landed(Thrown thrown, int unlaunched)
    {
        var (world, session) = (thrown.World, thrown.Session);
        for (var frames = 0; frames < 1500 && world.ProjectilesInFlight > 0; frames++) world.Frames(1);
        Assert.AreEqual(0, world.ProjectilesInFlight, "the flight ended");
        var landing = world.Flights.ThrownLandings.Single();
        Assert.AreNotEqual(GameSessionDisposition.Rejected, landing.Disposition);
        Assert.AreEqual(landing.Tile, session.QueryPlacedItems().Single(p => p.Entity == thrown.Entity).Cell, "it lies where the projectile ended");
        Assert.IsFalse(session.QueryItemInFlight(thrown.Entity));
        Assert.AreEqual(0, session.QueryShotsInFlight().Count);
        Assert.IsTrue(session.QueryItemDecays().All(d => d.Entity != thrown.Entity), "without decay");
        var end = world.Flights.Ends.Single();
        var expected = unlaunched == world.Flights.Unlaunched && end.Strike is ProjectileStrikeKind.RangeEnd or ProjectileStrikeKind.DestinationEnd ? 1 : 0;
        Assert.AreEqual(expected, world.Flights.ShotEndScripts.Count, $"the end points of a {end.Strike} end");
        foreach (var asked in world.Flights.ShotEndScripts)
        {
            Assert.AreEqual((SessionEventKinds.PlayerEntity, thrown.Entity, true), (asked.Attacker, asked.Weapon, asked.Thrown));
            Assert.AreEqual(end.Strike == ProjectileStrikeKind.DestinationEnd, asked.Destination);
            Assert.IsFalse(asked.Points.Any(point => point is ScrPoint.Hit or ScrPoint.Miss), "the hit and miss scripts are the thrown item's host's");
        }
        return (end.Strike, landing.Tile);
    }

    private static void Clear(QuestWorld world)
    {
        world.Flights.Ends.Clear(); world.Flights.ThrownLandings.Clear(); world.Flights.ShotEndItemEvents.Clear(); world.Flights.ShotEndScripts.Clear();
    }

    // ARC-COMBAT-3862 (ATB5), ARC-COMBAT-3981: the response and the click of a default-throw weapon whose throw does not start (a weight past the throw's limit, so no item answers the query) start no attack;
    // with the dagger's weight the response starts the throw goal, which shows the call reaches the starter. ARC-COMBAT-2735: the same for the Alt click on an object, which then throws at its tile.
    [TestMethod, TestCategory("RealData")]
    public void A_default_throw_that_does_not_start_leads_to_no_attack()
    {
        if (OpenDagger() is not { } thrown) return;
        var (world, session) = (thrown.World, thrown.Session);
        world.LentThrowWeight = ThrowRules.MaxWeight + 1;
        world.HeroAttacksBack(thrown.Scene.Target.Entity);
        AssertNothingStarted(thrown, "the response");
        Assert.IsNull(world.AttackCritter(thrown.Scene.Target), "the click makes no attack goal");
        AssertNothingStarted(thrown, "the click");

        world.LentThrowWeight = DaggerWeight;
        world.HeroAttacksBack(thrown.Scene.Target.Entity);
        Assert.IsNull(world.HeroAttack);
        Assert.IsNotNull(world.Actions.Runs.ThrowRun, "the response with the dagger starts the throw goal");
        world.Actions.Runs.LoseAll("TEST_ATTACK_BACK_CUT");
        world.Frames(1);
        Assert.IsNull(world.CursorItem, "the cursor is empty when the goal ends");

        var hero = thrown.Scene.Hero;
        var targets = world.ObjectTargetsNow()!;
        var row = world.Area.Snapshot.Objects.Where(row => row.Scope == AreaScope.Core && row.Type is 1 or 2 or 3 && row.WorldX is not null && row.WorldY is not null
                && targets.Target(session, row.Key, trapped => world.Use.IsTrap(trapped) == true) is { Refusal: null, Kind: DamageableObjectKind.Portal or DamageableObjectKind.Container or DamageableObjectKind.Scenery }
                && Shot.At(row) != hero && Math.Max(Math.Abs(Shot.At(row).X - hero.X), Math.Abs(Shot.At(row).Y - hero.Y)) is >= 2 and <= Shot.BowRange)
            .OrderBy(row => Math.Max(Math.Abs(row.WorldX!.Value - hero.X), Math.Abs(row.WorldY!.Value - hero.Y))).ThenBy(row => row.Key.Offset).FirstOrDefault();
        Assert.IsNotNull(row, "an attackable object within the throw's reach");
        Ready(thrown);
        world.LentThrowWeight = ThrowRules.MaxWeight + 1;
        Assert.AreEqual(AreaHeroObjectClickKind.DefaultThrow, world.AttackClick(row.Key).Kind);
        AssertNothingStarted(thrown, "the object click");

        world.LentThrowWeight = DaggerWeight;
        var before = world.HeroThrows.Count;
        Clear(world);
        var unlaunched = world.Flights.Unlaunched;
        Assert.AreEqual(AreaHeroObjectClickKind.DefaultThrow, world.AttackClick(row.Key).Kind);
        Assert.IsNull(world.HeroAttack, "no attack goal and no object strike");
        var outcome = Await(thrown, before);
        Assert.IsNotNull(outcome.Result!.Attack, "the click on the object threw the item at its tile");
        Assert.IsFalse(Wields(thrown), "the dagger left the hand");
        Landed(thrown, unlaunched);
        PickUpAndWield(thrown);
    }

    // ARC-COMBAT-2524 (RH2, TW1, TW10, TW11), ARC-COMBAT-018, ARC-DEV-140 (B14, PF10, GT63): the click on the critter throws the dagger at its tile (a throw at a location), it leaves the hand, lies hidden on
    // the hero's cell while it flies and lands where the flight ends; a hit strikes nothing, a miss scatters; the item's attacks-a-location spell fires and starts at the landing tile.
    [TestMethod, TestCategory("RealData")]
    public void The_click_throws_the_dagger_at_the_targets_tile()
    {
        if (OpenDagger(spells: true) is not { } thrown) return;
        var (world, session) = (thrown.World, thrown.Session);
        var spell = Enumerable.Range(0, world.SpellRecords.Length).Where(n => (world.SpellRecords[n]?.Data.ItemTriggers & LocationTrigger) != 0).Select(n => (int?)n).FirstOrDefault();
        Assert.IsNotNull(spell, "an installed spell carries the attacks-a-location trigger");
        world.LentItemSpells[thrown.Entity] = new(thrown.Entity, SessionSpellCaster.Hero, 14, [spell.Value, 10000, 10000, 10000, 10000], -1, 0);
        var hit = false; var missed = false; var hidden = false; var events = 0;
        for (var throws = 0; throws < MaxThrows && !(hit && missed && events > 0); throws++)
        {
            Ready(thrown);
            Clear(world);
            var unlaunched = world.Flights.Unlaunched;
            var before = world.HeroThrows.Count;
            var aimedAt = world.HeroPorts.NpcCell(thrown.Row); // the critter's tile at the click (an NPC the reactions walk)
            Assert.IsNull(world.AttackCritter(thrown.Scene.Target), "no attack goal");
            Assert.IsNotNull(world.Actions.Runs.ThrowRun, "the click starts the throw goal");
            var result = Await(thrown, before).Result!;
            var heroCell = world.HeroCell;
            Assert.IsNotNull(result.Attack?.Resolution?.Difficulty);
            Assert.IsFalse(Wields(thrown), "the dagger left the hand at the shot");
            // ARC-COMBAT-018, ARC-COMBAT-3481: a miss may scatter onto the hero's own cell, and a flight may end at once.
            if (world.ProjectilesInFlight == 1)
            {
                Assert.AreEqual(thrown.Entity, session.QueryThrownShot(result.Shots.Single())?.Item);
                Assert.IsTrue(session.QueryItemInFlight(thrown.Entity));
                Assert.AreEqual(heroCell, session.QueryPlacedItems().Single(p => p.Entity == thrown.Entity).Cell, "it lies on the hero's cell while it flies");
                hidden = true;
            }
            var (strike, tile) = Landed(thrown, unlaunched);
            // A throw whose flight goal ended before its first tick ends through the end node, which fires no item event.
            if (strike != ProjectileStrikeKind.None && unlaunched == world.Flights.Unlaunched)
            {
                var fired = world.Flights.ShotEndItemEvents.Single();
                Assert.AreEqual((thrown.Entity, tile), (fired.Item, fired.Tile));
                Assert.IsTrue(fired.Spells.Contains(spell.Value) && fired.Started >= 1, "the item's attacks-a-location spell started at the landing tile");
                events++;
            }
            if (result.Attack!.Resolution!.Outcome is AttackOutcome.Hit or AttackOutcome.CriticalHit)
            {
                Assert.AreEqual((ProjectileStrikeKind.DestinationEnd, aimedAt), (strike, tile), "a hit lands on the target's tile, striking nothing");
                hit = true;
            }
            else
            {
                Assert.IsNotNull(result.Destination, "a miss scatters");
                Assert.IsTrue(strike != ProjectileStrikeKind.DestinationEnd || tile == result.Destination, $"a miss lands on its scattered tile ({strike} {tile})");
                missed = true;
            }
            PickUpAndWield(thrown);
        }
        Assert.IsTrue(hidden && events > 0, "a throw was seen in flight and ended with the item's spell");
        Assert.IsTrue(missed, "a miss was seen"); // the pre-made heroes barely train throwing: a hit is not required
    }

    // ARC-UI-063, ARC-COMBAT-2425 (TT6, TW11), ARC-COMBAT-2435: the kit weapon with its own values thrown from the game cursor: three presses on the critter (the object is the goal's target) and one on its tile,
    // a throw at a location (a hit lands on the tile striking nothing); the flight takes the weapon's projectile-speed steps.
    [TestMethod, TestCategory("RealData")]
    public void A_throw_from_the_cursor_names_the_pressed_critter_or_only_its_tile()
    {
        if (Open(null, spells: true) is not { } thrown) return; // the spells load the weapon list the flight pace is read from
        var (world, session) = (thrown.World, thrown.Session);
        world.LentMissileArt = Shot.MissileArt;
        for (var attempt = 0; attempt < 4; attempt++)
        {
            var tilePress = attempt == 3;
            Ready(thrown);
            Clear(world);
            world.FlightPaces.Clear();
            var unlaunched = world.Flights.Unlaunched;
            var before = world.HeroThrows.Count;
            var aimedAt = world.HeroPorts.NpcCell(thrown.Row);
            Assert.AreEqual(thrown.Kind.Prototype, AreaProjectileFlights.ThrownWeaponPrototype(session, thrown.Entity), "the thrown item is a weapon object of its prototype");
            Assert.IsTrue(world.ThrowItem(thrown.Entity, aimedAt, pressed: tilePress ? null : thrown.Row.Key), "the press starts the throw goal");
            var outcome = Await(thrown, before);
            var result = outcome.Result!;
            Assert.AreEqual(GameSessionDisposition.Changed, result.Disposition);
            Assert.IsFalse(Wields(thrown), "the weapon left the slot at the throw");
            Assert.IsNull(world.CursorItem);
            // The pre-made hero's weapon has a list entry whose speed gives the default steps, so the prototype the launch is given is asserted on its own.
            var list = world.WeaponEyeCandy;
            Assert.IsNotNull(list, "the installed weapon list is read");
            var entry = WeaponHitEffectRules.Index(thrown.Kind.Prototype, WeaponHitEffectRules.Projectile);
            var steps = entry is { } index ? WeaponHitEffectRules.StepsPerTick(list.At(index).ProjectileSpeed) : ProjectileRules.DefaultStepsPerTick;
            Assert.AreEqual(steps, world.FlightPaces.Single(), "the flight takes the weapon's projectile-speed steps");
            var (_, tile) = Landed(thrown, unlaunched);
            if (tilePress)
            {
                Assert.IsNull(outcome.Aimed, "a press on the tile names no struck critter");
                Assert.IsTrue(result.AtLocation && result.Attack?.Resolution is not null, "it is rolled as a location throw");
                if (result.Attack!.Resolution!.Outcome is AttackOutcome.Hit or AttackOutcome.CriticalHit)
                    Assert.AreEqual((aimedAt, (string?)null), (tile, world.Flights.Ends.Single().Struck), "a hit lands on the tile, striking nothing");
            }
            else Assert.AreEqual(thrown.Scene.Target.Entity, outcome.Aimed?.Entity, "the press on the critter names it");
            PickUpAndWield(thrown);
        }
    }
}
