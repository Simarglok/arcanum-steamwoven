using System.Text;
using Arcanum.Data.Area;
using Arcanum.Data.Lighting;
using Arcanum.Data.Terrain;
using Arcanum.Session;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

// ARC-RENDER-012. Hand-computed anchors and colours on the exterior chart (origin cell 92928,82560 at
// screen 0,0); no production helper supplies expectations.
[TestClass]
public sealed class AreaLocalLightingTests
{
    private const string Digest = AreaCompositionFixture.Digest;
    private static readonly AmbientPair Pair = new(new(10, 20, 30), new(50, 60, 70));

    private static AreaTerrainRecord Tile(long x, long y, uint raw, int index)
    {
        var key = new AreaVisualKey(AreaSourceKind.Terrain, new(Digest, 5051, 100), index, "");
        return new(key, 0, 0, x, y, raw, 0, AreaScope.Core, key);
    }
    // Indoor tile (class bit 0) at the origin cell, outdoor (bit 8) one cell east.
    private static readonly AreaTerrainRecord[] Tiles = [Tile(92928, 82560, 0, 0), Tile(92929, 82560, 0x100, 1)];

    private static (int, int, int, int, int, byte[]) Uniform(int number, int width, int height, int hotX, int hotY, byte r)
    {
        var mask = new byte[width * height * 4];
        for (var at = 0; at < mask.Length; at += 4) { mask[at] = r; mask[at + 3] = 255; }
        return (number, width, height, hotX, hotY, mask);
    }
    private static StationaryLight Light(long x, long y, int ox, int oy, int number = 7, int index = 0)
        => new(1, index, x, y, ox, oy, StationaryLightFlags.None, (uint)number << 19 | 9u << 28, AmbientColor.Neutral, Digest);

    private static AreaLocalLighting Local(IEnumerable<AreaVisualRecord> visuals, params StationaryLight[] lights)
        => AreaLocalLighting.Create(Tiles, visuals, AreaChart.Exterior,
            AreaStationaryLightSource.Create(5000, lights, [Uniform(7, 10, 10, 0, 0, 100), Uniform(8, 400, 400, 200, 200, 100)]));

    [TestMethod]
    public void The_light_level_of_a_cell_is_the_grey_of_the_colour_an_object_there_is_lit_with()
    {
        // ARC-WORLD-1149 (FR-LIGHT-011): the origin cell is indoor (10..., pair.Indoor 50,60,70), the cell east of it outdoor (10,20,30).
        var local = Local([]);
        Assert.IsTrue(local.HasTile(92928, 82560) && !local.HasTile(92930, 82560), "a cell outside the tiles has no level (the viewer answers full light for it)");
        Assert.ThrowsExactly<InvalidOperationException>(() => local.LightLevel(92930, 82560, Pair));
        Assert.AreEqual(LightLuminance.Gray(Pair.Indoor), local.LightLevel(92928, 82560, Pair));
        Assert.AreEqual(LightLuminance.Gray(Pair.Outdoor), local.LightLevel(92929, 82560, Pair));
        Assert.AreEqual(local.LightLevel(92929, 82560, Pair), LightLuminance.Gray(local.Point(92929, 82560, 0, 0, Pair)));
        Assert.AreEqual(LightLuminance.White, local.LightLevel(92929, 82560, AmbientPair.Neutral), "neutral light reads the table's white");
        // A light on the cell raises it: ART 7 is a 10 x 10 mask adding 100 red at its anchor (the cell's tile point + (40, 20)).
        var lit = Local([], Light(92929, 82560, 0, 0));
        Assert.IsTrue(lit.LightLevel(92929, 82560, Pair) > local.LightLevel(92929, 82560, Pair), "a light adds to the grey");
        // A carried light is part of the level when the view carries it.
        var frame = AreaStationaryLightSource.Create(5000, [], [Uniform(1, 400, 400, 200, 200, 100)]).Frames[1];
        var carried = local.WithCarried(frame, [new CarriedLight(92929, 82560, 0, 0, CarriedLightSize.Large)]);
        Assert.IsTrue(carried.LightLevel(92929, 82560, Pair) > local.LightLevel(92929, 82560, Pair));
        Assert.AreEqual(local.LightLevel(92929, 82560, Pair), Local([]).LightLevel(92929, 82560, Pair), "the map's own lighting is untouched");
    }

    [TestMethod]
    public void A_scenerys_toggle_state_switches_its_lights_off_and_on()
    {
        // ARC-SCRIPT-2585 (ledger OT10): the lights of a toggled object follow its off flag; a light of another owner and every stationary light stand as loaded.
        AreaObjectKey Owner(int index) => new(Digest, 5000, AreaSourceKind.Static, 1, index, index * 100L, "owner" + index, 10);
        StationaryLight Held(AreaObjectKey? owner, StationaryLightFlags flags = StationaryLightFlags.None, long x = 92929) =>
            Light(x, 82560, 0, 0) with { Flags = flags, Owner = owner };
        var scenery = Owner(1); var other = Owner(2);
        // A lit scenery, a lit object of another owner and a stationary light, all on the outdoor cell; and a scenery stored off.
        var local = Local([], Held(scenery), Held(other, x: 92928), Held(null, x: 92929), Held(Owner(3), StationaryLightFlags.Off));
        var plain = Local([]).LightLevel(92929, 82560, Pair);
        var lit = local.LightLevel(92929, 82560, Pair);
        Assert.IsTrue(lit > plain);
        Assert.AreSame(local, local.WithObjectsOff(new Dictionary<AreaObjectKey, bool>()), "no state: this lighting");
        Assert.AreSame(local, local.WithObjectsOff(new Dictionary<AreaObjectKey, bool> { [scenery] = false }), "a light already on stays on");
        var off = local.WithObjectsOff(new Dictionary<AreaObjectKey, bool> { [scenery] = true });
        Assert.AreEqual(4, off.LightCount, "the light stays in the map, only its OFF bit changes");
        Assert.AreEqual(1, off.Field.Source.Lights.Count(l => l.Owner == scenery && (l.Flags & StationaryLightFlags.Off) != 0));
        Assert.AreEqual(1, off.Field.Source.Lights.Count(l => l.Owner == other && (l.Flags & StationaryLightFlags.Off) == 0), "another owner's light is untouched");
        Assert.AreEqual(1, off.Field.Source.Lights.Count(l => l.Owner is null && (l.Flags & StationaryLightFlags.Off) == 0), "a stationary light is untouched");
        Assert.IsTrue(off.LightLevel(92929, 82560, Pair) < lit, "the cell is darker with the scenery's light off, the stationary light still adds");
        Assert.IsTrue(off.LightLevel(92929, 82560, Pair) > plain);
        // On again (a scenery the map data stores off, a script switched on): its light shines.
        var on = local.WithObjectsOff(new Dictionary<AreaObjectKey, bool> { [Owner(3)] = false });
        Assert.AreEqual(0, on.Field.Source.Lights.Count(l => l.Owner == Owner(3) && (l.Flags & StationaryLightFlags.Off) != 0));
        Assert.IsTrue(on.LightLevel(92929, 82560, Pair) > lit);
        Assert.AreEqual(lit, local.LightLevel(92929, 82560, Pair), "the loaded lighting is untouched");
        // A view made of the lighting is refused, the loaded one only is switched.
        var frame = AreaStationaryLightSource.Create(5000, [], [Uniform(1, 400, 400, 200, 200, 100)]).Frames[1];
        var carried = local.WithCarried(frame, [new CarriedLight(92929, 82560, 0, 0, CarriedLightSize.Large)]);
        Assert.ThrowsExactly<InvalidOperationException>(() => carried.WithObjectsOff(new Dictionary<AreaObjectKey, bool> { [scenery] = true }));
    }

