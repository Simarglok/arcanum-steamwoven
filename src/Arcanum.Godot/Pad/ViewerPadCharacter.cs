using Arcanum.Data.Messages;
using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

/// <summary>What <see cref="ViewerPadCharacter"/> asks of the client.</summary>
internal interface IViewerPadSheetHost : IViewerPadMenuHost
{
    /// <summary>Changes with the session while the hero's own sheet or another person's is open; else null.</summary>
    object? SheetStamp { get; }
    PadHeroPages? SheetPages { get; }
    /// <summary>What a step on the open sheet would answer now; nothing changes.</summary>
    PointChange? SheetPoint(AdvancementTrack track, int index, bool spend);
    /// <summary>The page of a college of the hero or of the person whose sheet is open.</summary>
    AreaSpellsPageView? SheetCollege(int college);
    AreaNpcSheetPages? SheetPerson { get; }
    AreaCharacterSheetTexts SheetTexts { get; }
    SkillTexts? SheetSkillTexts { get; }
    AreaSpellDataLoad? SheetSpells { get; }
    /// <summary>A press on + or − of the original's window.</summary>
    void PressSheet(AreaSheetPage page, int row, bool spend);
    void PressSheetScheme(int scheme);
    bool SheetTurns(bool next, bool press);
    /// <summary>Takes a new floor for the points of the hero, as shutting the sheet and opening it again does.</summary>
    void KeepSheetPoints();
    /// <summary>The main menu, also while a window of its own hides it.</summary>
    AreaMainMenu? AnyMenu { get; }
}

/// <summary>The open character sheet for its page on the pad: the hero's or another person's, or the draft in the editor of a new character. Every order goes the way of a click.</summary>
internal sealed class ViewerPadCharacter(IViewerPadSheetHost client, Func<PadLook> look, PadMeasure measure, bool creation) : IPadCharacterPort
{
    private AreaCreationEditor? Editor => creation && client.AnyMenu is { Window: AreaMenuWindow.CharacterEditor, QuitPending: false, Editor: { Disposed: false } editor } ? editor : null;
    private object? Revision => !creation ? client.SheetStamp : Editor is { } editor ? PadHeroPages.StampOf(editor.Draft) : null;

    public object? Stamp => Revision is { } revision ? (revision, Person, client.SheetTexts, client.SheetSkillTexts, client.SheetSpells) : null;
    public PadHeroPages? Hero => Person is not null ? null : !creation ? client.SheetPages : Editor is { } editor ? PadHeroPages.Of(editor.Draft, Texts, client.SheetSkillTexts, AreaWornIdentity.Marked(editor.Draft)) : null;
    public PointChange? Point(AdvancementTrack track, int index, bool spend) => Person is not null ? null : creation ? Editor?.Draft.QueryHeroPoint(track, index, spend) : client.SheetPoint(track, index, spend);
    public AreaNpcSheetPages? Person => creation ? null : client.SheetPerson;
    public PadLook Look => look();
    /// <summary>The draft of the new character; null while his editor is closed.</summary>
    /// <summary>Another value whenever the draft of the new character may have changed; null while there is none.</summary>
    internal object? DraftStamp => Editor is { } editor ? PadHeroPages.StampOf(editor.Draft) : null;
    internal AreaSchematicsBook? DraftSchematics(IViewerPadSchematicsHost host) => Editor is { } editor ? host.ReadSchematics(editor.Draft) : null;
    /// <summary>A new character has the portrait that was chosen for him, and no body yet.</summary>
    public string? Portrait => creation ? Editor?.Draft.QueryHero() is { Portrait: > 0 and var portrait } ? ViewerPadFaces.NameOf(portrait) : null : ViewerPadFaces.NameOf(Person is { } person ? SessionCombatant.Critter(person.Entity) : SessionCombatant.Hero);
    public AreaCharacterSheetTexts Texts => client.SheetTexts;
    public AreaSpellsPageView? College(int college) => !creation ? client.SheetCollege(college) : Editor is { } editor ? AreaSpellsPage.Build(editor.Draft, client.SheetSpells?.Data, college) : null;

    public void Press(AreaSheetPage page, int row, bool spend)
    {
        if (!creation) { client.PressSheet(page, row, spend); return; }
        Run(editor =>
        {
            switch (page)
            {
                case AreaSheetPage.Stat: editor.PressStat(row, spend); break;
                case AreaSheetPage.Skill: editor.PressSkill(row, spend); break;
                case AreaSheetPage.Tech: editor.PressTech(row, spend); break;
                default: editor.PressSpell(row, spend, client.SheetSpells?.Data); break;
            }
        });
    }

    public void Choose(int scheme) { if (creation) Run(editor => editor.PressScheme(scheme)); else client.PressSheetScheme(scheme); }

    public bool CanTurn => Person is not null && client.SheetTurns(next: true, press: false);
    public void Turn(bool next) => client.SheetTurns(next, press: true);
    public void Keep() { if (!creation) client.KeepSheetPoints(); }
    public double Measure(string text, double size, bool heavy) => measure(text, size, heavy);

    /// <summary>The two buttons of the editor: on to the shop, or back to the choice of the name.</summary>
    public void Finish(bool on)
    {
        if (client.AnyMenu is not { } menu || Editor is null) return;
        client.RunMenu(() => { if (on) return menu.Accept(); menu.Back(); return AreaMenuCommand.Nothing; });
    }

    private void Run(Action<AreaCreationEditor> press) { if (Editor is { } editor) client.RunMenu(() => { press(editor); return AreaMenuCommand.Nothing; }); }
}
