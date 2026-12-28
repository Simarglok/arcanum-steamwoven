using Arcanum.Data.Magic;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Magic;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-DEV-143 (MIG13 S9b): the overlay host over a session: eye candy and the hover are runs of the table that the frame step hands to the host, on the animation clock.</summary>
[TestClass]
public sealed class AreaEyeCandyHostTests
{
    private const string Hero = SessionSpellCaster.Hero;
    private const SpellEyeCandyFlags Fore = SpellEyeCandyFlags.Foreground | SpellEyeCandyFlags.Animates;

    private sealed class Fixture : IDisposable
    {
        public GameSessionOwner Session { get; } = ConversationSessionFixture.Create();
        public AreaEyeCandyHost Host { get; }
        public FrameStep Step { get; }
        public EyeCandyFacts? Facts = new(4, 2, 100, 0, true, true);
        public Dictionary<int, SpellEyeCandyEntry> Entries = new()
        {
            [10] = new(0x1000, Fore, -1, null, (0, 0, 0), 0),
            [11] = new(0x1100, Fore | SpellEyeCandyFlags.Forever, -1, null, (0, 0, 0), 0),
            [12] = new(0x1200, SpellEyeCandyFlags.Foreground, -1, null, (0, 0, 0), 0),
            [13] = new(0x1300, SpellEyeCandyFlags.Background | SpellEyeCandyFlags.Animates, -1, null, (0, 0, 0), 0),
            [14] = new(0x1400, SpellEyeCandyFlags.Underlay | SpellEyeCandyFlags.Animates, -1, null, (0, 0, 0), 0),
        };

        public Fixture()
        {
            Host = new AreaEyeCandyHost(Session, i => Entries.GetValueOrDefault(i), (art, parts) => Facts, (low, high) => low);
            Step = new FrameStep(Session, AreaAiTestSteps.NoAi) { GoalSteps = new AreaGoalStepRouter(() => null, new AreaAiGoalSteps(() => null), null, null, null, null, () => Host) };
        }

        public void Run(long ms) { for (long t = 0; t < ms; t += 20) Step.AdvanceHost(20); }
        public int Runs => Session.QueryGoals().InUseCount;
        public void Dispose() => Session.Dispose();
    }

    // ARC-SCRIPT-3901 (WE14): the add returns before the sound when a list the parts go to is full, whether the entry animates or not; an entry that starts no run and finds its places free still sounds.
    [TestMethod]
    public void A_script_play_the_owner_has_no_free_place_for_sounds_nothing()
    {
        using var f = new Fixture();
        f.Entries[1] = new(0x2100, Fore, 207, null, (0, 0, 0), 0);
        f.Entries[2] = new(0x2200, SpellEyeCandyFlags.Foreground, 55, null, (0, 0, 0), 0);
        f.Entries[3] = new(0x2300, SpellEyeCandyFlags.Underlay, 56, null, (0, 0, 0), 0);
        for (var i = 0; i < AreaEyeCandyHost.ForegroundPlaces; i++)
        {
            Assert.IsTrue(f.Host.PlaySpellSounded(Hero, 1).Started, $"place {i}");
            f.Run(40);
        }
        var full = f.Host.PlaySpellSounded(Hero, 1);
        Assert.AreEqual((false, -1), (full.Started, full.Sound));
        Assert.AreEqual(-1, f.Host.PlaySpellSounded(Hero, 2).Sound, "a static entry of the full list sounds nothing too");
        Assert.AreEqual(56, f.Host.PlaySpellSounded(Hero, 3).Sound, "a static entry with a free place installs nothing and sounds once");
    }

    [TestMethod]
    public void An_eye_candy_is_an_overlay_run_that_shows_after_its_begin_and_is_gone_at_frames_times_pace()
    {
        using var f = new Fixture();
        Assert.IsTrue(f.Host.Play(Hero, 10, 0, 7));
        Assert.AreEqual(GoalType.EyeCandy, f.Session.QueryGoals().RunsOf(Hero).Single().Bottom.Goal);
        Assert.AreEqual(0, f.Host.Shown().Count(), "not begun yet");
        f.Run(40);
        var shown = f.Host.Shown().Single();
        Assert.AreEqual((Hero, 0, 7, 0x1000u), (shown.Owner, shown.Eye.Frame, shown.Eye.Tag, shown.Eye.Art));
        f.Run(200);
        Assert.IsTrue(f.Host.Shown().Single().Eye.Frame is >= 1 and <= 3, "one frame a pace");
        f.Run(400);
        Assert.AreEqual(0, f.Runs, "the goal popped");
        Assert.AreEqual(0, f.Host.Shown().Count());
        Assert.IsTrue(f.Host.Steps >= 5);
    }

