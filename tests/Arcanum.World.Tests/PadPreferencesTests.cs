using Arcanum.Input;
using GamepadLab.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>The pad's pause rules, hold and toggle, and stick settings (docs/input/controller-schemes.md §0.6, §0.7).</summary>
[TestClass]
public sealed class PadPreferencesTests
{
    private static ControlSchemeSettings Scheme(ControlChoice choice, bool pause = true) =>
        new ControlSchemeSettings { Preferences = new(PauseRealTime: pause) }.WithChoice(choice);

    [TestMethod]
    [DataRow(ControlChoice.Original, ActiveDevice.Pad, false)]
    [DataRow(ControlChoice.Original, ActiveDevice.Touch, false)]
    [DataRow(ControlChoice.Direct, ActiveDevice.Pad, true)]
    [DataRow(ControlChoice.Direct, ActiveDevice.Touch, false)]
    [DataRow(ControlChoice.Pointer, ActiveDevice.Pad, true)]
    [DataRow(ControlChoice.Pointer, ActiveDevice.KeyboardMouse, false)]
    [DataRow(ControlChoice.TouchPad, ActiveDevice.Pad, true)]
    [DataRow(ControlChoice.TouchPad, ActiveDevice.Touch, true)]
    [DataRow(ControlChoice.TouchPad, ActiveDevice.KeyboardMouse, false)]
    public void Every_open_surface_pauses_only_for_the_device_of_a_chosen_scheme(ControlChoice choice, ActiveDevice device, bool pauses)
    {
        foreach (var open in new[] { PadPauseSurface.Radial, PadPauseSurface.TargetPick, PadPauseSurface.Window, PadPauseSurface.Window | PadPauseSurface.TargetPick })
        {
            Assert.AreEqual(pauses, PadPauseRules.Holds(Scheme(choice), device, open, inRound: false), open.ToString());
            Assert.IsFalse(PadPauseRules.Holds(Scheme(choice), device, open, inRound: true), "a turn-based round is left alone");
            Assert.IsFalse(PadPauseRules.Holds(Scheme(choice, pause: false), device, open, inRound: false), "the setting is off");
        }
        Assert.IsFalse(PadPauseRules.Holds(Scheme(choice), device, PadPauseSurface.None, inRound: false), "nothing is open");
    }

    [TestMethod]
    public void The_foundation_pauses_for_its_radial_and_lets_go_when_the_mouse_is_taken()
    {
        var foundation = new ControllerFoundation(_ => default, settings: Scheme(ControlChoice.Pointer));
        foundation.Observe(DeviceSignal.PadButton(1, 4)); foundation.Update(1.3);
        Assert.IsFalse(foundation.HoldsPause(PadPauseSurface.None, false));
        foundation.RadialOpen = true;
        Assert.IsTrue(foundation.HoldsPause(PadPauseSurface.None, false));
        foundation.RadialOpen = false;
        Assert.IsTrue(foundation.HoldsPause(PadPauseSurface.Window, false));
        foundation.Observe(DeviceSignal.Key(5)); foundation.Update(5.3);
        Assert.IsFalse(foundation.HoldsPause(PadPauseSurface.Window, false));
    }

    [TestMethod]
    [DataRow(0, .10, .5)]
    [DataRow(3, .16, .8)]
    [DataRow(5, .20, 1.0)]
    [DataRow(10, .30, 1.5)]
    [DataRow(11, .20, 1.0)]
    [DataRow(-1, .20, 1.0)]
    public void A_stick_slider_stays_within_half_of_the_normal_value(int step, double deadzone, double sensitivity)
    {
        var tuning = new StickTuning(step, step);
        Assert.AreEqual(deadzone, tuning.DeadzoneRadius, 1e-9);
        Assert.AreEqual(sensitivity, tuning.SensitivityFactor, 1e-9);
        Assert.AreEqual(default, tuning.Apply(new(deadzone, 0)), "nothing at the edge of the deadzone");
        Assert.AreEqual(sensitivity, tuning.Apply(new(0, 1)).Length, 1e-9, "the sensitivity at full deflection");
        Assert.AreEqual(default, tuning.Apply(new(double.NaN, 1)));
    }

