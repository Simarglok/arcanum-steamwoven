using Arcanum.Data.Combat;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Session.Tests;

// ARC-RENDER-1794 (ledger ER5, OH2): the blood eye candy of a hit. The cast host's damage effect (0x433020) asks the animation list's entry that HitGoreRules picks (a HitGore log entry the viewer plays), for a weapon's attack end
// (0x4B6930: kind 1 + the largest positive slot, none for a critical hit), a spell's Damage component and a trap's damage. An invented map of the hero and one victim NPC whose flags the tests set.
[TestClass]
public sealed class SessionHitGoreTests
{
    private const string Victim = "oid:victim";

    private sealed class Map(int objectFlags, int spellFlags, int critterFlags, int critterFlags2, CombatFields? victim = null) : ISpellCastMap
    {
        public SpellTargetObject? Object(string id) => id switch
        {
            SessionSpellCaster.Hero => new(id, SpellTargetObject.Pc, new(5, 5), HitPoints: 40),
            Victim => new(id, SpellTargetObject.Npc, new(8, 5), HitPoints: 40),
            _ => null,
        };
        public IReadOnlyList<SpellTargetObject> ObjectsInSquare(SpellLocation centre, int radius, int typeMask) => [];
        public IReadOnlyList<SpellTargetObject> ObjectsAt(SpellLocation tile, int typeMask) => [];
        public bool TileBlocked(SpellLocation tile) => false;
        public bool PathExists(SpellTargetObject source, SpellLocation tile) => true;
        public int SectorKind(SpellLocation location) => 0;
        public int Direction(SpellLocation from, SpellLocation to) => 0;
        public IReadOnlyList<SpellTargetObject> Party(SpellTargetObject source) => [];
        public SpellLineOfFire LineOfFire(SpellObjectFacts parent, SpellLocation tile) => new(0, null);
        public SpellCastCritter? Critter(string entity) => entity is Victim or SessionSpellCaster.Hero
            ? new(SessionCritterCombat.From(entity, entity == Victim && victim is not null ? victim : AttackStateTests.Npc(AttackStateTests.Stats())).Combat!, 0, objectFlags, spellFlags, critterFlags, critterFlags2) : null;
        public CombatWeapon WieldedWeapon(string entity) => CombatWeapon.Unarmed();
        public IReadOnlyList<SpellAcidItem> WornItems(string entity) => [];
        public (Combatant Combatant, AttackTargetKind Kind)? ObjectCombat(string id) => null;
        public bool DamageObject(string id, AttackDamage damage) => false;
    }

    private sealed class Events : ISessionEventWorld
    {
        public Func<string, LifeFacts?> Facts { get; set; } = _ => null;
        public LifeFacts? CritterFacts(SessionMapId map, string entity) => Facts(entity);
    }

    private static (GameSessionOwner Owner, SessionSpellCaster Caster) Setup(int objectFlags = 0, int spellFlags = 0, int critterFlags = 0, int critterFlags2 = 0, bool filter = false)
    {
        var owner = HeroStateTests.CreateWith(HeroStateTests.HalfElf());
        var caster = new SessionSpellCaster(owner, _ => null, new Map(objectFlags, spellFlags, critterFlags, critterFlags2), new Events()) { ViolenceFilter = () => filter };
        return (owner, caster);
    }

    private static AttackDamage Damage(int hitPoints, DamageByType final) =>
        new(DamageRecipient.Target, final, final, hitPoints, 0, 0, DamageMultiplier.None, false, CriticalHitEffects.None, CriticalMissEffects.None, false, DamagePrevention.None);

    private static int[] Asked(SessionSpellCaster caster, string victim = Victim) => caster.Log.Where(e => e.Kind == SpellCastEventKind.HitGore && e.Object == victim)
        .Select(e => EyeCandyEntryRef.ListOf(e.Value) == EyeCandyList.Anim ? EyeCandyEntryRef.IndexOf(e.Value) : -1).ToArray();

