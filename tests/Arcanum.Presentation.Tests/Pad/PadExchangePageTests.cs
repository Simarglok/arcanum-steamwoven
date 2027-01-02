using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Input.ControllerButtons;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The exchange screen by the simulated pad: the two sides and their focus, moving one and all, the free place and the reasons, the companions, and the look into a container.</summary>
[TestClass]
public sealed class PadExchangePageTests
{
    // Two sides that change hands as the open window does it.
    private sealed class Exchange : IPadExchangePort
    {
        public PadPageFrame Frame { get; set; } = null!;
        public AreaMoveAnswers Answers { get; } = new();
        public PadPageFrameTests.Game Game { get; } = new() { Window = PadPages.Of(InterfaceMode.Loot) };
        public List<(string Entity, int Units)> Theirs { get; } = [("axe", 0), ("coins", 40), ("helmet", 0), ("anvil", 0)];
        public List<AreaGridItem> Mine { get; } = [new("sword", 0, 1, 4, "sword"), new("arrows", 3, 1, 2, "arrows"), new("ring", 45, 1, 1, "ring")];
        public Dictionary<(string, bool), SessionInsertVerdict> Refused { get; } = new() { [("anvil", true)] = SessionInsertVerdict.TooHeavy };
        public List<string> Orders { get; } = [];
        public bool Contents { get; set; }
        public bool Open { get; set; } = true;
        public string Article { get; set; } = "The ";
        public int Opening { get; set; } = 1;
        public string Partner => "Chest";
        public string Holder { get; set; } = "chest";
        public IReadOnlyList<PadExchangeCompanion> Companions { get; set; } = [];

        public AreaInventoryView? View => !Open ? null : new([.. Mine.Select(thing => new AreaInventoryLine(thing.Entity, thing.Entity) { Units = thing.Entity == "arrows" ? 30 : 0 })], Holder, Partner,
            [.. Theirs.Select(thing => new AreaInventoryLine(thing.Entity, thing.Entity) { Units = thing.Units })])
        {
            Contents = Contents, Gold = 12, Grid = Mine, Doll = [new(EquipmentSlot.Helmet, "cap", "cap"), new(EquipmentSlot.Weapon, null, null)], BodyDoll = [new(EquipmentSlot.Helmet, "helmet", "helmet")],
        };
        public AreaInventoryTexts Texts { get; } = AreaInventoryTexts.Project("test");
        public HashSet<string> Papers { get; } = [];
        public SessionItemType? TypeOf(string item) => Papers.Contains(item) ? SessionItemType.Written : SessionItemType.Generic;
        public AreaItemDescription? Describe(string item, bool focused) => new(null, Article + item, AreaMessageColour.White) { Lines = new(Weight: "Weight: 40 stone") };
        public void LookAway() { }
        public double Measure(string text, double size, bool heavy) => text.Length * size * .5;
        public AreaExchangeForecast? Forecast(string item, bool take) => Refused.TryGetValue((item, take), out var why) ? new(why) : !take ? new(SessionInsertVerdict.Accepted)
            : item == "coins" ? new(SessionInsertVerdict.Accepted, Joins: true) : new(SessionInsertVerdict.Accepted, new InventoryGridItem(57, 2, 3));
        public IReadOnlyList<EquipmentSlot> WearSlots(string item) => item == "helmet" ? [EquipmentSlot.Helmet] : item == "axe" ? [EquipmentSlot.Weapon] : [];
        public void Order(PadExchangeOrder order, string item, Func<AreaInventoryView, AreaMoveAnswers, string> words, EquipmentSlot? slot = null)
        {
            Orders.Add($"{order} {item} {slot}".Trim());
            if (order is PadExchangeOrder.Take or PadExchangeOrder.TakeAndRead or PadExchangeOrder.Wear) Theirs.RemoveAll(thing => thing.Entity == item);
            if (order is PadExchangeOrder.Take or PadExchangeOrder.TakeAndRead) Mine.Add(new(item, 57, 2, 3, item));
            if (order == PadExchangeOrder.Give) { Mine.RemoveAll(thing => thing.Entity == item); Theirs.Add((item, 0)); }
            if (order == PadExchangeOrder.TakeAll) Theirs.RemoveAll(thing => !Refused.ContainsKey((thing.Entity, true)));
            Frame.Tell(words(View!, Answers));
        }
        public void Turn(bool next) => Orders.Add(next ? "next" : "before");
        public void Leave() { Orders.Add("leave"); Open = false; }
    }

