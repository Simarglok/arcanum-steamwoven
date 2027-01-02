using Arcanum.Data.Magic;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.SessionSpellRecordsTests;

namespace Arcanum.Session.Tests;

/// <summary>What the kept-up spells take a minute and how long the fatigue pays for them, held against the session that is really played on. Entities and values are invented.</summary>
[TestClass]
public sealed class SpellUpkeepForecastTests
{
    private const string Hero = SessionSpellCaster.Hero;

    private sealed class Map : ISpellCastMap
    {
        public SpellTargetObject? Object(string id) => id == Hero ? new(id, SpellTargetObject.Pc, new(5, 5), HitPoints: 10) : null;
        public IReadOnlyList<SpellTargetObject> ObjectsInSquare(SpellLocation centre, int radius, int typeMask) => [];
        public IReadOnlyList<SpellTargetObject> ObjectsAt(SpellLocation tile, int typeMask) => [];
        public bool TileBlocked(SpellLocation tile) => false;
        public bool PathExists(SpellTargetObject source, SpellLocation tile) => true;
        public int SectorKind(SpellLocation location) => 0;
        public int Direction(SpellLocation from, SpellLocation to) => 0;
        public IReadOnlyList<SpellTargetObject> Party(SpellTargetObject source) => [source];
        public SpellLineOfFire LineOfFire(SpellObjectFacts parent, SpellLocation tile) => new(0, null);
        public SpellCastCritter? Critter(string entity) => null;
        public CombatWeapon WieldedWeapon(string entity) => CombatWeapon.Unarmed();
        public IReadOnlyList<SpellAcidItem> WornItems(string entity) => [];
        public (Combatant Combatant, AttackTargetKind Kind)? ObjectCombat(string id) => null;
        public bool DamageObject(string id, AttackDamage damage) => false;
    }

    private sealed class World : ISessionEventWorld, ISessionCombatWorld
    {
        public LifeFacts? CritterFacts(SessionMapId map, string entity) => null;
        public IReadOnlyList<SessionCombatCandidate> ScanCombatants(SessionMapId map) => [];
        public SessionCombatantFacts? CombatantFacts(SessionMapId map, string entity) => null;
    }

    private static SessionSpellRecord Spell(int number, int cost, int period) => SessionSpellRecords.Translate(Record(number: number, beginTargets: 0x1, info: SpellInfo.Friendly, components: [])
        with { Cost = 1, MaintainCost = cost, MaintainPeriod = period, MinimumWillpower = 0, Range = 99, DurationSeconds = 0, DurationStat = -1, DurationTriggerCount = 0, ResistStat = -1, NoStack = 0, NoReflect = true,
            DisallowedCasterSpellFlags = 0, DisallowedTargetSpellFlags = 0, DisallowedTargetCritterFlags = 0, CancelsSpellFlags = 0 });

    private static (GameSessionOwner Owner, SessionSpellCaster Caster) Play(SessionHeroDefinition hero, params SessionSpellRecord[] spells)
    {
        var owner = HeroStateTests.CreateWith(hero);
        var caster = new SessionSpellCaster(owner, number => spells.FirstOrDefault(spell => spell.Data.Number == number), new Map(), new World());
        foreach (var spell in spells)
        {
            var self = caster.Facts(Hero)!;
            var started = owner.StartSpellRun(owner.Version, new(new(spell.Data.Number, self, self, self, self.Location, ParentIsLocalPlayer: true)), spell.Run, caster.InvocationWorld(), owner.SpellRolls);
            Assert.AreEqual(GameSessionDisposition.Changed, started.Disposition, $"{started.Failure} {started.Creation?.Status} {started.Creation?.Check}");
            caster.StartGoal(started.Creation!.Run!.Id, new World());
            caster.Release(started.Creation.Run.Id);
            Pass(owner, caster, 800);
        }
        Assert.AreEqual(spells.Length, owner.QueryMaintainBar().Slots.Count(slot => slot.State == MaintainSlotState.Shown));
        return (owner, caster);
    }

    private static void Pass(GameSessionOwner owner, SessionSpellCaster caster, long gameMs)
    {
        Assert.AreEqual(ClockMutationDisposition.Changed, owner.AdvanceGameTime(owner.QueryClockSnapshot().Token, gameMs, ClockAdvanceReason.OrdinaryAdvance).Disposition);
        caster.ProcessEvents();
    }

    private static SessionHeroDefinition Dwarf() => HeroStateTests.HalfElf() with { Race = CharacterRace.Dwarf };

    [TestMethod]
    [DataRow(false, 4, 5, 0, 0, DisplayName = "one spell")]
    [DataRow(false, 3, 4, 2, 7, DisplayName = "two spells")]
    [DataRow(true, 2, 5, 1, 6, DisplayName = "a dwarf pays double")]
    [DataRow(false, 7, 10, 0, 0, DisplayName = "the recovery stretches it")]
    public void The_forecast_is_what_the_session_then_does(bool dwarf, int cost, int period, int otherCost, int otherPeriod)
    {
        SessionSpellRecord[] spells = otherPeriod == 0 ? [Spell(93, cost, period)] : [Spell(93, cost, period), Spell(101, otherCost, otherPeriod)];
        var (owner, caster) = Play(dwarf ? Dwarf() : HeroStateTests.HalfElf(), spells);
        using var _ = owner;
        var (version, forecast) = (owner.Version, caster.ForecastUpkeep());
        Assert.AreEqual(version, owner.Version, "nothing is spent");
        var twice = dwarf ? 2 : 1;
        Assert.AreEqual(twice * (cost * 60d / period + (otherPeriod == 0 ? 0 : otherCost * 60d / otherPeriod)), forecast.AMinute, 1e-9);
        Assert.AreEqual((cost * twice, (double)period), (forecast.Spells[0].Cost, forecast.Spells[0].Seconds));
        Assert.IsNotNull(forecast.Lasts);

        // A tenth of a second of play at a time, until the session itself ends a spell.
        var passed = 0d;
        while (owner.QueryMaintainBar().Slots.Count(slot => slot.State == MaintainSlotState.Shown) == spells.Length && passed < 3600) { Pass(owner, caster, 800); passed += .1; }
        Assert.AreEqual(forecast.Lasts!.Value, passed, .25, "the first spell ends when the forecast says");
    }

    [TestMethod]
    public void A_spell_the_recovery_pays_for_lasts()
    {
        var (owner, caster) = Play(HeroStateTests.HalfElf(), Spell(93, 1, 20));
        using var _ = owner;
        Assert.AreEqual((3d, (double?)null), (caster.ForecastUpkeep().AMinute, caster.ForecastUpkeep().Lasts));
        for (var i = 0; i < 1200; i++) Pass(owner, caster, 8000);
        Assert.AreEqual(MaintainSlotState.Shown, owner.QueryMaintainBar()[0].State, "twenty minutes on it is still kept up");
    }

    [TestMethod]
    public void Nothing_kept_up_takes_nothing()
    {
        var (owner, caster) = Play(HeroStateTests.HalfElf());
        using var _ = owner;
        Assert.AreSame(SpellUpkeepForecast.None, caster.ForecastUpkeep());
    }
}
