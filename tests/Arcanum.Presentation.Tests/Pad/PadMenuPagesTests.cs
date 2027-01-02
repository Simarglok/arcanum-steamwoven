using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Input.ControllerButtons;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The game menu, the options, the list of saves and the game's questions, played with the pad over the game's own models.</summary>
[TestClass]
public sealed class PadMenuPagesTests
{
    // The game's side: the menu and the list run the commands the client runs, as far as a page can see them.
    private sealed class Game : IPadMenuPort
    {
        public AreaMainMenu? Menu { get; set; }
        public AreaSaveList? Saves { get; set; }
        public List<string> Done { get; } = [];
        public int Presses { get; private set; }
        public bool Loading { get; set; }

        public PadDriver Pad { get; }
        public GameSaveEntry? LastSave { get; set; } = Entries[0];
        public PadSaveNow? Now { get; set; } = new("Virgil", 3, "Tarant", "01.01.1885 09:00", "01.01.1885");
        public string? SavesTell { get; set; }
        public bool WindowBehind { get; set; }
        public double Seconds { get; set; }
        public bool Moves { get; set; }

        private readonly PadQuestionPage[] _questions;

        public Game()
        {
            _questions = PadMenuQuestions.All(this, (() => Close, yes => { Close = null; Done.Add("close " + yes); }), (() => Pack, yes => { Pack = null; Done.Add("pack " + yes); }), (() => Death, yes => { Death = null; Done.Add("death " + yes); }));
            Pad = new(new PadStack(PadOriginalPage.Pages(() => { }, null, new PadMenuPage(this), new PadPlayMenuPage(this, () => Pad!.Stack), new PadOptionsPage(this, () => Pad!.Stack, Measure), new PadSavesPage(this, new PadSaveName(this), () => Pad!.Stack)))
            {
                Menu = () => { Presses++; if (Menu is null) Open(AreaMenuWindow.InPlay); else (Menu, Saves) = (null, null); Follow(); }
            });
            Pad.Wait(0); // the pad at rest, after which a press counts
        }

        /// <summary>The boxes of the closed window and of the HD pack, which stand by themselves.</summary>
        public string? Close, Pack, Death;
        public PadQuestionPage? Question => _questions.FirstOrDefault(question => question.Asked);

        // What the client tells the layers after each frame.
        public void Follow() => Pad.Stack.Follow(Saves is not null ? PadPages.Saves : Menu is not null ? PadMenuPage.ScreenOf(Menu.Window) ?? PadPages.NewCharacter : PadLayer.World, Question);

        public AreaMainMenu Open(AreaMenuWindow window)
        {
            Menu = new(AreaMainMenuTexts.Project("test"), null, window) { PadInHand = true };
            Menu.SetOptions(new AreaGameOptions(1, 0, true, false, 5, 6, 7));
            Follow();
            return Menu;
        }

        public void Run(Func<AreaMenuCommand> step, bool cancels = false)
        {
            var command = step();
            switch (command.Kind)
            {
                case AreaMenuCommandKind.None: break;
                case AreaMenuCommandKind.ChangeOption: Menu!.SetOptions(command.Option == AreaOption.Difficulty ? Menu.Options! with { Difficulty = command.Value } : Menu.Options! with { Effects = command.Value }); Done.Add($"{command.Option} {command.Value}"); break;
                case AreaMenuCommandKind.Continue: Menu = null; Done.Add("Continue"); break;
                case AreaMenuCommandKind.LoadGame: Saves = new(AreaSaveListMode.Load, Entries); break;
                case AreaMenuCommandKind.SaveGame: Saves = new(AreaSaveListMode.Save, Entries); break;
                default: Done.Add(command.Kind.ToString()); break;
            }
            Follow();
        }

        public void Run(Func<AreaSaveCommand> step)
        {
            if (Loading) return;
            var command = step();
            if (command.Kind != AreaSaveCommandKind.None) Done.Add($"{command.Kind} {command.Name}:{command.Description}");
            Follow();
        }

        public PadStripScreen? Strips { get; set; }
        public void LeaveSaves() { Saves = null; Follow(); }

        public Game Press(params ControllerButtons[] buttons) { Pad.Press(buttons); return this; }
    }

    private static readonly GameSaveEntry[] Entries =
    [
        Entry(GameSaveLibrary.AutoName, "Auto-Save"), Entry("save2", "Before the bridge"), Entry("save1", "Tarant"),
    ];

    private static GameSaveEntry Entry(string name, string description) =>
        new(name, name == GameSaveLibrary.AutoName, 10, DateTime.UnixEpoch, GameSaveDetails.Present, new(description, "Virgil", 3, "Tarant", 1, new(1885, 1, 1, 9, 0, 0), 0, null), false);

    private static string Focused(AreaMainMenu menu) => menu.Texts.Text(menu.Shown[menu.Focus].Message);

