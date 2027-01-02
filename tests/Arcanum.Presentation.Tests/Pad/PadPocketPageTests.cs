using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Skills;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Input.ControllerButtons;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The page of a picked pocket by the simulated pad: a question before each attempt with both chances, one attempt at a time, planting on the other side, and what is told of an attempt.</summary>
[TestClass]
public sealed class PadPocketPageTests
{
    // A pocket whose attempts wait until the test makes them.
    private sealed class Pocket : IPadPocketPort
    {
        public PadPageFrameTests.Game Game { get; } = new() { Window = PadPages.Of(InterfaceMode.Steal) };
        public List<(string Entity, int Units)> Theirs { get; } = [("watch", 0), ("coins", 340), ("hat", 0), ("key", 0), ("anvil", 0)];
        public List<AreaGridItem> Mine { get; } = [new("ring", 0, 1, 1, "ring"), new("arrows", 3, 1, 2, "arrows"), new("rock", 45, 1, 1, "rock")];
        public List<string> Orders { get; } = [];
        public bool Hidden { get; set; }
        public bool Open { get; set; } = true;
        public bool Trying { get; set; }
        public int? Points { get; set; }
        public int Opening => 1;
        public string Partner => "Nan";
        public IReadOnlyList<PadExchangeCompanion> Companions => [];
        public AreaInventoryView? View => !Open ? null : new([.. Mine.Select(thing => new AreaInventoryLine(thing.Entity, thing.Entity) { Units = thing.Entity == "arrows" ? 30 : 0 })], "nan", "Nan",
            [.. Theirs.Select(thing => new AreaInventoryLine(thing.Entity, thing.Entity) { Units = thing.Units })]) { Steal = true, Gold = 12, Grid = Mine, Doll = [new(EquipmentSlot.Helmet, null, null)], BodyDoll = [new(EquipmentSlot.Helmet, "hat", "hat")] };
        public AreaInventoryTexts Texts { get; } = AreaInventoryTexts.Project("test");
        public SessionItemType? TypeOf(string item) => item switch { "coins" => SessionItemType.Gold, "arrows" => SessionItemType.Ammo, _ => SessionItemType.Generic };
        public AreaItemDescription? Describe(string item, bool focused) => new(null, "The " + item, AreaMessageColour.White) { Lines = new(Weight: "Weight: 40 stone") };
        public void LookAway() { }
        public double Measure(string text, double size, bool heavy) => text.Length * size * .5;
        public AreaExchangeForecast? Forecast(string item, bool take) => new(item switch { "anvil" => SessionInsertVerdict.TooHeavy, "rock" => SessionInsertVerdict.NoRoom, _ => SessionInsertVerdict.Accepted });
        public IReadOnlyList<EquipmentSlot> WearSlots(string item) => item == "hat" ? [EquipmentSlot.Helmet] : [];
        public HashSet<string> Asked { get; } = [];
        public SessionActionChance? Chance(string item, PickPocketDirection direction)
        {
            Asked.Add($"{direction} {item}");
            return Hidden ? null : item == "key" ? new(null, GameSessionFailure.ItemTypeUnsupported)
                : new(direction == PickPocketDirection.Steal ? new(ActionChanceWord.Percent, item == "hat" ? 5 : 45) : new(ActionChanceWord.TooHard)) { Noticed = direction == PickPocketDirection.Steal ? new(ActionChanceWord.Percent, 12) : new(ActionChanceWord.Never) };
        }
        public void Order(PadExchangeOrder order, string item, Func<AreaInventoryView, AreaMoveAnswers, string> words, EquipmentSlot? slot = null)
        {
            Orders.Add($"{order} {item}");
            Trying = order != PadExchangeOrder.Arrange;
        }
        public void Turn(bool next) => Orders.Add("turn");
        public void Leave() { Orders.Add("leave"); Open = false; }
    }

    private static (Pocket Game, PadPocketPage Page, PadStack Stack, PadDriver Pad) Open(Action<Pocket>? set = null)
    {
        var game = new Pocket();
        set?.Invoke(game);
        var frame = new PadPageFrame(game.Game);
        PadStack stack = null!;
        var page = new PadPocketPage(game, frame, () => stack);
        stack = new(PadOriginalPage.Pages(() => { }, frame, page));
        stack.Follow(page.Layer.Id);
        return (game, page, stack, new PadDriver(stack).Wait(.05));
    }

    internal static IEnumerable<Func<PadScene>> Scenes()
    {
        yield return () =>
        {
            var (game, _, _, pad) = Open();
            return new("pocket", pad, () => string.Join(", ", game.Orders), () => { });
        };
        yield return () =>
        {
            var (game, _, _, pad) = Open();
            pad.Press(A).Wait(.5);
            Assert.AreEqual(typeof(PadQuestionPage), pad.Stack.Top.GetType());
            return new("question before an attempt", pad, () => string.Join(", ", game.Orders), () => { });
        };
    }

