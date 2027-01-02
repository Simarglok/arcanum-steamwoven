using Arcanum.Simulation.Movement;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Session.Launcher;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The order of the turns (36, 37) and the points (38, 39) in every style: who stands there, what is seen before it is paid, what fits, and what moves.</summary>
[TestClass]
public sealed class PadHudRoundTests
{
    private static readonly string[] Orders = ["36", "36b", "37", "37a"], Points = ["38", "38b", "39"];
    private static readonly string[] Long = ["The Keeper of the Lighthouse", "Gilbert Bates the Elder", "Ailing Wolf", "Schuylers' Reanimated Guard"];

    private static double Measure(string text, double size, bool heavy) => PadTextSizeTests.Measure(text, size, heavy);

    private static PadHudRound Style(FightMark mark, string style, string theme = PadThemes.Wood) => new(FightMarksChoice.Workshop.With(mark, style), theme);

    private static PadFightTurn[] Fighters(params string[] names) => [.. names.Select(name => new PadFightTurn(name, name == "Hero", Picture: PadFaces.Of(name)))];

    private static PadHudFacts Facts(int points, int takes = 0, int way = 0, string? act = null, int most = 0) =>
        PadHudTests.Calm with { Fights = true, Points = points, Takes = takes, Way = way, Act = act, Most = most, Order = Fighters("Hero", "Wolf"), Date = "12/30/1885", Progress = 480 };

    private static IReadOnlyList<PadElement> Hud(PadHudFacts facts, PadHudRound round, PadLook? look = null) => PadHud.Elements(facts, ["The door is locked."], (look ?? PadLook.Usual).Widths(Measure), look, round);

    private static string Texts(IEnumerable<PadElement> elements, string id) => string.Join(" | ", elements.Where(element => element.Id.StartsWith(id, StringComparison.Ordinal) && (element.Text + element.Detail).Length > 0).Select(element => (element.Text + " " + element.Detail).Trim()));

    private static (string Places, bool Acts) Order(int count, int current, int hero, params int[] unseen) => PadFightOrder.Of(count, current, hero, at => !unseen.Contains(at)) is var (places, acts) ? (string.Join(" ", places), acts) : default;

    [TestMethod]
    public void The_order_begins_with_the_one_who_acts_and_one_who_is_not_seen_is_not_missed()
    {
        Assert.AreEqual(("2 3 0 1", true), Order(4, 2, 0));
        Assert.AreEqual(("0 1 3", true), Order(4, 0, 0, 2));
        Assert.AreEqual(("1 3 0", true), Order(4, 2, 0, 2), "the one before him keeps the turn: the same order as a moment ago");
        Assert.AreEqual(Order(4, 1, 0, 2), Order(4, 2, 0, 2), "nothing changes while the unseen one acts");
        Assert.AreEqual(("3 0", true), Order(4, 1, 0, 1, 2), "the hero is not told that it is his turn");
        Assert.AreEqual(("0", false), Order(3, 1, 0, 1, 2), "alone he stands there without a turn");
        Assert.AreEqual(("", false), Order(0, 0, -1));
        Assert.AreEqual(("", false), Order(2, 0, -1, 0, 1));
        // Over a whole round no count and no gap tells of the one who is not seen.
        for (var current = 0; current < 6; current++) Assert.AreEqual(5, PadFightOrder.Of(6, current, 0, at => at != 4).Places.Count);
    }

    private sealed class Field(CellCoord here, params string[] others) : ISessionCombatWorld
    {
        public IReadOnlyList<SessionCombatCandidate> ScanCombatants(SessionMapId map) => [new(SessionCombatant.Hero, new(0, 0)), .. others.Select((other, i) => new SessionCombatCandidate(SessionCombatant.Critter(other), here))];
        public SessionCombatantFacts? CombatantFacts(SessionMapId map, string entity) => new() { Speed = 7, Life = new() };
    }

