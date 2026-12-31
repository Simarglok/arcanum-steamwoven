using Arcanum.Data.Content;
using Arcanum.Data.Lighting;
using Arcanum.Data.Maps;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// Opt-in (<c>DAT_ROOT</c>, the game folder): who has a shadow in the installed data (ledger R6237-1) and what its pictures are (R6237-2, R6237-5): critters alone, all with one picture, named by their prototypes and changed by no map.
/// </summary>
[TestClass]
public sealed class ObjectShadowCensusRealDataTests
{
    private const int ShadowSlot = 4, FlagsSlot = 18, CritterType = 16, PcType = 15;
    private const uint CritterShadow = 0x90300001;

    private static ContentStack Open()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        return ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
    }

    private static uint Shadow(WorldObject item) => item.Fields.GetValueOrDefault(ShadowSlot)?.Number is { } art ? unchecked((uint)art) : uint.MaxValue;

    [TestMethod, TestCategory("RealData")]
    public void Only_critters_have_a_shadow_and_all_the_same()
    {
        using var stack = Open();
        var catalog = WorldCatalog.Open(stack);
        var prototypes = catalog.PrototypeNumbers.Select(n => (Number: n, Row: catalog.ReadPrototype(n).Prototype)).Where(p => p.Row is not null).ToDictionary(p => p.Number, p => p.Row!);
        CollectionAssert.AreEquivalent(new[] { (PcType, CritterShadow, 13), (CritterType, CritterShadow, 496) },
            prototypes.Values.Where(p => Shadow(p) != uint.MaxValue).GroupBy(p => (p.Type, Art: Shadow(p))).Select(g => (g.Key.Type, g.Key.Art, g.Count())).ToArray());
        int own = 0, upright = 0, flat = 0;
        void Count(WorldObject item)
        {
            if (item.Fields.ContainsKey(ShadowSlot)) own++;
            if (item.Type != CritterType || item.PrototypeNumber is not { } number || !prototypes.TryGetValue(number, out var prototype) || Shadow(prototype) == uint.MaxValue) return;
            var flags = (item.Fields.GetValueOrDefault(FlagsSlot) ?? prototype.Fields.GetValueOrDefault(FlagsSlot))?.Number ?? 0;
            if ((flags & 4) != 0) flat++; else upright++;
        }
        foreach (var map in catalog.Maps)
        {
            foreach (var coordinate in map.SectorFiles) if (catalog.ReadSector(map, coordinate).Sector is { } sector) foreach (var item in sector.Objects) Count(item);
            foreach (var item in catalog.ReadMobiles(map).Objects) Count(item);
        }
        Assert.AreEqual((0, 3691, 101), (own, upright, flat), "placed objects with a shadow of their own, critters that stand, critters that lie");
    }

    [TestMethod, TestCategory("RealData")]
    public void The_pictures_and_the_map_read_and_a_shadow_falls_away_from_its_light()
    {
        using var stack = Open();
        var read = ObjectShadowArt.Load(stack);
        Assert.AreEqual(LightingFailure.None, read.Failure);
        var art = read.Art!;
        var round = art.Frame(ObjectShadowArt.CritterNumber, AreaShadowRules.RoundRotation, 0);
        Assert.AreEqual((64, 32, 31, 15), (round.Visual.Width, round.Visual.Height, round.Visual.HotX, round.Visual.HotY));
        Assert.AreEqual(184, Levels(round).Max(), "the darkest point of the round shadow");
        // How far a picture reaches from the feet: what lies farther outside the view needs no look.
        var pictures = Enumerable.Range(0, 32 * 7).Select(i => art.Frame(ObjectShadowArt.CritterNumber, i / 7, i % 7).Visual).ToArray();
        var reach = (Side: pictures.Max(p => Math.Max(p.HotX, p.Width - p.HotX)), Up: pictures.Max(p => p.HotY), Down: pictures.Max(p => p.Height - p.HotY));
        Assert.AreEqual((130, 63, 63), reach);
        Assert.IsTrue(reach.Side <= AreaObjectShadows.ReachAside && reach.Up <= AreaObjectShadows.ReachUp && reach.Down <= AreaObjectShadows.ReachUp);
        // Every place of the map gives a picture; those on the far side of the light have their weight there.
        int lit = 0, away = 0;
        for (var y = -91; y <= 91; y++)
            for (var x = -191; x <= 191; x++)
            {
                var value = art.MapAt(x, y);
                if (value == 0) continue;
                lit++;
                var shadows = new List<AreaShadow>();
                AreaShadowRules.Of(art, 0, 0, 252, [new(x, y, 765, null)], default, shadows);
                var picture = art.Frame(ObjectShadowArt.CritterNumber, shadows[^1].Rotation, shadows[^1].Distance);
                double right = 0, below = 0, sum = 0; var levels = Levels(picture);
                for (var at = 0; at < levels.Length; at++) { sum += levels[at]; right += levels[at] * (at % picture.Visual.Width - picture.Visual.HotX); below += levels[at] * (double)(at / picture.Visual.Width - picture.Visual.HotY); }
                if ((right * x + below * y * 4) / sum < 0) away++;
            }
        Assert.IsTrue(lit > 30000 && away > lit * 95 / 100, $"{away} of {lit} places");
    }

    private static byte[] Levels(ObjectShadowFrame frame) => [.. Enumerable.Range(0, frame.Rgba.Length / 4).Select(i => frame.Rgba[i * 4 + 3] == 0 ? (byte)0 : frame.Rgba[i * 4])];
}
