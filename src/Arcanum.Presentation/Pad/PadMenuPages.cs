using Arcanum.Input;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>What the pages of the game menu and of the saves ask of the game and order it.</summary>
public interface IPadMenuPort
{
    /// <summary>The open menu; null while none shows.</summary>
    AreaMainMenu? Menu { get; }
    /// <summary>Runs a step of the menu as a key does, and the command it gives.</summary>
    /// <param name="cancels">The step leads back, so it also takes back a choice that waits for its map.</param>
    void Run(Func<AreaMenuCommand> step, bool cancels = false);
    /// <summary>The open list of saves; null while none shows.</summary>
    AreaSaveList? Saves { get; }
    void Run(Func<AreaSaveCommand> step);
    /// <summary>Closes the list of saves; what opened it is there again.</summary>
    void LeaveSaves();
    /// <summary>Where the original's window with the two strips stands that shows now; null for any other window.</summary>
    PadStripScreen? Strips => null;
}

/// <summary>
/// The game menu, the main menu with its windows up to a new game, and the options. The picture and the focus are those of the original's window, which the menu keeps itself, so this layer
/// draws only its prompts. Left and right change what is in focus in the options and in the window of a new character, and go through the ready heroes; LB and RB turn the page of the options.
/// </summary>
public sealed class PadMenuPage(IPadMenuPort game) : IPadPage
{
    public const string Choose = "choose", PageBefore = "page before", PageAfter = "page after";

    public PadLayer Layer { get; } = new(PadPages.Menu, PadLayer.Row(Choose, "Choose", ControllerButtons.A), PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B),
        PadLayer.Row(PageBefore, "Previous page", ControllerButtons.LB), PadLayer.Row(PageAfter, "Next page", ControllerButtons.RB));

    /// <summary>The windows of the menu this page stands for: all but the editor, which is the page of the character.</summary>
    public static bool Shows(AreaMenuWindow window) => window != AreaMenuWindow.CharacterEditor;

    // The answer to the quit question is its own page's.
    private AreaMainMenu? Open => game.Menu is { QuitPending: false } menu && Shows(menu.Window) ? menu : null;
    private static bool Options(AreaMainMenu menu) => menu.Window == AreaMenuWindow.Options;
    private static bool OnControl(AreaMainMenu menu) => Options(menu) && menu.OptionsFocus >= 0 && menu.OptionsFocus < menu.Controls.Count;

    public IReadOnlyList<PadElement> Elements() => [];

    public object? Window => game.Menu?.Window;

    public PadBox? LineRoom(PadBox line) => Open?.Window is AreaMenuWindow.PickCharacter or AreaMenuWindow.NewCharacter ? game.Strips?.Room(line) : null;

    public bool Can(string action, string? focus) => Open is { } menu && (action == Choose || (action == PadLayer.Back ? Leaves(menu) : Options(menu)));

    // The first window of the main menu has nothing behind it; its line Exit Game is the way out.
    private static bool Leaves(AreaMainMenu menu) => menu.Window != AreaMenuWindow.Main;

    public string Word(PromptEntry row, string? focus) => row.Id != Choose || Open is not { } menu ? row.Text : menu.Window switch
    {
        AreaMenuWindow.PickCharacter => "Start",
        AreaMenuWindow.NewCharacter => menu.CreationRow switch { AreaNewCharacterRow.Name => "Type a name", AreaNewCharacterRow.Accept or AreaNewCharacterRow.Cancel => row.Text, _ => "Next" },
        _ => OnControl(menu) ? "Change" : row.Text,
    };

    public void Do(string action, string? focus)
    {
        if (Open is not { } menu) return;
        game.Run(() => action switch { PageBefore => menu.TurnPage(-1), PageAfter => menu.TurnPage(1), _ => menu.Confirm() });
    }

    public bool Move(PadDirection direction, bool again)
    {
        if (Open is not { } menu) return true;
        if (direction is PadDirection.Up or PadDirection.Down && menu.Window != AreaMenuWindow.PickCharacter)
            game.Run(() => { menu.Move(Step(direction), round: !again); return AreaMenuCommand.Nothing; });
        else if (menu.Window == AreaMenuWindow.PickCharacter) game.Run(() => { menu.Browse(Step(direction)); return AreaMenuCommand.Nothing; });
        else if (menu.Window == AreaMenuWindow.NewCharacter) { if (!again) game.Run(() => { menu.TurnCreationRow(Step(direction)); return AreaMenuCommand.Nothing; }); }
        // Held, only a slider goes on; a choice of a few words would only flicker.
        else if (OnControl(menu) && (!again || menu.Controls[menu.OptionsFocus].Kind == AreaOptionKind.Slider))
            game.Run(() => menu.Change(menu.OptionsFocus, Step(direction)));
        return true;
    }

    private static int Step(PadDirection direction) => direction is PadDirection.Up or PadDirection.Left ? -1 : 1;

    public bool GoBack() { if (Open is { } menu && Leaves(menu)) game.Run(menu.GoBack, cancels: true); return true; }
}

