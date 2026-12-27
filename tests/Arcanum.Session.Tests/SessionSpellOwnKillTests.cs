using Arcanum.Data.Magic;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.SessionFixtures;
using static Arcanum.Session.Tests.SessionSpellRecordsTests;

namespace Arcanum.Session.Tests;

// A run whose own damage kills goes on in its own course (0x459740 skips the run in the guard 0x5B0BA4), whoever died: its target, one of several, its caster. The other runs of the dead critter end.
// The shapes are those of the installed records (SpellOwnKillCensusRealDataTests); the records, critters and numbers here are invented.
[TestClass]
public sealed class SessionSpellOwnKillTests
{
    private const string Rat = "oid:rat", Thug = "oid:thug", Hero = SessionSpellCaster.Hero, Wand = "wand";
    private const int Lethal = 1000, Killer = 90, Other = 91;
    // The marks a run leaves in the log when it gets to its CALLBACK, its MAINTAIN and its END: eye candy entries taken off.
    private const int CallbackMark = 1, MaintainMark = 2, EndMark = 3;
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
        public IReadOnlyList<SpellTargetObject> ObjectsInSquare(SpellLocation centre, int radius, int typeMask) =>
            new[] { Hero, Rat, Thug }.Select(id => Object(id)!).Where(o => Math.Abs((long)o.Location.X - centre.X) <= radius && Math.Abs((long)o.Location.Y - centre.Y) <= radius).ToArray();
        public IReadOnlyList<SpellTargetObject> ObjectsAt(SpellLocation tile, int typeMask) => ObjectsInSquare(tile, 0, typeMask);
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

    private static SpellComponent Hit(SpellAction action, int type = 0) =>
        new(action, SpellComponentType.Damage, new(0, 0, 0, 0, -1), 0, 0, new DamageData(type, Lethal, Lethal, 0));

    private static SpellComponent Candy(SpellAction action, int number, bool add = false, uint play = 0) =>
        new(action, SpellComponentType.EyeCandy, new(0, 0, 0, 0, -1), 0, 0, new EyeCandyData(number, add, play));

    // A record whose run waits after its BEGIN: a duration of 10 s, or an eye candy whose animation calls back.
    private static SessionSpellRecord Spell(int number, ulong targets, int radius, int seconds, int ticks, params SpellComponent[] components) =>
        SessionSpellRecords.Translate(Record(number: number, beginTargets: targets, components: components) with
        {
            Areas = [.. Enumerable.Repeat(new SpellArea(targets, 0, 0, radius, -1), 5)], Cost = 0, MaintainCost = 0, MaintainPeriod = 0, Range = 99, DurationSeconds = seconds, DurationStat = -1,
            DurationTriggerCount = ticks, ResistStat = -1, NoStack = 0, DisallowedCasterSpellFlags = 0, DisallowedTargetSpellFlags = 0, DisallowedTargetCritterFlags = 0, CancelsSpellFlags = 0, MinimumWillpower = 0,
        });

    private const ulong AtTarget = 0x44, AtRadius = 0x50;

    private static readonly SessionSpellRecord Waiting = Spell(Other, AtTarget, 0, 10, 0, Candy(SpellAction.End, EndMark));

    private static (GameSessionOwner Owner, SessionSpellCaster Caster) Session(SessionSpellRecord killer)
    {
        var result = GameSessionOwner.Create(Descriptor() with { Hero = HalfElf(), Experience = ExperienceStateTests.Rules() });
        Assert.AreEqual(GameSessionFailure.None, result.Failure);
        var owner = result.Owner!;
        return (owner, new SessionSpellCaster(owner, n => n == Killer ? killer : n == Other ? Waiting : null, new Map(owner), new Events(),
            id => id == Wand ? new SessionItemSpells(Wand, Hero, 5, [Killer, 10000, 10000, 10000, 10000], 20, 0) : null) { EyeCandyPlays = _ => true });
    }

    private static int Start(GameSessionOwner owner, SessionSpellCaster caster, SessionSpellRecord record, string? parent, string source, string target)
    {
        var to = caster.Facts(target)!;
        var started = owner.StartSpellRun(owner.Version, new(new(record.Data.Number, parent is null ? null : caster.Facts(parent), caster.Facts(source), to, to.Location, ParentIsLocalPlayer: parent == Hero), Free: true),
            record.Run, caster.InvocationWorld(), owner.SpellRolls);
        Assert.AreEqual(GameSessionDisposition.Changed, started.Disposition, $"{started.Failure} {started.Creation?.Status} {started.Creation?.Check}");
        return started.Creation!.Run!.Id;
    }

