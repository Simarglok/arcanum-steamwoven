using Arcanum.Data.Magic;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.SessionFixtures;
using static Arcanum.Session.Tests.SessionSpellRecordsTests;

namespace Arcanum.Session.Tests;

// A raise that passed its refusals ends the runs that act on the body (0x4B58C0 → 0x459740), but the raising one, which the guard 0x5B0BA4 spares. The records, critters and numbers are invented;
// the shapes are those of the installed ones (Conjure Spirit's flag on the body; a raise that ends at once and one that lasts on).
[TestClass]
public sealed class SessionSpellRaiseRunEndTests
{
    private const string Rat = "oid:rat", Thug = "oid:thug", Hero = SessionSpellCaster.Hero;
    private const int Spirit = 90, Raiser = 91, SpokenWith = 0x2000000, EndMark = 3;
    private static readonly SpellLocation HeroTile = new(30, 30), RatTile = new(6, 5), ThugTile = new(7, 5);

    private sealed class Map(GameSessionOwner owner) : ISpellCastMap
    {
        private static readonly SpellCastCritter RatFacts = Npc(Rat), ThugFacts = Npc(Thug);

        public SpellTargetObject? Object(string id) => id switch
        {
            Hero => new(id, SpellTargetObject.Pc, HeroTile, HitPoints: owner.QueryHeroLife()!.Status.HitPoints),
            Rat => new(id, SpellTargetObject.Npc, RatTile, HitPoints: 20),
            Thug => new(id, SpellTargetObject.Npc, ThugTile, HitPoints: 20),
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
        public SpellCastCritter? Critter(string entity) => entity == Rat ? RatFacts : entity == Thug ? ThugFacts : null;
        public CombatWeapon WieldedWeapon(string entity) => CombatWeapon.Unarmed();
        public IReadOnlyList<SpellAcidItem> WornItems(string entity) => [];
        public (Combatant Combatant, AttackTargetKind Kind)? ObjectCombat(string id) => null;
        public bool DamageObject(string id, AttackDamage damage) => false;
    }

    private sealed class Events : ISessionEventWorld
    {
        public LifeFacts? CritterFacts(SessionMapId map, string entity) => null;
    }

    private static SpellCastCritter Npc(string entity)
    {
        var stats = AttackStateTests.Stats(willpower: 9);
        stats[4] = 12;
        return new(SessionCritterCombat.From(entity, AttackStateTests.Npc(stats: stats, critterFlags: 0, worth: 160, pool: 160)).Combat!, 0, 0, 0, 0, 0);
    }

    private static SpellComponent Mark(SpellAction action) => new(action, SpellComponentType.EyeCandy, new(0, 0, 0, 0, -1), 0, 0, new EyeCandyData(EndMark, false, 0));

    private static SpellComponent Flag(SpellAction action, bool on) =>
        new(action, SpellComponentType.ObjFlag, new(0x4, 0, 0, 0, -1), 0, 0, new ObjectFlagData(SessionSpellCaster.SpellFlagsField, SpokenWith, on));

    private static SessionSpellRecord Spell(int number, int seconds, params SpellComponent[] components) =>
        SessionSpellRecords.Translate(Record(number: number, beginTargets: 0x4, components: components) with
        {
            Areas = [.. Enumerable.Repeat(new SpellArea(0x4, 0, 0, 0, -1), 5)], Cost = 0, MaintainCost = 0, MaintainPeriod = 0, Range = 99, DurationSeconds = seconds, DurationStat = -1,
            DurationTriggerCount = 0, ResistStat = -1, NoStack = 0, DisallowedCasterSpellFlags = 0, DisallowedTargetSpellFlags = 0, DisallowedTargetCritterFlags = 0, CancelsSpellFlags = 0, MinimumWillpower = 0,
        });

    // Conjure Spirit's shape: a spell flag on the body from its BEGIN to its END.
    private static readonly SessionSpellRecord Conjure = Spell(Spirit, 1000, Flag(SpellAction.Begin, true), Flag(SpellAction.End, false), Mark(SpellAction.End));

