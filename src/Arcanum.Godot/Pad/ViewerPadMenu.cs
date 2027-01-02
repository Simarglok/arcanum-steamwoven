using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.World;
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
    /// <summary>The saves on the disk, what a save made now would call its place, and what the window of the saves tells.</summary>
    (GameSaveLibrary Library, string Location, string? Tells) SavesAre { get; }
    /// <summary>The screen that stands behind the menu.</summary>
    string BehindMenu { get; }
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
/// <param name="pad">Its layers, its clock and its fonts.</param>
internal sealed class ViewerPadMenu(IViewerPadMenuHost client, ViewerPad pad) : IPadMenuPort
{
    public AreaMainMenu? Menu => client.Menu;
    public AreaSaveList? Saves
    {
        get
        {
            if (client.Saves is not { } saves) return null;
            _last = null; // the list may delete the newest save
            return saves;
        }
    }

    public void Run(Func<AreaMenuCommand> step, bool cancels = false) => client.RunMenu(step, cancels);
    public void Run(Func<AreaSaveCommand> step) => client.RunSaves(step);
    public void LeaveSaves() => client.LeaveSaves();

    // Read once for each opening of the menu and of the list.
    private (AreaMainMenu Of, GameSaveEntry? Save)? _last;
    private (AreaSaveList Of, PadSaveNow? Now)? _now;
    private (string Name, DateTime Saved, Texture2D? Picture)? _picture;

    public GameSaveEntry? LastSave
    {
        get
        {
            if (Menu is not { } menu) return null;
            if (_last is not { } read || !ReferenceEquals(read.Of, menu)) _last = read = (menu, client.SavesAre.Library.List().Entries.MaxBy(save => save.SavedAtUtc));
            return read.Save;
        }
    }

    public PadSaveNow? Now
    {
        get
        {
            if (Saves is not { } saves) return null;
            if (_now is not { } read || !ReferenceEquals(read.Of, saves))
                _now = read = (saves, pad.Scene.Session is { } session && session.QueryHero() is not null ? PadSaveNow.Of(AreaSaveList.Summary(session, string.Empty, client.SavesAre.Location)) : null);
            return read.Now;
        }
    }

    public string? SavesTell => client.SavesAre.Tells;
    // A talk stands back from the pad by itself.
    public bool WindowBehind => client.BehindMenu is not (PadLayer.World or PadPages.Choice) && client.BehindMenu != PadPages.Of(InterfaceMode.Dialog) || pad._pages.SpellsShown;
    public double Seconds => pad.ControllerNow;
    public bool Moves => pad._pages.Moves;

    /// <summary>The picture of a save for the canvas, the last one kept; null for the name of anything else.</summary>
    public Texture2D? Picture(string name)
    {
        if (PadSaveWords.SaveOf(name) is not { } save) return null;
        var saved = (Saves?.SelectedEntry ?? LastSave)?.SavedAtUtc ?? default;
        if (_picture is { } kept && kept.Name == save && kept.Saved == saved) return kept.Picture;
        using HeldImage image = new Image();
        var read = client.SavesAre.Library.ReadThumbnail(save) is { } png && image.Value.LoadPngFromBuffer(png) == Error.Ok && !image.Value.IsEmpty() ? ImageTexture.CreateFromImage(image) : null;
        _picture = (save, saved, read);
        return read;
    }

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

    public IReadOnlyList<IPadPage> Pages => [new PadMenuPage(this), new PadPlayMenuPage(this, () => pad.Layers), new PadOptionsPage(this, () => pad.Layers, pad.Measure), new PadSavesPage(this, SaveName, () => pad.Layers),
        new PadShowPage(PadPages.Movie, "Skip", null, () => client.MovieRuns, _ => client.EndMovie()), new PadShowPage(PadPages.Slides, "Next", "Leave", () => client.SlideRuns, client.EndSlide)];

    private PadQuestionPage[]? _questions;

    /// <summary>The question the game asks now. The boxes that stand over everything come first.</summary>
    public PadQuestionPage? Question => (_questions ??=
        PadMenuQuestions.All(this,
            (() => client.QuitBox is { Asking: true } box ? box.Text : null, yes => client.QuitBox?.Answer(yes)),
            (() => client.HdPackBox is { IsOpen: true } box ? box.Text : null, goOn => client.HdPackBox?.Answer(goOn)),
            (() => client.DeathQuestion, client.AnswerDeath))).FirstOrDefault(question => question.Asked);
}
