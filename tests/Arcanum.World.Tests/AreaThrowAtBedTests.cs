using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Flown = Arcanum.World.Tests.CreatedCritterFlight5631Tests.World;

namespace Arcanum.World.Tests;

/// <summary>
/// The hero's throw pressed on a bed (ARC-COMBAT-6470, ledger R6465-8): an occupied one names its sleeper, who is rolled for as any sleeping critter and leaves the bed when the item strikes; an empty one is an object. Invented NPCs and an invented bed.
/// </summary>
[TestClass]
public sealed class AreaThrowAtBedTests
{
    // The seat moves a sleeper one tile off the bed's own (SWB15).
    internal static readonly CellCoord BedCell = new(57, 15), Lies = new(58, 16);
    private static readonly SessionItemKind Kind = new(SessionItemType.Weapon, 10073, 7013, 10073);
    private static readonly AreaObjectRecord Bed = new(new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, 5, 500L, new string('f', 64), 100), 0, 3, 9999, "p", "p", "r", "s", AreaScope.Core, null,
        BedCell.X, BedCell.Y, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], [], true, true, true);

    private static readonly EquipmentItem Knife = new()
    {
        Kind = EquipmentItemKind.Weapon, HitPoints = 1000, MaxHitPoints = 1000,
        Weapon = new EquipmentWeapon { Skill = CombatSkill.Throwing, Range = 15, Damage = DamageRanges.None with { Normal = new(2, 2) }, SpeedFactor = 15 },
    };

    internal sealed class Night : IDisposable
    {
        public readonly Flown World;
        public readonly AreaBedOccupancy Beds = new();
        public string Npc => World.Fixture.A;
        public bool Asleep => (World.Session.QueryObjectFlags(Npc).CritterSet & 0x1000) != 0;
        public int HitPoints => World.Session.QueryLife(World.Fixture.Combat.Target(World.Session, Npc)!.Build.Combat!.Target).View!.Status.HitPoints;

        public Night(bool occupied)
        {
            World = new Flown(AreaAiHostRebindTests.Open(standpointA: (BedCell.X, BedCell.Y), heroEdit: hero => hero with { Kit = [new SessionHeroKitItem(Kind) { Weight = new(150) }] }));
            var f = World.Fixture;
            World.Cells[f.A] = Lies;
            World.Live.Things = [Bed];
            World.Live.Stands = AreaAiHostRebindTests.HeroCell;
            World.Live.KitMove = [new(Kind, false, [])];
            World.Live.KitWear = [new(Kind, [], false, Knife)];
            var scene = f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [new(f.A, f.RowA, Lies), new(f.B, f.RowB, new(50, 50))]) with { Beds = new AreaAiBeds(Beds, () => [(Bed.Key, BedCell)]) };
            World.Live.Ai = f.Build(scene);
            if (!occupied) return;
            Assert.IsTrue(Beds.Seat(Bed.Key, f.A));
            Assert.AreEqual(GameSessionFailure.None, World.Session.WriteObjectFlag(World.Session.Version, f.A, SessionObjectFlagField.Critter, 0x1000, true, false).Failure);
            Assert.AreEqual(GameSessionFailure.None, World.Session.WriteObjectFlag(World.Session.Version, f.A, SessionObjectFlagField.Object, 0x100, true, false).Failure);
        }

        public AreaHeroThrowOutcome Throw(CellCoord tile, AreaObjectKey? pressed)
        {
            var ask = new AreaHeroThrow("kit:1", tile, Pressed: pressed);
            var thrown = World.Flights.ThrowHeroItem(ask);
            Assert.AreEqual((AreaHeroThrowRefusal.None, GameSessionFailure.None), (thrown.Refusal, thrown.Result?.Failure ?? GameSessionFailure.None));
            World.Flights.LaunchHeroThrow(ask, thrown, 0x10000, true, null);
            World.Flights.ResolveHeroThrow(ask, thrown, null);
            return thrown;
        }

        public void Dispose() => World.Dispose();
    }

    // The first throw with the wanted result: each attempt spends one more roll before it.
    internal static (Night Night, AreaHeroThrowOutcome Thrown) Until(bool hit)
    {
        string? last = null;
        for (var attempt = 0; attempt < 300; attempt++)
        {
            var night = new Night(occupied: true);
            for (var spent = 0; spent < attempt; spent++) night.World.Session.Roll("test.spend", 1, 100);
            var (tile, pressed) = night.World.Flights.ThrowPress(BedCell, Bed.Key);
            var thrown = night.Throw(tile, pressed);
            if (thrown.Hit == hit && thrown.Result!.Attack!.Resolution!.Outcome is AttackOutcome.Hit or AttackOutcome.Miss) return (night, thrown);
            last = $"{thrown.Result!.Attack!.Resolution!.Outcome} {thrown.Result.Attack.Resolution.Difficulty}";
            night.Dispose();
        }
        throw new AssertFailedException($"no throw with hit={hit} within the bounded run: {last}");
    }

    [TestMethod]
    public void A_press_on_an_occupied_bed_names_the_sleeper_and_its_tile_and_leaves_it_in_bed()
    {
        using var night = new Night(occupied: true);

        Assert.AreEqual((Lies, night.World.Fixture.RowA.Key), night.World.Flights.ThrowPress(BedCell, Bed.Key));

        Assert.AreEqual(night.Npc, night.Beds.Occupant(Bed.Key));
        Assert.AreEqual(night.Npc, night.World.Flights.PressedSleeper(Bed.Key)?.Entity, "a combat press on the bed attacks the sleeper");
        Assert.IsNull(night.World.Flights.PressedSleeper(night.World.Fixture.RowB.Key), "any other object is itself");
        Assert.AreEqual((BedCell, (AreaObjectKey?)null), night.World.Flights.ThrowPress(BedCell, null), "a press on the tile names nobody");
    }

    [TestMethod]
    public void The_throw_rolls_as_at_a_sleeping_critter_without_the_beds_modifier()
    {
        var (night, thrown) = Until(hit: true);
        using var _ = night;
        Assert.AreEqual(night.Npc, thrown.AimedEntity);
        var difficulty = thrown.Result!.Attack!.Resolution!.Difficulty!;
        Assert.AreEqual((0, -50), (difficulty.Invocation, difficulty.Awareness));
    }

    [TestMethod]
    public void The_sleeper_leaves_the_bed_when_the_item_strikes_and_not_at_the_throw()
    {
        var (night, _) = Until(hit: true);
        using var __ = night;
        var before = night.HitPoints;
        Assert.AreEqual((night.Npc, true), (night.Beds.Occupant(Bed.Key), night.Asleep), "in the air");

        night.World.Fly();

        Assert.AreEqual((null, false), (night.Beds.Occupant(Bed.Key), night.Asleep), night.World.Live.Ai!.TraceOf(night.Npc)?.Route);
        Assert.AreEqual((ProjectileStrikeKind.Target, night.Npc), (night.World.Flights.Ends.Single().Strike, night.World.Flights.Ends.Single().Struck));
        Assert.IsTrue(night.HitPoints < before, "and is hurt");
        Assert.IsNotNull(night.World.Live.Ai.TraceOf(night.Npc)?.Event, "the attack event is told at the strike");
    }

    [TestMethod]
    public void A_miss_leaves_the_sleeper_in_bed()
    {
        var (night, _) = Until(hit: false);
        using var __ = night;
        night.World.Fly();
        Assert.IsFalse(night.World.Flights.Ends.Any(e => e.Struck is not null), "nobody was struck on the way");
        Assert.AreEqual((night.Npc, true, (string?)null), (night.Beds.Occupant(Bed.Key), night.Asleep, night.World.Live.Ai!.TraceOf(night.Npc)?.Event));
    }

    [TestMethod]
    public void A_sleeper_that_got_up_during_the_flight_is_told_of_the_attack_all_the_same()
    {
        var (night, _) = Until(hit: true);
        using var __ = night;
        Assert.IsTrue(night.Beds.Unseat(Bed.Key, night.Npc));
        foreach (var (field, bit) in new[] { (SessionObjectFlagField.Critter, 0x1000), (SessionObjectFlagField.Object, 0x100) })
            Assert.AreEqual(GameSessionFailure.None, night.World.Session.WriteObjectFlag(night.World.Session.Version, night.Npc, field, bit, false, false).Failure);
        Assert.IsNull(night.World.Live.Ai!.TraceOf(night.Npc)?.Event, "not at the throw");

        night.World.Fly();

        Assert.IsNotNull(night.World.Live.Ai.TraceOf(night.Npc)?.Event);
    }

    [TestMethod]
    public void An_empty_bed_stays_the_pressed_object()
    {
        using var night = new Night(occupied: false);
        Assert.AreEqual((BedCell, Bed.Key), night.World.Flights.ThrowPress(BedCell, Bed.Key));
        Assert.IsNull(night.World.Flights.PressedSleeper(Bed.Key));
    }

    [TestMethod]
    public void A_companion_asleep_in_the_bed_is_refused_as_any_companion()
    {
        using var night = new Night(occupied: true);
        night.World.Party.Add(night.Npc);
        var (tile, pressed) = night.World.Flights.ThrowPress(BedCell, Bed.Key);
        Assert.AreEqual(AreaHeroThrowRefusal.Companion, night.World.Flights.ThrowStartRefusal("kit:1", tile, pressed));
    }
}
