using Arcanum.Data.Characters;
using Arcanum.Data.Content;
using Arcanum.Data.Magic;
using Arcanum.Data.Messages;
using Arcanum.Data.Objects;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.SessionSpellRecordsTests;

namespace Arcanum.Session.Tests;

/// <summary>What a spell tells beside harm and healing: its effects, what it takes and how often, its area and whom it brings, held against the functions of the cast. Entities and values are invented, but for the opt-in checks of the installed records.</summary>
[TestClass]
public sealed class SessionSpellForecastTests
{
    private const string Hero = SessionSpellCaster.Hero, Wand = "wand";
    private const int Ward = 30, WardEffect = 155, Extra = 57, WardCollege = Ward / SpellBookRules.Ranks;
    private static readonly SpellLocation HeroTile = new(5, 5);

    private sealed class Map(GameSessionOwner owner) : ISpellCastMap
    {
        public SpellTargetObject? Object(string id) => id == Hero ? new(id, SpellTargetObject.Pc, HeroTile, HitPoints: owner.QueryHeroLife()!.Status.HitPoints) : id == Wand ? new(id, 5, HeroTile, ObjectFlags: SpellTargetObject.Inventory) : null;
        public IReadOnlyList<SpellTargetObject> ObjectsInSquare(SpellLocation centre, int radius, int typeMask) => [];
        public IReadOnlyList<SpellTargetObject> ObjectsAt(SpellLocation tile, int typeMask) => [];
        public bool TileBlocked(SpellLocation tile) => false;
        public bool PathExists(SpellTargetObject source, SpellLocation tile) => true;
        public int SectorKind(SpellLocation location) => 0;
        public int Direction(SpellLocation from, SpellLocation to) => 0;
        public IReadOnlyList<SpellTargetObject> Party(SpellTargetObject source) => [];
        public SpellLineOfFire LineOfFire(SpellObjectFacts parent, SpellLocation tile) => new(0, null);
        public SpellCastCritter? Critter(string entity) => null;
        public CombatWeapon WieldedWeapon(string entity) => CombatWeapon.Unarmed();
        public IReadOnlyList<SpellAcidItem> WornItems(string entity) => [];
        public (Combatant Combatant, AttackTargetKind Kind)? ObjectCombat(string id) => null;
        public bool DamageObject(string id, AttackDamage damage) => false;
    }

    private sealed class Events : ISessionEventWorld { public LifeFacts? CritterFacts(SessionMapId map, string entity) => null; }

    private sealed class NoCombat : ISessionCombatWorld
    {
        public IReadOnlyList<SessionCombatCandidate> ScanCombatants(SessionMapId map) => [];
        public SessionCombatantFacts? CombatantFacts(SessionMapId map, string entity) => null;
    }

    private sealed class Alone : ISpellRunStacking
    {
        public int? Blocking(SpellRun run, SpellRunObject target) => null;
        public void Cancel(SpellRun run) { }
    }

    private sealed class NoCells : ISpellCellSource { public SpellCellPayment Pay(SpellCellRequest request) => throw new InvalidOperationException("no spell of a hero is paid in cells"); }

    private static readonly SpellArea None = new(0, 0, 0, 0, -1);

    // The bare record: a spell on himself without a duration, a save or a limit.
    private static SpellRecord Plain(int number, int cost, int keep, int period, params SpellComponent[] components) =>
        Record(number, beginTargets: 0x1, info: SpellInfo.Friendly, components: components) with
        {
            Cost = cost, Range = 99, DurationSeconds = 0, DurationStat = -1, DurationTriggerCount = 0, ResistStat = -1, NoStack = 0, DisallowedCasterSpellFlags = 0, DisallowedTargetSpellFlags = 0,
            DisallowedTargetCritterFlags = 0, CancelsSpellFlags = 0, MaintainPeriod = period, MaintainCost = keep,
        };

    private static SpellComponent Effect(SpellAction action, bool add, int effect, int count, int scaled) => new(action, SpellComponentType.Effect, None, 0, 0, new EffectData(effect, add, count, 6, scaled));

    private static SpellRecord WardRecord() => Plain(Ward, 5, 1, 10, Effect(SpellAction.Begin, true, WardEffect, 25, 25), Effect(SpellAction.End, false, WardEffect, 25, 25)) with { };

    private static readonly SessionEffectDefinition WardRule = new(WardEffect, [new(EffectAttributeKind.Resistance, 0, EffectChangeOperator.Add, 1), new(EffectAttributeKind.Resistance, 1, EffectChangeOperator.Add, 1)]);

