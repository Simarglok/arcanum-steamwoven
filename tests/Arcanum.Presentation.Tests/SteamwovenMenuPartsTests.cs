using Arcanum.Presentation;
using Arcanum.Presentation.Steamwoven;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>What the save, pre-made character and new character screens lay on their kit background (<see cref="SteamwovenMenuParts"/>). Synthetic sets only.</summary>
[TestClass]
public sealed class SteamwovenMenuPartsTests
{
    private static readonly SteamwovenKitScreen[] Screens = [SteamwovenKitScreen.SaveLoad, SteamwovenKitScreen.PremadeBrowser, SteamwovenKitScreen.NewCharacter];

    private static SteamwovenKitSet Set(SteamwovenKitScreen screen, string? without = null) => SteamwovenKitSet.FromParts(SteamwovenStep.One, "/kit/x1",
        [.. SteamwovenMenuParts.Required(screen).Where(part => part.Part != without).Select(part => new SteamwovenKitPart(part.Part, part.MasterWidth, part.MasterHeight))]);

    [TestMethod]
    public void AScreenNeedsEveryPartThatStandsOnItsBackground()
    {
        foreach (var screen in Screens)
        {
            Assert.IsNull(SteamwovenMenuParts.Missing(Set(screen), screen));
            foreach (var part in SteamwovenMenuParts.Required(screen)) Assert.AreEqual(part.Part, SteamwovenMenuParts.Missing(Set(screen, part.Part), screen));
        }
        Assert.AreEqual(0, SteamwovenMenuParts.Required(SteamwovenKitScreen.CharacterEditor).Count);
        Assert.AreEqual(0, SteamwovenMenuParts.Required(SteamwovenKitScreen.OpeningShop).Count);
    }

    [TestMethod]
    public void EveryPartAButtonIsDrawnWithIsAskedForBeforeTheScreenIsTheKits()
    {
        var delete = AreaSaveListArtLayout.Button(AreaSaveListArtButton.Delete);
        Covers(SteamwovenKitScreen.SaveLoad, [(delete.Art, delete.X, delete.Y)]);
        Covers(SteamwovenKitScreen.PremadeBrowser, Enum.GetValues<AreaPremadeBrowserButton>().Select(AreaPremadeBrowserArtLayout.Button));
        Covers(SteamwovenKitScreen.NewCharacter, Enum.GetValues<AreaNewCharacterArtButton>().Select(AreaNewCharacterArtLayout.Button));

        static void Covers(SteamwovenKitScreen screen, IEnumerable<(int Art, int X, int Y)> buttons)
        {
            var asked = SteamwovenMenuParts.Required(screen).Select(part => part.Part).ToHashSet();
            var socketed = 0;
            foreach (var (art, x, y) in buttons)
                for (var frame = 0; frame < 3; frame++)
                {
                    var parts = SteamwovenMenuParts.Button(art, x, y, frame);
                    // The strip's two buttons stand on the bottom strip, not on the body.
                    if (y > SteamwovenKitTable.TwoStripBodyBottomUnits) { Assert.AreEqual(0, parts.Count); continue; }
                    Assert.IsTrue(parts.Count >= 2 && parts.All(part => asked.Contains(part.Part)), $"art {art} frame {frame}");
                    if (frame == 0) socketed++;
                }
            Assert.AreEqual(screen switch { SteamwovenKitScreen.SaveLoad => 1, SteamwovenKitScreen.PremadeBrowser => 2, _ => 8 }, socketed);
        }
    }

