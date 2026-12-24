using Arcanum.Data.Combat;
using Arcanum.Data.Magic;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.SessionSpellRecordsTests;

namespace Arcanum.Session.Tests;

// ARC-MAGIC-5550 (ledger SPM2, IV7, RP5; 0x45A520): the resisted effect (entry 387, no run) on the object that resisted, from the run's target loop and the invocation check, whoever cast. The refused unlock, the broken
// entangle and the refused raise are asserted in SessionSpellCasterLockTests, SessionSpellEntangleTests and SessionSpellCasterRaiseTests. Records and numbers are invented.
[TestClass]
public sealed class SessionSpellResistedEffectTests
{
    private const string Hero = SessionSpellCaster.Hero, Npc = "oid:npc", Wand = "made:1";
    private const int Number = 90;
    private static readonly SpellLocation HeroTile = new(5, 5), NpcTile = new(7, 5);

    private sealed class Map(GameSessionOwner owner) : ISpellCastMap
    {
        public SpellTargetObject? Object(string id) => id switch
        {
            Hero => new(id, SpellTargetObject.Pc, HeroTile, HitPoints: owner.QueryHeroLife()!.Status.HitPoints),
            Npc => new(id, SpellTargetObject.Npc, NpcTile, HitPoints: 10),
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
        public SpellCastCritter? Critter(string entity) => entity == Npc ? new(SessionCritterCombat.From(entity, AttackStateTests.Npc(Stats())).Combat!, 0, 0, 0, 0, 0) : null;
        private static int[] Stats() { var stats = AttackStateTests.Stats(); stats[4] = 10; return stats; }
        public CombatWeapon WieldedWeapon(string entity) => CombatWeapon.Unarmed();
        public IReadOnlyList<SpellAcidItem> WornItems(string entity) => [];
        public (Combatant Combatant, AttackTargetKind Kind)? ObjectCombat(string id) => null;
        public bool DamageObject(string id, AttackDamage damage) => false;
    }

    private sealed class Events : ISessionEventWorld
    {
        public LifeFacts? CritterFacts(SessionMapId map, string entity) => null;
    }

    // An instant spell that entangles a critter (a damaging spell is never resisted whole), with a strength save of the given modifier (100: always made, −100: never).
    private static SessionSpellRecord Hold(int modifier) =>
        SessionSpellRecords.Translate(Record(number: Number, beginTargets: 0x4, info: SpellInfo.Aggressive,
            components: [new(SpellAction.Begin, SpellComponentType.ObjFlag, new(0x4, 0, 0, 0, -1), 0, 0, new ObjectFlagData(SessionSpellCaster.SpellFlagsField, SessionSpellCaster.EntangledSpellFlag, true))])
        with { Cost = 0, MaintainCost = 0, MaintainPeriod = 0, MinimumWillpower = 0, Range = 99, DurationSeconds = 0, DurationStat = -1, DurationTriggerCount = 0, ResistStat = 0, ResistModifier = modifier, NoStack = 0,
            DisallowedCasterSpellFlags = 0, DisallowedTargetSpellFlags = 0, DisallowedTargetCritterFlags = 0, CancelsSpellFlags = 0, ItemTriggers = 0, HasDamage = false,
            Areas = [.. Enumerable.Repeat(new SpellArea(0x4, 0, 0, 0, -1), 5)] });

    private static (GameSessionOwner Owner, SessionSpellCaster Caster) Session(int modifier, int aptitude = 0, int complexity = 10)
    {
        var record = Hold(modifier);
        var owner = HeroStateTests.CreateWith(HeroStateTests.HalfElf());
        owner.SelectRules(RuleMode.Steamwoven);
        owner.NpcSectorAptitude = _ => aptitude;
        return (owner, new SessionSpellCaster(owner, n => n == Number ? record : null, new Map(owner), new Events(),
            id => id == Wand ? new SessionItemSpells(Wand, Npc, 5, [Number, 10000, 10000, 10000, 10000], 20, complexity) : null));
    }

    private static SpellCastEvent[] EyeCandy(SessionSpellCaster caster) => [.. caster.Log.Where(e => e.Kind == SpellCastEventKind.EyeCandyAdded)];

    private static SpellCastEvent Resisted(string target) => new(SpellCastEventKind.EyeCandyAdded, -1, SessionSpellCaster.ResistedEyeCandyEntry, target, 0);

    [TestMethod]
    [DataRow(Hero, Npc)]
    [DataRow(Npc, Hero)]
    [DataRow(null, Npc)]
    public void A_target_that_resists_a_run_plays_the_effect_once_whoever_cast(string? by, string at)
    {
        foreach (var resists in new[] { true, false })
        {
            var (owner, caster) = Session(resists ? 100 : -100);
            using var _ = owner;
            var parent = by is null ? null : caster.Facts(by);
            var target = caster.Facts(at)!;
            var started = owner.StartSpellRun(owner.Version, new(new(Number, parent, parent, target, target.Location), Free: true, SkipCastGoal: true), Hold(resists ? 100 : -100).Run, caster.InvocationWorld(), owner.SpellRolls);
            Assert.AreEqual(GameSessionDisposition.Changed, started.Disposition, $"{started.Failure} {started.Creation?.Check}");
            caster.Act(new(SessionSpellRunActionKind.Begin, started.Creation!.Run!.Id));
            Assert.AreEqual(resists ? 1 : 0, caster.Log.Count(e => e.Kind == SpellCastEventKind.Resisted));
            CollectionAssert.AreEqual(resists ? [Resisted(at)] : Array.Empty<SpellCastEvent>(), EyeCandy(caster));
            Assert.IsFalse(caster.Log.Any(e => e.Kind == SpellCastEventKind.Message), "no text");
        }
    }

    [TestMethod]
    public void A_technologist_who_draws_no_power_from_an_item_plays_the_effect_on_the_target_and_starts_nothing()
    {
        // (10 − 50) / 2 is below 0, so the power is 0 (0x4614A0) and the invocation check refuses (0x4564E0). The AI's own check stops before the dispatcher's, so the effect plays once.
        foreach (var ai in new[] { true, false })
        {
            var (owner, caster) = Session(-100, aptitude: -50);
            using var _ = owner;
            var attempt = ai ? caster.CastByAi(Npc, Number, Hero, Wand) : caster.CastAt(Npc, Number, Hero, SpellLocation.None, Wand);
            Assert.AreEqual(SpellCastAttemptOutcome.Refused, attempt.Outcome);
            CollectionAssert.AreEqual(new[] { Resisted(Hero) }, caster.Log.ToArray(), $"ai={ai}");
            Assert.AreEqual(0, owner.QuerySpellRuns().Count);
        }
        // Enough power: no refusal, no effect. A tile target is no object: the refusal plays nothing.
        var (strong, strongCaster) = Session(-100, aptitude: -50, complexity: 90);
        using var __ = strong;
        Assert.AreEqual(SpellCastAttemptOutcome.Started, strongCaster.CastAt(Npc, Number, Hero, SpellLocation.None, Wand).Outcome);
        Assert.AreEqual(0, EyeCandy(strongCaster).Length);
        var (tile, tileCaster) = Session(-100, aptitude: -50);
        using var ___ = tile;
        Assert.AreEqual(SpellCastAttemptOutcome.Refused, tileCaster.CastAt(Npc, Number, null, HeroTile, Wand).Outcome);
        Assert.AreEqual(0, tileCaster.Log.Count);
    }
}
