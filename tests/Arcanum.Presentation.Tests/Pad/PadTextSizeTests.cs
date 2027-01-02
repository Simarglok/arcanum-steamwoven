using Arcanum.Input;
using Arcanum.Presentation.Pad;
using GamepadLab.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>Every layer at every size of the text and with both margins: the text is as large as it was chosen, none is cut or lies over another, all of it can be reached and nothing but a frame comes near the edge.</summary>
[TestClass]
public sealed class PadTextSizeTests
{
    private static readonly PadLook[] Looks = [.. from size in new[] { 1, 1.25, 1.5 } from television in new[] { false, true } select new PadLook(size, television)];

    internal static double Measure(string text, double size, bool heavy) => text.Length * size * .5;

    // The words of a page, each once, without what tells that a text goes on.
    private static IEnumerable<string> Words(IEnumerable<PadElement> elements) => elements.Where(element => !element.Hidden && !element.Id.EndsWith(" more", StringComparison.Ordinal))
        .SelectMany(element => (element.Text + " " + element.Detail + " " + element.Under).Split([' ', '\n'], StringSplitOptions.RemoveEmptyEntries));

    private static bool Cross(PadBox a, PadBox b) => a.X < b.Right - 1 && b.X < a.Right - 1 && a.Y < b.Bottom - 1 && b.Y < a.Bottom - 1;

    private static bool OnMap(PadElement element) => element.Kind is PadElementKind.Spot || element.Id.StartsWith("name ", StringComparison.Ordinal);

    /// <summary>What is wrong with the picture of one layer.</summary>
    internal static IEnumerable<string> Faults(IReadOnlyList<PadElement> elements, IReadOnlyList<PadElement> usual, PadLook look, bool covers)
    {
        PadElement[] shown = [.. elements.Where(element => !element.Hidden)];
        // On a page that covers the world no text gets a plate of its own.
        PadElement[] ground = covers ? [new("ground", PadElementKind.Panel, new(0, 0, PadPicture.Width, PadPicture.Height))] : [];
        var drawn = PadPicture.DrawHud([.. ground, .. shown], Measure).Where(mark => mark.Kind == PadMarkKind.Text && mark.Text.Length > 0).ToArray();
        // A name that was too long for its place before may still be.
        var before = PadPicture.DrawHud([.. ground, .. usual.Where(element => !element.Hidden)], Measure).Count(mark => mark.Kind == PadMarkKind.Text && mark.Text.EndsWith('…'));
        if (drawn.Where(mark => mark.Text.EndsWith('…')).ToArray() is var cut && cut.Length > before) yield return "cut: " + string.Join(" | ", cut.Select(mark => mark.Text));
        foreach (var mark in drawn.Where(mark => mark.Box.X < look.Side || mark.Box.Y < look.Edge || mark.Box.Right > PadPicture.Width - look.Side || mark.Box.Bottom > PadPicture.Height - look.Edge)) yield return $"over the edge: '{mark.Text}' {mark.Box}";
        foreach (var bar in shown.Where(element => element.Kind == PadElementKind.Scroll && (element.Box.X < look.Side || element.Box.Right > PadPicture.Width - look.Side))) yield return $"'{bar.Id}' lies over the edge";
        for (var i = 0; i < drawn.Length; i++)
            for (var j = i + 1; j < drawn.Length; j++)
                if (Cross(drawn[i].Box, drawn[j].Box) && covers) yield return $"'{drawn[i].Text}' lies over '{drawn[j].Text}'";
        var sizes = usual.Where(element => element.TextSize > 0 && !element.FitsPlace).GroupBy(element => element.Id).ToDictionary(group => group.Key, group => group.First().TextSize);
        foreach (var element in shown.Where(element => element.Text.Length > 0 && element.Strip is null && element.Kind != PadElementKind.Spot))
            if (sizes.TryGetValue(element.Id, out var size) && element.TextSize < size * look.Text - .01) yield return $"'{element.Id}' has {element.TextSize:0.#} of {size * look.Text:0.#}: '{element.Text}'";
        var under = usual.Where(element => element.Under.Length > 0).ToDictionary(element => element.Id, element => element.UnderSize);
        foreach (var element in shown.Where(element => element.Under.Length > 0 && element.UnderSize < under[element.Id] * look.Text - .01)) yield return $"'{element.Id}' has {element.UnderSize:0.#} under its name: '{element.Under}'";
        foreach (var element in shown.Where(element => element.TakesFocus && (element.Box.Width < 48 || element.Box.Height < 48))) yield return $"'{element.Id}' is too small for a finger";
    }

