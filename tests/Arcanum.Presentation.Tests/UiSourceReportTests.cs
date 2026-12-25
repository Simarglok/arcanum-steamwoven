using Arcanum.Presentation;
using Arcanum.Presentation.Steamwoven;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>ARC-UI-4215: the source overlay's rules over a synthetic kit: the four sources, a window's background with its reason, the merge of a cell grid and the summary's counts.</summary>
[TestClass]
public sealed class UiSourceReportTests
{
    private static readonly SteamwovenHudPlan Plan = SteamwovenHud.Plan(3840, 2160, SteamwovenLayoutOptions.ColumnFitted)!;

    private static SteamwovenKitSet Set(params SteamwovenKitPart[] parts) => SteamwovenKitSet.FromParts(SteamwovenStep.One, "/kit/x1", parts);

    private static SteamwovenKitPart[] Pieces(SteamwovenKitWindow window) =>
        [.. SteamwovenKitTable.Windows[window].Pieces.Select(piece => new SteamwovenKitPart(piece.Part, piece.MasterWidth, SteamwovenKitTable.ZoneMasterHeight))];

    [TestMethod]
    public void EachOfTheFourSourcesIsClassified()
    {
        var (id, units) = SteamwovenKitTable.FixtureUnits.First();
        var held = Set(new SteamwovenKitPart(id, SteamwovenKitTable.MasterOf(units.Width), SteamwovenKitTable.MasterOf(units.Height)));
        // A part with a master in the set is the kit's; the same element with none is drawn by its stand-in.
        Assert.IsNotNull(SteamwovenKitComposer.Fixture(held, id));
        Assert.AreEqual(UiElementSource.Kit, UiSourceReport.Source(id, null, false));
        Assert.IsNull(SteamwovenKitComposer.Fixture(Set(), id));
        Assert.AreEqual(UiElementSource.StandIn, UiSourceReport.Source(null, id, false));
        // An art the pack draws, and one only the Legacy frame exists for.
        Assert.AreEqual(UiElementSource.Pack, UiSourceReport.Source(null, null, true));
        Assert.AreEqual(UiElementSource.Legacy, UiSourceReport.Source(null, null, false));
    }

    [TestMethod]
    public void AWindowWithItsBackgroundShownSaysSo()
    {
        var status = UiSourceReport.Window(Plan, Set(Pieces(SteamwovenKitWindow.Inventory)), SteamwovenKitWindow.Inventory, shown: true);
        Assert.AreEqual(true, status.KitBackground);
        Assert.AreEqual("Inventory window", status.Name);
    }

    [TestMethod]
    public void AWindowWithoutItsBackgroundNamesThePieceAndWhy()
    {
        var pieces = Pieces(SteamwovenKitWindow.Inventory);
        var missing = UiSourceReport.Window(Plan, Set(pieces[1]), SteamwovenKitWindow.Inventory, shown: false);
        Assert.AreEqual(false, missing.KitBackground);
        Assert.AreEqual($"{pieces[0].Id}: missing piece", missing.Reason);
        var wrong = UiSourceReport.Window(Plan, Set(pieces[0] with { Width = 6 }, pieces[1]), SteamwovenKitWindow.Inventory, shown: false);
        Assert.AreEqual($"{pieces[0].Id}: wrong size", wrong.Reason);
        Assert.AreEqual("no kit set at this step", UiSourceReport.Window(Plan, null, SteamwovenKitWindow.Inventory, shown: false).Reason);
    }

    [TestMethod]
    public void TheCharacterWindowNamesTheFixturesItNeeds()
    {
        var status = UiSourceReport.Window(Plan, Set(Pieces(SteamwovenKitWindow.Character)), SteamwovenKitWindow.Character, shown: false);
        Assert.AreEqual(false, status.KitBackground);
        StringAssert.Contains(status.Reason, SteamwovenKitTable.PartsOf(SteamwovenKitWindow.Character)[0] + ": missing piece");
        StringAssert.Contains(status.Reason, "more");
    }

    [TestMethod]
    public void TheReadingWindowNamesThePaperItNeeds()
    {
        var pieces = Pieces(SteamwovenKitWindow.Reading);
        Assert.AreEqual("sheet.notebackground: missing piece", UiSourceReport.Window(Plan, Set(pieces), SteamwovenKitWindow.Reading, shown: false, sheet: 489).Reason);
        var skips = new SteamwovenKitSkips(_ => { });
        skips.Report("sheet.notebackground", SteamwovenStep.One, "the file is not 2406 x 1440");
        var held = Set([.. pieces, new SteamwovenKitPart("sheet.notebackground", 2406, 1440)]);
        Assert.AreEqual("sheet.notebackground: the file is not 2406 x 1440", UiSourceReport.Window(Plan, held, SteamwovenKitWindow.Reading, shown: false, skips.ReasonOf, 489).Reason);
    }

