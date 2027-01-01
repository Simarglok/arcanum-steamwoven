namespace Arcanum.World.Tests;

/// <summary>The order a view of the world is drawn in, and the place of the marks of a fight in it.</summary>
[TestClass]
public sealed class AreaDrawLayersTests
{
    private static string[] Drawn(AreaDrawLayers layers)
    {
        // The list as the canvas puts it together.
        IEnumerable<string> Some(string name, int count) => Enumerable.Repeat(name, count);
        return [.. Some("ground", layers.Terrain), .. Some("mask", layers.Masks), .. Some("underlay", layers.Underlays), .. Some("low ring", layers.RingLow), .. Some("lying", layers.Lying), .. Some("shadow", layers.Shadows),
            .. Some("standing", layers.Standing), .. Some("highlight", layers.Highlight), .. Some("low ring", layers.RingHigh), .. Some("ring over", layers.RingOver), .. Some("roof", layers.Roofs)];
    }

    [TestMethod]
    public void The_marks_lie_over_ground_corpses_and_shadows_and_under_all_that_stands()
    {
        var layers = new AreaDrawLayers(3, 2, 1, 1, 2, 4, 5, 1, 0, 1, 2);
        var drawn = Drawn(layers);
        Assert.AreEqual(layers.Count, drawn.Length);
        CollectionAssert.AreEquivalent(new[] { "ground", "mask", "underlay", "low ring", "lying", "shadow" }, drawn.Take(layers.Marks).Distinct().ToArray());
        CollectionAssert.AreEquivalent(new[] { "standing", "highlight", "ring over", "roof" }, drawn.Skip(layers.Marks).Distinct().ToArray());
        Assert.AreEqual("standing", drawn[layers.Marks], "the first body that stands, a tree or a figure, is drawn right after them");
    }

    [TestMethod]
    [DataRow(false, true, true), DataRow(true, true, true), DataRow(false, false, false), DataRow(true, false, true), DataRow(false, true, false)]
    public void The_places_of_the_layers_are_those_of_the_list(bool raised, bool highlight, bool over)
    {
        foreach (var roofs in new[] { 0, 2 })
            foreach (var shadows in new[] { 0, 3 })
            {
                var layers = new AreaDrawLayers(3, 2, 1, raised ? 0 : 1, 2, shadows, 5, highlight ? 1 : 0, raised ? 1 : 0, over ? 1 : 0, roofs);
                var drawn = Drawn(layers);
                Assert.AreEqual((Array.IndexOf(drawn, "highlight"), Array.IndexOf(drawn, "low ring"), Array.IndexOf(drawn, "ring over")), (layers.HighlightIndex, layers.RingUnderIndex, layers.RingOverIndex));
                Assert.IsTrue(drawn[layers.MaskStart..layers.MaskEnd].All(name => name == "mask") && drawn[layers.ShadowStart..layers.ShadowEnd].All(name => name == "shadow") && drawn[layers.RoofStart..].All(name => name == "roof"));
                Assert.AreEqual((2, shadows, roofs), (layers.MaskEnd - layers.MaskStart, layers.ShadowEnd - layers.ShadowStart, drawn.Length - layers.RoofStart));
            }
    }

    [TestMethod]
    public void A_view_without_rings_names_none() => Assert.AreEqual((-1, -1, -1), (default(AreaDrawLayers).HighlightIndex, default(AreaDrawLayers).RingUnderIndex, default(AreaDrawLayers).RingOverIndex));
}