    private static (Exchange Game, PadExchangePage Page, PadStack Stack, PadDriver Pad, PadPageFrame Frame) Open(bool companions = false, Action<Exchange>? set = null)
    {
        var game = new Exchange();
        if (companions) game.Companions = [new("chest", "Ada", true), new("b", "Ben", false), new("c", "Cy", true)];
        set?.Invoke(game);
        var frame = game.Frame = new PadPageFrame(game.Game);
        PadStack stack = null!;
        var page = new PadExchangePage(game, frame, companions, () => stack);
        stack = new(PadOriginalPage.Pages(() => { }, frame, page));
        stack.Follow(page.Layer.Id);
        return (game, page, stack, new PadDriver(stack).Wait(.05), frame);
    }

    internal static PadScene Long()
    {
        var (game, _, _, pad, _) = Open(set: game => { game.Article = "Magnificently Engraved Dwarven Ceremonial "; game.Theirs.AddRange(Enumerable.Range(1, 14).Select(i => ($"thing {i}", 0))); });
        return new("long names in a chest", pad, () => string.Join(", ", game.Orders), () => { });
    }

    internal static IEnumerable<Func<PadScene>> Scenes()
    {
        PadScene Scene(string name, bool companions, Action<PadStack, PadDriver>? begin = null)
        {
            var (game, page, stack, pad, _) = Open(companions);
            begin?.Invoke(stack, pad);
            return new(name, pad, () => string.Join(", ", game.Orders), () => stack.Follow(page.Layer.Id));
        }
        yield return () => Scene("search", companions: false);
        yield return () => Scene("belongings", companions: true);
        yield return () => Scene("menu of their thing", companions: false, (stack, pad) => { Go(stack, pad, "theirs helmet"); pad.Press(X).Wait(.5); });
    }

    private static void Side(PadDriver pad, bool mine) => pad.Triggers(mine ? 0 : 1, mine ? 1 : 0).Wait(.05).Triggers(0, 0).Wait(.05);
    private static PadElement The(IPadPage page, string id) => page.Elements().Single(element => element.Id == id);
    // In the window only one side stands there.
    private static void Go(PadStack stack, PadDriver pad, string id) { if (!stack.Top.Elements().Any(element => element.Id == id)) Side(pad, id.StartsWith("mine ", StringComparison.Ordinal)); stack.SetFocus(id); pad.Wait(.05); Assert.AreEqual(id, stack.Focus); }

    [TestMethod]
    public void Every_state_of_the_screen_is_read_and_reached()
    {
        foreach (var companions in new[] { false, true })
            foreach (var set in new Action<Exchange>[] { _ => { }, game => game.Contents = true, game => game.Theirs.Clear(), game => game.Mine.Clear(), game => { game.Theirs.Clear(); game.Mine.Clear(); }, game => game.Theirs.AddRange(Enumerable.Range(0, 30).Select(i => ("more" + i, 0))) })
                Assert.AreEqual("", string.Join("; ", PadLayerCheck.Faults(Open(companions, set).Page)));
    }

