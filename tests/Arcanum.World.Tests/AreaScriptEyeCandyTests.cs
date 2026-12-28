using System.Buffers.Binary;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Magic;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Traps;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-SCRIPT-1592 (ledger WE4, WE5): the script action 120 (play script eye candy) reaches the eye-candy host: the use host keeps each run's requests in action order for the viewer (<see cref="AreaUseScriptHost.TakeEyeCandies"/>), and
/// <see cref="AreaEyeCandyHost.PlayScript"/> plays the entry of the script list as an overlay run whose entry reference names that list, so a spell's entry of the same index is a different one.
/// </summary>
[TestClass]
public sealed class AreaScriptEyeCandyTests
{
    private const string Hero = SessionSpellCaster.Hero, Npc = "oid:npc";
    private const byte Attachee = 1, Number = 3, Extra = 12;
    private const int PlayScript = 820, RefusedScript = 821, StopScript = 822;

    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);
    private static AreaObjectRecord Row(int index, int type, int script) => new(Key(index), 0, type, 0, "p", "p", "r", "s", AreaScope.Core, null, 10 + index, 20, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [],
        [new(31, AreaPresence.Array, AreaValueOrigin.Instance, null, [new(ScrPoint.Use, [0, 0, script])], null), new(18, AreaPresence.Value, AreaValueOrigin.Instance, 0u, [], null)], true, true, true);

    private readonly record struct Clause(int Type, params (byte Kind, int Value)[] Operands);
    private static (byte, int) N(int value) => (Number, value);
    private static (Clause, Clause, Clause) Do(Clause action) => (new(0), action, new(0));

    private static byte[] Program(params (Clause Condition, Clause OnTrue, Clause OnFalse)[] lines)
    {
        var bytes = new byte[64 + lines.Length * 132];
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(52), lines.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(56), lines.Length);
        for (var line = 0; line < lines.Length; line++)
            foreach (var (offset, clause) in new[] { (0, lines[line].Condition), (44, lines[line].OnTrue), (88, lines[line].OnFalse) })
            {
                var slot = bytes.AsSpan(64 + line * 132 + offset, 44);
                BinaryPrimitives.WriteInt32LittleEndian(slot, clause.Type);
                for (var i = 0; i < clause.Operands.Length; i++) { slot[4 + i] = clause.Operands[i].Kind; BinaryPrimitives.WriteInt32LittleEndian(slot[(12 + 4 * i)..], clause.Operands[i].Value); }
            }
        return bytes;
    }

    private static void WithContent(Action<ScriptContent> test)
    {
        var root = Directory.CreateTempSubdirectory("arc-script-1592-");
        try
        {
            void Write(string relative, byte[] bytes)
            {
                var path = Path.Combine(root.FullName, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, bytes);
            }
            Write("tig.dat", AreaOwnerFixture.Dat());
            Write("modules/Syn.dat", AreaOwnerFixture.Dat());
            // 820: entry 7 on the attachee, entry 9 on the extra object (the use's target), entry 7 on the attachee again; the run goes on after each.
            Write("scr/00820play.scr", Program(
                Do(new(ScrCatalogue.Action.PlayScriptEyeCandy, N(7), (Attachee, -1))),
                Do(new(ScrCatalogue.Action.PlayScriptEyeCandy, N(9), (Extra, -1))),
                Do(new(ScrCatalogue.Action.PlayScriptEyeCandy, N(7), (Attachee, -1))),
                Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // 821: plays, then destroys the PC (the extra object), which the use host does not model (only an NPC of the shown map): the run is refused whole before anything applies and shows nothing.
            Write("scr/00821refused.scr", Program(
                Do(new(ScrCatalogue.Action.PlayScriptEyeCandy, N(7), (Attachee, -1))),
                Do(new(ScrCatalogue.Action.Destroy, (Extra, -1))),
                Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // 822 (ARC-SCRIPT-1828): play entry 7 on the attachee, stop entry 7 on it, play 9 on the extra object, stop 9 on it, stop 4 on the attachee, play 7 again; the run goes on after each.
            Write("scr/00822stop.scr", Program(
                Do(new(ScrCatalogue.Action.PlayScriptEyeCandy, N(7), (Attachee, -1))),
                Do(new(ScrCatalogue.Action.StopScriptEyeCandy, N(7), (Attachee, -1))),
                Do(new(ScrCatalogue.Action.PlayScriptEyeCandy, N(9), (Extra, -1))),
                Do(new(ScrCatalogue.Action.StopScriptEyeCandy, N(9), (Extra, -1))),
                Do(new(ScrCatalogue.Action.StopScriptEyeCandy, N(4), (Attachee, -1))),
                Do(new(ScrCatalogue.Action.PlayScriptEyeCandy, N(7), (Attachee, -1))),
                Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            using var content = ScriptContent.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!).Content!;
            test(content);
        }
        finally { root.Delete(true); }
    }

    private static AreaUseScriptHost Host(GameSessionOwner session, ScriptContent content, params AreaObjectRecord[] shown) =>
        new(session, 1, shown, [], content, AreaScriptEmptyWorld.World);

    [TestMethod]
    public void A_use_script_hands_its_play_requests_to_the_viewer_in_action_order_once()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var scenery = Row(2, 2, PlayScript);
            var host = Host(session, content, scenery);
            var pc = host.Pc;
            var ran = host.RunUseScript(AreaUseScriptHost.EntityId(scenery), pc, pc, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            var taken = host.TakeEyeCandies();
            CollectionAssert.AreEqual(new[] { 7, 9, 7 }, taken.Select(t => t.Number).ToArray());
            Assert.AreEqual(AreaUseScriptHost.EntityId(scenery), taken[0].Object.Code, "the attachee");
            Assert.AreEqual(pc, taken[1].Object, "the extra object, the PC the use passed");
            Assert.AreEqual(0, host.TakeEyeCandies().Count, "taken once");
        });
    }

    [TestMethod]
    public void A_run_the_host_refuses_whole_shows_no_eye_candy()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var scenery = Row(3, 2, RefusedScript);
            var host = Host(session, content, scenery);
            var pc = host.Pc;
            var ran = host.RunUseScript(AreaUseScriptHost.EntityId(scenery), pc, pc, session.Rules.Scripts);
            Assert.AreNotEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, "the run is not applied");
            Assert.AreEqual(0, host.TakeEyeCandies().Count);
        });
    }

    private sealed class Fixture : IDisposable
    {
        public GameSessionOwner Session { get; } = ConversationSessionFixture.Create();
        public AreaEyeCandyHost Host { get; }
        public Dictionary<int, SpellEyeCandyEntry> Entries = [];

        public Fixture()
        {
            Host = new AreaEyeCandyHost(Session, i => Entries.GetValueOrDefault(i), (art, parts) => new(4, 2, 100, 0, true, true), (low, high) => low);
        }

        public void Dispose() => Session.Dispose();
    }

    private static SpellEyeCandyEntry Entry(uint art, SpellEyeCandyFlags flags = SpellEyeCandyFlags.Foreground | SpellEyeCandyFlags.Animates) => new(art, flags, -1, null, (0, 0, 0), 0);

    [TestMethod]
    public void A_play_runs_the_entry_of_the_script_list_and_not_the_spell_entry_of_the_same_index()
    {
        using var f = new Fixture();
        var script = EyeCandyEntryRef.Make(EyeCandyList.Script, 3)!.Value;
        f.Entries[3] = Entry(0x3000);
        f.Entries[script] = Entry(0x4000);
        Assert.IsTrue(f.Host.PlayScript(Hero, 3));
        var run = f.Session.QueryGoals().RunsOf(Hero).Single();
        Assert.AreEqual(GoalType.EyeCandy, run.Bottom.Goal);
        Assert.AreEqual((0x4000u, script, -1), (run.Top.EyeCandy!.Art, run.Top.EyeCandy.Entry, run.Top.EyeCandy.Tag), "the script entry, no tag");
        Assert.AreEqual((EyeCandyList.Script, 3), (EyeCandyEntryRef.ListOf(run.Top.EyeCandy.Entry), EyeCandyEntryRef.IndexOf(run.Top.EyeCandy.Entry)));
        // A spell's add of the same index is its own entry, and the script list's is not removed by it.
        Assert.IsTrue(f.Host.Play(Hero, 3, 0, 5));
        Assert.AreEqual(0, f.Host.Remove(Hero, 4, 5, false), "another index");
        Assert.AreEqual(1, f.Host.Remove(Hero, 3, 5, false), "the spell entry only");
        Assert.AreEqual(1, f.Session.QueryGoals().RunsOf(Hero).Count(r => !r.Done), "the script entry's run stays");
    }

    [TestMethod]
    public void A_play_of_a_number_past_the_list_or_of_an_entry_that_runs_nothing_starts_no_run()
    {
        using var f = new Fixture();
        f.Entries[EyeCandyEntryRef.Make(EyeCandyList.Script, 1)!.Value] = Entry(0x1000, SpellEyeCandyFlags.Foreground);
        f.Entries[EyeCandyEntryRef.Make(EyeCandyList.Script, 2)!.Value] = Entry(0x2000, SpellEyeCandyFlags.Background | SpellEyeCandyFlags.Animates);
        Assert.IsFalse(f.Host.PlayScript(Hero, 0), "no entry");
        Assert.IsFalse(f.Host.PlayScript(Hero, 1), "a static entry");
        Assert.IsFalse(f.Host.PlayScript(Hero, 2), "a background only");
        Assert.IsFalse(f.Host.PlayScript(Hero, -1), "a number below the list");
        Assert.IsFalse(f.Host.PlayScript(Hero, EyeCandyEntryRef.MaxIndex + 1), "a number past the entry range");
        Assert.AreEqual(0, f.Session.QueryGoals().InUseCount);
    }

    // ARC-SCRIPT-1829 (0x44C7A0 hands the add the object's art rotation, 0x502880; the add turns the entry's art, 0x502930).
    [TestMethod]
    public void A_play_turns_the_entrys_art_to_the_objects_rotation_and_a_rotation_of_zero_leaves_it()
    {
        using var f = new Fixture();
        var art = EyeCandyArt.Make(12, 0, 0, false, 0, 0, 4)!.Value;
        var script = EyeCandyEntryRef.Make(EyeCandyList.Script, 5)!.Value;
        f.Entries[script] = Entry(art);
        Assert.IsTrue(f.Host.PlayScript(Hero, 5, 3));
        Assert.AreEqual(3, EyeCandyArt.Rotation(f.Session.QueryGoals().RunsOf(Hero).Single().Top.EyeCandy!.Art), "turned to the facing");
        Assert.AreEqual(EyeCandyArt.Number(art), EyeCandyArt.Number(f.Session.QueryGoals().RunsOf(Hero).Single().Top.EyeCandy!.Art), "the same picture");
        using var plain = new Fixture();
        plain.Entries[script] = Entry(art);
        Assert.IsTrue(plain.Host.PlayScript(Hero, 5));
        Assert.AreEqual(art, plain.Session.QueryGoals().RunsOf(Hero).Single().Top.EyeCandy!.Art, "no modifier: the entry's own art");
    }

    [TestMethod]
    public void A_play_reports_the_entrys_sound_and_a_looping_entrys_run()
    {
        using var f = new Fixture();
        var script = (int index) => EyeCandyEntryRef.Make(EyeCandyList.Script, index)!.Value;
        const SpellEyeCandyFlags run = SpellEyeCandyFlags.Foreground | SpellEyeCandyFlags.Animates;
        f.Entries[script(1)] = new(0x1000, run, 207, null, (0, 0, 0), 0);
        f.Entries[script(2)] = new(0x2000, run | SpellEyeCandyFlags.Forever, 41, null, (0, 0, 0), 0);
        f.Entries[script(3)] = new(0x3000, SpellEyeCandyFlags.Foreground, 55, null, (0, 0, 0), 0);
        f.Entries[script(4)] = new(0x4000, run, -1, null, (0, 0, 0), 0);
        var once = f.Host.PlayScriptSounded(Hero, 1);
        Assert.IsTrue(once.Started && once.Run is not null);
        Assert.AreEqual((207, false), (once.Sound, once.Loops), "a run's sound plays once at its begin");
        var loop = f.Host.PlayScriptSounded(Hero, 2);
        Assert.IsTrue(loop.Started);
        Assert.AreEqual((41, true), (loop.Sound, loop.Loops), "an anim_forever entry's sound loops until the run ends");
        Assert.AreNotEqual(once.Run, loop.Run);
        Assert.AreEqual(loop.Run, f.Session.QueryGoals().RunsOf(Hero).Single(r => !r.Done && r.Handle.Equals(loop.Run!.Value)).Handle);
        var stat = f.Host.PlayScriptSounded(Hero, 3);
        Assert.AreEqual((false, null, 55, false), (stat.Started, stat.Run, stat.Sound, stat.Loops), "a static entry installs nothing but sounds once");
        Assert.AreEqual(-1, f.Host.PlayScriptSounded(Hero, 4).Sound);
        Assert.IsFalse(f.Host.PlayScriptSounded(Hero, 9).Started, "no such entry");
        Assert.AreEqual(-1, f.Host.PlayScriptSounded(Hero, 9).Sound, "and no sound");
    }

    private static SessionTrapFiring TrapFiring(int script, string? triggerer) => new("trap", triggerer, TrapRules.NativeRun(script, TrapRules.NonmagicalFlag)!.Value, 0, 0);

    // TT8 (0x4BCB70): the entry a fired trap plays on its triggerer; a shot's holds a sound and no art.
    [TestMethod]
    public void A_fired_traps_sound_only_entry_is_heard_once_at_the_triggerer()
    {
        using var f = new Fixture();
        var bow = EyeCandyEntryRef.Make(EyeCandyList.Trap, 6)!.Value;
        f.Entries[bow] = new(null, SpellEyeCandyFlags.None, 4060, null, (0, 0, 0), 0);
        f.Host.PlayTrapFired(TrapFiring(30002, Hero));
        f.Host.PlayTrapFired(TrapFiring(30002, Hero));
        CollectionAssert.AreEqual(new[] { new EyeCandySound(Hero, bow, 4060), new EyeCandySound(Hero, bow, 4060) }, f.Host.TakeSounds().ToArray(), "once for each run");
        f.Host.PlayTrapFired(TrapFiring(30002, null));
        f.Host.PlayTrapFired(TrapFiring(30003, Hero));
        f.Host.PlayTrapVictim(TrapFiring(30002, Hero), Hero);
        Assert.AreEqual(0, f.Host.TakeSounds().Count, "nobody set it off, no entry, no victim entry");
        Assert.AreEqual(0, f.Session.QueryGoals().InUseCount);
    }

    // TT8 (0x4BCB70): entry 3n plays on the triggerer and 3n + 1 on each victim, each as a run of its own; the spotted mark (3n + 2) on the trapped object stops, also when nobody set the trap off.
    [TestMethod]
    public void A_fired_traps_pictures_play_on_the_triggerer_and_the_victims_and_its_spotted_mark_stops()
    {
        using var f = new Fixture();
        const SpellEyeCandyFlags run = SpellEyeCandyFlags.Foreground | SpellEyeCandyFlags.Animates;
        var entry = (int index) => EyeCandyEntryRef.Make(EyeCandyList.Trap, index)!.Value;
        f.Entries[entry(3)] = new(0x1000, run, 41, null, (0, 0, 0), 0);
        f.Entries[entry(4)] = new(0x2000, run, -1, null, (0, 0, 0), 0);
        f.Entries[entry(5)] = new(0x3000, run | SpellEyeCandyFlags.Forever, -1, null, (0, 0, 0), 0);
        int[] On(string owner) => f.Session.QueryGoals().RunsOf(owner).Where(r => !r.Done).Select(r => r.Top.EyeCandy!.Entry).Order().ToArray();
        Assert.IsTrue(f.Host.PlayTrapSounded("trap", 5).Started);
        f.Host.PlayTrapFired(TrapFiring(30001, null));
        Assert.AreEqual(0, On("trap").Length, "the mark stopped");
        Assert.AreEqual(0, f.Session.QueryGoals().Runs.Count(r => !r.Done), "no triggerer, no picture");
        f.Host.PlayTrapFired(TrapFiring(30001, Hero));
        CollectionAssert.AreEqual(new[] { entry(3) }, On(Hero), "the triggerer's picture, once");
        f.Host.PlayTrapVictim(TrapFiring(30001, Hero), Hero);
        f.Host.PlayTrapVictim(TrapFiring(30001, Hero), "guard");
        CollectionAssert.AreEqual(new[] { entry(3), entry(4) }, On(Hero), "a triggerer in the square has both");
        CollectionAssert.AreEqual(new[] { entry(4) }, On("guard"));
        Assert.AreEqual(0, f.Host.TakeSounds().Count, "the sound waits for the run's begin");
    }

    // ARC-RENDER-4885: the spotted mark stays on its carrier once (a mark a save restored is not played again) and the removal of the trap stops exactly that entry.
    [TestMethod]
    public void A_spotted_mark_plays_once_per_carrier_and_the_trap_removal_stops_it()
    {
        using var f = new Fixture();
        var mark = EyeCandyEntryRef.Make(EyeCandyList.Trap, 2)!.Value;
        var other = EyeCandyEntryRef.Make(EyeCandyList.Trap, 5)!.Value;
        const SpellEyeCandyFlags run = SpellEyeCandyFlags.Foreground | SpellEyeCandyFlags.Animates | SpellEyeCandyFlags.Forever;
        f.Entries[mark] = new(0x1000, run, -1, null, (0, 0, 0), 0);
        f.Entries[other] = new(0x2000, run, -1, null, (0, 0, 0), 0);
        Assert.IsTrue(f.Host.PlayTrapSounded(Hero, 2).Started);
        Assert.IsFalse(f.Host.PlayTrapSounded(Hero, 2).Started, "already marked: no second run");
        Assert.AreEqual(1, f.Session.QueryGoals().RunsOf(Hero).Count(r => !r.Done));
        Assert.IsTrue(f.Host.PlayTrapSounded(Hero, 5).Started, "another carrier's entry is its own");
        Assert.AreEqual(1, f.Host.StopTrap(Hero, 2));
        Assert.AreEqual(1, f.Session.QueryGoals().RunsOf(Hero).Count(r => !r.Done), "the other entry stays");
        Assert.AreEqual(0, f.Host.StopTrap(Hero, 2));
        Assert.IsTrue(f.Host.PlayTrapSounded(Hero, 2).Started, "a removed mark can be played again");
    }

    // ARC-SCRIPT-3901 (WE11, WE14): play spell eye candy (104) takes the spell table's entry number % 10 + number / 10 × 6, unturned, with no tag, and sounds as a script-list play does.
    [TestMethod]
    public void A_spell_play_runs_the_spell_tables_entry_unturned_with_its_sound()
    {
        using var f = new Fixture();
        Assert.AreEqual((26, 38, 386, 1052, 7), (AreaEyeCandyHost.SpellEntryOf(42), AreaEyeCandyHost.SpellEntryOf(58), AreaEyeCandyHost.SpellEntryOf(642), AreaEyeCandyHost.SpellEntryOf(1752), AreaEyeCandyHost.SpellEntryOf(7)));
        var art = EyeCandyArt.Make(12, 0, 0, false, 0, 0, 4)!.Value;
        f.Entries[26] = new(art, SpellEyeCandyFlags.Foreground | SpellEyeCandyFlags.Animates, 9053, null, (0, 0, 0), 0);
        f.Entries[EyeCandyEntryRef.Make(EyeCandyList.Script, 26)!.Value] = Entry(0x4000);
        var played = f.Host.PlaySpellSounded(Hero, 42);
        Assert.AreEqual((true, 9053, false), (played.Started, played.Sound, played.Loops));
        var run = f.Session.QueryGoals().RunsOf(Hero).Single();
        Assert.AreEqual((art, 26, -1), (run.Top.EyeCandy!.Art, run.Top.EyeCandy.Entry, run.Top.EyeCandy.Tag), "the spell table's entry, no rotation, no run id");
        foreach (var number in new[] { -1, -42, 99_999, int.MaxValue, int.MinValue })
            Assert.AreEqual((false, -1), (f.Host.PlaySpellSounded(Hero, number).Started, f.Host.PlaySpellSounded(Hero, number).Sound), $"no entry for {number}");
        Assert.AreEqual(1, f.Session.QueryGoals().InUseCount);
    }

    [TestMethod]
    public void An_entry_reference_names_its_list_and_keeps_a_spell_entry_as_it_was()
    {
        Assert.AreEqual(1338, EyeCandyEntryRef.Make(EyeCandyList.Spell, 1338), "list 0: the number a cast host and a save already hold");
        var script = EyeCandyEntryRef.Make(EyeCandyList.Script, 55)!.Value;
        Assert.AreEqual((EyeCandyList.Script, 55), (EyeCandyEntryRef.ListOf(script), EyeCandyEntryRef.IndexOf(script)));
        Assert.AreNotEqual(55, script);
        Assert.IsNull(EyeCandyEntryRef.Make(EyeCandyList.Script, -1));
        Assert.IsNull(EyeCandyEntryRef.Make(EyeCandyList.Script, EyeCandyEntryRef.MaxIndex + 1));
        Assert.IsFalse(Enum.IsDefined(EyeCandyEntryRef.ListOf(0x06000005)), "a value outside the lists is not read as the spell list");
    }

    // ARC-MAGIC-1830, ARC-SCRIPT-1828, ARC-SCRIPT-3901: the requests the session hands over for an NPC's rewield or wield scripts are turned into viewer requests in order: the script-list plays (120) and stops (124) and the spell-table plays (104).
    [TestMethod]
    public void The_plays_stops_and_spell_plays_of_a_hosts_requests_are_kept_in_order()
    {
        var map = 1;
        var npc = new ScrObjectRef(map, "oid:npc");
        var requests = AreaScriptEyeCandy.Of(
        [
            new ScrEyeCandy(7, npc), new ScrEyeCandy(23, npc, ScrEyeCandyKind.PlaySpell), new ScrEyeCandy(9, new(map, "ring")), new ScrEyeCandy(30, npc, ScrEyeCandyKind.StopScript),
        ]).ToArray();
        CollectionAssert.AreEqual(new[] { new AreaScriptEyeCandy(npc, 7), new AreaScriptEyeCandy(npc, 23, Spell: true), new AreaScriptEyeCandy(new(map, "ring"), 9), new AreaScriptEyeCandy(npc, 30, Stop: true) }, requests);
        Assert.AreEqual(0, AreaScriptEyeCandy.Of(Array.Empty<ScrEyeCandy>()).Count());
    }

    [TestMethod]
    public void A_use_script_hands_its_stop_requests_with_its_plays_in_action_order()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var scenery = Row(4, 2, StopScript);
            var host = Host(session, content, scenery);
            var pc = host.Pc;
            var ran = host.RunUseScript(AreaUseScriptHost.EntityId(scenery), pc, pc, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            var attachee = new ScrObjectRef(1, AreaUseScriptHost.EntityId(scenery));
            CollectionAssert.AreEqual(new[] { new AreaScriptEyeCandy(attachee, 7), new AreaScriptEyeCandy(attachee, 7, Stop: true), new AreaScriptEyeCandy(pc, 9), new AreaScriptEyeCandy(pc, 9, Stop: true),
                new AreaScriptEyeCandy(attachee, 4, Stop: true), new AreaScriptEyeCandy(attachee, 7) }, host.TakeEyeCandies().ToArray());
            Assert.AreEqual(0, host.TakeEyeCandies().Count, "taken once");
        });
    }

    [TestMethod]
    public void The_dialog_and_use_sets_admit_stop_script_eye_candy_beside_play()
    {
        foreach (var set in new[] { AreaScriptHost.Admission, AreaUseScriptHost.Admission })
            Assert.IsTrue(set.Actions.Contains(ScrCatalogue.Action.StopScriptEyeCandy), set.Id);
        Assert.IsTrue(AreaUseScriptHost.Admission.Actions.Contains(ScrCatalogue.Action.PlayScriptEyeCandy), "the use set holds the play too");
    }

    [TestMethod]
    public void A_stop_takes_the_first_script_entry_run_off_and_leaves_the_spell_entry_and_other_numbers()
    {
        using var f = new Fixture();
        var script = EyeCandyEntryRef.Make(EyeCandyList.Script, 3)!.Value;
        f.Entries[3] = Entry(0x3000);
        f.Entries[script] = Entry(0x4000);
        f.Entries[EyeCandyEntryRef.Make(EyeCandyList.Script, 4)!.Value] = Entry(0x5000);
        Assert.AreEqual(0, f.Host.StopScript(Hero, 3), "nothing runs yet");
        Assert.IsTrue(f.Host.PlayScript(Hero, 3));
        Assert.IsTrue(f.Host.PlayScript(Hero, 3), "the script's play has no duplicate test");
        Assert.IsTrue(f.Host.PlayScript(Hero, 4));
        Assert.IsTrue(f.Host.Play(Hero, 3, 0, 5), "the spell list's entry of the same index");
        Assert.AreEqual(4, f.Session.QueryGoals().RunsOf(Hero).Count(r => !r.Done));
        Assert.AreEqual(1, f.Host.StopScript(Hero, 3), "the first run of the entry only (0x4243E0 returns after the first interrupt)");
        Assert.AreEqual(3, f.Session.QueryGoals().RunsOf(Hero).Count(r => !r.Done));
        Assert.AreEqual(1, f.Host.StopScript(Hero, 3), "a second stop takes the second");
        Assert.AreEqual(0, f.Host.StopScript(Hero, 3), "none left; the spell entry (tag 5) is not the script list's");
        Assert.AreEqual(2, f.Session.QueryGoals().RunsOf(Hero).Count(r => !r.Done));
        Assert.AreEqual(0, f.Host.StopScript(Npc, 4), "another owner has none");
        Assert.AreEqual(1, f.Host.StopScript(Hero, 4));
        Assert.AreEqual(1, f.Session.QueryGoals().RunsOf(Hero).Count(r => !r.Done), "the spell run stays");
        Assert.AreEqual(0, f.Host.StopScript(Hero, -1) + f.Host.StopScript(Hero, EyeCandyEntryRef.MaxIndex + 1), "a number outside the entry range ends nothing");
    }

    [TestMethod]
    public void A_stop_leaves_a_run_of_the_same_entry_that_carries_another_tag()
    {
        using var f = new Fixture();
        var script = EyeCandyEntryRef.Make(EyeCandyList.Script, 3)!.Value;
        f.Entries[script] = Entry(0x4000);
        // A run of the same entry that carries a tag (a spell's or a goal's add) is not the script's (run id −1).
        Assert.IsTrue(f.Host.Play(Hero, script, 0, 9));
        Assert.AreEqual(0, f.Host.StopScript(Hero, 3));
        Assert.IsTrue(f.Host.PlayScript(Hero, 3));
        Assert.AreEqual(1, f.Host.StopScript(Hero, 3));
        Assert.AreEqual(1, f.Session.QueryGoals().RunsOf(Hero).Count(r => !r.Done), "the tagged run stays");
    }

    // ARC-SCRIPT-3901 (WE14): the installed scripts that play a spell eye candy (104), every number a literal; each names an entry of the spell table with art that animates as a run, none of them autoscaled.
    [TestMethod, TestCategory("RealData")]
    public void The_installed_spell_eye_candy_plays_name_animating_entries_of_the_spell_table()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in spell eye-candy check; this is not a synthetic pass.");
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        var opened = ContentStack.Open(discovery.Plan!);
        Assert.AreEqual(ContentStackStatus.Ready, opened.Status, opened.Detail);
        using var content = ScriptContent.Over(opened.Stack!);
        var table = SpellEyeCandyTable.Open(opened.Stack!).Table!;
        var plays = new SortedDictionary<int, SortedSet<int>>();
        foreach (var number in Enumerable.Range(0, ScrCatalogue.MaxScriptNumber + 1))
        {
            if (content.Script(number) is not { Status: ScriptContentStatus.Read, Program: { } program }) continue;
            foreach (var clause in program.Lines.SelectMany(l => new[] { l.OnTrue, l.OnFalse }).Where(c => c.Type == ScrCatalogue.Action.PlaySpellEyeCandy))
            {
                Assert.AreEqual(3, clause.Kind(0), $"{number}: a literal number");
                var entry = table.At(AreaEyeCandyHost.SpellEntryOf(clause.Value(0)));
                Assert.IsTrue(entry.Art is not null && SpellEyeCandyRules.Plays((entry.Flags & SpellEyeCandyFlags.Animates) != 0,
                    new((entry.Flags & SpellEyeCandyFlags.Foreground) != 0, (entry.Flags & SpellEyeCandyFlags.Background) != 0, (entry.Flags & SpellEyeCandyFlags.Underlay) != 0)), $"{number}: {clause.Value(0)} plays");
                Assert.AreEqual(SpellEyeCandyFlags.None, entry.Flags & (SpellEyeCandyFlags.AutoScale | SpellEyeCandyFlags.Forever), $"{number}: {clause.Value(0)} has no body scale and does not loop");
                (plays.TryGetValue(number, out var numbers) ? numbers : plays[number] = []).Add(clause.Value(0));
            }
        }
        var seen = string.Join(" ", plays.Select(p => $"{p.Key}:{string.Join(",", p.Value)}"));
        Console.WriteLine("SPELL-EYE-CANDY-PLAYS|" + seen);
        Assert.AreEqual("1074:622 1110:642 1169:40,42 1864:236 2020:1752 2021:1752 2296:42 2341:42,1200,1201,1202 2346:1200,1201,1202 2403:1752 2630:58 2962:42 30121:350", seen);
    }

    // ARC-SCRIPT-1828 (WE12): the 22 installed scripts that stop a script eye candy (the ground rune tile scripts 2210 to 2230 and the heartbeat 2231 of the main map) are admitted whole where their other commands are: the use and placed sets admit 18 of them (ARC-SCRIPT-2041: 21, with the focus kind of the loop for of 2213, 2217 and 2225, every portal in the vicinity, 19; ARC-SCRIPT-2248: all 22, with toggle state, 56, of 2221 at line 18) and the dying set all 22
    // (the dialog set, which no installed stop script is attached to, admits none of them).
    [TestMethod, TestCategory("RealData")]
    public void The_installed_scripts_that_stop_script_eye_candy_are_admitted_whole_where_their_other_commands_are()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in stop eye-candy check; this is not a synthetic pass.");
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        var opened = ContentStack.Open(discovery.Plan!);
        Assert.AreEqual(ContentStackStatus.Ready, opened.Status, opened.Detail);
        using var content = ScriptContent.Over(opened.Stack!);
        var sets = new (string Name, ScrAdmissionSet Set)[] { ("dialog", AreaScriptHost.Admission), ("use", AreaUseScriptHost.Admission), ("placed", AreaUseScriptHost.Admission),
            ("heartbeat", AreaUseScriptHost.Admission), ("dying", AreaUseScriptHost.Admission) };
        var counts = sets.ToDictionary(s => s.Name, _ => 0);
        var withStop = new List<int>();
        var refusedByUse = new List<string>();
        var heartbeat = new List<int>();
        foreach (var number in Enumerable.Range(0, ScrCatalogue.MaxScriptNumber + 1))
        {
            if (content.Script(number) is not { Status: ScriptContentStatus.Read, Program: { } program }) continue;
            if (!program.Lines.Any(l => l.OnTrue.Type == ScrCatalogue.Action.StopScriptEyeCandy || l.OnFalse.Type == ScrCatalogue.Action.StopScriptEyeCandy)) continue;
            withStop.Add(number);
            foreach (var (name, set) in sets)
            {
                var result = ScrAdmission.Admit(program, set);
                if (result.IsAdmitted) { counts[name]++; if (name == "heartbeat") heartbeat.Add(number); }
                else if (name == "use") refusedByUse.Add($"{number}:{result.Refusal!.Code}@{result.Refusal.Line}/{result.Refusal.Type}/{result.Refusal.Kind}");
            }
        }
        Console.WriteLine($"STOP-EYE-CANDY-ADMISSION|scripts {withStop.Count}|admitted whole: " + string.Join(", ", counts.Select(c => $"{c.Key} {c.Value}")) + "|use refused: " + string.Join(" ", refusedByUse));
        Assert.AreEqual(22, withStop.Count);
        Assert.AreEqual((0, 22, 22, 22), (counts["dialog"], counts["use"], counts["placed"], counts["dying"]));
        Assert.AreEqual(22, heartbeat.Count, "the event set admits every one");
        Assert.AreEqual(0, refusedByUse.Count, "the use set refuses none of them: " + string.Join(" ", refusedByUse));
    }

    // ARC-SCRIPT-2321 (AS3, issue #2321 census of #2262): the two installed roots that wait on the focus kind any scenery in the vicinity (16): the tile script 2561 (20 tile sites on the k'na tha map) is admitted whole by the
    // placed set; the script 1734 (the destroy point 2 and the bust point 30 of the main map) is admitted whole by the event set.
    [TestMethod, TestCategory("RealData")]
    public void The_installed_scripts_that_loop_over_any_scenery_are_freed_by_the_focus_kind_in_the_hosts_that_run_them()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in any-scenery check; this is not a synthetic pass.");
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        var opened = ContentStack.Open(discovery.Plan!);
        Assert.AreEqual(ContentStackStatus.Ready, opened.Status, opened.Detail);
        using var content = ScriptContent.Over(opened.Stack!);
        static ScrAdmissionSet WithS64Types(ScrAdmissionSet host) => new(host.Id + "+S64-types", ScrAdmissionSet.S64.Conditions, ScrAdmissionSet.S64.Actions, host.ValueKinds, host.FocusKinds, counterIndexWraps: true);
        foreach (var (number, name, set) in new (int, string, ScrAdmissionSet)[] { (2561, "placed", AreaUseScriptHost.Admission), (1734, "event", WithS64Types(AreaUseScriptHost.Admission)) })
        {
            Assert.IsTrue(content.Script(number) is { Status: ScriptContentStatus.Read, Program: { } }, $"script {number} is installed");
            var program = content.Script(number).Program!;
            var result = ScrAdmission.Admit(program, set);
            Console.WriteLine($"ANY-SCENERY-ADMISSION|script {number}|{name}|admitted {result.IsAdmitted}|" + (result.Refusal is { } r ? $"{r.Code}@{r.Line}/{r.Type}/{r.Kind}" : "-"));
            Assert.IsTrue(result.IsAdmitted, $"{number} by the {name} set: {result.Refusal?.Code}@{result.Refusal?.Line}/{result.Refusal?.Type}/{result.Refusal?.Kind}");
            Assert.IsFalse(ScrAdmission.Admit(program, ScrAdmissionSet.S61).IsAdmitted, $"{number} is refused without kind 16");
        }
        var bust = ScrAdmission.Admit(content.Script(1734).Program!, AreaUseScriptHost.Admission);
        Assert.IsTrue(bust.IsAdmitted, $"1734 by the event set: {bust.Refusal?.Code}@{bust.Refusal?.Line}/{bust.Refusal?.Type}/{bust.Refusal?.Kind}");
        // ARC-SCRIPT-2501 (BS3): the destroy points (2) of the four installed sceneries that carry one (1734, 1194, 2403, 2560) under the destroy-point set (2560 stops on the focus kind 19, the k'na tha map's own); the container
        // script 2092 (points 2 and 30, destroys the sceneries it loops over) is admitted whole by the bust set, which holds destroy (68).
        foreach (var number in new[] { 1734, 1194, 2403 })
        {
            Assert.IsTrue(content.Script(number) is { Status: ScriptContentStatus.Read, Program: { } }, $"script {number} is installed");
            var point = ScrAdmission.Admit(content.Script(number).Program!, AreaUseScriptHost.Admission);
            Console.WriteLine($"SCENERY-DESTROY-ADMISSION|script {number}|destroy point|admitted {point.IsAdmitted}|{point.Refusal?.Code}@{point.Refusal?.Line}/{point.Refusal?.Type}/{point.Refusal?.Kind}");
            Assert.IsTrue(point.IsAdmitted, $"{number} by the destroy-point set: {point.Refusal?.Code}@{point.Refusal?.Line}/{point.Refusal?.Type}/{point.Refusal?.Kind}");
        }
        var container = ScrAdmission.Admit(content.Script(2092).Program!, AreaUseScriptHost.Admission);
        Console.WriteLine($"SCENERY-DESTROY-ADMISSION|script 2092|bust|admitted {container.IsAdmitted}|{container.Refusal?.Code}@{container.Refusal?.Line}/{container.Refusal?.Type}/{container.Refusal?.Kind}");
        Assert.IsTrue(container.IsAdmitted, $"2092 by the bust set: {container.Refusal?.Code}@{container.Refusal?.Line}/{container.Refusal?.Type}/{container.Refusal?.Kind}");
    }

    // ARC-SCRIPT-2513 (ledger BS3d, issue #2513 of #2501): the container script 2827 (taking-damage point 23, 1 main-map site) loops over every scenery, destroys those that pass condition 20 and attacks the everyone loop; the event set admits it whole.
    [TestMethod, TestCategory("RealData")]
    public void The_container_taking_damage_script_2827_is_admitted_whole_by_the_taking_damage_set()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in taking-damage check; this is not a synthetic pass.");
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        var opened = ContentStack.Open(discovery.Plan!);
        Assert.AreEqual(ContentStackStatus.Ready, opened.Status, opened.Detail);
        using var content = ScriptContent.Over(opened.Stack!);
        Assert.IsTrue(content.Script(2827) is { Status: ScriptContentStatus.Read, Program: { } }, "script 2827 is installed");
        var program = content.Script(2827).Program!;
        var taking = ScrAdmission.Admit(program, AreaUseScriptHost.Admission);
        Console.WriteLine($"TAKING-DAMAGE-ADMISSION|script 2827|taking damage|admitted {taking.IsAdmitted}|{taking.Refusal?.Code}@{taking.Refusal?.Line}/{taking.Refusal?.Type}/{taking.Refusal?.Kind}");
        Assert.IsTrue(taking.IsAdmitted, $"2827 by the taking-damage set: {taking.Refusal?.Code}@{taking.Refusal?.Line}/{taking.Refusal?.Type}/{taking.Refusal?.Kind}");
    }
}