    [TestMethod]
    public void Only_who_stands_open_on_the_screen_or_in_the_hero_s_sight_is_seen()
    {
        Assert.IsTrue(PadFightOrder.Sees(true, false) && PadFightOrder.Sees(true, null) && PadFightOrder.Sees(false, true));
        Assert.IsFalse(PadFightOrder.Sees(false, false), "behind a wall, wherever the camera is");
        Assert.IsFalse(PadFightOrder.Sees(false, null), "nobody knows, as of one that prowls");
    }

    [TestMethod]
    public void A_running_round_is_read_with_those_the_player_sees_and_the_option_hides_the_order()
    {
        using var session = Arcanum.World.Tests.ConversationSessionFixture.CreateWithHero();
        session.SelectRules(RuleMode.Steamwoven);
        PadHudFacts Read(params string[] unseen) => PadHudFacts.Read(session, new(3, BarCounterRules.GoldIcon), new(), [], who => who.Entity ?? "Hero", _ => "", sees: who => !unseen.Contains(who.Entity), picture: who => PadFaces.Of(who.Entity ?? "hero"))!;
        Assert.IsEmpty(Read().Order, "no round");
        string[] others = [.. Enumerable.Range(1, 11).Select(i => "npc:" + i)];
        Assert.AreEqual(GameSessionDisposition.Changed, session.StartCombatRound(session.Version, new Field(session.QueryActor().Cell, others)).Disposition);
        var round = session.QueryCombatRound()!;
        Assert.HasCount(12, round.Participants);
        string[] known = [.. Enumerable.Range(0, 12).Select(i => round.Participants[(round.Current + i) % 12].Entity ?? "Hero")];
        var all = Read();
        Assert.AreEqual((string.Join(" ", known.Take(4)), 8), (string.Join(" ", all.Order.Select(one => one.Name)), all.OrderMore));
        Assert.AreEqual(PadFaces.Of(known[1]), all.Order[1].Picture);
        var without = Read(known[1]);
        Assert.AreEqual((string.Join(" ", known.Take(5).Where((_, i) => i != 1)), 7), (string.Join(" ", without.Order.Select(one => one.Name)), without.OrderMore), "he is not counted either");
        session.SelectRules(RuleMode.Original);
        Assert.IsTrue(session.Rules.Interface.TurnOrderListHidden);
        Assert.AreEqual((0, 0), (Read().Order.Count, Read().OrderMore));
    }

    [TestMethod]
    public void Every_order_names_who_acts_and_who_follows_with_his_picture_and_has_no_lamp()
    {
        foreach (var style in Orders)
        {
            var facts = PadHudTests.Calm with { Acting = "Ailing Wolf", Order = Fighters("Ailing Wolf", "Bandit", "Hero", "Virgil"), OrderMore = 8 };
            var hud = Hud(facts, Style(FightMark.Order, style));
            var names = hud.Where(element => element.Id.StartsWith("order", StringComparison.Ordinal) && element.Id.EndsWith(" name", StringComparison.Ordinal)).Select(element => element.Text + element.Detail);
            Assert.AreEqual("Ailing Wolf, Bandit, You, Virgil", string.Join(", ", names), style);
            StringAssert.Contains(Texts(hud, "order more"), "+8", style);
            var faces = hud.Where(element => element.Kind == PadElementKind.Face).ToArray();
            Assert.HasCount(style is "36" or "37a" ? 4 : 1, faces, style);
            Assert.AreEqual(("Ailing Wolf", 69), PadFaces.Read(faces[0].Picture!), style);
            Assert.AreEqual(69, faces[0].Box.Width, style);
            Assert.AreEqual("order 1 name", hud.Single(element => element.Marked).Id, style);
            Assert.IsFalse(hud.Any(element => element.Id.StartsWith("order", StringComparison.Ordinal) && element.Role?.StartsWith("lamp", StringComparison.Ordinal) == true), style);
            // In the hero's turn and where he stands alone.
            var mine = Hud(facts with { Acting = null, Points = 5, Order = Fighters("Hero", "Wolf"), OrderMore = 0 }, Style(FightMark.Order, style));
            Assert.AreEqual(style[..2] == "36" ? "Your turn" : "You", mine.Single(element => element.Id == "order 1 name").Text, style);
            Assert.IsFalse(mine.Any(element => element.Id.StartsWith("order more", StringComparison.Ordinal)), style);
            var alone = Hud(facts with { Acting = "", Order = Fighters("Hero"), OrderMore = 0, OrderActs = false }, Style(FightMark.Order, style));
            Assert.IsFalse(alone.Any(element => element.Marked || element.Text is "Your turn" or "Now"), style);
            Assert.AreEqual("Not your turn", Texts(alone, "turn words"), style);
        }
        Assert.IsFalse(Hud(PadHudTests.Calm with { Points = 5 }, PadHudRound.Usual).Any(element => element.Id.StartsWith("order", StringComparison.Ordinal)), "an order that is hidden has nothing");
    }

