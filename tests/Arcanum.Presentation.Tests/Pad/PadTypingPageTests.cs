using Arcanum.Input;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Input.ControllerButtons;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The letters of the pad over the three texts the game lets the player type, each with its own model of the game behind it.</summary>
[TestClass]
public sealed class PadTypingPageTests
{
    private sealed class Game : IPadMenuPort, IPadNotePort
    {
        public AreaMainMenu? Menu { get; set; }
        public AreaSaveList? Saves { get; set; }
        public PadSaveNow? Now { get; set; }
        public MapNoteEntry Entry { get; } = new();
        public MapNoteEntry? Note => Entry.IsOpen ? Entry : null;
        public List<string> Done { get; } = [];
        public PadTypingPage Page { get; }
        public PadDriver Pad { get; }

        public Game()
        {
            var name = new PadSaveName(this);
            Page = new(name, new PadHeroName(this), new PadNoteText(this));
            Pad = new(new PadStack(PadOriginalPage.Pages(() => { }, null, new PadMenuPage(this), new PadSavesPage(this, name, () => Pad!.Stack))) { Menu = () => Done.Add("menu") });
            Pad.Wait(0);
        }

        public void Follow() => Pad.Stack.Follow(Saves is not null ? PadPages.Saves : Menu is not null ? PadPages.OutsidePanel : PadPages.Of(InterfaceMode.WorldMap), Page.Asked ? Page : null);
        public void Run(Func<AreaMenuCommand> step, bool cancels = false) => step();
        public void Run(Func<AreaSaveCommand> step) { if (step() is { Kind: not AreaSaveCommandKind.None } command) { Done.Add($"{command.Kind} {command.Name}:{command.Description}"); Saves = null; } }
        public void LeaveSaves() => Saves = null;
        public void EndNote(bool accept) { Done.Add($"{(accept ? "accept" : "leave")} {Entry.Text}"); Entry.Close(); }

        public Game Press(params ControllerButtons[] buttons) { foreach (var button in buttons) { Pad.Press(button); Follow(); } return this; }

        public string Key(string id) => Page.Elements().Single(element => element.Id == id).Text;
        public bool Has(string id) => Page.Elements().Any(element => element.Id == id);
        public bool Grey(string id) => Page.Elements().Single(element => element.Id == id).Grey;
        public string Shown => Key("text");

        /// <summary>Puts the focus on a key and presses A.</summary>
        public Game On(string id) { Pad.Stack.SetFocus(id); return Press(A); }

        /// <summary>Types with the keys that show the letters, in the case they are in.</summary>
        public Game Type(string text)
        {
            foreach (var letter in text)
                On(letter == ' ' ? PadTypingPage.Space : Page.Elements().Single(element => element.Id.StartsWith("key", StringComparison.Ordinal) && element.Text == letter.ToString()).Id);
            return this;
        }
    }

    private static Game Saving(params GameSaveEntry[] entries)
    {
        var game = new Game { Saves = new(AreaSaveListMode.Save, entries) };
        game.Follow();
        return game;
    }

    private static Game Naming()
    {
        var game = new Game { Menu = new(AreaMainMenuTexts.Project("test"), null, AreaMenuWindow.Main) };
        game.Menu.Type('s'); game.Menu.Type('n');
        game.Menu.OpenNewCharacter(new AreaNewCharacter(AreaNewCharacterTests.Generic()));
        Assert.AreEqual(AreaMenuWindow.NewCharacter, game.Menu.Window);
        game.Follow();
        return game;
    }

    internal static PadScene Cyrillic()
    {
        var game = new Game();
        game.Entry.Open("Дневник"); game.Follow(); game.Pad.Wait(.5);
        if (game.Has(PadTypingPage.Alphabet)) game.On(PadTypingPage.Alphabet);
        game.Pad.Wait(.5);
        return new("Cyrillic", game.Pad, () => game.Entry.Text, game.Follow);
    }