    /// <summary>Looks at the layer on top with the focus at each of the places, and scrolls what goes on. The look is the one of <see cref="TestLook"/>.</summary>
    /// <returns>How many pictures were looked at.</returns>
    private static int Look(PadDriver pad, PadLook look, IReadOnlyList<string?> places, Action<string> bad)
    {
        var (stack, seen, words, all) = (pad.Stack, 0, new HashSet<string>(), new HashSet<string>());
        var page = stack.Top;
        foreach (var place in places)
        {
            if (place is not null) stack.SetFocus(place);
            pad.Wait(.02);
            if (!ReferenceEquals(page, stack.Top)) break;
            var usual = page.Elements();
            var now = stack.Elements(page);
            seen++;
            foreach (var fault in Faults(now, usual, look, page.Layer.CoversWorld)) bad(fault);
            if (now.FirstOrDefault(element => element.Id == stack.Focus) is { Hidden: true }) bad("the focus is out of sight");
            // All of the text is there, after the right stick at the latest. A row with the focus elsewhere shows its own.
            words.UnionWith(Words(now));
            // With the focus at one place alone the rest of its column may be out of sight.
            all.UnionWith(Words(places.Count > 1 ? usual : usual.Where(element => element.Kind == PadElementKind.Reading)));
            var last = now;
            for (var i = 0; i < 400 && now.Any(element => element.Kind == PadElementKind.Scroll); i++)
            {
                stack.Step(new PadFrame(ControllerButtons.None) { RightStick = new Vec2(0, 1) }, PadHoldMode.Hold, .15);
                var next = stack.Elements(page);
                if (next.SequenceEqual(last)) break;
                words.UnionWith(Words(last = next));
                // Only where a text stands under the places does the stick leave the focus to read it; rows alone never move without it.
                foreach (var fault in Faults(next, usual, look, page.Layer.CoversWorld)) bad("after the right stick: " + fault);
                if (next.FirstOrDefault(element => element.Id == stack.Focus) is { Hidden: true } && !next.Any(element => element.Tap?.Action == PadGrowth.More)) bad("the right stick takes the focus out of sight");
            }
        }
        if (all.Where(word => !words.Contains(word) && !words.Any(part => part.Length > 2 && word.Contains(part, StringComparison.Ordinal))).ToArray() is { Length: > 0 } missing) bad("never seen: " + string.Join(" ", missing.Take(8)));
        return seen;
    }

    /// <summary>The layer on top as it is now, at the larger sizes of the text: for the installed texts, which the scenes here do not have.</summary>
    internal static void Larger(PadDriver pad, string where, List<string> faults, bool everyFocus = false)
    {
        foreach (var look in new[] { new PadLook(1.25, false), new PadLook(1.5, true) }) TestLook.With(look, () =>
        {
            pad.Stack.Type = () => new(look, Measure, GlyphFamily.Xbox);
            Look(pad, look, everyFocus ? [.. pad.Stack.Top.Elements().Where(element => element.TakesFocus).Select(element => element.Id)] : [pad.Stack.Focus], what => faults.Add($"{where} at {look.Text}: {what}"));
        });
        pad.Stack.Type = null;
        pad.Wait(.02);
    }

    private static IEnumerable<Func<PadScene>> Scenes() => [.. PadTwiceTests.Scenes(), PadTalkPageTests.Long, PadBagPageTests.Long, PadExchangePageTests.Long, PadTypingPageTests.Cyrillic];

