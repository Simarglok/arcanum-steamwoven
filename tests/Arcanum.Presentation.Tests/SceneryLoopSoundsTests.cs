using Arcanum.Data.Area;
using Arcanum.Data.Audio;
using Arcanum.Presentation.Audio;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Animation;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Sound;
using Arcanum.World;
using Arcanum.World.Tests;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.World.Tests.AreaCompositionFixture;

namespace Arcanum.Presentation.Tests;

/// <summary>When a looping scenery sounds (ARC-UI-5771, ledger R5771-1 to R5771-7), on synthetic scenery.</summary>
[TestClass]
public sealed class SceneryLoopSoundsTests
{
    private const int Base = 8518;
    private static readonly CellCoord Here = new(92928, 82560);
    // A large source is heard within 1000 / 40 = 25 tiles.
    private static readonly PositionalProfile Profile = new(new(10, 400, 100), new(10, 600, 100), new(10, 1000, 100), new(10, 1399, 100), 20, 300);

    private sealed class Voices : ISceneryLoopVoices
    {
        public Dictionary<string, int> Playing { get; } = new(StringComparer.Ordinal);
        public HashSet<string> Dropped { get; } = new(StringComparer.Ordinal);
        public int Starts { get; private set; }
        public IReadOnlyCollection<string> Voiced => Playing.Keys;
        public bool Sounds(string entity) => Playing.ContainsKey(entity) && !Dropped.Contains(entity);
        public void Start(AreaScenerySound scenery, SoundCue cue, PositionalSize size) { Playing[scenery.Entity] = cue.Id; Dropped.Remove(scenery.Entity); Starts++; }
        public void Stop(string entity) => Playing.Remove(entity);
    }

    private sealed class Fixture : IDisposable
    {
        private readonly bool _ownsSession;
        public GameSessionOwner Session { get; }
        public AreaSceneryHost Host { get; }
        public AreaObjectRecord Row { get; }
        public string Entity { get; }
        public Voices Voices { get; } = new();
        public CellCoord Player = Here;
        public IReadOnlySet<AreaObjectKey>? Off;
        public bool Silent;
        public SoundRuleProfile Rules { get; }
        private readonly SceneryLoopSounds _sounds;
        private readonly FrameStep _step;

        public Fixture(SoundRuleProfile rules, int frames = 1, int sound = Base, GameSessionOwner? session = null)
        {
            Rules = rules;
            _ownsSession = session is null;
            Session = session ?? ConversationSessionFixture.Create();
            Row = Sounding(sound);
            Entity = AreaUseScriptHost.EntityId(Row);
            var visuals = FramesOf(Row, frames);
            Host = new(Session, AreaSceneryAnimation.Create(AreaScenePlan.Create([], [Row], visuals), [Row], visuals), () => Player);
            _sounds = new(Voices);
            _step = new FrameStep(Session, AreaAiTestSteps.NoAi) { GoalSteps = new AreaGoalStepRouter(() => null, new AreaAiGoalSteps(() => null), null, null, null, () => Host) };
        }

        /// <summary>The viewer's frame: the loops step, then the sounds are decided.</summary>
        public void Run(long ms = 40)
        {
            for (long t = 0; t < ms; t += 20) { _step.AdvanceHost(20); Host.TakeChanged(); _sounds.StopEnded(Host); _sounds.Tick(Host, Player, Off, Profile, Rules, Silent); }
        }

        /// <summary>The start of a journey stops every sound (the viewer's StartTravelMusic).</summary>
        public void Journey() { Silent = true; Voices.Playing.Clear(); }
        /// <summary>The landing opens the map: the old loops are given up and a new host begins them.</summary>
        public void Land() { Silent = false; Host.LoseAll(); _sounds.Reset(); Host.Start(); }
        /// <summary>The session refused the landing: the host stays.</summary>
        public void RefuseLanding() { Silent = false; _sounds.BeginAgain(); }

        public void Dispose() { if (_ownsSession) Session.Dispose(); }
    }

    private static AreaObjectRecord Sounding(int sound)
    {
        var row = Body(0);
        var fields = row.EffectiveFields.Append(new AreaFieldValue(32, AreaPresence.Value, AreaValueOrigin.Prototype, sound, [], null)).ToArray();
        return row with { EffectiveFields = fields };
    }

    private static AreaVisualRecord[] FramesOf(AreaObjectRecord row, int frames)
    {
        var body = Visual(row, 40, 70, 20, 60) with { FrameCount = frames, FramesPerSecond = 8 };
        return [body, .. Enumerable.Range(1, frames - 1).Select(frame => body with
        {
            Key = body.Key with { Layer = AreaLayerKind.SceneryFrame, SparseIndex = frame }, RawArt = body.RawArt | ((uint)frame << 14), LookupArt = body.LookupArt | ((uint)frame << 14), Frame = frame,
        })];
    }

    private static CellCoord Away(int tiles) => new(Here.X + tiles, Here.Y);
    private static IEnumerable<object[]> BothModes => [[SoundRuleProfile.Original], [SoundRuleProfile.Steamwoven]];