    [TestMethod]
    public void Each_stick_has_its_own_factor_and_the_keys_keep_their_speed()
    {
        static IntentFrame Frame(Vec2 left, Vec2 right, Vec2 keys, double leftFactor, double rightFactor)
        {
            var reducer = new InputStateReducer(); reducer.SetStartupDevices([0]);
            return reducer.Reduce(new(0, left, right, KeyboardActor: keys, KeyboardCamera: keys), new() { LeftStickFactor = leftFactor, RightStickFactor = rightFactor });
        }
        var (full, none) = (new Vec2(1, 0), default(Vec2));
        var normal = Frame(full, full, none, 1, 1);
        var tuned = Frame(full, full, none, .5, 1.5);
        Assert.AreEqual(normal.Movement.X * .5, tuned.Movement.X, 1e-9);
        Assert.AreEqual(normal.CameraPan.X * 1.5, tuned.CameraPan.X, 1e-9);
        var keys = Frame(none, none, full, 1, 1);
        Assert.AreEqual(keys, Frame(none, none, full, .5, 1.5), "the keys alone are as before");
        var both = Frame(full, full, full, .5, 1.5);
        Assert.AreEqual(keys.Movement.X, both.Movement.X, 1e-9, "a slow stick does not slow the key");
        Assert.AreEqual(keys.CameraPan.X * 1.5, both.CameraPan.X, 1e-9, "a fast stick keeps its speed beside the key");
    }

    [TestMethod]
    public void The_world_takes_the_stick_settings_only_with_a_scheme()
    {
        var plain = new InputContext(CameraDeadzone: .31, ActorDeadzone: .27);
        var settings = new ControlSchemeSettings { Preferences = new() { LeftStick = new(0, 10), RightStick = new(10, 0) } };
        ControllerFoundation With(ControlChoice choice) => new(_ => default, settings: settings.WithChoice(choice));
        Assert.AreEqual(plain, With(ControlChoice.Original).Tune(plain));
        foreach (var choice in new[] { ControlChoice.Direct, ControlChoice.Pointer, ControlChoice.TouchPad })
        {
            var tuned = With(choice).Tune(plain);
            Assert.AreEqual((.10, 1.5), (Math.Round(tuned.ActorDeadzone, 9), tuned.LeftStickFactor), choice.ToString());
            Assert.AreEqual((.30, .5), (Math.Round(tuned.CameraDeadzone, 9), tuned.RightStickFactor), choice.ToString());
        }
    }

    [TestMethod]
    public void The_interface_modes_name_the_surface_and_a_window_that_waits_for_the_world_does_not_count()
    {
        foreach (var mode in Enum.GetValues<InterfaceMode>())
        {
            var pick = mode is InterfaceMode.SpellTarget or InterfaceMode.SkillTarget or InterfaceMode.ItemTarget or InterfaceMode.FollowerOrder;
            Assert.AreEqual(pick ? PadPauseSurface.TargetPick : PadPauseSurface.None, AreaPadPause.Surfaces(mode, false, false), mode.ToString());
            Assert.IsTrue(AreaPadPause.Surfaces(mode, true, false).HasFlag(PadPauseSurface.Window));
            Assert.AreEqual(PadPauseSurface.None, AreaPadPause.Surfaces(mode, true, true));
            Assert.AreEqual(PadPauseSurface.TargetPick, AreaPadPause.Surfaces(mode, false, false, thingInHand: true), "a thing to throw waits for its place");
            Assert.AreEqual(PadPauseSurface.None, AreaPadPause.Surfaces(mode, false, true, thingInHand: true));
        }
    }

    [TestMethod]
    public void The_log_hears_of_each_pause_once()
    {
        var foundation = new ControllerFoundation(_ => default);
        CollectionAssert.AreEqual(new bool?[] { null, true, null, false, null }, new[] { false, true, true, false, false }.Select(foundation.PauseChanged).ToArray());
    }