    [TestMethod]
    public void Every_layer_shows_all_of_its_text_at_every_size_and_with_both_margins()
    {
        var (wrong, seen) = (new List<string>(), 0);
        foreach (var look in Looks) TestLook.With(look, () =>
        {
            foreach (var open in Scenes())
            {
                var scene = open();
                var stack = scene.Pad.Stack;
                stack.Type = () => new(look, Measure, GlyphFamily.Xbox);
                scene.Pad.Wait(.1);
                if (stack.Top.Layer.OriginalWindow) continue;
                void Bad(string what) => wrong.Add($"{look.Text} {(look.Television ? "television" : "screen")}, {scene.Name}, {stack.Focus}: {what}");
                seen += Look(scene.Pad, look, [.. stack.Top.Elements().Where(element => element.TakesFocus).Select(element => (string?)element.Id).DefaultIfEmpty(null).Take(40)], Bad);
                foreach (var pill in PadPicture.Pills(stack.Prompts(GlyphFamily.Xbox), Measure, look))
                    if (pill.Box.X < look.Side || pill.Box.Right > PadPicture.Width - look.Side) Bad($"the prompt '{pill.Words}' stands over the edge");
            }
        });
        Assert.AreEqual("", string.Join("\n", wrong.Distinct().Take(80)) + (wrong.Count > 0 ? $"\n{wrong.Distinct().Count()} faults" : ""));
        Assert.IsGreaterThan(400, seen);
    }

    // The line that says the text goes on is itself the finger's way to the rest, and at its end back to the start.
    [TestMethod]
    public void A_finger_on_the_line_under_a_text_shows_the_rest_of_it()
    {
        var found = 0;
        TestLook.With(new(1.5, false), () =>
        {
            foreach (var open in Scenes())
            {
                var scene = open();
                var stack = scene.Pad.Stack;
                stack.Type = () => new(new(1.5, false), Measure, GlyphFamily.Xbox);
                scene.Pad.Wait(.1);
                string[] Shown() => [.. Words(stack.Elements(stack.Top))];
                if (stack.Top.Layer.OriginalWindow || stack.Elements(stack.Top).FirstOrDefault(element => element.Tap?.Action == PadGrowth.More) is not { } more) continue;
                found++;
                var (page, first, turned) = (stack.Top, Shown(), 0);
                var finger = new PadFinger(scene.Pad);
                do { finger.Tap(more.Box.CentreX, more.Box.CentreY); turned++; Assert.IsFalse(turned == 1 && Shown().SequenceEqual(first), scene.Name + ": the finger moved nothing"); }
                while (!Shown().SequenceEqual(first) && turned < 40);
                Assert.AreSame(page, stack.Top);
                Assert.IsLessThan(40, turned, scene.Name + ": it never came back to the start");
            }
        });
        Assert.IsGreaterThan(0, found);
    }

    // The stick may leave the focus to read a text; any direction brings it back, and a layer opened again starts at its focus.
    [TestMethod]
    public void A_direction_and_a_new_look_at_the_layer_bring_the_focus_back()
    {
        var (left, opened) = (0, 0);
        TestLook.With(new(1.5, false), () =>
        {
            foreach (var open in Scenes()) foreach (var again in new[] { false, true })
            {
                var scene = open();
                var (stack, page) = (scene.Pad.Stack, scene.Pad.Stack.Top);
                stack.Type = () => new(new(1.5, false), Measure, GlyphFamily.Xbox);
                scene.Pad.Wait(.1);
                if (page.Layer.OriginalWindow || stack.Elements(page).All(element => element.Tap?.Action != PadGrowth.More)) continue;
                bool Lost() => stack.Focus is { } focus && stack.Elements(page).FirstOrDefault(element => element.Id == focus) is { Hidden: true };
                for (var i = 0; i < 100; i++) stack.Step(new PadFrame(ControllerButtons.None) { RightStick = new Vec2(0, 1) }, PadHoldMode.Hold, .15);
                if (!Lost()) continue;
                stack.Step(new(ControllerButtons.None), PadHoldMode.Hold, .15);
                if (!again) { left++; stack.Step(new(ControllerButtons.DpadLeft), PadHoldMode.Hold, .15); }
                else
                {
                    opened++;
                    if (ReferenceEquals(stack.Layers[0], page)) { stack.Follow(PadLayer.World); stack.Follow(page.Layer.Id); }
                    else { stack.Close(page.Layer.Id); stack.Open(page); }
                }
                Assert.AreSame(page, stack.Top);
                Assert.IsFalse(Lost(), $"{scene.Name}: the focus stays out of view, opened again {again}");
            }
        });
        Assert.IsGreaterThan(0, left);
        Assert.IsGreaterThan(0, opened);
    }

