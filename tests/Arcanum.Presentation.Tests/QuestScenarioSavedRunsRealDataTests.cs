using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Events;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-DEV-4423 (<c>DAT_ROOT</c>): the headless twin of the windowed stage <c>saved-runs</c> (ARC-DEV-208, ARC-DEV-290, ARC-DEV-319) on the town sector of the start map: the NPCs' goal runs and a
/// maintained spell of the hero, the hero's walk and the hero's talk on its approach are saved mid-way by the real quick save and go on after the real quick load. Ids only; no game text is read.
/// </summary>
[TestClass]
public sealed class QuestScenarioSavedRunsRealDataTests
{
    private const string Map = "Arcanum1-024-fixed";
    private static readonly CellCoord Town = new(90226, 84176);

    [TestMethod, TestCategory("RealData")]
    public void Npc_runs_and_a_maintained_spell_go_on_after_a_quick_load()
    {
        if (Open() is not { } world) return;
        var directory = Directory.CreateTempSubdirectory("quest-saved-runs-").FullName;
        try
        {
            world.StartAi();
            Play(world, 30);
            Play(world, 90);
            var spell = QuestSaveSpell.Start(world);
            var spellSlot = world.Session.QueryMaintainBar().SlotOf(spell);
            Play(world, 5);
            Assert.IsNotNull(world.Session.QuerySpellRuns()[spell], "the spell is still maintained five seconds on");
            Assert.AreEqual(spellSlot, world.Session.QueryMaintainBar().SlotOf(spell));
            Assert.IsTrue(RunKeys(world.Session).Count >= 1, "the town has an NPC goal run after ninety seconds of game time");
            var slot = world.QuickSave(directory);
            var spellAtSave = world.Session.QuerySpellRuns()[spell];
            var capture = world.Session.Capture();
            Assert.IsTrue(capture.Spells.Runs.Any(r => r.Id == spell), "the maintained spell is in the snapshot");
            var saved = RunKeys(world.Session);
            Assert.AreEqual(capture.Goals.Runs.Count, saved.Count, "every run of a saved kind is in the snapshot");
            Play(world, 20);
            var running = world.Session;
            world.Load(slot);
            Assert.AreNotSame(running, world.Session);
            var loaded = world.Session;
            var missing = saved.Except(RunKeys(loaded)).ToArray();
            Assert.AreEqual(0, missing.Length, "after the load every saved run is in the table under its handle; missing: " + string.Join(" | ", missing));
            Assert.AreEqual(spellAtSave, loaded.QuerySpellRuns()[spell], "the maintained spell's run is the saved one, field for field");
            Assert.AreEqual(spellSlot, loaded.QueryMaintainBar().SlotOf(spell), "the spell holds the same slot of the maintain bar");
            var tick = Tick(loaded, spell);
            Assert.IsNotNull(tick, "after the load the spell's next tick is queued");
            var steps = loaded.QueryEvents().Count(e => e.Kind == SessionEventKinds.GoalStep);
            Assert.IsTrue(steps >= saved.Count, $"each restored run has its step queued: {steps} steps for {saved.Count} saved runs");
            // As the viewer: the cast host and the AI host are built for the loaded session on its first frame.
            _ = world.Caster;
            world.StartAi();
            Play(world, 20);
            var now = Tick(loaded, spell);
            Assert.IsTrue(tick.DeadlineMs > loaded.QueryClockSnapshot().GameTimestampMs || now is null || now.DeadlineMs > tick.DeadlineMs, "the restored spell's tick that fell due fired and moved on");
            Assert.IsTrue(loaded.QuerySpellRuns()[spell] is null || loaded.QueryMaintainBar().SlotOf(spell) == spellSlot, "a spell still maintained keeps its slot of the bar");
        }
        finally { world.Dispose(); Directory.Delete(directory, true); }
    }