    [TestMethod]
    public void The_menu_button_opens_the_menu_and_closes_it_from_every_window_of_it()
    {
        var game = new Game();
        game.Press(Menu);
        Assert.AreEqual(AreaMenuWindow.InPlay, game.Menu!.Window);
        Assert.AreEqual("A Choose, B Back", game.Pad.Prompts);
        game.Press(Menu);
        Assert.IsNull(game.Menu);

        game.Press(Menu);
        game.Menu!.OpenOptionsWindow(); game.Follow();
        game.Press(Menu);
        Assert.IsNull(game.Menu, "from the options");

        game.Press(Menu, DpadDown, A);
        Assert.AreEqual(PadPages.Saves, game.Pad.Top);
        game.Press(Menu);
        Assert.IsNull(game.Saves, "from the list of saves");
        Assert.IsNull(game.Menu);

        game.Press(Menu, B);
        Assert.IsNull(game.Menu, "B closes it too");
        CollectionAssert.AreEqual(new[] { "Continue" }, game.Done);
    }

    [TestMethod]
    public void The_short_menu_has_its_three_lines_and_no_quick_save()
    {
        var game = new Game();
        var menu = game.Open(AreaMenuWindow.InPlayLimited);
        CollectionAssert.AreEqual(new[] { "Options", "Quit", "Continue" }, menu.Shown.Select(button => menu.Texts.Text(button.Message)).ToArray());
        game.Press(DpadUp);
        Assert.AreEqual("Continue", Focused(menu), "a press goes round");
        game.Pad.Hold(DpadUp, 2);
        Assert.AreEqual("Options", Focused(menu), "a direction that is held stops at the end");
        game.Press(DpadDown, DpadDown, A);
        CollectionAssert.AreEqual(new[] { "Continue" }, game.Done);
    }

    [TestMethod]
    public void The_line_of_the_quick_save_is_there_for_the_pad_alone_and_keeps_the_focus()
    {
        var menu = new AreaMainMenu(AreaMainMenuTexts.Project("test"), null, AreaMenuWindow.InPlay);
        string[] Lines() => [.. menu.Shown.Select(button => menu.Texts.Text(button.Message))];
        var usual = new[] { "Save Game", "Load Game", "Options", "Quit", "Continue" };
        CollectionAssert.AreEqual(usual, Lines(), "mouse and keyboard");
        menu.Move(-1);
        menu.PadInHand = true;
        CollectionAssert.AreEqual(new[] { "Quick Save", "Save Game", "Load Game", "Options", "Quit", "Continue" }, Lines());
        Assert.AreEqual("Continue", Focused(menu), "the focus stays on its line");
        menu.PadInHand = false;
        CollectionAssert.AreEqual(usual, Lines());
        Assert.AreEqual("Continue", Focused(menu));

        menu.PadInHand = true;
        menu.Move(1);
        Assert.AreEqual("Quick Save", Focused(menu));
        Assert.AreEqual(AreaMenuCommandKind.QuickSave, menu.Confirm().Kind);
        Assert.AreEqual(AreaMenuCommandKind.None, menu.Type('[').Kind, "it has no letter");
        menu.PadInHand = false;
        Assert.AreEqual("Save Game", Focused(menu), "the line that had the focus went");
        Assert.AreEqual("Quick Save", AreaMainMenuTexts.From(_ => "game text", "test").Text(AreaMainMenuTexts.QuickSaveLine), "the game's file is not asked");
    }

    // The rounds are switched in the options alone: four presses away from the game, and only left, right or A on their own line change them.
    [TestMethod]
    public void The_rounds_are_switched_on_their_own_line_of_the_options()
    {
        var game = new Game();
        var menu = game.Open(AreaMenuWindow.InPlay);
        game.Press(DpadDown, DpadDown, DpadDown, A);
        Assert.AreEqual("", string.Join(",", game.Done), "on the way there nothing changed");
        // presses: one line of the page each
        for (var i = 0; i < 12 && menu.Controls[menu.OptionsFocus].Option != AreaOption.DefaultCombatMode; i++) game.Press(DpadDown);
        Assert.AreEqual(AreaOption.DefaultCombatMode, menu.Controls[menu.OptionsFocus].Option);
        Assert.AreEqual("", string.Join(",", game.Done));
        game.Press(DpadRight);
        CollectionAssert.AreEqual(new[] { "DefaultCombatMode 1" }, game.Done);
    }

