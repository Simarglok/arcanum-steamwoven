using Arcanum.Session.Launcher;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Session.Tests;

/// <summary>ARC-UI-5789: the choice of the monitor on made-up screens.</summary>
[TestClass]
public sealed class LauncherMonitorsTests
{
    private static LauncherScreenInfo Screen(int number, string name, int x, int y = 0, double scale = 1)
        => LauncherScreenInfo.Create(number, name, x, y, scale, new(x, y + 25, 1920, 1055));

    private static readonly LauncherScreenInfo BuiltIn = Screen(0, "Built-in", 0), Dell = Screen(1, "DELL", 1920);

    [TestMethod]
    public void The_chosen_monitor_is_found_by_name_in_any_order_and_place()
    {
        Assert.IsNull(LauncherMonitors.Find(LauncherMonitor.System, [BuiltIn, Dell]));
        Assert.AreEqual(Dell, LauncherMonitors.Find(Dell.Choice, [BuiltIn, Dell]));
        var first = Screen(0, "DELL", 0);
        Assert.AreEqual(first, LauncherMonitors.Find(Dell.Choice, [first, Screen(1, "Built-in", 1920)]), "another order and place");
        Assert.IsNull(LauncherMonitors.Find(Dell.Choice, [BuiltIn]), "taken away");
        Assert.IsNull(LauncherMonitors.Find(Dell.Choice, [BuiltIn, Screen(1, "LG", 1920)]), "another monitor in its place");
        Assert.IsNull(LauncherMonitors.Find(Dell.Choice, []));
    }

    [TestMethod]
    public void Of_monitors_with_one_name_the_place_decides_then_the_number_then_the_first()
    {
        var left = Screen(0, "DELL", 0); var right = Screen(1, "DELL", 1920);
        Assert.AreEqual(right, LauncherMonitors.Find(right.Choice, [left, right]));
        Assert.AreEqual(Screen(0, "DELL", 1920), LauncherMonitors.Find(right.Choice, [Screen(0, "DELL", 1920), Screen(1, "DELL", 0)]), "the numbers changed, the place did not");
        var moved = Screen(1, "DELL", 0, 1080);
        Assert.AreEqual(moved, LauncherMonitors.Find(right.Choice, [left, moved]), "moved: the number");
        Assert.AreEqual(left, LauncherMonitors.Find(right.Choice with { Number = 5, X = 7 }, [left, right]), "neither: the first");
    }

    [TestMethod]
    public void A_monitor_without_a_name_is_found_by_its_place_and_without_a_place_by_its_number()
    {
        var one = Screen(0, "", 0); var two = Screen(1, "", 1920); var three = Screen(2, "", 3840);
        Assert.AreEqual(Screen(1, "", 3840), LauncherMonitors.Find(three.Choice, [one, Screen(1, "", 3840)]), "the second was taken away and the numbers moved up");
        Assert.IsNull(LauncherMonitors.Find(two.Choice, [one, Screen(1, "", 3840)]), "the third is not taken for the second");
        Assert.AreEqual(two, LauncherMonitors.Find(new(1), [one, two, three]));
        Assert.IsNull(LauncherMonitors.Find(new(3), [one, two, three]));
    }

    [TestMethod]
    public void A_monitor_added_or_removed_on_the_left_does_not_move_the_others()
    {
        // The engine's places count from the corner of all monitors together; the host takes the primary monitor's place off them.
        static LauncherScreenInfo[] Desk(int primary, params int[] places) => [.. places.Select((x, i) => LauncherScreenInfo.Create(i, "", x - places[primary], 0, 1, new(x, 0, 1920, 1080)))];
        var stored = Desk(0, 0, 1920)[1].Choice;
        var three = Desk(1, 0, 1920, 3840);
        Assert.AreEqual(three[2], LauncherMonitors.Find(stored, three), "one more on the left");
        Assert.IsNull(LauncherMonitors.Find(three[0].Choice, Desk(0, 0, 1920)), "the left one was taken away: no other is taken for it");
    }