    // The name of the one who acts is drawn heavy and is measured so.
    [TestMethod]
    public void A_name_is_cut_only_where_the_line_has_no_room()
    {
        foreach (var style in Orders)
        {
            string[] Cut(params string[] names) => [.. PadPicture.DrawHud(Hud(PadHudTests.Calm with { Acting = names[0], Order = Fighters(names) }, Style(FightMark.Order, style)), Measure).Where(mark => mark.Kind == PadMarkKind.Text && mark.Text.EndsWith('…')).Select(mark => mark.Text)];
            Assert.IsEmpty(Cut("Ailing Wolf", "Bandit", "Virgil", "Grey Wolf"), style);
            Assert.IsEmpty(Cut("Gilbert Bates", "Hero"), style);
            Assert.IsFalse(Cut(Long).Any(name => name.StartsWith("Ailing", StringComparison.Ordinal)), style + ": the short ones stay whole");
            Assert.IsEmpty(Cut(Long).Where(name => name.Length <= 10), style + ": of a long one enough stays to know him by: " + string.Join(" | ", Cut(Long)));
        }
        // With the largest letters one stands less in the line, and is counted.
        foreach (var style in (string[])["36", "36b"])
        {
            var hud = Hud(Facts(16) with { Fate = new(100, 0b101), Order = Fighters(Long), OrderMore = 8 }, Style(FightMark.Order, style), new(1.5));
            Assert.AreEqual(12, hud.Count(element => element.Id is ['o', 'r', 'd', 'e', 'r', ' ', _, ' ', 'n', 'a', 'm', 'e']) + int.Parse(hud.Single(element => element.Id == "order more number").Text, System.Globalization.CultureInfo.InvariantCulture), style);
            Assert.IsTrue(hud.Count(element => element.Kind == PadElementKind.Panel && element.Id.StartsWith("order", StringComparison.Ordinal)) < (style == "36" ? 5 : 6), style);
        }
    }

    [TestMethod]
    public void The_panel_says_who_acts_or_that_it_is_not_your_turn_but_cuts_no_name_the_order_shows()
    {
        foreach (var style in Points)
        {
            string Said(string who, params string[] order) => Texts(Hud(PadHudTests.Calm with { Acting = who, Cue = 0, Order = Fighters(order) }, Style(FightMark.Points, style)), "turn words");
            Assert.AreEqual("Bandit acts", Said("Bandit", "Bandit", "Hero"), style);
            Assert.AreEqual("Not your turn", Said("Schuylers' Reanimated Guard of the Cellar", "Schuylers' Reanimated Guard of the Cellar", "Hero"), style);
            Assert.AreEqual("Schuylers' Reanimated Guard of the Cellar acts", Said("Schuylers' Reanimated Guard of the Cellar"), style + ": without the order the name is told");
        }
    }