    [TestMethod]
    public void Left_stands_a_list_with_pictures_and_right_the_cells_of_the_bag()
    {
        var (game, page, stack, _, _) = Open(companions: true);
        Assert.AreEqual("theirs axe", stack.Focus);
        CollectionAssert.AreEqual(new[] { "The axe|axe|", "The coins, 40|coins|", "The helmet|worn:helmet|worn", "The anvil|anvil|too heavy" },
            page.Elements().Where(element => element.Id.StartsWith("theirs ", StringComparison.Ordinal)).Select(element => $"{element.Text}|{element.Picture}|{element.Detail}").ToArray());
        var grid = The(page, "grid");
        Assert.AreEqual((10, 12), grid.Cells);
        foreach (var thing in game.Mine)
        {
            var box = The(page, "mine " + thing.Entity).Box;
            Assert.AreEqual((thing.Slot % 10, thing.Slot / 10), ((int)((box.X - grid.Box.X) / (grid.Box.Width / 10)), (int)((box.Y - grid.Box.Y) / (grid.Box.Height / 12))), thing.Entity);
        }
        Assert.AreEqual("30", The(page, "mine arrows").Text);
        // Eleven rows end level with the cells and the panel.
        var (_, full, _, _, _) = Open(companions: true, set: made => made.Theirs.AddRange(Enumerable.Range(1, 20).Select(i => ($"thing {i}", 0))));
        var rows = full.Elements().Where(element => element.List == "theirs" && !element.Hidden).ToArray();
        Assert.AreEqual((11, true), (rows.Length, Math.Abs(rows[^1].Box.Bottom - grid.Box.Bottom) < .01));
    }

    [TestMethod]
    public void A_search_is_a_window_over_the_world_with_one_side_at_a_time()
    {
        var (game, page, stack, pad, _) = Open();
        Assert.IsTrue(stack is { OverWorld: true, StopsWorld: true }, "the world is seen and stands still");
        string Rows() => string.Join(", ", page.Elements().Where(element => element.List is not null).Select(element => $"{element.Text}/{element.Detail}"));
        Assert.AreEqual(("The axe/, The coins, 40/, The helmet/worn, The anvil/too heavy", "What lies in it"), (Rows(), The(page, "side").Text));
        Assert.IsFalse(page.Elements().Any(element => element.Id is "grid" or "title" or "sum gold"));
        pad.Press(DpadDown, DpadRight);
        Assert.AreEqual(("mine sword", "The sword/, The arrows, 30/, The ring/", "What you carry"), (stack.Focus, Rows(), The(page, "side").Text));
        Assert.IsTrue(The(page, "my name").Marked && !The(page, "their name").Marked);
        pad.Press(DpadRight);
        Assert.AreEqual("mine sword", stack.Focus, "there is no third side");
        pad.Press(DpadDown).Hold(DpadLeft, 1);
        Assert.AreEqual("theirs coins", stack.Focus, "one push is one step, and each side keeps its focus");
        Side(pad, mine: true);
        Assert.AreEqual("mine arrows", stack.Focus);
        pad.Hold(DpadDown, 2);
        Assert.AreEqual("mine ring", stack.Focus, "a held direction stops at the end");
        game.Mine.Clear(); pad.Wait(.05);
        Assert.AreEqual(("mine nothing", "Your bag is empty/"), (stack.Focus, Rows()));
        pad.Press(DpadLeft);
        Assert.AreEqual("theirs coins", stack.Focus);
        pad.Press(DpadRight);
        Assert.AreEqual("mine nothing", stack.Focus, "the empty side is a side too");
    }

    [TestMethod]
    public void A_paper_is_left_alone_when_the_focus_goes_on_while_A_is_held()
    {
        foreach (var on in new[] { false, true })
        {
            var (game, _, stack, pad, _) = Open(set: made => made.Papers.UnionWith(["axe", "coins"]));
            pad.Down(A).Wait(.2).Press(DpadDown);
            Assert.AreEqual("theirs coins", stack.Focus);
            pad.Wait(on ? 1 : .05).Up(A).Wait(.5);
            Assert.AreEqual(string.Empty, string.Join("|", game.Orders), "neither is the other one taken nor is it read");
        }
    }

