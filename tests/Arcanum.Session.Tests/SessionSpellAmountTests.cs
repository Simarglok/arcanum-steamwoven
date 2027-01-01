using Arcanum.Data.Characters;
using Arcanum.Data.Content;
using Arcanum.Data.Magic;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Skills;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.SessionSpellRecordsTests;

namespace Arcanum.Session.Tests;

/// <summary>What a spell tells of its amounts before the cast is what its cast does, for the hero's own spells and those of a held item. Entities and values are invented, but for the opt-in checks of the installed records (ARC-GPAD-6920).</summary>
[TestClass]
public sealed class SessionSpellAmountTests
{
    private const string Hero = SessionSpellCaster.Hero, Wand = "wand";
    private static readonly SpellLocation HeroTile = new(5, 5);

    private sealed class Map(GameSessionOwner owner) : ISpellCastMap
    {
        public SpellTargetObject? Object(string id) => id == Hero ? new(id, SpellTargetObject.Pc, HeroTile, HitPoints: owner.QueryHeroLife()!.Status.HitPoints)
            : id == Wand ? new(id, 5, HeroTile, ObjectFlags: SpellTargetObject.Inventory) : null;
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

    private sealed class Events : ISessionEventWorld
    {
        public LifeFacts? CritterFacts(SessionMapId map, string entity) => null;
    }

    private sealed class NoCombat : ISessionCombatWorld
    {
        public IReadOnlyList<SessionCombatCandidate> ScanCombatants(SessionMapId map) => [];
        public SessionCombatantFacts? CombatantFacts(SessionMapId map, string entity) => null;
    }

    private sealed class Rolls(bool high) : ISpellRollSource
    {
        public int Roll(SpellRollPurpose purpose, int min, int max) => high ? max : min;
    }

    // A self spell of one Damage component, 1 to 11, scaled.
    private static SessionSpellRecord Bolt() =>
        SessionSpellRecords.Translate(Record(number: 90, beginTargets: 0x1, info: SpellInfo.Friendly,
            components: [new(SpellAction.Begin, SpellComponentType.Damage, new(0x1, 0, 0, 0, -1), 0, 0, new DamageData(0, 1, 11, SpellDamageFlags.Scaled))])
        with { Cost = 1, Range = 99, DurationSeconds = 0, DurationStat = -1, DurationTriggerCount = 0, ResistStat = -1, NoStack = 0, DisallowedCasterSpellFlags = 0, DisallowedTargetSpellFlags = 0,
            DisallowedTargetCritterFlags = 0, CancelsSpellFlags = 0, MaintainPeriod = 0, MaintainCost = 0 });

    // The hero with so much aptitude that the forecast is neither end of the range, and a wand of another complexity.
    private static (GameSessionOwner Owner, SessionSpellCaster Caster) Session(int more)
    {
        var record = Bolt();
        var owner = HeroStateTests.CreateWith(HeroStateTests.HalfElf());
        if (more != 0) Assert.AreEqual(GameSessionDisposition.Changed, owner.AddHeroEffect(owner.Version, new(57, [new(EffectAttributeKind.Stat, 16, EffectChangeOperator.Add, more)]), EffectCause.Spell).Disposition);
        return (owner, new(owner, n => n == 90 ? record : null, new Map(owner), new Events(), id => id == Wand ? new SessionItemSpells(Wand, Hero, 5, [90, 10000, 10000, 10000, 10000], 5, 90) : null));
    }

    private static int CastOnHimself(GameSessionOwner owner, SessionSpellCaster caster, string? item)
    {
        int Points() => owner.QueryHeroLife()!.Status.HitPoints;
        var before = Points();
        var attempt = caster.CastAt(Hero, 90, Hero, SpellLocation.None, item);
        Assert.AreEqual(SpellCastAttemptOutcome.Started, attempt.Outcome, $"{attempt.Run?.Failure} {attempt.Run?.Creation?.Check}");
        caster.StartGoal(attempt.RunId!.Value, new NoCombat());
        caster.Release(attempt.RunId.Value);
        return before - Points();
    }

    [TestMethod]
    [DataRow(null, 50)]
    [DataRow(null, 0)]
    [DataRow(null, -80)]
    [DataRow(Wand, 50)]
    [DataRow(Wand, 20)]
    public void The_cast_does_what_was_told_also_from_an_item_and_the_telling_changes_nothing(string? item, int more)
    {
        var (owner, caster) = Session(more);
        using var _ = owner;
        var before = (owner.Version, owner.QueryRandom(), caster.Log.Count);
        var told = caster.ForecastAmounts(90, item)!;
        Assert.AreEqual(before, (owner.Version, owner.QueryRandom(), caster.Log.Count));
        var part = told.Parts.Single();
        var aptitude = caster.RunObject(Hero)!.Aptitude;
        Console.WriteLine($"aptitude {aptitude}: {part}");
        Assert.AreEqual((1 + Math.Max(0, aptitude) / 10, part.Least, 1, 11, SpellAmountTime.AtOnce, SpellAmountReach.Target), (part.Least, part.Most, part.RangeLeast, part.RangeMost, part.Time, part.Reach), "the holder's aptitude, not the wand's");
        Assert.AreEqual(part.Least, CastOnHimself(owner, caster, item));
    }