    [TestMethod]
    public void The_destroy_flag_runs_goal_32_after_the_callback_and_the_last_frame_and_not_after_an_interrupt()
    {
        // ARC-MAGIC-5821 (DZ2, DZ8): play flags callback and destroy, as Disintegrate's.
        using var f = new Fixture();
        Assert.IsTrue(f.Host.Play("npc:a", 10, AiExecutorRules.PlayCallback | AiExecutorRules.PlayDestroy, 7));
        CollectionAssert.AreEqual(new[] { GoalType.DestroyObject, GoalType.EyeCandyCallback }, f.Session.QueryGoals().RunsOf("npc:a").Single().Frames.Select(g => g.Goal).ToArray());
        f.Run(300);
        CollectionAssert.AreEqual(new[] { (7, 3) }, f.Host.Callbacks);
        Assert.AreEqual(0, f.Host.Destroys.Count, "the eye candy still plays");
        f.Run(400);
        CollectionAssert.AreEqual(new[] { "npc:a" }, f.Host.Destroys);
        Assert.AreEqual(0, f.Runs);
        Assert.IsTrue(f.Host.Play("npc:b", 10, AiExecutorRules.PlayDestroy, 8));
        f.Run(60);
        Assert.IsTrue(f.Session.InterruptGoal(f.Session.QueryGoals().RunsOf("npc:b").Single().Handle, GoalInterruptRules.MaxLevel).Succeeded);
        f.Run(600);
        CollectionAssert.AreEqual(new[] { "npc:a" }, f.Host.Destroys, "an interrupted eye candy destroys nothing");
    }

    // ARC-MAGIC-5821 (MG51, owner decision 2026-12-25): the hero leaves the map while the effect plays.
    [TestMethod]
    public void Leaving_the_map_finishes_the_destroy_in_steamwoven_and_loses_it_in_the_original()
    {
        foreach (var mode in new[] { RuleMode.Steamwoven, RuleMode.Original })
        {
            using var f = new Fixture();
            f.Session.SelectRules(mode);
            Assert.IsTrue(f.Host.Play("npc:a", 10, AiExecutorRules.PlayCallback | AiExecutorRules.PlayDestroy, 7));
            Assert.IsTrue(f.Host.Play("npc:b", 11, 0, 8), "another eye candy is not touched");
            f.Run(60);
            var expected = mode == RuleMode.Steamwoven ? new[] { "npc:a" } : [];
            Assert.AreEqual(expected.Length, f.Host.FinishDestroysBeforeLeaving());
            CollectionAssert.AreEqual(expected, f.Host.Destroys, $"{mode}");
            Assert.AreEqual(2 - expected.Length, f.Runs);
            Assert.AreEqual(0, f.Host.FinishDestroysBeforeLeaving(), "once");
        }
    }

    // ARC-MAGIC-5821: goal 32 ran in the frame of the map change, before the viewer took it: both modes still hand the owner out at the leaving, and the next map never sees it.
    [TestMethod]
    public void A_destroy_that_ran_in_the_frame_of_the_map_change_is_still_handed_out_and_not_kept_for_the_next_map()
    {
        foreach (var mode in new[] { RuleMode.Steamwoven, RuleMode.Original })
        {
            using var f = new Fixture();
            f.Session.SelectRules(mode);
            Assert.IsTrue(f.Host.Play("npc:a", 10, AiExecutorRules.PlayDestroy, 7));
            f.Run(700);
            Assert.AreEqual(0, f.Runs);
            Assert.AreEqual(0, f.Host.FinishDestroysBeforeLeaving());
            CollectionAssert.AreEqual(new[] { "npc:a" }, f.Host.Destroys, $"{mode}");
            f.Host.LeaveMap();
            Assert.AreEqual(0, f.Host.Destroys.Count, $"{mode}");
        }
    }

    [TestMethod]
    public void An_add_with_a_rotation_writes_it_into_the_runs_art_and_a_rotation_of_0_leaves_the_entrys_art()
    {
        // ARC-RENDER-2011 (0x4CCF70 → 0x502930): the request's art modifier, an attacker's facing, turns the eye candy's art; 0 leaves it.
        using var f = new Fixture();
        var art = EyeCandyArt.Make(5, 0, 0, false, 0, 0, 0)!.Value;
        f.Entries[16] = new(art, Fore, -1, null, (0, 0, 0), 0);
        Assert.IsTrue(f.Host.Play(Hero, 16, 0, 1, null, 2, 5));
        f.Run(40);
                Assert.AreEqual(5, EyeCandyArt.Rotation(f.Host.Shown().Single().Eye.Art));
        Assert.IsTrue(f.Host.Play(Hero, 16, 0, 1, null, 2, 0));
        f.Run(40);
        Assert.AreEqual(art, f.Host.Shown().Single(s => s.Eye.Art == art).Eye.Art, "rotation 0 keeps the entry's own art");
        Assert.AreEqual(2, f.Host.Shown().Count(), "both stand (the limit 2 counts the art number, not the rotation)");
    }

    [TestMethod]
    public void An_entry_that_does_not_animate_or_has_no_foreground_or_underlay_plays_nothing()
    {
        using var f = new Fixture();
        Assert.IsFalse(f.Host.Play(Hero, 13, 0, 1), "a background only");
        Assert.IsFalse(f.Host.Play(Hero, 99, 0, 1), "no entry");
        f.Entries[15] = new(0x1500, SpellEyeCandyFlags.Foreground, -1, null, (0, 0, 0), 0);
        Assert.IsFalse(f.Host.Play(Hero, 15, 0, 1), "does not animate");
        Assert.AreEqual(0, f.Runs);
        Assert.IsTrue(f.Host.Play(Hero, 14, 0, 1), "an underlay");
    }