    [TestMethod]
    public void A_held_on_a_paper_takes_and_reads_it()
    {
        var (game, _, stack, pad, _) = Open(set: made => made.Papers.UnionWith(["axe", "anvil", "ring"]));
        Assert.AreEqual("and read", stack.Prompts(GlyphFamily.Xbox)[0].HeldText);
        pad.Hold(A, .8);
        Assert.AreEqual("TakeAndRead axe", string.Join("|", game.Orders));
        foreach (var id in new[] { "theirs coins", "theirs anvil" })
        {
            Go(stack, pad, id);
            Assert.IsNull(stack.Prompts(GlyphFamily.Xbox)[0].HeldText, id + " is no paper, or cannot be taken");
        }
        Go(stack, pad, "theirs anvil");
        pad.Hold(View, .8);
        CollectionAssert.AreEqual(new[] { "Take|True", "Take and read|True" }, stack.Top.Elements().Where(element => element.List is not null).Select(element => $"{element.Text}|{element.Grey}").ToArray(), "View held is the menu");
        pad.Press(B);
        Side(pad, mine: true); Go(stack, pad, "mine ring");
        Assert.IsNull(stack.Prompts(GlyphFamily.Xbox)[0].HeldText, "one's own is put in");
        // A companion's papers stay where the window of trade has them.
        var (_, _, over, _, _) = Open(companions: true, set: made => made.Papers.Add("axe"));
        Assert.IsNull(over.Prompts(GlyphFamily.Xbox)[0].HeldText);
    }

    [TestMethod]
    public void Triggers_and_directions_change_the_side_and_each_keeps_its_focus()
    {
        var (_, _, stack, pad, _) = Open(companions: true);
        pad.Press(DpadDown);
        Assert.AreEqual("theirs coins", stack.Focus);
        Side(pad, mine: true);
        Assert.AreEqual("mine sword", stack.Focus, "the first thing of the bag");
        Go(stack, pad, "mine ring");
        Side(pad, mine: true);
        Assert.AreEqual("mine ring", stack.Focus, "RT on the right side does nothing");
        Side(pad, mine: false);
        Assert.AreEqual("theirs coins", stack.Focus);
        Side(pad, mine: true);
        Assert.AreEqual("mine ring", stack.Focus);
        Go(stack, pad, "mine sword");
        pad.Press(DpadLeft);
        Assert.AreEqual("theirs coins", stack.Focus, "left of the bag lies the list");
        pad.Press(DpadRight);
        Assert.AreEqual("mine sword", stack.Focus);
        pad.Press(DpadLeft, DpadUp, DpadUp);
        Assert.AreEqual("theirs anvil", stack.Focus, "the list goes round, never into the bag");
        pad.Hold(DpadRight, .05);
        Assert.AreEqual("mine sword", stack.Focus);
        pad.Press(DpadRight).Hold(DpadLeft, 2);
        Assert.AreEqual("mine sword", stack.Focus, "a held direction stops at the border");
        pad.Press(DpadLeft).Hold(DpadUp, 3);
        Assert.AreEqual("theirs axe", stack.Focus, "and at the end of the list");
    }

    [TestMethod]
    public void A_moves_one_thing_and_the_focus_goes_to_the_next()
    {
        var (game, _, stack, pad, _) = Open();
        Assert.AreEqual("A Take, X More, Y Take all, B Back", pad.Prompts);
        pad.Press(A);
        Assert.AreEqual("theirs coins", stack.Focus);
        Side(pad, mine: true);
        Assert.AreEqual("A Put in, X More, Y Take all, B Back", pad.Prompts);
        Go(stack, pad, "mine ring");
        pad.Press(A);
        Assert.AreEqual("Take axe|Give ring", string.Join("|", game.Orders));
        Assert.AreEqual("mine axe", stack.Focus, "the thing nearest to where the ring lay");
        foreach (var _ in game.Mine.ToArray()) pad.Press(A);
        Assert.AreEqual((0, "mine nothing"), (game.Mine.Count, stack.Focus), "an empty side says so");
    }