    private static (GameSessionOwner Owner, SessionSpellCaster Caster) Session(int aptitude, CharacterRace race = CharacterRace.HalfElf, bool mastered = false, int charges = 5, SpellRecord? of = null)
    {
        var record = SessionSpellRecords.Translate(of ?? WardRecord());
        var owner = HeroStateTests.CreateWith(HeroStateTests.HalfElf() with { Race = race, Advancement = SessionHeroAdvancement.None with { Colleges = SessionHeroAdvancement.None.Colleges.SetItem(WardCollege, SpellBookRules.Ranks) } });
        if (mastered) Assert.AreEqual(GameSessionDisposition.Changed, owner.MasterHeroCollege(owner.Version, WardCollege).Disposition);
        if (aptitude != 0) Assert.AreEqual(GameSessionDisposition.Changed, owner.AddHeroEffect(owner.Version, new(Extra, [new(EffectAttributeKind.Stat, 16, EffectChangeOperator.Add, aptitude)]), EffectCause.Spell).Disposition);
        return (owner, new(owner, n => n == Ward ? record : null, new Map(owner), new Events(), id => id == Wand ? new SessionItemSpells(Wand, Hero, 5, [Ward, 10000, 10000, 10000, 10000], charges, 90) : null) { EffectDefinitions = number => number == WardEffect ? WardRule : null });
    }

    [TestMethod]
    [DataRow(null, 40, CharacterRace.HalfElf, false, 5)]
    [DataRow(null, -90, CharacterRace.HalfElf, false, 5)]
    [DataRow(null, 0, CharacterRace.HalfElf, true, 3)]
    [DataRow(null, 40, CharacterRace.Dwarf, false, 10)]
    [DataRow(null, 40, CharacterRace.Dwarf, true, 6)]
    [DataRow(Wand, 40, CharacterRace.Dwarf, true, 0)]
    public void The_cast_gives_the_effect_and_takes_the_fatigue_that_were_told(string? item, int aptitude, CharacterRace race, bool mastered, int fatigue)
    {
        var (owner, caster) = Session(aptitude, race, mastered);
        using var _ = owner;
        var before = (owner.Version, owner.QueryRandom(), caster.Log.Count);
        var told = caster.ForecastAmounts(Ward, item)!;
        Assert.AreEqual(before, (owner.Version, owner.QueryRandom(), caster.Log.Count), "the telling changes nothing");
        CollectionAssert.AreEqual(new[] { (EffectAttributeKind.Resistance, 0, 50), (EffectAttributeKind.Resistance, 1, 50) }, told.Effects.AsEnumerable().Select(part => (part.Kind, part.Attribute, part.Most)).ToArray());
        Assert.AreEqual((mastered ? 20 : 10, item is null ? fatigue : 1, item is not null), (told.UpkeepPeriod, told.Price.Cast, told.Price.Charges));
        Assert.AreEqual(race == CharacterRace.Dwarf && item is null ? 2 : 1, told.Price.Upkeep);
        if (item is null) Assert.AreEqual(fatigue, SpellCostRules.ToldCost(5, Ward, new(true, (int)race, mastered ? WardCollege : SpellBookRules.NoMastery), @short: false), "what the windows tell");

        int Fatigue() => owner.QueryHeroLife()!.Status.Fatigue;
        var rested = Fatigue();
        var attempt = caster.CastAt(Hero, Ward, Hero, SpellLocation.None, item);
        Assert.AreEqual(SpellCastAttemptOutcome.Started, attempt.Outcome, $"{attempt.Run?.Failure} {attempt.Run?.Creation?.Check}");
        caster.StartGoal(attempt.RunId!.Value, new NoCombat());
        caster.Release(attempt.RunId.Value);
        Assert.AreEqual(fatigue, rested - Fatigue());
        Assert.AreEqual(told.Effects[0].Now, owner.QueryHeroEffects()!.Count(WardEffect));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow(Wand)]
    public void The_effect_follows_the_heros_aptitude_from_one_question_to_the_next(string? item)
    {
        var (owner, caster) = Session(0);
        using var _ = owner;
        int Now() { var told = caster.ForecastAmounts(Ward, item)!.Effects[0]; Assert.AreEqual((25 + 25 * caster.RunObject(Hero)!.Aptitude / 100, 50), (told.Now, told.Most)); return told.Now; }
        var before = Now();
        owner.AddHeroEffect(owner.Version, new(Extra, [new(EffectAttributeKind.Stat, 16, EffectChangeOperator.Add, 60)]), EffectCause.Item);
        Assert.IsGreaterThan(before, Now());
        owner.RemoveHeroEffect(owner.Version, Extra);
        Assert.AreEqual(before, Now());
    }

