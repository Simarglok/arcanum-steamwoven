using Arcanum.Data.Area;
using Arcanum.Data.Lighting;
using Arcanum.Data.Terrain;
using Arcanum.Simulation.Animation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>The shadows under critters (ledger R6237-1 to R6237-6) on a made shadow map and made pictures; the expected numbers are counted by hand from the ledger's formulas.</summary>
[TestClass]
public sealed class AreaObjectShadowsTests
{
    private const string Digest = AreaCompositionFixture.Digest;
    private static readonly AreaObjectKey Guard = Key(1), Lamp = Key(2);
    private static readonly AmbientPair Night = new(new(80, 80, 92), new(60, 60, 60)), Noon = new(new(255, 255, 255), new(60, 60, 60));
    private static readonly TerrainRect View = new(-1000, -1000, 3000, 3000);

    private static AreaObjectKey Key(int index) => new(Digest, 5000, AreaSourceKind.Static, 1, index, index * 100L, "o" + index, 10);

    // Direction 8 at distance 2 for a light 50 to the right, direction 0 at distance 0 for one 10 below, distance 6 for one 100 to the left.
    private static ObjectShadowArt Art()
    {
        var map = new byte[ObjectShadowArt.MapWidth * ObjectShadowArt.MapHeight];
        void Put(int right, int below, int direction, int distance) => map[(below + 91) * 383 + right + 191] = (byte)(32 + direction * 7 + distance);
        Put(50, 0, 8, 2); Put(0, 10, 0, 0); Put(-100, 0, 24, 6); Put(51, 0, 8, 2); Put(52, 0, 9, 2); Put(53, 0, 10, 3);
        var frames = new List<ObjectShadowFrame>();
        for (var rotation = 0; rotation < 32; rotation++)
            for (var distance = 0; distance < 7; distance++)
            {
                var visual = new AreaVisualRecord(new(AreaSourceKind.Static, new("shadow", 0, 0), rotation * 7 + distance, "test"), 0, 0, new(new(AreaSourceRole.Loose, -1), 0, 0, 0, 0, 0, Digest), Digest, 1, 0, 0, rotation, distance, 0, 0,
                    false, 64, 32, 31, 15, 0, 0, 0, 0, 100, 1, 1, Digest, "test");
                frames.Add(new(visual, new(6, rotation, distance), []));
            }
        return new(frames, map);
    }

    private static List<AreaShadow> Of(int ambient, params AreaShadowLight[] lights)
    {
        var shadows = new List<AreaShadow>();
        AreaShadowRules.Of(Art(), 0, 0, ambient, lights, Guard, shadows);
        return shadows;
    }

    [TestMethod]
    public void Without_a_light_there_is_the_round_shadow_alone_in_four_tenths_of_the_light()
    {
        CollectionAssert.AreEqual(new[] { new AreaShadow(2, 0, 100) }, Of(252), "night");
        CollectionAssert.AreEqual(new[] { new AreaShadow(2, 0, 246) }, Of(617), "six in the morning");
        Assert.AreEqual(306, Of(765)[0].Grey, "noon is past the original's table of 256");
        Assert.AreEqual(AreaShadowRules.GreyPastTable, AreaObjectShadows.Drawn(306, AreaShadowRules.GreyPastTable, false));
        Assert.AreEqual(246, AreaObjectShadows.Drawn(246, 10, false), "what the table holds is as the original draws it");
        Assert.AreEqual(100 * 92 / 255, AreaObjectShadows.Drawn(100, 255, true), "in water");
    }