    [TestMethod]
    public void The_goal_follows_the_play_flags_and_a_looping_entry_loops_until_a_remove_ends_its_goal_45()
    {
        using var f = new Fixture();
        Assert.IsTrue(f.Host.Play(Hero, 11, 0, 5));
        Assert.IsTrue(f.Host.Play(Hero, 10, AiExecutorRules.PlayCallback, 5));
        f.Run(2_000);
        Assert.AreEqual(1, f.Runs, "the callback one ended, the looping one goes on");
        Assert.AreEqual(1, f.Host.Shown().Count());
        Assert.AreEqual(0, f.Host.Remove(Hero, 11, 6, false), "another tag is left");
        Assert.AreEqual(0, f.Host.Remove(Hero, 12, 5, false), "another entry is left");
        Assert.AreEqual(1, f.Host.Remove(Hero, 11, 6, true), "no_id takes any tag");
        Assert.AreEqual(0, f.Host.Shown().Count());
        Assert.AreEqual((5, 3), f.Host.Callbacks.Single(), "the callback eye candy called back once (tag 5, phase 3)");
        Assert.IsTrue(f.Host.Play(Hero, 11, 0, 5));
        Assert.AreEqual(1, f.Host.Remove(Hero, 11, 5, false));
    }

    [TestMethod]
    public void A_looping_entry_played_as_a_callback_goal_is_not_found_by_a_remove()
    {
        using var f = new Fixture();
        Assert.IsTrue(f.Host.Play(Hero, 11, AiExecutorRules.PlayCallback, 5));
        f.Run(500);
        Assert.AreEqual(0, f.Host.Remove(Hero, 11, 5, true), "the remove walks goal-45 runs only (GT71)");
        Assert.AreEqual(1, f.Host.Shown().Count());
        Assert.AreEqual(1, f.Host.EndTagged(5), "the host's own end by tag still reaches it");
    }

    [TestMethod]
    public void A_queued_eye_candy_begins_in_the_places_the_one_before_it_freed()
    {
        using var f = new Fixture();
        for (var i = 0; i < 6; i++) Assert.IsTrue(f.Host.Play(Hero, 11, 0, 30 + i));
        f.Run(60);
        Assert.AreEqual(6, f.Host.Shown().Count());
        Assert.IsTrue(f.Host.Play(Hero, 10, 0, 40));
        Assert.IsTrue(f.Host.Play(Hero, 10, AiExecutorRules.PlayStack, 41));
        f.Run(60);
        Assert.AreEqual(7, f.Host.Shown().Count(), "the first of the pair is the seventh place");
        f.Run(500);
        Assert.AreEqual(7, f.Host.Shown().Count(), "the queued one took the place its predecessor freed (it did not count it)");
        Assert.AreEqual(1, f.Host.Shown().Count(s => s.Eye.Tag == 41));
    }

    private static string Places(AreaEyeCandyHost host, string owner = Hero) =>
        string.Join(' ', host.Shown().Where(s => s.Owner == owner).OrderBy(s => s.Eye.Tag).Select(s => $"{s.Eye.Tag}:{s.Places.Foreground},{s.Places.Background},{s.Places.Underlay}"));

    // Ledger R6439-2: each part takes the first free place of its own list at the begin; a place is free again when its effect has ended.
    [TestMethod]
    public void An_effect_takes_the_first_free_place_of_each_list_also_one_an_ended_effect_left()
    {
        using var f = new Fixture();
        f.Entries[20] = new(0x2000, Fore | SpellEyeCandyFlags.Background | SpellEyeCandyFlags.Forever, -1, null, (0, 0, 0), 0);
        f.Entries[21] = new(0x2100, SpellEyeCandyFlags.Underlay | SpellEyeCandyFlags.Animates | SpellEyeCandyFlags.Forever, -1, null, (0, 0, 0), 0);
        foreach (var (entry, tag) in new[] { (11, 1), (20, 2), (21, 3) }) { Assert.IsTrue(f.Host.Play(Hero, entry, 0, tag)); f.Run(40); }
        Assert.IsTrue(f.Host.Play("npc:other", 11, 0, 9)); f.Run(40);
        Assert.AreEqual("1:0,-1,-1 2:1,0,-1 3:-1,-1,0", Places(f.Host));
        Assert.AreEqual("9:0,-1,-1", Places(f.Host, "npc:other"));
        Assert.AreEqual(1, f.Host.Remove(Hero, 11, 1, anyTag: false));
        Assert.IsTrue(f.Host.Play(Hero, 20, 0, 4)); f.Run(40);
        Assert.AreEqual("2:1,0,-1 3:-1,-1,0 4:0,1,-1", Places(f.Host), "the third foreground is in the place the first left, its background behind the second's");
        f.Run(2000);
        Assert.AreEqual("2:1,0,-1 3:-1,-1,0 4:0,1,-1", Places(f.Host), "a looping effect keeps its places over its rounds");
        // R6439-4: nothing of it is saved; a host of a loaded session gives places in the order of the goal table.
        var loaded = new AreaEyeCandyHost(f.Session, i => f.Entries.GetValueOrDefault(i), (art, parts) => f.Facts);
        CollectionAssert.AreEqual(new[] { 0, 1 }, loaded.Shown().Where(s => s.Owner == Hero && s.Parts.Foreground).OrderBy(s => s.Handle.Slot).Select(s => s.Places.Foreground).ToArray());
    }