    [TestMethod, TestCategory("RealData")]
    public void The_heros_walk_saved_mid_way_ends_where_the_live_walk_did()
    {
        if (Open() is not { } world) return;
        var directory = Directory.CreateTempSubdirectory("quest-saved-walk-").FullName;
        try
        {
            world.StartAi();
            world.Wait(20);
            var start = world.HeroCell;
            var walking = false;
            foreach (var (dx, dy) in new[] { (6, 0), (0, 6), (-6, 0), (0, -6), (5, 5), (-5, -5), (5, -5), (-5, 5), (3, 0), (0, 3), (-3, 0), (0, -3) })
            {
                world.Actions.Requests.Apply(new WalkRequest(world.Chart.ToChart(new(start.X + dx, start.Y + dy)), Ctrl: false));
                for (var i = 0; i < 30 && world.HeroCell == start && world.Actions.Runs.WalkRun is not null; i++) world.Wait(1);
                if (world.Actions.Runs.WalkRun is not null && world.HeroCell != start) { walking = true; break; }
                world.Actions.Runs.Interrupt(GoalInterruptRules.OrdinaryActions, "next target");
                world.Wait(10);
                start = world.HeroCell;
            }
            Assert.IsTrue(walking, "the hero took a step of a walk on the table");
            var destination = world.Actions.Runs.WalkRun!.Bottom.Tile!.Value;
            var slot = world.QuickSave(directory);
            var written = world.Session.Capture().Goals.Runs.SingleOrDefault(r => r.Owner == AiSchedulerRules.Pc);
            Assert.IsTrue(written is not null && written.Bottom.Tile == destination && written.PathFlags.HasFlag(GoalPathFlags.Replan), "the save holds the hero's walk with its replan flag");
            var running = world.Session;
            Assert.IsTrue(world.WaitUntil(() => !running.QueryGoals().RunsOf(AiSchedulerRules.Pc).Any(), 600), "the live walk ended");
            var liveEnd = world.HeroCell;
            world.Load(slot);
            var savedAt = world.HeroCell;
            Assert.IsTrue(world.Session.QueryGoals().RunsOf(AiSchedulerRules.Pc).Any(r => r.Bottom.Tile == destination), "the loaded session holds the hero's walk");
            world.StartAi();
            Assert.IsTrue(world.WaitUntil(() => !world.Session.QueryGoals().RunsOf(AiSchedulerRules.Pc).Any(), 600), "the restored walk ended");
            Assert.AreNotEqual(savedAt, world.HeroCell, "the loaded walk moved the hero on");
            Assert.AreEqual(liveEnd, world.HeroCell, $"the loaded walk ends where the live one did (destination {destination})");
        }
        finally { world.Dispose(); Directory.Delete(directory, true); }
    }

    [TestMethod, TestCategory("RealData")]
    public void The_heros_talk_saved_on_its_approach_opens_with_the_same_speaker_and_a_far_shift_talk_walks_nowhere()
    {
        if (Open() is not { } world) return;
        var directory = Directory.CreateTempSubdirectory("quest-saved-talk-").FullName;
        try
        {
            world.StartAi();
            world.Wait(20);
            // ARC-AI-1137 (GT122): a Shift talk click on a speaker five or more cells off walks nowhere and ends silently at once.
            var far = Speakers(world, 6, 12).FirstOrDefault();
            Assert.IsNotNull(far, "a speaker six to twelve cells off");
            {
                var from = world.HeroCell;
                var shift = world.Actions.Requests.Apply(new ObjectClickRequest(AreaConversationState.EntityId(far.Row), Shift: true));
                Assert.AreEqual(HeroRequestOutcome.Done, shift.Outcome, "the Shift talk click was taken");
                world.Wait(20);
                Assert.IsTrue(world.HeroCell == from && world.Actions.Runs.TalkRun is null && !world.Dialog.ConversationOpen, "the Shift talk walked nowhere and ended");
            }
            string? chosen = null;
            GoalRunKey? talk = null;
            foreach (var speaker in Speakers(world, 4, 30).Take(12))
            {
                var entity = AreaConversationState.EntityId(speaker.Row);
                var from = world.HeroCell;
                if (world.Actions.Requests.Apply(new ObjectClickRequest(entity)).Outcome != HeroRequestOutcome.Done) continue;
                for (var i = 0; i < 40 && world.HeroCell == from && world.Actions.Runs.TalkRun is not null; i++) world.Wait(1);
                if (world.Actions.Runs.TalkRun is { } run && run.Frames.Any(f => f.Goal == GoalType.MoveNear) && world.HeroCell != from) { chosen = entity; talk = new(run.Bottom.Target!); break; }
                world.Actions.Runs.Interrupt(GoalInterruptRules.OrdinaryActions, "next speaker");
                if (world.Dialog.ConversationOpen) Leave(world);
                world.Wait(10);
            }
            Assert.IsNotNull(chosen, "the hero's talk walked toward a speaker four to thirty cells off");
            var slot = world.QuickSave(directory);
            var running = world.Session;
            Assert.IsTrue(running.Capture().Goals.Runs.Any(r => r.Owner == AiSchedulerRules.Pc && r.Bottom.Goal == GoalType.Talk && r.Bottom.Target == talk!.Target), "the save holds the hero's talk");
            var live = PlayToDialog(world);
            Assert.AreEqual(chosen, live, "the live talk opened the dialog with the speaker");
            world.Load(slot);
            Assert.AreNotSame(running, world.Session);
            Assert.IsTrue(world.Session.QueryGoals().RunsOf(AiSchedulerRules.Pc).Any(r => r.Bottom.Goal == GoalType.Talk), "the loaded session holds the hero's talk");
            world.StartAi();
            Assert.AreEqual(live, PlayToDialog(world), "the loaded talk opened the dialog with the same speaker");
            Assert.IsFalse(world.Session.QueryGoals().RunsOf(AiSchedulerRules.Pc).Any(r => r.Bottom.Goal == GoalType.Talk), "the loaded talk ended");
        }
        finally { world.Dispose(); Directory.Delete(directory, true); }
    }