    [TestMethod]
    public void In_the_options_left_and_right_change_and_the_shoulders_turn_the_page()
    {
        var game = new Game();
        var menu = game.Open(AreaMenuWindow.InPlay);
        game.Press(DpadDown, DpadDown, DpadDown, A);
        Assert.AreEqual(AreaMenuWindow.Options, menu.Window);
        Assert.AreEqual("A Next value, B Back", game.Pad.Prompts);
        Assert.AreEqual(AreaOption.Difficulty, menu.Controls[menu.OptionsFocus].Option);
        game.Press(DpadRight, DpadLeft, DpadLeft, DpadLeft);
        CollectionAssert.AreEqual(new[] { "Difficulty 2", "Difficulty 1", "Difficulty 0", "Difficulty 2" }, game.Done, "a list goes round");
        game.Done.Clear();
        game.Pad.Hold(DpadRight, 2);
        Assert.AreEqual(1, game.Done.Count, "held, a list changes once");
        game.Done.Clear();

        foreach (var page in new[] { AreaOptionsPage.Video, AreaOptionsPage.Sound, AreaOptionsPage.Controls, AreaOptionsPage.Gamepad, AreaOptionsPage.Game }) { game.Press(RB); Assert.AreEqual(page, menu.Page); }
        game.Press(LB, LB, LB);
        Assert.AreEqual(AreaOptionsPage.Sound, menu.Page);
        Assert.AreEqual(AreaOption.Effects, menu.Controls[menu.OptionsFocus].Option);
        game.Pad.Hold(DpadRight, 3);
        Assert.AreEqual("Effects 10", game.Done[^1], "held, a slider goes on to its end");
        Assert.AreEqual(5, game.Done.Count);
        game.Done.Clear();

        // The buttons of the pages stand after the controls; nothing is changed there.
        game.Press(DpadUp);
        Assert.AreEqual("A Choose, B Back", game.Pad.Prompts);
        game.Press(DpadRight);
        Assert.AreEqual(0, game.Done.Count);
        game.Press(B);
        Assert.AreEqual(AreaMenuWindow.InPlay, menu.Window, "B goes one step back, not out of the menu");
        Assert.AreSame(menu, game.Menu);
        Assert.AreEqual("Options", Focused(menu), "on the line that opened them");
    }

    [TestMethod]
    public void Options_opened_alone_end_with_B()
    {
        var game = new Game();
        game.Open(AreaMenuWindow.InPlay).OpenOptionsWindow(); game.Follow();
        game.Press(B);
        Assert.IsNull(game.Menu);
    }

    [TestMethod]
    public void The_stick_moves_and_changes_as_the_directions_do()
    {
        var game = new Game();
        var menu = game.Open(AreaMenuWindow.InPlay);
        game.Pad.Stick(0, 1).Wait(.1).Stick(0, 0).Wait(.1);
        Assert.AreEqual("Save Game", Focused(menu));
    }

    [TestMethod]
    public void Every_save_is_reached_and_saved_over_loaded_or_deleted_after_a_question()
    {
        var game = new Game();
        game.Open(AreaMenuWindow.InPlay);
        game.Press(DpadDown, A);
        Assert.AreEqual("A Save, X Delete, B Back", game.Pad.Prompts);
        Assert.AreEqual(1, game.Saves!.Selected);
        var seen = new List<string?>();
        game.Pad.Hold(DpadUp, 2);
        for (var i = 0; i < game.Saves.RowCount; i++) { seen.Add(game.Saves.SelectedEntry?.Name); game.Press(DpadDown); }
        CollectionAssert.AreEqual(new[] { null, GameSaveLibrary.AutoName, "save2", "save1" }, seen);

        // The row of the new save: no name is needed, and there is nothing to delete.
        game.Pad.Hold(DpadUp, 2);
        Assert.AreEqual("A Save, Y Type a name, B Back", game.Pad.Prompts);
        game.Press(X, A);
        CollectionAssert.AreEqual(new[] { "SaveNew :" }, game.Done);
        game.Done.Clear();

        game.Press(DpadDown, DpadDown, A);
        Assert.AreEqual("question a save", game.Pad.Top);
        Assert.AreEqual("A Choose, B Keep it", game.Pad.Prompts);
        Assert.AreEqual("Overwrite \"Before the bridge\"?", game.Pad.Stack.Top.Elements().Single(element => element.Id == "text").Text);
        game.Press(DpadDown, B);
        Assert.AreEqual(PadPages.Saves, game.Pad.Top);
        Assert.AreEqual(0, game.Done.Count, "B keeps the save");
        game.Press(A, A);
        Assert.AreEqual(0, game.Done.Count, "a second A by habit keeps it too");
        game.Press(A, DpadLeft, A);
        CollectionAssert.AreEqual(new[] { "Overwrite save2:Before the bridge" }, game.Done);
        game.Done.Clear();

        game.Press(X);
        Assert.AreEqual("Delete \"Before the bridge\"?", game.Pad.Stack.Top.Elements().Single(element => element.Id == "text").Text);
        game.Press(DpadLeft, B, X, A);
        Assert.AreEqual(0, game.Done.Count, "the question opens on the answer that keeps the save, each time anew");
        game.Press(X, DpadLeft, A);
        CollectionAssert.AreEqual(new[] { "Delete save2:" }, game.Done, "the first answer is one step away");
        game.Done.Clear();

        game.Press(B);
        Assert.AreEqual(PadPages.PlayMenu, game.Pad.Top, "the menu is there again");
        game.Press(DpadDown, A, A);
        CollectionAssert.AreEqual(new[] { $"Load {GameSaveLibrary.AutoName}:" }, game.Done);
        game.Done.Clear();
        game.Loading = true;
        game.Press(A, DpadDown);
        Assert.AreEqual(0, game.Done.Count);
        Assert.AreEqual(0, game.Saves!.Selected, "a load that runs takes no step");
    }