    // Ledger R6439-3 and R6439-5: the run searches once, so a queued effect begins in the places that were free at its add, even when a lower one is free by then.
    [TestMethod]
    public void A_queued_eye_candy_begins_in_the_place_that_was_free_when_it_was_queued()
    {
        using var f = new Fixture();
        Assert.IsTrue(f.Host.Play(Hero, 11, 0, 1)); f.Run(40);
        Assert.IsTrue(f.Host.Play(Hero, 10, 0, 2));
        Assert.IsTrue(f.Host.Play(Hero, 10, AiExecutorRules.PlayStack, 3)); f.Run(40);
        Assert.AreEqual("1:0,-1,-1 2:1,-1,-1", Places(f.Host));
        Assert.AreEqual(1, f.Host.Remove(Hero, 11, 1, anyTag: false));
        f.Run(500);
        Assert.AreEqual("3:1,-1,-1", Places(f.Host));
        Assert.IsTrue(f.Host.Play(Hero, 11, 0, 4)); f.Run(40);
        Assert.AreEqual("3:1,-1,-1 4:0,-1,-1", Places(f.Host), "a later one lies over it");
    }

    [TestMethod]
    public void A_queued_eye_candy_whose_place_another_took_goes_to_the_first_free_one()
    {
        using var f = new Fixture();
        Assert.IsTrue(f.Host.Play(Hero, 11, 0, 1)); f.Run(40);
        Assert.IsTrue(f.Host.Play(Hero, 10, 0, 2)); f.Run(40);
        // The effect before it has begun, so the free place is 2; a third effect takes it before the queued one begins.
        Assert.IsTrue(f.Host.Play(Hero, 10, AiExecutorRules.PlayStack, 3));
        Assert.IsTrue(f.Host.Play(Hero, 11, 0, 4)); f.Run(40);
        Assert.AreEqual("1:0,-1,-1 2:1,-1,-1 4:2,-1,-1", Places(f.Host));
        f.Run(340);
        Assert.AreEqual("1:0,-1,-1 3:1,-1,-1 4:2,-1,-1", Places(f.Host), "nothing is lost");
    }

    [TestMethod]
    public void The_goal_46_and_the_fire_goal_run_through_the_same_host()
    {
        using var f = new Fixture();
        Assert.IsTrue(f.Host.Play(Hero, 10, AiExecutorRules.PlayReverse, 1));
        Assert.IsTrue(f.Host.Play(Hero, 10, AiExecutorRules.PlayFireDamage, 2));
        f.Run(60);
        var frames = f.Host.Shown().ToDictionary(s => s.Goal, s => s.Eye.Frame);
        Assert.AreEqual(3, frames[GoalType.EyeCandyReverse], "a reverse eye candy starts on its last frame");
        Assert.AreEqual(0, frames[GoalType.EyeCandyFireDamage]);
        Assert.IsTrue(f.Host.FireDamages >= 1, "the begin burns");
    }

    [TestMethod]
    public void An_add_with_a_limit_is_refused_once_more_than_that_many_foreground_eye_candies_stand_on_the_owner()
    {
        // ARC-RENDER-1794 (0x4CCF70, the damage effect's limit 3): the loop over the owner's foreground list gives up at the first eye candy that goes past the limit, so a fourth one plays and a fifth does not.
        using var f = new Fixture();
        for (var i = 0; i < 4; i++)
        {
            Assert.IsTrue(f.Host.Play(Hero, 11, 0, -1, null, 3), $"copy {i}: {i} stand on the owner");
            f.Run(60);
        }
        Assert.AreEqual(4, f.Host.Shown().Count());
        var skipped = f.Host.Skipped;
        Assert.IsFalse(f.Host.Play(Hero, 11, 0, -1, null, 3), "four stand: past the limit");
        Assert.AreEqual(skipped + 1, f.Host.Skipped);
        Assert.IsTrue(f.Host.Play(Hero, 11, 0, -1), "no limit: a copy is allowed up to the seven places");
        Assert.IsTrue(f.Host.Play("sector:1:1", 11, 0, -1, null, 3), "another object's list is its own");
        f.Run(60);
        Assert.IsTrue(f.Host.Play(Hero, 14, 0, -1, null, 3), "an entry with no foreground part is not counted against the limit");
        // The count is of the same art number (0x502710): four eye candies of another art do not stop an entry of a new one (the foreground list holds 7).
        using var g = new Fixture();
        g.Entries[15] = new(0x1500 | 0x80000, Fore, -1, null, (0, 0, 0), 0);
        for (var i = 0; i < 4; i++) Assert.IsTrue(g.Host.Play(Hero, 11, 0, -1), $"other art {i}");
        g.Run(60);
        for (var i = 0; i < 3; i++) { Assert.IsTrue(g.Host.Play(Hero, 15, 0, -1, null, 3), $"own art {i}"); g.Run(60); }
    }

    [TestMethod]
    public void A_duplicate_is_refused_with_check_already_and_a_full_list_places_nothing()
    {
        using var f = new Fixture();
        Assert.IsTrue(f.Host.Play(Hero, 11, AiExecutorRules.PlayCheckAlready, 3));
        Assert.IsFalse(f.Host.Play(Hero, 11, AiExecutorRules.PlayCheckAlready, 3), "the same art and tag");
        Assert.IsTrue(f.Host.Play(Hero, 11, AiExecutorRules.PlayCheckAlready, 4), "another tag");
        Assert.IsTrue(f.Host.Play(Hero, 11, 0, 3), "without the flag a copy is allowed");
        f.Run(60);
        for (var i = 0; i < 4; i++) Assert.IsTrue(f.Host.Play(Hero, 11, 0, 10 + i), $"copy {i}");
        f.Run(60);
        Assert.AreEqual(7, f.Host.Shown().Count());
        Assert.IsFalse(f.Host.Play(Hero, 11, 0, 99), "7 foreground places are taken");
        Assert.IsFalse(f.Host.PlacesFree(Hero, new EyeCandyParts(true, false, false)));
        Assert.IsTrue(f.Host.PlacesFree(Hero, new EyeCandyParts(false, false, true)), "the underlay list is its own");
        Assert.IsTrue(f.Host.PlacesFree("sector:1:1", new EyeCandyParts(true, false, false)), "another object's");
        Assert.IsTrue(f.Host.Skipped >= 2);
    }

