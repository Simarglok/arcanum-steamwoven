using Arcanum.Input;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Hotkeys;
using Arcanum.Simulation.Items;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Input.ControllerButtons;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The page of the bag by the simulated pad: the cells of the game, the filters, the details beside what is worn, wearing, using, the menu, and the choice of a thing.</summary>
[TestClass]
public sealed class PadBagPageTests
{
    private sealed record Thing(string Entity, SessionItemType Type, int Slot, int Width, int Height, params EquipmentSlot[] Slots)
    {
        public int Units { get; init; }
        public bool Repairable { get; init; }
        public bool Lockpick { get; init; }
        public uint Flags { get; init; }
    }

    // A bag of the game: it takes the orders as the window does and keeps the places.
    private sealed class Bag : IPadBagPort
    {
        public PadPageFrameTests.Game Game { get; } = new() { Window = PadPageFrame.ScreenOf(PadTab.Inventory) };
        public List<Thing> Things { get; } =
        [
            new("sword", SessionItemType.Weapon, 0, 1, 4, EquipmentSlot.Weapon) { Repairable = true },
            new("arrows", SessionItemType.Ammo, 1, 1, 2) { Units = 30 },
            new("ring", SessionItemType.Armor, 3, 1, 1, EquipmentSlot.Ring1, EquipmentSlot.Ring2),
            new("potion", SessionItemType.Food, 5, 1, 1) { Flags = AreaItemUseFacts.CanUseBoxFlag | AreaItemUseFacts.NeedsTargetFlag },
            new("scroll", SessionItemType.Scroll, 7, 1, 2) { Flags = AreaItemUseFacts.CanUseBoxFlag | AreaItemUseFacts.NeedsTargetFlag },
            new("letter", SessionItemType.Written, 45, 1, 1),
            new("picks", SessionItemType.Generic, 47, 1, 1) { Lockpick = true, Flags = AreaItemUseFacts.CanUseBoxFlag },
            new("bomb", SessionItemType.Weapon, 99, 1, 1) { Flags = AreaItemUseFacts.CanUseBoxFlag | AreaItemUseFacts.UseIsThrowFlag },
            new("stone", SessionItemType.Generic, 119, 1, 1),
        ];
        public Dictionary<EquipmentSlot, Thing> Worn { get; } = new() { [EquipmentSlot.Weapon] = new("dagger", SessionItemType.Weapon, 0, 1, 2, EquipmentSlot.Weapon), [EquipmentSlot.Ring2] = new("band", SessionItemType.Armor, 0, 1, 1) };
        public List<string> Orders { get; } = [];
        /// <summary>What the page told after the last order; null when it left that to the window.</summary>
        public string? Told { get; private set; }
        public List<string> Looked { get; } = [];
        public HashSet<string> Fitting { get; } = [];
        public HashSet<string> Silent { get; } = [];
        public Dictionary<string, AreaItemFigures> Figures { get; } = [];
        public SessionRepairForecast? Forecast { get; set; } = new(GameSessionFailure.None, ItemRepairStatus.Repaired, 12, 3);
        public SessionDollRatings? Ratings { get; set; } = new(8, 10, false);
        public int Gold { get; set; } = 120;
        public int GoldSlot { get; set; } = 109;
        public bool Choosing;
        public string Article { get; init; } = "The ";
        /// <summary>A scroll opens the choice of a thing.</summary>
        public bool Asks;

        public AreaInventoryView? View => Game.Window == PadPageFrame.ScreenOf(PadTab.Inventory) || Choosing ? new(
            [.. Things.Concat(Worn.Values).Select(thing => new AreaInventoryLine(thing.Entity, "line of " + thing.Entity)
            {
                Units = thing.Units, Repairable = thing.Repairable, Lockpick = thing.Lockpick, Written = thing.Type == SessionItemType.Written, WearSlots = Worn.ContainsValue(thing) ? [] : thing.Slots,
            })], null, null, [])
        {
            Gold = Gold, Ammo = [30, 0, 0, 0], Speed = 9, HeroRatings = Ratings,
            Grid = [.. Things.Select(thing => new AreaGridItem(thing.Entity, thing.Slot, thing.Width, thing.Height, thing.Entity)).Append(new(SessionHeroGrid.GoldEntity, GoldSlot, 1, 1, "gold"))],
            Doll = [.. Enum.GetValues<EquipmentSlot>().Select(slot => new AreaDollSlot(slot, Worn.GetValueOrDefault(slot)?.Entity, Worn.GetValueOrDefault(slot)?.Entity))],
        } : null;
        public AreaInventoryTexts Texts { get; } = AreaInventoryTexts.Project("test");
        private Thing? Of(string item) => Things.Concat(Worn.Values).FirstOrDefault(thing => thing.Entity == item);
        public SessionItemType? TypeOf(string item) => Of(item)?.Type;
        public AreaItemDescription? Describe(string item, bool focused)
        {
            if (focused && (Looked.Count == 0 || Looked[^1] != item)) Looked.Add(item);
            return Silent.Contains(item) && focused ? null : new(null, Article + item, item == "ring" ? AreaMessageColour.Magick : AreaMessageColour.White) { Lines = new(Speed: "Speed: 5", Second: "D: 1-" + item.Length, Weight: "Weight: 40 stone", HitPoints: focused && item == "dagger" ? "7/9" : ""), Figures = Figures.GetValueOrDefault(item) };
        }
        public int Away { get; private set; }
        public void LookAway() => Away++;
        public double Measure(string text, double size, bool heavy) => text.Length * size * .5;
        public AreaItemUseFacts? UseFacts(string item) => Of(item) is { } thing ? new(item, (int)thing.Type, thing.Flags, 0, false, thing.Slots.Length > 0) : null;
        public SessionRepairForecast? RepairForecast(string item) => Forecast;
        public PadTurnFromHere Throw { get; set; }
        public PadTurnFromHere Gives { get; set; }
        public PadTurnFromHere Giving(string item) => Fits(item) ? Gives : throw new InvalidOperationException(item + " is not asked for");
        /// <summary>The game keeps the thing in the bag instead of taking it in hand for a throw.</summary>
        public bool Keeps;
        public bool Fits(string item) => Fitting.Contains(item);
        public void CancelChoice() { Orders.Add("cancel"); Choosing = false; }
        public void Order(PadBagOrder order, string item, EquipmentSlot? slot = null, int? cell = null, Func<AreaInventoryView, AreaMoveAnswers, string>? words = null)
        {
            Orders.Add($"{order} {item}{(slot is null ? "" : " " + slot)}{(cell is null ? "" : " " + cell)}".TrimEnd());
            if (order == PadBagOrder.Move) { var at = Things.FindIndex(thing => thing.Entity == item); if (at >= 0) Things[at] = Things[at] with { Slot = cell!.Value }; else GoldSlot = cell!.Value; }
            if (order == PadBagOrder.Drop) Things.RemoveAll(thing => thing.Entity == item);
            if (order == PadBagOrder.Arrange) for (var i = 0; i < Things.Count; i++) Things[i] = Things[i] with { Slot = Things.Count - i };
            if (order == PadBagOrder.Wear && Of(item) is { } wears)
            {
                Things.Remove(wears);
                if (Worn.Remove(slot!.Value, out var old)) Things.Add(old with { Slot = 60 });
                Worn[slot.Value] = wears;
            }
            else if (order == PadBagOrder.TakeOff && Worn.Remove(slot!.Value, out var off)) Things.Add(off with { Slot = 61 });
            else if (order is PadBagOrder.Aim or PadBagOrder.Choose && Asks) Choosing = order == PadBagOrder.Aim;
            else if (order == PadBagOrder.Use) Things.RemoveAll(thing => thing.Entity == item);
            if (order == PadBagOrder.Throw && !Keeps) Game.Window = "world";
            Told = words is not null && View is { } after ? words(after, new()) : null;
        }
    }