    [TestMethod]
    public void A_light_casts_a_shadow_away_from_itself_and_weaker_with_the_distance()
    {
        // 552 - 252 = 300, four tenths are 120; at distance 2 less 2 x 17. Of the light 300 / 552 is its own, 138 of 255; at distance 2 five sevenths of that.
        CollectionAssert.AreEqual(new[] { new AreaShadow(2, 0, 100), new AreaShadow(24, 2, 86, 98) }, Of(252, new AreaShadowLight(50, 0, 552, Lamp)));
        CollectionAssert.AreEqual(new[] { new AreaShadow(16, 0, 120, 138) }, Of(252, new AreaShadowLight(0, 10, 552, null)), "right beside a light the round shadow goes");
        CollectionAssert.AreEqual(new[] { new AreaShadow(2, 0, 100), new AreaShadow(8, 6, 18, 19) }, Of(252, new AreaShadowLight(-100, 0, 552, null)), "the farthest");
    }

    [TestMethod]
    public void No_shadow_comes_from_the_own_light_a_weak_one_or_one_out_of_reach()
    {
        Assert.AreEqual(1, Of(252, new(50, 0, 552, Guard), new(50, 0, 252, null), new(192, 0, 552, null), new(0, 92, 552, null), new(20, 20, 552, null)).Count);
    }

    [TestMethod]
    public void Four_lights_at_most_cast_a_shadow_the_nearest_first()
    {
        var shadows = Of(252, new(53, 0, 600, null), new(-100, 0, 765, null), new(50, 0, 500, null), new(51, 0, 700, null), new(52, 0, 600, null), new(0, 10, 300, null));
        CollectionAssert.AreEqual(new[] { 0, 2, 2, 2 }, shadows.Select(s => s.Distance).ToArray());
        Assert.IsTrue(shadows[1].Grey > shadows[2].Grey && shadows[2].Grey > shadows[3].Grey);
    }

    private static AreaDrawCommand Body(int x, int y, bool sunk = false) => new(default, default!, Guard, new(0, 0, 40, 60), new(x - 20, y - 50, 40, 60), false, false, 4, 92929, 82560, 0, 0, 255, false) { Hot = (20, 50), ArtClass = 2, Sunk = sunk };

    private static AreaLocalLighting Lighting(params StationaryLight[] lights)
    {
        static AreaTerrainRecord Tile(long x, uint raw, int index) { var key = new AreaVisualKey(AreaSourceKind.Terrain, new(Digest, 5051, 100), index, ""); return new(key, 0, 0, x, 82560, raw, 0, AreaScope.Core, key); }
        return AreaLocalLighting.Create([Tile(92928, 0, 0), Tile(92929, 0x100, 1)], [], AreaChart.Exterior, AreaStationaryLightSource.Create(5000, lights, [(7, 1, 1, 0, 0, new byte[4])]));
    }

    private static AreaShadowSettings Settings(AreaShadowSubject? subject, bool lights = false, bool keeps = false) => new(Art(), key => key == Guard ? subject : null, lights, keeps);

    private static readonly AreaShadowSubject Plain = new(6, 100, false, false);

    [TestMethod]
    public void The_shadow_stands_at_the_feet_and_takes_the_critters_size()
    {
        var shadows = new AreaObjectShadows(); var light = Lighting();
        AreaShadowDraw One(AreaShadowSubject subject, AreaDrawCommand body, bool shrunk = false, AmbientPair? pair = null) => shadows.Of(Settings(subject), [body], _ => shrunk, light, pair ?? Night, View).Single();
        var plain = One(Plain, Body(500, 300));
        Assert.AreEqual(new TerrainRect(500 - 31, 300 - 15, 64, 32), plain.Command.Destination);
        Assert.IsTrue(plain.Command is { Subtract: true, Identity: null, FlipX: false } && plain.Command.PartOwner == Guard);
        Assert.AreEqual(100, plain.Grey, "outdoors 252 at night");
        Assert.AreEqual(255, One(Plain, Body(500, 300), pair: Noon).Grey);
        Assert.AreSame(plain.Command, One(Plain, Body(500, 300) with { FlipX = true }).Command, "a critter that turns keeps it");
        Assert.AreEqual(new TerrainRect(501 - 31, 300 - 15, 64, 32), One(Plain, Body(501, 300)).Command.Destination, "and one that steps takes it along");
        Assert.AreEqual(new TerrainRect(500 - 15, 300 - 7, 32, 16), One(Plain, Body(500, 300), shrunk: true).Command.Destination, "a spell's half");
        Assert.AreEqual(new TerrainRect(500 - 15, 300 - 7, 32, 16), One(Plain with { Shrunk = true }, Body(500, 300)).Command.Destination, "the data's half");
        Assert.AreEqual(new TerrainRect(500 - 46, 300 - 22, 96, 48), One(Plain with { Scale = 150 }, Body(500, 300)).Command.Destination, "46.5 and 22.5 to the even");
        Assert.AreEqual(100 * 92 / 255, One(Plain, Body(500, 315, sunk: true)).Grey);
    }

