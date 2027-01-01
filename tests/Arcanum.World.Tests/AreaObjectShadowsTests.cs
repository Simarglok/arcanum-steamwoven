using Arcanum.Data.Area;
using Arcanum.Data.Lighting;
using Arcanum.Data.Terrain;
using Arcanum.Simulation.Animation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>The shadows under critters (ledger R6237-1 to R6237-8) on a made shadow map and made pictures; the expected numbers are counted by hand from the ledger's formulas.</summary>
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
    public void Without_a_light_there_is_the_round_shadow_alone_as_strong_at_every_hour()
    {
        foreach (var (ambient, hour) in new[] { (252, "night"), (580, "18:00"), (617, "6:00"), (765, "noon") }) CollectionAssert.AreEqual(new[] { new AreaShadow(2, 0, 217) }, Of(ambient), hour);
        Assert.AreEqual(217, AreaObjectShadows.Drawn(217, false));
        Assert.AreEqual(78, AreaObjectShadows.Drawn(217, true), "in water 92 of 255");
    }

    [TestMethod]
    public void Where_all_shadows_of_a_critter_lie_over_one_another_a_part_of_the_ground_is_left()
    {
        static double Left(List<AreaShadow> shadows) => shadows.Aggregate(1d, (left, shadow) => left * (1 - shadow.Strength / 255d));
        var far = Of(252, new(50, 0, 765, null), new(51, 0, 765, null), new(52, 0, 765, null), new(53, 0, 765, null));
        Assert.AreEqual(5, far.Count); Assert.AreEqual(217, far[0].Strength, "the round one is as it is alone");
        Assert.IsTrue(Left(far) >= .0985, $"{Left(far)}");
        var near = Of(252, new(0, 10, 765, null), new(50, 0, 765, null), new(51, 0, 765, null), new(52, 0, 765, null));
        Assert.IsTrue(near.Count == 4 && near[0].Strength == 217 && Left(near) >= .0985, $"no round one: {Left(near)}");
    }

    [TestMethod]
    public void A_light_casts_a_shadow_away_from_itself_and_weaker_with_the_distance()
    {
        // Of the light 552 - 252 = 300 is the lamp's own, so 217 x 300 / 552 = 117; at distance 2 five sevenths of that.
        CollectionAssert.AreEqual(new[] { new AreaShadow(2, 0, 217), new AreaShadow(24, 2, 83) }, Of(252, new AreaShadowLight(50, 0, 552, Lamp)));
        CollectionAssert.AreEqual(new[] { new AreaShadow(16, 0, 217) }, Of(252, new AreaShadowLight(0, 10, 552, null)), "right beside a light the round shadow goes");
        Assert.AreEqual(217, Of(580, new AreaShadowLight(0, 10, 600, null)).Single().Strength, "a weak light right beside leaves no weak shadow");
        CollectionAssert.AreEqual(new[] { new AreaShadow(2, 0, 217), new AreaShadow(8, 6, 16) }, Of(252, new AreaShadowLight(-100, 0, 552, null)), "the farthest");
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
        Assert.IsTrue(shadows[1].Strength > shadows[2].Strength && shadows[2].Strength > shadows[3].Strength);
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
        Assert.IsTrue(plain.Command is { Shadow: true, Identity: null, FlipX: false } && plain.Command.PartOwner == Guard);
        Assert.AreEqual(217, plain.Strength, "at night");
        Assert.AreEqual(217, One(Plain, Body(500, 300), pair: Noon).Strength, "and at noon");
        Assert.AreSame(plain.Command, One(Plain, Body(500, 300) with { FlipX = true }).Command, "a critter that turns keeps it");
        Assert.AreEqual(new TerrainRect(501 - 31, 300 - 15, 64, 32), One(Plain, Body(501, 300)).Command.Destination, "and one that steps takes it along");
        Assert.AreEqual(new TerrainRect(500 - 15, 300 - 7, 32, 16), One(Plain, Body(500, 300), shrunk: true).Command.Destination, "a spell's half");
        Assert.AreEqual(new TerrainRect(500 - 15, 300 - 7, 32, 16), One(Plain with { Shrunk = true }, Body(500, 300)).Command.Destination, "the data's half");
        Assert.AreEqual(new TerrainRect(500 - 46, 300 - 22, 96, 48), One(Plain with { Scale = 150 }, Body(500, 300)).Command.Destination, "46.5 and 22.5 to the even");
        Assert.AreEqual(78, One(Plain, Body(500, 315, sunk: true)).Strength);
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
        Assert.AreEqual((217, 78), (One(false).Strength, One(true).Strength));
        Assert.AreEqual(One(false).Command.Destination, One(true).Command.Destination, "no 15 pixels lower");
    }

    [TestMethod]
    public void A_critter_that_hides_keeps_its_last_shadow_under_the_Original_rules_only()
    {
        Assert.IsTrue(SceneRuleProfile.Original is { LightsCastNoShadows: true, ConcealedCritterKeepsShadow: true });
        Assert.IsTrue(SceneRuleProfile.Steamwoven is { LightsCastNoShadows: false, ConcealedCritterKeepsShadow: false });
        var light = Lighting(); var hidden = Plain with { Concealed = true };
        var original = new AreaObjectShadows();
        Assert.AreEqual(0, original.Of(Settings(hidden, keeps: true), [Body(500, 300)], _ => false, light, Night, View).Count, "one that was hidden from the start has none");
        original.Of(Settings(Plain, keeps: true), [Body(500, 300)], _ => false, light, Night, View);
        var kept = original.Of(Settings(hidden, keeps: true), [Body(510, 300)], _ => false, light, Noon, View).Single();
        Assert.AreEqual((217, 510 - 31), (kept.Strength, kept.Command.Destination.X), "the old one at the new place");
        // The lamp is out when the critter hides: the shadow it cast is kept too.
        var lamp = Lighting(new StationaryLight(1, 0, 92928, 82560, 50, 0, StationaryLightFlags.None, 7u << 19 | 9u << 28, new(200, 200, 152), Digest));
        Assert.AreEqual(2, original.Of(Settings(Plain, lights: true, keeps: true), [Body(40, 20)], _ => false, lamp, Night, View).Count);
        Assert.AreEqual(2, original.Of(Settings(hidden, lights: true, keeps: true), [Body(40, 20)], _ => false, light, Night, View).Count, "the old ones, not new ones");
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
        CollectionAssert.AreEqual(new[] { 217, 83 }, Draw(true, At(50)).Select(d => d.Strength).ToArray());
        Assert.AreEqual(1, Draw(false, At(50)).Count, "the Original rules");
        foreach (var flags in new[] { StationaryLightFlags.Off, StationaryLightFlags.Dark, StationaryLightFlags.NoShadow }) Assert.AreEqual(1, Draw(true, At(50, flags)).Count, flags.ToString());
        Assert.AreEqual(1, Draw(true, At(50) with { Owner = Guard }).Count, "its own light");
    }
}
