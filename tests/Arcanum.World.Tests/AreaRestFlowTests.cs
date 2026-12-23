using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.World;

namespace Arcanum.World.Tests;

/// <summary>ARC-DEV-4424: the sleep window's order of work and the clock's frame order, over a recording live side (the viewer's smoke stages keep the drawing and the input).</summary>
[TestClass]
public sealed class AreaRestFlowTests
{
    private static readonly AreaObjectKey BedKey = new("map", 0, AreaSourceKind.Static, null, 1, 0, "bed", 1);

    internal sealed class Live : IAreaRestLive
    {
        public readonly List<string> Calls = [];
        public bool Active { get; set; } = true;
        public object? Session { get; set; } = new();
        public bool WindowOpen { get; set; }
        public bool TownMapUnread { get; set; }
        public long NowMs { get; set; }
        public bool FrozenFrame { get; set; }
        public int Clock = 12;
        public void PrepareWindow() => Calls.Add("prepare");
        public bool InCombat, LeaveRefused, ModeRefused, JumpThrows;
        public AreaBedRefusal? Refusal;
        public double Fade;

        public SessionCombatExit CombatExit() => new();
        public AreaRestFacts Facts(SessionCombatExit exit, bool bed) => new(false, WindowOpen, false, WaitTown ? AreaRestTownMap.WaitAllowed : AreaRestTownMap.None, InCombat, true, bed);
        public bool TryLeaveCombatMode(SessionCombatExit exit) { Calls.Add("leave-combat"); return !LeaveRefused; }
        public AreaBedRefusal? BedScript(AreaObjectKey bed) { Calls.Add("bed-script"); return Refusal; }
        public void Decided(AreaRestOpening opening, bool bed) { }
        public void Notice(int message) => Calls.Add($"notice {message}");
        public void Status(string detail) => Calls.Add("status " + detail);
        public void TownMapNotReadYet() => Calls.Add("town-unread");
        public bool OpenWindow(AreaRestRun run) { Calls.Add("open-window"); return WindowOpen = !ModeRefused; }
        public void Opened(AreaRestRun run, AreaObjectKey? bed) => Calls.Add("opened");
        public void CloseWindow() { Calls.Add("close-window"); WindowOpen = false; }
        public void LeaderSleeping() => Calls.Add("leader-sleeping");
        public bool EndMaintainedSpells() { Calls.Add("end-spells"); return true; }
        public void PressedButton(int button, AreaRestRun run, bool spellsEnded) => Calls.Add($"pressed {run.Code}");
        /// <summary>A test over a real session: its frame step's jump and its heal, in place of the recorded ones.</summary>
        public Action<long, Action>? SessionJump;
        public Func<bool, AreaRestHealed>? SessionHeal;
        public bool WaitTown;
        public void Jump(long gameMs, Action beforeEvents)
        {
            Calls.Add($"jump {gameMs}");
            if (JumpThrows) throw new InvalidOperationException();
            Clock = (Clock + 1) % 24;
            if (SessionJump is { } jump) { jump(gameMs, beforeEvents); return; }
            beforeEvents();
            Calls.Add("events");
        }
        public int Hour(object session) => Clock;
        public AreaRestHealed Heal(object session, int kind, bool heal) { Calls.Add($"heal {kind} {heal}"); return SessionHeal?.Invoke(heal) ?? new(1, false, false); }
        public void Stepped(int code, int hour, AreaRestHealed healed, AreaRestEnd end) => Calls.Add($"step {code} {end}");
        public void ApplyLight() => Calls.Add("light");
        public void SetFade(double alpha) => Fade = alpha;
        public void RestStopped() => Calls.Add("stopped");
        public void RestEnded() => Calls.Add("ended");

        public string Take() { var calls = string.Join(", ", Calls); Calls.Clear(); return calls; }
    }

    private static (Live Live, AreaBedOccupancy Beds, AreaRestFlow Flow) Make()
    {
        var live = new Live();
        var beds = new AreaBedOccupancy();
        return (live, beds, new AreaRestFlow(live, beds));
    }