    private static (Bag Bag, PadBagPage Page, PadStack Stack, PadDriver Pad) Open(bool choice = false, Action<Bag>? set = null, PadPutPageTests.Bar? buttons = null, PadHoldMode holds = PadHoldMode.Hold)
    {
        var bag = new Bag();
        set?.Invoke(bag);
        var frame = new PadPageFrame(bag.Game);
        PadStack stack = null!;
        var page = new PadBagPage(bag, frame, choice, () => stack, buttons is null ? null : new PadPutPage(buttons, () => stack, () => holds));
        stack = new(PadOriginalPage.Pages(() => { }, frame, page)) { OpenPages = frame.Open, Notice = () => frame.Notice };
        if (choice) { bag.Choosing = true; bag.Game.Window = "choice"; }
        stack.Follow(choice ? PadPages.BagChoice : frame.Screen(bag.Game.Window));
        return (bag, page, stack, new PadDriver(stack).Wait(.05));
    }

    internal static (object Bag, PadBagPage Page, PadStack Stack, PadDriver Pad) OpenForKit() => Open();

    // The bag with the page of the choice, which a scroll opens.
    private static (Bag Bag, PadStack Stack, PadDriver Pad, Action Follow) OpenBoth()
    {
        var bag = new Bag { Asks = true };
        bag.Fitting.UnionWith(["ring", "stone", "band"]);
        var frame = new PadPageFrame(bag.Game);
        PadStack stack = null!;
        stack = new(PadOriginalPage.Pages(() => { }, frame, new PadBagPage(bag, frame, false, () => stack), new PadBagPage(bag, frame, true, () => stack))) { OpenPages = frame.Open };
        void Follow() => stack.Follow(bag.Choosing ? PadPages.BagChoice : frame.Screen(bag.Game.Window));
        Follow();
        return (bag, stack, new PadDriver(stack).Wait(.05), Follow);
    }

    /// <summary>Things with names as long as the longest of the game.</summary>
    internal static PadScene Long()
    {
        var bag = new Bag { Article = "Magnificently Engraved Dwarven Ceremonial " };
        var frame = new PadPageFrame(bag.Game);
        PadStack stack = null!;
        stack = new(PadOriginalPage.Pages(() => { }, frame, new PadBagPage(bag, frame, false, () => stack)));
        stack.Follow(frame.Screen(bag.Game.Window));
        return new("long names in the bag", new PadDriver(stack).Wait(.05), () => string.Join(", ", bag.Orders), () => { });
    }

    // Four points with three left: one is paid with fatigue.
    private static readonly PadTurnPlan Tired = new(PadTurnEnd.Strikes) { Points = 3, BlowCost = 4, ExertsAt = 0, Exertion = 1 };

    internal static IEnumerable<Func<PadScene>> Scenes()
    {
        PadScene Scene(string name, Action<Bag, PadStack, PadDriver, Action>? begin = null)
        {
            var (bag, stack, pad, follow) = OpenBoth();
            begin?.Invoke(bag, stack, pad, follow);
            return new(name, pad, () => string.Join(", ", bag.Orders), follow);
        }
        yield return () => Scene("bag");
        yield return () => Scene("choice of a thing", (bag, _, pad, follow) => { bag.Choosing = true; follow(); pad.Wait(.5); });
        yield return () => Scene("choice of a thing in a round", (bag, _, pad, follow) => { bag.Gives = new(true, Tired); bag.Choosing = true; follow(); pad.Wait(.5); });
        yield return () => Scene("hand of a ring", (_, stack, pad, _) => { Go(stack, pad, "bag ring"); pad.Press(A).Wait(.5); });
        yield return () => Scene("menu of a thing", (_, stack, pad, _) => { Go(stack, pad, "bag sword"); pad.Press(X).Wait(.5); });
        yield return () => Scene("thing in hand", (_, stack, pad, _) => { Go(stack, pad, "bag potion"); pad.Press(R3).Wait(.5); });
        yield return () => Scene("thing in hand over another place", (_, stack, pad, _) => { Go(stack, pad, "bag potion"); pad.Press(R3).Stick(0, 1).Wait(.05).Stick(0, 0).Wait(.5); });
    }

    private static AreaInventoryView At(string[] bag, string? weapon = null, int gold = 0, int arrows = 0, int slot = 4) => new([.. bag.Append(weapon).OfType<string>().Select(item => new AreaInventoryLine(item, item) { Units = item == "arrows" ? arrows : 0 })], null, null, [])
    {
        Gold = gold, Grid = [.. bag.Append(SessionHeroGrid.GoldEntity).Select(item => new AreaGridItem(item, slot, 1, 1, item))], Doll = [new(EquipmentSlot.Weapon, weapon, weapon)],
    };

    private static AreaMoveAnswers Placed(GameSessionFailure failure = GameSessionFailure.None, EquipmentRefusal refusal = EquipmentRefusal.None, SessionInsertVerdict? verdict = null, bool rolledBack = false)
    {
        var answers = new AreaMoveAnswers();
        answers.Note(new EquipmentMutationResult(failure == GameSessionFailure.None ? GameSessionDisposition.Changed : GameSessionDisposition.Rejected, failure, refusal, null, verdict, default) { RolledBack = rolledBack });
        return answers;
    }

    [TestMethod]
    [DataRow(GameSessionDisposition.Changed, false, 6, "Your bag is in order")]
    [DataRow(GameSessionDisposition.NoChange, false, 0, "Your bag is in order already")]
    [DataRow(GameSessionDisposition.NoChange, true, 0, "There is no room to put your bag in order")]
    [DataRow(GameSessionDisposition.Rejected, false, 0, "Your bag could not be put in order")]
    public void What_came_of_putting_the_bag_in_order_is_told_in_plain_words(GameSessionDisposition disposition, bool noRoom, int moved, string words)
    {
        var answers = new AreaMoveAnswers();
        answers.Note(new SessionGridArrangement(disposition, GameSessionFailure.None, noRoom, moved, default));
        Assert.AreEqual(words, PadExchangeWords.Arranged(answers));
    }

    [TestMethod]
    public void A_finger_on_a_dim_thing_shows_all_again_and_one_moves_the_thing_in_hand()
    {
        var (bag, page, stack, pad) = Open();
        var finger = new PadFinger(pad);
        finger.Tap("part 1");
        Assert.IsTrue(page.Elements().First(element => element.Id == "part 1").Marked, "the second filter");
        var dim = page.Elements().First(element => element.Id.StartsWith("bag ", StringComparison.Ordinal) && !element.TakesFocus).Id;
        finger.Tap(dim);
        Assert.IsTrue(page.Elements().First(element => element.Id == "part 0").Marked);
        Assert.AreEqual((dim, 0), (stack.Focus, bag.Orders.Count), "it has the focus and nothing was done with it");
        Go(stack, pad, "bag potion"); pad.Press(R3);
        var free = PadBagPage.BoxOf(33, 1, 1);
        finger.Tap(free.CentreX, free.CentreY);
        CollectionAssert.AreEqual(new[] { "Lift potion" }, bag.Orders);
        finger.Tap(free.CentreX, free.CentreY);
        CollectionAssert.AreEqual(new[] { "Lift potion", "Move potion 33" }, bag.Orders);
    }

    [TestMethod]
    public void The_player_reads_what_came_of_wearing_and_taking_off()
    {
        string Wear(AreaInventoryView after, AreaMoveAnswers answers, string? old = null) => PadExchangeWords.Dressed(At(["sword"], old), after, answers, "sword", "Sword", EquipmentSlot.Weapon, old is null ? "" : "Dagger");
        Assert.AreEqual("You now wear Sword", Wear(At([], "sword"), Placed()));
        Assert.AreEqual("You now wear Sword. Dagger is back in your bag", Wear(At(["dagger"], "sword"), Placed(), "dagger"));
        Assert.AreEqual("You now wear Sword. Dagger is no longer with you", Wear(At([], "sword"), Placed(), "dagger"), "its script took it away");
        Assert.AreEqual("Sword is no longer with you", Wear(At([]), Placed()));
        Assert.AreEqual("Sword is in your bag", Wear(At(["sword"]), Placed()), "its script took it off again");
        Assert.AreEqual("You cannot wear Sword", Wear(At(["sword"]), new()), "nothing was asked");
        Assert.AreEqual("You cannot wear Sword: your arm is crippled", Wear(At(["sword"]), Placed(GameSessionFailure.WearRefused, EquipmentRefusal.Crippled)));
        Assert.AreEqual("You cannot wear Sword: it cannot be moved", Wear(At(["sword"]), Placed(GameSessionFailure.WearRefused, EquipmentRefusal.NotDroppable)));
        Assert.AreEqual("You cannot wear Sword: it or Dagger cannot be moved", Wear(At(["sword"], "dagger"), Placed(GameSessionFailure.WearRefused, EquipmentRefusal.NotDroppable), "dagger"));
        Assert.AreEqual("Dagger stays on: there is no room in your bag", Wear(At(["sword"], "dagger"), Placed(GameSessionFailure.InsertRefused, verdict: SessionInsertVerdict.NoRoom), "dagger"));
        Assert.AreEqual("Dagger stays on: you cannot carry more", Wear(At(["sword"], "dagger"), Placed(verdict: SessionInsertVerdict.TooHeavy, rolledBack: true), "dagger"));

        string Off(AreaInventoryView after, AreaMoveAnswers answers) => PadExchangeWords.TookOff(after, answers, "sword", "Sword");
        Assert.AreEqual("You took off Sword", Off(At(["sword"]), Placed()));
        Assert.AreEqual("Sword is no longer with you", Off(At([]), Placed()));
        Assert.AreEqual("Sword stays on: you want no technological things in your bag", Off(At([], "sword"), Placed(GameSessionFailure.InsertRefused, verdict: SessionInsertVerdict.TechnologyRefused)));
        Assert.AreEqual("Sword stays on", Off(At([], "sword"), new()));
    }