    // The raise: at once over (0 seconds), or lasting on with an END of its own.
    private static SessionSpellRecord Raise(int seconds) => Spell(Raiser, seconds,
        new SpellComponent(SpellAction.Begin, SpellComponentType.Heal, new(0, 0, 0, 0, -1), 0, 0, new DamageData(0, 0, 0, SpellDamageFlags.Full | SpellDamageFlags.Raise)), Mark(SpellAction.End));

    private static SessionSpellCaster Caster(GameSessionOwner owner, SessionSpellRecord raise) =>
        new(owner, n => n == Raiser ? raise : n == Spirit ? Conjure : null, new Map(owner), new Events()) { EyeCandyPlays = _ => true };

    private static (GameSessionOwner Owner, SessionSpellCaster Caster) Session(SessionSpellRecord raise)
    {
        var result = GameSessionOwner.Create(Descriptor() with { Hero = HalfElf(), Experience = ExperienceStateTests.Rules() });
        Assert.AreEqual(GameSessionFailure.None, result.Failure);
        return (result.Owner!, Caster(result.Owner!, raise));
    }

    private static int Cast(GameSessionOwner owner, SessionSpellCaster caster, SessionSpellRecord record, string source, string target)
    {
        var (by, to) = (caster.Facts(source)!, caster.Facts(target)!);
        var started = owner.StartSpellRun(owner.Version, new(new(record.Data.Number, by, by, to, to.Location, ParentIsLocalPlayer: source == Hero), Free: true), record.Run, caster.InvocationWorld(), owner.SpellRolls);
        Assert.AreEqual(GameSessionDisposition.Changed, started.Disposition, $"{started.Failure} {started.Creation?.Status} {started.Creation?.Check}");
        var run = started.Creation!.Run!.Id;
        Assert.AreEqual(GameSessionDisposition.Changed, caster.Act(new(SessionSpellRunActionKind.Begin, run)).Disposition);
        return run;
    }

    private static void Pass(GameSessionOwner owner, SessionSpellCaster caster)
    {
        Assert.AreEqual(ClockMutationDisposition.Changed, owner.AdvanceGameTime(owner.QueryClockSnapshot().Token, 5, ClockAdvanceReason.OrdinaryAdvance).Disposition);
        caster.ProcessEvents();
    }

    private static void Kill(GameSessionOwner owner, SessionSpellCaster caster, string id)
    {
        Assert.AreEqual(GameSessionDisposition.Changed, owner.Kill(owner.Version, caster.LifeTarget(id)!).Disposition);
        Pass(owner, caster);
    }

    private static int Ends(SessionSpellCaster caster, int run, int spell) =>
        caster.Log.Count(e => e.Kind == SpellCastEventKind.EyeCandyRemoved && e.Run == run && e.Value == SpellEyeCandyRules.EntryIndex(spell, EndMark));

    private static bool Dead(GameSessionOwner owner, SessionSpellCaster caster, string id) => owner.QueryLife(caster.LifeTarget(id)!).View!.Status.IsDead;
    private static bool Marked(GameSessionOwner owner, string id) => (owner.QueryObjectFlags(id).Spell(0) & SpokenWith) != 0;

