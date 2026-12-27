using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

[TestClass]
public sealed class IconSeatsTests
{
    /// <summary>The recent-action icons stand in the middle of the places the board has for them (its openings are 248..364 and 410..526 across and 383.57..498.11 down of 2880 x 570 master px) at every window size.</summary>
    [TestMethod]
    [DataRow(2560, 1440)]
    [DataRow(1920, 1080)]
    [DataRow(1024, 768)]
    public void ARecentActionsIconStandsInTheMiddleOfTheBoardsPlace(int width, int height)
    {
        var strip = SteamwovenFullScreen.Plan(width, height)!.Layout.Column.BottomStrip;
        var unit = strip.Width / 800.0;
        foreach (var (index, middle) in new[] { (0, 306.0), (1, 468.0) })
        {
            var (x, y) = IconSeats.Recent(index, strip);
            Assert.AreEqual(strip.X + middle / 2880 * strip.Width, x, 0.05 * unit);
            Assert.AreEqual(strip.Y + 440.84 / 570 * strip.Height, y, 0.05 * unit);
        }
    }
}
