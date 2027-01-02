using Arcanum.Input;
using Arcanum.Session;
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
    /// <summary>The newest save; null without one.</summary>
    GameSaveEntry? LastSave => null;
    /// <summary>The running game as a new save would say it; null without one.</summary>
    PadSaveNow? Now => null;
    /// <summary>What the window of the saves tells now, such as why a save failed; null when nothing.</summary>
    string? SavesTell => null;
    /// <summary>A window of the original's stands open behind the menu.</summary>
    bool WindowBehind => false;
    /// <summary>A running clock.</summary>
    double Seconds => 0;
    /// <summary>The player wants things to move.</summary>
    bool Moves => false;
}

/// <summary>
/// The main menu with its windows up to a new game. The picture and the focus are those of the original's window, which the menu keeps itself, so this layer draws only its prompts (owner decision 2027-01-02).
/// Left and right change what is in focus in the window of a new character, and go through the ready heroes. The menu in play and the options have pages of their own.
/// </summary>
public sealed class PadMenuPage(IPadMenuPort game) : IPadPage
{
    public const string Choose = "choose";

    public PadLayer Layer { get; } = new(PadPages.Menu, PadLayer.Row(Choose, "Choose", ControllerButtons.A), PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B));

    /// <summary>The screen of a window of the menu; null for the editor, which is the page of the character.</summary>
    public static string? ScreenOf(AreaMenuWindow window) => window switch
    {
        AreaMenuWindow.CharacterEditor => null, AreaMenuWindow.Options => PadPages.Options, AreaMenuWindow.InPlay or AreaMenuWindow.InPlayLimited => PadPages.PlayMenu, _ => PadPages.Menu,
    };

    // The answer to the quit question is its own page's.
    private AreaMainMenu? Open => game.Menu is { QuitPending: false } menu && ScreenOf(menu.Window) == PadPages.Menu ? menu : null;

    public IReadOnlyList<PadElement> Elements() => [];

    public object? Window => game.Menu?.Window;

    public PadBox? LineRoom(PadBox line) => Open?.Window is AreaMenuWindow.PickCharacter or AreaMenuWindow.NewCharacter ? game.Strips?.Room(line) : null;

    public bool Can(string action, string? focus) => Open is { } menu && (action == Choose || Leaves(menu));

    // The first window of the main menu has nothing behind it; its line Exit Game is the way out.
    private static bool Leaves(AreaMainMenu menu) => menu.Window != AreaMenuWindow.Main;

    public string Word(PromptEntry row, string? focus) => row.Id != Choose || Open is not { } menu ? row.Text : menu.Window switch
    {
        AreaMenuWindow.PickCharacter => "Start",
        AreaMenuWindow.NewCharacter => menu.CreationRow switch { AreaNewCharacterRow.Name => "Type a name", AreaNewCharacterRow.Accept or AreaNewCharacterRow.Cancel => row.Text, _ => "Next" },
        _ => row.Text,
    };

    public void Do(string action, string? focus) { if (Open is { } menu) game.Run(menu.Confirm); }

    public bool Move(PadDirection direction, bool again)
    {
        if (Open is not { } menu) return true;
        if (direction is PadDirection.Up or PadDirection.Down && menu.Window != AreaMenuWindow.PickCharacter)
            game.Run(() => { menu.Move(Step(direction), round: !again); return AreaMenuCommand.Nothing; });
        else if (menu.Window == AreaMenuWindow.PickCharacter) game.Run(() => { menu.Browse(Step(direction)); return AreaMenuCommand.Nothing; });
        else if (menu.Window == AreaMenuWindow.NewCharacter) { if (!again) game.Run(() => { menu.TurnCreationRow(Step(direction)); return AreaMenuCommand.Nothing; }); }
        return true;
    }

    private static int Step(PadDirection direction) => direction is PadDirection.Up or PadDirection.Left ? -1 : 1;

    public bool GoBack() { if (Open is { } menu && Leaves(menu)) game.Run(menu.GoBack, cancels: true); return true; }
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