    [TestMethod]
    public void No_refusal_is_told_in_a_word_of_the_code()
    {
        foreach (var failure in Enum.GetValues<GameSessionFailure>())
        {
            var (thing, placed) = (At(["sword"]), Placed(failure));
            var dropped = new AreaMoveAnswers();
            dropped.Note(new InventoryMutationResult(GameSessionDisposition.Rejected, failure, null, null, default));
            foreach (var words in new[] { PadExchangeWords.Dressed(thing, thing, placed, "sword", "Sword", EquipmentSlot.Weapon, ""), PadExchangeWords.Shifted(thing, thing, placed, "sword", "Sword"), PadExchangeWords.Dropped(thing, thing, dropped, "sword", "Sword") })
                Assert.IsFalse(failure != GameSessionFailure.None && words.Contains(failure.ToString(), StringComparison.Ordinal), words);
        }
        foreach (var refusal in Enum.GetValues<EquipmentRefusal>().Where(refusal => refusal != EquipmentRefusal.None && refusal != EquipmentRefusal.Broken))
            Assert.IsFalse(PadExchangeWords.TookOff(At([], "sword"), Placed(GameSessionFailure.WearRefused, refusal), "sword", "Sword").Contains(refusal.ToString(), StringComparison.Ordinal), refusal.ToString());
    }

    [TestMethod]
    public void The_player_reads_what_came_of_moving_and_dropping()
    {
        string Move(int to, AreaMoveAnswers answers, string item = "sword") => PadExchangeWords.Shifted(At(["sword"]), At(["sword"], slot: to), answers, item, "Sword");
        Assert.AreEqual("You moved Sword", Move(57, Placed()));
        Assert.AreEqual("You moved the gold", Move(57, Placed(), SessionHeroGrid.GoldEntity));
        Assert.AreEqual("Sword stays where it was", Move(4, new()), "put back");
        Assert.AreEqual("Sword stays where it was: there is no room for it there", Move(4, Placed(GameSessionFailure.GridCellsTaken)));
        Assert.AreEqual("Sword is no longer in your bag", PadExchangeWords.Shifted(At(["sword"]), At([]), Placed(), "sword", "Sword"));

        string Drop(AreaInventoryView before, AreaInventoryView after, string item, string name, GameSessionFailure? failure = null)
        {
            var answers = new AreaMoveAnswers();
            if (failure is { } why) answers.Note(new InventoryMutationResult(why == GameSessionFailure.None ? GameSessionDisposition.Changed : GameSessionDisposition.Rejected, why, null, null, default));
            return PadExchangeWords.Dropped(before, after, answers, item, name);
        }
        const string gold = SessionHeroGrid.GoldEntity;
        Assert.AreEqual("You dropped Sword", Drop(At(["sword"]), At([]), "sword", "Sword", GameSessionFailure.None));
        Assert.AreEqual("You dropped Sword", Drop(At([], "sword"), At([]), "sword", "Sword", GameSessionFailure.None), "a worn thing");
        Assert.AreEqual("You dropped 10 gold", Drop(At([], gold: 29), At([], gold: 19), gold, "Gold", GameSessionFailure.None));
        Assert.AreEqual("You dropped Arrow (10)", Drop(At(["arrows"], arrows: 30), At(["arrows"], arrows: 20), "arrows", "Arrow", GameSessionFailure.None));
        Assert.AreEqual("The gold stays with you", Drop(At([], gold: 29), At([], gold: 29), gold, "Gold"), "the question was left");
        Assert.AreEqual("Sword stays with you", Drop(At(["sword"]), At(["sword"]), "sword", "Sword", GameSessionFailure.None), "its script kept it");
        Assert.AreEqual("Sword stays with you: it cannot be dropped", Drop(At(["sword"]), At(["sword"]), "sword", "Sword", GameSessionFailure.ItemNotDroppable));
    }

    [TestMethod]
    [DataRow(GameSessionDisposition.Changed, 12, ItemRepairStatus.Repaired, 0, false, false, "You repaired Sword")]
    [DataRow(GameSessionDisposition.Changed, 12, ItemRepairStatus.Repaired, 5, false, false, "You repaired a part of the damage to Sword")]
    [DataRow(GameSessionDisposition.Changed, 12, ItemRepairStatus.Repaired, 0, false, true, "You repaired Sword. Your fate point is spent")]
    [DataRow(GameSessionDisposition.Changed, 0, ItemRepairStatus.Repaired, 5, false, false, "Your repair mended nothing on Sword")]
    [DataRow(GameSessionDisposition.Changed, 12, ItemRepairStatus.Repaired, 0, true, false, "You repaired Sword, but it is still broken: that takes a master of repair")]
    [DataRow(GameSessionDisposition.NoChange, 0, ItemRepairStatus.NothingToRepair, 0, false, false, "You found nothing to repair on Sword")]
    [DataRow(GameSessionDisposition.NoChange, 0, ItemRepairStatus.NothingToRepair, 0, true, false, "Sword is broken: only a master of repair can mend it")]
    [DataRow(GameSessionDisposition.Rejected, 0, null, 0, false, false, "You cannot repair Sword")]
    public void The_player_reads_what_came_of_a_repair(GameSessionDisposition disposition, int amount, ItemRepairStatus? status, int damage, bool broken, bool fate, string words)
    {
        var answers = new AreaMoveAnswers();
        Assert.AreEqual("You cannot repair Sword", PadExchangeWords.Repaired(answers, "Sword"), "nothing was asked");
        answers.Note(new SessionRepairResult(disposition, GameSessionFailure.None, null, amount, status, new ItemCondition(20, 0, damage, broken), fate, default));
        Assert.AreEqual(words, PadExchangeWords.Repaired(answers, "Sword"));
    }

    [TestMethod]
    public void What_a_script_printed_stands_behind_the_words()
    {
        var answers = new AreaMoveAnswers();
        answers.Note(new EquipmentMutationResult(GameSessionDisposition.Changed, GameSessionFailure.None, EquipmentRefusal.None, null, null, default) { Messages = [new(1, 0, 0, " It hums. ")] });
        Assert.AreEqual("You now wear Sword. It hums.", PadExchangeWords.WithPrinted("You now wear Sword", answers));
        Assert.AreEqual("It is broken. It hums.", PadExchangeWords.WithPrinted("It is broken.", answers), "behind a message of the game");
        Assert.AreEqual("It hums.", PadExchangeWords.WithPrinted("It hums.", answers), "the game posted the line itself");
    }

