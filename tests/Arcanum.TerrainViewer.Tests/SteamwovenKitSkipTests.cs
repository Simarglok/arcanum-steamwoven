using Arcanum.Presentation.Steamwoven;
using Arcanum.TerrainViewer.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-DEV-3475 (SWI-RUN-3): the start-up line about the kit and the once-per-part log of the parts the runtime skips. Synthetic sets only.</summary>
[TestClass]
public sealed class SteamwovenKitSkipTests
{
    private static SteamwovenKitSet Set(SteamwovenStep step, List<string> lines, params SteamwovenKitPart[] parts)
    {
        var set = SteamwovenKitSet.FromParts(step, "/kit/" + SteamwovenKitSet.FolderName(step), parts);
        set.Skips = new SteamwovenKitSkips(lines.Add);
        return set;
    }

    [TestMethod]
    public void AMissingPartIsLoggedOnceHoweverOftenAndAtHoweverManyStepsItIsAsked()
    {
        var lines = new List<string>();
        var log = new SteamwovenKitSkips(lines.Add);
        var one = SteamwovenKitSet.FromParts(SteamwovenStep.One, "/kit/x1", []);
        var half = SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", []);
        one.Skips = half.Skips = log;
        var (art, plate) = SteamwovenKitTable.Plates.First();
        for (var frame = 0; frame < 3; frame++)
        {
            Assert.IsNull(SteamwovenKitComposer.Plate(one, art));
            Assert.IsNull(SteamwovenKitComposer.Plate(half, art));
        }
        Assert.AreEqual(1, lines.Count);
        StringAssert.Contains(lines[0], plate);
        StringAssert.Contains(lines[0], "x1 (not in the set)");
    }

    [TestMethod]
    public void EveryMissingPartOfAStripIsLoggedByName()
    {
        var lines = new List<string>();
        var set = Set(SteamwovenStep.One, lines);
        var plan = SteamwovenHud.Plan(3840, 2160, SteamwovenLayoutOptions.ColumnFitted)!;
        var first = SteamwovenKitComposer.Strip(plan, set, AreaBarStrip.Top);
        SteamwovenKitComposer.Strip(plan, set, AreaBarStrip.Top);
        Assert.IsFalse(first.Complete);
        Assert.AreEqual(first.Missing.Distinct().Count(), lines.Count);
        Assert.IsTrue(first.Missing.All(id => lines.Any(line => line.Contains(" " + id + " skipped", StringComparison.Ordinal))));
    }

    [TestMethod]
    public void APartOfTheWrongSizeIsLoggedWithThatReason()
    {
        var lines = new List<string>();
        var (art, plate) = SteamwovenKitTable.Plates.First();
        Assert.IsNull(SteamwovenKitComposer.Plate(Set(SteamwovenStep.One, lines, new SteamwovenKitPart(plate, 6, 6)), art));
        StringAssert.Contains(lines.Single(), "wrong size");
    }

    [TestMethod]
    public void AHoverFaceOfAnotherSizeIsLoggedAndAnAbsentOneIsNot()
    {
        var lines = new List<string>();
        var (art, face) = SteamwovenKitTable.RoundFaces.First();
        var idle = new SteamwovenKitPart(face, 60, 60);
        Assert.IsNotNull(SteamwovenKitComposer.RoundFace(Set(SteamwovenStep.One, lines, idle), art));
        Assert.AreEqual(0, lines.Count);
        Assert.IsNull(SteamwovenKitComposer.RoundFace(Set(SteamwovenStep.One, lines, idle, new SteamwovenKitPart(face + "_hover", 6, 6)), art)!.Hover);
        StringAssert.Contains(lines.Single(), face + "_hover skipped");
    }

    [TestMethod]
    public void TheStartUpLineNamesTheFolderAndThePartCountOfEveryStep()
    {
        var root = Path.Combine(Path.GetTempPath(), "arc-3475-" + Guid.NewGuid().ToString("N"));
        try
        {
            var directory = Path.Combine(root, "x1");
            Directory.CreateDirectory(directory);
            File.WriteAllBytes(Path.Combine(directory, "plate.a.png"), [0]);
            File.WriteAllText(Path.Combine(directory, "manifest.json"),
                """{"schema":1,"ratio":[1,1],"parts":[{"id":"plate.a","master":{"size":[6,6]},"size":[6,6]}]}""");
            var line = SteamwovenKitStartup.Line(root, null, false);
            StringAssert.Contains(line, "folder " + root + "; parts x1 1, x2-3 0 [x2-3: no readable manifest.json");
            StringAssert.Contains(line, "x1-2 0 [");
            StringAssert.Contains(line, "x1-3 0 [");
            Assert.IsFalse(line.Contains('\n'));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [TestMethod]
    public void WithNoFolderTheStartUpLineSaysWhy()
    {
        StringAssert.Contains(SteamwovenKitStartup.Line(null, null, false), "no local/steamwoven-ui/baked");
        StringAssert.Contains(SteamwovenKitStartup.Line(null, "off", false), "ARC_STEAMWOVEN_KIT=off");
        StringAssert.Contains(SteamwovenKitStartup.Line(null, null, true), "automated run");
        StringAssert.Contains(SteamwovenKitStartup.Line(null, null, true), "x1 0, x2-3 0, x1-2 0, x1-3 0");
    }
}
