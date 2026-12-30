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
        public List<int> Pressed { get; } = [];
        private readonly AreaRestTexts _texts = AreaRestTexts.Project("test");
        public PadRest? Rest => Game.Window != PadPageFrame.ScreenOf(PadTab.Rest) ? null
            : new([.. Enumerable.Range(0, AreaRestRules.ButtonCount(wait)).Select(i => _texts.Label(i, wait))], Run, InBed, GameMs, 1885);
        public void PressLength(int length) { Pressed.Add(length); Run.Press(length, 0); }

        /// <summary>One step of the rest, as the flow takes it.</summary>
        public AreaRestEnd Step(bool hurt = false)
        {
            GameMs += AreaRestRules.StepGameMs;
            return Run.Finish(0, (int)(GameMs / Hour % 24), false, hurt);
        }
    }

    private static (Room Room, PadRestPage Page, PadStack Stack, PadDriver Pad) Open(bool wait = false, bool bed = false)
    {
        var room = new Room(wait) { InBed = bed };
        var frame = new PadPageFrame(room.Game);
        PadStack stack = null!;
        var page = new PadRestPage(room, frame, () => stack.Held(PadPageFrame.ScreenOf(PadTab.Rest)));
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
    }

    private static string Detail(PadRestPage page, string id) => page.Elements().Single(element => element.Id == id).Detail;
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
        Assert.AreEqual(("January 1, 1885  2:07pm", "January 1, 1885  10:07pm"), (Detail(page, "now"), Detail(page, "end")), "it opens on eight hours");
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
                for (var steps = 0; room.Step() == AreaRestEnd.Continue; steps++)
                {
                    Assert.AreEqual(told, Detail(page, "end"), "it stands while the hours pass");
                    Assert.IsLessThan(24, steps);
                }
                Assert.AreEqual(told, Detail(page, "now"), $"from {hour} by length {length}");
            }
    }

    [TestMethod]
    public void A_starts_the_rest_and_then_only_B_acts_and_stops_it()
    {
        var (room, page, _, pad) = Open();
        Assert.IsFalse(page.Layer.StopsWorld, "the time must pass under the page");
        pad.Press(DpadDown, A);
        Assert.AreEqual("4", string.Join(",", room.Pressed));
        Assert.AreEqual("B Stop", pad.Prompts);
        pad.Press(A, LB, RB, View);
        Assert.HasCount(1, room.Pressed);
        Assert.IsEmpty(room.Game.Asked, "a button that is pressed in the dark opens no other page");
        room.Step(); pad.Wait(.02);
        pad.Press(B);
        Assert.AreEqual((PadLayer.World, "close Rest"), (room.Game.Window, room.Game.Asked[^1]), "it closes the window, which stops the rest");
        Assert.IsEmpty(page.Elements());
    }

    [TestMethod]
    public void It_tells_a_bed_the_ground_and_a_wait_apart_and_no_health()
    {
        string Note(bool wait, bool bed) => Open(wait, bed).Page.Elements().Single(element => element.Id == "note").Text;
        Assert.HasCount(3, new[] { Note(false, false), Note(false, true), Note(true, false) }.Distinct());
        Assert.IsFalse(Open().Page.Elements().Any(element => (element.Text + element.Detail).Contains("health", StringComparison.OrdinalIgnoreCase)));
    }
}