    [TestMethod]
    public void A_weapon_hit_asks_the_blood_of_its_largest_damage_type_and_the_damage_tier()
    {
        var (owner, caster) = Setup();
        using var _ = owner;
        caster.AttackEnd(Victim, Damage(3, new(3, 0, 0, 0, 0)), false);
        caster.AttackEnd(Victim, Damage(8, new(8, 0, 0, 0, 0)), false);
        caster.AttackEnd(Victim, Damage(12, new(12, 0, 0, 0, 0)), false);
        caster.AttackEnd(Victim, Damage(20, new(20, 0, 0, 0, 0)), false);
        // Normal blood (index 0) up to 5 and the tiers 8, 9 and 10 above; another type starts at its own number and keeps it whatever the damage; a tie keeps the normal one, which takes the tier again.
        caster.AttackEnd(Victim, Damage(20, new(2, 20, 0, 0, 0)), false);
        caster.AttackEnd(Victim, Damage(20, new(2, 3, 5, 0, 0)), false);
        caster.AttackEnd(Victim, Damage(20, new(2, 3, 5, 9, 0)), false);
        caster.AttackEnd(Victim, Damage(20, new(4, 4, 0, 0, 0)), false);
        // ARC-MAGIC-5736 (PF17): a corpse takes no damage, so its blood is the smallest.
        caster.AttackEnd(Victim, Damage(20, new(20, 0, 0, 0, 0)), false, corpse: true);
        CollectionAssert.AreEqual(new[] { 0, 8, 9, 10, 1, 2, 3, 10, 0 }, Asked(caster).ToArray());
        Assert.IsTrue(caster.Log.Where(e => e.Kind == SpellCastEventKind.HitGore).All(e => e.Detail == HitGoreRules.PlayLimit && e.Run == -1), "the add's limit of 3 and no run");
    }

    [TestMethod]
    public void A_critical_hit_and_a_hit_with_no_positive_slot_run_the_hit_effect_without_blood()
    {
        var (owner, caster) = Setup();
        using var _ = owner;
        // The packet's critical flag makes the kind 6 but skips the slot loop, so the test of the largest slot sends the hit straight to the hit effect (0x4B69BA): index 5 is never asked for.
        caster.AttackEnd(Victim, Damage(30, new(30, 0, 0, 0, 0)), true);
        caster.AttackEnd(Victim, Damage(0, DamageByType.Zero), false);
        caster.AttackEnd(Victim, null, false);
        Assert.AreEqual(0, Asked(caster).Length);
    }

    [TestMethod]
    public void The_violence_filter_makes_the_clean_effect_whatever_the_damage_and_the_flags_pick_the_others()
    {
        foreach (var damage in new[] { 3, 8, 20 })
        {
            var (o, c) = Setup(filter: true);
            using var _ = o;
            c.AttackEnd(Victim, Damage(damage, new(damage, 0, 0, 0, 0)), false);
            CollectionAssert.AreEqual(new[] { HitGoreRules.CleanIndex }, Asked(c).ToArray(), $"damage {damage}");
        }
        var (undead, u) = Setup(critterFlags: (int)BloodPoolRules.UndeadFlag);
        using var _u = undead;
        u.AttackEnd(Victim, Damage(20, new(20, 0, 0, 0, 0)), false);
        var (stoned, s) = Setup(spellFlags: unchecked((int)HitGoreRules.StonedSpellFlag));
        using var _s = stoned;
        s.AttackEnd(Victim, Damage(20, new(20, 0, 0, 0, 0)), false);
        CollectionAssert.AreEqual(new[] { HitGoreRules.UndeadIndex }, Asked(u).ToArray(), "critter flag 0x4");
        CollectionAssert.AreEqual(new[] { HitGoreRules.CleanIndex }, Asked(s).ToArray(), "a stoned critter");
    }

    [TestMethod]
    public void A_critter_that_forbids_blood_or_is_destroyed_or_off_gets_neither_the_blood_nor_the_hit_effect()
    {
        foreach (var (objectFlags, flags2) in new[] { (0, SessionSpellCaster.NoDamageEffectCritterFlag2), (SpellTargetObject.Destroyed, 0), (SpellTargetObject.Off, 0) })
        {
            var (o, c) = Setup(objectFlags: objectFlags, critterFlags2: flags2);
            using var _ = o;
            c.AttackEnd(Victim, Damage(20, new(20, 0, 0, 0, 0)), false);
            Assert.AreEqual(0, Asked(c).Length, $"object flags {objectFlags}, critter flags 2 {flags2}");
        }
    }