    [TestMethod]
    public void Each_act_of_the_page_brings_its_words()
    {
        var (bag, _, stack, pad) = Open();
        void Told(string words) => Assert.AreEqual(words, bag.Told);
        Go(stack, pad, "bag sword"); pad.Press(A); Told("You now wear The sword. The dagger is back in your bag");
        Go(stack, pad, "worn Weapon"); pad.Press(A); Told("You took off The sword");
        Go(stack, pad, "bag potion"); pad.Press(R3).Press(DpadDown).Press(A); Told("You moved The potion");
        pad.Press(R3).Press(B); Told("The potion stays where it was");
        pad.Hold(L3, 1.1); Told("Your bag could not be put in order");
        Go(stack, pad, "bag stone"); pad.Press(X); Go(stack, pad, "do Drop"); pad.Press(A); Told("You dropped The stone");
        Go(stack, pad, "bag sword"); pad.Press(X); Go(stack, pad, "do Repair"); pad.Press(A); Told("You cannot repair The sword");
    }

    [TestMethod]
    public void Two_quick_presses_on_a_scroll_give_it_no_thing()
    {
        var (bag, stack, pad, follow) = OpenBoth();
        Go(stack, pad, "bag scroll");
        pad.Hold(A, .5); follow();
        Assert.AreEqual(PadPages.BagChoice, pad.Top);
        pad.Quick(A); follow();
        Assert.AreEqual((PadPages.BagChoice, "Aim scroll"), (pad.Top, string.Join(", ", bag.Orders)), "the second press gives nothing");
        pad.Press(A); follow();
        Assert.AreEqual(2, bag.Orders.Count, "a press after the time does");
        StringAssert.StartsWith(bag.Orders[1], "Choose ");
    }

    [TestMethod]
    public void Two_quick_presses_on_a_potion_leave_the_next_thing()
    {
        var (bag, _, stack, pad) = Open();
        Go(stack, pad, "bag potion");
        pad.Quick(A);
        pad.Quick(A);
        Assert.AreEqual(("bag potion", 0), (stack.Focus, bag.Orders.Count), "what is used up waits for A held");
        pad.Down(A).Wait(3).Up(A);
        CollectionAssert.AreEqual(new[] { "Use potion" }, bag.Orders);
        Assert.AreNotEqual("bag potion", stack.Focus, "held on, it uses nothing of the next one");
        Assert.AreNotSame(typeof(PadShortListPage), stack.Top.GetType(), "nor does it open what the next thing has");
        // The other buttons know no wait.
        pad.Quick(X);
        Assert.IsInstanceOfType<PadShortListPage>(stack.Top);
        pad.Quick(B);
        Assert.IsInstanceOfType<PadBagPage>(stack.Top);
    }

    private static void Turn(PadDriver pad, bool right) => pad.Triggers(right ? 0 : 1, right ? 1 : 0).Wait(.05).Triggers(0, 0).Wait(.05);
    // The prompt of a button as the player reads it.
    private static string Says(PadStack stack, string sign) => stack.Prompts(GlyphFamily.Xbox).Single(prompt => prompt.Sign == sign) is var prompt && prompt.Text.Length > 0 ? prompt.Text : "Hold: " + prompt.HeldText;
    private static PadElement The(IPadPage page, string id) => page.Elements().Single(element => element.Id == id);
    private static void Go(PadStack stack, PadDriver pad, string id) { stack.SetFocus(id); pad.Wait(.05); Assert.AreEqual(id, stack.Focus); }

    [TestMethod]
    public void The_bag_has_the_cells_and_places_of_the_game_and_no_list()
    {
        var (bag, page, _, _) = Open();
        Assert.IsEmpty(PadLayerCheck.Faults(page));
        var grid = The(page, "grid");
        Assert.AreEqual((10, 12), grid.Cells);
        var (cell, high) = (grid.Box.Width / 10, grid.Box.Height / 12);
        foreach (var thing in bag.Things)
        {
            var box = The(page, "bag " + thing.Entity).Box;
            Assert.AreEqual((thing.Slot % 10, thing.Slot / 10, thing.Width, thing.Height),
                ((int)((box.X - grid.Box.X) / cell), (int)((box.Y - grid.Box.Y) / high), (int)Math.Round((box.Width + 2) / cell), (int)Math.Round((box.Height + 2) / high)), thing.Entity);
            Assert.AreEqual(thing.Entity, The(page, "bag " + thing.Entity).Picture);
        }
        Assert.AreEqual(("30", "120", ""), (The(page, "bag arrows").Text, The(page, "bag " + SessionHeroGrid.GoldEntity).Text, The(page, "bag sword").Text));
        Assert.AreEqual(9, page.Elements().Count(element => element.Id.StartsWith("worn ", StringComparison.Ordinal) && element.TakesFocus));
        Assert.AreEqual((PadThingNames.Worn("dagger"), false), (The(page, "worn Weapon").Picture, The(page, "worn Weapon").Faint), "as it looks when it is worn");
        Assert.AreEqual((PadThingNames.Place(EquipmentSlot.Boots), true), (The(page, "worn Boots").Picture, The(page, "worn Boots").Faint), "the shape of what could lie there");
        Assert.IsFalse(page.Elements().Any(element => element.List is not null), "the bag is no list");
        Assert.AreEqual("gold 120, arrows 30, bullets 0 dim, charges 0 dim, fuel 0 dim", string.Join(", ", page.Elements().Where(element => element.Id.StartsWith("sum ", StringComparison.Ordinal)).Select(element => $"{element.Id[4..]} {element.Detail}{(element.Grey ? " dim" : "")}")));
        Assert.AreEqual(("Speed 9", "8", "10"), (The(page, "speed").Text, The(page, "damage").Text, The(page, "armour").Text));
    }

    [TestMethod]
    public void The_body_lies_on_the_cells_of_the_original_and_the_lines_under_it_have_room_above_and_below()
    {
        var (_, page, _, _) = Open();
        var body = The(page, "body").Box;
        // Column, row and size in cells, as the original's window has them (0x5CAC58).
        foreach (var (slot, column, row, wide, high) in new[]
        {
            (EquipmentSlot.Helmet, 4, 0, 2, 2), (EquipmentSlot.Medallion, 7, 1, 2, 1), (EquipmentSlot.Weapon, 0, 2, 3, 4), (EquipmentSlot.Armor, 3, 2, 4, 5), (EquipmentSlot.Shield, 7, 2, 3, 4), (EquipmentSlot.Ring1, 7, 0, 1, 1),
            (EquipmentSlot.Gauntlets, 1, 0, 2, 2), (EquipmentSlot.Ring2, 8, 0, 1, 1), (EquipmentSlot.Boots, 4, 8, 2, 2),
        })
            Assert.AreEqual(new PadBox(body.X + column * 61 + 1, body.Y + row * 61 + 1, wide * 61 - 2, high * 61 - 2), The(page, "worn " + slot).Box, slot.ToString());
        var (sums, load, above) = (The(page, "sum gold").Box, The(page, "load").Box, The(page, "feet").Box.Bottom);
        Assert.IsGreaterThanOrEqualTo(14, sums.Y - above);
        Assert.IsGreaterThanOrEqualTo(14, load.Y - sums.Bottom);
        Assert.IsGreaterThanOrEqualTo(14, PadPicture.PromptLine.Y - load.Bottom);
        Assert.AreEqual(The(page, "grid").Box.Bottom, load.Bottom, 1e-9);
        // Nothing of the line under the body lies on another.
        var line = page.Elements().Where(element => element.Id.StartsWith("sum ", StringComparison.Ordinal) || element.Id.StartsWith("sign ", StringComparison.Ordinal)).OrderBy(element => element.Box.X).ToArray();
        for (var i = 1; i < line.Length; i++) Assert.IsGreaterThanOrEqualTo(line[i - 1].Box.Right, line[i].Box.X);
        Assert.AreEqual(body.Right, line[^1].Box.Right, .01);
    }

    [TestMethod]
    public void The_focus_goes_between_the_bag_and_the_body_and_a_held_direction_stops_there()
    {
        var (_, _, stack, pad) = Open();
        Assert.AreEqual("bag sword", stack.Focus);
        pad.Press(DpadRight);
        Assert.AreEqual("bag arrows", stack.Focus);
        pad.Press(DpadRight);
        Assert.AreEqual("bag ring", stack.Focus);
        pad.Hold(DpadLeft, 3);
        Assert.AreEqual("bag sword", stack.Focus, "a held direction stops at the border");
        pad.Press(DpadLeft);
        StringAssert.StartsWith(stack.Focus, "worn ");
        Go(stack, pad, "worn Weapon");
        pad.Hold(DpadRight, 3);
        Assert.AreEqual("worn Shield", stack.Focus);
        pad.Press(DpadRight);
        StringAssert.StartsWith(stack.Focus, "bag ");
        pad.Press(DpadUp, DpadUp, DpadUp, DpadUp);
        var top = stack.Focus;
        pad.Press(DpadUp);
        Assert.AreEqual(top, stack.Focus, "the bag does not go round");
    }

