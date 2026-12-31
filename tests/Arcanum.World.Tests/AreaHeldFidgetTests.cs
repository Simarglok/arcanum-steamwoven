using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Residency;
using Arcanum.World;
using GamepadLab.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-COMBAT-4061 (ledger ATB10, ATB16, ATB25, ATB26, ATB32, ATB33): the combat-mode, idle-restart and auto-animator fidgets as held goal-2 runs. Invented sectors and NPCs (the rebind
/// tests' fixture), no original data.
/// </summary>
[TestClass]
public sealed class AreaHeldFidgetTests
{
    private const int Frames = 3;

    // The NPC is A, or with <paramref name="auto"/> B, whose row carries the auto-animate bit (critter flags 2, 0x2).
    private static (AreaAiHostRebindTests.Fixture F, AreaAiHost Host, Arcanum.World.FrameStep Step) Setup(bool auto = false, CellCoord? at = null)
    {
        var f = AreaAiHostRebindTests.Open(changeB: row => auto ? row with { EffectiveFields = [.. row.EffectiveFields.Select(x => x.Slot == 37 ? x with { Number = 0x2 } : x)] } : row);
        var npc = auto ? new AreaAiNpc(f.B, f.RowB, AreaAiHostRebindTests.HeroCell) : at is { } cell ? new AreaAiNpc(f.A, f.RowA, cell) : AreaAiHostRebindTests.NpcA(f);
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [npc]) with { AnimationClip = (_, animation) => animation == 0 ? new(Frames, 10) : null });
        var step = host.Frames();
        host.Frame(0);
        host.DrainNotices();
        return (f, host, step);
    }

    private static GoalRun? Held(AreaAiHostRebindTests.Fixture f, string who) => f.Session.QueryGoals().RunsOf(who).FirstOrDefault(r => r.Bottom.Goal == GoalType.Fidget);

    // The distinct stand frames shown over <paramref name="steps"/> advances.
    private static List<int> Shown(AreaAiHost host, Arcanum.World.FrameStep step, string who, int steps = 100)
    {
        var shown = new List<int>();
        for (var i = 0; i < steps; i++)
        {
            step.AdvanceHost(20);
            var frame = host.ArtOf(who)?.Frame ?? 0;
            if (shown.Count == 0 || shown[^1] != frame) shown.Add(frame);
        }
        return shown;
    }

    [TestMethod]
    public void An_npc_entering_combat_mode_loops_its_stand_art_until_it_leaves()
    {
        var (f, host, step) = Setup();
        using var _ = f;

        host.EnterCombatMode(f.A);
        var shown = Shown(host, step, f.A);

        Assert.IsNotNull(Held(f, f.A), "the run does not end by itself");
        Assert.IsTrue(shown.Count(frame => frame == Frames - 1) >= 2, "it played more than once: " + string.Join(" ", shown));

        host.LeaveCombatMode(f.A);

        Assert.IsNull(Held(f, f.A));
        Assert.IsNull(host.ArtOf(f.A), "it stands again");
    }

    [TestMethod]
    public void A_done_run_in_combat_mode_is_followed_by_the_fidget_once_its_slot_is_free()
    {
        var (f, host, step) = Setup();
        using var _ = f;
        host.EnterCombatMode(f.A);
        Assert.IsTrue(host.StartPleaseMove(f.A, AiSchedulerRules.Pc), "setup: another run replaces the fidget");
        Assert.IsNull(Held(f, f.A));

        for (var i = 0; i < 100 && Held(f, f.A) is null; i++) step.AdvanceHost(50);

        Assert.IsNotNull(Held(f, f.A), host.TraceOf(f.A)?.Step);
        Assert.AreEqual(1, f.Session.QueryGoals().RunsOf(f.A).Length);
    }

    // The fidget start asks the main run (0x435BD0, 0x423300): a spread out run beside the done run hides nothing, a walk does.
    [TestMethod]
    [DataRow(GoalType.SpreadOut, true)]
    [DataRow(GoalType.MoveToTile, false)]
    public void A_done_run_beside_a_spread_out_is_followed_by_the_fidget_too(GoalType beside, bool held)
    {
        var (f, host, _) = Setup();
        using var fixture = f;
        host.EnterCombatMode(f.A);
        host.InterruptAnimations(f.A);
        GoalHandle Start(GoalType goal)
        {
            var started = f.Session.StartGoal(new(f.A, GoalStarters.NoInterrupt, new GoalFrame(goal)), new Ports());
            Assert.IsTrue(started.Started);
            return started.Handle!.Value;
        }
        var ending = Start(GoalType.Attack);
        Start(beside);

        host.IdleRestart(f.A, ending);
        Assert.IsTrue(f.Session.InterruptGoal(ending, GoalInterruptRules.MaxLevel).Succeeded);
        host.GoalStepClosed();

        Assert.AreEqual(held, Held(f, f.A) is not null);
    }

    private sealed class Ports : IGoalStartPorts
    {
        public bool GatePasses(GoalStartRequest request) => true;
        public bool Loading => false;
        public bool IsDestroyed(string owner) => false;
    }

    [TestMethod]
    public void An_auto_animator_gets_its_fidget_at_the_insert_and_not_back_after_an_outside_stop()
    {
        var (f, host, step) = Setup(auto: true);
        using var _ = f;
        Assert.IsNotNull(Held(f, f.B), "the first frame's insert");

        host.InterruptAnimations(f.B);
        host.Frame(1);
        step.AdvanceHost(500);

        Assert.IsNull(Held(f, f.B), "an interrupt restarts nothing and the NPC was inserted already");
    }

    [TestMethod]
    public void An_auto_animator_gets_its_fidget_at_each_load_of_its_sector()
    {
        using var f = AreaAiHostRebindTests.Open(changeB: row => row with { EffectiveFields = [.. row.EffectiveFields.Select(x => x.Slot == 37 ? x with { Number = 0x2 } : x)] });
        var map = new SessionMapId(AreaAiHostRebindTests.Map);
        var at = AreaAiHostRebindTests.HeroCell;
        var opened = AreaResidency.OpenWhole(f.Session, map, new("test", new(MapResidentRowsStatus.Ready, [new(f.B, SessionResidentKind.Npc, at)], ""), new(8, 8)), null);
        Assert.AreEqual(ResidencyStatus.Open, opened!.Residency.Status, opened.Residency.Detail);
        void Touch(CellCoord cell) => Assert.AreEqual(GameSessionFailure.None, f.Session.TouchSectors(f.Session.Version, map, [cell]).Failure);
        bool Loaded() => f.Session.QuerySectorLoaded(map, ResidentSector.Of(at)) == true;
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [new AreaAiNpc(f.B, f.RowB, at)]) with { AnimationClip = (_, animation) => animation == 0 ? new(Frames, 10) : null });
        host.Frames();

        host.Frame(0);
        Assert.IsFalse(Loaded(), "setup: its sector is not loaded");
        Assert.IsNull(Held(f, f.B), "it is in no sector's list yet");

        Touch(at);
        host.Frame(20);
        Assert.IsNotNull(Held(f, f.B), "the load inserts it");

        f.Session.KillGoals(f.B);
        host.Frame(40);
        Assert.IsNull(Held(f, f.B), "the same loaded sector gives no second one");
        for (var i = 0; i < 40 && Loaded(); i++) Touch(new((1 + i % 7) * 64, (1 + i / 7) * 64));
        Assert.IsFalse(Loaded(), "setup: the other sectors evicted it");
        host.Frame(60);
        Assert.IsNull(Held(f, f.B));
        Touch(at);
        host.Frame(80);
        Assert.IsNotNull(Held(f, f.B), "and the next load again");
    }

    [TestMethod]
    public void A_looping_holder_far_from_the_hero_keeps_one_run_and_shows_the_standing_art()
    {
        var (f, host, step) = Setup(at: new CellCoord(5, 60));
        using var _ = f;
        host.EnterCombatMode(f.A);
        var held = Held(f, f.A)?.Handle;
        Assert.IsNotNull(held);

        var shown = Shown(host, step, f.A);

        Assert.AreEqual(held, Held(f, f.A)?.Handle, "no run per frame");
        CollectionAssert.AreEqual(new[] { 0 }, shown);
    }

    [TestMethod]
    public void The_heros_fidget_follows_its_combat_mode_and_its_concealment()
    {
        var (f, host, _) = Setup();
        using var fixture = f;
        f.Session.SetCombatMode(f.Session.Version, SessionCombatant.Hero, true, SessionCombatModeContext.RealTime);
        host.Frame(1);
        Assert.IsNotNull(Held(f, AiSchedulerRules.Pc), "the entry");

        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ToggleHeroConcealment(f.Session.Version).Disposition);
        host.Frame(2);
        Assert.IsNull(Held(f, AiSchedulerRules.Pc), "concealing ends it");

        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ToggleHeroConcealment(f.Session.Version).Disposition);
        host.Frame(3);
        Assert.IsNotNull(Held(f, AiSchedulerRules.Pc), "cleared in combat mode");

        f.Session.SetCombatMode(f.Session.Version, SessionCombatant.Hero, false, SessionCombatModeContext.RealTime);
        host.Frame(4);
        Assert.IsNull(Held(f, AiSchedulerRules.Pc), "leaving");
    }

    private static GoalRun[] Fidgets(AreaAiHostRebindTests.Fixture f, string who) => f.Session.QueryGoals().RunsOf(who).Where(r => r.Bottom.Goal == GoalType.Fidget).ToArray();

    // A load: the session saved and restored, with a new host over the same scene, as the viewer builds it.
    private static (AreaAiHostRebindTests.Fixture F, AreaAiHost Host, Arcanum.World.FrameStep Step) Reload(AreaAiHostRebindTests.Fixture saved, bool auto = false)
    {
        var f = saved.Reload();
        var npc = auto ? new AreaAiNpc(f.B, f.RowB, AreaAiHostRebindTests.HeroCell) : AreaAiHostRebindTests.NpcA(f);
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [npc]) with { AnimationClip = (_, animation) => animation == 0 ? new(Frames, 10) : null });
        return (f, host, host.Frames());
    }

    [TestMethod]
    public void A_held_fidget_is_saved_and_a_load_restores_the_run_with_the_frame_it_showed()
    {
        // ARC-COMBAT-4099 (ATB34, SV2): the run of a critter that is only in combat mode.
        var (f, host, step) = Setup();
        using var _ = f;
        host.EnterCombatMode(f.A);
        for (var i = 0; i < 100 && (host.ArtOf(f.A)?.Frame ?? 0) == 0; i++) step.AdvanceHost(20);
        var held = Held(f, f.A)!;
        var art = host.ArtOf(f.A);
        Assert.IsNotNull(art, "setup: saved in the middle of a play");

        var (g, loaded, loadedStep) = Reload(f);
        using var __ = g;

        Assert.AreEqual(held.Handle, Fidgets(g, g.A).Single().Handle, "the saved run, in its slot");
        Assert.AreEqual(art, loaded.ArtOf(g.A), "it shows the frame it showed");
        loaded.Frame(0);
        Assert.IsTrue(Shown(loaded, loadedStep, g.A).Count(frame => frame == Frames - 1) >= 2, "it loops on");
        Assert.AreEqual(held.Handle, Fidgets(g, g.A).Single().Handle);
    }

    [TestMethod]
    public void A_fidget_saved_between_its_plays_loads_standing()
    {
        // ARC-COMBAT-4099: a far holder waits with the standing art while its frame keeps the last play's index.
        var (f, host, _) = Setup(at: new CellCoord(5, 60));
        using var fixture = f;
        host.EnterCombatMode(f.A);
        var held = Held(f, f.A)!.Handle;
        Assert.AreEqual(SessionGoalFailure.None, f.Session.ReplaceGoalFrames(held, [new GoalFrame(GoalType.Fidget) { Node = 3, FrameIndex = Frames - 1, RestMs = 100 }]));

        var (g, loaded, _) = Reload(f);
        using var __ = g;

        Assert.AreEqual(held, Fidgets(g, g.A).Single().Handle);
        Assert.IsNull(loaded.ArtOf(g.A));
    }

    [TestMethod]
    public void A_loaded_auto_animator_holds_exactly_one_fidget()
    {
        // ARC-COMBAT-4099: the load's insert (0x435CE0) meets the restored run and starts no second one.
        var (f, _, step) = Setup(auto: true);
        using var fixture = f;
        step.AdvanceHost(200);
        var held = Held(f, f.B)!.Handle;

        var (g, loaded, loadedStep) = Reload(f, auto: true);
        using var __ = g;
        loaded.Frame(0);
        loadedStep.AdvanceHost(20);

        Assert.AreEqual(held, Fidgets(g, g.B).Single().Handle);
        Shown(loaded, loadedStep, g.B);
        Assert.AreEqual(1, Fidgets(g, g.B).Length);
    }

    [TestMethod]
    public void The_heros_held_fidget_is_saved_and_the_first_frames_after_a_load_start_no_second_one()
    {
        var (f, host, _) = Setup();
        using var fixture = f;
        f.Session.SetCombatMode(f.Session.Version, SessionCombatant.Hero, true, SessionCombatModeContext.RealTime);
        host.Frame(1);
        var held = Held(f, AiSchedulerRules.Pc)!.Handle;

        var (g, loaded, _) = Reload(f);
        using var __ = g;
        loaded.Frame(0);
        loaded.Frame(1);

        Assert.AreEqual(held, Fidgets(g, AiSchedulerRules.Pc).Single().Handle);
    }

    private sealed class OpenPorts : IGoalStartPorts
    {
        public bool GatePasses(GoalStartRequest request) => true;
        public bool Loading => false;
        public bool IsDestroyed(string owner) => false;
    }

    [TestMethod]
    public void A_window_move_that_forgets_a_standing_npc_ends_its_fidget_and_keeps_its_overlay()
    {
        var (f, host, _) = Setup();
        using var fixture = f;
        var overlay = f.Session.StartGoal(new(f.A, GoalStarters.NoInterrupt, new GoalFrame(GoalType.EyeCandy)), new OpenPorts());
        Assert.IsTrue(overlay.Started, $"setup: {overlay.Failure} {overlay.Outcome}");
        host.EnterCombatMode(f.A);
        Assert.IsNotNull(Held(f, f.A), "setup: it holds its fidget");

        host.Rebind(f.Scene(64, AreaStepSnapshot.Union([AreaAiHostRebindTests.Sector(1, 0), AreaAiHostRebindTests.Sector(2, 0)]), []));

        Assert.IsNull(Held(f, f.A));
        Assert.IsTrue(f.Session.QueryGoals().TryGet(overlay.Handle!.Value, out var kept) && !kept.Done, "the overlay stays");
    }

    [TestMethod]
    public void The_round_starts_sweep_ends_a_held_fidget()
    {
        var (f, host, _) = Setup();
        using var fixture = f;
        host.EnterCombatMode(f.A);
        Assert.IsNotNull(Held(f, f.A), "setup: it holds its fidget");

        f.Session.SweepGoalsForRoundStart();

        Assert.IsNull(Held(f, f.A));
    }

    [TestMethod]
    public void The_right_buttons_idle_restart_holds_a_new_fidget_in_combat_mode_only()
    {
        // ARC-COMBAT-4100 (ATB32, ATB35): the level-3 interrupt of the right release, then 0x4B4320.
        var (f, host, _) = Setup();
        using var fixture = f;
        Assert.IsFalse(host.RestartHeroIdle(), "out of combat mode");
        Assert.IsNull(Held(f, AiSchedulerRules.Pc));

        f.Session.SetCombatMode(f.Session.Version, SessionCombatant.Hero, true, SessionCombatModeContext.RealTime);
        host.Frame(1);
        var entry = Held(f, AiSchedulerRules.Pc)!.Handle;
        Assert.IsFalse(host.RestartHeroIdle(), "a held fidget gets no second one");

        f.Session.InterruptGoals(AiSchedulerRules.Pc, GoalInterruptRules.OrdinaryActions);
        Assert.IsNull(Held(f, AiSchedulerRules.Pc), "level 3 ends it");
        Assert.IsTrue(host.RestartHeroIdle());
        Assert.AreNotEqual(entry, Held(f, AiSchedulerRules.Pc)!.Handle);

        // A leave the same release made, before any frame saw it.
        f.Session.SetCombatMode(f.Session.Version, SessionCombatant.Hero, false, SessionCombatModeContext.RealTime);
        f.Session.InterruptGoals(AiSchedulerRules.Pc, GoalInterruptRules.OrdinaryActions);
        Assert.IsFalse(host.RestartHeroIdle(), "left combat mode");
        host.Frame(2);
        Assert.IsNull(Held(f, AiSchedulerRules.Pc));
    }
}