    [TestMethod]
    public void A_spells_damage_and_a_traps_damage_ask_the_blood_too()
    {
        var (owner, caster) = Setup();
        using var _ = owner;
        caster.SpellDamageHit(Victim, Damage(12, new(12, 0, 0, 0, 0)));
        caster.TrapDamageHit(Victim, Damage(4, new(0, 0, 4, 0, 0)));
        caster.SpellDamageHit(Victim, Damage(0, DamageByType.Zero));
        // A native trap's attack end runs inside the damage step before the packet's hit-point field is written (0): its normal blood is index 0 whatever the damage, never a tier.
        caster.TrapDamageHit(Victim, Damage(12, new(12, 0, 0, 0, 0)));
        CollectionAssert.AreEqual(new[] { 9, 2, 0 }, Asked(caster).ToArray(), "a spell is kind 1 (tier 9 for 12), a trap's electrical slot kind 3, a spell that dealt nothing asks none, a trap's normal damage has no tier");
    }

    private static SessionEventPassResult PoisonPass(GameSessionOwner owner, SessionSpellCaster caster, int level)
    {
        Assert.AreEqual(GameSessionDisposition.Changed, owner.SetPoisonLevel(owner.Version, SessionLifeTarget.Hero, level).Disposition);
        owner.AdvanceGameTime(owner.QueryClockSnapshot().Token, SessionEventKinds.PoisonDamageDelayMs, ClockAdvanceReason.OrdinaryAdvance);
        return caster.ProcessEvents();
    }

    [TestMethod]
    public void A_poison_tick_that_hurt_the_hero_asks_the_poison_blood_whatever_the_violence_filter_says()
    {
        // ARC-RENDER-1991 (RH2, RH5): the poison event calls the damage effect with kind 2 after its damage step; kind 2 skips the filter and flag choice of kind 1 and the damage tier (index 1, the poison splotch).
        foreach (var filter in new[] { false, true })
        {
            var (owner, caster) = Setup(filter: filter);
            using var _ = owner;
            var pass = PoisonPass(owner, caster, 600);
            Assert.AreEqual(1, pass.Life.Count(f => f.Event.Kind == SessionEventKinds.HeroPoisonDamage), "one tick ran");
            Assert.AreEqual(3, pass.Life.Single(f => f.Event.Kind == SessionEventKinds.HeroPoisonDamage).Life.Outcome!.HitPointDamage, "level 600: 3 points");
            CollectionAssert.AreEqual(new[] { 1 }, Asked(caster, SessionSpellCaster.Hero).ToArray(), $"filter {filter}");
            Assert.AreEqual(HitGoreRules.PlayLimit, caster.Log.Single(e => e.Kind == SpellCastEventKind.HitGore).Detail);
        }
    }

    [TestMethod]
    public void A_poison_tick_asks_no_blood_for_a_destroyed_or_off_hero_or_one_that_forbids_it_and_none_before_it_is_due()
    {
        // The hero has no data flags, only the session's writes.
        foreach (var (field, mask) in new[] { (SessionObjectFlagField.Critter2, SessionSpellCaster.NoDamageEffectCritterFlag2), (SessionObjectFlagField.Object, SpellTargetObject.Destroyed), (SessionObjectFlagField.Object, SpellTargetObject.Off) })
        {
            var (o, c) = Setup();
            using var _ = o;
            Assert.AreEqual(GameSessionDisposition.Changed, o.WriteObjectFlag(o.Version, SessionSpellCaster.Hero, field, mask, true).Disposition);
            Assert.AreEqual(1, PoisonPass(o, c, 600).Life.Count, "the tick ran");
            Assert.AreEqual(0, Asked(c, SessionSpellCaster.Hero).Length, $"{field} {mask}");
        }
        var (owner, caster) = Setup();
        using var _o = owner;
        Assert.AreEqual(GameSessionDisposition.Changed, owner.SetPoisonLevel(owner.Version, SessionLifeTarget.Hero, 600).Disposition);
        owner.AdvanceGameTime(owner.QueryClockSnapshot().Token, SessionEventKinds.PoisonDamageDelayMs - 1, ClockAdvanceReason.OrdinaryAdvance);
        Assert.AreEqual(0, caster.ProcessEvents().Life.Count);
        Assert.AreEqual(0, Asked(caster, SessionSpellCaster.Hero).Length, "not due yet");
    }

