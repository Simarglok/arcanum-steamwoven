using Arcanum.Presentation.Pad;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Input.ControllerButtons;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The page of the rest over the real run of its window, by the simulated pad.</summary>
[TestClass]
public sealed class PadRestPageTests
{
    private const long Minute = 60_000, Hour = 60 * Minute;

    private sealed class Room(bool wait) : IPadRestPort
    {
        public PadPageFrameTests.Game Game { get; } = new() { Window = PadPageFrame.ScreenOf(PadTab.Rest) };
        public AreaRestRun Run { get; } = new(wait);
        public bool InBed { get; init; }
        public long GameMs { get; set; } = 14 * Hour + 7 * Minute;
        public AreaLife Life { get; set; } = new(46, 62, 61, 70, 0);
        public double Coming { get; set; }
        /// <summary>Another game was loaded.</summary>
        public bool Replaced { get; set; }
        public double Seconds => Game.Seconds;
        public bool Moves { get; set; }
        public List<int> Pressed { get; } = [];
        public PadPageFrame Frame { get; set; } = null!;
        private readonly AreaRestTexts _texts = AreaRestTexts.Project("test");
        public PadRest? Rest => Game.Window != PadPageFrame.ScreenOf(PadTab.Rest) ? null
            : new([.. Enumerable.Range(0, AreaRestRules.ButtonCount(wait)).Select(i => _texts.Label(i, wait))], Run, InBed, GameMs, 1885) { Life = Life, Coming = Coming, Now = () => Replaced ? null : GameMs };
        public void PressLength(int length) { Pressed.Add(length); Run.Press(length, 0); }

        /// <summary>One step of the rest, as the flow takes it.</summary>
        public AreaRestEnd Step(bool hurt = false)
        {
            GameMs += AreaRestRules.StepGameMs;
            var end = Run.Finish(0, (int)(GameMs / Hour % 24), false, hurt);
            // As the game closes its window.
            if (end != AreaRestEnd.Continue) { Run.Clear(); Game.Window = PadLayer.World; }
            return end;
        }
    }

    private static (Room Room, PadRestPage Page, PadStack Stack, PadDriver Pad) Open(bool wait = false, bool bed = false)
    {
        var room = new Room(wait) { InBed = bed };
        var frame = room.Frame = new PadPageFrame(room.Game);
        PadStack stack = null!;
        var page = new PadRestPage(room, frame, () => stack);
        stack = new(PadOriginalPage.Pages(() => { }, frame, page)) { OpenPages = frame.Open };
        stack.Follow(frame.Screen(room.Game.Window));
        return (room, page, stack, new PadDriver(stack).Wait(.05));
    }

    /// <summary>The rest, the wait, and a rest under way (<see cref="PadTwiceTests"/>).</summary>
    internal static IEnumerable<Func<PadScene>> Scenes()
    {
        PadScene Scene(string name, bool wait, params Arcanum.Input.ControllerButtons[] first)
        {
            var (room, _, _, pad) = Open(wait);
            pad.Press(first).Wait(.5);
            return new("rest, " + name, pad, () => $"{string.Join(",", room.Pressed)} {room.Run.Pending} {string.Join(",", room.Game.Asked)}", () => { });
        }
        yield return () => Scene("lengths", wait: false);
        yield return () => Scene("wait", wait: true);
        yield return () => Scene("under way", wait: false, A);
        yield return () => Scene("under way, a wait", wait: true, A);
    }

    private static string Detail(PadRestPage page, string id) => page.Elements().Single(element => element.Id == id).Detail;
    private static string Text(IPadPage page, string id) => page.Elements().Single(element => element.Id == id).Text;
    private static PadElement[] Rows(PadRestPage page) => [.. page.Elements().Where(element => element.List is not null)];

    [TestMethod]
    public void The_lengths_are_those_of_the_window_eight_or_seven_where_the_hero_can_only_wait()
    {
        var (_, rest, _, pad) = Open();
        Assert.AreEqual("1 hour, 2 hours, 4 hours, 8 hours, 24 hours, Until morning, Until evening, Until healed", string.Join(", ", Rows(rest).Select(row => row.Text)));
        Assert.AreEqual("A Rest, B Back", pad.Prompts);
        Assert.IsEmpty(PadLayerCheck.Faults(rest));
        var (_, wait, _, waiting) = Open(wait: true);
        Assert.HasCount(7, Rows(wait));
        Assert.IsFalse(Rows(wait).Any(row => row.Text.Contains("healed", StringComparison.Ordinal)));
        Assert.AreEqual("A Wait, B Back", waiting.Prompts);
        Assert.IsEmpty(PadLayerCheck.Faults(wait));
    }

