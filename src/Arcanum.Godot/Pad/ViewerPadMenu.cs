using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>What <see cref="ViewerPadMenu"/> asks of the client.</summary>
internal interface IViewerPadMenuHost
{
    /// <summary>The menu that shows now, and the list of saves.</summary>
    AreaMainMenu? Menu { get; }
    AreaSaveList? Saves { get; }
    /// <summary>The picture of the window with the two strips that shows now, and whether its message window tells something; null for any other one.</summary>
    (Control Picture, bool Tells)? StripScreen { get; }
    void RunMenu(Func<AreaMenuCommand> step, bool cancels = false);
    void RunSaves(Func<AreaSaveCommand> step);
    void LeaveSaves();
    /// <summary>The Menu button: opens what Escape opens, or closes it.</summary>
    void PressMenu();
    AreaQuitPanel? QuitBox { get; }
    /// <summary>What the game asks after the hero's death; null while it asks nothing.</summary>
    string? DeathQuestion { get; }
    void AnswerDeath(bool load);
    /// <summary>A press would end the movie that plays, or the slide that shows.</summary>
    bool MovieRuns { get; }
    bool SlideRuns { get; }
    void EndMovie();
    /// <summary>Ends the slide, or with it the whole show.</summary>
    void EndSlide(bool all);
    HdPackProblemPanel? HdPackBox { get; }
    /// <summary>The pad plays by its layers, or no longer: the original's question boxes give way to the pad's, and the menu shows the pad's own line.</summary>
    void PadPlays(bool on);
    /// <summary>The focused row of the open menu is lit again, after a pointer darkened it.</summary>
    void LightMenuFocus();
    /// <summary>The theme is another one: the options name it.</summary>
    void MenuThemeChanged();
}

/// <summary>The game menu, the list of saves and the game's questions for their pages on the pad. Every order goes the way of a key or a click.</summary>
internal sealed class ViewerPadMenu(IViewerPadMenuHost client) : IPadMenuPort
{
    public AreaMainMenu? Menu => client.Menu;
    public AreaSaveList? Saves => client.Saves;
    public void Run(Func<AreaMenuCommand> step, bool cancels = false) => client.RunMenu(step, cancels);
    public void Run(Func<AreaSaveCommand> step) => client.RunSaves(step);
    public void LeaveSaves() => client.LeaveSaves();

    public PadStripScreen? Strips
    {
        get
        {
            if (client.StripScreen is not { } strips) return null;
            var (view, at) = (strips.Picture.GetViewportRect().Size, strips.Picture.GetGlobalTransformWithCanvas());
            var (scale, left, top) = PadPicture.Place(view.X, view.Y);
            return new(at.Scale.X / scale, (at.Origin.X - left) / scale, (at.Origin.Y - top) / scale, strips.Tells);
        }
    }

    /// <summary>The fields the menu and the list of saves type into.</summary>
    public IPadTextField[] Fields => [SaveName, new PadHeroName(this)];
    private PadSaveName SaveName => _saveName ??= new(this);
    private PadSaveName? _saveName;

    public IReadOnlyList<IPadPage> Pages => [new PadMenuPage(this), new PadSavesPage(this, SaveName),
        new PadShowPage(PadPages.Movie, "Skip", null, () => client.MovieRuns, _ => client.EndMovie()), new PadShowPage(PadPages.Slides, "Next", "Leave", () => client.SlideRuns, client.EndSlide)];

    private PadQuestionPage[]? _questions;

    /// <summary>The question the game asks now. The boxes that stand over everything come first.</summary>
    public PadQuestionPage? Question => (_questions ??=
        PadMenuQuestions.All(this,
            (() => client.QuitBox is { Asking: true } box ? box.Text : null, yes => client.QuitBox?.Answer(yes)),
            (() => client.HdPackBox is { IsOpen: true } box ? box.Text : null, goOn => client.HdPackBox?.Answer(goOn)),
            (() => client.DeathQuestion, client.AnswerDeath))).FirstOrDefault(question => question.Asked);
}
