using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Magic;
using Arcanum.Data.Maps;
using Arcanum.Data.Terrain;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-RENDER-6373 (ledger R6373-1 to R6373-3): a spell missile is drawn at the size of its frame, whatever the percent of its art's index.</summary>
[TestClass]
public sealed class AreaSpellMissileBodyTests
{
    private const uint Translucent = 0x100;
    private const int MissilePrototypeFile = 5048, ScaleSlot = 11, FlagsSlot = 18;
    private static readonly string Digest = new('a', 64);
    private static readonly AreaObjectKey Key = new("spell-missile", 5051, AreaSourceKind.Mobile, null, 0, 0, "1", 0);

    private static uint Art(int scaleIndex) => (14u << 28) | ((uint)scaleIndex << 1);

    private static AreaVisualRecord Visual(uint art) =>
        new(new(AreaSourceKind.Mobile, new(Digest, 5051, 0), 0, Digest, Object: Key), art, 0, new(new(AreaSourceRole.Resource2), 1, 0, 100, 100, 0, Digest), Digest, 100, 0, 0, 0, 0, 0, 0,
            false, 81, 61, 41, 31, 0, 0, 0, 0, 100, 1, 81 * 61 * 4, Digest, "synthetic");

    [TestMethod]
    public void A_missile_keeps_its_frames_size_and_hotspot_at_every_percent_of_its_art()
    {
        var chart = AreaChart.Exterior;
        var start = new CellCoord(92930, 82562);
        var flight = ProjectileRules.Launch(start, new(92936, 82562))!;
        for (var index = 0; index < EyeCandyArt.DrawScales.Count; index++)
        {
            var art = Art(index);
            Assert.AreEqual(index, EyeCandyArt.Scale(art));
            var visual = Visual(art);
            var full = AreaScenePlan.Place(chart, Key, visual, start.X, start.Y, flat: false);
            Assert.AreEqual((81, 61), (full.Destination.Width, full.Destination.Height));
            var command = AreaSpellMissileBody.Place(chart, Key, visual, art, flight);
            Assert.AreEqual(full.Destination, command.Destination, $"index {index}, {EyeCandyArt.DrawScales[index]} %");
            Assert.AreEqual((full.Source, full.Hot, true, false), (command.Source, command.Hot, command.Unlit, command.Additive));
        }
    }

    [TestMethod]
    public void A_missile_moves_by_its_offset_from_its_tile_and_is_additive_when_translucent()
    {
        var chart = AreaChart.Exterior;
        var start = new CellCoord(92930, 82562);
        var art = Art(0) | Translucent;
        var visual = Visual(art);
        var from = AreaScenePlan.Place(chart, Key, visual, start.X, start.Y, flat: false).Destination;
        var flight = ProjectileRules.Launch(start, new(92936, 82562))!;
        for (var step = 0; step < 5; step++) flight = ProjectileRules.Step(flight, _ => true).Flight!;
        Assert.AreNotEqual((0L, 0L), ((long)flight.X, (long)flight.Y), "the flight has moved");
        var command = AreaSpellMissileBody.Place(chart, Key, visual, art, flight);
        Assert.AreEqual(new TerrainRect(from.X + (int)flight.X, from.Y + (int)flight.Y, 81, 61), command.Destination, "the start's place plus the line's offset, across tiles");
        Assert.IsTrue(command.Additive && command.Unlit);
    }

    // DAT_ROOT = the game folder. Prototype 5028 of the executable is file 5048 (0x468860 adds 20).
    [TestMethod, TestCategory("RealData")]
    public void The_missiles_prototype_has_no_scale_of_its_own_and_four_missiles_have_a_percent()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in check; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var prototype = WorldCatalog.Open(stack).ReadPrototype(MissilePrototypeFile).Prototype;
        Assert.IsNotNull(prototype);
        Console.WriteLine($"missile prototype type={prototype.Type} scale={prototype.Fields.GetValueOrDefault(ScaleSlot)?.Number} flags=0x{prototype.Fields.GetValueOrDefault(FlagsSlot)?.Number:X}");
        Assert.AreEqual(4, (int)prototype.Type, "a projectile");
        Assert.AreEqual(100L, prototype.Fields.GetValueOrDefault(ScaleSlot)?.Number ?? 100L);
        Assert.AreEqual(0L, (prototype.Fields.GetValueOrDefault(FlagsSlot)?.Number ?? 0) & AreaBodyStyleRules.Shrunk);
        var table = SpellEyeCandyTable.Open(stack).Table!;
        var sized = Enumerable.Range(0, SpellRecord.Count).Select(s => (Spell: s, table.Entry(s, SpellEyeCandyTable.Projectile).Art))
            .Where(m => m.Art is { } art && EyeCandyArt.Scale(art) != EyeCandyArt.UnscaledIndex).Select(m => $"{m.Spell}:{EyeCandyArt.DrawScales[EyeCandyArt.Scale(m.Art!.Value)]}");
        Assert.AreEqual("0:50 2:50 16:75 122:75", string.Join(' ', sized));
    }
}
