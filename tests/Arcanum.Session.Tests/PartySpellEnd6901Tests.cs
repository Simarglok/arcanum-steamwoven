using Arcanum.Data.Magic;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.SessionSpellRecordsTests;

namespace Arcanum.Session.Tests;

/// <summary>
/// A companion leaves the follower array while a party spell of the shape of Tempus Fugit runs (ledger ARC-MAGIC-6901, R6901-5): the END no longer gathers the companion's own followers, and none of
/// them may go on holding the flag that slows everybody else. Entities and values are invented.
/// </summary>
[TestClass]
public sealed class PartySpellEnd6901Tests
{
    private const string Hero = SessionSpellCaster.Hero, Virgil = "oid:virgil", Imp = "oid:imp", Mage = "oid:mage";
    private const uint Tempus = 0x4000000;
    private const ulong SelfAndParty = 0x400200000000045;

    private sealed class Map(GameSessionOwner owner) : ISpellCastMap
    {
        public SpellTargetObject? Object(string id) => id == Hero ? new(id, SpellTargetObject.Pc, new(5, 5), HitPoints: 10)
            : id is Virgil or Imp or Mage ? new(id, SpellTargetObject.Npc, new(6, 5), HitPoints: 10, PcLeader: Hero) : null;
        public IReadOnlyList<SpellTargetObject> ObjectsInSquare(SpellLocation centre, int radius, int typeMask) => [];
        public IReadOnlyList<SpellTargetObject> ObjectsAt(SpellLocation tile, int typeMask) => [];
        public bool TileBlocked(SpellLocation tile) => false;
        public bool PathExists(SpellTargetObject source, SpellLocation tile) => true;
        public int SectorKind(SpellLocation location) => 0;
        public int Direction(SpellLocation from, SpellLocation to) => 0;
        public IReadOnlyList<SpellTargetObject> Party(SpellTargetObject source) =>
            source.Id == Hero ? [source, .. owner.QueryFollowerTree(Hero).Select(id => Object(id)!)] : [source];
        public SpellLineOfFire LineOfFire(SpellObjectFacts parent, SpellLocation tile) => new(0, null);
        public SpellCastCritter? Critter(string entity) => entity is Virgil or Imp or Mage
            ? new(SessionCritterCombat.From(entity, AttackStateTests.Npc(stats: Clever(), critterFlags: 0)).Combat!, 0, 0, 0, 0, 0) : null;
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

    // The mage has the wits for the spell.
    private static int[] Clever()
    {
        var stats = AttackStateTests.Stats(willpower: 9);
        stats[(int)CharacterStat.Intelligence] = 20;
        return stats;
    }

    private static SessionSpellRecord Spell() => SessionSpellRecords.Translate(Record(number: 93, beginTargets: SelfAndParty, info: SpellInfo.Friendly,
        components: [new(SpellAction.Begin, SpellComponentType.ObjFlag, new(0, 0, 0, 0, -1), 0, 0, new ObjectFlagData(SessionSpellCaster.SpellFlagsField, Tempus, true)),
            new(SpellAction.End, SpellComponentType.ObjFlag, new(0, 0, 0, 0, -1), 0, 0, new ObjectFlagData(SessionSpellCaster.SpellFlagsField, Tempus, false))])
        with { Cost = 1, MaintainCost = 1, MaintainPeriod = 10, Range = 99, DurationSeconds = 0, DurationStat = -1, DurationTriggerCount = 0, ResistStat = -1, NoStack = 0, NoReflect = true,
            DisallowedCasterSpellFlags = 0, DisallowedTargetSpellFlags = 0, DisallowedTargetCritterFlags = 0, CancelsSpellFlags = 0, SpellFlagsSet = Tempus,
            Areas = [new(SelfAndParty, 0, 0, 0, -1), new(0, 0, 0, 0, -1), new(SelfAndParty, 0, 0, 0, -1), new(0, 0, 0, 0, -1), new(0, 0, 0, 0, -1)] });

    private static int Cast(GameSessionOwner owner, SessionSpellCaster caster, SessionSpellRecord record, string by)
    {
        var self = caster.Facts(by)!;
        var started = owner.StartSpellRun(owner.Version, new(new(record.Data.Number, self, self, self, self.Location, ParentIsLocalPlayer: by == Hero), Free: true), record.Run, caster.InvocationWorld(), owner.SpellRolls);
        Assert.AreEqual(GameSessionDisposition.Changed, started.Disposition, $"{started.Failure} {started.Creation?.Status} {started.Creation?.Check}");
        var run = started.Creation!.Run!.Id;
        caster.StartGoal(run, new NoCombat());
        caster.Release(run);
        return run;
    }

    // Every target the END gathers, through the component, then the free of the run.
    private static void End(GameSessionOwner owner, SessionSpellCaster caster, int run)
    {
        var ending = owner.QuerySpellRuns()[run]! with { Action = SpellRunAction.End };
        foreach (var target in caster.Collect(ending)) caster.Apply(ending, 0, target);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ActOnSpellRun(owner.Version, caster, new(SessionSpellRunActionKind.Free, run)).Disposition);
    }

    [TestMethod]
    [DataRow(false, false, DisplayName = "the leader waits")]
    [DataRow(true, false, DisplayName = "the leader dies")]
    [DataRow(false, true, DisplayName = "the leader waits while a mage holds the spell too")]
    public void The_end_leaves_nobody_the_flag_when_the_leader_of_a_follower_left_in_between(bool dies, bool mageToo)
    {
        var record = Spell();
        using var owner = HeroStateTests.CreateWith(HeroStateTests.HalfElf());
        var caster = new SessionSpellCaster(owner, n => n == record.Data.Number ? record : null, new Map(owner), new Events());
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, Virgil).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinLeader(owner.Version, Imp, Virgil).Disposition);
        int Shift(string id) => owner.TempusFugitShiftOf(id, 0);

        var mage = mageToo ? Cast(owner, caster, record, Mage) : -1;
        var run = Cast(owner, caster, record, Hero);
        Assert.AreEqual((10, 10, 10), (Shift(Hero), Shift(Virgil), Shift(Imp)));
        Assert.AreEqual(GameSessionDisposition.Changed, dies
            ? owner.Kill(owner.Version, SessionLifeTarget.Critter(Virgil, new() { HitPointPoints = 10, FatiguePoints = 10 }, LifeState.Unharmed)).Disposition
            : owner.WaitParty(owner.Version, Virgil).Disposition);
        Assert.AreEqual((10, -10, 10), (Shift(Hero), Shift(Virgil), Shift(Imp)), "only the leaver loses it at the leave");

        End(owner, caster, run);
        if (mageToo)
        {
            Assert.AreEqual((-10, 10), (Shift(Hero), Shift(Mage)), "the mage's own spell still runs");
            End(owner, caster, mage);
        }
        Assert.AreEqual((0, 0, 0, 0), (Shift(Hero), Shift(Virgil), Shift(Imp), Shift(Mage)));
    }
}
