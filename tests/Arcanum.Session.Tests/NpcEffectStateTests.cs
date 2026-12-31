using Arcanum.Data.Characters;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Clock;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

/// <summary>ARC-DEV-348 (E1-d, magic plan P1, schema 85): the effect list of an NPC and the generic spell flags it carries. Effect numbers and changes are invented; the default
/// life facts give 30 hit points and 30 fatigue (ledger EF1, EF2, EF3, EF5, EF10).</summary>
[TestClass]
public sealed class NpcEffectStateTests
{
    private const string Wolf = "oid:wolf", Bear = "oid:bear";

    private static EffectChange Special(int attribute, int value, EffectChangeOperator op = EffectChangeOperator.Add) => new(EffectAttributeKind.Special, attribute, op, value);

    // Maximum hit points +10 and maximum fatigue −50 %.
    private static readonly SessionEffectDefinition Hardy = new(122, [Special(0, 10), Special(1, -50, EffectChangeOperator.Percent)]);
    // Maximum hit points −5.
    private static readonly SessionEffectDefinition Weak = new(125, [Special(0, -5)]);
    // Only a stat (strength +2): no maximum of its own changes, but the strength moves the hit-point maximum by 4 (ARC-WORLD-1144).
    private static readonly SessionEffectDefinition Strong = new(120, [new(EffectAttributeKind.Stat, 0, EffectChangeOperator.Add, 2)]);

    private static SessionLifeTarget Target(string entity = Wolf, LifeState loaded = default, params SessionEffect[] stored) =>
        SessionLifeTarget.Critter(entity, new LifeFacts(), loaded, stored);