    private static readonly PromptBindings Rows = new([
        new("reveal", PromptContext.Play, "Reveal", ControllerButtons.LB, Hold: true),
        new("force", PromptContext.Play, "Force walk", Trigger: PromptTrigger.Right, Hold: true),
        new("act", PromptContext.Play, "Act", ControllerButtons.A),
        new("talk", PromptContext.Target, "Talk", ControllerButtons.A),
        new("press", PromptContext.Modal, "Press", ControllerButtons.A),
    ]);

    // One letter a frame: '1' the input is down, '0' it is up. The answer: 'S' came on, 'a' stays on, 'E' went off, '.' is off.
    private static string Play(PadHoldMode mode, string frames, bool trigger)
    {
        var actions = new PadActions(); var id = trigger ? "force" : "reveal";
        actions.Update(Rows, default, mode, PromptContext.Play);
        return string.Concat(frames.Select(frame =>
        {
            var down = frame == '1';
            actions.Update(Rows, trigger ? new(ControllerButtons.None, RightTrigger: down ? 1 : 0) : new(down ? ControllerButtons.LB : ControllerButtons.None), mode, PromptContext.Play);
            return actions.Started(id) ? 'S' : actions.Ended(id) ? 'E' : actions.Active(id) ? 'a' : '.';
        }));
    }

    [TestMethod]
    [DataRow(PadHoldMode.Hold, "0110011", ".SaE.Sa")]
    [DataRow(PadHoldMode.Toggle, "0110011", ".SaaaE.")]
    public void Every_hold_has_a_toggle_form_on_a_button_and_on_a_trigger(PadHoldMode mode, string frames, string expected)
    {
        Assert.AreEqual(expected, Play(mode, frames, trigger: false));
        Assert.AreEqual(expected, Play(mode, frames, trigger: true));
    }

    [TestMethod]
    public void An_input_acts_for_the_open_context_alone_and_a_held_button_does_not_press_twice()
    {
        var actions = new PadActions(); var a = new PadFrame(ControllerButtons.A);
        void Next(PadFrame frame, PromptContext context, bool target = false) => actions.Update(Rows, frame, PadHoldMode.Toggle, context, target);
        Next(a, PromptContext.Play);
        Assert.IsFalse(actions.Started("act"), "a button already down at the start presses nothing");
        Next(default, PromptContext.Play); Next(a, PromptContext.Play);
        Assert.IsTrue(actions.Started("act") && !actions.Started("press"));
        Next(a, PromptContext.Modal);
        Assert.IsFalse(actions.Started("press"), "the press that opened the window does not press in it");
        Next(default, PromptContext.Play); Next(a, PromptContext.Play, target: true);
        Assert.IsTrue(actions.Started("talk") && !actions.Started("act"), "the target's row goes before the plain one");
        Next(new(ControllerButtons.LB), PromptContext.Play);
        Assert.IsTrue(actions.Active("reveal"));
        Next(default, PromptContext.Modal);
        Assert.IsTrue(actions.Ended("reveal") && !actions.Active("reveal"), "a window ends what was toggled in play");
        Next(new(ControllerButtons.LB), PromptContext.Play); actions.Reset(); Next(new(ControllerButtons.LB), PromptContext.Play);
        Assert.IsFalse(actions.Active("reveal"), "after a reset the button has to be let go first");
    }

    [TestMethod]
    public void A_trigger_that_trembles_presses_once()
    {
        var actions = new PadActions(); var on = new List<bool>();
        foreach (var value in new[] { 0, .4, .6, .4, .55, .2, .4 })
        {
            actions.Update(Rows, new(ControllerButtons.None, RightTrigger: value), PadHoldMode.Hold, PromptContext.Play);
            on.Add(actions.Active("force"));
        }
        CollectionAssert.AreEqual(new[] { false, false, true, true, true, false, false }, on);
    }

