using System.Reflection;
using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// Which attack event (0x4A9650, sent by 0x4B3170) the hero's whole hit step raises: for the occupant of a bed (SC16), and for an aimed object or bed when a ranged weapon without a missile is stopped by a critter or a wall on
/// the line (EX15, R5766-9). The hit step traces its own line over an invented sector and the AI host answers the event; invented rows, no original data.
/// </summary>
[TestClass]
public sealed class AreaHeroBlowEventTests
{
    private const string Aimed = "oid:aimed";
    private static readonly CellCoord Hero = AreaAiHostRebindTests.HeroCell, Between = new(Hero.X + 2, Hero.Y), Far = new(Hero.X + 4, Hero.Y), Beside = new(Hero.X + 1, Hero.Y), Aside = new(Hero.X, Hero.Y + 3);

    public enum Stopper { Critter, Wall }

    // The host program of a blow with nothing to show; no weapon has a missile here (ShotFlight answers null).
    public class BlowLive : DispatchProxy
    {
        internal AreaAiHost? Ai;
        internal AreaCombatHost? Combat;
        internal AreaLineOfFire? Line;
        /// <summary>The line of fire where it changes; null: <see cref="Line"/>.</summary>
        internal Func<AreaLineOfFire?>? Lines;
        internal Dictionary<AreaObjectKey, CellCoord> Cells = [];
        internal Func<AreaObjectKey, AreaCombatTarget?> Critter = _ => null;
        internal readonly List<string> Stopped = [];
        /// <summary>The flights and the missile of a weapon that flies, and how it is thrown (null: it is no thrown weapon).</summary>
        internal AreaProjectileFlights? Flights;
        internal SessionThrow? Throw;
        internal AttackOutcome? Outcome;
        internal SessionAttackResult? Struck;

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            switch (method!.Name)
            {
                case "get_AiBuilt": return Ai;
                case "get_Flights": return Flights;
                case nameof(IHeroStrikeLive.ShotFlight) when Flights is not null: return (1, 10);
                case nameof(IHeroStrikeLive.HeroThrow): return Throw;
                case nameof(IHeroStrikeLive.ShotPending): Struck = (SessionAttackResult)args![0]!; Outcome = Struck.Resolution?.Outcome; return null;
                case nameof(IHeroStrikeLive.CritterStruck): Struck = args!.OfType<SessionAttackResult>().Single(); return null;
                case "get_Combat": return Combat;
                case nameof(IHeroStrikeLive.HeroLineOfFire): return Lines is null ? Line : Lines();
                case nameof(IHeroStrikeLive.TargetOf): return Critter((AreaObjectKey)args![0]!);
                case nameof(IHeroStrikeLive.NpcCell): return Cells[((AreaObjectRecord)args![0]!).Key];
                case nameof(IHeroStrikeLive.CellLight): return AttackRules.MaxLightLevel;
                case nameof(IHeroStrikeLive.TakingDamageGoesOn): return true;
                case nameof(IHeroStrikeLive.LineStruck): Stopped.Add((string)args![0]!); return null;
                default: return method.ReturnType is { IsValueType: true } type && type != typeof(void) ? Activator.CreateInstance(type) : null;
            }
        }
    }

    private static AreaObjectRecord Row(int type, char id, CellCoord cell, long art = 0) =>
        new(new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, id, id * 100L, new string(id, 64), 100), 0, type, 9999, "p", "p", "r", "s", AreaScope.Core, null,
            cell.X, cell.Y, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], [AreaAiHostRebindTests.Field(0, art), AreaAiHostRebindTests.Field(18, 0), AreaAiHostRebindTests.Field(19, 0)], true, true, true);

    private sealed class Scene : IDisposable
    {
        public readonly AreaAiHostRebindTests.Fixture F;
        public readonly AreaBedOccupancy Beds = new();
        public readonly AreaAiHost Host;
        private readonly AreaObjectAttackTarget _thing;
        private readonly BlowLive _live;
        private readonly IHeroStrikeLive _ports;

        // The aimed scenery on its cell, NPC A on its own; NPC B follows the hero, or stands on the line as a stranger.
        public Scene(RuleMode mode, CellCoord aimedAt, CellCoord a, bool follower = true, Stopper? stopper = null, bool standpoint = false)
        {
            F = AreaAiHostRebindTests.Open(standpointA: standpoint ? (aimedAt.X, aimedAt.Y) : null);
            F.Session.SelectRules(mode);
            Assert.AreEqual(mode, F.Session.Rules.Mode);
            var row = Row(3, 'e', aimedAt);
            _thing = new(Aimed, row, DamageableObjectKind.Scenery, new SessionObjectTarget(new SessionMapId(1), Aimed,
                new SessionObjectBaseline { Kind = DamageableObjectKind.Scenery, Points = 100, Material = ObjectMaterial.Cloth, Cell = aimedAt }), null, null, null);
            if (follower) Assert.AreEqual(GameSessionDisposition.Changed, F.Session.ForceJoinParty(F.Session.Version, F.B).Disposition);
            var b = follower ? Aside : Between;
            var steps = AreaAiHostRebindTests.Sector(0, 0);
            var scene = F.Scene(0, steps, follower ? [new(F.A, F.RowA, a)] : [new(F.A, F.RowA, a), new(F.B, F.RowB, b)]) with
            {
                ObjectFacts = id => id == Aimed ? new AreaAiObjectFacts(3, aimedAt) : null,
                ObjectAttackTarget = id => id == Aimed ? _thing : null,
                Beds = new AreaAiBeds(Beds, () => [(row.Key, aimedAt)]),
            };
            if (follower)
                scene = scene with { Shared = scene.Shared with { Companions = () => [(F.B, F.RowB.Key, b)], Followers = new AreaAiRouteTests.Walks(new(F.B, F.RowB, b)) } };
            Host = F.Build(scene);

            _ports = DispatchProxy.Create<IHeroStrikeLive, BlowLive>();
            _live = (BlowLive)(object)_ports;
            _live.Ai = Host;
            _live.Combat = F.Combat;
            _live.Cells = new() { [row.Key] = aimedAt, [F.RowA.Key] = a, [F.RowB.Key] = b };
            _live.Critter = key => key == F.RowA.Key ? F.Combat.Target(F.Session, F.A) : key == F.RowB.Key ? F.Combat.Target(F.Session, F.B) : null;
            // A solid wall piece on the edge the line leaves its tile by (rotation 4).
            var wall = Row(0, 'f', Between, 4 << 11);
            _live.Cells[wall.Key] = Between;
            var standing = new Dictionary<CellCoord, AreaObjectRecord>();
            if (stopper == Stopper.Critter) standing[Between] = follower ? F.RowA : F.RowB;
            _live.Line = new AreaLineOfFire(steps, stopper == Stopper.Wall ? [row, wall] : [row], new HashSet<AreaObjectKey>(), standing, _ => false, _ => false, _ => null);
        }

        // A lies asleep in the bed with a sleeper's two flags (sleeping, not drawn).
        public void Seat()
        {
            Assert.IsTrue(Beds.Seat(_thing.Row.Key, F.A));
            Assert.AreEqual(GameSessionDisposition.Changed, F.Session.WriteObjectFlag(F.Session.Version, F.A, SessionObjectFlagField.Critter, 0x1000, true, false).Disposition);
            Assert.AreEqual(GameSessionDisposition.Changed, F.Session.WriteObjectFlag(F.Session.Version, F.A, SessionObjectFlagField.Object, 0x100, true, false).Disposition);
        }

        // A weapon on the ranged path; the ports give it no missile.
        public void WieldBow() { Wield(CombatSkill.Bow); Assert.IsTrue(AreaHeroBlows.RangedPath(F.Session.QueryHeroAttack())); }

        public void Wield(CombatSkill skill, int? ammunition = null)
        {
            var kind = new SessionItemKind(SessionItemType.Weapon, 6049, 7013, 7014);
            var item = F.Session.CreateItemForHero(F.Session.Version, kind, _ => SessionInsertVerdict.Accepted).Item!;
            var values = new EquipmentItem
            {
                Kind = EquipmentItemKind.Weapon, HitPoints = 1000, MaxHitPoints = 1000,
                Weapon = new EquipmentWeapon { Skill = skill, Range = 10, Damage = DamageRanges.None with { Normal = new(2, 2) }, SpeedFactor = 15, AmmoType = ammunition, AmmoConsumption = ammunition is null ? 0 : 1 },
            };
            Assert.AreEqual(GameSessionDisposition.Changed,
                F.Session.Equip(F.Session.Version, item, EquipmentSlot.Weapon, new SessionWearableItem(kind, [], false, values), (_, _) => true, _ => SessionInsertVerdict.Accepted).Disposition);
        }

        // The whole hit step on the aimed scenery; what stopped the line.
        public IReadOnlyList<string> Blow()
        {
            var goal = new AreaHeroAttackGoal(_thing, null);
            Assert.AreEqual(AreaHeroHitStep.Struck, AreaHeroBlows.Hit(_ports, F.Session, goal, Hero));
            Assert.AreEqual((1, false), (goal.Attacks, goal.Stop), "the session took the blow");
            return _live.Stopped;
        }

        // The whole hit step on NPC A, as a press on it starts it.
        public SessionAttackResult BlowAtA()
        {
            var target = F.Combat.Target(F.Session, F.A)!;
            Assert.AreEqual(AreaHeroHitStep.Struck, AreaHeroBlows.Hit(_ports, F.Session, new(target, target.Build.Combat!, null), Hero));
            return _live.Struck!;
        }

        public bool Asleep => (F.Session.QueryObjectFlags(F.A).CritterSet & 0x1000) != 0;

        // One blow at NPC A with a weapon that flies; whether the check decided a hit.
        public bool Shoot(bool thrown)
        {
            _live.Flights = new AreaProjectileFlights(_ports);
            _live.Throw = thrown ? new(15) { Target = Beside } : null;
            var target = F.Combat.Target(F.Session, F.A)!;
            AreaHeroBlows.Critter(_ports, F.Session, new(target, target.Build.Combat!, null), new(target, target.Build.Combat!, null), 1, new(0, false));
            var shot = F.Session.QueryShotsInFlight().Single();
            Assert.AreEqual(thrown, F.Session.QueryThrownShot(shot) is not null);
            return _live.Outcome is AttackOutcome.Hit or AttackOutcome.CriticalHit;
        }

        public AttackDifficulty LastDifficulty => _live.Struck!.Resolution!.Difficulty!;
        public (DangerState State, string? Focus) Follower => F.Session.QueryDanger(F.B) is var danger ? (danger.State, danger.Focus?.Entity) : default;
        public void Dispose() => F.Dispose();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_hit_that_flies_is_told_at_the_shot_for_an_arrow_and_only_at_the_strike_for_a_thrown_weapon(bool thrown)
    {
        for (var attempt = 0; attempt < 300; attempt++)
        {
            using var scene = new Scene(RuleMode.Steamwoven, Far, Beside);
            scene.Wield(thrown ? CombatSkill.Melee : CombatSkill.Bow);
            for (var spent = 0; spent < attempt; spent++) scene.F.Session.Roll("test.spend", 1, 100);
            if (!scene.Shoot(thrown)) continue;
            Assert.AreEqual(thrown, scene.Host.TraceOf(scene.F.A)?.Event is null);
            return;
        }
        Assert.Fail("no hit within the bounded run");
    }

    // A bed at one of the sleeper's standpoints is left at the attack event, before the check; in any other the sleeper stays and the check meets it asleep. Neither has the bed's -30.
    [TestMethod]
    [DataRow(RuleMode.Steamwoven, true)]
    [DataRow(RuleMode.Original, true)]
    [DataRow(RuleMode.Steamwoven, false)]
    [DataRow(RuleMode.Original, false)]
    public void A_melee_blow_at_a_sleeper_wakes_it_before_the_check(RuleMode mode, bool standpoint)
    {
        using var scene = new Scene(mode, Beside, Beside, standpoint: standpoint);
        scene.Seat();

        var difficulty = scene.BlowAtA().Resolution!.Difficulty!;

        Assert.AreEqual((0, !standpoint), (difficulty.Invocation, difficulty.Awareness == -50), $"awareness {difficulty.Awareness}");
        Assert.AreEqual((!standpoint, standpoint ? 0 : 1), (scene.Asleep, scene.Beds.Count));
    }

    [TestMethod]
    public void What_decides_the_backstab_is_kept_as_it_was_while_the_target_slept()
    {
        using var scene = new Scene(RuleMode.Steamwoven, Beside, Beside, standpoint: true);
        scene.Seat();

        var facts = scene.Host.WokenBeforeHeroCheck(scene.F.A, new(() => false, () => !scene.Asleep))!;

        Assert.IsFalse(scene.Asleep);
        Assert.IsFalse(facts.TargetPerceivesAttacker(), "asked before the event woke it");
    }

    // The event comes before the damage (0x4B3170): an idle victim has turned when the blow fells it, one that cannot turn lies as it stood.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_critter_felled_by_one_blow_lies_facing_the_hero_unless_it_was_busy(bool busy)
    {
        for (var attempt = 0; attempt < 300; attempt++)
        {
            using var scene = new Scene(RuleMode.Steamwoven, Far, Beside);
            var a = scene.F.A;
            scene.Host.Movers.Face(a, scene.F.RowA.Key, Beside, new(Beside.X + 1, Beside.Y));
            if (busy) scene.Host.Movers.Step(a, scene.F.RowA.Key, Beside, Beside, scene.Host.NowMs, 100_000, keepFacing: true);
            var away = scene.Host.FacingOf(a);
            var toward = AreaCombatHost.Facing(Beside, Hero);
            Assert.AreNotEqual(away, toward);
            var target = scene.F.Combat.Target(scene.F.Session, a)!.Build.Combat!.Target;
            var left = scene.F.Session.QueryLife(target).View!.Status.HitPoints;
            Assert.AreEqual(GameSessionDisposition.Changed, scene.F.Session.ApplyDamage(scene.F.Session.Version, target, new LifeDamage { HitPoints = left - 1 }).Disposition);
            for (var spent = 0; spent < attempt; spent++) scene.F.Session.Roll("test.spend", 1, 100);
            scene.Wield(CombatSkill.Melee);
            scene.BlowAtA();
            if (!scene.F.Session.QueryNpcDeadByLife(a)) continue;
            Assert.AreEqual(busy ? away : toward, scene.Host.FacingOf(a));
            return;
        }
        Assert.Fail("no killing blow within the bounded run");
    }

    [TestMethod]
    public void The_turn_to_the_hero_comes_after_what_decides_the_backstab()
    {
        using var scene = new Scene(RuleMode.Steamwoven, Far, Beside);
        var a = scene.F.A;
        scene.Host.Movers.Face(a, scene.F.RowA.Key, Beside, new(Beside.X + 1, Beside.Y));
        var toward = AreaCombatHost.Facing(Beside, Hero);

        var facts = scene.Host.WokenBeforeHeroCheck(a, new(() => scene.Host.FacingOf(a) == toward, () => scene.Host.FacingOf(a) == toward))!;

        Assert.AreEqual(toward, scene.Host.FacingOf(a));
        Assert.AreEqual((false, false), (facts.TargetFacesAttacker(), facts.TargetPerceivesAttacker()), "asked before the turn");
    }

    [TestMethod]
    public void A_shot_that_flies_meets_the_sleeper_asleep_in_the_check()
    {
        using var scene = new Scene(RuleMode.Steamwoven, Beside, Beside, standpoint: true);
        scene.Seat();
        scene.Wield(CombatSkill.Bow);
        scene.Shoot(thrown: false);
        Assert.AreEqual((0, -50), (scene.LastDifficulty.Invocation, scene.LastDifficulty.Awareness));
    }

    [TestMethod]
    public void A_blow_refused_for_want_of_ammunition_leaves_the_sleeper_asleep()
    {
        using var scene = new Scene(RuleMode.Steamwoven, Beside, Beside, standpoint: true);
        scene.Seat();
        scene.Wield(CombatSkill.Bow, ammunition: 0);
        Assert.AreEqual(AttackRefusal.OutOfAmmunition, scene.BlowAtA().Resolution!.Refusal);
        Assert.AreEqual((true, 1), (scene.Asleep, scene.Beds.Count));
    }

    [TestMethod]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void A_blow_on_an_occupied_bed_raises_the_deliberate_event_for_the_occupant(RuleMode mode)
    {
        using var scene = new Scene(mode, Beside, Beside);
        scene.Seat();

        Assert.AreEqual(0, scene.Blow().Count);

        Assert.AreEqual(0, scene.Beds.Count, "the occupant was pulled out");
        Assert.AreEqual(nameof(AttackEventStop.None), scene.Host.TraceOf(scene.F.A)?.Event, "the occupant's event ran to its end");
        Assert.AreEqual(SessionCombatant.Hero, scene.F.Session.QueryDanger(scene.F.A).HitBy);
        Assert.IsNull(scene.Host.TraceOf(Aimed)?.Event, "the bed is no victim");
        Assert.AreEqual((DangerState.CombatFocus, scene.F.A), scene.Follower, "told without the accidental bit: " + scene.Host.TraceOf(scene.F.B)?.Event);
    }

    [TestMethod]
    [DataRow(RuleMode.Steamwoven, Stopper.Critter)]
    [DataRow(RuleMode.Steamwoven, Stopper.Wall)]
    [DataRow(RuleMode.Original, Stopper.Critter)]
    [DataRow(RuleMode.Original, Stopper.Wall)]
    public void A_ranged_blow_without_a_missile_stopped_on_its_way_to_an_object_tells_of_the_object_in_Original_only(RuleMode mode, Stopper stopper)
    {
        using var scene = new Scene(mode, Far, stopper == Stopper.Critter ? Between : new(2, 2), stopper: stopper);
        scene.WieldBow();

        var stopped = scene.Blow();

        Assert.AreEqual(1, stopped.Count);
        Assert.AreEqual(stopper == Stopper.Critter, stopped[0] == scene.F.A, stopped[0]);
        Assert.AreEqual(mode == RuleMode.Original ? (DangerState.CombatFocus, Aimed) : (DangerState.None, null), scene.Follower, scene.Host.TraceOf(scene.F.B)?.Event);
        Assert.AreEqual(mode == RuleMode.Original, scene.Host.TraceOf(Aimed)?.Event is not null, "the aimed object's own event");
        if (stopper == Stopper.Critter)
            Assert.AreEqual(mode == RuleMode.Original ? null : SessionCombatant.Hero, scene.F.Session.QueryDanger(scene.F.A).HitBy, "the critter that took the blow is told in Steamwoven only");
    }

    // The attack record names the pulled-out occupant in both target slots (SC16), so the aimed target of the event is the occupant and never the bed.
    [TestMethod]
    [DataRow(RuleMode.Steamwoven, Stopper.Critter)]
    [DataRow(RuleMode.Steamwoven, Stopper.Wall)]
    [DataRow(RuleMode.Original, Stopper.Critter)]
    [DataRow(RuleMode.Original, Stopper.Wall)]
    public void A_ranged_blow_stopped_on_its_way_to_an_occupied_bed_tells_the_occupant_in_Original_only(RuleMode mode, Stopper stopper)
    {
        using var scene = new Scene(mode, Far, Far, follower: false, stopper: stopper);
        scene.Seat();
        scene.WieldBow();

        Assert.AreEqual(1, scene.Blow().Count);

        Assert.AreEqual(0, scene.Beds.Count, "the occupant was pulled out");
        Assert.IsNull(scene.Host.TraceOf(Aimed)?.Event, "the bed is no victim");
        Assert.AreEqual(mode == RuleMode.Original ? SessionCombatant.Hero : null, scene.F.Session.QueryDanger(scene.F.A).HitBy, "the occupant");
        if (stopper == Stopper.Critter)
            Assert.AreEqual(mode == RuleMode.Original ? null : SessionCombatant.Hero, scene.F.Session.QueryDanger(scene.F.B).HitBy, "the critter on the line");
    }
}
