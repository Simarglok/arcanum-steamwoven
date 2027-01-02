using Arcanum.Input;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The HUD of the pad: every value of the original strips has a place and a word, the plates stay at the edges, and a message stands for its seconds.</summary>
[TestClass]
public sealed class PadHudTests
{
    private const long Hour = 3_600_000;

    // As wide as the font of the project is at most.
    private static double Measure(string text, double size, bool heavy) => text.Length * size * (heavy ? .55 : .5);

    internal static PadHudFacts Calm => new(new(52, 60, 41, 50, 0), new(2, 0), new(24, BarCounterRules.AmmoIcons[1]), 14 * Hour + 5 * 60_000);

    internal static PadHudFacts Full => Calm with
    {
        Life = new(9, 60, 3, 50, 35), Fate = new(100, 0b101), Prowls = true, Fights = true, Points = 14, News = ["level up", "logbook", "bag", "map"],
        Active = new(5, [.. new[] { "Shield of Protection", "Agility of Fire", "Invisibility", "Familiar", "Hasten" }.Select((name, i) => new PadActiveSpell(i, i, name, "spell " + i, 2, 10))], 60, 120) { Pulse = 1 }, LeadsToActive = true,
        Companions = [.. Enumerable.Range(0, 10).Select(i => new PadHudCompanion("Magnus Shale", new(i * 12, 120, 60, 80, i % 2)))],
    };

    private static IReadOnlyList<PadElement> Elements(PadHudFacts facts, params string[] messages) => PadHud.Elements(facts, messages, Measure);

    private static string Texts(PadHudFacts facts) => string.Join(" | ", Elements(facts).Where(element => element.Text.Length > 0).Select(element => (element.Text + " " + element.Detail).Trim()));

    private static bool Meet(PadBox a, PadBox b) => a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom;

    internal static PadBox[] Plates(PadHudFacts facts, params string[] messages) => [.. PadPicture.DrawHud(Elements(facts, messages), Measure)
        .Where(mark => mark.Kind == PadMarkKind.Fill && mark.Colour == PadPicture.Plate).Select(mark => mark.Box)];

    [TestMethod]
    public void The_facts_are_those_of_the_running_game()
    {
        using var session = Arcanum.World.Tests.ConversationSessionFixture.CreateWithHero();
        var lights = new AreaBarLights();
        lights.Light(AreaLightSlot.Logbook, true, windowOpen: false);
        PadHudFacts? Read() => PadHudFacts.Read(session, new(3, BarCounterRules.GoldIcon), lights, [], who => who.IsHero ? "hero" : who.Entity!);
        var (facts, life) = (Read()!, AreaLife.From(session.QueryHeroLife()!));
        Assert.AreEqual(life, facts.Life);
        Assert.AreEqual(session.QueryClockSnapshot().GameTimestampMs, facts.GameMs);
        Assert.AreEqual(session.QueryHeroFate()?.Points ?? 0, facts.Fate.Points);
        CollectionAssert.AreEqual(new[] { "logbook" }, facts.News.ToArray());
        Assert.IsFalse(facts.Prowls || facts.Fights);
        Assert.IsNull(facts.Points);
        Assert.IsNull(facts.Active);
        Assert.AreNotEqual(GameSessionDisposition.Rejected, session.ToggleHeroConcealment(session.Version).Disposition);
        Assert.IsTrue(Read()!.Prowls);
    }

    [TestMethod]
    public void In_calm_play_the_values_stand_in_words_and_numbers() =>
        Assert.AreEqual("Fatigue 41 of 50 | Health 52 of 60 | Bullets 24 | Day, 14:05 | Fate 2", Texts(Calm));