    [TestMethod]
    public void A_bed_answers_its_script_then_seats_the_hero()
    {
        var (live, beds, flow) = Make();
        live.Refusal = new(AreaRestMessages.ScriptRefused, null);
        live.InCombat = true;
        flow.Open(BedKey);
        Assert.AreEqual($"leave-combat, bed-script, notice {AreaRestMessages.ScriptRefused}", live.Take());
        Assert.IsNull(flow.Run);
        Assert.IsNull(beds.Occupant(BedKey));

        live.InCombat = false;
        live.Refusal = new(null, "not modelled");
        flow.Open(BedKey);
        Assert.AreEqual("bed-script, status not modelled", live.Take());

        live.Refusal = null;
        Assert.IsTrue(beds.Seat(BedKey, "npc:other"));
        flow.Open(BedKey);
        Assert.AreEqual($"bed-script, notice {AreaRestMessages.BedOccupied}", live.Take());
        Assert.AreEqual("npc:other", beds.Occupant(BedKey));
        Assert.IsTrue(beds.Unseat(BedKey, "npc:other"));

        flow.Open(BedKey);
        Assert.AreEqual("bed-script, prepare, open-window, opened", live.Take());
        Assert.AreEqual(AreaScriptHost.PcCode, beds.Occupant(BedKey));

        // The second open (the key S) closes the window and empties the bed.
        flow.Open(BedKey);
        Assert.AreEqual("close-window, stopped, ended", live.Take());
        Assert.IsNull(beds.Occupant(BedKey));
    }

    [TestMethod]
    public void A_refusal_or_a_refused_mode_change_leaves_no_window_and_an_empty_bed()
    {
        var (live, beds, flow) = Make();
        live.ModeRefused = true;
        flow.Open(BedKey);
        Assert.AreEqual("bed-script, prepare, open-window", live.Take());
        Assert.IsNull(flow.Run);
        Assert.IsNull(flow.Bed);
        Assert.IsNull(beds.Occupant(BedKey));

        live.ModeRefused = false;
        live.InCombat = live.LeaveRefused = true;
        flow.Open();
        Assert.AreEqual($"leave-combat, notice {AreaRestMessages.CombatRefused}", live.Take());

        live.TownMapUnread = true;
        flow.Open();
        Assert.AreEqual("town-unread", live.Take());
        live.Active = false;
        flow.Open();
        Assert.AreEqual("", live.Take());
    }

    [TestMethod]
    public void A_press_darkens_once_and_a_due_step_jumps_heals_and_ends_in_order()
    {
        var (live, _, flow) = Make();
        flow.Open();
        live.Take();
        live.NowMs = 1_000;
        flow.Press(1);
        Assert.AreEqual("leader-sleeping, end-spells, pressed 2", live.Take());
        Assert.IsTrue(flow.Dark);

        // A second press restarts the chain and runs the press's work again; the screen stays dark.
        live.NowMs = 1_010;
        var covered = flow.Fade.Alpha(1_500);
        flow.Press(1);
        // The fade goes on from the first press.
        Assert.AreEqual(covered, flow.Fade.Alpha(1_500));
        Assert.AreEqual("leader-sleeping, end-spells, pressed 2", live.Take());
        Assert.AreEqual(2, flow.Presses);

        // ARC-UI-5434 (VJ8): both presses' steps wait for the end of the fade the first one started.
        live.NowMs = 1_000 + AreaRestFade.DurationMs - 1;
        flow.Tick();
        Assert.AreEqual("", live.Take());
        Assert.IsLessThan(1d, live.Fade);
        live.NowMs++;
        flow.Tick();
        Assert.AreEqual(1d, live.Fade);
        Assert.AreEqual($"jump {AreaRestRules.StepGameMs}, heal {AreaRestRules.GroundHealKind} True, step 2 {AreaRestEnd.Continue}, events", live.Take());

        // Under the black screen a press waits its 50 ms only.
        flow.Press(1);
        Assert.AreEqual(live.NowMs + AreaRestRun.FirstStepMs, flow.Run!.DueMs);
        live.Take();
        live.NowMs += AreaRestRun.FirstStepMs;
        flow.Tick();
        Assert.AreEqual($"jump {AreaRestRules.StepGameMs}, heal {AreaRestRules.GroundHealKind} True, step 2 {AreaRestEnd.Continue}, events", live.Take());

        live.FrozenFrame = true;
        live.NowMs += AreaRestRun.StepGapMs;
        flow.Tick();
        Assert.AreEqual("", live.Take());
        live.FrozenFrame = false;
        flow.Tick();
        Assert.AreEqual($"jump {AreaRestRules.StepGameMs}, heal {AreaRestRules.GroundHealKind} True, step 1 {AreaRestEnd.Done}, close-window, light, stopped, ended, events", live.Take(), "the hour's events fire after the end tests, and after the stop when the step was the last");
        Assert.IsNull(flow.Run);
        Assert.IsFalse(flow.Dark);
        // The picture comes back from black, not from a part of the fade.
        Assert.AreEqual(1d, live.Fade);
        Assert.HasCount(3, flow.Log);
    }