    private static void Ok(SessionEffectResult result, int entries)
    {
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, entries), (result.Disposition, result.Failure, result.Entries));
    }

    private static void Refused(SessionEffectResult result, GameSessionFailure failure) =>
        Assert.AreEqual((GameSessionDisposition.Rejected, failure), (result.Disposition, result.Failure));

    private static LifeStatus Status(GameSessionOwner owner, SessionLifeTarget target)
    {
        var life = owner.QueryLife(target);
        Assert.AreEqual(GameSessionFailure.None, life.Failure);
        return life.View!.Status;
    }

    /// <summary>ARC-RES-127 (EF11): the original's list has no bound, so an NPC takes the 80 entries one spell component adds (record 214), and the first entry of the number comes off (EF2).</summary>
    [TestMethod]
    public void An_npc_takes_eighty_entries_of_one_number_and_gives_one_back()
    {
        using var owner = Create();
        var wolf = Target();
        Ok(owner.AddNpcEffect(owner.Version, wolf, Strong, EffectCause.Spell, 80), 80);
        Assert.AreEqual(80, owner.QueryNpcEffects(wolf)!.Entries.Count);
        Ok(owner.RemoveNpcEffect(owner.Version, wolf, Strong.Number), 1);
        Assert.AreEqual(79, owner.QueryNpcEffects(wolf)!.Entries.Count);
    }

    [TestMethod]
    public void An_add_keeps_the_current_values_by_moving_the_damage_by_the_change_of_the_maxima()
    {
        using var owner = Create();
        var wolf = Target();
        var start = owner.QueryNpcEffects(wolf)!;
        Assert.AreEqual((Wolf, 0, 0, false), (start.Entity, start.Entries.Count, start.Definitions.Count, start.Recorded));
        Ok(owner.AddNpcEffect(owner.Version, wolf, Hardy, EffectCause.Spell), 1);
        var status = Status(owner, wolf);
        // Hit points: the maximum rises by 10 and so does the damage (the current value stays). Fatigue: the maximum halves and the damage, already 0, stays at 0 (the clamp).
        Assert.AreEqual((40, 30, 15, 15), (status.MaxHitPoints, status.HitPoints, status.MaxFatigue, status.Fatigue));
        var view = owner.QueryNpcEffects(wolf)!;
        Assert.IsTrue(view.Recorded);
        CollectionAssert.AreEqual(new[] { new SessionEffect(122, EffectCause.Spell) }, view.Entries.ToArray());
        Assert.AreEqual(1, view.Count(122));
        Assert.AreEqual(0, view.Count(120));
        // The stored record holds the damage the add moved.
        Assert.AreEqual(10, owner.QueryLifeRecord(Wolf)!.Value.State.HitPointDamage);
        // Another NPC and the hero's list are not touched.
        Assert.IsNull(owner.QueryHeroEffects());
        Assert.IsFalse(owner.QueryNpcEffects(Target(Bear))!.Recorded);
    }

    [TestMethod]
    public void A_removal_takes_the_first_entry_of_the_number_whatever_its_cause_and_moves_the_damage_back()
    {
        using var owner = Create();
        var wolf = Target();
        Ok(owner.AddNpcEffect(owner.Version, wolf, Hardy, EffectCause.Spell), 1);
        Ok(owner.AddNpcEffect(owner.Version, wolf, Weak, EffectCause.Item, 2), 2);
        Ok(owner.AddNpcEffect(owner.Version, wolf, Hardy, EffectCause.Item), 1);
        CollectionAssert.AreEqual(new[] { new SessionEffect(122, EffectCause.Spell), new(125, EffectCause.Item), new(125, EffectCause.Item), new(122, EffectCause.Item) },
            owner.QueryNpcEffects(wolf)!.Entries.ToArray());
        Assert.AreEqual(40, Status(owner, wolf).MaxHitPoints, "+10 −5 −5 +10");
        Assert.AreEqual(30, Status(owner, wolf).HitPoints, "the current value never moved");
        // The first entry of 122 is the spell's.
        Ok(owner.RemoveNpcEffect(owner.Version, wolf, 122), 1);
        CollectionAssert.AreEqual(new[] { new SessionEffect(125, EffectCause.Item), new(125, EffectCause.Item), new(122, EffectCause.Item) }, owner.QueryNpcEffects(wolf)!.Entries.ToArray());
        Assert.AreEqual(30, Status(owner, wolf).MaxHitPoints);
        Assert.AreEqual(30, Status(owner, wolf).HitPoints);
        // By cause: the first one, then all.
        Ok(owner.RemoveNpcEffectsCausedBy(owner.Version, wolf, EffectCause.Item), 1);
        Assert.AreEqual(2, owner.QueryNpcEffects(wolf)!.Entries.Count);
        Ok(owner.RemoveNpcEffectsCausedBy(owner.Version, wolf, EffectCause.Item, all: true), 2);
        Assert.AreEqual(0, owner.QueryNpcEffects(wolf)!.Entries.Count);
        Assert.IsTrue(owner.QueryNpcEffects(wolf)!.Recorded, "an empty list is still the session's");
        Assert.AreEqual(0, owner.QueryNpcEffects(wolf)!.Definitions.Count, "rules of numbers no longer in use are dropped");
        Assert.AreEqual((30, 30), (Status(owner, wolf).MaxHitPoints, Status(owner, wolf).HitPoints));
        // Nothing matches: no change, no revision.
        var revision = owner.Version.Revision;
        var none = owner.RemoveAllNpcEffects(owner.Version, wolf, 122);
        Assert.AreEqual((GameSessionDisposition.NoChange, GameSessionFailure.None), (none.Disposition, none.Failure));
        Assert.AreEqual(revision, owner.Version.Revision);
        Ok(owner.AddNpcEffect(owner.Version, wolf, Hardy, EffectCause.Spell, 3), 3);
        Ok(owner.RemoveAllNpcEffects(owner.Version, wolf, 122), 3);
    }

    [TestMethod]
    public void A_maximum_pushed_to_nothing_leaves_the_critter_at_no_fatigue_and_no_faint_runs_EF10()
    {
        using var owner = Create();
        var wolf = Target(loaded: new(0, 20, 0, LifeConditions.None, 0));
        // Fatigue −99 % of 30: the maximum 0 (30 × 1 / 100 = 0); the damage 20 − 30 clamps at 0 → no fatigue left, nothing else happens.
        var drained = new SessionEffectDefinition(130, [Special(1, -100, EffectChangeOperator.Percent)]);
        Ok(owner.AddNpcEffect(owner.Version, wolf, drained, EffectCause.Spell), 1);
        var status = Status(owner, wolf);
        Assert.AreEqual((0, 0), (status.MaxFatigue, status.Fatigue));
        Assert.IsFalse(status.IsDead);
    }

    [TestMethod]
    public void A_removal_that_hits_the_rest_of_the_list_never_refuses_and_a_refusal_changes_nothing()
    {
        using var owner = Create();
        var wolf = Target();
        Refused(owner.AddNpcEffect(owner.Version, wolf, Hardy, EffectCause.Spell, 0), GameSessionFailure.InvalidEffect);
        Refused(owner.AddNpcEffect(owner.Version, wolf, Hardy, (EffectCause)99), GameSessionFailure.InvalidEffect);
        Refused(owner.AddNpcEffect(owner.Version, wolf, new(400, []), EffectCause.Spell), GameSessionFailure.InvalidEffect);
        Refused(owner.AddNpcEffect(new(owner.Identity, owner.Version.Revision + 1), wolf, Hardy, EffectCause.Spell), GameSessionFailure.StaleVersion);
        Refused(owner.AddNpcEffect(owner.Version, SessionLifeTarget.Hero, Hardy, EffectCause.Spell), GameSessionFailure.InvalidLifeTarget);
        Refused(owner.AddNpcEffect(owner.Version, Target("static:5"), Hardy, EffectCause.Spell), GameSessionFailure.InvalidLifeTarget);
        Refused(owner.AddNpcEffect(owner.Version, Target(), Hardy, EffectCause.Spell, SessionNpcEffectLimits.MaxEntries + 1), GameSessionFailure.EffectCapacityExceeded);
        Ok(owner.AddNpcEffect(owner.Version, wolf, Hardy, EffectCause.Spell), 1);
        // A number in use with other changes.
        Refused(owner.AddNpcEffect(owner.Version, wolf, new(122, [Special(0, 11)]), EffectCause.Spell), GameSessionFailure.EffectMismatch);
        Assert.AreEqual(1, owner.QueryNpcEffects(wolf)!.Entries.Count);
        // A target with facts or a loaded state the life rules refuse.
        Refused(owner.AddNpcEffect(owner.Version, SessionLifeTarget.Critter(Wolf, new LifeFacts { Level = -4 }, default), Weak, EffectCause.Spell), GameSessionFailure.InvalidLifeFacts);
        Refused(owner.AddNpcEffect(owner.Version, SessionLifeTarget.Critter(Wolf, new LifeFacts(), new(-1, 0, 0, LifeConditions.None, 0)), Weak, EffectCause.Spell), GameSessionFailure.InvalidLifeState);
        // A change that would push the maxima past the life rules' bound.
        var huge = new SessionEffectDefinition(131, [Special(0, 999_999, EffectChangeOperator.Add)]);
        Refused(owner.AddNpcEffect(owner.Version, wolf, huge, EffectCause.Spell), GameSessionFailure.InvalidEffect);
        // The list is capped.
        Ok(owner.AddNpcEffect(owner.Version, wolf, Strong, EffectCause.Spell, SessionNpcEffectLimits.MaxEntries - 1), SessionNpcEffectLimits.MaxEntries - 1);
        Refused(owner.AddNpcEffect(owner.Version, wolf, Strong, EffectCause.Spell), GameSessionFailure.EffectCapacityExceeded);
    }

    [TestMethod]
    public void The_list_the_map_data_stores_is_the_start_and_the_sessions_list_wins_once_it_changes()
    {
        using var owner = Create();
        owner.NpcEffectRules = number => number == 122 ? Hardy : null;
        var wolf = Target(stored: [new(122, EffectCause.Item), new(77, EffectCause.Race)]);
        var loaded = owner.QueryNpcEffects(wolf)!;
        Assert.IsFalse(loaded.Recorded);
        Assert.AreEqual(2, loaded.Entries.Count);
        CollectionAssert.AreEqual(new[] { 77, 122 }, loaded.Definitions.Select(d => d.Number).ToArray());
        Assert.IsTrue(Hardy.SameAs(loaded.Definitions.Single(d => d.Number == 122)));
        Assert.AreEqual(0, loaded.Definitions.Single(d => d.Number == 77).Changes.Length, "a number the host has no rule for has no changes");
        // Removing a loaded entry (whatever its cause) adopts the list: the maxima it gave are in the facts from then on, so the removal moves the damage back.
        Ok(owner.RemoveNpcEffect(owner.Version, wolf, 122), 1);
        // The NPC had the maxima 40 and 15 with no damage, so it had 40 and 15 points; the removal moves the damage by the change of each maximum (hit points −10 clamp at 0, fatigue +15):
        // 30 hit points, 15 fatigue left of 30.
        var status = Status(owner, wolf);
        Assert.AreEqual((30, 30, 30, 15), (status.MaxHitPoints, status.HitPoints, status.MaxFatigue, status.Fatigue));
        CollectionAssert.AreEqual(new[] { new SessionEffect(77, EffectCause.Race) }, owner.QueryNpcEffects(wolf)!.Entries.ToArray());
        // Another read of the same loaded list no longer matters: the session's wins.
        Assert.IsTrue(owner.QueryNpcEffects(wolf)!.Recorded);
        // A loaded list the session does not admit: an undefined cause or a number past the tables.
        Refused(owner.AddNpcEffect(owner.Version, Target(Bear, stored: [new(5, (EffectCause)99)]), Weak, EffectCause.Spell), GameSessionFailure.InvalidEffect);
        Refused(owner.AddNpcEffect(owner.Version, Target(Bear, stored: [new(400, EffectCause.Item)]), Weak, EffectCause.Spell), GameSessionFailure.InvalidEffect);
        // A number the host had no rule for takes the rule of an add (it was an unknown placeholder).
        var plain = Target("oid:fox", stored: [new(120, EffectCause.Item)]);
        Ok(owner.AddNpcEffect(owner.Version, plain, Strong, EffectCause.Spell), 1);
        Assert.AreEqual(2, owner.QueryNpcEffects(plain)!.Entries.Count);
        Assert.IsTrue(Strong.SameAs(owner.QueryNpcEffects(plain)!.Definitions.Single()));
    }

    /// <summary>ARC-WORLD-5360 (exe 0x43D5A0 over 0x4B0490, ledger GS5: the list is the object's, no cause filter): a stored effect counts in the maxima from the start, once, and keeps its changes when a session effect joins the list.</summary>
    [TestMethod]
    public void A_stored_effect_counts_from_the_start_and_keeps_its_changes_after_a_session_effect_is_added()
    {
        using var owner = Create();
        var race = new SessionEffectDefinition(71, [new(EffectAttributeKind.Stat, 0, EffectChangeOperator.Add, 4), Special(0, 3)]);
        var wolf = Target(stored: [new(race.Number, EffectCause.Race)]);
        Assert.AreEqual(30, Status(owner, wolf).MaxHitPoints, "no rules: a stored number has no changes");
        owner.NpcEffectRules = number => number == race.Number ? race : null;
        // Strength +4 gives 8 hit points, the effect's own change 3.
        Assert.AreEqual((41, 41), (Status(owner, wolf).MaxHitPoints, Status(owner, wolf).HitPoints));
        Assert.AreEqual((41, 41), (Status(owner, wolf).MaxHitPoints, Status(owner, wolf).HitPoints), "the kept answer is the same");
        Ok(owner.AddNpcEffect(owner.Version, wolf, Weak, EffectCause.Item), 1);
        Assert.AreEqual((36, 36), (Status(owner, wolf).MaxHitPoints, Status(owner, wolf).HitPoints), "the add moves the maximum by its own -5 only: the stored effect neither goes nor counts twice");
        Assert.IsTrue(race.SameAs(owner.QueryNpcEffects(wolf)!.Definitions.Single(d => d.Number == race.Number)));
        Ok(owner.RemoveNpcEffect(owner.Version, wolf, Weak.Number), 1);
        Assert.AreEqual(41, Status(owner, wolf).MaxHitPoints);
    }

    /// <summary>ARC-WORLD-5360: the round's facts carry the stored list, so the action gate and the skip test read the same life as <see cref="GameSessionOwner.QueryLife"/>.</summary>
    [TestMethod]
    public void The_action_gate_reads_the_stored_effects_of_an_npc()
    {
        using var owner = Create();
        var frail = new SessionEffectDefinition(83, [Special(0, -20)]);
        var hurt = new LifeState(15, 0, 0, LifeConditions.None, 0);
        SessionCombatantFacts Facts(params SessionEffect[] stored) => new() { Speed = 10, Life = new LifeFacts(), Loaded = hurt, LoadedEffects = stored };
        owner.NpcEffectRules = number => number == frail.Number ? frail : null;
        Assert.AreEqual(SessionCombatGate.Allowed, owner.QueryCombatActionGate(SessionCombatant.Critter(Wolf), 1, Facts()));
        Assert.AreEqual(SessionCombatGate.Inactive, owner.QueryCombatActionGate(SessionCombatant.Critter(Wolf), 1, Facts(new SessionEffect(frail.Number, EffectCause.Background))));
        Assert.IsTrue(Status(owner, Target(loaded: hurt, stored: [new(frail.Number, EffectCause.Background)])).IsDead);
    }

    private sealed class StoredWorld(params SessionEffect[] stored) : ISessionEventWorld
    {
        public LifeFacts? CritterFacts(SessionMapId map, string entity) => new LifeFacts();
        public IReadOnlyList<SessionEffect> CritterStoredEffects(SessionMapId map, string entity) => stored;
    }

    /// <summary>ARC-WORLD-5360: the poison and resting timers read an NPC's life under the list its data stores as they do under the same list the session holds: damage near or past the bare maximum neither kills it nor stops its ticks.</summary>
    [TestMethod]
    [DataRow(27)] // the 13 ticks pass the bare maximum (28 at this poison level)
    [DataRow(32)] // past it from the start; the ticks leave 3 of 48
    public void The_life_timers_count_a_stored_list_the_session_does_not_hold(int damage)
    {
        var tough = new SessionEffectDefinition(80, [Special(0, 20)]);
        var slow = new SessionEffectDefinition(158, [new(EffectAttributeKind.Stat, 11, EffectChangeOperator.Add, -2)]);
        var entry = new SessionEffect(tough.Number, EffectCause.Background);
        (LifeState Poisoned, LifeState Rested, bool Dead) Run(bool held)
        {
            using var owner = Create();
            owner.NpcEffectRules = number => number == tough.Number ? tough : null;
            var wolf = Target(stored: [entry]);
            if (held)
            {
                // A speed change only: it moves no maximum, so it leaves no damage behind.
                Ok(owner.AddNpcEffect(owner.Version, wolf, slow, EffectCause.Item), 1);
                Ok(owner.RemoveNpcEffect(owner.Version, wolf, slow.Number), 1);
            }
            Assert.AreEqual(held, owner.QueryNpcEffects(wolf)!.Recorded);
            Assert.AreEqual(GameSessionDisposition.Changed, owner.ApplyDamage(owner.Version, wolf, new LifeDamage { HitPoints = damage, Poison = 100 }).Disposition);
            var world = new StoredWorld(entry);
            void Pass(long ms, int times)
            {
                for (var i = 0; i < times; i++)
                {
                    Assert.AreEqual(ClockMutationDisposition.Changed, owner.AdvanceGameTime(owner.QueryClockSnapshot().Token, ms, ClockAdvanceReason.ExplicitWait).Disposition);
                    Assert.AreEqual(GameSessionFailure.None, owner.ProcessEvents(world).Failure);
                }
            }
            Pass(5_000, 40);
            Assert.IsFalse(Status(owner, wolf).IsDead, "the poison ticks do not kill it");
            var poisoned = owner.QueryLife(wolf).View!.Record.State;
            Assert.AreEqual(damage + 13, poisoned.HitPointDamage, "thirteen ticks of one point");
            Pass(3_600_000, 30);
            var life = owner.QueryLife(wolf).View!;
            return (poisoned, life.Record.State, life.Status.IsDead);
        }
        var held = Run(held: true);
        Assert.AreEqual(held, Run(held: false));
        Assert.AreEqual((0, false), (held.Rested.HitPointDamage, held.Dead), "it rested to full");
    }

    /// <summary>ARC-WORLD-5360: a list adopted while no rules were set (a save from before the rules were) takes them when they are set; a number the tables do not know, and a rule the list has, stay.</summary>
    [TestMethod]
    public void Setting_the_rules_fills_the_empty_ones_of_a_held_list()
    {
        using var owner = Create();
        var wolf = Target(stored: [new(120, EffectCause.Race), new(77, EffectCause.Background)]);
        Ok(owner.AddNpcEffect(owner.Version, wolf, Weak, EffectCause.Item), 1);
        Assert.AreEqual(25, Status(owner, wolf).MaxHitPoints);
        var version = owner.Version;
        owner.NpcEffectRules = number => number == 120 ? Strong : number == Weak.Number ? Hardy with { Number = Weak.Number } : null;
        Assert.AreEqual(29, Status(owner, wolf).MaxHitPoints, "strength +2 gives 4; the held rule of 125 stays");
        Assert.AreEqual(version, owner.Version);
        Assert.AreEqual(0, owner.QueryNpcEffects(wolf)!.Definitions.Single(d => d.Number == 77).Changes.Length);
    }

    [TestMethod]
    public void The_lists_survive_the_snapshot_and_a_damaged_list_is_refused()
    {
        using var owner = Create();
        var wolf = Target();
        Ok(owner.AddNpcEffect(owner.Version, wolf, Hardy, EffectCause.Spell, 2), 2);
        Ok(owner.AddNpcEffect(owner.Version, wolf, Strong, EffectCause.Item), 1);
        Ok(owner.AddNpcEffect(owner.Version, Target(Bear), Weak, EffectCause.Curse), 1);
        var text = GameSessionSnapshotCodec.Encode(owner.Capture());
        StringAssert.Contains(text, "\"critters\":[{\"entity\":\"oid:bear\",\"entries\":[{\"effect\":125,\"cause\":\"Curse\"}],\"definitions\":[{\"effect\":125,");
        using var restored = Restore(Decode(text));
        Assert.AreEqual(text, GameSessionSnapshotCodec.Encode(restored.Capture()), "canonical");
        CollectionAssert.AreEqual(owner.QueryNpcEffects(wolf)!.Entries.ToArray(), restored.QueryNpcEffects(wolf)!.Entries.ToArray());
        var before = owner.QueryNpcEffects(wolf)!.Definitions;
        var again = restored.QueryNpcEffects(wolf)!.Definitions;
        Assert.AreEqual(before.Count, again.Count);
        for (var i = 0; i < before.Count; i++) Assert.IsTrue(before[i].SameAs(again[i]));
        // The facts the session reads carry the restored list's maxima and its strength (ARC-WORLD-1144: +2 strength is +4 hit points).
        var after = restored.QueryLife(wolf).View!.Status;
        Assert.AreEqual((54, 30), (after.MaxHitPoints, after.HitPoints), "two entries of +10 and +2 strength");

        void Fails(string damaged, SnapshotDecodeFailure failure, string path)
        {
            var result = GameSessionSnapshotCodec.TryDecode(damaged);
            Assert.AreEqual((failure, path), (result.Failure, result.Path));
        }
        void Refuses(string damaged, GameSessionFailure failure)
        {
            var decoded = GameSessionSnapshotCodec.TryDecode(damaged);
            Assert.AreEqual(SnapshotDecodeFailure.None, decoded.Failure);
            Assert.AreEqual(failure, GameSessionOwner.Restore(decoded.Snapshot!, RestoreOptions()).Failure);
        }
        // Names and shapes (decode).
        Fails(text.Replace("\"entries\":[{\"effect\":125", "\"entries\":[{\"effect\":400"), SnapshotDecodeFailure.OutOfRange, "$.effects.critters[0].entries[0].effect");
        Fails(text.Replace("\"cause\":\"Curse\"", "\"cause\":\"Nope\""), SnapshotDecodeFailure.OutOfRange, "$.effects.critters[0].entries[0].cause");
        Fails(text.Replace("\"entity\":\"oid:bear\",\"entries\"", "\"entity\":\"oid:bear\",\"x\":1,\"entries\""), SnapshotDecodeFailure.UnknownField, "$.effects.critters[0].x");
        Fails(text.Replace("\"entity\":\"oid:bear\"", "\"entity\":\"oid:zzz\""), SnapshotDecodeFailure.NotCanonical, "$.effects.critters[1].entity");
        // What only the restore knows: an entity that is no mobile NPC, an entry with no rule, a rule in no entry.
        Refuses(text.Replace("\"entity\":\"oid:bear\"", "\"entity\":\"item:5\""), GameSessionFailure.InvalidSnapshot);
        Refuses(text.Replace("\"definitions\":[{\"effect\":125", "\"definitions\":[{\"effect\":124"), GameSessionFailure.InvalidEffect);
    }

    [TestMethod]
    public void An_NPC_carries_spell_flags_of_any_bit_written_by_the_session_and_they_survive_the_snapshot()
    {
        using var owner = Create();
        // Bits beyond the four the hold spells use (invisible 0x2, shrunk 0x4, water walking 0x20000, charm 0x400... are examples of the field's own bits).
        foreach (var mask in new[] { 0x2, 0x4, 0x20000, 0x10000000 })
            Assert.AreEqual(GameSessionDisposition.Changed, owner.WriteObjectFlag(owner.Version, Wolf, SessionObjectFlagField.Spell, mask, true).Disposition);
        // The mark of a familiar's caster (0x40000000) is another matter: a load takes it off one who has none (FamiliarAgainTests).
        Assert.AreEqual(0x10020006 | 0x8, owner.QueryObjectFlags(Wolf).Spell(0x8));
        using var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));
        Assert.AreEqual(owner.QueryObjectFlags(Wolf), restored.QueryObjectFlags(Wolf));
    }

    [TestMethod]
    public void A_removal_that_adopts_a_loaded_list_takes_a_place_in_the_capped_lists()
    {
        using var owner = Create();
        for (var i = 0; i < SessionNpcEffectLimits.MaxCritters; i++)
            Ok(owner.AddNpcEffect(owner.Version, Target($"oid:npc{i}"), Strong, EffectCause.Spell), 1);
        var extra = Target("oid:extra", stored: [new(120, EffectCause.Item)]);
        Refused(owner.RemoveNpcEffect(owner.Version, extra, 120), GameSessionFailure.EffectCapacityExceeded);
        Assert.AreEqual(SessionNpcEffectLimits.MaxCritters, owner.Capture().Effects.Critters.Count);
        // A removal that finds nothing adopts nothing and needs no place.
        Assert.AreEqual(GameSessionDisposition.NoChange, owner.RemoveNpcEffect(owner.Version, extra, 121).Disposition);
    }

    [TestMethod]
    public void The_bound_follows_the_NPCs_own_facts_so_a_removal_is_never_refused_and_later_facts_never_throw()
    {
        using var owner = Create();
        // A big NPC: 5000 hit-point points and an adjustment of 5000 (base maximum 25030, above the hero's ceiling of about 800).
        var big = new LifeFacts { HitPointPoints = 5000, HitPointAdjustment = 5000 };
        var target = SessionLifeTarget.Critter(Wolf, big, default, []);
        var half = new SessionEffectDefinition(140, [Special(0, -50, EffectChangeOperator.Percent)]);
        var plus = new SessionEffectDefinition(141, [Special(0, 50, EffectChangeOperator.Percent)]);
        Ok(owner.AddNpcEffect(owner.Version, target, half, EffectCause.Spell), 1);
        // +50 % beside −50 % is valid as a whole, but removing the −50 % would leave 37 545 (past the life rules' bound): refused at the add, so no removal ever is.
        Refused(owner.AddNpcEffect(owner.Version, target, plus, EffectCause.Spell), GameSessionFailure.InvalidEffect);
        Assert.AreEqual(1, owner.QueryNpcEffects(target)!.Entries.Count);
        Ok(owner.RemoveNpcEffect(owner.Version, target, 140), 1);

        // +25 % and +600 on the same NPC: 31 887, valid. Over facts that grew (level 51, strength and willpower 100) the life rules refuse the combined maximum (32 357): the host's maxima stand, nothing throws.
        var quarter = new SessionEffectDefinition(142, [Special(0, 25, EffectChangeOperator.Percent), Special(0, 600)]);
        Ok(owner.AddNpcEffect(owner.Version, target, quarter, EffectCause.Spell), 1);
        Assert.AreEqual(31_887, Status(owner, target).MaxHitPoints);
        var stronger = SessionLifeTarget.Critter(Wolf, big with { Strength = 100, Level = 51, Willpower = 100 }, default, []);
        Assert.AreEqual(25_406, Status(owner, stronger).MaxHitPoints);
    }

    private static EffectChange Stat(int attribute, int value, EffectChangeOperator op = EffectChangeOperator.Add) => new(EffectAttributeKind.Stat, attribute, op, value);

    /// <summary>ARC-WORLD-1144 (exe 0x43D5A0, 0x43D630, 0x45D670): an effect that changes an NPC's strength, willpower or constitution moves its maxima through the stat the formulas read, and the
    /// add keeps the current values as it does for a maximum's own change (the damage moves by the difference).</summary>
    [TestMethod]
    public void A_stat_effect_moves_the_maxima_through_the_stats_the_formulas_read()
    {
        using var owner = Create();
        var wolf = Target();
        // Strength +2 (attribute 0): 2 x (ST + level) adds 4 hit points; willpower +3 (attribute 6) adds 3 hit points and 3 fatigue; constitution +4 (attribute 2) adds 8 fatigue.
        var mighty = new SessionEffectDefinition(150, [Stat(0, 2), Stat(6, 3), Stat(2, 4)]);
        Ok(owner.AddNpcEffect(owner.Version, wolf, mighty, EffectCause.Spell), 1);
        var status = Status(owner, wolf);
        Assert.AreEqual((37, 30, 41, 30), (status.MaxHitPoints, status.HitPoints, status.MaxFatigue, status.Fatigue), "a buff does not heal");
        Ok(owner.RemoveNpcEffect(owner.Version, wolf, 150), 1);
        status = Status(owner, wolf);
        Assert.AreEqual((30, 30, 30, 30), (status.MaxHitPoints, status.HitPoints, status.MaxFatigue, status.Fatigue));
    }

    [TestMethod]
    public void A_stat_effect_is_laid_over_the_hosts_stats_once_however_many_changes_follow()
    {
        using var owner = Create();
        var wolf = Target();
        var strong = new SessionEffectDefinition(150, [Stat(0, 2)]);
        Ok(owner.AddNpcEffect(owner.Version, wolf, strong, EffectCause.Spell), 1);
        Ok(owner.AddNpcEffect(owner.Version, wolf, Hardy, EffectCause.Spell), 1);
        // Strength +2 once (34), then +10 from Hardy: 44 hit points; the +2 is not applied again by the second add.
        Assert.AreEqual(44, Status(owner, wolf).MaxHitPoints);
        Ok(owner.AddNpcEffect(owner.Version, wolf, strong, EffectCause.Spell), 1);
        Assert.AreEqual(48, Status(owner, wolf).MaxHitPoints, "two entries of +2 strength: +8, and +10 of the maximum");
        Ok(owner.RemoveAllNpcEffects(owner.Version, wolf, 150), 2);
        Assert.AreEqual(40, Status(owner, wolf).MaxHitPoints);
    }

    [TestMethod]
    public void A_stat_effect_is_cut_to_the_races_range_and_poison_takes_its_penalty_after_it()
    {
        using var owner = Create();
        // A human's strength stops at 20, an ogre's at 26: +30 on a base of 8 reaches the limit.
        var huge = new SessionEffectDefinition(151, [Stat(0, 30)]);
        var human = SessionLifeTarget.Critter(Wolf, new LifeFacts(), default, []);
        var ogre = SessionLifeTarget.Critter(Bear, new LifeFacts { Race = CharacterRace.Ogre }, default, []);
        Ok(owner.AddNpcEffect(owner.Version, human, huge, EffectCause.Spell), 1);
        Ok(owner.AddNpcEffect(owner.Version, ogre, huge, EffectCause.Spell), 1);
        Assert.AreEqual(30 + 2 * (20 - 8), Status(owner, human).MaxHitPoints);
        Assert.AreEqual(30 + 2 * (26 - 8), Status(owner, ogre).MaxHitPoints);
        // Poison level 200 takes two points of strength before the effects (the situational adjustment of the getter) and the range cuts after them: 8 - 2 + 5 = 11, but 8 - 2 + 30 is cut to 20.
        var poisoned = SessionLifeTarget.Critter("oid:rat", new LifeFacts(), new LifeState(0, 0, 200, LifeConditions.None, 0), []);
        Ok(owner.AddNpcEffect(owner.Version, poisoned, new SessionEffectDefinition(153, [Stat(0, 5)]), EffectCause.Spell), 1);
        Assert.AreEqual(30 + 2 * (11 - 8), Status(owner, poisoned).MaxHitPoints);
        var poisonedHuge = SessionLifeTarget.Critter("oid:mouse", new LifeFacts(), new LifeState(0, 0, 200, LifeConditions.None, 0), []);
        Ok(owner.AddNpcEffect(owner.Version, poisonedHuge, huge, EffectCause.Spell), 1);
        Assert.AreEqual(30 + 2 * (20 - 8), Status(owner, poisonedHuge).MaxHitPoints);
    }

    [TestMethod]
    public void A_stat_effect_on_constitution_moves_the_fatigue_maximum()
    {
        using var owner = Create();
        var wolf = Target();
        var hardy = new SessionEffectDefinition(152, [Stat(2, 4)]);
        Ok(owner.AddNpcEffect(owner.Version, wolf, hardy, EffectCause.Spell), 1);
        // Constitution 12: fatigue 4 x 0 + 2 x (1 + 12) + 8 + 4 = 38; the hit points do not read it.
        var status = Status(owner, wolf);
        Assert.AreEqual((30, 38), (status.MaxHitPoints, status.MaxFatigue));
    }

    private static EffectChange Resist(int attribute, int value, EffectChangeOperator op = EffectChangeOperator.Add) => new(EffectAttributeKind.Resistance, attribute, op, value);

    // A poisoned wolf whose facts carry the normal resistance as its host built it (stored 40, nothing worn), with the sum before the effects.
    private static SessionLifeTarget PoisonedWolf(string entity = Wolf, int resistance = 40, bool unclamped = false) =>
        SessionLifeTarget.Critter(entity, new LifeFacts { NormalResistance = resistance, NormalResistanceBase = resistance, NormalResistanceUnclamped = unclamped },
            new LifeState(0, 0, 550, LifeConditions.None, 0), []);

    private static int Tick(GameSessionOwner owner, SessionLifeTarget target)
    {
        var before = Status(owner, target).HitPoints;
        Assert.AreNotEqual(GameSessionDisposition.Rejected, owner.PoisonDamageTick(owner.Version, target).Disposition);
        return before - Status(owner, target).HitPoints;
    }

    /// <summary>ARC-UI-1145 (0x43D6D0): the normal resistance a poison tick meets is the stored one under the NPC's <c>resistnormal</c> changes; poison level 550 hits for 3 less the resistance in percent (rounded
    /// down), so 40 % takes 2 off, 90 % takes 2 off, and a negative change brings the damage back.</summary>
    [TestMethod]
    public void The_poison_tick_meets_the_normal_resistance_under_the_npcs_effects()
    {
        using var owner = Create();
        var wolf = PoisonedWolf();
        Assert.AreEqual(2, Tick(owner, wolf), "no list: 3 - 40 x 3 / 100");
        var armoured = new SessionEffectDefinition(160, [Resist(0, 55)]);
        Ok(owner.AddNpcEffect(owner.Version, wolf, armoured, EffectCause.Spell), 1);
        Assert.AreEqual(1, Tick(owner, wolf), "95 % (cut at the clamp): 3 - 2");
        Ok(owner.RemoveNpcEffect(owner.Version, wolf, 160), 1);
        Assert.AreEqual(2, Tick(owner, wolf), "the list gone: the host's value again");
        var thin = new SessionEffectDefinition(161, [Resist(0, -40)]);
        Ok(owner.AddNpcEffect(owner.Version, wolf, thin, EffectCause.Spell), 1);
        Assert.AreEqual(3, Tick(owner, wolf), "0 %: all 3");
    }

    [TestMethod]
    public void The_normal_resistance_of_a_poison_tick_is_laid_over_its_base_once_and_cut_by_the_clamp()
    {
        using var owner = Create();
        var wolf = PoisonedWolf();
        var armoured = new SessionEffectDefinition(160, [Resist(0, 10)]);
        Ok(owner.AddNpcEffect(owner.Version, wolf, armoured, EffectCause.Spell), 1);
        // A second entry and a stat effect after it: 40 + 10 + 10 = 60 %, the damage is 3 - 60 x 3 / 100 = 2 (the stat effect does not lay the list over the base twice).
        Ok(owner.AddNpcEffect(owner.Version, wolf, armoured, EffectCause.Spell), 1);
        Ok(owner.AddNpcEffect(owner.Version, wolf, new SessionEffectDefinition(120, [Stat(0, 2)]), EffectCause.Spell), 1);
        Assert.AreEqual(2, Tick(owner, wolf));
        // 40 + 10 x 8 = 120 %: an ordinary NPC is cut to 95 (3 - 2 = 1), a monstrous one is not (3 - 3 = 0).
        Ok(owner.AddNpcEffect(owner.Version, wolf, armoured, EffectCause.Spell, 6), 6);
        Assert.AreEqual(1, Tick(owner, wolf));
        var monster = PoisonedWolf(Bear, unclamped: true);
        Ok(owner.AddNpcEffect(owner.Version, monster, armoured, EffectCause.Spell, 8), 8);
        Assert.AreEqual(0, Tick(owner, monster));
    }

    [TestMethod]
    public void A_base_beyond_the_resistance_bound_is_cut_and_never_throws()
    {
        using var owner = Create();
        var wolf = SessionLifeTarget.Critter(Wolf, new LifeFacts { NormalResistance = 95, NormalResistanceBase = 1_500_000 }, new LifeState(0, 0, 550, LifeConditions.None, 0), []);
        Ok(owner.AddNpcEffect(owner.Version, wolf, new SessionEffectDefinition(160, [Resist(0, -10)]), EffectCause.Spell), 1);
        Assert.AreEqual(1, Tick(owner, wolf), "cut to 95 %: 3 - 2");
    }

    [TestMethod]
    public void Facts_without_a_base_keep_their_normal_resistance_under_a_list()
    {
        using var owner = Create();
        var wolf = SessionLifeTarget.Critter(Wolf, new LifeFacts { NormalResistance = 40 }, new LifeState(0, 0, 550, LifeConditions.None, 0), []);
        Ok(owner.AddNpcEffect(owner.Version, wolf, new SessionEffectDefinition(160, [Resist(0, 55)]), EffectCause.Spell), 1);
        Assert.AreEqual(2, Tick(owner, wolf));
    }
}