    [TestMethod]
    public void Long_names_twelve_fighters_and_sixteen_points_fit_in_every_size()
    {
        static bool Cross(PadBox a, PadBox b) => a.X < b.Right - .01 && b.X < a.Right - .01 && a.Y < b.Bottom - .01 && b.Y < a.Bottom - .01;
        var wrong = new List<string>();
        foreach (var text in new[] { 1, 1.25, 1.5 }) foreach (var theme in PadThemes.All) foreach (var (order, points) in Orders.SelectMany(order => Points.Select(points => (order, points))))
            foreach (var (points1, takes, way) in new[] { (16, 0, 0), (16, 12, 10), (16, 20, 18), (0, 0, 0), (-1, 0, 0) })
            {
                var (look, round) = (new PadLook(text), new PadHudRound(FightMarksChoice.Workshop.With(FightMark.Order, order).With(FightMark.Points, points), theme));
                var facts = Facts(points1, takes, way, "Strike", 16) with { Order = Fighters(Long), OrderMore = 8 };
                if (points1 < 0) facts = facts with { Points = null, Acting = Long[0], Cue = 19 };
                var hud = Hud(facts, round, look);
                var marks = PadPicture.DrawHud(hud, Measure, look: look, kit: PadKitTests.Kit(theme));
                void Bad(string what) => wrong.Add($"{text} {order} {points} {points1}/{takes}: {what}");
                var panels = hud.Where(element => element.Kind == PadElementKind.Panel && (element.Id.StartsWith("order", StringComparison.Ordinal) || element.Id is "turn" or "health" or "fatigue") || element.Id is "clock" or "fate" || element.Id.StartsWith("message", StringComparison.Ordinal)).ToArray();
                foreach (var (one, i) in panels.Select((one, i) => (one, i))) foreach (var other in panels.Skip(i + 1)) if (Cross(one.Box, other.Box)) Bad($"{one.Id} meets {other.Id}");
                if (panels.Single(panel => panel.Id == "turn").Box.Right > PadSlots.X - 12) Bad("the panel of the turn meets the slots");
                // Everything of the order and of the points lies in its own panel, and no text over another.
                foreach (var element in hud.Where(element => element.OnPlate || element.Kind == PadElementKind.Block || element.Id.StartsWith("lamp", StringComparison.Ordinal) || element.Id == "turn words"))
                    if (!panels.Any(panel => PadPicture.Holds(new(panel.Box.X - .01, panel.Box.Y - .01, panel.Box.Width + .02, panel.Box.Height + .02), element.Kind == PadElementKind.Label ? element.Box with { Y = element.Box.CentreY - 11, Height = 22 } : element.Box))) Bad($"{element.Id} {element.Box} lies outside");
                var words = marks.Where(mark => mark.Kind == PadMarkKind.Text).ToArray();
                for (var i = 0; i < words.Length; i++) for (var j = i + 1; j < words.Length; j++) if (Cross(words[i].Box, words[j].Box)) Bad($"'{words[i].Text}' over '{words[j].Text}'");
                foreach (var word in words.Where(word => word.Size < 22)) Bad($"{word.Text} has {word.Size}");
                // Only names may be cut, and never to nothing.
                foreach (var word in words.Where(word => word.Text.EndsWith('…'))) if (word.Text.Length < 5 || !Long.Any(name => name.StartsWith(word.Text[..^1], StringComparison.Ordinal))) Bad($"cut {word.Text}");
            }
        Assert.AreEqual("", string.Join("\n", wrong.Distinct().Take(30)));
    }

    private static string Row(IReadOnlyList<ActionPointLamp> states) => string.Concat(states.Select(state => state switch { ActionPointLamp.Left => 'G', ActionPointLamp.Cost => 'O', ActionPointLamp.Shortfall => 'R', _ => '.' }));