    [TestMethod]
    public void A_moved_body_is_sampled_at_its_present_cell_plus_its_current_step_offsets()
    {
        // ARC-RENDER-4992 (FR-LIGHT-009): the original lights an object at its current offsets (fields 3 and 4, 0x4DC210). The light is a 10 x 10 square whose
        // top left sits (5, 3) pixels from the body's anchor: the body at rest is outside it (plain indoor ambient), the same body 5, 3 into its step is inside.
        var body = AreaCompositionFixture.Body(0);
        var visual = AreaCompositionFixture.Visual(body, 160, 160, 40, 80);
        var command = AreaScenePlan.Create([], [body], [visual]).Commands.Single() with { MapX = 92928, MapY = 82560 };
        var local = Local([visual], Light(92928, 82560, visual.ObjectOffsetX + 5, visual.ObjectOffsetY + 3));
        var plain = new AreaLitColors(Pair.Indoor, Pair.Indoor);
        Assert.AreEqual(plain, local.Body(command, AreaAmbientChannel.Indoor, Pair), "at rest the anchor is outside the light");
        var stepped = command with { StepOffsetX = 5, StepOffsetY = 3 };
        var lit = local.Body(stepped, AreaAmbientChannel.Indoor, Pair);
        Assert.IsTrue(lit.Left.R > Pair.Indoor.R, "the sample follows the step offsets into the light");
        Assert.AreEqual(plain, local.Body(stepped, AreaAmbientChannel.Indoor, Pair, lit: false), "without lights only the tile class counts");
        // The carried-light sample takes the same anchor.
        var frame = AreaStationaryLightSource.Create(5000, [], [Uniform(1, 10, 10, 0, 0, 100)]).Frames[1];
        var carried = Local([visual]).WithCarried(frame, [new CarriedLight(92928, 82560, visual.ObjectOffsetX + 5, visual.ObjectOffsetY + 3, CarriedLightSize.Large)]);
        Assert.AreEqual(plain, carried.AddCarried(command, AreaAmbientChannel.Indoor, Pair, plain), "at rest the anchor is outside the carried light");
        Assert.IsTrue(carried.AddCarried(stepped, AreaAmbientChannel.Indoor, Pair, plain).Left.R > plain.Left.R, "stepped into the carried light");
    }

    private static readonly AreaObjectKey Walker = new(Digest, 5000, AreaSourceKind.Mobile, 1, 1, 100, "walker", 10);

    [TestMethod]
    public void A_walking_body_keeps_the_light_of_the_edge_it_entered_its_tile_at()
    {
        // ARC-RENDER-5680 (ledger WO13, 0x444270 mode 0): offset writes inside a tile keep the colour; a change of tile samples at the offsets of that moment.
        var body = AreaCompositionFixture.Body(0);
        var visual = AreaCompositionFixture.Visual(body, 160, 160, 40, 80);
        var command = AreaScenePlan.Create([], [body], [visual]).Commands.Single();
        // A square of 10 x 10 at the centre of the origin tile.
        var local = Local([visual], Light(92928, 82560, visual.ObjectOffsetX - 5, visual.ObjectOffsetY - 5));
        var held = new AreaHeldLight();
        (int, int) At(long x, int offsetX, int offsetY) => held.Offsets(Walker, x, 82560, offsetX, offsetY, local, Pair);
        AmbientColor Colour((int X, int Y) offsets) => local.Body(command with { MapX = 92928, MapY = 82560, StepOffsetX = offsets.X, StepOffsetY = offsets.Y }, AreaAmbientChannel.Indoor, Pair).Left;
        Assert.AreEqual((20, -10), At(92928, 20, -10), "entered at the edge");
        Assert.AreEqual((20, -10), At(92928, 8, -4));
        Assert.AreEqual((20, -10), At(92928, 0, 0), "a stop at the centre writes offsets alone and keeps the colour");
        Assert.AreEqual((20, -10), At(92928, -18, 9));
        Assert.AreEqual(Pair.Indoor, Colour(At(92928, 0, 0)), "dark at the centre under the light, as at the edge");
        Assert.AreNotEqual(Pair.Indoor, Colour((0, 0)), "where a new sample would be lit");
        Assert.AreEqual(1, held.Samples);
        Assert.AreEqual((19, -9), At(92929, 19, -9), "the next tile is a new sample");
        Assert.AreEqual((0, 0), At(92928, 0, 0), "and so is the way back");
        Assert.AreEqual(3, held.Samples);
        held.Prune(key => key != Walker);
        Assert.AreEqual(0, held.Count);
        Assert.AreEqual((7, 7), At(92928, 7, 7), "a body not known is sampled where it is");
        held.Clear();
        Assert.AreEqual((3, 3), At(92928, 3, 3));
    }