    // The plates of the HUD in a round and in calm play, with the slots.
    [TestMethod]
    public void The_hud_grows_with_its_text_and_its_plates_do_not_meet()
    {
        var round = PadHudTests.Full with { Points = 14, Order = [new("Virgil"), new("Magnus Shale"), new("Wolf"), new("Bandit Leader")], OrderMore = 3, Companions = [.. PadHudTests.Full.Companions.Take(5)] };
        var slots = new PadSlotsPageTests.Port();
        slots.Set[0] = new("Strength of Earth", "5 fatigue");
        var wrong = new List<string>();
        foreach (var look in Looks) TestLook.With(look, () =>
        {
            foreach (var (name, facts) in new[] { ("round", round), ("calm", round with { Order = [], OrderMore = 0, Fights = false, Points = null }) })
            {
                PadElement[] Of(PadLook of) => [.. PadHud.Elements(facts, ["You cannot carry that much more.", "The door is locked."], of.Widths(Measure), of), .. PadSlots.NearElements(slots)];
                var elements = Of(look);
                var marks = PadPicture.DrawHud(elements, Measure, look: look);
                var texts = marks.Where(mark => mark.Kind == PadMarkKind.Text).ToArray();
                void Bad(string what) => wrong.Add($"{look.Text} {name}: {what}");
                // At the usual size names of the order are cut already.
                if (look.Text > 1) foreach (var cut in texts.Where(mark => mark.Text.EndsWith('…') && !mark.Text.StartsWith("Magnus", StringComparison.Ordinal))) Bad("cut " + cut.Text);
                foreach (var text in texts.Where(mark => mark.Box.X < look.Side || mark.Box.Y < look.Edge || mark.Box.Right > PadPicture.Width - look.Side || mark.Box.Bottom > PadPicture.Height - look.Edge)) Bad($"over the edge {text.Text}");
                // Only the order of the turns may be a little smaller, where its line has no room for all the names, and the cost of the spells inside the plate of the fatigue.
                foreach (var text in texts.Where(mark => mark.Size < (elements.Any(element => element.Id.StartsWith("order", StringComparison.Ordinal) && mark.Text == element.Text) || mark.Text.StartsWith("Magnus", StringComparison.Ordinal) || mark.Text.EndsWith("/min", StringComparison.Ordinal) ? 22 : 22 * look.Text - .01))) Bad($"{text.Text} has {text.Size}");
                // The number in the corner of a slot has a ground of its own.
                bool Within(PadBox a, PadBox b) => a is { Width: < 90, Height: < 60 } && PadPicture.Holds(b, a);
                var plates = marks.Where(mark => mark.Kind == PadMarkKind.Fill && mark.Colour == PadPicture.Plate).Select(mark => mark.Box).ToArray();
                for (var i = 0; i < plates.Length; i++) for (var j = i + 1; j < plates.Length; j++) if (Cross(plates[i], plates[j]) && !Within(plates[i], plates[j]) && !Within(plates[j], plates[i])) Bad($"plates meet {plates[i]} {plates[j]}");
            }
        });
        Assert.AreEqual("", string.Join("\n", wrong.Distinct().Take(40)) + (wrong.Count > 0 ? "\n faults" : ""));
    }