    [TestMethod]
    public void The_hero_has_a_lamp_for_each_of_his_own_points()
    {
        Assert.AreEqual("GGOO...", Row(new PadTurnLamps(4, 2) { Most = 7 }.OwnStates), "left, planned, spent");
        Assert.AreEqual("GGOO", Row(new PadTurnLamps(4, 2).OwnStates), "what he began with is not known");
        Assert.AreEqual("OOOORRRR", Row(new PadTurnLamps(4, 8) { Most = 7 }.OwnStates), "what is missing has its places too");
        Assert.AreEqual(20, new PadTurnLamps(60, 2) { Most = 60 }.OwnStates.Count);
        Assert.AreEqual(".......", Row(new PadTurnLamps(0, 3) { Most = 7 }.OwnStates));
        for (var step = 0; step < 40; step++) Assert.AreEqual((7, 3), (new PadTurnLamps(0, 0, step) { Most = 7 }.OwnStates.Count, new PadTurnLamps(0, 0, step) { Most = 7 }.OwnStates.Count(lamp => lamp == ActionPointLamp.Left)));
        var lamps = Hud(Facts(4, 2, 2, most: 7), Style(FightMark.Points, "38b")).Where(element => element.Role?.StartsWith("lamp.large", StringComparison.Ordinal) == true).ToArray();
        Assert.AreEqual((7, 30d), (lamps.Count(element => element.Kind == PadElementKind.Gauge), lamps.First(element => element.Kind == PadElementKind.Gauge).Box.Width));
        Assert.AreEqual((5, 1), (lamps.Count(element => element.Role == "lamp.large.joint"), lamps.Count(element => element.Role == "lamp.large.cross")));
        foreach (var theme in PadThemes.All)
        {
            var marks = PadPicture.DrawHud(lamps, Measure, kit: PadKitTests.Kit(theme));
            Assert.IsTrue(marks.All(mark => mark is { Kind: PadMarkKind.Part, Part.Stretch: PadStretch.Fit }), theme);
            Assert.AreEqual("2 2 2", $"{marks.Count(mark => mark.Text == "lamp.large")} {marks.Count(mark => mark.Text == "lamp.large.cost")} {marks.Count(mark => mark.Text == "lamp.large.light")}", theme);
        }
    }

    [TestMethod]
    public void The_adding_machine_tells_what_there_is_what_it_takes_and_what_is_left()
    {
        string Told(PadHudFacts facts) => Texts(Hud(facts, Style(FightMark.Points, "39")), "points");
        Assert.AreEqual("7 | −3 move | −2 strike | 2 AP", Told(Facts(7, 5, 3, "Strike")));
        Assert.AreEqual("7 | points | 7 AP", Told(Facts(7)));
        Assert.AreEqual("4 | −6 move | 2 short", Told(Facts(4, 6, 6)));
        int Lines(PadHudFacts facts) => Hud(facts, Style(FightMark.Points, "39")).Count(element => element.Id.StartsWith("points light", StringComparison.Ordinal));
        Assert.AreEqual(1, Lines(Facts(7, 5, 3)));
        Assert.IsGreaterThan(3, Lines(Facts(4, 6, 6)), "what is missing has a broken line, not only another colour");
        var ticks = Hud(PadHudTests.Calm with { Acting = "Ailing Wolf", Cue = 3 }, Style(FightMark.Points, "39")).Where(element => element.Id.StartsWith("tick", StringComparison.Ordinal)).ToArray();
        Assert.AreEqual((20, 2), (ticks.Length, ticks.Select(tick => tick.Colour).Distinct().Count()));
    }