    [TestMethod]
    public void A_changed_light_near_the_body_and_a_changed_ambient_ask_for_a_new_sample()
    {
        // ARC-RENDER-5680 (ledger WO14): 0x43A6D0 clears the colour of every object on the tiles under a changed light's rectangle, its carrier too; 0x4DDD90 of all of them at an ambient change.
        var local = Local([]);
        var frame = AreaStationaryLightSource.Create(5000, [], [Uniform(1, 100, 100, 50, 50, 100)]).Frames[1];
        AreaLocalLighting Torch(long x, int offsetX) => local.WithCarried(frame, [new CarriedLight(x, 82560, offsetX, 0, CarriedLightSize.Large)]);
        var held = new AreaHeldLight();
        (int, int) At(int offset, AreaLocalLighting lighting, AmbientPair pair) => held.Offsets(Walker, 92928, 82560, offset, 0, lighting, pair);
        Assert.AreEqual((10, 0), At(10, local, Pair));
        Assert.AreEqual((10, 0), At(9, Torch(92940, 0), Pair), "a light that does not reach the tile changes nothing");
        Assert.AreEqual((10, 0), At(8, Torch(92940, 5), Pair), "nor does its move");
        Assert.AreEqual((7, 0), At(7, Torch(92928, 7), Pair), "a light that comes");
        Assert.AreEqual((7, 0), At(6, Torch(92928, 7), Pair), "stands");
        Assert.AreEqual((5, 0), At(5, Torch(92928, 5), Pair), "moves with its carrier");
        Assert.AreEqual((4, 0), At(4, local, Pair), "leaves");
        var night = new AmbientPair(new(1, 2, 3), new(4, 5, 6));
        Assert.AreEqual((3, 0), At(3, local, night), "the ambient changed");
        Assert.AreEqual((3, 0), At(2, local, night));
        var off = Local([], Light(92928, 82560, 0, 0) with { Flags = StationaryLightFlags.Off });
        Assert.AreEqual((3, 0), At(1, off, night), "a light that is off is none");
        Assert.AreEqual((1, 0), At(1, Local([], Light(92928, 82560, 0, 0)), night), "switched on");
    }

    [TestMethod]
    public void A_light_reaches_the_tile_range_of_its_widened_rectangle()
    {
        // ARC-RENDER-5680 (ledger WO14), by hand: a 100 x 100 rectangle at 0, 0 widened by 40, 20 has the corners -40, -20 and 140, 120. In tiles (x from 2Y - (X - 40), y from 2Y + (X - 40), 80 a tile):
        // x from floor(-140 / 80) = -2 to floor(320 / 80) = 4, y from floor(-120 / 80) = -2 to floor(340 / 80) = 4.
        var rect = new TerrainRect(0, 0, 100, 100);
        for (var x = -5; x <= 7; x++)
            for (var y = -5; y <= 7; y++)
                Assert.AreEqual(x is >= -2 and <= 4 && y is >= -2 and <= 4, StationaryLightField.HoldsTile(rect, new TerrainPoint(40 * (y - x), 20 * (x + y))), $"tile {x},{y}");
    }

    [TestMethod]
    public void An_animated_lamp_samples_the_body_at_every_frame_of_it()
    {
        // ARC-RENDER-5680 (ledger WO14, LT6): two frames of one size, so only the frame number tells them apart.
        var mask = Uniform(8, 100, 100, 50, 50, 100).Item6;
        var later = new StationaryLightFrame(8, "a", "h", 100, 100, 50, 50, mask);
        var first = new StationaryLightFrame(8, "a", "h", 100, 100, 50, 50, mask, later: [later], framesPerSecond: 10);
        var objects = new AreaObjectLightSource(5000, null, [new ObjectLight(new(Digest, 5000, AreaSourceKind.Static, 100, 0, 0, Digest, 1), 3, -1,
            92928, 82560, 0, 0, 0, 8u << 19 | 9u << 28, AmbientColor.Neutral, false, false, false)], new Dictionary<int, StationaryLightFrame> { [8] = first });
        var animated = AreaLocalLighting.Create(Tiles, [], AreaChart.Exterior, AreaStationaryLightSource.Create(5000, [], []), objects);
        var held = new AreaHeldLight();
        (int, int) At(int offset, long ms) => held.Offsets(Walker, 92928, 82560, offset, 0, animated.AtAnimation(ms), Pair);
        Assert.AreEqual((10, 0), At(10, 0));
        Assert.AreEqual((10, 0), At(8, 99), "the same frame");
        Assert.AreEqual((6, 0), At(6, 100), "the next one");
        Assert.AreEqual((6, 0), At(4, 150));
    }

    [TestMethod]
    public void A_walked_npc_takes_the_tile_class_of_the_next_cell_at_the_half_step()
    {
        // ARC-RENDER-5143 (FR-LIGHT-009, ledger HL1): a step from the indoor cell to the outdoor one east of it is lit indoor until the anchor passes the border.
        var body = AreaCompositionFixture.Body(0);
        var visual = AreaCompositionFixture.Visual(body, 160, 160, 40, 80);
        var command = AreaScenePlan.Create([], [body], [visual]).Commands.Single() with { MapX = 92928, MapY = 82560 };
        var local = Local([visual]);
        var movers = new AreaAiMovers();
        AreaLitColors At(long now) => local.Body(movers.Commands(key => key == body.Key ? command : null, now).Single(), AreaAmbientChannel.Indoor, Pair);
        AreaLitColors indoor = new(Pair.Indoor, Pair.Indoor), outdoor = new(Pair.Outdoor, Pair.Outdoor);
        movers.Step("npc", body.Key, new(92928, 82560), new(92929, 82560), 1000, 500);
        Assert.AreEqual(indoor, At(1000));
        Assert.AreEqual(indoor, At(1249));
        Assert.AreEqual(outdoor, At(1250));
        Assert.AreEqual(outdoor, At(1500));
        movers.Step("npc", body.Key, new(92928, 82560), new(92928, 82560), 2000, 500);
        Assert.AreEqual(outdoor, At(2249));
        Assert.AreEqual(indoor, At(2251));
    }

    [TestMethod]
    public void A_body_on_a_cell_without_a_tile_is_lit_by_the_plain_ambient_of_its_art_channel()
    {
        // ARC-RENDER-1831: a ground or companion body outside the loaded window (the resources stage sweeps the view) used to throw
        // AREA_LIGHT_TILE_REQUIRED from the body colour; it now takes the plain ambient of its channel, as a body drawn without a lighting does.
        var body = AreaCompositionFixture.Body(0);
        var visual = AreaCompositionFixture.Visual(body, 160, 160, 40, 80);
        var command = AreaScenePlan.Create([], [body], [visual]).Commands.Single();
        var local = Local([visual], Light(92930, 82560, 0, 0));
        var outside = command with { MapX = 92930, MapY = 82560 };
        Assert.IsFalse(local.HasTile(outside.MapX, outside.MapY));
        var expectedOutdoor = new AreaLitColors(Pair.Outdoor, Pair.Outdoor);
        Assert.AreEqual(expectedOutdoor, local.Body(outside, AreaAmbientChannel.Outdoor, Pair), "no stationary light reaches a cell without a tile");
        Assert.AreEqual(expectedOutdoor, local.Body(outside, AreaAmbientChannel.Outdoor, Pair, lit: false));
        var indoor = new AreaLitColors(Pair.Indoor, Pair.Indoor);
        Assert.AreEqual(indoor, local.Body(outside, visual, AreaAmbientChannel.Indoor, Pair));
        Assert.AreEqual(AreaLitColors.Neutral, local.Body(outside, AreaAmbientChannel.Unlit, Pair));
        Assert.ThrowsExactly<InvalidOperationException>(() => local.LightLevel(outside.MapX, outside.MapY, Pair), "the cell light level stays defined by the viewer's HasTile guard");
        // A wall (rotation 0 reads the tile channel) on such a cell: plain ambient from Body, the basis kept by AddCarried; nothing throws.
        var wall = Wall(0);
        Assert.AreEqual(expectedOutdoor, local.Body(outside, wall, AreaAmbientChannel.Outdoor, Pair));
        Assert.AreEqual(expectedOutdoor, local.Body(outside, wall, AreaAmbientChannel.Outdoor, Pair, lit: false));
        var frame = AreaStationaryLightSource.Create(5000, [], [Uniform(1, 400, 400, 200, 200, 100)]).Frames[1];
        var carried = local.WithCarried(frame, [new CarriedLight(92930, 82560, 0, 0, CarriedLightSize.Large)]);
        Assert.AreEqual(expectedOutdoor, carried.AddCarried(outside, wall, Pair, expectedOutdoor), "no tile: the basis is kept");
    }

