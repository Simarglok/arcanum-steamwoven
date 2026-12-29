using Arcanum.Presentation;
using Arcanum.Presentation.Pad;

namespace Arcanum.TerrainViewer;

/// <summary>What <see cref="ViewerPadMenu"/> asks of the client.</summary>
internal interface IViewerPadMenuHost
{
    /// <summary>The menu that shows now, and the list of saves.</summary>
    AreaMainMenu? Menu { get; }
    AreaSaveList? Saves { get; }
    void RunMenu(Func<AreaMenuCommand> step);
    void RunSaves(Func<AreaSaveCommand> step);
    void LeaveSaves();
    /// <summary>The Menu button: opens what Escape opens, or closes it.</summary>
    void PressMenu();
    AreaQuitPanel? QuitBox { get; }
    HdPackProblemPanel? HdPackBox { get; }
    /// <summary>The pad plays by its layers, or no longer: the original's question boxes give way to the pad's, and the menu shows the pad's own line.</summary>
    void PadPlays(bool on);
}

/// <summary>The game menu, the list of saves and the game's questions for their pages on the pad. Every order goes the way of a key or a click.</summary>
internal sealed class ViewerPadMenu(IViewerPadMenuHost client) : IPadMenuPort
{
    public AreaMainMenu? Menu => client.Menu;
    public AreaSaveList? Saves => client.Saves;
    public void Run(Func<AreaMenuCommand> step) => client.RunMenu(step);
    public void Run(Func<AreaSaveCommand> step) => client.RunSaves(step);
    public void LeaveSaves() => client.LeaveSaves();

    public IReadOnlyList<IPadPage> Pages => [new PadMenuPage(this), new PadSavesPage(this)];

    private PadQuestionPage[]? _questions;

    /// <summary>The question the game asks now. The boxes that stand over everything come first.</summary>
    public PadQuestionPage? Question => (_questions ??=
    [
        new("close the program", () => client.QuitBox is { Asking: true } box ? new("Quit", box.Text, "Quit", "Go on") : null, yes => client.QuitBox?.Answer(yes)),
        new("HD pack", () => client.HdPackBox is { IsOpen: true } box ? new("HD pack problem", box.Text, "Continue", "Close game") : null, goOn => client.HdPackBox?.Answer(goOn)),
        PadMenuQuestions.Save(this), PadMenuQuestions.Quit(this),
    ]).FirstOrDefault(question => question.Asked);
}