    [TestMethod]
    public void The_quit_question_holds_the_pad_until_it_is_answered()
    {
        var game = new Game();
        var menu = game.Open(AreaMenuWindow.InPlay);
        game.Press(DpadUp, DpadUp, A);
        Assert.IsTrue(menu.QuitPending);
        Assert.AreEqual("question leave the game", game.Pad.Top);
        Assert.AreEqual("A Choose, B Go on", game.Pad.Prompts);
        var presses = game.Presses;
        game.Press(Menu, X, LB, DpadUp, DpadDown);
        Assert.AreEqual(presses, game.Presses, "the Menu button does nothing here");
        Assert.IsTrue(menu.QuitPending);
        game.Press(B);
        Assert.IsFalse(menu.QuitPending);
        Assert.AreEqual("Quit", Focused(menu));
        Assert.AreEqual(0, game.Done.Count);
        game.Press(A, A);
        Assert.AreEqual(0, game.Done.Count, "a second A by habit goes on");
        game.Press(A, DpadLeft, A);
        CollectionAssert.AreEqual(new[] { "QuitToMenu" }, game.Done);
    }

    internal static IEnumerable<Func<PadScene>> Scenes()
    {
        static PadScene Scene(string name, Action<Game> begin)
        {
            var game = new Game();
            begin(game); game.Follow(); game.Pad.Wait(.5);
            return new(name, game.Pad, () => string.Join(", ", game.Done) + "|" + game.Presses + "|" + game.Saves?.Prompt + "|" + game.Menu?.QuitPending, game.Follow);
        }
        foreach (var window in new[] { AreaMenuWindow.InPlay, AreaMenuWindow.Main }) yield return () => Scene("menu " + window, game => game.Open(window));
        foreach (var id in new[] { PadPages.Movie, PadPages.Slides })
            yield return () =>
            {
                // One press ends one part, and the next part runs at once.
                var parts = 0;
                var pad = new PadDriver(new PadStack(new PadPages(screen => new PadOriginalPage(screen), new PadShowPage(id, "Next", null, () => true, _ => parts++))));
                pad.Stack.Follow(id); pad.Wait(.5);
                return new(id, pad, () => parts.ToString(System.Globalization.CultureInfo.InvariantCulture), () => pad.Stack.Follow(id));
            };
        yield return () => Scene("options", game => game.Open(AreaMenuWindow.InPlay).OpenOptionsWindow());
        yield return () => Scene("question of the closed window", game => game.Close = "Quit?");
        yield return () => Scene("question of the HD pack", game => game.Pack = "The pack cannot be used.");
        yield return () => Scene("question of the end", game => { game.Open(AreaMenuWindow.InPlay); game.Press(DpadUp, DpadUp, A); Assert.IsNotNull(game.Question); });
        foreach (var mode in new[] { AreaSaveListMode.Load, AreaSaveListMode.Save }) yield return () => Scene("saves " + mode, game => { game.Open(AreaMenuWindow.InPlay); game.Saves = new(mode, Entries); });
        foreach (var button in new[] { A, X })
            yield return () => Scene("question of a save " + button, game =>
            {
                game.Open(AreaMenuWindow.InPlay); game.Saves = new(AreaSaveListMode.Save, Entries); game.Follow();
                game.Press(DpadDown, DpadDown, button);
                Assert.IsNotNull(game.Question);
            });
    }

    [TestMethod]
    public void A_question_lies_over_the_pads_own_layers_and_leaves_them()
    {
        PadQuestion? asked = null; var answers = new List<bool>();
        var question = new PadQuestionPage("test", false, () => asked, answer => { answers.Add(answer); asked = null; });
        var stack = new PadStack(new PadPages(screen => new PadOriginalPage(screen)));
        var list = new TestPage(new("list"), new PadElement("a", PadElementKind.Entry, new(100, 100, 300, 72), "a", 24));
        stack.Follow("bag"); stack.Open(list);
        asked = new("Quit", "Quit the game?", "Quit", "Go on");
        var (a, none) = (new PadFrame(A), default(PadFrame));
        void Play(params PadFrame[] changes) { stack.Play("bag", changes, none, PadHoldMode.Hold, .02, question.Asked ? question : null); stack.Follow("bag", question.Asked ? question : null); }
        Play(a, none);
        Assert.AreEqual(0, answers.Count, "a press from before the question does not answer it");
        Assert.AreSame(question, stack.Top);
        Assert.IsTrue(stack.StopsWorld);
        stack.Play("bag", [], none, PadHoldMode.Hold, .3, question);
        Play(a, none, a, none);
        CollectionAssert.AreEqual(new[] { true }, answers, "two quick presses give one answer");
        Assert.AreSame(list, stack.Top, "the layer below is as it was");
        Assert.AreEqual(0, list.Done.Count);
        question.Do(PadQuestionPage.Choose, PadQuestionPage.First); question.GoBack();
        Assert.AreEqual(1, answers.Count, "without a question nothing is answered");
        Assert.AreEqual(0, question.Elements().Count);
    }