    [TestMethod]
    public void APieceThatDidNotLoadGivesTheRuntimesSkipReason()
    {
        var pieces = Pieces(SteamwovenKitWindow.WorldMap);
        var skips = new SteamwovenKitSkips(_ => { });
        skips.Report(pieces[0].Id, SteamwovenStep.One, "the file is not 2880 x 1440");
        var status = UiSourceReport.Window(Plan, Set(pieces), SteamwovenKitWindow.WorldMap, shown: false, skips.ReasonOf);
        Assert.AreEqual($"{pieces[0].Id}: the file is not 2880 x 1440", status.Reason);
        // A skip at another step is not the cause at this one.
        Assert.IsNull(skips.ReasonOf(pieces[0].Id, SteamwovenStep.Half));
    }

    [TestMethod]
    public void APartTheManifestReadLeftOutIsNamedSo()
    {
        var root = Path.Combine(Path.GetTempPath(), "arc-4215-" + Guid.NewGuid().ToString("N"));
        try
        {
            var directory = Path.Combine(root, "x1");
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "manifest.json"),
                """{"schema":1,"ratio":[1,1],"parts":[{"id":"backdrop.mapmain","size":[6,6],"master":{"size":[2880,1440]}}]}""");
            var set = SteamwovenKitSet.Read(root, SteamwovenStep.One, out _)!;
            var status = UiSourceReport.Window(Plan, set, SteamwovenKitWindow.WorldMap, shown: false);
            Assert.AreEqual("backdrop.mapmain: left out of the set (wrong size or no file)", status.Reason);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [TestMethod]
    public void AStripWithoutItsPartsNamesThem()
    {
        var status = UiSourceReport.Strip(Plan, Set(), AreaBarStrip.Top, shown: false);
        Assert.AreEqual("HUD top strip", status.Name);
        StringAssert.Contains(status.Reason, "board.inttop: missing piece");
    }

    [TestMethod]
    public void TouchingGridCellsMergeAndExactRepeatsCountOnce()
    {
        static UiSourceElement Cell(float x, float y) => new(UiElementSource.Kit, "grid.inventory_cells", "Inventory window", x, y, 32, 32);
        var button = new UiSourceElement(UiElementSource.Pack, "art 342", "Inventory window", 200, 200, 40, 20);
        var merged = UiSourceReport.Merge([Cell(0, 0), Cell(32, 0), Cell(0, 32), Cell(32, 32), button, button, button with { X = 240 }]);
        Assert.AreEqual(3, merged.Count);
        Assert.IsTrue(merged.Contains(Cell(0, 0) with { Width = 64, Height = 64 }));
    }

    [TestMethod]
    public void TheSummaryCountsEachWindowsElementsBySource()
    {
        static UiSourceElement Of(UiElementSource source, string window, int x) => new(source, "e", window, x, 0, 1, 1);
        var lines = UiSourceReport.Summary(
            [new("HUD top strip", true), new("Inventory window", false, "backdrop.pdoll: missing piece"), new("Conversation", null)],
            [Of(UiElementSource.Kit, "HUD", 1), Of(UiElementSource.Pack, "Inventory window", 2), Of(UiElementSource.Pack, "Inventory window", 3), Of(UiElementSource.StandIn, "Inventory window", 4), Of(UiElementSource.Legacy, "Conversation", 5)]);
        CollectionAssert.AreEqual(new[]
        {
            "HUD top strip: kit background: yes",
            "Inventory window: kit background: NO (backdrop.pdoll: missing piece) | kit 0, stand-in 1, pack 2, Legacy 0",
            "Conversation: no kit background defined | kit 0, stand-in 0, pack 0, Legacy 1",
            "HUD: kit 1, stand-in 0, pack 0, Legacy 0",
        }, lines.ToArray());
    }

    [TestMethod]
    public void AFrameIsLabelledWithTheArtsNumberTheLoaderGaveIt()
    {
        var frame = UiSourceArtNames.Note(new AreaInterfaceFrame(2, 2, new byte[16]), UiSourceArtNames.ArtLabel(221, "inv.art", 0));
        Assert.AreEqual("art 221", UiSourceArtNames.Of(frame));
        Assert.AreEqual("art 29 #2", UiSourceArtNames.ArtLabel(29, "x.art", 2));
        Assert.AreEqual("x.art", UiSourceArtNames.ArtLabel(0, "x.art", 0));
        Assert.AreEqual("frame 3x4", UiSourceArtNames.Of(new AreaInterfaceFrame(3, 4, new byte[48])));
    }
}