    [TestMethod]
    public void A_filter_dims_what_does_not_fit_and_moves_nothing()
    {
        var (_, page, stack, pad) = Open();
        var before = page.Elements().Where(element => element.Kind == PadElementKind.Thing && element.Id.StartsWith("bag ", StringComparison.Ordinal)).ToDictionary(element => element.Id, element => element.Box);
        string Lit() => string.Join(" ", page.Elements().Where(element => element.Id.StartsWith("bag ", StringComparison.Ordinal) && element.TakesFocus).Select(element => element.Id[4..]));
        string Part() => page.Elements().Single(element => element.Marked && element.Id.StartsWith("part", StringComparison.Ordinal)).Text;
        foreach (var (name, lit) in new[] { ("Arms 3", "sword arrows bomb"), ("Clothes 1", "ring"), ("Potions, food 1", "potion"), ("Papers 2", "scroll letter"), ("Other 3", "picks stone " + SessionHeroGrid.GoldEntity) })
        {
            Turn(pad, right: true);
            Assert.AreEqual((name, lit), (Part(), Lit()));
            Assert.IsEmpty(PadLayerCheck.Faults(page));
            StringAssert.StartsWith(stack.Focus, "bag ");
            Assert.IsFalse(The(page, stack.Focus!).Grey);
            foreach (var (id, box) in before) Assert.AreEqual((box, !The(page, id).TakesFocus), (The(page, id).Box, The(page, id).Grey), id);
        }
        Turn(pad, right: true);
        Assert.AreEqual("All 10", Part());
        Turn(pad, right: false);
        Assert.AreEqual("Other 3", Part());
    }

    [TestMethod]
    public void A_filter_with_nothing_gives_the_focus_to_the_body_and_the_next_one_takes_it_back()
    {
        var (_, _, stack, pad) = Open(set: bag => bag.Things.RemoveAll(thing => thing.Entity == "ring"));
        Turn(pad, true); Turn(pad, true);
        Assert.AreEqual("worn Weapon", stack.Focus);
        Turn(pad, true);
        Assert.AreEqual("bag potion", stack.Focus);
        Turn(pad, false);
        pad.Press(DpadRight);
        var place = stack.Focus;
        StringAssert.StartsWith(place, "worn ");
        Turn(pad, true);
        Assert.AreEqual(place, stack.Focus, "the player went to the body, so the focus stays there");
    }

    [TestMethod]
    public void The_details_tell_the_thing_in_focus_beside_what_is_worn_there()
    {
        var (bag, page, stack, pad) = Open();
        Assert.AreEqual(("The sword", "Weapon", "sword"), (The(page, "name").Text, The(page, "kind").Text, The(page, "picture").Picture));
        Assert.AreEqual("D 1-5, Speed 5, Weight 40 stone", Facts(page));
        Assert.AreEqual("Against The dagger, which you wear", The(page, "against").Text);
        Go(stack, pad, "bag ring");
        Assert.AreEqual("Against The band, which you wear", The(page, "against").Text);
        Assert.AreEqual((PadPicture.Blue, "Clothes, magickal"), (The(page, "name").Ink!.Value, The(page, "kind").Text));
        Go(stack, pad, "bag potion");
        Assert.IsFalse(page.Elements().Any(element => element.Id == "against"));
        CollectionAssert.AreEqual(new[] { "sword", "ring", "potion" }, bag.Looked, "each is looked at once when the focus comes to it, what is worn is not");
        bag.Silent.Add("letter");
        Go(stack, pad, "bag letter");
        Assert.AreEqual(("The letter", "Weight 40 stone"), (The(page, "name").Text, Facts(page)), "a script that declines the description leaves the name and the weight");
        bag.Ratings = new(1, 1, true) { WeaponMinimumStrength = 14 };
        Go(stack, pad, "worn Weapon");
        Assert.AreEqual("The dagger", The(page, "name").Text);
        Assert.AreEqual(("Weapon, worn: weapon", "D 1-6, Speed 5, Weight 40 stone, Condition 7 of 9"), (The(page, "kind").Text, Facts(page)));
        var away = bag.Away;
        page.Elements();
        Assert.AreEqual(away, bag.Away, "a thing has the focus");
        Go(stack, pad, "worn Boots");
        Assert.AreEqual(("Feet", "Nothing worn"), (The(page, "name").Text, The(page, "kind").Text));
        Assert.IsTrue(bag.Away > away, "an empty place is a look away");
    }

    private static string Facts(IPadPage page) => string.Join(", ", page.Elements().Where(element => element.Id.StartsWith("fact ", StringComparison.Ordinal)).Select(element => $"{element.Text} {element.Detail}"));

    [TestMethod]
    public void The_numbers_stand_row_by_row_with_what_changes_against_the_worn_thing()
    {
        static AreaItemFigure Of(AreaItemFigureKind kind, string value, double amount) => new(kind, value, amount);
        var (_, page, stack, pad) = Open(set: made =>
        {
            made.Figures["sword"] = new(true, [Of(AreaItemFigureKind.Damage, "1\u20135", 3), Of(AreaItemFigureKind.ToHit, "+5", 5), Of(AreaItemFigureKind.Speed, "10", 10), Of(AreaItemFigureKind.Weight, "20", 20)]);
            made.Figures["dagger"] = new(true, [Of(AreaItemFigureKind.Damage, "2\u20137", 4.5), Of(AreaItemFigureKind.Speed, "10", 10), Of(AreaItemFigureKind.Weight, "120", 120)]);
        });
        Assert.AreEqual("Damage 1\u20135, To hit +5, Speed 10, Weight 20 stone", Facts(page));
        Assert.AreEqual("0 \u22121.5 worse, 3 \u2212100 better", string.Join(", ", page.Elements().Where(element => element.Id.StartsWith("change ", StringComparison.Ordinal)).Select(element => $"{element.Id[7..]} {element.Detail} {(element.Ink == PadPicture.Green ? "better" : "worse")}")),
            "a lighter thing is better, and what the worn one does not have is compared with nothing");
        Assert.IsFalse(page.Elements().Any(element => element.Id == "lines"), "nothing is told twice");
        foreach (var change in page.Elements().Where(element => element.Role == PadThingPanel.Change))
            Assert.IsLessThanOrEqualTo(change.Box.X, The(page, "fact " + change.Id[7..]).Box.Right);
        Go(stack, pad, "worn Weapon");
        Assert.IsFalse(page.Elements().Any(element => element.Role == PadThingPanel.Change), "what is worn is compared with nothing");
    }

    [TestMethod]
    public void What_is_held_on_one_thing_does_nothing_to_the_next()
    {
        foreach (var holds in new[] { PadHoldMode.Hold, PadHoldMode.Toggle })
        {
            var (bag, _, stack, made) = Open();
            Go(stack, made, "bag potion");
            var pad = new PadDriver(stack, holds);
            pad.Down(A).Wait(.2);
            if (holds == PadHoldMode.Toggle) pad.Up(A);
            stack.SetFocus("bag scroll"); pad.Wait(1);
            Assert.AreEqual((0, "bag scroll"), (bag.Orders.Count, stack.Focus), $"{holds}: the next one is not used up");
            stack.SetFocus("bag potion"); pad.Wait(1).Up(A).Wait(.1);
            Assert.AreEqual(0, bag.Orders.Count, $"{holds}: nor the first one when the focus comes back");
            pad.Hold(A, .6).Wait(.6);
            Assert.AreEqual("Use potion", string.Join("|", bag.Orders), $"{holds}: a new press counts");
        }
    }