    [TestMethod]
    public void The_hour_now_and_at_the_end_follow_the_focus()
    {
        var (_, page, stack, pad) = Open();
        Assert.AreEqual(("2:07pm", "January 1", "8 hours", "January 1, 1885  10:07pm"), (Text(page, "clock"), Text(page, "date"), Text(page, "hours"), Detail(page, "end")), "it opens on eight hours");
        var ends = new List<string>();
        for (var length = 0; length < 8; length++) { stack.SetFocus("length " + length); pad.Wait(.02); ends.Add(Detail(page, "end")); }
        Assert.AreEqual("January 1, 1885  3:07pm|January 1, 1885  4:07pm|January 1, 1885  6:07pm|January 1, 1885  10:07pm|January 2, 1885  2:07pm|January 2, 1885  7:07am|January 1, 1885  8:07pm|when your wounds are healed", string.Join("|", ends));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void The_end_it_tells_is_the_hour_the_rest_ends_at(bool wait)
    {
        for (var hour = 0; hour < 24; hour++)
            for (var length = 0; length < 7; length++)
            {
                var (room, page, stack, pad) = Open(wait);
                room.GameMs = hour * Hour + 7 * Minute;
                stack.SetFocus("length " + length); pad.Wait(.02).Press(A);
                var told = Detail(page, "end");
                var steps = 1;
                for (; room.Step() == AreaRestEnd.Continue; steps++)
                {
                    Assert.AreEqual(told, Detail(page, "end"), "it stands while the hours pass");
                    Assert.IsLessThan(24, steps);
                }
                Assert.AreEqual(told, AreaLogbook.Date(room.GameMs, 1885).Trim(), $"from {hour} by length {length}");
                page.Follow();
                Assert.AreEqual($"You {(wait ? "waited" : "rested")} {(steps == 1 ? "1 hour" : steps + " hours")}", room.Frame.Notice);
            }
    }

    [TestMethod]
    public void A_starts_the_rest_and_then_only_B_acts_and_stops_it()
    {
        var (room, page, stack, pad) = Open();
        Assert.IsFalse(page.Layer.StopsWorld, "the time must pass under the page");
        pad.Press(DpadDown, A);
        Assert.AreEqual("7", string.Join(",", room.Pressed));
        Assert.AreEqual(("B Stop", PadRestPassing.Id, false), (pad.Prompts, pad.Top, stack.StopsWorld));
        pad.Press(A, LB, RB, View);
        Assert.HasCount(1, room.Pressed);
        Assert.IsEmpty(room.Game.Asked, "a button that is pressed in the dark opens no other page");
        room.Step(hurt: true); pad.Wait(.02);
        Assert.AreEqual(("1 hour", "3:07pm"), (Text(stack.Top, "hours"), Text(stack.Top, "clock")));
        pad.Press(B);
        stack.Follow(room.Game.Window);
        page.Follow();
        Assert.AreEqual(("You stopped after 1 hour", PadLayer.World), (room.Frame.Notice, pad.Top));
        Assert.AreEqual((PadLayer.World, "close Rest"), (room.Game.Window, room.Game.Asked[^1]), "it closes the window, which stops the rest");
        Assert.IsEmpty(page.Elements());
    }

    [TestMethod]
    public void The_hours_pass_over_the_page_with_health_and_fatigue_as_they_are()
    {
        var (room, page, stack, pad) = Open();
        pad.Press(A);
        PadElement The(string id) => stack.Top.Elements().Single(element => element.Id == id);
        Assert.AreEqual(("0 of 8 hours", "46/62", "61/70"), (The("hours").Text, The("health").Detail, The("fatigue").Detail));
        Assert.AreEqual(8, The("dial").Dial.Hours);
        for (var hour = 1; hour <= 3; hour++) room.Step();
        (room.Life, room.Coming) = (new(55, 62, 70, 70, 0), .25);
        Assert.AreEqual(("3 of 8 hours", "5:07pm", "55/62"), (The("hours").Text, The("clock").Text, The("health").Detail));
        Assert.AreEqual(4.75, The("dial").Dial.Hours, .001, "the hand goes on before the hour is over");
        Assert.AreEqual(17 + 7 / 60d + .25, The("dial").Dial.Hour, .001);
        Assert.IsEmpty(PadLayerCheck.Faults(stack.Top));
        // The game menu, or another window, takes the layer along; back in the rest it lies there again with the hours that went by.
        stack.Follow(PadLayer.World); page.Follow(); stack.Follow(page.Layer.Id); pad.Wait(.02);
        Assert.AreEqual((PadRestPassing.Id, "3 of 8 hours"), (pad.Top, The("hours").Text));
        // The game stops it with the window still there.
        room.Run.Clear(); pad.Wait(.02);
        Assert.AreSame(page, stack.Top);
        Assert.AreEqual("You rested 3 hours", room.Frame.Notice);
    }

    [TestMethod]
    public void A_game_loaded_during_a_rest_tells_nothing_of_the_one_before()
    {
        var (room, page, stack, pad) = Open();
        pad.Press(A);
        room.Step(); pad.Wait(.02);
        room.Replaced = true;
        room.Game.Window = PadLayer.World; stack.Follow(PadLayer.World);
        page.Follow();
        Assert.IsNull(room.Frame.Notice);
    }

    [TestMethod]
    public void The_plates_tell_when_each_length_ends_and_the_arc_follows_the_choice()
    {
        var (room, page, stack, pad) = Open();
        Assert.AreEqual("3:07pm|4:07pm|6:07pm|10:07pm|2:07pm, next day|7:07am, next day|8:07pm|when healed", string.Join("|", Rows(page).Select(row => row.Under)));
        double Arc() => page.Elements().Single(element => element.Id == "dial").Dial.Hours;
        Assert.AreEqual(8, Arc());
        room.Moves = true;
        pad.Press(DpadLeft);
        Assert.AreEqual(8, Arc(), .001);
        room.Game.Seconds += .08;
        Assert.AreEqual(6, Arc(), .001);
        room.Game.Seconds += .1;
        Assert.AreEqual(4, Arc(), .001);
        room.Moves = false;
        stack.SetFocus("length 7"); pad.Wait(.02);
        Assert.AreEqual((0d, "until healed"), (Arc(), Text(page, "hours")), "no clock tells when the hero is healed");
    }

    // The words lie on the disc of the clock alone, which is dark and lets a fifth of the page through; over the lightest board of the page that is still dark enough.
    [TestMethod]
    public void The_words_of_the_clock_have_the_contrast_of_the_rules_in_both_themes()
    {
        static double Linear(double part) => part <= .04045 ? part / 12.92 : Math.Pow((part + .055) / 1.055, 2.4);
        static double Light(PadColour colour) => .2126 * Linear(colour.R / 255d) + .7152 * Linear(colour.G / 255d) + .0722 * Linear(colour.B / 255d);
        foreach (var theme in PadThemes.All)
        {
            var kit = PadKitTests.Kit(theme);
            var ground = kit.Mark("dial.ground", PadPicture.White);
            Assert.AreNotEqual(PadPicture.White, ground, theme);
            // A board far lighter than any of the page, a fifth of it.
            byte Under(byte part) => (byte)Math.Round(.8 * part + .2 * 110);
            var disc = Light(new(Under(ground.R), Under(ground.G), Under(ground.B)));
            foreach (var (ink, asked) in new[] { ("text", 7d), ("dim", 4.5) })
                Assert.IsGreaterThanOrEqualTo(asked, (Light(kit.Ink(ink)) + .05) / (disc + .05), $"{theme}: {ink}");
        }
    }

    [TestMethod]
    public void With_larger_text_the_plates_stay_alike() => TestLook.With(new(1.5, false), () =>
    {
        var (_, page, stack, pad) = Open();
        stack.Type = () => new(new(1.5, false), PadTextSizeTests.Measure, Arcanum.Input.GlyphFamily.Xbox);
        pad.Wait(.02);
        var plates = stack.Elements(page).Where(element => element.List is not null).ToArray();
        Assert.HasCount(8, plates);
        Assert.HasCount(1, plates.Select(plate => plate.Box.Height).Distinct());
        Assert.IsGreaterThan(166, plates[0].Box.Height);
    });

    // Ground, bed and town are the states in which the window opens; where neither rest nor wait is allowed the game says why and no page comes.
    [TestMethod]
    public void Where_no_rest_is_allowed_the_reason_stands_there_and_no_page()
    {
        var (room, page, stack, _) = Open();
        room.Game.Window = PadLayer.World; stack.Follow(PadLayer.World);
        room.Game.Refuses[PadTab.Rest] = "You cannot rest here.";
        room.Frame.Return(PadTab.Rest);
        Assert.AreEqual(("Rest: You cannot rest here.", PadLayer.World), (room.Frame.Notice, room.Game.Window));
        Assert.IsEmpty(page.Elements());
    }

    [TestMethod]
    public void It_tells_a_bed_the_ground_and_a_wait_apart_and_foretells_no_health()
    {
        string Note(bool wait, bool bed) => Open(wait, bed).Page.Elements().Single(element => element.Id == "note").Text;
        Assert.HasCount(3, new[] { Note(false, false), Note(false, true), Note(true, false) }.Distinct());
        Assert.AreEqual(("46/62", "61/70"), (Detail(Open().Page, "health"), Detail(Open().Page, "fatigue")), "only what it is now");
        Assert.IsEmpty(PadLayerCheck.Faults(Open(wait: false, bed: true).Page));
    }
}
