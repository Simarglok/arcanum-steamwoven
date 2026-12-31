using System.Text;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Messages;
using Arcanum.Data.Terrain;
using Arcanum.Presentation;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Arcanum.World.Tests;

namespace Arcanum.Presentation.Tests;

/// <summary>ARC-UI-1117 (ledger OH2, OH4): the hover rings' rules over invented records and an invented game folder (no original data).</summary>
[TestClass]
public sealed class AreaHoverRingTests
{
    private static MesFile Mes(string text) => MesFile.Parse(Encoding.Latin1.GetBytes(text)).File!;

    private const string Table = "{0}{255, 0, 0}\n{1}{0,255,0}\n{2}{0, 0, 255}\n{3}{10, 20, 30}\n{4}{40, 50, 60}\n{5}{70, 80, 90}\n{6}{100, 110, 120}\n";

    private static AreaHoverRingFrame Frame(int number, int frame, int width, int height, int hotX, int hotY, int deltaX = 0, int deltaY = 0)
    {
        var rgba = new byte[width * height * 4];
        var raw = unchecked((uint)(5 << 28 | number));
        var visual = new AreaVisualRecord(AreaHoverRingArts.VisualKey(number, frame), raw, raw, new(new(AreaSourceRole.Loose, -1), 0, 0, 0, 0, 0, new string('0', 64)),
            new string('1', 64), 1, 0, 0, 0, frame, 0, 0, false, width, height, hotX, hotY, deltaX, deltaY, 0, 0, 100, 1, rgba.Length, new string((char)('a' + frame), 64), AreaHoverRingArts.Policy);
        return new(visual, AreaFrameKey.From(visual), new(width, height, rgba), deltaX, deltaY);
    }

    private static AreaDrawCommand Body(int destX, int destY, (int X, int Y)? hot)
    {
        var key = new AreaObjectKey(new string('a', 64), 1, AreaSourceKind.Mobile, 1, 1, 100, new string('b', 64), 100);
        var visual = new AreaVisualKey(AreaSourceKind.Mobile, new(new string('a', 64), 1, 1), 1, new string('c', 64));
        var frame = new AreaFrameKey(new(new(AreaSourceRole.Loose, 1), 0, 0, 0, 0, 0, new string('d', 64)), 0, 0, 0, "p", new string('e', 64), 1, new string('f', 64));
        return new AreaDrawCommand(visual, frame, key, new TerrainRect(0, 0, 40, 60), new TerrainRect(destX, destY, 40, 60), false, false, 4, 5, 6, 0, 0, 255, false)
        { Hot = hot, ArtClass = 2 };
    }

    [TestMethod]
    public void HdDrawsTheMeasuredArtsByRuleAndNoOther()
    {
        Assert.AreEqual(14, AreaHoverRingDrawn.Picture(AreaHoverRingRules.UnderArt, 14, 15));
        Assert.AreEqual(3, AreaHoverRingDrawn.Picture(AreaHoverRingRules.OverArt, 3, 15));
        Assert.AreEqual(15, AreaHoverRingDrawn.Picture(AreaHoverRingRules.AttackArt, 0, 14));
        Assert.AreEqual(16, AreaHoverRingDrawn.Picture(AreaHoverRingRules.AttackArt, 8, 14), "the attack ring repeats after seven frames");
        Assert.IsNull(AreaHoverRingDrawn.Picture(AreaHoverRingRules.UnderArt, 0, 14), "another count of frames is another picture");
        Assert.IsNull(AreaHoverRingDrawn.Picture(AreaHoverRingRules.AttackArt, 14, 14));
        Assert.IsNull(AreaHoverRingDrawn.Picture(352, 0, 15));
        Assert.IsNull(Frame(AreaHoverRingRules.UnderArt, 0, 40, 28, 20, 14).Drawn);
    }

    [TestMethod]
    public void TheRingByRuleStandsAtTheAnchorWhateverTheFramesSize()
    {
        var body = Body(100, 200, (20, 50));
        foreach (var frame in new[] { Frame(467, 0, 39, 27, 19, 13, 2, -1), Frame(467, 7, 41, 28, 20, 14, -3, 4) })
        {
            var ring = AreaHoverRingDrawn.Command(AreaHoverRingRules.Command(body, frame)!, frame);
            Assert.AreEqual(new TerrainRect(120 + AreaHoverRingDrawn.Left, 250 + AreaHoverRingDrawn.Top, AreaHoverRingDrawn.Width, AreaHoverRingDrawn.Height), ring.Destination);
            Assert.AreEqual(new TerrainRect(0, 0, AreaHoverRingDrawn.Width, AreaHoverRingDrawn.Height), ring.Source);
            Assert.IsTrue(ring is { Additive: true, Unlit: true, Alpha: 255 });
        }
    }