    [TestMethod]
    public void An_eye_candy_with_the_stack_flag_plays_after_the_previous_one()
    {
        using var f = new Fixture();
        Assert.IsTrue(f.Host.Play(Hero, 10, 0, 1));
        Assert.IsTrue(f.Host.Play(Hero, 14, AiExecutorRules.PlayStack, 1));
        var run = f.Session.QueryGoals().RunsOf(Hero).Single();
        Assert.AreEqual(2, run.Frames.Length, "one run holds both");
        f.Run(60);
        Assert.AreEqual(10, f.Host.Shown().Single().Eye.Entry, "the first plays first");
        f.Run(500);
        Assert.AreEqual(14, f.Host.Shown().Single().Eye.Entry, "then the queued one begins");
        f.Run(600);
        Assert.AreEqual(0, f.Runs);
    }

    [TestMethod]
    public void Ending_by_tag_and_losing_all_end_the_runs_at_level_6()
    {
        using var f = new Fixture();
        f.Host.Play(Hero, 11, 0, 21);
        f.Host.Play("sector:1:1", 11, 0, 22);
        f.Host.StartHover(Hero);
        f.Run(60);
        Assert.AreEqual(3, f.Runs);
        Assert.AreEqual(1, f.Host.EndTagged(21));
        Assert.AreEqual(2, f.Runs);
        f.Host.LoseAll();
        Assert.AreEqual(0, f.Runs);
        Assert.AreEqual(0, f.Host.Shown().Count());
    }

    [TestMethod]
    public void The_hover_bobs_ten_pixels_and_ending_it_leaves_the_object_where_it_is()
    {
        using var f = new Fixture();
        Assert.IsTrue(f.Host.StartHover(Hero));
        Assert.IsFalse(f.Host.StartHover(Hero), "an object hovers once");
        f.Run(40);
        Assert.IsTrue(f.Host.HoverOffset(Hero) is -15 or -13, "raised by 15 at the begin; the first bob step follows at once");
        f.Run(1_000);
        var offset = f.Host.HoverOffset(Hero);
        Assert.IsTrue(offset is >= -15 and <= -5, $"the bob stays within 10 pixels: {offset}");
        Assert.AreEqual(1, f.Host.EndHover(Hero));
        f.Run(500);
        Assert.AreEqual(offset, f.Host.HoverOffset(Hero), "an interrupt runs no end node: the offset stays");
        Assert.AreEqual(0, f.Runs);
        Assert.AreEqual(0, f.Host.HoverOffset("sector:1:1"));
    }

    [TestMethod]
    public void An_overlay_run_with_no_host_ends_and_a_foreign_one_is_not_a_scenery_or_door()
    {
        using var f = new Fixture();
        f.Host.Play(Hero, 11, 0, 1);
        var run = f.Session.QueryGoals().RunsOf(Hero).Single();
        var router = new AreaGoalStepRouter(() => null, new AreaAiGoalSteps(() => null), null, null, null, null, () => null);
        Assert.AreEqual(SessionGoalStepAnswer.End, router.StepGoal(run, default));
        Assert.AreEqual(1, router.OverlaysLost);
        Assert.IsTrue(AiExecutorRules.IsObjectRunGoal(run.Bottom.Goal));
    }

    // ---- ARC-MAGIC-5457: the sounds (ledger ES rows) ----

    private static SpellEyeCandyEntry Sounding(uint? art, SpellEyeCandyFlags flags, int sound) => new(art, flags, sound, null, (0, 0, 0), 0);

    [TestMethod]
    public void A_runs_sound_is_asked_once_at_its_begin_and_the_end_cuts_nothing()
    {
        using var f = new Fixture();
        f.Entries[10] = Sounding(0x1000, Fore, 13035);
        Assert.IsTrue(f.Host.Play(Hero, 10, 0, 7));
        Assert.AreEqual(0, f.Host.TakeSounds().Count, "the add of a run only schedules it");
        f.Run(100);
        CollectionAssert.AreEqual(new[] { new EyeCandySound(Hero, 10, 13035) }, f.Host.TakeSounds().ToArray());
        f.Run(2000);
        Assert.AreEqual(0, f.Host.TakeSounds().Count, "once");
        Assert.AreEqual(0, f.Host.LoopSounds().Count());
        Assert.AreEqual(0, f.Host.Shown().Count());
    }