    [TestMethod]
    [DataRow(RuleMode.Original, 0)]
    [DataRow(RuleMode.Steamwoven, 0)]
    [DataRow(RuleMode.Original, 1000)]
    [DataRow(RuleMode.Steamwoven, 1000)]
    public void A_raise_ends_what_lies_on_the_body_and_spares_itself_and_the_runs_on_others(RuleMode mode, int lasts)
    {
        var raise = Raise(lasts);
        var (owner, caster) = Session(raise);
        using var _ = owner;
        owner.SelectRules(mode);
        Kill(owner, caster, Rat);
        var onRat = Cast(owner, caster, Conjure, Hero, Rat);
        var onThug = Cast(owner, caster, Conjure, Hero, Thug);
        Pass(owner, caster);
        Assert.IsTrue(Marked(owner, Rat) && Marked(owner, Thug) && owner.QuerySpellRuns()[onRat] is not null, "the spell lies on the body");
        var run = Cast(owner, caster, raise, Hero, Rat);
        Assert.IsFalse(Dead(owner, caster, Rat));
        Pass(owner, caster);
        Assert.AreEqual((1, false), (Ends(caster, onRat, Spirit), Marked(owner, Rat)), "ended with its END components, once");
        Assert.IsNull(owner.QuerySpellRuns()[onRat]);
        Assert.IsTrue(owner.QuerySpellRuns()[onThug] is not null && Marked(owner, Thug), "a run on another critter goes on");
        Assert.AreEqual(lasts > 0, owner.QuerySpellRuns()[run] is not null, "a raise that lasts is not ended by itself");
        if (lasts > 0) Assert.AreEqual(0, Ends(caster, run, Raiser));
    }

    [TestMethod]
    public void A_raise_the_bodys_script_refuses_ends_nothing()
    {
        var raise = Raise(0);
        var (owner, caster) = Session(raise);
        using var _ = owner;
        caster.RaiseScript = (_, _) => false;
        Kill(owner, caster, Rat);
        var onRat = Cast(owner, caster, Conjure, Hero, Rat);
        Cast(owner, caster, raise, Hero, Rat);
        Pass(owner, caster);
        Assert.IsTrue(Dead(owner, caster, Rat) && Marked(owner, Rat) && owner.QuerySpellRuns()[onRat] is not null);
        Assert.AreEqual(0, Ends(caster, onRat, Spirit));
    }

    // A full heal of a living critter carries the raise flag too (Resurrect on the living), and raises nobody.
    [TestMethod]
    public void The_same_spell_on_a_living_critter_ends_nothing()
    {
        var raise = Raise(0);
        var (owner, caster) = Session(raise);
        using var _ = owner;
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ApplyDamage(owner.Version, caster.LifeTarget(Rat)!, new LifeDamage { HitPoints = 1 }).Disposition);
        var onRat = Cast(owner, caster, Conjure, Hero, Rat);
        Cast(owner, caster, raise, Hero, Rat);
        Pass(owner, caster);
        Assert.IsTrue(Marked(owner, Rat) && owner.QuerySpellRuns()[onRat] is not null);
    }

