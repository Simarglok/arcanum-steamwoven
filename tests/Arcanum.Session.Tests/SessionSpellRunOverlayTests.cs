using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Magic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-MAGIC-1280 (saved-runs.md, the overlay runs; no schema step: the goals section already writes every eye-candy field): the overlay runs (eye candy 45-48, 58, 59, 75, 76 and the hover 44) are part of a save,
// so a maintained Illuminate (a looping eye candy of the hero, a map critter or a created critter, tied to its spell run by the tag) survives a save and a load. Objects, records and the host are invented.
public sealed partial class SessionSpellRunTests
{
    private sealed class OverlayPorts : IGoalStartPorts
    {
        public bool Loading => false;
        public bool GatePasses(GoalStartRequest request) => true;
        public bool IsDestroyed(string owner) => false;
    }

    // A looping eye candy run of the spell run <paramref name="tag"/> (the add 0x4CCF70 as the AreaEyeCandyHost builds it), begun, at frame 3.
    private static GoalHandle Glow(GameSessionOwner owner, string entity, int tag, int entry = 196, GoalType goal = GoalType.EyeCandy)
    {
        var frame = new GoalFrame(goal) { Flags = GoalFrameFlags.NotCounted | GoalFrameFlags.Begun, EyeCandy = new(0x0A000001u, entry, tag, null, Frame: 3, BackgroundFrame: 1) };
        var result = owner.StartGoal(new GoalStartRequest(entity, GoalStarters.NoInterrupt, frame), new OverlayPorts());
        Assert.IsTrue(result.Started, result.Outcome?.ToString());
        return result.Handle!.Value;
    }