    [TestMethod]
    public void A_looping_entrys_sound_is_held_while_its_run_shows_and_another_host_of_the_session_finds_it_again()
    {
        using var f = new Fixture();
        f.Entries[11] = Sounding(0x1100, Fore | SpellEyeCandyFlags.Forever, 13015);
        Assert.IsTrue(f.Host.Play(Hero, 11, 0, 7));
        Assert.AreEqual(0, f.Host.LoopSounds().Count(), "not before the begin");
        f.Run(100);
        var held = f.Host.LoopSounds().Single();
        Assert.AreEqual((Hero, 11, 13015), (held.Owner, held.Entry, held.Sound));
        CollectionAssert.AreEqual(new[] { held.Run }, f.Host.TakeSoundCycles().ToArray(), "the first begin");
        f.Run(1000);
        Assert.AreEqual(held, f.Host.LoopSounds().Single(), "the same sound over the cycles, not started again");
        CollectionAssert.AreEqual(new[] { held.Run }, f.Host.TakeSoundCycles().ToArray(), "its source moves at a cycle");
        Assert.AreEqual(0, f.Host.TakeSounds().Count, "never a one-shot");
        var loaded = new AreaEyeCandyHost(f.Session, i => f.Entries.GetValueOrDefault(i), (art, parts) => f.Facts);
        Assert.AreEqual(held, loaded.LoopSounds().Single(), "a restored run's sound goes on without a new begin");
        Assert.AreEqual(1, f.Host.Remove(Hero, 11, 7, anyTag: false));
        Assert.AreEqual(0, f.Host.LoopSounds().Count(), "the remove stops it");
        f.Host.Play(Hero, 11, 0, 7);
        f.Run(100);
        Assert.AreEqual(1, f.Host.LoopSounds().Count());
        f.Host.LoseAll();
        Assert.AreEqual(0, f.Host.LoopSounds().Count(), "a map change stops it");
    }