    [TestMethod]
    public void A_number_only_one_of_two_things_has_counts_against_nothing()
    {
        static AreaItemFigure Of(AreaItemFigureKind kind, string value, double amount) => new(kind, value, amount);
        string Against(bool whole)
        {
            var (_, page, _, _) = Open(set: made =>
            {
                made.Figures["sword"] = new(true, [Of(AreaItemFigureKind.Damage, "1\u20135", 3), Of(AreaItemFigureKind.ToHit, "+5", 5), Of(AreaItemFigureKind.Speed, "10", 10)], true);
                made.Figures["dagger"] = new(true, [Of(AreaItemFigureKind.Damage, "1\u20135", 3), Of(AreaItemFigureKind.Range, "9", 9), Of(AreaItemFigureKind.FireDamage, "2\u20134", 3), Of(AreaItemFigureKind.Speed, "10", 10)], whole);
            });
            return Facts(page) + "; " + string.Join(", ", page.Elements().Where(element => element.Role == PadThingPanel.Change).Select(element => element.Detail));
        }
        Assert.AreEqual("Damage 1\u20135, To hit +5, Fire damage 0, Speed 10, Weight 40 stone; +5, \u22123", Against(whole: true));
        Assert.AreEqual("Damage 1\u20135, To hit +5, Speed 10, Weight 40 stone; ", Against(whole: false), "a worn thing that hides a number is not compared with it");
    }

    [TestMethod]
    public void Y_held_frees_the_button_of_its_kind_and_its_sign_stands_on_the_thing()
    {
        var buttons = new PadPutPageTests.Bar();
        buttons.Entries[1] = HotkeyEntry.ForItem("potsherd");
        var (bag, page, stack, pad) = Open(buttons: buttons);
        Go(stack, pad, "bag potion");
        var thumb = PadSlots.ThumbOf(1);
        Assert.AreEqual((thumb.Button, ControllerButtons.None), (The(page, "bag potion").Button, The(page, "bag stone").Button));
        pad.Hold(Y, 1.1);
        Assert.AreEqual((1, page.Layer.Id), (buttons.Done.Count(done => done == "clear 2"), pad.Top));
        Assert.AreEqual(ControllerButtons.None, The(page, "bag potion").Button, "the sign goes with it");
        Go(stack, pad, "bag stone");
        pad.Hold(Y, 1.1);
        Assert.AreEqual((1, PadPutPage.Id), (buttons.Done.Count(done => done == "clear 2"), pad.Top), "where nothing is to be freed it is the press");
        Assert.IsEmpty(bag.Orders);
    }

    [TestMethod]
    public void View_held_is_the_menu_and_a_tap_still_closes()
    {
        var (bag, _, stack, pad) = Open();
        Go(stack, pad, "bag sword");
        pad.Hold(View, .8);
        Assert.AreEqual(PadBagPage.Menu, pad.Top);
        pad.Press(B).Press(View);
        Assert.AreEqual(PadLayer.World, bag.Game.Window);
    }

    [TestMethod]
    public void A_does_the_natural_thing_and_says_which()
    {
        var (bag, _, stack, pad) = Open();
        foreach (var (id, word, order) in new[]
        {
            ("bag letter", "Read", "Read letter"), ("bag picks", "Use lockpicks", "PickLock picks"), ("bag scroll", "Hold: use", "Aim scroll"), ("bag potion", "Hold: use", "Use potion"),
            ("bag sword", "Wear", "Wear sword Weapon"), ("worn Ring2", "Take off", "TakeOff band Ring2"),
        })
        {
            Go(stack, pad, id);
            Assert.AreEqual(word, Says(stack, "A"));
            if (!word.StartsWith("Hold", StringComparison.Ordinal)) { pad.Press(A); Assert.AreEqual(order, bag.Orders[^1]); continue; }
            var before = bag.Orders.Count;
            pad.Press(A);
            Assert.AreEqual(before, bag.Orders.Count, "a press alone uses nothing up");
            pad.Hold(A, .8);
            Assert.AreEqual(order, bag.Orders[^1]);
        }
        foreach (var id in new[] { "bag stone", "bag arrows", "worn Boots", "bag " + SessionHeroGrid.GoldEntity })
        {
            Go(stack, pad, id);
            Assert.AreEqual(id == "worn Boots" ? "L3 , B Back" : "L3 , X More, B Back, R3 Move", pad.Prompts, id);
            var orders = bag.Orders.Count;
            pad.Press(A);
            Assert.AreEqual((orders, stack.Focus), (bag.Orders.Count, id));
        }
    }

    [TestMethod]
    public void What_is_thrown_leaves_the_page_for_the_choice_of_a_target()
    {
        var (bag, _, stack, pad) = Open();
        Go(stack, pad, "bag bomb");
        Assert.AreEqual("Hold: throw", Says(stack, "A"));
        pad.Hold(A, .8);
        Assert.AreEqual(("Throw bomb", (string?)null), (bag.Orders[^1], bag.Told));
        Assert.IsNull(bag.View, "the page is closed");
        Assert.AreEqual(new AreaInventoryDrop(AreaInventoryDropKind.UseIcon, new("bomb", null, 0)), PadBagReleases.Of(PadBagOrder.Throw, "bomb", null, null), "the way of the sign of use");
        // From the menu, and what the game keeps.
        (bag, _, stack, pad) = Open(set: made => made.Keeps = true);
        Go(stack, pad, "bag bomb"); pad.Press(X);
        Assert.AreEqual("do Throw", stack.Focus);
        pad.Press(A);
        Assert.AreEqual(("Throw bomb", "You cannot throw The bomb"), (bag.Orders[^1], bag.Told));
        // Nothing else has the entry.
        foreach (var thing in new[] { "stone", "potion", "sword", "scroll" })
        {
            Go(stack, pad, "bag " + thing); pad.Press(X);
            Assert.IsFalse(stack.Top.Elements().Any(element => element.Id == "do Throw"), thing);
            pad.Press(B);
        }
    }

    [TestMethod]
    public void In_a_round_the_menu_tells_the_points_of_a_throw_and_none_is_ordered_without_them()
    {
        static PadTurnPlan Plan(PadTurnEnd end, int cost) => new(end) { Points = 3, BlowCost = cost };
        foreach (var (turn, detail, refused) in new (PadTurnFromHere, string, string?)[]
        {
            (default, "", null), (new(true, Plan(PadTurnEnd.Strikes, 2)), "2 points", null), (new(true, Plan(PadTurnEnd.Strikes, 0)), "", null),
            (new(true, Plan(PadTurnEnd.Strikes, 2) with { ExertsAt = 0, Exertion = 2 }), "2 points, takes 2 fatigue", null),
            (new(true, Plan(PadTurnEnd.OutOfPoints, 2) with { RefusedAt = 0 }), "too few points", "too few points"), (new(true, null), "not possible now", "not possible now"),
        })
        {
            var (bag, _, stack, pad) = Open(set: made => made.Throw = turn);
            Go(stack, pad, "bag bomb"); pad.Press(X);
            var entry = stack.Top.Elements().Single(element => element.Id == "do Throw");
            Assert.AreEqual((detail, refused is not null), (entry.Detail, entry.Grey), detail);
            pad.Press(B); Go(stack, pad, "bag bomb"); pad.Hold(A, .8);
            Assert.AreEqual(refused is null ? 1 : 0, bag.Orders.Count(order => order == "Throw bomb"), detail);
            if (refused is not null) Assert.AreEqual("You cannot throw The bomb: " + refused, stack.Notice!());
            Assert.AreEqual(refused is null ? new PadTargetWord("Throw", true) : new(refused, false), PadTurnWords.FromHere(turn, new("Throw", true)), "the word at the target");
            if (refused is null) continue;
            bag.Throw = default;
            pad.Hold(A, .8);
            Assert.AreEqual(("Throw bomb", (string?)null), (bag.Orders[^1], stack.Notice!()), "the refusal is not told over the choice");
        }
    }