    private static GameSessionOwner Reloaded(GameSessionOwner owner) => Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));

    [TestMethod]
    public void A_maintained_runs_eye_candy_on_the_hero_a_map_critter_and_a_created_critter_survives_a_save_and_a_load()
    {
        using var owner = HeroStateTests.CreateWith(HeroStateTests.HalfElf());
        var world = new Spells(Timed);
        var run = Start(owner, new(33, Hero, Hero, Orc, SpellLocation.None), Timed).Creation!.Run!.Id;
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ActOnSpellRun(owner.Version, world, new(SessionSpellRunActionKind.Begin, run)).Disposition);
        string[] owners = ["pc", "npc:a", "oid:critter:3"];
        var handles = owners.Select(entity => Glow(owner, entity, run)).ToArray();
        var text = GameSessionSnapshotCodec.Encode(owner.Capture());
        using var restored = Restore(Decode(text));
        for (var i = 0; i < owners.Length; i++)
        {
            var (live, back) = (owner.QueryGoals()[handles[i].Slot]!, restored.QueryGoals()[handles[i].Slot]!);
            Assert.AreEqual(live.Handle, back.Handle);
            Assert.AreEqual(owners[i], back.Owner);
            Assert.AreEqual(live.Frames.Single() with { Path = [] }, back.Frames.Single() with { Path = [] }, "the eye candy keeps its art, entry, tag, frames and its begun mark");
            Assert.AreEqual(run, back.Top.EyeCandy!.Tag, "the tag names the spell run, which is saved with it");
            Assert.AreEqual(live.DueMs, back.DueMs);
        }
        Assert.IsNotNull(restored.QuerySpellRuns()[run], "the maintained run itself is restored");
        Assert.AreEqual(owners.Length, restored.QueryEvents().Count(e => e.Kind == SessionEventKinds.GoalStep), "each overlay run waits for its one step");
        Assert.AreEqual(Uncounted(text), Uncounted(GameSessionSnapshotCodec.Encode(restored.Capture())), "a second save of the loaded session is the same text");
    }

    [TestMethod]
    public void A_stack_of_eye_candies_the_hover_and_several_overlays_of_one_hero_are_saved()
    {
        using var owner = HeroStateTests.CreateWith(HeroStateTests.HalfElf());
        var first = Glow(owner, "pc", -1, entry: 5);
        var second = Glow(owner, "pc", -1, entry: 6, goal: GoalType.EyeCandyReverseCallback);
        Assert.AreEqual(SessionGoalFailure.None, owner.ReplaceGoalFrames(first, [owner.QueryGoals()[first.Slot]!.Bottom with { EyeCandy = new(1u, 5, -1, "npc:b", 0, 0) }, owner.QueryGoals()[first.Slot]!.Bottom]));
        var hover = owner.StartGoal(new GoalStartRequest("oid:item:9", GoalStarters.NoInterrupt, AiExecutorRules.HoverFrame()), new OverlayPorts());
        Assert.IsTrue(hover.Started);
        using var restored = Reloaded(owner);
        Assert.AreEqual(2, restored.QueryGoals()[first.Slot]!.Frames.Length, "a queued eye candy keeps its stack");
        Assert.AreEqual("npc:b", restored.QueryGoals()[first.Slot]!.Bottom.EyeCandy!.Source);
        Assert.AreEqual(GoalType.EyeCandyReverseCallback, restored.QueryGoals()[second.Slot]!.Bottom.Goal);
        Assert.AreEqual(GoalType.Floating, restored.QueryGoals()[hover.Handle!.Value.Slot]!.Bottom.Goal);
        Assert.AreEqual(3, restored.QueryGoals().Runs.Count(r => r.Owner == "pc" || r.Owner == "oid:item:9"));
    }

    [TestMethod]
    public void A_tag_of_a_freed_spell_run_is_written_as_none_and_one_of_a_run_that_is_cut_cuts_the_overlay()
    {
        using var owner = Create();
        var world = new Spells(Timed);
        var kept = Start(owner, new(33, Hero, Hero, Orc, SpellLocation.None), Timed).Creation!.Run!.Id;
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ActOnSpellRun(owner.Version, world, new(SessionSpellRunActionKind.Begin, kept)).Disposition);
        // A run that has not begun and that nothing names is cut from the save, so the eye candy tied to it is cut too.
        var cut = Start(owner, new(33, Hero, Hero, Orc, SpellLocation.None), Timed).Creation!.Run!.Id;
        Assert.IsFalse(GameSessionOwner.SpellRunIsSaved(owner.QuerySpellRuns()[cut]!));
        var freed = (kept + cut + 7) % SpellRunTable.Slots;
        Assert.IsNull(owner.QuerySpellRuns()[freed], "an empty slot");
        var withKept = Glow(owner, "npc:a", kept); var withCut = Glow(owner, "npc:b", cut); var withFreed = Glow(owner, "npc:c", freed);
        var saved = owner.Capture().Goals.Runs.ToDictionary(r => r.Owner);
        Assert.AreEqual(kept, saved["npc:a"].Top.EyeCandy!.Tag);
        Assert.IsFalse(saved.ContainsKey("npc:b"), "the eye candy of a spell run that is not saved is not saved");
        Assert.AreEqual(-1, saved["npc:c"].Top.EyeCandy!.Tag, "the spell run is gone: nobody is called back");
        Assert.AreEqual(freed, owner.QueryGoals()[withFreed.Slot]!.Top.EyeCandy!.Tag, "the capture changes nothing of the live run");
        using var restored = Reloaded(owner);
        Assert.IsNull(restored.QueryGoals()[withCut.Slot]);
        Assert.AreEqual(-1, restored.QueryGoals()[withFreed.Slot]!.Top.EyeCandy!.Tag);
        Assert.IsNotNull(restored.QueryGoals()[withKept.Slot]);
    }

    // ARC-MAGIC-5821 (DZ6): Disintegrate's run waits for its callback, so the save cuts it; the eye candy with goal 32 under it is written without the tag and destroys its object after the load all the same.
    [TestMethod]
    public void An_eye_candy_that_destroys_its_object_is_saved_without_the_tag_of_a_spell_run_that_is_cut()
    {
        using var owner = Create();
        var cut = Start(owner, new(33, Hero, Hero, Orc, SpellLocation.None), Timed).Creation!.Run!.Id;
        var handle = Glow(owner, "npc:b", cut, goal: GoalType.EyeCandyCallback);
        var eye = owner.QueryGoals()[handle.Slot]!.Bottom;
        Assert.AreEqual(SessionGoalFailure.None, owner.ReplaceGoalFrames(handle, [new GoalFrame(GoalType.DestroyObject), eye]));
        using var restored = Reloaded(owner);
        var back = restored.QueryGoals()[handle.Slot]!;
        CollectionAssert.AreEqual(new[] { GoalType.DestroyObject, GoalType.EyeCandyCallback }, back.Frames.Select(f => f.Goal).ToArray());
        Assert.AreEqual((-1, 3), (back.Top.EyeCandy!.Tag, back.Top.EyeCandy.Frame));
        Assert.AreEqual(cut, owner.QueryGoals()[handle.Slot]!.Top.EyeCandy!.Tag, "the live run keeps its tag");
    }

    [TestMethod]
    public void An_overlay_run_of_a_hero_in_a_save_without_a_hero_a_flight_owner_or_a_frame_that_names_a_target_is_not_saved_and_not_restored()
    {
        using var owner = Create(); // no hero
        Glow(owner, "pc", -1);
        Glow(owner, "missile:4", -1);
        Glow(owner, "projectile:2", -1);
        Glow(owner, "npc:a", -1);
        CollectionAssert.AreEqual(new[] { "npc:a" }, owner.Capture().Goals.Runs.Select(r => r.Owner).ToArray());
        var text = GameSessionSnapshotCodec.Encode(owner.Capture());
        string Refuse(string changed, GameSessionFailure failure)
        {
            var decoded = GameSessionSnapshotCodec.TryDecode(changed);
            Assert.AreEqual(SnapshotDecodeFailure.None, decoded.Failure, decoded.Path);
            var result = GameSessionOwner.Restore(decoded.Snapshot!, RestoreOptions());
            Assert.IsNull(result.Owner, changed);
            Assert.AreEqual(failure, result.Failure);
            return changed;
        }
        StringAssert.Contains(text, "\"owner\":\"npc:a\"");
        Refuse(text.Replace("\"owner\":\"npc:a\"", "\"owner\":\"pc\""), GameSessionFailure.InvalidSnapshot);
        Refuse(text.Replace("\"owner\":\"npc:a\"", "\"owner\":\"missile:4\""), GameSessionFailure.InvalidSnapshot);
        Refuse(text.Replace("\"target\":null", "\"target\":\"npc:b\""), GameSessionFailure.InvalidSnapshot);
        Refuse(text.Replace("\"tag\":-1", "\"tag\":9"), GameSessionFailure.InvalidSnapshot); // a spell run slot that is empty
        Refuse(text.Replace("\"tag\":-1", "\"tag\":512"), GameSessionFailure.InvalidSnapshot); // not a slot of the table
    }

    [TestMethod]
    public void A_save_without_overlay_runs_loads_as_before_and_a_session_with_none_writes_none()
    {
        using var owner = Create();
        Assert.AreEqual(0, owner.Capture().Goals.Runs.Count);
        using var restored = Reloaded(owner);
        Assert.AreEqual(0, restored.QueryGoals().InUseCount);
        Assert.AreEqual(GameSessionSnapshot.CurrentSchemaVersion, restored.Capture().SchemaVersion, "no schema step: a save before this change is read as it is");
    }

    // ARC-MAGIC-5467 (ledger ES10): a player's change of map keeps the overlay runs of the hero and of the travellers in their slots, begun again on the new map; everything left behind loses its.
    [TestMethod]
    public void A_map_change_carries_the_looping_eye_candies_of_the_hero_and_its_travellers_and_ends_the_others()
    {
        using var owner = HeroStateTests.CreateWith(HeroStateTests.HalfElf());
        foreach (var entity in new[] { "npc:a", "npc:b" }) Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, entity).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.WaitParty(owner.Version, "npc:b").Disposition);
        var hero = Glow(owner, "pc", 3); var follower = Glow(owner, "npc:a", 4); var waiting = Glow(owner, "npc:b", 5); var stranger = Glow(owner, "npc:c", 6);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ApplyChanges(owner.Version, SessionFixtures.Start with { Cell = new(101, 200) }, [], owner.QueryTransferMoveList(new())).Disposition);
        Assert.AreEqual(4, owner.QueryGoals().InUseCount, "a move on the same map ends nothing");
        Assert.AreEqual(3, owner.QueryGoals()[hero.Slot]!.Top.EyeCandy!.Frame, "and starts nothing again");
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ApplyChanges(owner.Version, new(Cave, new(5, 5), SessionFixtures.Start.Facing), [], owner.QueryTransferMoveList(new())).Disposition);
        foreach (var (handle, tag) in new[] { (hero, 3), (follower, 4) })
        {
            Assert.IsTrue(owner.QueryGoals().TryGet(handle, out var run), "the same run in the same slot");
            Assert.AreEqual((tag, 0, 0), (run.Top.EyeCandy!.Tag, run.Top.EyeCandy.Frame, run.Top.EyeCandy.BackgroundFrame));
            Assert.AreEqual(GoalFrameFlags.NotCounted, run.Top.Flags & (GoalFrameFlags.NotCounted | GoalFrameFlags.Begun), "it begins again, still looping");
        }
        Assert.IsFalse(owner.QueryGoals().TryGet(waiting, out _), "a follower told to wait stays behind");
        Assert.IsFalse(owner.QueryGoals().TryGet(stranger, out _));
        var steps = owner.QueryEvents().Where(e => e.Kind == SessionEventKinds.GoalStep).ToArray();
        Assert.AreEqual(2, steps.Length, "one step a run");
        Assert.IsTrue(steps.All(e => e.ScopeMap == Cave.RuntimeMap), "on the new map");
        using var restored = Reloaded(owner);
        Assert.AreEqual(2, restored.QueryGoals().Runs.Count(r => r.Top.EyeCandy is not null), "a save made before the first step holds them");
    }

    [TestMethod]
    public void A_map_change_drops_a_begun_one_shot_plays_what_is_queued_under_it_and_keeps_one_that_has_not_begun()
    {
        using var owner = HeroStateTests.CreateWith(HeroStateTests.HalfElf());
        GoalFrame Shot(int entry, bool begun) => new(GoalType.EyeCandy) { Flags = begun ? GoalFrameFlags.Begun : GoalFrameFlags.None, EyeCandy = new(1u, entry, -1, null, 0, 0) };
        GoalHandle Run(GoalFrame frame) => owner.StartGoal(new GoalStartRequest("pc", GoalStarters.NoInterrupt, frame), new OverlayPorts()).Handle!.Value;
        var begun = Run(Shot(5, true)); var fresh = Run(Shot(6, false)); var stacked = Run(Shot(8, true)); var hover = Run(AiExecutorRules.HoverFrame() with { Flags = GoalFrameFlags.Raised, Count = 3 });
        Assert.AreEqual(SessionGoalFailure.None, owner.ReplaceGoalFrames(stacked, [Shot(7, false), Shot(8, true)]));
        var ending = Glow(owner, "pc", -1, entry: 9, goal: GoalType.EyeCandyEndCallback);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PlaceActor(owner.Version, new(Cave, new(5, 5), SessionFixtures.Start.Facing)).Disposition);
        Assert.IsFalse(owner.QueryGoals().TryGet(begun, out _), "a begun one-shot ends unseen");
        Assert.IsFalse(owner.QueryGoals().TryGet(ending, out _), "goal 58 never loops, so a begun one ends too");
        Assert.AreEqual(6, owner.QueryGoals()[fresh.Slot]!.Top.EyeCandy!.Entry, "one that has not begun plays on the new map");
        Assert.AreEqual((1, 7), (owner.QueryGoals()[stacked.Slot]!.Frames.Length, owner.QueryGoals()[stacked.Slot]!.Top.EyeCandy!.Entry));
        Assert.AreEqual((GoalFrameFlags.Raised, 3), (owner.QueryGoals()[hover.Slot]!.Top.Flags, owner.QueryGoals()[hover.Slot]!.Top.Count), "the hover goes on from its counter");
    }

    // ARC-MAGIC-5821 (DZ7, owner decision 2026-12-25): the carry test reads the bottom goal, 32, which is not carried: the map change ends the run, of a traveller too, and nothing is destroyed.
    [TestMethod]
    public void A_map_change_ends_an_eye_candy_that_would_destroy_its_object()
    {
        using var owner = HeroStateTests.CreateWith(HeroStateTests.HalfElf());
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, "npc:a").Disposition);
        foreach (var entity in new[] { "npc:a", "npc:c" })
        {
            var handle = Glow(owner, entity, 3, goal: GoalType.EyeCandyCallback);
            Assert.AreEqual(SessionGoalFailure.None, owner.ReplaceGoalFrames(handle, [new GoalFrame(GoalType.DestroyObject), owner.QueryGoals()[handle.Slot]!.Bottom]));
        }
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ApplyChanges(owner.Version, new(Cave, new(5, 5), SessionFixtures.Start.Facing), [], owner.QueryTransferMoveList(new())).Disposition);
        Assert.AreEqual(0, owner.QueryGoals().InUseCount);
    }
}