    private static PadElement The(IPadPage page, string id) => page.Elements().Single(element => element.Id == id);
    private static void Side(PadDriver pad, bool mine) => pad.Triggers(mine ? 0 : 1, mine ? 1 : 0).Wait(.05).Triggers(0, 0).Wait(.05);
    // In the window only one side stands there.
    private static void Go(PadStack stack, PadDriver pad, string id) { if (!stack.Top.Elements().Any(element => element.Id == id)) Side(pad, id.StartsWith("mine ", StringComparison.Ordinal)); stack.SetFocus(id); pad.Wait(.3); Assert.AreEqual(id, stack.Focus); }
    private static void Answer(PadStack stack, PadDriver pad, bool yes) { stack.SetFocus(yes ? PadQuestionPage.First : PadQuestionPage.Second); pad.Wait(.3).Press(A).Wait(.3); }

    [TestMethod]
    public void Every_state_of_the_screen_is_read_and_reached()
    {
        foreach (var set in new Action<Pocket>[] { _ => { }, game => game.Hidden = true, game => game.Trying = true, game => game.Theirs.Clear(), game => game.Mine.Clear() })
            Assert.AreEqual("", string.Join("; ", PadLayerCheck.Faults(Open(set).Page)));
    }

    [TestMethod]
    public void Each_attempt_is_asked_about_with_both_chances_and_the_harmless_answer_first()
    {
        var (game, page, stack, pad) = Open();
        Assert.AreEqual(("It works", "45%", .45, "You are noticed", "12%", .12), (The(page, PadPocketPage.Chance).Text, The(page, PadPocketPage.Chance).Detail, The(page, PadPocketPage.Chance + " scale").Part, The(page, PadPocketPage.Noticed).Text, The(page, PadPocketPage.Noticed).Detail, The(page, PadPocketPage.Noticed + " scale").Part));
        CollectionAssert.AreEqual(new[] { "45%", "45%", "worn, 5%", "cannot go", "too heavy" }, page.Elements().Where(element => element.Id.StartsWith("theirs ", StringComparison.Ordinal)).Select(element => element.Detail).ToArray());
        pad.Press(A).Wait(.3);
        Assert.IsInstanceOfType<PadQuestionPage>(stack.Top);
        Assert.AreEqual(PadQuestionPage.Second, stack.Focus);
        var text = The(stack.Top, "text").Text!;
        Assert.IsTrue(text.Contains("The chance: 45%", StringComparison.Ordinal) && text.Contains("To be noticed: 12%", StringComparison.Ordinal), text);
        pad.Press(A).Wait(.3);
        Assert.AreEqual((page, 0), (stack.Top, game.Orders.Count), "the harmless answer orders nothing");
        pad.Press(A).Wait(.3); Answer(stack, pad, yes: true);
        CollectionAssert.AreEqual(new[] { "Take watch" }, game.Orders);
    }

    [TestMethod]
    public void While_the_hero_tries_nothing_else_is_ordered_and_the_world_goes_on()
    {
        var (game, page, stack, pad) = Open();
        pad.Press(A).Wait(.3);
        Assert.IsTrue(stack.StopsWorld, "the question waits for its answer");
        Answer(stack, pad, yes: true);
        Assert.IsFalse(stack.StopsWorld, "the page lets the world go on");
        Assert.AreEqual("You are trying it", The(page, PadExchangePage.Answer).Text);
        foreach (var focus in new[] { "theirs hat", "mine ring" })
        {
            Go(stack, pad, focus);
            foreach (var button in new[] { A, X, Y }) pad.Press(button).Wait(.3);
            Assert.AreEqual((page, 1), (stack.Top, game.Orders.Count), focus);
        }
        // It did not work and nobody noticed: the same thing again.
        game.Trying = false;
        Go(stack, pad, "theirs watch");
        pad.Press(A).Wait(.3);
        Assert.AreEqual(PadQuestionPage.Second, stack.Focus, "also after an answer that tried");
        Answer(stack, pad, yes: true);
        CollectionAssert.AreEqual(new[] { "Take watch", "Take watch" }, game.Orders);
        pad.Press(B);
        Assert.AreEqual("leave", game.Orders[^1], "the way out stays open while he tries");
    }

    [TestMethod]
    public void The_other_side_plants_and_there_is_no_take_all()
    {
        var (game, page, stack, pad) = Open();
        Assert.IsFalse(page.Layer.Rows.Entries.Any(row => row.Button == Y));
        Go(stack, pad, "mine ring");
        Assert.AreEqual("Try to plant", page.Word(page.Layer.Rows.Entries.Single(row => row.Button == A), stack.Focus));
        pad.Press(A).Wait(.3);
        Assert.IsFalse(The(stack.Top, "text").Text!.Contains("fight", StringComparison.Ordinal), "nobody can notice it");
        Answer(stack, pad, yes: true);
        CollectionAssert.AreEqual(new[] { "Plant ring" }, game.Orders);
        CollectionAssert.AreEquivalent(new[] { "Plant ring" }, game.Asked.Where(asked => asked.StartsWith("Plant", StringComparison.Ordinal)).ToArray(), "of the bag only the thing in focus is asked for");
        game.Trying = false;
        pad.Press(X).Wait(.3);
        CollectionAssert.AreEqual(new[] { "do Try to plant", "do Put your bag in order" }, stack.Top.Elements().Where(element => element.TakesFocus).Select(element => element.Id).ToArray());
    }

