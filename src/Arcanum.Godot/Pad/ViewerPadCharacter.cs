using Arcanum.Data.Messages;
using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

/// <summary>What <see cref="ViewerPadCharacter"/> asks of the client.</summary>
internal interface IViewerPadSheetHost
{
    /// <summary>The session while the hero's own sheet or another person's is open; else null.</summary>
    GameSessionOwner? SheetSession { get; }
    AreaNpcSheetPages? SheetPerson { get; }
    AreaCharacterSheetTexts SheetTexts { get; }
    SkillTexts? SheetSkillTexts { get; }
    AreaSpellDataLoad? SheetSpells { get; }
    /// <summary>A press on + or − of the original's window.</summary>
    void PressSheet(AreaSheetPage page, int row, bool spend);
    void PressSheetScheme(int scheme);
    bool SheetTurns(bool next, bool press);
    /// <summary>The main menu, also while a window of its own hides it.</summary>
    AreaMainMenu? AnyMenu { get; }
    void RunMenu(Func<AreaMenuCommand> step);
}

/// <summary>The open character sheet for its page on the pad: the hero's or another person's, or the draft in the editor of a new character. Every order goes the way of a click.</summary>
internal sealed class ViewerPadCharacter(IViewerPadSheetHost client, PadMeasure measure, bool creation) : IPadCharacterPort
{
    private AreaCreationEditor? Editor => creation && client.AnyMenu is { Window: AreaMenuWindow.CharacterEditor, QuitPending: false, Editor: { Disposed: false } editor } ? editor : null;
    private GameSessionOwner? Session => creation ? Editor?.Draft : client.SheetSession;

    public object? Stamp => Session is { } session ? (session, session.Version.Revision, Person, client.SheetTexts, client.SheetSkillTexts, client.SheetSpells) : null;
    public GameSessionOwner? Hero => Person is null ? Session : null;
    public AreaNpcSheetPages? Person => creation ? null : client.SheetPerson;
    public AreaCharacterSheetTexts Texts => client.SheetTexts;
    public SkillTexts? SkillTexts => client.SheetSkillTexts;
    public AreaSpellsPageView? College(int college) => Session is not { } session ? null
        : Person is { } person ? person.Spells(client.SheetSpells?.Data, college, session.AutoLevel?.SpellWillpower ?? AutoLevelRules.DefaultSpellWillpower)
        : AreaSpellsPage.Build(session, client.SheetSpells?.Data, college);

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
    public double Measure(string text, double size, bool heavy) => measure(text, size, heavy);

    /// <summary>The two buttons of the editor: on to the shop, or back to the choice of the name.</summary>
    public void Finish(bool on)
    {
        if (client.AnyMenu is not { } menu || Editor is null) return;
        client.RunMenu(() => { if (on) return menu.Accept(); menu.Back(); return AreaMenuCommand.Nothing; });
    }

    private void Run(Action<AreaCreationEditor> press) { if (Editor is { } editor) client.RunMenu(() => { press(editor); return AreaMenuCommand.Nothing; }); }
}