    [TestMethod]
    [DataRow(CharacterRace.HalfElf)]
    [DataRow(CharacterRace.Dwarf)]
    public void A_teleport_tells_what_the_map_takes_when_the_place_is_chosen(CharacterRace race)
    {
        var teleport = Plain(Ward, 7, 0, 0, new SpellComponent(SpellAction.Begin, SpellComponentType.Movement, None, 0, 0, new MovementData(SpellComponentTables.TeleportTile, null))) with { SkipsBeginCost = true };
        var (owner, caster) = Session(0, race, mastered: true, of: teleport);
        using var _ = owner;
        var told = caster.ForecastAmounts(Ward)!.Price;
        var rested = owner.QueryHeroLife()!.Status.Fatigue;
        Assert.IsTrue(caster.PayTeleportCost(Hero, Ward));
        Assert.AreEqual((race == CharacterRace.Dwarf ? 8 : 4, told.Cast), (rested - owner.QueryHeroLife()!.Status.Fatigue, rested - owner.QueryHeroLife()!.Status.Fatigue));
        Assert.AreEqual(0, caster.ForecastAmounts(Ward, Wand)!.Price.Cast, "the map asks no item");
    }

    [TestMethod]
    public void An_item_that_never_runs_out_takes_nothing()
    {
        var (owner, caster) = Session(0, charges: -1);
        using var _ = owner;
        Assert.AreEqual(new SpellPrice(0, 0, true), caster.ForecastAmounts(Ward, Wand)!.Price);
    }

    private static SpellForecastCaster Mage(int aptitude, int race = 0, int mastered = SpellBookRules.NoMastery, Func<int, SessionEffectDefinition?>? effects = null) =>
        new(new("mage", SpellObjectFacts.PcType, aptitude), new(true, race, mastered), effects);

    private static SpellAmountForecast Told(SpellForecastCaster who, SpellRecord record) => SpellAmountForecast.Of(SessionSpellRecords.Translate(record), who, GameDifficulty.Normal);

    [TestMethod]
    public void Changes_of_one_value_add_up_the_tighter_bound_counts_and_a_removal_or_an_unknown_rule_is_silent()
    {
        SessionEffectDefinition? Rule(int number) => number switch
        {
            1 => new(1, [new(EffectAttributeKind.Stat, 11, EffectChangeOperator.Add, -5), new(EffectAttributeKind.Resistance, 0, EffectChangeOperator.Minimum, 50)]),
            2 => new(2, [new(EffectAttributeKind.Stat, 11, EffectChangeOperator.Add, 2), new(EffectAttributeKind.Resistance, 0, EffectChangeOperator.Minimum, 90), new(EffectAttributeKind.Stat, 9, EffectChangeOperator.Maximum, 1)]),
            3 => new(3, [new(EffectAttributeKind.Stat, 9, EffectChangeOperator.Maximum, 0), new(EffectAttributeKind.Stat, 9, EffectChangeOperator.Percent, -50)]),
            5 => new(5, [new(EffectAttributeKind.Resistance, 3, EffectChangeOperator.Minimum, 97)]),
            _ => null,
        };
        SpellAmountForecast Scaled(int aptitude) => Told(Mage(aptitude, effects: Rule), Plain(90, 0, 0, 0, Effect(SpellAction.Begin, true, 5, 0, 1)));
        Assert.IsEmpty(Scaled(99).Effects, "a bound the cast does not set");
        Assert.AreEqual(new SpellEffectPart(EffectAttributeKind.Resistance, 3, EffectChangeOperator.Minimum, 95, 95), Scaled(100).Effects.Single(), "and no resistance counts above 95");
        var told = Told(Mage(0, effects: Rule), Plain(90, 0, 0, 0, Effect(SpellAction.Begin, true, 1, 1, 0), Effect(SpellAction.Callback, true, 2, 1, 0), Effect(SpellAction.Begin, true, 3, 1, 0), Effect(SpellAction.Begin, false, 1, 9, 0),
            Effect(SpellAction.Begin, true, 4, 1, 0), Effect(SpellAction.End, true, 2, 9, 0)));
        CollectionAssert.AreEquivalent(new[]
        {
            new SpellEffectPart(EffectAttributeKind.Stat, 11, EffectChangeOperator.Add, -3, -3), new(EffectAttributeKind.Resistance, 0, EffectChangeOperator.Minimum, 90, 90),
            new(EffectAttributeKind.Stat, 9, EffectChangeOperator.Maximum, 0, 0), new(EffectAttributeKind.Stat, 9, EffectChangeOperator.Percent, -50, -50),
        }, told.Effects.ToArray());
    }

