using Arcanum.Presentation.Hud;
using Arcanum.Simulation.Character;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>The name of a new save. The keyboard may type it at any time while the row of the new save is chosen, so here the pad says itself when it types.</summary>
public sealed class PadSaveName(IPadMenuPort game) : IPadTextField
{
    private AreaSaveList? _typed;

    private AreaSaveList? Named => game.Saves is { TypesDescription: true } saves ? saves : null;

    /// <summary>The row of the new save is chosen, so a name can be typed.</summary>
    public bool CanBegin => Named is not null;
    public void Begin() => _typed = Named;

    // Another row or a question ends the typing, whoever chose it.
    public bool Asked => (_typed = Named is { } saves && ReferenceEquals(saves, _typed) ? saves : null) is not null;
    public string Title => "Name of the save";
    public string Text => Named?.Description ?? string.Empty;
    public int Caret => Text.Length;
    public int Most => AreaSaveList.DescriptionLength;
    public bool Full => Text.Length >= Most;
    public bool Takes(char letter) => AreaSaveList.Takes(letter);
    public void Type(char letter) { if (!Full && Takes(letter)) Put(Text + letter); }
    public void Delete() { if (Text.Length > 0) Put(Text[..^(Text.Length > 1 && char.IsSurrogatePair(Text, Text.Length - 2) ? 2 : 1)]); }
    public void Clear() => Put(string.Empty);
    public IReadOnlyList<string> Ready => game.Now?.Names ?? [];
    public void Take(string text) => Put(text);
    public string DoneWord => "Save";
    public void Done() { if (Named is { } saves) { Leave(); game.Run(saves.Confirm); } }
    /// <summary>Back to the list; what was typed stays in its row.</summary>
    public void Leave() => _typed = null;

    private void Put(string text) { if (Named is { } saves) game.Run(() => { saves.Description = text; return AreaSaveCommand.Nothing; }); }
}

/// <summary>The name of a new hero, while the window of the new character types it.</summary>
public sealed class PadHeroName(IPadMenuPort game) : IPadTextField
{
    private AreaMainMenu? Typing => game.Menu is { QuitPending: false, Window: AreaMenuWindow.NewCharacter, Creation.TypingName: true } menu ? menu : null;

    public bool Asked => Typing is not null;
    public string Title => "Name of the hero";
    public string Text => Typing?.Creation!.NameText() ?? string.Empty;
    public int Caret => Text.Length;
    public int Most => CharacterNameRules.TypedLength;
    public bool Full => Text.Length >= Most;
    public bool Takes(char letter) => AreaNewCharacter.Takes(letter);
    public void Type(char letter) => Run(menu => menu.Type(letter));
    public void Delete() => Run(menu => menu.NameKey(backspace: true));
    public void Clear() => Run(menu => { while (menu.Creation is { Name.IsEmpty: false }) menu.NameKey(backspace: true); });
    public string DoneWord => "Done";
    public void Done() => Run(menu => menu.NameKey(backspace: false));
    /// <summary>As a click beside the field: an empty one takes its old name back.</summary>
    public void Leave() => Run(menu => menu.PressOutsideName());

    private void Run(Action<AreaMainMenu> step) { if (Typing is { } menu) game.Run(() => { step(menu); return AreaMenuCommand.Nothing; }); }
}

/// <summary>What the note of a map asks of the game and orders it.</summary>
public interface IPadNotePort
{
    /// <summary>The entry while the map waits for the text of a note; else null.</summary>
    MapNoteEntry? Note { get; }
    /// <summary>Ends the entry as Enter does (<paramref name="accept"/>) or as Escape.</summary>
    void EndNote(bool accept);
}

/// <summary>The text of a note on a map.</summary>
public sealed class PadNoteText(IPadNotePort game) : IPadTextField
{
    public bool Asked => game.Note is not null;
    public string Title => "Note on the map";
    public string Text => game.Note?.Text ?? string.Empty;
    public int Caret => game.Note?.Caret ?? 0;
    public int Most => MapNoteEntry.MaxLength - 1;
    public bool Full => game.Note is { Full: true };
    public bool Takes(char letter) => StripTextEntry.Takes(letter);
    public void Type(char letter) => game.Note?.Type(letter);
    public void Delete() => game.Note?.Type('\b');
    public void Clear() => game.Note?.Clear();
    public string DoneWord => "Done";
    public void Done() => game.EndNote(accept: true);
    public void Leave() => game.EndNote(accept: false);
}