    [TestMethod, DynamicData(nameof(BothModes))]
    public void A_scenery_of_one_frame_with_a_sound_base_loops_for_its_sound_and_draws_nothing(SoundRuleProfile rules)
    {
        using var f = new Fixture(rules);
        Assert.AreEqual(1, f.Host.Start());
        f.Host.TakeChanged();
        f.Run(1000);
        Assert.AreEqual(Base + 2, f.Voices.Playing[f.Entity], "the base + 2");
        Assert.AreEqual(1, f.Voices.Starts, "one voice");
        Assert.AreEqual(1, f.Host.Running);
        Assert.AreEqual((0, 0L), (f.Host.LoopOf(f.Entity)!.Loop.Frame, f.Host.FramesStepped), "nothing to draw again");
    }

    [TestMethod]
    public void A_scenery_of_one_frame_without_a_sound_base_has_no_loop()
    {
        using var f = new Fixture(SoundRuleProfile.Steamwoven, sound: 0);
        Assert.AreEqual(0, f.Host.Start());
        f.Run();
        Assert.AreEqual(0, f.Voices.Starts);
    }

    [TestMethod]
    public void The_sound_follows_the_distance_in_Steamwoven_and_only_the_begin_decides_in_the_original()
    {
        using var far = new Fixture(SoundRuleProfile.Steamwoven) { Player = Away(26) };
        far.Host.Start(); far.Run();
        Assert.AreEqual(0, far.Voices.Playing.Count, "beyond the range");
        far.Player = Away(25); far.Run();
        Assert.AreEqual(1, far.Voices.Playing.Count, "the player walked up to it");
        far.Player = Away(26); far.Run();
        Assert.AreEqual(0, far.Voices.Playing.Count, "and away");

        using var original = new Fixture(SoundRuleProfile.Original) { Player = Away(26) };
        original.Host.Start(); original.Run();
        original.Player = Here; original.Run();
        Assert.AreEqual(0, original.Voices.Starts, "it began too far away and stays silent");
        using var near = new Fixture(SoundRuleProfile.Original);
        near.Host.Start(); near.Run();
        near.Player = Away(200); near.Run();
        Assert.AreEqual(1, near.Voices.Playing.Count, "a voice that began goes on");
    }

    [TestMethod]
    public void A_scenery_switched_off_falls_silent_in_Steamwoven_and_sounds_on_in_the_original()
    {
        foreach (var (rules, left) in new[] { (SoundRuleProfile.Steamwoven, 0), (SoundRuleProfile.Original, 1) })
        {
            using var f = new Fixture(rules, frames: 4);
            f.Host.Start(); f.Run();
            f.Off = new HashSet<AreaObjectKey> { f.Row.Key }; f.Run();
            Assert.AreEqual(left, f.Voices.Playing.Count, rules.Name);
            f.Off = new HashSet<AreaObjectKey>(); f.Run();
            Assert.AreEqual((1, 2 - left), (f.Voices.Playing.Count, f.Voices.Starts), rules.Name + ": switched on again");
        }
    }

    [TestMethod, DynamicData(nameof(BothModes))]
    public void A_scenery_that_is_off_when_its_loop_begins_sounds_when_it_is_switched_on(SoundRuleProfile rules)
    {
        using var f = new Fixture(rules, frames: 4);
        f.Off = new HashSet<AreaObjectKey> { f.Row.Key };
        f.Host.Start(); f.Run();
        Assert.AreEqual(0, f.Voices.Starts, "a street lamp by day");
        f.Off = new HashSet<AreaObjectKey>(); f.Run();
        Assert.AreEqual(1, f.Voices.Playing.Count, "in the evening");
    }

    [TestMethod, DynamicData(nameof(BothModes))]
    public void No_loop_starts_during_a_journey_and_the_loops_come_back_after_it(SoundRuleProfile rules)
    {
        foreach (var refused in new[] { false, true })
        {
            // A night fire by day: its loop began switched off, and the evening falls during the journey.
            using var night = new Fixture(rules, frames: 4);
            night.Off = new HashSet<AreaObjectKey> { night.Row.Key };
            night.Host.Start(); night.Run();
            // A fire that sounds before the journey.
            using var fire = new Fixture(rules, frames: 4);
            fire.Host.Start(); fire.Run();
            Assert.AreEqual((0, 1), (night.Voices.Starts, fire.Voices.Starts), "before the journey");

            foreach (var f in new[] { night, fire })
            {
                f.Journey(); f.Run();
                f.Off = new HashSet<AreaObjectKey>(); // 18:00: another set, nothing is off
                f.Run();
                Assert.AreEqual(0, f.Voices.Playing.Count, "the journey's song sounds alone");
                if (refused) f.RefuseLanding(); else f.Land();
                f.Run();
                Assert.AreEqual(1, f.Voices.Playing.Count, refused ? "after a refused landing" : "after the landing");
            }
        }
    }

