using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-UI-3740 (ledger IB7, IB9-IB11): when the compact message popup of a hidden interface bar shows. Synthetic.</summary>
[TestClass]
public sealed class AreaMessagePopupTests
{
    private static AreaMessageEntry Entry(string text) => AreaMessageEntry.Text(AreaMessageKind.Message, text);

    [TestMethod]
    public void A_draw_over_a_hidden_bar_shows_the_popup_for_three_seconds()
    {
        var popup = new AreaMessagePopup();
        var entry = Entry("a");
        popup.Draw(entry, 1000, barHidden: true, dialog: false);
        Assert.AreSame(entry, popup.Entry);
        popup.Step(entry, 3999, barHidden: true, dialog: false);
        Assert.AreSame(entry, popup.Entry);
        popup.Step(entry, 4000, barHidden: true, dialog: false);
        Assert.IsNull(popup.Entry);
    }

    [TestMethod]
    public void Every_draw_restarts_the_time()
    {
        var popup = new AreaMessagePopup();
        var (first, second) = (Entry("a"), Entry("b"));
        popup.Draw(first, 0, barHidden: true, dialog: false);
        popup.Draw(second, 2500, barHidden: true, dialog: false);
        popup.Step(second, 5499, barHidden: true, dialog: false);
        Assert.AreSame(second, popup.Entry);
        popup.Step(second, 5500, barHidden: true, dialog: false);
        Assert.IsNull(popup.Entry);
    }

    [TestMethod]
    public void A_shown_bar_takes_no_popup_and_destroys_the_one_there_is()
    {
        var popup = new AreaMessagePopup();
        var entry = Entry("a");
        popup.Draw(entry, 0, barHidden: false, dialog: false);
        Assert.IsNull(popup.Entry);
        popup.Draw(entry, 0, barHidden: true, dialog: false);
        popup.Step(entry, 1, barHidden: false, dialog: false);
        Assert.IsNull(popup.Entry);
        // Hiding the bar again brings nothing back.
        popup.Step(entry, 2, barHidden: true, dialog: false);
        Assert.IsNull(popup.Entry);
    }

    [TestMethod]
    public void A_dialog_hides_the_popup_and_nothing_shows_afterwards()
    {
        var popup = new AreaMessagePopup();
        var entry = Entry("a");
        popup.Draw(entry, 0, barHidden: true, dialog: false);
        popup.Step(entry, 1, barHidden: true, dialog: true);
        Assert.IsNull(popup.Entry);
        popup.Draw(entry, 2, barHidden: true, dialog: true);
        popup.Step(entry, 3, barHidden: true, dialog: false);
        Assert.IsNull(popup.Entry);
    }

    [TestMethod]
    public void A_window_that_no_longer_shows_the_entry_takes_the_popup_away()
    {
        var popup = new AreaMessagePopup();
        var entry = Entry("a");
        popup.Draw(entry, 0, barHidden: true, dialog: false);
        popup.Step(null, 1, barHidden: true, dialog: false);
        Assert.IsNull(popup.Entry);
    }

    [TestMethod]
    public void The_popup_draws_the_window_places_at_the_original_offsets()
    {
        // The title rectangle of the bar at (290, 504) lands at (80, 4) of the container, the icon at (217, 510) at (7, 10).
        var (x, y, _, _) = AreaMessagePopup.Window;
        Assert.AreEqual((80, 4), (290 - x, 504 + AreaMessagePopup.ContentOffsetY - y));
        Assert.AreEqual((7, 10), (217 - x, 510 + AreaMessagePopup.ContentOffsetY - y));
    }

    [TestMethod]
    public void A_pane_hover_text_shows_until_the_window_drops_it()
    {
        var popup = new AreaMessagePopup();
        popup.DrawPaneName((1, "a"), 0, barHidden: true, dialog: false);
        Assert.IsTrue(popup.Up);
        Assert.IsNull(popup.Entry);
        popup.Step(null, 2999, barHidden: true, dialog: false, shownPane: (1, "a"));
        Assert.AreEqual((1, "a"), popup.PaneName);
        popup.Step(null, 2999, barHidden: true, dialog: false, shownPane: (1, "b"));
        Assert.IsFalse(popup.Up);
        popup.DrawPaneName((1, "a"), 0, barHidden: true, dialog: false);
        popup.Step(null, 3000, barHidden: true, dialog: false, shownPane: (1, "a"));
        Assert.IsFalse(popup.Up);
    }

    [TestMethod]
    public void A_pane_hover_text_takes_the_place_of_an_entry_and_a_shown_bar_takes_none()
    {
        var popup = new AreaMessagePopup();
        popup.Draw(Entry("a"), 0, barHidden: true, dialog: false);
        popup.DrawPaneName((2, "b"), 1, barHidden: true, dialog: false);
        Assert.IsNull(popup.Entry);
        popup.Draw(Entry("c"), 2, barHidden: true, dialog: false);
        Assert.IsNull(popup.PaneName);
        popup.DrawPaneName((2, "b"), 3, barHidden: false, dialog: false);
        Assert.IsFalse(popup.Up);
        popup.DrawPaneName((2, "b"), 4, barHidden: true, dialog: true);
        Assert.IsFalse(popup.Up);
    }

    [TestMethod]
    public void Leaving_the_hovered_object_onto_nothing_hides_the_popup_at_once()
    {
        var popup = new AreaMessagePopup();
        popup.Draw(Entry("a"), 0, barHidden: true, dialog: false);
        popup.ObjectLeft();
        Assert.IsFalse(popup.Up);
    }

    [TestMethod]
    public void A_hovered_critters_portrait_lies_one_pixel_left_of_the_icon_place()
    {
        var (x, y, _, _) = AreaMessagePopup.Window;
        Assert.AreEqual((6, 10), (217 + AreaMessagePopup.PortraitOffsetX - x, 510 + AreaMessagePopup.ContentOffsetY - y));
    }
}