    // One letter a frame of 0.15 s: '1' the button is down. The answer: 'T' the row acted, 'H' its held action, '.' nothing.
    private static string PlayHeld(PadHoldMode mode, string frames)
    {
        PromptEntry[] rows = [new("use", PromptContext.Play, "Use", ControllerButtons.A, HeldId: "menu", HeldText: "Menu")];
        var actions = new PadActions(); actions.Update(rows, default, mode, .15);
        return string.Concat(frames.Select(frame =>
        {
            actions.Update(rows, new(frame == '1' ? ControllerButtons.A : ControllerButtons.None), mode, .15);
            return actions.Started("use") ? 'T' : actions.Started("menu") ? 'H' : '.';
        }));
    }

    [TestMethod]
    [DataRow(PadHoldMode.Hold, "110", "..T")]
    [DataRow(PadHoldMode.Hold, "1110", "...T")]
    [DataRow(PadHoldMode.Hold, "11111100110", "...H......T")]
    [DataRow(PadHoldMode.Toggle, "11111100110", "T.......T..")]
    public void A_row_with_a_held_action_acts_when_let_go_unless_it_was_held(PadHoldMode mode, string frames, string expected)
        => Assert.AreEqual(expected, PlayHeld(mode, frames));

    [TestMethod]
    public void A_held_action_shows_its_progress_and_a_reset_or_a_lost_row_drops_the_press()
    {
        PromptEntry[] rows = [new("use", PromptContext.Play, "Use", ControllerButtons.A, HeldId: "menu")];
        var actions = new PadActions(); var a = new PadFrame(ControllerButtons.A);
        void Next(PadFrame frame, PromptEntry[]? now = null) => actions.Update(now ?? rows, frame, PadHoldMode.Hold, .225);
        Next(default); Next(a);
        Assert.AreEqual(0, actions.HeldProgress("use"));
        Next(a);
        Assert.AreEqual(.5, actions.HeldProgress("use"), 1e-9);
        actions.Reset(); Next(a); Next(default);
        Assert.IsFalse(actions.Started("use"), "the press from before the reset does not act at its release");
        Next(a); Next(a, []); Next(default);
        Assert.IsFalse(actions.Started("use"), "the row was gone while the button was down");
        Next(a); Next(a, [rows[0] with { HeldId = null }]); Next(default);
        Assert.IsTrue(actions.Started("use"), "the held action went, the press still acts");
        Assert.ThrowsExactly<ArgumentException>(() => new PromptBindings([rows[0] with { Hold = true }]));
    }

    [TestMethod]
    public void A_remap_moves_the_input_and_its_prompt_and_a_chord_is_refused()
    {
        var moved = Rows.Remapped(new Dictionary<string, ControllerButtons> { ["reveal"] = ControllerButtons.X });
        var actions = new PadActions();
        actions.Update(moved, default, PadHoldMode.Hold, PromptContext.Play);
        actions.Update(moved, new(ControllerButtons.LB), PadHoldMode.Hold, PromptContext.Play);
        Assert.IsFalse(actions.Active("reveal"));
        actions.Update(moved, new(ControllerButtons.X), PadHoldMode.Hold, PromptContext.Play);
        Assert.IsTrue(actions.Active("reveal"));
        string Line(PadHoldMode holds) => PromptStrip.Compose(ActiveDevice.Pad, GlyphFamily.Xbox,
            Scheme(ControlChoice.Pointer) with { Preferences = new(Holds: holds) }, PromptContext.Play, moved, PromptBindings.Empty);
        StringAssert.StartsWith(Line(PadHoldMode.Hold), "Hold X Reveal | Hold RT Force walk | A Act");
        StringAssert.StartsWith(Line(PadHoldMode.Toggle), "X Reveal | RT Force walk | A Act");
        Assert.ThrowsExactly<ArgumentException>(() => new PromptBindings([new("x", PromptContext.Play, "X", ControllerButtons.A | ControllerButtons.LB)]));
        Assert.ThrowsExactly<ArgumentException>(() => new PromptBindings([new("x", PromptContext.Play, "X", ControllerButtons.A, PromptTrigger.Left)]));
    }
}