    // ARC-RENDER-2009: the NPC path of the poison tick. The event's entity code names the victim (the hero's event has none); the NPC's life facts come from the host's world port, as a map host gives them.
    private static (GameSessionOwner Owner, SessionSpellCaster Caster) NpcSetup(CombatFields fields, bool vetoed = false)
    {
        var owner = HeroStateTests.CreateWith(HeroStateTests.HalfElf());
        var events = new Events();
        var caster = new SessionSpellCaster(owner, _ => null, new Map(0, 0, 0, 0, fields), events);
        events.Facts = entity => entity == Victim ? caster.LifeTarget(Victim)?.Facts : null;
        if (vetoed) owner.TakingDamageScript = _ => false;
        return (owner, caster);
    }

    private static SessionEventPassResult NpcPoisonPass(GameSessionOwner owner, SessionSpellCaster caster, int level, int damageFirst = 0)
    {
        var target = caster.LifeTarget(Victim)!;
        Assert.AreEqual(GameSessionDisposition.Changed, owner.SetPoisonLevel(owner.Version, target, level).Disposition);
        if (damageFirst < 0)
        {
            // Leave the victim exactly |damageFirst| hit points above death.
            var current = owner.QueryLife(target).View!.Status.HitPoints;
            Assert.AreEqual(GameSessionDisposition.Changed, owner.ApplyDamage(owner.Version, target, new LifeDamage { HitPoints = current + damageFirst }).Disposition);
        }
        owner.AdvanceGameTime(owner.QueryClockSnapshot().Token, SessionEventKinds.PoisonDamageDelayMs, ClockAdvanceReason.OrdinaryAdvance);
        return caster.ProcessEvents();
    }

    private static LifeFiringOf NpcTick(SessionEventPassResult pass) => new(pass.Life.Where(f => f.Event.Kind == SessionEventKinds.NpcPoisonDamage).ToArray());

    private sealed record LifeFiringOf(SessionLifeFiring[] Ticks)
    {
        public int Damage => Ticks.Length == 1 ? Ticks[0].Life.Outcome!.HitPointDamage : -1;
    }

    [TestMethod]
    public void A_poison_tick_that_hurt_an_npc_asks_the_poison_blood_of_the_event_entity()
    {
        var (owner, caster) = NpcSetup(AttackStateTests.Npc());
        using var _ = owner;
        var pass = NpcPoisonPass(owner, caster, 600);
        Assert.AreEqual(3, NpcTick(pass).Damage, "one NPC tick of 3 points");
        CollectionAssert.AreEqual(new[] { 1 }, Asked(caster).ToArray(), "the poison splotch on the victim");
        Assert.AreEqual(0, Asked(caster, SessionSpellCaster.Hero).Length, "not on the hero");
    }

    [TestMethod]
    public void A_poison_tick_that_dealt_no_damage_asks_no_blood_for_a_vetoed_resisted_invulnerable_or_stoned_victim()
    {
        // RH1: the packet's "damage dealt" flag is not set for a veto, an invulnerable victim or a stoned one; a tick resisted to 0 deals nothing either.
        var cases = new (string Name, CombatFields Fields, bool Veto)[]
        {
            ("vetoed", AttackStateTests.Npc(), true),
            ("invulnerable", AttackStateTests.Npc(objectFlags: 0x400000), false),
            ("stoned", AttackStateTests.Npc(spellFlags: 0x10000), false),
            ("resisted to 0", AttackStateTests.Npc(resistances: [100, 0, 0, 0, 0]), false),
        };
        foreach (var (name, fields, veto) in cases)
        {
            var (owner, caster) = NpcSetup(fields, veto);
            using var _ = owner;
            var pass = NpcPoisonPass(owner, caster, 600);
            Assert.AreEqual(0, NpcTick(pass).Damage, $"{name}: the tick ran and dealt 0");
            Assert.AreEqual(0, Asked(caster).Length, name);
        }
    }