    private sealed record GoalRunKey(string Target);

    private static QuestWorld? Open()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root) return QuestWorld.Open(root, Map, Town);
        Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass.");
        return null;
    }

    private static void Play(QuestWorld world, long gameSeconds)
    {
        var until = world.Session.QueryClockSnapshot().GameTimestampMs + gameSeconds * 1000;
        Assert.IsTrue(world.WaitUntil(() => world.Session.QueryClockSnapshot().GameTimestampMs >= until, 6000), $"{gameSeconds} seconds of game time passed");
    }

    // The runs a save holds, as "slot:id owner bottom depth" keys.
    private static HashSet<string> RunKeys(GameSessionOwner session) =>
        session.Capture().Goals.Runs.Select(r => $"{r.Handle.Slot}:{r.Handle.RunId} {r.Owner} {r.Bottom.Goal} {r.Depth}").ToHashSet(StringComparer.Ordinal);

    private static GameEvent? Tick(GameSessionOwner session, int run) =>
        session.QueryEvents().FirstOrDefault(e => e.Kind == SessionEventKinds.SpellRun && e.Payload.Values[1] == run && e.Payload.Values[2] == (long)SpellRunEventCode.Tick);

    private static IEnumerable<AreaSpeaker> Speakers(QuestWorld world, int near, int far) => world.Talk.Speakers
        .Select(s => (Speaker: s, Entity: AreaConversationState.EntityId(s.Row)))
        .Where(s => !world.Session.QueryNpcDead(s.Entity) && world.CellOf(s.Entity) is not null)
        .Select(s => (s.Speaker, Distance: Math.Max(Math.Abs(world.CellOf(s.Entity)!.Value.X - world.HeroCell.X), Math.Abs(world.CellOf(s.Entity)!.Value.Y - world.HeroCell.Y))))
        .Where(s => s.Distance >= near && s.Distance <= far).OrderBy(s => s.Distance).Select(s => s.Speaker);

    private static void Leave(QuestWorld world) => world.Dialog.Flow.EndConversation(world.Dialog.Open, resume: false);

    // Plays until the talk's dialog opens (or the hero's runs end), leaves it, and answers with whom it opened.
    private static string? PlayToDialog(QuestWorld world)
    {
        // ARC-WORLD-5458: a speaker on its way walks at its own Speed, faster than the kit's hero (a fixed half second a tile; the viewer's runs to an object), who reaches it only where it turns: 31 s here.
        world.WaitUntil(() => world.Dialog.ConversationOpen || !world.Session.QueryGoals().RunsOf(AiSchedulerRules.Pc).Any(), 1800);
        world.Wait(1);
        var opened = world.Dialog.ConversationOpen && world.Dialog.Flow.Speaker is { } speaker ? AreaConversationState.EntityId(speaker.Row) : null;
        if (opened is not null) Leave(world);
        world.Wait(5);
        return opened;
    }
}