    [TestMethod]
    public void The_free_place_is_outlined_and_the_reason_stands_in_words()
    {
        var (game, page, stack, pad, _) = Open(companions: true);
        var (room, grid) = (The(page, PadExchangePage.Room), The(page, "grid").Box);
        Assert.AreEqual((7, 5, 2, 3), ((int)((room.Box.X - grid.X) / 61), (int)((room.Box.Y - grid.Y) / 61), (int)Math.Round(room.Box.Width / 61), (int)Math.Round(room.Box.Height / 61)));
        Assert.AreEqual((true, false, "There is room in your bag"), (room.Marked, room.TakesFocus, The(page, PadExchangePage.Answer).Text));
        Go(stack, pad, "theirs coins");
        Assert.AreEqual((0, "It joins what you have"), (page.Elements().Count(element => element.Id == PadExchangePage.Room), The(page, PadExchangePage.Answer).Text));
        Go(stack, pad, "theirs anvil");
        Assert.AreEqual((0, "Too heavy: you cannot carry that much more"), (page.Elements().Count(element => element.Id == PadExchangePage.Room), The(page, PadExchangePage.Answer).Text));
        pad.Press(A);
        Assert.IsEmpty(game.Orders, "what cannot go gets no press");
        Assert.AreEqual("X More, B Back", pad.Prompts);
        game.Refused[("anvil", true)] = SessionInsertVerdict.NoRoom;
        Assert.AreEqual("No free place in your bag is large enough", The(page, PadExchangePage.Answer).Text, "free cells that do not do are no full bag");
        game.Mine.Add(new("crate", 60, 10, 12, "crate"));
        Assert.AreEqual(("No room in your bag", "no room"), (The(page, PadExchangePage.Answer).Text, The(page, "theirs anvil").Detail));
        game.Mine.RemoveAt(game.Mine.Count - 1);
        game.Refused[("sword", false)] = SessionInsertVerdict.TooHeavy;
        Go(stack, pad, "mine sword");
        Assert.AreEqual((true, "Too heavy for Chest"), (The(page, "mine sword").Grey, The(page, PadExchangePage.Answer).Text));
    }

    [TestMethod]
    public void Y_takes_all_and_names_what_stays()
    {
        var (game, _, stack, pad, frame) = Open();
        pad.Press(Y);
        Assert.AreEqual(("TakeAll", "You took 3. Left there: The anvil", "theirs anvil"), (string.Join("|", game.Orders), frame.Notice, stack.Focus));
        pad.Press(Y);
        Assert.AreEqual("You took nothing. Left there: The anvil", frame.Notice);
        game.Refused.Clear();
        pad.Press(Y);
        Assert.AreEqual(("You took everything", "X More, B Back"), (frame.Notice, stack.Focus == "theirs nothing" ? "X More, B Back" : stack.Focus));
        Assert.AreEqual("B Back", pad.Prompts);
    }