    [TestMethod]
    public void ThePicturesByRuleAreWholeAndDarkAtTheirEdgesAndInTheMiddle()
    {
        const int wide = AreaHoverRingDrawn.Width * AreaHoverRingDrawn.Scale, high = AreaHoverRingDrawn.Height * AreaHoverRingDrawn.Scale;
        for (var picture = 0; picture < AreaHoverRingDrawn.Pictures; picture++)
        {
            var pixels = AreaHoverRingDrawn.Render(picture);
            Assert.AreEqual(wide * high, pixels.Length);
            for (var x = 0; x < wide; x++) Assert.IsTrue(pixels[x] == 0 && pixels[(high - 1) * wide + x] == 0, $"picture {picture} is cut at the top or the bottom");
            for (var y = 0; y < high; y++) Assert.IsTrue(pixels[y * wide] == 0 && pixels[y * wide + wide - 1] == 0, $"picture {picture} is cut at a side");
            Assert.AreEqual(0, pixels[-AreaHoverRingDrawn.Top * AreaHoverRingDrawn.Scale * wide - AreaHoverRingDrawn.Left * AreaHoverRingDrawn.Scale], $"picture {picture} is dark at the anchor");
            Assert.IsTrue(pixels.Max() > 100, $"picture {picture} shows a ring");
        }
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AreaHoverRingDrawn.Render(AreaHoverRingDrawn.Pictures));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AreaHoverRingDrawn.Render(-1));
    }

    [TestMethod]
    public void OnlyCrittersAndTrapsGetRings()
    {
        foreach (var type in new[] { 15, 16, 17 }) Assert.IsTrue(AreaHoverRingRules.Applies(type), $"type {type}");
        foreach (var type in new[] { 0, 1, 2, 3, 4, 5, 9, 14, 18 }) Assert.IsFalse(AreaHoverRingRules.Applies(type), $"type {type}");
    }

    [TestMethod]
    public void TheArtsAre467And468AndAnNpcsBoth555InCombatMode()
    {
        Assert.AreEqual((467, 468), AreaHoverRingRules.Arts(16, false));
        Assert.AreEqual((555, 555), AreaHoverRingRules.Arts(16, true));
        // The setter's combat check sits in its NPC branch: a PC or a trap keeps 467 and 468.
        Assert.AreEqual((467, 468), AreaHoverRingRules.Arts(15, true));
        Assert.AreEqual((467, 468), AreaHoverRingRules.Arts(17, true));
    }

    [TestMethod]
    public void AnNpcRingTakesItsReactionCategorysColourAndEveryOtherRingIsWhite()
    {
        var table = AreaHoverRingRules.ParseColours(Mes(Table), out var detail);
        Assert.IsNotNull(table, detail);
        // 0x4C0FC0: <= 0 hatred (6), <= 20 dislike (5), <= 40 suspicious (4), <= 60 neutral (3), <= 80 courteous (2), <= 100 amiable (1), above love (0).
        foreach (var (reaction, row) in new[] { (-5, 6), (0, 6), (1, 5), (20, 5), (21, 4), (40, 4), (41, 3), (60, 3), (61, 2), (80, 2), (81, 1), (100, 1), (101, 0), (200, 0) })
            Assert.AreEqual(table![row], AreaHoverRingRules.Colour(AreaHoverRingRules.NpcType, reaction, table), $"reaction {reaction}");
        Assert.AreEqual(((byte)255, (byte)0, (byte)0), AreaHoverRingRules.Colour(16, 150, table));
        Assert.AreEqual(AreaHoverRingRules.White, AreaHoverRingRules.Colour(15, 50, table), "a PC is white");
        Assert.AreEqual(AreaHoverRingRules.White, AreaHoverRingRules.Colour(17, 50, table), "a trap is white");
        Assert.AreEqual(AreaHoverRingRules.White, AreaHoverRingRules.Colour(16, null, table), "an NPC with no reaction facts is white");
        Assert.AreEqual(AreaHoverRingRules.White, AreaHoverRingRules.Colour(16, 50, null), "no colour table leaves the rings white");
    }

    private static readonly AreaObjectKey One = new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, 1, 100, new string('b', 64), 100), Other = One with { SourceIndex = 2 };

    [TestMethod]
    public void ThePadsTargetHasTheOriginalsRingsAndAThingTheLowerOneOverIt()
    {
        foreach (var type in new[] { 15, 16, 17 })
            foreach (var combat in new[] { false, true })
                Assert.AreEqual(AreaHoverRingRules.Arts(type, combat), AreaHoverRingRules.TargetArts(type, combat), $"type {type}, combat {combat}");
        foreach (var type in new[] { 1, 2, 3, 5, 14 }) Assert.AreEqual((0, 467), AreaHoverRingRules.TargetArts(type, true), $"type {type}");
    }

    [TestMethod]
    public void AtThePadsTargetTheRingFollowsTheCombatModeAtOnceAndTheReactionSoonAfter()
    {
        var table = AreaHoverRingRules.ParseColours(Mes(Table), out _)!;
        var (ring, reaction, asked) = (new AreaHoverRingDecision(), 50, 0);
        bool Decide(AreaObjectKey key, bool combat, long now, bool pad = true, int type = 16) => ring.Decide(key, type, pad, combat, now, () => { asked++; return reaction; }, table);
        Assert.IsTrue(Decide(One, false, 1000), "a new target starts its rings");
        Assert.AreEqual(((467, 468), table[3], 1), (ring.Arts, ring.Colour, asked));
        reaction = -10;
        Assert.IsFalse(Decide(One, false, 1000 + AreaHoverRingDecision.AskAgain - 1));
        Assert.AreEqual((table[3], 1), (ring.Colour, asked), "nothing is asked in every frame");
        Assert.IsFalse(Decide(One, false, 1000 + AreaHoverRingDecision.AskAgain), "the same target: its rings go on");
        Assert.AreEqual((table[6], 2), (ring.Colour, asked));
        Assert.IsFalse(Decide(One, true, 1000 + AreaHoverRingDecision.AskAgain + 1));
        Assert.AreEqual((555, 555), ring.Arts, "the combat mode counts at once");
        Assert.IsTrue(Decide(Other, true, 1300));
        asked = 0;
        Assert.IsTrue(Decide(One, true, 1310, type: 9));
        Assert.AreEqual(((0, 467), AreaHoverRingRules.White, 0), (ring.Arts, ring.Colour, asked), "a thing is white and stands to nobody");
        ring.Clear();
        Assert.IsTrue(Decide(One, true, 1320, type: 9), "after nothing was marked it is new again");
    }

    [TestMethod]
    public void UnderThePointerTheRingIsDecidedOnceAsTheOriginalsSetterDoes()
    {
        var table = AreaHoverRingRules.ParseColours(Mes(Table), out _)!;
        var (ring, reaction) = (new AreaHoverRingDecision(), 50);
        bool Decide(bool combat, long now, bool pad) => ring.Decide(One, 16, pad, combat, now, () => reaction, table);
        Assert.IsTrue(Decide(false, 0, false));
        reaction = -10;
        Assert.IsFalse(Decide(true, 100_000, false));
        Assert.AreEqual(((467, 468), table[3]), (ring.Arts, ring.Colour), "neither the combat mode nor the reaction changes it under a resting pointer");
        Assert.IsTrue(Decide(true, 100_001, true), "the pad takes over");
        Assert.AreEqual(((555, 555), table[6]), (ring.Arts, ring.Colour));
    }

    [TestMethod]
    public void TheColourTableReadsSevenRowsOfThreeNumbersAndRefusesAnythingElse()
    {
        var table = AreaHoverRingRules.ParseColours(Mes("{0}{ 300, -4, 7 }\n{1}{0,255,0}\n{2}{0, 0, 255}\n{3}{10, 20, 30}\n{4}{40, 50, 60}\n{5}{70, 80, 90}\n{6}{100, 110, 120}\n"), out _);
        Assert.AreEqual(((byte)255, (byte)0, (byte)7), table![0], "held to a byte");
        Assert.AreEqual(7, table.Count);
        Assert.IsNull(AreaHoverRingRules.ParseColours(Mes("{0}{1, 2, 3}\n{1}{1, 2, 3}\n"), out var missing));
        StringAssert.Contains(missing, "no row 2");
        Assert.IsNull(AreaHoverRingRules.ParseColours(Mes(Table.Replace("{10, 20, 30}", "{10, 20}")), out var short3));
        StringAssert.Contains(short3, "row 3");
        Assert.IsNull(AreaHoverRingRules.ParseColours(Mes(Table.Replace("{10, 20, 30}", "{10, x, 30}")), out var text));
        StringAssert.Contains(text, "row 3");
    }

    [TestMethod]
    public void TheRingIsPlacedAtTheBodysAnchorByTheFramesDeltaAndCentre()
    {
        // The body's anchor: its destination plus its hotspot (the tile's centre and the object's offsets).
        var body = Body(100, 200, (18, 52));
        var frame = Frame(467, 0, 80, 40, 40, 20);
        var command = AreaHoverRingRules.Command(body, frame)!;
        Assert.AreEqual(new TerrainRect(100 + 18 - 40, 200 + 52 - 20, 80, 40), command.Destination);
        Assert.AreEqual(new TerrainRect(0, 0, 80, 40), command.Source);
        Assert.IsTrue(command.Additive && command.Unlit && command.Alpha == 255 && !command.Multiply && command.WadeRows == 0);
        Assert.IsNull(command.Identity, "a ring is no object: it is neither picked nor hidden with a body");
        Assert.AreEqual(AreaHoverRingRules.InterfaceArtClass, command.ArtClass);
        Assert.AreEqual((frame.Visual.Key, frame.Key), (command.Visual, command.Frame));
        // The frame's delta is added, its centre taken away (0x443880: x = anchor + deltaX - centreX).
        var shifted = AreaHoverRingRules.Command(body, Frame(467, 1, 80, 40, 40, 20, deltaX: 3, deltaY: -2))!;
        Assert.AreEqual(new TerrainRect(100 + 18 - 40 + 3, 200 + 52 - 20 - 2, 80, 40), shifted.Destination);
    }

    [TestMethod]
    public void AWadingBodysRingIsFifteenPixelsLowerAndABodyWithoutAHotspotHasNone()
    {
        var frame = Frame(468, 0, 80, 40, 40, 20);
        var dry = AreaHoverRingRules.Command(Body(100, 200, (18, 52)), frame)!;
        var wading = AreaHoverRingRules.Command(AreaBodyStyleRules.Sink(Body(100, 200, (18, 52)), true), frame)!;
        Assert.AreEqual(dry.Destination.X, wading.Destination.X);
        Assert.AreEqual(dry.Destination.Y + 15, wading.Destination.Y);
        Assert.IsNull(AreaHoverRingRules.Command(Body(100, 200, null), frame));
    }

    [TestMethod]
    public void TheRingFollowsTheBodyWhenItMoves()
    {
        var frame = Frame(467, 0, 80, 40, 40, 20);
        var a = AreaHoverRingRules.Command(Body(100, 200, (18, 52)), frame)!;
        var b = AreaHoverRingRules.Command(Body(140, 220, (18, 52)), frame)!;
        Assert.AreEqual((40, 20), (b.Destination.X - a.Destination.X, b.Destination.Y - a.Destination.Y));
    }

    [TestMethod]
    public void EachRingStepsToTheNextFrameEveryThousandOverRateMillisecondsAndWraps()
    {
        var clock = new AreaHoverRingClock();
        clock.Start(5000);
        // 10 frames per second: 100 ms; 4 frames.
        Assert.AreEqual((0, 0), clock.Step(5000, 10, 4, 10, 4));
        Assert.AreEqual((0, 0), clock.Step(5099, 10, 4, 10, 4), "not due yet");
        Assert.AreEqual((1, 1), clock.Step(5100, 10, 4, 10, 4), "due at exactly the interval");
        Assert.AreEqual((1, 1), clock.Step(5150, 10, 4, 10, 4));
        Assert.AreEqual((2, 2), clock.Step(5200, 10, 4, 10, 4));
        Assert.AreEqual((3, 3), clock.Step(5300, 10, 4, 10, 4));
        Assert.AreEqual((0, 0), clock.Step(5400, 10, 4, 10, 4), "wraps to frame 0");
        // A late frame steps once and restamps (no catch-up).
        Assert.AreEqual((1, 1), clock.Step(5900, 10, 4, 10, 4));
        Assert.AreEqual((1, 1), clock.Step(5950, 10, 4, 10, 4));
    }

    [TestMethod]
    public void TheTwoRingsKeepTheirOwnRateAndAStartRestartsBoth()
    {
        var clock = new AreaHoverRingClock();
        clock.Start(0);
        Assert.AreEqual((1, 0), clock.Step(100, 10, 3, 5, 3), "10 fps is due at 100 ms, 5 fps at 200 ms");
        Assert.AreEqual((2, 1), clock.Step(200, 10, 3, 5, 3));
        clock.Start(1000);
        Assert.AreEqual((0, 0), clock.Step(1000, 10, 3, 5, 3), "a new hover starts at frame 0");
        Assert.AreEqual((0, 0), clock.Step(5000, 0, 3, -1, 3), "a rate of 0 or less never steps");
        Assert.AreEqual((0, 0), clock.Step(6000, 10, 0, 10, 0), "an art without frames draws frame 0");
        Assert.AreEqual((0, 0), clock.Step(6200, 10, 1, 10, 1), "a one-frame art stays on its frame");
    }

    [TestMethod]
    public void TheRingArtsAndTheColourTableAreReadFromTheGameFolder()
    {
        var root = Directory.CreateTempSubdirectory("arc-ui-1117-");
        try
        {
            File.WriteAllBytes(Path.Combine(root.FullName, "tig.dat"), AreaOwnerFixture.Dat(
                ("art\\interface\\hoverover.art", AreaOwnerFixture.Art(60, 30, 30, 15, true)),
                ("art\\interface\\hoverunder.art", AreaOwnerFixture.Art(80, 40, 40, 20, true)),
                ("art\\interface\\interface.mes", Encoding.ASCII.GetBytes("{467}{hoverunder.art}\n{468}{hoverover.art}\n{555}{missing.art}\n")),
                ("rules\\reaction_colors.mes", Encoding.ASCII.GetBytes(Table))));
            Directory.CreateDirectory(Path.Combine(root.FullName, "modules"));
            File.WriteAllBytes(Path.Combine(root.FullName, "modules", "Syn.dat"), AreaOwnerFixture.Dat());
            var opened = ContentStack.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!);
            Assert.AreEqual(ContentStackStatus.Ready, opened.Status, opened.Detail);
            using var stack = opened.Stack!;
            var content = AreaHoverRingContent.Load(stack);
            Assert.IsNotNull(content.Colours, content.Detail);
            Assert.AreEqual(((byte)255, (byte)0, (byte)0), content.Colours![0]);
            var under = content.Art(467)!;
            Assert.AreEqual(1, under.Frames.Count);
            Assert.AreEqual((80, 40, 40, 20), (under.Frames[0].Width, under.Frames[0].Height, under.Frames[0].Visual.HotX, under.Frames[0].Visual.HotY));
            // The fixture's ART header carries offsets 777 and -999, which a ring takes as the frame's delta.
            Assert.AreEqual((777, -999), (under.Frames[0].DeltaX, under.Frames[0].DeltaY));
            Assert.AreEqual(5u, under.Frames[0].Visual.RawArt >> 28, "interface art class");
            Assert.AreEqual(60, content.Art(468)!.Frames[0].Width);
            Assert.IsNull(content.Art(555), "a named file the folder lacks draws no ring");
            Assert.AreEqual(AreaHoverRingArtStatus.MissingFile, content.Arts[555].Status);
            StringAssert.Contains(content.Detail, "arts 2/3 read");
            Assert.AreNotEqual(under.Frames[0].Key, content.Art(468)!.Frames[0].Key);
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    public void AFolderWithoutTheColourTableOrTheIndexReadsNoColoursAndNoArts()
    {
        var root = Directory.CreateTempSubdirectory("arc-ui-1117-");
        try
        {
            File.WriteAllBytes(Path.Combine(root.FullName, "tig.dat"), AreaOwnerFixture.Dat());
            Directory.CreateDirectory(Path.Combine(root.FullName, "modules"));
            File.WriteAllBytes(Path.Combine(root.FullName, "modules", "Syn.dat"), AreaOwnerFixture.Dat());
            var opened = ContentStack.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!);
            using var stack = opened.Stack!;
            var content = AreaHoverRingContent.Load(stack);
            Assert.IsNull(content.Colours);
            Assert.IsTrue(content.Arts.Values.All(load => load.Art is null && load.Status == AreaHoverRingArtStatus.Unnamed));
            Assert.AreEqual(AreaHoverRingRules.White, AreaHoverRingRules.Colour(16, 90, content.Colours));
        }
        finally { root.Delete(true); }
    }
}