    [TestMethod]
    public void A_save_between_the_death_and_the_raise_changes_nothing()
    {
        var raise = Raise(0);
        var (owner, caster) = Session(raise);
        int onRat;
        GameSessionOwner restored;
        using (owner)
        {
            Kill(owner, caster, Rat);
            onRat = Cast(owner, caster, Conjure, Hero, Rat);
            restored = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));
        }
        using var _ = restored;
        var again = Caster(restored, raise);
        Assert.IsTrue(Marked(restored, Rat) && restored.QuerySpellRuns()[onRat] is not null);
        Cast(restored, again, raise, Hero, Rat);
        Pass(restored, again);
        Assert.IsTrue(restored.QuerySpellRuns()[onRat] is null && !Marked(restored, Rat) && !Dead(restored, again, Rat));
    }

    // The items of one firing cast one after another: the raise first, then a spell on the raised critter. The endings are told when the firing is over.
    private sealed class Casts(Func<string, int> cast) : ISessionItemTriggers
    {
        public List<int> Runs { get; } = [];
        public bool Supports(string item) => true;
        public SessionItemTriggerResult Fire(uint eventMask, string item, string holder, string? other = null, SpellLocation tile = default, string? runOther = null)
        {
            Runs.Add(cast(item));
            return SessionItemTriggerResult.None;
        }
        public SessionItemTriggerResult Withdraw(uint eventMask, string item, string holder) => SessionItemTriggerResult.None;
        public SessionItemTriggerResult Remove(string item, string holder) => SessionItemTriggerResult.None;
    }

    [TestMethod]
    [DataRow(RuleMode.Original, 0)]
    [DataRow(RuleMode.Steamwoven, 0)]
    [DataRow(RuleMode.Original, 1000)]
    [DataRow(RuleMode.Steamwoven, 1000)]
    public void A_spell_cast_on_the_raised_critter_in_the_same_firing_goes_on(RuleMode mode, int lasts)
    {
        const string raiserItem = "oid:raiser", spiritItem = "oid:spirit";
        // A raise that is over at once leaves its slot to the next run, which the guard of that slot spares by itself; one that lasts does not.
        var raise = Raise(lasts);
        var (owner, caster) = Session(raise);
        using var _ = owner;
        owner.SelectRules(mode);
        Kill(owner, caster, Rat);
        var stood = Cast(owner, caster, Conjure, Hero, Rat);
        var casts = new Casts(item => Cast(owner, caster, item == raiserItem ? raise : Conjure, Hero, Rat));
        caster.ItemTriggers = casts;
        caster.FireItemEvents([.. new[] { raiserItem, spiritItem }.Select(item => new SessionItemEvent(ItemTriggerEvent.ParentAttacksLocation, Hero, null) { Item = item, Tile = RatTile })]);
        Pass(owner, caster);
        Assert.IsFalse(Dead(owner, caster, Rat));
        Assert.AreEqual(2, casts.Runs.Count);
        Assert.AreEqual(1, Ends(caster, stood, Spirit), "the run that lay on the body ended");
        Assert.AreEqual(0, Ends(caster, casts.Runs[1], Spirit), "the run that started after the raise did not");
        Assert.IsNotNull(owner.QuerySpellRuns()[casts.Runs[1]]);
    }

    // The ending a life step outside the cast host calls for waits for the host's next action: a run started before that is spared, also in the slot of a run that stood, and as target, parent or source alike.
    [TestMethod]
    public void An_ending_told_late_touches_only_the_runs_that_stood_when_it_was_called_for()
    {
        var (owner, caster) = Session(Raise(0));
        using var _ = owner;
        Kill(owner, caster, Rat);
        var (reused, stood) = (Cast(owner, caster, Conjure, Hero, Rat), Cast(owner, caster, Conjure, Hero, Rat));
        Pass(owner, caster);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.Heal(owner.Version, caster.LifeTarget(Rat)!, new LifeHeal { Full = true, Resurrect = true }).Disposition);
        int Start(string source, string target)
        {
            var (by, to) = (caster.Facts(source)!, caster.Facts(target)!);
            var started = owner.StartSpellRun(owner.Version, new(new(Spirit, by, by, to, to.Location), Free: true), Conjure.Run, caster.InvocationWorld(), owner.SpellRolls);
            Assert.AreEqual(GameSessionDisposition.Changed, started.Disposition, $"{started.Failure} {started.Creation?.Status}");
            return started.Creation!.Run!.Id;
        }
        // The slot of a run that stood is free again before the ending is told.
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ActOnSpellRun(owner.Version, caster, new(SessionSpellRunActionKind.Free, reused)).Disposition);
        var onRat = Start(Hero, Rat);
        var byRat = Start(Rat, Thug);
        Assert.AreEqual(reused, onRat);
        caster.Act(new(SessionSpellRunActionKind.Begin, onRat));
        caster.Act(new(SessionSpellRunActionKind.Begin, byRat));
        Pass(owner, caster);
        var runs = owner.QuerySpellRuns();
        Assert.IsNull(runs[stood]);
        Assert.IsNotNull(runs[onRat], "target");
        Assert.IsTrue(runs[byRat]?.Source?.Id == Rat, "parent and source");
        Assert.AreEqual(0, Ends(caster, onRat, Spirit) + Ends(caster, byRat, Spirit));
    }
}