/// <summary>The list of saves, to save or to load. As with the menu the picture and the chosen row are the original's window's.</summary>
public sealed class PadSavesPage(IPadMenuPort game, PadSaveName name) : IPadPage
{
    public const string Choose = "choose", Delete = "delete", Name = "name";

    public PadLayer Layer { get; } = new(PadPages.Saves, PadLayer.Row(Choose, "Load", ControllerButtons.A), PadLayer.Row(Delete, "Delete", ControllerButtons.X),
        PadLayer.Row(Name, "Type a name", ControllerButtons.Y), PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B));

    private AreaSaveList? Open => game.Saves is { Prompt: AreaSavePrompt.None } saves ? saves : null;

    public IReadOnlyList<PadElement> Elements() => [];

    public PadBox? LineRoom(PadBox line) => game.Strips?.Room(line);

    public bool Can(string action, string? focus) => Open is { } saves && action switch { Choose => saves.Selected >= 0, Delete => saves.SelectedEntry is not null, Name => name.CanBegin, _ => true };

    public string Word(PromptEntry row, string? focus) => row.Id == Choose && Open is { Mode: AreaSaveListMode.Save } ? "Save" : row.Text;

    public void Do(string action, string? focus)
    {
        if (action == Name) name.Begin();
        else if (Open is { } saves) game.Run(action == Delete ? saves.RequestDelete : saves.Confirm);
    }

    public bool Move(PadDirection direction, bool again)
    {
        if (Open is { } saves && direction is PadDirection.Up or PadDirection.Down)
            game.Run(() => { saves.Move(direction == PadDirection.Up ? -1 : 1); return AreaSaveCommand.Nothing; });
        return true;
    }

    public bool GoBack() { if (Open is not null) game.LeaveSaves(); return true; }
}

/// <summary>The questions the menu and the list of saves ask, for their boxes on the pad.</summary>
public static class PadMenuQuestions
{
    /// <summary>Every question the pad answers, the boxes that stand over everything first.</summary>
    /// <param name="game">The game whose menu and saves ask.</param>
    /// <param name="close">The text of the question of the closed window while it asks, and its answer.</param>
    /// <param name="pack">The text of the box of an unusable HD pack while it is open, and its answer.</param>
    /// <param name="death">The text of the question after the hero's death while it asks, and its answer. The rules Original never ask it.</param>
    public static PadQuestionPage[] All(IPadMenuPort game, (Func<string?> Text, Action<bool> Answer) close, (Func<string?> Text, Action<bool> Answer) pack, (Func<string?> Text, Action<bool> Answer) death) =>
    [
        new("close the program", firstLoses: true, () => close.Text() is { } text ? new("Quit", text, "Quit", "Go on") : null, close.Answer),
        new("HD pack", firstLoses: false, () => pack.Text() is { } text ? new("HD pack problem", text, "Continue", "Close game") : null, pack.Answer),
        new("the hero's death", firstLoses: false, () => death.Text() is { } text ? new("The hero is dead", text, "Load", "Main menu") : null, death.Answer),
        Save(game), Quit(game),
    ];

    /// <summary>Whether to leave the running game for the main menu.</summary>
    public static PadQuestionPage Quit(IPadMenuPort game) => new("leave the game", firstLoses: true,
        () => game.Menu is { QuitPending: true } menu ? new("Quit", menu.Texts.Text(AreaMainMenuTexts.QuitQuestion), "Quit", "Go on") : null,
        yes => { if (game.Menu is { } menu) game.Run(() => menu.Answer(yes)); });

    /// <summary>Whether to write over a save or to delete it.</summary>
    public static PadQuestionPage Save(IPadMenuPort game) => new("a save", firstLoses: true,
        () => game.Saves is { Question: { } text } saves ? saves.Prompt == AreaSavePrompt.ConfirmDelete ? new("Delete", text, "Delete", "Keep it") : new("Save", text, "Overwrite", "Keep it") : null,
        yes => { if (game.Saves is { } saves) game.Run(() => saves.Answer(yes)); });
}