    /// <summary>Owner, 2026-12-31: the values follow the hero's present stats. Nothing is kept between two questions.</summary>
    [TestMethod]
    [DataRow(null)]
    [DataRow(Wand)]
    public void The_amount_follows_the_heros_stats_from_one_question_to_the_next(string? item)
    {
        var (owner, caster) = Session(40);
        using var _ = owner;
        int Now() { var part = caster.ForecastAmounts(90, item)!.Parts.Single(); Assert.AreEqual(1 + Math.Max(0, caster.RunObject(Hero)!.Aptitude) / 10, part.Least); return part.Least; }
        var before = Now();
        // What a worn technological thing does to him: its effect adds technology, which takes aptitude for magick.
        Assert.AreEqual(GameSessionDisposition.Changed, owner.AddHeroEffect(owner.Version, new(58, [new(EffectAttributeKind.Stat, 23, EffectChangeOperator.Add, 4)]), EffectCause.Item).Disposition);
        Assert.IsLessThan(before, Now(), "worn");
        owner.RemoveHeroEffect(owner.Version, 58);
        Assert.AreEqual(before, Now(), "taken off");
        owner.PlaceHeroOn(new(30));
        Assert.AreEqual(before + 3, Now(), "a place of magick");
        owner.PlaceHeroOn(new());
        owner.RemoveHeroEffect(owner.Version, 57);
        Assert.IsLessThan(before, Now(), "a spell on him ended");
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow(Wand)]
    public void An_armed_fate_point_counts_for_the_heros_own_spell_and_not_for_an_items(string? item)
    {
        var (owner, caster) = Session(30);
        using var _ = owner;
        var plain = caster.ForecastAmounts(90)!.Parts[0].Least;
        owner.GrantHeroFatePoint(owner.Version);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ArmHeroFate(owner.Version, FateKind.SpellAtMaximum).Disposition);
        var told = caster.ForecastAmounts(90, item)!.Parts[0].Least;
        Assert.AreEqual(item is null ? 11 : plain, told);
        Assert.AreNotEqual(11, plain);
        Assert.IsTrue(owner.HeroFateArmed(FateKind.SpellAtMaximum), "the telling leaves it armed");
        Assert.AreEqual(told, CastOnHimself(owner, caster, item));
        Assert.AreEqual(item is not null, owner.HeroFateArmed(FateKind.SpellAtMaximum));
    }