    // The prompts, the notice beside them, the values, the messages, the slots, a round and a choice with the six more slots.
    [TestMethod]
    public void The_way_to_the_next_level_lies_under_everything_and_in_the_margin()
    {
        foreach (var look in Looks) TestLook.With(look, () =>
        {
            var (measure, port) = (look.Widths(Measure), new PadSlotsPageTests.Port());
            var facts = PadHudTests.Full with { Points = 14, Progress = 950, Companions = [.. PadHudTests.Full.Companions.Take(5)] };
            PadElement[] hud = [.. PadHud.Elements(facts, ["You cannot carry that much more.", "The door is locked."], measure, look), .. PadSlots.NearElements(port)];
            bool Of(PadElement element) => element.Role is "strip.lamp" or "strip.line";
            var (way, others, place) = (hud.Where(element => element.Role == "strip.lamp").ToArray(), hud.Where(element => !Of(element)).Select(element => element.Box).ToList(), PadHud.Strip(look));
            var name = look.ToString();
            Assert.HasCount(10, way);
            var line = hud.Single(element => element.Role == "strip.line").Box;
            Assert.IsTrue(line.Y == way[0].Box.Bottom + 4 && line.Bottom == place.Bottom - 4 && line.X == way[0].Box.X && Math.Abs(line.Right - way[^1].Box.Right) < .01, name + ": the line under the lamps");
            Assert.IsTrue(way[0].Box.X == place.X && Math.Abs(way[^1].Box.Right - place.Right) < .01 && way.All(element => element.Box.Y == place.Y + 4 && element.Box.Height == 12), name + ": from end to end");
            Assert.IsTrue(way.Skip(1).Select((element, i) => element.Box.X - way[i].Box.Right).All(gap => Math.Abs(gap - 33) < .01), name + ": each lamp stands by itself");
            Assert.IsFalse(hud.Any(element => element.Role == "strip" || element.Id == "experience"), name + ": nothing holds them together");
            Assert.IsTrue(way.All(one => way.All(other => one == other || !Cross(one.Box, other.Box))), name + ": over one another");
            Assert.IsTrue(place.X >= look.Side && place.Right <= PadPicture.Width - look.Side && place.Bottom <= PadPicture.Height - look.Edge, name + ": in the margin");
            Assert.AreEqual(PadPicture.Height - look.Edge, place.Bottom, name + ": along the lower edge");
            // What the layers over the HUD have there: the prompts with a long notice, and all the slots.
            var stack = new PadStack(new PadPages(screen => new PadOriginalPage(screen), new TestPage(new PadLayer(PadLayer.World, [PadLayer.Row("act", "Use", ControllerButtons.A), PadLayer.Row("back", "Back", ControllerButtons.B)]))));
            others.AddRange(PadSlots.FarElements(port, "Six more").Select(element => element.Box));
            others.AddRange(PadPicture.Pills(stack.Prompts(GlyphFamily.Xbox), Measure, look, 0, look.Raise).Select(pill => pill.Box));
            others.Add(new(PadPicture.PromptLine.X, PadPicture.NoticeTop(look, look.Raise), 800, PadPicture.PromptLine.Bottom - look.Raise - PadPicture.NoticeTop(look, look.Raise)));
            foreach (var other in others) Assert.IsTrue(other.Bottom <= place.Y, $"{name}: {other} reaches {place}");
            foreach (var (width, height) in new[] { (1920d, 1080d), (1280d, 800d) })
            {
                var (scale, _, y) = PadPicture.Place(width, height);
                Assert.IsTrue(y + place.Bottom * scale <= height - look.Edge * scale && way.All(element => element.Box.Height * scale >= 8), $"{name} at {width} x {height}");
            }
        });
    }