    [TestMethod]
    public void The_order_of_the_turns_stands_free_and_marks_the_one_who_acts()
    {
        var facts = Full with { Order = [.. Enumerable.Range(0, 4).Select(i => new PadFightTurn(i % 2 == 0 ? "Magnus Shale" : "Wolf"))], OrderMore = 3 };
        var elements = Elements(facts, "A long message that has more than one line of the place the messages have over the world.");
        var order = elements.Where(element => element.Id.StartsWith("order", StringComparison.Ordinal) && element.Kind == PadElementKind.Panel).ToArray();
        Assert.AreEqual((5, "order 1 name", "+3"), (order.Length, elements.Single(element => element is { Marked: true, Kind: PadElementKind.Label }).Id, elements.Single(element => element.Id == "order more number").Text));
        Assert.IsFalse(order.Any(one => elements.Any(other => other != one && !PadPicture.Holds(one.Box, other.Box) && Meet(one.Box, other.Box))), "beside everything else, and not over one another");
        Assert.IsTrue(Elements(Calm with { Order = [new("Magnus Shale")] }).Single(element => element.Text == "Magnus Shale") is { Marked: true } name && name.Box.Width > Measure("Magnus Shale", name.TextSize, true), "a name is whole where there is room, also in the heavy letters of the one who acts");
        Assert.IsFalse(Elements(Calm).Any(element => element.Id.StartsWith("order", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void The_counter_names_what_it_counts()
    {
        foreach (var (icon, word) in new (int?, string)[] { (250, "Arrows 7"), (251, "Bullets 7"), (252, "Charges 7"), (253, "Fuel 7"), (469, "Mana 7"), (474, "Gold 7"), (null, "Ammunition 7") })
            StringAssert.Contains(Texts(Calm with { Counter = new(7, icon) }), word);
    }

    [TestMethod]
    [DataRow(0, "Night, 00:00")]
    [DataRow(5, "Night, 05:00")]
    [DataRow(6, "Day, 06:00")]
    [DataRow(17, "Day, 17:00")]
    [DataRow(18, "Night, 18:00")]
    [DataRow(30, "Day, 06:00")]
    public void The_clock_tells_day_and_night(int hour, string text) => Assert.AreEqual(text, PadHud.TimeOf(hour * Hour));

    [TestMethod]
    public void The_plate_of_the_time_tells_the_date_and_leaves_the_order_of_the_turns_its_room()
    {
        using var session = Arcanum.World.Tests.ConversationSessionFixture.CreateWithHero();
        var snapshot = session.QueryClockSnapshot();
        foreach (var order in Enum.GetValues<AreaClockDateOrder>())
            Assert.AreEqual(AreaClockText.Date(snapshot.GameTimestampMs, snapshot.ProfileBinding.StartYear, order), PadHudFacts.Read(session, new(0, null), new(), [], _ => "", order)!.Date);
        var facts = Calm with { Date = "12/30/1885", Fate = new(100, 0b101), GameMs = 23 * Hour, Order = [.. Enumerable.Range(0, 4).Select(_ => new PadFightTurn("Magnus Shale"))], OrderMore = 3 };
        var elements = Elements(facts);
        var clock = elements.Single(element => element.Id == "clock");
        Assert.AreEqual(("Night, 23:00", "12/30/1885", 1824d), (clock.Text, clock.Detail, clock.Box.Right));
        var texts = PadPicture.DrawHud(elements, Measure).Where(mark => mark.Kind == PadMarkKind.Text && PadPicture.Holds(clock.Box, mark.Box)).ToArray();
        CollectionAssert.AreEquivalent(new[] { "Night, 23:00", "12/30/1885" }, texts.Select(mark => mark.Text).ToArray(), "both whole");
        Assert.IsFalse(Meet(texts[0].Box, texts[1].Box));
        var line = elements.Where(element => element.Box.Y == clock.Box.Y).ToArray();
        Assert.HasCount(7, line);
        Assert.IsFalse(line.Any(one => line.Any(other => one != other && Meet(one.Box, other.Box))));
        // What stands under the clock stays where it was.
        foreach (var (with, without) in Elements(Full with { Date = facts.Date }).Zip(Elements(Full)).Where(pair => pair.First.Id is not ("clock" or "fate"))) Assert.AreEqual(without.Box, with.Box, with.Id);
    }

    [TestMethod]
    public void Low_health_and_poison_are_told_by_words_and_not_by_colour_alone()
    {
        var text = Texts(Calm with { Life = new(9, 60, 41, 50, 35) });
        StringAssert.Contains(text, "Health, low 9 of 60");
        StringAssert.Contains(text, "Poison 35");
        var column = Elements(Calm with { Life = new(9, 60, 41, 50, 35) }).Single(element => element.Id == "health column");
        Assert.AreEqual(.15, column.Part, .0001);
        Assert.AreEqual(PadHud.Poison, column.Colour);
        Assert.AreEqual(0, Elements(Calm with { Life = new(-4, 60, 41, 50, 0) }).Single(element => element.Id == "health column").Part);
    }

    [TestMethod]
    public void What_holds_now_stands_as_a_sign()
    {
        var text = Texts(Full);
        foreach (var part in new[] { "Combat", "Prowling", "New: level up, logbook, bag, map", PadActiveRow.Hold, "\u221260 a minute", "Fate 100, 2 armed", "Your turn", "14 left" }) StringAssert.Contains(text, part);
        StringAssert.Contains(Texts(Calm with { Acting = "Virgil" }), "Virgil acts");
        StringAssert.Contains(Texts(Calm with { Points = 1 }), "1 left");
        StringAssert.Contains(Texts(Calm with { Points = 8, Takes = 5, Way = 3, Act = "Strike" }), "Move 3   Strike 2 3 points left");
        StringAssert.Contains(Texts(Calm with { Points = 3, Takes = 4 }), "1 point short");
        StringAssert.Contains(Texts(Calm with { Acting = "" }), "Not your turn");
        StringAssert.Contains(Texts(Calm with { Points = 8, Order = [new("Hero", Hero: true), new("Wolf")] }), "Action points 8 left");
        Assert.IsFalse(Texts(Calm).Contains("Combat", StringComparison.Ordinal));
    }

    [TestMethod]
    public void The_lights_of_the_buttons_are_told_in_words()
    {
        var lights = new AreaBarLights();
        Assert.IsEmpty(PadHudFacts.NewsOf(lights));
        foreach (var slot in Enum.GetValues<AreaLightSlot>()) lights.Light(slot, true, windowOpen: false);
        CollectionAssert.AreEqual(new[] { "level up", "logbook", "bag", "map" }, PadHudFacts.NewsOf(lights).ToArray());
    }

    [TestMethod]
    public void Companions_stand_there_while_one_is_hurt_or_a_fight_goes_on()
    {
        PadHudFacts With(params AreaLife[] lives) => Calm with { Companions = [.. lives.Select((life, i) => new PadHudCompanion("Virgil", life))] };
        var well = new AreaLife(60, 60, 20, 50, 0);
        Assert.IsFalse(PadHud.ShowsCompanions(With(well, well)));
        Assert.IsTrue(PadHud.ShowsCompanions(With(well, well) with { Fights = true }));
        Assert.IsTrue(PadHud.ShowsCompanions(With(well, well with { Health = 59 })));
        Assert.IsTrue(PadHud.ShowsCompanions(With(well with { Poison = 3 })));
        Assert.IsTrue(PadHud.ShowsCompanions(With(well with { Fatigue = -2 })));
        Assert.IsFalse(PadHud.ShowsCompanions(Calm with { Fights = true }));
        var text = Texts(With(well with { Health = 5 }, well with { Health = 30, Poison = 3 }, well with { Fatigue = 0 }));
        foreach (var part in new[] { "Virgil", "! 5/60", "30/60", "poison", "down" }) StringAssert.Contains(text, part);
    }

    // How many lamps are lit and how far the line under them is; -1 without a strip.
    private static (int Lit, double Line) Way(int? progress)
    {
        var elements = Elements(Calm with { Progress = progress });
        var lamps = elements.Where(element => element.Role == "strip.lamp").Select(element => element.Part).ToArray();
        if (lamps.Length == 0) return (-1, 0);
        Assert.HasCount(10, lamps);
        var lit = lamps.TakeWhile(part => part == 1).Count();
        Assert.IsTrue(lamps.Skip(lit).All(part => part == 0), "from the left, and none is lit in part");
        return (lit, elements.Single(element => element.Role == "strip.line").Part);
    }

    [TestMethod]
    [DataRow(-3, 0, 0)]
    [DataRow(0, 0, 0)]
    [DataRow(40, 0, .44)]
    [DataRow(90, 0, .99)]
    [DataRow(91, 1, 0)]
    [DataRow(500, 5, .5)]
    [DataRow(909, 9, .99)]
    [DataRow(910, 10, .01)]
    [DataRow(950, 10, .45)]
    [DataRow(999, 10, .98)]
    public void The_lamps_and_the_line_under_them_count_as_the_strip_of_the_mouse(int progress, int lit, double line)
    {
        Assert.AreEqual((lit, line), Way(progress));
        // What the bar of the mouse draws: whole pieces, and its thin line as far as the rest.
        var pieces = AreaExperienceStripLayout.Pieces(progress);
        Assert.AreEqual((pieces.Count(piece => piece.WidthPercent == 100), pieces.SingleOrDefault(piece => piece.WidthPercent < 100).WidthPercent / 100d), Way(progress));
    }

    [TestMethod]
    public void Without_the_data_of_the_levels_no_strip_stands() => Assert.AreEqual((-1, 0d), Way(null));

    [TestMethod]
    public void The_strip_follows_a_gain_starts_afresh_after_a_level_and_does_so_at_the_highest_too()
    {
        // Level n from 1000 × (n − 1)² on, invented.
        var rules = SessionExperienceRules.Create(ExperienceTable.Create([.. Enumerable.Range(0, ExperienceRules.MaxLevel).Select(level => 1000 * level * level)]), new Dictionary<int, int> { [1] = 100 }, new Dictionary<int, int> { [1000] = 5 });
        var hero = new SessionHeroDefinition(16089, CharacterRace.HalfElf, CharacterGender.Male, [8, 8, 8, 8, 8, 8, 8, 8, 0, 0], 1, 0, 0, null, null, 385, []);
        using var session = AreaTransitionCoordinator.CreateSession(Arcanum.World.Tests.ConversationSessionFixture.Clock, Guid.NewGuid(), Guid.NewGuid(), AreaGridSession.Cell(AreaGridSession.Spawn), 1,
            new(AreaHeroStatus.Ready, AreaStartingHero.Find("half-elf-male")!, hero, 2352, 0, null, "synthetic", rules)).Owner!;
        (int, double) Gains(int amount)
        {
            if (amount > 0) Assert.AreEqual(GameSessionDisposition.Changed, session.AwardHeroExperience(session.Version, amount).Disposition);
            return Way(PadHudFacts.Read(session, new(0, null), new(), [], _ => "")!.Progress);
        }
        Assert.AreEqual((0, 0d), Gains(0));
        Assert.AreEqual((5, .5), Gains(500));
        Assert.AreEqual((10, .45), Gains(450));
        Assert.AreEqual((0, 0d), Gains(50), "level 2 begins");
        Assert.AreEqual(2, session.QueryHeroExperience()!.Level);
        Assert.AreEqual((5, .5), Gains(1500));
        const int highest = ExperienceRules.MaxLevel - 1;
        for (var i = 0; i < highest && session.QueryHeroExperience()!.Level < highest; i++) Gains(session.QueryHeroExperience()!.ToNextLevel!.Value);
        // No hero passes level 50: the strip fills as in the original, and at its end the experience goes back to the begin of the level.
        Assert.AreEqual((0, 0d), Gains(0));
        Assert.AreEqual((5, .5), Gains(session.QueryHeroExperience()!.ToNextLevel!.Value / 2));
        Assert.AreEqual((0, 0d), Gains(session.QueryHeroExperience()!.ToNextLevel!.Value), "dark again");
        Assert.AreEqual(highest, session.QueryHeroExperience()!.Level);
    }

    [TestMethod]
    public void The_plates_keep_the_rules_of_text_and_edge_and_leave_the_middle_free()
    {
        var message = string.Concat(Enumerable.Repeat("A word of it ", 15)).Trim();
        foreach (var facts in new[] { Calm, Full })
        {
            var elements = Elements(facts, message, "You have gained a level.", "Short.");
            Assert.IsEmpty(PadLayerCheck.Faults(new TestPage(new PadLayer(PadLayer.World), [.. elements])));
            Assert.IsTrue(elements.All(element => element.Box is { X: >= 96, Y: >= 54, Right: <= 1824, Bottom: <= 1026 }), "inside the edge of a television");
            var middle = new PadBox(600, 180, 750, 490);
            Assert.IsFalse(elements.Any(element => Meet(element.Box, middle)), "over the middle");
            // The ten slots, the points of a turn and the order of the turns come later.
            Assert.IsFalse(elements.Any(element => Meet(element.Box, new(1140, 718, 684, 308)) || Meet(element.Box, new(582, 118, 760, 60))), "in a place that is kept free");
            var plates = Plates(facts, message, "You have gained a level.", "Short.");
            for (var i = 0; i < plates.Length; i++) for (var j = 0; j < i; j++) Assert.IsFalse(Meet(plates[i], plates[j]), $"{plates[i]} over {plates[j]}");
        }
    }

    [TestMethod]
    public void A_gain_is_told_in_the_line_over_the_bars_and_clear_of_everything()
    {
        foreach (var look in from size in new[] { 1, 1.25, 1.5 } from television in new[] { false, true } select new PadLook(size, television))
        {
            var told = Full with { Tells = ["New level: 14", "Experience +6400"] };
            var elements = PadHud.Elements(told, [], look.Widths(Measure), look);
            var gain = elements.Single(element => element.Id == "gain");
            Assert.StartsWith("New level: 14", gain.Text);
            Assert.EndsWith("+6400", gain.Text);
            Assert.IsTrue(gain.Box.Right < PadSlots.X && elements.Where(element => element.Id != "gain").All(element => !Meet(element.Box, gain.Box)), $"{look}: {gain.Box}");
            Assert.IsFalse(PadHud.Elements(Full, [], look.Widths(Measure), look).Any(element => element.Id == "gain"));
        }
    }

    [TestMethod]
    public void In_calm_play_the_plates_cover_less_than_the_prototype()
    {
        // 11 % of the world in the prototype, with its four near slots; PadSlotsPageTests counts them as they are. The strip with its holder is a fortieth by itself.
        var (covered, strip) = (PadLayerCheck.Covered(Plates(Calm with { Date = "12/30/1885" })), PadLayerCheck.Covered([PadHud.Strip(PadLook.Usual)]));
        Assert.IsTrue(covered is > .01 and < .03 && strip < .0251, $"{covered:P1} and {strip:P2}");
    }

    // A frame of a plate is 3 wide and the bed of a bar 9 high, whatever the theme.
    [TestMethod]
    public void The_texts_of_the_values_keep_away_from_the_frame_and_from_the_bar()
    {
        const double frame = 3, air = 3;
        foreach (var theme in PadThemes.All) foreach (var look in from size in new[] { 1, 1.25, 1.5 } from television in new[] { false, true } select new PadLook(size, television)) TestLook.With(look, () =>
        {
            var kit = PadKitTests.Kit(theme);
            var companions = Full.Companions.Take(2).ToArray();
            var marks = PadPicture.DrawHud(PadHud.Elements(Full with { Companions = companions }, [], look.Widths(Measure), look), Measure, GlyphFamily.Xbox, look, kit);
            var beds = marks.Where(mark => mark.Text == "trough").ToArray();
            Assert.HasCount(2 + 2 * companions.Length, beds);
            foreach (var plate in marks.Where(mark => mark.Text == "plate"))
            {
                var inside = new PadBox(plate.Box.X + frame, plate.Box.Y + frame, plate.Box.Width - 2 * frame, plate.Box.Height - 2 * frame);
                var (texts, bars) = (marks.Where(mark => mark.Kind == PadMarkKind.Text && Meet(mark.Box, plate.Box)).ToArray(), beds.Where(bed => Meet(bed.Box, plate.Box)).ToArray());
                foreach (var text in texts)
                {
                    Assert.IsTrue(text.Box.Y - inside.Y >= air - .01 && inside.Bottom - text.Box.Bottom >= air - .01, $"{theme} {look}: '{text.Text}' {text.Box} in {inside}");
                    foreach (var bar in bars) Assert.IsTrue(bar.Box.Y - text.Box.Bottom >= air - .01 || text.Box.Y - bar.Box.Bottom >= air - .01, $"{theme} {look}: '{text.Text}' {text.Box} at the bar {bar.Box}");
                }
                foreach (var bar in bars) Assert.IsTrue(inside.Bottom - bar.Box.Bottom >= air - .01, $"{theme} {look}: the bar {bar.Box} runs into {inside}");
            }
        });
    }

    [TestMethod]
    public void A_message_that_the_notice_beside_the_prompts_tells_does_not_stand_here_too()
    {
        var (log, messages) = (new AreaMessageLog(), new PadHudMessages());
        messages.Step(log, 0);
        log.Post(AreaMessageEntry.Text(AreaMessageKind.Message, "Another."), 1000);
        log.Post(AreaMessageEntry.Text(AreaMessageKind.Message, "You cannot travel from here."), 1000);
        messages.Step(log, 1, "Map: You cannot travel from here.");
        CollectionAssert.AreEqual(new[] { "Another." }, messages.Shown.ToArray());
        messages.Step(log, 2);
        CollectionAssert.AreEqual(new[] { "Another." }, messages.Shown.ToArray(), "nor when the notice is gone");
        Assert.HasCount(2, log.History);
        log.Post(AreaMessageEntry.Text(AreaMessageKind.Message, "You cannot travel from here."), 9000); messages.Step(log, 9);
        CollectionAssert.AreEqual(new[] { "You cannot travel from here." }, messages.Shown.ToArray(), "told by nothing else it stands here");
    }

    [TestMethod]
    public void A_message_stands_for_its_seconds_and_the_log_keeps_it()
    {
        var (log, messages) = (new AreaMessageLog(), new PadHudMessages());
        void Post(string text, double at) => log.Post(AreaMessageEntry.Text(AreaMessageKind.Message, text), (long)(at * 1000));
        messages.Step(log, 0);
        Assert.IsEmpty(messages.Shown);
        Post("The door is locked.", 1); messages.Step(log, 1);
        CollectionAssert.AreEqual(new[] { "The door is locked." }, messages.Shown.ToArray());
        var over = 1 + PadHudMessages.SecondsFor("The door is locked.");
        messages.Step(log, over - .01);
        Assert.HasCount(1, messages.Shown);
        messages.Step(log, over);
        Assert.IsEmpty(messages.Shown);
        Assert.HasCount(1, log.History);
        // The same again is not stored a second time, but it is told.
        Post("The door is locked.", 20); messages.Step(log, 20);
        Assert.HasCount(1, messages.Shown);
        // The explanation of a thing under the pointer is no message.
        log.Post(AreaMessageEntry.Text(AreaMessageKind.Hover, "Inventory"), 60_000); messages.Step(log, 60);
        Assert.IsEmpty(messages.Shown);
        // A line that the log shows and does not keep is told by the one who posts it; one that it keeps comes from the log alone.
        messages.Tell(AreaMessageEntry.Text(AreaMessageKind.Hover, "It is too far away.")); messages.Tell(AreaMessageEntry.Text(AreaMessageKind.Message, "Kept.")); messages.Step(log, 61);
        CollectionAssert.AreEqual(new[] { "It is too far away." }, messages.Shown.ToArray());
        messages.Step(log, 61 + PadHudMessages.SecondsFor("It is too far away."));
        Assert.IsEmpty(messages.Shown);
        for (var i = 0; i < 5; i++) Post("Message " + i, 70);
        messages.Step(log, 70);
        CollectionAssert.AreEqual(new[] { "Message 2", "Message 3", "Message 4" }, messages.Shown.ToArray());
        Assert.HasCount(6, log.History);
        // Another game empties the log and tells that it is loaded.
        log.Clear(); messages.Tell(AreaMessageEntry.Text(AreaMessageKind.Hover, "Loaded.")); messages.Step(log, 70.1);
        CollectionAssert.AreEqual(new[] { "Loaded." }, messages.Shown.ToArray());
        messages.Step(log, 71);
        Assert.HasCount(1, messages.Shown);
    }

    [TestMethod]
    public void What_comes_in_a_talk_is_told_once_when_the_hud_stands_again_three_at_a_time()
    {
        var (log, messages) = (new AreaMessageLog(), new PadHudMessages());
        void Talk(double at) => messages.Step(log, at, stands: false, waits: true);
        void Post(string text, double at) => log.Post(AreaMessageEntry.Text(AreaMessageKind.Message, text), (long)(at * 1000));
        messages.Step(log, 0);
        for (var i = 1; i <= 4; i++) { Post("Message " + i, i); Talk(i); }
        messages.Tell(AreaMessageEntry.Text(AreaMessageKind.Hover, "A line of a script.")); Talk(5);
        Talk(90);
        Assert.IsEmpty(messages.Shown, "nothing tells it in the talk");
        // The trade after the talk covers the HUD: it goes on waiting, and what the page there tells is told.
        messages.Step(log, 95, "Message 1", stands: false);
        messages.Step(log, 100);
        CollectionAssert.AreEqual(new[] { "Message 2", "Message 3", "Message 4" }, messages.Shown.ToArray());
        Post("After.", 101); messages.Step(log, 101);
        Assert.HasCount(3, messages.Shown, "what comes now takes no place from what has just come up");
        var over = 100 + PadHudMessages.SecondsFor("Message 2");
        messages.Step(log, over);
        CollectionAssert.AreEqual(new[] { "A line of a script.", "After." }, messages.Shown.ToArray());
        messages.Step(log, over + 60);
        Assert.IsEmpty(messages.Shown, "each is told once");
        Post("The strips tell this.", 200); Talk(200); messages.Forget(); messages.Step(log, 201);
        Assert.IsEmpty(messages.Shown);
        Post("Another game.", 210); Talk(210); log.Clear(); Post("Loaded.", 211); messages.Step(log, 211);
        CollectionAssert.AreEqual(new[] { "Loaded." }, messages.Shown.ToArray());
    }

    [TestMethod]
    public void A_message_keeps_its_time_while_a_talk_or_the_trade_after_it_hides_the_hud()
    {
        var (log, messages) = (new AreaMessageLog(), new PadHudMessages());
        messages.Step(log, 0);
        log.Post(AreaMessageEntry.Text(AreaMessageKind.Message, "Before."), 1000); messages.Step(log, 1);
        log.Post(AreaMessageEntry.Text(AreaMessageKind.Message, "You gain 90 experience."), 2000); messages.Step(log, 2, stands: false, waits: true);
        messages.Step(log, 40, stands: false, waits: true);
        // The talk is over and the window of the trade opens later in the same frame.
        messages.Step(log, 41);
        CollectionAssert.AreEqual(new[] { "Before.", "You gain 90 experience." }, messages.Shown.ToArray());
        messages.Step(log, 41.1, stands: false);
        messages.Step(log, 300, stands: false);
        messages.Step(log, 300.1);
        CollectionAssert.AreEqual(new[] { "Before.", "You gain 90 experience." }, messages.Shown.ToArray());
        messages.Step(log, 300.1 + PadHudMessages.SecondsFor("You gain 90 experience."));
        Assert.IsEmpty(messages.Shown);
        string[] three = ["One.", "Two.", "Three."];
        foreach (var text in three) log.Post(AreaMessageEntry.Text(AreaMessageKind.Message, text), 350_000);
        messages.Step(log, 350, stands: false, waits: true); messages.Step(log, 350.1);
        log.Post(AreaMessageEntry.Text(AreaMessageKind.Message, "You are burdened."), 351_000); messages.Step(log, 351, stands: false); messages.Step(log, 352);
        CollectionAssert.AreEqual(three, messages.Shown.ToArray(), "what comes in the trade takes no place from what the talk told");
        messages.Step(log, 360);
        CollectionAssert.AreEqual(new[] { "You are burdened." }, messages.Shown.ToArray());
        messages.Step(log, 399);
        // With the mouse in hand the original's window tells it, and its time runs.
        log.Post(AreaMessageEntry.Text(AreaMessageKind.Message, "Another."), 400_000); messages.Step(log, 400);
        messages.Step(log, 401, stands: false); messages.Forget(); messages.Step(log, 430, stands: false); messages.Step(log, 431);
        Assert.IsEmpty(messages.Shown);
    }

    [TestMethod]
    public void The_original_stands_behind_no_layer_that_leaves_the_world_in_view()
    {
        var talk = new TestPage(new PadLayer(PadPages.Of(InterfaceMode.Dialog)));
        var stack = new PadStack(PadOriginalPage.Pages(() => { }, new PadPageFrame(new NoPages()), new TestPage(new PadLayer(PadLayer.World) { ShowsHud = true }), talk));
        foreach (var (screen, over, hud) in new[] { (PadLayer.World, true, true), (PadPages.Of(InterfaceMode.Dialog), true, false), (PadPages.OutsidePanel, false, false), (PadPages.PlainWindow, false, false), (PadPages.Of(InterfaceMode.Inventory), false, false) })
        {
            stack.Follow(screen);
            Assert.AreEqual((over, hud), (stack.OverWorld, stack.ShowsHud), screen);
            stack.Follow(screen, new TestPage(new PadLayer("question")));
            Assert.AreEqual((over, hud), (stack.OverWorld, stack.ShowsHud), screen + " under a question");
        }
        stack.Follow(talk.Layer.Id);
        stack.Open(new TestPage(new PadLayer("page") { CoversWorld = true }));
        Assert.IsFalse(stack.OverWorld, "behind a page that covers the world the strips stay, unseen");
    }

    [TestMethod]
    public void The_hud_stands_with_the_world_and_a_choice_of_a_target_and_not_behind_a_window()
    {
        var port = new PadWorldPageTests.Port();
        var stack = new PadStack(PadOriginalPage.Pages(() => { }, new PadPageFrame(new NoPages()), new PadWorldPage(port, port, new PadGait(), () => PadGaitChoice.Tilt)));
        Assert.IsTrue(stack.ShowsHud);
        stack.Open(new TestPage(new PadLayer("menu")));
        Assert.IsTrue(stack.ShowsHud, "under a layer that leaves the world in view");
        stack.Open(new TestPage(new PadLayer("page") { CoversWorld = true }));
        Assert.IsFalse(stack.ShowsHud);
        foreach (var (mode, shows) in new[] { (InterfaceMode.SpellTarget, true), (InterfaceMode.FollowerOrder, true), (InterfaceMode.Inventory, false), (InterfaceMode.Dialog, false) })
        {
            stack.Follow(PadPages.Of(mode));
            Assert.AreEqual(shows, stack.ShowsHud, mode.ToString());
        }
        // The pane of spells lies in the strip, and the Fate Points window is one of the original's.
        foreach (var screen in new[] { PadPages.Spells, PadPages.Fate, PadPages.OutsidePanel })
        {
            stack.Follow(screen);
            Assert.IsFalse(stack.ShowsHud, screen);
        }
    }

    private sealed class NoPages : IPadPagesPort
    {
        public (PadOpening Opening, string Why) Open(PadTab tab) => (PadOpening.Refused, string.Empty);
        public void Close(PadTab tab) { }
        public string? Refusal => null;
        public bool SpellsShown => false;
        public double Seconds => 0;
        public double Measure(string text, double size, bool heavy) => 0;
    }
}
