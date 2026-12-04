using Arcanum.Presentation.Hud;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Pixel = Arcanum.Presentation.Hud.ActionPointGaugePixel;

namespace Arcanum.Presentation.Tests;

/// <summary>ARC-UI-3928: the hidden-interface action-point gauge against docs/research/ledger/ui-audio.md CH3 and CH5; values invented,
/// expected pixels worked by hand.</summary>
[TestClass]
public sealed class ActionPointGaugeTests
{
    private static Pixel At(Pixel[] pixels, int x, int y = 5) => pixels[y * ActionPointGaugeRules.Width + x];

    // The coloured columns of the band rows.
    private static int[] Columns(Pixel[] pixels, Pixel kind) => Enumerable.Range(0, ActionPointGaugeRules.Width).Where(x => At(pixels, x) == kind).ToArray();

    [TestMethod]
    public void Shares_on_the_25_point_scale()
    {
        Assert.AreEqual(new ActionPointRules.Shares(7, 3, 0), ActionPointGaugeRules.Shares(10, 3));
        Assert.AreEqual(new ActionPointRules.Shares(0, 3, 2), ActionPointGaugeRules.Shares(3, 5));
        Assert.AreEqual(new ActionPointRules.Shares(24, 1, 0), ActionPointGaugeRules.Shares(34, 10), "the cost is cut to what 24 leave");
        Assert.AreEqual(new ActionPointRules.Shares(25, 0, 0), ActionPointGaugeRules.Shares(35, 10), "25 left: no cost");
        Assert.AreEqual(new ActionPointRules.Shares(0, 20, 5), ActionPointGaugeRules.Shares(20, 40), "the shortfall is cut to the rest");
        Assert.AreEqual(new ActionPointRules.Shares(0, 0, 4), ActionPointGaugeRules.Shares(0, 4), "no points still draw the shortfall");
        Assert.AreEqual(default, ActionPointGaugeRules.Shares(0, 0));
    }

    [TestMethod]
    public void The_ring_is_clear_and_the_rest_outside_the_bands_black()
    {
        var pixels = ActionPointGaugeRules.OwnTurn(0, 0);
        Assert.AreEqual(124 * 14, pixels.Length);
        // A 122 x 12 ring from (1, 1): 2 × 122 + 2 × 10 pixels.
        Assert.AreEqual(264, pixels.Count(p => p == Pixel.Clear));
        Assert.AreEqual(124 * 14 - 264, pixels.Count(p => p == Pixel.Black));
        foreach (var (x, y) in new[] { (1, 1), (122, 1), (1, 12), (122, 12), (60, 1), (1, 6) }) Assert.AreEqual(Pixel.Clear, At(pixels, x, y), $"({x},{y})");
        foreach (var (x, y) in new[] { (0, 0), (123, 13), (2, 2), (121, 11), (60, 6) }) Assert.AreEqual(Pixel.Black, At(pixels, x, y), $"({x},{y})");
    }

    [TestMethod]
    public void Bands_follow_each_other_in_truncated_widths_striped_on_odd_columns()
    {
        // 4 left (19 px from 2), 2 of cost (9 px from 21), nothing short.
        var covered = ActionPointGaugeRules.OwnTurn(6, 2);
        CollectionAssert.AreEqual(new[] { 3, 5, 7, 9, 11, 13, 15, 17, 19 }, Columns(covered, Pixel.Left));
        CollectionAssert.AreEqual(new[] { 21, 23, 25, 27, 29 }, Columns(covered, Pixel.Cost));
        Assert.AreEqual(0, Columns(covered, Pixel.Shortfall).Length);
        Assert.AreEqual(Pixel.Black, At(covered, 4), "even columns of a band are black");
        Assert.AreEqual(Pixel.Left, At(covered, 3, 2));
        Assert.AreEqual(Pixel.Left, At(covered, 3, 11));
        // 3 of cost (14 px from 2), 2 short (9 px from 16).
        var shortOf = ActionPointGaugeRules.OwnTurn(3, 5);
        CollectionAssert.AreEqual(new[] { 3, 5, 7, 9, 11, 13, 15 }, Columns(shortOf, Pixel.Cost));
        CollectionAssert.AreEqual(new[] { 17, 19, 21, 23 }, Columns(shortOf, Pixel.Shortfall));
        // A full bar ends at column 121, inside the ring.
        var full = ActionPointGaugeRules.OwnTurn(40, 0);
        Assert.AreEqual(121, Columns(full, Pixel.Left)[^1]);
        Assert.AreEqual(Pixel.Clear, At(full, 122));
    }

    [TestMethod]
    public void The_cue_block_steps_from_the_left_edge_over_the_first_twenty_steps()
    {
        CollectionAssert.AreEqual(new[] { 0, 1, 2, 20, 1, 2 }, new long[] { 0, 100, 200, 2000, 2100, 2200 }.Select(ActionPointGaugeRules.CueStep).ToArray());
        // Step 1: the block at column 4; step 20: at 96.
        CollectionAssert.AreEqual(new[] { 5, 7 }, Columns(ActionPointGaugeRules.OtherTurn(1), Pixel.Left));
        CollectionAssert.AreEqual(new[] { 97, 99 }, Columns(ActionPointGaugeRules.OtherTurn(20), Pixel.Left));
        // Step 0 stays inside the ring (the fixed slip): only column 3.
        var first = ActionPointGaugeRules.OtherTurn(0);
        CollectionAssert.AreEqual(new[] { 3 }, Columns(first, Pixel.Left));
        Assert.AreEqual(Pixel.Clear, At(first, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ActionPointGaugeRules.OtherTurn(21));
    }

    [TestMethod]
    public void The_hidden_bar_takes_the_slots_at_563()
    {
        Assert.AreEqual(0, HotkeyBarRules.EntryAt(198, 563, hidden: true));
        Assert.AreEqual(9, HotkeyBarRules.EntryAt(604, 599, hidden: true));
        Assert.IsNull(HotkeyBarRules.EntryAt(198, 562, hidden: true));
        Assert.IsNull(HotkeyBarRules.EntryAt(198, 600, hidden: true));
        Assert.IsNull(HotkeyBarRules.EntryAt(198, 450, hidden: true), "the shown band takes nothing while hidden");
        Assert.IsNull(HotkeyBarRules.EntryAt(198, 580), "and the hidden one nothing while shown");
        Assert.IsNull(HotkeyBarRules.EntryAt(235, 570, hidden: true), "a gap");
    }
}