    [TestMethod]
    public void In_Steamwoven_a_shadow_takes_the_same_part_of_the_ground_at_every_hour()
    {
        // 217 of 255 is 85 %, ledger R7036-1.
        var shadows = new AreaObjectShadows(); var light = Lighting(); var steamwoven = Settings(Plain) with { FixedAmount = false };
        AreaShadowDraw One(AreaShadowSettings settings, AmbientPair pair, bool sunk = false) => shadows.Of(settings, [Body(500, sunk ? 315 : 300, sunk)], _ => false, light, pair, View).Single();
        foreach (var level in new byte[] { 84, 150, 205, 206, 230, 255 }) Assert.AreEqual(217, One(steamwoven, new(new(level, level, level), new(60, 60, 60))).Grey, $"light {level}");
        Assert.IsTrue(One(steamwoven, Night).Command is { Subtract: true, Multiply: true });
        Assert.AreEqual(217 * 92 / 255, One(steamwoven, Night, sunk: true).Grey, "in water");
        var original = One(Settings(Plain), Night);
        Assert.IsTrue(original is { Grey: 100, Command: { Subtract: true, Multiply: false } }, "the rules change under the same critter");
        Assert.IsTrue(One(steamwoven, Night).Command.Multiply, "and back");
    }

    [TestMethod]
    public void Beside_the_view_only_critters_are_looked_at()
    {
        AreaDrawCommand At(int index, int x, int artClass) => new(default, default!, Key(index), new(0, 0, 10, 10), new(x, 0, 10, 10), false, false, 4, 92929, 82560 + index, 0, 0, 255, false) { ArtClass = artClass };
        var order = new AreaUprightOrder([At(1, 50, 4), At(2, 105, 4), At(3, 105, 2), At(4, 105, 12), At(5, -5, 1)]);
        CollectionAssert.AreEqual(new[] { 0, 2, 3, 4 }, AreaObjectShadows.Beside(order, [0, 1, 2, 3, 4], 0, 0, 100, 100).ToArray());
    }

    [TestMethod]
    public void Only_a_known_critter_in_view_has_one()
    {
        var shadows = new AreaObjectShadows(); var light = Lighting();
        Assert.AreEqual(0, shadows.Of(Settings(null), [Body(500, 300)], _ => false, light, Night, View).Count, "no shadow ART");
        Assert.AreEqual(0, shadows.Of(Settings(Plain with { ArtNumber = 5 }), [Body(500, 300)], _ => false, light, Night, View).Count, "another ART");
        Assert.AreEqual(0, shadows.Of(Settings(Plain), [Body(5000, 300)], _ => false, light, Night, View).Count, "outside the view");
        Assert.AreEqual(0, shadows.Of(Settings(Plain), [Body(500, 300) with { MapX = 1 }], _ => false, light, Night, View).Count, "no tile");
    }

