using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// The body clips of an NPC's action goals (ledger R5754): the NPC's own ART times the effect and the stand, with nothing drawing it. Invented sectors, NPCs and ART numbers, no original data.
/// </summary>
[TestClass]
public sealed class AreaAiHostActionClipTests
{
    private const int Other = 3;

    // A stands beside B; every ART is of 6 frames, action frame 4, 10 a second: the effect 300 ms after the start, the stand at 600 ms.
    private static (AreaAiHostRebindTests.Fixture Fixture, AreaAiHost Host, List<AreaAiAttackArtRequest> Asked) Open(bool missing = false)
    {
        var f = AreaAiHostRebindTests.Open(changeB: row => row with { WorldX = 63, WorldY = 10 });
        var asked = new List<AreaAiAttackArtRequest>();
        var scene = f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f), new AreaAiNpc(f.B, f.RowB, new CellCoord(63, 10))]) with
        {
            AttackArt = (_, wanted) => { asked.Add(wanted); return missing ? AreaAiAttackArt.NoFile(wanted) : new(wanted.Animation, 0, 0, 6, 4, 10); },
        };
        return (f, f.Build(scene), asked);
    }

    private sealed record Watched(List<int> Frames, long? BeganMs, long? ActedMs, long? StoodMs, List<AreaAiNotice> Notices);

    // Steps the host by 10 ms until the run ends: the frames shown, and when the clip began, the attempt came and the body stood again.
    private static Watched Watch(AreaAiHost host, string npc, int animation, Action<long>? each = null)
    {
        var frames = new List<int>(); var notices = new List<AreaAiNotice>();
        long? began = null, acted = null, stood = null;
        for (var step = 0; step < 400 && (step == 0 || host.RunOf(npc) is { Bottom.Goal: not GoalType.Fidget }); step++)
        {
            host.Frames().AdvanceHost(10);
            each?.Invoke(host.NowMs);
            var drained = host.DrainNotices().Where(n => n.Npc == npc).ToArray();
            notices.AddRange(drained);
            if (drained.Any(n => n.Kind is AreaAiNoticeKind.Skill or AreaAiNoticeKind.Throw)) acted ??= host.NowMs;
            if (host.ActionPose(npc, host.NowMs) is { } pose)
            {
                Assert.AreEqual(animation, pose.Play.Art.Animation);
                began ??= pose.Play.StartMs;
                if (frames.Count == 0 || frames[^1] != pose.Frame) frames.Add(pose.Frame);
            }
            else if (began is not null) stood ??= host.NowMs;
        }
        Assert.IsTrue(host.RunOf(npc) is not { Bottom.Goal: not GoalType.Fidget }, "the run ended");
        Assert.IsNull(host.ActionPose(npc, host.NowMs), "and left no clip");
        return new(frames, began, acted, stood, notices);
    }

    private static void IsWholeClip(Watched seen)
    {
        CollectionAssert.AreEqual(new[] { 1, 2, 3, 4, 5 }, seen.Frames, string.Join(",", seen.Frames));
        // The host steps a run once a frame, so a deadline is met up to two frames of 10 ms late.
        Assert.AreEqual(300, seen.ActedMs!.Value - seen.BeganMs!.Value, 20, "the effect comes with the action frame");
        Assert.AreEqual(600, seen.StoodMs!.Value - seen.BeganMs.Value, 20, "the stand after the last frame's pause");
    }

    [TestMethod]
    public void A_skill_plays_the_npcs_own_clip_and_acts_on_its_action_frame()
    {
        var (f, host, asked) = Open();
        using var fixture = f;
        host.PerformSkill(f.A, f.B, Other, null);
        IsWholeClip(Watch(host, f.A, 12));
        CollectionAssert.AreEqual(new[] { new AreaAiAttackArtRequest(12, 0, 0) }, asked, "the ART is asked for once a clip, not once a step");
        Assert.AreEqual(NeighborDirection.XPlus, host.Movers.FacingOf(f.A, NeighborDirection.YMinus), "turned to the target");
    }

    [TestMethod]
    public void An_npc_that_acts_on_itself_plays_the_clip_without_a_turn()
    {
        var (f, host, _) = Open();
        using var fixture = f;
        host.PerformSkill(f.A, f.A, Other, null);
        var listed = false;
        IsWholeClip(Watch(host, f.A, 12, now => listed |= host.ActingNpcs(now).SequenceEqual([f.A])));
        Assert.IsTrue(listed, "the viewer finds it among the acting NPCs");
        Assert.IsNull(host.Movers.Of(f.A), "it has no mover, so nothing else would draw it");
    }

    [TestMethod]
    public void A_pick_pocket_that_does_not_succeed_acts_first_and_plays_the_clip_after()
    {
        var (f, host, _) = Open();
        using var fixture = f;
        host.PerformSkill(f.A, f.A, AiExecutorRules.PickpocketSkill, null); // a thief on itself is refused
        var seen = Watch(host, f.A, 12);
        CollectionAssert.AreEqual(new[] { 1, 2, 3, 4, 5 }, seen.Frames);
        Assert.AreEqual(0, seen.ActedMs!.Value - seen.BeganMs!.Value, 10, "the attempt opens the clip");
        Assert.AreEqual(600, seen.StoodMs!.Value - seen.BeganMs.Value, 20);
    }

    [TestMethod]
    public void A_body_without_the_art_makes_no_attempt_but_a_pick_pocket_loses_only_the_picture()
    {
        var (f, host, _) = Open(missing: true);
        using var fixture = f;
        Assert.IsFalse(host.HasSkillArt(f.A));
        host.PerformSkill(f.A, f.B, Other, null);
        var skill = Watch(host, f.A, 12);
        Assert.IsTrue(skill.Frames.Count == 0 && skill.ActedMs is null, "goal 34 ends before its effect");
        host.PerformSkill(f.A, f.A, AiExecutorRules.PickpocketSkill, null);
        var steal = Watch(host, f.A, 12);
        Assert.IsTrue(steal.Frames.Count == 0 && steal.ActedMs is not null, "goal 86 has acted already");
    }

    [TestMethod]
    public void A_run_cut_short_ends_its_clip_at_once()
    {
        var (f, host, _) = Open();
        using var fixture = f;
        host.PerformSkill(f.A, f.B, Other, null);
        for (var step = 0; step < 50 && host.ActionPose(f.A, host.NowMs) is not { Frame: 2 }; step++) host.Frames().AdvanceHost(10);
        Assert.IsNotNull(host.ActionPose(f.A, host.NowMs), "setup: the clip plays");
        Assert.IsTrue(host.InterruptLowerAnimations(f.A));
        Assert.IsNull(host.ActionPose(f.A, host.NowMs));
        Assert.IsFalse(host.ActingNpcs(host.NowMs).Any());
    }

    [TestMethod]
    public void In_a_turn_based_round_the_clip_keeps_its_pace_and_the_points_go_on_the_action_frame()
    {
        var (f, host, _) = Open();
        using var fixture = f;
        var world = new AreaCombatWorld(1, () =>
            [new(SessionCombatant.Hero, new CellCoord(58, 12), 0, null), new(SessionCombatant.Critter(f.A), new CellCoord(62, 10), 0, null), new(SessionCombatant.Critter(f.B), new CellCoord(63, 10), 0, null)],
            _ => new SessionCombatantFacts { Speed = 7, Life = new LifeFacts() });
        Assert.AreEqual(GameSessionFailure.None, f.Session.StartCombatRound(f.Session.Version, world).Failure);
        Assert.AreEqual(SessionCombatant.Critter(f.A), f.Session.QueryCombatRound()!.Actor);
        var full = f.Session.QueryCombatRound()!.ActionPoints;
        host.ObserveRound();
        host.PerformSkill(f.A, f.B, Other, null);
        long? paid = null;
        var seen = Watch(host, f.A, 12, now => { if (f.Session.QueryCombatRound() is { } round && round.Actor == SessionCombatant.Critter(f.A) && round.ActionPoints == full - TurnBasedRules.UseSkillCost) paid ??= now; });
        IsWholeClip(seen);
        Assert.AreEqual(seen.ActedMs, paid, "4 action points with the attempt, none before it");
    }

    [TestMethod]
    public void A_throw_plays_animation_14_and_without_its_art_the_thrower_does_not_even_turn()
    {
        static GoalStartRequest Throw(string npc) => new(npc, GoalStarters.NoInterrupt, new GoalFrame(GoalType.ThrowItem, tile: new CellCoord(63, 10)) { Item = "oid:none" });
        var (f, host, _) = Open();
        using var fixture = f;
        Assert.IsTrue(f.Session.StartGoal(Throw(f.A), new Ports()).Started);
        var seen = Watch(host, f.A, 14);
        CollectionAssert.AreEqual(new[] { 1, 2, 3 }, seen.Frames.Where(frame => frame < 4).ToArray(), "up to the throw");
        Assert.IsTrue(seen.StoodMs - seen.BeganMs is >= 300 and <= 320, "a throw that fails cuts the rest of the clip");
        Assert.AreEqual(NeighborDirection.XPlus, host.Movers.FacingOf(f.A, NeighborDirection.YMinus));

        var (g, bare, _) = Open(missing: true);
        using var other = g;
        Assert.IsTrue(g.Session.StartGoal(Throw(g.A), new Ports()).Started);
        Assert.AreEqual(0, Watch(bare, g.A, 14).Frames.Count);
        Assert.IsNull(bare.Movers.Of(g.A), "the art is tested before the turn (0x42BD40, then 0x42C390)");
    }

    private sealed class Ports : IGoalStartPorts
    {
        public bool GatePasses(GoalStartRequest request) => true;
        public bool Loading => false;
        public bool IsDestroyed(string owner) => false;
    }
}