    [TestMethod]
    public void Every_question_opens_on_an_answer_that_loses_nothing()
    {
        // What a press of A gives in each question as it opens. A new question fails here until it is judged too.
        var safe = new Dictionary<string, string>
        {
            ["question close the program"] = "Go on", ["question HD pack"] = "Continue", ["question a save"] = "Keep it", ["question leave the game"] = "Go on",
            ["question the hero's death"] = "Load",
        };
        var game = new Game();
        var given = new List<bool>();
        string? close = null, pack = null, death = null;
        var questions = PadMenuQuestions.All(game, (() => close, given.Add), (() => pack, given.Add), (() => death, given.Add));
        CollectionAssert.AreEquivalent(safe.Keys, questions.Select(question => question.Layer.Id).ToArray());
        CollectionAssert.AreEqual(new[] { AreaSavePrompt.None, AreaSavePrompt.ConfirmOverwrite, AreaSavePrompt.ConfirmDelete }, Enum.GetValues<AreaSavePrompt>(), "a new question over a save is judged below too");
        void Holds(string id, bool answer)
        {
            var question = questions.First(page => page.Asked);
            Assert.AreEqual(id, question.Layer.Id);
            Assert.AreEqual(safe[id], question.Elements().Single(element => element.Id == question.Layer.FirstFocus).Text, id);
            var stack = new PadStack(new PadPages(screen => new PadOriginalPage(screen)));
            stack.Follow("bag", question);
            stack.Play("bag", [default], default, PadHoldMode.Hold, .02, question); // a press counts only after the box has stood once
            given.Clear();
            stack.Play("bag", [new PadFrame(A), default], default, PadHoldMode.Hold, .02, question);
            if (given.Count > 0) Assert.AreEqual(answer, given.Single(), id);
            else Assert.IsFalse(question.Asked, id + " is answered");
            Assert.AreEqual(0, game.Done.Count, id);
        }
        close = "Quit?"; Holds("question close the program", false); close = null;
        pack = "The pack cannot be used."; Holds("question HD pack", true); pack = null;
        death = "You have died."; Holds("question the hero's death", true); death = null;
        game.Open(AreaMenuWindow.InPlay);
        game.Press(DpadUp, DpadUp, A); Holds("question leave the game", false);
        game.Press(DpadDown, DpadDown, DpadDown, A, DpadDown);
        game.Press(A); Holds("question a save", false);
        game.Press(X); Holds("question a save", false);
    }

    [TestMethod]
    public void The_question_box_keeps_the_rules_of_the_layers()
    {
        foreach (var text in new[] { "Quit?", string.Join(' ', Enumerable.Repeat("word", 60)), "one\ntwo\nthree", new string('x', 2000) })
        {
            var faults = PadLayerCheck.Faults(new PadQuestionPage("test", false, () => new("HD pack problem", text, "Continue", "Close game"), _ => { }));
            Assert.AreEqual(0, faults.Count, string.Join("; ", faults));
        }
        var game = new Game();
        game.Open(AreaMenuWindow.InPlay);
        Assert.AreEqual(string.Empty, string.Join("; ", PadLayerCheck.Faults(game.Pad.Stack.Top)), "the menu in play");
        game.Menu!.OpenOptionsWindow();
        foreach (var turn in Enum.GetValues<AreaOptionsPage>()) { game.Follow(); Assert.AreEqual(string.Empty, string.Join("; ", PadLayerCheck.Faults(game.Pad.Stack.Top)), turn.ToString()); game.Press(RB); }
        foreach (var mode in Enum.GetValues<AreaSaveListMode>()) { game.Saves = new(mode, Entries); game.Follow(); Assert.AreEqual(string.Empty, string.Join("; ", PadLayerCheck.Faults(game.Pad.Stack.Top)), mode.ToString()); }
    }

    [TestMethod]
    public void The_menu_button_is_the_layers_own_where_they_use_it_and_dead_on_the_other_panels()
    {
        var opened = 0;
        var own = new TestPage(new("own", PadLayer.Row("mine", "Mine", ControllerButtons.Menu)));
        var driver = new PadDriver(new PadStack(new PadPages(screen => new PadOriginalPage(screen), own)) { Menu = () => opened++ });
        foreach (var (screen, times) in new[] { (PadLayer.World, 1), (PadPages.Of(InterfaceMode.Barter), 2), (PadPages.OutsidePanel, 2), ("own", 2) })
        {
            driver.Stack.Follow(screen); driver.Wait(0).Press(ControllerButtons.Menu);
            Assert.AreEqual(times, opened, screen);
        }
        CollectionAssert.AreEqual(new[] { "mine" }, own.Done);
    }

    // The main menu on the way to a new character, as the client opens its windows.
    private static (Game Game, AreaMainMenu Menu) NewCharacter()
    {
        var game = new Game();
        var menu = game.Open(AreaMenuWindow.Main);
        game.Press(A).Press(A).Press(DpadDown, A);
        Assert.AreEqual("OpenNewCharacter", game.Done.Single(), menu.Window.ToString());
        menu.OpenNewCharacter(new AreaNewCharacter(AreaNewCharacterTests.Generic()));
        game.Follow();
        return (game, menu);
    }

