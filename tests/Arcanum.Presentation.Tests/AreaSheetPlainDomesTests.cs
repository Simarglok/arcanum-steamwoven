using Arcanum.Presentation;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>ARC-UI-5500: the plain domes of the read-only sheet's skills page, cut out of the page's art onto the kit sheet's sockets.</summary>
[TestClass]
public sealed class AreaSheetPlainDomesTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Each_absent_button_has_one_dome_whose_centre_is_its_sockets(bool redrawn)
    {
        var domes = AreaSheetPlainDomes.Of(redrawn);
        Assert.AreEqual(2 * AreaCharacterSheetPagesLayout.GroupRows, domes.Count);
        for (var i = 0; i < domes.Count; i++)
        {
            var (row, plus, dome) = (i / 2, i % 2 == 1, domes[i]);
            var socket = AreaSheetPlainDomes.Socket(row, plus);
            // The cut circle's centre, moved with the picture, is the socket's centre.
            Assert.AreEqual(socket.X, dome.X + dome.Cut.Cx - dome.SourceX, 1e-3f);
            Assert.AreEqual(socket.Y, dome.Y + dome.Cut.Cy - dome.SourceY, 1e-3f);
            // The dome stands on the button's art (29 x 30 units) and covers the page master's black disc of 14.4 units.
            var (x, y) = plus ? AreaCharacterSheetPagesLayout.SkillPlus(row) : AreaCharacterSheetPagesLayout.SkillMinus(row);
            Assert.IsTrue(Math.Abs(socket.X - (x + 14.5f)) < 1f && Math.Abs(socket.Y - (y + 15f)) < 1f, $"row {row} plus {plus}: over the button's place");
            Assert.IsTrue(dome.Cut.CutRadius > 14.4f + 1f);
            Assert.IsTrue(dome.Cut.Shadowless && !dome.Cut.Uncut);
        }
    }

    [TestMethod]
    public void The_pieces_lie_inside_the_page_and_hold_the_whole_circle()
    {
        foreach (var redrawn in new[] { false, true })
            foreach (var dome in AreaSheetPlainDomes.Of(redrawn))
            {
                Assert.AreEqual((AreaSheetPlainDomes.PageWidth, AreaSheetPlainDomes.PageHeight), (dome.Cut.Width, dome.Cut.Height));
                Assert.IsTrue(dome.SourceX >= 0 && dome.SourceY >= 0 && dome.SourceX + dome.Size <= AreaSheetPlainDomes.PageWidth && dome.SourceY + dome.Size <= AreaSheetPlainDomes.PageHeight);
                Assert.IsTrue(dome.X >= 0 && dome.X + dome.Size <= AreaSheetPlainDomes.PageWidth);
                Assert.IsTrue(dome.Cut.Cx - dome.Cut.CutRadius > dome.SourceX && dome.Cut.Cx + dome.Cut.CutRadius < dome.SourceX + dome.Size);
                Assert.IsTrue(dome.Cut.Cy - dome.Cut.CutRadius > dome.SourceY && dome.Cut.Cy + dome.Cut.CutRadius < dome.SourceY + dome.Size);
                // The redraw's domes are the original's, less than a unit off.
                Assert.IsTrue(Math.Abs(dome.X - dome.SourceX) < 1f && Math.Abs(dome.Y - dome.SourceY) < 1f);
            }
    }
}
