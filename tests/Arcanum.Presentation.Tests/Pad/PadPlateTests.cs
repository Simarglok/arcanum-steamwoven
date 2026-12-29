using Arcanum.Presentation.Pad;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The place of the plate with a target's name: beside the target, never over it, the hero or a text over a head, and without jumping.</summary>
[TestClass]
public sealed class PadPlateTests
{
    private static readonly PadBox Free = new(96, 54, 1728, 912), Target = new(930, 460, 60, 130);
    private const double Wide = 380, High = 130;

    private static bool Meet(PadBox a, PadBox b) => a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom;
    private static bool Inside(PadBox box) => box.X >= Free.X && box.Y >= Free.Y && box.Right <= Free.Right && box.Bottom <= Free.Bottom;

    [TestMethod]
    public void It_stands_over_the_target_and_steps_aside_for_the_hero_and_a_speech()
    {
        var plate = new PadPlate();
        var above = plate.Place(Wide, High, Target, [new(600, 700, 60, 130)], Free);
        Assert.AreEqual((PadPlateSide.Above, Target.CentreX, Target.Y - PadPlate.Gap), (plate.Side!.Value, above.CentreX, above.Bottom));

        plate.Forget();
        PadBox hero = new(930, 400, 60, 130);
        var over = plate.Place(Wide, High, Target, [hero], Free);
        Assert.AreEqual((PadPlateSide.Over, hero.Y - PadPlate.Gap), (plate.Side!.Value, over.Bottom), "over the hero who stands behind the target");

        plate.Forget();
        var below = plate.Place(Wide, High, Target with { Y = 80 }, [], Free);
        Assert.AreEqual((PadPlateSide.Below, 80 + 130 + PadPlate.Gap), (plate.Side!.Value, below.Y), "no room over it");
    }

    // The hero stands on the thing he looks at, and a corner that is kept free lies far above both.
    [TestMethod]
    public void It_climbs_only_over_what_stands_in_its_way()
    {
        var plate = new PadPlate();
        PadBox thing = new(790, 510, 26, 36), hero = new(774, 388, 44, 166), corner = new(96, 54, 470, 150);
        var box = plate.Place(498, 48, thing, [hero, corner], Free);
        Assert.AreEqual((PadPlateSide.Over, hero.Y - PadPlate.Gap), (plate.Side!.Value, box.Bottom));

        plate.Forget();
        PadBox speech = new(700, 300, 200, 60);
        box = plate.Place(498, 48, thing, [speech, hero, corner], Free);
        Assert.AreEqual((PadPlateSide.Over, speech.Y - PadPlate.Gap), (plate.Side!.Value, box.Bottom), "over the words above the hero too");
    }

    [TestMethod]
    public void At_the_edges_it_stays_on_the_screen()
    {
        foreach (var x in new[] { 0.0, 96, 1000, 1800, 1880 })
            foreach (var y in new[] { 0.0, 54, 300, 700, 900 })
            {
                PadBox target = new(x, y, 60, 130);
                var box = new PadPlate().Place(Wide, High, target, [], Free);
                Assert.IsTrue(Inside(box) && !Meet(box, target), $"{x},{y}: {box}");
            }
        var large = new PadPlate();
        Assert.IsTrue(Inside(large.Place(Wide, High, new(0, 0, 1920, 1080), [], Free)), "a target as large as the view still has its name");
        Assert.IsNull(large.Side);
    }

    // The hero walks three times around the target, close and farther off, in small steps.
    [TestMethod]
    [DataRow(90d)]
    [DataRow(160d)]
    [DataRow(260d)]
    public void It_covers_nothing_and_does_not_jump_while_the_hero_walks_around(double radius)
    {
        var plate = new PadPlate();
        var sides = new List<PadPlateSide>();
        const int around = 720;
        for (var i = 0; i < 3 * around; i++)
        {
            var angle = 2 * Math.PI * i / around;
            PadBox hero = new(Target.CentreX - 30 + radius * Math.Cos(angle), Target.CentreY - 65 + radius / 2 * Math.Sin(angle), 60, 130);
            var box = plate.Place(Wide, High, Target, [hero], Free);
            Assert.IsNotNull(plate.Side, $"step {i}: a free side is found");
            Assert.IsTrue(Inside(box) && !Meet(box, Target) && !Meet(box, hero), $"step {i} {plate.Side}: {box} hero {hero}");
            if (sides.Count == 0 || sides[^1] != plate.Side) sides.Add(plate.Side!.Value);
        }
        Assert.IsTrue(sides.Count <= 1 + 3 * 2, "at most two changes in one round: " + string.Join(",", sides));
        Assert.IsFalse(sides.Contains(PadPlateSide.Left) || sides.Contains(PadPlateSide.Right), "never from side to side: " + string.Join(",", sides));
    }

    [TestMethod]
    public void A_hero_who_trembles_at_the_border_moves_nothing()
    {
        var plate = new PadPlate();
        var changes = 0;
        PadPlateSide? last = null;
        for (var i = 0; i < 200; i++)
        {
            // His head goes in and out of the place over the target by a few units.
            var box = plate.Place(Wide, High, Target, [new(930, Target.Y - PadPlate.Gap - 130 + (i % 2 == 0 ? 2 : -2), 60, 130)], Free);
            Assert.IsTrue(Inside(box));
            if (last is not null && last != plate.Side) changes++;
            last = plate.Side;
        }
        Assert.IsTrue(changes <= 1, $"{changes} changes");
    }

    // A menu is as high as half the screen, and at some places it has room on no side.
    [TestMethod]
    [DataRow(500d, 430d)]
    [DataRow(640d, 720d)]
    public void A_large_one_never_covers_its_target(double width, double height)
    {
        PadBox hero = new(938, 560, 44, 110);
        for (var x = 100; x <= 1780; x += 40)
            for (var y = 60; y <= 840; y += 40)
            {
                PadBox target = new(x, y, 28, 68);
                var box = new PadPlate().Place(width, height, target, [hero, .. PadWorldPage.HudPlaces], Free);
                Assert.IsTrue(Inside(box) && !Meet(box, target), $"{target}: {box}");
            }
    }

    [TestMethod]
    public void One_that_must_cover_something_covers_the_hero_last()
    {
        // As at a chest: eight entries, the hero beside the target, and at the left the HUD leaves less than the menu's height.
        PadBox target = new(812, 430, 80, 90), hero = new(938, 485, 44, 110);
        var box = new PadPlate().Place(500, 634, target, [hero, .. PadWorldPage.HudPlaces], Free);
        Assert.IsTrue(Inside(box) && !Meet(box, target) && !Meet(box, hero), box.ToString());
    }

    [TestMethod]
    public void It_slides_past_the_places_of_the_HUD_before_it_covers_one()
    {
        // As in the town: the target near the upper edge, the clock at the right.
        PadBox target = new(1158.9, 297, 27.9, 68.4), hero = new(938, 485, 44, 110);
        var box = new PadPlate().Place(500, 430, target, [hero, .. PadWorldPage.HudPlaces], Free);
        Assert.IsFalse(Meet(box, target) || Meet(box, hero) || PadWorldPage.HudPlaces.Any(place => Meet(box, place)), box.ToString());
    }
}