    /// <summary>A step into a sector of another aptitude changes the number at once, though the session has no new revision then; and the hero of a session without a map to cast on is told the same.</summary>
    [TestMethod]
    public void The_ground_under_the_hero_moves_the_amount_without_a_revision()
    {
        var (owner, caster) = Session(40);
        using var _ = owner;
        var sector = 0;
        owner.HeroGround = () => new(SectorAptitudeAdjustment: sector);
        int Now() => caster.ForecastAmounts(90)!.Parts.Single().Least;
        var (before, version) = (Now(), owner.Version);
        sector = -30;
        Assert.AreEqual((before - 3, version), (Now(), owner.Version));
        Assert.AreEqual(Now(), SessionSpellCaster.ForecastAmounts(owner, Bolt(), null)!.Parts.Single().Least);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.SelectRules(RuleMode.Original));
        Assert.IsNull(SessionSpellCaster.ForecastAmounts(owner, Bolt(), null), "the original tells no number");
    }

    [TestMethod]
    public void The_original_and_a_spell_without_amounts_tell_nothing()
    {
        var (owner, caster) = Session(0);
        using var _ = owner;
        Assert.IsNull(caster.ForecastAmounts(91), "no such spell");
        Assert.IsNull(caster.ForecastAmounts(90, "nobody's"), "no such item");
        Assert.AreEqual((int?)1, caster.ForecastCost(90));
        owner.SelectRules(RuleMode.Original);
        Assert.IsNull(caster.ForecastAmounts(90));
        Assert.IsNull(caster.ForecastCost(90));
    }

    [TestMethod]
    public void The_components_stand_in_the_order_they_strike_and_one_that_waits_for_an_event_is_left_out()
    {
        var plain = new SpellArea(0x40, 0, 0, 0, -1);
        SessionSpellRecord Of(uint triggers) => SessionSpellRecords.Translate(Record(components: [
            Damage(SpellAction.End, 0, 0, 0, SpellDamageFlags.Death), Damage(SpellAction.Maintain, 1, 2, 6, 0), Damage(SpellAction.Begin, 4, 3, 5, 0),
            Damage(SpellAction.Begin, 0, 0, 0, SpellDamageFlags.Stunned), new(SpellAction.Callback, SpellComponentType.Heal, plain, 0, 0x2000, new DamageData(0, 4, 4, 0))])
            with { ItemTriggers = triggers, MaintainPeriod = 10, Areas = [new(0x50, 0, 0, 2, -1), new(0x40, 0, 0, 0, -1), new(0x40, 0, 0, 0, -1), plain, plain] });
        var caster = Mage(50);
        var told = SpellAmountForecast.Of(Of(0x2000), caster, GameDifficulty.Hard);
        CollectionAssert.AreEqual(new[] { (SpellAmountTime.AtOnce, 4, SpellAmountReach.Area, 3, 5), (SpellAmountTime.Upkeep, 1, SpellAmountReach.Target, 2, 6), (SpellAmountTime.End, 0, SpellAmountReach.Target, 0, 0) },
            told.Parts.AsEnumerable().Select(part => (part.Time, part.DamageType, part.Reach, part.Least, part.Most)).ToArray());
        Assert.AreEqual((SpellAmountWhole.All, 10, GameDifficulty.Hard), (told.Parts[2].Whole, told.UpkeepPeriod, told.Difficulty));
        Assert.IsTrue(SpellAmountForecast.Of(Of(0), caster, GameDifficulty.Normal).Parts.Any(part => part.Heals), "without triggers of the record nothing waits");
    }

    [TestMethod]
    public void A_component_for_a_target_in_a_state_of_its_own_is_left_out_and_the_party_is_named()
    {
        SessionSpellRecord Of(ulong action, SpellArea component) => SessionSpellRecords.Translate(Record(components: [new(SpellAction.Begin, SpellComponentType.Damage, component, 0, 0, new DamageData(0, 5, 5, 0))])
            with { ItemTriggers = 0, MaintainPeriod = 0, Areas = [.. Enumerable.Repeat(new SpellArea(action, 0, 0, 2, -1), 5)] });
        SpellAmountForecast Told(ulong action, SpellArea component) => SpellAmountForecast.Of(Of(action, component), Mage(50), GameDifficulty.Normal);
        Assert.IsEmpty(Told(0x50, new(0x40, 0x4, 0, 0, -1)).Parts, "only a target with this spell flag is harmed, so nothing is told");
        Assert.AreEqual(SpellAmountReach.Area, Told(0x50, new(0x40, 0, 0x4, 0, -1)).Parts.Single().Reach, "one with the flag is spared, the others are not");
        Assert.AreEqual(SpellAmountReach.AreaSparingParty, Told(0x50 | SpellTargetRules.NonParty, new(0x40, 0, 0, 0, -1)).Parts.Single().Reach);
        Assert.AreEqual(SpellAmountReach.AreaSparingParty, Told(0x50, new(0x40 | SpellTargetRules.NonParty, 0, 0, 0, -1)).Parts.Single().Reach);
        Assert.AreEqual(SpellAmountReach.Party, Told(0x45 | SpellTargetRules.SourceParty, new(0x40, 0, 0, 0, -1)).Parts.Single().Reach);
    }

    private static SpellForecastCaster Mage(int aptitude) => new(new("mage", SpellObjectFacts.PcType, aptitude), new(true, 0, SpellBookRules.NoMastery));

    private static SessionSpellRecord[] Installed()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required for the opt-in check of the amounts; this is not a synthetic pass.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        return [.. SpellData.Open(stack, SpellRecordMode.LikeOriginal, Arcanum.Data.Fixes.DataFixProfile.Steamwoven).Data!.Records.Records.Select(SessionSpellRecords.Translate)];
    }

    /// <summary>Every installed Damage and Heal component at four aptitudes: what is told is what the cast's own component gives at its lowest and at its highest roll.</summary>
    [TestMethod, TestCategory("RealData")]
    public void Every_installed_component_gives_what_is_told()
    {
        var (compared, silent) = (0, new SortedSet<int>());
        foreach (var record in Installed())
            foreach (var component in record.Components.Where(component => component.Damage is not null))
                foreach (var aptitude in new[] { -100, 0, 50, 100 })
                {
                    var (data, heals, mage) = (component.Damage!, component.Type == SpellComponentType.Heal, new SpellRunObject("mage", SpellObjectFacts.PcType, aptitude));
                    var run = new SpellRun(0, record.Data.Number, component.Action, mage, mage, SpellLocation.None, null, SpellLocation.None, null, SpellRunFlags.Active);
                    var at = $"record {record.Data.Number} {component.Action} {component.Index} at {aptitude}";
                    var part = SpellAmountRules.Of(data, heals, mage);
                    if (heals)
                    {
                        var (low, high) = (SpellDamageRules.Heal(data, run, new Rolls(false)), SpellDamageRules.Heal(data, run, new Rolls(true)));
                        Assert.AreEqual(low.Resurrect ? low.Reanimate ? SpellAmountWhole.Reanimates : SpellAmountWhole.Raises : low.Full ? SpellAmountWhole.All : part!.Whole, part!.Whole, at);
                        if (!low.Full) Assert.AreEqual((Sum(low), Sum(high), Slot(low)), (part.Least, part.Most, part.DamageType is 1 or 4 ? part.DamageType : 0), at);
                    }
                    else
                    {
                        var (low, high) = (SpellDamageRules.Damage(data, run, 0, new Rolls(false), MagicAnomalyProfile.Steamwoven), SpellDamageRules.Damage(data, run, 0, new Rolls(true), MagicAnomalyProfile.Steamwoven));
                        var slot = data.DamageType == 5 ? DamageType.Normal : (DamageType)data.DamageType;
                        if (part is null)
                        {
                            Assert.AreEqual((0, false), (high.Damage[slot], high.FullAmount), at);
                            silent.Add(record.Data.Number);
                        }
                        else if (low.FullAmount || (data.Flags & SpellDamageFlags.Full) != 0) Assert.AreEqual((SpellAmountWhole.All, low.FullAmount), (part.Whole, part.DamageType == 0), at);
                        else Assert.AreEqual((low.Damage[slot], high.Damage[slot], part.Whole == SpellAmountWhole.All ? 0 : data.DamageType), (part.Least, part.Most, part.DamageType), at);
                    }
                    if (part is { Whole: SpellAmountWhole.None }) Assert.IsLessThan(1000, part.RangeMost, $"{at}: a number as large as this is told in words");
                    compared++;
                }
        Console.WriteLine($"compared={compared} silent={string.Join(",", silent)}");
        Assert.IsGreaterThan(300, compared);
        CollectionAssert.AreEqual(new[] { 0, 36, 99, 179 }, silent.ToArray(), "Disarm, Stun and two like it carry a Damage component without an amount");

        static int Sum(LifeHeal heal) => heal.HitPoints + heal.Poison + heal.Fatigue;
        static int Slot(LifeHeal heal) => heal.Poison > 0 ? 1 : heal.Fatigue > 0 ? 4 : 0;
    }

    /// <summary>Which of the eighty spells a hero learns tell an amount, and which of them in words alone; the others harm or heal by other means, or not at all.</summary>
    [TestMethod, TestCategory("RealData")]
    public void The_installed_spells_that_tell_an_amount()
    {
        var told = Installed().Take(SpellRecord.CollegeSpells).Select(record => (record.Data.Number, Told: SpellAmountForecast.Of(record, Mage(50), GameDifficulty.Normal))).Where(spell => spell.Told.Parts.Length > 0).ToArray();
        CollectionAssert.AreEqual(new[] { 11, 16, 22, 27, 31, 33, 34, 54, 55, 58, 59, 60, 61, 62, 64 }, told.Select(spell => spell.Number).ToArray());
        CollectionAssert.AreEqual(new[] { 34, 58, 64 }, told.Where(spell => spell.Told.Parts.All(part => part.Whole != SpellAmountWhole.None)).Select(spell => spell.Number).ToArray(), "Disintegrate, Create Undead, Resurrect");
        CollectionAssert.AreEqual(new[] { 11, 22, 27, 31 }, told.Where(spell => spell.Told.Parts.All(part => part.Reach == SpellAmountReach.AreaSparingParty)).Select(spell => spell.Number).ToArray(), "the spells of an area, which spare the party");
        CollectionAssert.AreEqual(new[] { 54 }, told.Where(spell => spell.Told.Parts.Any(part => part.Reach is SpellAmountReach.Party or SpellAmountReach.Area)).Select(spell => spell.Number).ToArray(), "Regenerate heals the party");
        CollectionAssert.AreEqual(new[] { (1, 1) }, told.Single(spell => spell.Number == 27).Told.Parts.Where(part => part.Time == SpellAmountTime.Upkeep).Select(part => (part.Least, part.Most)).ToArray(), "Squall of Ice harms more only a Body of Fire");
        CollectionAssert.AreEqual(new[] { 11, 27, 54 }, told.Where(spell => spell.Told.Parts.Any(part => part.Time == SpellAmountTime.Upkeep)).Select(spell => spell.Number).ToArray());
    }
}
