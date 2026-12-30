using Arcanum.Input;
using GamepadLab.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-GPAD-1374 (concept §0.1 to §0.4): the controller foundation the viewer hosts: the device in hand, its glyph family and the
/// run-time switch of the pad's settings. Godot-free.</summary>
[TestClass]
public sealed class ControllerFoundationTests
{
    private static readonly Dictionary<int, PadIdentity> Pads = new()
    {
        [3] = new("Xbox Wireless Controller", "030000005e040000130b000001050000"),
        [7] = new("DualSense Wireless Controller", "030000004c050000e60c000000000000"),
        [9] = new("Pro Controller", "030000007e0500000920000000000000"),
    };

    private static ControllerFoundation Make(ControlSchemeSettings? settings = null, bool deck = false)
        => new(id => Pads.GetValueOrDefault(id), deck, settings);

    private static void Use(ControllerFoundation foundation, DeviceSignal signal, double settle = .3)
    {
        foundation.Observe(signal);
        foundation.Update(signal.Time + settle);
    }

    [TestMethod]
    public void A_pad_is_in_hand_from_a_press_or_a_clear_push_and_never_by_lying_there()
    {
        // Plugged in, with sticks that drift anywhere inside the widest deadzone the player can set, for a minute.
        var foundation = Make();
        foreach (var x in new[] { .02, .15, -.2, .29, -.3, new StickTuning(StickTuning.Max).DeadzoneRadius - 1e-6 })
            for (var t = 0; t < 60; t++) Use(foundation, DeviceSignal.PadAxis(t, x, 3));
        Assert.AreEqual((ActiveDevice.KeyboardMouse, -1, false), (foundation.Device, foundation.PadDeviceId, foundation.PadInterfacePlays));
        // The mouse player keeps the original's windows beside it, and one press or push takes the pad in hand after the quarter of a second.
        foreach (var signal in new[] { DeviceSignal.PadButton(100, 3), DeviceSignal.PadAxis(100, .31, 3), DeviceSignal.PadAxis(100, -1, 3) })
        {
            foundation = Make();
            Use(foundation, DeviceSignal.MouseClick(99, new(10, 10)));
            foundation.Observe(signal);
            foundation.Update(100.2);
            Assert.IsFalse(foundation.PadInterfacePlays, "not yet: " + signal);
            foundation.Update(100.3);
            Assert.IsTrue(foundation.PadInterfacePlays, signal.ToString());
            // Drift after that does not hold it against the mouse.
            foundation.Observe(DeviceSignal.PadAxis(104, .3, 3));
            Use(foundation, DeviceSignal.MouseMotion(104.1, new(50, 50), new(40, 0)));
            Assert.IsFalse(foundation.PadInterfacePlays, "the mouse takes over: " + signal);
        }
    }

    [TestMethod]
    public void The_family_is_the_keyboards_until_a_pad_is_in_hand()
    {
        var foundation = Make();
        Assert.AreEqual((ActiveDevice.KeyboardMouse, GlyphFamily.KeyboardMouse), (foundation.Device, foundation.Family));
        Use(foundation, DeviceSignal.PadButton(1, 3));
        Assert.AreEqual((ActiveDevice.Pad, 3, GlyphFamily.Xbox), (foundation.Device, foundation.PadDeviceId, foundation.Family), "device 3 is a pad like any other");
        Use(foundation, DeviceSignal.Key(9));
        Assert.AreEqual(GlyphFamily.KeyboardMouse, foundation.Family);
    }

    [TestMethod]
    public void The_family_follows_the_pad_in_hand_and_the_manual_override()
    {
        var foundation = Make();
        Use(foundation, DeviceSignal.PadButton(1, 7));
        Assert.AreEqual(GlyphFamily.PlayStation, foundation.Family);
        Use(foundation, DeviceSignal.PadButton(2, 9));
        Assert.AreEqual(GlyphFamily.Nintendo, foundation.Family, "a second pad that is used takes the hand");
        Use(foundation, DeviceSignal.PadButton(3, 3));
        Assert.AreEqual(GlyphFamily.Xbox, foundation.Family);
        foundation.Apply(new(Prompts: PromptStyle.PlayStation));
        Assert.AreEqual((GlyphFamily.PlayStation, ActiveDevice.Pad), (foundation.Family, foundation.Device), "the override wins at once and the device stays");
        foundation.Apply(new(Prompts: PromptStyle.Auto));
        Assert.AreEqual(GlyphFamily.Xbox, foundation.Family);
    }

    [TestMethod]
    public void A_pad_behind_steam_input_on_a_deck_host_is_the_decks()
    {
        var foundation = Make(deck: true);
        Use(foundation, DeviceSignal.PadButton(1, 3));
        Assert.AreEqual(GlyphFamily.SteamDeck, foundation.Family);
    }

    [TestMethod]
    public void A_switch_of_the_settings_applies_at_once_and_changes_no_device()
    {
        var foundation = Make();
        var changes = 0;
        foundation.Changed += () => changes++;
        Use(foundation, DeviceSignal.PadButton(1, 3));
        Assert.AreEqual((1, true), (changes, foundation.PadInterfacePlays), "the device change is announced once");
        foundation.Apply(new(ControlChoice.Original));
        Assert.AreEqual((2, false, ActiveDevice.Pad), (changes, foundation.PadInterfacePlays, foundation.Device), "a switch never moves the active device");
        foundation.Apply(new(ControlChoice.Original));
        Assert.AreEqual(2, changes, "the same choice again is no change");
        // A damaged choice is validated, never kept.
        foundation.Apply(new((ControlChoice)9, (PromptStyle)9));
        Assert.AreEqual(ControlSchemeSettings.Default, foundation.Settings);
    }

    [TestMethod]
    public void The_pointer_from_pad_rule_keeps_the_pad_in_hand()
    {
        var foundation = Make();
        Use(foundation, DeviceSignal.PadButton(1, 3));
        // A trackpad or gyro mapped to the mouse within 2 s of pad use: the cursor shows, the pad prompts stay.
        foundation.Observe(DeviceSignal.MouseMotion(1.5, new(200, 200), new(40, 0)));
        foundation.Update(2);
        Assert.AreEqual(ActiveDevice.Pad, foundation.Device);
        Assert.IsTrue(foundation.CursorVisible(2));
    }

    [TestMethod]
    public void Only_a_Steam_Deck_host_takes_a_jumped_mouse_click_for_a_touch()
    {
        foreach (var deck in new[] { false, true })
        {
            var foundation = Make(deck: deck);
            Use(foundation, DeviceSignal.MouseClick(1, new(10, 10)));
            Use(foundation, DeviceSignal.MouseClick(3, new(600, 300))); // the click that focuses the window
            Assert.AreEqual(deck ? ActiveDevice.Touch : ActiveDevice.KeyboardMouse, foundation.Device, $"deck={deck}");
            Use(foundation, DeviceSignal.Key(5));
            Use(foundation, DeviceSignal.Touch(7, new(50, 50)));
            Assert.AreEqual(ActiveDevice.Touch, foundation.Device, $"deck={deck}: a real touch switches everywhere");
        }
    }

    [TestMethod]
    public void Bad_arguments_are_refused()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new ControllerFoundation(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => Make().Apply(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new PromptBindings(null!));
        Assert.AreEqual(PromptBindings.MaximumEntries, new PromptBindings(Enumerable.Range(0, 200).Select(i => new PromptEntry("e" + i, PromptContext.Play, "x"))).Entries.Count);
    }
}
