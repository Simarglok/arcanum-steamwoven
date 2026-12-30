using Arcanum.Presentation.Hud;

namespace Arcanum.Presentation.Tests;

/// <summary>The kit's parts of the panes over the bottom strip's message window. (ARC-UI-5803, ARC-UI-5939)</summary>
[TestClass]
public class StripPanePartsTests
{
    [TestMethod]
    public void The_seven_panes_of_the_message_window_have_a_panel_and_cast_no_shared_shadow()
    {
        CollectionAssert.AreEquivalent(new[] { 8, 200, 274, 291, 298, 354, 564 }, AreaKitPanels.Panes.Keys.ToArray());
        Assert.IsFalse(AreaKitPanels.Panes.Keys.Any(AreaKitPanels.Table.ContainsKey), "the pop-up table casts the shared shadow, so a pane has no row there");
        foreach (var (art, pane) in AreaKitPanels.Panes)
        {
            var parts = StripPaneParts.Required(art);
            Assert.AreEqual((pane.Part, pane.MasterWidth, pane.MasterHeight), (parts[0].Part, parts[0].MasterWidth, parts[0].MasterHeight));
            Assert.AreEqual(parts.Count, parts.Select(part => part.Part).Distinct().Count());
            Assert.AreEqual(art is 200 or 298, parts.Any(part => part.Part == StripPaneParts.Ring), $"pane {art}");
        }
        Assert.AreEqual(0, StripPaneParts.Required(999).Count);
        Assert.IsFalse(StripPaneParts.Required(200).Any(part => part.Part.StartsWith("plate.mmb_", StringComparison.Ordinal) && part.Part.EndsWith("_hover", StringComparison.Ordinal)), "a marker's art has no hovered frame, so the kit has no such part");
    }

    // The buttons at their places in the panes: the middles of the original's rings (101.65, 74.2; 216.65, 75.2; 331.65, 75.2) are the button's corner plus 16.65, 17.20.
    [TestMethod]
    [DataRow(203, 85, 57)]
    [DataRow(201, 200, 58)]
    [DataRow(202, 315, 58)]
    [DataRow(33, 85, 57)]
    [DataRow(32, 200, 58)]
    public void A_round_button_of_a_pane_is_one_whole_ring_with_its_face_at_the_original_s_place_in_every_state(int art, int x, int y)
    {
        foreach (var frame in new[] { 0, 1, 2 })
        {
            var parts = StripPaneParts.Button(art, x, y, frame);
            var ring = parts.Single(part => part.Part == StripPaneParts.Ring);
            Assert.AreEqual(ring, parts[0], "the ring is under the dome");
            Assert.AreEqual(x + 16.65, ring.X + ring.Width / 2, 0.001);
            Assert.AreEqual(y + 17.20, ring.Y + ring.Height / 2, 0.001);
            // The face covers its art's own rectangle, so its sign stands where the original paints it; the dome is black at its edge, where it meets the ring.
            foreach (var layer in parts.Skip(1)) Assert.AreEqual((x + 0.0, y + 0.0, 38.0, 37.0), (Math.Round(layer.X, 6), Math.Round(layer.Y, 6), layer.Width, layer.Height), $"{layer.Part} of frame {frame}");
        }
    }

    [TestMethod]
    public void A_college_s_button_covers_its_socket_middle_on_middle_in_every_state()
    {
        var required = StripPaneParts.Required(SpellPaneRules.BackgroundArt).ToDictionary(part => part.Part);
        Assert.AreEqual(1 + 3 * SpellPaneRules.Colleges, required.Count);
        for (var college = 0; college < SpellPaneRules.Colleges; college++)
        {
            var art = SpellPaneRules.CollegeButtonArt(college)!.Value;
            var circle = AreaKitRoundParts.Of(art)!.Value;
            var faces = new HashSet<string>();
            foreach (var frame in new[] { 0, 1, 2 })
            {
                var face = StripPaneParts.Button(art, SpellPaneRules.CollegeButtonX[college], SpellPaneRules.CollegeButtonY, frame).Single();
                faces.Add(face.Part);
                Assert.IsTrue(required[face.Part] is { MasterWidth: 84, MasterHeight: 84 });
                // The sockets of the panel are the circles `domes` of tools/steamwoven_ui/strips/strip_panes.py: 17.6 + 24.87 n, 17.9, their ring 12 units out.
                Assert.AreEqual(17.6 + 24.87 * college, face.X + circle.Cx - SpellPaneRules.BackgroundX, 1e-4);
                Assert.AreEqual(17.9, face.Y + circle.Cy - SpellPaneRules.BackgroundY, 1e-4);
                Assert.AreEqual((24.0, 24.0), (face.Width, face.Height));
            }
            Assert.AreEqual(3, faces.Count, $"college {college} has a face of its own in every state");
            Assert.IsTrue(Math.Abs(circle.CutRadius - 12f) < .35f, "the button's ring lies on the socket's");
            var (x, y) = StripPaneParts.CollegeSocket(college);
            Assert.IsTrue(Math.Abs(x - circle.Cx) < 1 && Math.Abs(y - circle.Cy) < 1.3, $"college {college} moves less than the pointer area's edge: {x - circle.Cx:F2}, {y - circle.Cy:F2}");
        }
    }
}