    [TestMethod]
    public void Carried_light_is_added_after_the_sector_lights_to_bodies_terrain_and_the_actor()
    {
        // ARC-DEV-335 (V7d, ledger LT10, LT12): the critter's light stands where the critter stands, never dark, ART 1 in the size's colour.
        var body = AreaCompositionFixture.Body(0);
        var visual = AreaCompositionFixture.Visual(body, 160, 160, 40, 80);
        var command = AreaScenePlan.Create([], [body], [visual]).Commands.Single();
        var local = Local([visual]);
        var frame = AreaStationaryLightSource.Create(5000, [], [Uniform(1, 400, 400, 200, 200, 100)]).Frames[1];
        var plain = local.Body(command, AreaAmbientChannel.Outdoor, Pair).Left;
        // The hero stands on the body's cell: a large light (255, 214, 172) over a red-only mask adds 100 red.
        var hero = new CarriedLight(92928, 82560, 0, 0, CarriedLightSize.Large);
        var lit = local.WithCarried(frame, [hero]);
        Assert.AreEqual(1, lit.CarriedLightCount);
        Assert.AreEqual(0, local.CarriedLightCount, "the map's own lighting is untouched");
        var expected = new AmbientColor((byte)Math.Min(plain.R + 100, 255), plain.G, plain.B);
        Assert.AreEqual(expected, lit.Body(command, AreaAmbientChannel.Outdoor, Pair).Left);
        // Adding it to the cached view's colour gives the same as lighting the body with it.
        Assert.AreEqual(lit.Body(command, AreaAmbientChannel.Outdoor, Pair), lit.AddCarried(command, AreaAmbientChannel.Outdoor, Pair, local.Body(command, AreaAmbientChannel.Outdoor, Pair)));
        Assert.AreEqual(local.Body(command, AreaAmbientChannel.Outdoor, Pair), local.AddCarried(command, AreaAmbientChannel.Outdoor, Pair, local.Body(command, AreaAmbientChannel.Outdoor, Pair)), "no carried light: the basis");
        Assert.AreEqual(local.Body(command, AreaAmbientChannel.Unlit, Pair), lit.AddCarried(command, AreaAmbientChannel.Unlit, Pair, AreaLitColors.Neutral), "an unlit art stays unlit");
        // Another hero away from the body (more than the mask's reach) gives it nothing; a light of another size has its own colour.
        Assert.AreEqual(plain, local.WithCarried(frame, [hero with { X = 92928 + 40 }]).Body(command, AreaAmbientChannel.Outdoor, Pair).Left);
        // The terrain: a lattice of the carried lights alone, over their rectangles.
        var lattice = lit.CarriedLattice(Pair) ?? throw new AssertFailedException("a lattice");
        Assert.IsNull(local.CarriedLattice(Pair));
        Assert.IsTrue(lattice.Columns > 0 && lattice.Rows > 0);
        Assert.IsTrue(lattice.Lighter.Any(b => b != 0 && b != 255), "the lighter sums hold the light");
        Assert.IsTrue(lattice.Darker.Where((b, i) => i % 4 != 3).All(b => b == 0), "never dark");
        // The same light twice adds twice (a second critter), and none gives the lighting back.
        Assert.AreEqual(2, local.WithCarried(frame, [hero, hero with { X = 92929 }]).CarriedLightCount);
        Assert.AreEqual(0, lit.WithCarried(frame, []).CarriedLightCount);
        // The merged terrain colour: the base lattice's sums and the carried ones add before the node composes.
        var ambient = new AmbientColor(10, 20, 30);
        var (r, g, b2) = StationaryLightField.TerrainPixel(null, lattice, ambient, 40 * lattice.FirstColumn + 40, 20 * lattice.FirstRow + 20);
        var (nr, ng, nb) = StationaryLightField.TerrainPixel(null, null, ambient, 40 * lattice.FirstColumn + 40, 20 * lattice.FirstRow + 20);
        Assert.IsTrue(r > nr && g >= ng && b2 >= nb, "the carried light brightens the terrain at its node");
        // The merged reference is the lattice's own when nothing is carried.
        Assert.AreEqual(StationaryLightField.TerrainPixel(lattice, ambient, 40 * lattice.FirstColumn + 20, 20 * lattice.FirstRow + 10),
            StationaryLightField.TerrainPixel(lattice, null, ambient, 40 * lattice.FirstColumn + 20, 20 * lattice.FirstRow + 10));
        // A second lattice adds to the first one's lighter sum before the node composes (saturating).
        var twice = StationaryLightField.TerrainPixel(lattice, lattice, ambient, 40 * lattice.FirstColumn + 40, 20 * lattice.FirstRow + 20);
        Assert.IsTrue(twice.R >= r, "two lattices give at least one");
    }