    // All of the play screen at once, in play and in the hero's own turn: the row of the active spells with its cost, the slots, the plate of a paper that is the target, the plate of one that was given, and the prompts.
    [TestMethod]
    public void Nothing_of_the_play_screen_covers_another_part_of_it()
    {
        var (wrong, both) = (new List<string>(), 0);
        foreach (var look in Looks) TestLook.With(look, () =>
        {
            var measure = look.Widths(Measure);
            foreach (var turn in new[] { false, true })
            foreach (var companions in new[] { 0, 5 })
            {
                var facts = PadHudTests.Full with { Progress = 950, Companions = [.. PadHudTests.Full.Companions.Take(companions)] };
                facts = turn ? facts with { Points = 14, Order = [new("Virgil"), new("Magnus Shale"), new("Wolf")] } : facts with { Points = null, Fights = false, Order = [] };
                var slots = new PadSlotsPageTests.Port();
                slots.Set[0] = new("Strength of Earth", "5 fatigue");
                PadElement[] hud = [.. PadHud.Elements(facts, ["The door is locked."], measure, look, family: GlyphFamily.Xbox), .. PadSlots.NearElements(slots)];
                var (world, _, page, pad) = PadTurnPageTests.Opened();
                if (!turn) pad.Stack.Follow(PadLayer.World);
                (world.Paper, world.Word, world.Given) = (true, new("Take", true), "A letter from Mr. Pettibone");
                var body = new PadBox(925, 430, 70, 120);
                world.KeepInView = [body, .. hud.Select(element => element.Box)];
                pad.Wait(.5);
                var shown = pad.Stack.Elements(pad.Stack.Top).Where(element => element.Kind != PadElementKind.Ring).ToArray();
                if (shown.Any(element => element.Id == "given")) both++;
                Assert.IsTrue(shown.Any(element => element.Id == "hold"), $"{look} the plate of the target, turn {turn}");
                // Parts that belong together are one group: the plate of the target, that of the given paper, the values, the slots.
                string Group(PadElement element) => element.Id.StartsWith("given", StringComparison.Ordinal) ? "given" : "target";
                var parts = hud.Select(element => (Group: "hud", element.Id, element.Box)).Concat(shown.Select(element => (Group: Group(element), element.Id, element.Box)))
                    .Concat(PadPicture.Pills(pad.Stack.Prompts(GlyphFamily.Xbox), Measure, look, PadHud.PromptsFrom(hud, look), look.Raise).Select(pill => (Group: "prompts", Id: pill.Words, pill.Box))).Append((Group: "body", Id: "body", Box: body)).ToArray();
                foreach (var a in parts) foreach (var b in parts) if (string.CompareOrdinal(a.Group, b.Group) < 0 && Cross(a.Box, b.Box)) wrong.Add($"{look}, turn {turn}, {companions}: {a.Group} {a.Id} {a.Box} and {b.Group} {b.Id} {b.Box}");
                // Inside the HUD: the row, the cost and the lines of health and fatigue.
                var active = hud.Where(element => element.Id.StartsWith("active", StringComparison.Ordinal)).ToArray();
                Assert.IsNotEmpty(active);
                foreach (var a in active.Where(element => element.Id != "active cost")) foreach (var b in hud.Except(active)) if (Cross(a.Box, b.Box)) wrong.Add($"{look}, turn {turn}, {companions}: {a.Id} {a.Box} and {b.Id} {b.Box}");
                foreach (var a in active) foreach (var b in active) if (string.CompareOrdinal(a.Id, b.Id) < 0 && Cross(a.Box, b.Box) && !PadPicture.Holds(a.Box, b.Box) && !PadPicture.Holds(b.Box, a.Box)) wrong.Add($"{look}: {a.Id} {a.Box} and {b.Id} {b.Box}");
                foreach (var (width, height) in new[] { (1920d, 1080d), (1280d, 800d) })
                {
                    var (scale, x, y) = PadPicture.Place(width, height);
                    foreach (var part in parts) if (x + part.Box.X * scale < 0 || y + part.Box.Y * scale < 0 || x + part.Box.Right * scale > width + .01 || y + part.Box.Bottom * scale > height + .01) wrong.Add($"{look}: {part.Id} leaves {width}x{height}");
                }
            }
        });
        Assert.AreEqual("", string.Join("\n", wrong.Distinct().Take(30)));
        Assert.IsGreaterThan(8, both, "the given paper found its place as a rule");
    }