    [TestMethod]
    public void In_a_round_the_choice_of_a_thing_tells_the_points_and_outside_of_one_nothing()
    {
        static (PadStack Stack, PadDriver Pad, Bag Bag) Choice(PadTurnFromHere turn)
        {
            var (bag, _, stack, pad) = Open(choice: true, set: made => { made.Fitting.UnionWith(["ring", "stone"]); made.Gives = turn; });
            Go(stack, pad, "bag ring");
            return (stack, pad, bag);
        }
        static string Points(PadStack stack) => string.Join("; ", stack.Top.Elements().Where(element => element.Id.StartsWith("points ", StringComparison.Ordinal)).Select(element => $"{element.Text}: {element.Detail}"));
        foreach (var (turn, told) in new (PadTurnFromHere, string)[]
        {
            (default, ""), (new(true, null), ""), (new(true, new(PadTurnEnd.Strikes) { Points = 8, BlowCost = 4 }), "Takes: 4 of 8 points"),
            (new(true, Tired), "Takes: 4 points, you have 3; Too few points: takes 1 fatigue"),
            (new(true, new(PadTurnEnd.OutOfPoints) { Points = 3, BlowCost = 4, RefusedAt = 0 }), "Takes: 4 points, you have 3; : too few points"),
        })
        {
            var (stack, pad, bag) = Choice(turn);
            Assert.AreEqual(told, Points(stack));
            pad.Press(A);
            Assert.AreEqual("Choose ring", bag.Orders[^1], "it only tells");
        }
        // The bag itself tells none.
        Assert.AreEqual("", Points(Open(set: made => made.Gives = new(true, Tired)).Stack));
    }

    [TestMethod]
    public void After_an_act_the_focus_goes_to_the_nearest_thing()
    {
        var (bag, _, stack, pad) = Open();
        Go(stack, pad, "bag potion");
        pad.Hold(A, .8);
        Assert.AreEqual("bag ring", stack.Focus);
        Go(stack, pad, "bag sword");
        pad.Press(A);
        Assert.AreEqual("bag arrows", stack.Focus);
        Assert.IsTrue(bag.Things.Any(thing => thing.Entity == "dagger"));
        Go(stack, pad, "worn Weapon");
        pad.Press(A);
        Assert.AreEqual("worn Weapon", stack.Focus, "the place stays");
        bag.Things.Clear(); pad.Wait(.05);
        Go(stack, pad, "bag " + SessionHeroGrid.GoldEntity);
    }

    [TestMethod]
    public void A_ring_asks_which_hand()
    {
        var (bag, page, stack, pad) = Open();
        Go(stack, pad, "bag ring");
        pad.Press(A);
        Assert.AreEqual(PadBagPage.Menu, pad.Top);
        Assert.IsEmpty(PadLayerCheck.Faults(stack.Top));
        Assert.AreEqual("Ring/nothing there, Second ring/The band", string.Join(", ", stack.Top.Elements().Where(element => element.List is not null).Select(element => $"{element.Text}/{element.Detail}")));
        pad.Press(B);
        Assert.AreSame(page, stack.Top);
        Assert.IsEmpty(bag.Orders);
        pad.Press(A, DpadDown, A);
        Assert.AreEqual("Wear ring Ring2", bag.Orders.Single());
        Assert.AreSame(page, stack.Top);
    }

    [TestMethod]
    public void The_menu_holds_the_rest_and_tells_what_a_repair_does()
    {
        var (bag, _, stack, pad) = Open();
        string Menu(string id)
        {
            Go(stack, pad, id);
            pad.Press(X);
            Assert.IsEmpty(PadLayerCheck.Faults(stack.Top));
            var told = string.Join(", ", stack.Top.Elements().Where(element => element.List is not null).Select(element => $"{(element.Grey ? "-" : "")}{element.Text}{(element.Detail.Length > 0 ? ": " + element.Detail : "")}"));
            pad.Press(B);
            return told;
        }
        Assert.AreEqual("Wear, Repair: mends 12, loses 3 for good, Move in the bag, Drop", Menu("bag sword"));
        bag.Forecast = new(GameSessionFailure.None, ItemRepairStatus.Repaired, 20, 0, true);
        Assert.AreEqual("Wear, Repair: mends 20, takes the fate point, Move in the bag, Drop", Menu("bag sword"));
        bag.Forecast = null;
        Assert.AreEqual("Wear, Repair, Move in the bag, Drop", Menu("bag sword"), "the Original rules tell nothing ahead");
        bag.Forecast = new(GameSessionFailure.RepairUnavailable);
        StringAssert.StartsWith(Menu("bag sword"), "Wear, -Repair: ");
        Assert.AreEqual("Use, Use on yourself, Move in the bag, Drop", Menu("bag scroll"));
        Assert.AreEqual("Use, Use on another, Move in the bag, Drop", Menu("bag potion"), "a potion is drunk at once, as by the right button");
        Assert.AreEqual("Take off, Drop", Menu("worn Weapon"));
        bag.Forecast = null;
        Go(stack, pad, "bag sword");
        pad.Press(X, DpadDown, A);
        Assert.AreEqual("Repair sword", bag.Orders.Single());
        Go(stack, pad, "bag scroll");
        pad.Press(X, DpadDown, A);
        Assert.AreEqual("Use scroll", bag.Orders[^1]);
    }

    [TestMethod]
    public void The_choice_lights_only_what_fits_and_B_drops_it()
    {
        var (bag, page, stack, pad) = Open(choice: true, bag => bag.Fitting.UnionWith(["ring", "stone", "band"]));
        Assert.IsEmpty(PadLayerCheck.Faults(page));
        Assert.AreEqual("bag ring bag stone worn Ring2", string.Join(" ", page.Elements().Where(element => element.TakesFocus).Select(element => element.Id)));
        Assert.AreEqual(("bag ring", "A Choose, B Cancel"), (stack.Focus, pad.Prompts));
        pad.Press(DpadDown, A);
        Assert.AreEqual("Choose stone", bag.Orders.Single());
        pad.Press(X, B);
        Assert.AreEqual("cancel", bag.Orders[^1]);
    }

    [TestMethod]
    public void A_choice_nothing_fits_says_so()
    {
        var (bag, page, stack, pad) = Open(choice: true);
        Assert.IsEmpty(PadLayerCheck.Faults(page));
        Assert.AreEqual("nothing", stack.Focus);
        pad.Press(A);
        Assert.IsEmpty(bag.Orders);
        pad.Press(B);
        Assert.AreEqual("cancel", bag.Orders.Single());
    }

    [TestMethod]
    public void A_thing_in_hand_goes_cell_by_cell_and_A_lays_it_down_where_it_fits()
    {
        var (bag, page, stack, pad) = Open();
        PadElement Hand() => The(stack.Top, PadBagMovePage.InHand);
        string Room() => The(stack.Top, PadBagMovePage.Room).Text;
        Go(stack, pad, "bag potion");
        pad.Press(R3);
        Assert.AreEqual(("bag move", "It fits here", "A Put down, B Put back"), (pad.Top, Room(), pad.Prompts));
        Assert.IsEmpty(PadLayerCheck.Faults(stack.Top));
        Assert.IsTrue(stack.StopsWorld);
        Assert.AreEqual((PadElementKind.Grid, (string?)null), (The(page, "bag potion").Kind, The(page, "bag potion").Picture), "its own cells are empty while it is in hand");
        pad.Press(DpadLeft, DpadLeft);
        Assert.AreEqual(The(page, "bag ring").Box, Hand().Box);
        Assert.AreEqual(("In the way: The ring", true, "B Put back"), (Room(), Hand().Grey, pad.Prompts));
        Assert.IsTrue(PadPicture.Draw(stack, GlyphFamily.Xbox, PadHoldMode.Hold, (text, size, _) => text.Length * size * .5).Any(mark => mark.Kind == PadMarkKind.Fill && mark.Box == Hand().Box && mark.Colour == PadPicture.Occupied with { A = mark.Colour.A }), "the cells under it are lit red");
        pad.Press(A);
        Assert.AreEqual(("bag move", "Lift potion"), (pad.Top, string.Join(",", bag.Orders)), "A does nothing there");
        pad.Stick(0, 1).Wait(.05).Stick(0, 0).Wait(.05);
        Assert.AreEqual(("It fits here", false), (Room(), Hand().Grey), "the left stick moves it too");
        pad.Press(A);
        Assert.AreEqual(("Move potion 13", "bag potion", page), (bag.Orders[^1], stack.Focus, stack.Top));
        Assert.AreEqual("potion", The(page, "bag potion").Picture);

        // At the edge it stays inside the grid, by its whole size.
        Go(stack, pad, "bag sword");
        pad.Press(R3).Hold(DpadDown, 4);
        pad.Hold(DpadRight, 4);
        Assert.AreEqual(The(page, "grid").Box.Right - 1, Hand().Box.Right);
        Assert.AreEqual(The(page, "grid").Box.Bottom - 1, Hand().Box.Bottom);
        Assert.AreEqual("In the way: The bomb", Room());
        var places = string.Join(" ", bag.Things);
        pad.Press(B);
        Assert.AreEqual(("PutBack sword", places, "bag sword", page), (bag.Orders[^1], string.Join(" ", bag.Things), stack.Focus, stack.Top), "B leaves it where it was");
        Assert.AreEqual("sword", The(page, "bag sword").Picture);

        // From the menu, the gold too; and a thing that goes takes the layer with it.
        Go(stack, pad, "bag " + SessionHeroGrid.GoldEntity);
        pad.Press(X, A, DpadLeft, A);
        Assert.AreEqual($"Move {SessionHeroGrid.GoldEntity} 108", bag.Orders[^1]);
        Go(stack, pad, "bag stone");
        pad.Press(R3);
        bag.Things.RemoveAll(thing => thing.Entity == "stone");
        pad.Wait(.05);
        Assert.AreSame(page, stack.Top);
    }