    [TestMethod]
    public void The_player_reads_what_happened_to_the_thing()
    {
        static AreaInventoryView At(int gold, AreaInventoryLine[] mine, AreaInventoryLine[] theirs, string? worn = null) => new(mine, "chest", "Chest", theirs) { Gold = gold, Doll = [new(EquipmentSlot.Weapon, worn, worn)] };
        static AreaMoveAnswers Answered(GameSessionDisposition disposition = GameSessionDisposition.Changed, bool ground = false, string? printed = null)
        {
            var answers = new AreaMoveAnswers();
            answers.Note(new InventoryMutationResult(disposition, GameSessionFailure.None, null, null, default) { OnTile = ground, Messages = printed is null ? [] : [new(1, 0, 0, printed)] });
            return answers;
        }
        AreaInventoryLine[] ring = [new("ring", "Ring")], none = [], bullets = [new("lead", "Bullet") { Units = 20 }], coins = [new("pile", "Gold") { Units = 15 }];
        var (moved, ground) = (Answered(), Answered(ground: true));
        string Ring(AreaInventoryView before, AreaInventoryView after, bool given, string? who = null, SessionItemType type = SessionItemType.Armor) => PadExchangeWords.Moved(before, after, moved, "ring", "Ring", type, given, who);
        string Coins(int before, int after, AreaMoveAnswers answers, string? who = null) => PadExchangeWords.Moved(At(before, none, none), At(after, none, none), answers, SessionHeroGrid.GoldEntity, "Gold", null, given: true, who);
        Assert.AreEqual("You put Ring in", Ring(At(0, ring, none), At(0, none, ring), given: true));
        Assert.AreEqual("You gave Ring to Ada", Ring(At(0, ring, none), At(0, none, ring), given: true, "Ada"));
        Assert.AreEqual("You took Ring", Ring(At(0, none, ring), At(0, ring, none), given: false));
        Assert.AreEqual("Ring stays there", Ring(At(0, none, ring), At(0, none, ring), given: false));
        Assert.AreEqual("Ring is no longer there", Ring(At(0, none, ring), At(0, none, none), given: false), "its script took it away");
        Assert.AreEqual("Ring is no longer with you", Ring(At(0, ring, none), At(0, none, none), given: true));
        Assert.AreEqual("You took Ring", Ring(At(0, none, ring), At(0, none, none), given: false, type: SessionItemType.Key), "a key joins the key ring");
        Assert.AreEqual("You put 10 gold in", Coins(29, 19, moved));
        Assert.AreEqual("You gave 10 gold to Ada", Coins(29, 19, moved, "Ada"));
        Assert.AreEqual("The gold stays with you", Coins(29, 29, moved));
        Assert.AreEqual("10 gold went to the ground: Ada cannot take more", Coins(29, 19, ground, "Ada"));
        Assert.AreEqual("You took 15 gold", PadExchangeWords.Moved(At(4, none, coins), At(19, none, none), moved, "pile", "Gold", SessionItemType.Gold, given: false, null));
        Assert.AreEqual("You took Bullet (20)", PadExchangeWords.Moved(At(0, none, bullets), At(0, none, none), moved, "lead", "Bullet", SessionItemType.Ammo, given: false, null), "the stack joined another");
        Assert.AreEqual("Bullet (20) went to the ground: you cannot take more", PadExchangeWords.Moved(At(0, none, bullets), At(0, none, none), ground, "lead", "Bullet", SessionItemType.Ammo, given: false, null));
        Assert.AreEqual("You now wear Ring", PadExchangeWords.Worn(At(0, none, none, "ring"), moved, "ring", "Ring"));
        Assert.AreEqual("Ring stays there: you cannot wear it", PadExchangeWords.Worn(At(0, none, ring), new AreaMoveAnswers(), "ring", "Ring"));
        Assert.AreEqual("Ring stays there", PadExchangeWords.Worn(At(0, none, ring), Answered(GameSessionDisposition.Rejected), "ring", "Ring"), "the take was refused, not the wearing");
        Assert.AreEqual("You took Ring, but did not put it on", PadExchangeWords.Worn(At(0, ring, none), moved, "ring", "Ring"));
        Assert.AreEqual("You took Ring. It hums.", PadExchangeWords.WithPrinted("You took Ring", Answered(printed: " It hums. ")));
        Assert.AreEqual("You took Ring", PadExchangeWords.WithPrinted("You took Ring", moved));

        var (game, _, stack, pad, frame) = Open(companions: true);
        pad.Press(A);
        Assert.AreEqual("You took The axe", frame.Notice);
        Go(stack, pad, "mine sword");
        game.Answers.Note(new SessionGridArrangement(GameSessionDisposition.Changed, GameSessionFailure.None, false, 2, default));
        pad.Press(X, DpadDown, A);
        Assert.AreEqual("Your bag is in order", frame.Notice);
        game.Answers.Begin();
        pad.Press(X, DpadDown, A);
        Assert.AreEqual("Your bag could not be put in order", frame.Notice, "each act begins anew");
    }

    [TestMethod]
    public void Their_thing_is_worn_at_once_from_its_menu()
    {
        var (game, page, stack, pad, _) = Open();
        Go(stack, pad, "theirs helmet");
        Assert.IsTrue(page.Elements().Any(element => element.Text == "Against The cap, which you wear"), "beside it stands what is worn there");
        pad.Press(X);
        CollectionAssert.AreEqual(new[] { "Take|", "Wear at once|for The cap" }, stack.Top.Elements().Where(element => element.List is not null).Select(element => $"{element.Text}|{element.Detail}").ToArray());
        pad.Press(DpadDown, A);
        Assert.AreEqual("Wear helmet Helmet", string.Join("|", game.Orders));
        Go(stack, pad, "theirs anvil");
        pad.Press(X);
        Assert.IsTrue(stack.Top.Elements().Where(element => element.List is not null).All(element => element.Grey && element.Detail == "too heavy"));
        pad.Press(B);
        Side(pad, mine: true);
        pad.Press(X, DpadDown, A);
        Assert.AreEqual("Arrange", game.Orders[^1]);

        var (companion, _, over, hand, _) = Open(companions: true);
        Go(over, hand, "theirs helmet");
        hand.Press(X);
        Assert.IsTrue(over.Top.Elements().Single(element => element.Text == "Wear at once") is { Grey: true, Detail: "taken by The cap" }, "from a companion only onto an empty place");
        hand.Press(B);
        Go(over, hand, "theirs axe");
        hand.Press(X, DpadDown, A);
        Assert.AreEqual("Wear axe Weapon", string.Join("|", companion.Orders));
    }