    // What a choice asks and the line of the names stand over the HUD of a round, with a long name whose turn it is and the lamps of the points.
    [TestMethod]
    public void The_layers_over_the_world_leave_the_plates_of_the_hud_free()
    {
        var checkedPages = 0;
        foreach (var look in Looks) TestLook.With(look, () =>
        {
            var measure = look.Widths(Measure);
            foreach (var companions in new[] { 0, 1, 4, 6 })
            foreach (var turn in new[] { PadHudTests.Full with { Points = 14 }, PadHudTests.Full with { Points = null, Acting = "The Keeper of the Lighthouse" } })
            {
                var hud = PadHud.Elements(turn with { Companions = [.. turn.Companions.Take(companions)] }, [], measure, look).Where(element => element.Box.Y > PadPicture.Height / 2).ToArray();
                TestLook.Hud = [.. hud.Select(element => element.Box)];
                Assert.IsTrue(hud.Any(element => element.Id == "turn"));
                var near = PadSlots.NearElements(new PadSlotsPageTests.Port());
                foreach (var element in hud) Assert.IsFalse(near.Any(slot => Cross(slot.Box, element.Box)), $"{look.Text}: {element.Id} meets the slots");
                foreach (var open in PadChoicePageTests.Scenes().Concat(PadNamesPageTests.Scenes()))
                {
                    var scene = open();
                    scene.Pad.Stack.Type = () => new(look, Measure, GlyphFamily.Xbox);
                    scene.Pad.Wait(.1);
                    foreach (var element in scene.Pad.Stack.Elements(scene.Pad.Stack.Top).Where(element => element.Id is "asks" or "line"))
                    {
                        checkedPages++;
                        Assert.IsFalse(hud.Any(plate => Cross(plate.Box, element.Box)), $"{look.Text} {scene.Name}: {element.Id} {element.Box}, {companions} companions");
                    }
                }
            }
            TestLook.Hud = [];
        });
        Assert.IsGreaterThan(8, checkedPages);
    }

    // The foe close beside the hero in the middle, the HUD of a round and the slots around them.
    [TestMethod]
    public void The_plate_of_a_foe_is_as_large_as_it_can_stand_free()
    {
        var facts = PadHudTests.Full with { Points = 8, Companions = [], News = [] };
        var target = new PadWorldTarget(default, "Ailing Wolf", [("Takes", "5 of 8 points"), ("Chance", "41%"), ("Aimed at", "body"), ("Reaction: 0 (Hatred)", "Level: 1"), ("Health", "100%"), ("Fatigue", "100%")], new(1000, 456, 68, 68), new(985, 500, 98, 48));
        var sizes = new List<double>();
        foreach (var look in new[] { PadLook.Usual, new PadLook(1.25, false), new PadLook(1.5, false) }) TestLook.With(look, () =>
        {
            PadMeasure measure = look.Widths(Measure);
            PadBox[] keep = [new(925, 470, 70, 120), .. PadHud.Elements(facts, [], measure, look).Concat(PadSlots.NearElements(new PadSlotsPageTests.Port())).Select(element => element.Box)];
            var plate = new PadTargetPlate();
            IReadOnlyList<PadElement> Now() => [.. PadGrowth.Sized(plate.Elements(target, new("Attack", true), ControllerButtons.A, keep, new(32, 32, 1856, 930), GlyphFamily.Xbox, measure, look), false, new(look, Measure, GlyphFamily.Xbox))];
            var elements = Now();
            foreach (var element in elements) Assert.IsFalse(keep.Any(other => PadPlate.Meet(element.Box, other)), $"{look.Text}: {element.Id} {element.Box}");
            Assert.IsFalse(PadPicture.DrawHud(elements, Measure, look: look).Any(mark => mark.Text.EndsWith('…')), $"{look.Text}: cut");
            CollectionAssert.AreEqual(elements.ToArray(), Now().ToArray(), "it stands still");
            sizes.Add(elements.Single(element => element.Id == "line 1").TextSize);
        });
        Assert.AreEqual(22, sizes[0]);
        Assert.IsTrue(sizes[1] >= 22 && sizes[2] >= 22, string.Join(" ", sizes));
        Console.WriteLine("sizes " + string.Join(" ", sizes));
    }