    [TestMethod]
    public void The_first_frame_has_every_word_picture_and_lamp_at_its_place_and_only_light_and_plates_move()
    {
        foreach (var order in Orders) foreach (var points in Points) foreach (var motion in Enum.GetValues<FightMarksMotion>())
        {
            var choice = (FightMarksChoice.Workshop with { Motion = motion }).With(FightMark.Order, order).With(FightMark.Points, points);
            var tracks = new PadHudRoundTracks();
            var name = $"{order} {points} {motion}";
            (string, PadBox, string, string)[] Still(IEnumerable<PadElement> hud) => [.. hud.Where(element => element.Kind is PadElementKind.Label or PadElementKind.Face || element.Kind == PadElementKind.Gauge && element.Id.Split(' ').Length == 2).Select(element => (element.Id, element.Box, element.Text, element.Detail))];
            IReadOnlyList<PadElement> At(PadHudFacts facts, double time) => Hud(facts, tracks.Step(facts, choice, PadThemes.Wood, time));
            var (first, second) = (Facts(7), Facts(7, 3, 3));
            CollectionAssert.AreEqual(Still(Hud(first, new(choice, PadThemes.Wood))), Still(At(first, 1000)), name + ": it opens");
            Assert.AreEqual(motion != FightMarksMotion.Off, tracks.Moves, name);
            At(first, 1500);
            Assert.IsFalse(tracks.Moves, name + ": at rest nothing is drawn anew");
            CollectionAssert.AreEqual(Still(Hud(second, new(choice, PadThemes.Wood))), Still(At(second, 2000)), name + ": another plan");
            Assert.AreEqual(motion == FightMarksMotion.Full, tracks.Moves, name);
            var middle = At(second, 2030);
            if (motion == FightMarksMotion.Full && points != "39") Assert.AreEqual(3, middle.Count(element => element.Id.EndsWith(" before", StringComparison.Ordinal) && element.Strength is > 0 and < 1), name + ": what is planned goes from green to orange");
            if (motion == FightMarksMotion.Full && points == "39") Assert.IsTrue(middle.Any(element => element.Id.StartsWith("points gleam", StringComparison.Ordinal)), name);
            Assert.IsFalse(At(second, 2200).Any(element => element.Id.EndsWith(" before", StringComparison.Ordinal) || element.Id.StartsWith("points gleam", StringComparison.Ordinal) || element.Strength < 1), name);
            // Another one acts: the plates slide under what stands still.
            var other = Facts(7) with { Points = null, Acting = "Wolf", Order = Fighters("Wolf", "Hero") };
            CollectionAssert.AreEqual(Still(Hud(other, new(choice, PadThemes.Wood))), Still(At(other, 3000)), name + ": another acts");
            At(other, 3400); At(other with { Cue = 4 }, 3500);
            Assert.IsFalse(tracks.Moves, name + ": the running lights are no accent");
        }
    }

    // A sprite: a clear picture with a body of one colour in a box of it.
    private static byte[] Sprite(int width, int height, params (int X, int Y, int Wide, int High)[] bodies)
    {
        var rgba = new byte[4 * width * height];
        foreach (var (x, y, wide, high) in bodies) for (var j = y; j < y + high; j++) for (var i = x; i < x + wide; i++) new byte[] { 40, 90, 160, 255 }.CopyTo(rgba, 4 * (j * width + i));
        return rgba;
    }

    [TestMethod]
    public void The_picture_of_a_creature_is_its_head_and_of_a_low_one_nearly_all_of_it()
    {
        Assert.AreEqual((14, 8, 34), PadFaces.Cut(Sprite(64, 100, (20, 11, 24, 80)), 64, 100), "head and shoulders of one who stands");
        // A wolf with its head at the left end, higher than its back.
        var low = PadFaces.Cut(Sprite(60, 40, (4, 8, 10, 24), (4, 14, 44, 18)), 60, 40)!.Value;
        Assert.AreEqual((4, 37), (low.X, low.Side));
        Assert.IsTrue(low.Y <= 8 && low.Y + low.Side >= 32, "all its height");
        Assert.IsNull(PadFaces.Cut(Sprite(8, 8), 8, 8));
        foreach (var theme in PadThemes.All)
        {
            var painted = PadFaces.Paint(Sprite(64, 100, (20, 11, 24, 80)), 64, 100, 46, theme)!;
            Assert.AreEqual((4 * 46 * 46, true), (painted.Length, Enumerable.Range(0, 46 * 46).All(i => painted[4 * i + 3] == 255)));
            var (middle, corner) = (4 * (30 * 46 + 23), 0);
            Assert.IsTrue(painted[middle + 2] > painted[middle] + 40 && painted[corner] < 60, $"{theme}: his colours before a dark ground");
        }
        Assert.IsNull(PadFaces.Paint(Sprite(8, 8), 8, 8, 46, PadThemes.Wood));
        Assert.AreEqual(("npc a/b", 42), PadFaces.Read(PadFaces.Sized(PadFaces.Of("npc a/b"), 42)));
        Assert.IsNull(PadFaces.Read("item:12"));
    }
}