    [TestMethod]
    public void B_leads_back_through_the_main_menu_and_does_nothing_at_its_first_window()
    {
        foreach (var reopened in new[] { false, true })
        {
            var game = new Game { Menu = new(AreaMainMenuTexts.Project("test"), null, reopened: reopened) { PadInHand = true } };
            game.Follow();
            Assert.AreEqual("A Choose", game.Pad.Prompts, "no way back is offered");
            game.Press(B).Press(B);
            Assert.AreEqual((0, AreaMenuWindow.Main), (game.Done.Count, game.Menu!.Window), "the program does not end by B");
            game.Press(A).Press(A);
            Assert.AreEqual(AreaMenuWindow.NewGame, game.Menu.Window);
            Assert.AreEqual("A Choose, B Back", game.Pad.Prompts);
            game.Press(B); Assert.AreEqual(AreaMenuWindow.SinglePlayer, game.Menu.Window);
            game.Press(B); Assert.AreEqual(AreaMenuWindow.Main, game.Menu.Window);
        }
    }

    private static double Measure(string text, double size, bool heavy) => text.Length * size * .5;

    private static string[] Words(Game game) => [.. PadPicture.Draw(game.Pad.Stack, GlyphFamily.Xbox, PadHoldMode.Hold, Measure).Where(mark => mark.Kind == PadMarkKind.Text).Select(mark => mark.Text)];
    private static PadElement? Shown(Game game, string id) => game.Pad.Stack.Top.Elements().FirstOrDefault(element => element.Id == id);

    [TestMethod]
    public void The_menu_in_play_opens_on_the_quick_save_and_tells_what_the_first_three_lines_lead_to()
    {
        var game = new Game();
        for (var time = 0; time < 2; time++)
        {
            game.Press(Menu);
            Assert.AreEqual("Quick Save", Focused(game.Menu!), "each time anew");
            Assert.AreEqual(game.Pad.Stack.Focus, "line " + AreaMainMenuTexts.QuickSaveLine);
            CollectionAssert.IsSubsetOf(new[] { "Saves at once, in one step.", "The last save", "[auto] Auto-Save", "Virgil, level 3" }, Words(game));
            game.Press(DpadDown, DpadDown, DpadDown);
            Assert.IsNull(Shown(game, "side"), "the options say enough by their name");
            game.Press(DpadUp);
            Assert.AreEqual("What was not saved is lost.", Shown(game, "says")!.Text);
            game.Press(Menu);
        }
        game.LastSave = null;
        game.Press(Menu);
        Assert.AreEqual("There is no save yet.", Shown(game, "last")!.Text);
        Assert.IsFalse(game.Pad.Stack.Top.Layer.CoversWorld);
        game.WindowBehind = true;
        Assert.IsTrue(game.Pad.Stack.Top.Layer.CoversWorld, "a window of the original's is not seen behind it");
    }

    [TestMethod]
    public void The_panel_beside_the_menu_comes_and_goes_and_the_menu_stays()
    {
        var game = new Game { Moves = true, Seconds = 10 };
        game.Press(Menu);
        _ = Shown(game, "side");
        game.Seconds += .08;
        Assert.AreEqual(.5, Shown(game, "side")!.Strength, .01);
        Assert.AreEqual(1, Shown(game, "box")!.Strength);
        game.Seconds += 1;
        Assert.AreEqual(1, Shown(game, "side")!.Strength);
        game.Press(DpadDown, DpadDown, DpadDown);
        _ = Shown(game, "side");
        game.Seconds += .04;
        Assert.AreEqual(.75, Shown(game, "side")!.Strength, .01);
        Assert.AreEqual("What was not saved is lost.", Shown(game, "says")!.Text, "what goes still tells what it told");
        Assert.IsTrue(PadPicture.Draw(game.Pad.Stack, GlyphFamily.Xbox, PadHoldMode.Hold, Measure).Any(mark => mark.Text == "What was not saved is lost." && mark.Strength < 1));
        game.Seconds += 1;
        Assert.IsNull(Shown(game, "side"));
    }

    [TestMethod]
    public void A_finger_takes_the_focus_of_the_games_own_window_along()
    {
        var game = new Game();
        var menu = game.Open(AreaMenuWindow.InPlay);
        game.Pad.Wait(.1);
        game.Pad.Stack.SetFocus("line 32"); game.Pad.Wait(.1);
        Assert.AreEqual("Options", Focused(menu));
        game.Press(A);
        game.Pad.Stack.SetFocus("option " + AreaOption.AutoAttack); game.Pad.Wait(.1);
        Assert.AreEqual(AreaOption.AutoAttack, menu.Controls[menu.OptionsFocus].Option);
        game.Press(B);
        // And the mouse or a key that of the pad.
        menu.FocusOn(4); game.Pad.Wait(.1);
        Assert.AreEqual("line 33", game.Pad.Stack.Focus);
    }

