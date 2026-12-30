using Arcanum.Data.Area;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>The choice of a target with the pad: what is meant first, how the player goes on, and what happens when the meant one is gone. Invented things, no original data.</summary>
[TestClass]
public sealed class PadChoiceTests
{
    private static readonly (long X, long Y) Hero = (50, 50);
    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, index.ToString("x64"), 100);
    private static PadChoiceThing Thing(int index, PadChoiceSide side, int steps = 1) => new(Key(index), "thing " + index, (50 + steps, 50), steps, side);
    private static readonly PadChoiceThing Self = new(null, "Myself", Hero, 0, PadChoiceSide.Myself);
    private static string Meant(PadChoice choice) => choice.Aim switch { { Thing: { } thing } => thing.Name, { Mark: { } mark } => $"{mark.X},{mark.Y}", _ => "-" };
    private static string Listed(PadChoice choice) => string.Join(" ", choice.Things.Select(thing => thing.Key?.SourceIndex ?? 0));

    private static PadChoice Opened(PadChoiceSide wanted, AreaObjectKey? faced = null, (long, long)? ground = null, params PadChoiceThing[] things)
    {
        var choice = new PadChoice();
        choice.Open(things, wanted, faced, ground);
        return choice;
    }

    private static readonly PadChoiceThing[] Mixed = [Self, Thing(1, PadChoiceSide.Other), Thing(2, PadChoiceSide.Friend, 2), Thing(3, PadChoiceSide.Foe, 3), Thing(4, PadChoiceSide.Foe, 4), Thing(5, PadChoiceSide.Friend, 5)];

    [TestMethod]
    public void A_place_the_player_points_at_is_meant()
    {
        var choice = Opened(PadChoiceSide.Foe, things: Mixed);
        Assert.IsTrue(choice.Choose(Key(5)));
        Assert.AreEqual("thing 5", Meant(choice));
        Assert.IsTrue(choice.Choose(null));
        Assert.AreEqual("Myself", Meant(choice));
        Assert.IsFalse(choice.Choose(Key(77)));
        Assert.AreEqual("Myself", Meant(choice), "what does not fit changes nothing");
        choice.PutMark((40, 41));
        Assert.AreEqual("40,41", Meant(choice));
        Assert.IsFalse(choice.ChooseOn((40, 41)));
        Assert.AreEqual("40,41", Meant(choice), "nothing lies there");
        var third = choice.Things.First(thing => thing.Name == "thing 3");
        Assert.IsTrue(choice.ChooseOn(third.Cell));
        Assert.AreEqual(choice.Things.First(thing => thing.Key is not null && thing.Cell == third.Cell).Name, Meant(choice));
    }

    [TestMethod]
    [DataRow(PadChoiceSide.Foe, "3 4 1 2 5 0", "thing 3")]
    [DataRow(PadChoiceSide.Friend, "2 5 0 1 3 4", "thing 2")]
    [DataRow(PadChoiceSide.Other, "1 3 4 2 5 0", "thing 1")]
    public void The_nearest_of_the_wanted_side_is_meant_first(PadChoiceSide wanted, string order, string first)
    {
        var choice = Opened(wanted, things: Mixed);
        Assert.AreEqual((order, first), (Listed(choice), Meant(choice)));
        Assert.IsTrue(choice.Step(-1));
        Assert.AreEqual(order[^1] == '0' ? "Myself" : "thing " + order[^1], Meant(choice), "back from the first is the last");
        Assert.IsTrue(choice.Step(1));
        Assert.AreEqual(first, Meant(choice));
    }

    [TestMethod]
    public void The_target_of_the_world_stays_only_when_it_fits_and_is_of_the_wanted_side()
    {
        Assert.AreEqual("thing 4", Meant(Opened(PadChoiceSide.Foe, Key(4), things: Mixed)));
        Assert.AreEqual("thing 3", Meant(Opened(PadChoiceSide.Foe, Key(2), things: Mixed)), "a follower is not struck because he was faced");
        Assert.AreEqual("thing 3", Meant(Opened(PadChoiceSide.Foe, Key(9), things: Mixed)), "one that does not fit");
        Assert.AreEqual("thing 5", Meant(Opened(PadChoiceSide.Other, Key(5), things: Mixed)));
    }

    // The player means somebody and presses: nobody of another side may slip under the press.
    [TestMethod]
    public void Only_one_of_the_wanted_side_takes_the_place_of_a_target_that_is_gone()
    {
        var choice = Opened(PadChoiceSide.Foe, things: Mixed);
        choice.Update(Mixed.Where(thing => thing.Key != Key(3)));
        Assert.AreEqual("thing 4", Meant(choice));
        choice.Update(Mixed.Where(thing => thing.Side != PadChoiceSide.Foe));
        Assert.IsTrue(choice.Aim.None, "no foe is left: nobody is meant");
        choice.Update(Mixed);
        Assert.IsTrue(choice.Aim.None, "and nobody is until the player goes on");
        Assert.IsTrue(choice.Step(1));
        Assert.AreEqual("thing 3", Meant(choice));
        var any = Opened(PadChoiceSide.Other, things: Mixed);
        any.Update(Mixed.Where(thing => thing.Key != Key(1)));
        Assert.IsTrue(any.Aim.None, "a choice without a side replaces nobody");
        choice.Update(Mixed.Reverse());
        Assert.AreEqual("thing 3", Meant(choice), "a new order of the list keeps the meant one");
    }

    [TestMethod]
    public void One_that_died_is_gone_even_where_the_dead_may_be_chosen()
    {
        PadChoiceThing[] After(int dead) => [.. Mixed.Select(thing => thing.Key == Key(dead) ? thing with { Dead = true, Side = PadChoiceSide.Other } : thing)];
        var choice = Opened(PadChoiceSide.Foe, things: Mixed);
        choice.Update(After(3));
        Assert.AreEqual("thing 4", Meant(choice), "the next foe, and not the body");
        var any = Opened(PadChoiceSide.Other, things: Mixed);
        any.Update(After(1));
        Assert.IsTrue(any.Aim.None, "without a side nobody takes his place");
        any.Step(1);
        while (Meant(any) != "thing 1") any.Step(1);
        any.Update(After(1));
        Assert.AreEqual("thing 1", Meant(any), "a body that was chosen as one stays");
    }

    [TestMethod]
    public void The_mark_stays_in_a_view_that_moves()
    {
        static double Away((long X, long Y) cell) => Math.Max(0, Math.Max(100 - cell.X, cell.X - 110)) + Math.Max(0, Math.Max(40 - cell.Y, cell.Y - 45));
        var choice = Opened(PadChoiceSide.Foe, null, (60, 61));
        choice.KeepMark(_ => 0);
        Assert.AreEqual("60,61", Meant(choice));
        choice.KeepMark(Away);
        Assert.AreEqual("100,45", Meant(choice), "the nearest cell that is seen");
        choice.KeepMark(_ => 5);
        Assert.AreEqual("100,45", Meant(choice), "where no cell is nearer it stays");
        var thing = Opened(PadChoiceSide.Foe, things: Mixed);
        thing.KeepMark(Away);
        Assert.AreEqual("thing 3", Meant(thing), "somebody who is meant is no mark");
    }

    [TestMethod]
    public void The_mark_goes_cell_by_cell_from_the_target_and_the_things_are_a_step_away()
    {
        var choice = Opened(PadChoiceSide.Foe, things: Mixed);
        Assert.IsTrue(choice.MoveMark((1, 0), Hero, _ => true));
        Assert.AreEqual("54,50", Meant(choice), "beside the nearest foe");
        Assert.IsTrue(choice.MoveMark((0, -1), Hero, _ => true));
        Assert.AreEqual("54,49", Meant(choice));
        Assert.IsFalse(choice.MoveMark((1, 0), Hero, cell => cell.X < 55), "not out of the view");
        Assert.AreEqual("54,49", Meant(choice));
        choice.Update(Mixed);
        Assert.AreEqual("54,49", Meant(choice), "the mark does not jump to somebody");
        choice.Step(1);
        Assert.AreEqual("thing 3", Meant(choice));
        var ground = Opened(PadChoiceSide.Foe, null, (60, 61));
        Assert.AreEqual("60,61", Meant(ground));
        Assert.IsFalse(ground.Step(1), "there is nothing to go to");
        Assert.AreEqual("60,61", Meant(ground));
        var empty = Opened(PadChoiceSide.Other);
        Assert.IsTrue(empty.Aim.None && empty.Aim.Cell is null);
        empty.MoveMark((0, 1), Hero, _ => true);
        Assert.AreEqual("50,51", Meant(empty), "with nothing meant it begins at the hero");
        choice.Clear();
        Assert.IsTrue(choice.Aim.None && choice.Things.Count == 0);
    }

    [TestMethod]
    public void The_mark_starts_at_the_first_cell_the_game_takes()
    {
        Assert.AreEqual((60L, 50L), PadChoice.StartOfMark((60, 50), Hero, _ => true));
        Assert.AreEqual((59L, 50L), PadChoice.StartOfMark((60, 50), Hero, cell => cell != (60, 50)), "the hero's side first");
        Assert.AreEqual((62L, 52L), PadChoice.StartOfMark((60, 50), Hero, cell => cell == (62, 52)));
        Assert.AreEqual((60L, 50L), PadChoice.StartOfMark((60, 50), Hero, _ => false), "none: the start");
    }
}
