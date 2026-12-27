using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-AI-1653 (ledger VBG19; the shown-pose test 0x426E80, the unconceal goal's end node 0x42AFB0 → 0x45EE30): a concealed follower shows the crouch art
/// (animation 5), so its own goal runs stand it up first (the executor's unconceal step); the end node ends its concealment through the session only
/// when its leader is not concealed. Invented open map: a party member B and an observer A. No original data.
/// </summary>
[TestClass]
public sealed class AreaAiHostFollowerUnconcealTests
{
    private static (AreaAiHostRebindTests.Fixture Fixture, AreaAiHost Host) Setup()
    {
        var f = AreaAiHostRebindTests.Open();
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ForceJoinParty(f.Session.Version, f.B).Disposition);
        return (f, Build(f));
    }

    private static AreaAiHost Build(AreaAiHostRebindTests.Fixture f) =>
        f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f), new AreaAiNpc(f.B, f.RowB, new(40, 10))]) with { Shared = AreaAiEmptyScene.Shared with { Timing = GaitTiming.HumanFixed } });

    [TestMethod]
    public void A_follower_of_the_sneaking_hero_shows_the_crouch_and_the_hero_never_does()
    {
        var (f, host) = Setup();
        using var _ = f;
        Assert.IsFalse(host.Mover(f.B).Concealed || host.Mover(f.B).Prowling, "an ordinary follower stands");
        f.Session.ToggleHeroConcealment(f.Session.Version);
        var mover = host.Mover(f.B);
        Assert.IsTrue(mover.Concealed && mover.Prowling, "the flag crouches it: the shown art is animation 5");
        Assert.AreEqual(AiExecutorRules.ConcealedAnimation, host.ShownAnimation(f.B));
        Assert.IsFalse(host.Mover(f.A).Concealed, "another NPC is not touched");
        Assert.IsFalse(host.Mover(AiSchedulerRules.Pc).Concealed || host.Mover(AiSchedulerRules.Pc).Prowling, "the hero's run is the hero host's: no concealed fact");
        f.Session.ToggleHeroConcealment(f.Session.Version);
        Assert.IsFalse(host.Mover(f.B).Concealed || host.Mover(f.B).Prowling, "the clear stands it again");
        Assert.AreEqual(0, host.ShownAnimation(f.B));
    }

    // ARC-RENDER-2539 (0x42EDC0): a flagged critter below prowling expert steps the stealth walk; an unflagged one walks.
    [TestMethod]
    public void A_concealed_follower_below_expert_steps_the_stealth_walk_and_an_ordinary_one_walks()
    {
        var (f, host) = Setup();
        using var _ = f;
        var walkMs = host.BeginStep(f.B, new CellCoord(41, 10), running: false);
        Assert.IsFalse(host.Movers.Of(f.B)!.Sneaking, "an ordinary follower walks");
        f.Session.ToggleHeroConcealment(f.Session.Version);
        var sneakMs = host.BeginStep(f.B, new CellCoord(42, 10), running: false);
        var mover = host.Movers.Of(f.B)!;
        Assert.IsTrue(mover.Sneaking && !mover.Running, "an untrained prowler sneaks");
        Assert.IsTrue(sneakMs > walkMs, $"the stealth walk is slower than the walk: {sneakMs} against {walkMs} ms");
        Assert.AreEqual(sneakMs, mover.StepMs);
        host.BeginStep(f.B, new CellCoord(43, 10), running: true);
        Assert.IsTrue(host.Movers.Of(f.B)!.Sneaking && !host.Movers.Of(f.B)!.Running, "a run wanted is ignored (0x42EDC0)");
        f.Session.ToggleHeroConcealment(f.Session.Version);
        host.BeginStep(f.B, new CellCoord(44, 10), running: false);
        Assert.IsFalse(host.Movers.Of(f.B)!.Sneaking, "the flag cleared: the walk again");
    }

    [TestMethod]
    public void The_unconceal_of_a_follower_of_the_sneaking_hero_only_stands_it_up()
    {
        var (f, host) = Setup();
        using var _ = f;
        f.Session.ToggleHeroConcealment(f.Session.Version);
        Assert.IsTrue(host.Mover(f.B).Concealed);
        var revision = f.Session.Version.Revision;
        Assert.AreEqual(1, host.Unconceal(f.B));
        Assert.AreEqual(revision, f.Session.Version.Revision, "the leader is concealed: the session is not touched");
        Assert.IsTrue(f.Session.IsConcealed(SessionCombatant.Critter(f.B)));
        var mover = host.Mover(f.B);
        Assert.IsFalse(mover.Concealed, "it stands, so the next goal run does not unconceal it again");
        Assert.IsTrue(mover.Prowling, "but it still prowls, so its end node crouches it again");
        host.ShowArt(f.B, AiExecutorRules.ConcealedAnimation, 0);
        Assert.IsTrue(host.Mover(f.B).Concealed, "the end node's crouch art is the next run's unconceal test");
    }

    // The combat-mode toggle (0x4B3F80, ledger R6340-3) refuses, both ways, an NPC that shows the crouch; the concealment flag alone refuses nothing.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_crouching_follower_neither_enters_nor_leaves_combat_mode_and_a_concealed_one_that_stands_or_walks_does(bool walks)
    {
        var (f, host) = Setup();
        using var _ = f;
        var follower = SessionCombatant.Critter(f.B);
        f.Session.ToggleHeroConcealment(f.Session.Version);
        Assert.AreEqual(AiExecutorRules.ConcealedAnimation, host.ShownAnimation(f.B), "setup: it crouches");

        var entry = host.EnterCombatMode(f.B)!;
        Assert.AreEqual(SessionCombatModeRefusal.Concealed, entry.Refusal, "the entry");
        Assert.IsFalse(f.Session.QueryCombatMode(follower));

        StandOrWalk();
        Assert.AreEqual(SessionCombatModeRefusal.None, host.EnterCombatMode(f.B)!.Refusal);
        Assert.IsTrue(f.Session.QueryCombatMode(follower), "concealed, it enters once the crouch is not shown");

        host.ShowArt(f.B, AiExecutorRules.ConcealedAnimation, 0);
        host.LeaveCombatMode(f.B);
        Assert.IsTrue(f.Session.QueryCombatMode(follower), "the crouch refuses the exit");

        StandOrWalk();
        host.LeaveCombatMode(f.B);
        Assert.IsFalse(f.Session.QueryCombatMode(follower), "concealed, it leaves once the crouch is not shown");

        // An attack goal's unconceal stands the follower up; a follow goal has none and steps from the crouch.
        void StandOrWalk()
        {
            if (!walks) host.Unconceal(f.B);
            else
            {
                host.BeginStep(f.B, new CellCoord(host.Tile(f.B)!.Value.X + 1, 10), running: false);
                Assert.IsTrue(host.Movers.Of(f.B)!.Sneaking, "setup: it steps the stealth walk");
            }
            Assert.AreEqual(0, host.ShownAnimation(f.B), "neither shows the crouch");
            Assert.IsTrue(f.Session.IsConcealed(follower), "setup: the flag stays under the concealed hero");
        }
    }

    // The step start (0x42E9B0) of a follower whose own walk takes the step: only a step that begins replaces the crouch.
    [TestMethod]
    public void A_step_of_the_companion_groups_walk_ends_the_crouch_and_a_refused_one_keeps_it()
    {
        var f = AreaAiHostRebindTests.Open();
        using var _ = f;
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ForceJoinParty(f.Session.Version, f.B).Disposition);
        var walks = new AreaAiRouteTests.Walks(new AreaAiNpc(f.B, f.RowB, new(40, 10))) { Refuses = true };
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f)]) with
            { Shared = AreaAiEmptyScene.Shared with { Timing = GaitTiming.HumanFixed, Followers = walks, Companions = () => [(f.B, f.RowB.Key, walks.Cells[f.B])] } });
        f.Session.ToggleHeroConcealment(f.Session.Version);

        host.BeginStep(f.B, new CellCoord(41, 10), running: false);
        Assert.AreEqual(AiExecutorRules.ConcealedAnimation, host.ShownAnimation(f.B), "refused: it still crouches");
        Assert.AreEqual(SessionCombatModeRefusal.Concealed, host.EnterCombatMode(f.B)!.Refusal);

        walks.Refuses = false;
        host.BeginStep(f.B, new CellCoord(41, 10), running: false);
        Assert.AreEqual(new CellCoord(41, 10), walks.Cells[f.B], "setup: the group took the step");
        Assert.AreEqual(0, host.ShownAnimation(f.B));
        Assert.IsTrue(host.EnterCombatMode(f.B)!.InCombatMode);
    }

    [TestMethod]
    public void The_unconceal_of_a_concealed_follower_whose_hero_is_not_concealed_ends_its_concealment()
    {
        var (before, _) = Setup();
        using var saved = before;
        Assert.AreEqual(GameSessionDisposition.Changed, before.Session.WaitParty(before.Session.Version, before.B).Disposition);
        using var f = before.Reload(snapshot => AreaAiHostRebindTests.WithConcealedNpc(snapshot, before.B));
        var host = Build(f);
        Assert.IsTrue(f.Session.IsConcealed(SessionCombatant.Critter(f.B)), "setup: a waiting NPC a save holds concealed");
        Assert.IsTrue(host.Mover(f.B).Concealed);
        var revision = f.Session.Version.Revision;
        host.Unconceal(f.B);
        Assert.AreEqual(revision + 1, f.Session.Version.Revision);
        Assert.IsFalse(f.Session.IsConcealed(SessionCombatant.Critter(f.B)));
        Assert.IsFalse(host.Mover(f.B).Concealed || host.Mover(f.B).Prowling);
    }

    [TestMethod]
    public void The_unconceal_of_the_hero_changes_nothing()
    {
        var (f, host) = Setup();
        using var _ = f;
        f.Session.ToggleHeroConcealment(f.Session.Version);
        var revision = f.Session.Version.Revision;
        Assert.AreEqual(1, host.Unconceal(AiSchedulerRules.Pc));
        Assert.AreEqual(revision, f.Session.Version.Revision);
        Assert.IsTrue(f.Session.IsConcealed(SessionCombatant.Hero));
    }
}