    [TestMethod]
    public void What_cannot_go_takes_no_press_and_nothing_is_worn_on_the_way()
    {
        var (game, page, stack, pad) = Open();
        foreach (var (focus, why) in new[] { ("theirs key", "It cannot change hands"), ("theirs anvil", "Too heavy: you cannot carry that much more"), ("mine rock", "No room there for it") })
        {
            Go(stack, pad, focus);
            Assert.AreEqual(why, The(page, PadExchangePage.Answer).Text, focus);
            pad.Press(A).Wait(.3);
            Assert.AreEqual((page, 0), (stack.Top, game.Orders.Count), focus);
        }
        Go(stack, pad, "theirs hat");
        pad.Press(X).Wait(.3);
        Assert.AreEqual(page, stack.Top, "their things have no menu");
    }

    [TestMethod]
    public void The_original_rules_ask_without_a_chance()
    {
        var (game, page, stack, pad) = Open(game => game.Hidden = true);
        Assert.IsFalse(page.Elements().Any(element => (element.Text + element.Detail).Contains('%', StringComparison.Ordinal)));
        pad.Press(A).Wait(.3);
        Assert.AreEqual("One attempt.\nIf it is noticed, it may come to a fight.", The(stack.Top, "text").Text);
        Answer(stack, pad, yes: true);
        CollectionAssert.AreEqual(new[] { "Take watch" }, game.Orders);
    }

    [TestMethod]
    public void The_question_names_the_part_of_a_pile_and_the_points_of_a_round()
    {
        var (_, _, stack, pad) = Open(game => game.Points = 4);
        Go(stack, pad, "theirs coins");
        pad.Press(A).Wait(.3);
        Assert.StartsWith("One attempt, for 100 of 340. It takes 4 points, the way there more.\n", The(stack.Top, "text").Text!);
        Assert.AreEqual("One attempt, for 20 of 30.\nIf it is noticed, it may come to a fight.", PadPocketWords.Question(null, PickPocketItemKind.Ammunition, 30, null));
        Assert.AreEqual("One attempt.\nIf it is noticed, it may come to a fight.", PadPocketWords.Question(null, PickPocketItemKind.Gold, 100, null));
    }

    [TestMethod]
    public void What_came_of_an_attempt_is_told_in_plain_words()
    {
        SessionPickPocketResult Result(bool success, int moved, bool noticed = false, InventoryMutationResult? move = null, GameSessionFailure failure = GameSessionFailure.None) =>
            new(failure == GameSessionFailure.None ? GameSessionDisposition.Changed : GameSessionDisposition.Rejected, failure, null, new(new SkillCheck(0, 0, 50, success, 0, 50, false), new SkillDifficulty(0, 0, 0, 0, 0, 0, 0, 0, 0, 0), false), moved, move, null, noticed, null, false, default);
        InventoryMutationResult Refused(SessionInsertVerdict? verdict) => new(GameSessionDisposition.Rejected, GameSessionFailure.InsertRefused, null, verdict, default);
        string Told(SessionPickPocketResult? result, bool plant = false) => PadPocketWords.Outcome(result, plant, "Watch", "Nan");
        Assert.AreEqual("Nobody noticed: you took Watch", Told(Result(true, 1)));
        Assert.AreEqual("Nobody noticed: you took Watch (100)", Told(Result(true, 100)));
        Assert.AreEqual("Nobody noticed: you planted Watch", Told(Result(true, 1), plant: true));
        Assert.AreEqual("It did not work, and nobody noticed: Watch stays there", Told(Result(false, 0)));
        Assert.AreEqual("Nan noticed it: Watch stays with you", Told(Result(false, 0, noticed: true), plant: true));
        Assert.AreEqual("Nobody noticed, but Watch stays there: no room", Told(Result(true, 0, move: Refused(SessionInsertVerdict.NoRoom))));
        Assert.AreEqual("Nobody noticed, but Watch stays there: it cannot change hands", Told(Result(true, 0, move: Refused(null))));
        Assert.AreEqual("It is not your turn: nothing was tried", Told(Result(false, 0, failure: GameSessionFailure.PickPocketOutOfTurn)));
        Assert.AreEqual("Watch is no longer there", Told(Result(false, 0, failure: GameSessionFailure.ItemNotAvailable)));
        Assert.AreEqual("The attempt was not made: Watch stays there", Told(null));
        Assert.AreEqual("The attempt was not made: Watch stays there", Told(Result(false, 0, failure: GameSessionFailure.InvalidPickPocketVictim)));
    }

    [TestMethod]
    public void Planting_is_the_right_release_on_the_own_thing_and_only_in_a_pocket()
    {
        var release = PadExchangeReleases.Of(PadExchangeOrder.Plant, trade: false, "ring", null);
        Assert.IsTrue(release is { Kind: AreaInventoryDropKind.Plant, Quick: true, Held: { Entity: "ring", Partner: false } });
        Assert.IsNull(PadExchangeReleases.Of(PadExchangeOrder.Plant, trade: true, "ring", null));
    }
}
