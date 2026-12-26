using System.Text.RegularExpressions;
using Arcanum.Data;
using Arcanum.Simulation;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-WORLD-5747 opt-in (<c>DAT_ROOT</c>, the game folder): what an ordinary walk of the original leaves of its pixel offset at a tile's centre (ledger R5747-1), counted by <see cref="HeroStride"/> over the frame offsets of the
/// installed walk (animation letter b) and run (g) ARTs of the hero's bodies. A path of at most 8 tiles starts on frame 0 and offset 0, 0 and ends with 0, 0, so its first seven centres are the ones a retarget can meet.
/// Numbers only, no art.
/// </summary>
[TestClass]
public sealed class WalkRestAtCentreRealDataTests
{
    [TestMethod, TestCategory("RealData")]
    public void ThePixelOffsetLeftAtATilesCentreByTheInstalledWalksAndRuns()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        var wanted = new Regex(@"^art/critter/.*/?((?:hm[mf]|efm|dfm|hgm|ghm)[a-z]{2}xa[bg])\.art$", RegexOptions.IgnoreCase);
        var options = new DatReaderOptions { MaxArchiveBytes = 536870912, MaxStoredEntryBytes = AreaArtArchives.MaxArtBytes, MaxDecodedEntryBytes = AreaArtArchives.MaxArtBytes };
        var decoder = new ArtDecoderOptions { MaxInputBytes = AreaArtArchives.MaxArtBytes, MaxFrameCount = 8 * 64, AllowTrailingBytes = true };
        var arts = new SortedDictionary<string, StrideFrames>(StringComparer.Ordinal);
        foreach (var path in Directory.EnumerateFiles(root, "*.dat").Order(StringComparer.OrdinalIgnoreCase))
        {
            using var archive = DatArchive.Open(path, options);
            foreach (var entry in archive.Entries)
                if (wanted.Match(AreaFallenPoses.Name(entry)) is { Success: true } match && match.Groups[1].Value.ToLowerInvariant() is var name && !arts.ContainsKey(name))
                    arts[name] = StrideFrames.Of(ArtDecoder.Inspect(archive.ReadEntry(entry), decoder)) ?? throw new AssertFailedException(name);
        }
        Assert.AreEqual((33, 33), (arts.Keys.Count(k => k[^1] == 'b'), arts.Keys.Count(k => k[^1] == 'g')), "the hero's walk and run ARTs changed");
        foreach (var (name, frames) in arts)
            Console.WriteLine($"ARC-WORLD-5747 {name} {string.Join(" | ", Enum.GetValues<NeighborDirection>().Select(d => $"{(int)d}: {string.Join(' ', Rests(frames, d))}"))}");

        // The human's, by rotation: 0 up, 1 up right, 2 right and 5 down left; 3 and 7 mirror 1 (3 downwards), 4 mirrors 0, 6 mirrors 2.
        foreach (var body in new[] { "hmm", "hmf" })
        {
            var (walk, run) = (arts[body + "uwxab"], arts[body + "uwxag"]);
            Pin(walk, 0, (0, -1), (0, 0), (0, 0), (0, -1), (0, 0), (0, 0), (0, -1));
            Pin(walk, 2, (2, 0), (0, 0), (0, 0), (2, 0), (0, 0), (0, 0), (2, 0));
            if (body == "hmm") Pin(walk, 1, (2, -2), (1, -2), (0, -3), (2, -5), (0, -5), (2, -7), (4, -9));
            else Pin(walk, 1, (2, -2), (1, -2), (3, -4), (1, -4), (0, -5), (2, -7), (4, -9));
            Pin(run, 0, (0, -3), (0, -5), (0, -1), (0, -4), (0, -1), (0, -3), (0, 0));
            Pin(run, 1, (2, -2), (14, -8), (19, -11), (1, -2), (13, -8), (18, -11), (0, -2));
            Pin(run, 2, (6, 0), (10, 0), (2, 0), (8, 0), (2, 0), (6, 0), (0, 0));
            Pin(run, 5, (-2, 2), (0, 1), (-19, 11), (-1, 2), (-13, 8), (-18, 11), (0, 2));
            foreach (var frames in new[] { walk, run })
            {
                CollectionAssert.AreEqual(Rests(frames, NeighborDirection.XMinusYMinus).Select(r => (r.X, -r.Y)).ToArray(), Rests(frames, NeighborDirection.XPlusYPlus));
                CollectionAssert.AreEqual(Rests(frames, NeighborDirection.XMinusYPlus).Select(r => (-r.X, r.Y)).ToArray(), Rests(frames, NeighborDirection.XPlusYMinus));
                CollectionAssert.AreEqual(Rests(frames, NeighborDirection.XMinus).Select(r => (r.X, -r.Y)).ToArray(), Rests(frames, NeighborDirection.YPlus));
                CollectionAssert.AreEqual(Rests(frames, NeighborDirection.XMinus).Select(r => (-r.X, r.Y)).ToArray(), Rests(frames, NeighborDirection.YMinus));
            }
        }
        // Every body: on the four slanted ways no centre of a fresh path is met; the dwarf's, halfling's and half-ogre's walk meets every one on the four straight ways.
        Assert.IsTrue(arts.All(a => new[] { 1, 3, 5, 7 }.All(d => Rests(a.Value, (NeighborDirection)d).All(r => r != (0, 0)))));
        foreach (var way in new[] { 0, 2, 4, 6 })
            foreach (var (name, frames) in arts)
                Assert.AreEqual((name[..3], name[^1]) switch { ("hmm" or "hmf" or "efm", 'b') => 4, ("dfm" or "ghm", 'g') => 4, (_, 'b') => 7, _ => 1 }, Rests(frames, (NeighborDirection)way).Count(r => r == (0, 0)), $"{name} {way}");