    private static int Begin(GameSessionOwner owner, SessionSpellCaster caster, SessionSpellRecord record, string? parent, string source, string target)
    {
        var run = Start(owner, caster, record, parent, source, target);
        Assert.AreEqual(GameSessionDisposition.Changed, caster.Act(new(SessionSpellRunActionKind.Begin, run)).Disposition);
        return run;
    }

    private static void Pass(GameSessionOwner owner, SessionSpellCaster caster, long milliseconds)
    {
        Assert.AreEqual(ClockMutationDisposition.Changed, owner.AdvanceGameTime(owner.QueryClockSnapshot().Token, milliseconds, ClockAdvanceReason.OrdinaryAdvance).Disposition);
        caster.ProcessEvents();
    }

    private static int Marks(SessionSpellCaster caster, int run, int number, int spell = Killer) =>
        caster.Log.Count(e => e.Kind == SpellCastEventKind.EyeCandyRemoved && e.Run == run && e.Value == SpellEyeCandyRules.EntryIndex(spell, number));

    private static bool Dead(GameSessionOwner owner, SessionSpellCaster caster, string id) => owner.QueryLife(caster.LifeTarget(id)!).View!.Status.IsDead;

    // Disintegrate's shape (34; the caster, a wand with a trigger-free spell and nobody at all, as a trap's or a script's cast, may be behind it).
    [TestMethod]
    [DataRow(Hero, Hero)]
    [DataRow(Hero, Wand)]
    [DataRow(null, Thug)]
    public void A_run_that_kills_its_target_waits_for_its_eye_candy_and_runs_its_callback_once(string? parent, string source)
    {
        var record = Spell(Killer, AtTarget, 0, 0, 0, Hit(SpellAction.Begin), Candy(SpellAction.Begin, 5, add: true, play: SessionSpellCaster.PlayCallback), Candy(SpellAction.Callback, CallbackMark));
        var (owner, caster) = Session(record);
        using var _ = owner;
        var dying = 0; var notices = 0;
        owner.DyingScript = _ => { dying++; return true; };
        owner.KillNotice = _ => notices++;
        // Another spell on the rat, and one whose caster the rat is: both end by the death.
        var onRat = Begin(owner, caster, Waiting, Thug, Thug, Rat);
        var byRat = Begin(owner, caster, Waiting, Rat, Rat, Thug);
        var run = Begin(owner, caster, record, parent, source, Rat);
        Assert.IsTrue(Dead(owner, caster, Rat));
        Pass(owner, caster, 5);
        Assert.AreEqual((1, 1), (Marks(caster, onRat, EndMark, Other), Marks(caster, byRat, EndMark, Other)), "the other runs of the dead rat end");
        Assert.IsNotNull(owner.QuerySpellRuns()[run], "the run that killed waits for its eye candy");
        Assert.AreEqual(0, Marks(caster, run, CallbackMark), "its callback has not run");
        caster.Act(new(SessionSpellRunActionKind.Callback, run));
        Assert.AreEqual(1, Marks(caster, run, CallbackMark), "the action frame runs it");
        Pass(owner, caster, 5);
        Assert.IsNull(owner.QuerySpellRuns()[run]);
        Assert.AreEqual((1, 1, 1), (Marks(caster, run, CallbackMark), dying, notices), "one callback, one dying script, one kill notice");
        if (parent == Hero) Assert.AreEqual(2, caster.TakeExperienceAwards().Count, "the pool share and the kill award, once");
    }

    [TestMethod]
    public void An_area_run_that_kills_one_after_another_goes_through_all_and_keeps_its_course()
    {
        var record = Spell(Killer, AtRadius, 3, 10, 0, Hit(SpellAction.Begin), Candy(SpellAction.End, EndMark));
        var (owner, caster) = Session(record);
        using var _ = owner;
        var run = Begin(owner, caster, record, Hero, Hero, Thug);
        Assert.IsTrue(Dead(owner, caster, Rat) && Dead(owner, caster, Thug) && !Dead(owner, caster, Hero));
        Pass(owner, caster, 5);
        Assert.IsNotNull(owner.QuerySpellRuns()[run]);
        Assert.AreEqual(0, Marks(caster, run, EndMark));
        Pass(owner, caster, 100_000);
        Pass(owner, caster, 5);
        Assert.IsTrue(Marks(caster, run, EndMark) > 0, "its END comes with its own time");
        Assert.IsNull(owner.QuerySpellRuns()[run]);
    }

    // Records 129 and 130: the MAINTAIN tick does the damage, and the ticks after the death still come.
    // A second of a record is eight of the game's (0x454790): one tick of the 4 seconds and a little more.
    private const long Tick = 33_000;