    internal static IEnumerable<Func<PadScene>> Scenes()
    {
        static PadScene Scene(string name, Game game, Action? begin = null)
        {
            begin?.Invoke(); game.Follow(); game.Pad.Wait(.5);
            return new(name, game.Pad, () => string.Join(", ", game.Done) + "|" + game.Saves?.Description + "|" + game.Menu?.Creation?.NameText() + "|" + game.Entry.Text, game.Follow);
        }
        yield return () => { var game = Saving(); return Scene("name of a save", game, () => game.Press(Y)); };
        // Names of different lengths, the longest a hero can have among them.
        yield return () => { var game = Saving(); game.Now = LongNames; return Scene("name of a save, ready names", game, () => game.Press(Y)); };
        yield return () => { var game = Naming(); return Scene("name of a hero", game, () => game.Menu!.BeginName()); };
        yield return () => { var game = new Game(); return Scene("note", game, () => game.Entry.Open("old")); };
    }

    private static readonly PadSaveNow LongNames = new("Wilhelmina Wetherworth", 50, "Tarant", "01.01.1885 09:00", "01.01.1885");

    [TestMethod]
    public void Ready_names_are_taken_whole_and_leave_the_keys_in_their_rows()
    {
        var game = Saving();
        game.Now = LongNames with { Place = new('x', 49) };
        game.Press(Y);
        Assert.AreEqual(2, game.Page.Elements().Count(element => element.List == PadTypingPage.ReadyList), "one that is too long is left out");
        game.Now = LongNames;
        foreach (var text in new[] { 1, 1.25, 1.5 })
        {
            game.Pad.Stack.Type = () => new(new(text), (words, size, _) => words.Length * size * .45, GlyphFamily.Xbox);
            var elements = game.Pad.Stack.Elements(game.Page);
            Assert.AreEqual(1, elements.Where(element => element.List == PadTypingPage.ReadyList).Select(element => element.Box.Height).Distinct().Count(), "the plates are alike at " + text);
            Assert.IsFalse(elements.Any(element => element.Hidden || element.Kind == PadElementKind.Scroll), "every key in sight at " + text);
            foreach (var row in Enumerable.Range(0, 4)) Assert.AreEqual(1, Enumerable.Range(0, 12).Select(column => elements.Single(element => element.Id == PadTypingPage.Place(row, column)).Box.Y).Distinct().Count(), $"row {row} at {text}");
        }
        game.Pad.Stack.Type = null;
        game.Pad.Stack.SetFocus("ready 2"); game.Pad.Wait(.3);
        StringAssert.StartsWith(game.Pad.Prompts, "A Take");
        game.Press(A);
        Assert.AreEqual("Tarant", game.Saves!.Description);
    }

    [TestMethod]
    public void The_second_of_two_quick_presses_on_Done_reaches_no_window_behind_and_letters_are_not_slowed()
    {
        var game = Naming();
        var stack = game.Pad.Stack;
        game.Menu!.BeginName(); game.Follow(); game.Pad.Wait(.5);
        foreach (var _ in "abc") game.Pad.Quick(A);
        Assert.AreEqual(3, game.Menu.Creation!.NameText().Length, "each press types a letter");
        stack.SetFocus(PadTypingPage.Done);
        game.Pad.Quick(A); game.Follow();
        Assert.IsTrue(stack.LeavesInputToOriginal, "Done counts at once after a letter, and the original's window is there");
        // The client asks this before it gives an A to that window (ViewerPad.Left).
        Assert.IsTrue(stack.RefusesA);
        game.Pad.Wait(.15).Down(A).Wait(.2);
        Assert.IsTrue(stack.RefusesA, "a press that began too early does not count later either");
        game.Pad.Up(A).Wait(.02);
        Assert.IsFalse(stack.RefusesA);
        game.Pad.Down(A);
        Assert.IsFalse(stack.RefusesA, "the next press counts");
    }

    private static readonly GameSaveEntry Old = new("save1", false, 10, DateTime.UnixEpoch, GameSaveDetails.Present, new("Tarant", "Virgil", 3, "Tarant", 1, new(1885, 1, 1, 9, 0, 0), 0, null), false);