    // ARC-MAGIC-5467 (ledger ES10): the hero's lasting eye candy on the next map: hidden and silent until its first step there, then the whole begin again, once, in the same slots.
    [TestMethod]
    public void A_lasting_eye_candy_begins_again_once_on_the_next_map_and_still_ends_with_its_spell()
    {
        using var f = new Fixture();
        f.Entries[11] = new(0x1100, Fore | SpellEyeCandyFlags.Forever, 13015, 1, (1, 2, 3), 0);
        f.Entries[10] = Sounding(0x1000, Fore, 100);
        Assert.IsTrue(f.Host.Play(Hero, 11, 0, 7));
        Assert.IsTrue(f.Host.Play("npc:left", 11, 0, 8));
        f.Run(300);
        f.Host.Play(Hero, 10, 0, 7);
        f.Run(20);
        var (held, light) = (f.Host.LoopSounds().Single(l => l.Owner == Hero), f.Host.Lights().Single(l => l.Owner == Hero));
        Assert.IsTrue(f.Host.Shown().First(s => s.Owner == Hero).Eye.Frame > 0);
        f.Host.LeaveMap();
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.PlaceActor(f.Session.Version, new(new(2), new(5, 5), Arcanum.Simulation.Movement.NeighborDirection.XPlus)).Disposition);
        Assert.AreEqual((0, 0, 0), (f.Host.Shown().Count(), f.Host.LoopSounds().Count(), f.Host.Lights().Count()), "taken off with the old map");
        Assert.AreEqual(0, f.Host.TakeSounds().Count, "a one-shot of the old map stays silent");
        f.Run(40);
        var shown = f.Host.Shown().Single();
        Assert.AreEqual((Hero, held.Run, 11, 0, 7), (shown.Owner, shown.Handle, shown.Eye.Entry, shown.Eye.Frame, shown.Eye.Tag), "picture from its first frame, once");
        Assert.AreEqual(held, f.Host.LoopSounds().Single());
        Assert.AreEqual(light, f.Host.Lights().Single());
        CollectionAssert.AreEqual(new[] { held.Run }, f.Host.TakeSoundCycles().ToArray(), "one begin");
        f.Run(1000);
        Assert.AreEqual(1, f.Host.Shown().Count());
        Assert.AreEqual(1, f.Host.Remove(Hero, 11, 7, anyTag: false), "the spell's end finds it by its tag");
        Assert.AreEqual((0, 0, 0, 0), (f.Runs, f.Host.Shown().Count(), f.Host.LoopSounds().Count(), f.Host.Lights().Count()));
    }

    [TestMethod]
    public void A_one_shot_nobody_took_is_lost_with_the_runs()
    {
        using var f = new Fixture();
        f.Entries[10] = Sounding(0x1000, Fore, 13035);
        f.Entries[11] = Sounding(0x1100, Fore | SpellEyeCandyFlags.Forever, 13015);
        f.Host.Play(Hero, 10, 0, 7);
        f.Host.Play(Hero, 11, 0, 7);
        f.Run(100);
        f.Host.LoseAll();
        Assert.AreEqual(0, f.Host.TakeSounds().Count, "it does not sound on the next map");
        Assert.AreEqual(0, f.Host.TakeSoundCycles().Count);
    }

    [TestMethod]
    public void A_queued_eye_candy_sounds_at_its_own_begin()
    {
        using var f = new Fixture();
        f.Entries[10] = Sounding(0x1000, Fore, 100);
        f.Entries[14] = Sounding(0x1400, SpellEyeCandyFlags.Underlay | SpellEyeCandyFlags.Animates, 200);
        Assert.IsTrue(f.Host.Play(Hero, 10, 0, 7));
        Assert.IsTrue(f.Host.Play(Hero, 14, AiExecutorRules.PlayStack, 7));
        f.Run(100);
        CollectionAssert.AreEqual(new[] { 100 }, f.Host.TakeSounds().Select(s => s.Sound).ToArray());
        f.Run(1000);
        CollectionAssert.AreEqual(new[] { 200 }, f.Host.TakeSounds().Select(s => s.Sound).ToArray());
    }

    [TestMethod]
    public void An_entry_without_a_run_sounds_at_once_and_a_refused_add_does_not()
    {
        using var f = new Fixture();
        f.Entries[12] = Sounding(0x1200, SpellEyeCandyFlags.Foreground, 300);
        f.Entries[15] = Sounding(null, SpellEyeCandyFlags.None, 400);
        Assert.IsFalse(f.Host.Play(Hero, 12, 0, 7));
        Assert.IsFalse(f.Host.Play(Hero, 15, 0, 7));
        CollectionAssert.AreEqual(new[] { 300, 400 }, f.Host.TakeSounds().Select(s => s.Sound).ToArray());
        for (var i = 0; i < AreaEyeCandyHost.ForegroundPlaces; i++) f.Host.Play(Hero, 11, 0, i);
        f.Run(100);
        f.Host.TakeSounds();
        Assert.IsFalse(f.Host.Play(Hero, 12, 0, 7), "the foreground list is full");
        Assert.IsFalse(f.Host.CastSound(Hero, 2), "and so for a cast: entry 12 is spell 2's");
        Assert.AreEqual(0, f.Host.TakeSounds().Count);
        Assert.IsFalse(f.Host.Play(Hero, 15, 0, 7));
        Assert.AreEqual(1, f.Host.TakeSounds().Count, "an entry without art is not refused");
    }

    [TestMethod]
    public void A_cast_sounds_at_once_and_only_once_even_for_a_looping_entry()
    {
        using var f = new Fixture();
        f.Entries[12] = Sounding(0x1200, Fore | SpellEyeCandyFlags.Forever, 13030);
        Assert.IsTrue(f.Host.CastSound(Hero, 2));
        CollectionAssert.AreEqual(new[] { new EyeCandySound(Hero, 12, 13030) }, f.Host.TakeSounds().ToArray());
        Assert.AreEqual(0, f.Host.LoopSounds().Count());
        Assert.IsFalse(f.Host.CastSound(Hero, 90), "no entry");
    }

    [TestMethod]
    public void A_reverse_run_of_the_spell_list_takes_the_eight_of_its_decade_when_a_table_holds_it()
    {
        using var f = new Fixture();
        var script = EyeCandyEntryRef.Make(EyeCandyList.Script, 1)!.Value;
        f.Entries[10] = Sounding(0x1000, Fore, 15015);
        f.Entries[script] = Sounding(0x1000, Fore, 15015);
        int[] Reverse(int entry) { f.Host.Play(Hero, entry, AiExecutorRules.PlayReverse, 7); f.Run(2000); return [.. f.Host.TakeSounds().Select(s => s.Sound)]; }
        CollectionAssert.AreEqual(new[] { 15015 }, Reverse(10), "no table holds 15018");
        f.Host.SoundKnown = id => id == 15018;
        CollectionAssert.AreEqual(new[] { 15018 }, Reverse(10));
        CollectionAssert.AreEqual(new[] { 15015 }, Reverse(script), "the other lists have no such sound");
        f.Host.Play(Hero, 10, 0, 7); f.Run(100);
        Assert.AreEqual(15015, f.Host.TakeSounds().Single().Sound, "a forward run keeps its own");
        Assert.AreEqual(-1, SpellEyeCandyRules.ReverseSound(-1, _ => true));
    }

    // ---- ARC-MAGIC-5760 (ledger R5760-1): the cast eye candy a casting goal holds ----

    private static GoalHandle Casting(Fixture f, string owner, int entry, int node = 2)
    {
        var started = f.Session.StartGoal(new GoalStartRequest(owner, GoalStarters.NoInterrupt,
            new GoalFrame(GoalType.AttemptSpell, Hero) { SpellRun = 3, Node = node, EyeCandy = new(f.Entries[entry].Art!.Value, entry, -1) }), new CastPorts());
        Assert.IsTrue(started.Started, $"{started.Failure}");
        return started.Handle!.Value;
    }

    private sealed class CastPorts : IGoalStartPorts
    {
        public bool GatePasses(GoalStartRequest request) => true;
        public bool Loading => false;
        public bool IsDestroyed(string owner) => false;
    }

    [TestMethod]
    public void A_casting_goal_shows_its_eye_candy_on_its_own_caster_until_the_goal_is_gone()
    {
        using var f = new Fixture();
        Assert.IsFalse(AreaEyeCandyHost.ShowsCast(f.Session));
        // The hero, a map NPC, a companion and a created critter cast at once: each shows its own.
        var casters = new[] { Hero, "npc:mage", "npc:companion", SessionCreatedObject.CritterPrefix + "7" };
        var runs = casters.Select(owner => Casting(f, owner, 10)).ToArray();
        Assert.IsTrue(AreaEyeCandyHost.ShowsCast(f.Session));
        CollectionAssert.AreEquivalent(casters, f.Host.Shown().Select(s => s.Owner).ToArray());
        Assert.IsTrue(f.Host.Shown().All(s => s is { Eye.Entry: 10, Goal: GoalType.AttemptSpell } && s.Parts.Foreground));
        // An eye candy component's remove of the same entry, and the end of every overlay run, are not the casting goal's.
        Assert.AreEqual(0, f.Host.Remove(casters[0], 10, -1, anyTag: true));
        f.Host.LoseAll();
        Assert.AreEqual(4, f.Host.Shown().Count());
        // Dying, a knock-down or a knockback interrupts at level 5; a lower level leaves the cast playing.
        Assert.IsFalse(f.Session.InterruptGoal(runs[0], 3).Succeeded);
        Assert.AreEqual(4, f.Host.Shown().Count());
        Assert.IsTrue(f.Session.InterruptGoal(runs[0], 5).Succeeded);
        CollectionAssert.AreEquivalent(casters[1..], f.Host.Shown().Select(s => s.Owner).ToArray(), "the other casters keep theirs");
        // The hero leaves the map: the casting goals carry nothing over.
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.PlaceActor(f.Session.Version, new(new(2), new(5, 5), Arcanum.Simulation.Movement.NeighborDirection.XPlus)).Disposition);
        Assert.AreEqual(0, f.Host.Shown().Count());
        Assert.IsFalse(AreaEyeCandyHost.ShowsCast(f.Session));
    }

    [TestMethod]
    public void A_casting_goal_that_has_not_begun_or_plays_nothing_shows_nothing()
    {
        using var f = new Fixture();
        Casting(f, "npc:mage", 10, node: 1);
        Assert.IsTrue(f.Session.StartGoal(new GoalStartRequest("npc:other", GoalStarters.NoInterrupt, new GoalFrame(GoalType.AttemptSpell, Hero) { SpellRun = 4, Node = 2 }), new CastPorts()).Started);
        Assert.AreEqual(0, f.Host.Shown().Count());
    }

    [TestMethod]
    public void A_shown_cast_takes_a_place_of_its_caster_and_a_light_slot()
    {
        using var f = new Fixture();
        f.Entries[10] = new(0x1000, Fore, -1, 5, (9, 8, 7), 0);
        var run = Casting(f, "npc:mage", 10);
        var light = f.Host.Lights().Single();
        Assert.AreEqual(("npc:mage", run, 5), (light.Owner, light.Handle, light.ArtNumber));
        f.Entries[11] = new(0x1100, Fore, -1, null, (0, 0, 0), 0);
        for (var i = 0; i < AreaEyeCandyHost.ForegroundPlaces - 1; i++) { Assert.IsTrue(f.Host.Play("npc:mage", 11, 0, i), $"place {i}"); f.Run(20); }
        Assert.IsFalse(f.Host.PlacesFree("npc:mage", new(true, false, false)), "the cast holds the seventh place");
        Assert.IsTrue(f.Session.InterruptGoal(run, GoalInterruptRules.MaxLevel).Succeeded);
        Assert.IsTrue(f.Host.PlacesFree("npc:mage", new(true, false, false)));
        Assert.AreEqual(0, f.Host.Lights().Count(), "the light goes with it");
    }

    [TestMethod]
    public void A_cast_that_started_before_an_effect_begins_has_the_lower_place()
    {
        using var f = new Fixture();
        // Nobody looked at the shown effects between the cast's start and the begin.
        var run = Casting(f, "npc:mage", 10);
        Assert.IsTrue(f.Host.Play("npc:mage", 11, 0, 7)); f.Run(40);
        Assert.AreEqual("-1:0,-1,-1 7:1,-1,-1", Places(f.Host, "npc:mage"));
        Assert.IsTrue(f.Session.InterruptGoal(run, GoalInterruptRules.MaxLevel).Succeeded);
        Casting(f, "npc:mage", 10);
        Assert.AreEqual("-1:0,-1,-1 7:1,-1,-1", Places(f.Host, "npc:mage"), "a later cast is in the place the first left");
    }

    // The add tests the places before it takes one: a cast that shows already, or the one before it in the queue, is not in its own way.
    [TestMethod]
    public void A_cast_does_not_count_itself_against_its_casters_places_and_light_slots()
    {
        using var f = new Fixture();
        const int Spell = 5, Entry = 30;
        f.Entries[Entry] = new(0x1000, Fore, 77, 5, (9, 8, 7), 0);
        f.Entries[11] = new(0x1100, Fore, -1, null, (0, 0, 0), 0);
        for (var i = 0; i < AreaEyeCandyHost.ForegroundPlaces - 1; i++) { Assert.IsTrue(f.Host.Play("npc:mage", 11, 0, i)); f.Run(20); }
        Assert.IsTrue(f.Host.CastFits("npc:mage", Spell));
        var run = Casting(f, "npc:mage", Entry);
        Assert.AreEqual(1, f.Host.Lights().Count());
        Assert.IsTrue(f.Host.CastFits("npc:mage", Spell), "its own place is the last one");
        Assert.IsTrue(f.Host.CastSound("npc:mage", Spell), "so it sounds");
        Assert.IsTrue(f.Session.InterruptGoal(run, GoalInterruptRules.MaxLevel).Succeeded);
        Assert.IsTrue(f.Host.Play("npc:mage", 11, 0, 9));
        f.Run(20);
        Assert.IsFalse(f.Host.CastFits("npc:mage", Spell), "a full list refuses");
        Assert.IsFalse(f.Host.CastSound("npc:mage", Spell));
        var full = new AreaEyeCandyHost(f.Session, i => f.Entries.GetValueOrDefault(i), (art, parts) => f.Facts, savedLightSlots: _ => 0b1111);
        Assert.IsFalse(full.CastFits("npc:other", Spell), "four lights on the caster refuse a lit cast");
    }
}