    [TestMethod]
    public void The_options_show_every_value_and_what_the_line_in_focus_does()
    {
        var game = new Game();
        var menu = game.Open(AreaMenuWindow.InPlay);
        menu.OpenOptionsWindow(); game.Follow(); game.Pad.Wait(.1);
        CollectionAssert.IsSubsetOf(new[] { "Easy", "Moderate", "Hard", "Done" }, Words(game));
        foreach (var option in Enum.GetValues<AreaOption>().Where(option => AreaOptionTable.Of(option).Shown)) Assert.AreNotEqual(string.Empty, PadOptionWords.Of(option), option + " is explained");
        for (var i = 0; i < Enum.GetValues<AreaOptionsPage>().Length; i++)
        {
            Assert.AreEqual("option " + menu.Controls[0].Option, game.Pad.Stack.Focus, "a page opens on its first line");
            CollectionAssert.AreEqual(menu.Controls.Select(control => menu.OptionsTexts.Label(control)).ToArray(), game.Pad.Stack.Top.Elements().Where(element => element.Values is not null).Select(element => element.Text).ToArray());
            game.Press(RB);
        }
        game.Press(DpadUp);
        Assert.AreEqual(PadOptionsPage.Done, game.Pad.Stack.Focus);
        game.Press(A);
        CollectionAssert.AreEqual(new[] { "Continue" }, game.Done, "Done ends the menu in play, as the game's own button");
    }

    [TestMethod]
    public void The_list_of_saves_shows_the_chosen_one_and_says_why_a_save_failed()
    {
        var game = new Game();
        game.Open(AreaMenuWindow.InPlay);
        game.Press(DpadDown, A, DpadDown); game.Pad.Wait(.1);
        Assert.AreEqual(("save save2", "Before the bridge"), (game.Pad.Stack.Focus, Shown(game, "name")!.Text));
        Assert.AreEqual(Entries.Length + " saves", Shown(game, "count")!.Detail);
        game.SavesTell = "The save failed.";
        Assert.AreEqual("The save failed.", Shown(game, "tells")!.Text);
        // After a delete the game's window has nothing chosen; the pad goes on at the next save.
        game.Saves!.Refresh([Entries[0], Entries[2]], null, clearSelection: true);
        _ = Words(game); game.Pad.Wait(.1);
        Assert.AreEqual("save1", game.Saves.SelectedEntry?.Name);
        game.Saves.Refresh([], null, clearSelection: true); game.Pad.Wait(.1); game.Pad.Hold(DpadUp, 1);
        Assert.AreEqual("A Save, Y Type a name, B Back", game.Pad.Prompts);
        game.Press(Y);
        CollectionAssert.AreEqual(new[] { "Virgil, level 3", "Virgil, 01.01.1885", "Tarant" }, new PadSaveName(game).Ready.ToArray());
    }

    private static PadBox[] Pills(Game game) => [.. PadPicture.Pills(game.Pad.Stack.Prompts(GlyphFamily.Xbox), Measure, null, game.Pad.Stack.LineFrom, game.Pad.Stack.LineRaise, game.Pad.Stack.LineRoom).Select(pill => pill.Box)];

    // The window as the client lays it out: fitted to the height with the HD interface, in whole steps and in the middle without it.
    private static PadStripScreen Laid(int width, int height, double pixel, bool tells = false)
    {
        var (scale, left, top) = PadPicture.Place(width, height);
        return new(pixel / scale, ((width - 800 * pixel) / 2 - left) / scale, ((height - 600 * pixel) / 2 - top) / scale, tells);
    }

    [TestMethod]
    [DataRow(1280, 800, 800 / 600d, true)]
    [DataRow(1920, 1080, 1080 / 600d, true)]
    [DataRow(1280, 960, 960 / 600d, true)]
    [DataRow(3440, 1440, 1440 / 600d, true)]
    [DataRow(1920, 1200, 2d, true)]
    [DataRow(1280, 800, 1d, false)]
    [DataRow(1920, 1080, 1d, false)]
    public void The_prompts_leave_the_round_buttons_of_the_windows_with_two_strips_free(int width, int height, double pixel, bool moved)
    {
        foreach (var tells in new[] { false, true })
        {
            var screen = Laid(width, height, pixel, tells);
            var (game, menu) = NewCharacter();
            game.Strips = screen;
            void Free(string what)
            {
                var pills = Pills(game);
                Assert.IsTrue(pills.Length > 1 && !pills.Any(pill => PadStripScreen.Buttons.Select(screen.Place).Any(button => pill.X < button.Right && button.X < pill.Right && pill.Y < button.Bottom && button.Y < pill.Bottom)), what);
                var window = screen.Place((205, 500, 390, 92));
                Assert.AreEqual(moved, pills.All(pill => pill.X >= window.X && pill.Right <= window.Right && pill.Y >= window.Y && pill.Bottom <= window.Bottom), what + ": in the message window");
                if (!moved) Assert.AreEqual(PadPicture.PromptLine.Right, pills[^1].Right, .01, what);
                // The two lines under the title stay readable.
                else if (tells) Assert.IsTrue(pills[0].Y >= screen.Place((290, 546, 291, 14)).Bottom, what + ": under the words");
                else
                {
                    Assert.AreEqual(window.CentreX, (pills[0].X + pills[^1].Right) / 2, .01, what + ": in the middle");
                    Assert.AreEqual(window.CentreY, pills[0].CentreY, 2 * screen.Scale, what + ": in the middle of its height");
                }
            }
            foreach (var _ in AreaNewCharacterArtLayout.Rows) { Free(menu.CreationRow.ToString()); game.Press(DpadDown); }

            game = new() { Strips = screen };
            menu = game.Open(AreaMenuWindow.Main);
            Assert.AreEqual(PadPicture.PromptLine.Y, Pills(game)[0].Y, "the main menu has no such buttons");
            game.Press(A).Press(A).Press(A);
            Assert.AreEqual(AreaMenuWindow.PickCharacter, menu.Window);
            Free("the ready heroes");

        }
    }