    [TestMethod]
    public void A_companion_s_side_has_the_others_by_name_and_who_refuses_is_grey()
    {
        var (game, page, stack, pad, _) = Open(companions: true);
        CollectionAssert.AreEqual(new[] { "Ada|True|False", "Ben|False|True", "Cy|False|False" },
            page.Elements().Where(element => element.Id is "name 0" or "name 1" or "name 2").Select(element => $"{element.Text}|{element.Marked}|{element.Grey}").ToArray());
        Assert.AreEqual("A Take, X More, B Back", pad.Prompts, "nothing takes all here");
        pad.Press(Y, RB, LB);
        Assert.AreEqual("next|before", string.Join("|", game.Orders));
        Side(pad, mine: true);
        Assert.AreEqual("A Give, X More, B Back", pad.Prompts);
        (game.Holder, game.Opening) = ("c", 2);
        pad.Wait(.05);
        Assert.AreEqual(("theirs axe", true), (stack.Focus, The(page, "name 2").Marked), "another one's things begin at the first");
        game.Companions = [game.Companions[2]];
        game.Orders.Clear();
        pad.Press(RB, LB);
        Assert.IsEmpty(game.Orders, "one companion leads to no other");
    }

    [TestMethod]
    public void A_look_into_a_container_moves_nothing()
    {
        var (game, page, stack, pad, _) = Open(set: game => game.Contents = true);
        Assert.AreEqual(("B Back", "What lies in it"), (pad.Prompts, page.Elements().Single(element => element.Id == "side").Text));
        Assert.IsFalse(page.Elements().Any(element => element.Id == PadExchangePage.Room || element.TakesFocus && element.Grey));
        pad.Press(A, X, Y);
        Go(stack, pad, "mine sword");
        pad.Press(A, X, Y);
        Assert.IsEmpty(game.Orders);
        pad.Press(B);
        Assert.AreEqual("leave", string.Join("|", game.Orders));
    }

    [TestMethod]
    public void Each_order_is_the_release_of_the_mouse()
    {
        AreaInventoryDropKind? Kind(PadExchangeOrder order, bool trade) => PadExchangeReleases.Of(order, trade, "axe", EquipmentSlot.Weapon)?.Kind;
        foreach (var (order, loot, trade) in new[] { (PadExchangeOrder.Take, AreaInventoryDropKind.Take, AreaInventoryDropKind.Buy), (PadExchangeOrder.Give, AreaInventoryDropKind.Give, AreaInventoryDropKind.Sell), (PadExchangeOrder.Wear, AreaInventoryDropKind.TakeWear, AreaInventoryDropKind.BuyWear) })
            Assert.AreEqual(((AreaInventoryDropKind?)loot, (AreaInventoryDropKind?)trade), (Kind(order, false), Kind(order, true)), order.ToString());
        Assert.IsNull(Kind(PadExchangeOrder.TakeAll, false));
        // A move is what the right button makes of the same thing.
        var view = new AreaInventoryView([], "chest", "Chest", []) { Grid = [new("sword", 0, 1, 4, "sword")], LootGrid = [new("axe", 0, 1, 1, "axe", new(SessionItemType.Weapon, 1, 0, 0))] };
        Assert.AreEqual(AreaLootArtLayout.RightRelease(view, new(null, null, 0, false), AreaInventoryMode.Loot)! with { Quick = true }, PadExchangeReleases.Of(PadExchangeOrder.Take, false, "axe", null));
        Assert.AreEqual(AreaLootArtLayout.RightRelease(view, new(0, null, null, false), AreaInventoryMode.Loot)! with { Quick = true }, PadExchangeReleases.Of(PadExchangeOrder.Give, false, "sword", null));
    }
}