    [TestMethod]
    public void A_drop_goes_to_the_game_and_the_focus_to_the_next_thing()
    {
        var (bag, _, stack, pad) = Open();
        Go(stack, pad, "bag potion");
        pad.Press(X, DpadUp, A);
        Assert.AreEqual(("Drop potion", "bag ring"), (bag.Orders.Single(), stack.Focus));
        Go(stack, pad, "bag sword");
        pad.Press(X);
        Assert.AreEqual("do Wear", stack.Focus, "the menu opens at its first entry, not at the drop of last time");
        pad.Press(B);
        Go(stack, pad, "worn Weapon");
        pad.Press(X, DpadUp, A);
        Assert.AreEqual("Drop dagger Weapon", bag.Orders[^1]);
    }

    [TestMethod]
    public void Y_and_the_menu_put_a_thing_on_a_button()
    {
        var buttons = new PadPutPageTests.Bar();
        buttons.Worn.Add("dagger");
        var (bag, page, stack, pad) = Open(buttons: buttons);
        Go(stack, pad, "bag potion");
        Assert.AreEqual("L3 , A , X More, Y To a button, B Back, R3 Move", pad.Prompts);
        Assert.IsEmpty(PadLayerCheck.Faults(page), string.Join("; ", PadLayerCheck.Faults(page)));
        pad.Press(Y, RB);
        Assert.AreEqual((HotkeyEntry.ForItem("potion"), page.Layer.Id), (buttons.Entries[2], pad.Top), "RB is a slot there and no other page");
        Go(stack, pad, "bag stone");
        pad.Press(X);
        stack.SetFocus("do " + PadPutPage.Title); pad.Wait(.05);
        pad.Press(A);
        Assert.AreEqual(PadPutPage.Id, pad.Top);
        pad.Press(B);
        Go(stack, pad, "worn Weapon");
        pad.Press(Y);
        Assert.AreEqual((page.Layer.Id, 1), (pad.Top, buttons.Told.Count(text => text.Contains("Take it off", StringComparison.Ordinal))));
        pad.Press(X);
        var entry = stack.Top.Elements().Single(element => element.Id == "do " + PadPutPage.Title);
        Assert.AreEqual((true, "take it off first"), (entry.Grey, entry.Detail));
        Assert.IsEmpty(bag.Orders);
        pad.Press(B);
        Go(stack, pad, "worn Boots");
        pad.Press(Y);
        Assert.AreEqual(page.Layer.Id, pad.Top, "an empty place has nothing to give");
    }

    [TestMethod]
    public void The_left_stick_held_for_a_second_puts_the_bag_in_order()
    {
        var (bag, _, stack, pad) = Open();
        double Sign() => stack.Filled(PadBagPage.SortRow);
        Go(stack, pad, "bag letter");
        pad.Down(L3).Stick(.9, 0).Wait(.95);
        Assert.AreEqual(.95 / PadLayer.LongHold, Sign(), .02, "the sign fills");
        Assert.AreEqual((PadBagPage.SortRow, "Hold: put in order"), (stack.Prompts(GlyphFamily.Xbox)[0].Id, Says(stack, "L3")), "it is the first of the prompts");
        pad.Up(L3).Wait(.05);
        Assert.AreEqual((0, 0d, "bag letter"), (bag.Orders.Count, Sign(), stack.Focus), "let go early nothing happens, and the push moved nothing");
        pad.Wait(1);
        Assert.AreEqual("bag letter", stack.Focus, "the stick that still leans moves nothing");
        pad.Stick(0, 0).Wait(.05).Down(L3).Wait(.95);
        Assert.IsEmpty(bag.Orders);
        pad.Wait(3);
        Assert.AreEqual(("Arrange", "bag letter"), (string.Join(",", bag.Orders), stack.Focus), "once, however long it is held, and the focus stays on the thing");
        pad.Up(L3).Wait(.05).Stick(-.9, 0).Wait(.05);
        Assert.AreNotEqual("bag letter", stack.Focus, "then the stick moves the focus again");
    }

    [TestMethod]
    public void With_toggle_one_press_starts_the_filling_and_a_second_one_stops_it()
    {
        var (bag, _, stack, _) = Open(holds: PadHoldMode.Toggle);
        var pad = new PadDriver(stack, PadHoldMode.Toggle).Wait(.05);
        double Sign() => stack.Filled(PadBagPage.SortRow);
        pad.Press(L3).Wait(.65);
        Assert.IsTrue(Sign() is > .6 and < .75);
        pad.Press(L3).Wait(2);
        Assert.AreEqual((0, 0d), (bag.Orders.Count, Sign()), "the second press stops it");
        pad.Press(L3).Wait(1.05);
        Assert.AreEqual(("Arrange", 0d), (string.Join(",", bag.Orders), Sign()));
        pad.Wait(3);
        Assert.HasCount(1, bag.Orders);
        pad.Press(L3).Wait(.6).Press(X);
        pad.Wait(1).Press(B).Wait(2);
        Assert.HasCount(1, bag.Orders, "another layer ends it");
    }

    [TestMethod]
    public void The_page_remembers_the_thing_and_the_frame_leads_on()
    {
        var (bag, _, stack, pad) = Open();
        Go(stack, pad, "bag letter");
        var away = bag.Away;
        var (other, _, _, touched) = Open();
        var before = other.Away;
        new PadFinger(touched).Tap("tab 1");
        Assert.AreEqual((PadPageFrame.ScreenOf(PadTab.Character), true), (other.Game.Window, other.Away > before), "a finger on a tab leads on as RB does");
        pad.Press(B);
        Assert.AreEqual((PadLayer.World, true), (bag.Game.Window, bag.Away > away), "the words of the thing do not go along into the world");
        stack.Follow(PadLayer.World); pad.Press(View);
        bag.Game.Window = PadPageFrame.ScreenOf(PadTab.Inventory); stack.Follow(bag.Game.Window); pad.Wait(.05);
        Assert.AreEqual("bag letter", stack.Focus);
        away = bag.Away;
        pad.Press(RB);
        Assert.AreEqual((PadPageFrame.ScreenOf(PadTab.Character), true), (bag.Game.Window, bag.Away > away));
    }

    [TestMethod]
    public void The_picture_dims_by_the_picture_and_keeps_the_count_readable()
    {
        var (_, _, stack, pad) = Open();
        Turn(pad, true); // arms
        var marks = PadPicture.Draw(stack, GlyphFamily.Xbox, PadHoldMode.Hold, (text, size, heavy) => text.Length * size * .5);
        PadMark Picture(string thing) => marks.First(mark => mark.Kind == PadMarkKind.Picture && mark.Text == thing);
        Assert.AreEqual((PadPicture.White, PadPicture.Paled), (Picture("arrows").Colour, Picture("potion").Colour));
        var count = marks.Last(mark => mark.Kind == PadMarkKind.Text && mark.Text == "30" && mark.Box.X >= Picture("arrows").Box.X);
        Assert.IsTrue(count.Heavy && count.Size >= 22 && marks.Any(mark => mark.Kind == PadMarkKind.Fill && mark.Box.X <= count.Box.X && mark.Box.Right >= count.Box.Right && mark.Box.Y <= count.Box.Y && mark.Colour == PadPicture.Well with { A = mark.Colour.A }));
    }
}