    [TestMethod]
    public void A_lethal_poison_tick_still_asks_the_blood_for_the_hero_and_an_npc()
    {
        // RH7: the flag 0x200000 is set by the damage step before the death, so the killing tick asks kind 2 as any tick does.
        var (owner, caster) = NpcSetup(AttackStateTests.Npc());
        using var _ = owner;
        var pass = NpcPoisonPass(owner, caster, 600, damageFirst: -1);
        Assert.IsTrue(NpcTick(pass).Ticks[0].Life.Outcome!.Events.HasFlag(LifeEvents.Died), "the tick killed the NPC");
        CollectionAssert.AreEqual(new[] { 1 }, Asked(caster).ToArray());

        var (hero, heroCaster) = Setup();
        using var _h = hero;
        Assert.AreEqual(GameSessionDisposition.Changed, hero.SetPoisonLevel(hero.Version, SessionLifeTarget.Hero, 600).Disposition);
        var current = hero.QueryLife(SessionLifeTarget.Hero).View!.Status.HitPoints;
        Assert.AreEqual(GameSessionDisposition.Changed, hero.ApplyDamage(hero.Version, SessionLifeTarget.Hero, new LifeDamage { HitPoints = current - 1 }).Disposition);
        hero.AdvanceGameTime(hero.QueryClockSnapshot().Token, SessionEventKinds.PoisonDamageDelayMs, ClockAdvanceReason.OrdinaryAdvance);
        var heroPass = heroCaster.ProcessEvents();
        Assert.IsTrue(heroPass.Life.Single(f => f.Event.Kind == SessionEventKinds.HeroPoisonDamage).Life.Outcome!.Events.HasFlag(LifeEvents.Died), "the tick killed the hero");
        CollectionAssert.AreEqual(new[] { 1 }, Asked(heroCaster, SessionSpellCaster.Hero).ToArray());
    }

    // The tick's damage step waits for the floaters once, whatever it dealt; a step stopped before its floaters (veto, invulnerable, dead) leaves none. (0x4B1170 → 0x4B4390, ledger CH12, R5915-1; ARC-UI-5915.)
    [TestMethod]
    public void A_poison_tick_queues_its_number_once_for_the_hero_and_an_npc()
    {
        var (owner, caster) = Setup();
        using var _ = owner;
        var asked = new List<string>();
        caster.DamageStepApplied = step => asked.Add(step.Victim);
        PoisonPass(owner, caster, 600);
        var hero = caster.TakeDamageSteps().Single();
        Assert.AreEqual((SessionSpellCaster.Hero, 3, 0, 0, null, false), (hero.Victim, hero.Damage.HitPointDamage, hero.Damage.FatigueDamage, hero.Damage.PoisonDamage, hero.Attacker, hero.FromScript));
        CollectionAssert.AreEqual(new[] { SessionSpellCaster.Hero }, asked, "the step's own callback (the near-death line 0x4AEAB0)");
        Assert.IsEmpty(caster.ProcessEvents().Life);
        Assert.IsEmpty(caster.TakeDamageSteps(), "no tick, no number");

        var cases = new (string Name, CombatFields Fields, bool Veto, int? Printed)[]
        {
            ("hurt", AttackStateTests.Npc(), false, 3),
            ("stoned", AttackStateTests.Npc(spellFlags: 0x10000), false, 0),
            ("resisted to 0", AttackStateTests.Npc(resistances: [100, 0, 0, 0, 0]), false, 0),
            ("vetoed", AttackStateTests.Npc(), true, null),
            ("invulnerable", AttackStateTests.Npc(objectFlags: 0x400000), false, null),
        };
        foreach (var (name, fields, veto, printed) in cases)
        {
            var (o, c) = NpcSetup(fields, veto);
            using var _o = o;
            NpcPoisonPass(o, c, 600);
            var steps = c.TakeDamageSteps();
            Assert.AreEqual(printed, steps.SingleOrDefault()?.Damage.HitPointDamage, name);
            Assert.IsTrue(steps.All(s => s.Victim == Victim), name);
        }
    }

    [TestMethod]
    public void A_lethal_poison_tick_queues_its_number_with_the_death_and_a_dead_victims_tick_none()
    {
        var (owner, caster) = NpcSetup(AttackStateTests.Npc());
        using var _ = owner;
        NpcPoisonPass(owner, caster, 600, damageFirst: -1);
        var step = caster.TakeDamageSteps().Single();
        Assert.AreEqual((3, true), (step.Damage.HitPointDamage, step.Life.Events.HasFlag(LifeEvents.Died)), "the packet's 3, not the hit point that was left");
        owner.AdvanceGameTime(owner.QueryClockSnapshot().Token, SessionEventKinds.PoisonDamageDelayMs, ClockAdvanceReason.OrdinaryAdvance);
        Assert.IsTrue(NpcTick(caster.ProcessEvents()).Ticks[0].Life.Outcome!.Events.HasFlag(LifeEvents.AlreadyDead));
        Assert.IsEmpty(caster.TakeDamageSteps());
    }
}