    [TestMethod]
    public void A_critters_light_is_carried_not_fixed_and_follows_the_critters_pose()
    {
        // ARC-DEV-353 (V7d second part, ledger LT10, LT12): an NPC's saved light moves with it; the sector's fixed lights leave it out.
        var stationary = AreaStationaryLightSource.Create(5000, [], [Uniform(8, 400, 400, 200, 200, 100)]);
        ObjectLight Light(int index, int type, long x) => new(new(Digest, 5000, AreaSourceKind.Static, 100, index, index, Digest, 1), type, -1,
            x, 82560, 3, 4, StationaryLightFlags.None, 8u << 19 | 9u << 28, new(10, 20, 30), false, false, false);
        var npc = Light(0, 16, 92928);
        var lamp = Light(1, 3, 92929);
        var objects = new AreaObjectLightSource(5000, null, [npc, lamp], new Dictionary<int, StationaryLightFrame>(stationary.Frames));
        var local = AreaLocalLighting.Create(Tiles, [], AreaChart.Exterior, stationary, objects);
        Assert.AreEqual(1, local.ObjectLightCount, "only the scenery lamp is a fixed light");
        Assert.AreEqual(1, local.CritterLights.Count);
        Assert.AreEqual(npc, local.CritterLights.Single());
        Assert.IsTrue(local.CritterFrames.ContainsKey(8));
        Assert.AreEqual(1, local.AtHour(22).CritterLights.Count);
        Assert.AreEqual(1, local.AtAnimation(0).CritterLights.Count, "a posed view keeps them");

        // At its T0 place the light is as the sector load built it.
        var home = AreaCritterLights.Place(npc, null);
        Assert.AreEqual((92928L, 82560L, 3, 4), (home.X, home.Y, home.OffsetX, home.OffsetY));
        Assert.AreEqual(npc.Object, home.Owner);
        // Two cells east and a quarter step on: the screen shift is the projection of the cell difference plus what remains in the offsets.
        var shift = Arcanum.Data.Terrain.TerrainGeometry.Project(2, 0);
        var moved = AreaCritterLights.Place(npc, new AreaCritterPose(npc.Object, 92930, 82560, shift.X + 10, shift.Y + 5));
        Assert.AreEqual((92930L, 82560L, 3 + 10, 4 + 5), (moved.X, moved.Y, moved.OffsetX, moved.OffsetY));
        // The screen point of the light is the T0 point plus the shift, whichever way it is split into cell and offsets.
        (long X, long Y) Screen(StationaryLight light)
        {
            var tile = Arcanum.Data.Terrain.TerrainGeometry.Project((int)(light.X - 92928), (int)(light.Y - 82560));
            return (tile.X + light.OffsetX, tile.Y + light.OffsetY);
        }
        Assert.AreEqual((Screen(home).X + shift.X + 10, Screen(home).Y + shift.Y + 5), Screen(moved));
        Assert.ThrowsExactly<ArgumentException>(() => AreaCritterLights.Place(lamp, null));

        // The carried view holds it where it stands: the body at the critter's cell is lit, the one far away is not.
        var body = AreaCompositionFixture.Body(0);
        var visual = AreaCompositionFixture.Visual(body, 160, 160, 40, 80);
        var command = AreaScenePlan.Create([], [body], [visual]).Commands.Single();
        var lit = AreaLocalLighting.Create(Tiles, [visual], AreaChart.Exterior, stationary, objects);
        var plain = lit.Body(command, AreaAmbientChannel.Outdoor, Pair).Left;
        Assert.AreNotEqual(plain, lit.WithCarried(local.CritterFrames, [home]).Body(command, AreaAmbientChannel.Outdoor, Pair).Left, "at its place it lights the body");
        var away = AreaCritterLights.Place(npc, new AreaCritterPose(npc.Object, 92928 + 40, 82560, Arcanum.Data.Terrain.TerrainGeometry.Project(40, 0).X, Arcanum.Data.Terrain.TerrainGeometry.Project(40, 0).Y));
        Assert.AreEqual(plain, lit.WithCarried(local.CritterFrames, [away]).Body(command, AreaAmbientChannel.Outdoor, Pair).Left, "moved away it does not");
    }

    [TestMethod]
    public void An_eye_candy_light_changes_the_sampled_level_while_it_holds_and_the_overlay_slots_of_a_critter_are_known()
    {
        // ARC-MAGIC-1229 (FR-LIGHT-011, ledger IW2-IW5): Illuminate's glow (light ART 1, colour 226 60 236) is a carried light of its target: the darkness sampler reads it while the spell holds and the level returns after it.
        var stationary = AreaStationaryLightSource.Create(5000, [], [Uniform(1, 400, 400, 200, 200, 100)]);
        var key = new AreaObjectKey(Digest, 5000, AreaSourceKind.Static, 100, 0, 0, Digest, 1);
        ObjectLight Overlay(int slot) => new(key, 16, slot, 92928, 82560, 0, 0, StationaryLightFlags.None, 1u << 19 | 9u << 28, new(10, 20, 30), false, false, false);
        var objects = new AreaObjectLightSource(5000, null, [Overlay(-1), Overlay(1), Overlay(3)], new Dictionary<int, StationaryLightFrame>(stationary.Frames));
        var local = AreaLocalLighting.Create(Tiles, [], AreaChart.Exterior, stationary, objects);
        Assert.AreEqual(0b1010, local.OverlaySlotMask(key), "the primary light is no overlay slot; slots 1 and 3 hold a light");
        Assert.AreEqual(0, local.OverlaySlotMask(key with { ObjectIdSha256 = "other" }));

        var before = local.LightLevel(92929, 82560, Pair);
        var glow = AreaEyeCandyLights.ToLight(new("npc:1", new Arcanum.Simulation.Goals.GoalHandle(0, 1), 0, 1, (226, 60, 236)), 92929, 82560, 0, 0, key);
        var held = local.WithCarried(stationary.Frames, [glow]);
        Assert.AreEqual(1, held.CarriedLightCount);
        Assert.IsTrue(held.LightLevel(92929, 82560, Pair) > before, "the sampled value changes while the spell holds");
        Assert.AreEqual(before, held.WithCarried(stationary.Frames, []).LightLevel(92929, 82560, Pair), "and returns when the run ended");
        Assert.AreEqual(before, local.LightLevel(92929, 82560, Pair), "the map's own lighting is untouched, nothing is saved as a map light");
    }