    [TestMethod]
    public void After_a_movie_the_loops_come_back_in_Steamwoven_and_a_begin_that_waited_is_decided_in_both()
    {
        foreach (var (rules, back) in new[] { (SoundRuleProfile.Steamwoven, 1), (SoundRuleProfile.Original, 0) })
        {
            using var f = new Fixture(rules);
            f.Host.Start(); f.Run();
            f.Journey(); f.Run();
            f.Silent = false; f.Run();
            Assert.AreEqual(back, f.Voices.Playing.Count, rules.Name + ": the hero stands still");
            using var waited = new Fixture(rules) { Silent = true };
            waited.Host.Start(); waited.Run();
            Assert.AreEqual(0, waited.Voices.Starts, rules.Name);
            waited.Silent = false; waited.Run();
            Assert.AreEqual(1, waited.Voices.Playing.Count, rules.Name + ": the begin waited");
        }
    }

    [TestMethod, DynamicData(nameof(BothModes))]
    public void A_broken_scenery_falls_silent_and_a_respawned_one_sounds_again(SoundRuleProfile rules)
    {
        using var f = new Fixture(rules);
        f.Host.Start(); f.Run();
        Assert.IsTrue(f.Host.ObjectBroken(f.Entity));
        f.Run();
        Assert.AreEqual(0, f.Voices.Playing.Count, "broken");
        Assert.AreEqual(1, f.Host.RestartBroken(_ => true));
        f.Run();
        Assert.AreEqual(1, f.Voices.Playing.Count, "respawned");
        f.Host.ObjectDestroyed(f.Entity);
        f.Run();
        Assert.AreEqual(0, f.Voices.Playing.Count, "destroyed");
    }

    [TestMethod, DynamicData(nameof(BothModes))]
    public void A_scenery_made_in_play_sounds_until_it_is_gone(SoundRuleProfile rules)
    {
        using var f = new Fixture(rules, sound: 0);
        // The marker of a laid explosive: one frame, sound base 8521.
        Assert.IsTrue(f.Host.AddCreated("oid:scenery:1", Here, 1, 10, 0, 0, 0, null, 8521));
        Assert.IsFalse(f.Host.AddCreated("oid:scenery:2", Here, 1, 10, 0, 0, 0, null, 0), "one frame and no sound: no loop");
        f.Run();
        Assert.AreEqual(8523, f.Voices.Playing["oid:scenery:1"]);
        Assert.IsTrue(f.Host.RemoveCreated("oid:scenery:1"));
        f.Run();
        Assert.AreEqual(0, f.Voices.Playing.Count);
        Assert.IsTrue(f.Host.AddCreated("oid:scenery:3", Here, 1, 10, 0, 0, 0, null, 8521));
        f.Run();
        Assert.AreEqual(1, f.Voices.Playing.Count);
        Assert.IsTrue(f.Host.ObjectDestroyed("oid:scenery:3"));
        f.Run();
        Assert.AreEqual(0, f.Voices.Playing.Count, "destroyed by a script: silent at once");
    }

    [TestMethod, DynamicData(nameof(BothModes))]
    public void A_run_that_a_load_restored_sounds_again(SoundRuleProfile rules)
    {
        using var before = new Fixture(rules);
        before.Host.Start(); before.Run(200);
        // The loaded game: its goal table holds the run past its begin node, the host and the voices are new.
        using var after = new Fixture(rules, session: before.Session);
        Assert.AreEqual(0, after.Host.Start(), "the run is there");
        after.Run(200);
        Assert.AreEqual(1, after.Voices.Playing.Count);
        after.Host.Start(); after.Run(200);
        Assert.AreEqual(1, after.Voices.Starts, "no second begin");
    }

    [TestMethod]
    public void A_sounding_scenery_that_takes_an_art_of_one_frame_keeps_its_run_and_its_voice()
    {
        using var f = new Fixture(SoundRuleProfile.Original, frames: 4);
        f.Host.Start(); f.Run();
        Assert.AreEqual(SceneryRestart.Start, f.Host.Reframe(f.Row, FramesOf(f.Row, 1), 8));
        f.Run(500);
        Assert.AreEqual((1, 1, 1), (f.Host.Running, f.Voices.Playing.Count, f.Host.LoopOf(f.Entity)!.Frames.Count));
    }

    [TestMethod]
    public void A_voice_the_output_dropped_comes_back_with_the_next_step_in_Steamwoven()
    {
        foreach (var (rules, starts) in new[] { (SoundRuleProfile.Steamwoven, 2), (SoundRuleProfile.Original, 1) })
        {
            using var f = new Fixture(rules);
            f.Host.Start(); f.Run();
            f.Voices.Dropped.Add(f.Entity); f.Run();
            Assert.AreEqual(1, f.Voices.Starts, "a movie stopped every sound: nothing starts under it");
            f.Player = Away(1); f.Run();
            Assert.AreEqual(starts, f.Voices.Starts, rules.Name);
        }
    }
}
