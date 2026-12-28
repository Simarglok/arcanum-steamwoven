using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-UI-3623, ARC-UI-3741 (ledger IB1-IB6): F10, the pane keys and the window modes that bring a hidden interface bar back, driven by the real mode
/// stack. Synthetic.</summary>
[TestClass]
public sealed class InterfaceBarVisibilityTests
{
    private sealed class Rig : IInterfaceModeObserver
    {
        public readonly InterfaceBarVisibility Bar = new();
        public readonly InterfaceModeStack Stack;
        public Rig() => Stack = new InterfaceModeStack(this);
        public void Step(InterfaceModeStep step) => Bar.Step(step);
    }

    [TestMethod]
    public void F10_toggles_and_a_shown_bar_is_never_touched_by_windows()
    {
        var rig = new Rig();
        for (var mode = 1; mode < InterfaceModes.Count; mode++)
        {
            rig.Stack.Push((InterfaceMode)mode);
            Assert.IsFalse(rig.Bar.Hidden, $"enter {mode}");
            rig.Stack.Reset(); rig.Stack.Push((InterfaceMode)mode); rig.Stack.Pop();
            Assert.IsFalse(rig.Bar.Hidden, $"leave {mode}");
        }
        rig.Bar.Toggle();
        Assert.IsTrue(rig.Bar.Hidden);
        rig.Bar.Toggle();
        Assert.IsFalse(rig.Bar.Hidden);
    }

    [TestMethod]
    public void The_listed_window_modes_bring_a_hidden_bar_back_while_they_are_open()
    {
        var restoring = new[] { 4, 5, 7, 8, 9, 10, 11, 14, 15, 19, 20 };
        for (var mode = 1; mode < InterfaceModes.Count; mode++)
        {
            var rig = new Rig();
            rig.Bar.Toggle();
            rig.Stack.Push((InterfaceMode)mode);
            Assert.AreEqual(!restoring.Contains(mode), rig.Bar.Hidden, $"enter {mode}");
            rig.Stack.Pop();
            Assert.IsTrue(rig.Bar.Hidden, $"leave {mode}");
        }
    }

    [TestMethod]
    public void The_quantity_picker_keeps_the_bar_over_barter_inventory_loot_and_steal_only()
    {
        foreach (var mode in new[] { InterfaceMode.Barter, InterfaceMode.Inventory, InterfaceMode.Loot, InterfaceMode.Steal,
            InterfaceMode.InventoryKind5, InterfaceMode.InventoryKind6 })
        {
            var rig = new Rig();
            rig.Bar.Toggle();
            rig.Stack.Push(mode);
            rig.Stack.Push(InterfaceMode.QuantityPicker);
            Assert.AreEqual(mode is InterfaceMode.InventoryKind5 or InterfaceMode.InventoryKind6, rig.Bar.Hidden, $"picker over {mode}");
            rig.Stack.Pop();
            Assert.IsFalse(rig.Bar.Hidden, $"back in {mode}");
            rig.Stack.Pop();
            Assert.IsTrue(rig.Bar.Hidden, $"closed {mode}");
        }
    }

    [TestMethod]
    public void A_target_over_the_inventory_hides_the_bar_and_a_window_switch_keeps_it()
    {
        var rig = new Rig();
        rig.Bar.Toggle();
        rig.Stack.OpenWindow(InterfaceMode.Inventory);
        rig.Stack.OpenWindow(InterfaceMode.Character);
        Assert.IsFalse(rig.Bar.Hidden, "inventory to sheet");
        rig.Stack.OpenWindow(InterfaceMode.Character);
        Assert.IsTrue(rig.Bar.Hidden, "sheet closed");
        rig.Stack.OpenWindow(InterfaceMode.Inventory);
        rig.Stack.OpenTarget(InterfaceMode.ItemTarget, overInventory: true);
        Assert.IsTrue(rig.Bar.Hidden, "item target over the inventory");
        rig.Stack.Pop();
        Assert.IsFalse(rig.Bar.Hidden, "back in the inventory");
    }