    // The rule of the Steam Deck: 9 pixels at the least, 12 are advised.
    [TestMethod]
    public void At_1280_x_800_every_text_is_above_the_floor_of_the_rules()
    {
        var scale = PadPicture.Place(1280, 800).Scale;
        foreach (var open in Scenes())
            foreach (var mark in PadPicture.Draw(open().Pad.Stack, GlyphFamily.Xbox, PadHoldMode.Hold, Measure).Where(mark => mark.Text.Length > 0 && mark.Kind is PadMarkKind.Text or PadMarkKind.Sign))
                Assert.IsGreaterThanOrEqualTo(12, mark.Size * scale, mark.Text);
    }

    // At a size no player has the bags scroll too; there the cells are cut at the edge, and a thing that is cut keeps its frame.
    [TestMethod]
    public void The_cells_of_a_bag_are_drawn_at_every_size_also_while_they_scroll()
    {
        var (seen, scrolled, cut) = (0, 0, 0);
        foreach (var look in new[] { new PadLook(1.25, false), new PadLook(1.5, false), new PadLook(1.5, true), new PadLook(2.5, false) }) TestLook.With(look, () =>
        {
            foreach (var open in Scenes())
            {
                var scene = open();
                var stack = scene.Pad.Stack;
                stack.Type = () => new(look, Measure, GlyphFamily.Xbox);
                scene.Pad.Wait(.1);
                if (stack.Top.Elements().FirstOrDefault(element => element.Kind == PadElementKind.Grid) is not { } usual) continue;
                for (var i = 0; i < 12; i++)
                {
                    var what = $"{scene.Name} at {look.Text}, step {i}";
                    var now = stack.Elements(stack.Top);
                    var grid = now.SingleOrDefault(element => element.Kind == PadElementKind.Grid && element.Role is null);
                    Assert.IsNotNull(grid, what + ": no cells");
                    var whole = grid.WholeGrid ?? grid.Box;
                    Assert.AreEqual((usual.Box.Width, usual.Box.Height), (whole.Width, whole.Height), what + ": the cells keep their size");
                    var lines = PadPicture.DrawHud([grid], Measure).Where(mark => mark is { Kind: PadMarkKind.Fill, Box.Height: 2 }).Select(mark => mark.Box.Y + 1).ToArray();
                    var pitch = whole.Height / usual.Cells.Rows;
                    CollectionAssert.AreEqual(Enumerable.Range(0, usual.Cells.Rows + 1).Select(row => whole.Y + row * pitch).Where(y => y >= grid.Box.Y && y <= grid.Box.Bottom).ToArray(), lines, what);
                    Assert.IsGreaterThan(4, lines.Length, what);
                    seen++;
                    if (look.Text <= 1.5 && scene.Name.StartsWith("choice of a thing", StringComparison.Ordinal)) Assert.IsNull(grid.WholeGrid, what + ": the choice has room for the whole bag");
                    if (grid.WholeGrid is null) break;
                    scrolled++;
                    foreach (var thing in stack.Top.Elements().Where(element => element.Id.StartsWith("bag ", StringComparison.Ordinal)))
                        if (thing.Box.Y - usual.Box.Y + whole.Y is var y && y < grid.Box.Y - 1 && y + thing.Box.Height > grid.Box.Y + 4)
                        {
                            cut++;
                            Assert.IsTrue(now.Any(element => element.Id == thing.Id + " cut" && element.Box.Y == grid.Box.Y), $"{what}: the cells of {thing.Id} look empty");
                        }
                    stack.Step(new PadFrame(ControllerButtons.None) { RightStick = new Vec2(0, 1) }, PadHoldMode.Hold, .03);
                }
            }
        });
        Assert.IsGreaterThan(10, seen);
        Assert.IsGreaterThan(5, scrolled);
        Assert.IsGreaterThan(0, cut);
    }

    [TestMethod]
    public void The_usual_look_changes_nothing()
    {
        foreach (var open in PadTwiceTests.Scenes())
        {
            var stack = open().Pad.Stack;
            stack.Type = () => new(PadLook.Usual, Measure, GlyphFamily.Xbox);
            var usual = stack.Top.Elements();
            CollectionAssert.AreEqual(usual.ToArray(), stack.Elements(stack.Top).ToArray());
            Assert.IsTrue(usual.All(element => element is { Larger: 1, DetailBelow: false } or { Settled: true }));
        }
    }
}
