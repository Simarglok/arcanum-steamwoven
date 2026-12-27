using System.Reflection;
using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Flown = Arcanum.World.Tests.CreatedCritterFlight5631Tests.World;
using Origin = Arcanum.World.Tests.AreaHeroWornItemsTests.Origin;

namespace Arcanum.World.Tests;

/// <summary>
/// Ledger PF1, PF2 (0x4B39B0 reads field 127 of the weapon itself): the hero's shot with a bow it started with, took from the map or was given made flies and strikes on arrival; without a projectile art it strikes at
/// once. The blow, the flight and the strike are the game's own; synthetic rows on invented cells.
/// </summary>
[TestClass]
public sealed class AreaHeroShotOriginTests
{
    private const int Prototype = 6049, Art = 0x40000000;
    private static readonly CellCoord Spot = new(10, 20);
    private static readonly SessionItemKind Kind = new(SessionItemType.Weapon, Prototype, 7013, 7014);

    // The flight's host program with the ports of a blow; the wielded weapon's art is asked as the viewer and the quest kit ask it.
    public class BlowLive : CreatedCritterFlight5631Tests.FlightLive
    {
        internal SessionWearItem?[] Kit = [];
        internal SessionAttackResult? AtOnce, InFlight;

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            switch (method!.Name)
            {
                case "get_Flights": return World.Flights;
                case "get_KitDurability": return Kit;
                case "CellLight": return AttackRules.MaxLightLevel;
                case "get_Inventory": return World.Fixture.Inventory;
                case "ShotFlight": return AreaHeroBlows.ShotFlight((SessionHeroAttack?)args![0], AreaDefaultThrow.MissileArt(World.Session, null, World.Fixture.Inventory, Kit));
                case "ShotPending": InFlight = (SessionAttackResult?)args![0]; return null;
                case "CritterStruck": AtOnce = (SessionAttackResult?)args![1]; return null;
                default: return base.Invoke(method, args);
            }
        }
    }

    private sealed record Shot(Flown World, BlowLive Live, AreaCombatTarget Aimed, int Before) : IDisposable
    {
        public int HitPoints => World.Session.QueryLife(Aimed.Build.Combat!.Target).View!.Status.HitPoints;
        public void Dispose() => World.Dispose();
    }

    // The hero's blow with the bow at NPC A, six cells away, decided a plain hit.
    private static Shot Hit(Origin origin, int art)
    {
        for (var attempt = 0; attempt < 300; attempt++)
        {
            var shot = Shoot(origin, art, attempt);
            if ((shot.Live.InFlight ?? shot.Live.AtOnce)?.Resolution?.Outcome == AttackOutcome.Hit) return shot;
            shot.Dispose();
        }
        throw new AssertFailedException("no hit within the bounded run");
    }

    private static Shot Shoot(Origin origin, int art, int spentRolls)
    {
        var bow = AreaHeroWornItemsTests.WeaponRow(Prototype, Spot, 0, art);
        var lying = AreaUseScriptHost.EntityId(bow);
        var holder = AreaAiHostRebindTests.NpcWith(new(new('d', 64), 1, AreaSourceKind.Mobile, 1, 6, 600, new('d', 64), 100), new(1, 1), (1, 1));
        var open = AreaAiHostRebindTests.Open(heroEdit: hero => origin == Origin.Kit ? hero with { Kit = [new SessionHeroKitItem(Kind)] } : hero,
            extra: (new(AreaUseScriptHost.EntityId(holder), SessionHolderKind.Npc, false, false, [], []), new SessionSeedItem(lying, new(Kind, 1, 0, 0, null, []), Spot), holder, bow));
        var fields = CombatFieldReader.Read(bow).Fields;
        Assert.IsNotNull(fields, "the bow's row reads");
        var session = open.Session;
        var inventory = new AreaInventoryHost([open.Contents], prototypeFields: number => number == Prototype ? fields : null);
        var world = new Flown(new() { Session = session, Contents = open.Contents, Inventory = inventory, Combat = new AreaCombatHost(inventory, session: () => session), RowA = open.RowA, RowB = open.RowB });
        var item = origin switch
        {
            Origin.Kit => "kit:1",
            Origin.Made => session.CreateItemForHero(session.Version, Kind, _ => SessionInsertVerdict.Accepted).Item!,
            _ => lying,
        };
        if (origin == Origin.Taken) Assert.AreEqual(GameSessionDisposition.Changed, session.PickUpItem(session.Version, item, _ => SessionInsertVerdict.Accepted).Disposition);
        var values = new EquipmentItem
        {
            Kind = EquipmentItemKind.Weapon, HitPoints = 1000, MaxHitPoints = 1000,
            Weapon = new EquipmentWeapon { Skill = CombatSkill.Bow, Range = 10, Damage = DamageRanges.None with { Normal = new(2, 2) }, SpeedFactor = 15 },
        };
        Assert.AreEqual(GameSessionDisposition.Changed,
            session.Equip(session.Version, item, EquipmentSlot.Weapon, new SessionWearableItem(Kind, [], false, values), (_, _) => true, _ => SessionInsertVerdict.Accepted).Disposition);

        var ports = DispatchProxy.Create<IHeroStrikeLive, BlowLive>();
        var live = (BlowLive)(object)ports;
        live.World = world;
        live.Kit = [SessionWearItem.FromCombatFields("kit:1", fields!)];
        world.Cells[world.Fixture.A] = Spot;
        var npc = world.Fixture.Combat.Target(session, world.Fixture.A)!;
        var aimed = npc with { Row = npc.Row with { WorldX = Spot.X, WorldY = Spot.Y } };
        for (var spent = 0; spent < spentRolls; spent++) session.Roll("test.spend", 1, 100);
        var shot = new Shot(world, live, aimed, session.QueryLife(aimed.Build.Combat!.Target).View!.Status.HitPoints);
        Assert.AreEqual(AreaHeroHitStep.Struck, AreaHeroBlows.Hit(ports, session, new AreaHeroAttackGoal(aimed, aimed.Build.Combat!, null), CreatedCritterFlight5631Tests.To));
        return shot;
    }

    [TestMethod]
    [DataRow(Origin.Kit)]
    [DataRow(Origin.Taken)]
    [DataRow(Origin.Made)]
    public void A_shot_flies_and_strikes_on_arrival_whatever_the_bow_came_from(Origin origin)
    {
        using var shot = Hit(origin, Art);
        Assert.IsNull(shot.Live.AtOnce, "nothing is struck at the shot");
        Assert.AreEqual((1, shot.Before), (shot.World.Host.Count, shot.HitPoints), "the arrow is in the air and hurt nobody yet");
        Assert.IsNotNull(shot.World.Host.Projectiles[0].Art, "the arrow has a picture");
        shot.World.Fly();
        Assert.AreEqual((ProjectileStrikeKind.Target, shot.Aimed.Entity), (shot.World.Flights.Ends.Single().Strike, shot.World.Flights.Ends.Single().Struck));
        Assert.IsTrue(shot.HitPoints < shot.Before, "the arrival hurts");
        Assert.AreEqual((0, 0), (shot.World.Host.Count, shot.World.Session.QueryShotsInFlight().Count));
    }

    [TestMethod]
    [DataRow(Origin.Kit)]
    [DataRow(Origin.Taken)]
    [DataRow(Origin.Made)]
    public void A_weapon_without_a_projectile_art_strikes_at_once(Origin origin)
    {
        using var shot = Hit(origin, CombatWeaponFields.NoMissileArt);
        Assert.IsNull(shot.Live.InFlight);
        Assert.AreEqual((0, 0), (shot.World.Host.Count, shot.World.Session.QueryShotsInFlight().Count));
        Assert.IsTrue(shot.HitPoints < shot.Before, "the shot hurts at the action frame");
    }

    [TestMethod]
    [DataRow(Origin.Taken)]
    [DataRow(Origin.Made)]
    public void A_bow_put_away_while_its_arrow_flies_still_strikes_with_its_own_damage(Origin origin)
    {
        using var shot = Hit(origin, Art);
        var session = shot.World.Session;
        Assert.AreEqual(GameSessionDisposition.Changed, session.Unequip(session.Version, EquipmentSlot.Weapon, _ => SessionInsertVerdict.Accepted).Disposition);
        shot.World.Fly();
        Assert.AreEqual(ProjectileStrikeKind.Target, shot.World.Flights.Ends.Single().Strike);
        Assert.IsTrue(shot.HitPoints < shot.Before);
        Assert.AreEqual(0, session.QueryShotsInFlight().Count);
    }
}