    [TestMethod]
    public void Flags_with_a_number_behind_them_tell_it()
    {
        SpellAmountForecast Of(uint flag, bool on = true) => Told(Mage(0), Plain(90, 0, 0, 0, new SpellComponent(SpellAction.Begin, SpellComponentType.ObjFlag, None, 0, 0, new ObjectFlagData(SpellComponentTables.SpellFlagsField, flag, on))));
        Assert.AreEqual(((DamageType, int)?)(DamageType.Normal, 2), Of(0x80000000).Unarmed);
        Assert.AreEqual(((DamageType, int)?)(DamageType.Fire, 15), Of(0x10).Unarmed);
        Assert.IsNull(Of(0x10, on: false).Unarmed);
        var haste = Of(SessionSpellCaster.TempusFugitSpellFlag);
        Assert.AreEqual((new SpellEffectPart(EffectAttributeKind.Stat, 11, EffectChangeOperator.Add, 10, 10), -10), (haste.Effects.Single(), haste.OthersSpeed));
    }

    [TestMethod]
    public void A_timed_spell_tells_how_long_and_an_area_how_far_and_a_wall_no_radius()
    {
        var timed = Plain(66, 0, 0, 0) with { DurationSeconds = 10 };
        Assert.AreEqual((10, 20, 0), (Told(Mage(0), timed).Lasts, Told(Mage(0, mastered: 13), timed).Lasts, Told(Mage(0), Plain(66, 0, 1, 10)).Lasts));
        var stat = timed with { DurationSeconds = 0, DurationStat = 2, DurationStatLevel = 21, DurationStatModifier = 180 };
        Assert.AreEqual(1801, Told(Mage(0) with { Stat = number => number == 2 ? 11 : null }, stat).Lasts, "1 second, and 180 for each point below");
        int? Radius(ulong targets) => Told(Mage(0), Plain(66, 0, 0, 0) with { Areas = [.. Enumerable.Repeat(new SpellArea(targets, 0, 0, 3, -1), 5)] }).Radius;
        Assert.AreEqual((3, 3, null, null), (Radius(0x54), Radius(0x20A00000000000), Radius(0x40A00000000000), Radius(0x44)));
    }

    [TestMethod]
    public void A_creature_is_told_by_the_list_of_the_aptitude_and_a_thing_or_a_lot_is_not()
    {
        SpellSummons? Of(int aptitude, int prototype, int list) => Told(Mage(aptitude) with { Prototypes = file => new(file == 4050 + 20 ? 3 : 16, 0) },
            Plain(57, 0, 0, 0, new SpellComponent(SpellAction.Begin, SpellComponentType.Summon, None, 0, 0, new SummonData(prototype, 0, 0, list)))).Summons;
        foreach (var aptitude in new[] { -100, 20, 21, 60, 85, 86, 100 })
            Assert.AreEqual(new SpellSummons(SummonLists.Pick(5, aptitude, (_, _) => throw new InvalidOperationException())!.Value + 20, 28471 + 20), Of(aptitude, 0, 5), $"at {aptitude}");
        Assert.AreEqual(new SpellSummons(28310 + 20, 28310 + 20), Of(0, 28310, -1));
        Assert.IsNull(Of(0, 4050, -1), "a flash");
        Assert.IsNull(Of(0, 0, 0), "drawn by lot");
    }