    [TestMethod]
    public void A_bed_step_heals_as_a_bed_and_a_replaced_session_or_a_failed_jump_closes_the_window()
    {
        var (live, beds, flow) = Make();
        flow.Open(BedKey);
        flow.Press(0);
        live.Take();
        live.NowMs = AreaRestFade.DurationMs;
        flow.Tick();
        Assert.Contains($"heal {AreaRestRules.BedHealKind} True", live.Take());
        Assert.IsNull(beds.Occupant(BedKey));

        flow.Open();
        flow.Press(3);
        live.Take();
        live.Session = new();
        flow.Sync();
        // The cover is dropped first, so the light is not applied for a session that is gone.
        Assert.AreEqual("close-window, stopped, ended", live.Take());
        Assert.AreEqual(0d, live.Fade);
        Assert.IsFalse(flow.Fade.Visible());

        flow.Open();
        flow.Press(3);
        live.Take();
        live.JumpThrows = true;
        live.NowMs += AreaRestFade.DurationMs;
        Assert.ThrowsExactly<InvalidOperationException>(flow.Tick);
        Assert.IsNull(flow.Run);
        Assert.IsFalse(live.WindowOpen);
    }

    [TestMethod]
    public void A_rest_closed_during_the_fade_out_passes_no_hour_and_fades_in_from_there()
    {
        var (live, _, flow) = Make();
        flow.Open();
        flow.Press(4);
        live.NowMs = AreaRestFade.DurationMs / 2;
        flow.Tick();
        live.Take();
        flow.Open();
        Assert.AreEqual("close-window, light, stopped, ended", live.Take());
        flow.Tick();
        Assert.AreEqual(.5, live.Fade);
        live.NowMs += AreaRestFade.DurationMs;
        flow.Tick();
        Assert.AreEqual(0d, live.Fade);
        Assert.AreEqual("", live.Take());

        // A new rest pressed while the picture still fades in darkens it from there and waits for its own black.
        flow.Open();
        flow.Press(0);
        Assert.AreEqual(live.NowMs + AreaRestFade.DurationMs, flow.Run!.DueMs);
    }

    private sealed class Clock : IAreaClockLive
    {
        public readonly List<string> Calls = [];
        public object? Ambient { get; set; } = new();
        public bool MenuPaused { get; set; }
        public bool RestDark { get; set; }
        public bool HourChanged, Lands, PauseChanges;

        public void TickRest(long hostMs) => Calls.Add("rest");
        public void HandleEncounters(long hostMs) => Calls.Add("encounters");
        public void TickUnlit(long hostMs) => Calls.Add("unlit");
        public void DropUnlit() => Calls.Add("drop-unlit");
        public bool TickAmbient(long hostMs) { Calls.Add("ambient"); MenuPaused ^= PauseChanges; return HourChanged; }
        public void LogEvents() { Calls.Add("log"); if (Lands) Ambient = null; }
        public void PushLight() => Calls.Add("light");
        public void BindPalette() => Calls.Add("palette");

        public string Run() { Calls.Clear(); AreaClockOrder.Tick(this, 1); return string.Join(", ", Calls); }
    }

    [TestMethod]
    public void A_frame_runs_the_rest_before_the_game_and_holds_the_light_during_a_rest()
    {
        var clock = new Clock { HourChanged = true };
        Assert.AreEqual("rest, encounters, drop-unlit, ambient, log, encounters, light, palette", clock.Run());
        clock.RestDark = true;
        Assert.AreEqual("rest, encounters, drop-unlit, ambient, log, encounters, palette", clock.Run());
        clock.HourChanged = false;
        Assert.AreEqual("rest, encounters, drop-unlit, ambient, log, encounters", clock.Run());
        clock.PauseChanges = true;
        Assert.AreEqual("rest, encounters, drop-unlit, ambient, log, encounters, palette", clock.Run());
        clock.PauseChanges = false;
        clock.Lands = true;
        clock.HourChanged = true;
        Assert.AreEqual("rest, encounters, drop-unlit, ambient, log, encounters", clock.Run());
        Assert.AreEqual("rest, encounters, unlit, encounters", clock.Run());
    }
}