    [TestMethod]
    public void F10_inside_a_window_leaves_no_stale_memory_behind()
    {
        var rig = new Rig();
        rig.Bar.Toggle();
        rig.Stack.OpenWindow(InterfaceMode.Inventory);
        rig.Bar.Toggle();
        rig.Stack.OpenWindow(InterfaceMode.Inventory);
        Assert.IsTrue(rig.Bar.Hidden, "hidden inside the window stays hidden");
        rig.Bar.Toggle();
        rig.Stack.OpenWindow(InterfaceMode.Logbook);
        rig.Stack.OpenWindow(InterfaceMode.Logbook);
        Assert.IsFalse(rig.Bar.Hidden, "a later window does not hide a bar the player showed (technical fix)");
    }

    [TestMethod]
    public void A_bar_hidden_inside_a_window_comes_back_with_the_question_or_after_it()
    {
        foreach (var asked in new[] { true, false })
        {
            var rig = new Rig();
            rig.Stack.Push(InterfaceMode.Barter);
            rig.Bar.Toggle();
            rig.Stack.Push(InterfaceMode.QuantityPicker);
            Assert.IsTrue(rig.Bar.Hidden, "the picker itself shows nothing");
            if (asked) rig.Bar.QuantityAsked();
            Assert.AreEqual(!asked, rig.Bar.Hidden, $"asked {asked}");
            rig.Stack.Pop();
            Assert.IsFalse(rig.Bar.Hidden, "the window entered again shows the bar");
            rig.Stack.Pop();
            Assert.IsTrue(rig.Bar.Hidden, "the window's close hides it again");
        }
    }

    [TestMethod]
    public void A_pane_key_brings_a_hidden_bar_back_and_the_same_keys_close_hides_it()
    {
        var bar = new InterfaceBarVisibility();
        bar.PaneKey(opened: true);
        bar.PaneKey(opened: false);
        Assert.IsFalse(bar.Hidden, "a shown bar stays shown");
        bar.Toggle();
        bar.PaneKey(opened: true);
        Assert.IsFalse(bar.Hidden, "the open brings the bar back");
        bar.PaneKey(opened: true);
        Assert.IsFalse(bar.Hidden, "the other pane's key opens over a shown bar");
        bar.PaneKey(opened: false);
        Assert.IsTrue(bar.Hidden, "the close hides it again");
    }

    [TestMethod]
    public void F10_over_an_open_pane_leaves_the_close_with_nothing_to_hide_and_no_stale_memory()
    {
        var bar = new InterfaceBarVisibility();
        bar.Toggle();
        bar.PaneKey(opened: true);
        bar.Toggle();
        bar.PaneKey(opened: false);
        Assert.IsTrue(bar.Hidden);
        bar.Toggle();
        bar.PaneKey(opened: true);
        bar.PaneKey(opened: false);
        Assert.IsFalse(bar.Hidden, "a later pane does not hide a bar the player showed (technical fix)");
    }

    [TestMethod]
    public void A_pane_closed_another_way_leaves_the_bar_shown_and_the_word_for_the_next_leave()
    {
        var rig = new Rig();
        rig.Bar.Toggle();
        rig.Bar.PaneKey(opened: true);
        rig.Stack.OpenWindow(InterfaceMode.Inventory);
        Assert.IsFalse(rig.Bar.Hidden);
        rig.Stack.OpenWindow(InterfaceMode.Inventory);
        Assert.IsTrue(rig.Bar.Hidden, "one remembered word: the window's leave hides the bar the pane's key brought back");
    }

    [TestMethod]
    public void F10_twice_inside_a_window_still_ends_hidden_as_in_the_original()
    {
        var rig = new Rig();
        rig.Bar.Toggle();
        rig.Stack.OpenWindow(InterfaceMode.Inventory);
        rig.Bar.Toggle();
        rig.Bar.Toggle();
        Assert.IsFalse(rig.Bar.Hidden);
        rig.Stack.OpenWindow(InterfaceMode.Inventory);
        Assert.IsTrue(rig.Bar.Hidden, "the remembered word is still set when the window is left with the bar shown");
    }
}