    // What the run's own stage asks of its source at the cast and at an upkeep, and the time between two upkeeps by the run's own clock.
    private static void SameAsTheRun(SessionSpellRecord record, SpellForecastCaster who)
    {
        var at = $"record {record.Data.Number}, race {who.Book.Race}, mastered {who.Book.MasteredCollege}, charges {who.ItemCharges}";
        var told = SpellAmountForecast.Of(record, who, GameDifficulty.Normal);
        var (own, item) = (who.ItemCharges is null, new SpellRunObject(Wand, 5));
        var run = new SpellRun(0, record.Data.Number, SpellRunAction.Begin, own ? who.Caster : item, who.Caster, SpellLocation.None, null, SpellLocation.None, null, SpellRunFlags.Active);
        var facts = new SpellStageFacts(ParentIntelligence: 20, ParentWillpower: 20, SourcePayer: own ? new(SpellPayerKind.Critter, false, [], 1000, 10) : new(SpellPayerKind.Item, ItemCharges: who.ItemCharges!.Value), SourceCaster: own ? who.Book : default);
        int Taken(SpellRunAction action)
        {
            if (action == SpellRunAction.Maintain && record.Run.MaintainPeriod == 0) return 0;
            return SpellRunRules.Stage(run with { Action = action }, record.Run, facts, new NoCells(), new Alone(), MagicAnomalyProfile.Steamwoven).Payments.Sum(payment => own ? payment.FatigueDamageAdded : payment.ChargeSpent ? 1 : 0);
        }
        Assert.AreEqual((Taken(SpellRunAction.Begin), Taken(SpellRunAction.Maintain), !own), (told.Price.Cast, told.Price.Upkeep, told.Price.Charges), at);
        var time = new SpellTimeFacts(true, who.Book.MasteredCollege, true, who.Caster.Aptitude, 40);
        Assert.AreEqual(record.Run.MaintainPeriod == 0 ? 0u : SpellRunRules.MaintainTime(record.Run.MaintainPeriod, record.Data.Number, time), (uint)told.UpkeepPeriod * 8000, at);
        if (record.Run is { MaintainPeriod: 0, Duration.None: false }) Assert.AreEqual(SpellRunRules.DurationTime(record.Run.Duration, record.Data.Number, null, time), (uint)told.Lasts * 8000, at);
        else Assert.AreEqual(0, told.Lasts, at);
    }

    private static IEnumerable<SpellForecastCaster> Casters(int spell) =>
        from race in new[] { 0, SpellCostRules.DwarfRace } from mastered in new[] { SpellBookRules.NoMastery, spell / SpellBookRules.Ranks } from charges in new int?[] { null, 7, -1 } select Mage(30, race, mastered) with { ItemCharges = charges };

    [TestMethod]
    public void The_price_and_the_times_are_those_of_the_run()
    {
        foreach (var record in new[] { Plain(3, 5, 1, 10), Plain(3, 5, 0, 5), Plain(77, 20, 3, 10), Plain(77, 0, 3, 1), Plain(66, 10, 0, 0) with { DurationSeconds = 10 }, Plain(66, 9, 2, 10) with { SkipsBeginCost = true } })
            foreach (var who in Casters(record.Number)) SameAsTheRun(SessionSpellRecords.Translate(record), who);
    }