    [TestMethod]
    public void Object_lights_join_by_hour_and_nocturnal_scenery_lights_only_at_night()
    {
        // ARC-RENDER-030 (ledger LT4, LT5): a nocturnal lamp on the outdoor tile is built only at night; another object light always.
        var body = AreaCompositionFixture.Body(0);
        var visual = AreaCompositionFixture.Visual(body, 160, 160, 40, 80);
        var command = AreaScenePlan.Create([], [body], [visual]).Commands.Single();
        ObjectLight Lamp(int index, long x, bool nocturnal, bool outdoor) => new(new(Digest, 5000, AreaSourceKind.Static, 100, index, index, Digest, 1), 3, -1,
            x, 82560, 0, 0, StationaryLightFlags.Off, 8u << 19 | 9u << 28, AmbientColor.Neutral, false, nocturnal, outdoor);
        var stationary = AreaStationaryLightSource.Create(5000, [], [Uniform(8, 400, 400, 200, 200, 100)]);
        var objects = new AreaObjectLightSource(5000, null, [Lamp(0, 92929, true, true)], new Dictionary<int, StationaryLightFrame>(stationary.Frames));
        var local = AreaLocalLighting.Create(Tiles, [visual], AreaChart.Exterior, stationary, objects);
        Assert.AreEqual(1, local.AtHour(22).ObjectLightCount);
        Assert.AreEqual(0, local.AtHour(12).ObjectLightCount);
        Assert.AreSame(local, local.AtHour(5));
        Assert.AreNotSame(local, local.AtHour(6));
        Assert.AreNotSame(local, local.AtHour(17));
        Assert.AreSame(local, local.AtHour(18));
        Assert.AreEqual(new AmbientColor(150, 60, 70), local.AtHour(22).Body(command, AreaAmbientChannel.Outdoor, Pair).Left, "switched on: OFF cleared");
        Assert.AreEqual(new AmbientColor(50, 60, 70), local.AtHour(12).Body(command, AreaAmbientChannel.Outdoor, Pair).Left);
        // Without a light that differs by day both hours are the same lighting; a saved OFF on another object light stays off.
        var plain = AreaLocalLighting.Create(Tiles, [visual], AreaChart.Exterior, stationary,
            new AreaObjectLightSource(5000, null, [Lamp(0, 92929, false, true)], new Dictionary<int, StationaryLightFrame>(stationary.Frames)));
        Assert.AreSame(plain, plain.AtHour(12));
        Assert.AreEqual(new AmbientColor(50, 60, 70), plain.Body(command, AreaAmbientChannel.Outdoor, Pair).Left);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => local.AtHour(24));
    }

    [TestMethod]
    public void An_animated_light_poses_the_view_and_names_its_state()
    {
        // ARC-RENDER-031: two frames at 10 per second; the key changes with the frame, the view stays the same object without
        // animation.
        var body = AreaCompositionFixture.Body(0);
        var visual = AreaCompositionFixture.Visual(body, 160, 160, 40, 80);
        var still = Local([visual], Light(92928, 82560, 0, 0, 8));
        Assert.AreSame(still, still.AtAnimation(1000));
        Assert.AreEqual("", still.AnimationKey(1000));
        var mask = Uniform(8, 400, 400, 200, 200, 100).Item6;
        var later = new StationaryLightFrame(8, "a", "h", 400, 400, 200, 200, mask, stepX: 1000);
        var first = new StationaryLightFrame(8, "a", "h", 400, 400, 200, 200, mask, stepX: -1000, later: [later], framesPerSecond: 10);
        var objects = new AreaObjectLightSource(5000, null, [new ObjectLight(new(Digest, 5000, AreaSourceKind.Static, 100, 0, 0, Digest, 1), 3, -1,
            92928, 82560, 0, 0, 0, 8u << 19 | 9u << 28, AmbientColor.Neutral, false, false, false)], new Dictionary<int, StationaryLightFrame> { [8] = first });
        var animated = AreaLocalLighting.Create(Tiles, [visual], AreaChart.Exterior, AreaStationaryLightSource.Create(5000, [], []), objects);
        Assert.AreNotEqual(animated.AnimationKey(0), animated.AnimationKey(100));
        Assert.AreEqual(animated.AnimationKey(0), animated.AnimationKey(200), "two steps make a cycle");
        var command = AreaScenePlan.Create([], [body], [visual]).Commands.Single();
        Assert.AreEqual(new AmbientColor(150, 60, 70), animated.AtAnimation(0).Body(command, AreaAmbientChannel.Outdoor, Pair).Left);
        // At frame 1 the light stands 1000 pixels away: the body keeps its tile's ambient.
        Assert.AreEqual(new AmbientColor(50, 60, 70), animated.AtAnimation(100).Body(command, AreaAmbientChannel.Outdoor, Pair).Left);
    }

    [TestMethod]
    public void Posed_placements_follow_the_animation_pose_for_the_relit_light_list()
    {
        // ARC-RENDER-2207: the relit look reads the lights' rectangles where the animation puts them (the Legacy lattice does the same through the poses).
        var body = AreaCompositionFixture.Body(0);
        var visual = AreaCompositionFixture.Visual(body, 160, 160, 40, 80);
        var still = Local([visual], Light(92928, 82560, 0, 0, 8));
        Assert.AreSame(still.Field.Placements, still.PosedPlacements, "an unposed view reads the loaded placements");
        Assert.AreSame(still.Field.Placements, still.AtAnimation(1000).PosedPlacements);
        var mask = Uniform(8, 400, 400, 200, 200, 100).Item6;
        var later = new StationaryLightFrame(8, "a", "h", 200, 200, 100, 100, mask.Take(200 * 200 * 4).ToArray(), stepX: 1000);
        var first = new StationaryLightFrame(8, "a", "h", 400, 400, 200, 200, mask, stepX: -1000, later: [later], framesPerSecond: 10);
        var objects = new AreaObjectLightSource(5000, null, [new ObjectLight(new(Digest, 5000, AreaSourceKind.Static, 100, 0, 0, Digest, 1), 3, -1,
            92928, 82560, 0, 0, 0, 8u << 19 | 9u << 28, AmbientColor.Neutral, false, false, false)], new Dictionary<int, StationaryLightFrame> { [8] = first });
        var animated = AreaLocalLighting.Create(Tiles, [visual], AreaChart.Exterior, AreaStationaryLightSource.Create(5000, [], []), objects);
        var at0 = animated.AtAnimation(0).PosedPlacements.Single().Rect;
        var at1 = animated.AtAnimation(100).PosedPlacements.Single().Rect;
        Assert.AreEqual(400, at0.Width);
        Assert.AreEqual(200, at1.Width, "the next frame has its own size");
        Assert.AreEqual(1000 + 200 - 100, at1.X - at0.X, "the pose's offset step (1000) and the frames' hot spots (200, 100) move the rectangle");
        Assert.AreEqual(at0, animated.AtAnimation(200).PosedPlacements.Single().Rect, "two steps make a cycle");
    }

    [TestMethod]
    public void Body_takes_the_tile_class_ambient_plus_the_lights_at_its_anchor()
    {
        var body = AreaCompositionFixture.Body(0);
        var visual = AreaCompositionFixture.Visual(body, 160, 160, 40, 80);
        var command = AreaScenePlan.Create([], [body], [visual]).Commands.Single();
        // Anchor (0 + 0 + 40, 0 + 0 + 20); the 400x400 light at the origin cell covers (−160..239, −180..219).
        var local = Local([visual], Light(92928, 82560, 0, 0, 8));
        Assert.AreEqual(new AreaLitColors(new(150, 60, 70), new(150, 60, 70)), local.Body(command, AreaAmbientChannel.Outdoor, Pair),
            "indoor tile (50,60,70) + light (100,0,0); the ART channel only decides lit/unlit");
        Assert.AreEqual(AreaLitColors.Neutral, local.Body(command, AreaAmbientChannel.Unlit, Pair));
        // The same body one cell east: outdoor tile, anchor (0,40) still inside the light.
        Assert.AreEqual(new AmbientColor(110, 20, 30), local.Body(command with { MapX = 92929 }, AreaAmbientChannel.Outdoor, Pair).Left);
        // Without lights the body is its tile's plain ambient.
        Assert.AreEqual(new AmbientColor(50, 60, 70), Local([visual]).Body(command, AreaAmbientChannel.Outdoor, Pair).Left);
        // ARC-RENDER-1831: a cell without a core tile has a defined colour: the plain ambient of the art channel, no light (the light level of
        // the cell itself, LightLevel, still refuses it; the viewer guards that with HasTile).
        Assert.AreEqual(new AmbientColor(10, 20, 30), local.Body(command with { MapY = 82561 }, AreaAmbientChannel.Outdoor, Pair).Left);
        Assert.ThrowsExactly<ArgumentException>(() => local.Body(command with { Identity = null }, AreaAmbientChannel.Outdoor, Pair));
    }

    [TestMethod]
    public void Actor_is_coloured_at_its_placement_anchor()
    {
        var local = Local([], Light(92928, 82560, -5, -25));   // 10x10 rectangle (35,-5): covers (40,0) only
        var at = AreaCompositionFixture.Placement(AreaCompositionFixture.Cases[0]) with { MapX = 0, MapY = 0, InstanceOffsetX = 0, InstanceOffsetY = -20 };
        Assert.AreEqual(new AmbientColor(150, 60, 70), local.Actor(at, Pair), "anchor (40, 0)");
        Assert.AreEqual(new AmbientColor(50, 60, 70), local.Actor(at with { InstanceOffsetY = 0 }, Pair), "anchor (40, 20) is outside");
        Assert.AreEqual(new AmbientColor(10, 20, 30), local.Actor(at with { MapX = 1, InstanceOffsetY = 0 }, Pair), "outdoor tile east");
    }

    private static AreaVisualRecord Wall(int rotation) => AreaCompositionFixture.Visual(AreaCompositionFixture.Body(0), 80, 100, 0, 0)
        with { RawArt = 0x10000000u | (uint)rotation << 11 };

    [TestMethod]
    public void Wall_samples_its_base_line_ends_from_front_side_lights_only()
    {
        var body = AreaCompositionFixture.Body(0);
        var wall = Wall(1);   // odd rotation folds to 0: base line from tile point (40,0), one y per two x
        var command = AreaScenePlan.Create([], [body], [AreaCompositionFixture.Visual(body, 80, 100, 0, 0)]).Commands.Single()
            with { Visual = wall.Key, Destination = new TerrainRect(40, -60, 80, 100) };
        // Left end (40,0); right end (40 + 79, 0 + 79 / 2) = (119,39). The 10x10 light at (35,-5) covers only the left end.
        var front = Light(92928, 82560, -5, -25);
        // Same rectangle from the cell west of the wall (tile screen (40,-20)): behind the wall for rotation 0.
        var behind = Light(92927, 82560, -45, -5, index: 1);
        Assert.AreEqual(new AreaLitColors(new(150, 60, 70), new(50, 60, 70)), Local([wall], front).Body(command, AreaAmbientChannel.Outdoor, Pair));
        Assert.IsTrue(Local([wall], front).Body(command, AreaAmbientChannel.Outdoor, Pair).Gradient);
        Assert.AreEqual(new AreaLitColors(new(50, 60, 70), new(50, 60, 70)), Local([wall], behind).Body(command, AreaAmbientChannel.Outdoor, Pair));
        // An odd width rounds up to even: the right end of a 79-wide sprite is still (119,39), one pixel past the
        // sprite, and a light there counts (the source samples the base-line band, not the sprite rectangle).
        var odd = command with { Destination = new TerrainRect(40, -60, 79, 100) };
        Assert.AreEqual(new AreaLitColors(new(50, 60, 70), new(150, 60, 70)), Local([wall], Light(92928, 82560, 75, 15)).Body(odd, AreaAmbientChannel.Outdoor, Pair));
        // Without lights (or with lit: false) both ends are the base colour.
        Assert.AreEqual(new AreaLitColors(new(50, 60, 70), new(50, 60, 70)), Local([wall], front).Body(command, AreaAmbientChannel.Outdoor, Pair, lit: false));
        // Rotations 2 and 4 take the outdoor colour whatever the tile.
        var south = Wall(2);
        Assert.AreEqual(new AreaLitColors(new(10, 20, 30), new(10, 20, 30)),
            Local([south]).Body(command with { Visual = south.Key }, AreaAmbientChannel.Outdoor, Pair));
    }

    [TestMethod]
    [DataRow(0, 60, 10, false)] [DataRow(1, 60, 10, false)] [DataRow(6, 20, 10, false)] [DataRow(7, 20, 10, false)]
    [DataRow(2, 60, 30, true)] [DataRow(3, 60, 30, true)] [DataRow(4, 20, 30, true)] [DataRow(5, 20, 30, true)]
    public void A_portal_is_lit_at_the_middle_of_its_edge_from_the_side_the_view_shows(int rotation, int x, int y, bool beyond)
    {
        // A door or shutter on an indoor tile (screen 0,0) with outdoor tiles beyond both near edges (docs/research/ledger/ARC-RENDER-6385.md); its own offsets take no part.
        var body = AreaCompositionFixture.Body(0);
        var portal = AreaCompositionFixture.Visual(body, 40, 70, 0, 0) with { RawArt = 0x30000000u | (uint)rotation << 11, ObjectOffsetX = 13, ObjectOffsetY = 7 };
        var command = AreaScenePlan.Create([], [body], [portal]).Commands.Single();
        AreaLocalLighting With(AreaTerrainRecord[] tiles, params StationaryLight[] lights) => AreaLocalLighting.Create(tiles, [portal], AreaChart.Exterior,
            AreaStationaryLightSource.Create(5000, lights, [Uniform(9, 1, 1, 0, 0, 100)]));
        AreaTerrainRecord[] street = [.. Tiles, Tile(92928, 82561, 0x100, 2)];
        var start = beyond ? Pair.Outdoor : Pair.Indoor;
        AreaLitColors One(AmbientColor color) => new(color, color);
        Assert.AreEqual(One(start), With(street).Body(command, AreaAmbientChannel.Outdoor, Pair));
        // A light of one pixel on the point counts, whichever side it stands on; one beside the point does not.
        var at = Light(92928, 82560, x - 40, y - 20, 9);
        var lit = One(start with { R = (byte)(start.R + 100) });
        Assert.AreEqual(lit, With(street, at).Body(command, AreaAmbientChannel.Outdoor, Pair));
        Assert.AreEqual(One(start), With(street, at).Body(command, AreaAmbientChannel.Outdoor, Pair, lit: false));
        // A check on it (a lockpick, a trap) reads the grey of that same colour; a check on the cell keeps the own tile's class.
        Assert.AreEqual(LightLuminance.Gray(start), With(street).PortalLightLevel(92928, 82560, rotation, Pair));
        Assert.AreEqual(LightLuminance.Gray(lit.Left), With(street, at).PortalLightLevel(92928, 82560, rotation, Pair));
        Assert.AreEqual(LightLuminance.Gray(Pair.Indoor), With(street).LightLevel(92928, 82560, Pair));
        Assert.AreEqual(One(start), With(street, at with { OffsetX = x - 39 }).Body(command, AreaAmbientChannel.Outdoor, Pair));
        // A carried light is taken at the same point.
        var frame = AreaStationaryLightSource.Create(5000, [], [Uniform(1, 1, 1, 0, 0, 100)]).Frames[1];
        var carried = With(street).WithCarried(frame, [new CarriedLight(92928, 82560, x - 40, y - 20, CarriedLightSize.Large)]);
        Assert.AreEqual(lit, carried.AddCarried(command, AreaAmbientChannel.Outdoor, Pair, One(start)));
        Assert.AreEqual(lit, carried.Body(command, AreaAmbientChannel.Outdoor, Pair));
        Assert.AreEqual(LightLuminance.Gray(lit.Left), carried.PortalLightLevel(92928, 82560, rotation, Pair));
        // Nothing beyond the edge: the own tile's class.
        Assert.AreEqual(One(Pair.Indoor), With([Tiles[0]]).Body(command, AreaAmbientChannel.Outdoor, Pair));
    }

    [TestMethod]
    public void View_colours_every_body_and_builds_the_lattice_only_with_active_lights()
    {
        var body = AreaCompositionFixture.Body(0);
        var visual = AreaCompositionFixture.Visual(body, 160, 160, 40, 80);
        var plan = AreaScenePlan.Create([], [body], [visual]);
        var channels = AreaAmbientPolicy.Channels(plan, [], [visual]);
        var lit = Local([visual], Light(92928, 82560, 0, 0, 8)).View(plan, channels, Pair);
        Assert.AreEqual(1, lit.Bodies.Count);
        Assert.IsNotNull(lit.Lattice);
        var dark = Local([visual]).View(plan, channels, Pair);
        Assert.IsNull(dark.Lattice);
        Assert.AreEqual(new AmbientColor(50, 60, 70), dark.Bodies[visual.Key].Left);
    }

    private static string Rows(Func<int, string> row) => string.Concat(Enumerable.Range(0, 24).Select(h => $"{{{h}}}{{{row(h)}}}\n"));
    private static LightSchemeTable Table(int id, Func<int, string> row)
    {
        Assert.AreEqual(LightingFailure.None, LightSchemeParser.TryParse(id, Encoding.ASCII.GetBytes(Rows(row)), out var table));
        return table!;
    }
    private static readonly string Sha = new('b', 64);
    private static readonly long Exterior = new AreaSectorCoordinate(1452, 1290).Packed, Cave = new AreaSectorCoordinate(32, 31).Packed;

    [TestMethod]
    public void Driver_rebinds_to_another_map_source_on_the_same_clock()
    {
        var startup = new StartupClockDeclaration(1885, 15, Sha);
        var exterior = new AreaLightingSource(Sha, 5000, 1, Sha, new Dictionary<long, int> { [Exterior] = 0 },
            new Dictionary<int, LightSchemeTable> { [1] = Table(1, h => $"{h},0,0,0,0,0") }, startup);
        var cave = new AreaLightingSource(Sha, 5078, 2, Sha, new Dictionary<long, int> { [Cave] = 0 },
            new Dictionary<int, LightSchemeTable> { [2] = Table(2, h => $"0,{h},0,0,0,{h}") }, startup);
        var created = AreaTransitionCoordinator.CreateSession(AreaAmbientDriver.ClockProfile(exterior),
            Guid.Parse("11111111-1111-1111-1111-111111111111"), Guid.Parse("22222222-2222-2222-2222-222222222222"), new(100, 100), 1);
        using var session = created.Owner!;
        var driver = AreaAmbientDriver.Create(exterior, session, Exterior);
        driver.AdvanceHours(2, Exterior);
        var clock = driver.Clock; var revision = driver.Revision;
        driver.Rebind(cave, Cave);
        Assert.AreEqual(clock, driver.Clock, "the clock is not touched");
        Assert.AreEqual(new AmbientSelection(2, true, Cave, 17, new(new(0, 17, 0), new(0, 0, 17))), driver.Selection);
        Assert.AreEqual(revision + 1, driver.Revision, "revision stays monotonic across sources");
        Assert.AreSame(cave, driver.Source);
        Assert.AreEqual(new SessionLightingState(2, 17), session.QueryLighting(), "the session records the cave's scheme");
        Assert.IsTrue(driver.AdvanceHours(1, Cave));
        Assert.AreEqual(new AmbientPair(new(0, 18, 0), new(0, 0, 18)), driver.Selection.Pair);
        // A sector of the other map is refused under the current source.
        Assert.ThrowsExactly<InvalidOperationException>(() => driver.Apply(Exterior));
        driver.Rebind(exterior, Exterior);
        Assert.AreEqual(new AmbientSelection(1, true, Exterior, 18, new(new(18, 0, 0), new(0, 0, 0))), driver.Selection);
        // Another module or startup is a different clock: refused, the current source stays.
        var foreign = new AreaLightingSource(Sha, 5078, 2, Sha, new Dictionary<long, int> { [Cave] = 0 },
            new Dictionary<int, LightSchemeTable> { [2] = Table(2, h => $"0,{h},0,0,0,{h}") }, new StartupClockDeclaration(1885, 14, Sha));
        Assert.ThrowsExactly<InvalidOperationException>(() => driver.Rebind(foreign, Cave));
        Assert.ThrowsExactly<InvalidOperationException>(() => driver.Rebind(cave, Exterior), "sector not admitted by the new source");
        Assert.AreEqual(1, driver.Selection.SchemeId);
    }
}