        static void Pin(StrideFrames frames, int rotation, params (int X, int Y)[] rests) => CollectionAssert.AreEqual(rests, Rests(frames, (NeighborDirection)rotation), $"rotation {rotation}: update ledger R5747-1");
    }

    [TestMethod]
    public void TheRestStaysStraightOnAndIsGoneAtATurnAndAtAPathsEnd()
    {
        // Every frame moves (12, 6) along the slanted ways: 48, 24 pass the centre by 8, 4; the next one is met by three more frames, 4, 2 over.
        var frames = new StrideFrames(from d in Enumerable.Range(0, 8) let n = RoutePlanner.Neighbor(default, (NeighborDirection)d) from _ in Enumerable.Range(0, 10) select (12 * (n.Y - n.X), 6 * (n.X + n.Y)));
        CellCoord a = new(5, 5), b = new(6, 5), c = new(7, 5), turned = new(7, 6);
        var stride = new HeroStride();
        stride.Step(a, b, frames);
        Assert.AreEqual(((-8, 4), (0, 0)), (stride.RestOn(b), stride.RestOn(a)));
        stride.Step(b, c, frames);
        Assert.AreEqual((-4, 2), stride.RestOn(c));
        stride.Step(c, turned, frames);
        Assert.AreEqual((8, 4), stride.RestOn(turned), "from the centre again");
        stride.Centre();
        Assert.AreEqual((0, 0), stride.RestOn(turned));
        stride.Step(turned, new(7, 7), null);
        Assert.AreEqual((0, 0), stride.RestOn(new(7, 7)), "a step without frames");
        stride.Step(a, b, new StrideFrames(Enumerable.Repeat((0, 0), 80)));
        Assert.AreEqual((0, 0), stride.RestOn(b), "an ART that moves nothing");
    }

    [TestMethod]
    public void ARetargetAtATurnGoesOnWithTheNextFrameAndAPathsEndWithTheFirst()
    {
        // Frame 5 alone moves less: the step whose four frames hold it ends short of the others' 48, 24 and needs a fifth.
        var frames = new StrideFrames(from d in Enumerable.Range(0, 8) let n = RoutePlanner.Neighbor(default, (NeighborDirection)d) from i in Enumerable.Range(0, 10)
                                      let part = i == 5 ? 1 : 6 select (2 * part * (n.Y - n.X), part * (n.X + n.Y)));
        CellCoord a = new(5, 5), b = new(6, 5), c = new(6, 6);
        var (turned, ended) = (new HeroStride(), new HeroStride());
        turned.Step(a, b, frames); ended.Step(a, b, frames);
        turned.Turn(); ended.Centre();
        Assert.AreEqual(((0, 0), (0, 0)), (turned.RestOn(b), ended.RestOn(b)));
        turned.Step(b, c, frames); ended.Step(b, c, frames);
        Assert.AreEqual(((10, 5), (8, 4)), (turned.RestOn(c), ended.RestOn(c)));
    }

    // The rests at the first seven centres of a straight path.
    private static (int X, int Y)[] Rests(StrideFrames frames, NeighborDirection direction)
    {
        var (frame, rest, rests) = (0, (0, 0), new List<(int, int)>());
        while (rests.Count < 7)
        {
            (frame, rest) = HeroStride.Next(frames, direction, frame, rest) ?? throw new AssertFailedException("the walk does not get on");
            rests.Add(rest);
        }
        return [.. rests];
    }
}