    [TestMethod]
    public void ARingAndItsDomeShareTheOriginalsMiddle()
    {
        // The middles of the original's rings in units of the 800 x 400 body.
        (int Art, int X, int Y, double AtX, double AtY)[] places =
        [
            (32, 115, 396, 131.61, 372.10), (283, 43, 118, 57.27, 91.06), (284, 244, 118, 259.27, 91.06), (757, 42, 281, 52.42, 250.20), (757, 42, 331, 52.42, 300.20), (757, 42, 381, 52.42, 351.21),
            (758, 255, 282, 266.44, 251.22), (758, 255, 332, 266.44, 301.22), (758, 255, 382, 266.44, 351.22),
        ];
        Assert.AreEqual(places.Length, SteamwovenMenuParts.Sockets.Count);
        foreach (var (art, x, y, atX, atY) in places)
        {
            var parts = SteamwovenMenuParts.Button(art, x, y, 1);
            Assert.AreEqual(atX, parts[0].X + parts[0].Width / 2, 1e-6);
            Assert.AreEqual(atY + 41, parts[0].Y + parts[0].Height / 2, 1e-6);
            var (cx, cy) = SteamwovenMenuParts.Domes.TryGetValue(art, out var dome) ? (dome.Cx, dome.Cy) : (11.5, 11.5);
            foreach (var layer in parts.Skip(1))
            {
                Assert.AreEqual(atX, layer.X + cx, 1e-6);
                Assert.AreEqual(atY + 41, layer.Y + cy, 1e-6);
            }
        }
        var delete = SteamwovenMenuParts.Button(32, 115, 396, 0)[1];
        Assert.AreEqual((114.21, 395.40), (Math.Round(delete.X, 2), Math.Round(delete.Y, 2)));
    }

    [TestMethod]
    public void AButtonShowsTheLookOfItsFrame()
    {
        string[] Names(int art, int x, int y, int frame) => [.. SteamwovenMenuParts.Button(art, x, y, frame).Select(part => part.Part)];
        CollectionAssert.AreEqual(new[] { "hardware.delete_ring", "plate.cncl_big", "glyph.cncl_big" }, Names(32, 115, 396, 0));
        CollectionAssert.AreEqual(new[] { "hardware.portrait_ring", "plate.big_grn_l", "glyph.big_grn_l", "plate.big_grn_l_pressed" }, Names(283, 43, 118, 1));
        CollectionAssert.AreEqual(new[] { "hardware.portrait_ring", "plate.big_grn_r", "glyph.big_grn_r", "plate.big_grn_r_hover" }, Names(284, 244, 118, 2));
        CollectionAssert.AreEqual(new[] { "hardware.bar_ring", "plate.mpcycleleftbutton_pressed" }, Names(757, 42, 281, 1));
        Assert.AreEqual(0, Names(757, 155, 55, 0).Length, "the follower barter's cycle button has its own socket");
    }

    [TestMethod]
    public void ThePreviewsFrameAndTheInfoButtonKeepTheirArtsRectangles()
    {
        Assert.AreEqual(new SteamwovenMenuPart("hardware.saveshotcover", 281, 96, 468, 300), SteamwovenMenuParts.Cover);
        Assert.AreEqual(new SteamwovenMenuPart("hardware.texttoggle", 499, 82, 33, 33), SteamwovenMenuParts.Toggle(0));
        Assert.AreEqual(new SteamwovenMenuPart("hardware.texttoggle_down", 499, 82, 33, 33), SteamwovenMenuParts.Toggle(1));
        Assert.AreEqual(128.39, SteamwovenMenuParts.Lens.X + SteamwovenMenuParts.Lens.Width / 2, 1e-6);
        Assert.AreEqual(41 + 53.45, SteamwovenMenuParts.Lens.Y + SteamwovenMenuParts.Lens.Height / 2, 1e-6);
        Assert.IsTrue(SteamwovenKitTable.IsWindowHardware(SteamwovenMenuParts.PreviewCover), "the frame is let go with its window");
    }

    [TestMethod]
    public void APartFollowsTheBodyAsItIsDrawn()
    {
        var body = new SteamwovenKitDraw("backdrop.saveloadbackground", new PixelRect(171, 70, 1025, 512), new PixelRect(171, 70, 1025, 512), false);
        var place = SteamwovenKitSeat.OnBody([body], new SteamwovenMenuPart("x", 400, 41 + 200, 80, 40))!.Value;
        Assert.AreEqual((171 + 512.5, 70 + 256.0, 102.5, 51.2), (place.X, place.Y, place.Width, Math.Round(place.Height, 6)));
        Assert.IsNull(SteamwovenKitSeat.OnBody([body, body], SteamwovenMenuParts.Cover), "a body in pieces holds no such part");
    }

    [TestMethod]
    public void TheQuantityPanesArrowCastsNoShadow() => Assert.IsTrue(AreaKitRoundParts.Of(299)!.Value.Shadowless);
}