    // The installed records, the rules of their effects and the reader of the prototypes they summon.
    private static (SpellRecord[] Records, Func<int, EffectRule?> Rules, ContentPrototypes Prototypes, ContentStack Stack) Installed()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required for the opt-in check of what the spells tell; this is not a synthetic pass.");
        var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var rules = MesFile.Parse(stack.Read(ContentPhase.Candidate(stack.Resolve("rules/effect.mes"), ContentLoadPhase.GameStart)!).Bytes!).File!;
        return ([.. SpellData.Open(stack, SpellRecordMode.LikeOriginal, Arcanum.Data.Fixes.DataFixProfile.Steamwoven).Data!.Records.Records.Take(SpellRecord.CollegeSpells)], number => EffectRules.ReadLoaded(rules, null, number), ContentPrototypes.Open(stack), stack);
    }

    /// <summary>All eighty: the price and the times are the run's for each race, mastery and item; the effect numbers are the count of the cast times the rule, at each aptitude; and nothing a component does in numbers is left unsaid without being known here.</summary>
    [TestMethod, TestCategory("RealData")]
    public void Each_of_the_eighty_tells_what_its_record_does()
    {
        var (records, rules, prototypes, stack) = Installed();
        using var _ = stack;
        SessionEffectDefinition? Rule(int number) => rules(number) is { } rule ? SessionEffectDefinition.FromRule(rule) : null;
        SessionSummonPrototype? Prototype(int file) => CreatedObjectRows.Critter(prototypes.Read, file, "oid:name", 1, 0, 0).Row is { } row ? new(row.Type, 0) : null;
        var (silent, radii, checks) = (new List<int>(), new List<(int, int)>(), 0);
        foreach (var data in records)
        {
            var record = SessionSpellRecords.Translate(data);
            // Teleportation alone is paid on the map.
            if (data.Number == 4) Assert.AreEqual(50, SpellAmountForecast.Of(record, Mage(0), GameDifficulty.Normal).Price.Cast);
            else foreach (var who in Casters(data.Number)) SameAsTheRun(record, who);
            Assert.AreEqual(data.Cost, SpellAmountForecast.Of(record, Mage(0), GameDifficulty.Normal).Price.Cast, $"spell {data.Number} tells its cost");
            foreach (var aptitude in new[] { -100, -40, 0, 34, 50, 100 })
            {
                var told = SpellAmountForecast.Of(record, Mage(aptitude, effects: Rule) with { Prototypes = Prototype }, GameDifficulty.Normal);
                foreach (var part in told.Effects)
                {
                    var expected = record.Components.Where(component => component.Action is SpellRunAction.Begin or SpellRunAction.Callback).Select(component => component.Effect).OfType<EffectData>().Where(effect => effect.Add)
                        .SelectMany(effect => Rule(effect.Effect)!.Changes.Where(change => (change.Kind, change.Attribute, change.Operator) == (part.Kind, part.Attribute, part.Operator))
                            .Select(change => (change.Value, Count: Math.Max(0, effect.Count + effect.Scaled * aptitude / 100), Full: effect.Count + effect.Scaled))).ToArray();
                    if (data.Number == 79) { Assert.AreEqual((0, 10), (expected.Length, part.Now)); continue; }
                    var bound = part.Operator is EffectChangeOperator.Minimum or EffectChangeOperator.Maximum;
                    if (bound) Assert.IsTrue(expected.All(one => one.Count > 0), $"spell {data.Number} at {aptitude} sets its bound");
                    Assert.AreEqual((expected.Sum(one => bound ? Math.Min(one.Value, 95) : one.Value * one.Count), expected.Sum(one => bound ? Math.Min(one.Value, 95) : one.Value * one.Full)), (part.Now, part.Most), $"spell {data.Number} at {aptitude}: {part}");
                    checks++;
                }
                if (aptitude != 50) continue;
                if (told is { Parts.Length: 0, Effects.Length: 0, Unarmed: null, Summons: null, Lasts: 0 }) silent.Add(data.Number);
                if (told.Radius is { } radius) radii.Add((data.Number, radius));
            }
            foreach (var change in record.Components.Select(component => component.Effect).OfType<EffectData>().SelectMany(effect => Rule(effect.Effect)!.Changes))
                Assert.IsFalse(change.Operator is EffectChangeOperator.Multiply or EffectChangeOperator.Divide, $"spell {data.Number} multiplies, which has no words");
        }
        Console.WriteLine($"checks={checks} silent={string.Join(",", silent)} radii={string.Join(",", radii)}");
        CollectionAssert.AreEqual(new[] { 0, 1, 2, 3, 4, 5, 6, 7, 9, 12, 17, 21, 26, 32, 35, 36, 38, 39, 41, 42, 43, 44, 50, 52, 56, 63, 65, 69, 75, 78 }, silent.ToArray(), "docs/world/spell-amounts.md says why");
        CollectionAssert.AreEqual(new[] { (11, 1), (12, 5), (22, 2), (26, 1), (27, 1), (31, 1), (38, 5), (50, 6), (76, 9) }, radii.ToArray());
    }

    [TestMethod, TestCategory("RealData")]
    public void Shield_of_Protection_Weaken_and_the_four_gifts_tell_the_numbers_of_the_records()
    {
        var (records, rules, _, stack) = Installed();
        using var __ = stack;
        string Of(int spell, int aptitude) => string.Join("; ", SpellAmountForecast.Of(SessionSpellRecords.Translate(records[spell]), Mage(aptitude, effects: number => rules(number) is { } rule ? SessionEffectDefinition.FromRule(rule) : null), GameDifficulty.Normal)
            .Effects.Select(part => $"{part.Kind} {part.Attribute} {part.Operator} {part.Now}/{part.Most}"));
        Assert.AreEqual("Stat 10 Add 10/10; Resistance 0 Add 33/50; Resistance 1 Add 33/50; Resistance 2 Add 33/50", Of(30, 34), "neither poison nor magick");
        Assert.AreEqual("Resistance 0 Add -33/-50; Stat 0 Add -5/-5", Of(46, 34));
        CollectionAssert.AreEqual(new[] { "Stat 2 Add 4/4", "Stat 0 Add 4/4", "Stat 1 Add 4/4", "Stat 3 Add 4/4" }, new[] { 10, 15, 20, 25 }.Select(spell => Of(spell, 34)).ToArray());
    }
}
