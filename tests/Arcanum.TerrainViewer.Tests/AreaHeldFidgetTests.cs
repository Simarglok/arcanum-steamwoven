using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using GamepadLab.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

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
}