    [TestMethod]
    public void A_run_whose_maintenance_tick_kills_goes_on_ticking_to_its_end()
    {
        var record = Spell(Killer, AtTarget, 0, 4, 3, Candy(SpellAction.Begin, 5, add: true), Candy(SpellAction.Maintain, MaintainMark), Hit(SpellAction.Maintain), Candy(SpellAction.End, EndMark));
        var (owner, caster) = Session(record);
        using var _ = owner;
        var dying = 0; var notices = 0;
        owner.DyingScript = _ => { dying++; return true; };
        owner.KillNotice = _ => notices++;
        var run = Begin(owner, caster, record, Hero, Hero, Rat);
        Pass(owner, caster, Tick);
        Assert.IsTrue(Dead(owner, caster, Rat));
        var ticks = Marks(caster, run, MaintainMark);
        Pass(owner, caster, 5);
        Assert.IsNotNull(owner.QuerySpellRuns()[run], "the tick that killed ends nothing");
        Assert.AreEqual(0, Marks(caster, run, EndMark));
        Pass(owner, caster, Tick);
        Assert.IsTrue(Marks(caster, run, MaintainMark) > ticks, "the next tick comes");
        for (var tick = 0; tick < 4; tick++) Pass(owner, caster, Tick);
        Assert.AreEqual((1, 1, 2), (dying, notices, caster.TakeExperienceAwards().Count), "the ticks on the dead target run no script again and pay nothing again");
        Assert.AreEqual(1, Marks(caster, run, EndMark));
        Assert.IsNull(owner.QuerySpellRuns()[run]);
    }

    // The clouds (11, 27) take their own caster too: the caster is the run's parent and source.
    [TestMethod]
    public void A_caster_its_own_run_kills_keeps_that_run_and_loses_the_others()
    {
        var record = Spell(Killer, AtRadius, 0, 10, 0, Hit(SpellAction.Begin), Candy(SpellAction.End, EndMark));
        var (owner, caster) = Session(record);
        using var _ = owner;
        var other = Begin(owner, caster, Waiting, Thug, Thug, Rat);
        var run = Begin(owner, caster, record, Thug, Thug, Thug);
        Assert.IsTrue(Dead(owner, caster, Thug) && !Dead(owner, caster, Rat));
        Pass(owner, caster, 5);
        Assert.AreEqual(1, Marks(caster, other, EndMark, Other), "the dead caster's other run ends");
        Assert.IsNotNull(owner.QuerySpellRuns()[run], "the run that killed it goes on");
        Assert.AreEqual(0, Marks(caster, run, EndMark));
    }

    // The fainting source's rule (0x457450) has no guard: the run that knocks out its own caster ends with the others.
    [TestMethod]
    public void A_caster_its_own_run_knocks_out_loses_that_run_too()
    {
        var record = Spell(Killer, AtRadius, 0, 10, 0, Hit(SpellAction.Begin, (int)DamageType.Fatigue), Candy(SpellAction.End, EndMark));
        var (owner, caster) = Session(record);
        using var _ = owner;
        var other = Begin(owner, caster, Waiting, Thug, Thug, Rat);
        var run = Begin(owner, caster, record, Thug, Thug, Thug);
        Assert.IsTrue(owner.QueryLife(caster.LifeTarget(Thug)!).View!.Status is { IsUnconscious: true, IsDead: false });
        Pass(owner, caster, 5);
        Assert.AreEqual((1, 1), (Marks(caster, other, EndMark, Other), Marks(caster, run, EndMark)));
    }

    // The damage's script destroys or kills somebody else: the same guard, as the original's script runs inside the component.
    [TestMethod]
    public void A_death_in_a_script_the_damage_runs_leaves_the_processed_run_alone_and_a_later_death_does_not()
    {
        var record = Spell(Killer, AtTarget, 0, 10, 0, Hit(SpellAction.Begin), Candy(SpellAction.End, EndMark));
        var (owner, caster) = Session(record);
        using var _ = owner;
        owner.DyingScript = _ => { caster.ObjectGone(Thug); return true; };
        var run = Begin(owner, caster, record, Thug, Thug, Rat);
        Pass(owner, caster, 5);
        Assert.AreEqual(0, Marks(caster, run, EndMark), "its caster went while it was processed");
        caster.ObjectGone(Thug);
        Pass(owner, caster, 5);
        Assert.AreEqual(1, Marks(caster, run, EndMark), "outside a run nothing is spared");
        Assert.AreEqual(-1, owner.ProcessedSpellRun());
    }
}
