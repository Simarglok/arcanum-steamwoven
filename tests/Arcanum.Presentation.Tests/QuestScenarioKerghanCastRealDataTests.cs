using Arcanum.Presentation.Scenario;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Animation;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Kerghan's fight on his castle map on the installed data, without a window (ledger R6284; opt-in <c>DAT_ROOT</c>): the form his talk turns him into (prototype file 27388) gets its two scrolls (spells 207 and 208) from its
/// heartbeat script 2798 and casts them with its own clip of animation 14.
/// </summary>
[TestClass]
public sealed class QuestScenarioKerghanCastRealDataTests
{
    private const int Form = 27388;
    private static readonly int[] Spells = [207, 208];

    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven), DataRow(RuleMode.Original)]
    public void Kerghan_casts_his_two_spells_with_his_own_clip_and_no_cast_hangs(RuleMode mode)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, "void-kerghans castle", new CellCoord(97, 667));
        world.UseRules(mode);
        world.UseSpells();
        world.StartAi();
        world.Frames(10);
        var session = world.Session;
        // Strong enough to outlive a frame of the fight: at the hero's death Kerghan leaves combat and his script 2867 makes another object of him (ledger R6309).
        foreach (var (stat, value) in new[] { (0, 20), (2, 20), (6, 20), (17, 50) }) Assert.AreEqual(GameSessionFailure.None, session.WriteHeroStat(session.Version, stat, value).Failure);
        var kerghan = session.CreateObject(session.Version, SessionCreatedKind.Critter, Form, new(world.MapNumber), new CellCoord(99, 669)).Object!.Entity;
        world.SyncCreatedCritters();
        world.Frames(2);
        world.Session.SetCombatMode(session.Version, SessionCombatant.Hero, true, SessionCombatModeContext.RealTime);
        world.Ai.HeroAttacked(kerghan);

        GoalRun? Playing() => world.Session.QueryGoals().RunsOf(kerghan).FirstOrDefault(r => !r.Done && r.Top.Goal == GoalType.AttemptSpellWithAnimation);
        void Frame()
        {
            world.Session.Heal(world.Session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
            if (world.FrameCount % 20 == 0) world.Use.RunHeartbeat(world.Ai.Scene.Npcs.First(n => n.Entity == kerghan).Row, ScrPoint.Heartbeat, world.Session.Rules.Scripts);
            world.Frames(1);
        }
        bool PlayOn(int frame, int limit = 4000)
        {
            for (var i = 0; i < limit; i++) { if (world.Ai.ActionPose(kerghan, world.Ai.NowMs) is { } pose && pose.Frame >= frame) return true; Frame(); }
            return false;
        }

        var casts = new Dictionary<int, int>();
        ActionClip? clip = null;
        for (var i = 0; i < 6000 && (casts.Count < 2 || casts.Values.Sum() < 6); i++)
        {
            Assert.IsTrue(PlayOn(1), $"a cast after {casts.Values.Sum()}: {world.Ai.TraceOf(kerghan)?.Spell} {world.Ai.TraceOf(kerghan)?.Cast}");
            var pose = world.Ai.ActionPose(kerghan, world.Ai.NowMs)!.Value;
            clip = pose.Play.Clip;
            var began = world.CastNotices.Last(n => n.Kind == AreaAiNoticeKind.Cast && n.Npc == kerghan);
            Assert.IsTrue(Spells.Contains(began.Spell) && began.CastSwing is { Plays: true, Animation: 14 }, $"{began.Spell} {began.CastSwing}");
            var facing = world.Ai.FacingOf(kerghan);
            var (start, from) = (pose.Play.StartMs, world.CastNotices.Count);
            var cast = Playing()!.Handle; // the next cast can begin in the frame that ends this one
            long? released = null;
            while (Playing()?.Handle == cast)
            {
                Assert.AreEqual(facing, world.Ai.FacingOf(kerghan), "it faces one way through the clip");
                Frame();
                if (released is null && world.CastNotices.Skip(from).Any(n => n.Kind == AreaAiNoticeKind.Release && n.Npc == kerghan)) released = world.Ai.NowMs;
                Assert.IsTrue(world.Ai.NowMs - start < clip.Value.WholeMs + 200, $"the cast is over in time: {world.Ai.NowMs - start} ms of {clip}");
            }
            Assert.IsTrue(released - start >= clip.Value.ActionMs && released - start <= clip.Value.ActionMs + 110, $"released {released - start} ms after the start, action frame at {clip.Value.ActionMs}");
            Assert.AreEqual(1, world.CastNotices.Skip(from).Count(n => n.Kind == AreaAiNoticeKind.CastEnd && n.Npc == kerghan));
            Assert.AreNotEqual(cast, world.Ai.ActionPose(kerghan, world.Ai.NowMs)?.Play.Run, "the picture left with it");
            casts[began.Spell] = casts.GetValueOrDefault(began.Spell) + 1;
        }
        Assert.IsNull(session.QueryHeroLife()!.Record.DeathTimeMs, "setup: the hero lives");
        CollectionAssert.AreEquivalent(Spells, casts.Keys.ToArray(), "both spells");
        // His own body's ART.
        Assert.AreEqual(ActionClip.Of(10, 9, 5) with { GoesOnAtOnce = true }, clip);

        // A load inside the clip shows the rest of it and releases the spell once.
        var saves = Directory.CreateTempSubdirectory("arc-magic-6284-").FullName;
        try
        {
            Assert.IsTrue(PlayOn(2));
            Assert.IsTrue(Playing() is { Top.Node: 2 }, "setup: before the release");
            var slot = world.QuickSave(saves);
            world.Frames(3);
            world.Load(slot);
            world.StartAi();
            var from = world.CastNotices.Count;
            world.Frames(1);
            Assert.IsNotNull(world.Ai.ActionPose(kerghan, world.Ai.NowMs), "the loaded game shows the clip");
            var cast = Playing()!.Handle;
            for (var i = 0; i < 60 && Playing()?.Handle == cast; i++) world.Frames(1);
            Assert.AreNotEqual(cast, Playing()?.Handle);
            Assert.AreEqual(1, world.CastNotices.Skip(from).Count(n => n.Kind == AreaAiNoticeKind.Release && n.Npc == kerghan));
        }
        finally { Directory.Delete(saves, recursive: true); }

        // Brought to 0 hit points inside the clip he does not fall: his dying script 3061 ends the game in place of the kill's default. The clip still runs out, and he casts no more.
        world.Session.SetCombatMode(world.Session.Version, SessionCombatant.Hero, true, SessionCombatModeContext.RealTime);
        world.Ai.HeroAttacked(kerghan);
        Assert.IsTrue(PlayOn(1), $"he casts again after the load: {world.Ai.TraceOf(kerghan)?.Spell}");
        var last = Playing()!.Handle;
        var before = world.CastNotices.Count;
        world.ScriptWrites.Damage(kerghan, 100_000, 0, true);
        Assert.IsTrue(world.Session.QueryNpcDead(kerghan));
        for (var i = 0; i < 40 && Playing()?.Handle == last; i++) world.Frames(1);
        world.Frames(200);
        Assert.IsNull(Playing(), "no cast hangs");
        Assert.IsNull(world.Ai.ActionPose(kerghan, world.Ai.NowMs));
        Assert.AreEqual(0, world.CastNotices.Skip(before).Count(n => n.Kind == AreaAiNoticeKind.Cast && n.Npc == kerghan));
        Console.WriteLine($"{mode}: casts {string.Join(",", casts.Select(c => $"{c.Key}x{c.Value}"))} clip {clip}");
    }
}