    [TestMethod]
    public void A_critter_that_walks_on_water_has_the_weak_shadow_where_it_stands()
    {
        const int InWater = 0x20000, OnWater = 0x40000;
        Assert.IsTrue(AreaBodyStyleRules.Of(InWater | OnWater, 0, true) is { WalksOverWater: true, Wades: null });
        Assert.IsTrue(AreaBodyStyleRules.Of(InWater, 0, true) is { WalksOverWater: false, Wades: true });
        Assert.IsFalse(AreaBodyStyleRules.Of(OnWater, 0, true).WalksOverWater, "on land");
        Assert.IsTrue(AreaBodyStyleRules.Delta(AreaBodyStyle.Plain, AreaBodyStyleRules.Of(InWater | OnWater, 0, true)).WalksOverWater);
        AreaShadowDraw One(bool over) => new AreaObjectShadows().Of(Settings(Plain), [Body(500, 300)], _ => false, Lighting(), Night, View, _ => over).Single();
        Assert.AreEqual((100, 100 * 92 / 255), (One(false).Grey, One(true).Grey));
        Assert.AreEqual(One(false).Command.Destination, One(true).Command.Destination, "no 15 pixels lower");
    }

    [TestMethod]
    public void A_critter_that_hides_keeps_its_last_shadow_under_the_Original_rules_only()
    {
        Assert.IsTrue(SceneRuleProfile.Original is { LightsCastNoShadows: true, ConcealedCritterKeepsShadow: true, ShadowTakesFixedAmount: true });
        Assert.IsTrue(SceneRuleProfile.Steamwoven is { LightsCastNoShadows: false, ConcealedCritterKeepsShadow: false, ShadowTakesFixedAmount: false });
        var light = Lighting(); var hidden = Plain with { Concealed = true };
        var original = new AreaObjectShadows();
        Assert.AreEqual(0, original.Of(Settings(hidden, keeps: true), [Body(500, 300)], _ => false, light, Night, View).Count, "one that was hidden from the start has none");
        original.Of(Settings(Plain, keeps: true), [Body(500, 300)], _ => false, light, Night, View);
        var kept = original.Of(Settings(hidden, keeps: true), [Body(510, 300)], _ => false, light, Noon, View).Single();
        Assert.AreEqual((100, 510 - 31), (kept.Grey, kept.Command.Destination.X), "the old grey at the new place");
        original.Clear();
        Assert.AreEqual(0, original.Of(Settings(hidden, keeps: true), [Body(500, 300)], _ => false, light, Night, View).Count, "another map");
        var steamwoven = new AreaObjectShadows();
        steamwoven.Of(Settings(Plain), [Body(500, 300)], _ => false, light, Night, View);
        Assert.AreEqual(0, steamwoven.Of(Settings(hidden), [Body(500, 300)], _ => false, light, Night, View).Count);
    }

    [TestMethod]
    public void The_lights_of_the_map_cast_shadows_when_the_rules_say_so()
    {
        // The light's anchor: its tile's screen point (tile 92929 stands 40 left and 20 below the origin), its offsets and (40, 20).
        StationaryLight At(int x, StationaryLightFlags flags = StationaryLightFlags.None) => new(1, 0, 92928, 82560, x, 0, flags, 7u << 19 | 9u << 28, new(200, 200, 152), Digest);
        IReadOnlyList<AreaShadowDraw> Draw(bool cast, params StationaryLight[] lights) => new AreaObjectShadows().Of(Settings(Plain, cast), [Body(40, 20)], _ => false, Lighting(lights), Night, View);
        CollectionAssert.AreEqual(new[] { 100, 86 }, Draw(true, At(50)).Select(d => d.Grey).ToArray());
        Assert.AreEqual(1, Draw(false, At(50)).Count, "the Original rules");
        foreach (var flags in new[] { StationaryLightFlags.Off, StationaryLightFlags.Dark, StationaryLightFlags.NoShadow }) Assert.AreEqual(1, Draw(true, At(50, flags)).Count, flags.ToString());
        Assert.AreEqual(1, Draw(true, At(50) with { Owner = Guard }).Count, "its own light");
    }
}