    [TestMethod]
    public void A_save_needs_no_name_and_takes_one_in_latin_or_cyrillic()
    {
        var game = Saving();
        Assert.AreEqual("A Save, Y Type a name, B Back", game.Pad.Prompts);
        game.Press(A);
        CollectionAssert.AreEqual(new[] { "SaveNew :" }, game.Done, "nothing has to be typed");

        game = Saving();
        game.Press(Y);
        Assert.AreEqual("typing", game.Pad.Top);
        Assert.AreEqual("A Type, Y Space, B Back, RT Save", game.Pad.Prompts, "there is nothing to delete");
        game.Type("T").Type("arant 2");
        Assert.AreEqual("Tarant 2", game.Saves!.Description, "the first letter is a capital, the next are small");
        game.On(PadTypingPage.Alphabet).Type(" ёж").On(PadTypingPage.Capitals).Type("Ё").Type("ж");
        Assert.AreEqual("Tarant 2 ёжЁж|", game.Shown);
        game.On(PadTypingPage.Capitals).On(PadTypingPage.Capitals).Type("ЮЯ").On(PadTypingPage.Capitals).Type("ю");
        Assert.AreEqual("Tarant 2 ёжЁжЮЯю", game.Saves.Description, "all capitals until they are switched off");
        game.On(PadTypingPage.Done);
        CollectionAssert.AreEqual(new[] { "SaveNew :Tarant 2 ёжЁжЮЯю" }, game.Done);
        Assert.IsFalse(game.Page.Asked);
    }

    [TestMethod]
    public void The_buttons_beside_the_keys_delete_space_and_go_back()
    {
        var game = Saving();
        game.Press(Y).Type("A").Press(Y).Type("b").Press(X);
        Assert.AreEqual("A ", game.Saves!.Description);
        game.Pad.Hold(X, 1); game.Follow();
        Assert.AreEqual("", game.Saves.Description, "held, it deletes all");
        game.Type("C");
        game.Saves.Description = "a😀"; game.Press(X);
        Assert.AreEqual("a", game.Saves.Description, "a sign of two halves goes whole");
        game.Press(X).Type("C").Press(X).On(PadTypingPage.Capitals).On(PadTypingPage.Capitals).Type("c").Press(Menu);
        Assert.AreEqual(0, game.Done.Count, "the Menu button does nothing while a text is typed");
        game.Press(B);
        Assert.AreEqual(PadPages.Saves, game.Pad.Top);
        Assert.AreEqual("c", game.Saves.Description, "what was typed stays");
        game.Press(Y);
        Assert.AreEqual("c|", game.Shown);
        game.Pad.Triggers(0, 1).Triggers(0, 0); game.Follow();
        CollectionAssert.AreEqual(new[] { "SaveNew :c" }, game.Done, "the right trigger is Done");
    }

    [TestMethod]
    public void A_listed_save_takes_no_name_and_another_row_ends_the_typing()
    {
        var game = Saving(Old);
        Assert.AreEqual("A Save, X Delete, B Back", game.Pad.Prompts);
        game.Press(DpadUp, Y).Type("A");
        game.Saves!.Move(1); game.Follow();
        Assert.IsFalse(game.Page.Asked, "a key chose another row");
        game.Saves.Move(-1); game.Follow();
        Assert.IsFalse(game.Page.Asked, "the letters do not come back by themselves");
        game = new Game { Saves = new(AreaSaveListMode.Load, [Old]) }; game.Follow();
        Assert.AreEqual("A Load, X Delete, B Back", game.Pad.Prompts);
    }

    [TestMethod]
    public void A_keyboard_types_into_the_same_text()
    {
        var game = Saving();
        game.Press(Y).Type("A");
        game.Saves!.Description += "bж";
        game.Follow();
        Assert.AreEqual("Abж|", game.Shown);
        game.Type("c");
        Assert.AreEqual("Abжc", game.Saves.Description);

        game = Naming();
        game.Menu!.BeginName(); game.Follow();
        game.Menu.Type('V'); game.Type("I");
        Assert.AreEqual("VI|", game.Shown);
        game.Menu.NameKey(backspace: true);
        Assert.AreEqual("V|", game.Shown);
        game.Menu.NameKey(backspace: false); game.Follow();
        Assert.IsFalse(game.Page.Asked, "Enter ended the typing");

        game = new Game(); game.Entry.Open("Mill"); game.Follow();
        game.Entry.Press(StripEntryKey.Home);
        Assert.AreEqual("|Mill", game.Shown, "the caret of the keyboard counts");
        Assert.IsFalse(game.Page.Can(PadTypingPage.Delete, null));
        game.On(PadTypingPage.Capitals).Type("O");
        Assert.AreEqual("O|Mill", game.Shown);
    }