    [TestMethod]
    public void Another_scale_factor_does_not_move_a_monitor()
    {
        // With a Retina screen attached macOS gives every place twice as large; the monitors here share a name, so only the place tells them apart.
        var stored = Screen(1, "DELL", 1920).Choice;
        var right = Screen(0, "DELL", 3840, 0, 2);
        Assert.AreEqual(right, LauncherMonitors.Find(stored, [right, Screen(1, "DELL", 0, 0, 2), Screen(2, "Built-in", -3024, 0, 2)]));
        Assert.AreEqual(1920, Screen(0, "x", 1920, 0, double.NaN).X, "a scale that is none counts as 1");
    }

    [TestMethod]
    public void The_list_has_the_systems_choice_the_names_and_a_stored_monitor_that_is_away()
    {
        static string[] Texts(LauncherMonitorList list) => [.. list.Lines.Select(line => line.Text)];
        Assert.IsFalse(LauncherMonitors.List(Dell.Choice, [BuiltIn]).Shown, "one monitor: nothing to choose");
        Assert.IsFalse(LauncherMonitors.List(LauncherMonitor.System, []).Shown);
        var list = LauncherMonitors.List(LauncherMonitor.System, [BuiltIn, Dell]);
        CollectionAssert.AreEqual(new[] { LauncherMonitors.SystemText, "Built-in", "DELL" }, Texts(list));
        Assert.AreEqual(0, list.Chosen);
        Assert.AreEqual(Dell.Choice, list.Lines[2].Choice);
        Assert.AreEqual(2, LauncherMonitors.List(Dell.Choice, [BuiltIn, Dell]).Chosen);
        var away = LauncherMonitors.List(new(1, "LG", 5, 5), [BuiltIn, Dell]);
        Assert.AreEqual((3, "LG (not attached)", new LauncherMonitor(1, "LG", 5, 5)), (away.Chosen, away.Lines[3].Text, away.Lines[3].Choice));
        CollectionAssert.AreEqual(new[] { LauncherMonitors.SystemText, "DELL (1)", "DELL (2)" }, Texts(LauncherMonitors.List(LauncherMonitor.System, [Screen(0, "DELL", 0), Dell])));
        CollectionAssert.AreEqual(new[] { LauncherMonitors.SystemText, "Monitor 1", "Monitor 2" }, Texts(LauncherMonitors.List(LauncherMonitor.System, [Screen(0, "", 0), Screen(1, "", 1920)])));
    }

    [TestMethod]
    public void Every_attached_monitor_can_be_stored()
    {
        var odd = LauncherScreenInfo.Create(3, " A\u0007\uD83D\uDE00" + new string('b', 200), int.MaxValue, int.MinValue, 0.001, new(0, 0, 1, 1));
        Assert.IsTrue(odd.Choice.Valid);
        Assert.IsFalse(new LauncherMonitor(-1, "x").Valid, "the system's choice has no name");
        Assert.IsFalse(new LauncherMonitor(0, "x", 1).Valid, "half a place");
    }

    [TestMethod]
    public void The_window_lies_inside_the_usable_area_with_its_frame()
    {
        var usable = new ScreenArea(1920, 25, 1920, 1055);
        Assert.AreEqual(new ScreenArea(2240, 166, 1280, 800), LauncherMonitors.Place(usable, 1280, 800, top: 28));
        var small = new ScreenArea(-1280, -700, 1280, 695);
        var placed = LauncherMonitors.Place(small, 1280, 800, 2, 28, 2, 2);
        Assert.AreEqual(new ScreenArea(-1278, -672, 1276, 665), placed, "made smaller");
        Assert.IsTrue(small.Contains(new(placed.X - 2, placed.Y - 28, placed.Width + 4, placed.Height + 30)));
    }
}