    [TestMethod]
    public void The_ready_heroes_turn_with_every_direction_and_A_starts()
    {
        var game = new Game();
        var menu = game.Open(AreaMenuWindow.Main);
        game.Press(A).Press(A).Press(A);
        Assert.AreEqual(AreaMenuWindow.PickCharacter, menu.Window);
        Assert.AreEqual("A Start, B Back", game.Pad.Prompts);
        game.Press(DpadRight); Assert.AreEqual(1, menu.Hero);
        game.Press(DpadDown); Assert.AreEqual(2, menu.Hero);
        game.Press(DpadLeft, DpadUp); Assert.AreEqual(0, menu.Hero);
        game.Press(A);
        Assert.AreEqual("StartNewGame", game.Done.Single());
    }

    [TestMethod]
    public void The_window_of_a_new_character_goes_through_its_values_both_ways()
    {
        var (game, menu) = NewCharacter();
        var creation = menu.Creation!;
        Assert.AreEqual("A Next, B Back", game.Pad.Prompts);
        var (gender, race) = (creation.Gender, creation.Race);
        game.Press(DpadDown, DpadDown, DpadDown, DpadRight);
        var next = creation.Race;
        Assert.AreNotEqual(race, next);
        game.Press(DpadLeft); Assert.AreEqual(race, creation.Race, "left goes back");
        game.Press(DpadLeft); Assert.AreNotEqual(next, creation.Race, "and the other way round");
        game.Press(DpadRight, A); Assert.AreEqual(next, creation.Race, "A goes on as right does");
        Assert.AreEqual(gender, creation.Gender);
        game.Press(DpadUp, DpadUp);
        Assert.AreEqual(AreaNewCharacterRow.Name, menu.CreationRow);
        Assert.AreEqual("A Type a name, B Back", game.Pad.Prompts);
        game.Press(DpadRight); Assert.IsFalse(creation.TypingName, "the name has no other value");
        game.Press(A); Assert.IsTrue(creation.TypingName);
        menu.PressOutsideName();
        game.Press(DpadDown, DpadDown, DpadDown, DpadDown); Assert.AreEqual((AreaNewCharacterRow.Accept, "A Choose, B Back"), (menu.CreationRow, game.Pad.Prompts));
        game.Press(DpadDown); Assert.AreEqual((AreaNewCharacterRow.Cancel, "A Choose, B Back"), (menu.CreationRow, game.Pad.Prompts));
        game.Press(B);
        Assert.AreEqual((AreaMenuWindow.NewGame, null), (menu.Window, menu.Creation));
    }

    [TestMethod]
    public void A_held_direction_stops_at_the_ends_of_the_new_character()
    {
        var (_, menu) = NewCharacter();
        for (var i = 0; i < 24; i++) menu.Move(1, round: false);
        Assert.AreEqual(AreaNewCharacterRow.Cancel, menu.CreationRow);
        for (var i = 0; i < 24; i++) menu.Move(-1, round: false);
        Assert.AreEqual(0, menu.Focus);
    }

    [TestMethod]
    public void A_show_goes_on_with_A_and_is_left_with_B_while_a_press_does_something()
    {
        var (runs, done) = (true, new List<bool>());
        var slides = new PadShowPage(PadPages.Slides, "Next", "Leave", () => runs, done.Add);
        var movie = new PadShowPage(PadPages.Movie, "Skip", null, () => runs, done.Add);
        var opened = 0;
        var driver = new PadDriver(new PadStack(new PadPages(screen => new PadOriginalPage(screen), slides, movie)) { Menu = () => opened++ });
        driver.Stack.Follow(PadPages.Slides); driver.Wait(0);
        Assert.AreEqual("A Next, B Leave", driver.Prompts);
        driver.Press(A).Press(B).Press(Menu);
        CollectionAssert.AreEqual(new[] { false, true }, done);
        driver.Stack.Follow(PadPages.Movie); driver.Wait(0);
        Assert.AreEqual("A Skip", driver.Prompts);
        driver.Press(B); Assert.AreEqual(3, done.Count, "B skips too");
        runs = false;
        Assert.AreEqual("", driver.Prompts, "between two parts no button is named");
        driver.Press(A).Press(B);
        Assert.AreEqual((3, 0), (done.Count, opened));
    }
}