    [TestMethod]
    public void The_name_of_the_hero_keeps_the_rules_of_its_field()
    {
        var game = Naming();
        Assert.IsFalse(game.Page.Asked);
        game.Menu!.BeginName(); game.Follow();
        Assert.IsFalse(game.Has(PadTypingPage.Alphabet), "the game's encoding has no Cyrillic");
        Assert.IsFalse(new PadHeroName(game).Takes('ж'));
        for (var i = 0; i < 30; i++) game.Press(A);
        Assert.AreEqual(22, game.Menu.Creation!.NameText().Length);
        Assert.IsTrue(game.Grey("key 2 5") && game.Grey(PadTypingPage.Space), "a full field takes no letter");
        Assert.AreEqual("X Delete, B Back, RT Done", game.Pad.Prompts);
        game.Pad.Hold(X, 1); game.Follow();
        Assert.AreEqual("|", game.Shown);
        game.On(PadTypingPage.Done);
        Assert.AreEqual("Enter Name", game.Menu.Creation.NameText(), "Enter gives an empty field the default name");
        Assert.IsFalse(game.Page.Asked);

        game.Menu.BeginName(); game.Follow(); game.Type("V").Press(B);
        Assert.AreEqual("V", game.Menu.Creation.NameText());
        game.Menu.BeginName(); game.Follow(); game.Press(B);
        Assert.AreEqual("V", game.Menu.Creation.NameText(), "left empty, the field takes its old name back");
    }

    [TestMethod]
    public void The_note_of_a_map_ends_as_enter_and_escape_end_it()
    {
        var game = new Game(); game.Entry.Open(""); game.Follow();
        Assert.IsFalse(game.Has(PadTypingPage.Alphabet), "the entry holds one byte a letter");
        Assert.IsFalse(new PadNoteText(game).Takes('ж'));
        for (var i = 0; i < 60; i++) game.Press(A);
        Assert.AreEqual(49, game.Entry.Text.Length);
        Assert.IsTrue(game.Grey("key 2 5"));
        game.Pad.Hold(X, 1); game.Follow();
        game.Type("M").On(PadTypingPage.Done);
        game.Entry.Open("old"); game.Follow(); game.Press(B);
        CollectionAssert.AreEqual(new[] { "accept M", "leave old" }, game.Done);
    }

    [TestMethod]
    public void The_layer_keeps_the_rules_for_sizes_and_reach()
    {
        var game = Saving();
        game.Press(Y);
        CollectionAssert.AreEqual(Array.Empty<string>(), PadLayerCheck.Faults(game.Page).ToArray());
        game.Type("H").On(PadTypingPage.Alphabet);
        CollectionAssert.AreEqual(Array.Empty<string>(), PadLayerCheck.Faults(game.Page).ToArray(), "with something to delete, Cyrillic");
        var box = game.Page.Elements()[0].Box;
        Assert.IsTrue(game.Page.Elements().All(element => element.Box.X >= box.X && element.Box.Right <= box.Right && element.Box.Bottom <= box.Bottom && element.Box.Bottom < PadPicture.PromptLine.Y));
        game = new Game(); game.Entry.Open(""); game.Follow();
        CollectionAssert.AreEqual(Array.Empty<string>(), PadLayerCheck.Faults(game.Page).ToArray(), "without the second alphabet");
    }

    [TestMethod]
    public void The_longest_text_is_seen_whole()
    {
        var game = Saving();
        game.Saves!.Description = new string('Щ', AreaSaveList.DescriptionLength);
        game.Press(Y);
        var marks = PadPicture.Draw(game.Pad.Stack, GlyphFamily.Xbox, PadHoldMode.Hold, (text, size, _) => text.Length * size * .9);
        Assert.AreEqual(AreaSaveList.DescriptionLength, marks.Where(mark => mark.Kind == PadMarkKind.Text && mark.Size == 30 && mark.Text.Length > 1).Sum(mark => mark.Text.Count(letter => letter == 'Щ')));
    }
}
